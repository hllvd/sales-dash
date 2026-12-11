using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OfficeOpenXml;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using Xunit;

namespace SalesApp.IntegrationTests.Contracts
{
    [Collection("Contracts Tests")]
    public class ContractExportIntegrationTests
    {
        private readonly ContractsTestFactory _factory;
        private readonly HttpClient _client;

        public ContractExportIntegrationTests(ContractsTestFactory factory)
        {
            _factory = factory;
            _client = factory.Client;
            ExcelPackage.License.SetNonCommercialOrganization("SalesAppTest");
        }

        private async Task<string> GetSuperAdminTokenAsync()
        {
            var loginResponse = await _client.PostAsJsonAsync("/api/users/login", new
            {
                email = "superadmin@test.com",
                password = "superadmin123"
            });

            loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = await loginResponse.Content.ReadFromJsonAsync<ApiResponse<LoginResponse>>();
            return result!.Data!.Token;
        }

        private async Task<byte[]> RunExportAndDownloadAsync(ContractExportRequest request)
        {
            var startResponse = await _client.PostAsJsonAsync("/api/contracts/export", request);
            startResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            var startResult = await startResponse.Content.ReadFromJsonAsync<ApiResponse<ExportJobResponse>>();
            var jobId = startResult!.Data!.JobId;

            ExportJobResponse? status = null;
            for (var i = 0; i < 60; i++)
            {
                await Task.Delay(50);
                var statusResponse = await _client.GetAsync($"/api/contracts/export/{jobId}");
                statusResponse.StatusCode.Should().Be(HttpStatusCode.OK);
                var statusPayload = await statusResponse.Content.ReadFromJsonAsync<ApiResponse<ExportJobResponse>>();
                status = statusPayload!.Data;
                if (status!.Status == "completed" || status.Status == "failed")
                    break;
            }

            status.Should().NotBeNull();
            status!.Status.Should().Be("completed", status.ErrorMessage);

            var downloadResponse = await _client.GetAsync($"/api/contracts/export/{jobId}/download");
            downloadResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            return await downloadResponse.Content.ReadAsByteArrayAsync();
        }

        [Fact]
        public async Task ExportContracts_WithStatusesSegmentsCustomerNameAndSameDate_ShouldMatchListCountAndOrder()
        {
            var token = await GetSuperAdminTokenAsync();
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var tag = Guid.NewGuid().ToString("N")[..8];
            var sharedDate = new DateTime(2026, 7, 15, 0, 0, 0, DateTimeKind.Utc);
            var earlierDate = new DateTime(2026, 7, 10, 0, 0, 0, DateTimeKind.Utc);

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var larGroup = new Group { Name = $"EXP-LAR-{tag}", Description = "Lar", Segment = (int)Segment.Lar, IsActive = true };
                var motoresGroup = new Group { Name = $"EXP-MOT-{tag}", Description = "Motores", Segment = (int)Segment.Motores, IsActive = true };
                context.Groups.AddRange(larGroup, motoresGroup);
                await context.SaveChangesAsync();

                var activeStatus = await context.ContractStatuses.FirstAsync(s => s.Name == "Active");
                var defaultedStatus = await context.ContractStatuses.FirstAsync(s => s.Name == "Defaulted");

                context.Contracts.AddRange(
                    new Contract
                    {
                        ContractNumber = $"EXP-{tag}-A",
                        TotalAmount = 1000m,
                        GroupId = larGroup.Id,
                        ContractStatusId = activeStatus.Id,
                        CustomerName = $"Cliente Alvo {tag} 1",
                        SaleStartDate = sharedDate,
                        IsActive = true
                    },
                    new Contract
                    {
                        ContractNumber = $"EXP-{tag}-B",
                        TotalAmount = 2000m,
                        GroupId = larGroup.Id,
                        ContractStatusId = activeStatus.Id,
                        CustomerName = $"Cliente Alvo {tag} 2",
                        SaleStartDate = sharedDate,
                        IsActive = true
                    },
                    new Contract
                    {
                        ContractNumber = $"EXP-{tag}-C",
                        TotalAmount = 3000m,
                        GroupId = larGroup.Id,
                        ContractStatusId = activeStatus.Id,
                        CustomerName = $"Cliente Alvo {tag} 3",
                        SaleStartDate = earlierDate,
                        IsActive = true
                    },
                    // Should be excluded by status
                    new Contract
                    {
                        ContractNumber = $"EXP-{tag}-DEF",
                        TotalAmount = 4000m,
                        GroupId = larGroup.Id,
                        ContractStatusId = defaultedStatus.Id,
                        CustomerName = $"Cliente Alvo {tag} 4",
                        SaleStartDate = sharedDate,
                        IsActive = true
                    },
                    // Should be excluded by segment
                    new Contract
                    {
                        ContractNumber = $"EXP-{tag}-MOT",
                        TotalAmount = 5000m,
                        GroupId = motoresGroup.Id,
                        ContractStatusId = activeStatus.Id,
                        CustomerName = $"Cliente Alvo {tag} 5",
                        SaleStartDate = sharedDate,
                        IsActive = true
                    },
                    // Should be excluded by customerName
                    new Contract
                    {
                        ContractNumber = $"EXP-{tag}-OTHER",
                        TotalAmount = 6000m,
                        GroupId = larGroup.Id,
                        ContractStatusId = activeStatus.Id,
                        CustomerName = $"Outro Nome {tag}",
                        SaleStartDate = sharedDate,
                        IsActive = true
                    }
                );
                await context.SaveChangesAsync();
            }

