using System;
using System.Collections.Generic;
using System.IO;

namespace MelvorModLoader;

/// <summary>Small plain-text log, rewritten each start.</summary>
public static class Log
{
    static readonly object Gate = new();

    /// <summary>Active profile name, shown in front of every mod log line.</summary>
    public static string ProfileName { get; internal set; } = "No Mods";

    public static string FilePath { get; private set; } =
        Path.Combine(Path.GetTempPath(), "ModLoaderForMacOS.log");

    internal static void StartNewSession(string gameRoot)
    {
        var places = new List<string>();
        if (OperatingSystem.IsMacOS()) places.Add(Bootstrap.SupportDir());
        places.Add(gameRoot);
        places.Add(Path.GetTempPath());

        foreach (string place in places)
        {
            try
            {
                Directory.CreateDirectory(place);
                string path = Path.Combine(place, "ModLoaderForMacOS.log");
                try
                {
                    // A second copy started during a handover would otherwise erase the first copy's log.
                    if (File.Exists(path) && new FileInfo(path).Length > 0)
                        File.Copy(path, Path.Combine(place, "ModLoaderForMacOS.previous.log"), true);
                }
                catch { /* Keeping the old log is best effort. */ }
                File.WriteAllText(path, string.Empty);
                FilePath = path;
                return;
            }
            catch
            {
                // Try the next writable place.
            }
        }
    }

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
                File.AppendAllText(FilePath, $"[{DateTime.Now:HH:mm:ss}] {message}\n");
        }
        catch
        {
            // Logging must never break the game.
        }
    }

    internal static void Stage(string message) => Write("stage: " + message);

    /// <summary>Writes the session log and two fixed copies, so an early failure is never lost.</summary>
    internal static void Failure(string message)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {message}\n";
        try
        {
            var paths = new HashSet<string>
            {
                FilePath,
                Path.Combine(Bootstrap.SupportDir(), "ModLoaderForMacOS.log"),
                Path.Combine(Path.GetTempPath(), "ModLoaderForMacOS.log"),
            };
            foreach (string path in paths)
            {
                try
                {
                    lock (Gate)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        File.AppendAllText(path, line);
                    }
                }
                catch
                {
                    // Try the next place.
                }
            }
        }
        catch
        {
            // Logging must never break the game.
        }
    }
}
