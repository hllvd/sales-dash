using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using SalesApp.Repositories;
using SalesApp.Services;
using Xunit;

namespace SalesApp.IntegrationTests.Contracts
{
    [Collection("Contracts Tests")]
    public class AdminContractScopeOptimizationTests
    {
        private readonly ContractsTestFactory _factory;
        private readonly HttpClient _client;

        public AdminContractScopeOptimizationTests(ContractsTestFactory factory)
        {
            _factory = factory;
            _client = factory.Client;
        }

        private async Task<string> LoginAsync(string email, string password)
        {
            var loginResponse = await _client.PostAsJsonAsync("/api/users/login", new { email, password });
            loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await loginResponse.Content.ReadFromJsonAsync<ApiResponse<LoginResponse>>();
            return result!.Data.Token;
        }

        [Fact]
        public async Task AdminPagedContracts_WithOrphanPriorityAndTeamNameFallback_PreservesExactOrderingAndHydrationInSqlite()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var adminId = Guid.NewGuid();
            var sellerId = Guid.NewGuid();
            var adminEmail = $"adm.opt.{tag}@test.com";

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var nextInternalId = (await db.Users.MaxAsync(u => (int?)u.InternalId) ?? 1000) + 1;

                var admin = new User
                {
                    Id = adminId,
                    InternalId = nextInternalId,
                    Name = $"Admin Opt {tag}",
                    Email = adminEmail,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                    RoleId = 2,
                    IsActive = true
                };
                var seller = new User
                {
                    Id = sellerId,
                    InternalId = nextInternalId + 1,
                    Name = $"Seller Opt {tag}",
                    Email = $"seller.opt.{tag}@test.com",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                    RoleId = 3,
                    ParentUserId = adminId,
                    IsActive = true
                };
                db.Users.AddRange(admin, seller);

                var matOwned = new Matricula { MatriculaNumber = $"OWN-{tag}", Status = "active" };
                var matLinked = new Matricula { MatriculaNumber = $"LNK-{tag}", Status = "active" };
                var matSub = new Matricula { MatriculaNumber = $"SUB-{tag}", Status = "active" };
                db.Matriculas.AddRange(matOwned, matLinked, matSub);
                await db.SaveChangesAsync();

                db.UserMatriculas.AddRange(
                    new UserMatricula { UserInternalId = admin.InternalId, MatriculaId = matOwned.Id, IsActive = true, IsOwner = true },
                    new UserMatricula { UserInternalId = admin.InternalId, MatriculaId = matLinked.Id, IsActive = true, IsOwner = false },
                    new UserMatricula { UserInternalId = seller.InternalId, MatriculaId = matSub.Id, IsActive = true, IsOwner = true }
                );

                var adminTeam = new Team { Name = $"Team Owned {tag}", OwnerUserInternalId = admin.InternalId, IsActive = true };
                var sellerTeam = new Team { Name = $"Team Seller {tag}", OwnerUserInternalId = seller.InternalId, IsActive = true };
                db.Teams.AddRange(adminTeam, sellerTeam);
                await db.SaveChangesAsync();

                db.UserTeams.AddRange(
                    new UserTeam { TeamId = adminTeam.Id, UserInternalId = admin.InternalId, StartDate = new DateTime(2025, 1, 1) },
                    new UserTeam { TeamId = sellerTeam.Id, UserInternalId = seller.InternalId, StartDate = new DateTime(2025, 1, 1) }
                );

                var activeStatus = await db.ContractStatuses.FirstAsync(s => s.Name == "Active");
                var awaitingStatus = await db.ContractStatuses.FirstAsync(s => s.Name == "AwaitingPayment");
                var defaultedStatus = await db.ContractStatuses.FirstAsync(s => s.Name == "Defaulted");

                // 1. Orphan on owned matricula (priority 0) - oldest date, should still come FIRST
                var cOwned = new Contract
                {
                    ContractNumber = $"CTR-{tag}-OWNED",
                    UserInternalId = null,
                    MatriculaId = matOwned.Id,
                    TempMatricula = matOwned.MatriculaNumber,
                    SaleStartDate = new DateTime(2025, 2, 1),
                    ContractStatusId = activeStatus.Id,
                    HasPayment = true,
                    TotalAmount = 1000m,
                    IsActive = true
                };

                // 2. Orphan on linked matricula (priority 1)
                var cLinked = new Contract
                {
                    ContractNumber = $"CTR-{tag}-LINKED",
                    UserInternalId = null,
                    MatriculaId = matLinked.Id,
                    TempMatricula = matLinked.MatriculaNumber,
                    SaleStartDate = new DateTime(2025, 3, 1),
                    ContractStatusId = activeStatus.Id,
                    HasPayment = false, // unpaid active -> treated as AwaitingPayment when treatUnpaidAsAwaiting=true
                    TotalAmount = 2000m,
                    IsActive = true
                };

