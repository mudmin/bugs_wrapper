using System.Reflection;

namespace UserSpiceWrapper;

public static class AppInfo
{
    public const string Name = "UserSpice Wrapper";

    /// <summary>
    /// Added to the end of the browser's user-agent as "UserSpiceWrapper/&lt;version&gt;", so the site can
    /// tell on every request that it's running inside the app (site/wrapper_mode.php).
    /// </summary>
    public const string UaMarker = "UserSpiceWrapper";

    public static string Version { get; } =
        (typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0")
        .Split('+')[0];

    /// <summary>Per-user data: %LOCALAPPDATA%\UserSpice Wrapper\ (browser profile, logs, window position).</summary>
    public static string DataRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);

    public static string WebView2Folder => Path.Combine(DataRoot, "WebView2");
    public static string LogFolder => Path.Combine(DataRoot, "logs");
}

/// <summary>Plain daily log file.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERROR", ex == null ? message : $"{message}: {ex.GetType().Name}: {ex.Message}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppInfo.LogFolder);
                File.AppendAllText(Path.Combine(AppInfo.LogFolder, $"wrapper-{DateTime.Now:yyyyMMdd}.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never break the app.
        }
    }
}
