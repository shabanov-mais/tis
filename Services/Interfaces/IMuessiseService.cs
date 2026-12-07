using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IMuessiseService
{
    Task<ServiceResult<List<object>>> GetAllAsync(Guid callerId);
    Task<ServiceResult<MuessiseDto>> GetByIdAsync(Guid id, Guid callerId);
    Task<ServiceResult<MuessiseDto>> CreateAsync(CreateMuessiseDto dto, Guid callerId);
    Task<ServiceResult<MuessiseDto>> UpdateAsync(Guid id, UpdateMuessiseDto dto, Guid callerId);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid callerId);
}
