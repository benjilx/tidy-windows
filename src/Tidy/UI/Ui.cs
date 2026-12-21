using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;

namespace Tidy.UI;

/// Small builders, so the windows read as what they show.
static class Ui
{
    public static TextBlock Text(string text, string classes = "", bool wrap = false)
    {
        var t = new TextBlock { Text = text, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        if (classes.Length > 0) t.Classes.AddRange(classes.Split(' '));
        return t;
    }

    public static Button Button(string text, Action click, string classes = "")
    {
        var b = new Button { Content = text };
        return Wire(b, click, classes);
    }

    /// A button that is only a picture still has a name for screen readers and a tip for everyone.
    public static Button IconButton(string icon, string name, Action click, double size = 16)
    {
        var b = new Button { Content = new Icon(icon, size), Width = 32, Height = 32, Padding = new(0) };
        AutomationProperties.SetName(b, name);
        ToolTip.SetTip(b, name);
        return Wire(b, click, "quiet");
    }

    public static Button Wire(Button b, Action click, string classes)
    {
        if (classes.Length > 0) b.Classes.AddRange(classes.Split(' '));
        b.Click += (_, _) => click();
        return b;
    }

    public static StackPanel Stack(double gap, params Control[] kids) => Fill(new StackPanel { Spacing = gap }, kids);
    public static StackPanel Row(double gap, params Control[] kids) => Fill(new StackPanel { Spacing = gap, Orientation = Orientation.Horizontal }, kids);

    static StackPanel Fill(StackPanel p, Control[] kids) { p.Children.AddRange(kids); return p; }

    public static Grid Columns(string widths, params Control[] kids)
    {
        var g = new Grid { ColumnDefinitions = new(widths) };
        for (var i = 0; i < kids.Length; i++) { Grid.SetColumn(kids[i], i); g.Children.Add(kids[i]); }
        return g;
    }

    public static Border Card(Control child, Thickness? padding = null) => new() { Classes = { "card" }, Child = child, Padding = padding ?? new(0), ClipToBounds = true };

    /// Rows with a hairline between them, in one card.
    public static Border Rows(params Control[] rows)
    {
        var s = new StackPanel();
        for (var i = 0; i < rows.Length; i++)
        {
            if (i > 0) s.Children.Add(new Border { Classes = { "line" } });
            s.Children.Add(rows[i]);
        }
        return Card(s);
    }

    /// Icon, title and one line about it, and something on the right: how Windows 11 lays out a setting.
    public static Control Setting(string? icon, string title, string? detail, Control? right)
    {
        var words = Stack(1, Text(title));
        if (detail is not null) words.Children.Add(Text(detail, "small soft", wrap: true));
        words.VerticalAlignment = VerticalAlignment.Center;
        var side = right ?? new Panel();
        side.VerticalAlignment = VerticalAlignment.Center;
        side.Margin = side.Margin + new Thickness(16, 0, 0, 0);
        // a screen reader says what the button does and to what
        AutomationProperties.SetName(side, side is Button { Content: string does } and not ToggleSwitch ? $"{does}, {title}" : title);
        Control lead = icon is null ? new Panel() : new Icon(icon, 20) { Margin = new(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var g = Columns("Auto,*,Auto", lead, words, side);
        g.Margin = new(16, 12);
        g.MinHeight = 40;
        return g;
    }

    public static ToggleSwitch Switch(bool on, Action<bool> changed)
    {
        // the template keeps room for "On" and "Off" beside the switch; there is no label here
        var t = new ToggleSwitch { IsChecked = on, OnContent = null, OffContent = null, Margin = new(0, -4, -12, -4) };
        t.IsCheckedChanged += (_, _) => changed(t.IsChecked == true);
        return t;
    }

    public static T Themed<T>(this T c, AvaloniaProperty property, string resource) where T : Control
    {
        c[!property] = new DynamicResourceExtension(resource);
        return c;
    }
}
