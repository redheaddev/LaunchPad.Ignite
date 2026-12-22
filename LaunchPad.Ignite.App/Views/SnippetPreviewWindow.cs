using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Layout;

namespace LaunchPad.Ignite.App.Views;

public sealed class SnippetPreviewWindow : Window
{
    public SnippetPreviewWindow(string snippetName, string type, string script)
    {
        EscapeToClose.Attach(this);
        Title = $"Snippet: {snippetName}";
        Width = 720;
        Height = 480;
        MinWidth = 480;
        MinHeight = 300;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var content = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 0, 0, 10)
        };
        footer.Children.Add(new TextBlock
        {
            Text = type,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        });
        var copyStatus = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(copyStatus);
        var copy = new Button { Content = "Copy", MinWidth = 80 };
        copy.Click += async (_, _) =>
        {
            copy.IsEnabled = false;
            try
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard
                    ?? throw new InvalidOperationException("The system clipboard is not available.");
                await clipboard.SetTextAsync(script);
                copyStatus.Text = "Copied.";
            }
            catch (Exception exception)
            {
                copyStatus.Text = $"Copy failed: {exception.Message}";
            }
            finally
            {
                copy.IsEnabled = true;
            }
        };
        footer.Children.Add(copy);
        var close = new Button { Content = "Close", MinWidth = 80, IsDefault = true };
        close.Click += (_, _) => Close();
        footer.Children.Add(close);
        DockPanel.SetDock(footer, Dock.Top);
        content.Children.Add(footer);

        content.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBox
            {
                Text = script,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = Avalonia.Media.TextWrapping.NoWrap,
                FontFamily = "Cascadia Mono, Consolas"
            }
        });
        Content = content;
    }
}
