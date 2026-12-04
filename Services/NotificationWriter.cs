using TaskApi.Data;

public static class NotificationWriter
{
    public static void Add(
        AppDbContext context,
        IEnumerable<Guid> userIds,
        Guid actorId,
        string type,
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
                Type = type,
                Title = title,
                Message = message,
                RelatedEntityType = relatedEntityType,
                RelatedEntityId = relatedEntityId
            });
        }
    }
}
