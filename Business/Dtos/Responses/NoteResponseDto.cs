using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Responses;

public class NoteDto
{
    public Guid Id { get; set; }

    [JsonPropertyName("metn")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("notlar")]
    public string Details { get; set; } = string.Empty;

    [JsonPropertyName("tamamlanib")]
    public bool IsCompleted { get; set; }

    [JsonPropertyName("yaranmaTarixi")]
    public string CreatedAt { get; set; } = string.Empty;

    [JsonPropertyName("tarixAktiv")]
    public bool IsDateEnabled { get; set; }

    [JsonPropertyName("saatAktiv")]
    public bool IsTimeEnabled { get; set; }

    [JsonPropertyName("tarix")]
    public string? Date { get; set; }

    [JsonPropertyName("saat")]
    public string? Time { get; set; }
}
