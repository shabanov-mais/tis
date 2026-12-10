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
            .OrderByDescending(n => n.YaranmaTarixi)
            .ToListAsync();
        return notes.Select(MapDto).ToList();
    }

    public async Task<NoteDto> CreateAsync(SaveNoteDto dto, string userLogin)
    {
        var note = new Note
        {
            UserLogin = userLogin,
            Metn = dto.Metn,
            Notlar = dto.Notlar,
            Tamamlanib = dto.Tamamlanib,
            TarixAktiv = dto.TarixAktiv,
            SaatAktiv = dto.SaatAktiv,
            Tarix = dto.Tarix,
            Saat = dto.Saat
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

        note.Metn = dto.Metn;
        note.Notlar = dto.Notlar;
        note.Tamamlanib = dto.Tamamlanib;
        note.TarixAktiv = dto.TarixAktiv;
        note.SaatAktiv = dto.SaatAktiv;
        note.Tarix = dto.Tarix;
        note.Saat = dto.Saat;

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
        Metn = note.Metn,
        Notlar = note.Notlar,
        Tamamlanib = note.Tamamlanib,
        YaranmaTarixi = note.YaranmaTarixi.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
        TarixAktiv = note.TarixAktiv,
        SaatAktiv = note.SaatAktiv,
        Tarix = note.Tarix,
        Saat = note.Saat
    };
}
