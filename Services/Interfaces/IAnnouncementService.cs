using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IAnnouncementService
{
    Task<ServiceResult<List<AnnouncementDto>>> GetMineAsync(
        Guid userId,
        string userLogin);
    Task<ServiceResult<List<AnnouncementDto>>> GetAllAsync(Guid userId);
    Task<ServiceResult<AnnouncementDto>> CreateAsync(
        CreateAnnouncementDto dto,
        Guid userId);
    Task<ServiceResult<bool>> MarkReadAsync(Guid id, string userLogin);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid userId);
}
