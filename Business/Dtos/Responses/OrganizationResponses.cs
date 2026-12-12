using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Responses;

public class InstitutionDto
{
    public Guid Id { get; set; }

    [JsonPropertyName("ad")]
    public string Name { get; set; } = string.Empty;

    public string AdminUsername { get; set; } = string.Empty;

    [JsonPropertyName("yaranmaTarixi")]
    public DateTime CreatedAt { get; set; }

    public int UserCount { get; set; }

    [JsonPropertyName("bolmeCount")]
    public int DepartmentCount { get; set; }

    public string? Logo { get; set; }
}

public class DepartmentDto
{
    public Guid Id { get; set; }

    [JsonPropertyName("ad")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("muessiseId")]
    public Guid InstitutionId { get; set; }

    [JsonPropertyName("muessiseAd")]
    public string? InstitutionName { get; set; }

    public string? AdminUsername { get; set; }
    public int UserCount { get; set; }
}
