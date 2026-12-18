using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MelvorModLoader.Profiles;

internal sealed class ModProfile
{
    public string Name { get; set; } = "";
    public List<string> Packages { get; set; } = new();
}

internal sealed class ProfileDocument
{
    public int SchemaVersion { get; set; } = 1;
    public Dictionary<string, ModProfile> Profiles { get; set; } = new()
    {
        [ProfileStore.None] = new() { Name = "No Mods" },
    };
    public Dictionary<string, string> Assignments { get; set; } = new();
}

internal static class AtomicJson
{
    internal static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path))
        ?? throw new InvalidDataException("Empty configuration: " + path);
}

internal sealed class ProfileStore
{
    public const string None = "none";
    readonly string _path;
    public ProfileDocument Current { get; private set; }
    public string? Error { get; private set; }

    public ProfileStore(string directory)
    {
        _path = Path.Combine(directory, "profiles.json");
        Current = new ProfileDocument();
        try
        {
            if (File.Exists(_path))
            {
                Current = AtomicJson.Read<ProfileDocument>(_path);
                Validate(Current);
            }
            else AtomicJson.Write(_path, Current);
        }
        catch (Exception ex) { Error = "Profile configuration needs repair: " + ex.Message; }
    }

    public string Assignment(string key)
    {
        RequireHealthy();
        return Current.Assignments.TryGetValue(key, out string? value) ? value : None;
    }

    public void EnsureAssignments(IEnumerable<string> keys)
    {
        string[] missing = keys.Where(key => !Current.Assignments.ContainsKey(key)).ToArray();
        if (missing.Length > 0) Edit(doc => { foreach (string key in missing) doc.Assignments[key] = None; });
    }

    public void Assign(string key, string profile)
    {
        Edit(doc =>
        {
            if (!doc.Profiles.ContainsKey(profile)) throw new InvalidDataException("That profile no longer exists.");
            doc.Assignments[key] = profile;
        });
    }

    public string SaveProfile(string? id, string name, IEnumerable<string> packages)
    {
        string key = id ?? Guid.NewGuid().ToString("N");
        if (key == None) throw new InvalidOperationException("No Mods is built in and cannot be edited.");
        Edit(doc => doc.Profiles[key] = new ModProfile
        {
            Name = name.Trim(), Packages = packages.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList(),
        });
        return key;
    }

    public void DeleteProfile(string id)
    {
        if (id == None) throw new InvalidOperationException("No Mods cannot be deleted.");
        Edit(doc =>
        {
            if (doc.Assignments.Values.Contains(id)) throw new InvalidOperationException("Reassign its characters before deleting this profile.");
            doc.Profiles.Remove(id);
        });
    }

    public void RestoreLastGood()
    {
        ProfileDocument good = AtomicJson.Read<ProfileDocument>(_path + ".bak");
        Validate(good);
        if (File.Exists(_path)) File.Copy(_path, _path + ".rejected-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), false);
        AtomicJson.Write(_path, good);
        Current = good;
        Error = null;
    }

    void RequireHealthy()
    {
        if (Error != null) throw new InvalidDataException(Error);
    }

    void Edit(Action<ProfileDocument> change)
    {
        RequireHealthy();
        var next = JsonSerializer.Deserialize<ProfileDocument>(JsonSerializer.Serialize(Current))!;
        change(next);
        Validate(next);
        // Only a previously validated document becomes the last-known-good backup.
        AtomicJson.Write(_path + ".bak", Current);
        AtomicJson.Write(_path, next);
        Current = next;
    }

    internal static void Validate(ProfileDocument doc)
    {
        if (doc.SchemaVersion != 1 || doc.Profiles == null || doc.Assignments == null)
            throw new InvalidDataException("Unsupported profile schema.");
        if (!doc.Profiles.TryGetValue(None, out ModProfile? none) || none == null ||
            none.Name != "No Mods" || none.Packages == null || none.Packages.Count != 0)
            throw new InvalidDataException("No Mods must exist and contain zero packages.");
        foreach (var pair in doc.Profiles)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null || string.IsNullOrWhiteSpace(pair.Value.Name) ||
                pair.Value.Name.Length > 80 || pair.Value.Packages == null ||
                pair.Value.Packages.Any(key => !ModCatalog.ValidKey(key)))
                throw new InvalidDataException("Invalid profile definition.");
        }
        if (doc.Profiles.Values.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != doc.Profiles.Count)
            throw new InvalidDataException("Each profile needs a unique name (No Mods is reserved).");
        if (doc.Assignments.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)))
            throw new InvalidDataException("Invalid save assignment.");
        // Dangling profile IDs are deliberately retained: do not silently fall back.
    }
}
