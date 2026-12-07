using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class NotificationService : INotificationService
{
    private readonly AppDbContext _context;

    public NotificationService(AppDbContext context) => _context = context;

    public async Task<List<UserNotificationDto>> GetMineAsync(Guid userId, bool unreadOnly)
    {
        var query = _context.UserNotifications.Where(n => n.UserId == userId);
        if (unreadOnly)
            query = query.Where(n => !n.IsRead);

        var notifications = await query
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();
        return notifications.Select(ToDto).ToList();
    }

    public Task<int> GetUnreadCountAsync(Guid userId) =>
        _context.UserNotifications.CountAsync(n => n.UserId == userId && !n.IsRead);

    public Task<UserNotificationDto?> MarkReadAsync(Guid id, Guid userId) =>
        UpdateReadStateAsync(id, userId, isRead: true);

    public Task<UserNotificationDto?> MarkUnreadAsync(Guid id, Guid userId) =>
        UpdateReadStateAsync(id, userId, isRead: false);

    public async Task<bool> DeleteAsync(Guid id, Guid userId)
    {
        var notification = await FindMineAsync(id, userId);
        if (notification is null)
            return false;

        _context.UserNotifications.Remove(notification);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task ClearAllAsync(Guid userId)
    {
        await _context.UserNotifications
            .Where(n => n.UserId == userId)
            .ExecuteDeleteAsync();
    }

    private async Task<UserNotificationDto?> UpdateReadStateAsync(Guid id, Guid userId, bool isRead)
    {
        var notification = await FindMineAsync(id, userId);
        if (notification is null)
            return null;

        notification.IsRead = isRead;
        notification.ReadAt = isRead ? DateTime.UtcNow : null;
        await _context.SaveChangesAsync();
        return ToDto(notification);
    }

    private Task<UserNotification?> FindMineAsync(Guid id, Guid userId) =>
        _context.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

    private static UserNotificationDto ToDto(UserNotification notification) => new()
    {
        Id = notification.Id,
        Type = notification.Type,
        Title = notification.Title,
        Message = notification.Message,
        CreatedAt = notification.CreatedAt,
        IsRead = notification.IsRead,
        ReadAt = notification.ReadAt,
        RelatedEntityType = notification.RelatedEntityType,
        RelatedEntityId = notification.RelatedEntityId
    };
}
