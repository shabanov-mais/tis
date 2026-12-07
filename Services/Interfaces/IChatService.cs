using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IChatService
{
    Task<List<ChatMessageDto>> GetMessagesAsync(string login, string with);
    Task<ServiceResult<ChatMessageDto>> SendAsync(SendChatMessageDto dto, string login);
    Task MarkReadAsync(string login, string from);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, string login);
    Task<ServiceResult<bool>> EditAsync(Guid id, EditChatMessageDto dto, string login);
    Task<int> GetUnreadCountAsync(string login, string? from);
    void Heartbeat(string login);
    List<string> GetOnlineLogins();
    Task<List<ChatConversationDto>> GetConversationsAsync(string login);
}
