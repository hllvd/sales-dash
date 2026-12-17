using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;

namespace SalesApp.Repositories
{
    public class ContractRepository : IContractRepository
    {
        private readonly AppDbContext _context;
        
        public ContractRepository(AppDbContext context)
        {
            _context = context;
        }
        
        public async Task<Contract?> GetByIdAsync(int id)
        {
            // NOTE: No AsNoTracking - used after create/update, needs tracked entities
            return await _context.Contracts
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .FirstOrDefaultAsync(c => c.Id == id && c.ContractStatus.Name.ToLower() != "desistente");
        }
        
        public async Task<Contract?> GetByContractNumberAsync(string contractNumber)
        {
            return await _context.Contracts
                .AsNoTracking()
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .FirstOrDefaultAsync(c => c.ContractNumber == contractNumber);
        }

        public async Task<List<Contract>> GetByContractNumbersAsync(List<string> contractNumbers)
        {
            if (contractNumbers == null || !contractNumbers.Any())
                return new List<Contract>();

            return await _context.Contracts
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .Where(c => contractNumbers.Contains(c.ContractNumber))
                .ToListAsync();
        }
        
        private IQueryable<Contract> BuildFilteredQuery(
            Guid? userId = null, int? groupId = null, DateTime? startDate = null, DateTime? endDate = null,
            string? contractNumber = null, bool? showUnassigned = null, List<string>? matriculaNumbers = null,
            string? userEmail = null, UserScopeContext? scope = null, List<int>? teamIds = null, List<Guid>? userIds = null,
            List<string>? statuses = null, bool isSuperAdmin = false, bool? awaitingPayment = null, List<int>? userInternalIds = null,
            List<int>? segments = null, string? customerName = null)
        {
            var baseQuery = BuildBaseFilteredQuery(
                userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers,
                userEmail, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, userInternalIds,
                segments, customerName);

            return ApplyScopeFilter(baseQuery, scope);
        }

        private IQueryable<Contract> BuildBaseFilteredQuery(
            Guid? userId = null, int? groupId = null, DateTime? startDate = null, DateTime? endDate = null,
            string? contractNumber = null, bool? showUnassigned = null, List<string>? matriculaNumbers = null,
            string? userEmail = null, List<int>? teamIds = null, List<Guid>? userIds = null,
            List<string>? statuses = null, bool isSuperAdmin = false, bool? awaitingPayment = null, List<int>? userInternalIds = null,
            List<int>? segments = null, string? customerName = null)
        {
            var query = _context.Contracts
                .AsNoTracking()
                .Where(c => c.IsActive);

            var allowsDesistente = isSuperAdmin && statuses != null && statuses.Any(s => s.Equals("Desistente", StringComparison.OrdinalIgnoreCase));

            if (!allowsDesistente)
            {
                query = query.Where(c => c.ContractStatus.Name.ToLower() != "desistente");
            }

            if (statuses != null && statuses.Count > 0)
            {
                var lowerStatuses = statuses.Select(s => s.ToLower()).ToList();
                query = query.Where(c => lowerStatuses.Contains(c.ContractStatus.Name.ToLower()));
            }
            
            if (userId.HasValue)
                query = query.Where(c => c.User.Id == userId.Value);
                
            if (!string.IsNullOrEmpty(userEmail))
            {
                var normalizedEmail = userEmail.Trim().ToLower();
                query = query.Where(c => c.User != null && c.User.Email.ToLower() == normalizedEmail);
            }
            
            if (showUnassigned.HasValue)
            {
                if (showUnassigned.Value)
                    query = query.Where(c => c.UserInternalId == null);
                else
                    query = query.Where(c => c.UserInternalId != null);
            }
                
            if (groupId.HasValue)
                query = query.Where(c => c.GroupId == groupId.Value);

            if (segments != null && segments.Count > 0)
            {
                query = query.Where(c => c.Group != null && c.Group.Segment != null && segments.Contains(c.Group.Segment.Value));
            }
                
            if (startDate.HasValue)
            {
                var start = startDate.Value.Date;
                query = query.Where(c => c.SaleStartDate >= start);
            }
                
            if (endDate.HasValue)
            {
                var end = endDate.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(c => c.SaleStartDate <= end);
            }
 
            if (!string.IsNullOrEmpty(contractNumber))
                query = query.Where(c => c.ContractNumber == contractNumber);

            if (!string.IsNullOrWhiteSpace(customerName))
            {
                var normalizedCustomerName = customerName.Trim().ToLower();
                query = query.Where(c => c.CustomerName != null && c.CustomerName.ToLower().Contains(normalizedCustomerName));
            }

            if (matriculaNumbers != null && matriculaNumbers.Count > 0)
            {
                var normalizedMatriculas = matriculaNumbers
                    .Where(m => !string.IsNullOrWhiteSpace(m))
                    .Select(m => m.Trim().ToLower())
                    .ToList();

                if (normalizedMatriculas.Count > 0)
                {
                    query = query.Where(c => 
                        (c.Matricula != null && normalizedMatriculas.Any(n => c.Matricula.MatriculaNumber.ToLower().Contains(n))) ||
                        (!string.IsNullOrEmpty(c.TempMatricula) && normalizedMatriculas.Any(n => c.TempMatricula.ToLower().Contains(n)))
                    );
                }
            }

            // Filter by team membership (point-in-time): contract sale date must fall within member's team tenure
            if (teamIds != null && teamIds.Count > 0)
            {
                query = query.Where(c => c.UserInternalId != null && _context.UserTeams.Any(ut =>
                    teamIds.Contains(ut.TeamId) &&
                    ut.UserInternalId == c.UserInternalId.Value &&
                    c.SaleStartDate.Date >= ut.StartDate.Date &&
                    (ut.EndDate == null || c.SaleStartDate.Date <= ut.EndDate.Value.Date)
                ));
            }

            if (userIds != null && userIds.Count > 0)
            {
                query = query.Where(c => c.User != null && userIds.Contains(c.User.Id));
            }

            if (awaitingPayment.HasValue)
            {
                if (awaitingPayment.Value)
                {
                    query = query.Where(c => c.ContractStatus.Name.ToLower() == "active" && c.HasPayment == false);
                }
                else
                {
                    query = query.Where(c => !(c.ContractStatus.Name.ToLower() == "active" && c.HasPayment == false));
                }
            }

            if (userInternalIds != null && userInternalIds.Count > 0)
            {
                query = query.Where(c => c.UserInternalId != null && userInternalIds.Contains(c.UserInternalId.Value));
            }

            return query;
        }

