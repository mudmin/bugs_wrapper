using System.Diagnostics;
using System.Net;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace UserSpiceWrapper;

/// <summary>
/// One app window around the site. The main window opens the start URL; popups (target=_blank,
/// window.open) to allowed origins open as another window sharing the same browser profile.
/// Everything else opens in the default browser.
/// </summary>
public sealed class BrowserForm : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly ApiConfig _config;
    private readonly bool _isPopup;
    private CoreWebView2Environment? _env;

    public BrowserForm(ApiConfig config, CoreWebView2Environment? env = null, bool isPopup = false)
    {
        _config = config;
        _env = env;
        _isPopup = isPopup;
        Text = AppInfo.Name;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize = isPopup ? new Size(1000, 760) : new Size(1280, 860);
        StartPosition = isPopup ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
        Controls.Add(_web);
        // Otherwise the form's first show "tabs" into the web view and the page's first link gets focus.
        ActiveControl = _web;
        if (!isPopup)
        {
            RememberWindow();
        }
    }

    public CoreWebView2 Core => _web.CoreWebView2;

    private void RememberWindow()
    {
        var saved = WindowMemory.Load();
        if (saved?.UsableBounds() is Rectangle r)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = r;
            if (saved.Maximized)
            {
                WindowState = FormWindowState.Maximized;
            }
        }
        FormClosing += (_, _) =>
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            new WindowMemory
            {
                X = b.X, Y = b.Y, Width = b.Width, Height = b.Height,
                Maximized = WindowState == FormWindowState.Maximized,
            }.Save();
        };
    }

    /// <summary>Main window: start WebView2 and open the start URL. False (after saying why) if it can't.</summary>
    public async Task<bool> StartAsync()
    {
        try
        {
            await InitAsync();
            Core.Navigate(_config.StartUrl.AbsoluteUri);
            return true;
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (MessageBox.Show(
                    $"{AppInfo.Name} needs the Microsoft Edge WebView2 Runtime, which isn't installed on this PC.\n\nOpen the download page?",
                    AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Error) == DialogResult.Yes)
            {
                OpenExternally("https://developer.microsoft.com/microsoft-edge/webview2/");
            }
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("startup failed", ex);
            MessageBox.Show($"{AppInfo.Name} couldn't start: {ex.Message}", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    public async Task InitAsync()
    {
        // The profile lives in the user's AppData (not next to the exe), so logins persist and the
        // exe can run from anywhere, including read-only folders.
        _env ??= await CoreWebView2Environment.CreateAsync(null, AppInfo.WebView2Folder);
        await _web.EnsureCoreWebView2Async(_env);

        var s = Core.Settings;
        s.UserAgent = $"{s.UserAgent} {AppInfo.UaMarker}/{AppInfo.Version}";
        s.AreHostObjectsAllowed = false; // the bridge is JSON messages only
        s.IsWebMessageEnabled = true;
#if DEBUG
        s.AreDevToolsEnabled = true;
#else
        s.AreDevToolsEnabled = false;
#endif

        Core.NavigationStarting += OnNavigationStarting;
        Core.NavigationCompleted += OnNavigationCompleted;
        Core.NewWindowRequested += OnNewWindowRequested;
        Core.DocumentTitleChanged += (_, _) =>
            Text = string.IsNullOrWhiteSpace(Core.DocumentTitle) ? AppInfo.Name : $"{Core.DocumentTitle} - {AppInfo.Name}";
        Core.WindowCloseRequested += (_, _) => Close();
        Core.ServerCertificateErrorDetected += OnServerCertificateError;

        new Bridge(Core, _config, this).Attach();
        Log.Info($"window ready (popup={_isPopup}) ua={s.UserAgent}");
    }

    /// <summary>
    /// Certificate errors block the page. Debug builds only: allow the self-signed cert a local
    /// test server (https://localhost) usually has.
    /// </summary>
    private void OnServerCertificateError(object? sender, CoreWebView2ServerCertificateErrorDetectedEventArgs e)
    {
        var host = Uri.TryCreate(e.RequestUri, UriKind.Absolute, out var u) ? u.Host : "";
#if DEBUG
        if (u is { IsLoopback: true })
        {
            e.Action = CoreWebView2ServerCertificateErrorAction.AlwaysAllow;
            return;
        }
#endif
        Log.Info($"certificate error {e.ErrorStatus} for {host}; blocked");
        e.Action = CoreWebView2ServerCertificateErrorAction.Cancel;
    }

    /// <summary>
    /// What loads inside the app: the allowed origins, plus what pages make for themselves:
    /// about:blank, data: and blob: URLs (a blob URL carries its maker's origin, which must be allowed).
    /// </summary>
    private bool LoadsInApp(string? uri)
    {
        if (string.IsNullOrEmpty(uri))
        {
            return false;
        }
        if (uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
            uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (uri.StartsWith("blob:", StringComparison.OrdinalIgnoreCase))
        {
            return _config.IsAllowed(uri["blob:".Length..]);
        }
        return _config.IsAllowed(uri);
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (LoadsInApp(e.Uri))
        {
            _latestNavigationId = e.NavigationId;
            if (_errorPagePending)
            {
                _errorPagePending = false;
                _errorPageNavigationId = e.NavigationId;
            }
            return;
        }
        e.Cancel = true;
        OpenExternally(e.Uri);
    }

    private async void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (!LoadsInApp(e.Uri))
        {
            e.Handled = true;
            OpenExternally(e.Uri);
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var popup = new BrowserForm(_config, _env, isPopup: true);
            popup.Show(this);
            await popup.InitAsync();
            e.NewWindow = popup.Core;
        }
        catch (Exception ex)
        {
            Log.Error("popup failed", ex);
            e.Handled = true;
        }
        finally
        {
            deferral.Complete();
        }
    }

    // The newest navigation in this window, and the one that showed our "Can't reach" page.
    private ulong _latestNavigationId;
    private ulong _errorPageNavigationId;
    private bool _errorPagePending;

    /// <summary>
    /// Site unreachable: a plain message with a Retry link. Only for the newest navigation, and never
    /// for the error page itself: a navigation replaced by another also ends "failed", and answering
    /// that with the error page (itself a navigation) would loop.
    /// </summary>
    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            return;
        }
        var replaced = e.NavigationId != _latestNavigationId;
        var ownErrorPage = _errorPageNavigationId != 0 && e.NavigationId == _errorPageNavigationId;
        Log.Info($"navigation failed: {e.WebErrorStatus}{(replaced ? " (replaced)" : "")}{(ownErrorPage ? " (error page)" : "")}");
        if (replaced || ownErrorPage)
        {
            return;
        }
        switch (e.WebErrorStatus)
        {
            case CoreWebView2WebErrorStatus.CannotConnect:
            case CoreWebView2WebErrorStatus.HostNameNotResolved:
            case CoreWebView2WebErrorStatus.Timeout:
            case CoreWebView2WebErrorStatus.Disconnected:
            case CoreWebView2WebErrorStatus.ConnectionReset:
            case CoreWebView2WebErrorStatus.ServerUnreachable:
                var host = WebUtility.HtmlEncode(_config.StartUrl.Host);
                var url = WebUtility.HtmlEncode(_config.StartUrl.AbsoluteUri);
                _errorPagePending = true;
                Core.NavigateToString($$"""
                    <!doctype html><html><head><meta charset="utf-8"><title>Can't reach {{host}}</title>
                    <style>body{font-family:Segoe UI,sans-serif;display:grid;place-items:center;height:90vh;color:#333}
                    a{display:inline-block;margin-top:12px;padding:8px 18px;background:#1c4587;color:#fff;border-radius:6px;text-decoration:none}</style>
                    </head><body><div style="text-align:center"><h2>Can't reach {{host}}</h2>
                    <p>Check this PC's internet connection, then try again.</p><a href="{{url}}">Retry</a></div></body></html>
                    """);
                break;
        }
    }

    private static void OpenExternally(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u) &&
            (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeMailto))
        {
            Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        }
        else
        {
            Log.Info($"blocked navigation to {uri}");
        }
    }
}
