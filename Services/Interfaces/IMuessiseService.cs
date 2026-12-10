using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface IMuessiseService
{
    Task<List<object>> GetAllAsync(Guid callerId);
    Task<MuessiseDto> GetByIdAsync(Guid id, Guid callerId);
    Task<MuessiseDto> CreateAsync(CreateMuessiseDto dto, Guid callerId);
    Task<MuessiseDto> UpdateAsync(Guid id, UpdateMuessiseDto dto, Guid callerId);
    Task DeleteAsync(Guid id, Guid callerId);
}
