using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Machitan.Core;

namespace Machitan.Shell;

/// <summary>One icon the user put on Machitan's own desktop.</summary>
internal sealed class DesktopIcon
{
    internal DesktopIcon(string id, string target)
    {
        Id = id;
        Target = target;
    }

    /// <summary>Unique within desktop-icons.json.</summary>
    internal string Id { get; }

    /// <summary>
    /// What it opens: a file or folder path, a "shell:" address (an app's AppsFolder id, say),
    /// or "folder:&lt;id&gt;" for a folder the user made by dropping one icon on another.
    /// </summary>
    internal string Target { get; }

    /// <summary>True for a folder icon: it opens a small window with the icons dropped into it.</summary>
    internal bool IsFolder => Target.StartsWith("folder:", StringComparison.Ordinal);

    /// <summary>A name the user gave it (folders); empty: the name comes from the target.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>The folder icon's id this icon sits in; empty: it lies on the desktop itself.</summary>
    internal string Folder { get; set; } = string.Empty;

    /// <summary>The monitor's device path ("\\.\DISPLAY1"); empty: the primary screen.</summary>
    internal string Monitor { get; set; } = string.Empty;

    /// <summary>Its top-left corner, physical pixels from the monitor's top-left; null until placed.</summary>
    internal int? X { get; set; }

    internal int? Y { get; set; }
}

/// <summary>
/// The icons on Machitan's own desktop (Settings > Desktop > Replace Explorer), in
/// desktop-icons.json under %AppData%\Machitan. Nothing is added by itself: every icon is one
/// the user added, so the desktop starts empty. Safety rule (as the widgets and the shelf): if
/// the file exists but cannot be read, this store refuses to write for the rest of the run and
/// keeps a copy, so an unreadable file is never replaced. UI thread only.
/// </summary>
internal sealed class DesktopIconStore
{
    /// <summary>How many icons there can be.</summary>
    internal const int MaxItems = 100;

    private const string Label = "Desktop icons";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly List<DesktopIcon> _items = new();
    private readonly string _file;
    private bool _readFailed;

    internal DesktopIconStore(string file)
    {
        _file = file;
    }

    /// <summary>Raised when icons were added, removed or moved.</summary>
    internal event Action? Changed;

    /// <summary>Every icon, in the order they were added.</summary>
    internal IReadOnlyList<DesktopIcon> Items => _items;

    /// <summary>True when the file on disk could not be read and saving is blocked.</summary>
    internal bool IsReadOnlyBecauseOfBadFile => _readFailed;

