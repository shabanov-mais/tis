namespace TaskApi.Domain.Enums;

public enum UserRole
{
    Employee,
    Deputy,
    DepartmentAdmin,
    Admin,
    SuperAdmin
}

public static class UserRoleValues
{
    public static bool TryParse(string? value, out UserRole role)
    {
        role = value switch
        {
            "İşçi" => UserRole.Employee,
            "Müavin" => UserRole.Deputy,
            "BolmeAdmin" => UserRole.DepartmentAdmin,
            "Admin" => UserRole.Admin,
            "SuperAdmin" => UserRole.SuperAdmin,
            _ => default
        };

        return value is "İşçi" or "Müavin" or "BolmeAdmin" or "Admin" or "SuperAdmin";
    }

    public static string ToStoredValue(UserRole role) => role switch
    {
        UserRole.Employee => "İşçi",
        UserRole.Deputy => "Müavin",
        UserRole.DepartmentAdmin => "BolmeAdmin",
        UserRole.Admin => "Admin",
        UserRole.SuperAdmin => "SuperAdmin",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, null)
    };

    public static bool Is(string? value, UserRole role) =>
        TryParse(value, out var parsed) && parsed == role;

    public static bool CanManageUsers(UserRole role) =>
        role is UserRole.Admin or UserRole.DepartmentAdmin or UserRole.SuperAdmin;

    public static int AdministrativeRank(string? value)
    {
        if (!TryParse(value, out var role))
            return 0;

        return role switch
        {
            UserRole.SuperAdmin => 3,
            UserRole.Admin => 2,
            UserRole.DepartmentAdmin => 1,
            _ => 0
        };
    }
}
