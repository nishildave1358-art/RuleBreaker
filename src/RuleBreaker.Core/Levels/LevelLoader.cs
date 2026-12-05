namespace RuleBreaker.Core.Levels;

using System.Text.Json;
using RuleBreaker.Core.Content;

/// <summary>
/// Loads hand-crafted <see cref="LevelScript"/> JSON files using the shared
/// strict JSON options.
/// </summary>
public static class LevelLoader
{
    public static bool TryLoadFile(
        string path,
        out LevelScript? level,
        out IReadOnlyList<string> errors)
    {
        level = null;
        errors = Array.Empty<string>();

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors = new[] { $"Could not read '{path}': {ex.Message}" };
            return false;
        }

        if (!JsonLoader.TryLoad<LevelScript>(json, out var parsed, out var loadErrors))
        {
            errors = loadErrors.Select(e => $"'{path}': {e}").ToArray();
            return false;
        }

        level = parsed;
        return true;
    }

    public static IReadOnlyList<LevelScript> LoadAll(
        IEnumerable<string> paths,
        out IReadOnlyList<string> errors)
    {
        var all = new List<LevelScript>();
        var problems = new List<string>();

        foreach (var path in paths)
        {
            if (!TryLoadFile(path, out var level, out var fileErrors))
            {
                problems.AddRange(fileErrors);
                continue;
            }

            all.Add(level!);
        }

        errors = problems;
        return all;
    }
}
