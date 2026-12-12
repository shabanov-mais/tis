using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Requests;

public class CreateInstitutionDto
{
    [Required]
    [JsonPropertyName("ad")]
    public string Name { get; set; } = string.Empty;

    [Required, MinLength(2)]
    public string AdminFullName { get; set; } = string.Empty;

    [Required]
    public string AdminUsername { get; set; } = string.Empty;

    [Required, MinLength(6)]
    public string AdminPassword { get; set; } = string.Empty;
    public string? Logo { get; set; }
}

public class UpdateInstitutionDto
{
    [JsonPropertyName("ad")]
    public string? Name { get; set; }
    public string? Logo { get; set; }
}

public class CreateDepartmentDto
{
    [Required]
    [JsonPropertyName("ad")]
    public string Name { get; set; } = string.Empty;

    [Required]
    [JsonPropertyName("muessiseId")]
    public Guid InstitutionId { get; set; }

    public string? AdminFullName { get; set; }
    public string? AdminUsername { get; set; }
    public string? AdminPassword { get; set; }
}

public class UpdateDepartmentDto
{
    [JsonPropertyName("ad")]
    public string? Name { get; set; }
}
