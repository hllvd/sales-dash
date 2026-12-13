using System.ComponentModel.DataAnnotations;

namespace SalesApp.Models
{
    /// <summary>
    /// Customer contact &amp; location profile captured from the consultor spreadsheet.
    /// Sensitive fields (CPF/CNPJ, e-mail, phone) are stored encrypted at rest.
    /// </summary>
    public class Customer
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(200)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string? DocumentEncrypted { get; set; }

        [MaxLength(1000)]
        public string? EmailEncrypted { get; set; }

        [MaxLength(1000)]
        public string? PhoneEncrypted { get; set; }

        [MaxLength(150)]
        public string? City { get; set; }

        [MaxLength(50)]
        public string? State { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
