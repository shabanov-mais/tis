using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Requests;

public class UpdateUserDto
{
    [Required, MinLength(2)]
    public string FullName { get; set; } = string.Empty;

    public string Role { get; set; } = UserRoleValues.ToStoredValue(UserRole.Employee);
    public string? Username { get; set; }
    public string? NewPassword { get; set; }
    [JsonPropertyName("ataAdi")]
    public string? FatherName { get; set; }

    [JsonPropertyName("rutbe")]
    public string? Rank { get; set; }

    [JsonPropertyName("vezife")]
    public string? Position { get; set; }

    [JsonPropertyName("muessiseId")]
    public Guid? InstitutionId { get; set; }

    [JsonPropertyName("bolmeId")]
    public Guid? DepartmentId { get; set; }
}
