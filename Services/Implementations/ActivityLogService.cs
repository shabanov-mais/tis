using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class ActivityLogService : IActivityLogService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public ActivityLogService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<List<ActivityLogDto>> GetAllAsync(Guid callerId)
    {
        var user = await _userManager.FindByIdAsync(callerId.ToString());
        if (user is null ||
            !UserRoleValues.TryParse(user.Role, out var userRole) ||
            !UserRoleValues.CanManageUsers(userRole))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        IQueryable<ActivityLogItem> query = _context.ActivityLogs
            .OrderByDescending(log => log.CreatedAt);

        if (userRole != UserRole.SuperAdmin)
        {
            var scopeLogins = userRole == UserRole.Admin
                ? await _context.Users.Where(u => u.InstitutionId == user.InstitutionId)
                    .Select(u => u.UserName!)
                    .ToListAsync()
                : await _context.Users.Where(u => u.DepartmentId == user.DepartmentId)
                    .Select(u => u.UserName!)
                    .ToListAsync();

            query = query.Where(log => scopeLogins.Contains(log.UserLogin));
        }

        var logs = await query.Take(500).ToListAsync();
        return logs.Select(log => new ActivityLogDto
            {
                Id = log.Id,
                Type = log.Type,
                UserFullName = log.UserFullName,
                UserLogin = log.UserLogin,
                Description = log.Description,
                CreatedAt = log.CreatedAt
            }).ToList();
    }
}
