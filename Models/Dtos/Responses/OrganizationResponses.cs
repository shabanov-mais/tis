namespace TaskApi.Models.Dtos.Responses;

public class MuessiseDto
{
    public Guid Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public string AdminUsername { get; set; } = string.Empty;
    public DateTime YaranmaTarixi { get; set; }
    public int UserCount { get; set; }
    public int BolmeCount { get; set; }
    public string? Logo { get; set; }
}

public class BolmeDto
{
    public Guid Id { get; set; }
    public string Ad { get; set; } = string.Empty;
    public Guid MuessiseId { get; set; }
    public string? MuessiseAd { get; set; }
    public string? AdminUsername { get; set; }
    public int UserCount { get; set; }
}
