using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;
using SalesApp.Data;
using SalesApp.Models;
using SalesApp.Repositories;
using SalesApp.Services;
using Xunit;

namespace SalesApp.Tests.Services
{
    public class ImportPreserveExistingAssignmentTests
    {
        private readonly AppDbContext _context;
        private readonly Mock<IContractRepository> _mockContractRepository;
        private readonly Mock<IGroupRepository> _mockGroupRepository;
        private readonly Mock<IUserRepository> _mockUserRepository;
        private readonly Mock<IRoleRepository> _mockRoleRepository;
        private readonly Mock<IUserMatriculaRepository> _mockUserMatriculaRepository;
        private readonly Mock<IMatriculaRepository> _mockMatriculaRepository;
        private readonly Mock<IEmailService> _mockEmailService;
        private readonly Mock<IContractMetadataRepository> _mockMetadataRepository;
        private readonly Mock<IPVRepository> _mockPvRepository;
        private readonly Mock<IContractStatusMapper> _mockStatusMapper;
        private readonly Mock<IContractStatusService> _mockStatusService;
        private readonly Mock<IImportErrorService> _mockErrorService;
        private readonly Mock<IPendingClaimService> _mockPendingClaimService;
        private readonly ImportExecutionService _service;

        private readonly Dictionary<string, string> _dashboardMappings = new()
        {
            { "Contrato", "ContractNumber" },
            { "Matricula", "MatriculaNumber" },
            { "Crédito Venda", "TotalAmount" },
            { "Dt Venda", "SaleStartDate" },
            { "Situação Cobrança", "Status" },
            { "Grupo", "GroupId" },
            { "Consorciado", "CustomerName" },
            { "NumCota", "Quota" },
            { "UserEmail", "UserEmail" }
        };

        public ImportPreserveExistingAssignmentTests()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            _context = new AppDbContext(options, new Mock<IHttpContextAccessor>().Object);

            _mockContractRepository = new Mock<IContractRepository>();
            _mockGroupRepository = new Mock<IGroupRepository>();
            _mockUserRepository = new Mock<IUserRepository>();
            _mockRoleRepository = new Mock<IRoleRepository>();
            _mockUserMatriculaRepository = new Mock<IUserMatriculaRepository>();
            _mockMatriculaRepository = new Mock<IMatriculaRepository>();
            _mockEmailService = new Mock<IEmailService>();
            _mockMetadataRepository = new Mock<IContractMetadataRepository>();
            _mockPvRepository = new Mock<IPVRepository>();
            _mockStatusMapper = new Mock<IContractStatusMapper>();
            _mockStatusService = new Mock<IContractStatusService>();
            _mockErrorService = new Mock<IImportErrorService>();
            _mockPendingClaimService = new Mock<IPendingClaimService>();

            _mockStatusService.Setup(s => s.GetStatusIdByNameAsync(It.IsAny<string>())).ReturnsAsync(1);
            _mockStatusMapper.Setup(m => m.MapStatus(It.IsAny<string>())).Returns("Active");
            _mockGroupRepository.Setup(g => g.GetByNameAsync(It.IsAny<string>()))
                .ReturnsAsync(new Group { Id = 1, Name = "12209", IsActive = true });

            _service = new ImportExecutionService(
                _mockContractRepository.Object,
                _mockGroupRepository.Object,
                _mockUserRepository.Object,
                _mockRoleRepository.Object,
                _mockUserMatriculaRepository.Object,
                _mockMatriculaRepository.Object,
                _mockEmailService.Object,
                _context,
                _mockMetadataRepository.Object,
                _mockPvRepository.Object,
                _mockStatusMapper.Object,
                _mockStatusService.Object,
                _mockErrorService.Object,
                _mockPendingClaimService.Object
            );
        }

