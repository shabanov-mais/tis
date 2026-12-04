using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using TaskApi.Data;
using TaskApi.Models.Dtos;

namespace TaskApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<AppUser> _userManager;
        private readonly SignInManager<AppUser> _signInManager;
        private readonly IConfiguration _config;
        private readonly AppDbContext _context;

        public AuthController(
            UserManager<AppUser> userManager,
            SignInManager<AppUser> signInManager,
            IConfiguration config,
            AppDbContext context)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _config = config;
            _context = context;
        }

        [Authorize]
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto)
        {
            // Yalnız autentifikasiya olunmuş admin səviyyəli rollar istifadəçi yarada bilər
            var callerId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var caller = await _userManager.FindByIdAsync(callerId.ToString());
            if (caller is null) return Unauthorized();

            var callerRole = caller.Role;
            if (callerRole is not ("Admin" or "BolmeAdmin" or "SuperAdmin"))
                return Forbid();

            // Səlahiyyət yüksəltməsinin qarşısı — hər rol yalnız icazə verilən rolları yarada bilər
            var newRole = string.IsNullOrWhiteSpace(dto.Role) ? "İşçi" : dto.Role.Trim();
            var allowedRoles = callerRole switch
            {
                "SuperAdmin" => new[] { "İşçi", "Müavin", "BolmeAdmin", "Admin", "SuperAdmin" },
                "Admin" => new[] { "İşçi", "Müavin", "BolmeAdmin" },
                "BolmeAdmin" => new[] { "İşçi", "Müavin" },
                _ => Array.Empty<string>()
            };
            if (!allowedRoles.Contains(newRole))
                return Forbid();

            // Tenant scoping — admin öz müəssisə/bölmə sərhədindən kənarda istifadəçi yarada bilməz
            Guid? muessiseId = dto.MuessiseId;
            Guid? bolmeId = dto.BolmeId;
            if (callerRole == "Admin")
            {
                muessiseId = caller.MuessiseId;
            }
            else if (callerRole == "BolmeAdmin")
            {
                muessiseId = caller.MuessiseId;
                bolmeId = caller.BolmeId;
            }
            // SuperAdmin: göndərilən müəssisə/bölmə dəyərlərinə etibar olunur

            if (await _userManager.FindByNameAsync(dto.Username) != null)
                return BadRequest("Bu login artıq istifadə olunub.");

            var user = new AppUser
            {
                FullName = dto.FullName,
                Department = dto.Department,
                UserName = dto.Username,
                Role = newRole,
                MuessiseId = muessiseId,
                BolmeId = bolmeId
            };

            var result = await _userManager.CreateAsync(user, dto.Password);

            if (!result.Succeeded)
                return BadRequest(result.Errors.Select(e => e.Description));

            return Ok(new { message = "Qeydiyyat uğurlu oldu." });
        }

        [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("login")]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            var user = await _userManager.FindByNameAsync(dto.Username);
            if (user is null)
                return Unauthorized(new { message = "İstifadəçi adı və ya şifrə yanlışdır." });

            // lockoutOnFailure: true — səhv cəhdlər sayılır, 5-dən sonra hesab kilidlənir
            var result = await _signInManager.CheckPasswordSignInAsync(user, dto.Password, lockoutOnFailure: true);
            if (result.IsLockedOut)
                return StatusCode(423, new { message = "Hesab çox sayda uğursuz cəhd səbəbindən müvəqqəti kilidləndi. 15 dəqiqə sonra yenidən cəhd edin." });
            if (!result.Succeeded)
                return Unauthorized(new { message = "İstifadəçi adı və ya şifrə yanlışdır." });

            user.LastLoginAt = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);

            // Giriş audit qeydi (server tərəfli)
            _context.ActivityLogs.Add(new ActivityLogItem
            {
                Type = "giris",
                UserFullName = user.FullName,
                UserLogin = user.UserName ?? string.Empty,
                Description = $"{user.FullName} ({user.Role}) sistemə daxil oldu"
            });
            await _context.SaveChangesAsync();

            var token = GenerateJwtToken(user);
            return Ok(new
            {
                token,
                user = new UserDto
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Username = user.UserName ?? string.Empty,
                    Role = user.Role,
                    Department = user.Department,
                    MuessiseId = user.MuessiseId,
                    BolmeId = user.BolmeId,
                    LastLoginAt = user.LastLoginAt
                }
            });
        }

        [Authorize]
        [HttpGet("me")]
        public async Task<IActionResult> Me()
        {
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null) return Unauthorized();

            return Ok(new UserDto
            {
                Id = user.Id,
                FullName = user.FullName,
                Username = user.UserName ?? string.Empty,
                Role = user.Role,
                Department = user.Department,
                MuessiseId = user.MuessiseId,
                BolmeId = user.BolmeId,
                LastLoginAt = user.LastLoginAt
            });
        }

        [Authorize]
        [HttpPut("change-credentials")]
        public async Task<IActionResult> ChangeCredentials([FromBody] ChangeCredentialsDto dto)
        {
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user is null) return Unauthorized();

            var passwordCheck = await _signInManager.CheckPasswordSignInAsync(user, dto.CurrentPassword, lockoutOnFailure: false);
            if (!passwordCheck.Succeeded)
                return BadRequest("Cari şifrə yanlışdır.");

            if (!string.IsNullOrWhiteSpace(dto.NewUsername) && dto.NewUsername != user.UserName)
            {
                var existing = await _userManager.FindByNameAsync(dto.NewUsername);
                if (existing != null)
                    return BadRequest("Bu login artıq istifadə olunub.");

                user.UserName = dto.NewUsername;
                var updateResult = await _userManager.UpdateAsync(user);
                if (!updateResult.Succeeded)
                    return BadRequest(updateResult.Errors.Select(e => e.Description));
            }

            if (!string.IsNullOrWhiteSpace(dto.NewPassword))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                var passResult = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
                if (!passResult.Succeeded)
                    return BadRequest(passResult.Errors.Select(e => e.Description));
            }

            var newToken = GenerateJwtToken(user);
            return Ok(new { message = "Məlumatlar yeniləndi.", token = newToken });
        }

        private string GenerateJwtToken(AppUser user)
        {
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
                new Claim("fullName", user.FullName),
                new Claim("role", user.Role),
                new Claim("muessiseId", user.MuessiseId?.ToString() ?? ""),
                new Claim("bolmeId", user.BolmeId?.ToString() ?? "")
            };

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var expires = DateTime.UtcNow.AddMinutes(Convert.ToDouble(_config["Jwt:ExpireMinutes"]));

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: expires,
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
