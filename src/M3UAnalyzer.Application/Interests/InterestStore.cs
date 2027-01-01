using System.Text.Json;
using M3UAnalyzer.Analysis.Interests;

namespace M3UAnalyzer.Application.Interests;

/// <summary>Keeps what the person is interested in, in a small file beside the database.</summary>
public sealed class InterestStore
{
    private const int Version = 1;

    private readonly string _file;
    private readonly List<string> _notKnown = [];
    private PickSet? _current;
    private bool _isDamaged;

    public InterestStore(AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _file = Path.Combine(paths.DataDirectory, "interests.json");
    }

    /// <summary>Raised after the picks changed and were saved.</summary>
    public event EventHandler? Changed;

    public PickSet Current => _current ??= Load();

    /// <summary>Null when all is well.</summary>
    public string? Problem
    {
        get
        {
            _ = Current;
            return _isDamaged ? "Your interests could not be read, so none are used. Choose them again." : null;
        }
    }

    public void Save(PickSet picks)
    {
        ArgumentNullException.ThrowIfNull(picks);
        _ = Current;
        if (_isDamaged && File.Exists(_file))
        {
            File.Move(_file, _file + ".damaged", overwrite: true);
        }

        // First a new file, then replace: a crash in between leaves the old picks.
        var draft = _file + ".new";
        File.WriteAllText(draft, JsonSerializer.Serialize(new Stored(Version, [.. picks.Picks.Select(static pick => pick.ToString()), .. _notKnown])));
        File.Move(draft, _file, overwrite: true);
        _isDamaged = false;
        _current = picks;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private PickSet Load()
    {
        try
        {
            if (!File.Exists(_file))
            {
                return PickSet.Empty;
            }

            var picks = new List<Pick>();
            foreach (var text in JsonSerializer.Deserialize<Stored>(File.ReadAllText(_file))?.Picks ?? throw new JsonException())
            {
                if (Pick.Parse(text ?? string.Empty) is { } pick)
                {
                    picks.Add(pick);
                }
                else if (text is not null)
                {
                    // Perhaps from a newer version. Keep it for that one.
                    _notKnown.Add(text);
                }
            }

            return new PickSet(picks);
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            _isDamaged = true;
            return PickSet.Empty;
        }
    }

    private sealed record Stored(int Version, IReadOnlyList<string?>? Picks);
}
