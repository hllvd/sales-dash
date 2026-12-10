using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;
using SalesApp.Utils;

namespace SalesApp.Services
{
    public class ApprovalService : IApprovalService
    {
        private readonly AppDbContext _context;
        private readonly IUserHierarchyService _hierarchyService;
        private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

        public ApprovalService(AppDbContext context, IUserHierarchyService hierarchyService)
        {
            _context = context;
            _hierarchyService = hierarchyService;
        }

        public async Task<ApprovalRequestResponse> CreateAsync(Guid requesterId, CreateApprovalRequestDto dto)
        {
            var requester = await _context.Users.FirstOrDefaultAsync(u => u.Id == requesterId && u.IsActive);
            if (requester == null)
            {
                throw new ArgumentException("Solicitante não encontrado ou inativo.");
            }

            // Validate request type and payload
            if (dto.RequestType == ApprovalRequestType.ChangeParentEmail)
            {
                var payload = JsonSerializer.Deserialize<ChangeParentEmailPayload>(dto.PayloadJson, _jsonOptions);
                if (string.IsNullOrWhiteSpace(payload?.NewParentEmail))
                {
                    throw new ArgumentException("E-mail do novo superior é obrigatório.");
                }

                var email = payload.NewParentEmail.Trim();
                if (!System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
                {
                    throw new ArgumentException("Formato de e-mail inválido.");
                }

                var parentUser = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower() && u.IsActive);
                if (parentUser == null)
                {
                    throw new ArgumentException($"Usuário com o e-mail '{payload.NewParentEmail}' não foi encontrado ou está inativo.");
                }

                var validationError = await _hierarchyService.ValidateHierarchyChangeAsync(requesterId, parentUser.Id);
                if (!string.IsNullOrEmpty(validationError))
                {
                    throw new InvalidOperationException(validationError);
                }
            }
            else if (dto.RequestType == ApprovalRequestType.RequestMatricula || dto.RequestType == ApprovalRequestType.AdminRequestMatricula)
            {
                var payload = JsonSerializer.Deserialize<RequestMatriculaPayload>(dto.PayloadJson, _jsonOptions);
                if (string.IsNullOrWhiteSpace(payload?.MatriculaNumber))
                {
                    throw new ArgumentException("Número da matrícula é obrigatório.");
                }

                if (!System.Text.RegularExpressions.Regex.IsMatch(payload.MatriculaNumber.Trim(), @"^\d+$"))
                {
                    throw new ArgumentException("A matrícula deve conter apenas números.");
                }

                var normalizedNumber = NormalizationUtils.NormalizeNumber(payload.MatriculaNumber);
                if (string.IsNullOrEmpty(normalizedNumber))
                {
                    throw new ArgumentException("Número da matrícula inválido.");
                }
            }
            else if (dto.RequestType == ApprovalRequestType.RequestAdminRole)
            {
                var isAlreadyAdmin = requester.RoleId == (int)RoleId.Admin || requester.RoleId == (int)RoleId.SuperAdmin;
                if (isAlreadyAdmin)
                {
                    throw new InvalidOperationException("Você já possui a função de Administrador ou SuperAdmin.");
                }
            }
            else if (dto.RequestType == ApprovalRequestType.RequestClassificationLevel)
            {
                var payload = JsonSerializer.Deserialize<RequestClassificationLevelPayload>(dto.PayloadJson, _jsonOptions);
                if (payload == null || payload.LevelId <= 0)
                {
                    throw new ArgumentException("O nível de classificação é obrigatório.");
                }
                if (payload.StartDate == default)
                {
                    throw new ArgumentException("A data de início é obrigatória.");
                }
                var level = await _context.ClassificationLevels.FirstOrDefaultAsync(l => l.Id == payload.LevelId);
                if (level == null)
                {
                    throw new ArgumentException($"Nível de classificação com o ID '{payload.LevelId}' não foi encontrado.");
                }
            }
            else if (dto.RequestType == ApprovalRequestType.CreateTeam)
            {
                var payload = JsonSerializer.Deserialize<CreateTeamPayload>(dto.PayloadJson, _jsonOptions);
                if (string.IsNullOrWhiteSpace(payload?.TeamName))
                {
                    throw new ArgumentException("O nome da equipe é obrigatório.");
                }

                var trimmedName = payload.TeamName.Trim();
                if (await _context.Teams.AnyAsync(t => t.Name.ToLower() == trimmedName.ToLower()))
                {
                    throw new InvalidOperationException("Nome da equipe já existe.");
                }

                if (!string.IsNullOrWhiteSpace(payload.NewEmail))
                {
                    var normalizedEmail = payload.NewEmail.Trim().ToLowerInvariant();
                    if (!System.Text.RegularExpressions.Regex.IsMatch(normalizedEmail, @"^[^@\s]+@autorizadoademicon\.com\.br$"))
                    {
                        throw new ArgumentException("O e-mail institucional deve ter o domínio @autorizadoademicon.com.br.");
                    }

                    if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail && u.InternalId != requester.InternalId))
                    {
                        throw new InvalidOperationException("O e-mail informado já está em uso por outro usuário.");
                    }
                }
            }
            else if (dto.RequestType == ApprovalRequestType.RequestContractTransfer)
            {
                var payload = JsonSerializer.Deserialize<RequestContractTransferPayload>(dto.PayloadJson, _jsonOptions);
                if (string.IsNullOrWhiteSpace(payload?.ContractNumber))
                {
                    throw new ArgumentException("Número do contrato é obrigatório.");
                }

                var normalizedNumber = NormalizationUtils.NormalizeNumber(payload.ContractNumber);
                if (string.IsNullOrEmpty(normalizedNumber))
                {
                    throw new ArgumentException("Número do contrato inválido.");
                }

                var contract = await _context.Contracts
                    .Include(c => c.User)
                    .FirstOrDefaultAsync(c => c.ContractNumber == normalizedNumber && c.IsActive);

                if (contract == null)
                {
                    throw new KeyNotFoundException($"Contrato '{normalizedNumber}' não encontrado.");
                }

                if (contract.UserInternalId == requester.InternalId)
                {
                    throw new InvalidOperationException("Este contrato já está atribuído a você.");
                }

                if (!contract.UserInternalId.HasValue)
                {
                    throw new InvalidOperationException("Este contrato não possui outro consultor atribuído. Você pode atribuí-lo diretamente.");
                }

                var existingPending = await _context.ApprovalRequests
                    .Where(r => r.RequestType == ApprovalRequestType.RequestContractTransfer && r.Status == ApprovalRequestStatus.Pending)
                    .ToListAsync();

                var duplicate = existingPending.Any(r =>
                {
                    var p = JsonSerializer.Deserialize<RequestContractTransferPayload>(r.PayloadJson, _jsonOptions);
                    return p != null && NormalizationUtils.NormalizeNumber(p.ContractNumber) == normalizedNumber;
                });

                if (duplicate)
                {
                    throw new InvalidOperationException($"Já existe uma solicitação de transferência pendente para o contrato '{normalizedNumber}'.");
                }

                payload.ContractNumber = normalizedNumber;
                payload.ContractId = contract.Id;
                payload.CurrentUserId = contract.User?.Id;
                payload.CurrentUserName = contract.User?.Name;
                dto.PayloadJson = JsonSerializer.Serialize(payload, _jsonOptions);
            }
            else
            {
                throw new ArgumentException($"Tipo de solicitação inválido: {dto.RequestType}");
            }

