using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Machitan.Core;

namespace Machitan.Shell;

/// <summary>One agenda event the user added in Machitan.</summary>
internal sealed record AgendaEvent(string Id, string Title, DateTime Start, DateTime? End);

/// <summary>
/// Machitan's own agenda: events the user adds in the calendar flyout or the
/// Clock-and-calendar widget, kept in %AppData%\Machitan\agenda.json. Machitan reads
/// no external calendar; these are the only events it shows, and it shows none it
/// invented. Shared by every view, so adding in one updates the other.
/// </summary>
internal static class AgendaStore
{
    private static List<AgendaEvent>? _events;
    private static bool _readFailed;

    internal static event Action? Changed;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Machitan",
        "agenda.json");

    internal static IReadOnlyList<AgendaEvent> Events
    {
        get
        {
            _events ??= Load();
            return _events;
        }
    }

    /// <summary>Events from today on, soonest first.</summary>
    internal static List<AgendaEvent> Upcoming(int max)
    {
        DateTime from = DateTime.Today;
        return Events
            .Where(e => e.Start >= from)
            .OrderBy(e => e.Start)
            .Take(max)
            .ToList();
    }

    internal static void Add(string title, DateTime start, DateTime? end)
    {
        _events ??= Load();
        _events.Add(new AgendaEvent(Guid.NewGuid().ToString("N"), title, start, end));
        Save();
        Changed?.Invoke();
    }

    internal static void Remove(string id)
    {
        _events ??= Load();
        if (_events.RemoveAll(e => e.Id == id) > 0)
        {
            Save();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Reads "18:00 Team presentation", "18:00-19:00 Team presentation" or a bare
    /// title (all day on <paramref name="day"/>). Returns false for empty text.
    /// </summary>
    internal static bool TryParse(string text, DateTime day, out string title, out DateTime start, out DateTime? end)
    {
        title = text.Trim();
        start = day.Date;
        end = null;
        if (title.Length == 0)
        {
            return false;
        }

        string[] parts = title.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2)
        {
            string[] span = parts[0].Split('-', 2);
            if (TimeSpan.TryParseExact(span[0], @"h\:mm", CultureInfo.InvariantCulture, out TimeSpan from)
                && from >= TimeSpan.Zero && from < TimeSpan.FromDays(1))
            {
                start = day.Date + from;
                title = parts[1].Trim();
                if (span.Length == 2
                    && TimeSpan.TryParseExact(span[1], @"h\:mm", CultureInfo.InvariantCulture, out TimeSpan to)
                    && to > from && to <= TimeSpan.FromDays(1))
                {
                    end = day.Date + to;
                }

                return title.Length > 0;
            }
        }

        return true;
    }

    private static List<AgendaEvent> Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                List<AgendaEvent>? loaded = JsonSerializer.Deserialize<List<AgendaEvent>>(json);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            _readFailed = true;
            Log.Warn("The agenda could not be read; starting empty. The file was left as it is and will not be saved this run.", ex);
            KeepCopyOfUnreadableFile();
        }

        return new List<AgendaEvent>();
    }

    private static void Save()
    {
        if (_readFailed)
        {
            Log.Warn("The agenda was not saved, because the file on disk could not be read at start and must not be overwritten.");
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string json = JsonSerializer.Serialize(_events, new JsonSerializerOptions { WriteIndented = true });
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("The agenda could not be saved.", ex);
        }
    }

    private static void KeepCopyOfUnreadableFile()
    {
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string copy = Path.Combine(AppPaths.DataFolder, "agenda.unreadable-" + stamp + ".json");
            File.Copy(FilePath, copy, overwrite: true);
            Log.Info("The agenda: a copy of the unreadable file was kept as " + Path.GetFileName(copy) + ".");
        }
        catch (Exception ex)
        {
            Log.Warn("The agenda: could not keep a copy of the unreadable file.", ex);
        }
    }
}
