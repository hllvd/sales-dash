using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Moq;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using SalesApp.Repositories;
using SalesApp.Services;
using Xunit;

namespace SalesApp.Tests
{
    public class CustomerDataAndImportTests
    {
        private const string TestHexKey = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        private static CustomerDataProtector CreateProtector(string? hexKey = TestHexKey)
        {
            var dict = new Dictionary<string, string?>();
            if (hexKey != null) dict["CUSTOMER_ENCRYPTION_KEY"] = hexKey;
            var config = new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
            var dp = DataProtectionProvider.Create("SalesApp.Tests");
            return new CustomerDataProtector(config, dp);
        }

        [Fact]
        public void Protector_RoundTripsSensitiveFields_WithDistinctCiphertexts()
        {
            var protector = CreateProtector();
            var c1 = protector.Protect("123.456.789-00");
            var c2 = protector.Protect("123.456.789-00");

            c1.Should().NotBeNullOrWhiteSpace();
            c1.Should().StartWith("v1:");
            c1.Should().NotBe(c2);
            c1.Should().NotContain("123.456.789-00");
            protector.Unprotect(c1).Should().Be("123.456.789-00");
            protector.Unprotect(c2).Should().Be("123.456.789-00");
        }

        [Fact]
        public void Protector_HandlesNullEmptyAndCorruptedGracefully()
        {
            var protector = CreateProtector();
            protector.Protect(null).Should().BeNull();
            protector.Protect("   ").Should().BeNull();
            protector.Unprotect(null).Should().BeNull();
            protector.Unprotect("v1:invalid:payload").Should().BeNull();
        }

        [Fact]
        public void FormatPhoneWithDdd_FormatsCleanly()
        {
            CustomerDataProtector.FormatPhoneWithDdd("11", "99999-8888").Should().Be("(11) 99999-8888");
            CustomerDataProtector.FormatPhoneWithDdd("", "99999-8888").Should().Be("99999-8888");
            CustomerDataProtector.FormatPhoneWithDdd("11", "").Should().BeNull();
        }

        [Fact]
        public async Task ConsultorImport_SavesEncryptedCustomerAndBillingFields_AndRespectsOptionalFields()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
            var db = new AppDbContext(options, new Mock<IHttpContextAccessor>().Object);
            db.ContractStatuses.AddRange(
                new ContractStatusEntity { Name = "Active" },
                new ContractStatusEntity { Name = "Late1" });
            await db.SaveChangesAsync();

            var protector = CreateProtector();
            var statusMapper = new Mock<IContractStatusMapper>();
            statusMapper.Setup(m => m.MapStatus("Atrasado 1")).Returns("Late1");
            statusMapper.Setup(m => m.MapStatus("Normal")).Returns("Active");
            var statusService = new ContractStatusService(db);
            var contractRepo = new Mock<IContractRepository>();
            contractRepo.Setup(r => r.GetByContractNumbersAsync(It.IsAny<List<string>>()))
                .ReturnsAsync((List<string> nums) => db.Contracts.Where(c => nums.Contains(c.ContractNumber)).ToList());
            contractRepo.Setup(r => r.CreateBatchAsync(It.IsAny<List<Contract>>()))
                .Callback<List<Contract>>(list => { db.Contracts.AddRange(list); db.SaveChangesAsync().GetAwaiter().GetResult(); })
                .ReturnsAsync((List<Contract> list) => list);

            var groupRepo = new Mock<IGroupRepository>();
            var testGroup = new Group { Id = 1, Name = "5001", IsActive = true };
            groupRepo.Setup(r => r.GetByNameAsync("5001")).ReturnsAsync(testGroup);
            groupRepo.Setup(r => r.GetAllAsync(false)).ReturnsAsync(new List<Group> { testGroup });
            var userRepo = new Mock<IUserRepository>();
            var roleRepo = new Mock<IRoleRepository>();
            var userMatRepo = new Mock<IUserMatriculaRepository>();
            var matRepo = new Mock<IMatriculaRepository>();
            var emailSvc = new Mock<IEmailService>();
            var metaRepo = new Mock<IContractMetadataRepository>();
            var pvRepo = new Mock<IPVRepository>();
            var errSvc = new Mock<IImportErrorService>();
            var claimSvc = new Mock<IPendingClaimService>();

            var svc = new ImportExecutionService(
                contractRepo.Object, groupRepo.Object, userRepo.Object, roleRepo.Object,
                userMatRepo.Object, matRepo.Object, emailSvc.Object, db, metaRepo.Object,
                pvRepo.Object, statusMapper.Object, statusService, errSvc.Object, claimSvc.Object, protector);

