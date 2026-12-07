namespace TaskApi.Services;

public enum ServiceResultStatus
{
    Success,
    Unauthorized,
    Forbidden,
    NotFound,
    BadRequest,
    LockedOut
}

public sealed record ServiceResult<T>(
    ServiceResultStatus Status,
    T? Value = default,
    string? Message = null,
    IReadOnlyList<string>? Errors = null);
