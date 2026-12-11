using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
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

    public async Task<List<AnnouncementDto>> GetMineAsync(
        Guid userId,
        string userLogin)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        var announcements = await _context.Announcements
            .Include(a => a.Reads)
            .Include(a => a.Creator)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        var mine = announcements.Where(a =>
            a.Recipients.Contains(userLogin) ||
            (a.IsForAll && (a.Creator?.InstitutionId == null ||
                            a.Creator?.InstitutionId == current.InstitutionId)));

        return mine.Select(MapToDto).ToList();
    }

    public async Task<List<AnnouncementDto>> GetAllAsync(Guid userId)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);
        if (!UserRoleValues.TryParse(current.Role, out var currentRole) ||
            !UserRoleValues.CanManageUsers(currentRole))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var announcements = await _context.Announcements
            .Include(a => a.Reads)
            .Include(a => a.Creator)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        if (currentRole != UserRole.SuperAdmin)
        {
            announcements = announcements
                .Where(a => a.Creator?.InstitutionId == current.InstitutionId)
                .ToList();
        }

        return announcements.Select(MapToDto).ToList();
    }

    public async Task<AnnouncementDto> CreateAsync(
        CreateAnnouncementDto dto,
        Guid userId)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);
        if (!UserRoleValues.TryParse(current.Role, out var currentRole) ||
            !UserRoleValues.CanManageUsers(currentRole))
            throw new ServiceException(ServiceErrorKind.Forbidden);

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
                    .Where(u => u.InstitutionId == current.InstitutionId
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
            if (current.InstitutionId.HasValue)
                users = users.Where(u => u.InstitutionId == current.InstitutionId);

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

        return MapToDto(announcement);
    }

    public async Task MarkReadAsync(Guid id, string userLogin)
    {
        var announcement = await _context.Announcements
            .Include(a => a.Reads)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (announcement is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (!announcement.Reads.Any(r => r.UserLogin == userLogin))
        {
            _context.AnnouncementReads.Add(new AnnouncementRead
            {
                AnnouncementId = id,
                UserLogin = userLogin
            });
            await _context.SaveChangesAsync();
        }

        return;
    }

    public async Task DeleteAsync(Guid id, Guid userId)
    {
        var current = await GetUserAsync(userId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);
        if (!UserRoleValues.TryParse(current.Role, out var currentRole) ||
            !UserRoleValues.CanManageUsers(currentRole))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var announcement = await _context.Announcements
            .Include(a => a.Creator)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (announcement is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (currentRole != UserRole.SuperAdmin &&
            announcement.Creator?.InstitutionId != current.InstitutionId)
            throw new ServiceException(ServiceErrorKind.Forbidden);

        _context.Announcements.Remove(announcement);
        await _context.SaveChangesAsync();
        return;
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
