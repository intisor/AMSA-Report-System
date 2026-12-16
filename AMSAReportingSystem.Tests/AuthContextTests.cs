using AMSAReportingSystem.Data.Entities;
using AMSAReportingSystem.Services;
using Xunit;

namespace AMSAReportingSystem.Tests;

public class AuthContextTests
{
    [Theory]
    [InlineData("Financial Secretary:Unit", DepartmentType.Finance)]
    [InlineData("Taleem/Tarbiyyah:Unit", DepartmentType.Taleem)]
    [InlineData("Publicity:Unit", DepartmentType.General)]
    [InlineData("Sport:Unit", DepartmentType.Sport)]
    public void GetDepartmentAssignmentsMapsOnlyUnitLevelDepartmentRoles(
        string role,
        DepartmentType expected)
    {
        var user = CreateUser(role, "Tajneed:State");

        Assert.Equal(new[] { expected }, user.GetDepartmentAssignments());
        Assert.True(user.IsDepartmentOfficer);
    }

    [Fact]
    public void GetDepartmentAssignmentsDoesNotTreatNonUnitRolesAsDepartmentAssignments()
    {
        var user = CreateUser("Taleem/Tarbiyyah:State", "Member:Unit");

        Assert.Empty(user.GetDepartmentAssignments());
        Assert.False(user.IsDepartmentOfficer);
    }

    private static AuthContext CreateUser(params string[] roles) => new()
    {
        MemberNo = "TEST-1",
        FirstName = "Test",
        LastName = "Member",
        Email = "test@example.test",
        UnitCode = "UNIT-1",
        StateName = "Kwara",
        AccessToken = "access-token",
        RefreshToken = "refresh-token",
        TokenExpiry = DateTime.UtcNow.AddMinutes(10),
        Roles = [.. roles],
        Permissions = []
    };
}
