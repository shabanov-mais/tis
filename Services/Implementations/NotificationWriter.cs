using TaskApi.Data;

namespace TaskApi.Services.Implementations;

public static class NotificationWriter
{
    public static void Add(
        AppDbContext context,
        IEnumerable<Guid> userIds,
        Guid actorId,
        NotificationType type,
        string title,
        string message,
        string? relatedEntityType = null,
        Guid? relatedEntityId = null)
    {
        foreach (var userId in userIds.Where(id => id != actorId).Distinct())
        {
            context.UserNotifications.Add(new UserNotification
            {
                UserId = userId,
                Type = type.ToStorageValue(),
                Title = title,
                Message = message,
                RelatedEntityType = relatedEntityType,
                RelatedEntityId = relatedEntityId
            });
        }
    }
}