        private IQueryable<Contract> ApplyScopeFilter(IQueryable<Contract> baseQuery, UserScopeContext? scope)
        {
            if (scope == null || scope.IsGlobal)
            {
                return baseQuery;
            }

            if (scope.IsResolved)
            {
                var idBranches = new List<IQueryable<int>>();

                if (scope.AllowedUserInternalIds.Count > 0)
                {
                    var allowedUserInternalIds = scope.AllowedUserInternalIds;
                    idBranches.Add(_context.Contracts
                        .AsNoTracking()
                        .Where(c => c.IsActive && c.UserInternalId != null && allowedUserInternalIds.Contains(c.UserInternalId.Value))
                        .Select(c => c.Id));
                }

                if (scope.AllowedMatriculaIds.Count > 0)
                {
                    var allowedMatriculaIds = scope.AllowedMatriculaIds;
                    idBranches.Add(_context.Contracts
                        .AsNoTracking()
                        .Where(c => c.IsActive && c.MatriculaId != null && allowedMatriculaIds.Contains(c.MatriculaId.Value))
                        .Select(c => c.Id));
                }

                if (scope.AllowedMatriculas.Count > 0)
                {
                    var allowedMatriculas = scope.AllowedMatriculas;
                    idBranches.Add(_context.Contracts
                        .AsNoTracking()
                        .Where(c => c.IsActive && c.TempMatricula != null && c.TempMatricula != "" && allowedMatriculas.Contains(c.TempMatricula))
                        .Select(c => c.Id));
                }

                if (scope.ExternalTeamTenures.Count > 0)
                {
                    var tenurePredicate = BuildExternalTeamTenurePredicate(scope.ExternalTeamTenures);
                    idBranches.Add(_context.Contracts
                        .AsNoTracking()
                        .Where(c => c.IsActive)
                        .Where(tenurePredicate)
                        .Select(c => c.Id));
                }

                if (idBranches.Count == 0)
                {
                    return baseQuery.Where(c => false);
                }

                var combinedIds = idBranches[0];
                for (int i = 1; i < idBranches.Count; i++)
                {
                    combinedIds = combinedIds.Union(idBranches[i]);
                }

                return baseQuery.Where(c => combinedIds.Contains(c.Id));
            }

            // Compatibility fallback for manually constructed UserScopeContext instances
            return baseQuery.Where(c =>
                (c.User != null && scope.AllowedUserIds.Contains(c.User.Id)) ||
                (!string.IsNullOrEmpty(c.TempMatricula) && scope.AllowedMatriculas.Contains(c.TempMatricula)) ||
                (c.Matricula != null && scope.AllowedMatriculas.Contains(c.Matricula.MatriculaNumber)) ||
                (scope.AllowedTeamIds.Count > 0 && c.UserInternalId != null && _context.UserTeams.Any(ut =>
                    scope.AllowedTeamIds.Contains(ut.TeamId) &&
                    ut.UserInternalId == c.UserInternalId.Value &&
                    c.SaleStartDate.Date >= ut.StartDate.Date &&
                    (ut.EndDate == null || c.SaleStartDate.Date <= ut.EndDate.Value.Date)
                )) ||
                (scope.AdminLinkedMatriculas.Count > 0 && (
                    (!string.IsNullOrEmpty(c.TempMatricula) && scope.AdminLinkedMatriculas.Contains(c.TempMatricula)) ||
                    (c.Matricula != null && scope.AdminLinkedMatriculas.Contains(c.Matricula.MatriculaNumber))
                ) && (
                    c.UserInternalId == null ||
                    (c.User != null && scope.AllowedUserIds.Contains(c.User.Id))
                ))
            );
        }

