using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IActivityLogService
{
    Task<List<ActivityLogDto>> GetAllAsync(Guid callerId);
}
