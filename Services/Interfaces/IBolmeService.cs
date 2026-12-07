using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IBolmeService
{
    Task<ServiceResult<List<BolmeDto>>> GetAllAsync(Guid callerId, Guid? muessiseId);
    Task<ServiceResult<BolmeDto>> CreateAsync(CreateBolmeDto dto, Guid callerId);
    Task<ServiceResult<BolmeDto>> UpdateAsync(Guid id, UpdateBolmeDto dto, Guid callerId);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid callerId);
}
