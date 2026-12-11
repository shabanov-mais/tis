using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Mappers;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class InstitutionService : IInstitutionService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public InstitutionService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<List<object>> GetAllAsync(Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        var institutions = await _context.Institutions
            .Include(m => m.Users)
            .Include(m => m.Departments)
            .ToListAsync();

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin))
        {
            return institutions.Select(InstitutionMapper.ToSummary).ToList();
        }

        return institutions.Select(m => (object)InstitutionMapper.ToDto(m)).ToList();
    }

    public async Task<InstitutionDto> GetByIdAsync(Guid id, Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin) && current.InstitutionId != id)
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var institution = await _context.Institutions
            .Include(m => m.Users)
            .Include(m => m.Departments)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (institution is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        return InstitutionMapper.ToDto(institution);
    }

    public async Task<InstitutionDto> CreateAsync(
        CreateInstitutionDto dto,
        Guid callerId)
    {
        if (!await IsSuperAdminAsync(callerId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        if (await _userManager.FindByNameAsync(dto.AdminUsername) is not null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Bu login artıq istifadə olunub.");

        var institution = InstitutionMapper.ToEntity(dto);

        _context.Institutions.Add(institution);
        await _context.SaveChangesAsync();

        var adminUser = InstitutionMapper.ToAdminUser(dto, institution.Id);

        var result = await _userManager.CreateAsync(adminUser, dto.AdminPassword);
        if (!result.Succeeded)
        {
            _context.Institutions.Remove(institution);
            await _context.SaveChangesAsync();
            throw new ServiceException(ServiceErrorKind.BadRequest, errors: result.Errors.Select(IdentityErrorLocalizer.Localize).ToList());
        }

        return InstitutionMapper.ToDto(institution, 1, 0);
    }

    public async Task<InstitutionDto> UpdateAsync(
        Guid id,
        UpdateInstitutionDto dto,
        Guid callerId)
    {
        var current = await GetUserAsync(callerId);
        if (current is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        if (!UserRoleValues.Is(current.Role, UserRole.SuperAdmin) &&
            !(UserRoleValues.Is(current.Role, UserRole.Admin) && current.InstitutionId == id))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var institution = await _context.Institutions.FindAsync(id);
        if (institution is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        InstitutionMapper.ApplyUpdate(institution, dto);

        await _context.SaveChangesAsync();

        return InstitutionMapper.ToDto(institution);
    }

    public async Task DeleteAsync(Guid id, Guid callerId)
    {
        if (!await IsSuperAdminAsync(callerId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var institution = await _context.Institutions
            .Include(m => m.Users)
            .Include(m => m.Departments)
            .FirstOrDefaultAsync(m => m.Id == id);
        if (institution is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        foreach (var user in institution.Users.ToList())
            await _userManager.DeleteAsync(user);

        _context.Institutions.Remove(institution);
        await _context.SaveChangesAsync();
        return;
    }

    private Task<AppUser?> GetUserAsync(Guid userId) =>
        _userManager.FindByIdAsync(userId.ToString());

    private async Task<bool> IsSuperAdminAsync(Guid userId) =>
        UserRoleValues.Is((await GetUserAsync(userId))?.Role, UserRole.SuperAdmin);
}
