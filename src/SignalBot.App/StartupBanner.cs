using System.Reflection;
using System.Security.Cryptography;

namespace SignalBot.App;

/// <summary>
/// App-host-only startup stamp. This is one of the whitelisted UtcNow spots
/// (11 §3 / Global Constraints) — it is diagnostic, never read by signal logic.
/// </summary>
public static class StartupBanner
{
    public static string Version =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString()
        ?? Assembly.GetExecutingAssembly()
               .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "0.0.0";

    /// <summary>Short, stable hash prefix over the raw config bytes (e.g. appsettings + thresholds + instruments).</summary>
    public static string ComputeConfigHash(byte[] configBytes)
    {
        var sha = SHA256.HashData(configBytes);
        return Convert.ToHexString(sha)[..12].ToLowerInvariant();
    }

    /// <summary>Reads the given config files, concatenates their bytes, returns the hash.</summary>
    public static string ComputeConfigHash(IEnumerable<string> configFilePaths)
    {
        using var ms = new MemoryStream();
        foreach (var path in configFilePaths.Where(File.Exists).OrderBy(p => p, StringComparer.Ordinal))
            ms.Write(File.ReadAllBytes(path));
        return ComputeConfigHash(ms.ToArray());
    }

    public static void Log(Serilog.ILogger log, IEnumerable<string> configFilePaths)
    {
        // Whitelisted wall-clock read: startup diagnostics only.
        log.Information("Starting SignalBot v{Version} configHash={ConfigHash} at {StartedUtc:o}",
            Version, ComputeConfigHash(configFilePaths), DateTime.UtcNow);
        log.Information("Advisory only. Manual confirmation required before acting on any signal.");
    }
}
