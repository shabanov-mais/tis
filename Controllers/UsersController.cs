using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TaskApi.Data;

namespace TaskApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class UsersController : ControllerBase
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly AppDbContext _context;

        public UsersController(UserManager<AppUser> userManager, AppDbContext context)
        {
            _userManager = userManager;
            _context = context;
        }

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        private async Task<AppUser?> GetCurrentUser() =>
            await _userManager.FindByIdAsync(CurrentUserId.ToString());

        // Rol rütbəsi (yüksəltmə/idarəetmə yoxlamaları üçün)
        private static int RoleRank(string? role) => role switch
        {
            "SuperAdmin" => 3,
            "Admin" => 2,
            "BolmeAdmin" => 1,
            _ => 0
        };

        private static UserDto MapUser(AppUser u) => new()
        {
            Id = u.Id,
            FullName = u.FullName,
            Username = u.UserName ?? string.Empty,
            Role = u.Role,
            Department = u.Department,
            AtaAdi = u.AtaAdi,
            Rutbe = u.Rutbe,
            Vezife = u.Vezife,
            MuessiseId = u.MuessiseId,
            BolmeId = u.BolmeId,
            LastLoginAt = u.LastLoginAt
        };

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] Guid? muessiseId, [FromQuery] Guid? bolmeId)
        {
            var current = await GetCurrentUser();
            if (current is null) return Unauthorized();

            IQueryable<AppUser> query = _userManager.Users;

            if (muessiseId.HasValue) query = query.Where(u => u.MuessiseId == muessiseId);
            if (bolmeId.HasValue) query = query.Where(u => u.BolmeId == bolmeId);

            var users = await query.ToListAsync();
            return Ok(users.Select(MapUser));
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            var user = await _userManager.FindByIdAsync(id.ToString());
            if (user is null) return NotFound();
            return Ok(MapUser(user));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserDto dto)
        {
            var caller = await GetCurrentUser();
            if (caller is null) return Unauthorized();
            if (caller.Role is not ("Admin" or "BolmeAdmin" or "SuperAdmin"))
                return Forbid();

            var user = await _userManager.FindByIdAsync(id.ToString());
            if (user is null) return NotFound();

            var newRole = string.IsNullOrWhiteSpace(dto.Role) ? user.Role : dto.Role.Trim();

            // SuperAdmin xaricindəkilər üçün tenant + rol iyerarxiyası yoxlamaları
            if (caller.Role != "SuperAdmin")
            {
                // Tenant sərhədi — yalnız öz müəssisə/bölməsindəki istifadəçini idarə edə bilər
                if (caller.Role == "Admin" && user.MuessiseId != caller.MuessiseId)
                    return Forbid();
                if (caller.Role == "BolmeAdmin" && user.BolmeId != caller.BolmeId)
                    return Forbid();

                if (user.Id == caller.Id)
                {
                    // Öz profilini redaktə edə bilər, amma öz rolunu dəyişə bilməz
                    if (newRole != caller.Role) return Forbid();
                }
                else
                {
                    // Başqasını idarə edir: hədəf çağırandan aşağı rütbədə olmalı
                    if (RoleRank(user.Role) >= RoleRank(caller.Role)) return Forbid();
                    // Təyin edilən yeni rol da çağırandan aşağı olmalı (yüksəltmənin qarşısı)
                    if (RoleRank(newRole) >= RoleRank(caller.Role)) return Forbid();
                }
            }

            user.FullName = dto.FullName;
            user.Role = newRole;
            user.AtaAdi = dto.AtaAdi;
            user.Rutbe = dto.Rutbe;
            user.Vezife = dto.Vezife;
            // Tenant dəyişikliyi yalnız SuperAdmin-ə icazəlidir (istifadəçini şirkətdən çıxarmağın qarşısı)
            if (caller.Role == "SuperAdmin")
            {
                if (dto.MuessiseId.HasValue) user.MuessiseId = dto.MuessiseId;
                if (dto.BolmeId.HasValue) user.BolmeId = dto.BolmeId;
            }

            if (!string.IsNullOrWhiteSpace(dto.Username) && dto.Username != user.UserName)
            {
                var existing = await _userManager.FindByNameAsync(dto.Username);
                if (existing != null)
                    return BadRequest("Bu login artıq istifadə olunub.");
                user.UserName = dto.Username;
            }

            var updateResult = await _userManager.UpdateAsync(user);
            if (!updateResult.Succeeded)
                return BadRequest(updateResult.Errors.Select(e => e.Description));

            if (!string.IsNullOrWhiteSpace(dto.NewPassword))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var pwResult = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
                if (!pwResult.Succeeded)
                    return BadRequest(pwResult.Errors.Select(e => e.Description));
            }

            return Ok(MapUser(user));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var caller = await GetCurrentUser();
            if (caller is null) return Unauthorized();
            if (caller.Role is not ("Admin" or "BolmeAdmin" or "SuperAdmin"))
                return Forbid();

            if (id == caller.Id)
                return BadRequest("Özünüzü silə bilməzsiniz.");

            var user = await _userManager.FindByIdAsync(id.ToString());
            if (user is null) return NotFound();

            // SuperAdmin xaricindəkilər üçün tenant + rütbə yoxlaması
            if (caller.Role != "SuperAdmin")
            {
                if (caller.Role == "Admin" && user.MuessiseId != caller.MuessiseId)
                    return Forbid();
                if (caller.Role == "BolmeAdmin" && user.BolmeId != caller.BolmeId)
                    return Forbid();
                // Yalnız özündən aşağı rütbəli istifadəçini silə bilər
                if (RoleRank(user.Role) >= RoleRank(caller.Role))
                    return Forbid();
            }

            var result = await _userManager.DeleteAsync(user);
            if (!result.Succeeded)
                return BadRequest(result.Errors.Select(e => e.Description));

            return NoContent();
        }
    }
}
