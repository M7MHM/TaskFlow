using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;
using static TaskFlow.Domain.UnitTests.TestData;

namespace TaskFlow.Domain.UnitTests;

/// <summary>
/// ITenantEntity invariants: a tenant id can be set once (idempotently) and never changed or emptied.
/// This is the domain's last line of defense for tenant isolation, below the query filter and the interceptor.
/// </summary>
public sealed class TenantAssignmentTests
{
    // ---------------------------------------------------------------- Project

    [Fact]
    public void ProjectSetTenant_EmptyGuid_ThrowsDomainException()
    {
        var project = NewProject();

        Assert.Throws<DomainException>(() => project.SetTenant(Guid.Empty));
        Assert.Equal(Guid.Empty, project.TenantId);
    }

    [Fact]
    public void ProjectSetTenant_SameTenantTwice_IsIdempotent()
    {
        var project = NewProject();
        project.SetTenant(TenantA);

        project.SetTenant(TenantA);

        Assert.Equal(TenantA, project.TenantId);
    }

    [Fact]
    public void ProjectSetTenant_DifferentTenant_ThrowsDomainExceptionAndKeepsOriginal()
    {
        var project = NewProject();
        project.SetTenant(TenantA);

        Assert.Throws<DomainException>(() => project.SetTenant(TenantB));
        Assert.Equal(TenantA, project.TenantId);
    }

    [Fact]
    public void ProjectSetTenant_EmptyGuidAfterTenantSet_ThrowsDomainExceptionAndKeepsOriginal()
    {
        var project = NewProject();
        project.SetTenant(TenantA);

        Assert.Throws<DomainException>(() => project.SetTenant(Guid.Empty));
        Assert.Equal(TenantA, project.TenantId);
    }

    // ---------------------------------------------------------------- Task (reached only through Project)

    [Fact]
    public void TaskSetTenant_EmptyGuid_ThrowsDomainException()
    {
        var task = AddTask(NewProject());

        Assert.Throws<DomainException>(() => task.SetTenant(Guid.Empty));
        Assert.Equal(Guid.Empty, task.TenantId);
    }

    [Fact]
    public void TaskSetTenant_SameTenantTwice_IsIdempotent()
    {
        var task = AddTask(NewProject());
        task.SetTenant(TenantA);

        task.SetTenant(TenantA);

        Assert.Equal(TenantA, task.TenantId);
    }

    [Fact]
    public void TaskSetTenant_DifferentTenant_ThrowsDomainExceptionAndKeepsOriginal()
    {
        var task = AddTask(NewProject());
        task.SetTenant(TenantA);

        Assert.Throws<DomainException>(() => task.SetTenant(TenantB));
        Assert.Equal(TenantA, task.TenantId);
    }

    // ---------------------------------------------------------------- AddTask inherits the project's tenant

    [Fact]
    public void AddTask_ProjectWithTenant_TaskInheritsProjectTenant()
    {
        var project = NewProject();
        project.SetTenant(TenantA);

        var task = AddTask(project);

        Assert.Equal(TenantA, task.TenantId);
    }

    [Fact]
    public void AddTask_ProjectWithoutTenant_TaskTenantIsEmpty()
    {
        // A brand-new project has no tenant yet: the SaveChanges interceptor stamps both later.
        var task = AddTask(NewProject());

        Assert.Equal(Guid.Empty, task.TenantId);
    }

    [Fact]
    public void TaskSetTenant_TaskInheritedTenantA_ChangingToB_ThrowsDomainExceptionAndKeepsA()
    {
        var project = NewProject();
        project.SetTenant(TenantA);
        var task = AddTask(project);

        Assert.Throws<DomainException>(() => task.SetTenant(TenantB));
        Assert.Equal(TenantA, task.TenantId);
    }

    // ---------------------------------------------------------------- helpers

    private static Project NewProject() => Project.Create("Tenant test", null, UserId, UtcNow).Value;

    private static TaskItem AddTask(Project project) =>
        project.AddTask("Tenant task", TaskPriority.Medium, null, UtcNow).Value;
}
