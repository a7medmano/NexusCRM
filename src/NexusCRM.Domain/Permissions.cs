namespace NexusCRM.Domain;

/// <summary>
/// What a user is allowed to do, independent of the role that grants it. Endpoints demand a
/// permission, never a role name, so adding a role later does not mean editing endpoints.
/// </summary>
[Flags]
public enum Permission
{
    None = 0,
    ContactsRead = 1 << 0,
    ContactsWrite = 1 << 1,
    DealsRead = 1 << 2,
    DealsWrite = 1 << 3,
    ActivitiesRead = 1 << 4,
    ActivitiesWrite = 1 << 5,
    ReportsRead = 1 << 6,
    UsersRead = 1 << 7,
    UsersManage = 1 << 8,
    TenantManage = 1 << 9,
    AuditRead = 1 << 10,
    JobsRead = 1 << 11,
}

public enum UserRole
{
    Owner = 1,
    Admin = 2,
    SalesRep = 3,
    Viewer = 4,
}

/// <summary>
/// The role/permission matrix, in one table. The unit suite walks every (role, permission) pair
/// and asserts both the grant and the refusal, so a permission cannot silently widen.
/// </summary>
public static class RolePermissions
{
    private const Permission Sales =
        Permission.ContactsRead | Permission.ContactsWrite |
        Permission.DealsRead | Permission.DealsWrite |
        Permission.ActivitiesRead | Permission.ActivitiesWrite |
        Permission.ReportsRead;

    private const Permission ReadOnly =
        Permission.ContactsRead | Permission.DealsRead |
        Permission.ActivitiesRead | Permission.ReportsRead;

    private static readonly IReadOnlyDictionary<UserRole, Permission> Matrix =
        new Dictionary<UserRole, Permission>
        {
            // The owner is the only role that can rename the workspace or change its plan.
            [UserRole.Owner] = Sales | Permission.UsersRead | Permission.UsersManage |
                               Permission.TenantManage | Permission.AuditRead | Permission.JobsRead,

            // Admins run the workspace's people and see the audit trail, but the tenant itself
            // (its name, its plan, its existence) stays with the owner.
            [UserRole.Admin] = Sales | Permission.UsersRead | Permission.UsersManage |
                               Permission.AuditRead | Permission.JobsRead,

            [UserRole.SalesRep] = Sales,

            [UserRole.Viewer] = ReadOnly,
        };

    public static Permission For(UserRole role) =>
        Matrix.TryGetValue(role, out var permissions) ? permissions : Permission.None;

    public static bool Allows(UserRole role, Permission permission) =>
        permission != Permission.None && (For(role) & permission) == permission;

    public static IReadOnlyList<UserRole> RolesGranting(Permission permission) =>
        Matrix.Where(entry => (entry.Value & permission) == permission)
            .Select(entry => entry.Key)
            .OrderBy(role => role)
            .ToList();

    public static IReadOnlyList<Permission> All { get; } =
        Enum.GetValues<Permission>().Where(permission => permission != Permission.None).ToList();

    /// <summary>The authorization policy name for a permission. One spelling, used everywhere.</summary>
    public static string Policy(Permission permission) => "perm:" + permission;
}
