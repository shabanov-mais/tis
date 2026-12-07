using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using TaskApi.Data;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class AuthService : IAuthService
{
    private readonly UserManager<AppUser> _userManager;
    private readonly SignInManager<AppUser> _signInManager;
    private readonly IConfiguration _config;
    private readonly AppDbContext _context;

    public AuthService(
        UserManager<AppUser> userManager,
        SignInManager<AppUser> signInManager,
        IConfiguration config,
        AppDbContext context)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _config = config;
        _context = context;
    }

    public async Task<ServiceResult<RegisterResponseDto>> RegisterAsync(
        RegisterDto dto,
        Guid callerId)
    {
        var caller = await _userManager.FindByIdAsync(callerId.ToString());
        if (caller is null)
            return new(ServiceResultStatus.Unauthorized);

        if (!UserRoleValues.TryParse(caller.Role, out var callerRole) ||
            !UserRoleValues.CanManageUsers(callerRole))
            return new(ServiceResultStatus.Forbidden);

        var requestedRole = string.IsNullOrWhiteSpace(dto.Role)
            ? UserRole.Employee
            : UserRoleValues.TryParse(dto.Role.Trim(), out var parsedRole)
                ? parsedRole
                : (UserRole?)null;
        if (!requestedRole.HasValue)
            return new(ServiceResultStatus.Forbidden);

        var allowedRoles = callerRole switch
        {
            UserRole.SuperAdmin => new[]
            {
                UserRole.Employee,
                UserRole.Deputy,
                UserRole.DepartmentAdmin,
                UserRole.Admin,
                UserRole.SuperAdmin
            },
            UserRole.Admin => new[]
            {
                UserRole.Employee,
                UserRole.Deputy,
                UserRole.DepartmentAdmin
            },
            UserRole.DepartmentAdmin => new[] { UserRole.Employee, UserRole.Deputy },
            _ => Array.Empty<UserRole>()
        };
        if (!allowedRoles.Contains(requestedRole.Value))
            return new(ServiceResultStatus.Forbidden);

        Guid? muessiseId = dto.MuessiseId;
        Guid? bolmeId = dto.BolmeId;
        if (callerRole == UserRole.Admin)
        {
            muessiseId = caller.MuessiseId;
        }
        else if (callerRole == UserRole.DepartmentAdmin)
        {
            muessiseId = caller.MuessiseId;
            bolmeId = caller.BolmeId;
        }

        if (await _userManager.FindByNameAsync(dto.Username) is not null)
            return new(ServiceResultStatus.BadRequest, Message: "Bu login artıq istifadə olunub.");

        var user = new AppUser
        {
            FullName = dto.FullName,
            Department = dto.Department,
            UserName = dto.Username,
            Role = UserRoleValues.ToStoredValue(requestedRole.Value),
            MuessiseId = muessiseId,
            BolmeId = bolmeId
        };

        var result = await _userManager.CreateAsync(user, dto.Password);
        if (!result.Succeeded)
            return new(
                ServiceResultStatus.BadRequest,
                Errors: result.Errors.Select(e => e.Description).ToList());

        return new(
            ServiceResultStatus.Success,
            new RegisterResponseDto { Message = "Qeydiyyat uğurlu oldu." });
    }

    public async Task<ServiceResult<LoginResponseDto>> LoginAsync(LoginDto dto)
    {
        var user = await _userManager.FindByNameAsync(dto.Username);
        if (user is null)
            return new(
                ServiceResultStatus.Unauthorized,
                Message: "İstifadəçi adı və ya şifrə yanlışdır.");

        var result = await _signInManager.CheckPasswordSignInAsync(
            user,
            dto.Password,
            lockoutOnFailure: true);
        if (result.IsLockedOut)
            return new(
                ServiceResultStatus.LockedOut,
                Message: "Hesab çox sayda uğursuz cəhd səbəbindən müvəqqəti kilidləndi. 15 dəqiqə sonra yenidən cəhd edin.");
        if (!result.Succeeded)
            return new(
                ServiceResultStatus.Unauthorized,
                Message: "İstifadəçi adı və ya şifrə yanlışdır.");

        user.LastLoginAt = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        _context.ActivityLogs.Add(new ActivityLogItem
        {
            Type = AuditEventType.Login.ToStorageValue(),
            UserFullName = user.FullName,
            UserLogin = user.UserName ?? string.Empty,
            Description = $"{user.FullName} ({user.Role}) sistemə daxil oldu"
        });
        await _context.SaveChangesAsync();

        return new(
            ServiceResultStatus.Success,
            new LoginResponseDto
            {
                Token = GenerateJwtToken(user),
                User = ToUserDto(user)
            });
    }

    public async Task<UserDto?> GetCurrentUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user is null ? null : ToUserDto(user);
    }

    public async Task<ServiceResult<ChangeCredentialsResponseDto>> ChangeCredentialsAsync(
        ChangeCredentialsDto dto,
        Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            return new(ServiceResultStatus.Unauthorized);

        var passwordCheck = await _signInManager.CheckPasswordSignInAsync(
            user,
            dto.CurrentPassword,
            lockoutOnFailure: false);
        if (!passwordCheck.Succeeded)
            return new(ServiceResultStatus.BadRequest, Message: "Cari şifrə yanlışdır.");

        if (!string.IsNullOrWhiteSpace(dto.NewUsername) && dto.NewUsername != user.UserName)
        {
            var existing = await _userManager.FindByNameAsync(dto.NewUsername);
            if (existing is not null)
                return new(ServiceResultStatus.BadRequest, Message: "Bu login artıq istifadə olunub.");

            user.UserName = dto.NewUsername;
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
                return new(
                    ServiceResultStatus.BadRequest,
                    Errors: updateResult.Errors.Select(e => e.Description).ToList());
        }

        if (!string.IsNullOrWhiteSpace(dto.NewPassword))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var passResult = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
            if (!passResult.Succeeded)
                return new(
                    ServiceResultStatus.BadRequest,
                    Errors: passResult.Errors.Select(e => e.Description).ToList());
        }

        return new(
            ServiceResultStatus.Success,
            new ChangeCredentialsResponseDto
            {
                Message = "Məlumatlar yeniləndi.",
                Token = GenerateJwtToken(user)
            });
    }

    private UserDto ToUserDto(AppUser user) => new()
    {
        Id = user.Id,
        FullName = user.FullName,
        Username = user.UserName ?? string.Empty,
        Role = user.Role,
        Department = user.Department,
        MuessiseId = user.MuessiseId,
        BolmeId = user.BolmeId,
        LastLoginAt = user.LastLoginAt
    };

    private string GenerateJwtToken(AppUser user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
            new Claim("fullName", user.FullName),
            new Claim("role", user.Role),
            new Claim("muessiseId", user.MuessiseId?.ToString() ?? ""),
            new Claim("bolmeId", user.BolmeId?.ToString() ?? "")
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(Convert.ToDouble(_config["Jwt:ExpireMinutes"]));

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"],
            audience: _config["Jwt:Audience"],
            claims: claims,
            expires: expires,
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