            // 1. Fetch via GET /api/contracts (same filters as UI)
            var listResponse = await _client.GetAsync(
                $"/api/contracts?page=1&pageSize=100&startDate=2026-07-01&endDate=2026-07-31&statuses=Active&segments=1&customerName=Cliente%20Alvo%20{tag}");
            listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var listResult = await listResponse.Content.ReadFromJsonAsync<ApiResponse<PagedContractResponse>>();
            var expectedNumbers = listResult!.Data!.Items.Select(c => c.ContractNumber).ToList();

            expectedNumbers.Should().Equal($"EXP-{tag}-B", $"EXP-{tag}-A", $"EXP-{tag}-C");

            // 2. Export via POST /api/contracts/export with the exact same filters
            var bytes = await RunExportAndDownloadAsync(new ContractExportRequest
            {
                StartDate = new DateTime(2026, 7, 1),
                EndDate = new DateTime(2026, 7, 31),
                Statuses = new List<string> { "Active" },
                Segments = new List<int> { 1 },
                CustomerName = $"Cliente Alvo {tag}"
            });

            using var stream = new MemoryStream(bytes);
            using var package = new ExcelPackage(stream);
            var ws = package.Workbook.Worksheets[0];

            ws.AutoFilter.Address.Should().NotBeNull();

            var exportedNumbers = new List<string>();
            for (var row = 2; row <= ws.Dimension.End.Row; row++)
            {
                exportedNumbers.Add(ws.Cells[row, 1].GetValue<string>());
            }

            exportedNumbers.Should().Equal(expectedNumbers);
        }

        [Fact]
        public async Task ExportContracts_AsSuperAdminFilteringDesistente_ShouldIncludeDesistenteContracts()
        {
            var token = await GetSuperAdminTokenAsync();
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var tag = Guid.NewGuid().ToString("N")[..8];
            var contractNumber = $"EXP-DES-{tag}";

            using (var scope = _factory.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var desistenteStatus = await context.ContractStatuses.FirstOrDefaultAsync(s => s.Name == "Desistente");
                if (desistenteStatus == null)
                {
                    desistenteStatus = new ContractStatusEntity { Name = "Desistente" };
                    context.ContractStatuses.Add(desistenteStatus);
                    await context.SaveChangesAsync();
                }

                context.Contracts.Add(new Contract
                {
                    ContractNumber = contractNumber,
                    TotalAmount = 2500m,
                    ContractStatusId = desistenteStatus.Id,
                    CustomerName = $"Desistente {tag}",
                    SaleStartDate = new DateTime(2026, 7, 20, 0, 0, 0, DateTimeKind.Utc),
                    IsActive = true
                });
                await context.SaveChangesAsync();
            }

            var listResponse = await _client.GetAsync($"/api/contracts?statuses=Desistente&customerName=Desistente%20{tag}");
            listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var listResult = await listResponse.Content.ReadFromJsonAsync<ApiResponse<List<ContractResponse>>>();
            listResult!.Data!.Select(c => c.ContractNumber).Should().ContainSingle().Which.Should().Be(contractNumber);

            var bytes = await RunExportAndDownloadAsync(new ContractExportRequest
            {
                Statuses = new List<string> { "Desistente" },
                CustomerName = $"Desistente {tag}"
            });

            using var stream = new MemoryStream(bytes);
            using var package = new ExcelPackage(stream);
            var ws = package.Workbook.Worksheets[0];

            ws.Dimension.End.Row.Should().Be(2);
            ws.Cells[2, 1].GetValue<string>().Should().Be(contractNumber);
            ws.Cells[2, 8].GetValue<string>().Should().Be("Desistente");
        }
    }
}
