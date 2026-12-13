using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesApp.DTOs;
using SalesApp.Models;
using SalesApp.Repositories;
using SalesApp.Services;
using SalesApp.Attributes;
using SalesApp.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesApp.Utils;

namespace SalesApp.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ImportsController : ControllerBase
    {
        private readonly IImportTemplateRepository _templateRepository;
        private readonly IImportSessionRepository _sessionRepository;
        private readonly IContractRepository _contractRepository;
        private readonly IUserRepository _userRepository;
        private readonly IGroupRepository _groupRepository;
        private readonly IFileParserService _fileParser;
        private readonly IAutoMappingService _autoMapping;
        private readonly IImportValidationService _validation;
        private readonly IImportExecutionService _importExecution;
        private readonly IFileHashCacheService _fileHashCacheService;
        private readonly AppDbContext _context;

        public ImportsController(
            IImportTemplateRepository templateRepository,
            IImportSessionRepository sessionRepository,
            IContractRepository contractRepository,
            IUserRepository userRepository,
            IGroupRepository groupRepository,
            IFileParserService fileParser,
            IAutoMappingService autoMapping,
            IImportValidationService validation,
            IImportExecutionService importExecution,
            IFileHashCacheService fileHashCacheService,
            AppDbContext context)
        {
            _templateRepository = templateRepository;
            _sessionRepository = sessionRepository;
            _contractRepository = contractRepository;
            _userRepository = userRepository;
            _groupRepository = groupRepository;
            _fileParser = fileParser;
            _autoMapping = autoMapping;
            _validation = validation;
            _importExecution = importExecution;
            _fileHashCacheService = fileHashCacheService;
            _context = context;
        }

        #region Template Management
        
        private static readonly List<ImportTemplate> HardcodedTemplates = new()
        {
            new ImportTemplate
            {
                Id = 1,
                Name = "Users",
                EntityType = "User",
                Description = "Template for importing users",
                RequiredFields = JsonSerializer.Serialize(new List<string> { "Name", "Email", "Matricula" }),
                OptionalFields = JsonSerializer.Serialize(new List<string> { "Surname", "Role", "ParentEmail", "SendEmail", "IsMatriculaOwner", "Password" }),
                DefaultMappings = "{}",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            },
            new ImportTemplate
            {
                Id = 2,
                Name = "Contracts",
                EntityType = "Contract",
                Description = "Template for importing contracts",
                RequiredFields = JsonSerializer.Serialize(new List<string> { "ContractNumber", "UserEmail", "TotalAmount", "MatriculaNumber" }),
                OptionalFields = JsonSerializer.Serialize(new List<string> { "GroupId", "Status", "SaleStartDate", "SaleEndDate", "Quota", "PvId", "PvName", "CustomerName", "Version" }),
                DefaultMappings = JsonSerializer.Serialize(new Dictionary<string, string> { { "Matrícula", "MatriculaNumber" } }),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            },
            new ImportTemplate
            {
                Id = 3,
                Name = "contractDashboard",
                EntityType = "Contract",
                Description = "Template for contract dashboard import from Power BI",
                RequiredFields = JsonSerializer.Serialize(new List<string> { 
                    "ContractNumber", "TotalAmount", "SaleStartDate", "GroupId", "Quota", "CustomerName", "MatriculaNumber" 
                }),
                OptionalFields = JsonSerializer.Serialize(new List<string> { 
                    "Status", "PvId", "PvName", "Version", "Category", "PlanoVenda", "UserEmail", "HasPayment"
                }),
                DefaultMappings = JsonSerializer.Serialize(new Dictionary<string, string> {
                    { "cota.group", "GroupId" },
                    { "cota.cota", "Quota" },
                    { "cota.customer", "CustomerName" },
                    { "cota.contract", "ContractNumber" },
                    { "DtVenda", "SaleStartDate" },
                    { "Dt Venda", "SaleStartDate" },
                    { "Situação Cobrança", "Status" },
                    { "SituacaoCobranca", "Status" },
                    { "CodPV", "PvId" },
                    { "Cód. PV", "PvId" },
                    { "PV", "PvName" },
                    { "Versao", "Version" },
                    { "Matricula", "MatriculaNumber" },
                    { "Categoria", "Category" },
                    { "PlanoVenda", "PlanoVenda" },
                    { "Tem Pagamento?", "HasPayment" },
                    { "Tem Pagamento", "HasPayment" },
                    { "TemPagamento", "HasPayment" },
                    { "Contrato", "ContractNumber" },
                    { "Grupo", "GroupId" },
                    { "Cota", "Quota" },
                    { "Nome do Cliente", "CustomerName" },
                    { "Data da Venda", "SaleStartDate" },
                    { "Valor", "TotalAmount" }
                }),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            },
            new ImportTemplate
            {
                Id = 4,
                Name = "consultorDashboard",
                EntityType = "Contract",
                Description = "Template for consultor report export from Power BI",
                RequiredFields = JsonSerializer.Serialize(new List<string> { 
                    "ContractNumber", "TotalAmount", "SaleStartDate", "GroupId", "Quota", "CustomerName", "MatriculaNumber" 
                }),
                OptionalFields = JsonSerializer.Serialize(new List<string> { 
                    "Status", "PvId", "PvName", "Version", "Category", "CustomerDocument", "LastPaymentDate", "OverdueInstallments", "PaidInstallments", "CancellationDate", "FirstAssemblyDate",
                    "NextDueDate", "InstallmentAmount", "CustomerEmail", "CustomerDdd", "CustomerPhone", "CustomerCity", "CustomerState"
                }),
                DefaultMappings = JsonSerializer.Serialize(new Dictionary<string, string> {
                    { "Nº Contrato", "ContractNumber" },
                    { "n_contrato", "ContractNumber" },
                    { "Sum(2 Rel Carteira.n_contrato)", "ContractNumber" },
                    { "R$ Bem Venda", "TotalAmount" },
                    { "Sum(2 Rel Carteira.R$ Bem Venda)", "TotalAmount" },
                    { "Data.Venda", "SaleStartDate" },
                    { "2 Rel Carteira.Data.Venda", "SaleStartDate" },
                    { "Grupo", "GroupId" },
                    { "2 Rel Carteira.Grupo", "GroupId" },
                    { "Cota", "Quota" },
                    { "Sum(2 Rel Carteira.Cota)", "Quota" },
                    { "Consorciado", "CustomerName" },
                    { "2 Rel Carteira.Consorciado", "CustomerName" },
                    { "Cod.Comissionado", "MatriculaNumber" },
                    { "2 Rel Carteira.Cod.Comissionado", "MatriculaNumber" },
                    { "Definição.Situação", "Status" },
                    { "2 Rel Carteira.Definição.Situação", "Status" },
                    { "Cod.Ponto de Venda", "PvId" },
                    { "2 Rel Carteira.Cod.Ponto de Venda", "PvId" },
                    { "Ponto de Venda", "PvName" },
                    { "2 Rel Carteira.Ponto de Venda", "PvName" },
                    { "Versão", "Version" },
                    { "Sum(2 Rel Carteira.Versão)", "Version" },
                    { "Bem", "Category" },
                    { "2 Rel Carteira.Bem", "Category" },
                    { "CPF / CNPJ Cons.", "CustomerDocument" },
                    { "2 Rel Carteira.CPF / CNPJ Cons.", "CustomerDocument" },
                    { "Últ.Pagto Parcela", "LastPaymentDate" },
                    { "2 Rel Carteira.Últ.Pagto Parcela", "LastPaymentDate" },
                    { "Quant.Parcelas em Atraso", "OverdueInstallments" },
                    { "Sum(2 Rel Carteira.Quant.Parcelas em Atraso)", "OverdueInstallments" },
                    { "Quant.Parcelas Pagas", "PaidInstallments" },
                    { "Sum(2 Rel Carteira.Quant.Parcelas Pagas)", "PaidInstallments" },
                    { "Data.Cancelamento.Cota", "CancellationDate" },
                    { "2 Rel Carteira.Data.Cancelamento.Cota", "CancellationDate" },
                    { "Data Primeira Assembleia", "FirstAssemblyDate" },
                    { "2 Rel Carteira.Data Primeira Assembleia", "FirstAssemblyDate" },
                    { "Data Proximo Vencimento", "NextDueDate" },
                    { "2 Rel Carteira.Data Proximo Vencimento", "NextDueDate" },
                    { "Valor da Parcela", "InstallmentAmount" },
                    { "Sum(2 Rel Carteira.Valor da Parcela)", "InstallmentAmount" },
                    { "e-mail", "CustomerEmail" },
                    { "2 Rel Carteira.e-mail", "CustomerEmail" },
                    { "ddd", "CustomerDdd" },
                    { "2 Rel Carteira.ddd", "CustomerDdd" },
                    { "Telefone", "CustomerPhone" },
                    { "2 Rel Carteira.Telefone", "CustomerPhone" },
                    { "Cidade", "CustomerCity" },
                    { "2 Rel Carteira.Cidade", "CustomerCity" },
                    { "Estado", "CustomerState" },
                    { "2 Rel Carteira.Estado", "CustomerState" }
                }),
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            }
        };

        [HttpGet("templates")]
        [HasPermission("imports:execute")]
        public ActionResult<ApiResponse<List<ImportTemplateResponse>>> GetTemplates([FromQuery] string? entityType = null)
        {
            var isSuperAdmin = User.HasClaim("perm", "system:superadmin");
            
            var templates = HardcodedTemplates
                .Where(t => isSuperAdmin || t.Name == "contractDashboard" || t.Name == "consultorDashboard")
                .Where(t => string.IsNullOrEmpty(entityType) || t.EntityType.Equals(entityType, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var response = templates.Select(MapToTemplateResponse).ToList();

            return Ok(new ApiResponse<List<ImportTemplateResponse>>
            {
                Success = true,
                Data = response,
                Message = "Templates retrieved successfully"
            });
        }

        [HttpGet("templates/{id}")]
        [HasPermission("imports:execute")]
        public ActionResult<ApiResponse<ImportTemplateResponse>> GetTemplate(int id)
        {
            var template = HardcodedTemplates.FirstOrDefault(t => t.Id == id);
            if (template == null)
            {
                return NotFound(new ApiResponse<ImportTemplateResponse>
                {
                    Success = false,
                    Message = "Template not found"
                });
            }

            return Ok(new ApiResponse<ImportTemplateResponse>
            {
                Success = true,
                Data = MapToTemplateResponse(template),
                Message = "Template retrieved successfully"
            });
        }

        #endregion

        #region Specific Import Endpoints

        [HttpPost("contracts/upload")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportPreviewResponse>>> UploadContracts(IFormFile file)
        {
            return await UploadFileInternal(file, 2);
        }

        [HttpPost("contracts/{uploadId}/mappings")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfigureContractsMappings(string uploadId, ColumnMappingRequest request)
        {
            return await ConfigureMappingsInternal(uploadId, request);
        }

        [HttpPost("contracts/{uploadId}/confirm")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfirmContractsImport(string uploadId, [FromBody] ConfirmImportRequest? request)
        {
            return await ConfirmImportInternal(uploadId, request);
        }

        [HttpPost("dashboard/upload")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportPreviewResponse>>> UploadDashboard(IFormFile file)
        {
            return await UploadFileInternal(file, 3);
        }

        [HttpPost("dashboard/{uploadId}/mappings")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfigureDashboardMappings(string uploadId, ColumnMappingRequest request)
        {
            return await ConfigureMappingsInternal(uploadId, request);
        }

        [HttpPost("dashboard/{uploadId}/confirm")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfirmDashboardImport(string uploadId, [FromBody] ConfirmImportRequest? request)
        {
            return await ConfirmImportInternal(uploadId, request);
        }

        [HttpPost("users/upload")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportPreviewResponse>>> UploadUsers(IFormFile file)
        {
            return await UploadFileInternal(file, 1);
        }

        [HttpPost("users/{uploadId}/mappings")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfigureUsersMappings(string uploadId, ColumnMappingRequest request)
        {
            return await ConfigureMappingsInternal(uploadId, request);
        }

        [HttpPost("users/{uploadId}/confirm")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfirmUsersImport(string uploadId, [FromBody] ConfirmImportRequest? request)
        {
            return await ConfirmImportInternal(uploadId, request);
        }

        [HttpPost("check-hashes")]
        [HttpPost("dashboard/check-hashes")]
        [HttpPost("contracts/check-hashes")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<Dictionary<string, FileHashCheckResultDto>>>> CheckHashes(
            [FromBody] CheckFileHashesRequest? request)
        {
            if (request?.Hashes == null || request.Hashes.Count == 0)
            {
                return Ok(new ApiResponse<Dictionary<string, FileHashCheckResultDto>>
                {
                    Success = true,
                    Data = new Dictionary<string, FileHashCheckResultDto>()
                });
            }

            var results = await _fileHashCacheService.CheckHashesAsync(request.Hashes);
            return Ok(new ApiResponse<Dictionary<string, FileHashCheckResultDto>>
            {
                Success = true,
                Data = results
            });
        }

        #endregion

        #region Import Workflow (Legacy/Generic)

        [HttpPost("upload")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportPreviewResponse>>> UploadFile(IFormFile file, int templateId)
        {
            return await UploadFileInternal(file, templateId);
        }

        [HttpPost("{uploadId}/mappings")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfigureMappings(string uploadId, ColumnMappingRequest request)
        {
            return await ConfigureMappingsInternal(uploadId, request);
        }

        [HttpPost("{uploadId}/confirm")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> ConfirmImport(
            string uploadId,
            [FromBody] ConfirmImportRequest? request)
        {
            return await ConfirmImportInternal(uploadId, request);
        }

        #endregion

        #region Internal Implementation Helpers

        private async Task<ActionResult> UploadFileInternal(IFormFile file, int templateId)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest(new ApiResponse<ImportPreviewResponse>
                {
                    Success = false,
                    Message = "No file uploaded"
                });
            }

            try
            {
                var fileType = _fileParser.GetFileType(file);
                var uploadId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString()[..8]}";

                string fileHash = string.Empty;
                try
                {
                    using var sha256 = System.Security.Cryptography.SHA256.Create();
                    using var stream = file.OpenReadStream();
                    var hashBytes = await sha256.ComputeHashAsync(stream);
                    fileHash = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                }
                catch (Exception hashCalcEx)
                {
                    Console.WriteLine($"[UploadFileInternal] Non-fatal: failed to compute file hash: {hashCalcEx.Message}");
                }
                
                var currentUserId = GetCurrentUserId();
                var currentUser = await _userRepository.GetByIdAsync(currentUserId);

                if (currentUser == null || !currentUser.IsActive)
                {
                    return Unauthorized(new ApiResponse<ImportPreviewResponse>
                    {
                        Success = false,
                        Message = "Your session is invalid. Please log in again."
                    });
                }

                var hardcodedTemplate = HardcodedTemplates.FirstOrDefault(t => t.Id == templateId);
                if (hardcodedTemplate == null)
                {
                    return BadRequest(new ApiResponse<ImportPreviewResponse>
                    {
                        Success = false,
                        Message = "Template not found"
                    });
                }

                if (!User.HasClaim("perm", "system:superadmin") && 
                    hardcodedTemplate.Name != "contractDashboard" && 
                    hardcodedTemplate.Name != "consultorDashboard")
                {
                    return StatusCode(403, new ApiResponse<ImportPreviewResponse>
                    {
                        Success = false,
                        Message = "You do not have permission to use this template"
                    });
                }

                const int maxAllowedRows = 1_000_000;
                var parsedRows = await _fileParser.ParseFileAsync(file);

                if (parsedRows.Count > maxAllowedRows)
                {
                    return BadRequest(new ApiResponse<ImportPreviewResponse>
                    {
                        Success = false,
                        Message = $"O arquivo contém mais de {maxAllowedRows:N0} linhas. Divida o arquivo em partes menores."
                    });
                }

                var detectedHeaders = parsedRows.Count > 0 ? parsedRows[0].Keys.ToList() : new List<string>();

                // Transparent auto-detection between contractDashboard and consultorDashboard
                if (hardcodedTemplate.Name == "contractDashboard" || hardcodedTemplate.Name == "consultorDashboard")
                {
                    bool isConsultor = detectedHeaders.Any(k => 
                        k.Equals("Nº Contrato", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("n_contrato", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("Cod.Comissionado", StringComparison.OrdinalIgnoreCase) ||
                        k.Contains("Definição.Situação", StringComparison.OrdinalIgnoreCase) ||
                        k.Contains("2 Rel Carteira.", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("Identificador.Cota", StringComparison.OrdinalIgnoreCase));

                    if (isConsultor)
                    {
                        hardcodedTemplate = HardcodedTemplates.First(t => t.Name == "consultorDashboard");
                    }
                    else
                    {
                        hardcodedTemplate = HardcodedTemplates.First(t => t.Name == "contractDashboard");
                    }
                }

                var dbTemplate = await _templateRepository.GetByNameAsync(hardcodedTemplate.Name);
                if (dbTemplate == null)
                {
                    dbTemplate = new ImportTemplate
                    {
                        Name = hardcodedTemplate.Name,
                        EntityType = hardcodedTemplate.EntityType,
                        Description = hardcodedTemplate.Description,
                        RequiredFields = hardcodedTemplate.RequiredFields,
                        OptionalFields = hardcodedTemplate.OptionalFields,
                        DefaultMappings = hardcodedTemplate.DefaultMappings,
                        CreatedByUserInternalId = currentUser.InternalId,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow
                    };
                    await _templateRepository.CreateAsync(dbTemplate);
                }
                else
                {
                    dbTemplate.RequiredFields = hardcodedTemplate.RequiredFields;
                    dbTemplate.OptionalFields = hardcodedTemplate.OptionalFields;
                    dbTemplate.Description = hardcodedTemplate.Description;
                    dbTemplate.UpdatedAt = DateTime.UtcNow;
                    await _templateRepository.UpdateAsync(dbTemplate);
                }

                var session = new ImportSession
                {
                    UploadId = uploadId,
                    TemplateId = dbTemplate.Id,
                    FileName = file.FileName,
                    FileType = fileType,
                    UploadedByUserInternalId = currentUser.InternalId,
                    Status = "preview",
                    TotalRows = 0
                };

                await _sessionRepository.CreateAsync(session);

                var hasCompoundCota = hardcodedTemplate.Name == "contractDashboard" && parsedRows.Any(r => {
                    var cotaKey = r.Keys.FirstOrDefault(k => k.Equals("Cota", StringComparison.OrdinalIgnoreCase));
                    return cotaKey != null && !string.IsNullOrWhiteSpace(r[cotaKey]) && r[cotaKey].Contains(';') && r[cotaKey].Split(';').Length >= 5;
                });
                var virtualCols = new List<string> { "cota.group", "cota.cota", "cota.customer", "cota.contract" };
                var allRowsForPreview = new List<Dictionary<string, string>>();
                var importRows = new List<ImportRow>();

                for (int rowIndex = 0; rowIndex < parsedRows.Count; rowIndex++)
                {
                    var row = parsedRows[rowIndex];

                    if (hasCompoundCota)
                    {
                        foreach (var col in virtualCols)
                        {
                            if (!row.ContainsKey(col)) row[col] = "";
                        }

                        var cotaKey = row.Keys.FirstOrDefault(k => k.Equals("Cota", StringComparison.OrdinalIgnoreCase));
                        if (cotaKey != null && !string.IsNullOrWhiteSpace(row[cotaKey]))
                        {
                            var parts = row[cotaKey].Split(';');
                            if (parts.Length >= 5)
                            {
                                row["cota.group"] = NormalizationUtils.NormalizeNumber(parts[0]);
                                row["cota.cota"] = parts[1].Trim();
                                row["cota.customer"] = parts[3].Trim();
                                row["cota.contract"] = parts[^1].Trim();
                            }
                        }
                    }

                    if (rowIndex < 10) allRowsForPreview.Add(new Dictionary<string, string>(row));

                    importRows.Add(new ImportRow
                    {
                        ImportSessionId = session.Id,
                        RowIndex = rowIndex,
                        RowData = JsonSerializer.Serialize(row)
                    });
                }

                for (int i = 0; i < importRows.Count; i += 500)
                {
                    var batch = importRows.Skip(i).Take(500).ToList();
                    await _context.ImportRows.AddRangeAsync(batch);
                    await _context.SaveChangesAsync();
                    _context.ChangeTracker.Clear();
                }

                var columns = parsedRows.Count > 0 ? parsedRows[0].Keys.ToList() : new List<string>();
                if (hasCompoundCota)
                {
                    foreach (var col in virtualCols)
                    {
                        if (!columns.Contains(col)) columns.Add(col);
                    }
                }

                session.TotalRows = parsedRows.Count;
                await _sessionRepository.UpdateAsync(session);

                var entityType = hardcodedTemplate.EntityType;
                var requiredFields = JsonSerializer.Deserialize<List<string>>(hardcodedTemplate.RequiredFields) ?? new();
                var optionalFields = JsonSerializer.Deserialize<List<string>>(hardcodedTemplate.OptionalFields) ?? new();
                var allTemplateFields = new List<string>();
                allTemplateFields.AddRange(requiredFields);
                allTemplateFields.AddRange(optionalFields);
                
                Console.WriteLine($"--- DEBUG: Import Upload [{hardcodedTemplate.Name}] ---");
                Console.WriteLine($"Required Fields: {string.Join(", ", requiredFields)}");
                Console.WriteLine($"Detected Columns: {string.Join(", ", columns)}");
                
                var suggestedMappings = _autoMapping.SuggestMappings(columns, entityType, allTemplateFields);
                
                if (!string.IsNullOrEmpty(hardcodedTemplate.DefaultMappings) && hardcodedTemplate.DefaultMappings != "{}")
                {
                    var templateMappings = JsonSerializer.Deserialize<Dictionary<string, string>>(hardcodedTemplate.DefaultMappings) ?? new();
                    var appliedMappings = _autoMapping.ApplyTemplateMappings(templateMappings, columns);
                    foreach (var (src, target) in appliedMappings)
                    {
                        if (hasCompoundCota && src.Equals("Cota", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        suggestedMappings[src] = target;
                    }
                }

                if (hasCompoundCota)
                {
                    var rawCotaKey = suggestedMappings.Keys.FirstOrDefault(k => k.Equals("Cota", StringComparison.OrdinalIgnoreCase));
                    if (rawCotaKey != null && suggestedMappings[rawCotaKey] == "Quota")
                    {
                        suggestedMappings.Remove(rawCotaKey);
                    }
                }

                Console.WriteLine($"Suggested Mappings: {string.Join(", ", suggestedMappings.Select(kv => $"{kv.Key}->{kv.Value}"))}");
                Console.WriteLine("--------------------------------------------");

                var mappedRequiredFieldsCount = requiredFields.Count(rf => suggestedMappings.Values.Contains(rf));
                var isTemplateMatch = true;
                string? matchMessage = null;

                if (requiredFields.Any())
                {
                    if (mappedRequiredFieldsCount < (requiredFields.Count + 1) / 2)
                    {
                        isTemplateMatch = false;
                        matchMessage = $"Atenção: O arquivo enviado não parece corresponder ao modelo '{hardcodedTemplate.Name}'. Foram identificados apenas {mappedRequiredFieldsCount} de {requiredFields.Count} campos obrigatórios.";
                    }
                    else if ((hardcodedTemplate.Name == "contractDashboard" || hardcodedTemplate.Name == "consultorDashboard") && mappedRequiredFieldsCount < 3)
                    {
                        isTemplateMatch = false;
                        matchMessage = "Atenção: Este arquivo não parece ser um dashboard de contratos válido.";
                    }
                }

                return Ok(new ApiResponse<ImportPreviewResponse>
                {
                    Success = true,
                    Data = new ImportPreviewResponse
                    {
                        UploadId = uploadId,
                        SessionId = uploadId,
                        TemplateId = hardcodedTemplate.Id,
                        TemplateName = hardcodedTemplate.Name,
                        EntityType = entityType,
                        FileName = file.FileName,
                        DetectedColumns = columns,
                        SampleRows = allRowsForPreview.Take(5).ToList(),
                        TotalRows = parsedRows.Count,
                        SuggestedMappings = suggestedMappings,
                        RequiredFields = requiredFields,
                        OptionalFields = optionalFields,
                        IsTemplateMatch = isTemplateMatch,
                        MatchMessage = matchMessage,
                        FileHash = fileHash
                    },
                    Message = "File uploaded and preview generated successfully"
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new ApiResponse<ImportPreviewResponse>
                {
                    Success = false,
                    Message = $"Error processing file: {ex.Message}"
                });
            }
        }

        private async Task<ActionResult> ConfigureMappingsInternal(string uploadId, ColumnMappingRequest request)
        {
            var session = await _sessionRepository.GetByUploadIdAsync(uploadId);
            if (session == null)
            {
                return NotFound(new ApiResponse<ImportStatusResponse>
                {
                    Success = false,
                    Message = "Import session not found"
                });
            }

            try
            {
                var allRows = new List<Dictionary<string, string>>();
                int skip = 0;
                while (true)
                {
                    var chunk = await _context.ImportRows
                        .Where(r => r.ImportSessionId == session.Id)
                        .OrderBy(r => r.RowIndex)
                        .Skip(skip)
                        .Take(500)
                        .ToListAsync();
                    if (chunk.Count == 0) break;
                    allRows.AddRange(chunk.Select(c => JsonSerializer.Deserialize<Dictionary<string, string>>(c.RowData) ?? new()));
                    skip += 500;
                    if (allRows.Count > 5000) break;
                }

                var entityType = session.Template?.EntityType ?? "Contract";
                var templateName = session.Template?.Name ?? "";
                var requiredFields = session.Template?.RequiredFields != null ? JsonSerializer.Deserialize<List<string>>(session.Template.RequiredFields) : new List<string>();
                if (templateName == "contractDashboard" || templateName == "consultorDashboard")
                {
                    requiredFields.RemoveAll(rf => rf.Equals("TotalAmount", StringComparison.OrdinalIgnoreCase));
                }

                var allowAutoCreateGroups = request?.AllowAutoCreateGroups ?? false;
                var allowAutoCreatePVs = request?.AllowAutoCreatePVs ?? false;
                var skipMissingContractNumber = request?.SkipMissingContractNumber ?? false;

                if (request == null) return BadRequest(new ApiResponse<string> { Success = false, Message = "Request body is required" });

                var validationErrors = await _validation.ValidateAllRowsAsync(allRows, request.Mappings, entityType, requiredFields, allowAutoCreateGroups, allowAutoCreatePVs, skipMissingContractNumber);

                session.Mappings = JsonSerializer.Serialize(request.Mappings);
                session.Status = "ready";
                await _sessionRepository.UpdateAsync(session);

                return Ok(new ApiResponse<ImportStatusResponse>
                {
                    Success = true,
                    Data = new ImportStatusResponse
                    {
                        UploadId = uploadId,
                        Status = session.Status,
                        TotalRows = session.TotalRows,
                        ProcessedRows = 0,
                        FailedRows = validationErrors.Count,
                        UnresolvedUsers = new List<UnresolvedUserInfo>(),
                        Errors = validationErrors.SelectMany(kvp => kvp.Value.Select(err => $"Row {kvp.Key + 1}: {err}")).ToList()
                    },
                    Message = "Mappings configured successfully"
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new ApiResponse<ImportStatusResponse>
                {
                    Success = false,
                    Message = $"Error configuring mappings: {ex.Message}"
                });
            }
        }

        private async Task<ActionResult> ConfirmImportInternal(string uploadId, ConfirmImportRequest? request)
        {
            var session = await _sessionRepository.GetByUploadIdAsync(uploadId);
            if (session == null)
            {
                return NotFound(new ApiResponse<ImportStatusResponse>
                {
                    Success = false,
                    Message = "Import session not found"
                });
            }

            if (session.Status != "ready")
            {
                return BadRequest(new ApiResponse<ImportStatusResponse>
                {
                    Success = false,
                    Message = "Import session is not ready."
                });
            }

            try
            {
                var mappings = JsonSerializer.Deserialize<Dictionary<string, string>>(session.Mappings ?? "{}") ?? new();
                if (mappings.Count == 0)
                {
                    return BadRequest(new ApiResponse<ImportStatusResponse>
                    {
                        Success = false,
                        Message = "No mappings configured."
                    });
                }

                session.Status = "processing";
                await _sessionRepository.UpdateAsync(session);

                ImportResult totalResult = new();
                var entityType = session.Template?.EntityType ?? "Contract";
                var templateName = session.Template?.Name ?? "";
                var dateFormat = request?.DateFormat ?? "MM/DD/YYYY";
                var skipMissingContractNumber = request?.SkipMissingContractNumber ?? false;
                var allowAutoCreateGroups = request?.AllowAutoCreateGroups ?? false;
                var allowAutoCreatePVs = request?.AllowAutoCreatePVs ?? false;
                var updateMatriculaOnExisting = request?.UpdateMatriculaOnExisting ?? false;
                var updateTotalAmountOnExisting = request?.UpdateTotalAmountOnExisting ?? true;
                var updateStartDateOnExisting = request?.UpdateStartDateOnExisting ?? false;

                const int chunkSize = 2500;
                int lastProcessedId = 0;
                while (true)
                {
                    var chunk = await _context.ImportRows
                        .AsNoTracking()
                        .Where(r => r.ImportSessionId == session.Id && r.Id > lastProcessedId)
                        .OrderBy(r => r.Id)
                        .Take(chunkSize)
                        .ToListAsync();

                    if (chunk.Count == 0) break;
                    lastProcessedId = chunk[^1].Id;

                    var rows = chunk.Select(c => JsonSerializer.Deserialize<Dictionary<string, string>>(c.RowData) ?? new()).ToList();
                    
                    ImportResult result;
                    if (entityType == "User")
                    {
                        result = await _importExecution.ExecuteUserImportAsync(uploadId, session.Id, rows, mappings);
                    }
                    else if (templateName == "contractDashboard" || templateName == "consultorDashboard")
                    {
                        result = await _importExecution.ExecuteContractDashboardImportAsync(uploadId, session.Id, rows, mappings, skipMissingContractNumber, allowAutoCreateGroups, allowAutoCreatePVs, updateMatriculaOnExisting, updateTotalAmountOnExisting, updateStartDateOnExisting, captureCustomerDetails: templateName == "consultorDashboard");
                    }
                    else
                    {
                        result = await _importExecution.ExecuteContractImportAsync(uploadId, session.Id, rows, mappings, dateFormat, skipMissingContractNumber, allowAutoCreateGroups, allowAutoCreatePVs);
                    }

                    totalResult.ProcessedRows += result.ProcessedRows;
                    totalResult.FailedRows += result.FailedRows;
                    totalResult.Errors.AddRange(result.Errors);
                    totalResult.Warnings.AddRange(result.Warnings);
                    totalResult.CreatedGroups.AddRange(result.CreatedGroups);
                    totalResult.CreatedPVs.AddRange(result.CreatedPVs);
                    totalResult.MatriculaChanges.AddRange(result.MatriculaChanges);
                    totalResult.DesistenteContractNumbers.AddRange(result.DesistenteContractNumbers);
                    totalResult.FailedRowsDetails.AddRange(result.FailedRowsDetails);

                    session.ProcessedRows = totalResult.ProcessedRows;
                    session.FailedRows = totalResult.FailedRows;
                    await _sessionRepository.UpdateAsync(session);

                    _context.ChangeTracker.Clear();
                }

                session.Status = totalResult.FailedRows > 0 ? "completed_with_errors" : "completed";
                session.CompletedAt = DateTime.UtcNow;
                session.ProcessedRows = totalResult.ProcessedRows;
                session.FailedRows = totalResult.FailedRows;
                await _sessionRepository.UpdateAsync(session);

                if (!string.IsNullOrWhiteSpace(request?.FileHash))
                {
                    try
                    {
                        var uploader = session.UploadedBy ?? await _context.Users.FirstOrDefaultAsync(u => u.InternalId == session.UploadedByUserInternalId);
                        await _fileHashCacheService.SaveHashMetadataAsync(new FileHashMetadata
                        {
                            FileHash = request.FileHash,
                            FileName = session.FileName,
                            FileSize = 0,
                            UploadedByEmail = uploader?.Email ?? "",
                            UploadedByName = uploader?.Name ?? "",
                            UploadedAt = session.CompletedAt ?? DateTime.UtcNow,
                            TotalRows = session.TotalRows,
                            UploadId = session.UploadId
                        });
                    }
                    catch (Exception hashEx)
                    {
                        Console.WriteLine($"[ConfirmImportInternal] Non-fatal: failed to cache file hash: {hashEx.Message}");
                    }
                }

                // Purge staging rows — data is already committed to target tables.
                // Best-effort: do not fail the request if cleanup errors.
                try
                {
                    await _context.ImportRows
                        .Where(r => r.ImportSessionId == session.Id)
                        .ExecuteDeleteAsync();
                }
                catch (Exception cleanupEx)
                {
                    Console.WriteLine($"[ImportRows Cleanup] Non-fatal: failed to delete rows for session {session.Id}: {cleanupEx.Message}");
                }

                var successMessage = totalResult.FailedRows > 0 
                    ? $"Importação concluída com {totalResult.FailedRows} erros. {totalResult.ProcessedRows} itens criados."
                    : $"Importação concluída com sucesso. {totalResult.ProcessedRows} itens criados.";

                // Build structured matricula-change warning for the frontend
                if (totalResult.MatriculaChanges.Any())
                {
                    var contractList  = string.Join(", ", totalResult.MatriculaChanges.Select(c => c.ContractNumber));
                    var newMatriculas = string.Join(", ", totalResult.MatriculaChanges.Select(c => c.NewMatricula).Distinct());
                    totalResult.Warnings.Add(
                        $"Detectamos uma alteração de matrículas para estes contratos: {contractList}. " +
                        $"Em alguns casos, os usuários atribuídos a estes contratos devem ser vinculados à(s) nova(s) matrícula(s): {newMatriculas}.");
                }

                return Ok(new ApiResponse<ImportStatusResponse>
                {
                    Success = true,
                    Data = new ImportStatusResponse
                    {
                        UploadId = uploadId,
                        Status = session.Status,
                        TotalRows = session.TotalRows,
                        ProcessedRows = totalResult.ProcessedRows,
                        FailedRows = totalResult.FailedRows,
                        UnresolvedUsers = new List<UnresolvedUserInfo>(),
                        CreatedGroups = totalResult.CreatedGroups.Distinct().ToList(),
                        CreatedPVs = totalResult.CreatedPVs.Distinct().ToList(),
                        Errors = totalResult.Errors,
                        Warnings = totalResult.Warnings,
                        DesistenteContractNumbers = totalResult.DesistenteContractNumbers,
                        MatriculaChanges = totalResult.MatriculaChanges
                            .Select(c => new MatriculaChangeInfo
                            {
                                ContractNumber = c.ContractNumber,
                                OldMatricula   = c.OldMatricula,
                                NewMatricula   = c.NewMatricula
                            }).ToList(),
                        FailedRowsDetails = totalResult.FailedRowsDetails
                    },
                    Message = successMessage
                });
            }
            catch (Exception ex)
            {
                // ⚠️ Clear any pending tracked entities that caused the failure.
                // Without this, the subsequent SaveChangesAsync for the session status update
                // will attempt to replay the same failed entities and throw again.
                _context.ChangeTracker.Clear();

                session.Status = "failed";
                await _sessionRepository.UpdateAsync(session);

                // Best-effort cleanup on failure too — rows are no longer usable.
                try
                {
                    await _context.ImportRows
                        .Where(r => r.ImportSessionId == session.Id)
                        .ExecuteDeleteAsync();
                }
                catch { /* non-fatal */ }

                return BadRequest(new ApiResponse<ImportStatusResponse> { Success = false, Message = $"Error executing import: {ex.Message}" });
            }
        }

        #endregion

        #region Status Validation

        [HttpPost("{uploadId}/validate-status")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<StatusValidationResponse>>> ValidateStatusColumn(
            string uploadId, [FromBody] ValidateStatusRequest request)
        {
            var session = await _sessionRepository.GetByUploadIdAsync(uploadId);
            if (session == null)
            {
                return NotFound(new ApiResponse<StatusValidationResponse>
                {
                    Success = false,
                    Message = "Import session not found"
                });
            }

            if (string.IsNullOrWhiteSpace(request.ColumnName))
            {
                return BadRequest(new ApiResponse<StatusValidationResponse>
                {
                    Success = false,
                    Message = "Column name is required"
                });
            }

            try
            {
                var rows = await _context.ImportRows
                    .Where(r => r.ImportSessionId == session.Id)
                    .OrderBy(r => r.RowIndex)
                    .Take(50)
                    .ToListAsync();

                var invalidValues = new List<string>();
                var unrecognizedValues = new List<string>();
                var sampleValues = new List<string>();
                int validCount = 0;
                int nullCount = 0;

                foreach (var importRow in rows)
                {
                    var rowData = System.Text.Json.JsonSerializer
                        .Deserialize<Dictionary<string, string>>(importRow.RowData) ?? new();

                    if (!rowData.TryGetValue(request.ColumnName, out var rawValue)
                        || string.IsNullOrWhiteSpace(rawValue))
                    {
                        nullCount++;
                        continue;
                    }

                    var trimmed = rawValue.Trim();
                    if (sampleValues.Count < 5 && !sampleValues.Contains(trimmed))
                        sampleValues.Add(trimmed);

                    var mapped = _validation.MapStatus(trimmed);
                    bool isWarningStatus = mapped == ContractStatus.NaoDefinido.ToApiString() &&
                                           !trimmed.Equals("NaoDefinido", StringComparison.OrdinalIgnoreCase) &&
                                           !trimmed.Equals("Não definido", StringComparison.OrdinalIgnoreCase);
                    
                    if (mapped == null)
                    {
                        if (!invalidValues.Contains(trimmed))
                            invalidValues.Add(trimmed);
                    }
                    else if (isWarningStatus)
                    {
                        if (!unrecognizedValues.Contains(trimmed))
                            unrecognizedValues.Add(trimmed);
                        validCount++;
                    }
                    else
                    {
                        validCount++;
                    }
                }

                // If every row has a null/empty status value the column is almost certainly wrong
                bool allNull = validCount == 0 && invalidValues.Count == 0 && unrecognizedValues.Count == 0 && nullCount > 0;
                if (allNull)
                    invalidValues.Add("(vazio — coluna sem valores de status)");

                return Ok(new ApiResponse<StatusValidationResponse>
                {
                    Success = true,
                    Data = new StatusValidationResponse
                    {
                        IsValid = invalidValues.Count == 0,
                        InvalidValues = invalidValues,
                        UnrecognizedValues = unrecognizedValues,
                        SampleValues = sampleValues,
                        ValidCount = validCount,
                        TotalChecked = rows.Count
                    },
                    Message = "Status validation complete"
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new ApiResponse<StatusValidationResponse>
                {
                    Success = false,
                    Message = $"Error validating status column: {ex.Message}"
                });
            }
        }

        #endregion

        #region Status and Management

        [HttpGet("{uploadId}/status")]
        [HttpGet("dashboard/{uploadId}/status")]
        [HttpGet("contracts/{uploadId}/status")]
        [HttpGet("users/{uploadId}/status")]
        [HasPermission("imports:execute")]
        public async Task<ActionResult<ApiResponse<ImportStatusResponse>>> GetStatus(string uploadId)
        {
            var session = await _sessionRepository.GetByUploadIdAsync(uploadId);
            if (session == null)
            {
                return NotFound(new ApiResponse<ImportStatusResponse>
                {
                    Success = false,
                    Message = "Import session not found"
                });
            }

            var response = new ImportStatusResponse
            {
                UploadId = uploadId,
                Status = session.Status,
                TotalRows = session.TotalRows,
                ProcessedRows = session.ProcessedRows,
                FailedRows = session.FailedRows,
                UnresolvedUsers = new List<UnresolvedUserInfo>()
            };

            return Ok(new ApiResponse<ImportStatusResponse>
            {
                Success = true,
                Data = response,
                Message = "Status retrieved successfully"
            });
        }

        [HttpDelete("{uploadId}")]
        [HasPermission("imports:rollback")]
        public async Task<ActionResult<ApiResponse<object>>> DeleteByUploadId(string uploadId)
        {
            var contracts = await _contractRepository.GetByUploadIdAsync(uploadId);
            
            if (!contracts.Any())
            {
                return NotFound(new ApiResponse<object>
                {
                    Success = false,
                    Message = "No contracts found for this upload ID"
                });
            }

            foreach (var contract in contracts)
            {
                contract.IsActive = false;
                await _contractRepository.UpdateAsync(contract);
            }

            return Ok(new ApiResponse<object>
            {
                Success = true,
                Message = $"Successfully deleted {contracts.Count} contracts"
            });
        }

        [HttpGet("sessions")]
        [HasPermission("imports:history")]
        public async Task<ActionResult<ApiResponse<List<object>>>> GetSessions()
        {
            var sessions = await _sessionRepository.GetAllAsync();

            var response = sessions.Select(s => new
            {
                s.Id,
                s.UploadId,
                s.FileName,
                s.FileType,
                TemplateName = s.Template?.Name,
                UploadedBy = s.UploadedBy?.Name,
                s.Status,
                s.TotalRows,
                s.ProcessedRows,
                s.FailedRows,
                s.CreatedAt,
                s.CompletedAt
            }).ToList<object>();

            return Ok(new ApiResponse<List<object>>
            {
                Success = true,
                Data = response,
                Message = "Sessions retrieved successfully"
            });
        }

        #endregion

        #region Helper Methods

        private Guid GetCurrentUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(userIdClaim, out var userId) ? userId : Guid.Empty;
        }

        private ImportTemplateResponse MapToTemplateResponse(ImportTemplate template)
        {
            return new ImportTemplateResponse
            {
                Id = template.Id,
                Name = template.Name,
                EntityType = template.EntityType,
                Description = template.Description,
                RequiredFields = JsonSerializer.Deserialize<List<string>>(template.RequiredFields) ?? new(),
                OptionalFields = JsonSerializer.Deserialize<List<string>>(template.OptionalFields) ?? new(),
                DefaultMappings = JsonSerializer.Deserialize<Dictionary<string, string>>(template.DefaultMappings) ?? new(),
                IsActive = template.IsActive,
                CreatedAt = template.CreatedAt
            };
        }

        #endregion
    }
}
