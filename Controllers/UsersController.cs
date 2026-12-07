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
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;

        public UsersController(IUserService userService) => _userService = userService;

        private Guid CurrentUserId =>
            Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] Guid? muessiseId, [FromQuery] Guid? bolmeId)
        {
            var result = await _userService.GetAllAsync(CurrentUserId, muessiseId, bolmeId);
            return ToActionResult(result);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(Guid id)
        {
            return ToActionResult(await _userService.GetByIdAsync(id));
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserDto dto)
        {
            var result = await _userService.UpdateAsync(id, dto, CurrentUserId);
            return ToActionResult(result);
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var result = await _userService.DeleteAsync(id, CurrentUserId);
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
                _ => throw new InvalidOperationException("Naməlum istifadəçi əməliyyatı nəticəsi.")
            };
    }
}
