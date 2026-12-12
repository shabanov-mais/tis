using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Responses;

public class UserDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string? Department { get; set; }

    [JsonPropertyName("ataAdi")]
    public string? FatherName { get; set; }

    [JsonPropertyName("rutbe")]
    public string? Rank { get; set; }

    [JsonPropertyName("rutbeHerbidir")]
    public bool? IsMilitaryRank { get; set; }

    [JsonPropertyName("rutbeIyerarxiyaSirasi")]
    public int? RankHierarchyOrder { get; set; }

    [JsonPropertyName("vezife")]
    public string? Position { get; set; }

    [JsonPropertyName("muessiseId")]
    public Guid? InstitutionId { get; set; }

    [JsonPropertyName("bolmeId")]
    public Guid? DepartmentId { get; set; }

    public DateTime? LastLoginAt { get; set; }
}
