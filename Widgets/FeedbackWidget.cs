using System.Threading.Tasks;
using Machitan.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Machitan.Widgets;

/// <summary>
/// The feedback widget (Sam, 2026-12-22): write, optionally leave an email
/// and attach the diagnostics log, send. It lands in Sam's inbox through
/// the feedback endpoint; no mail client opens.
/// </summary>
internal sealed class FeedbackWidget : WidgetView
{
    private TextBox? _message;
    private TextBox? _contact;
    private CheckBox? _attachLog;
    private Button? _send;
    private TextBlock? _status;

    internal FeedbackWidget(ShellHost host, WidgetItem item)
        : base(host, item)
    {
    }

    internal override bool HasUserContent => _message is { Text.Length: > 0 };

    internal override double DesktopHeightDip => 240;

    internal override FrameworkElement Build()
    {
        _message = new TextBox
        {
            PlaceholderText = Strings.FbHint,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 80,
            MaxLength = 10_000,
        };
        _contact = new TextBox { PlaceholderText = Strings.FbContact };
        _attachLog = new CheckBox { Content = Strings.FbAttachLog };
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _send = new Button { Content = Strings.FbSend, HorizontalAlignment = HorizontalAlignment.Right };
        _send.Click += async (_, _) => await SendAsync();

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(_message);
        panel.Children.Add(_contact);
        panel.Children.Add(_attachLog);
        panel.Children.Add(_send);
        panel.Children.Add(_status);
        return panel;
    }

    internal override void FocusFirst() => _message?.Focus(FocusState.Programmatic);

    private async Task SendAsync()
    {
        if (_message is null || _contact is null || _attachLog is null || _send is null || _status is null
            || string.IsNullOrWhiteSpace(_message.Text))
        {
            return;
        }

        _send.IsEnabled = false;
        _status.Text = string.Empty;
        FeedbackDialog.FeedbackResult result = await FeedbackDialog.SendAsync(_message.Text, _contact.Text, _attachLog.IsChecked == true);
        _send.IsEnabled = true;
        _status.Text = result switch
        {
            FeedbackDialog.FeedbackResult.Sent => Strings.FbSent,
            FeedbackDialog.FeedbackResult.TooMany => Strings.FbTooMany,
            _ => Strings.FbFailed,
        };
        if (result == FeedbackDialog.FeedbackResult.Sent)
        {
            _message.Text = string.Empty;
        }
    }
}