        private static Expression<Func<Contract, bool>> BuildExternalTeamTenurePredicate(IReadOnlyList<ExternalTeamTenure> tenures)
        {
            var param = Expression.Parameter(typeof(Contract), "c");
            var userInternalIdProp = Expression.Property(param, nameof(Contract.UserInternalId));
            var saleStartDateProp = Expression.Property(param, nameof(Contract.SaleStartDate));
            var notNullCheck = Expression.NotEqual(userInternalIdProp, Expression.Constant(null, typeof(int?)));
            var userInternalIdVal = Expression.Property(userInternalIdProp, nameof(Nullable<int>.Value));

            Expression? body = null;
            foreach (var tenure in tenures)
            {
                var userMatch = Expression.Equal(userInternalIdVal, Expression.Constant(tenure.UserInternalId));
                var startMatch = Expression.GreaterThanOrEqual(saleStartDateProp, Expression.Constant(tenure.StartDate));

                Expression dateMatch = startMatch;
                if (tenure.EndDateExclusive.HasValue)
                {
                    var endMatch = Expression.LessThan(saleStartDateProp, Expression.Constant(tenure.EndDateExclusive.Value));
                    dateMatch = Expression.AndAlso(startMatch, endMatch);
                }

                var clause = Expression.AndAlso(userMatch, dateMatch);
                body = body == null ? clause : Expression.OrElse(body, clause);
            }

            var fullBody = body == null
                ? (Expression)Expression.Constant(false)
                : Expression.AndAlso(notNullCheck, body);

            return Expression.Lambda<Func<Contract, bool>>(fullBody, param);
        }

        private IOrderedQueryable<Contract> ApplyOrphanPriority(
            IQueryable<Contract> query, UserScopeContext? scope)
        {
            if (scope == null || scope.IsGlobal ||
                (scope.AdminOwnedMatriculas.Count == 0 && scope.AdminLinkedMatriculas.Count == 0 &&
                 scope.AdminOwnedMatriculaIds.Count == 0 && scope.AdminLinkedMatriculaIds.Count == 0))
            {
                return query.OrderByDescending(c => c.SaleStartDate).ThenByDescending(c => c.Id);
            }

            if (scope.IsResolved)
            {
                var ownedIds = scope.AdminOwnedMatriculaIds;
                var linkedIds = scope.AdminLinkedMatriculaIds;
                var ownedNums = scope.AdminOwnedMatriculas;
                var linkedNums = scope.AdminLinkedMatriculas;

                return query
                    .OrderBy(c =>
                        c.UserInternalId != null ? 3 :
                        ((c.TempMatricula != null && ownedNums.Contains(c.TempMatricula)) ||
                         (c.MatriculaId != null && ownedIds.Contains(c.MatriculaId.Value))) ? 0 :
                        ((c.TempMatricula != null && linkedNums.Contains(c.TempMatricula)) ||
                         (c.MatriculaId != null && linkedIds.Contains(c.MatriculaId.Value))) ? 1 : 2
                    )
                    .ThenByDescending(c => c.SaleStartDate)
                    .ThenByDescending(c => c.Id);
            }

            var owned = scope.AdminOwnedMatriculas;
            var linked = scope.AdminLinkedMatriculas;

            return query
                .OrderBy(c =>
                    c.UserInternalId != null ? 3 :
                    ((c.TempMatricula != null && owned.Contains(c.TempMatricula)) ||
                     (c.Matricula != null && owned.Contains(c.Matricula.MatriculaNumber))) ? 0 :
                    ((c.TempMatricula != null && linked.Contains(c.TempMatricula)) ||
                     (c.Matricula != null && linked.Contains(c.Matricula.MatriculaNumber))) ? 1 : 2
                )
                .ThenByDescending(c => c.SaleStartDate)
                .ThenByDescending(c => c.Id);
        }

