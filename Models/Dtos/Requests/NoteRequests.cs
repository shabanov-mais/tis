namespace TaskApi.Models.Dtos.Requests;

public class SaveNoteDto
{
    public string Metn { get; set; } = string.Empty;
    public string Notlar { get; set; } = string.Empty;
    public bool Tamamlanib { get; set; }
    public bool TarixAktiv { get; set; }
    public bool SaatAktiv { get; set; }
    public string? Tarix { get; set; }
    public string? Saat { get; set; }
}
