using System.Text.Json;

namespace UserSpiceWrapper;

/// <summary>The main window's last position, size and maximized state.</summary>
public sealed class WindowMemory
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }

    private static string FilePath => Path.Combine(AppInfo.DataRoot, "window.json");

    public static WindowMemory? Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<WindowMemory>(File.ReadAllText(FilePath)) : null;
        }
        catch (Exception ex)
        {
            Log.Error("window memory unreadable; ignoring it", ex);
            return null;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppInfo.DataRoot);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex)
        {
            Log.Error("window memory not saved", ex);
        }
    }

    /// <summary>The saved bounds, if they're a sensible size and mostly on a screen that's still there.</summary>
    public Rectangle? UsableBounds()
    {
        if (Width < 400 || Height < 300)
        {
            return null;
        }
        var r = new Rectangle(X, Y, Width, Height);
        foreach (var screen in Screen.AllScreens)
        {
            var overlap = Rectangle.Intersect(screen.WorkingArea, r);
            if (overlap.Width >= 200 && overlap.Height >= 100)
            {
                return r;
            }
        }
        return null;
    }
}
