namespace TaskApi.Services.Interfaces;

public interface IAuthService
{
    Task<ServiceResult<RegisterResponseDto>> RegisterAsync(RegisterDto dto, Guid callerId);
    Task<ServiceResult<LoginResponseDto>> LoginAsync(LoginDto dto);
    Task<UserDto?> GetCurrentUserAsync(Guid userId);
    Task<ServiceResult<ChangeCredentialsResponseDto>> ChangeCredentialsAsync(
        ChangeCredentialsDto dto,
        Guid userId);
}
