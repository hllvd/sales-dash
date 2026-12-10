using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using Xunit;

namespace SalesApp.IntegrationTests.Users
{
    [Collection("Users Tests")]
    public class ApprovalRequestsControllerIntegrationTests
    {
        private readonly HttpClient _client;
        private readonly UsersTestFactory _factory;

        public ApprovalRequestsControllerIntegrationTests(UsersTestFactory factory)
        {
            _factory = factory;
            _client = factory.Client;
        }

        private async Task<string> GetTokenAsync(string email, string password)
        {
            var loginResponse = await _client.PostAsJsonAsync("/api/users/login", new LoginRequest
            {
                Email = email,
                Password = password
            });
            loginResponse.EnsureSuccessStatusCode();

            var json = await loginResponse.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.GetProperty("data").GetProperty("token").GetString()!;
        }

        [Fact]
        public async Task CreateRequest_AndResolveWithApproval_ExecutesAction()
        {
            // 1. Authenticate superadmin
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");

            // 2. Register user under superadmin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var meResponse = await _client.GetAsync("/api/users/me");
            meResponse.EnsureSuccessStatusCode();
            var meResult = await meResponse.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = meResult!.Data!.Id;

            var userEmail = $"req_user_{Guid.NewGuid().ToString()[..8]}@test.com";
            var registerRes = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Requesting User",
                Email = userEmail,
                Password = "Password123!",
                ParentUserId = superAdminId
            });
            registerRes.EnsureSuccessStatusCode();

