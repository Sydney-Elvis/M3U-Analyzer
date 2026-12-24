namespace M3UAnalyzer.Domain.Sources;

/// <summary>Invalid source input. The message is safe to show and never contains the rejected value.</summary>
public sealed class SourceValidationException(string message) : Exception(message);