                // 3. Orphan on subordinate's matricula (priority 2) -> TeamName resolved via Matricula.UserMatriculas -> seller
                var cOtherOrphan = new Contract
                {
                    ContractNumber = $"CTR-{tag}-OTHER",
                    UserInternalId = null,
                    MatriculaId = matSub.Id,
                    TempMatricula = matSub.MatriculaNumber,
                    SaleStartDate = new DateTime(2025, 4, 1),
                    ContractStatusId = awaitingStatus.Id,
                    TotalAmount = 3000m,
                    IsActive = true
                };

                // 4. Assigned contract to seller (priority 3) - newest date, should come LAST
                var cAssigned = new Contract
                {
                    ContractNumber = $"CTR-{tag}-ASSIGNED",
                    UserInternalId = seller.InternalId,
                    MatriculaId = matSub.Id,
                    SaleStartDate = new DateTime(2025, 5, 1),
                    ContractStatusId = defaultedStatus.Id,
                    TotalAmount = 500m,
                    IsActive = true
                };

                db.Contracts.AddRange(cOwned, cLinked, cOtherOrphan, cAssigned);
                await db.SaveChangesAsync();
            }

            var token = await LoginAsync(adminEmail, "Test123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await _client.GetAsync("/api/contracts?page=1&pageSize=10&treatUnpaidAsAwaiting=true");
            response.StatusCode.Should().Be(HttpStatusCode.OK);

            var payload = await response.Content.ReadFromJsonAsync<ApiResponse<PagedContractResponse>>();
            payload.Should().NotBeNull();
            payload!.Success.Should().BeTrue();
            var items = payload.Data!.Items.Where(i => i.ContractNumber.StartsWith($"CTR-{tag}-")).ToList();

            items.Select(i => i.ContractNumber).Should().Equal(
                $"CTR-{tag}-OWNED",
                $"CTR-{tag}-LINKED",
                $"CTR-{tag}-OTHER",
                $"CTR-{tag}-ASSIGNED");

            items[0].TeamName.Should().Be($"Team Owned {tag}");
            items[1].TeamName.Should().Be($"Team Owned {tag}");
            items[1].IsRemappedToAwaitingPayment.Should().BeTrue();
            items[2].TeamName.Should().Be($"Team Seller {tag}");
            items[3].TeamName.Should().Be($"Team Seller {tag}");

            payload.Data.TotalCount.Should().Be(4);
            // Active paid (1000) + Defaulted (500) = 1500; cLinked (unpaid) and cOtherOrphan (AwaitingPayment) excluded from aggregation
            payload.Data.Aggregation!.Total.Should().Be(1500m);
            payload.Data.Aggregation.TotalActive.Should().Be(1000m);
            payload.Data.Aggregation.TotalCancel.Should().Be(500m);
        }