            var mappings = new Dictionary<string, string>
            {
                ["Nº Contrato"] = "ContractNumber",
                ["Grupo"] = "GroupId",
                ["Cota"] = "Quota",
                ["R$ Bem Venda"] = "TotalAmount",
                ["Data.Venda"] = "SaleStartDate",
                ["Consorciado"] = "CustomerName",
                ["Definição.Situação"] = "Status",
                ["Quant.Parcelas Pagas"] = "PaidInstallments",
                ["Data Proximo Vencimento"] = "NextDueDate",
                ["Valor da Parcela"] = "InstallmentAmount",
                ["Últ.Pagto Parcela"] = "LastPaymentDate",
                ["e-mail"] = "CustomerEmail",
                ["ddd"] = "CustomerDdd",
                ["Telefone"] = "CustomerPhone",
                ["Cidade"] = "CustomerCity",
                ["Estado"] = "CustomerState",
                ["CPF / CNPJ Cons."] = "CustomerDocument",
            };

            var rows = new List<Dictionary<string, string>>
            {
                new()
                {
                    ["Nº Contrato"] = "9001001",
                    ["Grupo"] = "5001",
                    ["Cota"] = "100",
                    ["R$ Bem Venda"] = "50000.00",
                    ["Data.Venda"] = "2026-10-01",
                    ["Consorciado"] = "Maria Silva",
                    ["Definição.Situação"] = "Atrasado 1",
                    ["Quant.Parcelas Pagas"] = "5",
                    ["Data Proximo Vencimento"] = "2026-12-20",
                    ["Valor da Parcela"] = "R$ 1.250,50",
                    ["Últ.Pagto Parcela"] = "2026-11-20",
                    ["e-mail"] = "maria@example.com",
                    ["ddd"] = "11",
                    ["Telefone"] = "99999-1234",
                    ["Cidade"] = "São Paulo",
                    ["Estado"] = "SP",
                    ["CPF / CNPJ Cons."] = "123.456.789-00",
                },
                new()
                {
                    ["Nº Contrato"] = "9001002",
                    ["Grupo"] = "5001",
                    ["Cota"] = "101",
                    ["R$ Bem Venda"] = "30000.00",
                    ["Data.Venda"] = "2026-10-01",
                    ["Consorciado"] = "João Sem Dados",
                    ["Definição.Situação"] = "Normal",
                }
            };

            var res = await svc.ExecuteContractDashboardImportAsync("up1", 1, rows, mappings, captureCustomerDetails: true);
            res.Errors.Should().BeEmpty();
            res.Warnings.Should().BeEmpty();
            res.ProcessedRows.Should().Be(2);

            var c1 = await db.Contracts.Include(c => c.Customer).SingleAsync(c => c.ContractNumber == "9001001");
            c1.PaidInstallments.Should().Be(5);
            c1.InstallmentAmount.Should().Be(1250.50m);
            c1.NextDueDate.Should().Be(new DateTime(2026, 12, 20));
            c1.LastPaymentDate.Should().Be(new DateTime(2026, 11, 20));
            c1.Customer.Should().NotBeNull();
            c1.Customer!.Name.Should().Be("Maria Silva");
            c1.Customer.City.Should().Be("São Paulo");
            c1.Customer.State.Should().Be("SP");
            c1.Customer.EmailEncrypted.Should().StartWith("v1:").And.NotContain("maria@example.com");
            protector.Unprotect(c1.Customer.EmailEncrypted).Should().Be("maria@example.com");
            protector.Unprotect(c1.Customer.PhoneEncrypted).Should().Be("(11) 99999-1234");
            protector.Unprotect(c1.Customer.DocumentEncrypted).Should().Be("123.456.789-00");

            var c2 = await db.Contracts.Include(c => c.Customer).SingleAsync(c => c.ContractNumber == "9001002");
            c2.Customer!.Name.Should().Be("João Sem Dados");
            c2.Customer.EmailEncrypted.Should().BeNull();
            c2.Customer.PhoneEncrypted.Should().BeNull();
            c2.Customer.DocumentEncrypted.Should().BeNull();

            // LateChecklistService decrypts customer fields in DTO
            var admin = new User { Id = Guid.NewGuid(), InternalId = 99, Name = "SA", Email = "sa@test.com", PasswordHash = "x", RoleId = 1 };
            db.Users.Add(admin);
            await db.SaveChangesAsync();

            var checklist = new LateChecklistService(db, protector);
            var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, admin.Id.ToString()),
                new Claim("role_id", "1")
            }, "Test"));
            var list = await checklist.GetItemsAsync(principal, new LateChecklistQuery());
            var item = list.Value!.Items.Single(i => i.ContractNumber == "9001001");
            item.CustomerEmail.Should().Be("maria@example.com");
            item.CustomerPhone.Should().Be("(11) 99999-1234");
            item.CustomerDocument.Should().Be("123.456.789-00");
            item.CustomerCity.Should().Be("São Paulo");
            item.CustomerState.Should().Be("SP");
            item.PaidInstallments.Should().Be(5);
            item.InstallmentAmount.Should().Be(1250.50m);
        }
    }
}
