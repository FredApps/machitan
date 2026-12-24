using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Machitan.Core;

namespace Machitan.Shell;

/// <summary>
/// One folder of apps in All apps: a name and its apps in order (each a pin: path, name,
/// and launch target, as in <see cref="PinnedApp"/>). An app sits in at most one All apps
/// folder: adding it to one takes it out of any other. This is a different set from the
/// Pinned folders in <see cref="StartAppFolder"/>: the two are not linked, and an app in a
/// Pinned folder still shows in All apps (unless it is in an All apps folder too).
/// </summary>
public sealed record AllAppsFolder(string Id, string Name, List<PinnedApp> Apps);

/// <summary>
/// All apps' folders, in all-apps-folders.json under %AppData%\Machitan (next to
/// start-folders.json). A folder with no apps left is gone: it is removed as soon as its
/// last app leaves. Safety rule (as the pins and the Pinned folders): if the file exists
/// but cannot be read, this store refuses to write for the rest of the run. An unreadable
/// file is never replaced by an empty list. The log never gets a folder name or an app
/// path, only how many.
/// </summary>
internal sealed class AllAppsFolderStore
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly List<AllAppsFolder> _folders = new();
    private readonly string _file;
    private bool _readFailed;

    internal AllAppsFolderStore(string file)
    {
        _file = file;
    }

    /// <summary>Raised when the folders changed.</summary>
    internal event Action? Changed;

    internal IReadOnlyList<AllAppsFolder> Folders => _folders;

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
                Log.Info("All apps folders: no file yet; starting with no folders.");
                return;
            }

            ReadFrom(_file);
            Log.Info("All apps folders: " + _folders.Count.ToString(CultureInfo.InvariantCulture) + " folder(s) loaded.");
        }
        catch (Exception ex)
        {
            _folders.Clear();
            _readFailed = true;
            Log.Error("All apps folders: the file could not be read. It is left untouched and folder changes will not be saved this run.", ex);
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

            var folder = new AllAppsFolder(id, name, new List<PinnedApp>());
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

    internal AllAppsFolder? Folder(string id)
    {
        return Find(id);
    }

    /// <summary>The folder an app sits in, if any.</summary>
    internal AllAppsFolder? FolderOf(string path)
    {
        foreach (AllAppsFolder folder in _folders)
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
    internal string CreateFolder(string name, IEnumerable<PinnedApp> apps)
    {
        // The caller passes the translated default ("New folder"); this is only a backstop.
        string clean = string.IsNullOrWhiteSpace(name) ? "New folder" : name.Trim();
        string id;
        do
        {
            id = "a" + Guid.NewGuid().ToString("N").Substring(0, 8);
        }
        while (Find(id) is not null);

        var folder = new AllAppsFolder(id, clean, new List<PinnedApp>());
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
        AllAppsFolder? folder = Find(id);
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

    /// <summary>Removes a folder (its apps go back to the flat All apps list by themselves).</summary>
    internal bool RemoveFolder(string id)
    {
        AllAppsFolder? folder = Find(id);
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
    /// Adds an app to a folder (at the end); an app in another All apps folder moves here.
    /// Returns false when it is already in this one.
    /// </summary>
    internal bool AddApp(string id, PinnedApp app)
    {
        AllAppsFolder? folder = Find(id);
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
        AllAppsFolder? folder = Find(id);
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

    private AllAppsFolder? Find(string id)
    {
        foreach (AllAppsFolder folder in _folders)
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
        foreach (AllAppsFolder other in _folders.ToArray())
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
            Log.Warn("All apps folders: not saved, because the file on disk could not be read at start and must not be overwritten.");
            return;
        }

        try
        {
            var entries = new JsonArray();
            foreach (AllAppsFolder folder in _folders)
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
                    ["Apps"] = apps,
                });
            }

            AtomicFile.WriteAllText(_file, new JsonObject { ["Folders"] = entries }.ToJsonString(WriteOptions));
        }
        catch (Exception ex)
        {
            Log.Error("All apps folders: the file could not be saved.", ex);
        }
    }

    private void KeepCopyOfUnreadableFile()
    {
        try
        {
            string? copy = UnreadableCopy.KeepIfNew(_file);
            Log.Info(copy is null
                ? "All apps folders: the unreadable file matches the newest copy already kept; no new copy was made."
                : "All apps folders: a copy of the unreadable file was kept as " + copy + ".");
        }
        catch (Exception ex)
        {
            Log.Warn("All apps folders: could not keep a copy of the unreadable file.", ex);
        }
    }
}
