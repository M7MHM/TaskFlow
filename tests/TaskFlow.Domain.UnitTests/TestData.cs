namespace TaskFlow.Domain.UnitTests;

/// <summary>Fixed inputs so every test is deterministic (no DateTime.UtcNow, no random creators).</summary>
internal static class TestData
{
    public static readonly DateTime UtcNow = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public static readonly DateTime Later = UtcNow.AddHours(3);

    public static readonly Guid UserId = new("0190a7c2-0000-7000-8000-000000000001");

    public static readonly Guid TenantA = new("0190a7c2-0000-7000-8000-00000000000a");

    public static readonly Guid TenantB = new("0190a7c2-0000-7000-8000-00000000000b");

    /// <summary>An id no task in any test ever gets.</summary>
    public static readonly Guid UnknownId = new("0190a7c2-0000-7000-8000-0000000000ff");

    /// <summary>A string of exactly <paramref name="length"/> characters.</summary>
    public static string OfLength(int length, char c = 'a') => new(c, length);
}
