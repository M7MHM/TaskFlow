using TaskFlow.Domain.Common;
using TaskFlow.Domain.Tenants;
using TaskFlow.Domain.Users;
using static TaskFlow.Domain.UnitTests.TestData;

namespace TaskFlow.Domain.UnitTests;

public sealed class TenantAndUserTests
{
    private const string PasswordHash = "AQAAAAIAAYagAAAAE-not-a-real-hash";

    // ---------------------------------------------------------------- Tenant.Create

    [Fact]
    public void TenantCreate_ValidInput_SetsFields()
    {
        var result = Tenant.Create("  Acme Corp ", "acme-corp", UtcNow);

        Assert.True(result.IsSuccess);
        var tenant = result.Value;
        Assert.NotEqual(Guid.Empty, tenant.Id);
        Assert.Equal("Acme Corp", tenant.Name);
        Assert.Equal("acme-corp", tenant.Slug.Value);
        Assert.True(tenant.IsActive);
        Assert.Equal(UtcNow, tenant.CreatedAtUtc);
    }

    [Theory]
    [InlineData(2)] // Tenant.NameMinLength
    [InlineData(100)] // Tenant.NameMaxLength
    public void TenantCreate_NameAtMinOrMaxLength_Succeeds(int length) =>
        Assert.True(Tenant.Create(OfLength(length), "acme", UtcNow).IsSuccess);

    [Theory]
    [InlineData("", "Tenant.NameEmpty")]
    [InlineData("   ", "Tenant.NameEmpty")]
    [InlineData("A", "Tenant.NameTooShort")]
    [InlineData(" A ", "Tenant.NameTooShort")]
    public void TenantCreate_InvalidName_ReturnsNameError(string name, string expectedCode) =>
        AssertFailure(Tenant.Create(name, "acme", UtcNow), expectedCode, ErrorType.Validation);

    [Fact]
    public void TenantCreate_NameAboveMaxLength_ReturnsNameTooLong() =>
        AssertFailure(
            Tenant.Create(OfLength(Tenant.NameMaxLength + 1), "acme", UtcNow),
            "Tenant.NameTooLong",
            ErrorType.Validation);

    [Theory]
    [InlineData("", "Tenant.SlugEmpty")]
    [InlineData("ab", "Tenant.SlugTooShort")]
    [InlineData("Acme", "Tenant.SlugInvalidFormat")]
    [InlineData("acme_corp", "Tenant.SlugInvalidFormat")]
    [InlineData("-acme", "Tenant.SlugInvalidFormat")]
    public void TenantCreate_InvalidSlug_ReturnsSlugError(string slug, string expectedCode) =>
        AssertFailure(Tenant.Create("Acme Corp", slug, UtcNow), expectedCode, ErrorType.Validation);

    // ---------------------------------------------------------------- Tenant.Deactivate

    [Fact]
    public void TenantDeactivate_ActiveTenant_SetsInactive()
    {
        var tenant = Tenant.Create("Acme Corp", "acme", UtcNow).Value;

        var result = tenant.Deactivate();

        Assert.True(result.IsSuccess);
        Assert.False(tenant.IsActive);
    }

    [Fact]
    public void TenantDeactivate_Twice_ReturnsAlreadyInactive()
    {
        var tenant = Tenant.Create("Acme Corp", "acme", UtcNow).Value;
        Assert.True(tenant.Deactivate().IsSuccess);

        AssertFailure(tenant.Deactivate(), "Tenant.AlreadyInactive", ErrorType.Conflict);
        Assert.False(tenant.IsActive);
    }

    // ---------------------------------------------------------------- User.Create

    [Fact]
    public void UserCreate_ValidInput_SetsFields()
    {
        var result = User.Create(TenantA, "  Ann.Lee@Example.COM ", PasswordHash, "  Ann Lee ", UserRole.Member, UtcNow);

        Assert.True(result.IsSuccess);
        var user = result.Value;
        Assert.NotEqual(Guid.Empty, user.Id);
        Assert.Equal(TenantA, user.TenantId);
        Assert.Equal("ann.lee@example.com", user.Email.Value);
        Assert.Equal(PasswordHash, user.PasswordHash);
        Assert.Equal("Ann Lee", user.FullName);
        Assert.Equal(UserRole.Member, user.Role);
        Assert.Equal(UtcNow, user.CreatedAtUtc);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Member)]
    public void UserCreate_AnyRole_KeepsRole(UserRole role) =>
        Assert.Equal(role, User.Create(TenantA, "ann@example.com", PasswordHash, "Ann Lee", role, UtcNow).Value.Role);

    [Fact]
    public void UserCreate_EmptyTenantId_ThrowsDomainException() =>
        Assert.Throws<DomainException>(() =>
            User.Create(Guid.Empty, "ann@example.com", PasswordHash, "Ann Lee", UserRole.Member, UtcNow));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void UserCreate_EmptyPasswordHash_ThrowsDomainException(string passwordHash) =>
        Assert.Throws<DomainException>(() =>
            User.Create(TenantA, "ann@example.com", passwordHash, "Ann Lee", UserRole.Member, UtcNow));

    [Theory]
    [InlineData("", "User.EmailEmpty")]
    [InlineData("not-an-email", "User.EmailInvalidFormat")]
    [InlineData("ann@localhost", "User.EmailInvalidFormat")]
    public void UserCreate_InvalidEmail_ReturnsEmailError(string email, string expectedCode) =>
        AssertFailure(
            User.Create(TenantA, email, PasswordHash, "Ann Lee", UserRole.Member, UtcNow),
            expectedCode,
            ErrorType.Validation);

    [Theory]
    [InlineData("", "User.FullNameEmpty")]
    [InlineData("   ", "User.FullNameEmpty")]
    public void UserCreate_EmptyFullName_ReturnsFullNameEmpty(string fullName, string expectedCode) =>
        AssertFailure(
            User.Create(TenantA, "ann@example.com", PasswordHash, fullName, UserRole.Member, UtcNow),
            expectedCode,
            ErrorType.Validation);

    [Fact]
    public void UserCreate_FullNameAboveMaxLength_ReturnsFullNameTooLong() =>
        AssertFailure(
            User.Create(TenantA, "ann@example.com", PasswordHash, OfLength(User.FullNameMaxLength + 1), UserRole.Member, UtcNow),
            "User.FullNameTooLong",
            ErrorType.Validation);

    // ---------------------------------------------------------------- helpers

    private static void AssertFailure(Result result, string expectedCode, ErrorType expectedType)
    {
        Assert.True(result.IsFailure, $"Expected failure {expectedCode} but the result succeeded.");
        Assert.Equal(expectedCode, result.Error.Code);
        Assert.Equal(expectedType, result.Error.Type);
    }
}
