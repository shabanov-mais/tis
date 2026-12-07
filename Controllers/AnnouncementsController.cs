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
    public class AnnouncementsController : ControllerBase
    {
        private readonly IAnnouncementService _announcementService;

        public AnnouncementsController(IAnnouncementService announcementService) =>
            _announcementService = announcementService;

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        private string CurrentUserLogin =>
            User.FindFirstValue(ClaimTypes.Name) ?? string.Empty;

        [HttpGet]
        public async Task<IActionResult> GetMine()
        {
            return ToActionResult(
                await _announcementService.GetMineAsync(CurrentUserId, CurrentUserLogin));
        }

        [HttpGet("all")]
        public async Task<IActionResult> GetAll()
        {
            return ToActionResult(await _announcementService.GetAllAsync(CurrentUserId));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateAnnouncementDto dto)
        {
            return ToActionResult(await _announcementService.CreateAsync(dto, CurrentUserId));
        }

        [HttpPost("{id}/read")]
        public async Task<IActionResult> MarkRead(Guid id)
        {
            var result = await _announcementService.MarkReadAsync(id, CurrentUserLogin);
            return result.Status == ServiceResultStatus.Success
                ? NoContent()
                : ToActionResult(result);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _announcementService.DeleteAsync(id, CurrentUserId);
            return result.Status == ServiceResultStatus.Success
                ? NoContent()
                : ToActionResult(result);
        }

        private IActionResult ToActionResult<T>(ServiceResult<T> result) =>
            result.Status switch
            {
                ServiceResultStatus.Success => Ok(result.Value),
                ServiceResultStatus.Unauthorized => Unauthorized(),
                ServiceResultStatus.Forbidden => Forbid(),
                ServiceResultStatus.NotFound => NotFound(),
                _ => throw new InvalidOperationException("Naməlum elan əməliyyatı nəticəsi.")
            };
    }
}
