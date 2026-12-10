namespace TaskApi.Models.Dtos.Responses;

public class UserDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string? Department { get; set; }
    public string? AtaAdi { get; set; }
    public string? Rutbe { get; set; }
    public bool? RutbeHerbidir { get; set; }
    public int? RutbeIyerarxiyaSirasi { get; set; }
    public string? Vezife { get; set; }
    public Guid? MuessiseId { get; set; }
    public Guid? BolmeId { get; set; }
    public DateTime? LastLoginAt { get; set; }
}
