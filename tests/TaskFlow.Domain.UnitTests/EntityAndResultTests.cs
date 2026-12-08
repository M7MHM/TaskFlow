using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;
using static TaskFlow.Domain.UnitTests.TestData;

namespace TaskFlow.Domain.UnitTests;

public sealed class EntityAndResultTests
{
    private static readonly Error SampleError = Error.Conflict("Sample.Conflict", "Something conflicted.");

    // ---------------------------------------------------------------- Entity equality (real aggregates)

    [Fact]
    public void Equals_TwoDifferentProjects_AreNotEqual()
    {
        var first = NewProject();
        var second = NewProject();

        Assert.NotEqual(first.Id, second.Id);
        Assert.False(first == second);
        Assert.True(first != second);
        Assert.False(first.Equals(second));
        Assert.False(first.Equals((object)second));
    }

    [Fact]
    public void Equals_SameInstance_IsEqualAndHashCodeIsStable()
    {
        var project = NewProject();
        var same = project;

        Assert.True(project == same);
        Assert.False(project != same);
        Assert.True(project.Equals(same));
        Assert.True(project.Equals((object)same));
        Assert.Equal(project.GetHashCode(), same.GetHashCode());
        Assert.Equal(project.GetHashCode(), project.GetHashCode());
    }

    [Fact]
    public void Equals_Null_IsNotEqual()
    {
        var project = NewProject();
        Project? nothing = null;

        Assert.False(project == nothing);
        Assert.False(nothing == project);
        Assert.True(nothing == null);
        Assert.False(project.Equals(nothing));
        Assert.False(project.Equals((object?)null));
    }

    // ---------------------------------------------------------------- Entity equality by Id (test subclass)
    // Project/Task/Tenant/User expose no way to build two instances with the same Id (their constructors are
    // private; only EF does that). Entity itself is a public abstract type meant to be derived from, so these
    // tests derive minimal entities through its protected constructor to pin the "equal by type + Id" rule.

    [Fact]
    public void Equals_DifferentInstancesWithSameIdAndType_AreEqualWithSameHashCode()
    {
        var first = new SampleEntity(UserId);
        var second = new SampleEntity(UserId);

        Assert.NotSame(first, second);
        Assert.True(first == second);
        Assert.True(first.Equals(second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Equals_SameIdButDifferentEntityTypes_AreNotEqual()
    {
        Entity sample = new SampleEntity(UserId);
        Entity other = new OtherSampleEntity(UserId);

        Assert.False(sample == other);
        Assert.False(sample.Equals(other));
    }

    [Fact]
    public void Constructor_EmptyId_ThrowsDomainException() =>
        Assert.Throws<DomainException>(() => new SampleEntity(Guid.Empty));

    // ---------------------------------------------------------------- Ids

    [Fact]
    public void Create_SameUtcNow_ProducesUniqueVersion7Ids()
    {
        var project = NewProject();
        var ids = new List<Guid>
        {
            project.Id,
            NewProject().Id,
            NewProject().Id,
            project.AddTask("First task", TaskPriority.Low, null, UtcNow).Value.Id,
            project.AddTask("Second task", TaskPriority.Low, null, UtcNow).Value.Id,
            Tenant.Create("Acme Corp", "acme", UtcNow).Value.Id,
            Tenant.Create("Acme Corp", "acme", UtcNow).Value.Id,
            User.Create(TenantA, "ann@example.com", "hash", "Ann Lee", UserRole.Admin, UtcNow).Value.Id,
            User.Create(TenantA, "ann@example.com", "hash", "Ann Lee", UserRole.Admin, UtcNow).Value.Id,
        };

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(7, id.Version));
    }

    [Fact]
    public void Create_Id_EncodesUtcNowAsVersion7Timestamp()
    {
        var id = NewProject().Id;

        // A v7 Guid starts with a 48-bit big-endian Unix timestamp in milliseconds.
        var bytes = id.ToByteArray(bigEndian: true);
        var milliseconds = 0L;
        for (var i = 0; i < 6; i++)
        {
            milliseconds = (milliseconds << 8) | bytes[i];
        }

        Assert.Equal(new DateTimeOffset(UtcNow).ToUnixTimeMilliseconds(), milliseconds);
    }

    // ---------------------------------------------------------------- Result

    [Fact]
    public void Success_NoValue_IsSuccessWithNoError()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_WithError_IsFailureCarryingTheError()
    {
        var result = Result.Failure(SampleError);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Equal(SampleError, result.Error);
    }

    [Fact]
    public void Value_FailedResult_ThrowsInvalidOperationException()
    {
        var result = Result.Failure<int>(SampleError);

        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Success_WithValue_ExposesValueAndNoError()
    {
        var result = Result.Success(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void ImplicitConversion_FromValue_IsSuccessWithThatValue()
    {
        Result<string> result = "hello";

        Assert.True(result.IsSuccess);
        Assert.Equal("hello", result.Value);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void ImplicitConversion_FromErrorToGenericResult_IsFailureWithThatError()
    {
        Result<string> result = SampleError;

        Assert.True(result.IsFailure);
        Assert.Equal(SampleError, result.Error);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void ImplicitConversion_FromErrorToResult_IsFailureWithThatError()
    {
        Result result = SampleError;

        Assert.True(result.IsFailure);
        Assert.Equal(SampleError, result.Error);
    }

    // ---------------------------------------------------------------- helpers

    private static Project NewProject() => Project.Create("Entity test", null, UserId, UtcNow).Value;

    private sealed class SampleEntity(Guid id) : Entity(id);

    private sealed class OtherSampleEntity(Guid id) : Entity(id);
}
