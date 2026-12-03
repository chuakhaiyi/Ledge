namespace Ledge.App.Controls;

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ledge.App.Services;
using Ledge.Core.Models;
using Ledge.Core.Services;

/// <summary>Small glass dialogs for the Pro features, built like the attachment rename dialog.</summary>
internal static class Dialogs
{
    // ---- Building blocks -------------------------------------------------------------------

    internal static Window Create(string title, UIElement body, Window? owner, double width = 400)
    {
        // Ledge's own title bar: the dialog name on the left, a close button on the right.
        var caption = new DockPanel { Margin = new Thickness(0, -8, -10, 6) };
        var heading = Label(title, secondary: true, bottom: 0);
        heading.VerticalAlignment = VerticalAlignment.Center;
        var content = new DockPanel();
        DockPanel.SetDock(caption, Dock.Top);
        content.Children.Add(caption);
        content.Children.Add(body);
        var surface = new ContinuousSurface { Margin = new Thickness(12), Child = new Border { Padding = new Thickness(22, 20, 22, 20), Child = content } };
        surface.SetResourceReference(FrameworkElement.StyleProperty, "GlassSurface");
        var usableOwner = owner is { IsVisible: true } ? owner : null;
        var dialog = new Window
        {
            Title = title, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, Content = surface,
            Owner = usableOwner, ShowInTaskbar = usableOwner == null, Topmost = usableOwner?.Topmost ?? true,
            WindowStartupLocation = usableOwner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "BackgroundBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        WindowCaption.Apply(dialog, captionHeight: 54, resizable: false);
        var close = WindowCaption.Buttons(dialog, minimize: false, maximize: false);
        DockPanel.SetDock(close, Dock.Right);
        caption.Children.Add(close);
        caption.Children.Add(heading);
        return dialog;
    }

    internal static TextBlock Label(string text, bool secondary = false, double bottom = 10)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, bottom) };
        block.SetResourceReference(FrameworkElement.StyleProperty, secondary ? "SecondaryText" : "UIText");
        return block;
    }

    internal static TextBlock Heading(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 20, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        block.SetResourceReference(FrameworkElement.StyleProperty, "DisplayText");
        return block;
    }

    internal static Button Action(string label, bool primary = false)
    {
        var button = new Button { Content = label, Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(14, 6, 14, 6), MinWidth = 72 };
        button.SetResourceReference(FrameworkElement.StyleProperty, primary ? "PrimaryButton" : "IconButton");
        if (primary) button.IsDefault = true;
        return button;
    }

    internal static StackPanel Row(params UIElement[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        foreach (var child in children) row.Children.Add(child);
        return row;
    }

    internal static TextBox Input(string text = "")
    {
        var input = new TextBox { Text = text, Margin = new Thickness(0, 0, 0, 8) };
        input.SetResourceReference(FrameworkElement.StyleProperty, "SearchBox");
        return input;
    }

    private static PasswordBox Secret()
    {
        var box = new PasswordBox { Margin = new Thickness(0, 0, 0, 8), MaxLength = 256 };
        box.SetResourceReference(FrameworkElement.StyleProperty, "PasswordInput");
        return box;
    }

    private static TextBlock ErrorText()
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, "DestructiveTextBrush");
        return block;
    }

    private static void Show(TextBlock error, string message) { error.Text = message; error.Visibility = Visibility.Visible; }

    private static ComboBox Choices(IEnumerable<object> items, double width)
    {
        var box = new ComboBox { ItemsSource = items.ToList(), DisplayMemberPath = "Label", Width = width, Margin = new Thickness(0, 0, 8, 0) };
        box.SetResourceReference(FrameworkElement.StyleProperty, "SettingsComboBox");
        return box;
    }

    // ---- Pro ---------------------------------------------------------------------------------

    /// <summary>True when Pro is active; otherwise explains the feature and offers to buy or enter a key.</summary>
    public static bool RequirePro(Window? owner, ProFeature feature)
    {
        var pro = App.GetService<ProService>();
        if (pro.IsPro) return true;
        var panel = new StackPanel();
        panel.Children.Add(ProPill());
        panel.Children.Add(Heading($"Unlock {ProFeatures.TitleOf(feature)} with Ledge Pro"));
        panel.Children.Add(Label("One upgrade unlocks everything below. Everything you already use stays free.", secondary: true, bottom: 14));
        panel.Children.Add(ProFeatures.Grid(highlight: feature));
        panel.Children.Add(Reassurance("One-time purchase", "No account or subscription", "Notes stay on your PC"));
        var buy = Action("Buy Ledge Pro", primary: true);
        var key = Action("I have a key");
        var later = Action("Not now");
        panel.Children.Add(Row(later, key, buy));
        var dialog = Create("Ledge Pro", panel, owner, 580);
        var enterKey = false;
        buy.Click += (_, _) => OpenCheckout();
        key.Click += (_, _) => { enterKey = true; dialog.Close(); };
        later.Click += (_, _) => dialog.Close();
        dialog.ShowDialog();
        return enterKey ? EnterLicenseKey(owner) : pro.IsPro;
    }

    private static Border ProPill()
    {
        var text = new TextBlock { Text = "PRO", FontSize = 11, FontWeight = FontWeights.Bold };
        text.SetResourceReference(TextBlock.ForegroundProperty, "AccentReadableBrush");
        var pill = new Border { Child = text, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 2, 8, 2), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        pill.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        pill.SetResourceReference(Border.BackgroundProperty, "OverlayBrush");
        return pill;
    }

    private static WrapPanel Reassurance(params string[] points)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var point in points)
        {
            var tick = new TextBlock { Text = "\uE73E", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            tick.SetResourceReference(TextBlock.ForegroundProperty, "AccentReadableBrush");
            var label = Label(point, secondary: true, bottom: 0);
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 4) };
            item.Children.Add(tick);
            item.Children.Add(label);
            row.Children.Add(item);
        }
        return row;
    }

    public static void OpenCheckout()
    {
        try { Process.Start(new ProcessStartInfo(ProLicense.CheckoutUrl) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show("Ledge could not open your web browser. Visit:\n\n" + ProLicense.CheckoutUrl, "Ledge Pro", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>Asks for the licence key from the purchase email and activates it. Returns true when Pro is active.</summary>
    public static bool EnterLicenseKey(Window? owner)
    {
        var pro = App.GetService<ProService>();
        var panel = new StackPanel();
        panel.Children.Add(Heading("Activate Ledge Pro"));
        panel.Children.Add(Label("Paste the licence key from your purchase email. Ledge checks it once online; after that Pro works offline."));
        var input = Input();
        AutomationNamed(input, "Licence key");
        panel.Children.Add(input);
        var status = Label("", secondary: true, bottom: 0);
        var error = ErrorText();
        panel.Children.Add(status);
        panel.Children.Add(error);
        var activate = Action("Activate", primary: true);
        var cancel = Action("Cancel");
        panel.Children.Add(Row(cancel, activate));
        var dialog = Create("Ledge Pro", panel, owner, 440);
        cancel.Click += (_, _) => dialog.Close();
        activate.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) { Show(error, "Paste your licence key first."); return; }
            activate.IsEnabled = input.IsEnabled = false;
            error.Visibility = Visibility.Collapsed;
            status.Text = "Checking your key…";
            var result = await pro.ActivateAsync(input.Text);
            status.Text = "";
            if (result.Ok)
            {
                MessageBox.Show(dialog, result.Message, "Ledge Pro", MessageBoxButton.OK, MessageBoxImage.Information);
                dialog.DialogResult = true;
                return;
            }
            Show(error, result.Message);
            activate.IsEnabled = input.IsEnabled = true;
            input.Focus();
        };
        dialog.Loaded += (_, _) => input.Focus();
        dialog.ShowDialog();
        return pro.IsPro;
    }

    // ---- Locked notes ------------------------------------------------------------------------

    /// <summary>Asks for a password. With <paramref name="confirm"/>, it must be typed twice and the risk is explained.</summary>
    public static string? Password(Window? owner, string title, string message, bool confirm, Func<string, bool>? check = null)
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading(title));
        panel.Children.Add(Label(message));
        var first = Secret();
        AutomationNamed(first, "Password");
        panel.Children.Add(first);
        PasswordBox? second = null;
        if (confirm)
        {
            panel.Children.Add(Label("Type it again", secondary: true, bottom: 4));
            second = Secret();
            AutomationNamed(second, "Confirm password");
            panel.Children.Add(second);
        }
        var error = ErrorText();
        panel.Children.Add(error);
        var ok = Action(confirm ? "Lock note" : "Unlock", primary: true);
        var cancel = Action("Cancel");
        panel.Children.Add(Row(cancel, ok));
        var dialog = Create(title, panel, owner);
        string? result = null;
        cancel.Click += (_, _) => dialog.Close();
        ok.Click += (_, _) =>
        {
            if (confirm && first.Password.Length < 4) { Show(error, "Use at least 4 characters."); return; }
            if (second != null && first.Password != second.Password) { Show(error, "The two passwords are different."); return; }
            if (first.Password.Length == 0) { Show(error, "Type the password."); return; }
            if (check != null)
            {
                Mouse.OverrideCursor = Cursors.Wait;
                bool right;
                try { right = check(first.Password); } finally { Mouse.OverrideCursor = null; }
                if (!right) { Show(error, "That password is not right."); first.Clear(); first.Focus(); return; }
            }
            result = first.Password;
            dialog.DialogResult = true;
        };
        dialog.Loaded += (_, _) => first.Focus();
        dialog.ShowDialog();
        return result;
    }

    // ---- Reminders ---------------------------------------------------------------------------

    private sealed record Choice(string Label, object Value);

    /// <summary>Returns the chosen local time, DateTime.MinValue to remove the reminder, or null when cancelled.</summary>
    public static DateTime? Reminder(Window? owner, DateTime? currentUtc)
    {
        var now = DateTime.Now;
        var tomorrow = now.Date.AddDays(1);
        var evening = now.Hour < 17 ? now.Date.AddHours(18) : tomorrow.AddHours(18);
        var daysToMonday = ((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7;
        var nextMonday = now.Date.AddDays(daysToMonday == 0 ? 7 : daysToMonday).AddHours(9);
        var presets = new (string Label, DateTime When)[]
        {
            ("In 1 hour", now.AddHours(1)),
            (evening.Date == now.Date ? "This evening (6 PM)" : "Tomorrow evening (6 PM)", evening),
            ("Tomorrow morning (9 AM)", tomorrow.AddHours(9)),
            ($"Next week ({nextMonday:ddd} 9 AM)", nextMonday)
        };

        var panel = new StackPanel();
        panel.Children.Add(Heading("Remind me"));
        if (currentUtc is { } current) panel.Children.Add(Label($"Current reminder: {current.ToLocalTime():dddd d MMMM, h:mm tt}", secondary: true));
        panel.Children.Add(Label("The note pops up at that time while Ledge is running. If your PC is off, it pops up the next time Ledge starts.", secondary: true));
        DateTime? result = null;
        var dialog = Create("Reminder", panel, owner);
        foreach (var (label, when) in presets)
        {
            var button = Action(label);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 0, 0, 6);
            button.Click += (_, _) => { result = when; dialog.DialogResult = true; };
            panel.Children.Add(button);
        }
        panel.Children.Add(Label("Or pick a day and time", secondary: true, bottom: 6));
        var start = (currentUtc?.ToLocalTime() ?? now.AddHours(1));
        var days = Enumerable.Range(0, 366).Select(i => now.Date.AddDays(i))
            .Select(d => new Choice(d == now.Date ? "Today" : d == tomorrow ? "Tomorrow" : d.ToString("ddd d MMM yyyy"), d)).ToList();
        var times = Enumerable.Range(0, 96).Select(i => TimeSpan.FromMinutes(i * 15))
            .Select(t => new Choice(DateTime.Today.Add(t).ToString("h:mm tt"), t)).ToList();
        var day = Choices(days, 170);
        var time = Choices(times, 120);
        AutomationNamed(day, "Reminder day");
        AutomationNamed(time, "Reminder time");
        day.SelectedItem = days.FirstOrDefault(d => (DateTime)d.Value == start.Date) ?? days[0];
        var slot = TimeSpan.FromMinutes(Math.Ceiling(start.TimeOfDay.TotalMinutes / 15) * 15 % (24 * 60));
        time.SelectedItem = times.First(t => (TimeSpan)t.Value == slot);
        panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { day, time } });
        var error = ErrorText();
        panel.Children.Add(error);
        var set = Action("Set reminder", primary: true);
        var cancel = Action("Cancel");
        var buttons = Row(cancel, set);
        if (currentUtc != null)
        {
            var remove = Action("Remove reminder");
            remove.Click += (_, _) => { result = DateTime.MinValue; dialog.DialogResult = true; };
            buttons.Children.Insert(0, remove);
        }
        panel.Children.Add(buttons);
        cancel.Click += (_, _) => dialog.Close();
        set.Click += (_, _) =>
        {
            var when = ((DateTime)((Choice)day.SelectedItem).Value).Add((TimeSpan)((Choice)time.SelectedItem).Value);
            if (when <= DateTime.Now) { Show(error, "That time has already passed. Pick a later time."); return; }
            result = when;
            dialog.DialogResult = true;
        };
        dialog.ShowDialog();
        return result;
    }

    // ---- Tags and colours --------------------------------------------------------------------

    public static string[]? Tags(Window? owner, string[]? current)
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("Tags"));
        panel.Children.Add(Label("Separate tags with commas or spaces, for example: work, ideas, home. Search for #work in All Notes to find tagged notes."));
        var input = Input(string.Join(", ", current ?? []));
        AutomationNamed(input, "Tags");
        panel.Children.Add(input);
        var save = Action("Save", primary: true);
        var cancel = Action("Cancel");
        panel.Children.Add(Row(cancel, save));
        var dialog = Create("Tags", panel, owner);
        string[]? result = null;
        cancel.Click += (_, _) => dialog.Close();
        save.Click += (_, _) => { result = NoteTags.Normalize(NoteTags.Parse(input.Text)); dialog.DialogResult = true; };
        dialog.Loaded += (_, _) => { input.Focus(); input.CaretIndex = input.Text.Length; };
        dialog.ShowDialog();
        return result;
    }

    /// <summary>Ready-made colours offered under the picker: the note colours plus a few brighter ones.</summary>
    private static IEnumerable<Color> NoteSwatches() => NoteColorExtensions.Presets.Select(p => ToColor(p.Hex))
        .Concat(new[] { "#F4A261", "#E76F51", "#E9C46A", "#8AB17D", "#2A9D8F", "#6D9DC5", "#B388EB", "#F28482" }.Select(ToColor));

    private static Color ToColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static string? CustomColor(Window? owner, string current)
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("Custom colour"));
        panel.Children.Add(Label("Drag in the square and along the rainbow bar, or tap a swatch. Text on the note turns dark or light by itself so it stays readable.", secondary: true, bottom: 14));
        var picker = new ColorPicker(ToColor(current.ToHex()), NoteSwatches());
        var sample = new TextBlock { Text = "Sample note text", Margin = new Thickness(14, 12, 14, 12), FontSize = 14 };
        var preview = new ContinuousSurface { CornerRadius = new CornerRadius(14), PaperTexture = true, Margin = new Thickness(0, 6, 0, 0), Child = sample, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationNamed(preview, "Preview");
        panel.Children.Add(picker);
        panel.Children.Add(preview);
        void Refresh(Color color)
        {
            preview.Background = new SolidColorBrush(color);
            sample.Foreground = new SolidColorBrush(ToColor(ColorPicker.Hex(color).ToForegroundHex()));
        }
        picker.ColorChanged += Refresh;
        Refresh(picker.Color);
        var apply = Action("Use colour", primary: true);
        var cancel = Action("Cancel");
        panel.Children.Add(Row(cancel, apply));
        var dialog = Create("Colour", panel, owner, 410);
        string? result = null;
        cancel.Click += (_, _) => dialog.Close();
        apply.Click += (_, _) => { result = ColorPicker.Hex(picker.Color); dialog.DialogResult = true; };
        dialog.ShowDialog();
        return result;
    }

    // ---- Custom theme (Pro) ------------------------------------------------------------------

    /// <summary>Lets a Pro user design a theme from a background colour, an accent colour and a pattern. Null when cancelled.</summary>
    public static (string Background, string Accent, ThemeTexture Texture)? CustomTheme(Window? owner, string background, string accent, ThemeTexture texture)
    {
        var colors = new[] { ToColor(background), ToColor(accent) };
        var editing = 0; // 0 = background, 1 = accent
        var panel = new StackPanel();
        panel.Children.Add(Heading("Design your theme"));
        panel.Children.Add(Label("Pick a background and an accent colour. Ledge chooses readable text colours for you.", secondary: true, bottom: 14));

        var targets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        RadioButton Target(string text, int index)
        {
            var dot = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(1) };
            dot.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(dot);
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            var button = new RadioButton { Content = content, GroupName = "ThemeTarget", IsChecked = index == 0, Tag = dot };
            button.SetResourceReference(FrameworkElement.StyleProperty, "NavigationButton");
            AutomationNamed(button, text);
            targets.Children.Add(button);
            return button;
        }
        var backgroundTarget = Target("Background", 0);
        var accentTarget = Target("Accent colour", 1);
        panel.Children.Add(targets);

        var picker = new ColorPicker(colors[0], new[] { "#FFFFFF", "#F3EFE6", "#E9EEF3", "#E8F1E4", "#F6E7EA", "#2B2D31", "#1B2433", "#1E2B24", "#3A2A35",
            "#A45423", "#2F6F8F", "#3E7C4F", "#7A4FA3", "#B23A48", "#C2872E" }.Select(ToColor));
        panel.Children.Add(picker);

        panel.Children.Add(Label("Pattern", bottom: 6));
        var patterns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var patternOptions = new List<(RadioButton Option, ThemeTexture Value)>();
        foreach (var (label, value) in new[] { ("None", ThemeTexture.None), ("Paper", ThemeTexture.Paper), ("Stars", ThemeTexture.Stars) })
        {
            var option = new RadioButton { Content = label, GroupName = "ThemePattern", IsChecked = value == texture };
            option.SetResourceReference(FrameworkElement.StyleProperty, "NavigationButton");
            patternOptions.Add((option, value));
            patterns.Children.Add(option);
        }
        panel.Children.Add(patterns);

        // Preview: a small Ledge window in the chosen colours.
        var title = new TextBlock { Text = "Ledge", FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var line = new TextBlock { Text = "Your notes", Margin = new Thickness(0, 6, 0, 0) };
        var pill = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(14, 0, 0, 0),
            Child = new TextBlock { Text = "Settings", Foreground = Brushes.White } };
        var link = new TextBlock { Text = "Accent text", Margin = new Thickness(0, 6, 0, 0) };
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(title);
        header.Children.Add(pill);
        var previewContent = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
        previewContent.Children.Add(header);
        previewContent.Children.Add(line);
        previewContent.Children.Add(link);
        var preview = new ContinuousSurface { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Child = previewContent, Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationNamed(preview, "Theme preview");
        panel.Children.Add(preview);

        void Refresh()
        {
            var bg = colors[0];
            var dark = CustomPalette.IsDark(bg);
            var safeAccent = CustomPalette.ButtonSafe(colors[1]);
            preview.Background = new SolidColorBrush(bg);
            preview.Decoration = ThemeArt.For(texture, dark);
            preview.BorderBrush = new SolidColorBrush(CustomPalette.Mix(bg, dark ? Colors.White : Colors.Black, .14));
            var text = new SolidColorBrush(dark ? ToColor("#EEEDE9") : ToColor("#24272B"));
            title.Foreground = line.Foreground = text;
            pill.Background = new SolidColorBrush(safeAccent);
            link.Foreground = new SolidColorBrush(CustomPalette.Readable(safeAccent, bg));
            ((Border)backgroundTarget.Tag).Background = new SolidColorBrush(colors[0]);
            ((Border)accentTarget.Tag).Background = new SolidColorBrush(colors[1]);
        }
        picker.ColorChanged += color => { colors[editing] = color; Refresh(); };
        foreach (var (option, value) in patternOptions) option.Checked += (_, _) => { texture = value; Refresh(); };
        backgroundTarget.Checked += (_, _) => { editing = 0; picker.Color = colors[0]; };
        accentTarget.Checked += (_, _) => { editing = 1; picker.Color = colors[1]; };
        Refresh();

        var use = Action("Use theme", primary: true);
        var cancel = Action("Cancel");
        panel.Children.Add(Row(cancel, use));
        var dialog = Create("Custom theme", panel, owner, 410);
        (string, string, ThemeTexture)? result = null;
        cancel.Click += (_, _) => dialog.Close();
        use.Click += (_, _) => { result = (ColorPicker.Hex(colors[0]), ColorPicker.Hex(colors[1]), texture); dialog.DialogResult = true; };
        dialog.ShowDialog();
        return result;
    }

    // ---- Messages ----------------------------------------------------------------------------

    /// <summary>A short message in Ledge's own window, in place of the plain Windows message box.</summary>
    public static void Info(Window? owner, string title, string message)
    {
        var icon = new TextBlock { Text = "\uE72E", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentReadableBrush");
        var badge = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Child = icon, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        badge.SetResourceReference(Border.BackgroundProperty, "OverlayBrush");
        var text = new StackPanel();
        text.Children.Add(Heading(title));
        text.Children.Add(Label(message, bottom: 0));
        var body = new DockPanel();
        DockPanel.SetDock(badge, Dock.Left);
        body.Children.Add(badge);
        body.Children.Add(text);
        var ok = Action("OK", primary: true);
        var panel = new StackPanel();
        panel.Children.Add(body);
        panel.Children.Add(Row(ok));
        var dialog = Create(title, panel, owner, 420);
        ok.Click += (_, _) => dialog.Close();
        dialog.ShowDialog();
    }

    // ---- Version history ---------------------------------------------------------------------

    public static NoteVersion? VersionHistory(Window? owner, IReadOnlyList<NoteVersion> versions)
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading("Version history"));
        const string howItWorks = "Ledge saves a copy of this note when you start changing it again after at least 10 minutes away from it. Each copy shows the note as it was just before that change.";
        if (versions.Count == 0)
        {
            panel.Children.Add(Label("No earlier versions yet. " + howItWorks));
            var close = Action("Close", primary: true);
            panel.Children.Add(Row(close));
            var empty = Create("Version history", panel, owner);
            close.Click += (_, _) => empty.Close();
            empty.ShowDialog();
            return null;
        }
        panel.Children.Add(Label(howItWorks + " Restoring one keeps your current text as a copy too, so nothing is lost.", secondary: true, bottom: 12));
        var list = new ListBox { MaxHeight = 196, Margin = new Thickness(0, 0, 0, 10) };
        list.SetResourceReference(FrameworkElement.StyleProperty, "CardList");
        foreach (var version in versions)
        {
            var when = new TextBlock { Text = $"{version.SavedAt.ToLocalTime():ddd d MMM yyyy, h:mm tt}", FontWeight = FontWeights.SemiBold };
            when.SetResourceReference(FrameworkElement.StyleProperty, "UIText");
            var start = new TextBlock { Text = FirstLine(version.Text), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Margin = new Thickness(0, 2, 0, 0) };
            start.SetResourceReference(FrameworkElement.StyleProperty, "SecondaryText");
            var content = new StackPanel();
            content.Children.Add(when);
            content.Children.Add(start);
            var item = new ListBoxItem { Content = content, Tag = version };
            item.SetResourceReference(FrameworkElement.StyleProperty, "CardListItem");
            AutomationNamed(item, $"{when.Text}: {start.Text}");
            list.Items.Add(item);
        }
        AutomationNamed(list, "Earlier versions");
        var preview = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Height = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true
        };
        preview.SetResourceReference(FrameworkElement.StyleProperty, "SearchBox");
        AutomationNamed(preview, "Version text");
        panel.Children.Add(list);
        panel.Children.Add(Label("This version", secondary: true, bottom: 4));
        panel.Children.Add(preview);
        var restore = Action("Restore this version", primary: true);
        var cancel = Action("Close");
        panel.Children.Add(Row(cancel, restore));
        var dialog = Create("Version history", panel, owner, 520);
        NoteVersion? result = null;
        list.SelectionChanged += (_, _) => preview.Text = (list.SelectedItem as ListBoxItem)?.Tag is NoteVersion v ? v.Text : "";
        list.SelectedIndex = 0;
        cancel.Click += (_, _) => dialog.Close();
        restore.Click += (_, _) => { result = (list.SelectedItem as ListBoxItem)?.Tag as NoteVersion; dialog.DialogResult = result != null; };
        dialog.ShowDialog();
        return result;
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "(empty)";
        return line.Length > 40 ? line[..40] + "…" : line;
    }

    private static void AutomationNamed(DependencyObject element, string name)
        => System.Windows.Automation.AutomationProperties.SetName(element, name);
}
