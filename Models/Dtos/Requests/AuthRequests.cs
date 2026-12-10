using System.ComponentModel.DataAnnotations;

namespace TaskApi.Models.Dtos.Requests;

public class RegisterDto
{
    [Required, MinLength(2)]
    public string FullName { get; set; } = string.Empty;

    public string? Department { get; set; }

    [Required]
    public string Username { get; set; } = string.Empty;

    [Required, MinLength(6)]
    public string Password { get; set; } = string.Empty;

    public string Role { get; set; } = UserRoleValues.ToStoredValue(UserRole.Employee);
    public Guid? MuessiseId { get; set; }
    public Guid? BolmeId { get; set; }
    public string? AtaAdi { get; set; }
    public string? Rutbe { get; set; }
    public string? Vezife { get; set; }
}

public class LoginDto
{
    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public class ChangeCredentialsDto
{
    public string CurrentPassword { get; set; } = string.Empty;
    public string? NewUsername { get; set; }
    public string? NewPassword { get; set; }
}
