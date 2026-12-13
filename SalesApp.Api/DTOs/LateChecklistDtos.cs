using System.ComponentModel.DataAnnotations;
using SalesApp.Models;

namespace SalesApp.DTOs
{
    public class LateChecklistAttemptDto
    {
        public int Id { get; set; }
        public string Result { get; set; } = string.Empty;
        public string Channel { get; set; } = string.Empty;
        public DateTime AttemptedAt { get; set; }
        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string? Notes { get; set; }
    }

    public class LateChecklistResponsibleDto
    {
        public Guid UserId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class LateChecklistItemDto
    {
        public int Id { get; set; }
        public int ContractId { get; set; }
        public string ContractNumber { get; set; } = string.Empty;
        public string? CustomerName { get; set; }
        public string? CustomerEmail { get; set; }
        public string? CustomerPhone { get; set; }
        public string? CustomerDocument { get; set; }
        public string? CustomerCity { get; set; }
        public string? CustomerState { get; set; }
        public int? PaidInstallments { get; set; }
        public DateTime? NextDueDate { get; set; }
        public decimal? InstallmentAmount { get; set; }
        public DateTime? LastPaymentDate { get; set; }
        public string? SellerName { get; set; }
        public string LateLevel { get; set; } = string.Empty;
        public DateTime OpenedAt { get; set; }
        public int DaysLate { get; set; }
        public string Outcome { get; set; } = string.Empty;
        public string Situation { get; set; } = string.Empty;
        public int LateCountLastYear { get; set; }
        public int LateMonthsLastYear { get; set; }
        public DateTime? ClosedAt { get; set; }
        public List<LateChecklistResponsibleDto> Responsibles { get; set; } = new();
        public List<LateChecklistAttemptDto> Attempts { get; set; } = new();
    }

    public class LateChecklistQuery
    {
        public string? Level { get; set; }
        public string? Outcome { get; set; } = "Open";
        public string? Situation { get; set; }
        public string? UserLink { get; set; }
        public Guid? UserId { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 25;
    }

    public class CreateLateChecklistAttemptRequest
    {
        [Required]
        public string Result { get; set; } = string.Empty;

        [Required]
        public string Channel { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? Notes { get; set; }
    }

    public class SetLateChecklistAssignmentsRequest
    {
        public List<Guid> UserIds { get; set; } = new();
    }

    public class LateChecklistStatsRowDto
    {
        public Guid? UserId { get; set; }
        public string Name { get; set; } = string.Empty;
        public int Late { get; set; }
        public int Contacted { get; set; }
        public int NoContact { get; set; }
        public int Effective { get; set; }
        public int NoResponse { get; set; }
        public int Recovered { get; set; }
        public int Lost { get; set; }
        public double ContactedPct { get; set; }
        public double EffectivePct { get; set; }
        public double NoResponsePct { get; set; }
        public double RecoveredPct { get; set; }
    }

    public class LateChecklistStatsDto
    {
        public List<LateChecklistStatsRowDto> Rows { get; set; } = new();
        public LateChecklistStatsRowDto Total { get; set; } = new();
    }
}
