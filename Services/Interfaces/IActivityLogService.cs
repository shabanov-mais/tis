using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IActivityLogService
{
    Task<ServiceResult<List<ActivityLogDto>>> GetAllAsync(Guid callerId);
}
