namespace RuleBreaker.Core.Leaderboards;

using System.Security.Cryptography;
using System.Text;
using RuleBreaker.Core.Model;

/// <summary>
/// Identifies one global leaderboard: per mode × per difficulty tier
/// (GDD principle 33: no cross-tier comparisons).
/// </summary>
public readonly record struct LeaderboardBoardId(GameMode Mode, Difficulty Difficulty)
{
    public string Key => $"{Mode}_{Difficulty}".ToLowerInvariant();
}

/// <summary>
/// Lightweight deterministic digest of a completed run for basic server-side
/// sanity checks (plan §6 Phase 12).
/// </summary>
public sealed record RunDigest(
    GameMode Mode,
    Difficulty Difficulty,
    int Score,
    int TurnsSurvived,
    int MaxCombo,
    string HashHex)
{
    public static RunDigest Compute(
        GameMode mode,
        Difficulty difficulty,
        int score,
        int turnsSurvived,
        int maxCombo)
    {
        if (score < 0) throw new ArgumentOutOfRangeException(nameof(score));
        if (turnsSurvived < 0) throw new ArgumentOutOfRangeException(nameof(turnsSurvived));
        if (maxCombo < 0) throw new ArgumentOutOfRangeException(nameof(maxCombo));

        var payload = $"{mode}|{difficulty}|{score}|{turnsSurvived}|{maxCombo}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        var hex = Convert.ToHexString(bytes).ToLowerInvariant();
        return new RunDigest(mode, difficulty, score, turnsSurvived, maxCombo, hex);
    }

    public bool IsValid()
    {
        if (Score < 0 || TurnsSurvived < 0 || MaxCombo < 0) return false;
        var expected = Compute(Mode, Difficulty, Score, TurnsSurvived, MaxCombo);
        return string.Equals(HashHex, expected.HashHex, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record LeaderboardSubmission(
    string PlayerId,
    string PlayerName,
    LeaderboardBoardId Board,
    int Score,
    RunDigest Digest,
    DateTimeOffset SubmittedAtUtc);

public sealed record LeaderboardEntry(
    int Rank,
    string PlayerId,
    string PlayerName,
    int Score,
    Difficulty Difficulty);

public interface ILeaderboardBackend
{
    Task<bool> SubmitAsync(LeaderboardSubmission submission, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaderboardEntry>> FetchTopAsync(
        LeaderboardBoardId board,
        int limit = 20,
        CancellationToken cancellationToken = default);
}
