using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;
using static TaskFlow.Domain.UnitTests.TestData;

namespace TaskFlow.Domain.UnitTests;

/// <summary>
/// Project is the aggregate root for tasks: TaskItem's constructor and Start/Complete are internal, so tasks are
/// exercised only through Project's public API, exactly as the application layer uses them.
/// </summary>
public sealed class ProjectTests
{
    // ---------------------------------------------------------------- Create

    [Fact]
    public void Create_ValidInput_SetsFields()
    {
        var project = AssertSuccess(Project.Create("  Website relaunch ", "  Q4 launch  ", UserId, UtcNow));

        Assert.NotEqual(Guid.Empty, project.Id);
        Assert.Equal("Website relaunch", project.Name.Value);
        Assert.Equal("Q4 launch", project.Description);
        Assert.Equal(UserId, project.CreatedByUserId);
        Assert.Equal(UtcNow, project.CreatedAtUtc);
        Assert.False(project.IsArchived);
        Assert.Empty(project.Tasks);
        Assert.Equal(Guid.Empty, project.TenantId); // stamped later by persistence, not by the domain
    }

    [Fact]
    public void Create_ValidInput_RaisesExactlyOneProjectCreatedEvent()
    {
        var project = AssertSuccess(Project.Create("Website relaunch", null, UserId, UtcNow));

        var domainEvent = Assert.IsType<ProjectCreatedDomainEvent>(Assert.Single(project.DomainEvents));
        Assert.Equal(project.Id, domainEvent.ProjectId);
        Assert.Equal("Website relaunch", domainEvent.Name);
        Assert.Equal(UtcNow, domainEvent.OccurredOnUtc);
    }

    [Fact]
    public void Create_EmptyCreatedByUserId_ThrowsDomainException() =>
        Assert.Throws<DomainException>(() => Project.Create("Website relaunch", null, Guid.Empty, UtcNow));

    [Fact]
    public void Create_InvalidName_ReturnsNameError() =>
        AssertFailure(Project.Create("ab", null, UserId, UtcNow), "Project.NameTooShort");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Create_NullOrWhitespaceDescription_StoresNull(string? description) =>
        Assert.Null(AssertSuccess(Project.Create("Website relaunch", description, UserId, UtcNow)).Description);

    [Fact]
    public void Create_DescriptionAtMaxLength_Succeeds()
    {
        var description = OfLength(Project.DescriptionMaxLength);

        Assert.Equal(description, AssertSuccess(Project.Create("Website relaunch", description, UserId, UtcNow)).Description);
    }

    [Fact]
    public void Create_DescriptionAboveMaxLength_ReturnsDescriptionTooLong() =>
        AssertFailure(
            Project.Create("Website relaunch", OfLength(Project.DescriptionMaxLength + 1), UserId, UtcNow),
            "Project.DescriptionTooLong");

    // ---------------------------------------------------------------- Rename / Archive

    [Fact]
    public void Rename_ValidName_ChangesTrimmedName()
    {
        var project = NewProject();

        AssertSuccess(project.Rename("  New name "));

        Assert.Equal("New name", project.Name.Value);
    }

    [Fact]
    public void Rename_InvalidName_ReturnsNameErrorAndKeepsName()
    {
        var project = NewProject("Original name");

        AssertFailure(project.Rename(" "), "Project.NameEmpty");

        Assert.Equal("Original name", project.Name.Value);
    }

    [Fact]
    public void Archive_ActiveProject_ArchivesIt()
    {
        var project = NewProject();

        AssertSuccess(project.Archive());

        Assert.True(project.IsArchived);
    }

    [Fact]
    public void Archive_Twice_ReturnsAlreadyArchived()
    {
        var project = NewProject();
        AssertSuccess(project.Archive());

        AssertFailure(project.Archive(), "Project.AlreadyArchived", ErrorType.Conflict);
        Assert.True(project.IsArchived);
    }

    [Fact]
    public void Rename_ArchivedProject_ReturnsArchivedAndKeepsName()
    {
        var project = NewProject("Original name");
        AssertSuccess(project.Archive());

        AssertFailure(project.Rename("New name"), "Project.Archived", ErrorType.Conflict);
        Assert.Equal("Original name", project.Name.Value);
    }

    [Fact]
    public void AddTask_ArchivedProject_ReturnsArchivedAndAddsNothing()
    {
        var project = NewProject();
        AssertSuccess(project.Archive());

        AssertFailure(project.AddTask("Too late", TaskPriority.Low, null, UtcNow), "Project.Archived", ErrorType.Conflict);
        Assert.Empty(project.Tasks);
    }

