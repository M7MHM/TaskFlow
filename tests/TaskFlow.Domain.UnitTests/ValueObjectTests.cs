using TaskFlow.Domain.Common;
using TaskFlow.Domain.Projects;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;
using static TaskFlow.Domain.UnitTests.TestData;

namespace TaskFlow.Domain.UnitTests;

/// <summary>
/// Error codes are asserted as literal strings on purpose: they are part of the public API contract
/// (clients branch on them), so a renamed code must break a test.
/// </summary>
public sealed class ValueObjectTests
{
    // ---------------------------------------------------------------- ProjectName (3..100)

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" \t\r\n ")]
    public void ProjectNameCreate_EmptyOrWhitespace_ReturnsNameEmpty(string value) =>
        AssertFailure(ProjectName.Create(value), "Project.NameEmpty");

    [Fact]
    public void ProjectNameCreate_Null_ReturnsNameEmpty() =>
        AssertFailure(ProjectName.Create(null!), "Project.NameEmpty");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ProjectNameCreate_BelowMinLength_ReturnsNameTooShort(int length) =>
        AssertFailure(ProjectName.Create(OfLength(length)), "Project.NameTooShort");

    [Theory]
    [InlineData(ProjectName.MinLength)]
    [InlineData(ProjectName.MaxLength)]
    public void ProjectNameCreate_AtMinOrMaxLength_Succeeds(int length)
    {
        var value = OfLength(length);

        Assert.Equal(value, AssertSuccess(ProjectName.Create(value)).Value);
    }

    [Fact]
    public void ProjectNameCreate_AboveMaxLength_ReturnsNameTooLong() =>
        AssertFailure(ProjectName.Create(OfLength(ProjectName.MaxLength + 1)), "Project.NameTooLong");

    [Fact]
    public void ProjectNameCreate_SurroundingWhitespace_IsTrimmedBeforeLengthChecks()
    {
        // 100 significant chars + padding: valid because length is measured after trimming.
        var padded = "  " + OfLength(ProjectName.MaxLength) + "  ";

        Assert.Equal(OfLength(ProjectName.MaxLength), AssertSuccess(ProjectName.Create(padded)).Value);
        Assert.Equal("Roadmap", AssertSuccess(ProjectName.Create("  Roadmap \t")).Value);
    }

    [Fact]
    public void ProjectNameCreate_PaddedValueBelowMin_ReturnsNameTooShort() =>
        AssertFailure(ProjectName.Create("   ab   "), "Project.NameTooShort");

    [Fact]
    public void ProjectName_SameValue_AreEqual() =>
        Assert.Equal(ProjectName.Create("Roadmap").Value, ProjectName.Create("  Roadmap ").Value);

    // ---------------------------------------------------------------- TaskTitle (3..200)

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void TaskTitleCreate_EmptyOrWhitespace_ReturnsTitleEmpty(string value) =>
        AssertFailure(TaskTitle.Create(value), "Task.TitleEmpty");

    [Fact]
    public void TaskTitleCreate_Null_ReturnsTitleEmpty() =>
        AssertFailure(TaskTitle.Create(null!), "Task.TitleEmpty");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TaskTitleCreate_BelowMinLength_ReturnsTitleTooShort(int length) =>
        AssertFailure(TaskTitle.Create(OfLength(length)), "Task.TitleTooShort");

    [Theory]
    [InlineData(TaskTitle.MinLength)]
    [InlineData(TaskTitle.MaxLength)]
    public void TaskTitleCreate_AtMinOrMaxLength_Succeeds(int length)
    {
        var value = OfLength(length);

        Assert.Equal(value, AssertSuccess(TaskTitle.Create(value)).Value);
    }

    [Fact]
    public void TaskTitleCreate_AboveMaxLength_ReturnsTitleTooLong() =>
        AssertFailure(TaskTitle.Create(OfLength(TaskTitle.MaxLength + 1)), "Task.TitleTooLong");

    [Fact]
    public void TaskTitleCreate_SurroundingWhitespace_IsTrimmed() =>
        Assert.Equal("Write tests", AssertSuccess(TaskTitle.Create("\t Write tests  ")).Value);

    [Fact]
    public void TaskTitle_SameValue_AreEqual() =>
        Assert.Equal(TaskTitle.Create("Write tests").Value, TaskTitle.Create(" Write tests ").Value);

    // ---------------------------------------------------------------- Email (max 256)

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmailCreate_EmptyOrWhitespace_ReturnsEmailEmpty(string value) =>
        AssertFailure(Email.Create(value), "User.EmailEmpty");

    [Fact]
    public void EmailCreate_Null_ReturnsEmailEmpty() =>
        AssertFailure(Email.Create(null!), "User.EmailEmpty");

    [Fact]
    public void EmailCreate_AtMaxLength_Succeeds()
    {
        var email = EmailOfLength(Email.MaxLength);

        Assert.Equal(email, AssertSuccess(Email.Create(email)).Value);
    }

    [Fact]
    public void EmailCreate_AboveMaxLength_ReturnsEmailTooLong() =>
        AssertFailure(Email.Create(EmailOfLength(Email.MaxLength + 1)), "User.EmailTooLong");

    [Fact]
    public void EmailCreate_MixedCaseAndPadding_IsTrimmedAndLowerCased() =>
        Assert.Equal("ann.lee@example.com", AssertSuccess(Email.Create("  Ann.Lee@Example.COM ")).Value);

    [Theory]
    [InlineData("plainaddress")] // no '@'
    [InlineData("@example.com")] // nothing before '@'
    [InlineData("ann@@example.com")] // two '@'
    [InlineData("ann@bob@example.com")] // two '@'
    [InlineData("ann@localhost")] // domain without '.'
    [InlineData("ann@.example.com")] // domain starts with '.'
    [InlineData("ann@example.com.")] // domain ends with '.'
    [InlineData("ann lee@example.com")] // inner whitespace
    [InlineData("ann@exa\tmple.com")] // inner whitespace
    [InlineData("a@-.com")] // domain label starts with '-'
    [InlineData("a@example-.com")] // domain label ends with '-'
    [InlineData("a@b.c")] // one-letter top-level domain
    [InlineData("a@example.123")] // numeric top-level domain
    [InlineData("a@exa..mple.com")] // empty domain label
    [InlineData("a@exa_mple.com")] // '_' is not allowed in a host name
    [InlineData("Ann <ann@example.com>")] // display name: not a bare address
    public void EmailCreate_InvalidFormat_ReturnsEmailInvalidFormat(string value) =>
        AssertFailure(Email.Create(value), "User.EmailInvalidFormat");

    [Theory]
    [InlineData("a@b.co")]
    [InlineData("first.last+tag@sub.example.org")]
    [InlineData("o'brien@example.ie")]
    [InlineData("ann@my-company.example.com")]
    [InlineData("ann@xn--bcher-kva.example")]
    public void EmailCreate_ValidFormat_Succeeds(string value) =>
        Assert.Equal(value, AssertSuccess(Email.Create(value)).Value);

    [Fact]
    public void Email_SameAddressDifferentCase_AreEqual() =>
        Assert.Equal(Email.Create("ann@example.com").Value, Email.Create("ANN@Example.com").Value);

    // ---------------------------------------------------------------- TenantSlug (3..50, [a-z0-9-], no edge '-')

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TenantSlugCreate_EmptyOrWhitespace_ReturnsSlugEmpty(string value) =>
        AssertFailure(TenantSlug.Create(value), "Tenant.SlugEmpty");

    [Fact]
    public void TenantSlugCreate_Null_ReturnsSlugEmpty() =>
        AssertFailure(TenantSlug.Create(null!), "Tenant.SlugEmpty");

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TenantSlugCreate_BelowMinLength_ReturnsSlugTooShort(int length) =>
        AssertFailure(TenantSlug.Create(OfLength(length)), "Tenant.SlugTooShort");

    [Theory]
    [InlineData(TenantSlug.MinLength)]
    [InlineData(TenantSlug.MaxLength)]
    public void TenantSlugCreate_AtMinOrMaxLength_Succeeds(int length)
    {
        var value = OfLength(length);

        Assert.Equal(value, AssertSuccess(TenantSlug.Create(value)).Value);
    }

    [Fact]
    public void TenantSlugCreate_AboveMaxLength_ReturnsSlugTooLong() =>
        AssertFailure(TenantSlug.Create(OfLength(TenantSlug.MaxLength + 1)), "Tenant.SlugTooLong");

    [Theory]
    [InlineData("acme")]
    [InlineData("acme-corp")]
    [InlineData("team-42")]
    [InlineData("123")]
    [InlineData("a-b")]
    public void TenantSlugCreate_LowercaseDigitsAndInnerHyphens_Succeeds(string value) =>
        Assert.Equal(value, AssertSuccess(TenantSlug.Create(value)).Value);

    [Theory]
    [InlineData("Acme")] // uppercase is rejected, not lower-cased
    [InlineData("ACME")]
    [InlineData("acme_corp")]
    [InlineData("acme.corp")]
    [InlineData("acme corp")]
    [InlineData("acmé")] // non-ASCII letter
    [InlineData("-acme")] // leading '-'
    [InlineData("acme-")] // trailing '-'
    [InlineData("-a-")]
    public void TenantSlugCreate_InvalidCharactersOrEdgeHyphen_ReturnsSlugInvalidFormat(string value) =>
        AssertFailure(TenantSlug.Create(value), "Tenant.SlugInvalidFormat");

    [Fact]
    public void TenantSlugCreate_SurroundingWhitespace_IsTrimmed() =>
        Assert.Equal("acme", AssertSuccess(TenantSlug.Create("  acme ")).Value);

    [Fact]
    public void TenantSlug_SameValue_AreEqual() =>
        Assert.Equal(TenantSlug.Create("acme").Value, TenantSlug.Create(" acme ").Value);

    // ---------------------------------------------------------------- helpers

    private const string EmailDomain = "@example.com";

    private static string EmailOfLength(int length) => OfLength(length - EmailDomain.Length) + EmailDomain;

    private static T AssertSuccess<T>(Result<T> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? $"Expected success but got {result.Error.Code}." : null);
        return result.Value;
    }

    private static void AssertFailure<T>(Result<T> result, string expectedCode)
    {
        Assert.True(result.IsFailure, $"Expected failure {expectedCode} but the result succeeded.");
        Assert.Equal(expectedCode, result.Error.Code);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
    }
}
