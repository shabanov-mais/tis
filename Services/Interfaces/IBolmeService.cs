using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IBolmeService
{
    Task<List<BolmeDto>> GetAllAsync(Guid callerId, Guid? muessiseId);
    Task<BolmeDto> CreateAsync(CreateBolmeDto dto, Guid callerId);
    Task<BolmeDto> UpdateAsync(Guid id, UpdateBolmeDto dto, Guid callerId);
    Task DeleteAsync(Guid id, Guid callerId);
}
