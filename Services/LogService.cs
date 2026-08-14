using System;
using System.IO;

namespace Rockhound.Services;

/// <summary>
/// Best-effort logging to widget.log next to the exe, wrapped in try/catch
/// everywhere so a logging failure (locked file, read-only folder, whatever)
/// can never crash the app - same LogService pattern as the rest of the
/// family (ZERO/TCW/Glimpse/TD-GRC-100/Sound Deck).
/// </summary>
public static class LogService
{
    private static readonly object Lock = new();
    private static string LogPath => Path.Combine(AppContext.BaseDirectory, "widget.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);
    public static void Error(string message, Exception ex) => Write("ERROR", $"{message}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Lock)
            {
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}";
                File.AppendAllText(LogPath, line);
            }
        }
        catch
        {
            // logging must never be the reason the app crashes - swallow and move on
        }
    }
}
