using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Machitan.Core;
using Microsoft.Win32;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Machitan.Shell;

/// <summary>
/// In-app feedback (Sam, 2026-12-22): the user writes here, Machitan POSTs to
/// the feedback endpoint, and the endpoint emails it to Sam. No mail client
/// opens. The diagnostics log is attached only if the user ticks the box.
/// </summary>
internal static class FeedbackDialog
{
    private const string Endpoint = "https://feedback.mujairkitten.workers.dev/";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    internal static async Task ShowAsync(XamlRoot root, ElementTheme theme = ElementTheme.Default)
    {
        var message = new TextBox
        {
            PlaceholderText = Strings.FbHint,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120,
            MaxLength = 10_000,
        };
        var contact = new TextBox { PlaceholderText = Strings.FbContact };
        var attachLog = new CheckBox { Content = Strings.FbAttachLog };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(message);
        panel.Children.Add(contact);
        panel.Children.Add(attachLog);
        panel.Children.Add(status);

        var dialog = new ContentDialog
        {
            Title = Strings.FbTitle,
            Content = panel,
            PrimaryButtonText = Strings.FbSend,
            CloseButtonText = Strings.FbCancel,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = root,
            RequestedTheme = theme,
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(message.Text))
            {
                args.Cancel = true;
                return;
            }

            // Keep the dialog open while sending; close only on success.
            var deferral = args.GetDeferral();
            dialog.IsPrimaryButtonEnabled = false;
            FeedbackResult result = await SendAsync(message.Text, contact.Text, attachLog.IsChecked == true);
            dialog.IsPrimaryButtonEnabled = true;
            if (result != FeedbackResult.Sent)
            {
                args.Cancel = true;
                status.Text = result == FeedbackResult.TooMany ? Strings.FbTooMany : Strings.FbFailed;
            }

            deferral.Complete();
        };
        await dialog.ShowAsync();
    }

    /// <summary>
    /// The version as winver reports it: "Windows 11 26H2 Build 26300.10253".
    /// 10 below build 22000, 11 from 22000 (Windows 11 21H2's RTM build).
    /// Release, build and revision come from the registry; the OS version is
    /// the fallback when they cannot be read.
    /// </summary>
    private static string WindowsVersion()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string? release = key?.GetValue("DisplayVersion") as string;
            string? buildText = key?.GetValue("CurrentBuildNumber") as string;
            if (release is { Length: > 0 } && int.TryParse(buildText, out int build))
            {
                string number = build >= 22000 ? "11" : "10";
                object? ubr = key?.GetValue("UBR");
                string revision = ubr is int value ? "." + value : string.Empty;
                return $"Windows {number} {release} Build {build}{revision}";
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Feedback: Windows version could not be read.", ex);
        }

        return "Windows " + Environment.OSVersion.Version;
    }

    /// <summary>How a send ended, so the user hears the real reason.</summary>
    internal enum FeedbackResult
    {
        Sent,
        TooMany,
        Failed,
    }

    /// <summary>Sends one feedback message to the endpoint.</summary>
    internal static async Task<FeedbackResult> SendAsync(string message, string contact, bool attachLog)
    {
        string log = string.Empty;
        if (attachLog)
        {
            try
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Machitan", "diagnostics.log");
                string all = await File.ReadAllTextAsync(path);
                log = all.Length > 200_000 ? all[^200_000..] : all;
            }
            catch (Exception ex)
            {
                Log.Warn("Feedback: diagnostics log could not be read.", ex);
            }
        }

        var payload = JsonSerializer.Serialize(new
        {
            message = message.Trim(),
            contact = contact.Trim(),
            version = typeof(FeedbackDialog).Assembly.GetName().Version?.ToString() ?? "unknown",
            windows = WindowsVersion(),
            log,
        });

        try
        {
            using var content = new StringContent(payload, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Http.PostAsync(Endpoint, content);
            Log.Info(response.IsSuccessStatusCode
                ? "Feedback sent."
                : $"Feedback endpoint answered {(int)response.StatusCode}.");
            return response.IsSuccessStatusCode
                ? FeedbackResult.Sent
                : (int)response.StatusCode == 429 ? FeedbackResult.TooMany : FeedbackResult.Failed;
        }
        catch (Exception ex)
        {
            Log.Warn("Feedback could not be sent.", ex);
            return FeedbackResult.Failed;
        }
    }
}
