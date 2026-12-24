namespace M3UAnalyzer.Domain.Sources;

/// <summary>What is remembered about a source between runs. Contains no login and no usable address.</summary>
public sealed record SourceSummary(string Id, string Name, SourceKind Kind, string DisplayLocation, DateTime CreatedUtc, string? CurrentSnapshotId);
