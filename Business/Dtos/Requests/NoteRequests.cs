using System.Text.Json.Serialization;

namespace TaskApi.Business.Dtos.Requests;

public class SaveNoteDto
{
    [JsonPropertyName("metn")]
    public string Text { get; set; } = string.Empty;

    [JsonPropertyName("notlar")]
    public string Details { get; set; } = string.Empty;

    [JsonPropertyName("tamamlanib")]
    public bool IsCompleted { get; set; }

    [JsonPropertyName("tarixAktiv")]
    public bool IsDateEnabled { get; set; }

    [JsonPropertyName("saatAktiv")]
    public bool IsTimeEnabled { get; set; }

    [JsonPropertyName("tarix")]
    public string? Date { get; set; }

    [JsonPropertyName("saat")]
    public string? Time { get; set; }
}
