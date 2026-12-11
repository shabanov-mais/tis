using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Mappers;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class NoteService : INoteService
{
    private readonly AppDbContext _context;

    public NoteService(AppDbContext context) => _context = context;

    public async Task<List<NoteDto>> GetAllAsync(string userLogin)
    {
        var notes = await _context.Notes
            .Where(n => n.UserLogin == userLogin)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();
        return notes.Select(NoteMapper.ToDto).ToList();
    }

    public async Task<NoteDto> CreateAsync(SaveNoteDto dto, string userLogin)
    {
        var note = NoteMapper.ToEntity(dto, userLogin);
        _context.Notes.Add(note);
        await _context.SaveChangesAsync();
        return NoteMapper.ToDto(note);
    }

    public async Task<NoteDto> UpdateAsync(
        Guid id,
        SaveNoteDto dto,
        string userLogin)
    {
        var note = await _context.Notes.FindAsync(id);
        if (note is null)
            throw new ServiceException(ServiceErrorKind.NotFound);
        if (note.UserLogin != userLogin)
            throw new ServiceException(ServiceErrorKind.Forbidden);

        NoteMapper.ApplyToEntity(note, dto);

        await _context.SaveChangesAsync();
        return NoteMapper.ToDto(note);
    }

    public async Task DeleteAsync(Guid id, string userLogin)
    {
        var note = await _context.Notes.FindAsync(id);
        if (note is null)
            throw new ServiceException(ServiceErrorKind.NotFound);
        if (note.UserLogin != userLogin)
            throw new ServiceException(ServiceErrorKind.Forbidden);

        _context.Notes.Remove(note);
        await _context.SaveChangesAsync();
        return;
    }
}