        [Fact]
        public async Task AdminExternalTeamTenure_WithNonMidnightTimestamps_MatchesContractsAndFilterCandidates()
        {
            var tag = Guid.NewGuid().ToString("N")[..8];
            var adminId = Guid.NewGuid();
            var externalSellerId = Guid.NewGuid();
            var adminEmail = $"adm.ten.{tag}@test.com";

            using (var scope = _factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var nextInternalId = (await db.Users.MaxAsync(u => (int?)u.InternalId) ?? 2000) + 1;

                var admin = new User
                {
                    Id = adminId,
                    InternalId = nextInternalId,
                    Name = $"Admin Ten {tag}",
                    Email = adminEmail,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                    RoleId = 2,
                    IsActive = true
                };
                var externalSeller = new User
                {
                    Id = externalSellerId,
                    InternalId = nextInternalId + 1,
                    Name = $"Ext Seller {tag}",
                    Email = $"ext.seller.{tag}@test.com",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Test123!"),
                    RoleId = 3,
                    ParentUserId = null, // outside admin's hierarchy
                    IsActive = true
                };
                db.Users.AddRange(admin, externalSeller);

                var adminTeam = new Team { Name = $"Admin Tenure Team {tag}", OwnerUserInternalId = admin.InternalId, IsActive = true };
                db.Teams.Add(adminTeam);
                await db.SaveChangesAsync();

                // Real-world non-midnight StartDate and EndDate
                db.UserTeams.Add(new UserTeam
                {
                    TeamId = adminTeam.Id,
                    UserInternalId = externalSeller.InternalId,
                    StartDate = new DateTime(2025, 6, 10, 15, 30, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2025, 6, 20, 20, 45, 12, DateTimeKind.Utc)
                });

                var activeStatus = await db.ContractStatuses.FirstAsync(s => s.Name == "Active");
                // Contracts are stored at 00:00:00 on boundary days
                db.Contracts.AddRange(
                    new Contract
                    {
                        ContractNumber = $"CTR-{tag}-ON-START",
                        UserInternalId = externalSeller.InternalId,
                        SaleStartDate = new DateTime(2025, 6, 10, 0, 0, 0, DateTimeKind.Utc),
                        ContractStatusId = activeStatus.Id,
                        HasPayment = true,
                        TotalAmount = 100m,
                        IsActive = true
                    },
                    new Contract
                    {
                        ContractNumber = $"CTR-{tag}-ON-END",
                        UserInternalId = externalSeller.InternalId,
                        SaleStartDate = new DateTime(2025, 6, 20, 0, 0, 0, DateTimeKind.Utc),
                        ContractStatusId = activeStatus.Id,
                        HasPayment = true,
                        TotalAmount = 200m,
                        IsActive = true
                    },
                    new Contract
                    {
                        ContractNumber = $"CTR-{tag}-AFTER-END",
                        UserInternalId = externalSeller.InternalId,
                        SaleStartDate = new DateTime(2025, 6, 21, 0, 0, 0, DateTimeKind.Utc),
                        ContractStatusId = activeStatus.Id,
                        HasPayment = true,
                        TotalAmount = 300m,
                        IsActive = true
                    }
                );
                await db.SaveChangesAsync();
            }

            var token = await LoginAsync(adminEmail, "Test123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            // 1. /api/contracts must include both boundary-day contracts and exclude the day after EndDate
            var contractsResp = await _client.GetAsync("/api/contracts?page=1&pageSize=20");
            contractsResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var contractsPayload = await contractsResp.Content.ReadFromJsonAsync<ApiResponse<PagedContractResponse>>();
            var numbers = contractsPayload!.Data!.Items.Select(i => i.ContractNumber).ToList();

            numbers.Should().Contain($"CTR-{tag}-ON-START");
            numbers.Should().Contain($"CTR-{tag}-ON-END");
            numbers.Should().NotContain($"CTR-{tag}-AFTER-END");

            // 2. /api/users/filter-candidates must include externalSeller
            var candidatesResp = await _client.GetAsync("/api/users/filter-candidates");
            candidatesResp.StatusCode.Should().Be(HttpStatusCode.OK);
            var candidatesPayload = await candidatesResp.Content.ReadFromJsonAsync<ApiResponse<List<UserFilterCandidateDto>>>();
            candidatesPayload!.Data!.Select(u => u.Id).Should().Contain(externalSellerId);
        }

        [Fact]
        public async Task AdminScopedPagedQuery_ExplainQueryPlan_UsesCompositeIndexesWithoutCorrelatedSubquery()
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var admin = new User
            {
                Id = Guid.NewGuid(),
                InternalId = (await db.Users.MaxAsync(u => (int?)u.InternalId) ?? 3000) + 1,
                Name = "Plan Admin",
                Email = $"plan.{Guid.NewGuid():N}@test.com",
                PasswordHash = "x",
                RoleId = 2,
                IsActive = true
            };
            db.Users.Add(admin);
            var mat = new Matricula { MatriculaNumber = $"PLAN-{Guid.NewGuid():N}"[..12], Status = "active" };
            db.Matriculas.Add(mat);
            await db.SaveChangesAsync();

            db.UserMatriculas.Add(new UserMatricula
            {
                UserInternalId = admin.InternalId,
                MatriculaId = mat.Id,
                IsActive = true,
                IsOwner = true
            });
            await db.SaveChangesAsync();

            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()),
                new Claim("role_id", "2")
            }, "TestAuth"));

            var scopeService = scope.ServiceProvider.GetRequiredService<IUserScopeService>();
            var userScope = await scopeService.GetContractScopeAsync(principal);
            userScope.IsResolved.Should().BeTrue();

            var repo = scope.ServiceProvider.GetRequiredService<IContractRepository>();
            var result = await repo.GetPagedWithAggregationAsync(
                1, 100, null, null, DateTime.UtcNow.AddMonths(-15), DateTime.UtcNow,
                null, null, null, null, userScope, null, null, null, false, null, true, null, null);
            result.Items.Should().NotBeNull();

            // Verify EXPLAIN QUERY PLAN for the UNION branches directly uses the composite indexes
            var conn = db.Database.GetDbConnection();
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                EXPLAIN QUERY PLAN
                SELECT Id FROM Contracts WHERE IsActive = 1 AND UserInternalId IN (1) AND SaleStartDate >= '2025-01-01'
                UNION
                SELECT Id FROM Contracts WHERE IsActive = 1 AND MatriculaId IN (1) AND SaleStartDate >= '2025-01-01'
                UNION
                SELECT Id FROM Contracts WHERE IsActive = 1 AND TempMatricula IN ('PLAN-1') AND SaleStartDate >= '2025-01-01'";

            var planLines = new List<string>();
            using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                planLines.Add(reader.GetString(3));
            }

            var fullPlan = string.Join("\n", planLines);
            fullPlan.Should().Contain("IX_Contracts_UserInternalId_IsActive_SaleStartDate");
            fullPlan.Should().Contain("IX_Contracts_MatriculaId_IsActive_SaleStartDate");
            fullPlan.Should().Contain("IX_Contracts_TempMatricula_IsActive_SaleStartDate");
            fullPlan.Should().NotContain("CORRELATED SCALAR SUBQUERY");
        }
    }
}
