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
    public class ActivityLogController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly UserManager<AppUser> _userManager;

        public ActivityLogController(AppDbContext context, UserManager<AppUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var user = await _userManager.FindByIdAsync(CurrentUserId.ToString());
            if (user?.Role is not ("Admin" or "BolmeAdmin" or "SuperAdmin")) return Forbid();

            IQueryable<ActivityLogItem> query = _context.ActivityLogs
                .OrderByDescending(l => l.CreatedAt);

            // Şirkət sərhədi — SuperAdmin hamısını, Admin öz müəssisəsinin,
            // BolmeAdmin öz bölməsinin aktivliyini görür (aktoru login ilə uyğunlaşdırırıq)
            if (user.Role != "SuperAdmin")
            {
                var scopeLogins = user.Role == "Admin"
                    ? await _context.Users.Where(u => u.MuessiseId == user.MuessiseId)
                        .Select(u => u.UserName!).ToListAsync()
                    : await _context.Users.Where(u => u.BolmeId == user.BolmeId)
                        .Select(u => u.UserName!).ToListAsync();

                query = query.Where(l => scopeLogins.Contains(l.UserLogin));
            }

            var logs = await query
                .Take(500)
                .ToListAsync();

            return Ok(logs.Select(l => new ActivityLogDto
            {
                Id = l.Id,
                Type = l.Type,
                UserFullName = l.UserFullName,
                UserLogin = l.UserLogin,
                Description = l.Description,
                CreatedAt = l.CreatedAt
            }));
        }

        // Audit artıq serverdə mərkəzi middleware ilə avtomatik yazılır.
        // Bu endpoint yalnız geriyə-uyğunluq üçün saxlanılır — client-dən gələn
        // məzmunu jurnala YAZMIR (saxta qeydin qarşısı).
        [HttpPost]
        public IActionResult Add([FromBody] AddActivityLogDto dto)
        {
            return Ok();
        }
    }
}