        public Task<List<Contract>> GetAllAsync(Guid? userId = null, int? groupId = null, DateTime? startDate = null, DateTime? endDate = null, string? contractNumber = null, bool? showUnassigned = null, List<string>? matriculaNumbers = null, string? userEmail = null, UserScopeContext? scope = null, List<int>? teamIds = null, List<Guid>? userIds = null, List<string>? statuses = null, bool isSuperAdmin = false, bool? awaitingPayment = null)
        {
            return GetAllInternalAsync(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, userInternalIds: null, asNoTracking: false, segments: null, customerName: null);
        }

        public Task<List<Contract>> GetAllAsync(Guid? userId, int? groupId, DateTime? startDate, DateTime? endDate, string? contractNumber, bool? showUnassigned, List<string>? matriculaNumbers, string? userEmail, UserScopeContext? scope, List<int>? teamIds, List<Guid>? userIds, List<string>? statuses, bool isSuperAdmin, bool? awaitingPayment, List<int>? segments, string? customerName)
        {
            return GetAllInternalAsync(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, userInternalIds: null, asNoTracking: false, segments: segments, customerName: customerName);
        }

        public Task<List<Contract>> GetAllAsync(Guid? userId, int? groupId, DateTime? startDate, DateTime? endDate, string? contractNumber, bool? showUnassigned, List<string>? matriculaNumbers, string? userEmail, UserScopeContext? scope, List<int>? teamIds, List<Guid>? userIds, List<string>? statuses, bool isSuperAdmin, bool? awaitingPayment, List<int>? userInternalIds, bool asNoTracking = false)
        {
            return GetAllInternalAsync(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, userInternalIds, asNoTracking, segments: null, customerName: null);
        }

        private async Task<List<Contract>> GetAllInternalAsync(Guid? userId, int? groupId, DateTime? startDate, DateTime? endDate, string? contractNumber, bool? showUnassigned, List<string>? matriculaNumbers, string? userEmail, UserScopeContext? scope, List<int>? teamIds, List<Guid>? userIds, List<string>? statuses, bool isSuperAdmin, bool? awaitingPayment, List<int>? userInternalIds, bool asNoTracking = false, List<int>? segments = null, string? customerName = null)
        {
            var query = BuildFilteredQuery(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, userInternalIds, segments, customerName);
            
            if (asNoTracking)
            {
                query = query.AsNoTracking();
            }

            return await ApplyOrphanPriority(query, scope)
                .AsSplitQuery()
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .ToListAsync();
        }

        public Task<(List<Contract> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, Guid? userId = null, int? groupId = null, DateTime? startDate = null, DateTime? endDate = null, string? contractNumber = null, bool? showUnassigned = null, List<string>? matriculaNumbers = null, string? userEmail = null, UserScopeContext? scope = null, List<int>? teamIds = null, List<Guid>? userIds = null, List<string>? statuses = null, bool isSuperAdmin = false, bool? awaitingPayment = null)
        {
            return GetPagedAsync(page, pageSize, userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, segments: null, customerName: null);
        }

        public async Task<(List<Contract> Items, int TotalCount)> GetPagedAsync(int page, int pageSize, Guid? userId, int? groupId, DateTime? startDate, DateTime? endDate, string? contractNumber, bool? showUnassigned, List<string>? matriculaNumbers, string? userEmail, UserScopeContext? scope, List<int>? teamIds, List<Guid>? userIds, List<string>? statuses, bool isSuperAdmin, bool? awaitingPayment, List<int>? segments, string? customerName)
        {
            var query = BuildFilteredQuery(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, segments: segments, customerName: customerName);

            int totalCount = await query.CountAsync();
            var items = await LoadPagedContractsAsync(query, scope, page, pageSize);

            return (items, totalCount);
        }

