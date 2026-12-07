using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IUserService
{
    Task<ServiceResult<List<UserDto>>> GetAllAsync(
        Guid callerId,
        Guid? muessiseId,
        Guid? bolmeId);
    Task<ServiceResult<UserDto>> GetByIdAsync(Guid id);
    Task<ServiceResult<UserDto>> UpdateAsync(Guid id, UpdateUserDto dto, Guid callerId);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid callerId);
}
