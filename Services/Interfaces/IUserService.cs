using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IUserService
{
    Task<List<UserDto>> GetAllAsync(
        Guid callerId,
        Guid? muessiseId,
        Guid? bolmeId);
    Task<UserDto> GetByIdAsync(Guid id);
    Task<UserDto> UpdateAsync(Guid id, UpdateUserDto dto, Guid callerId);
    Task DeleteAsync(Guid id, Guid callerId);
}