        public async Task<(List<Contract> Items, int TotalCount, ContractAggregation Aggregation)> GetPagedWithAggregationAsync(int page, int pageSize, Guid? userId, int? groupId, DateTime? startDate, DateTime? endDate, string? contractNumber, bool? showUnassigned, List<string>? matriculaNumbers, string? userEmail, UserScopeContext? scope, List<int>? teamIds, List<Guid>? userIds, List<string>? statuses, bool isSuperAdmin, bool? awaitingPayment, bool treatUnpaidAsAwaiting, List<int>? segments, string? customerName)
        {
            var query = BuildFilteredQuery(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, segments: segments, customerName: customerName);

            var groupings = await query
                .GroupBy(c => new
                {
                    StatusName = c.ContractStatus.Name,
                    HasPayment = c.HasPayment
                })
                .Select(g => new StatusGrouping
                {
                    StatusName = g.Key.StatusName,
                    HasPayment = g.Key.HasPayment,
                    Count = g.Count(),
                    TotalAmount = g.Sum(c => c.TotalAmount)
                })
                .ToListAsync();

            int totalCount = groupings.Sum(g => g.Count);
            var aggregation = CalculateAggregationFromGroupings(groupings, treatUnpaidAsAwaiting);
            var items = totalCount == 0
                ? new List<Contract>()
                : await LoadPagedContractsAsync(query, scope, page, pageSize);

            return (items, totalCount, aggregation);
        }

