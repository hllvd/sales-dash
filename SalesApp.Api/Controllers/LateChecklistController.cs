using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SalesApp.Data;
using SalesApp.DTOs;
using SalesApp.Services;

namespace SalesApp.Controllers
{
    [ApiController]
    [Route("api/late-checklist")]
    [Authorize]
    public class LateChecklistController : ControllerBase
    {
        public const string FeatureFlagKey = "late_checklist";

        private readonly ILateChecklistService _service;
        private readonly AppDbContext _db;

        public LateChecklistController(ILateChecklistService service, AppDbContext db)
        {
            _service = service;
            _db = db;
        }

        private bool IsSuperAdmin() => User.FindFirst("role_id")?.Value == "1";

        private async Task<bool> IsFeatureEnabledAsync() =>
            IsSuperAdmin() || await _db.FeatureFlags.AsNoTracking().AnyAsync(f => f.Key == FeatureFlagKey && f.IsEnabled);

        private ActionResult<ApiResponse<T>> ToActionResult<T>(LateChecklistResult<T> result)
        {
            if (result.IsSuccess)
                return Ok(new ApiResponse<T> { Success = true, Data = result.Value });

            var body = new ApiResponse<T> { Success = false, Message = result.Message };
            return result.Error switch
            {
                LateChecklistError.Unauthorized => Unauthorized(body),
                LateChecklistError.Forbidden => StatusCode(403, body),
                LateChecklistError.NotFound => NotFound(body),
                _ => BadRequest(body)
            };
        }

        private ActionResult<ApiResponse<T>> FeatureDisabled<T>() =>
            NotFound(new ApiResponse<T> { Success = false, Message = "Funcionalidade indisponível." });

        [HttpGet]
        public async Task<ActionResult<ApiResponse<PagedResponse<LateChecklistItemDto>>>> GetItems([FromQuery] LateChecklistQuery query)
        {
            if (!await IsFeatureEnabledAsync()) return FeatureDisabled<PagedResponse<LateChecklistItemDto>>();
            return ToActionResult(await _service.GetItemsAsync(User, query));
        }

        [HttpPost("{id:int}/attempts")]
        public async Task<ActionResult<ApiResponse<LateChecklistItemDto>>> AddAttempt(int id, [FromBody] CreateLateChecklistAttemptRequest request)
        {
            if (!await IsFeatureEnabledAsync()) return FeatureDisabled<LateChecklistItemDto>();
            return ToActionResult(await _service.AddAttemptAsync(User, id, request));
        }

        [HttpPut("{id:int}/assignments")]
        public async Task<ActionResult<ApiResponse<LateChecklistItemDto>>> SetAssignments(int id, [FromBody] SetLateChecklistAssignmentsRequest request)
        {
            if (!await IsFeatureEnabledAsync()) return FeatureDisabled<LateChecklistItemDto>();
            return ToActionResult(await _service.SetAssignmentsAsync(User, id, request));
        }

        [HttpGet("assignable-users")]
        public async Task<ActionResult<ApiResponse<List<LateChecklistResponsibleDto>>>> GetAssignableUsers()
        {
            if (!await IsFeatureEnabledAsync()) return FeatureDisabled<List<LateChecklistResponsibleDto>>();
            return ToActionResult(await _service.GetAssignableUsersAsync(User));
        }

        [HttpGet("stats")]
        public async Task<ActionResult<ApiResponse<LateChecklistStatsDto>>> GetStats([FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            if (!await IsFeatureEnabledAsync()) return FeatureDisabled<LateChecklistStatsDto>();
            return ToActionResult(await _service.GetStatsAsync(User, from, to));
        }
    }
}
