namespace TaskApi.Services.Interfaces;

public interface INotificationService
{
    Task<List<UserNotificationDto>> GetMineAsync(Guid userId, bool unreadOnly);
    Task<int> GetUnreadCountAsync(Guid userId);
    Task<UserNotificationDto?> MarkReadAsync(Guid id, Guid userId);
    Task<UserNotificationDto?> MarkUnreadAsync(Guid id, Guid userId);
    Task<bool> DeleteAsync(Guid id, Guid userId);
    Task ClearAllAsync(Guid userId);
}
