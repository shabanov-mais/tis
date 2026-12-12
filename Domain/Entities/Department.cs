using System.ComponentModel.DataAnnotations.Schema;

namespace TaskApi.Domain.Entities;

[Table("Bolmeler")]
public class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Column("Ad")]
    public string Name { get; set; } = string.Empty;

    [Column("MuessiseId")]
    public Guid InstitutionId { get; set; }

    public string? AdminUsername { get; set; }

    [ForeignKey(nameof(InstitutionId))]
    public Institution? Institution { get; set; }

    public ICollection<AppUser> Users { get; set; } = [];
}
