namespace SalesApp.DTOs
{
    public class ContractExportRequest
    {
        public Guid? UserId { get; set; }
        public int? GroupId { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string? ContractNumber { get; set; }
        public bool? ShowUnassigned { get; set; }
        public string? Matricula { get; set; }
        public List<string>? Matriculas { get; set; }
        public string? UserEmail { get; set; }
        public List<int>? TeamIds { get; set; }
        public List<Guid>? UserIds { get; set; }
        public bool? AwaitingPayment { get; set; }
        public List<string>? Statuses { get; set; }
        public List<int>? Segments { get; set; }
        public string? CustomerName { get; set; }
    }
}