    [Fact]
    public void StartTask_ArchivedProject_ReturnsArchivedAndKeepsStatus()
    {
        var project = NewProject();
        var task = AddTask(project);
        AssertSuccess(project.Archive());

        AssertFailure(project.StartTask(task.Id), "Project.Archived", ErrorType.Conflict);
        Assert.Equal(TaskItemStatus.Todo, task.Status);
    }

    [Fact]
    public void CompleteTask_ArchivedProject_ReturnsArchivedAndRaisesNoEvent()
    {
        var project = NewProject();
        var task = AddTask(project);
        AssertSuccess(project.Archive());

        AssertFailure(project.CompleteTask(task.Id, Later), "Project.Archived", ErrorType.Conflict);
        Assert.Equal(TaskItemStatus.Todo, task.Status);
        Assert.Null(task.CompletedAtUtc);
        Assert.Empty(project.DomainEvents.OfType<TaskCompletedDomainEvent>());
    }

    // ---------------------------------------------------------------- AddTask

    [Fact]
    public void AddTask_ValidInput_AddsTodoTaskWithFields()
    {
        var project = NewProject();
        var dueDate = new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);

        var task = AssertSuccess(project.AddTask("  Ship landing page ", TaskPriority.High, dueDate, UtcNow));

        Assert.Same(task, Assert.Single(project.Tasks));
        Assert.NotEqual(Guid.Empty, task.Id);
        Assert.Equal(project.Id, task.ProjectId);
        Assert.Equal("Ship landing page", task.Title.Value);
        Assert.Equal(TaskItemStatus.Todo, task.Status);
        Assert.Equal(TaskPriority.High, task.Priority);
        Assert.Equal(dueDate, task.DueDateUtc);
        Assert.Null(task.CompletedAtUtc);
        Assert.Equal(UtcNow, task.CreatedAtUtc);
    }

    [Fact]
    public void AddTask_SeveralTasks_GetDistinctIds()
    {
        var project = NewProject();

        var first = AddTask(project, "First task");
        var second = AddTask(project, "Second task");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(2, project.Tasks.Count);
    }

    [Theory]
    [InlineData("", "Task.TitleEmpty")]
    [InlineData("ab", "Task.TitleTooShort")]
    public void AddTask_InvalidTitle_ReturnsTitleErrorAndAddsNothing(string title, string expectedCode)
    {
        var project = NewProject();

        AssertFailure(project.AddTask(title, TaskPriority.Medium, null, UtcNow), expectedCode);
        Assert.Empty(project.Tasks);
    }

    [Fact]
    public void AddTask_TitleAboveMaxLength_ReturnsTitleTooLongAndAddsNothing()
    {
        var project = NewProject();

        AssertFailure(
            project.AddTask(OfLength(TaskTitle.MaxLength + 1), TaskPriority.Medium, null, UtcNow),
            "Task.TitleTooLong");
        Assert.Empty(project.Tasks);
    }

    // ---------------------------------------------------------------- TasksRevision

    [Fact]
    public void TasksRevision_ChangesWithEveryTaskChange_ButNotWithAFailedOne()
    {
        var project = AssertSuccess(Project.Create("Website relaunch", null, UserId, UtcNow));
        Assert.Equal(0, project.TasksRevision);

        var task = AddTask(project);
        Assert.Equal(1, project.TasksRevision);

        AssertSuccess(project.StartTask(task.Id));
        Assert.Equal(2, project.TasksRevision);

        AssertSuccess(project.CompleteTask(task.Id, Later));
        Assert.Equal(3, project.TasksRevision);

        AssertFailure(project.AddTask("", TaskPriority.Low, null, UtcNow), "Task.TitleEmpty");
        AssertFailure(project.StartTask(task.Id), "Task.AlreadyCompleted", ErrorType.Conflict);
        AssertFailure(project.CompleteTask(task.Id, Later), "Task.AlreadyCompleted", ErrorType.Conflict);
        Assert.Equal(3, project.TasksRevision);
    }

    // ---------------------------------------------------------------- StartTask / CompleteTask

    [Fact]
    public void StartTask_UnknownTaskId_ReturnsTaskNotFound()
    {
        var project = NewProject();
        AddTask(project);

        AssertFailure(project.StartTask(UnknownId), "Project.TaskNotFound", ErrorType.NotFound);
    }

    [Fact]
    public void CompleteTask_UnknownTaskId_ReturnsTaskNotFound()
    {
        var project = NewProject();
        AddTask(project);

        AssertFailure(project.CompleteTask(UnknownId, Later), "Project.TaskNotFound", ErrorType.NotFound);
        Assert.Empty(project.DomainEvents.OfType<TaskCompletedDomainEvent>());
    }

    [Fact]
    public void StartTask_TodoTask_MovesToInProgress()
    {
        var project = NewProject();
        var task = AddTask(project);

        AssertSuccess(project.StartTask(task.Id));

        Assert.Equal(TaskItemStatus.InProgress, task.Status);
        Assert.Null(task.CompletedAtUtc);
    }

    [Fact]
    public void StartTask_Twice_ReturnsAlreadyStarted()
    {
        var project = NewProject();
        var task = AddTask(project);
        AssertSuccess(project.StartTask(task.Id));

        AssertFailure(project.StartTask(task.Id), "Task.AlreadyStarted", ErrorType.Conflict);
        Assert.Equal(TaskItemStatus.InProgress, task.Status);
    }

    [Fact]
    public void StartTask_AfterComplete_ReturnsAlreadyCompleted()
    {
        var project = NewProject();
        var task = AddTask(project);
        AssertSuccess(project.CompleteTask(task.Id, Later));

        AssertFailure(project.StartTask(task.Id), "Task.AlreadyCompleted", ErrorType.Conflict);
        Assert.Equal(TaskItemStatus.Done, task.Status);
    }

    [Fact]
    public void CompleteTask_FromTodo_MarksDoneAndSetsCompletedAt()
    {
        var project = NewProject();
        var task = AddTask(project);

        AssertSuccess(project.CompleteTask(task.Id, Later));

        Assert.Equal(TaskItemStatus.Done, task.Status);
        Assert.Equal(Later, task.CompletedAtUtc);
    }

    [Fact]
    public void CompleteTask_FromInProgress_MarksDoneAndSetsCompletedAt()
    {
        var project = NewProject();
        var task = AddTask(project);
        AssertSuccess(project.StartTask(task.Id));

        AssertSuccess(project.CompleteTask(task.Id, Later));

        Assert.Equal(TaskItemStatus.Done, task.Status);
        Assert.Equal(Later, task.CompletedAtUtc);
    }

    [Fact]
    public void CompleteTask_Twice_ReturnsAlreadyCompletedAndRaisesNoSecondEvent()
    {
        var project = NewProject();
        var task = AddTask(project);
        AssertSuccess(project.CompleteTask(task.Id, Later));

        AssertFailure(project.CompleteTask(task.Id, Later.AddHours(1)), "Task.AlreadyCompleted", ErrorType.Conflict);

        Assert.Equal(Later, task.CompletedAtUtc); // first completion time is kept
        Assert.Single(project.DomainEvents.OfType<TaskCompletedDomainEvent>());
    }

    [Fact]
    public void CompleteTask_Success_RaisesExactlyOneTaskCompletedEventWithMatchingData()
    {
        var project = NewProject();
        var task = AddTask(project, "Ship landing page");
        project.ClearDomainEvents(); // drop ProjectCreatedDomainEvent so only completion events remain

        AssertSuccess(project.CompleteTask(task.Id, Later));

        var domainEvent = Assert.IsType<TaskCompletedDomainEvent>(Assert.Single(project.DomainEvents));
        Assert.Equal(project.Id, domainEvent.ProjectId);
        Assert.Equal(task.Id, domainEvent.TaskId);
        Assert.Equal("Ship landing page", domainEvent.Title);
        Assert.Equal(Later, domainEvent.OccurredOnUtc);
    }

    [Fact]
    public void StartTask_Success_RaisesNoDomainEvent()
    {
        var project = NewProject();
        var task = AddTask(project);
        project.ClearDomainEvents();

        AssertSuccess(project.StartTask(task.Id));

        Assert.Empty(project.DomainEvents);
    }

    // ---------------------------------------------------------------- helpers

    private static Project NewProject(string name = "Website relaunch") =>
        AssertSuccess(Project.Create(name, null, UserId, UtcNow));

    private static TaskItem AddTask(Project project, string title = "Write the tests") =>
        AssertSuccess(project.AddTask(title, TaskPriority.Medium, null, UtcNow));

    private static T AssertSuccess<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? $"Expected success but got {result.Error.Code}." : null);
        return result.Value;
    }

    private static void AssertSuccess(Result result) =>
        Assert.True(result.IsSuccess, result.IsFailure ? $"Expected success but got {result.Error.Code}." : null);

    private static void AssertFailure(Result result, string expectedCode, ErrorType expectedType = ErrorType.Validation)
    {
        Assert.True(result.IsFailure, $"Expected failure {expectedCode} but the result succeeded.");
        Assert.Equal(expectedCode, result.Error.Code);
        Assert.Equal(expectedType, result.Error.Type);
    }
}
