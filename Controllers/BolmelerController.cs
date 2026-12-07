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
    public class BolmelerController : ControllerBase
    {
        private readonly IBolmeService _bolmeService;

        public BolmelerController(IBolmeService bolmeService) => _bolmeService = bolmeService;

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] Guid? muessiseId)
        {
            return ToActionResult(await _bolmeService.GetAllAsync(CurrentUserId, muessiseId));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateBolmeDto dto)
        {
            return ToActionResult(await _bolmeService.CreateAsync(dto, CurrentUserId));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateBolmeDto dto)
        {
            return ToActionResult(await _bolmeService.UpdateAsync(id, dto, CurrentUserId));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _bolmeService.DeleteAsync(id, CurrentUserId);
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
                ServiceResultStatus.BadRequest when result.Message is not null =>
                    BadRequest(result.Message),
                ServiceResultStatus.BadRequest => BadRequest(result.Errors),
                _ => throw new InvalidOperationException("Naməlum bölmə əməliyyatı nəticəsi.")
            };
    }
}
