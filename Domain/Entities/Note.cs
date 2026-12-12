using System.ComponentModel.DataAnnotations.Schema;

namespace TaskApi.Domain.Entities;

public class Note
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserLogin { get; set; } = string.Empty;

    [Column("Metn")]
    public string Text { get; set; } = string.Empty;

    [Column("Notlar")]
    public string Details { get; set; } = string.Empty;

    [Column("Tamamlanib")]
    public bool IsCompleted { get; set; } = false;

    [Column("YaranmaTarixi")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("TarixAktiv")]
    public bool IsDateEnabled { get; set; } = false;

    [Column("SaatAktiv")]
    public bool IsTimeEnabled { get; set; } = false;

    [Column("Tarix")]
    public string? Date { get; set; }

    [Column("Saat")]
    public string? Time { get; set; }
}
