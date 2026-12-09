using System;
using System.ComponentModel.DataAnnotations;

namespace SalesApp.DTOs
{
    public class FeatureFlagDto
    {
        public int Id { get; set; }
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsEnabled { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class CreateFeatureFlagRequest
    {
        [Required(ErrorMessage = "A chave da feature flag é obrigatória.")]
        [MaxLength(100, ErrorMessage = "A chave deve ter no máximo 100 caracteres.")]
        [RegularExpression(@"^[a-z0-9][a-z0-9_-]*$", ErrorMessage = "A chave deve conter apenas letras minúsculas, números, '-' ou '_' e começar com letra ou número.")]
        public string Key { get; set; } = string.Empty;

        [Required(ErrorMessage = "O nome da feature flag é obrigatório.")]
        [MaxLength(150, ErrorMessage = "O nome deve ter no máximo 150 caracteres.")]
        public string Name { get; set; } = string.Empty;

        [MaxLength(500, ErrorMessage = "A descrição deve ter no máximo 500 caracteres.")]
        public string? Description { get; set; }

        public bool IsEnabled { get; set; } = false;
    }

    public class UpdateFeatureFlagRequest
    {
        [Required(ErrorMessage = "O nome da feature flag é obrigatório.")]
        [MaxLength(150, ErrorMessage = "O nome deve ter no máximo 150 caracteres.")]
        public string Name { get; set; } = string.Empty;

        [MaxLength(500, ErrorMessage = "A descrição deve ter no máximo 500 caracteres.")]
        public string? Description { get; set; }

        public bool IsEnabled { get; set; }
    }
}
