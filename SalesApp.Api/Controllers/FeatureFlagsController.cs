using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Models;

namespace SalesApp.Controllers
{
    [ApiController]
    [Route("api/feature-flags")]
    [Authorize]
    public class FeatureFlagsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public FeatureFlagsController(AppDbContext context)
        {
            _context = context;
        }

        private bool IsSuperAdmin()
        {
            var emailClaim = User.FindFirst(ClaimTypes.Email)?.Value;
            return emailClaim == "superadmin@salesapp.com" ||
                   emailClaim == "superadmin@test.com" ||
                   User.HasClaim("perm", "system:superadmin");
        }

        private static FeatureFlagDto ToDto(FeatureFlag entity) => new()
        {
            Id = entity.Id,
            Key = entity.Key,
            Name = entity.Name,
            Description = entity.Description,
            IsEnabled = entity.IsEnabled,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };

        /// <summary>
        /// Returns the effective feature flag map ({ key: enabled }) for the authenticated user.
        /// Currently global; structured to support per-user overrides in the future.
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<ApiResponse<Dictionary<string, bool>>>> GetEffectiveFlags()
        {
            var flags = await _context.FeatureFlags
                .AsNoTracking()
                .OrderBy(f => f.Key)
                .ToDictionaryAsync(f => f.Key, f => f.IsEnabled);

            return Ok(new ApiResponse<Dictionary<string, bool>>
            {
                Success = true,
                Data = flags
            });
        }

        [HttpGet("admin")]
        public async Task<ActionResult<ApiResponse<List<FeatureFlagDto>>>> GetAllAdmin()
        {
            if (!IsSuperAdmin())
            {
                return Forbid();
            }

            var items = await _context.FeatureFlags
                .AsNoTracking()
                .OrderBy(f => f.Key)
                .Select(f => ToDto(f))
                .ToListAsync();

            return Ok(new ApiResponse<List<FeatureFlagDto>>
            {
                Success = true,
                Data = items
            });
        }

        [HttpPost("admin")]
        public async Task<ActionResult<ApiResponse<FeatureFlagDto>>> Create([FromBody] CreateFeatureFlagRequest request)
        {
            if (!IsSuperAdmin())
            {
                return Forbid();
            }

            var normalizedKey = request.Key.Trim().ToLowerInvariant();
            var exists = await _context.FeatureFlags.AnyAsync(f => f.Key == normalizedKey);
            if (exists)
            {
                return Conflict(new ApiResponse<FeatureFlagDto>
                {
                    Success = false,
                    Message = $"Já existe uma feature flag com a chave '{normalizedKey}'."
                });
            }

            var now = DateTime.UtcNow;
            var flag = new FeatureFlag
            {
                Key = normalizedKey,
                Name = request.Name.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                IsEnabled = request.IsEnabled,
                CreatedAt = now,
                UpdatedAt = now
            };

            _context.FeatureFlags.Add(flag);
            await _context.SaveChangesAsync();

            return StatusCode(201, new ApiResponse<FeatureFlagDto>
            {
                Success = true,
                Data = ToDto(flag),
                Message = "Feature flag criada com sucesso."
            });
        }

        [HttpPut("admin/{id:int}")]
        public async Task<ActionResult<ApiResponse<FeatureFlagDto>>> Update(int id, [FromBody] UpdateFeatureFlagRequest request)
        {
            if (!IsSuperAdmin())
            {
                return Forbid();
            }

            var flag = await _context.FeatureFlags.FindAsync(id);
            if (flag == null)
            {
                return NotFound(new ApiResponse<FeatureFlagDto>
                {
                    Success = false,
                    Message = "Feature flag não encontrada."
                });
            }

            flag.Name = request.Name.Trim();
            flag.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            flag.IsEnabled = request.IsEnabled;
            flag.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new ApiResponse<FeatureFlagDto>
            {
                Success = true,
                Data = ToDto(flag),
                Message = "Feature flag atualizada com sucesso."
            });
        }

        [HttpPatch("admin/{id:int}/toggle")]
        public async Task<ActionResult<ApiResponse<FeatureFlagDto>>> Toggle(int id)
        {
            if (!IsSuperAdmin())
            {
                return Forbid();
            }

            var flag = await _context.FeatureFlags.FindAsync(id);
            if (flag == null)
            {
                return NotFound(new ApiResponse<FeatureFlagDto>
                {
                    Success = false,
                    Message = "Feature flag não encontrada."
                });
            }

            flag.IsEnabled = !flag.IsEnabled;
            flag.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return Ok(new ApiResponse<FeatureFlagDto>
            {
                Success = true,
                Data = ToDto(flag),
                Message = $"Feature flag {(flag.IsEnabled ? "ativada" : "desativada")} com sucesso."
            });
        }

        [HttpDelete("admin/{id:int}")]
        public async Task<ActionResult<ApiResponse<object>>> Delete(int id)
        {
            if (!IsSuperAdmin())
            {
                return Forbid();
            }

            var flag = await _context.FeatureFlags.FindAsync(id);
            if (flag == null)
            {
                return NotFound(new ApiResponse<object>
                {
                    Success = false,
                    Message = "Feature flag não encontrada."
                });
            }

            _context.FeatureFlags.Remove(flag);
            await _context.SaveChangesAsync();

            return Ok(new ApiResponse<object>
            {
                Success = true,
                Message = "Feature flag removida com sucesso."
            });
        }
    }
}
