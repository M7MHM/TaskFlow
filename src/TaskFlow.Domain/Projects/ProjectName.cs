using TaskFlow.Domain.Common;

namespace TaskFlow.Domain.Projects;

public sealed record ProjectName
{
    public const int MinLength = 3;
    public const int MaxLength = 100;

    private ProjectName(string value) => Value = value;

    public string Value { get; }

    public static Result<ProjectName> Create(string value)
    {
        var name = (value ?? string.Empty).Trim();

        if (name.Length == 0)
        {
            return ProjectErrors.NameEmpty;
        }

        if (name.Length < MinLength)
        {
            return ProjectErrors.NameTooShort;
        }

        if (name.Length > MaxLength)
        {
            return ProjectErrors.NameTooLong;
        }

        return new ProjectName(name);
    }

    public override string ToString() => Value;
}
