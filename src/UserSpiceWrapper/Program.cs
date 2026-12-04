namespace UserSpiceWrapper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) => Log.Error("unhandled UI exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("unhandled exception", e.ExceptionObject as Exception);
        Log.Info($"{AppInfo.Name} {AppInfo.Version} starting");

        ApiConfig config;
        try
        {
            config = ApiConfig.Load();
        }
        catch (Exception ex) when (ex is ApiConfigException or IOException or UnauthorizedAccessException)
        {
            Log.Error("startup: " + ex.Message);
            MessageBox.Show(ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Log.Info($"startup: {config.StartUrl} (from {config.Source}); in-app origins: {string.Join(", ", config.AllowedOrigins)}");

        using var main = new BrowserForm(config);
        main.Shown += async (_, _) =>
        {
            if (!await main.StartAsync())
            {
                main.Close();
            }
        };
        Application.Run(main);
        Notifier.Dispose();
    }
}
