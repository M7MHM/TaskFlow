using FluentValidation;

namespace TaskFlow.Application.Common;

internal static class TextValidationExtensions
{
    public static IRuleBuilderOptions<T, string?> NoControlCharacters<T>(this IRuleBuilder<T, string?> ruleBuilder) =>
        ruleBuilder
            .Must(text => text is null || !text.Any(IsForbidden))
            .WithMessage("'{PropertyName}' must not contain control characters.");

    private static bool IsForbidden(char c) => char.IsControl(c) && c is not ('\t' or '\n' or '\r');
}
