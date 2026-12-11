using System.ComponentModel.DataAnnotations;

namespace SalesApp.Models
{
    public enum LateChecklistOutcome
    {
        Open = 0,
        Recovered = 1,
        Lost = 2
    }

    public enum ContactResult
    {
        Effective = 0,
        NoResponse = 1
    }

    public enum ContactChannel
    {
        WhatsApp = 0,
        Call = 1,
        Email = 2
    }

    /// <summary>Immutable log of every contract status transition.</summary>
    public class ContractStatusHistory
    {
        public int Id { get; set; }
        public int ContractId { get; set; }
        public Contract Contract { get; set; } = null!;
        public int? FromStatusId { get; set; }
        public int ToStatusId { get; set; }
        public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    }

    /// <summary>One late cycle of a contract (opened when it becomes Late, closed when it leaves Late).</summary>
    public class LateChecklistItem
    {
        public int Id { get; set; }
        public int ContractId { get; set; }
        public Contract Contract { get; set; } = null!;
        public DateTime OpenedAt { get; set; } = DateTime.UtcNow;

        [Required]
        [MaxLength(20)]
        public string CurrentLateLevel { get; set; } = string.Empty;

        public LateChecklistOutcome Outcome { get; set; } = LateChecklistOutcome.Open;
        public DateTime? ClosedAt { get; set; }

        public ICollection<LateChecklistAssignment> Assignments { get; set; } = new List<LateChecklistAssignment>();
        public ICollection<LateChecklistContactAttempt> Attempts { get; set; } = new List<LateChecklistContactAttempt>();
    }

    public class LateChecklistAssignment
    {
        public int Id { get; set; }
        public int ItemId { get; set; }
        public LateChecklistItem Item { get; set; } = null!;
        public Guid AssignedUserId { get; set; }
        public Guid AssignedByUserId { get; set; }
        public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    }

    public class LateChecklistContactAttempt
    {
        public int Id { get; set; }
        public int ItemId { get; set; }
        public LateChecklistItem Item { get; set; } = null!;
        public ContactResult Result { get; set; }
        public ContactChannel Channel { get; set; }
        public DateTime AttemptedAt { get; set; } = DateTime.UtcNow;
        public Guid UserId { get; set; }

        [MaxLength(1000)]
        public string? Notes { get; set; }
    }
}
