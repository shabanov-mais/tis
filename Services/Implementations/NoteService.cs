using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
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
        return notes.Select(MapDto).ToList();
    }

    public async Task<NoteDto> CreateAsync(SaveNoteDto dto, string userLogin)
    {
        var note = new Note
        {
            UserLogin = userLogin,
            Text = dto.Text,
            Details = dto.Details,
            IsCompleted = dto.IsCompleted,
            IsDateEnabled = dto.IsDateEnabled,
            IsTimeEnabled = dto.IsTimeEnabled,
            Date = dto.Date,
            Time = dto.Time
        };
        _context.Notes.Add(note);
        await _context.SaveChangesAsync();
        return MapDto(note);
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

        note.Text = dto.Text;
        note.Details = dto.Details;
        note.IsCompleted = dto.IsCompleted;
        note.IsDateEnabled = dto.IsDateEnabled;
        note.IsTimeEnabled = dto.IsTimeEnabled;
        note.Date = dto.Date;
        note.Time = dto.Time;

        await _context.SaveChangesAsync();
        return MapDto(note);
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

    private static NoteDto MapDto(Note note) => new()
    {
        Id = note.Id,
        Text = note.Text,
        Details = note.Details,
        IsCompleted = note.IsCompleted,
        CreatedAt = note.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
        IsDateEnabled = note.IsDateEnabled,
        IsTimeEnabled = note.IsTimeEnabled,
        Date = note.Date,
        Time = note.Time
    };
}
