using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class ChatService : IChatService
{
    private static readonly ConcurrentDictionary<string, DateTime> LastSeen = new();

    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public ChatService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<List<ChatMessageDto>> GetMessagesAsync(string login, string with)
    {
        var messages = await _context.ChatMessages
            .Where(m => !m.IsDeleted &&
                ((m.SenderLogin == login && m.ReceiverLogin == with) ||
                 (m.SenderLogin == with && m.ReceiverLogin == login)))
            .OrderBy(m => m.CreatedAt)
            .ToListAsync();
        return messages.Select(MapDto).ToList();
    }

    public async Task<ServiceResult<ChatMessageDto>> SendAsync(
        SendChatMessageDto dto,
        string login)
    {
        var sender = await _userManager.FindByNameAsync(login);
        var recipient = await _userManager.FindByNameAsync(dto.ReceiverLogin);
        ChatMessage? repliedMessage = null;
        if (dto.ReplyToMessageId.HasValue)
        {
            repliedMessage = await _context.ChatMessages.FirstOrDefaultAsync(m =>
                m.Id == dto.ReplyToMessageId.Value &&
                !m.IsDeleted &&
                ((m.SenderLogin == login && m.ReceiverLogin == dto.ReceiverLogin) ||
                 (m.SenderLogin == dto.ReceiverLogin && m.ReceiverLogin == login)));
            if (repliedMessage is null)
            {
                return new(
                    ServiceResultStatus.BadRequest,
                    Message: "Cavab verilən mesaj bu söhbətdə tapılmadı.");
            }
        }

        var message = new ChatMessage
        {
            SenderLogin = login,
            SenderName = sender?.FullName ?? login,
            ReceiverLogin = dto.ReceiverLogin,
            ReceiverName = dto.ReceiverName,
            Text = dto.Text,
            ReplyToMessageId = repliedMessage?.Id,
            ReplyToSenderName = repliedMessage?.SenderName,
            ReplyToText = repliedMessage?.Text,
            FileName = dto.FileName,
            FileType = dto.FileType,
            FileBase64 = dto.FileBase64
        };
        _context.ChatMessages.Add(message);
        if (sender is not null && recipient is not null)
        {
            NotificationWriter.Add(
                _context,
                [recipient.Id],
                sender.Id,
                NotificationType.ChatMessage,
                "Yeni mesaj",
                $"{sender.FullName} sizə mesaj göndərdi.",
                "chat",
                message.Id);
        }

        await _context.SaveChangesAsync();
        return new(ServiceResultStatus.Success, MapDto(message));
    }

    public async Task MarkReadAsync(string login, string from)
    {
        var unread = await _context.ChatMessages
            .Where(m => m.SenderLogin == from && m.ReceiverLogin == login && !m.IsRead)
            .ToListAsync();
        foreach (var message in unread)
            message.IsRead = true;
        await _context.SaveChangesAsync();
    }

    public async Task<ServiceResult<bool>> DeleteAsync(Guid id, string login)
    {
        var message = await _context.ChatMessages.FindAsync(id);
        if (message is null)
            return new(ServiceResultStatus.NotFound);
        if (message.SenderLogin != login)
            return new(ServiceResultStatus.Forbidden);

        message.IsDeleted = true;
        await _context.SaveChangesAsync();
        return new(ServiceResultStatus.Success, true);
    }

    public async Task<ServiceResult<bool>> EditAsync(
        Guid id,
        EditChatMessageDto dto,
        string login)
    {
        var message = await _context.ChatMessages.FindAsync(id);
        if (message is null)
            return new(ServiceResultStatus.NotFound);
        if (message.SenderLogin != login)
            return new(ServiceResultStatus.Forbidden);

        message.Text = dto.Text;
        message.IsEdited = true;
        await _context.SaveChangesAsync();
        return new(ServiceResultStatus.Success, true);
    }

    public Task<int> GetUnreadCountAsync(string login, string? from)
    {
        var query = _context.ChatMessages
            .Where(m => m.ReceiverLogin == login && !m.IsRead && !m.IsDeleted);
        if (!string.IsNullOrEmpty(from))
            query = query.Where(m => m.SenderLogin == from);
        return query.CountAsync();
    }

    public void Heartbeat(string login) => LastSeen[login] = DateTime.UtcNow;

    public List<string> GetOnlineLogins() =>
        LastSeen
            .Where(kv => (DateTime.UtcNow - kv.Value).TotalMinutes < 2)
            .Select(kv => kv.Key)
            .ToList();

    public async Task<List<ChatConversationDto>> GetConversationsAsync(string login)
    {
        var messages = await _context.ChatMessages
            .Where(m => !m.IsDeleted && (m.SenderLogin == login || m.ReceiverLogin == login))
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();

        var partners = messages
            .Select(m => m.SenderLogin == login ? m.ReceiverLogin : m.SenderLogin)
            .Distinct()
            .ToList();

        return partners.Select(partner =>
        {
            var lastMessage = messages.First(m =>
                (m.SenderLogin == login && m.ReceiverLogin == partner) ||
                (m.SenderLogin == partner && m.ReceiverLogin == login));
            var unread = messages.Count(m =>
                m.SenderLogin == partner && m.ReceiverLogin == login && !m.IsRead);
            return new ChatConversationDto
            {
                PartnerLogin = partner,
                LastMessage = MapDto(lastMessage),
                UnreadCount = unread
            };
        }).ToList();
    }

    private static ChatMessageDto MapDto(ChatMessage message) => new()
    {
        Id = message.Id,
        SenderLogin = message.SenderLogin,
        SenderName = message.SenderName,
        ReceiverLogin = message.ReceiverLogin,
        ReceiverName = message.ReceiverName,
        Text = message.Text,
        ReplyToMessageId = message.ReplyToMessageId,
        ReplyToSenderName = message.ReplyToSenderName,
        ReplyToText = message.ReplyToText,
        CreatedAt = message.CreatedAt,
        IsRead = message.IsRead,
        IsDeleted = message.IsDeleted,
        IsEdited = message.IsEdited,
        FileName = message.FileName,
        FileType = message.FileType,
        FileBase64 = message.FileBase64
    };
}