            var request = new ApprovalRequest
            {
                RequestType = dto.RequestType,
                RequesterId = requesterId,
                Status = ApprovalRequestStatus.Pending,
                PayloadJson = dto.PayloadJson,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.ApprovalRequests.Add(request);
            await _context.SaveChangesAsync();

            // Re-fetch with nav properties
            var created = await _context.ApprovalRequests
                .Include(r => r.Requester)
                .FirstAsync(r => r.Id == request.Id);

            return MapToResponse(created);
        }

        public async Task<List<ApprovalRequestResponse>> GetPendingAsync(Guid callerId, string callerRole)
        {
            var callerUser = await _context.Users.FirstOrDefaultAsync(u => u.Id == callerId && u.IsActive);
            if (callerUser == null) return new List<ApprovalRequestResponse>();

            var list = await _context.ApprovalRequests
                .Include(r => r.Requester)
                .Include(r => r.Approver)
                .Where(r => r.Status == ApprovalRequestStatus.Pending)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var allowed = new List<ApprovalRequest>();
            foreach (var req in list)
            {
                if (await CanUserApproveRequestAsync(req, callerId, callerRole, callerUser))
                {
                    allowed.Add(req);
                }
            }

            return allowed.Select(MapToResponse).ToList();
        }

        public async Task<List<ApprovalRequestResponse>> GetMyRequestsAsync(Guid requesterId)
        {
            var list = await _context.ApprovalRequests
                .Include(r => r.Requester)
                .Include(r => r.Approver)
                .Where(r => r.RequesterId == requesterId)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            return list.Select(MapToResponse).ToList();
        }

