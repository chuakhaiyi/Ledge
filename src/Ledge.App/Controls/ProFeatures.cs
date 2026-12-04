namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

/// <summary>The Pro features, shown as a grid of cards instead of a text list.</summary>
internal enum ProFeature { Backups, Reminders, Tags, Lock, Looks, Portable }

internal static class ProFeatures
{
    private static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private static readonly (ProFeature Key, string Glyph, string Title, string Benefit)[] All =
    [
        (ProFeature.Backups, "", "Backups & history", "A copy every day, and earlier versions of each note to restore."),
        (ProFeature.Reminders, "", "Reminders", "A note pops up on screen at the time you choose."),
        (ProFeature.Tags, "", "Tags", "Label notes like #work and filter All Notes by tag."),
        (ProFeature.Lock, "", "Locked notes", "Encrypt a note's text behind a password."),
        (ProFeature.Looks, "", "Colours & themes", "Any note colour, Paper and Midnight themes, or design your own."),
        (ProFeature.Portable, "", "Portable mode", "Keep Ledge and your notes on a USB stick."),
    ];

    public static string TitleOf(ProFeature feature) => All.First(f => f.Key == feature).Title;

    /// <summary>Two columns of cards. <paramref name="highlight"/> gets an accent edge; <paramref name="owned"/> adds an "Included" tick.</summary>
    public static UIElement Grid(ProFeature? highlight = null, bool owned = false)
    {
        var grid = new UniformGrid { Columns = 2 };
        foreach (var feature in All) grid.Children.Add(Card(feature, feature.Key == highlight, owned));
        return grid;
    }

    private static Border Card((ProFeature Key, string Glyph, string Title, string Benefit) feature, bool highlight, bool owned)
    {
        var icon = new TextBlock { Text = feature.Glyph, FontFamily = Icons, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentReadableBrush");
        var badge = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Child = icon, VerticalAlignment = VerticalAlignment.Top };
        badge.SetResourceReference(Border.BackgroundProperty, "OverlayBrush");

        var title = new TextBlock { Text = feature.Title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        title.SetResourceReference(FrameworkElement.StyleProperty, "UIText");
        var titleRow = new DockPanel { LastChildFill = true };
        if (owned)
        {
            var tick = new TextBlock { Text = "", FontFamily = Icons, FontSize = 12, Margin = new Thickness(6, 2, 0, 0), ToolTip = "Included" };
            tick.SetResourceReference(TextBlock.ForegroundProperty, "AccentReadableBrush");
            DockPanel.SetDock(tick, Dock.Right);
            titleRow.Children.Add(tick);
        }
        titleRow.Children.Add(title);

        var benefit = new TextBlock { Text = feature.Benefit, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 3, 0, 0) };
        benefit.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryText");

        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        text.Children.Add(titleRow);
        text.Children.Add(benefit);

        var layout = new DockPanel();
        DockPanel.SetDock(badge, Dock.Left);
        layout.Children.Add(badge);
        layout.Children.Add(text);

        var card = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(12), Margin = new Thickness(0, 0, 8, 8),
            BorderThickness = new Thickness(highlight ? 1.5 : 1), Child = layout
        };
        card.SetResourceReference(Border.BackgroundProperty, "OverlayBrush");
        card.SetResourceReference(Border.BorderBrushProperty, highlight ? "AccentBrush" : "BorderBrush");
        System.Windows.Automation.AutomationProperties.SetName(card, $"{feature.Title}: {feature.Benefit}");
        return card;
    }
}