        [Fact]
        public async Task ExecuteContractDashboardImportAsync_WhenContractAlreadyAssigned_AndRowHasCustomerMatchingUserEmail_ShouldPreserveExistingUser()
        {
            // Arrange: Contract 1100944281 was reassigned to Paulo (InternalId = 20),
            // while the customer Miguel (InternalId = 10) is also a system user whose email appears in the sheet.
            var existingContract = new Contract
            {
                Id = 1,
                ContractNumber = "1100944281",
                UserInternalId = 20, // Paulo Henrique Medeiros
                CustomerName = "Miguel Carvalho de Souza Fernandes Pereira",
                TotalAmount = 250000m,
                IsActive = true
            };

            var miguelUser = new User
            {
                Id = Guid.NewGuid(),
                InternalId = 10,
                Name = "Miguel Carvalho de Souza Fernandes Pereira",
                Email = "miguel@test.com",
                IsActive = true
            };

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract> { existingContract });
            _mockUserRepository.Setup(r => r.GetByEmailAsync("miguel@test.com"))
                .ReturnsAsync(miguelUser);
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(new Matricula { Id = 5, MatriculaNumber = "8338", Status = "active" });

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "1100944281" },
                    { "Matricula", "8338" },
                    { "Crédito Venda", "250000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Situação Cobrança", "Ativa" },
                    { "Grupo", "12209" },
                    { "Consorciado", "Miguel Carvalho de Souza Fernandes Pereira" },
                    { "NumCota", "1986" },
                    { "UserEmail", "miguel@test.com" }
                }
            };

            // Act
            var result = await _service.ExecuteContractDashboardImportAsync("upload-1", 1, rows, _dashboardMappings);

            // Assert
            result.ProcessedRows.Should().Be(1);
            existingContract.UserInternalId.Should().Be(20);
        }

        [Fact]
        public async Task ExecuteContractDashboardImportAsync_WhenContractExistsWithNullUser_ShouldKeepUserNull()
        {
            // Arrange
            var existingContract = new Contract
            {
                Id = 2,
                ContractNumber = "9990001",
                UserInternalId = null,
                TotalAmount = 100000m,
                IsActive = true
            };

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract> { existingContract });
            _mockUserRepository.Setup(r => r.GetByEmailAsync("someone@test.com"))
                .ReturnsAsync(new User { Id = Guid.NewGuid(), InternalId = 10, Email = "someone@test.com", IsActive = true });
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(new Matricula { Id = 5, MatriculaNumber = "8338", Status = "active" });

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "9990001" },
                    { "Matricula", "8338" },
                    { "Crédito Venda", "100000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Situação Cobrança", "Ativa" },
                    { "Grupo", "12209" },
                    { "Consorciado", "Cliente Teste" },
                    { "NumCota", "10" },
                    { "UserEmail", "someone@test.com" }
                }
            };

            // Act
            var result = await _service.ExecuteContractDashboardImportAsync("upload-2", 2, rows, _dashboardMappings);

            // Assert
            result.ProcessedRows.Should().Be(1);
            existingContract.UserInternalId.Should().BeNull();
        }

        [Fact]
        public async Task ExecuteContractImportAsync_WhenAllowOverwriteFalse_ShouldNotOverwriteExistingUserOrFallbackToMatriculaOwner()
        {
            // Arrange
            var existingContract = new Contract
            {
                Id = 3,
                ContractNumber = "1100944281",
                UserInternalId = 20, // Assigned to Paulo
                TotalAmount = 250000m,
                IsActive = true
            };

            var matriculaOwner = new User
            {
                Id = Guid.NewGuid(),
                InternalId = 99,
                Email = "owner@test.com",
                IsActive = true
            };

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract> { existingContract });
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(new Matricula { Id = 5, MatriculaNumber = "8338", Status = "active" });
            _mockUserMatriculaRepository.Setup(r => r.GetOwnerByMatriculaIdAsync(5))
                .ReturnsAsync(new UserMatricula { MatriculaId = 5, UserInternalId = 99, User = matriculaOwner, IsOwner = true, IsActive = true });

            var mappings = new Dictionary<string, string>
            {
                { "Contrato", "ContractNumber" },
                { "Matricula", "MatriculaNumber" },
                { "TotalAmount", "TotalAmount" },
                { "Dt Venda", "SaleStartDate" },
                { "Grupo", "GroupId" }
            };

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "1100944281" },
                    { "Matricula", "8338" },
                    { "TotalAmount", "250000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Grupo", "12209" }
                }
            };

            // Act
            var result = await _service.ExecuteContractImportAsync(
                "upload-3", 3, rows, mappings, "YYYY-MM-DD", allowOverwriteExistingUser: false);

            // Assert
            result.ProcessedRows.Should().Be(1);
            existingContract.UserInternalId.Should().Be(20);
        }

        [Fact]
        public async Task ExecuteContractImportAsync_WhenAllowOverwriteTrue_ForWizard_ShouldUpdateExistingUser()
        {
            // Arrange
            var existingContract = new Contract
            {
                Id = 4,
                ContractNumber = "1100944281",
                UserInternalId = 20,
                TotalAmount = 250000m,
                IsActive = true
            };

            var newUser = new User
            {
                Id = Guid.NewGuid(),
                InternalId = 30,
                Email = "newuser@test.com",
                IsActive = true
            };

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract> { existingContract });
            _mockUserRepository.Setup(r => r.GetByEmailAsync("newuser@test.com"))
                .ReturnsAsync(newUser);
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(new Matricula { Id = 5, MatriculaNumber = "8338", Status = "active" });

            var mappings = new Dictionary<string, string>
            {
                { "Contrato", "ContractNumber" },
                { "Matricula", "MatriculaNumber" },
                { "TotalAmount", "TotalAmount" },
                { "Dt Venda", "SaleStartDate" },
                { "Grupo", "GroupId" },
                { "UserEmail", "UserEmail" }
            };

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "1100944281" },
                    { "Matricula", "8338" },
                    { "TotalAmount", "250000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Grupo", "12209" },
                    { "UserEmail", "newuser@test.com" }
                }
            };

            // Act
            var result = await _service.ExecuteContractImportAsync(
                "upload-4", 4, rows, mappings, "YYYY-MM-DD", allowOverwriteExistingUser: true);

            // Assert
            result.ProcessedRows.Should().Be(1);
            existingContract.UserInternalId.Should().Be(30);
        }

        [Fact]
        public async Task ExecuteContractDashboardImportAsync_WithPendingClaim_ShouldNotOverwriteAlreadyAssignedContract()
        {
            // Arrange
            var existingContract = new Contract
            {
                Id = 5,
                ContractNumber = "1100944281",
                UserInternalId = 20,
                TotalAmount = 250000m,
                IsActive = true
            };

            _context.PendingContractClaims.Add(new PendingContractClaim
            {
                ContractNumber = "1100944281",
                UserInternalId = 99,
                MatriculaId = 5,
                IsResolved = false
            });
            await _context.SaveChangesAsync();

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract> { existingContract });
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(new Matricula { Id = 5, MatriculaNumber = "8338", Status = "active" });

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "1100944281" },
                    { "Matricula", "8338" },
                    { "Crédito Venda", "250000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Situação Cobrança", "Ativa" },
                    { "Grupo", "12209" },
                    { "Consorciado", "Miguel" },
                    { "NumCota", "1986" }
                }
            };

            // Act
            await _service.ExecuteContractDashboardImportAsync("upload-5", 5, rows, _dashboardMappings);

            // Assert
            existingContract.UserInternalId.Should().Be(20);
        }

        [Fact]
        public async Task ExecuteContractDashboardImportAsync_WithPendingClaim_WhenContractUserIsNull_ShouldAssignClaimUser()
        {
            // Arrange
            var existingContract = new Contract
            {
                Id = 6,
                ContractNumber = "1100944282",
                UserInternalId = null,
                TotalAmount = 250000m,
                IsActive = true
            };

            _context.PendingContractClaims.Add(new PendingContractClaim
            {
                ContractNumber = "1100944282",
                UserInternalId = 99,
                MatriculaId = 5,
                IsResolved = false
            });
            await _context.SaveChangesAsync();

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract> { existingContract });
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(new Matricula { Id = 5, MatriculaNumber = "8338", Status = "active" });

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "1100944282" },
                    { "Matricula", "8338" },
                    { "Crédito Venda", "250000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Situação Cobrança", "Ativa" },
                    { "Grupo", "12209" },
                    { "Consorciado", "Cliente" },
                    { "NumCota", "1987" }
                }
            };

            // Act
            await _service.ExecuteContractDashboardImportAsync("upload-6", 6, rows, _dashboardMappings);

            // Assert
            existingContract.UserInternalId.Should().Be(99);
        }

        [Fact]
        public async Task ExecuteContractDashboardImportAsync_WithPendingClaim_WhenNewContractHasMatriculaOwner_ShouldAssignClaimUser()
        {
            // Arrange
            var matricula = new Matricula
            {
                Id = 5,
                MatriculaNumber = "8338",
                Status = "active",
                UserMatriculas = new List<UserMatricula>
                {
                    new()
                    {
                        UserInternalId = 20,
                        IsOwner = true,
                        IsActive = true
                    }
                }
            };

            _context.PendingContractClaims.Add(new PendingContractClaim
            {
                ContractNumber = "1100944283",
                UserInternalId = 99,
                MatriculaId = 5,
                IsResolved = false
            });
            await _context.SaveChangesAsync();

            _mockContractRepository.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync(new List<Contract>());
            _mockMatriculaRepository.Setup(r => r.GetByMatriculaNumberAsync("8338"))
                .ReturnsAsync(matricula);

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    { "Contrato", "1100944283" },
                    { "Matricula", "8338" },
                    { "Crédito Venda", "250000" },
                    { "Dt Venda", "2026-10-07" },
                    { "Situação Cobrança", "Ativa" },
                    { "Grupo", "12209" },
                    { "Consorciado", "Cliente Novo" },
                    { "NumCota", "1988" }
                }
            };

            // Act
            var result = await _service.ExecuteContractDashboardImportAsync("upload-7", 7, rows, _dashboardMappings);

            // Assert
            result.CreatedContracts.Should().ContainSingle(c => c.ContractNumber == "1100944283");
            result.CreatedContracts.Single(c => c.ContractNumber == "1100944283").UserInternalId.Should().Be(99);
        }
    }
}
