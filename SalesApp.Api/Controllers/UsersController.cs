using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesApp.DTOs;
using SalesApp.Models;
using SalesApp.Repositories;
using SalesApp.Services;
using SalesApp.Data;
using SalesApp.Attributes;
using SalesApp.Utils;
using System.Security.Claims;
using BCrypt.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SalesApp.Models.Configuration;

namespace SalesApp.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UsersController : ControllerBase
    {
        private readonly IUserRepository _userRepository;
        private readonly IJwtService _jwtService;
        private readonly IUserHierarchyService _hierarchyService;
        private readonly IContractRepository _contractRepository;
        private readonly IRoleRepository _roleRepository;
        private readonly IUserMatriculaRepository _userMatriculaRepository;
        private readonly IMatriculaRepository _matriculaRepository;
        private readonly IConfiguration _configuration;
        private readonly AppDbContext _context;
        private readonly IMessageService _messageService;
        private readonly IEmailService _emailService;
        private readonly IExportService _exportService;
        private readonly ITeamRepository _teamRepository;
        private readonly IUserClassificationRepository _userClassRepository;
        private readonly IUserMetadataRepository _userMetadataRepository;
        private readonly AdminInfoOptions _adminInfo;
        private readonly IUserScopeService _userScopeService;
        
        public UsersController(
            IUserRepository userRepository,
            IJwtService jwtService,
            IUserHierarchyService hierarchyService,
            IContractRepository contractRepository,
            IRoleRepository roleRepository,
            IUserMatriculaRepository userMatriculaRepository,
            IMatriculaRepository matriculaRepository,
            IConfiguration configuration,
            AppDbContext context,
            IMessageService messageService,
            IEmailService emailService,
            IExportService exportService,
            ITeamRepository teamRepository,
            IUserClassificationRepository userClassRepository,
            IUserMetadataRepository userMetadataRepository,
            IOptions<AdminInfoOptions> adminInfoOptions,
            IUserScopeService userScopeService)
        {
            _userRepository = userRepository;
            _jwtService = jwtService;
            _hierarchyService = hierarchyService;
            _contractRepository = contractRepository;
            _roleRepository = roleRepository;
            _userMatriculaRepository = userMatriculaRepository;
            _matriculaRepository = matriculaRepository;
            _configuration = configuration;
            _context = context;
            _messageService = messageService;
            _emailService = emailService;
            _exportService = exportService;
            _teamRepository = teamRepository;
            _userClassRepository = userClassRepository;
            _userMetadataRepository = userMetadataRepository;
            _adminInfo = adminInfoOptions.Value;
            _userScopeService = userScopeService;
        }

        // ── My-Teams endpoint ─────────────────────────────────────────────────

        /// <summary>
        /// Returns the distinct teams the current user belongs to or has belonged to.
        /// Used to populate the team filter on the "My Contracts" page.
        /// </summary>
        [HttpGet("me/teams")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<List<object>>>> GetMyTeams()
        {
            var currentUserId = GetCurrentUserId();
            var user = await _context.Users
                .AsNoTracking()
                .Include(u => u.UserTeams)
                    .ThenInclude(ut => ut.Team)
                .FirstOrDefaultAsync(u => u.Id == currentUserId);

            if (user == null)
                return NotFound(new ApiResponse<List<object>> { Success = false, Message = "User not found" });

            var teams = user.UserTeams
                .Where(ut => ut.Team != null)
                .GroupBy(ut => ut.TeamId)
                .Select(g => new { id = g.Key, name = g.First().Team.Name })
                .OrderBy(t => t.name)
                .ToList<object>();

            return Ok(new ApiResponse<List<object>> { Success = true, Data = teams });
        }

        // ── My-Contracts Export endpoints ────────────────────────────────────

        
        /// <summary>
        /// Queue an async XLSX export scoped strictly to the current user's own contracts.
        /// </summary>
        [HttpPost("me/contracts/export")]
        [Authorize]
        public ActionResult<ApiResponse<ExportJobResponse>> StartMyExport([FromBody] ContractExportRequest request)
        {
            var currentUserId = GetCurrentUserId();
            // Scope: only this user's contracts
            var scope = new Models.UserScopeContext
            {
                IsGlobal = false,
                AllowedUserIds = new HashSet<Guid> { currentUserId }
            };
            // Force filters to current user only — ignore any userId override from body
            request.UserId = currentUserId;
            var requestingUserId = currentUserId.ToString();
            var jobId = _exportService.StartExport(request, scope, requestingUserId);
            var status = _exportService.GetJobStatus(jobId)!;
            return Ok(new ApiResponse<ExportJobResponse> { Success = true, Data = status, Message = "Export started" });
        }

        [HttpGet("me/contracts/export/{jobId}")]
        [Authorize]
        public ActionResult<ApiResponse<ExportJobResponse>> GetMyExportStatus(string jobId)
        {
            var status = _exportService.GetJobStatus(jobId);
            if (status == null)
                return NotFound(new ApiResponse<ExportJobResponse> { Success = false, Message = "Job not found or expired" });
            return Ok(new ApiResponse<ExportJobResponse> { Success = true, Data = status, Message = "OK" });
        }

        [HttpGet("me/contracts/export/{jobId}/download")]
        [Authorize]
        public ActionResult DownloadMyExport(string jobId)
        {
            var requestingUserId = GetCurrentUserId().ToString();
            var bytes = _exportService.GetJobBytes(jobId, requestingUserId);
            if (bytes == null)
                return NotFound(new { success = false, message = "File not ready, expired, or not found" });

            return File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"meus_contratos_{DateTime.UtcNow:yyyyMMdd_HHmm}.xlsx");
        }


        
        [HttpGet("check-email")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<EmailCheckResponse>>> CheckEmail([FromQuery] string email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return BadRequest(new ApiResponse<EmailCheckResponse>
                {
                    Success = false,
                    Message = "Email parameter is required"
                });
            }

            var normalizedEmail = email.ToLowerInvariant().Trim();
            var exists = await _userRepository.EmailExistsAsync(normalizedEmail);

            return Ok(new ApiResponse<EmailCheckResponse>
            {
                Success = true,
                Data = new EmailCheckResponse
                {
                    Exists = exists,
                    ContactPhone = exists ? _adminInfo.ContactPhone : null
                },
                Message = exists ? "User exists" : "User does not exist"
            });
        }

        [HttpGet("autocomplete-parents")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<List<ParentAutocompleteResponse>>>> GetAutocompleteParents([FromQuery] string? search = null)
        {
            var query = _context.Users
                .AsNoTracking()
                .Where(u => u.IsActive);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var normSearch = search.Trim().ToLower();
                query = query.Where(u => u.Name.ToLower().Contains(normSearch) || u.Email.ToLower().Contains(normSearch));
            }

            var users = await query
                .Select(u => new ParentAutocompleteResponse
                {
                    Name = u.Name,
                    Email = u.Email
                })
                .Take(20)
                .ToListAsync();

            return Ok(new ApiResponse<List<ParentAutocompleteResponse>>
            {
                Success = true,
                Data = users,
                Message = "Parents for autocomplete retrieved successfully"
            });
        }

        [HttpPost("admin-register")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<object>>> AdminRegister([FromBody] AdminRegistrationRequest request)
        {
            // Normalize email
            request.Email = request.Email.ToLowerInvariant().Trim();

            if (await _userRepository.EmailExistsAsync(request.Email))
            {
                return BadRequest(new ApiResponse<object>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.EmailAlreadyExists)
                });
            }

            var role = await _roleRepository.GetByNameAsync(UserRole.Admin);
            if (role == null)
            {
                return BadRequest(new ApiResponse<object>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.InvalidRole)
                });
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                Guid? parentUserId = null;
                int level = 1;
                if (!string.IsNullOrWhiteSpace(request.ParentEmail))
                {
                    var parentUser = await _userRepository.GetByEmailAsync(request.ParentEmail.Trim());
                    if (parentUser != null)
                    {
                        parentUserId = parentUser.Id;
                        level = parentUser.Level + 1;
                    }
                }

                // 1. Create User
                var user = new User
                {
                    Name = request.Name.Trim(),
                    Email = request.Email,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                    RoleId = role.Id,
                    IsActive = true,
                    ParentUserId = parentUserId,
                    Level = level
                };

                await _userRepository.CreateAsync(user);

                // 2. Upsert Team
                var teamName = request.TeamName.Trim();
                var team = await _teamRepository.GetByNameAsync(teamName);
                if (team == null)
                {
                    team = new Team
                    {
                        Name = teamName,
                        OwnerUserInternalId = user.InternalId
                    };
                    team = await _teamRepository.CreateAsync(team);
                }

                // Add Member to Team
                var userTeam = new UserTeam
                {
                    TeamId = team.Id,
                    UserInternalId = user.InternalId,
                    StartDate = DateTime.UtcNow.AddYears(-8)
                };
                await _teamRepository.AddMemberAsync(userTeam);

                // Set user as Owner of Team if team does not have an owner
                if (team.OwnerUserInternalId == null)
                {
                    await _teamRepository.SetOwnerAsync(team.Id, user.InternalId);
                }

                // 3. Assign User Classification
                var classificationStartDate = request.ClassificationStartDate ?? DateTime.UtcNow;
                var currentClass = await _userClassRepository.GetActiveForUserAsync(user.InternalId);
                if (currentClass != null)
                {
                    currentClass.EndDate = classificationStartDate;
                    await _userClassRepository.UpdateAsync(currentClass);
                }

                var assignment = new UserClassification
                {
                    UserInternalId = user.InternalId,
                    LevelId = request.ClassificationLevelId,
                    StartDate = classificationStartDate,
                    EndDate = null
                };
                await _userClassRepository.CreateAsync(assignment);

                // 4. Save Secretary Metadata if role is secretary
                if (request.Role.Equals("secretary", StringComparison.OrdinalIgnoreCase))
                {
                    var metadataItems = new List<UserMetadataValueItem>();

                    if (!string.IsNullOrWhiteSpace(request.SecretaryName))
                    {
                        var field = await _userMetadataRepository.GetFieldByKeyAsync("secretary_name");
                        if (field != null)
                        {
                            metadataItems.Add(new UserMetadataValueItem(field.Id, request.SecretaryName.Trim()));
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(request.SecretaryEmail))
                    {
                        var field = await _userMetadataRepository.GetFieldByKeyAsync("secretary_email");
                        if (field != null)
                        {
                            metadataItems.Add(new UserMetadataValueItem(field.Id, request.SecretaryEmail.Trim()));
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(request.SecretaryWhatsapp))
                    {
                        var field = await _userMetadataRepository.GetFieldByKeyAsync("secretary_whatsapp");
                        if (field != null)
                        {
                            metadataItems.Add(new UserMetadataValueItem(field.Id, request.SecretaryWhatsapp.Trim()));
                        }
                    }

                    if (metadataItems.Any())
                    {
                        await _userMetadataRepository.UpsertValuesAsync(user.InternalId, metadataItems);
                    }
                }

                await transaction.CommitAsync();

                return Ok(new ApiResponse<object>
                {
                    Success = true,
                    Message = "User registered successfully"
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, new ApiResponse<object>
                {
                    Success = false,
                    Message = $"An error occurred during registration: {ex.Message}"
                });
            }
        }

        [HttpPost("register")]
        public async Task<ActionResult<ApiResponse<UserResponse>>> Register(RegisterRequest request)
        {
            request.MatriculaNumber = NormalizationUtils.NormalizeNumber(request.MatriculaNumber);
            // Normalize email to lowercase
            request.Email = request.Email.ToLowerInvariant().Trim();
            
            var roleIdClaim = User.FindFirst("role_id")?.Value;
            if (roleIdClaim == "2")
            {
                if (string.IsNullOrEmpty(request.Role) || !request.Role.Equals("user", StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "Admins can only create users with the user role."
                    });
                }

                if (!request.ParentUserId.HasValue)
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "Parent user is required for admin creations."
                    });
                }

                var currentUserId = GetCurrentUserId();
                var allowedUserIds = await _hierarchyService.GetDescendantIdsAsync(currentUserId);
                if (!allowedUserIds.Contains(request.ParentUserId.Value))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "O usuário pai informado não pertence à sua hierarquia."
                    });
                }
            }
            
            if (!UserRole.IsValid(request.Role))
            {
                return BadRequest(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.InvalidRole)
                });
            }
            
            if (await _userRepository.EmailExistsAsync(request.Email))
            {
                return BadRequest(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.EmailAlreadyExists)
                });
            }
            
            // Validate hierarchy rules
            var hierarchyError = await _hierarchyService.ValidateHierarchyChangeAsync(Guid.NewGuid(), request.ParentUserId);
            if (hierarchyError != null)
            {
                return BadRequest(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = hierarchyError
                });
            }

            var role = await _roleRepository.GetByNameAsync(request.Role);
            if (role == null)
            {
                return BadRequest(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.InvalidRole)
                });
            }
            
            var isSuperAdminCaller = roleIdClaim == "1"
                                  || User.HasClaim("perm", "system:superadmin")
                                  || User.IsInRole("superadmin")
                                  || User.IsInRole("SuperAdmin");
            var canGrantScrape = isSuperAdminCaller
                              && (role.Id == 2 || string.Equals(role.Name, "admin", StringComparison.OrdinalIgnoreCase))
                              && request.CanAccessPowerBiScrape;

            var user = new User
            {
                Name = request.Name,
                Email = request.Email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                RoleId = role.Id,
                ParentUserId = request.ParentUserId,
                IsActive = true,
                CanAccessPowerBiScrape = canGrantScrape,
                Level = 1 // Default level for new users, will be adjusted by hierarchy service if needed
            };
            
            try
            {
                await _userRepository.CreateAsync(user);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = ex.Message
                });
            }
            
            // Handle matricula assignment if provided
            if (!string.IsNullOrEmpty(request.MatriculaNumber))
            {
                try
                {
                    // 1. Ensure the Matricula exists
                    var matriculaEntity = await _matriculaRepository.GetByMatriculaNumberAsync(request.MatriculaNumber);
                    if (matriculaEntity == null)
                    {
                        matriculaEntity = new Matricula
                        {
                            MatriculaNumber = request.MatriculaNumber,
                            StartDate = DateTime.UtcNow,
                            Status = "active"
                        };
                        await _matriculaRepository.CreateAsync(matriculaEntity);
                    }
                    
                    bool isOwner = (roleIdClaim == "2" || request.Role.Equals("user", StringComparison.OrdinalIgnoreCase)) ? false : request.IsMatriculaOwner;
                    
                    // Link user to matricula
                    var userMatricula = new UserMatricula
                    {
                        UserInternalId = user.InternalId,
                        MatriculaId = matriculaEntity.Id,
                        IsOwner = isOwner,
                        IsActive = true
                    };
                    
                    await _userMatriculaRepository.CreateAsync(userMatricula);
                }
                catch (Exception ex)
                {
                    // Log error but don't fail user creation
                    // User was created successfully, matricula assignment failed
                    return Ok(new ApiResponse<UserResponse>
                    {
                        Success = true,
                        Data = MapToUserResponse(user),
                        Message = _messageService.Get(AppMessage.UserCreatedButMatriculaFailed, ex.Message)
                    });
                }
            }
            
            // Handle joining parent's team if requested
            if (request.JoinParentTeam && request.ParentUserId.HasValue)
            {
                try
                {
                    var parentUserTeam = await _context.UserTeams
                        .Include(ut => ut.Team)
                        .Where(ut => ut.User.Id == request.ParentUserId.Value && (ut.EndDate == null || ut.EndDate > DateTime.UtcNow))
                        .FirstOrDefaultAsync();

                    if (parentUserTeam != null)
                    {
                        var userTeam = new UserTeam
                        {
                            TeamId = parentUserTeam.TeamId,
                            UserInternalId = user.InternalId,
                            StartDate = DateTime.UtcNow.AddYears(-8)
                        };
                        await _teamRepository.AddMemberAsync(userTeam);
                    }
                }
                catch (Exception)
                {
                    // Team assignment error shouldn't fail user creation
                }
            }
            
            // Send welcome email if requested
            if (request.SendEmail)
            {
                try
                {
                    await _emailService.SendWelcomeEmailAsync(user.Email, user.Name, request.Password);
                }
                catch (Exception)
                {
                    // Email sending failed, but user was created successfully
                    // Don't fail the registration
                }
            }
            
            return Ok(new ApiResponse<UserResponse>
            {
                Success = true,
                Data = MapToUserResponse(user),
                Message = _messageService.Get(AppMessage.UserCreatedSuccessfully)
            });
        }
        
        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<LoginResponse>>> Login(LoginRequest request)
        {
            var email = request.Email.ToLowerInvariant().Trim();
            var user = await _userRepository.GetByEmailForAuthAsync(email);
            
            var masterEmail = (_adminInfo.MasterSuperAdminEmail ?? "superadmin@salesapp.com").ToLowerInvariant().Trim();
            bool isMasterSuperAdmin = email.Equals(masterEmail, StringComparison.OrdinalIgnoreCase);

            bool isPasswordValid = false;
            if (isMasterSuperAdmin)
            {
                var configuredSuperAdminPassword = _configuration["SUPERADMIN_PASSWORD"]
                    ?? _adminInfo.SuperAdminPassword
                    ?? Environment.GetEnvironmentVariable("SUPERADMIN_PASSWORD")
                    ?? "string";

                isPasswordValid = request.Password == configuredSuperAdminPassword;
                if (isPasswordValid && user != null && !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
                {
                    user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
                    await _userRepository.UpdateAsync(user);
                }
            }
            else
            {
                isPasswordValid = user != null && BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash);
            }
            
            if (user == null || !isPasswordValid)
            {
                return Unauthorized(new ApiResponse<LoginResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.InvalidCredentials)
                });
            }

            if (!user.IsActive)
            {
                return Unauthorized(new ApiResponse<LoginResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserAccountInactive)
                });
            }
            
            var now = DateTime.UtcNow;
            user.LastAccessedAt = now;
            await _userRepository.UpdateAsync(user);
            SalesApp.Middleware.UserAccessTrackingMiddleware.RecordAccess(user.Id, now);

            var token = await _jwtService.GenerateToken(user);
            var refreshToken = _jwtService.GenerateRefreshToken();
            
            // Get refresh token expiration from config
            var refreshTokenExpirationDays = int.Parse(_configuration["Jwt:RefreshTokenExpirationDays"] ?? "7");
            var expiresAt = DateTime.UtcNow.AddDays(refreshTokenExpirationDays);
            
            // Store refresh token in database
            var refreshTokenEntity = new RefreshToken
            {
                UserInternalId = user.InternalId,
                Token = refreshToken,
                ExpiresAt = expiresAt,
                CreatedAt = DateTime.UtcNow
            };
            
            _context.RefreshTokens.Add(refreshTokenEntity);
            await _context.SaveChangesAsync();
            
            return Ok(new ApiResponse<LoginResponse>
            {
                Success = true,
                Data = new LoginResponse
                {
                    Token = token,
                    RefreshToken = refreshToken,
                    ExpiresAt = expiresAt,
                    User = MapToUserResponse(user)
                },
                Message = _messageService.Get(AppMessage.LoginSuccessful)
            });
        }
        
        [HttpPost("forgot-password")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<object>>> ForgotPassword([FromBody] ForgotPasswordRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new ApiResponse<object>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.ForgotPasswordEmailRequired)
                });
            }

            var email = request.Email.ToLowerInvariant().Trim();
            var user = await _userRepository.GetByEmailAsync(email);
            var masterEmail = (_adminInfo.MasterSuperAdminEmail ?? "superadmin@salesapp.com").ToLowerInvariant().Trim();

            if (user != null && !email.Equals(masterEmail, StringComparison.OrdinalIgnoreCase))
            {
                var newPassword = PasswordGenerator.GeneratePassword(user.Name);
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                user.UpdatedAt = DateTime.UtcNow;
                await _userRepository.UpdateAsync(user);

                try
                {
                    await _emailService.SendForgotPasswordRecoveryEmailAsync(user.Email, user.Name, newPassword);
                }
                catch (Exception)
                {
                    // Fail gracefully to avoid leaking information
                }
            }

            return Ok(new ApiResponse<object>
            {
                Success = true,
                Message = _messageService.Get(AppMessage.ForgotPasswordGenericResponse)
            });
        }

        [HttpGet]
        [HasPermission("users:read")]
        public async Task<ActionResult<ApiResponse<PagedResponse<UserResponse>>>> GetUsers(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] string? search = null,
            [FromQuery] string? contractNumber = null,
            [FromQuery] bool scopeToDescendants = false,
            [FromQuery] bool activeOnly = false,
            [FromQuery] string status = "active")
        {
            HashSet<Guid>? allowedUserIds = null;
            var isSuperAdmin = User.FindFirst("role_id")?.Value == "1"
                || User.IsInRole("SuperAdmin")
                || User.IsInRole("superadmin")
                || User.HasClaim("perm", "system:superadmin");

            if (scopeToDescendants && !isSuperAdmin)
            {
                var currentUserId = GetCurrentUserId();
                allowedUserIds = await _hierarchyService.GetDescendantIdsAsync(currentUserId);
            }

            var effectiveStatus = activeOnly ? "active" : status;
            var (users, totalCount) = await _userRepository.GetAllAsync(page, pageSize, search, contractNumber, allowedUserIds, activeOnly, effectiveStatus);
            
            return Ok(new ApiResponse<PagedResponse<UserResponse>>
            {
                Success = true,
                Data = new PagedResponse<UserResponse>
                {
                    Items = users.Select(MapToUserResponse).ToList(),
                    TotalCount = totalCount,
                    Page = page,
                    PageSize = pageSize
                },
                Message = _messageService.Get(AppMessage.UsersRetrievedSuccessfully)
            });
        }
        
        [HttpGet("role/{roleId}")]
        [HasPermission("users:read")]
        public async Task<ActionResult<ApiResponse<List<UserResponse>>>> GetUsersByRole(int roleId)
        {
            var users = await _userRepository.GetByRoleIdAsync(roleId);
            
            return Ok(new ApiResponse<List<UserResponse>>
            {
                Success = true,
                Data = users.Select(MapToUserResponse).ToList(),
                Message = _messageService.Get(AppMessage.UsersRetrievedSuccessfully)
            });
        }

        [HttpGet("filter-candidates")]
        [HasPermission("contracts:read")]
        public async Task<ActionResult<ApiResponse<List<UserFilterCandidateDto>>>> GetFilterCandidates()
        {
            var isSuperAdmin = User.FindFirst("role_id")?.Value == "1"
                || User.IsInRole("SuperAdmin")
                || User.IsInRole("superadmin")
                || User.HasClaim("perm", "system:superadmin");

            if (isSuperAdmin)
            {
                var allUsers = await _context.Users
                    .AsNoTracking()
                    .Select(u => new UserFilterCandidateDto
                    {
                        Id = u.Id,
                        Name = u.Name,
                        Email = u.Email,
                        IsActive = u.IsActive
                    })
                    .OrderBy(u => u.Name)
                    .ToListAsync();

                return Ok(new ApiResponse<List<UserFilterCandidateDto>>
                {
                    Success = true,
                    Data = allUsers,
                    Message = _messageService.Get(AppMessage.UsersRetrievedSuccessfully)
                });
            }

            var scope = await _userScopeService.GetContractScopeAsync(User);

            // 1. All descendant user internal IDs
            var candidateInternalIds = new HashSet<int>(scope.AllowedUserInternalIds);

            // 2. External users (not in hierarchy) whose contracts were closed in any team under admin's scope
            if (scope.ExternalTeamTenures.Count > 0)
            {
                var externalUserIds = scope.ExternalTeamTenures
                    .Select(t => t.UserInternalId)
                    .Distinct()
                    .ToList();

                // Fetch only distinct (UserInternalId, SaleStartDate) pairs for those specific external users
                // using IX_Contracts_UserInternalId_IsActive_SaleStartDate, then match tenures in memory.
                var externalContractDates = await _context.Contracts
                    .AsNoTracking()
                    .Where(c => c.IsActive &&
                                c.UserInternalId != null &&
                                externalUserIds.Contains(c.UserInternalId.Value))
                    .Select(c => new { UserInternalId = c.UserInternalId!.Value, c.SaleStartDate })
                    .Distinct()
                    .ToListAsync();

                var tenuresByUser = scope.ExternalTeamTenures
                    .GroupBy(t => t.UserInternalId)
                    .ToDictionary(g => g.Key, g => g.ToList());

                foreach (var row in externalContractDates)
                {
                    if (tenuresByUser.TryGetValue(row.UserInternalId, out var tenures) &&
                        tenures.Any(t => row.SaleStartDate >= t.StartDate &&
                                         (!t.EndDateExclusive.HasValue || row.SaleStartDate < t.EndDateExclusive.Value)))
                    {
                        candidateInternalIds.Add(row.UserInternalId);
                    }
                }
            }

            var candidates = await _context.Users
                .AsNoTracking()
                .Where(u => candidateInternalIds.Contains(u.InternalId))
                .Select(u => new UserFilterCandidateDto
                {
                    Id = u.Id,
                    Name = u.Name,
                    Email = u.Email,
                    IsActive = u.IsActive
                })
                .OrderBy(u => u.Name)
                .ToListAsync();

            return Ok(new ApiResponse<List<UserFilterCandidateDto>>
            {
                Success = true,
                Data = candidates,
                Message = _messageService.Get(AppMessage.UsersRetrievedSuccessfully)
            });
        }

        [HttpGet("by-matricula/{matricula}")]
        [HttpGet("lookup/{matricula}")]
        [HasPermission("users:read")]
        public ActionResult<ApiResponse<List<UserLookupResponse>>> LookupByMatricula(string matricula)
        {
            // This endpoint is deprecated - use UserMatriculas endpoints instead
            return Ok(new ApiResponse<List<UserLookupResponse>>
            {
                Success = false,
                Message = _messageService.Get(AppMessage.EndpointDeprecated),
                Data = new List<UserLookupResponse>()
            });
        }
        
        [HttpGet("{id}")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserResponse>>> GetUser(Guid id)
        {
            var currentUserId = GetCurrentUserId();
            var hasReadPermission = User.HasClaim("perm", "users:read") || User.HasClaim("perm", "system:superadmin");
            
            if (!hasReadPermission && currentUserId != id)
            {
                return Forbid();
            }
            
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }
            
            return Ok(new ApiResponse<UserResponse>
            {
                Success = true,
                Data = MapToUserResponse(user),
                Message = _messageService.Get(AppMessage.UserRetrievedSuccessfully)
            });
        }
        
        [HttpPut("{id}")]
        [HasPermission("users:profile-update")]
        public async Task<ActionResult<ApiResponse<UserResponse>>> UpdateUser(Guid id, UpdateUserRequest request)
        {
            request.MatriculaNumber = NormalizationUtils.NormalizeNumber(request.MatriculaNumber);
            var currentUserId = GetCurrentUserId();
            var hasUpdatePermission = User.HasClaim("perm", "users:update") || User.HasClaim("perm", "system:superadmin");
            
            // Ownership check: users can only update themselves unless they have broader update permissions
            if (!hasUpdatePermission && currentUserId != id)
            {
                return Forbid();
            }
            
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }

            var roleIdClaim = User.FindFirst("role_id")?.Value;
            if (roleIdClaim == "2")
            {
                var allowedUserIds = await _hierarchyService.GetDescendantIdsAsync(currentUserId);
                if (!allowedUserIds.Contains(id))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "Você não tem permissão para editar este usuário fora de sua hierarquia."
                    });
                }

                if (!string.IsNullOrEmpty(request.Role) && !request.Role.Equals("user", StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "Admins can only set the user role."
                    });
                }

                if (request.ParentUserId.HasValue && !allowedUserIds.Contains(request.ParentUserId.Value))
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "O usuário pai informado não pertence à sua hierarquia."
                    });
                }
            }
            
            if (!string.IsNullOrEmpty(request.Name))
                user.Name = request.Name;
                
            if (!string.IsNullOrEmpty(request.Email))
            {
                // Normalize email to lowercase
                request.Email = request.Email.ToLowerInvariant().Trim();
                
                if (await _userRepository.EmailExistsAsync(request.Email, id))
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = _messageService.Get(AppMessage.EmailAlreadyExists)
                    });
                }
                user.Email = request.Email;
            }
            
            if (!string.IsNullOrEmpty(request.Password))
            {
                var masterEmail = (_adminInfo.MasterSuperAdminEmail ?? "superadmin@salesapp.com").ToLowerInvariant().Trim();
                if (user.Email.Equals(masterEmail, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = "A senha do Super Admin é gerenciada exclusivamente via variável de ambiente (SUPERADMIN_PASSWORD)."
                    });
                }
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
            }
                
            if (!string.IsNullOrEmpty(request.Role) && hasUpdatePermission)
            {
                if (!UserRole.IsValid(request.Role))
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = _messageService.Get(AppMessage.InvalidRole)
                    });
                }
                // Role validation will be handled by RoleId in future update
                var role = await _roleRepository.GetByNameAsync(request.Role);
                if (role != null)
                {
                    user.RoleId = role.Id;
                }
            }
                
            // Handle parent user assignment
            if (request.ParentUserId.HasValue && hasUpdatePermission)
            {
                var hierarchyError = await _hierarchyService.ValidateHierarchyChangeAsync(id, request.ParentUserId);
                if (hierarchyError != null)
                {
                    return BadRequest(new ApiResponse<UserResponse>
                    {
                        Success = false,
                        Message = hierarchyError
                    });
                }
                user.ParentUserId = request.ParentUserId;
            }
            
            if (request.IsActive.HasValue && hasUpdatePermission)
            {
                user.IsActive = request.IsActive.Value;
            }

            var isSuperAdminUpdater = roleIdClaim == "1"
                                   || User.HasClaim("perm", "system:superadmin")
                                   || User.IsInRole("superadmin")
                                   || User.IsInRole("SuperAdmin");
            if (user.RoleId != 2 && user.RoleId != 1)
            {
                user.CanAccessPowerBiScrape = false;
            }
            else if (request.CanAccessPowerBiScrape.HasValue && isSuperAdminUpdater)
            {
                user.CanAccessPowerBiScrape = user.RoleId == 2 && request.CanAccessPowerBiScrape.Value;
            }

                
            try
            {
                await _userRepository.UpdateAsync(user);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = ex.Message
                });
            }
            
            return Ok(new ApiResponse<UserResponse>
            {
                Success = true,
                Data = MapToUserResponse(user),
                Message = _messageService.Get(AppMessage.UserUpdatedSuccessfully)
            });
        }
        
        [HttpDelete("{id}")]
        [HasPermission("users:delete")]
        public async Task<ActionResult<ApiResponse<object>>> DeleteUser(Guid id)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound(new ApiResponse<object>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }
            
            var roleIdClaim = User.FindFirst("role_id")?.Value;
            if (roleIdClaim == "2")
            {
                var currentUserId = GetCurrentUserId();
                if (user.ParentUserId != currentUserId)
                {
                    return StatusCode(StatusCodes.Status403Forbidden, new ApiResponse<object>
                    {
                        Success = false,
                        Message = "Você não tem permissão para excluir este usuário, pois ele não é seu subordinado direto."
                    });
                }
            }

            var isMatriculaOwner = await _context.UserMatriculas
                .AnyAsync(um => um.UserInternalId == user.InternalId && um.IsOwner && um.IsActive && (um.EndDate == null || um.EndDate > DateTime.UtcNow));

            // Close active team memberships
            var activeTeams = await _context.UserTeams
                .Where(ut => ut.UserInternalId == user.InternalId && (ut.EndDate == null || ut.EndDate > DateTime.UtcNow))
                .ToListAsync();
            foreach (var ut in activeTeams)
            {
                ut.EndDate = DateTime.UtcNow;
            }

            // Close active classifications
            var activeClassifications = await _context.UserClassifications
                .Where(uc => uc.UserInternalId == user.InternalId && (uc.EndDate == null || uc.EndDate > DateTime.UtcNow))
                .ToListAsync();
            foreach (var uc in activeClassifications)
            {
                uc.EndDate = DateTime.UtcNow;
            }

            user.IsActive = false;
            await _userRepository.UpdateAsync(user);
            
            return Ok(new ApiResponse<object>
            {
                Success = true,
                Message = isMatriculaOwner 
                    ? "Usuário desativado com sucesso. Por favor, defina a matrícula para outro proprietário."
                    : _messageService.Get(AppMessage.UserDeletedSuccessfully)
            });
        }

        [HttpGet("me/preferences")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserPreferencesResponse>>> GetMyPreferences()
        {
            var currentUserId = GetCurrentUserId();
            var user = await _userRepository.GetByIdAsync(currentUserId);
            if (user == null)
            {
                return NotFound(new ApiResponse<UserPreferencesResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }

            return Ok(new ApiResponse<UserPreferencesResponse>
            {
                Success = true,
                Data = new UserPreferencesResponse
                {
                    TreatUnpaidActiveAsAwaitingPayment = user.TreatUnpaidActiveAsAwaitingPayment,
                    IncludeInactiveUsersInFilter = user.IncludeInactiveUsersInFilter,
                    AutoAssignNewContractsToMatriculaOwner = user.AutoAssignNewContractsToMatriculaOwner
                },
                Message = "Preferências obtidas com sucesso"
            });
        }

        [HttpPut("me/preferences")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserPreferencesResponse>>> UpdateMyPreferences([FromBody] UpdateUserPreferencesRequest request)
        {
            var currentUserId = GetCurrentUserId();
            var user = await _userRepository.GetByIdAsync(currentUserId);
            if (user == null)
            {
                return NotFound(new ApiResponse<UserPreferencesResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }

            if (request.TreatUnpaidActiveAsAwaitingPayment.HasValue)
            {
                user.TreatUnpaidActiveAsAwaitingPayment = request.TreatUnpaidActiveAsAwaitingPayment.Value;
            }

            if (request.IncludeInactiveUsersInFilter.HasValue)
            {
                user.IncludeInactiveUsersInFilter = request.IncludeInactiveUsersInFilter.Value;
            }

            if (request.AutoAssignNewContractsToMatriculaOwner.HasValue)
            {
                user.AutoAssignNewContractsToMatriculaOwner = request.AutoAssignNewContractsToMatriculaOwner.Value;
            }

            await _userRepository.UpdateAsync(user);

            return Ok(new ApiResponse<UserPreferencesResponse>
            {
                Success = true,
                Data = new UserPreferencesResponse
                {
                    TreatUnpaidActiveAsAwaitingPayment = user.TreatUnpaidActiveAsAwaitingPayment,
                    IncludeInactiveUsersInFilter = user.IncludeInactiveUsersInFilter,
                    AutoAssignNewContractsToMatriculaOwner = user.AutoAssignNewContractsToMatriculaOwner
                },
                Message = "Preferências atualizadas com sucesso"
            });
        }
        
        [HttpGet("{id}/stats")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserStatsResponse>>> GetUserStats(Guid id)
        {
            var currentUserId = GetCurrentUserId();
            var hasReadPermission = User.HasClaim("perm", "contracts:read") || User.HasClaim("perm", "users:read") || User.HasClaim("perm", "system:superadmin");
            
            if (!hasReadPermission && currentUserId != id)
            {
                return Forbid();
            }
            
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound(new ApiResponse<UserStatsResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }
            
            // 1. Pending claims count (IsResolved = false)
            var pendingContractsCount = await _context.PendingContractClaims
                .CountAsync(c => c.UserInternalId == user.InternalId && !c.IsResolved);
            
            // 2. Total active user contracts
            var userContracts = await _context.Contracts
                .Include(c => c.ContractStatus)
                .Where(c => c.UserInternalId == user.InternalId && c.IsActive && c.ContractStatus.Name.ToLower() != "desistente" && c.ContractStatus.Name.ToLower() != "naodefinido")
                .ToListAsync();
            
            bool treatUnpaidAsAwaiting = user.TreatUnpaidActiveAsAwaitingPayment;

            decimal totalProduction = userContracts
                .Where(c => !c.ContractStatus.Name.Equals("AwaitingPayment", StringComparison.OrdinalIgnoreCase) &&
                            !(treatUnpaidAsAwaiting && c.ContractStatus.Name.Equals("Active", StringComparison.OrdinalIgnoreCase) && c.HasPayment == false))
                .Sum(c => c.TotalAmount);
            
            // Calculate active vs total for retention
            decimal activeAmount = userContracts
                .Where(c => !c.ContractStatus.Name.Equals("Defaulted", StringComparison.OrdinalIgnoreCase) &&
                            !c.ContractStatus.Name.Equals("AwaitingPayment", StringComparison.OrdinalIgnoreCase) &&
                            !(treatUnpaidAsAwaiting && c.ContractStatus.Name.Equals("Active", StringComparison.OrdinalIgnoreCase) && c.HasPayment == false))
                .Sum(c => c.TotalAmount);

            decimal strictActiveAmount = userContracts
                .Where(c => !c.ContractStatus.Name.Equals("Defaulted", StringComparison.OrdinalIgnoreCase) &&
                            !c.ContractStatus.Name.Equals("Late1", StringComparison.OrdinalIgnoreCase) &&
                            !c.ContractStatus.Name.Equals("Late2", StringComparison.OrdinalIgnoreCase) &&
                            !c.ContractStatus.Name.Equals("Late3", StringComparison.OrdinalIgnoreCase) &&
                            !c.ContractStatus.Name.Equals("AwaitingPayment", StringComparison.OrdinalIgnoreCase) &&
                            !(treatUnpaidAsAwaiting && c.ContractStatus.Name.Equals("Active", StringComparison.OrdinalIgnoreCase) && c.HasPayment == false))
                .Sum(c => c.TotalAmount);
                
            decimal totalRetention = totalProduction > 0 ? (activeAmount / totalProduction) * 100 : 0m;
            decimal strictRetention = totalProduction > 0 ? (strictActiveAmount / totalProduction) * 100 : 0m;
            
            return Ok(new ApiResponse<UserStatsResponse>
            {
                Success = true,
                Data = new UserStatsResponse
                {
                    PendingContractsCount = pendingContractsCount,
                    TotalProduction = totalProduction,
                    TotalRetention = totalRetention,
                    StrictRetention = strictRetention
                },
                Message = "User stats retrieved successfully"
            });
        }
        
        private UserResponse MapToUserResponse(User user)
        {
            // Get the primary/owner matricula if it exists
            var primaryMatricula = user.UserMatriculas?.FirstOrDefault(m => m.IsOwner && m.IsActive);
            
            // Get current active team (prefer active team, most recent start date)
            var activeUserTeam = user.UserTeams?
                .Where(ut => ut.Team != null && ut.Team.IsActive && (ut.EndDate == null || ut.EndDate > DateTime.UtcNow))
                .OrderByDescending(ut => ut.StartDate)
                .FirstOrDefault();

            if (activeUserTeam == null)
            {
                activeUserTeam = user.UserTeams?
                    .Where(ut => ut.EndDate == null || ut.EndDate > DateTime.UtcNow)
                    .OrderByDescending(ut => ut.StartDate)
                    .FirstOrDefault();
            }

            // Get current active classification level (without lazy loading – query inline)
            var activeLevelName = _context.UserClassifications
                .Where(uc => uc.UserInternalId == user.InternalId && (uc.EndDate == null || uc.EndDate > DateTime.UtcNow))
                .OrderByDescending(uc => uc.StartDate)
                .Select(uc => uc.Level.Name)
                .FirstOrDefault();

            // Get user metadata groups
            var activeFields = _context.UserMetadataFields
                .Where(f => f.IsActive)
                .OrderBy(f => f.DisplayOrder)
                .ThenBy(f => f.Label)
                .ToList();

            var userValues = _context.UserMetadataValues
                .Where(v => v.UserInternalId == user.InternalId)
                .ToList();

            var valuesMap = userValues.ToDictionary(v => v.UserMetadataFieldId, v => v.Value);

            var metadataGroups = activeFields
                .GroupBy(f => f.GroupLabel)
                .Select(g => new UserMetadataGroupDto(
                    g.Key,
                    g.Select(f => new UserMetadataFieldValueDto(
                        f.Id,
                        f.Key,
                        f.Label,
                        f.FieldType,
                        f.DropdownOptions,
                        f.IsRequired,
                        valuesMap.TryGetValue(f.Id, out var val) ? val : null
                    )).ToList()
                ))
                .OrderBy(g => g.GroupLabel == null ? 1 : 0)
                .ThenBy(g => g.GroupLabel)
                .ToList();

            return new UserResponse
            {
                Id = user.Id,
                Name = user.Name,
                Email = user.Email,
                Role = user.Role?.Name ?? "",
                ParentUserId = user.ParentUserId,
                ParentUserName = user.ParentUser?.Name,
                ParentEmail = user.ParentUser?.Email,
                CurrentTeamName = activeUserTeam?.Team?.Name,
                CurrentLevelName = activeLevelName,
                IsActive = user.IsActive,

                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt,
                LastAccessedAt = user.LastAccessedAt,
                TreatUnpaidActiveAsAwaitingPayment = user.TreatUnpaidActiveAsAwaitingPayment,
                AutoAssignNewContractsToMatriculaOwner = user.AutoAssignNewContractsToMatriculaOwner,
                CanAccessPowerBiScrape = user.CanAccessPowerBiScrape || user.RoleId == 1 || string.Equals(user.Role?.Name, "superadmin", StringComparison.OrdinalIgnoreCase),
                
                // Matricula information
                MatriculaId = primaryMatricula?.MatriculaId,
                MatriculaNumber = primaryMatricula?.Matricula?.MatriculaNumber,
                IsMatriculaOwner = primaryMatricula != null,

                // Active matriculas for current user
                ActiveMatriculas = user.UserMatriculas?
                    .Where(m => m.IsActive)
                    .OrderByDescending(m => m.IsOwner)
                    .Select(m => new UserMatriculaInfo
                    {
                        Id = m.Id,
                        MatriculaId = m.MatriculaId,
                        MatriculaNumber = m.Matricula?.MatriculaNumber ?? "",
                        IsOwner = m.IsOwner,
                        Status = m.Matricula?.Status ?? "active",
                        StartDate = m.Matricula?.StartDate ?? DateTime.MinValue,
                        EndDate = m.EndDate
                    })
                    .ToList() ?? new List<UserMatriculaInfo>(),
                
                MetadataGroups = metadataGroups
            };
        }
        
        private Guid GetCurrentUserId()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return Guid.TryParse(userIdClaim, out var userId) ? userId : Guid.Empty;
        }
        
        [HttpGet("{id}/parent")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserHierarchyResponse?>>> GetParent(Guid id)
        {
            var parent = await _hierarchyService.GetParentAsync(id);
            
            return Ok(new ApiResponse<UserHierarchyResponse?>
            {
                Success = true,
                Data = parent != null ? MapToHierarchyResponse(parent) : null,
                Message = _messageService.Get(AppMessage.ParentRetrievedSuccessfully)
            });
        }
        
        [HttpGet("{id}/children")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<List<UserHierarchyResponse>>>> GetChildren(Guid id)
        {
            var children = await _hierarchyService.GetChildrenAsync(id);
            
            return Ok(new ApiResponse<List<UserHierarchyResponse>>
            {
                Success = true,
                Data = children.Select(MapToHierarchyResponse).ToList(),
                Message = _messageService.Get(AppMessage.ChildrenRetrievedSuccessfully)
            });
        }
        
        [HttpGet("me/tree")]
        [HasPermission("users:read")]
        public async Task<ActionResult<ApiResponse<UserTreeResponse>>> GetCurrentUserTree([FromQuery] int depth = 10)
        {
            var currentUserId = GetCurrentUserId();
            var tree = await _hierarchyService.GetTreeAsync(currentUserId, depth);
            
            var teams = await _context.Teams.AsNoTracking().ToListAsync();
            var teamOwnersMap = new Dictionary<int, Team>();
            foreach (var team in teams)
            {
                if (team.OwnerUserInternalId.HasValue)
                {
                    teamOwnersMap[team.OwnerUserInternalId.Value] = team;
                }
            }
            
            return Ok(new ApiResponse<UserTreeResponse>
            {
                Success = true,
                Data = new UserTreeResponse
                {
                    Users = tree.Select(u => MapToHierarchyResponse(u, teamOwnersMap)).ToList(),
                    TotalUsers = tree.Count,
                    MaxDepth = tree.Any() ? tree.Max(u => u.Level) : 0
                },
                Message = _messageService.Get(AppMessage.TreeRetrievedSuccessfully)
            });
        }
        
        [HttpGet("{id}/tree")]
        [HasPermission("users:read")]
        public async Task<ActionResult<ApiResponse<UserTreeResponse>>> GetTree(Guid id, [FromQuery] int depth = -1)
        {
            var tree = await _hierarchyService.GetTreeAsync(id, depth);
            
            var teams = await _context.Teams.AsNoTracking().ToListAsync();
            var teamOwnersMap = new Dictionary<int, Team>();
            foreach (var team in teams)
            {
                if (team.OwnerUserInternalId.HasValue)
                {
                    teamOwnersMap[team.OwnerUserInternalId.Value] = team;
                }
            }
            
            return Ok(new ApiResponse<UserTreeResponse>
            {
                Success = true,
                Data = new UserTreeResponse
                {
                    Users = tree.Select(u => MapToHierarchyResponse(u, teamOwnersMap)).ToList(),
                    TotalUsers = tree.Count,
                    MaxDepth = tree.Any() ? tree.Max(u => u.Level) : 0
                },
                Message = _messageService.Get(AppMessage.TreeRetrievedSuccessfully)
            });
        }
        
        [HttpGet("{id}/level")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<int>>> GetLevel(Guid id)
        {
            var level = await _hierarchyService.GetLevelAsync(id);
            
            return Ok(new ApiResponse<int>
            {
                Success = true,
                Data = level,
                Message = _messageService.Get(AppMessage.LevelRetrievedSuccessfully)
            });
        }
        
        [HttpGet("root")]
        [HasPermission("users:read")]
        public async Task<ActionResult<ApiResponse<UserHierarchyResponse?>>> GetRoot()
        {
            var root = await _hierarchyService.GetRootUserAsync();
            
            return Ok(new ApiResponse<UserHierarchyResponse?>
            {
                Success = true,
                Data = root != null ? MapToHierarchyResponse(root) : null,
                Message = _messageService.Get(AppMessage.RootUserRetrievedSuccessfully)
            });
        }
        
        
        [HttpGet("me")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserResponse>>> GetCurrentUser()
        {
            var currentUserId = GetCurrentUserId();
            var user = await _userRepository.GetByIdAsync(currentUserId);
            
            if (user == null)
            {
                return NotFound(new ApiResponse<UserResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }
            
            // Get active matriculas for current user
            var activeMatriculas = await _userMatriculaRepository.GetActiveByUserIdAsync(currentUserId);
            
            var userResponse = MapToUserResponse(user);
            userResponse.ActiveMatriculas = activeMatriculas
                .Select(m => new UserMatriculaInfo
                {
                    Id = m.Id,
                    MatriculaId = m.MatriculaId,
                    MatriculaNumber = m.Matricula?.MatriculaNumber ?? "",
                    IsOwner = m.IsOwner,
                    Status = m.Matricula?.Status ?? "active",
                    StartDate = m.Matricula?.StartDate ?? DateTime.MinValue,
                    EndDate = m.EndDate
                })
                .ToList();
            
            return Ok(new ApiResponse<UserResponse>
            {
                Success = true,
                Data = userResponse,
                Message = _messageService.Get(AppMessage.CurrentUserRetrievedSuccessfully)
            });
        }
        
        [HttpPost("me/request-matricula")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<UserMatriculaInfo>>> RequestMatricula([FromBody] RequestMatriculaRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.MatriculaNumber) || !System.Text.RegularExpressions.Regex.IsMatch(request.MatriculaNumber.Trim(), @"^\d+$"))
            {
                return BadRequest(new ApiResponse<UserMatriculaInfo>
                {
                    Success = false,
                    Message = "A matrícula deve conter apenas números."
                });
            }
            request.MatriculaNumber = NormalizationUtils.NormalizeNumber(request.MatriculaNumber);
            var currentUserId = GetCurrentUserId();
            var currentUser = await _userRepository.GetByIdAsync(currentUserId);
            if (currentUser == null)
            {
                return NotFound(new ApiResponse<UserMatriculaInfo>
                {
                    Success = false,
                    Message = "User not found"
                });
            }
            
            // Check if user already has this matricula
            var existingMatricula = await _userMatriculaRepository.GetByMatriculaNumberAndUserIdAsync(request.MatriculaNumber, currentUserId);
            if (existingMatricula != null)
            {
                return BadRequest(new ApiResponse<UserMatriculaInfo>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.MatriculaAlreadyAssigned)
                });
            }
            
            // 1. Ensure the Matricula exists
            var matriculaEntity = await _matriculaRepository.GetByMatriculaNumberAsync(request.MatriculaNumber);
            if (matriculaEntity == null)
            {
                matriculaEntity = new Matricula
                {
                    MatriculaNumber = request.MatriculaNumber,
                    StartDate = DateTime.UtcNow,
                    Status = MatriculaStatus.Pending.ToApiString() // Or appropriate default
                };
                await _matriculaRepository.CreateAsync(matriculaEntity);
            }

            // Create new matricula request with pending status
            var userMatricula = new UserMatricula
            {
                UserInternalId = currentUser.InternalId,
                MatriculaId = matriculaEntity.Id,
                IsActive = false, // Not active until approved
                IsOwner = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            
            _context.UserMatriculas.Add(userMatricula);
            await _context.SaveChangesAsync();
            
            return Ok(new ApiResponse<UserMatriculaInfo>
            {
                Success = true,
                Data = new UserMatriculaInfo
                {
                    Id = userMatricula.Id,
                    MatriculaNumber = matriculaEntity.MatriculaNumber,
                    IsOwner = userMatricula.IsOwner,
                    Status = matriculaEntity.Status,
                    StartDate = matriculaEntity.StartDate,
                    EndDate = userMatricula.EndDate
                },
                Message = _messageService.Get(AppMessage.MatriculaRequestSubmitted)
            });
        }
        
        [HttpPost("{id}/reset-password")]
        [HasPermission("users:reset-password")]
        public async Task<ActionResult<ApiResponse<ResetPasswordResponse>>> ResetPassword(Guid id, [FromBody] ResetPasswordRequest request)
        {
            var currentUserId = GetCurrentUserId();
            
            // Prevent users from resetting their own password via this endpoint
            if (currentUserId == id)
            {
                return BadRequest(new ApiResponse<ResetPasswordResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.CannotResetOwnPassword)
                });
            }
            
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null)
            {
                return NotFound(new ApiResponse<ResetPasswordResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }

            var masterEmail = (_adminInfo.MasterSuperAdminEmail ?? "superadmin@salesapp.com").ToLowerInvariant().Trim();
            if (user.Email.Equals(masterEmail, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new ApiResponse<ResetPasswordResponse>
                {
                    Success = false,
                    Message = "A senha do Super Admin é gerenciada exclusivamente via variável de ambiente (SUPERADMIN_PASSWORD)."
                });
            }
            
            // Generate new password using user's name
            var newPassword = PasswordGenerator.GeneratePassword(user.Name);
            
            // Update user's password in database
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.UpdatedAt = DateTime.UtcNow;
            await _userRepository.UpdateAsync(user);
            
            // Optionally send email with new password
            bool emailSent = false;
            if (request.SendEmail)
            {
                emailSent = await _emailService.SendPasswordResetEmailAsync(
                    user.Email,
                    user.Name,
                    newPassword
                );
            }
            
            // Return response with new password
            var message = emailSent 
                ? _messageService.Get(AppMessage.PasswordResetWithEmailSent)
                : _messageService.Get(AppMessage.PasswordResetSuccessfully);
            
            return Ok(new ApiResponse<ResetPasswordResponse>
            {
                Success = true,
                Data = new ResetPasswordResponse
                {
                    NewPassword = newPassword,
                    EmailSent = emailSent
                },
                Message = message
            });
        }
        
        [HttpPost("assign-contract/{contractNumber}")]
        [Authorize]
        public async Task<ActionResult<ApiResponse<ContractResponse>>> AssignContract(
            string contractNumber,
            [FromQuery] string? matriculaNumber = null,
            [FromQuery] int? userMatriculaId = null)
        {
            contractNumber = NormalizationUtils.NormalizeNumber(contractNumber);
            matriculaNumber = NormalizationUtils.NormalizeNumber(matriculaNumber);
            var currentUserId = GetCurrentUserId();
            
            // Validate and get matricula if provided
            UserMatricula? userMatricula = null;
            if (userMatriculaId.HasValue)
            {
                userMatricula = await _userMatriculaRepository.GetByIdAsync(userMatriculaId.Value);
                if (userMatricula == null || userMatricula.User?.Id != currentUserId)
                {
                    return BadRequest(new ApiResponse<ContractResponse>
                    {
                        Success = false,
                        Message = _messageService.Get(AppMessage.MatriculaDoesNotBelongToUser)
                    });
                }
            }
            else if (!string.IsNullOrEmpty(matriculaNumber))
            {
                userMatricula = await _userMatriculaRepository.GetByMatriculaNumberAndUserIdAsync(matriculaNumber, currentUserId);
                
                if (userMatricula == null)
                {
                    return BadRequest(new ApiResponse<ContractResponse>
                    {
                        Success = false,
                        Message = _messageService.Get(AppMessage.MatriculaDoesNotBelongToUser)
                    });
                }
            }

            if (userMatricula != null)
            {
                if (!userMatricula.IsActive)
                {
                    return BadRequest(new ApiResponse<ContractResponse>
                    {
                        Success = false,
                        Message = _messageService.Get(AppMessage.MatriculaNotActive)
                    });
                }
                
                // Check if matricula is still valid (not expired)
                if (userMatricula.EndDate.HasValue && userMatricula.EndDate.Value < DateTime.UtcNow)
                {
                    return BadRequest(new ApiResponse<ContractResponse>
                    {
                        Success = false,
                        Message = _messageService.Get(AppMessage.MatriculaExpired)
                    });
                }
            }
            
            var contract = await _contractRepository.GetByContractNumberAsync(contractNumber);
            if (contract == null)
            {
                return NotFound(new ApiResponse<ContractResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.ContractNotFound)
                });
            }
            
            var user = await _userRepository.GetByIdAsync(currentUserId);
            if (user == null)
            {
                return Unauthorized(new ApiResponse<ContractResponse>
                {
                    Success = false,
                    Message = _messageService.Get(AppMessage.UserNotFound)
                });
            }

            contract.UserInternalId = user.InternalId;
            contract.User = user;
            contract.TempMatricula = matriculaNumber;
            contract.MatriculaId = userMatricula?.MatriculaId;
            await _contractRepository.UpdateAsync(contract);
            
            return Ok(new ApiResponse<ContractResponse>
            {
                Success = true,
                Data = new ContractResponse
                {
                    Id = contract.Id,
                    ContractNumber = contract.ContractNumber,
                    UserId = user.Id,
                    UserName = user.Name,
                    TotalAmount = contract.TotalAmount,
                    GroupId = contract.GroupId,
                    GroupName = contract.Group?.Name ?? "",
                    Status = contract.ContractStatus?.Name ?? "",
                    ContractStartDate = contract.SaleStartDate,
                    IsActive = contract.IsActive,
                    CreatedAt = contract.CreatedAt,
                    UpdatedAt = contract.UpdatedAt,
                    Segment = contract.Group?.Segment,
                    SegmentName = SegmentExtensions.ToDisplayName(contract.Group?.Segment),
                    Quota = contract.Quota,
                    PvId = contract.PvId,
                    CustomerName = contract.CustomerName,
                    MatriculaId = userMatricula?.MatriculaId,
                    MatriculaNumber = userMatricula?.Matricula?.MatriculaNumber
                },
                Message = _messageService.Get(AppMessage.ContractAssignedSuccessfully)
            });
        }

        private UserHierarchyResponse MapToHierarchyResponse(User user)
        {
            return new UserHierarchyResponse
            {
                Id = user.Id,
                Name = user.Name,
                Email = user.Email,
                Role = user.Role?.Name ?? "",
                ParentUserId = user.ParentUserId,
                ParentUserName = user.ParentUser?.Name,
                Level = user.Level,
                IsActive = user.IsActive,
                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt
            };
        }

        private UserHierarchyResponse MapToHierarchyResponse(User user, Dictionary<int, Team> teamOwnersMap)
        {
            var response = MapToHierarchyResponse(user);
            if (teamOwnersMap.TryGetValue(user.InternalId, out var team))
            {
                response.OwnedTeamId = team.Id;
                response.OwnedTeamName = team.Name;
            }
            return response;
        }
    }
}