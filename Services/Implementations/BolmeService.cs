using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class BolmeService : IBolmeService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public BolmeService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<List<BolmeDto>> GetAllAsync(
        Guid callerId,
        Guid? muessiseId)
    {
        var user = await GetUserAsync(callerId);
        if (user is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        IQueryable<Bolme> query = _context.Bolmeler
            .Include(b => b.Muessise)
            .Include(b => b.Users);

        if (UserRoleValues.Is(user.Role, UserRole.SuperAdmin))
        {
            if (muessiseId.HasValue)
                query = query.Where(b => b.MuessiseId == muessiseId.Value);
        }
        else if (UserRoleValues.Is(user.Role, UserRole.Admin))
        {
            query = query.Where(b => b.MuessiseId == user.MuessiseId);
        }
        else if (UserRoleValues.Is(user.Role, UserRole.DepartmentAdmin))
        {
            query = query.Where(b => b.Id == user.BolmeId);
        }

        var bolmeler = await query.ToListAsync();
        return bolmeler.Select(b => new BolmeDto
            {
                Id = b.Id,
                Ad = b.Ad,
                MuessiseId = b.MuessiseId,
                MuessiseAd = b.Muessise?.Ad,
                AdminUsername = b.AdminUsername,
                UserCount = b.Users.Count
            }).ToList();
    }

    public async Task<BolmeDto> CreateAsync(
        CreateBolmeDto dto,
        Guid callerId)
    {
        if (!await CanManageMuessiseAsync(callerId, dto.MuessiseId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var muessise = await _context.Muessiseler.FindAsync(dto.MuessiseId);
        if (muessise is null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Müəssisə tapılmadı.");

        if (!string.IsNullOrWhiteSpace(dto.AdminUsername) &&
            await _userManager.FindByNameAsync(dto.AdminUsername) is not null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Bu login artıq istifadə olunub.");

        var bolme = new Bolme
        {
            Ad = dto.Ad.Trim(),
            MuessiseId = dto.MuessiseId,
            AdminUsername = dto.AdminUsername?.Trim()
        };

        _context.Bolmeler.Add(bolme);
        await _context.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(dto.AdminUsername) &&
            !string.IsNullOrWhiteSpace(dto.AdminFullName) &&
            !string.IsNullOrWhiteSpace(dto.AdminPassword))
        {
            var adminUser = new AppUser
            {
                UserName = dto.AdminUsername.Trim(),
                FullName = dto.AdminFullName.Trim(),
                Role = UserRoleValues.ToStoredValue(UserRole.DepartmentAdmin),
                MuessiseId = dto.MuessiseId,
                BolmeId = bolme.Id
            };

            var result = await _userManager.CreateAsync(adminUser, dto.AdminPassword);
            if (!result.Succeeded)
            {
                _context.Bolmeler.Remove(bolme);
                await _context.SaveChangesAsync();
                throw new ServiceException(ServiceErrorKind.BadRequest, errors: result.Errors.Select(IdentityErrorLocalizer.Localize).ToList());
            }
        }

        return new BolmeDto
            {
                Id = bolme.Id,
                Ad = bolme.Ad,
                MuessiseId = bolme.MuessiseId,
                MuessiseAd = muessise.Ad,
                AdminUsername = bolme.AdminUsername,
                UserCount = 0
            };
    }

    public async Task<BolmeDto> UpdateAsync(
        Guid id,
        UpdateBolmeDto dto,
        Guid callerId)
    {
        var bolme = await _context.Bolmeler.FindAsync(id);
        if (bolme is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (!await CanManageMuessiseAsync(callerId, bolme.MuessiseId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        if (!string.IsNullOrWhiteSpace(dto.Ad))
            bolme.Ad = dto.Ad.Trim();

        await _context.SaveChangesAsync();
        return new BolmeDto
            {
                Id = bolme.Id,
                Ad = bolme.Ad,
                MuessiseId = bolme.MuessiseId,
                AdminUsername = bolme.AdminUsername
            };
    }

    public async Task DeleteAsync(Guid id, Guid callerId)
    {
        var bolme = await _context.Bolmeler
            .Include(b => b.Users)
            .FirstOrDefaultAsync(b => b.Id == id);
        if (bolme is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (!await CanManageMuessiseAsync(callerId, bolme.MuessiseId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        foreach (var user in bolme.Users.ToList())
            await _userManager.DeleteAsync(user);

        _context.Bolmeler.Remove(bolme);
        await _context.SaveChangesAsync();
        return;
    }

    private Task<AppUser?> GetUserAsync(Guid userId) =>
        _userManager.FindByIdAsync(userId.ToString());

    private async Task<bool> CanManageMuessiseAsync(Guid userId, Guid muessiseId)
    {
        var user = await GetUserAsync(userId);
        if (user is null)
            return false;
        if (UserRoleValues.Is(user.Role, UserRole.SuperAdmin))
            return true;
        return UserRoleValues.Is(user.Role, UserRole.Admin) && user.MuessiseId == muessiseId;
    }
}
