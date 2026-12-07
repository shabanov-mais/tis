using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TaskApi.Services;
using TaskApi.Services.Interfaces;

namespace TaskApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ActivityLogController : ControllerBase
    {
        private readonly IActivityLogService _activityLogService;

        public ActivityLogController(IActivityLogService activityLogService) =>
            _activityLogService = activityLogService;

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var result = await _activityLogService.GetAllAsync(CurrentUserId);
            return result.Status == ServiceResultStatus.Success
                ? Ok(result.Value)
                : Forbid();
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
