namespace RuleBreaker.Core.Leaderboards;

using System.Text.Json;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

public sealed record SubmissionResult(bool Submitted, bool Queued);

/// <summary>
/// Failure-tolerant leaderboard client with offline queue/retry
/// (plan §6 Phase 12: offline play is never blocked).
/// </summary>
public sealed class LeaderboardClient
{
    private readonly ILeaderboardBackend _backend;
    private readonly string? _queueFilePath;
    private readonly List<LeaderboardSubmission> _pending = [];

    public LeaderboardClient(ILeaderboardBackend backend, string? queueFilePath = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _queueFilePath = queueFilePath;
        LoadQueue();
    }

    public int PendingCount => _pending.Count;

    public async Task<SubmissionResult> SubmitRunAsync(
        string playerId,
        string playerName,
        GameMode mode,
        Difficulty difficulty,
        int score,
        int turnsSurvived,
        int maxCombo,
        CancellationToken cancellationToken = default)
    {
        var digest = RunDigest.Compute(mode, difficulty, score, turnsSurvived, maxCombo);
        var submission = new LeaderboardSubmission(
            playerId,
            playerName,
            new LeaderboardBoardId(mode, difficulty),
            score,
            digest,
            DateTimeOffset.UtcNow);

        try
        {
            if (await _backend.SubmitAsync(submission, cancellationToken).ConfigureAwait(false))
                return new SubmissionResult(Submitted: true, Queued: false);
        }
        catch
        {
            // Offline or transient backend error — queue for retry without blocking gameplay.
        }

        _pending.Add(submission);
        SaveQueue();
        return new SubmissionResult(Submitted: false, Queued: true);
    }

    public async Task<int> FlushPendingAsync(CancellationToken cancellationToken = default)
    {
        var flushed = 0;
        for (var i = 0; i < _pending.Count;)
        {
            try
            {
                if (await _backend.SubmitAsync(_pending[i], cancellationToken).ConfigureAwait(false))
                {
                    _pending.RemoveAt(i);
                    flushed++;
                    continue;
                }
            }
            catch
            {
                break; // still offline
            }

            i++;
        }

        if (flushed > 0) SaveQueue();
        return flushed;
    }

    public async Task<IReadOnlyList<LeaderboardEntry>> FetchTopAsync(
        GameMode mode,
        Difficulty difficulty,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _backend.FetchTopAsync(new LeaderboardBoardId(mode, difficulty), limit, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            return Array.Empty<LeaderboardEntry>();
        }
    }

    private void LoadQueue()
    {
        if (string.IsNullOrWhiteSpace(_queueFilePath) || !File.Exists(_queueFilePath))
            return;

        try
        {
            var json = File.ReadAllText(_queueFilePath);
            var loaded = JsonSerializer.Deserialize<List<LeaderboardSubmission>>(json, JsonLoader.Options);
            if (loaded is not null) _pending.AddRange(loaded);
        }
        catch
        {
            // Ignore malformed queue cache
        }
    }

    private void SaveQueue()
    {
        if (string.IsNullOrWhiteSpace(_queueFilePath)) return;

        var dir = Path.GetDirectoryName(_queueFilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(_queueFilePath, JsonSerializer.Serialize(_pending, JsonLoader.Options));
    }
}

/// <summary>
/// Deterministic in-memory leaderboard backend verifying <see cref="RunDigest"/>
/// and maintaining strict per-tier isolation (principle 33).
/// </summary>
public sealed class InMemoryLeaderboardBackend : ILeaderboardBackend
{
    private readonly Dictionary<string, Dictionary<string, LeaderboardSubmission>> _boards =
        new(StringComparer.OrdinalIgnoreCase);

    public bool IsOnline { get; set; } = true;

    public Task<bool> SubmitAsync(LeaderboardSubmission submission, CancellationToken cancellationToken = default)
    {
        if (!IsOnline) return Task.FromResult(false);
        if (!submission.Digest.IsValid()
            || submission.Digest.Score != submission.Score
            || submission.Digest.Mode != submission.Board.Mode
            || submission.Digest.Difficulty != submission.Board.Difficulty)
            return Task.FromResult(false);

        if (!_boards.TryGetValue(submission.Board.Key, out var players))
        {
            players = new Dictionary<string, LeaderboardSubmission>(StringComparer.OrdinalIgnoreCase);
            _boards[submission.Board.Key] = players;
        }

        if (!players.TryGetValue(submission.PlayerId, out var existing) || submission.Score > existing.Score)
            players[submission.PlayerId] = submission;

        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<LeaderboardEntry>> FetchTopAsync(
        LeaderboardBoardId board,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        if (!IsOnline || !_boards.TryGetValue(board.Key, out var players))
            return Task.FromResult<IReadOnlyList<LeaderboardEntry>>(Array.Empty<LeaderboardEntry>());

        var ranked = players.Values
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.SubmittedAtUtc)
            .Take(limit)
            .Select((s, idx) => new LeaderboardEntry(idx + 1, s.PlayerId, s.PlayerName, s.Score, s.Board.Difficulty))
            .ToList();

        return Task.FromResult<IReadOnlyList<LeaderboardEntry>>(ranked);
    }
}

/// <summary>
/// JSON file-backed <see cref="ILeaderboardBackend"/> validating
/// <see cref="RunDigest"/> and preserving per-tier rankings across launches.
/// </summary>
public sealed class FileLeaderboardBackend : ILeaderboardBackend
{
    private readonly string _filePath;
    private readonly InMemoryLeaderboardBackend _inner = new();

    public FileLeaderboardBackend(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Leaderboard file path must not be empty.", nameof(filePath));

        _filePath = filePath;
        Load();
    }

    public async Task<bool> SubmitAsync(LeaderboardSubmission submission, CancellationToken cancellationToken = default)
    {
        var accepted = await _inner.SubmitAsync(submission, cancellationToken).ConfigureAwait(false);
        if (accepted) Save();
        return accepted;
    }

    public Task<IReadOnlyList<LeaderboardEntry>> FetchTopAsync(
        LeaderboardBoardId board,
        int limit = 20,
        CancellationToken cancellationToken = default) =>
        _inner.FetchTopAsync(board, limit, cancellationToken);

    private void Load()
    {
        if (!File.Exists(_filePath)) return;

        try
        {
            var json = File.ReadAllText(_filePath);
            var list = JsonSerializer.Deserialize<List<LeaderboardSubmission>>(json, JsonLoader.Options);
            if (list is null) return;

            foreach (var sub in list)
                _inner.SubmitAsync(sub).GetAwaiter().GetResult();
        }
        catch
        {
            // Ignore malformed cache file
        }
    }

    private void Save()
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var all = new List<LeaderboardSubmission>();
        foreach (var mode in ModeRules.All)
        {
            foreach (var diff in ModeRules.AllowedDifficulties(mode))
            {
                var board = new LeaderboardBoardId(mode, diff);
                var entries = _inner.FetchTopAsync(board, 100).GetAwaiter().GetResult();
                foreach (var entry in entries)
                {
                    var digest = RunDigest.Compute(mode, diff, entry.Score, 0, 0);
                    all.Add(new LeaderboardSubmission(entry.PlayerId, entry.PlayerName, board, entry.Score, digest, DateTimeOffset.UtcNow));
                }
            }
        }

        File.WriteAllText(_filePath, JsonSerializer.Serialize(all, JsonLoader.Options));
    }
}
