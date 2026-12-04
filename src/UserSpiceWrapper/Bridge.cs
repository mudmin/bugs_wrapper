using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;

namespace UserSpiceWrapper;

/// <summary>
/// The page &lt;-&gt; app bridge: JSON over WebView2's postMessage, no host objects.
///
///   page -> app   { v: 1, id: "r1", type: "notify", args: { ... } }
///   app  -> page  { v: 1, id: "r1", ok: true,  result: { ... } }
///                 { v: 1, id: "r1", ok: false, error: { code, message } }
///
/// Only top-level documents from the allowed origins are answered. The page never gets a file
/// path from the app or hands one to it. See README.md for the calls.
/// </summary>
public sealed class Bridge(CoreWebView2 core, ApiConfig config, Form owner)
{
    public const int ContractVersion = 1;
    private const int MaxSaveBytes = 20 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public void Attach() => core.WebMessageReceived += OnMessage;

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // CoreWebView2.WebMessageReceived only fires for the top-level document; iframes never reach us.
        if (!config.IsAllowed(e.Source))
        {
            Log.Info($"bridge: dropped message from {Origin.Of(e.Source) ?? "(non-http)"}");
            return;
        }

        string? id = null;
        try
        {
            var msg = JsonNode.Parse(e.WebMessageAsJson) as JsonObject;
            if (msg == null || (int?)msg["v"] != ContractVersion)
            {
                return; // not ours, or a version we don't speak
            }
            id = (string?)msg["id"];
            var type = (string?)msg["type"];
            var args = msg["args"] as JsonObject ?? new JsonObject();
            if (string.IsNullOrEmpty(id) || id.Length > 64 || string.IsNullOrEmpty(type))
            {
                return;
            }

            switch (type)
            {
                case "status":
                    Reply(id, new
                    {
                        app = AppInfo.Name,
                        version = AppInfo.Version,
                        bridge = ContractVersion,
                        features = new { notify = true, saveFile = true, print = true },
                    });
                    break;

                case "notify":
                    Notifier.Show(Text(args, "title", 64) ?? AppInfo.Name,
                        Text(args, "message", 256) ?? throw new BridgeException("bad_args", "notify needs a message."));
                    Reply(id, new { shown = true });
                    break;

                case "saveFile":
                    Reply(id, SaveFile(args));
                    break;

                case "print":
                    Reply(id, await PrintAsync(args));
                    break;

                default:
                    Fail(id, "unknown_type", $"This app doesn't know \"{type}\".");
                    break;
            }
        }
        catch (BridgeException ex)
        {
            Fail(id, ex.Code, ex.Message);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            Fail(id, "bad_args", "The request wasn't in the expected form.");
        }
        catch (Exception ex)
        {
            Log.Error("bridge failed", ex);
            Fail(id, "internal", "Something went wrong in the app.");
        }
    }

    /// <summary>
    /// args: { name, text } or { name, base64 }. Asks the user where to save it (the suggested name is
    /// all the page controls). Result: { saved, fileName } with the file name only, never the folder.
    /// </summary>
    private object SaveFile(JsonObject args)
    {
        var name = SafeFileName(Text(args, "name", 200));
        byte[] bytes;
        if ((string?)args["text"] is { } text)
        {
            bytes = Encoding.UTF8.GetBytes(text);
        }
        else if ((string?)args["base64"] is { } b64)
        {
            if (b64.Length / 4 * 3 > MaxSaveBytes)
            {
                throw new BridgeException("too_large", "That file is too big to save from here.");
            }
            bytes = Convert.FromBase64String(b64);
        }
        else
        {
            throw new BridgeException("bad_args", "saveFile needs text or base64.");
        }
        if (bytes.Length > MaxSaveBytes)
        {
            throw new BridgeException("too_large", "That file is too big to save from here.");
        }

        var ext = Path.GetExtension(name);
        using var dialog = new SaveFileDialog
        {
            FileName = name,
            Filter = string.IsNullOrEmpty(ext) ? "All files|*.*" : $"{ext.TrimStart('.').ToUpperInvariant()} file|*{ext}|All files|*.*",
            OverwritePrompt = true,
            AddExtension = true,
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return new { saved = false };
        }
        File.WriteAllBytes(dialog.FileName, bytes);
        Log.Info($"saveFile: {bytes.Length} bytes");
        return new { saved = true, fileName = Path.GetFileName(dialog.FileName) };
    }

    /// <summary>
    /// args: { silent?: bool }. Default: the Windows print dialog for the current page.
    /// silent: true prints the page straight to the default printer, no dialog: the kind of thing a
    /// browser tab can't do.
    /// </summary>
    private async Task<object> PrintAsync(JsonObject args)
    {
        if ((bool?)args["silent"] != true)
        {
            core.ShowPrintUI(CoreWebView2PrintDialogKind.System);
            return new { shown = true };
        }

        var settings = core.Environment.CreatePrintSettings();
        var status = await core.PrintAsync(settings);
        Log.Info($"print (silent): {status}");
        return status switch
        {
            CoreWebView2PrintStatus.Succeeded => new { printed = true },
            CoreWebView2PrintStatus.PrinterUnavailable => throw new BridgeException("printer_unavailable", "The default printer isn't available."),
            _ => throw new BridgeException("print_failed", "The page couldn't be printed."),
        };
    }

    private static string? Text(JsonObject args, string key, int max)
    {
        var s = ((string?)args[key])?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length <= max ? s : s[..max];
    }

    private static string SafeFileName(string? name)
    {
        name = Path.GetFileName(name ?? "");
        foreach (var c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }
        name = name.Trim().Trim('.');
        return name.Length == 0 ? "download.txt" : name;
    }

    private void Reply(string id, object result) =>
        Post(JsonSerializer.Serialize(new { v = ContractVersion, id, ok = true, result }, Json));

    private void Fail(string? id, string code, string message)
    {
        if (id != null)
        {
            Post(JsonSerializer.Serialize(new { v = ContractVersion, id, ok = false, error = new { code, message } }, Json));
        }
    }

    private void Post(string json)
    {
        // Re-check: the page may have navigated away while a dialog was open.
        if (config.IsAllowed(core.Source))
        {
            core.PostWebMessageAsJson(json);
        }
    }
}

public sealed class BridgeException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Windows notifications through a tray icon that exists only once something has been shown.</summary>
public static class Notifier
{
    private static NotifyIcon? _icon;

    public static void Show(string title, string message)
    {
        _icon ??= new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath),
            Text = AppInfo.Name,
            Visible = true,
        };
        _icon.ShowBalloonTip(5000, title, message, ToolTipIcon.Info);
    }

    public static void Dispose()
    {
        _icon?.Dispose();
        _icon = null;
    }
}
