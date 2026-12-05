namespace RuleBreaker.Core.Persistence;

using RuleBreaker.Core.Content;
using RuleBreaker.Core.Systems;

/// <summary>
/// Atomic profile persistence with backup-based corruption recovery
/// (plan §6 Phase 11: save survives forced kill).
/// </summary>
public sealed class ProfileStore
{
    public ProfileStore(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("Profile file path must not be empty.", nameof(filePath));

        FilePath = filePath;
        BackupPath = filePath + ".bak";
    }

    public string FilePath { get; }
    public string BackupPath { get; }

    public void Save(PlayerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = FilePath + ".tmp";
        var json = profile.ToJson();
        File.WriteAllText(tempPath, json);

        if (File.Exists(FilePath))
            File.Replace(tempPath, FilePath, BackupPath, ignoreMetadataErrors: true);
        else
            File.Move(tempPath, FilePath);
    }

    /// <summary>
    /// Load profile from disk, falling back to <see cref="BackupPath"/> if the
    /// primary file is missing or corrupted, or returning a fresh profile.
    /// </summary>
    public PlayerProfile LoadOrCreate(out bool recoveredFromBackup)
    {
        recoveredFromBackup = false;

        if (TryRead(FilePath, out var primary))
            return primary!;

        if (TryRead(BackupPath, out var backup))
        {
            recoveredFromBackup = true;
            return backup!;
        }

        return new PlayerProfile();
    }

    private static bool TryRead(string path, out PlayerProfile? profile)
    {
        profile = null;
        if (!File.Exists(path)) return false;

        try
        {
            var json = File.ReadAllText(path);
            profile = PlayerProfile.FromJson(json);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RuleContentException)
        {
            return false;
        }
    }
}
