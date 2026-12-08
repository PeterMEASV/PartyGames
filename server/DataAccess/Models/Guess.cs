namespace DataAccess.Models;

public sealed class Guess
{
    public required long Id { get; init; }

    public required Guid PlayerId { get; init; }

    /// <summary>Null when the host skipped an absent player rather than wait.</summary>
    public required int? Value { get; init; }

    public required int Points { get; init; }

    public bool Skipped => Value is null;
}
