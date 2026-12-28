using NexusCRM.Domain;
using Xunit;

namespace NexusCRM.Tests.Unit;

/// <summary>
/// The role/permission matrix, walked in full. Every pair is asserted in both directions: what a
/// role must be able to do, and what it must be refused. A permission that quietly widens fails
/// here before it reaches an endpoint.
/// </summary>
[Trait("Category", "Unit")]
public sealed class RolePermissionMatrixTests
{
    /// <summary>The contract, written out by hand so a change in the table has to be deliberate.</summary>
    private static readonly Dictionary<UserRole, Permission[]> Expected = new()
    {
        [UserRole.Owner] =
        [
            Permission.ContactsRead, Permission.ContactsWrite,
            Permission.DealsRead, Permission.DealsWrite,
            Permission.ActivitiesRead, Permission.ActivitiesWrite,
            Permission.ReportsRead, Permission.UsersRead, Permission.UsersManage,
            Permission.TenantManage, Permission.AuditRead, Permission.JobsRead,
        ],
        [UserRole.Admin] =
        [
            Permission.ContactsRead, Permission.ContactsWrite,
            Permission.DealsRead, Permission.DealsWrite,
            Permission.ActivitiesRead, Permission.ActivitiesWrite,
            Permission.ReportsRead, Permission.UsersRead, Permission.UsersManage,
            Permission.AuditRead, Permission.JobsRead,
        ],
        [UserRole.SalesRep] =
        [
            Permission.ContactsRead, Permission.ContactsWrite,
            Permission.DealsRead, Permission.DealsWrite,
            Permission.ActivitiesRead, Permission.ActivitiesWrite,
            Permission.ReportsRead,
        ],
        [UserRole.Viewer] =
        [
            Permission.ContactsRead, Permission.DealsRead,
            Permission.ActivitiesRead, Permission.ReportsRead,
        ],
    };

    public static TheoryData<UserRole, Permission> EveryPair()
    {
        var data = new TheoryData<UserRole, Permission>();
        foreach (var role in Enum.GetValues<UserRole>())
        {
            foreach (var permission in RolePermissions.All)
            {
                data.Add(role, permission);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryPair))]
    public void Each_pair_is_granted_or_refused_exactly_as_documented(UserRole role, Permission permission)
    {
        var expected = Expected[role].Contains(permission);
        Assert.Equal(expected, RolePermissions.Allows(role, permission));
    }

    [Fact]
    public void The_matrix_covers_every_role_and_every_permission()
    {
        Assert.Equal(Enum.GetValues<UserRole>().Length, Expected.Count);
        Assert.All(Expected.Keys, role => Assert.NotEqual(Permission.None, RolePermissions.For(role)));
    }

    [Theory]
    [InlineData(Permission.ContactsWrite)]
    [InlineData(Permission.DealsWrite)]
    [InlineData(Permission.ActivitiesWrite)]
    public void A_viewer_can_never_write(Permission writePermission)
    {
        Assert.False(RolePermissions.Allows(UserRole.Viewer, writePermission));
        Assert.Equal(
            [UserRole.Owner, UserRole.Admin, UserRole.SalesRep],
            RolePermissions.RolesGranting(writePermission).OrderBy(role => role));
    }

    [Fact]
    public void Only_an_owner_manages_the_workspace_itself()
    {
        Assert.Equal([UserRole.Owner], RolePermissions.RolesGranting(Permission.TenantManage));
    }

    [Fact]
    public void A_sales_rep_cannot_touch_people_or_the_audit_trail()
    {
        Assert.False(RolePermissions.Allows(UserRole.SalesRep, Permission.UsersRead));
        Assert.False(RolePermissions.Allows(UserRole.SalesRep, Permission.UsersManage));
        Assert.False(RolePermissions.Allows(UserRole.SalesRep, Permission.AuditRead));
        Assert.False(RolePermissions.Allows(UserRole.SalesRep, Permission.JobsRead));
        Assert.False(RolePermissions.Allows(UserRole.SalesRep, Permission.TenantManage));
    }

    [Fact]
    public void Permissions_are_checked_as_a_whole_not_one_flag()
    {
        var requirement = Permission.ContactsRead | Permission.ContactsWrite;
        Assert.False(RolePermissions.Allows(UserRole.Viewer, requirement));
        Assert.True(RolePermissions.Allows(UserRole.SalesRep, requirement));
    }

    [Fact]
    public void None_is_never_granted()
    {
        foreach (var role in Enum.GetValues<UserRole>())
        {
            Assert.False(RolePermissions.Allows(role, Permission.None));
        }
    }

    [Fact]
    public void Every_permission_has_a_stable_policy_name()
    {
        Assert.All(RolePermissions.All, permission =>
            Assert.Equal("perm:" + permission, RolePermissions.Policy(permission)));
    }
}
