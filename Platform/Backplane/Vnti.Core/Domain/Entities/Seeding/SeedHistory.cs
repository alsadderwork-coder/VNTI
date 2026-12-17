namespace Vnti.Core.Domain.Entities;

/// <summary>
/// One seed file part applied to this store (ADR-050, after AMAN's seed history): the file name, which part of it, and
/// the checksum of the content applied. A file that changes after it was applied is reported, never applied again.
/// </summary>
public class SeedHistory
{
    public virtual Guid Id { get; protected set; }
    public virtual string FileName { get; protected set; } = string.Empty;
    public virtual string Part { get; protected set; } = string.Empty;
    public virtual string Checksum { get; protected set; } = string.Empty;
    public virtual DateTimeOffset AppliedAt { get; protected set; }
    public virtual string AppliedBy { get; protected set; } = string.Empty;

    protected SeedHistory()
    {
    }

    public static SeedHistory Create(Guid id, string fileName, string part, string checksum, string appliedBy, DateTimeOffset now) => new()
    {
        Id = id,
        FileName = fileName,
        Part = part,
        Checksum = checksum,
        AppliedBy = appliedBy,
        AppliedAt = now,
    };
}
