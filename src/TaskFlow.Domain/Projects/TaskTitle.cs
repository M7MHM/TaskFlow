using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public sealed record TaskTitle
{
    public const int MinLength = 3;
    public const int MaxLength = 200;

    private TaskTitle(string value) => Value = value;

    public string Value { get; }

    public static Result<TaskTitle> Create(string value)
    {
        var title = (value ?? string.Empty).Trim();

        if (title.Length == 0)
        {
            return TaskErrors.TitleEmpty;
        }

        if (title.Length < MinLength)
        {
            return TaskErrors.TitleTooShort;
        }

        if (title.Length > MaxLength)
        {
            return TaskErrors.TitleTooLong;
        }

        return new TaskTitle(title);
    }

    public override string ToString() => Value;
}
