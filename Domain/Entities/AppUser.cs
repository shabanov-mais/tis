using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace TaskApi.Domain.Entities;

public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public string? Department { get; set; }
    public string Role { get; set; } = UserRoleValues.ToStoredValue(UserRole.Employee);

    [Column("AtaAdi")]
    public string? FatherName { get; set; }

    [Column("Rutbe")]
    public string? Rank { get; set; }

    [Column("Vezife")]
    public string? Position { get; set; }

    public DateTime? LastLoginAt { get; set; }

    [Column("MuessiseId")]
    public Guid? InstitutionId { get; set; }

    [Column("BolmeId")]
    public Guid? DepartmentId { get; set; }

    [ForeignKey(nameof(InstitutionId))]
    public Institution? Institution { get; set; }

    [ForeignKey(nameof(DepartmentId))]
    public Department? DepartmentEntity { get; set; }

    public ICollection<TaskItem> CreatedTasks { get; set; } = [];
    public ICollection<TaskAssignment> Assignments { get; set; } = [];
}
