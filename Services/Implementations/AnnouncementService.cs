using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class AnnouncementService : IAnnouncementService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public AnnouncementService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<ServiceResult<List<AnnouncementDto>>> GetMineAsync(
        Guid userId,
        string userLogin)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);

        var announcements = await _context.Announcements
            .Include(a => a.Reads)
            .Include(a => a.Creator)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        var mine = announcements.Where(a =>
            a.Recipients.Contains(userLogin) ||
            (a.IsForAll && (a.Creator?.MuessiseId == null ||
                            a.Creator?.MuessiseId == current.MuessiseId)));

        return new(
            ServiceResultStatus.Success,
            mine.Select(MapToDto).ToList());
    }

    public async Task<ServiceResult<List<AnnouncementDto>>> GetAllAsync(Guid userId)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);
        if (!UserRoleValues.TryParse(current.Role, out var currentRole) ||
            !UserRoleValues.CanManageUsers(currentRole))
            return new(ServiceResultStatus.Forbidden);

        var announcements = await _context.Announcements
            .Include(a => a.Reads)
            .Include(a => a.Creator)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        if (currentRole != UserRole.SuperAdmin)
        {
            announcements = announcements
                .Where(a => a.Creator?.MuessiseId == current.MuessiseId)
                .ToList();
        }

        return new(
            ServiceResultStatus.Success,
            announcements.Select(MapToDto).ToList());
    }

    public async Task<ServiceResult<AnnouncementDto>> CreateAsync(
        CreateAnnouncementDto dto,
        Guid userId)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);
        if (!UserRoleValues.TryParse(current.Role, out var currentRole) ||
            !UserRoleValues.CanManageUsers(currentRole))
            return new(ServiceResultStatus.Forbidden);

        var announcement = new Announcement
        {
            Title = dto.Title,
            Text = dto.Text,
            CreatorId = userId,
            IsForAll = dto.IsForAll
        };

        List<Guid> recipientIds;
        if (!dto.IsForAll)
        {
            var recipients = dto.RecipientLogins;
            if (currentRole != UserRole.SuperAdmin)
            {
                recipients = await _context.Users
                    .Where(u => u.MuessiseId == current.MuessiseId
                                && u.UserName != null
                                && recipients.Contains(u.UserName))
                    .Select(u => u.UserName!)
                    .ToListAsync();
            }

            announcement.Recipients = recipients;
            recipientIds = await _context.Users
                .Where(u => u.UserName != null && recipients.Contains(u.UserName))
                .Select(u => u.Id)
                .ToListAsync();
        }
        else
        {
            var users = _context.Users.AsQueryable();
            if (current.MuessiseId.HasValue)
                users = users.Where(u => u.MuessiseId == current.MuessiseId);

            recipientIds = await users.Select(u => u.Id).ToListAsync();
        }

        _context.Announcements.Add(announcement);
        NotificationWriter.Add(
            _context,
            recipientIds,
            userId,
            NotificationType.Announcement,
            $"Yeni elan: {announcement.Title}",
            announcement.Text,
            "announcement",
            announcement.Id);
        await _context.SaveChangesAsync();

        return new(
            ServiceResultStatus.Success,
            MapToDto(announcement));
    }

    public async Task<ServiceResult<bool>> MarkReadAsync(Guid id, string userLogin)
    {
        var announcement = await _context.Announcements
            .Include(a => a.Reads)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (announcement is null)
            return new(ServiceResultStatus.NotFound);

        if (!announcement.Reads.Any(r => r.UserLogin == userLogin))
        {
            _context.AnnouncementReads.Add(new AnnouncementRead
            {
                AnnouncementId = id,
                UserLogin = userLogin
            });
            await _context.SaveChangesAsync();
        }

        return new(ServiceResultStatus.Success, true);
    }

    public async Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid userId)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);
        if (!UserRoleValues.TryParse(current.Role, out var currentRole) ||
            !UserRoleValues.CanManageUsers(currentRole))
            return new(ServiceResultStatus.Forbidden);

        var announcement = await _context.Announcements
            .Include(a => a.Creator)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (announcement is null)
            return new(ServiceResultStatus.NotFound);

        if (currentRole != UserRole.SuperAdmin &&
            announcement.Creator?.MuessiseId != current.MuessiseId)
            return new(ServiceResultStatus.Forbidden);

        _context.Announcements.Remove(announcement);
        await _context.SaveChangesAsync();
        return new(ServiceResultStatus.Success, true);
    }

    private Task<AppUser?> GetUserAsync(Guid userId) =>
        _userManager.FindByIdAsync(userId.ToString());

    private static AnnouncementDto MapToDto(Announcement announcement) => new()
    {
        Id = announcement.Id,
        Title = announcement.Title,
        Text = announcement.Text,
        CreatedAt = announcement.CreatedAt,
        IsForAll = announcement.IsForAll,
        Recipients = announcement.Recipients,
        ReadByLogins = announcement.Reads.Select(r => r.UserLogin).ToList(),
        CreatorLogin = announcement.Creator?.UserName ?? string.Empty
    };
}