        private async Task<List<Contract>> LoadPagedContractsAsync(IQueryable<Contract> scopedQuery, UserScopeContext? scope, int page, int pageSize)
        {
            var pageIds = await ApplyOrphanPriority(scopedQuery, scope)
                .Select(c => c.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            if (pageIds.Count == 0)
            {
                return new List<Contract>();
            }

            var contracts = await _context.Contracts
                .AsNoTracking()
                .Include(c => c.User)
                .Include(c => c.Matricula)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .Where(c => pageIds.Contains(c.Id))
                .ToListAsync();

            await HydratePageCollectionsAsync(contracts);

            var orderMap = new Dictionary<int, int>(pageIds.Count);
            for (int i = 0; i < pageIds.Count; i++)
            {
                orderMap[pageIds[i]] = i;
            }
            contracts.Sort((a, b) => orderMap[a.Id].CompareTo(orderMap[b.Id]));

            return contracts;
        }

        private async Task HydratePageCollectionsAsync(List<Contract> contracts)
        {
            var distinctUserInternalIds = contracts
                .Where(c => c.UserInternalId.HasValue)
                .Select(c => c.UserInternalId!.Value)
                .Distinct()
                .ToList();

            var distinctMatriculaIds = contracts
                .Where(c => c.MatriculaId.HasValue)
                .Select(c => c.MatriculaId!.Value)
                .Distinct()
                .ToList();

            if (distinctUserInternalIds.Count > 0)
            {
                var userMatriculas = await _context.UserMatriculas
                    .AsNoTracking()
                    .Include(um => um.Matricula)
                    .Where(um => distinctUserInternalIds.Contains(um.UserInternalId))
                    .ToListAsync();

                var userTeams = await _context.UserTeams
                    .AsNoTracking()
                    .Include(ut => ut.Team)
                    .Where(ut => distinctUserInternalIds.Contains(ut.UserInternalId))
                    .ToListAsync();

                var umByUser = userMatriculas.GroupBy(um => um.UserInternalId).ToDictionary(g => g.Key, g => g.ToList());
                var utByUser = userTeams.GroupBy(ut => ut.UserInternalId).ToDictionary(g => g.Key, g => g.ToList());

                foreach (var c in contracts)
                {
                    if (c.User != null)
                    {
                        c.User.UserMatriculas = umByUser.TryGetValue(c.User.InternalId, out var ums) ? ums : new List<UserMatricula>();
                        c.User.UserTeams = utByUser.TryGetValue(c.User.InternalId, out var uts) ? uts : new List<UserTeam>();
                    }
                }
            }

            if (distinctMatriculaIds.Count > 0)
            {
                var matUserMatriculas = await _context.UserMatriculas
                    .AsNoTracking()
                    .Include(um => um.User)
                    .ThenInclude(u => u.UserTeams)
                    .ThenInclude(ut => ut.Team)
                    .Where(um => distinctMatriculaIds.Contains(um.MatriculaId))
                    .ToListAsync();

                var umByMat = matUserMatriculas.GroupBy(um => um.MatriculaId).ToDictionary(g => g.Key, g => g.ToList());

                foreach (var c in contracts)
                {
                    if (c.Matricula != null)
                    {
                        c.Matricula.UserMatriculas = umByMat.TryGetValue(c.Matricula.Id, out var ums) ? ums : new List<UserMatricula>();
                    }
                }
            }
        }

        private class StatusGrouping
        {
            public string StatusName { get; set; } = string.Empty;
            public bool? HasPayment { get; set; }
            public int Count { get; set; }
            public decimal TotalAmount { get; set; }
        }

        private static ContractAggregation CalculateAggregationFromGroupings(IEnumerable<StatusGrouping> groupings, bool treatUnpaidAsAwaiting)
        {
            decimal total = 0m;
            decimal totalCancel = 0m;
            decimal totalActive = 0m;
            decimal totalLate = 0m;

            var defaultedName = ContractStatus.Defaulted.ToApiString();
            var late1Name = ContractStatus.Late1.ToApiString();
            var late2Name = ContractStatus.Late2.ToApiString();
            var late3Name = ContractStatus.Late3.ToApiString();
            var awaitingPaymentName = ContractStatus.AwaitingPayment.ToApiString();
            var naoDefinidoName = ContractStatus.NaoDefinido.ToApiString();

            foreach (var g in groupings)
            {
                var amount = g.TotalAmount;
                var status = g.StatusName;
                var isUnpaidActive = treatUnpaidAsAwaiting &&
                                     status.Equals("Active", StringComparison.OrdinalIgnoreCase) &&
                                     g.HasPayment == false;

                if (status.Equals(awaitingPaymentName, StringComparison.OrdinalIgnoreCase) ||
                    status.Equals(naoDefinidoName, StringComparison.OrdinalIgnoreCase) ||
                    isUnpaidActive)
                {
                    continue;
                }

                total += amount;

                if (status.Equals(defaultedName, StringComparison.OrdinalIgnoreCase))
                {
                    totalCancel += amount;
                }
                else
                {
                    totalActive += amount;

                    if (status.Equals(late1Name, StringComparison.OrdinalIgnoreCase) ||
                        status.Equals(late2Name, StringComparison.OrdinalIgnoreCase) ||
                        status.Equals(late3Name, StringComparison.OrdinalIgnoreCase))
                    {
                        totalLate += amount;
                    }
                }
            }

            var retention = total > 0 ? totalActive / total : 0m;
            var strictRetention = total > 0 ? (totalActive - totalLate) / total : 0m;

            return new ContractAggregation
            {
                Total = total,
                TotalCancel = totalCancel,
                TotalActive = totalActive,
                TotalLate = totalLate,
                Retention = retention,
                StrictRetention = strictRetention
            };
        }

        public Task<ContractAggregation> GetAggregationAsync(Guid? userId = null, int? groupId = null, DateTime? startDate = null, DateTime? endDate = null, string? contractNumber = null, bool? showUnassigned = null, List<string>? matriculaNumbers = null, string? userEmail = null, UserScopeContext? scope = null, List<int>? teamIds = null, List<Guid>? userIds = null, List<string>? statuses = null, bool isSuperAdmin = false, bool? awaitingPayment = null, bool treatUnpaidAsAwaiting = false)
        {
            return GetAggregationAsync(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, treatUnpaidAsAwaiting, segments: null, customerName: null);
        }

        public async Task<ContractAggregation> GetAggregationAsync(Guid? userId, int? groupId, DateTime? startDate, DateTime? endDate, string? contractNumber, bool? showUnassigned, List<string>? matriculaNumbers, string? userEmail, UserScopeContext? scope, List<int>? teamIds, List<Guid>? userIds, List<string>? statuses, bool isSuperAdmin, bool? awaitingPayment, bool treatUnpaidAsAwaiting, List<int>? segments, string? customerName)
        {
            var query = BuildFilteredQuery(userId, groupId, startDate, endDate, contractNumber, showUnassigned, matriculaNumbers, userEmail, scope, teamIds, userIds, statuses, isSuperAdmin, awaitingPayment, segments: segments, customerName: customerName);

            var groupings = await query
                .GroupBy(c => new
                {
                    StatusName = c.ContractStatus.Name,
                    HasPayment = c.HasPayment
                })
                .Select(g => new StatusGrouping
                {
                    StatusName = g.Key.StatusName,
                    HasPayment = g.Key.HasPayment,
                    TotalAmount = g.Sum(c => c.TotalAmount)
                })
                .ToListAsync();

            return CalculateAggregationFromGroupings(groupings, treatUnpaidAsAwaiting);
        }

        private IQueryable<Contract> BuildUserContractsQuery(Guid userId, DateTime? startDate = null, DateTime? endDate = null, string? matriculaNumber = null, List<int>? teamIds = null, List<string>? matriculaNumbers = null)
        {
            var query = _context.Contracts
                .AsNoTracking()
                .Where(c => c.User.Id == userId && c.IsActive && c.ContractStatus.Name.ToLower() != "desistente");
            
            if (startDate.HasValue)
                query = query.Where(c => c.SaleStartDate >= startDate.Value);
                
            if (endDate.HasValue)
                query = query.Where(c => c.SaleStartDate <= endDate.Value);

            if (matriculaNumbers != null && matriculaNumbers.Any())
            {
                var normalizedList = matriculaNumbers
                    .Where(m => !string.IsNullOrWhiteSpace(m))
                    .Select(m => m.Trim().ToLower())
                    .ToList();

                if (normalizedList.Any())
                {
                    query = query.Where(c => 
                        (c.Matricula != null && normalizedList.Contains(c.Matricula.MatriculaNumber.ToLower())) ||
                        (!string.IsNullOrEmpty(c.TempMatricula) && normalizedList.Contains(c.TempMatricula.ToLower()))
                    );
                }
            }
            else if (!string.IsNullOrWhiteSpace(matriculaNumber))
            {
                var normalizedMatricula = matriculaNumber.Trim().ToLower();
                query = query.Where(c => 
                    (c.Matricula != null && c.Matricula.MatriculaNumber.ToLower().Contains(normalizedMatricula)) ||
                    (!string.IsNullOrEmpty(c.TempMatricula) && c.TempMatricula.ToLower().Contains(normalizedMatricula))
                );
            }

            if (teamIds != null && teamIds.Any())
            {
                query = query.Where(c =>
                    _context.UserTeams.Any(ut =>
                        ut.UserInternalId == c.User.InternalId &&
                        teamIds.Contains(ut.TeamId) &&
                        ut.StartDate <= c.SaleStartDate &&
                        (ut.EndDate == null || ut.EndDate >= c.SaleStartDate)
                    )
                );
            }

            return query;
        }

        public async Task<List<Contract>> GetByUserIdAsync(Guid userId, DateTime? startDate = null, DateTime? endDate = null, string? matriculaNumber = null, List<int>? teamIds = null, List<string>? matriculaNumbers = null)
        {
            var query = BuildUserContractsQuery(userId, startDate, endDate, matriculaNumber, teamIds, matriculaNumbers)
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus);

            return await query.OrderByDescending(c => c.SaleStartDate).ThenByDescending(c => c.Id).ToListAsync();
        }

