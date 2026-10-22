using System;
using System.IO;
using System.Text.Json;

namespace LumaPdf.Services;

public sealed class WindowLayoutStore
{
    private readonly string _filePath;

    public WindowLayoutStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LumaPdf",
            "window-layout.json");
    }

    public WindowLayout? Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return null;

            var layout = JsonSerializer.Deserialize<WindowLayout>(File.ReadAllText(_filePath));
            return layout is not null && layout.IsValid ? layout : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning("Could not load window layout: {0}", ex.Message);
            return null;
        }
    }

    public void Save(WindowLayout layout)
    {
        if (!layout.IsValid)
            return;

        try
        {
            var directory = Path.GetDirectoryName(_filePath)!;
            Directory.CreateDirectory(directory);
            var temporaryPath = _filePath + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(layout));
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Could not save window layout: {0}", ex.Message);
        }
    }
}

public sealed record WindowLayout(double Width, double Height, double Left, double Top, bool IsMaximized)
{
    public bool IsValid =>
        double.IsFinite(Width) && Width is >= 720 and <= 10_000 &&
        double.IsFinite(Height) && Height is >= 500 and <= 10_000 &&
        double.IsFinite(Left) && double.IsFinite(Top);
}
