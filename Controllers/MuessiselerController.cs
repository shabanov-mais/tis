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
    public class MuessiselerController : ControllerBase
    {
        private readonly IMuessiseService _muessiseService;

        public MuessiselerController(IMuessiseService muessiseService) =>
            _muessiseService = muessiseService;

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            return ToActionResult(await _muessiseService.GetAllAsync(CurrentUserId));
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            return ToActionResult(await _muessiseService.GetByIdAsync(id, CurrentUserId));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateMuessiseDto dto)
        {
            return ToActionResult(await _muessiseService.CreateAsync(dto, CurrentUserId));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateMuessiseDto dto)
        {
            return ToActionResult(await _muessiseService.UpdateAsync(id, dto, CurrentUserId));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _muessiseService.DeleteAsync(id, CurrentUserId);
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
                _ => throw new InvalidOperationException("Naməlum müəssisə əməliyyatı nəticəsi.")
            };
    }
}
