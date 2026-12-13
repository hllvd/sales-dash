using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using SalesApp.Services;
using Xunit;

namespace SalesApp.Tests
{
    public class LateChecklistRulesTests
    {
        [Theory]
        [InlineData(null, "Late1", false, LateCycleAction.Open)]
        [InlineData("Active", "Late1", false, LateCycleAction.Open)]
        [InlineData("Late1", "Late2", true, LateCycleAction.UpdateLevel)]
        [InlineData("Late2", "Active", true, LateCycleAction.CloseRecovered)]
        [InlineData("Late3", "Defaulted", true, LateCycleAction.CloseLost)]
        [InlineData("Late3", "Desistente", true, LateCycleAction.CloseLost)]
        [InlineData("Active", "Defaulted", false, LateCycleAction.None)]
        [InlineData("Late1", "Late1", true, LateCycleAction.None)]
        [InlineData("Late1", "AwaitingPayment", true, LateCycleAction.None)]
        public void Decide_ReturnsExpectedAction(string? from, string? to, bool hasOpen, LateCycleAction expected)
        {
            LateChecklistTransitions.Decide(from, to, hasOpen).Should().Be(expected);
        }

        [Fact]
        public void DaysLate_CountsCalendarDays_AndNeverNegative()
        {
            var opened = new DateTime(2026, 12, 8, 23, 0, 0, DateTimeKind.Utc);
            LateChecklistRules.DaysLate(opened, new DateTime(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc)).Should().Be(3);
            LateChecklistRules.DaysLate(opened, opened.AddDays(-5)).Should().Be(0);
        }

        [Fact]
        public void SituationOf_FollowsFunnel()
        {
            LateChecklistRules.SituationOf(Array.Empty<ContactResult>()).Should().Be(ContactSituation.NoContact);
            LateChecklistRules.SituationOf(new[] { ContactResult.NoResponse }).Should().Be(ContactSituation.NoResponse);
            LateChecklistRules.SituationOf(new[] { ContactResult.NoResponse, ContactResult.Effective }).Should().Be(ContactSituation.Effective);
        }

        [Fact]
        public void BuildRow_ComputesCountsAndPercentages()
        {
            var items = new List<ChecklistItemSnapshot>
            {
                new(LateChecklistOutcome.Recovered, ContactSituation.Effective),
                new(LateChecklistOutcome.Open, ContactSituation.Effective),
                new(LateChecklistOutcome.Open, ContactSituation.NoResponse),
                new(LateChecklistOutcome.Open, ContactSituation.NoContact),
            };

            var row = LateChecklistRules.BuildRow(null, "x", items);

            row.Late.Should().Be(4);
            row.Contacted.Should().Be(3);
            row.NoContact.Should().Be(1);
            row.Effective.Should().Be(2);
            row.NoResponse.Should().Be(1);
            row.Recovered.Should().Be(1);
            row.ContactedPct.Should().Be(75);
            row.EffectivePct.Should().Be(66.7);
            row.RecoveredPct.Should().Be(25);
        }

        [Fact]
        public void BuildRow_EmptyList_HasZeroPercentages()
        {
            var row = LateChecklistRules.BuildRow(null, "x", new List<ChecklistItemSnapshot>());
            row.ContactedPct.Should().Be(0);
            row.EffectivePct.Should().Be(0);
        }

        [Fact]
        public void IsVisible_UsesSellerOrAssignment()
        {
            var me = Guid.NewGuid();
            var scope = new LateChecklistScope(false, new HashSet<Guid> { me }, new HashSet<int> { 7 });

            LateChecklistRules.IsVisible(scope, 7, Array.Empty<Guid>()).Should().BeTrue();
            LateChecklistRules.IsVisible(scope, 8, new[] { me }).Should().BeTrue();
            LateChecklistRules.IsVisible(scope, 8, new[] { Guid.NewGuid() }).Should().BeFalse();
            LateChecklistRules.IsVisible(new LateChecklistScope(true, new HashSet<Guid>(), new HashSet<int>()), null, Array.Empty<Guid>()).Should().BeTrue();
        }

        [Fact]
        public void ValidateAssignees_RestrictsNonSuperAdmin()
        {
            var allowed = new HashSet<Guid> { Guid.NewGuid() };
            LateChecklistRules.ValidateAssignees(false, allowed, allowed).Should().BeNull();
            LateChecklistRules.ValidateAssignees(false, allowed, new[] { Guid.NewGuid() }).Should().NotBeNull();
            LateChecklistRules.ValidateAssignees(true, allowed, new[] { Guid.NewGuid() }).Should().BeNull();
        }

