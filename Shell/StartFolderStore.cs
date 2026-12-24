using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Machitan.Core;

namespace Machitan.Shell;

/// <summary>
/// One folder of apps in Start: a name, the pinned category it sits in, and its apps in
/// order (each a pin: path, name, and launch target, as in <see cref="PinnedApp"/>). An app
/// sits in at most one folder: adding it to one takes it out of any other.
/// </summary>
public sealed record StartAppFolder(string Id, string Name, string Group, List<PinnedApp> Apps);

/// <summary>
/// Start's app folders (Windows 11's Start folders), in start-folders.json under
/// %AppData%\Machitan (next to start-pins.json). A folder with no apps left is gone: it is
/// removed as soon as its last app leaves. A folder whose category was removed moves to the
/// first category (see <see cref="Rehome"/>).
/// Safety rule (as the pins): if the file exists but cannot be read, this store refuses to
/// write for the rest of the run. An unreadable file is never replaced by an empty list. The
/// log never gets a folder name or an app path, only how many.
/// </summary>
internal sealed class StartFolderStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly List<StartAppFolder> _folders = new();
    private readonly string _file;
    private bool _readFailed;

    internal StartFolderStore(string file)
    {
        _file = file;
    }

    /// <summary>Raised when the folders changed.</summary>
    internal event Action? Changed;

    internal IReadOnlyList<StartAppFolder> Folders => _folders;

    /// <summary>True when the file on disk could not be read and saving is blocked.</summary>
    internal bool IsReadOnlyBecauseOfBadFile => _readFailed;

    /// <summary>Reads the file. Never throws.</summary>
    internal void Load()
    {
        _folders.Clear();
        _readFailed = false;

        try
        {
            if (!File.Exists(_file))
            {
                Log.Info("Start folders: no file yet; starting with no folders.");
                return;
            }

            ReadFrom(_file);
            Log.Info("Start folders: " + _folders.Count.ToString(CultureInfo.InvariantCulture) + " folder(s) loaded.");
        }
        catch (Exception ex)
        {
            _folders.Clear();
            _readFailed = true;
            Log.Error("Start folders: the file could not be read. It is left untouched and folder changes will not be saved this run.", ex);
            KeepCopyOfUnreadableFile();
        }
    }

    private void ReadFrom(string file)
    {
        string text = File.ReadAllText(file);
        if (JsonNode.Parse(text, NodeOptions, DocumentOptions) is not JsonObject document
            || document["Folders"] is not JsonArray entries)
        {
            throw new JsonException("The folders file does not have the expected shape.");
        }

        foreach (JsonNode? entry in entries)
        {
            if (entry is not JsonObject item || ReadText(item, "Id") is not string id
                || ReadText(item, "Name") is not string name || item["Apps"] is not JsonArray apps)
            {
                throw new JsonException("A folder entry has no id, name or apps.");
            }

            if (Find(id) is not null)
            {
                continue;
            }

            var folder = new StartAppFolder(id, name, ReadText(item, "Group") ?? string.Empty, new List<PinnedApp>());
            foreach (JsonNode? appEntry in apps)
            {
                if (appEntry is not JsonObject appItem || ReadText(appItem, "Path") is not string path)
                {
                    throw new JsonException("A folder app has no path.");
                }

                if (folder.Apps.Exists(a => string.Equals(a.Path, path, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                string appName = ReadText(appItem, "Name") ?? Path.GetFileNameWithoutExtension(path);
                folder.Apps.Add(new PinnedApp(path, appName, ReadText(appItem, "AppId"), ReadText(appItem, "Launch")));
            }

            if (folder.Apps.Count > 0)
            {
                _folders.Add(folder);
            }
        }
    }

    internal StartAppFolder? Folder(string id)
    {
        return Find(id);
    }

    /// <summary>The folder an app sits in, if any.</summary>
    internal StartAppFolder? FolderOf(string path)
    {
        foreach (StartAppFolder folder in _folders)
        {
            if (folder.Apps.Exists(a => string.Equals(a.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                return folder;
            }
        }

        return null;
    }

    internal bool IsInFolder(string path)
    {
        return FolderOf(path) is not null;
    }

    /// <summary>Adds a folder with these apps (in order) and returns its id.</summary>
    internal string CreateFolder(string name, string group, IEnumerable<PinnedApp> apps)
    {
        // The caller passes the translated default ("New folder"); this is only a backstop.
        string clean = string.IsNullOrWhiteSpace(name) ? "New folder" : name.Trim();
        string id;
        do
        {
            id = "f" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }
        while (Find(id) is not null);

        var folder = new StartAppFolder(id, clean, group, new List<PinnedApp>());
        foreach (PinnedApp app in apps)
        {
            if (string.IsNullOrWhiteSpace(app.Path)
                || folder.Apps.Exists(a => string.Equals(a.Path, app.Path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            folder.Apps.Add(app);
        }

        _folders.Add(folder);
        Save();
        Changed?.Invoke();
        return id;
    }

    /// <summary>Renames a folder; an empty name changes nothing. Returns false when nothing changed.</summary>
    internal bool RenameFolder(string id, string? name)
    {
        StartAppFolder? folder = Find(id);
        string? clean = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (folder is null || clean is null || folder.Name == clean)
        {
            return false;
        }

        _folders[_folders.IndexOf(folder)] = folder with { Name = clean };
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Removes a folder (its apps are not unpinned by this; the caller moves them first).</summary>
    internal bool RemoveFolder(string id)
    {
        StartAppFolder? folder = Find(id);
        if (folder is null)
        {
            return false;
        }

        _folders.Remove(folder);
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Adds an app to a folder (at the end); an app in another folder moves here. Returns
    /// false when it is already in this one.
    /// </summary>
    internal bool AddApp(string id, PinnedApp app)
    {
        StartAppFolder? folder = Find(id);
        if (folder is null || string.IsNullOrWhiteSpace(app.Path))
        {
            return false;
        }

        if (folder.Apps.Exists(a => string.Equals(a.Path, app.Path, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        RemoveFromOtherFolders(app.Path, id);
        string name = string.IsNullOrWhiteSpace(app.Name) ? Path.GetFileNameWithoutExtension(app.Path) : app.Name;
        folder.Apps.Add(app with { Name = name });
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Removes an app from a folder; a folder with no apps left is gone. Returns false when
    /// it was not in this folder.
    /// </summary>
    internal bool RemoveApp(string id, string path)
    {
        StartAppFolder? folder = Find(id);
        if (folder is null)
        {
            return false;
        }

        if (folder.Apps.RemoveAll(a => string.Equals(a.Path, path, StringComparison.OrdinalIgnoreCase)) == 0)
        {
            return false;
        }

        if (folder.Apps.Count == 0)
        {
            _folders.Remove(folder);
        }

        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Folders whose category is gone move to the first one there is (a category's removal
    /// moves its pins to the one next to it; the first is this store's nearest).
    /// </summary>
    internal void Rehome(IReadOnlyList<string> validGroups)
    {
        if (validGroups.Count == 0)
        {
            return;
        }

        bool changed = false;
        for (int i = 0; i < _folders.Count; i++)
        {
            StartAppFolder folder = _folders[i];
            bool known = false;
            foreach (string group in validGroups)
            {
                if (string.Equals(folder.Group, group, StringComparison.Ordinal))
                {
                    known = true;
                    break;
                }
            }

            if (!known)
            {
                _folders[i] = folder with { Group = validGroups[0] };
                changed = true;
            }
        }

        if (changed)
        {
            Save();
            Changed?.Invoke();
        }
    }

    private StartAppFolder? Find(string id)
    {
        foreach (StartAppFolder folder in _folders)
        {
            if (string.Equals(folder.Id, id, StringComparison.Ordinal))
            {
                return folder;
            }
        }

        return null;
    }

    private void RemoveFromOtherFolders(string path, string exceptId)
    {
        foreach (StartAppFolder other in _folders.ToArray())
        {
            if (string.Equals(other.Id, exceptId, StringComparison.Ordinal))
            {
                continue;
            }

            if (other.Apps.RemoveAll(a => string.Equals(a.Path, path, StringComparison.OrdinalIgnoreCase)) > 0
                && other.Apps.Count == 0)
            {
                _folders.Remove(other);
            }
        }
    }

    private static string? ReadText(JsonObject item, string key)
    {
        return item[key] is JsonValue value && value.TryGetValue(out string? text) && !string.IsNullOrWhiteSpace(text)
            ? text
            : null;
    }

    private void Save()
    {
        if (_readFailed)
        {
            Log.Warn("Start folders: not saved, because the file on disk could not be read at start and must not be overwritten.");
            return;
        }

        try
        {
            var entries = new JsonArray();
            foreach (StartAppFolder folder in _folders)
            {
                var apps = new JsonArray();
                foreach (PinnedApp app in folder.Apps)
                {
                    var item = new JsonObject
                    {
                        ["Path"] = app.Path,
                        ["Name"] = app.Name,
                    };

                    if (app.AppId is not null)
                    {
                        item["AppId"] = app.AppId;
                    }

                    if (app.Launch is not null)
                    {
                        item["Launch"] = app.Launch;
                    }

                    apps.Add(item);
                }

                entries.Add(new JsonObject
                {
                    ["Id"] = folder.Id,
                    ["Name"] = folder.Name,
                    ["Group"] = folder.Group,
                    ["Apps"] = apps,
                });
            }

            AtomicFile.WriteAllText(_file, new JsonObject { ["Folders"] = entries }.ToJsonString(WriteOptions));
        }
        catch (Exception ex)
        {
            Log.Error("Start folders: the file could not be saved.", ex);
        }
    }

    private void KeepCopyOfUnreadableFile()
    {
        try
        {
            string? copy = UnreadableCopy.KeepIfNew(_file);
            Log.Info(copy is null
                ? "Start folders: the unreadable file matches the newest copy already kept; no new copy was made."
                : "Start folders: a copy of the unreadable file was kept as " + copy + ".");
        }
        catch (Exception ex)
        {
            Log.Warn("Start folders: could not keep a copy of the unreadable file.", ex);
        }
    }
}
