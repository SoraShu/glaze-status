using System.Text.Json;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace GlazeStatus.GlazeWM;

// GlazeWM omits deactivated workspaces from the monitor tree. Read just the
// configured names, labels and monitor bindings to keep empty buttons usable.
internal sealed record WorkspaceConfig
{
    public string Name { get; init; } = "";
    public string? DisplayName { get; init; }
    public int? BindToMonitor { get; init; }

    private sealed class Config
    {
        public WorkspaceConfig[]? Workspaces { get; init; }
    }

    public static WorkspaceConfig[] Load()
    {
        var path = Environment.GetEnvironmentVariable("GLAZEWM_CONFIG_PATH");
        if (string.IsNullOrWhiteSpace(path))
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".glzr", "glazewm", "config.yaml");
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > 4 * 1024 * 1024) return [];
            using var reader = new StreamReader(file);
            return Parse(reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or System.Security.SecurityException)
        {
            return [];
        }
    }

    internal static WorkspaceConfig[] Parse(string yaml)
    {
        try
        {
            var parser = new DeserializerBuilder()
                .WithNamingConvention(UnderscoredNamingConvention.Instance)
                .IgnoreUnmatchedProperties().Build();
            return Clean(parser.Deserialize<Config>(yaml)?.Workspaces);
        }
        catch (YamlException) { return []; }
    }

    public static WorkspaceConfig[] FromEvent(JsonElement data)
    {
        if (!data.TryGetProperty("parsedConfig", out var parsed) ||
            !parsed.TryGetProperty("workspaces", out var workspaces)) return [];
        return Clean(workspaces.Deserialize<WorkspaceConfig[]>(new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    }

    private static WorkspaceConfig[] Clean(WorkspaceConfig[]? entries) =>
        (entries ?? []).Where(w => !string.IsNullOrWhiteSpace(w?.Name)).DistinctBy(w => w.Name).ToArray();
}