        [Fact]
        public void CountLateMonthsLastYear_CountsDistinctMonthsInWindow()
        {
            var now = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
            var cycles = new (DateTime OpenedAt, DateTime? ClosedAt)[]
            {
                (new DateTime(2026, 2, 5, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 3, 10, 0, 0, 0, DateTimeKind.Utc)),
                (new DateTime(2026, 3, 20, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 3, 25, 0, 0, 0, DateTimeKind.Utc)),
                (new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc), null),
            };

            // Feb, Mar (deduped), Nov, Dec = 4 months
            LateChecklistRules.CountLateMonthsLastYear(cycles, now).Should().Be(4);
        }
    }

    public class LateChecklistServiceTests
    {
        private readonly AppDbContext _db;
        private readonly LateChecklistService _service;
        private readonly User _admin, _seller1, _seller2, _outsider, _superAdmin;
        private readonly int _activeId, _late1Id, _late2Id;

        public LateChecklistServiceTests()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            _db = new AppDbContext(options, new Mock<IHttpContextAccessor>().Object);
            _service = new LateChecklistService(_db);

            _db.ContractStatuses.AddRange(
                new ContractStatusEntity { Name = "Active" },
                new ContractStatusEntity { Name = "Late1" },
                new ContractStatusEntity { Name = "Late2" });
            _db.SaveChanges();
            _activeId = _db.ContractStatuses.First(s => s.Name == "Active").Id;
            _late1Id = _db.ContractStatuses.First(s => s.Name == "Late1").Id;
            _late2Id = _db.ContractStatuses.First(s => s.Name == "Late2").Id;

            _superAdmin = NewUser("Super", 1, null, 1);
            _admin = NewUser("Gestor", 2, null, 2);
            _seller1 = NewUser("Vendedor1", 3, _admin.Id, 3);
            _seller2 = NewUser("Vendedor2", 4, _admin.Id, 3);
            _outsider = NewUser("Outro", 5, null, 3);
            _db.Users.AddRange(_superAdmin, _admin, _seller1, _seller2, _outsider);
            _db.SaveChanges();
        }

        private static User NewUser(string name, int internalId, Guid? parent, int roleId) => new()
        {
            Id = Guid.NewGuid(),
            InternalId = internalId,
            Name = name,
            Email = $"{name.ToLower()}@test.com",
            PasswordHash = "x",
            ParentUserId = parent,
            RoleId = roleId
        };

        private static ClaimsPrincipal Principal(User u) => new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new Claim("role_id", u.RoleId.ToString())
        }, "Test"));

        private Contract AddContract(string number, User? seller, int statusId)
        {
            var c = new Contract
            {
                ContractNumber = number,
                UserInternalId = seller?.InternalId,
                ContractStatusId = statusId,
                TotalAmount = 100
            };
            _db.Contracts.Add(c);
            _db.SaveChangesAsync().GetAwaiter().GetResult();
            return c;
        }

        private async Task<List<LateChecklistItemDto>> ListAsync(User u, LateChecklistQuery? q = null)
        {
            var r = await _service.GetItemsAsync(Principal(u), q ?? new LateChecklistQuery());
            r.IsSuccess.Should().BeTrue();
            return r.Value!.Items;
        }

        // ---------------------------------------------------------- status hook

        [Fact]
        public async Task Hook_NewLateContract_OpensItem_AndLogsHistory()
        {
            var c = AddContract("C1", _seller1, _late1Id);

            _db.LateChecklistItems.Single().ContractId.Should().Be(c.Id);
            _db.ContractStatusHistories.Single().ToStatusId.Should().Be(_late1Id);
        }

        [Fact]
        public async Task Hook_ActiveToLateToActive_ClosesRecovered_AndAllowsNewCycle()
        {
            var c = AddContract("C1", _seller1, _activeId);
            _db.LateChecklistItems.Should().BeEmpty();

            c.ContractStatusId = _late1Id; await _db.SaveChangesAsync();
            c.ContractStatusId = _late2Id; await _db.SaveChangesAsync();
            var item = _db.LateChecklistItems.Single();
            item.CurrentLateLevel.Should().Be("Late2");
            item.Outcome.Should().Be(LateChecklistOutcome.Open);

            c.ContractStatusId = _activeId; await _db.SaveChangesAsync();
            _db.LateChecklistItems.Single().Outcome.Should().Be(LateChecklistOutcome.Recovered);

            c.ContractStatusId = _late1Id; await _db.SaveChangesAsync();
            _db.LateChecklistItems.Count().Should().Be(2);
            _db.ContractStatusHistories.Count().Should().Be(5);
        }

        [Fact]
        public async Task Hook_DetachedUpdateAfterClear_DetectsStatusTransition()
        {
            var c = AddContract("C-DETACHED", _seller1, _late1Id);
            _db.ChangeTracker.Clear();

            c.ContractStatus = null!;
            c.ContractStatusId = _activeId;
            _db.Contracts.Update(c);
            await _db.SaveChangesAsync();

            _db.ContractStatusHistories.Where(h => h.ContractId == c.Id).Should().HaveCount(2);
            var item = _db.LateChecklistItems.Single(i => i.ContractId == c.Id);
            item.Outcome.Should().Be(LateChecklistOutcome.Recovered);
            item.ClosedAt.Should().NotBeNull();
        }

        // ---------------------------------------------------------------- scope

        [Fact]
        public async Task User_SeesOnlyOwnContracts_AndAssignedOnes()
        {
            AddContract("MINE", _seller1, _late1Id);
            AddContract("OTHER", _seller2, _late1Id);
            var assigned = AddContract("ASSIGNED", _seller2, _late1Id);

            (await ListAsync(_seller1)).Select(i => i.ContractNumber).Should().BeEquivalentTo("MINE");

            var itemId = _db.LateChecklistItems.Single(i => i.ContractId == assigned.Id).Id;
            (await _service.SetAssignmentsAsync(Principal(_admin), itemId,
                new SetLateChecklistAssignmentsRequest { UserIds = { _seller1.Id } })).IsSuccess.Should().BeTrue();

            (await ListAsync(_seller1)).Select(i => i.ContractNumber).Should().BeEquivalentTo("MINE", "ASSIGNED");
        }

        [Fact]
        public async Task Admin_SeesDirectReports_NotOutsiders_SuperAdminSeesAll()
        {
            AddContract("S1", _seller1, _late1Id);
            AddContract("S2", _seller2, _late1Id);
            AddContract("OUT", _outsider, _late1Id);

            (await ListAsync(_admin)).Select(i => i.ContractNumber).Should().BeEquivalentTo("S1", "S2");
            (await ListAsync(_superAdmin)).Should().HaveCount(3);
        }

        // -------------------------------------------------------------- attempts

        [Fact]
        public async Task AddAttempt_RecordsUserAndAffectsSituation()
        {
            AddContract("S1", _seller1, _late1Id);
            var id = _db.LateChecklistItems.Single().Id;

            var r = await _service.AddAttemptAsync(Principal(_seller1), id,
                new CreateLateChecklistAttemptRequest { Result = "NoResponse", Channel = "WhatsApp", Notes = " tentei " });

            r.IsSuccess.Should().BeTrue();
            r.Value!.Situation.Should().Be("NoResponse");
            r.Value.Attempts.Single().UserName.Should().Be("Vendedor1");
            r.Value.Attempts.Single().Notes.Should().Be("tentei");

            await _service.AddAttemptAsync(Principal(_seller1), id,
                new CreateLateChecklistAttemptRequest { Result = "Effective", Channel = "Call" });
            (await ListAsync(_seller1, new LateChecklistQuery { Situation = "Effective" })).Should().HaveCount(1);
        }

        [Fact]
        public async Task AddAttempt_InvalidInput_OrInvisibleItem_Fails()
        {
            AddContract("S2", _seller2, _late1Id);
            var id = _db.LateChecklistItems.Single().Id;

            (await _service.AddAttemptAsync(Principal(_seller1), id,
                new CreateLateChecklistAttemptRequest { Result = "Effective", Channel = "Call" }))
                .Error.Should().Be(LateChecklistError.NotFound);
            (await _service.AddAttemptAsync(Principal(_seller2), id,
                new CreateLateChecklistAttemptRequest { Result = "bogus", Channel = "Call" }))
                .Error.Should().Be(LateChecklistError.Invalid);
        }

        // ----------------------------------------------------------- assignments

        [Fact]
        public async Task SetAssignments_OnlyManagers_OnlyDirectReports_AllowsMultipleAndRemoval()
        {
            AddContract("S1", _seller1, _late1Id);
            var id = _db.LateChecklistItems.Single().Id;

            (await _service.SetAssignmentsAsync(Principal(_seller1), id, new SetLateChecklistAssignmentsRequest()))
                .Error.Should().Be(LateChecklistError.Forbidden);
            (await _service.SetAssignmentsAsync(Principal(_admin), id,
                new SetLateChecklistAssignmentsRequest { UserIds = { _outsider.Id } }))
                .Error.Should().Be(LateChecklistError.Forbidden);

            var two = await _service.SetAssignmentsAsync(Principal(_admin), id,
                new SetLateChecklistAssignmentsRequest { UserIds = { _seller1.Id, _seller2.Id } });
            two.Value!.Responsibles.Should().HaveCount(2);

            var one = await _service.SetAssignmentsAsync(Principal(_admin), id,
                new SetLateChecklistAssignmentsRequest { UserIds = { _seller2.Id } });
            one.Value!.Responsibles.Select(r => r.Name).Should().BeEquivalentTo("Vendedor2");
        }

        // ----------------------------------------------------------------- stats

        [Fact]
        public async Task Stats_AggregatesPerSeller_AndDeniesUsers()
        {
            AddContract("A", _seller1, _late1Id);
            AddContract("B", _seller1, _late1Id);
            AddContract("C", _seller2, _late1Id);
            var ids = _db.LateChecklistItems.OrderBy(i => i.Id).Select(i => i.Id).ToList();
            await _service.AddAttemptAsync(Principal(_seller1), ids[0], new CreateLateChecklistAttemptRequest { Result = "Effective", Channel = "Call" });
            await _service.AddAttemptAsync(Principal(_seller1), ids[1], new CreateLateChecklistAttemptRequest { Result = "NoResponse", Channel = "Email" });

            var r = await _service.GetStatsAsync(Principal(_admin), null, null);

            r.IsSuccess.Should().BeTrue();
            var s1 = r.Value!.Rows.Single(x => x.Name == "Vendedor1");
            s1.Late.Should().Be(2);
            s1.Effective.Should().Be(1);
            s1.NoResponse.Should().Be(1);
            r.Value.Rows.Single(x => x.Name == "Vendedor2").NoContact.Should().Be(1);
            r.Value.Total.Late.Should().Be(3);

            (await _service.GetStatsAsync(Principal(_seller1), null, null)).Error.Should().Be(LateChecklistError.Forbidden);
        }

        [Fact]
        public async Task Situation_ResetsMonthly_WhileKeepingAttemptHistory_AndCountsLastYearCycles()
        {
            var c = AddContract("HIST", _seller1, _late1Id);
            var item = _db.LateChecklistItems.Single(i => i.ContractId == c.Id);
            var lastMonth = DateTime.UtcNow.AddMonths(-1);
            item.OpenedAt = lastMonth;
            _db.LateChecklistContactAttempts.Add(new LateChecklistContactAttempt
            {
                ItemId = item.Id,
                Result = ContactResult.Effective,
                Channel = ContactChannel.Call,
                AttemptedAt = lastMonth,
                UserId = _seller1.Id,
                Notes = "mês passado"
            });
            await _db.SaveChangesAsync();

            var dto = (await ListAsync(_seller1)).Single(i => i.ContractNumber == "HIST");
            dto.Situation.Should().Be("NoContact");
            dto.Attempts.Should().HaveCount(1);
            dto.Attempts.Single().Notes.Should().Be("mês passado");
            dto.LateCountLastYear.Should().Be(1);
            dto.LateMonthsLastYear.Should().BeGreaterThanOrEqualTo(2);
        }

        [Fact]
        public async Task UserLinkFilter_SeparatesAssignedAndUnassignedItems()
        {
            AddContract("LINKED", _seller1, _late1Id);
            AddContract("ORPHAN", null, _late1Id);

            (await ListAsync(_superAdmin, new LateChecklistQuery { UserLink = "assigned" }))
                .Select(i => i.ContractNumber).Should().BeEquivalentTo("LINKED");
            (await ListAsync(_superAdmin, new LateChecklistQuery { UserLink = "unassigned" }))
                .Select(i => i.ContractNumber).Should().BeEquivalentTo("ORPHAN");
            (await ListAsync(_superAdmin, new LateChecklistQuery { UserLink = "all" }))
                .Select(i => i.ContractNumber).Should().BeEquivalentTo("LINKED", "ORPHAN");
        }
    }
}
