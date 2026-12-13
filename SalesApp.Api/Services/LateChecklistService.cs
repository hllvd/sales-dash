using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;

namespace SalesApp.Services
{
    public class LateChecklistService : ILateChecklistService
    {
        private const string SuperAdminRoleId = "1";
        private const string AdminRoleId = "2";

        private readonly AppDbContext _db;
        private readonly ICustomerDataProtector? _protector;

        public LateChecklistService(AppDbContext db, ICustomerDataProtector? protector = null)
        {
            _db = db;
            _protector = protector;
        }

        private sealed record UserLite(Guid Id, int InternalId, string Name, Guid? ParentUserId, bool IsActive);

        private sealed record Caller(Guid Id, string RoleId, LateChecklistScope Scope)
        {
            public bool IsSuperAdmin => RoleId == SuperAdminRoleId;
            public bool CanManage => RoleId is SuperAdminRoleId or AdminRoleId;
        }

        // ---------------------------------------------------------------- scope

        private async Task<Caller?> ResolveCallerAsync(ClaimsPrincipal principal)
        {
            if (!Guid.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
                return null;

            var roleId = principal.FindFirst("role_id")?.Value ?? "3";
            var users = await LoadUsersAsync();
            var me = users.FirstOrDefault(u => u.Id == userId);
            if (me == null) return null;

            if (roleId == SuperAdminRoleId)
                return new Caller(userId, roleId, new LateChecklistScope(true, new HashSet<Guid>(), new HashSet<int>()));

            var visible = new List<UserLite> { me };
            if (roleId == AdminRoleId)
                visible.AddRange(users.Where(u => u.ParentUserId == userId));

            var scope = new LateChecklistScope(
                false,
                visible.Select(u => u.Id).ToHashSet(),
                visible.Select(u => u.InternalId).ToHashSet());
            return new Caller(userId, roleId, scope);
        }

        private Task<List<UserLite>> LoadUsersAsync() =>
            _db.Users.AsNoTracking()
                .Select(u => new UserLite(u.Id, u.InternalId, u.Name, u.ParentUserId, u.IsActive))
                .ToListAsync();

        private static IQueryable<LateChecklistItem> ApplyScope(IQueryable<LateChecklistItem> query, LateChecklistScope scope)
        {
            if (scope.IsGlobal) return query;
            var internalIds = scope.InternalIds.ToList();
            var userIds = scope.UserIds.ToList();
            return query.Where(i =>
                (i.Contract.UserInternalId.HasValue && internalIds.Contains(i.Contract.UserInternalId.Value))
                || i.Assignments.Any(a => userIds.Contains(a.AssignedUserId)));
        }

        // ----------------------------------------------------------------- list

        public async Task<LateChecklistResult<PagedResponse<LateChecklistItemDto>>> GetItemsAsync(ClaimsPrincipal principal, LateChecklistQuery query)
        {
            var caller = await ResolveCallerAsync(principal);
            if (caller == null)
                return LateChecklistResult<PagedResponse<LateChecklistItemDto>>.Fail(LateChecklistError.Unauthorized, "Usuário não autenticado.");

            var now = DateTime.UtcNow;
            var monthStart = LateChecklistRules.MonthStartUtc(now);
            var users = await LoadUsersAsync();
            var page = Math.Max(1, query.Page);
            var pageSize = Math.Clamp(query.PageSize, 1, 200);

            var items = ApplyFilters(ApplyScope(BaseQuery(), caller.Scope), query, users, monthStart);
            var total = await items.CountAsync();
            var pageItems = await items
                .OrderBy(i => i.OpenedAt).ThenBy(i => i.Id)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Include(i => i.Assignments)
                .Include(i => i.Attempts)
                .ToListAsync();

            var lastYear = await LoadLastYearCyclesAsync(pageItems.Select(i => i.ContractId).Distinct().ToList(), now);

            return LateChecklistResult<PagedResponse<LateChecklistItemDto>>.Ok(new PagedResponse<LateChecklistItemDto>
            {
                Items = pageItems.Select(i => ToDto(i, users, now, lastYear.GetValueOrDefault(i.ContractId), _protector)).ToList(),
                TotalCount = total,
                Page = page,
                PageSize = pageSize
            });
        }

        private IQueryable<LateChecklistItem> BaseQuery() =>
            _db.LateChecklistItems.AsNoTracking()
                .Include(i => i.Contract).ThenInclude(c => c.Customer)
                .Where(i => i.Contract.IsActive);

        private static IQueryable<LateChecklistItem> ApplyFilters(
            IQueryable<LateChecklistItem> q, LateChecklistQuery f, List<UserLite> users, DateTime monthStart)
        {
            if (!string.IsNullOrWhiteSpace(f.Level))
                q = q.Where(i => i.CurrentLateLevel == f.Level);

            if (Enum.TryParse<LateChecklistOutcome>(f.Outcome, true, out var outcome))
                q = q.Where(i => i.Outcome == outcome);

            if (!string.IsNullOrWhiteSpace(f.Situation))
            {
                q = f.Situation.ToLowerInvariant() switch
                {
                    "nocontact" => q.Where(i => !i.Attempts.Any(a => a.AttemptedAt >= monthStart)),
                    "noresponse" => q.Where(i => i.Attempts.Any(a => a.AttemptedAt >= monthStart)
                        && !i.Attempts.Any(a => a.AttemptedAt >= monthStart && a.Result == ContactResult.Effective)),
                    "effective" => q.Where(i => i.Attempts.Any(a => a.AttemptedAt >= monthStart && a.Result == ContactResult.Effective)),
                    _ => q
                };
            }

            if (!string.IsNullOrWhiteSpace(f.UserLink))
            {
                q = f.UserLink.ToLowerInvariant() switch
                {
                    "assigned" => q.Where(i => i.Contract.UserInternalId.HasValue || i.Assignments.Any()),
                    "unassigned" => q.Where(i => !i.Contract.UserInternalId.HasValue && !i.Assignments.Any()),
                    _ => q
                };
            }

            if (f.UserId.HasValue)
            {
                var target = users.FirstOrDefault(u => u.Id == f.UserId.Value);
                var targetInternal = target?.InternalId ?? -1;
                var targetId = f.UserId.Value;
                q = q.Where(i => i.Contract.UserInternalId == targetInternal
                    || i.Assignments.Any(a => a.AssignedUserId == targetId));
            }

            if (!string.IsNullOrWhiteSpace(f.Search))
            {
                var term = f.Search.Trim();
                q = q.Where(i => i.Contract.ContractNumber.Contains(term)
                    || (i.Contract.CustomerName != null && i.Contract.CustomerName.Contains(term)));
            }

            return q;
        }

        private async Task<Dictionary<int, (int Count, int Months)>> LoadLastYearCyclesAsync(List<int> contractIds, DateTime now)
        {
            if (contractIds.Count == 0) return new();

            var windowStart = LateChecklistRules.MonthStartUtc(now.AddMonths(-11));
            var rows = await _db.LateChecklistItems.AsNoTracking()
                .Where(i => contractIds.Contains(i.ContractId) && (i.ClosedAt == null || i.ClosedAt >= windowStart))
                .Select(i => new { i.ContractId, i.OpenedAt, i.ClosedAt })
                .ToListAsync();

            return rows.GroupBy(r => r.ContractId).ToDictionary(
                g => g.Key,
                g => (
                    Count: g.Count(r => r.OpenedAt >= windowStart),
                    Months: LateChecklistRules.CountLateMonthsLastYear(g.Select(r => (r.OpenedAt, r.ClosedAt)), now)));
        }

        private static LateChecklistItemDto ToDto(
            LateChecklistItem item, List<UserLite> users, DateTime now, (int Count, int Months) lastYear, ICustomerDataProtector? protector)
        {
            string NameOf(Guid id) => users.FirstOrDefault(u => u.Id == id)?.Name ?? "—";
            var seller = item.Contract.UserInternalId.HasValue
                ? users.FirstOrDefault(u => u.InternalId == item.Contract.UserInternalId.Value)?.Name
                : null;
            var monthStart = LateChecklistRules.MonthStartUtc(now);
            var customer = item.Contract.Customer;

            return new LateChecklistItemDto
            {
                Id = item.Id,
                ContractId = item.ContractId,
                ContractNumber = item.Contract.ContractNumber,
                CustomerName = customer?.Name ?? item.Contract.CustomerName,
                CustomerEmail = protector?.Unprotect(customer?.EmailEncrypted),
                CustomerPhone = protector?.Unprotect(customer?.PhoneEncrypted),
                CustomerDocument = protector?.Unprotect(customer?.DocumentEncrypted),
                CustomerCity = customer?.City,
                CustomerState = customer?.State,
                PaidInstallments = item.Contract.PaidInstallments,
                NextDueDate = item.Contract.NextDueDate,
                InstallmentAmount = item.Contract.InstallmentAmount,
                LastPaymentDate = item.Contract.LastPaymentDate,
                SellerName = seller,
                LateLevel = item.CurrentLateLevel,
                OpenedAt = item.OpenedAt,
                DaysLate = LateChecklistRules.DaysLate(item.OpenedAt, item.ClosedAt ?? now),
                Outcome = item.Outcome.ToString(),
                ClosedAt = item.ClosedAt,
                Situation = LateChecklistRules.SituationOf(
                    item.Attempts.Where(a => a.AttemptedAt >= monthStart).Select(a => a.Result)).ToString(),
                LateCountLastYear = lastYear.Count,
                LateMonthsLastYear = lastYear.Months,
                Responsibles = item.Assignments
                    .Select(a => new LateChecklistResponsibleDto { UserId = a.AssignedUserId, Name = NameOf(a.AssignedUserId) })
                    .OrderBy(r => r.Name).ToList(),
                Attempts = item.Attempts
                    .OrderByDescending(a => a.AttemptedAt)
                    .Select(a => new LateChecklistAttemptDto
                    {
                        Id = a.Id,
                        Result = a.Result.ToString(),
                        Channel = a.Channel.ToString(),
                        AttemptedAt = a.AttemptedAt,
                        UserId = a.UserId,
                        UserName = NameOf(a.UserId),
                        Notes = a.Notes
                    }).ToList()
            };
        }

        // -------------------------------------------------------------- attempt

        public async Task<LateChecklistResult<LateChecklistItemDto>> AddAttemptAsync(ClaimsPrincipal principal, int itemId, CreateLateChecklistAttemptRequest request)
        {
            var caller = await ResolveCallerAsync(principal);
            if (caller == null)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Unauthorized, "Usuário não autenticado.");

            if (!Enum.TryParse<ContactResult>(request.Result, true, out var result))
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Invalid, "Resultado do contato inválido.");
            if (!Enum.TryParse<ContactChannel>(request.Channel, true, out var channel))
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Invalid, "Canal de contato inválido.");

