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
            return Ok(await _bolmeService.GetAllAsync(CurrentUserId, muessiseId));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateBolmeDto dto)
        {
            return Ok(await _bolmeService.CreateAsync(dto, CurrentUserId));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateBolmeDto dto)
        {
            return Ok(await _bolmeService.UpdateAsync(id, dto, CurrentUserId));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            await _bolmeService.DeleteAsync(id, CurrentUserId);
            return NoContent();
        }

    }
}