        public async Task<ApprovalRequestResponse> ResolveAsync(int requestId, Guid approverId, string approverRole, ResolveApprovalDto dto)
        {
            var approverUser = await _context.Users.FirstOrDefaultAsync(u => u.Id == approverId && u.IsActive);
            if (approverUser == null)
            {
                throw new UnauthorizedAccessException("Usuário aprovador não encontrado ou inativo.");
            }

            var request = await ResolveSingleInternalAsync(requestId, approverId, approverRole, approverUser, dto);

            var updated = await _context.ApprovalRequests
                .Include(r => r.Requester)
                .Include(r => r.Approver)
                .FirstAsync(r => r.Id == request.Id);

            return MapToResponse(updated);
        }

        public async Task<ResolveBatchApprovalResult> ResolveBatchAsync(Guid approverId, string approverRole, ResolveBatchApprovalDto dto)
        {
            if (dto.RequestIds == null || dto.RequestIds.Count == 0)
            {
                throw new ArgumentException("Nenhuma solicitação informada para processamento em lote.");
            }

            var approverUser = await _context.Users.FirstOrDefaultAsync(u => u.Id == approverId && u.IsActive);
            if (approverUser == null)
            {
                throw new UnauthorizedAccessException("Usuário aprovador não encontrado ou inativo.");
            }

            var result = new ResolveBatchApprovalResult
            {
                TotalRequested = dto.RequestIds.Count
            };

            var resolveDto = new ResolveApprovalDto
            {
                Action = dto.Action,
                Comment = dto.Comment
            };

            foreach (var requestId in dto.RequestIds.Distinct())
            {
                try
                {
                    await ResolveSingleInternalAsync(requestId, approverId, approverRole, approverUser, resolveDto);
                    result.SuccessCount++;
                    result.SucceededIds.Add(requestId);
                }
                catch (Exception ex)
                {
                    result.FailureCount++;
                    result.Failures.Add(new BatchFailureItem
                    {
                        RequestId = requestId,
                        ErrorMessage = ex.Message
                    });
                }
            }

            return result;
        }

        private async Task<ApprovalRequest> ResolveSingleInternalAsync(int requestId, Guid approverId, string approverRole, User approverUser, ResolveApprovalDto dto)
        {
            var request = await _context.ApprovalRequests
                .Include(r => r.Requester)
                .Include(r => r.Approver)
                .FirstOrDefaultAsync(r => r.Id == requestId);

            if (request == null)
            {
                throw new KeyNotFoundException("Solicitação não encontrada.");
            }

            if (request.Status != ApprovalRequestStatus.Pending)
            {
                throw new InvalidOperationException("Esta solicitação já foi processada.");
            }

            if (!await CanUserApproveRequestAsync(request, approverId, approverRole, approverUser))
            {
                throw new UnauthorizedAccessException("Você não possui permissão para aprovar ou rejeitar esta solicitação.");
            }

            if (ApprovalRequestAction.IsApprove(dto.Action))
            {
                var useTransaction = _context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"
                                     && _context.Database.CurrentTransaction == null;
                await using var transaction = useTransaction
                    ? await _context.Database.BeginTransactionAsync()
                    : null;

                request.Status = ApprovalRequestStatus.Approved;
                request.ApproverId = approverId;
                request.ApproverComment = dto.Comment;
                request.UpdatedAt = DateTime.UtcNow;

                // Execute action immediately (One-step approval)
                await ExecuteActionAsync(request);

                // TODO: notify requester via email/in-app notification
                await _context.SaveChangesAsync();

                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }

                return request;
            }
            else if (ApprovalRequestAction.IsReject(dto.Action))
            {
                request.Status = ApprovalRequestStatus.Rejected;
                request.ApproverId = approverId;
                request.ApproverComment = dto.Comment;
                request.UpdatedAt = DateTime.UtcNow;

                // TODO: notify requester via email/in-app notification
            }
            else if (ApprovalRequestAction.IsLater(dto.Action))
            {
                // Stays Pending indefinitely as requested
                request.ApproverComment = dto.Comment;
                request.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                throw new ArgumentException($"Ação inválida: {dto.Action}");
            }

