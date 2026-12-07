namespace RuleBreaker.Core.Tests.Leaderboards;

using RuleBreaker.Core.Leaderboards;
using RuleBreaker.Core.Model;
using Xunit;

public class LeaderboardTests
{
    [Fact]
    public async Task TwoClients_SeeIdenticalPerTierRankings_AndTiersNeverMix()
    {
        var backend = new InMemoryLeaderboardBackend();
        var clientA = new LeaderboardClient(backend);
        var clientB = new LeaderboardClient(backend);

        await clientA.SubmitRunAsync("p1", "Alice", GameMode.Endless, Difficulty.Medium, 2500, 30, 12);
        await clientB.SubmitRunAsync("p2", "Bob", GameMode.Endless, Difficulty.Medium, 4000, 45, 20);
        await clientA.SubmitRunAsync("p3", "Cara", GameMode.Endless, Difficulty.Hard, 9999, 60, 25);

        var mediumA = await clientA.FetchTopAsync(GameMode.Endless, Difficulty.Medium);
        var mediumB = await clientB.FetchTopAsync(GameMode.Endless, Difficulty.Medium);
        var hardA = await clientA.FetchTopAsync(GameMode.Endless, Difficulty.Hard);

        Assert.Equal(2, mediumA.Count);
        Assert.Equal(mediumA, mediumB);
        Assert.Equal("Bob", mediumA[0].PlayerName);
        Assert.Equal(1, mediumA[0].Rank);

        // Principle 33: Hard tier never leaks into Medium.
        Assert.Single(hardA);
        Assert.Equal("Cara", hardA[0].PlayerName);
    }

    [Fact]
    public async Task OfflineSubmissions_QueueWithoutBlocking_AndFlushOnReconnect()
    {
        var queuePath = Path.Combine(Path.GetTempPath(), $"rb_lb_{Guid.NewGuid():N}.json");
        try
        {
            var backend = new InMemoryLeaderboardBackend { IsOnline = false };
            var client = new LeaderboardClient(backend, queuePath);

            var res = await client.SubmitRunAsync("p1", "Alice", GameMode.Chaos, Difficulty.Nightmare, 3200, 22, 10);
            Assert.False(res.Submitted);
            Assert.True(res.Queued);
            Assert.Equal(1, client.PendingCount);

            // Reconnect in a fresh client instance loading the persisted queue
            backend.IsOnline = true;
            var reconnected = new LeaderboardClient(backend, queuePath);
            Assert.Equal(1, reconnected.PendingCount);

            var flushed = await reconnected.FlushPendingAsync();
            Assert.Equal(1, flushed);
            Assert.Equal(0, reconnected.PendingCount);

            var top = await reconnected.FetchTopAsync(GameMode.Chaos, Difficulty.Nightmare);
            Assert.Single(top);
            Assert.Equal(3200, top[0].Score);
        }
        finally
        {
            if (File.Exists(queuePath)) File.Delete(queuePath);
        }
    }

    [Fact]
    public async Task RunDigest_RejectsTamperedScore()
    {
        var backend = new InMemoryLeaderboardBackend();
        var digest = RunDigest.Compute(GameMode.Classic, Difficulty.Easy, 1000, 10, 5);
        var tampered = new LeaderboardSubmission(
            "p1", "Cheater", new LeaderboardBoardId(GameMode.Classic, Difficulty.Easy), 999999, digest, DateTimeOffset.UtcNow);

        var accepted = await backend.SubmitAsync(tampered);
        Assert.False(accepted);
    }
}
