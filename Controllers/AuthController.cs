using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using TaskApi.Services;
using TaskApi.Services.Interfaces;

namespace TaskApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService) => _authService = authService;

        [Authorize]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto)
        {
            var callerId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return ToActionResult(await _authService.RegisterAsync(dto, callerId));
        }

        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            return ToActionResult(await _authService.LoginAsync(dto));
        }

        [Authorize]
        [HttpGet("me")]
        public async Task<IActionResult> Me()
        {
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await _authService.GetCurrentUserAsync(userId);
            if (user is null) return Unauthorized();
            return Ok(user);
        }

        [Authorize]
        [HttpPut("change-credentials")]
        public async Task<IActionResult> ChangeCredentials([FromBody] ChangeCredentialsDto dto)
        {
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            return ToActionResult(await _authService.ChangeCredentialsAsync(dto, userId));
        }

        private IActionResult ToActionResult<T>(ServiceResult<T> result) =>
            result.Status switch
            {
                ServiceResultStatus.Success => Ok(result.Value),
                ServiceResultStatus.Unauthorized when result.Message is not null =>
                    Unauthorized(new { message = result.Message }),
                ServiceResultStatus.Unauthorized => Unauthorized(),
                ServiceResultStatus.Forbidden => Forbid(),
                ServiceResultStatus.BadRequest when result.Message is not null =>
                    BadRequest(result.Message),
                ServiceResultStatus.BadRequest => BadRequest(result.Errors),
                ServiceResultStatus.LockedOut =>
                    StatusCode(423, new { message = result.Message }),
                _ => throw new InvalidOperationException("Naməlum autentifikasiya nəticəsi.")
            };
    }
}
