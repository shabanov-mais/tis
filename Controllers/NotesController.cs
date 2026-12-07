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
    public class NotesController : ControllerBase
    {
        private readonly INoteService _noteService;

        public NotesController(INoteService noteService) => _noteService = noteService;

        private string CurrentLogin =>
            User.FindFirstValue(ClaimTypes.Name) ?? string.Empty;

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            return Ok(await _noteService.GetAllAsync(CurrentLogin));
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] SaveNoteDto dto)
        {
            return Ok(await _noteService.CreateAsync(dto, CurrentLogin));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] SaveNoteDto dto)
        {
            var result = await _noteService.UpdateAsync(id, dto, CurrentLogin);
            return ToActionResult(result);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _noteService.DeleteAsync(id, CurrentLogin);
            return result.Status == ServiceResultStatus.Success
                ? NoContent()
                : ToActionResult(result);
        }

        private IActionResult ToActionResult<T>(ServiceResult<T> result) =>
            result.Status switch
            {
                ServiceResultStatus.Success => Ok(result.Value),
                ServiceResultStatus.NotFound => NotFound(),
                ServiceResultStatus.Forbidden => Forbid(),
                _ => throw new InvalidOperationException("Naməlum qeyd əməliyyatı nəticəsi.")
            };
    }
}
