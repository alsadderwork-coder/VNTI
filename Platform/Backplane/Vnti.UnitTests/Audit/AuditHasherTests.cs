using Vnti.Core.Domain.Common;
using Vnti.Core.Domain.Constants;
using Vnti.Core.Services.Audit;

namespace Vnti.UnitTests.Audit;

public sealed class AuditHasherTests
{
    private static readonly Guid Id = Guid.Parse("01930000-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset At = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly AuditEntry Entry = new("officer-1", "case.read", AuditOutcomes.Succeeded, "JM");

    [Fact]
    public void Same_input_gives_same_hash()
    {
        Assert.Equal(
            AuditHasher.Compute(Id, 1, At, Entry, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At, Entry, AuditHasher.GenesisHash));
    }

    [Fact]
    public void Every_field_and_the_previous_hash_change_the_hash()
    {
        var baseline = AuditHasher.Compute(Id, 1, At, Entry, AuditHasher.GenesisHash);
        string[] variants =
        [
            AuditHasher.Compute(Guid.CreateVersion7(), 1, At, Entry, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 2, At, Entry, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At.AddTicks(10), Entry, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At, Entry with { CountryCode = "TT" }, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At, Entry with { Reason = "x" }, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At, Entry, new string('1', 64)),
        ];
        Assert.All(variants, v => Assert.NotEqual(baseline, v));
    }

    [Fact]
    public void Null_and_empty_are_distinct_and_field_boundaries_are_unambiguous()
    {
        Assert.NotEqual(
            AuditHasher.Compute(Id, 1, At, Entry with { Reason = null }, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At, Entry with { Reason = string.Empty }, AuditHasher.GenesisHash));
        Assert.NotEqual(
            AuditHasher.Compute(Id, 1, At, Entry with { TargetType = "ab", TargetId = "c" }, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, At, Entry with { TargetType = "a", TargetId = "bc" }, AuditHasher.GenesisHash));
    }

    [Fact]
    public void Times_are_truncated_to_postgres_microseconds()
    {
        var withTicks = At.AddTicks(7);
        Assert.Equal(At, AuditHasher.Normalise(withTicks));
        Assert.Equal(
            AuditHasher.Compute(Id, 1, At, Entry, AuditHasher.GenesisHash),
            AuditHasher.Compute(Id, 1, withTicks, Entry, AuditHasher.GenesisHash));
    }
}
