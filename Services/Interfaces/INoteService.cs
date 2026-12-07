using TaskApi.Services;

namespace TaskApi.Services.Interfaces;

public interface INoteService
{
    Task<List<NoteDto>> GetAllAsync(string userLogin);
    Task<NoteDto> CreateAsync(SaveNoteDto dto, string userLogin);
    Task<ServiceResult<NoteDto>> UpdateAsync(Guid id, SaveNoteDto dto, string userLogin);
    Task<ServiceResult<bool>> DeleteAsync(Guid id, string userLogin);
}