        public async Task<(List<Contract> Items, int TotalCount)> GetPagedByUserIdAsync(Guid userId, int page, int pageSize, DateTime? startDate = null, DateTime? endDate = null, string? matriculaNumber = null, List<int>? teamIds = null, List<string>? matriculaNumbers = null)
        {
            var baseQuery = BuildUserContractsQuery(userId, startDate, endDate, matriculaNumber, teamIds, matriculaNumbers);

            var totalCount = await baseQuery.CountAsync();

            var items = await baseQuery
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .OrderByDescending(c => c.SaleStartDate)
                .ThenByDescending(c => c.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (items, totalCount);
        }

        public async Task<ContractAggregation> GetUserContractsAggregationAsync(Guid userId, DateTime? startDate = null, DateTime? endDate = null, string? matriculaNumber = null, List<int>? teamIds = null, List<string>? matriculaNumbers = null, bool treatUnpaidAsAwaiting = false)
        {
            var query = BuildUserContractsQuery(userId, startDate, endDate, matriculaNumber, teamIds, matriculaNumbers);

            var groupings = await query
                .GroupBy(c => new
                {
                    StatusName = c.ContractStatus.Name,
                    HasPayment = c.HasPayment
                })
                .Select(g => new StatusGrouping
                {
                    StatusName = g.Key.StatusName,
                    HasPayment = g.Key.HasPayment,
                    TotalAmount = g.Sum(c => c.TotalAmount)
                })
                .ToListAsync();

            return CalculateAggregationFromGroupings(groupings, treatUnpaidAsAwaiting);
        }

        
        public async Task<List<Contract>> GetByUploadIdAsync(string uploadId)
        {
            return await _context.Contracts
                .AsNoTracking()
                .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                .Include(c => c.Group)
                .Include(c => c.PV)
                .Include(c => c.ContractStatus)
                .Where(c => c.UploadId == uploadId && c.ContractStatus.Name.ToLower() != "desistente")
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync();
        }
        
        public async Task<Contract> CreateAsync(Contract contract)
        {
            contract.ContractNumber = Utils.NormalizationUtils.NormalizeNumber(contract.ContractNumber);
            _context.Contracts.Add(contract);
            await _context.SaveChangesAsync();
            
            // Explicitly load ContractStatus to ensure it's available for MapToContractResponse
            await _context.Entry(contract).Reference(c => c.ContractStatus).LoadAsync();
            
            // Reload with other navigation properties
            return await GetByIdAsync(contract.Id) ?? contract;
        }
        
        public async Task<List<Contract>> CreateBatchAsync(List<Contract> contracts)
        {
            if (contracts == null || !contracts.Any())
                return new List<Contract>();
            
            try
            {
                foreach (var contract in contracts)
                {
                    contract.ContractNumber = Utils.NormalizationUtils.NormalizeNumber(contract.ContractNumber);
                }

                // ✅ Batch insert - single transaction, single SaveChanges
                _context.Contracts.AddRange(contracts);
                await _context.SaveChangesAsync();
                
                // ✅ Reload with navigation properties for API responses
                var contractIds = contracts.Select(c => c.Id).ToList();
                var reloadedContracts = await _context.Contracts
                    .AsNoTracking()
                    .Include(c => c.User!).ThenInclude(u => u.UserMatriculas)
                    .Include(c => c.User!).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                    .Include(c => c.Matricula!).ThenInclude(m => m.UserMatriculas).ThenInclude(um => um.User).ThenInclude(u => u.UserTeams).ThenInclude(ut => ut.Team)
                    .Include(c => c.Group)
                    .Include(c => c.PV)
                    .Include(c => c.ContractStatus)
                    .Where(c => contractIds.Contains(c.Id))
                    .ToListAsync();
                
                return reloadedContracts;
            }
            catch (Exception)
            {
                // ✅ CRITICAL: Clear change tracker to avoid invalid entities lingering in the context
                // This prevents subsequent SaveChangesAsync calls (like updating session status) from failing
                _context.ChangeTracker.Clear();
                throw;
            }
        }
        
        public async Task<List<MonthlyProduction>> GetMonthlyProductionAsync(
            Guid? userId, 
            DateTime? startDate, 
            DateTime? endDate,
            bool? showUnassigned = null)
        {
            // ✅ Push grouping to database instead of loading all contracts into memory
            var query = _context.Contracts
                .AsNoTracking()
                .Where(c => c.IsActive && c.ContractStatus.Name.ToLower() != "desistente");
            
            if (userId.HasValue)
                query = query.Where(c => c.User.Id == userId.Value);
                
            if (showUnassigned.HasValue)
            {
                if (showUnassigned.Value)
                    query = query.Where(c => c.UserInternalId == null);
                else
                    query = query.Where(c => c.UserInternalId != null);
            }
            
            if (startDate.HasValue)
                query = query.Where(c => c.SaleStartDate >= startDate.Value);
            
            if (endDate.HasValue)
                query = query.Where(c => c.SaleStartDate <= endDate.Value);
            
            return await query
                .GroupBy(c => new { c.SaleStartDate.Year, c.SaleStartDate.Month })
                .Select(g => new MonthlyProduction
                {
                    // ✅ Use string concatenation instead of string.Format for SQL translation
                    Period = g.Key.Year.ToString() + "-" + (g.Key.Month < 10 ? "0" : "") + g.Key.Month.ToString(),
                    TotalProduction = g.Sum(c => c.TotalAmount),
                    ContractCount = g.Count()
                })
                .OrderBy(m => m.Period)
                .ToListAsync();
        }
        
        public async Task<Contract> UpdateAsync(Contract contract)
        {
            contract.UpdatedAt = DateTime.UtcNow;
            
            // ✅ Clear ALL tracked entities to avoid conflicts
            _context.ChangeTracker.Clear();
            
            // ✅ Null out navigation properties to prevent EF Core from tracking them
            contract.User = null;
            contract.Group = null;
            contract.Matricula = null;
            contract.PV = null;
            contract.ContractStatus = null;
            
            _context.Contracts.Update(contract);
            await _context.SaveChangesAsync();
            
            // Explicitly load ContractStatus
            await _context.Entry(contract).Reference(c => c.ContractStatus).LoadAsync();
            
            // Reload with navigation properties
            return await GetByIdAsync(contract.Id) ?? contract;
        }

        public async Task<List<Contract>> GetContractsForMigrationAsync(Guid userId)
        {
            return await _context.Contracts
                .Include(c => c.User)
                .Include(c => c.Matricula)
                .Include(c => c.ContractStatus)
                .Where(c => c.User.Id == userId)
                .ToListAsync();
        }
    }
}