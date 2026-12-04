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
    public class AnnouncementsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly UserManager<AppUser> _userManager;

        public AnnouncementsController(AppDbContext context, UserManager<AppUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        private string CurrentUserLogin =>
            User.FindFirstValue(ClaimTypes.Name) ?? string.Empty;

        private async Task<AppUser?> GetCurrentUser() =>
            await _userManager.FindByIdAsync(CurrentUserId.ToString());

        private async Task<bool> IsAdmin()
        {
            var user = await GetCurrentUser();
            return user?.Role is "Admin" or "BolmeAdmin" or "SuperAdmin";
        }

        [HttpGet]
        public async Task<IActionResult> GetMine()
        {
            var current = await GetCurrentUser();
            if (current is null) return Unauthorized();
            var login = CurrentUserLogin;

            var announcements = await _context.Announcements
                .Include(a => a.Reads)
                .Include(a => a.Creator)
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();

            // Açıq şəkildə alıcı olan; VƏ YA "hamıya" — yalnız öz müəssisəsi
            // (SuperAdmin-in "hamıya"sı sistem geneli sayılır)
            var mine = announcements.Where(a =>
                a.Recipients.Contains(login) ||
                (a.IsForAll && (a.Creator?.MuessiseId == null
                                || a.Creator?.MuessiseId == current.MuessiseId)));

            return Ok(mine.Select(a => MapToDto(a)));
        }

        [HttpGet("all")]
        public async Task<IActionResult> GetAll()
        {
            var current = await GetCurrentUser();
            if (current is null) return Unauthorized();
            if (current.Role is not ("Admin" or "BolmeAdmin" or "SuperAdmin"))
                return Forbid();

            var announcements = await _context.Announcements
                .Include(a => a.Reads)
                .Include(a => a.Creator)
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();

            // Şirkət sərhədi — SuperAdmin xaricindəkilər yalnız öz müəssisələrini görür
            if (current.Role != "SuperAdmin")
                announcements = announcements
                    .Where(a => a.Creator?.MuessiseId == current.MuessiseId)
                    .ToList();

            return Ok(announcements.Select(a => MapToDto(a)));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateAnnouncementDto dto)
        {
            var current = await GetCurrentUser();
            if (current is null) return Unauthorized();
            if (current.Role is not ("Admin" or "BolmeAdmin" or "SuperAdmin"))
                return Forbid();

            var announcement = new Announcement
            {
                Title = dto.Title,
                Text = dto.Text,
                CreatorId = CurrentUserId,
                IsForAll = dto.IsForAll
            };

            List<Guid> recipientIds;
            if (!dto.IsForAll)
            {
                var recipients = dto.RecipientLogins;
                // Şirkət sərhədi — SuperAdmin xaricindəkilər yalnız öz müəssisəsindəki
                // istifadəçilərə göndərə bilər
                if (current.Role != "SuperAdmin")
                {
                    recipients = await _context.Users
                        .Where(u => u.MuessiseId == current.MuessiseId
                                    && u.UserName != null
                                    && recipients.Contains(u.UserName))
                        .Select(u => u.UserName!)
                        .ToListAsync();
                }
                announcement.Recipients = recipients;
                recipientIds = await _context.Users
                    .Where(u => u.UserName != null && recipients.Contains(u.UserName))
                    .Select(u => u.Id)
                    .ToListAsync();
            }
            else
            {
                var users = _context.Users.AsQueryable();
                if (current.MuessiseId.HasValue)
                    users = users.Where(u => u.MuessiseId == current.MuessiseId);

                recipientIds = await users.Select(u => u.Id).ToListAsync();
            }

            _context.Announcements.Add(announcement);
            NotificationWriter.Add(
                _context,
                recipientIds,
                CurrentUserId,
                "announcement",
                $"Yeni elan: {announcement.Title}",
                announcement.Text,
                "announcement",
                announcement.Id);
            await _context.SaveChangesAsync();

            return Ok(MapToDto(announcement));
        }

        [HttpPost("{id}/read")]
        public async Task<IActionResult> MarkRead(Guid id)
        {
            var announcement = await _context.Announcements
                .Include(a => a.Reads)
                .FirstOrDefaultAsync(a => a.Id == id);

            if (announcement is null) return NotFound();

            var login = CurrentUserLogin;
            if (!announcement.Reads.Any(r => r.UserLogin == login))
            {
                _context.AnnouncementReads.Add(new AnnouncementRead
                {
                    AnnouncementId = id,
                    UserLogin = login
                });
                await _context.SaveChangesAsync();
            }

            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var current = await GetCurrentUser();
            if (current is null) return Unauthorized();
            if (current.Role is not ("Admin" or "BolmeAdmin" or "SuperAdmin"))
                return Forbid();

            var announcement = await _context.Announcements
                .Include(a => a.Creator)
                .FirstOrDefaultAsync(a => a.Id == id);
            if (announcement is null) return NotFound();

            // Şirkət sərhədi — SuperAdmin xaricindəkilər yalnız öz müəssisəsinin elanını silə bilər
            if (current.Role != "SuperAdmin"
                && announcement.Creator?.MuessiseId != current.MuessiseId)
                return Forbid();

            _context.Announcements.Remove(announcement);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        private static AnnouncementDto MapToDto(Announcement a) => new()
        {
            Id = a.Id,
            Title = a.Title,
            Text = a.Text,
            CreatedAt = a.CreatedAt,
            IsForAll = a.IsForAll,
            Recipients = a.Recipients,
            ReadByLogins = a.Reads.Select(r => r.UserLogin).ToList(),
            CreatorLogin = a.Creator?.UserName ?? string.Empty
        };
    }
}
