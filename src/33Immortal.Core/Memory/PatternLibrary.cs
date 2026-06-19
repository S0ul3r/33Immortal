using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Immortal33.Core.Memory;

public sealed class PatternEntry
{
    [JsonPropertyName("status")] public string Status { get; set; } = "unknown";
    [JsonPropertyName("aob")] public string Aob { get; set; } = "";
    [JsonPropertyName("fileOffset")] public string? FileOffset { get; set; }
    [JsonPropertyName("overwriteBytes")] public int OverwriteBytes { get; set; }
    [JsonPropertyName("returnOffset")] public int ReturnOffset { get; set; }
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("altAobs")] public List<string>? AltAobs { get; set; }
    [JsonPropertyName("allowedRcx")] public List<long>? AllowedRcx { get; set; }
    [JsonPropertyName("hookAobs")] public List<string>? HookAobs { get; set; }

    [JsonIgnore] public bool IsPresent => string.Equals(Status, "present", StringComparison.OrdinalIgnoreCase);

    public IEnumerable<string> AllSignatures()
    {
        if (HookAobs is { Count: > 0 })
        {
            foreach (string aob in HookAobs)
            {
                if (!string.IsNullOrWhiteSpace(aob))
                    yield return aob;
            }
            yield break;
        }

        if (!string.IsNullOrWhiteSpace(Aob))
            yield return Aob;
        if (AltAobs is null)
            yield break;
        foreach (string alt in AltAobs)
        {
            if (!string.IsNullOrWhiteSpace(alt))
                yield return alt;
        }
    }
}

public sealed class PatternSet
{
    [JsonPropertyName("version")] public string Version { get; set; } = "unknown";
    [JsonPropertyName("module")] public string Module { get; set; } = GameProcess.ModuleName;
    [JsonPropertyName("executable")] public string Executable { get; set; } = GameProcess.DefaultProcessName + ".exe";
    [JsonPropertyName("patterns")] public Dictionary<string, PatternEntry> Patterns { get; set; } = new();

    public PatternEntry Get(string key)
    {
        if (!Patterns.TryGetValue(key, out PatternEntry? entry))
            throw new KeyNotFoundException($"Pattern '{key}' is not defined in pattern set '{Version}'.");
        return entry;
    }
}

/// <summary>Loads the versioned AOB pattern definitions shipped next to the trainer.</summary>
public static class PatternLibrary
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    public static PatternSet Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Pattern file not found: {path}");

        string json = File.ReadAllText(path);
        PatternSet? set = JsonSerializer.Deserialize<PatternSet>(json, Options);
        return set ?? throw new InvalidDataException($"Could not parse pattern file: {path}");
    }

    /// <summary>Resolves the pattern file shipped under patterns/ next to the executable.</summary>
    public static PatternSet LoadDefault(string version = "steam_1.0")
    {
        string baseDir = AppContext.BaseDirectory;
        string path = Path.Combine(baseDir, "patterns", version + ".json");
        return Load(path);
    }
}
