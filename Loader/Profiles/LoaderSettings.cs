using System;
using System.IO;
namespace MelvorModLoader.Profiles;
// Loader-owned options, kept next to the profiles. Experimental features default to off.
internal sealed class LoaderSettings
{
    public int SchemaVersion { get; set; } = 1;
    public bool SeamlessSwitching { get; set; }

    static string PathFor(string directory) => Path.Combine(directory, "settings.json");

    /// <summary>Reads the settings. A missing file gives defaults; an unreadable one gives defaults plus a message.</summary>
    public static LoaderSettings Load(string directory, out string? problem)
    {
        problem = null;
        string path = PathFor(directory);
        try { return File.Exists(path) ? AtomicJson.Read<LoaderSettings>(path) : new LoaderSettings(); }
        catch (Exception ex) { problem = "Settings unreadable, using defaults: " + ex.Message; return new LoaderSettings(); }
    }
    public void Save(string directory) => AtomicJson.Write(PathFor(directory), this);
}