            // 3. Login as user and create request
            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createReq = new CreateApprovalRequestDto
            {
                RequestType = "RequestMatricula",
                PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}" })
            };

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", createReq);
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);

            var createResult = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            createResult.Should().NotBeNull();
            createResult!.Success.Should().BeTrue();
            createResult.Data!.Status.Should().Be("Pending");
            var requestId = createResult.Data.Id;

            // 4. Check Pending list as SuperAdmin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            pendingRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var pendingResult = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingResult!.Data.Should().Contain(r => r.Id == requestId);

            // 5. Resolve as Approved
            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Approved in test"
            });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var resolveResult = await resolveRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            resolveResult!.Data!.Status.Should().Be("Approved");
            resolveResult.Data.ApproverComment.Should().Be("Approved in test");
        }

        [Fact]
        public async Task ResolveRequest_WithRejected_SetsStatusRejected()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var createReq = new CreateApprovalRequestDto
            {
                RequestType = "RequestMatricula",
                PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}" })
            };

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", createReq);
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createResult = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createResult!.Data!.Id;

            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Rejected",
                Comment = "Not allowed"
            });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var resolveResult = await resolveRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            resolveResult!.Data!.Status.Should().Be("Rejected");
            resolveResult.Data.ApproverComment.Should().Be("Not allowed");
        }

        [Fact]
        public async Task ResolveRequest_WithLater_KeepsStatusPending()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var createReq = new CreateApprovalRequestDto
            {
                RequestType = "RequestMatricula",
                PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}" })
            };

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", createReq);
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createResult = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createResult!.Data!.Id;

            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Later",
                Comment = "Review next week"
            });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var resolveResult = await resolveRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            resolveResult!.Data!.Status.Should().Be("Pending");
            resolveResult.Data.ApproverComment.Should().Be("Review next week");
        }

        [Fact]
        public async Task ChangeParentEmail_TargetingAdmin_OnlyTargetAdminCanApprove()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            // Create Admin A and Admin B
            var adminAEmail = $"admin_target_{Guid.NewGuid().ToString()[..6]}@test.com";
            var adminBEmail = $"admin_other_{Guid.NewGuid().ToString()[..6]}@test.com";
            var userEmail = $"user_req_{Guid.NewGuid().ToString()[..6]}@test.com";

            var regAdminA = await _client.PostAsJsonAsync("/api/users/admin-register", new { Name = "Admin Target", Email = adminAEmail, Password = "Password123!", TeamName = "Team A", ClassificationLevelId = 1, Role = "manager" });
            regAdminA.EnsureSuccessStatusCode();

            var regAdminB = await _client.PostAsJsonAsync("/api/users/admin-register", new { Name = "Admin Other", Email = adminBEmail, Password = "Password123!", TeamName = "Team B", ClassificationLevelId = 1, Role = "manager" });
            regAdminB.EnsureSuccessStatusCode();

            var meResponse = await _client.GetAsync("/api/users/me");
            meResponse.EnsureSuccessStatusCode();
            var meResult = await meResponse.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = meResult!.Data!.Id;

            var regUser = await _client.PostAsJsonAsync("/api/users/register", new { Name = "Requester User", Email = userEmail, Password = "Password123!", ParentUserId = superAdminId });
            regUser.EnsureSuccessStatusCode();

            // User creates ChangeParentEmail request targeting Admin A
            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "ChangeParentEmail",
                PayloadJson = JsonSerializer.Serialize(new ChangeParentEmailPayload { NewParentEmail = adminAEmail })
            });
            createRes.EnsureSuccessStatusCode();
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Admin B (unrelated admin) should NOT see it in pending
            var adminBToken = await GetTokenAsync(adminBEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminBToken);
            var pendingResB = await _client.GetAsync("/api/approval-requests/pending");
            var pendingDataB = await pendingResB.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingDataB!.Data.Should().NotContain(r => r.Id == requestId);

            // Admin B trying to resolve should get 403 Forbidden
            var resolveResB = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto { Action = "Approved" });
            resolveResB.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            // Admin A (target parent admin) CAN see and resolve it
            var adminAToken = await GetTokenAsync(adminAEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAToken);
            var pendingResA = await _client.GetAsync("/api/approval-requests/pending");
            var pendingDataA = await pendingResA.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingDataA!.Data.Should().Contain(r => r.Id == requestId);

            var resolveResA = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto { Action = "Approved" });
            resolveResA.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        [Fact]
        public async Task FullFlow_Admin1BecomesChildOfAdmin2_GetsOwnMatricula_JoinsAdmin2Matricula()
        {
            // ── Setup: authenticate as superadmin ──────────────────────────────────
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var admin1Email = $"admin1_{tag}@test.com";
            var admin2Email = $"admin2_{tag}@test.com";
            var admin1MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}";
            var admin2MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}";

            // Register Admin1 and Admin2 as top-level admins
            var regAdmin1 = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Admin One",
                Email = admin1Email,
                Password = "Password123!",
                TeamName = $"Team1_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regAdmin1.EnsureSuccessStatusCode();

            var regAdmin2 = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Admin Two",
                Email = admin2Email,
                Password = "Password123!",
                TeamName = $"Team2_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regAdmin2.EnsureSuccessStatusCode();

            // ── Step 1: Admin1 asks to become a child of Admin2 ───────────────────
            var admin1Token = await GetTokenAsync(admin1Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);

            var changeParentRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "ChangeParentEmail",
                PayloadJson = JsonSerializer.Serialize(new ChangeParentEmailPayload { NewParentEmail = admin2Email })
            });
            changeParentRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var changeParentData = await changeParentRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var changeParentRequestId = changeParentData!.Data!.Id;
            changeParentData.Data.Status.Should().Be("Pending");

            // Admin2 can see the request in pending list
            var admin2Token = await GetTokenAsync(admin2Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin2Token);

            var pendingForAdmin2 = await _client.GetAsync("/api/approval-requests/pending");
            var pendingAdmin2Data = await pendingForAdmin2.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingAdmin2Data!.Data.Should().Contain(r => r.Id == changeParentRequestId);

            // Admin2 approves it
            var approveParentRes = await _client.PostAsJsonAsync($"/api/approval-requests/{changeParentRequestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Welcome to my team"
            });
            approveParentRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var approveParentResult = await approveParentRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            approveParentResult!.Data!.Status.Should().Be("Approved");

            // Verify Admin1 is now a child of Admin2
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);
            var admin1MeRes = await _client.GetAsync("/api/users/me");
            var admin1MeData = await admin1MeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            admin1MeData!.Data!.ParentEmail.Should().Be(admin2Email);

            // ── Step 2: Admin1 requests their own matricula ──────────────────────
            var ownMatriculaRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "AdminRequestMatricula",
                PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = admin1MatriculaNumber })
            });
            ownMatriculaRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var ownMatriculaData = await ownMatriculaRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var ownMatriculaRequestId = ownMatriculaData!.Data!.Id;
            ownMatriculaData.Data.Status.Should().Be("Pending");

            // Superadmin can see it
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var pendingForSuperAdmin = await _client.GetAsync("/api/approval-requests/pending");
            var pendingSuper = await pendingForSuperAdmin.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingSuper!.Data.Should().Contain(r => r.Id == ownMatriculaRequestId);

            // Superadmin approves it
            var approveOwnMatRes = await _client.PostAsJsonAsync($"/api/approval-requests/{ownMatriculaRequestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Matricula granted"
            });
            approveOwnMatRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Admin1 can now see the matricula in their own profile
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);
            var admin1AfterMatRes = await _client.GetAsync("/api/users/me");
            var admin1AfterMat = await admin1AfterMatRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            admin1AfterMat!.Data!.ActiveMatriculas.Should().Contain(m =>
                m.MatriculaNumber == admin1MatriculaNumber && m.IsOwner);

            // ── Step 3: Admin1 requests to be part of Admin2's matricula ─────────
            // First, Admin2 needs their own matricula so we can request it
            // Admin2 creates AdminRequestMatricula for admin2MatriculaNumber
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin2Token);
            var admin2MatReqRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "AdminRequestMatricula",
                PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = admin2MatriculaNumber })
            });
            admin2MatReqRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var admin2MatReqData = await admin2MatReqRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var admin2MatReqId = admin2MatReqData!.Data!.Id;

            // Superadmin approves Admin2's matricula
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var approveAdmin2MatRes = await _client.PostAsJsonAsync($"/api/approval-requests/{admin2MatReqId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Admin2 matricula granted"
            });
            approveAdmin2MatRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Admin1 requests to join Admin2's matricula (non-owner link)
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);
            var joinMatRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "RequestMatricula",
                PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = admin2MatriculaNumber })
            });
            joinMatRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var joinMatData = await joinMatRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var joinMatRequestId = joinMatData!.Data!.Id;
            joinMatData.Data.Status.Should().Be("Pending");

            // Admin2 (owner of that matricula) can see the request
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin2Token);
            var pendingForOwner = await _client.GetAsync("/api/approval-requests/pending");
            var pendingOwnerData = await pendingForOwner.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingOwnerData!.Data.Should().Contain(r => r.Id == joinMatRequestId);

            // Admin2 approves Admin1 joining their matricula
            var approveJoinRes = await _client.PostAsJsonAsync($"/api/approval-requests/{joinMatRequestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Welcome to my matricula"
            });
            approveJoinRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Admin1 can now see Admin2's matricula in their active matriculas list
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);
            var admin1FinalRes = await _client.GetAsync("/api/users/me");
            var admin1Final = await admin1FinalRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();

            admin1Final!.Data!.ActiveMatriculas.Should().Contain(m =>
                m.MatriculaNumber == admin2MatriculaNumber && !m.IsOwner,
                "Admin1 should have non-owner access to Admin2's matricula");

            admin1Final.Data.ActiveMatriculas.Should().Contain(m =>
                m.MatriculaNumber == admin1MatriculaNumber && m.IsOwner,
                "Admin1 should still own their own matricula");
        }

        [Fact]
        public async Task ChangeParentEmail_TargetingSuperAdmin_AdminCannotSeeOrApproveOwnRequest()
        {
            // Setup: authenticate as superadmin and create an admin
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var adminEmail = $"admin_sup_{tag}@test.com";

            var regAdmin = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Admin Requesting Super",
                Email = adminEmail,
                Password = "Password123!",
                TeamName = $"TeamSup_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regAdmin.EnsureSuccessStatusCode();

            // Admin creates a ChangeParentEmail request targeting the superadmin
            var adminToken = await GetTokenAsync(adminEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "ChangeParentEmail",
                PayloadJson = JsonSerializer.Serialize(new ChangeParentEmailPayload { NewParentEmail = "superadmin@test.com" })
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;
            createData.Data.Status.Should().Be("Pending");

            // The admin (requester) should NOT see the request in pending list
            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingData!.Data.Should().NotContain(r => r.Id == requestId,
                "Admin should not see a request targeting a superadmin in their own pending list");

            // The admin should get 403 if they try to resolve it directly
            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve",
                new ResolveApprovalDto { Action = "Approved" });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.Forbidden,
                "Admin must not be able to approve a request targeting a superadmin");

            // Superadmin CAN see and approve it
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var pendingSuper = await _client.GetAsync("/api/approval-requests/pending");
            var pendingSuperData = await pendingSuper.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingSuperData!.Data.Should().Contain(r => r.Id == requestId,
                "Superadmin should see the request");

            var approveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve",
                new ResolveApprovalDto { Action = "Approved", Comment = "Approved by superadmin" });
            approveRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var approveData = await approveRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            approveData!.Data!.Status.Should().Be("Approved");
        }

        [Fact]
        public async Task RequestAdminRole_ParentAdminOrSuperAdminCanApprove_PromotesUserToAdmin()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var parentAdminEmail = $"parentadmin_{tag}@test.com";
            var userEmail = $"userchild_{tag}@test.com";

            // Register parent admin
            var regParent = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Parent Admin",
                Email = parentAdminEmail,
                Password = "Password123!",
                TeamName = $"TeamRole_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regParent.EnsureSuccessStatusCode();

            // Get Parent Admin's user ID
            var parentAdminToken = await GetTokenAsync(parentAdminEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var parentMeRes = await _client.GetAsync("/api/users/me");
            var parentMeData = await parentMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var parentId = parentMeData!.Data!.Id;

            // Register user under parent admin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var regUser = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "User Requesting Admin",
                Email = userEmail,
                Password = "Password123!",
                ParentUserId = parentId
            });
            regUser.EnsureSuccessStatusCode();

            // User submits RequestAdminRole request
            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "RequestAdminRole",
                PayloadJson = "{}"
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Parent Admin sees the request in pending list
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingData!.Data.Should().Contain(r => r.Id == requestId);

            // Parent Admin approves it
            var approveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve",
                new ResolveApprovalDto { Action = "Approved", Comment = "Promoted to admin" });
            approveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user's role is now admin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
            var userMeRes = await _client.GetAsync("/api/users/me");
            var userMeData = await userMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            userMeData!.Data!.Role.ToLower().Should().Be("admin");

            // Subsequent RequestAdminRole request should fail because user is already admin
            var duplicateRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "RequestAdminRole",
                PayloadJson = "{}"
            });
            duplicateRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        [Fact]
        public async Task RequestClassificationLevel_ParentAdminOrSuperAdminCanApprove_AssignsUserLevel()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var parentAdminEmail = $"parentlevel_{tag}@test.com";
            var userEmail = $"userlevel_{tag}@test.com";

            // Register parent admin
            var regParent = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Parent Level Admin",
                Email = parentAdminEmail,
                Password = "Password123!",
                TeamName = $"TeamClass_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regParent.EnsureSuccessStatusCode();

            // Get Parent Admin's user ID
            var parentAdminToken = await GetTokenAsync(parentAdminEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var parentMeRes = await _client.GetAsync("/api/users/me");
            var parentMeData = await parentMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var parentId = parentMeData!.Data!.Id;

            // Register user under parent admin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var regUser = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "User Requesting Level",
                Email = userEmail,
                Password = "Password123!",
                ParentUserId = parentId
            });
            regUser.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
            var userMeRes = await _client.GetAsync("/api/users/me");
            var userMeData = await userMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var userId = userMeData!.Data!.Id;

            // User submits RequestClassificationLevel request
            var payload = JsonSerializer.Serialize(new RequestClassificationLevelPayload
            {
                LevelId = 1,
                LevelName = "Alef",
                StartDate = DateTime.UtcNow.Date
            });

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "RequestClassificationLevel",
                PayloadJson = payload
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Parent Admin sees the request in pending list
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingData!.Data.Should().Contain(r => r.Id == requestId);

            // Parent Admin approves it
            var approveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve",
                new ResolveApprovalDto { Action = "Approved", Comment = "Approved classification level" });
            approveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user's active classification is level 1
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var activeRes = await _client.GetAsync($"/api/classifications/users/{userId}/active");
            activeRes.StatusCode.Should().Be(HttpStatusCode.OK);
            var activeData = await activeRes.Content.ReadFromJsonAsync<ApiResponse<UserClassificationResponse>>();
            activeData!.Data.Should().NotBeNull();
            activeData.Data!.LevelId.Should().Be(1);
        }

        [Fact]
        public async Task AdminRequestMatricula_ParentAdminCanApprove_ReplacesPreviousOwnerWithout500Error()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var parentAdminEmail = $"parentmat_{tag}@test.com";
            var user1Email = $"oldowner_{tag}@test.com";
            var user2Email = $"newowner_{tag}@test.com";
            var matriculaNumber = $"{new Random().Next(100000, 999999)}";

            // 1. Register Parent Admin
            var regParent = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Parent Mat Admin",
                Email = parentAdminEmail,
                Password = "Password123!",
                TeamName = $"TeamMat_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regParent.EnsureSuccessStatusCode();

            var parentAdminToken = await GetTokenAsync(parentAdminEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var parentMeRes = await _client.GetAsync("/api/users/me");
            var parentMeData = await parentMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var parentId = parentMeData!.Data!.Id;

            // 2. Register User 1 (Old Owner) and User 2 (New Owner) under Parent Admin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var regU1 = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Old Owner",
                Email = user1Email,
                Password = "Password123!",
                ParentUserId = parentId,
                MatriculaNumber = matriculaNumber,
                IsMatriculaOwner = true
            });
            regU1.EnsureSuccessStatusCode();
            var u1Data = await regU1.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var user1Id = u1Data!.Data!.Id;

            var regU2 = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "New Owner",
                Email = user2Email,
                Password = "Password123!",
                ParentUserId = parentId
            });
            regU2.EnsureSuccessStatusCode();
            var u2Data = await regU2.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var user2Id = u2Data!.Data!.Id;

            var user1Token = await GetTokenAsync(user1Email, "Password123!");
            var user2Token = await GetTokenAsync(user2Email, "Password123!");

            // 4. User 2 submits AdminRequestMatricula (requesting ownership of the same matricula)
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
            var payload = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = matriculaNumber });
            var createReqRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "AdminRequestMatricula",
                PayloadJson = payload
            });
            createReqRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createReqData = await createReqRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createReqData!.Data!.Id;

            // 5. Parent Admin sees request in pending list and approves it
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingData!.Data.Should().Contain(r => r.Id == requestId);

            var approveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Transferred ownership"
            });
            approveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // 6. Verify User 2 is now owner and User 1 is no longer owner
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
            var u2MeRes = await _client.GetAsync("/api/users/me");
            u2MeRes.EnsureSuccessStatusCode();
            var u2MeData = await u2MeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            u2MeData!.Data!.MatriculaNumber.Should().Be(matriculaNumber);
            u2MeData.Data.IsMatriculaOwner.Should().BeTrue();

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);
            var u1MeRes = await _client.GetAsync("/api/users/me");
            u1MeRes.EnsureSuccessStatusCode();
            var u1MeData = await u1MeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            u1MeData!.Data!.IsMatriculaOwner.Should().BeFalse();
        }

        [Fact]
        public async Task AdminRequestMatricula_WhenRequesterAlreadyHasNonOwnerLink_ReplacesPreviousOwnerWithout500Error()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var parentAdminEmail = $"parentmat2_{tag}@test.com";
            var user1Email = $"oldowner2_{tag}@test.com";
            var user2Email = $"newowner2_{tag}@test.com";
            var matriculaNumber = $"{new Random().Next(100000, 999999)}";

            // 1. Register Parent Admin
            var regParent = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Parent Mat Admin Two",
                Email = parentAdminEmail,
                Password = "Password123!",
                TeamName = $"TeamMat2_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regParent.EnsureSuccessStatusCode();

            var parentAdminToken = await GetTokenAsync(parentAdminEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var parentMeRes = await _client.GetAsync("/api/users/me");
            var parentMeData = await parentMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var parentId = parentMeData!.Data!.Id;

            // 2. Register User 1 (Owner) and User 2 (Already linked as non-owner)
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var regU1 = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Old Owner Two",
                Email = user1Email,
                Password = "Password123!",
                ParentUserId = parentId,
                MatriculaNumber = matriculaNumber,
                IsMatriculaOwner = true
            });
            regU1.EnsureSuccessStatusCode();

            var regU2 = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "New Owner Two",
                Email = user2Email,
                Password = "Password123!",
                ParentUserId = parentId,
                MatriculaNumber = matriculaNumber,
                IsMatriculaOwner = false
            });
            regU2.EnsureSuccessStatusCode();

            var user1Token = await GetTokenAsync(user1Email, "Password123!");
            var user2Token = await GetTokenAsync(user2Email, "Password123!");

            // 3. User 2 submits AdminRequestMatricula for the same matricula
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
            var payload = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = matriculaNumber });
            var createReqRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "AdminRequestMatricula",
                PayloadJson = payload
            });
            createReqRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createReqData = await createReqRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createReqData!.Data!.Id;

            // 4. Parent Admin approves it -> must succeed without UNIQUE constraint violation
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var approveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Transferred ownership from existing link"
            });
            approveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // 5. Verify User 2 is now owner and User 1 is no longer owner
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
            var u2MeRes = await _client.GetAsync("/api/users/me");
            u2MeRes.EnsureSuccessStatusCode();
            var u2MeData = await u2MeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            u2MeData!.Data!.MatriculaNumber.Should().Be(matriculaNumber);
            u2MeData.Data.IsMatriculaOwner.Should().BeTrue();

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);
            var u1MeRes = await _client.GetAsync("/api/users/me");
            u1MeRes.EnsureSuccessStatusCode();
            var u1MeData = await u1MeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            u1MeData!.Data!.IsMatriculaOwner.Should().BeFalse();
        }

        [Fact]
        public async Task CreateTeam_WithValidInstitutionalEmail_Approved_UpdatesEmailAndPromotesToAdmin()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var tag = Guid.NewGuid().ToString()[..6];
            var parentAdminEmail = $"parent_team_{tag}@test.com";
            var userEmail = $"user_team_{tag}@test.com";
            var institutionalEmail = $"user_team_{tag}@autorizadoademicon.com.br";

            var regParent = await _client.PostAsJsonAsync("/api/users/admin-register", new
            {
                Name = "Parent Admin",
                Email = parentAdminEmail,
                Password = "Password123!",
                TeamName = $"ParentTeam_{tag}",
                ClassificationLevelId = 1,
                Role = "manager"
            });
            regParent.EnsureSuccessStatusCode();

            var parentAdminToken = await GetTokenAsync(parentAdminEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var parentMeRes = await _client.GetAsync("/api/users/me");
            var parentMeData = await parentMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var parentId = parentMeData!.Data!.Id;

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var regUser = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "User Team Requester",
                Email = userEmail,
                Password = "Password123!",
                Role = "user",
                ParentUserId = parentId
            });
            regUser.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var payload = JsonSerializer.Serialize(new CreateTeamPayload
            {
                TeamName = $"NewTeam_{tag}",
                NewEmail = institutionalEmail
            });

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "CreateTeam",
                PayloadJson = payload
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Parent Admin approves request
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", parentAdminToken);
            var approveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Promoted and team created"
            });
            approveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify user now has institutional email and role is Admin
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
            var meRes = await _client.GetAsync("/api/users/me");
            meRes.EnsureSuccessStatusCode();
            var meData = await meRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            meData!.Data!.Email.Should().Be(institutionalEmail.ToLowerInvariant());
            meData.Data.Role.ToLower().Should().Be("admin");
        }

        [Fact]
        public async Task CreateTeam_WithInvalidInstitutionalEmailDomain_ReturnsBadRequest()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var superAdminMeRes = await _client.GetAsync("/api/users/me");
            var superAdminMeData = await superAdminMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = superAdminMeData!.Data!.Id;

            var tag = Guid.NewGuid().ToString()[..6];
            var userEmail = $"user_invalid_{tag}@test.com";

            var regUser = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "User Invalid Email",
                Email = userEmail,
                Password = "Password123!",
                Role = "user",
                ParentUserId = superAdminId
            });
            regUser.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var payload = JsonSerializer.Serialize(new CreateTeamPayload
            {
                TeamName = $"InvalidEmailTeam_{tag}",
                NewEmail = $"invalid_{tag}@gmail.com"
            });

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "CreateTeam",
                PayloadJson = payload
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var errorData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            errorData!.Message.Should().Contain("@autorizadoademicon.com.br");
        }

        [Fact]
        public async Task CreateTeam_WithExistingEmail_ReturnsBadRequest()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var superAdminMeRes = await _client.GetAsync("/api/users/me");
            var superAdminMeData = await superAdminMeRes.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = superAdminMeData!.Data!.Id;

            var tag = Guid.NewGuid().ToString()[..6];
            var existingEmail = $"existing_{tag}@autorizadoademicon.com.br";
            var userEmail = $"requester_{tag}@test.com";

            // Register existing user with the email
            var regExisting = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Existing User",
                Email = existingEmail,
                Password = "Password123!",
                Role = "user",
                ParentUserId = superAdminId
            });
            regExisting.EnsureSuccessStatusCode();

            // Register requester
            var regUser = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Requester User",
                Email = userEmail,
                Password = "Password123!",
                Role = "user",
                ParentUserId = superAdminId
            });
            regUser.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var payload = JsonSerializer.Serialize(new CreateTeamPayload
            {
                TeamName = $"DuplicateEmailTeam_{tag}",
                NewEmail = existingEmail
            });

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = "CreateTeam",
                PayloadJson = payload
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var errorData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            errorData!.Message.Should().Contain("já está em uso");
        }

        private async Task<(User owner, User requester, User superior, User matriculaOwner, Contract contract, Matricula matricula)> SetupContractTransferScenarioAsync(bool superiorIsMatriculaOwner = false)
        {
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var tag = Guid.NewGuid().ToString()[..6];

            // 1. Superior
            var superior = new User
            {
                Name = $"Superior_{tag}",
                Email = $"superior_{tag}@test.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                RoleId = (int)RoleId.Admin,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Users.Add(superior);
            await context.SaveChangesAsync();

            // 2. Requester (subordinate of superior)
            var requester = new User
            {
                Name = $"Requester_{tag}",
                Email = $"requester_{tag}@test.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                RoleId = (int)RoleId.User,
                ParentUserId = superior.Id,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Users.Add(requester);

            // 3. Current contract owner
            var owner = new User
            {
                Name = $"Owner_{tag}",
                Email = $"owner_{tag}@test.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                RoleId = (int)RoleId.User,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Users.Add(owner);

            // 4. Matricula
            var matNum = $"{Random.Shared.Next(100000, 999999)}";
            var matricula = new Matricula
            {
                MatriculaNumber = matNum,
                Status = "active",
                StartDate = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Matriculas.Add(matricula);
            await context.SaveChangesAsync();

            // Matricula Owner user
            var matriculaOwner = superiorIsMatriculaOwner ? superior : new User
            {
                Name = $"MatOwner_{tag}",
                Email = $"matowner_{tag}@test.com",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Password123!"),
                RoleId = (int)RoleId.User,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            if (!superiorIsMatriculaOwner)
            {
                context.Users.Add(matriculaOwner);
                await context.SaveChangesAsync();
            }

            var userMat = new UserMatricula
            {
                UserInternalId = matriculaOwner.InternalId,
                MatriculaId = matricula.Id,
                IsOwner = true,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.UserMatriculas.Add(userMat);

            // 5. Contract
            var status = await context.ContractStatuses.FirstAsync();
            var contractNum = $"{Random.Shared.Next(1000000, 9999999)}";
            var contract = new Contract
            {
                ContractNumber = contractNum,
                UserInternalId = owner.InternalId,
                MatriculaId = matricula.Id,
                ContractStatusId = status.Id,
                TotalAmount = 50000m,
                SaleStartDate = DateTime.UtcNow,
                CustomerName = $"Customer {tag}",
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            context.Contracts.Add(contract);
            await context.SaveChangesAsync();

            return (owner, requester, superior, matriculaOwner, contract, matricula);
        }

        [Fact]
        public async Task CreateContractTransferRequest_WhenContractAssignedToOther_Succeeds()
        {
            var (owner, requester, _, _, contract, _) = await SetupContractTransferScenarioAsync();

            var token = await GetTokenAsync(requester.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var createReq = new CreateApprovalRequestDto
            {
                RequestType = ApprovalRequestType.RequestContractTransfer,
                PayloadJson = JsonSerializer.Serialize(new RequestContractTransferPayload
                {
                    ContractNumber = contract.ContractNumber
                })
            };

            var res = await _client.PostAsJsonAsync("/api/approval-requests", createReq);
            res.StatusCode.Should().Be(HttpStatusCode.Created);

            var result = await res.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            result.Should().NotBeNull();
            result!.Success.Should().BeTrue();
            result.Data!.Status.Should().Be("Pending");
            result.Data.RequestType.Should().Be(ApprovalRequestType.RequestContractTransfer);
        }

        [Fact]
        public async Task CreateContractTransferRequest_WhenDuplicatePending_Fails()
        {
            var (owner, requester, _, _, contract, _) = await SetupContractTransferScenarioAsync();

            var token = await GetTokenAsync(requester.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var createReq = new CreateApprovalRequestDto
            {
                RequestType = ApprovalRequestType.RequestContractTransfer,
                PayloadJson = JsonSerializer.Serialize(new RequestContractTransferPayload
                {
                    ContractNumber = contract.ContractNumber
                })
            };

            var firstRes = await _client.PostAsJsonAsync("/api/approval-requests", createReq);
            firstRes.StatusCode.Should().Be(HttpStatusCode.Created);

            // Second request for the same contract while first is pending
            var secondRes = await _client.PostAsJsonAsync("/api/approval-requests", createReq);
            secondRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var errorData = await secondRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            errorData!.Message.Should().ContainEquivalentOf("já existe uma solicitação de transferência pendente");
        }

        [Fact]
        public async Task ContractTransferRequest_ApprovedBySuperior_TransfersContractPreservingMatricula()
        {
            var (owner, requester, superior, _, contract, matricula) = await SetupContractTransferScenarioAsync();

            // Requester creates request
            var userToken = await GetTokenAsync(requester.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = ApprovalRequestType.RequestContractTransfer,
                PayloadJson = JsonSerializer.Serialize(new RequestContractTransferPayload
                {
                    ContractNumber = contract.ContractNumber
                })
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Superior logs in and sees pending request
            var superiorToken = await GetTokenAsync(superior.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superiorToken);

            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingData!.Data.Should().Contain(r => r.Id == requestId);

            // Superior approves request
            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Transferência autorizada"
            });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify contract transferred to requester in database
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var updatedContract = await context.Contracts.FirstAsync(c => c.Id == contract.Id);
            updatedContract.UserInternalId.Should().Be(requester.InternalId);
            updatedContract.MatriculaId.Should().Be(matricula.Id, "original matricula must be preserved");
        }

        [Fact]
        public async Task ContractTransferRequest_ApprovedByMatriculaOwner_TransfersContract()
        {
            var (owner, requester, _, matriculaOwner, contract, _) = await SetupContractTransferScenarioAsync(superiorIsMatriculaOwner: false);

            // Requester creates request
            var userToken = await GetTokenAsync(requester.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = ApprovalRequestType.RequestContractTransfer,
                PayloadJson = JsonSerializer.Serialize(new RequestContractTransferPayload
                {
                    ContractNumber = contract.ContractNumber
                })
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Matricula Owner logs in and sees pending request
            var matOwnerToken = await GetTokenAsync(matriculaOwner.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", matOwnerToken);

            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            pendingData!.Data.Should().Contain(r => r.Id == requestId);

            // Matricula Owner approves request
            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Approved",
                Comment = "Aprovado pelo dono da matricula"
            });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify contract transferred in database
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var updatedContract = await context.Contracts.FirstAsync(c => c.Id == contract.Id);
            updatedContract.UserInternalId.Should().Be(requester.InternalId);
        }

        [Fact]
        public async Task ContractTransferRequest_Deduplication_WhenSuperiorIsMatriculaOwner_AppearsOnlyOnceInPending()
        {
            // Superior is ALSO the matricula owner
            var (_, requester, superior, _, contract, _) = await SetupContractTransferScenarioAsync(superiorIsMatriculaOwner: true);

            // Requester creates request
            var userToken = await GetTokenAsync(requester.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = ApprovalRequestType.RequestContractTransfer,
                PayloadJson = JsonSerializer.Serialize(new RequestContractTransferPayload
                {
                    ContractNumber = contract.ContractNumber
                })
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Superior (who is also matricula owner) checks pending
            var superiorToken = await GetTokenAsync(superior.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superiorToken);

            var pendingRes = await _client.GetAsync("/api/approval-requests/pending");
            var pendingData = await pendingRes.Content.ReadFromJsonAsync<ApiResponse<List<ApprovalRequestResponse>>>();
            var matchingRequests = pendingData!.Data.Where(r => r.Id == requestId).ToList();

            // Deduplication requirement: must appear exactly ONCE
            matchingRequests.Should().HaveCount(1);
        }

        [Fact]
        public async Task ContractTransferRequest_RejectedBySuperior_PreservesOriginalOwner()
        {
            var (owner, requester, superior, _, contract, matricula) = await SetupContractTransferScenarioAsync();

            var userToken = await GetTokenAsync(requester.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
            {
                RequestType = ApprovalRequestType.RequestContractTransfer,
                PayloadJson = JsonSerializer.Serialize(new RequestContractTransferPayload
                {
                    ContractNumber = contract.ContractNumber
                })
            });
            createRes.StatusCode.Should().Be(HttpStatusCode.Created);
            var createData = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
            var requestId = createData!.Data!.Id;

            // Superior rejects
            var superiorToken = await GetTokenAsync(superior.Email, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superiorToken);

            var resolveRes = await _client.PostAsJsonAsync($"/api/approval-requests/{requestId}/resolve", new ResolveApprovalDto
            {
                Action = "Rejected",
                Comment = "Transferência não autorizada"
            });
            resolveRes.StatusCode.Should().Be(HttpStatusCode.OK);

            // Verify contract remains with original owner in database
            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var updatedContract = await context.Contracts.FirstAsync(c => c.Id == contract.Id);
            updatedContract.UserInternalId.Should().Be(owner.InternalId, "rejected request must preserve original owner");
            updatedContract.MatriculaId.Should().Be(matricula.Id);
        }

        [Fact]
        public async Task ResolveBatch_ApproveAll_Succeeds()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var meResponse = await _client.GetAsync("/api/users/me");
            meResponse.EnsureSuccessStatusCode();
            var meResult = await meResponse.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = meResult!.Data!.Id;

            var userEmail = $"req_batch_{Guid.NewGuid().ToString()[..8]}@test.com";
            var registerRes = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Batch Requester",
                Email = userEmail,
                Password = "Password123!",
                ParentUserId = superAdminId
            });
            registerRes.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var requestIds = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
                {
                    RequestType = "RequestMatricula",
                    PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}" })
                });
                createRes.EnsureSuccessStatusCode();
                var data = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
                requestIds.Add(data!.Data!.Id);
            }

            // Superadmin approves batch
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var batchRes = await _client.PostAsJsonAsync("/api/approval-requests/resolve-batch", new ResolveBatchApprovalDto
            {
                RequestIds = requestIds,
                Action = "Approved"
            });
            batchRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var batchResult = await batchRes.Content.ReadFromJsonAsync<ApiResponse<ResolveBatchApprovalResult>>();
            batchResult.Should().NotBeNull();
            batchResult!.Success.Should().BeTrue();
            batchResult.Data!.SuccessCount.Should().Be(4);
            batchResult.Data.FailureCount.Should().Be(0);
            batchResult.Data.Failures.Should().BeEmpty();

            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var inDb = await context.ApprovalRequests.Where(r => requestIds.Contains(r.Id)).ToListAsync();
            inDb.Should().HaveCount(4);
            inDb.Should().OnlyContain(r => r.Status == ApprovalRequestStatus.Approved);
        }

        [Fact]
        public async Task ResolveBatch_RejectAll_WithComment_Succeeds()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var meResponse = await _client.GetAsync("/api/users/me");
            meResponse.EnsureSuccessStatusCode();
            var meResult = await meResponse.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = meResult!.Data!.Id;

            var userEmail = $"req_batch_rej_{Guid.NewGuid().ToString()[..8]}@test.com";
            var registerRes = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Batch Reject Requester",
                Email = userEmail,
                Password = "Password123!",
                ParentUserId = superAdminId
            });
            registerRes.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var requestIds = new List<int>();
            for (int i = 0; i < 2; i++)
            {
                var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
                {
                    RequestType = "RequestMatricula",
                    PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}" })
                });
                createRes.EnsureSuccessStatusCode();
                var data = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
                requestIds.Add(data!.Data!.Id);
            }

            // Superadmin rejects batch
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var batchRes = await _client.PostAsJsonAsync("/api/approval-requests/resolve-batch", new ResolveBatchApprovalDto
            {
                RequestIds = requestIds,
                Action = "Rejected",
                Comment = "Rejeitado em lote no teste"
            });
            batchRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var batchResult = await batchRes.Content.ReadFromJsonAsync<ApiResponse<ResolveBatchApprovalResult>>();
            batchResult.Should().NotBeNull();
            batchResult!.Data!.SuccessCount.Should().Be(2);
            batchResult.Data.FailureCount.Should().Be(0);

            using var scope = _factory.Services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var inDb = await context.ApprovalRequests.Where(r => requestIds.Contains(r.Id)).ToListAsync();
            inDb.Should().HaveCount(2);
            inDb.Should().OnlyContain(r => r.Status == ApprovalRequestStatus.Rejected && r.ApproverComment == "Rejeitado em lote no teste");
        }

        [Fact]
        public async Task ResolveBatch_PartialFailure_ReportsFailuresAndProcessesOthers()
        {
            var superAdminToken = await GetTokenAsync("superadmin@test.com", "superadmin123");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);

            var meResponse = await _client.GetAsync("/api/users/me");
            meResponse.EnsureSuccessStatusCode();
            var meResult = await meResponse.Content.ReadFromJsonAsync<ApiResponse<UserResponse>>();
            var superAdminId = meResult!.Data!.Id;

            var userEmail = $"req_batch_part_{Guid.NewGuid().ToString()[..8]}@test.com";
            var registerRes = await _client.PostAsJsonAsync("/api/users/register", new
            {
                Name = "Batch Partial Requester",
                Email = userEmail,
                Password = "Password123!",
                ParentUserId = superAdminId
            });
            registerRes.EnsureSuccessStatusCode();

            var userToken = await GetTokenAsync(userEmail, "Password123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);

            var requestIds = new List<int>();
            for (int i = 0; i < 2; i++)
            {
                var createRes = await _client.PostAsJsonAsync("/api/approval-requests", new CreateApprovalRequestDto
                {
                    RequestType = "RequestMatricula",
                    PayloadJson = JsonSerializer.Serialize(new RequestMatriculaPayload { MatriculaNumber = $"{Random.Shared.Next(100000, 999999)}" })
                });
                createRes.EnsureSuccessStatusCode();
                var data = await createRes.Content.ReadFromJsonAsync<ApiResponse<ApprovalRequestResponse>>();
                requestIds.Add(data!.Data!.Id);
            }

            // Append invalid request ID
            requestIds.Add(999999);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", superAdminToken);
            var batchRes = await _client.PostAsJsonAsync("/api/approval-requests/resolve-batch", new ResolveBatchApprovalDto
            {
                RequestIds = requestIds,
                Action = "Approved"
            });
            batchRes.StatusCode.Should().Be(HttpStatusCode.OK);

            var batchResult = await batchRes.Content.ReadFromJsonAsync<ApiResponse<ResolveBatchApprovalResult>>();
            batchResult.Should().NotBeNull();
            batchResult!.Data!.SuccessCount.Should().Be(2);
            batchResult.Data.FailureCount.Should().Be(1);
            batchResult.Data.Failures.Should().Contain(f => f.RequestId == 999999);
        }
    }
}