    /// <summary>Reads the file. Never throws.</summary>
    internal void Load()
    {
        _items.Clear();
        _readFailed = false;
        try
        {
            if (!File.Exists(_file))
            {
                Log.Info(Label + ": no file yet; the desktop starts empty.");
                return;
            }

            string text = File.ReadAllText(_file);
            if (JsonNode.Parse(text, NodeOptions, DocumentOptions) is not JsonObject document
                || document["Icons"] is not JsonArray entries)
            {
                throw new JsonException("The desktop icons file does not have the expected shape.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            bool lossy = false;
            foreach (JsonNode? entry in entries)
            {
                if (entry is not JsonObject item
                    || !TryText(item["Id"], out string id)
                    || !TryText(item["Target"], out string target)
                    || target.Length == 0)
                {
                    lossy = true;
                    continue;
                }

                if (!ids.Add(id) || _items.Count >= MaxItems)
                {
                    lossy = true;
                    continue;
                }

                var icon = new DesktopIcon(id, target.Length > 2048 ? target[..2048] : target);
                if (TryText(item["Monitor"], out string monitor))
                {
                    icon.Monitor = monitor;
                }

                if (TryText(item["Name"], out string name, allowEmpty: true))
                {
                    icon.Name = name.Length > 200 ? name[..200] : name;
                }

                if (TryText(item["Folder"], out string folder))
                {
                    icon.Folder = folder;
                }

                icon.X = TryNumber(item["X"]);
                icon.Y = TryNumber(item["Y"]);
                _items.Add(icon);
            }

            // A "Folder" that names no folder icon (deleted by hand, a bad edit) puts its icons back.
            var folderIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (DesktopIcon icon in _items)
            {
                if (icon.IsFolder)
                {
                    folderIds.Add(icon.Id);
                }
            }

            foreach (DesktopIcon icon in _items)
            {
                if (icon.Folder.Length > 0 && !folderIds.Contains(icon.Folder))
                {
                    icon.Folder = string.Empty;
                    lossy = true;
                }
            }

            if (lossy)
            {
                // A later save would drop what was skipped or repaired. Keep the original file untouched instead.
                throw new JsonException("The desktop icons file has invalid or extra entries.");
            }

            Log.Info(Label + ": " + _items.Count.ToString(CultureInfo.InvariantCulture) + " icon(s) loaded.");
        }
        catch (Exception ex)
        {
            _items.Clear();
            _readFailed = true;
            Log.Error(Label + ": the file could not be read. It is left untouched and icon changes will not be saved this run.", ex);
            KeepCopyOfUnreadableFile();
        }
    }

    /// <summary>
    /// Adds an icon. Given a spot it lands there; otherwise it cascades a little near the
    /// top-left so icons do not land exactly on each other. Null when full or the target is empty.
    /// </summary>
    internal DesktopIcon? Add(string target, string monitor, string? name = null, int? x = null, int? y = null)
    {
        if (_items.Count >= MaxItems || string.IsNullOrWhiteSpace(target))
        {
            return null;
        }

        var icon = new DesktopIcon(Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture), target.Trim())
        {
            Monitor = monitor,
            Name = (name ?? string.Empty).Trim(),
            X = x ?? (24 + ((_items.Count % 8) * 8)),
            Y = y ?? (24 + ((_items.Count % 8) * 8)),
        };
        _items.Add(icon);
        Save();
        Changed?.Invoke();
        return icon;
    }

    /// <summary>
    /// Removes an icon. A folder's members go back onto the desktop first, so removing a
    /// folder never loses the icons inside it. True when there was one.
    /// </summary>
    internal bool Remove(string id)
    {
        int at = _items.FindIndex(icon => icon.Id == id);
        if (at < 0)
        {
            return false;
        }

        DesktopIcon icon = _items[at];
        if (icon.IsFolder)
        {
            int cascade = 0;
            foreach (DesktopIcon member in _items)
            {
                if (member.Folder == id)
                {
                    member.Folder = string.Empty;
                    member.X ??= 24 + ((cascade % 8) * 8);
                    member.Y ??= 24 + ((cascade % 8) * 8);
                    cascade++;
                }
            }
        }

        _items.RemoveAt(at);
        Save();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Keeps an icon where it was dragged to (physical pixels on its monitor).</summary>
    internal void Move(string id, int x, int y)
    {
        foreach (DesktopIcon icon in _items)
        {
            if (icon.Id == id)
            {
                icon.X = Math.Max(0, x);
                icon.Y = Math.Max(0, y);
                Save();
                return;
            }
        }
    }

    /// <summary>
    /// The icons inside a folder (desktop order kept).
    /// </summary>
    internal List<DesktopIcon> FolderItems(string folderId)
    {
        var items = new List<DesktopIcon>();
        foreach (DesktopIcon icon in _items)
        {
            if (icon.Folder == folderId)
            {
                items.Add(icon);
            }
        }

        return items;
    }

    /// <summary>
    /// Makes a folder icon holding <paramref name="memberIds"/> (dragging one icon onto another,
    /// like Android's app folders). The folder sits at <paramref name="x"/>,<paramref name="y"/>
    /// on <paramref name="monitor"/>; its members leave the desktop. Null when nothing can be added.
    /// </summary>
    internal DesktopIcon? CreateFolder(string name, string monitor, int? x, int? y, IReadOnlyList<string> memberIds)
    {
        var members = new List<DesktopIcon>();
        foreach (string id in memberIds)
        {
            DesktopIcon? icon = _items.Find(item => item.Id == id && !item.IsFolder && item.Folder.Length == 0);
            if (icon is not null && !members.Contains(icon))
            {
                members.Add(icon);
            }
        }

        if (members.Count == 0 || _items.Count + 1 > MaxItems)
        {
            return null;
        }

        string folderId = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        var folder = new DesktopIcon(folderId, "folder:" + folderId)
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Folder" : name.Trim(),
            Monitor = monitor,
            X = x,
            Y = y,
        };
        if (folder.X is null)
        {
            folder.X = 24 + ((_items.Count % 8) * 8);
            folder.Y = 24 + ((_items.Count % 8) * 8);
        }

        _items.Add(folder);
        foreach (DesktopIcon member in members)
        {
            member.Folder = folderId;
        }

        Save();
        Changed?.Invoke();
        return folder;
    }

    /// <summary>Puts a desktop icon into a folder (or with a null folderId takes it out onto the desktop).</summary>
    internal void SetFolder(string iconId, string? folderId)
    {
        DesktopIcon? icon = _items.Find(item => item.Id == iconId);
        DesktopIcon? folder = folderId is null ? null : _items.Find(item => item.Id == folderId && item.IsFolder);
        if (icon is null || icon.IsFolder || (folderId is not null && folder is null))
        {
            return;
        }

        icon.Folder = folder?.Id ?? string.Empty;
        if (icon.Folder.Length == 0 && (icon.X is null || icon.Y is null))
        {
            icon.X = 24;
            icon.Y = 24 + ((_items.Count % 8) * 8);
        }

        Save();
        Changed?.Invoke();
    }

    /// <summary>Renames a folder icon (or any icon's display name). Empty name clears it.</summary>
    internal void SetName(string id, string name)
    {
        foreach (DesktopIcon icon in _items)
        {
            if (icon.Id == id)
            {
                icon.Name = (name ?? string.Empty).Trim();
                if (icon.Name.Length > 200)
                {
                    icon.Name = icon.Name[..200];
                }

                Save();
                Changed?.Invoke();
                return;
            }
        }
    }

    /// <summary>A move in progress does not save each step; the caller saves once with <see cref="Save"/>.</summary>
    internal void Save()
    {
        if (_readFailed)
        {
            return;
        }

        try
        {
            AppPaths.EnsureDataFolder();
            var entries = new JsonArray();
            foreach (DesktopIcon icon in _items)
            {
                var item = new JsonObject
                {
                    ["Id"] = icon.Id,
                    ["Target"] = icon.Target,
                    ["Monitor"] = icon.Monitor,
                };
                if (icon.X is int x)
                {
                    item["X"] = x;
                }

                if (icon.Y is int y)
                {
                    item["Y"] = y;
                }

                if (icon.Name.Length > 0)
                {
                    item["Name"] = icon.Name;
                }

                if (icon.Folder.Length > 0)
                {
                    item["Folder"] = icon.Folder;
                }

                entries.Add(item);
            }

            var document = new JsonObject { ["Icons"] = entries };
            AtomicFile.WriteAllText(_file, document.ToJsonString(WriteOptions));
        }
        catch (Exception ex)
        {
            Log.Error(Label + ": the file could not be saved.", ex);
        }
    }

    private void KeepCopyOfUnreadableFile()
    {
        try
        {
            if (!File.Exists(_file))
            {
                return;
            }

            string copy = _file + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            File.Copy(_file, copy, overwrite: false);
            Log.Warn(Label + ": a copy of the unreadable file was kept as " + Path.GetFileName(copy) + ".");
        }
        catch (Exception ex)
        {
            Log.Warn(Label + ": the unreadable file could not be copied aside.", ex);
        }
    }

    private static int? TryNumber(JsonNode? node)
    {
        return node is JsonValue json && json.TryGetValue(out int value) ? value : null;
    }

    private static bool TryText(JsonNode? node, out string value, bool allowEmpty = false)
    {
        value = string.Empty;
        if (node is JsonValue json && json.TryGetValue(out string? text) && text is not null)
        {
            value = text;
            return allowEmpty || value.Length > 0;
        }

        return false;
    }
}