            var item = await LoadVisibleItemAsync(caller, itemId);
            if (item == null)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.NotFound, "Item não encontrado.");
            if (item.Outcome != LateChecklistOutcome.Open)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Invalid, "Este item já foi encerrado.");

            _db.LateChecklistContactAttempts.Add(new LateChecklistContactAttempt
            {
                ItemId = item.Id,
                Result = result,
                Channel = channel,
                AttemptedAt = DateTime.UtcNow,
                UserId = caller.Id,
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
            });
            await _db.SaveChangesAsync();

            return await ReloadDtoAsync(item.Id);
        }

        // ------------------------------------------------------------ assignment

        public async Task<LateChecklistResult<LateChecklistItemDto>> SetAssignmentsAsync(ClaimsPrincipal principal, int itemId, SetLateChecklistAssignmentsRequest request)
        {
            var caller = await ResolveCallerAsync(principal);
            if (caller == null)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Unauthorized, "Usuário não autenticado.");
            if (!caller.CanManage)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Forbidden, "Apenas gestores podem atribuir responsáveis.");

            var item = await LoadVisibleItemAsync(caller, itemId);
            if (item == null)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.NotFound, "Item não encontrado.");
            if (item.Outcome != LateChecklistOutcome.Open)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Invalid, "Este item já foi encerrado.");

            var requested = request.UserIds.Distinct().ToHashSet();
            var users = await LoadUsersAsync();

            if (requested.Any(id => !users.Any(u => u.Id == id && u.IsActive)))
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Invalid, "Usuário inválido ou inativo.");

            var validationError = LateChecklistRules.ValidateAssignees(caller.IsSuperAdmin, caller.Scope.UserIds, requested);
            if (validationError != null)
                return LateChecklistResult<LateChecklistItemDto>.Fail(LateChecklistError.Forbidden, validationError);

            var toRemove = item.Assignments.Where(a => !requested.Contains(a.AssignedUserId)).ToList();
            var existing = item.Assignments.Select(a => a.AssignedUserId).ToHashSet();
            _db.LateChecklistAssignments.RemoveRange(toRemove);
            _db.LateChecklistAssignments.AddRange(requested.Where(id => !existing.Contains(id)).Select(id => new LateChecklistAssignment
            {
                ItemId = item.Id,
                AssignedUserId = id,
                AssignedByUserId = caller.Id,
                AssignedAt = DateTime.UtcNow
            }));
            await _db.SaveChangesAsync();

            return await ReloadDtoAsync(item.Id);
        }

        public async Task<LateChecklistResult<List<LateChecklistResponsibleDto>>> GetAssignableUsersAsync(ClaimsPrincipal principal)
        {
            var caller = await ResolveCallerAsync(principal);
            if (caller == null)
                return LateChecklistResult<List<LateChecklistResponsibleDto>>.Fail(LateChecklistError.Unauthorized, "Usuário não autenticado.");
            if (!caller.CanManage)
                return LateChecklistResult<List<LateChecklistResponsibleDto>>.Fail(LateChecklistError.Forbidden, "Apenas gestores podem atribuir responsáveis.");

            var users = await LoadUsersAsync();
            var list = users
                .Where(u => u.IsActive && (caller.IsSuperAdmin || caller.Scope.UserIds.Contains(u.Id)))
                .OrderBy(u => u.Name)
                .Select(u => new LateChecklistResponsibleDto { UserId = u.Id, Name = u.Name })
                .ToList();
            return LateChecklistResult<List<LateChecklistResponsibleDto>>.Ok(list);
        }

        private async Task<LateChecklistItem?> LoadVisibleItemAsync(Caller caller, int itemId) =>
            await ApplyScope(_db.LateChecklistItems.Include(i => i.Contract).Include(i => i.Assignments), caller.Scope)
                .FirstOrDefaultAsync(i => i.Id == itemId);

        private async Task<LateChecklistResult<LateChecklistItemDto>> ReloadDtoAsync(int itemId)
        {
            var now = DateTime.UtcNow;
            var item = await _db.LateChecklistItems.AsNoTracking()
                .Include(i => i.Contract).ThenInclude(c => c.Customer)
                .Include(i => i.Assignments).Include(i => i.Attempts)
                .FirstAsync(i => i.Id == itemId);
            var lastYear = await LoadLastYearCyclesAsync(new List<int> { item.ContractId }, now);
            return LateChecklistResult<LateChecklistItemDto>.Ok(
                ToDto(item, await LoadUsersAsync(), now, lastYear.GetValueOrDefault(item.ContractId), _protector));
        }

        // ---------------------------------------------------------------- stats

        public async Task<LateChecklistResult<LateChecklistStatsDto>> GetStatsAsync(ClaimsPrincipal principal, DateTime? from, DateTime? to)
        {
            var caller = await ResolveCallerAsync(principal);
            if (caller == null)
                return LateChecklistResult<LateChecklistStatsDto>.Fail(LateChecklistError.Unauthorized, "Usuário não autenticado.");
            if (!caller.CanManage)
                return LateChecklistResult<LateChecklistStatsDto>.Fail(LateChecklistError.Forbidden, "Apenas gestores podem ver as estatísticas.");

            var now = DateTime.UtcNow;
            var start = from ?? new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var end = to ?? now;
            if (end < start)
                return LateChecklistResult<LateChecklistStatsDto>.Fail(LateChecklistError.Invalid, "Data final anterior à data inicial.");

            var users = await LoadUsersAsync();
            var items = await ApplyScope(BaseQuery(), caller.Scope)
                .Where(i => i.OpenedAt <= end && (i.ClosedAt == null || i.ClosedAt >= start))
                .Include(i => i.Assignments).Include(i => i.Attempts)
                .ToListAsync();

            var snapshots = items.Select(i => (
                Item: i,
                Snapshot: new ChecklistItemSnapshot(
                    i.Outcome,
                    LateChecklistRules.SituationOf(
                        i.Attempts.Where(a => a.AttemptedAt >= start && a.AttemptedAt <= end).Select(a => a.Result))))).ToList();

            var byResponsible = snapshots
                .SelectMany(s => ResponsiblesOf(s.Item, users, caller.Scope).Select(r => (Responsible: r, s.Snapshot)))
                .GroupBy(x => x.Responsible)
                .Select(g => LateChecklistRules.BuildRow(
                    g.Key,
                    g.Key.HasValue ? users.First(u => u.Id == g.Key.Value).Name : "Sem responsável",
                    g.Select(x => x.Snapshot).ToList()))
                .OrderByDescending(r => r.Late).ThenBy(r => r.Name)
                .ToList();

            return LateChecklistResult<LateChecklistStatsDto>.Ok(new LateChecklistStatsDto
            {
                Rows = byResponsible,
                Total = LateChecklistRules.BuildRow(null, "Total", snapshots.Select(s => s.Snapshot).ToList())
            });
        }

        /// <summary>Seller of the contract plus assignees, restricted to the caller's visible users.</summary>
        private static IEnumerable<Guid?> ResponsiblesOf(LateChecklistItem item, List<UserLite> users, LateChecklistScope scope)
        {
            var ids = new HashSet<Guid>(item.Assignments.Select(a => a.AssignedUserId));
            var seller = item.Contract.UserInternalId.HasValue
                ? users.FirstOrDefault(u => u.InternalId == item.Contract.UserInternalId.Value)
                : null;
            if (seller != null) ids.Add(seller.Id);

            var visible = ids.Where(id => scope.IsGlobal || scope.UserIds.Contains(id)).Select(id => (Guid?)id).ToList();
            return visible.Count == 0 && scope.IsGlobal ? new List<Guid?> { null } : visible;
        }
    }
}
