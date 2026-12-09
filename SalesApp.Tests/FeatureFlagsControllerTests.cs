using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using SalesApp.Controllers;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using Xunit;

namespace SalesApp.Tests
{
    public class FeatureFlagsControllerTests
    {
        private readonly AppDbContext _context;
        private readonly FeatureFlagsController _controller;

        public FeatureFlagsControllerTests()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            _context = new AppDbContext(options, new Mock<IHttpContextAccessor>().Object);
            _controller = new FeatureFlagsController(_context);

            SetupUser("superadmin@salesapp.com");
        }

        private void SetupUser(string email, string? permission = null)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Email, email),
            };

            if (!string.IsNullOrEmpty(permission))
            {
                claims.Add(new Claim("perm", permission));
            }

            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);

            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            };
        }

        [Fact]
        public async Task GetEffectiveFlags_ReturnsEmptyDictionary_WhenNoFlagsSeeded()
        {
            SetupUser("user@example.com");

            var result = await _controller.GetEffectiveFlags();

            var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var payload = ok.Value.Should().BeOfType<ApiResponse<Dictionary<string, bool>>>().Subject;
            payload.Success.Should().BeTrue();
            payload.Data.Should().BeEmpty();
        }

        [Fact]
        public async Task GetEffectiveFlags_ReturnsFlagsMap_ForAuthenticatedUser()
        {
            _context.FeatureFlags.AddRange(
                new FeatureFlag { Key = "import_wizard", Name = "Assistente", IsEnabled = false },
                new FeatureFlag { Key = "create_contract", Name = "Criar Contrato", IsEnabled = true }
            );
            await _context.SaveChangesAsync();

            SetupUser("user@example.com");

            var result = await _controller.GetEffectiveFlags();

            var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var payload = ok.Value.Should().BeOfType<ApiResponse<Dictionary<string, bool>>>().Subject;
            payload.Success.Should().BeTrue();
            payload.Data.Should().ContainKey("import_wizard").WhoseValue.Should().BeFalse();
            payload.Data.Should().ContainKey("create_contract").WhoseValue.Should().BeTrue();
        }

        [Fact]
        public async Task AdminEndpoints_ReturnForbid_ForNonSuperAdmin()
        {
            SetupUser("admin@example.com");

            (await _controller.GetAllAdmin()).Result.Should().BeOfType<ForbidResult>();
            (await _controller.Create(new CreateFeatureFlagRequest { Key = "test_flag", Name = "Test" })).Result.Should().BeOfType<ForbidResult>();
            (await _controller.Update(1, new UpdateFeatureFlagRequest { Name = "Updated" })).Result.Should().BeOfType<ForbidResult>();
            (await _controller.Toggle(1)).Result.Should().BeOfType<ForbidResult>();
            (await _controller.Delete(1)).Result.Should().BeOfType<ForbidResult>();
        }

        [Fact]
        public async Task Create_CreatesFlag_AndRejectsDuplicateKey()
        {
            var createResult = await _controller.Create(new CreateFeatureFlagRequest
            {
                Key = "import_wizard",
                Name = "Assistente de Importação",
                Description = "Controla rota import-wizard",
                IsEnabled = false
            });

            var created = createResult.Result.Should().BeOfType<ObjectResult>().Subject;
            created.StatusCode.Should().Be(201);
            var payload = created.Value.Should().BeOfType<ApiResponse<FeatureFlagDto>>().Subject;
            payload.Success.Should().BeTrue();
            payload.Data!.Key.Should().Be("import_wizard");
            payload.Data.IsEnabled.Should().BeFalse();

            var dupResult = await _controller.Create(new CreateFeatureFlagRequest
            {
                Key = "import_wizard",
                Name = "Duplicada",
                IsEnabled = true
            });

            dupResult.Result.Should().BeOfType<ConflictObjectResult>();
        }

        [Fact]
        public async Task Update_UpdatesFlagFields()
        {
            var flag = new FeatureFlag { Key = "create_contract", Name = "Old", IsEnabled = false };
            _context.FeatureFlags.Add(flag);
            await _context.SaveChangesAsync();

            var result = await _controller.Update(flag.Id, new UpdateFeatureFlagRequest
            {
                Name = "Criar Contrato",
                Description = "Nova descrição",
                IsEnabled = true
            });

            var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
            var payload = ok.Value.Should().BeOfType<ApiResponse<FeatureFlagDto>>().Subject;
            payload.Data!.Name.Should().Be("Criar Contrato");
            payload.Data.Description.Should().Be("Nova descrição");
            payload.Data.IsEnabled.Should().BeTrue();
        }

        [Fact]
        public async Task Toggle_FlipsIsEnabledState()
        {
            var flag = new FeatureFlag { Key = "import_wizard", Name = "Import Wizard", IsEnabled = false };
            _context.FeatureFlags.Add(flag);
            await _context.SaveChangesAsync();

            var firstToggle = await _controller.Toggle(flag.Id);
            var ok1 = firstToggle.Result.Should().BeOfType<OkObjectResult>().Subject;
            ok1.Value.As<ApiResponse<FeatureFlagDto>>().Data!.IsEnabled.Should().BeTrue();

            var secondToggle = await _controller.Toggle(flag.Id);
            var ok2 = secondToggle.Result.Should().BeOfType<OkObjectResult>().Subject;
            ok2.Value.As<ApiResponse<FeatureFlagDto>>().Data!.IsEnabled.Should().BeFalse();
        }

        [Fact]
        public async Task Delete_RemovesFlagFromDatabase()
        {
            var flag = new FeatureFlag { Key = "temp_flag", Name = "Temp", IsEnabled = true };
            _context.FeatureFlags.Add(flag);
            await _context.SaveChangesAsync();

            var result = await _controller.Delete(flag.Id);

            result.Result.Should().BeOfType<OkObjectResult>();
            (await _context.FeatureFlags.FindAsync(flag.Id)).Should().BeNull();
        }
    }
}
