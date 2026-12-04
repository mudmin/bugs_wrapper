namespace UserSpiceWrapper;

/// <summary>
/// What the app wraps: api.dat next to the exe, or the built-in default when there's no file.
/// The first URL is the start page; its origin and those of any further URLs load inside the app.
/// </summary>
public sealed class ApiConfig
{
    public const string FileName = "api.dat";
    public const string DefaultUrl = "https://bugs.userspice.com/";

    private readonly HashSet<string> _origins;

    private ApiConfig(Uri startUrl, IEnumerable<string> origins, string source)
    {
        StartUrl = startUrl;
        _origins = new HashSet<string>(origins, StringComparer.Ordinal);
        Source = source;
    }

    public Uri StartUrl { get; }

    /// <summary>Where the settings came from, for the log.</summary>
    public string Source { get; }

    public IReadOnlyCollection<string> AllowedOrigins => _origins;

    public bool IsAllowed(string? uri) => Origin.Of(uri) is { } o && _origins.Contains(o);

    public static ApiConfig Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, FileName);
        if (!File.Exists(path))
        {
            var url = new Uri(DefaultUrl);
            return new ApiConfig(url, [Origin.Of(DefaultUrl)!], "built-in default");
        }

        var urls = new List<Uri>();
        var lineNo = 0;
        foreach (var raw in File.ReadLines(path))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }
            urls.Add(Parse(line, lineNo));
        }
        if (urls.Count == 0)
        {
            throw new ApiConfigException($"{FileName} has no URL in it. Add the site's address, e.g. {DefaultUrl}");
        }
        return new ApiConfig(urls[0], urls.Select(u => Origin.Of(u.AbsoluteUri)!), path);
    }

    private static Uri Parse(string line, int lineNo)
    {
        if (!Uri.TryCreate(line, UriKind.Absolute, out var u) ||
            (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp))
        {
            throw new ApiConfigException($"{FileName} line {lineNo} isn't a web address: {line}");
        }
        if (u.Scheme == Uri.UriSchemeHttp && !u.IsLoopback)
        {
            throw new ApiConfigException($"{FileName} line {lineNo}: use https:// (plain http:// is only allowed for localhost).");
        }
        if (!string.IsNullOrEmpty(u.UserInfo))
        {
            throw new ApiConfigException($"{FileName} line {lineNo}: no user names or passwords in the address.");
        }
        return u;
    }
}

public sealed class ApiConfigException(string message) : Exception(message);

public static class Origin
{
    /// <summary>scheme://host[:port], lower-case: the form WebView2 and browsers use for origins.</summary>
    public static string? Of(string? uri)
    {
        if (string.IsNullOrEmpty(uri) || !Uri.TryCreate(uri, UriKind.Absolute, out var u))
        {
            return null;
        }
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }
        return u.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
    }
}
