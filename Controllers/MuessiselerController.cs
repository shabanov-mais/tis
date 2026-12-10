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
            return Ok(await _muessiseService.GetAllAsync(CurrentUserId));
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            return Ok(await _muessiseService.GetByIdAsync(id, CurrentUserId));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateMuessiseDto dto)
        {
            return Ok(await _muessiseService.CreateAsync(dto, CurrentUserId));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateMuessiseDto dto)
        {
            return Ok(await _muessiseService.UpdateAsync(id, dto, CurrentUserId));
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            await _muessiseService.DeleteAsync(id, CurrentUserId);
            return NoContent();
        }

    }
}
