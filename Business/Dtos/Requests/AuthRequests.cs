using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Requests;

public class RegisterDto
{
    [Required, MinLength(2)]
    public string FullName { get; set; } = string.Empty;

    public string? Department { get; set; }

    [Required]
    public string Username { get; set; } = string.Empty;

    [Required, MinLength(6)]
    public string Password { get; set; } = string.Empty;

    public string Role { get; set; } = UserRoleValues.ToStoredValue(UserRole.Employee);
    [JsonPropertyName("muessiseId")]
    public Guid? InstitutionId { get; set; }

    [JsonPropertyName("bolmeId")]
    public Guid? DepartmentId { get; set; }

    [JsonPropertyName("ataAdi")]
    public string? FatherName { get; set; }

    [JsonPropertyName("rutbe")]
    public string? Rank { get; set; }

    [JsonPropertyName("vezife")]
    public string? Position { get; set; }
}

public class LoginDto
{
    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public class ChangeCredentialsDto
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string? NewUsername { get; set; }
    public string? NewPassword { get; set; }
}
