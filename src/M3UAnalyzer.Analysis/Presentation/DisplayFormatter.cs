using System.Globalization;
using M3UAnalyzer.Domain.Imports;
using M3UAnalyzer.Domain.Security;

namespace M3UAnalyzer.Analysis.Presentation;

public enum MetricKind
{
    Value,
    Zero,
    NotRequested,
    NotSupported,
    Failed,
    Unknown,
}

public sealed record MetricDisplay(string Text, MetricKind Kind, string? Detail);

public static class DisplayFormatter
{
    public static MetricDisplay Section(SectionStatus? status, int itemCount, string? error)
    {
        return status switch
        {
            null => new MetricDisplay("Unknown", MetricKind.Unknown, "No result was recorded for this section."),
            SectionStatus.Ok when itemCount == 0 => new MetricDisplay("0", MetricKind.Zero, "Imported; the source has none."),
            SectionStatus.Ok => new MetricDisplay(Count(itemCount), MetricKind.Value, null),
            SectionStatus.NotRequested => new MetricDisplay("Not imported", MetricKind.NotRequested, "Not requested for this source."),
            SectionStatus.NotSupported => new MetricDisplay("Not available", MetricKind.NotSupported, "This source type cannot provide it."),
            SectionStatus.Failed => new MetricDisplay("Failed", MetricKind.Failed, TextRedactor.Redact(error) ?? "No details."),
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unrecognized section status."),
        };
    }

    public static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    public static string Percent(long numerator, long denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegative(denominator);

        if (denominator == 0)
        {
            return "n/a";
        }

        return (100.0 * numerator / denominator).ToString("0.0", CultureInfo.InvariantCulture) + "%";
    }

    public static string Age(DateTime utc, DateTime nowUtc)
    {
        var age = nowUtc - utc;

        if (age < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (age < TimeSpan.FromHours(1))
        {
            return $"{(long)age.TotalMinutes} min ago";
        }

        if (age < TimeSpan.FromHours(48))
        {
            return $"{(long)age.TotalHours} h ago";
        }

        return $"{(long)age.TotalDays} days ago";
    }
}
