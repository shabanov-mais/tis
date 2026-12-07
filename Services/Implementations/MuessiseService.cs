using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services;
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

    public async Task<ServiceResult<List<object>>> GetAllAsync(Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);

        var muessiseler = await _context.Muessiseler
            .Include(m => m.Users)
            .Include(m => m.Bolmeler)
            .ToListAsync();

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin))
        {
            return new(
                ServiceResultStatus.Success,
                muessiseler.Select(m => (object)new { m.Id, m.Ad, m.Logo }).ToList());
        }

        return new(
            ServiceResultStatus.Success,
            muessiseler.Select(m => (object)new MuessiseDto
            {
                Id = m.Id,
                Ad = m.Ad,
                AdminUsername = m.AdminUsername,
                YaranmaTarixi = m.YaranmaTarixi,
                UserCount = m.Users.Count,
                BolmeCount = m.Bolmeler.Count,
                Logo = m.Logo
            }).ToList());
    }

    public async Task<ServiceResult<MuessiseDto>> GetByIdAsync(Guid id, Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin) && current.MuessiseId != id)
            return new(ServiceResultStatus.Forbidden);

        var muessise = await _context.Muessiseler
            .Include(m => m.Users)
            .Include(m => m.Bolmeler)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (muessise is null)
            return new(ServiceResultStatus.NotFound);

        return new(
            ServiceResultStatus.Success,
            new MuessiseDto
            {
                Id = muessise.Id,
                Ad = muessise.Ad,
                AdminUsername = muessise.AdminUsername,
                YaranmaTarixi = muessise.YaranmaTarixi,
                UserCount = muessise.Users.Count,
                BolmeCount = muessise.Bolmeler.Count,
                Logo = muessise.Logo
            });
    }

    public async Task<ServiceResult<MuessiseDto>> CreateAsync(
        CreateMuessiseDto dto,
        Guid callerId)
    {
        if (!await IsSuperAdminAsync(callerId))
            return new(ServiceResultStatus.Forbidden);

        if (await _userManager.FindByNameAsync(dto.AdminUsername) is not null)
            return new(ServiceResultStatus.BadRequest, Message: "Bu login artıq istifadə olunub.");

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
            return new(
                ServiceResultStatus.BadRequest,
                Errors: result.Errors.Select(e => e.Description).ToList());
        }

        return new(
            ServiceResultStatus.Success,
            new MuessiseDto
            {
                Id = muessise.Id,
                Ad = muessise.Ad,
                AdminUsername = muessise.AdminUsername,
                YaranmaTarixi = muessise.YaranmaTarixi,
                UserCount = 1,
                BolmeCount = 0,
                Logo = muessise.Logo
            });
    }

    public async Task<ServiceResult<MuessiseDto>> UpdateAsync(
        Guid id,
        UpdateMuessiseDto dto,
        Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            return new(ServiceResultStatus.Unauthorized);

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin) &&
            !(UserRoleValues.Is(current.Role, UserRole.Admin) && current.MuessiseId == id))
            return new(ServiceResultStatus.Forbidden);

        var muessise = await _context.Muessiseler.FindAsync(id);
        if (muessise is null)
            return new(ServiceResultStatus.NotFound);

        if (!string.IsNullOrWhiteSpace(dto.Ad))
            muessise.Ad = dto.Ad.Trim();
        if (dto.Logo is not null)
            muessise.Logo = dto.Logo == "" ? null : dto.Logo;

        await _context.SaveChangesAsync();

        return new(
            ServiceResultStatus.Success,
            new MuessiseDto
            {
                Id = muessise.Id,
                Ad = muessise.Ad,
                AdminUsername = muessise.AdminUsername,
                YaranmaTarixi = muessise.YaranmaTarixi,
                Logo = muessise.Logo
            });
    }

    public async Task<ServiceResult<bool>> DeleteAsync(Guid id, Guid callerId)
    {
        if (!await IsSuperAdminAsync(callerId))
            return new(ServiceResultStatus.Forbidden);

        var muessise = await _context.Muessiseler
            .Include(m => m.Users)
            .Include(m => m.Bolmeler)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (muessise is null)
            return new(ServiceResultStatus.NotFound);

        foreach (var user in muessise.Users.ToList())
            await _userManager.DeleteAsync(user);

        _context.Muessiseler.Remove(muessise);
        await _context.SaveChangesAsync();
        return new(ServiceResultStatus.Success, true);
    }

    private Task<AppUser?> GetUserAsync(Guid userId) =>
        _userManager.FindByIdAsync(userId.ToString());

    private async Task<bool> IsSuperAdminAsync(Guid userId) =>
        UserRoleValues.Is((await GetUserAsync(userId))?.Role, UserRole.SuperAdmin);
}
