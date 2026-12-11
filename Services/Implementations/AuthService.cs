using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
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

    public async Task<RegisterResponseDto> RegisterAsync(
        RegisterDto dto,
        Guid callerId)
    {
        var caller = await _userManager.FindByIdAsync(callerId.ToString());
        if (caller is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        if (!UserRoleValues.TryParse(caller.Role, out var callerRole) ||
            !UserRoleValues.CanManageUsers(callerRole))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var requestedRole = string.IsNullOrWhiteSpace(dto.Role)
            ? UserRole.Employee
            : UserRoleValues.TryParse(dto.Role.Trim(), out var parsedRole)
                ? parsedRole
                : (UserRole?)null;
        if (!requestedRole.HasValue)
            throw new ServiceException(ServiceErrorKind.Forbidden);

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
            throw new ServiceException(ServiceErrorKind.Forbidden);

        Guid? institutionId = dto.InstitutionId;
        Guid? departmentId = dto.DepartmentId;
        if (callerRole == UserRole.Admin)
        {
            institutionId = caller.InstitutionId;
        }
        else if (callerRole == UserRole.DepartmentAdmin)
        {
            institutionId = caller.InstitutionId;
            departmentId = caller.DepartmentId;
        }

        if (await _userManager.FindByNameAsync(dto.Username) is not null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Bu login artıq istifadə olunub.");

        var requestedRank = dto.Rank?.Trim();
        var rank = string.IsNullOrWhiteSpace(requestedRank)
            ? null
            : await _context.UserRanks.FirstOrDefaultAsync(r => r.Name.ToLower() == requestedRank.ToLower());
        if (!string.IsNullOrWhiteSpace(requestedRank) && rank is null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Rütbə kataloqda tapılmadı.");

        var user = new AppUser
        {
            FullName = dto.FullName,
            Department = dto.Department,
            UserName = dto.Username,
            Role = UserRoleValues.ToStoredValue(requestedRole.Value),
            FatherName = dto.FatherName?.Trim(),
            Rank = rank?.Name,
            Position = dto.Position?.Trim(),
            InstitutionId = institutionId,
            DepartmentId = departmentId
        };

        var result = await _userManager.CreateAsync(user, dto.Password);
        if (!result.Succeeded)
            throw new ServiceException(ServiceErrorKind.BadRequest, errors: result.Errors.Select(IdentityErrorLocalizer.Localize).ToList());

        return new RegisterResponseDto { Message = "Qeydiyyat uğurlu oldu." };
    }

    public async Task<LoginResponseDto> LoginAsync(LoginDto dto)
    {
        var user = await _userManager.FindByNameAsync(dto.Username);
        if (user is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized, message: "İstifadəçi adı və ya şifrə yanlışdır.");

        var result = await _signInManager.CheckPasswordSignInAsync(
            user,
            dto.Password,
            lockoutOnFailure: true);
        if (result.IsLockedOut)
            throw new ServiceException(ServiceErrorKind.LockedOut, message: "Hesab çox sayda uğursuz cəhd səbəbindən müvəqqəti kilidləndi. 15 dəqiqə sonra yenidən cəhd edin.");
        if (!result.Succeeded)
            throw new ServiceException(ServiceErrorKind.Unauthorized, message: "İstifadəçi adı və ya şifrə yanlışdır.");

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

        return new LoginResponseDto
            {
                Token = GenerateJwtToken(user),
                User = await ToUserDtoAsync(user)
            };
    }

    public async Task<UserDto?> GetCurrentUserAsync(Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        return user is null ? null : await ToUserDtoAsync(user);
    }

    public async Task<ChangeCredentialsResponseDto> ChangeCredentialsAsync(
        ChangeCredentialsDto dto,
        Guid userId)
    {
        var user = await _userManager.FindByIdAsync(userId.ToString());
        if (user is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        var passwordCheck = await _signInManager.CheckPasswordSignInAsync(
            user,
            dto.CurrentPassword,
            lockoutOnFailure: false);
        if (!passwordCheck.Succeeded)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Cari şifrə yanlışdır.");

        if (!string.IsNullOrWhiteSpace(dto.NewUsername) && dto.NewUsername != user.UserName)
        {
            var existing = await _userManager.FindByNameAsync(dto.NewUsername);
            if (existing is not null)
                throw new ServiceException(ServiceErrorKind.BadRequest, message: "Bu login artıq istifadə olunub.");

            user.UserName = dto.NewUsername;
            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
                throw new ServiceException(ServiceErrorKind.BadRequest, errors: updateResult.Errors.Select(IdentityErrorLocalizer.Localize).ToList());
        }

        if (!string.IsNullOrWhiteSpace(dto.NewPassword))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var passResult = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
            if (!passResult.Succeeded)
                throw new ServiceException(ServiceErrorKind.BadRequest, errors: passResult.Errors.Select(IdentityErrorLocalizer.Localize).ToList());
        }

        return new ChangeCredentialsResponseDto
            {
                Message = "Məlumatlar yeniləndi.",
                Token = GenerateJwtToken(user)
            };
    }

    private async Task<UserDto> ToUserDtoAsync(AppUser user)
    {
        var rank = await _context.UserRanks.AsNoTracking().FirstOrDefaultAsync(r =>
            r.Name.ToLower() == (user.Rank ?? string.Empty).ToLower());
        return new UserDto
        {
            Id = user.Id,
            FullName = user.FullName,
            Username = user.UserName ?? string.Empty,
            Role = user.Role,
            Department = user.Department,
            FatherName = user.FatherName,
            Rank = user.Rank,
            IsMilitaryRank = rank?.IsMilitary,
            RankHierarchyOrder = rank?.HierarchyOrder,
            Position = user.Position,
            InstitutionId = user.InstitutionId,
            DepartmentId = user.DepartmentId,
            LastLoginAt = user.LastLoginAt
        };
    }

    private string GenerateJwtToken(AppUser user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
            new Claim("fullName", user.FullName),
            new Claim("role", user.Role),
            new Claim("muessiseId", user.InstitutionId?.ToString() ?? ""),
            new Claim("bolmeId", user.DepartmentId?.ToString() ?? "")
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
