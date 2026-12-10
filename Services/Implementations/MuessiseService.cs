using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class MuessiseService : IMuessiseService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public MuessiseService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<List<object>> GetAllAsync(Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        var muessiseler = await _context.Muessiseler
            .Include(m => m.Users)
            .Include(m => m.Bolmeler)
            .ToListAsync();

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin))
        {
            return muessiseler.Select(m => (object)new { m.Id, m.Ad, m.Logo }).ToList();
        }

        return muessiseler.Select(m => (object)new MuessiseDto
            {
                Id = m.Id,
                Ad = m.Ad,
                AdminUsername = m.AdminUsername,
                YaranmaTarixi = m.YaranmaTarixi,
                UserCount = m.Users.Count,
                BolmeCount = m.Bolmeler.Count,
                Logo = m.Logo
            }).ToList();
    }

    public async Task<MuessiseDto> GetByIdAsync(Guid id, Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin) && current.MuessiseId != id)
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var muessise = await _context.Muessiseler
            .Include(m => m.Users)
            .Include(m => m.Bolmeler)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (muessise is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        return new MuessiseDto
            {
                Id = muessise.Id,
                Ad = muessise.Ad,
                AdminUsername = muessise.AdminUsername,
                YaranmaTarixi = muessise.YaranmaTarixi,
                UserCount = muessise.Users.Count,
                BolmeCount = muessise.Bolmeler.Count,
                Logo = muessise.Logo
            };
    }

    public async Task<MuessiseDto> CreateAsync(
        CreateMuessiseDto dto,
        Guid callerId)
    {
        if (!await IsSuperAdminAsync(callerId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        if (await _userManager.FindByNameAsync(dto.AdminUsername) is not null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Bu login artıq istifadə olunub.");

        var muessise = new Muessise
        {
            Ad = dto.Ad.Trim(),
            AdminUsername = dto.AdminUsername.Trim(),
            YaranmaTarixi = DateTime.UtcNow,
            Logo = dto.Logo
        };

        _context.Muessiseler.Add(muessise);
        await _context.SaveChangesAsync();

        var adminUser = new AppUser
        {
            UserName = dto.AdminUsername.Trim(),
            FullName = dto.AdminFullName.Trim(),
            Role = UserRoleValues.ToStoredValue(UserRole.Admin),
            MuessiseId = muessise.Id
        };

        var result = await _userManager.CreateAsync(adminUser, dto.AdminPassword);
        if (!result.Succeeded)
        {
            _context.Muessiseler.Remove(muessise);
            await _context.SaveChangesAsync();
            throw new ServiceException(ServiceErrorKind.BadRequest, errors: result.Errors.Select(IdentityErrorLocalizer.Localize).ToList());
        }

        return new MuessiseDto
            {
                Id = muessise.Id,
                Ad = muessise.Ad,
                AdminUsername = muessise.AdminUsername,
                YaranmaTarixi = muessise.YaranmaTarixi,
                UserCount = 1,
                BolmeCount = 0,
                Logo = muessise.Logo
            };
    }

    public async Task<MuessiseDto> UpdateAsync(
        Guid id,
        UpdateMuessiseDto dto,
        Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin) &&
            !(UserRoleValues.Is(current.Role, UserRole.Admin) && current.MuessiseId == id))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var muessise = await _context.Muessiseler.FindAsync(id);
        if (muessise is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (!string.IsNullOrWhiteSpace(dto.Ad))
            muessise.Ad = dto.Ad.Trim();
        if (dto.Logo is not null)
            muessise.Logo = dto.Logo == "" ? null : dto.Logo;

        await _context.SaveChangesAsync();

        return new MuessiseDto
            {
                Id = muessise.Id,
                Ad = muessise.Ad,
                AdminUsername = muessise.AdminUsername,
                YaranmaTarixi = muessise.YaranmaTarixi,
                Logo = muessise.Logo
            };
    }

    public async Task DeleteAsync(Guid id, Guid callerId)
    {
        if (!await IsSuperAdminAsync(callerId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var muessise = await _context.Muessiseler
            .Include(m => m.Users)
            .Include(m => m.Bolmeler)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (muessise is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        foreach (var user in muessise.Users.ToList())
            await _userManager.DeleteAsync(user);

        _context.Muessiseler.Remove(muessise);
        await _context.SaveChangesAsync();
        return;
    }

    private Task<AppUser?> GetUserAsync(Guid userId) =>
        _userManager.FindByIdAsync(userId.ToString());

    private async Task<bool> IsSuperAdminAsync(Guid userId) =>
        UserRoleValues.Is((await GetUserAsync(userId))?.Role, UserRole.SuperAdmin);
}
