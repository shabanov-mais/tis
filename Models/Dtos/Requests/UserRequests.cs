using System.ComponentModel.DataAnnotations;

namespace TaskApi.Models.Dtos.Requests;

public class UpdateUserDto
{
    [Required, MinLength(2)]
    public string FullName { get; set; } = string.Empty;

    public string Role { get; set; } = UserRoleValues.ToStoredValue(UserRole.Employee);
    public string? Username { get; set; }
    public string? NewPassword { get; set; }
    public string? AtaAdi { get; set; }
    public string? Rutbe { get; set; }
    public string? Vezife { get; set; }
    public Guid? MuessiseId { get; set; }
    public Guid? BolmeId { get; set; }
}
