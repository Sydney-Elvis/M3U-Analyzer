using M3UAnalyzer.Analysis.Guides;
using M3UAnalyzer.Analysis.Matching;
using M3UAnalyzer.Domain.Catalog;

namespace M3UAnalyzer.Application.Comparing;

/// <summary>How a comparison is worded, on screen and in the export.</summary>
public static class ComparisonText
{
    public const string Absent = "–";
    public const string Unknown = "?";

    public static string Kind(WorkKind kind) => kind switch
    {
        WorkKind.LocalChannel => "Local channel",
        _ => kind.ToString(),
    };

    public static string Quality(Work? work) => work is null ? string.Empty : work.Quality == VideoQuality.Unknown ? "not stated" : work.Quality.ToString();

    /// <summary>"In all", "Only in Alpha", "Missing from Beta" or "Unsure".</summary>
    public static string Result(Comparison comparison, ComparedRow row)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(row);
        string text;
        if (row.Row.Unsure)
        {
            text = "Unsure";
        }
        else if (row.Present == 1)
        {
            text = $"Only in {Names(side => row.Row.Cells[side] is not null)}";
        }
        else
        {
            var missing = Names(side => comparison.IsMissing(row, side));
            text = missing.Length > 0 ? $"Missing from {missing}" : comparison.Sides.All(side => side.Knows(row.Row.Kind)) ? "In all" : "In all that are known";
            text += row.OtherQuality ? ", other quality" : string.Empty;
        }

        return text + (row.Row.Links.Any(static link => link.Match.Confirmed) ? " (yours)" : string.Empty);

        string Names(Func<int, bool> which) => string.Join(", ", Enumerable.Range(0, comparison.Sides.Count).Where(which).Select(side => comparison.Sides[side].Source.Name));
    }

    /// <summary>Who has the better guide. Empty for rows without a guide result.</summary>
    public static string Guide(Comparison comparison, ComparedRow row)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(row);
        if (row.Guide is not { } guide)
        {
            return string.Empty;
        }

        var best = string.Join(", ", guide.Best.Select(side => comparison.Sides[side].Source.Name));
        return guide.Verdict switch
        {
            GuideVerdict.Better => $"{best} has the better guide",
            GuideVerdict.Equal => "Guides are equal",
            GuideVerdict.Shared => $"Best guides: {best}",
            GuideVerdict.Neither => "None has a guide",
            GuideVerdict.CannotCompare => "Guides cannot be compared",
            _ => string.Empty,
        };
    }

    /// <summary>Why the row is what it is: one sentence per link, without repeating.</summary>
    public static IEnumerable<string> Reasons(Comparison comparison, ComparedRow row)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        ArgumentNullException.ThrowIfNull(row);
        return row.Row.Links.Select(link => $"{comparison.Sides[link.First].Source.Name} and {comparison.Sides[link.Second].Source.Name}: {link.Match.Reason}")
            .Concat(row.Row.Near.Select(link => $"May also be \"{Other(link)?.Name}\" in {comparison.Sides[Foreign(link)].Source.Name}: {link.Match.Reason}"));

        // One end of a near link is in this row; the other is the one worth naming.
        int Foreign(RowLink link) => row.Row.Cells[link.First]?.Key == link.Match.A?.Key ? link.Second : link.First;
        Work? Other(RowLink link) => Foreign(link) == link.Second ? link.Match.B : link.Match.A;
    }
}