            await _context.SaveChangesAsync();
            return request;
        }

        private async Task<bool> CanUserApproveRequestAsync(ApprovalRequest request, Guid callerId, string callerRole, User callerUser)
        {
            var isSuperAdmin = callerRole.ToLower() == "superadmin" || callerRole == "1";
            if (isSuperAdmin) return true;

            // 1. ChangeParentEmail
            if (request.RequestType == ApprovalRequestType.ChangeParentEmail)
            {
                var payload = JsonSerializer.Deserialize<ChangeParentEmailPayload>(request.PayloadJson, _jsonOptions);
                if (payload != null && !string.IsNullOrWhiteSpace(payload.NewParentEmail))
                {
                    var targetParent = await _context.Users
                        .Include(u => u.Role)
                        .FirstOrDefaultAsync(u => u.Email.ToLower() == payload.NewParentEmail.Trim().ToLower() && u.IsActive);

                    if (targetParent != null)
                    {
                        var isParentSuperAdmin = targetParent.RoleId == 1 ||
                                                 (targetParent.Role != null && targetParent.Role.Name.ToLower() == "superadmin");
                        if (isParentSuperAdmin)
                        {
                            // Only superadmins can approve requests targeting a superadmin as parent
                            // (superadmin callers already returned true above)
                            return false;
                        }

                        var isParentAdmin = targetParent.RoleId == 2 ||
                                            (targetParent.Role != null && targetParent.Role.Name.ToLower() == "admin");
                        if (isParentAdmin)
                        {
                            // If the target parentEmail is an admin, ONLY that parentEmail user (and superadmins) can accept/deny
                            return callerId == targetParent.Id;
                        }
                    }
                }
            }


            // 2. RequestMatricula & AdminRequestMatricula
            if (request.RequestType == ApprovalRequestType.RequestMatricula || request.RequestType == ApprovalRequestType.AdminRequestMatricula)
            {
                var payload = JsonSerializer.Deserialize<RequestMatriculaPayload>(request.PayloadJson, _jsonOptions);
                if (payload != null && !string.IsNullOrWhiteSpace(payload.MatriculaNumber))
                {
                    var normNumber = NormalizationUtils.NormalizeNumber(payload.MatriculaNumber);
                    var matricula = await _context.Matriculas.FirstOrDefaultAsync(m => m.MatriculaNumber == normNumber);
                    if (matricula != null)
                    {
                        var ownerLink = await _context.UserMatriculas
                            .Include(um => um.User)
                            .FirstOrDefaultAsync(um => um.MatriculaId == matricula.Id && um.IsOwner && um.IsActive);

                        if (ownerLink != null && ownerLink.User != null && ownerLink.User.Id == callerId)
                        {
                            return true;
                        }
                    }
                }
            }

            // 3. RequestContractTransfer
            if (request.RequestType == ApprovalRequestType.RequestContractTransfer)
            {
                var payload = JsonSerializer.Deserialize<RequestContractTransferPayload>(request.PayloadJson, _jsonOptions);
                if (payload != null && !string.IsNullOrWhiteSpace(payload.ContractNumber))
                {
                    var normNumber = NormalizationUtils.NormalizeNumber(payload.ContractNumber);
                    var contract = await _context.Contracts.FirstOrDefaultAsync(c => c.ContractNumber == normNumber && c.IsActive);
                    if (contract != null)
                    {
                        // 1) Superior imediato do solicitante
                        var requesterUser = await _context.Users.FirstOrDefaultAsync(u => u.Id == request.RequesterId);
                        if (requesterUser?.ParentUserId == callerId)
                        {
                            return true;
                        }

                        // 2) Dono da matrícula atual do contrato
                        if (contract.MatriculaId.HasValue)
                        {
                            var isMatriculaOwner = await _context.UserMatriculas
                                .AnyAsync(um => um.MatriculaId == contract.MatriculaId.Value &&
                                                um.IsOwner &&
                                                um.IsActive &&
                                                um.User != null &&
                                                um.User.Id == callerId);

                            if (isMatriculaOwner)
                            {
                                return true;
                            }
                        }
                    }
                }
                return false;
            }

            // Fallback: Hierarchy check (requester is descendant of caller)
            var descendantIds = await _hierarchyService.GetDescendantIdsAsync(callerId);
            return descendantIds.Contains(request.RequesterId);
        }

        private async Task ExecuteActionAsync(ApprovalRequest request)
        {
            var requester = await _context.Users.FirstAsync(u => u.Id == request.RequesterId);

            if (request.RequestType == ApprovalRequestType.ChangeParentEmail)
            {
                var payload = JsonSerializer.Deserialize<ChangeParentEmailPayload>(request.PayloadJson, _jsonOptions);
                if (payload == null || string.IsNullOrWhiteSpace(payload.NewParentEmail))
                {
                    throw new InvalidOperationException("Payload de alteração de e-mail do superior inválido.");
                }

                var parentUser = await _context.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == payload.NewParentEmail.Trim().ToLower() && u.IsActive);
                if (parentUser == null)
                {
                    throw new InvalidOperationException($"Usuário superior com e-mail '{payload.NewParentEmail}' não encontrado.");
                }

                var validationError = await _hierarchyService.ValidateHierarchyChangeAsync(request.RequesterId, parentUser.Id);
                if (!string.IsNullOrEmpty(validationError))
                {
                    throw new InvalidOperationException(validationError);
                }

                requester.ParentUserId = parentUser.Id;
                requester.UpdatedAt = DateTime.UtcNow;
            }
            else if (request.RequestType == ApprovalRequestType.RequestMatricula || request.RequestType == ApprovalRequestType.AdminRequestMatricula)
            {
                var payload = JsonSerializer.Deserialize<RequestMatriculaPayload>(request.PayloadJson, _jsonOptions);
                if (payload == null || string.IsNullOrWhiteSpace(payload.MatriculaNumber))
                {
                    throw new InvalidOperationException("Payload de solicitação de matrícula inválido.");
                }

                var normNumber = NormalizationUtils.NormalizeNumber(payload.MatriculaNumber);

                var matricula = await _context.Matriculas.FirstOrDefaultAsync(m => m.MatriculaNumber == normNumber);
                if (matricula == null)
                {
                    matricula = new Matricula
                    {
                        MatriculaNumber = normNumber,
                        Status = "active",
                        StartDate = DateTime.UtcNow,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.Matriculas.Add(matricula);
                    await _context.SaveChangesAsync();
                }

                var isOwner = request.RequestType == ApprovalRequestType.AdminRequestMatricula;

                if (isOwner)
                {
                    if (_context.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory")
                    {
                        var existingOwners = await _context.UserMatriculas
                            .Where(um => um.MatriculaId == matricula.Id && um.IsOwner && um.UserInternalId != requester.InternalId)
                            .ToListAsync();

                        foreach (var owner in existingOwners)
                        {
                            owner.IsOwner = false;
                            owner.UpdatedAt = DateTime.UtcNow;
                        }
                    }
                    else
                    {
                        // Clear competing owners directly in SQL before updating/inserting the new owner
                        // so EF Core cannot batch IsOwner=1 before IsOwner=0 and violate IX_UserMatriculas_MatriculaId.
                        await _context.UserMatriculas
                            .Where(um => um.MatriculaId == matricula.Id && um.IsOwner && um.UserInternalId != requester.InternalId)
                            .ExecuteUpdateAsync(s => s
                                .SetProperty(um => um.IsOwner, false)
                                .SetProperty(um => um.UpdatedAt, DateTime.UtcNow));

                        foreach (var entry in _context.ChangeTracker.Entries<UserMatricula>()
                            .Where(e => e.Entity.MatriculaId == matricula.Id
                                     && e.Entity.IsOwner
                                     && e.Entity.UserInternalId != requester.InternalId)
                            .ToList())
                        {
                            entry.State = EntityState.Detached;
                        }
                    }
                }

                var existingLink = await _context.UserMatriculas
                    .FirstOrDefaultAsync(um => um.UserInternalId == requester.InternalId && um.MatriculaId == matricula.Id);

                if (existingLink == null)
                {
                    var userMatricula = new UserMatricula
                    {
                        UserInternalId = requester.InternalId,
                        MatriculaId = matricula.Id,
                        IsOwner = isOwner,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };
                    _context.UserMatriculas.Add(userMatricula);
                }
                else
                {
                    existingLink.IsOwner = isOwner;
                    existingLink.IsActive = true;
                    existingLink.UpdatedAt = DateTime.UtcNow;
                }
            }
            else if (request.RequestType == ApprovalRequestType.RequestAdminRole)
            {
                requester.RoleId = (int)RoleId.Admin;
                requester.UpdatedAt = DateTime.UtcNow;
            }
            else if (request.RequestType == ApprovalRequestType.RequestClassificationLevel)
            {
                var payload = JsonSerializer.Deserialize<RequestClassificationLevelPayload>(request.PayloadJson, _jsonOptions);
                if (payload == null || payload.LevelId <= 0 || payload.StartDate == default)
                {
                    throw new InvalidOperationException("Payload de solicitação de nível de classificação inválido.");
                }

                var currentActive = await _context.UserClassifications
                    .FirstOrDefaultAsync(uc => uc.UserInternalId == requester.InternalId && uc.EndDate == null);

                if (currentActive != null)
                {
                    currentActive.EndDate = payload.PreviousEndDate ?? payload.StartDate;
                    currentActive.UpdatedAt = DateTime.UtcNow;
                }

                var newAssignment = new UserClassification
                {
                    UserInternalId = requester.InternalId,
                    LevelId = payload.LevelId,
                    StartDate = payload.StartDate,
                    EndDate = null,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.UserClassifications.Add(newAssignment);
            }
            else if (request.RequestType == ApprovalRequestType.CreateTeam)
            {
                var payload = JsonSerializer.Deserialize<CreateTeamPayload>(request.PayloadJson, _jsonOptions);
                if (payload == null || string.IsNullOrWhiteSpace(payload.TeamName))
                {
                    throw new InvalidOperationException("Payload de criação de equipe inválido.");
                }

                var trimmedName = payload.TeamName.Trim();
                if (await _context.Teams.AnyAsync(t => t.Name.ToLower() == trimmedName.ToLower()))
                {
                    throw new InvalidOperationException("Nome da equipe já existe.");
                }

                if (!string.IsNullOrWhiteSpace(payload.NewEmail))
                {
                    var normalizedEmail = payload.NewEmail.Trim().ToLowerInvariant();
                    if (!System.Text.RegularExpressions.Regex.IsMatch(normalizedEmail, @"^[^@\s]+@autorizadoademicon\.com\.br$"))
                    {
                        throw new InvalidOperationException("O e-mail institucional deve ter o domínio @autorizadoademicon.com.br.");
                    }

                    if (await _context.Users.AnyAsync(u => u.Email.ToLower() == normalizedEmail && u.InternalId != requester.InternalId))
                    {
                        throw new InvalidOperationException("O e-mail informado já está em uso por outro usuário.");
                    }

                    requester.Email = normalizedEmail;
                }

                var team = new Team
                {
                    Name = trimmedName,
                    OwnerUserInternalId = requester.InternalId,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.Teams.Add(team);
                await _context.SaveChangesAsync();

                var userTeam = new UserTeam
                {
                    TeamId = team.Id,
                    UserInternalId = requester.InternalId,
                    StartDate = DateTime.UtcNow,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };
                _context.UserTeams.Add(userTeam);

                if (requester.RoleId == (int)RoleId.User)
                {
                    requester.RoleId = (int)RoleId.Admin;
                }
                requester.UpdatedAt = DateTime.UtcNow;
            }
            else if (request.RequestType == ApprovalRequestType.RequestContractTransfer)
            {
                var payload = JsonSerializer.Deserialize<RequestContractTransferPayload>(request.PayloadJson, _jsonOptions);
                if (payload == null || string.IsNullOrWhiteSpace(payload.ContractNumber))
                {
                    throw new InvalidOperationException("Payload de solicitação de transferência de contrato inválido.");
                }

                var normNumber = NormalizationUtils.NormalizeNumber(payload.ContractNumber);
                var contract = await _context.Contracts.FirstOrDefaultAsync(c => c.ContractNumber == normNumber && c.IsActive);
                if (contract == null)
                {
                    throw new InvalidOperationException($"Contrato '{normNumber}' não encontrado.");
                }

                // Transfer contract to requester while preserving original MatriculaId
                contract.UserInternalId = requester.InternalId;
                contract.User = requester;
                contract.UpdatedAt = DateTime.UtcNow;
            }
        }

        private static ApprovalRequestResponse MapToResponse(ApprovalRequest request)
        {
            return new ApprovalRequestResponse
            {
                Id = request.Id,
                RequestType = request.RequestType,
                RequesterId = request.RequesterId,
                RequesterName = request.Requester?.Name ?? string.Empty,
                RequesterEmail = request.Requester?.Email ?? string.Empty,
                ApproverId = request.ApproverId,
                ApproverName = request.Approver?.Name,
                Status = request.Status,
                PayloadJson = request.PayloadJson,
                ApproverComment = request.ApproverComment,
                CreatedAt = request.CreatedAt,
                UpdatedAt = request.UpdatedAt
            };
        }
    }
}
