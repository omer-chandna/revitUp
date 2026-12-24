using System.Text.Json;

namespace RevitUp.Core.Protocol;

public sealed class BridgeConnectionInfo
{
    public const string DefaultHost = "127.0.0.1";
    public const int DefaultPort = 18964;

    public string Host { get; set; } = DefaultHost;
    public int Port { get; set; } = DefaultPort;
    public string Token { get; set; } = string.Empty;
    public string RevitVersion { get; set; } = "2026";
    public int ProcessId { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public static string GetDefaultConfigPath()
    {
        var overridePath = Environment.GetEnvironmentVariable("REVITUP_BRIDGE_FILE");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return overridePath;
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            localAppData = Path.GetTempPath();
        }

        return Path.Combine(localAppData, "RevitUp", "bridge.json");
    }

    public static void Save(BridgeConnectionInfo info, string? path = null)
    {
        var targetPath = path ?? GetDefaultConfigPath();
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(info, BridgeJson.IndentedOptions);
        File.WriteAllText(targetPath, json);
    }

    public static BridgeConnectionInfo? Load(string? path = null)
    {
        var hostEnv = Environment.GetEnvironmentVariable("REVITUP_HOST");
        var portEnv = Environment.GetEnvironmentVariable("REVITUP_PORT");
        var tokenEnv = Environment.GetEnvironmentVariable("REVITUP_TOKEN");

        BridgeConnectionInfo? fileInfo = null;
        var targetPath = path ?? GetDefaultConfigPath();
        if (File.Exists(targetPath))
        {
            var json = File.ReadAllText(targetPath);
            fileInfo = JsonSerializer.Deserialize<BridgeConnectionInfo>(json, BridgeJson.Options);
        }

        if (fileInfo is null && string.IsNullOrWhiteSpace(portEnv) && string.IsNullOrWhiteSpace(tokenEnv))
        {
            return null;
        }

        var info = fileInfo ?? new BridgeConnectionInfo();
        if (!string.IsNullOrWhiteSpace(hostEnv))
        {
            info.Host = hostEnv.Trim();
        }

        if (int.TryParse(portEnv, out var parsedPort) && parsedPort > 0 && parsedPort <= 65535)
        {
            info.Port = parsedPort;
        }

        if (!string.IsNullOrWhiteSpace(tokenEnv))
        {
            info.Token = tokenEnv.Trim();
        }

        return info;
    }
}
