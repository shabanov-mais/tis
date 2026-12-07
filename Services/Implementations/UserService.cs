using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Services;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class UserService : IUserService
{
    private readonly UserManager<AppUser> _userManager;

    public UserService(UserManager<AppUser> userManager) => _userManager = userManager;

    public async Task<ServiceResult<List<UserDto>>> GetAllAsync(
        Guid callerId,
        Guid? muessiseId,
        Guid? bolmeId)
    {
        var caller = await _userManager.FindByIdAsync(callerId.ToString());
        if (caller is null)
            return new(ServiceResultStatus.Unauthorized);

        IQueryable<AppUser> query = _userManager.Users;
        if (muessiseId.HasValue)
            query = query.Where(u => u.MuessiseId == muessiseId);
        if (bolmeId.HasValue)
            query = query.Where(u => u.BolmeId == bolmeId);

        var users = await query.ToListAsync();
        return new(ServiceResultStatus.Success, users.Select(MapUser).ToList());
    }

    public async Task<ServiceResult<UserDto>> GetByIdAsync(Guid id)
    {
        var user = await _userManager.FindByIdAsync(id.ToString());
        return user is null
            ? new(ServiceResultStatus.NotFound)
            : new(ServiceResultStatus.Success, MapUser(user));
    }

    public async Task<ServiceResult<UserDto>> UpdateAsync(
        Guid id,
        UpdateUserDto dto,
        Guid callerId)
    {
        var caller = await _userManager.FindByIdAsync(callerId.ToString());
        if (caller is null)
            return new(ServiceResultStatus.Unauthorized);
        if (!UserRoleValues.TryParse(caller.Role, out var callerRole) ||
            !UserRoleValues.CanManageUsers(callerRole))
            return new(ServiceResultStatus.Forbidden);

        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user is null)
            return new(ServiceResultStatus.NotFound);

        var newRole = string.IsNullOrWhiteSpace(dto.Role) ? user.Role : dto.Role.Trim();

        if (callerRole != UserRole.SuperAdmin)
        {
            if (callerRole == UserRole.Admin && user.MuessiseId != caller.MuessiseId)
                return new(ServiceResultStatus.Forbidden);
            if (callerRole == UserRole.DepartmentAdmin && user.BolmeId != caller.BolmeId)
                return new(ServiceResultStatus.Forbidden);

            if (user.Id == caller.Id)
            {
                if (newRole != caller.Role)
                    return new(ServiceResultStatus.Forbidden);
            }
            else
            {
                if (UserRoleValues.AdministrativeRank(user.Role) >=
                    UserRoleValues.AdministrativeRank(caller.Role))
                    return new(ServiceResultStatus.Forbidden);
                if (UserRoleValues.AdministrativeRank(newRole) >=
                    UserRoleValues.AdministrativeRank(caller.Role))
                    return new(ServiceResultStatus.Forbidden);
            }
        }

        user.FullName = dto.FullName;
        user.Role = newRole;
        user.AtaAdi = dto.AtaAdi;
        user.Rutbe = dto.Rutbe;
        user.Vezife = dto.Vezife;
        if (callerRole == UserRole.SuperAdmin)
        {
            if (dto.MuessiseId.HasValue) user.MuessiseId = dto.MuessiseId;
            if (dto.BolmeId.HasValue) user.BolmeId = dto.BolmeId;
        }

        if (!string.IsNullOrWhiteSpace(dto.Username) && dto.Username != user.UserName)
        {
            var existing = await _userManager.FindByNameAsync(dto.Username);
            if (existing is not null)
                return new(ServiceResultStatus.BadRequest, Message: "Bu login artıq istifadə olunub.");
            user.UserName = dto.Username;
        }

        var updateResult = await _userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
            return new(
                ServiceResultStatus.BadRequest,
                Errors: updateResult.Errors.Select(e => e.Description).ToList());

        if (!string.IsNullOrWhiteSpace(dto.NewPassword))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var passwordResult = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
            if (!passwordResult.Succeeded)
                return new(
                    ServiceResultStatus.BadRequest,
                    Errors: passwordResult.Errors.Select(e => e.Description).ToList());
        }

        return new(ServiceResultStatus.Success, MapUser(user));
    }

    public async Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid callerId)
    {
        var caller = await _userManager.FindByIdAsync(callerId.ToString());
        if (caller is null)
            return new(ServiceResultStatus.Unauthorized);
        if (!UserRoleValues.TryParse(caller.Role, out var callerRole) ||
            !UserRoleValues.CanManageUsers(callerRole))
            return new(ServiceResultStatus.Forbidden);

        if (id == caller.Id)
            return new(ServiceResultStatus.BadRequest, Message: "Özünüzü silə bilməzsiniz.");

        var user = await _userManager.FindByIdAsync(id.ToString());
        if (user is null)
            return new(ServiceResultStatus.NotFound);

        if (callerRole != UserRole.SuperAdmin)
        {
            if (callerRole == UserRole.Admin && user.MuessiseId != caller.MuessiseId)
                return new(ServiceResultStatus.Forbidden);
            if (callerRole == UserRole.DepartmentAdmin && user.BolmeId != caller.BolmeId)
                return new(ServiceResultStatus.Forbidden);
            if (UserRoleValues.AdministrativeRank(user.Role) >=
                UserRoleValues.AdministrativeRank(caller.Role))
                return new(ServiceResultStatus.Forbidden);
        }

        var result = await _userManager.DeleteAsync(user);
        if (!result.Succeeded)
            return new(
                ServiceResultStatus.BadRequest,
                Errors: result.Errors.Select(e => e.Description).ToList());

        return new(ServiceResultStatus.Success, true);
    }

    private static UserDto MapUser(AppUser user) => new()
    {
        Id = user.Id,
        FullName = user.FullName,
        Username = user.UserName ?? string.Empty,
        Role = user.Role,
        Department = user.Department,
        AtaAdi = user.AtaAdi,
        Rutbe = user.Rutbe,
        Vezife = user.Vezife,
        MuessiseId = user.MuessiseId,
        BolmeId = user.BolmeId,
        LastLoginAt = user.LastLoginAt
    };
}
