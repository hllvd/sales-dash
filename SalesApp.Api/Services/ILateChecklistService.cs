using System.Security.Claims;
using SalesApp.DTOs;

namespace SalesApp.Services
{
    public enum LateChecklistError
    {
        None,
        Unauthorized,
        Forbidden,
        NotFound,
        Invalid
    }

    public sealed record LateChecklistResult<T>(T? Value, LateChecklistError Error, string Message)
    {
        public bool IsSuccess => Error == LateChecklistError.None;
        public static LateChecklistResult<T> Ok(T value) => new(value, LateChecklistError.None, string.Empty);
        public static LateChecklistResult<T> Fail(LateChecklistError error, string message) => new(default, error, message);
    }

    public interface ILateChecklistService
    {
        Task<LateChecklistResult<PagedResponse<LateChecklistItemDto>>> GetItemsAsync(ClaimsPrincipal caller, LateChecklistQuery query);
        Task<LateChecklistResult<LateChecklistItemDto>> AddAttemptAsync(ClaimsPrincipal caller, int itemId, CreateLateChecklistAttemptRequest request);
        Task<LateChecklistResult<LateChecklistItemDto>> SetAssignmentsAsync(ClaimsPrincipal caller, int itemId, SetLateChecklistAssignmentsRequest request);
        Task<LateChecklistResult<LateChecklistStatsDto>> GetStatsAsync(ClaimsPrincipal caller, DateTime? from, DateTime? to);
        Task<LateChecklistResult<List<LateChecklistResponsibleDto>>> GetAssignableUsersAsync(ClaimsPrincipal caller);
    }
}
