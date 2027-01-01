namespace M3UAnalyzer.Analysis.Matching;

/// <summary>
/// A channel's key holds its country, so reading countries better changes keys. This finds the channel a saved
/// answer was about by the key it had before.
/// </summary>
public static class SavedAnswers
{
    /// <summary>
    /// The same answers in the same order, with today's keys. An answer stays as it is when its channel is gone, when
    /// several channels had its key, or when another answer about the same two channels goes first.
    /// </summary>
    public static IReadOnlyList<MatchDecision> Translate(IReadOnlyList<Work> a, IReadOnlyList<Work> b, IReadOnlyList<MatchDecision> answers)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(answers);
        if (answers.Count == 0)
        {
            return answers;
        }

        var (ofA, ofB) = (Keys(a), Keys(b));
        var translated = answers.Select(answer => answer with { KeyA = Today(ofA, answer.KeyA), KeyB = Today(ofB, answer.KeyB) }).ToList();
        var given = answers.Select(static answer => (answer.KeyA, answer.KeyB)).ToHashSet();
        var result = new List<MatchDecision>(answers.Count);
        for (var i = 0; i < answers.Count; i++)
        {
            var answer = translated[i];
            var changed = answer != answers[i];
            // An answer given about today's keys is newer. Two old ones that disagree say nothing.
            var unusable = changed && (given.Contains((answer.KeyA, answer.KeyB))
                || translated.Any(other => other.KeyA == answer.KeyA && other.KeyB == answer.KeyB && other.Confirmed != answer.Confirmed));
            result.Add(unusable ? answers[i] : answer);
        }

        return result;
    }

    private static string Today(Dictionary<string, string?> keys, string key) => keys.GetValueOrDefault(key) ?? key;

    /// <summary>Every key, today's and former, with today's key. Null when several works had it.</summary>
    private static Dictionary<string, string?> Keys(IReadOnlyList<Work> works)
    {
        var keys = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var work in works)
        {
            foreach (var former in work.FormerKeys)
            {
                keys[former] = keys.ContainsKey(former) ? null : work.Key;
            }
        }

        foreach (var work in works)
        {
            keys[work.Key] = work.Key;
        }

        return keys;
    }
}
