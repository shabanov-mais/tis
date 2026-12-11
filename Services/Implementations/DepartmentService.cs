using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskApi.Data;
using TaskApi.Mappers;
using TaskApi.Services;
using TaskApi.Services.Exceptions;
using TaskApi.Services.Interfaces;

namespace TaskApi.Services.Implementations;

public class DepartmentService : IDepartmentService
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;

    public DepartmentService(AppDbContext context, UserManager<AppUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    public async Task<List<DepartmentDto>> GetAllAsync(
        Guid callerId,
        Guid? institutionId)
    {
        var user = await GetUserAsync(callerId);
        if (user is null)
            throw new ServiceException(ServiceErrorKind.Unauthorized);

        IQueryable<Department> query = _context.Departments
            .Include(b => b.Institution)
            .Include(b => b.Users);

        if (UserRoleValues.Is(user.Role, UserRole.SuperAdmin))
        {
            if (institutionId.HasValue)
                query = query.Where(b => b.InstitutionId == institutionId.Value);
        }
        else if (UserRoleValues.Is(user.Role, UserRole.Admin))
        {
            query = query.Where(b => b.InstitutionId == user.InstitutionId);
        }
        else if (UserRoleValues.Is(user.Role, UserRole.DepartmentAdmin))
        {
            query = query.Where(b => b.Id == user.DepartmentId);
        }

        var departments = await query.ToListAsync();
        return departments.Select(DepartmentMapper.ToDto).ToList();
    }

    public async Task<DepartmentDto> CreateAsync(
        CreateDepartmentDto dto,
        Guid callerId)
    {
        if (!await CanManageInstitutionAsync(callerId, dto.InstitutionId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        var institution = await _context.Institutions.FindAsync(dto.InstitutionId);
        if (institution is null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Müəssisə tapılmadı.");

        if (!string.IsNullOrWhiteSpace(dto.AdminUsername) &&
            await _userManager.FindByNameAsync(dto.AdminUsername) is not null)
            throw new ServiceException(ServiceErrorKind.BadRequest, message: "Bu login artıq istifadə olunub.");

        var department = DepartmentMapper.ToEntity(dto);

        _context.Departments.Add(department);
        await _context.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(dto.AdminUsername) &&
            !string.IsNullOrWhiteSpace(dto.AdminFullName) &&
            !string.IsNullOrWhiteSpace(dto.AdminPassword))
        {
            var adminUser = DepartmentMapper.ToAdminUser(dto, department.Id);

            var result = await _userManager.CreateAsync(adminUser, dto.AdminPassword);
            if (!result.Succeeded)
            {
                _context.Departments.Remove(department);
                await _context.SaveChangesAsync();
                throw new ServiceException(ServiceErrorKind.BadRequest, errors: result.Errors.Select(IdentityErrorLocalizer.Localize).ToList());
            }
        }

        return DepartmentMapper.ToDto(department, institution.Name, 0);
    }

    public async Task<DepartmentDto> UpdateAsync(
        Guid id,
        UpdateDepartmentDto dto,
        Guid callerId)
    {
        var department = await _context.Departments.FindAsync(id);
        if (department is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (!await CanManageInstitutionAsync(callerId, department.InstitutionId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        DepartmentMapper.ApplyUpdate(department, dto);

        await _context.SaveChangesAsync();
        return DepartmentMapper.ToDto(department);
    }

    public async Task DeleteAsync(Guid id, Guid callerId)
    {
        var department = await _context.Departments
            .Include(b => b.Users)
            .FirstOrDefaultAsync(b => b.Id == id);
        if (department is null)
            throw new ServiceException(ServiceErrorKind.NotFound);

        if (!await CanManageInstitutionAsync(callerId, department.InstitutionId))
            throw new ServiceException(ServiceErrorKind.Forbidden);

        foreach (var user in department.Users.ToList())
            await _userManager.DeleteAsync(user);

        _context.Departments.Remove(department);
        await _context.SaveChangesAsync();
        return;
    }

    private Task<AppUser?> GetUserAsync(Guid userId) =>
        _userManager.FindByIdAsync(userId.ToString());

    private async Task<bool> CanManageInstitutionAsync(Guid userId, Guid institutionId)
    {
        var user = await GetUserAsync(userId);
        if (user is null)
            return false;
        if (UserRoleValues.Is(user.Role, UserRole.SuperAdmin))
            return true;
        return UserRoleValues.Is(user.Role, UserRole.Admin) && user.InstitutionId == institutionId;
    }
}
