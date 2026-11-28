namespace Ledge.App.Controls;

using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Ledge.Core.Models;

public sealed partial class NoteDocumentBox
{
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Hyperlink, object> _wiredLinks = new();
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, object> _wiredAttachments = new();
    private bool _detectingLinks;
    private static readonly Regex WebAddress = new(@"\b(?:https?://|www\.)[^\s<>""\uFFFC]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static bool TryWebUri(string? value, out Uri uri)
    {
        uri = null!;
        return Uri.TryCreate(value, UriKind.Absolute, out uri!) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && !string.IsNullOrEmpty(uri.Host);
    }

    private void InitializeLinks()
    {
        KeyUp += (_, e) => { if (e.Key is Key.Space or Key.Enter or Key.Tab) DetectLinks(); };
        LostKeyboardFocus += (_, _) => DetectLinks();
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            Hyperlink? clicked = null;
            for (var source = e.OriginalSource as DependencyObject; source != null;)
            {
                if (source is Hyperlink link)
                {
                    clicked = link;
                    break;
                }
                source = source is FrameworkContentElement content ? content.Parent :
                    source is Visual ? VisualTreeHelper.GetParent(source) : null;
            }
            if (clicked == null)
                for (var element = GetPositionFromPoint(e.GetPosition(this), false)?.Parent as FrameworkContentElement;
                     element != null; element = element.Parent as FrameworkContentElement)
                    if (element is Hyperlink link) { clicked = link; break; }
            if (clicked == null) return;
            if (TryWebUri(clicked.NavigateUri?.AbsoluteUri, out var uri)) OpenTarget(uri.AbsoluteUri);
            e.Handled = true;
        };
    }

    private Hyperlink CreateLink(string label, Uri uri)
    {
        var link = new Hyperlink(new Run(label)) { NavigateUri = uri };
        WireLink(link);
        return link;
    }

    private void WireLinks()
    {
        foreach (var link in Document.Blocks.OfType<Paragraph>().SelectMany(p => Leaves(p.Inlines)).OfType<Hyperlink>()) WireLink(link);
    }

    private void WireLink(Hyperlink link)
    {
        if (_wiredLinks.TryGetValue(link, out _)) return;
        _wiredLinks.Add(link, new object());
        link.Foreground = new SolidColorBrush(Color.FromRgb(35, 108, 205));
        link.TextDecorations = TextDecorations.Underline;
        link.Cursor = Cursors.Hand;
        link.ToolTip = link.NavigateUri?.AbsoluteUri;
        link.RequestNavigate += (_, e) => { if (TryWebUri(e.Uri.AbsoluteUri, out var uri)) OpenTarget(uri.AbsoluteUri); e.Handled = true; };
        var menu = NewInlineMenu();
        AddAction(menu, "Open link", () => { if (TryWebUri(link.NavigateUri?.AbsoluteUri, out var uri)) OpenTarget(uri.AbsoluteUri); });
        AddAction(menu, "Rename link", () =>
        {
            var label = AskLabel(new TextRange(link.ContentStart, link.ContentEnd).Text);
            if (label == null) return;
            var uri = link.NavigateUri;
            BeginChange();
            try
            {
                var position = link.ElementStart;
                new TextRange(link.ElementStart, link.ElementEnd).Text = "";
                var renamed = new Hyperlink(new Run(label), position) { NavigateUri = uri };
                WireLink(renamed);
            }
            finally { EndChange(); }
        });
        AddAction(menu, "Copy link", () => { if (link.NavigateUri != null) Clipboard.SetText(link.NavigateUri.AbsoluteUri); });
        menu.Items.Add(new Separator());
        AddAction(menu, "Remove link", () =>
        {
            BeginChange();
            try
            {
                var label = new TextRange(link.ContentStart, link.ContentEnd).Text;
                new TextRange(link.ElementStart, link.ElementEnd).Text = label;
            }
            finally { EndChange(); }
        });
        link.ContextMenu = menu;
    }

    public void DetectLinks()
    {
        if (_detectingLinks) return;
        _detectingLinks = true;
        var wasLoading = _loading;
        _loading = true;
        try
        {
            var matches = Document.Blocks.OfType<Paragraph>().SelectMany(p => Leaves(p.Inlines)).OfType<Run>()
                .SelectMany(run => WebAddress.Matches(run.Text).Cast<Match>().Select(match => (run, match.Index, Value: match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}'))))
                .Where(m => TryWebUri(m.Value.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + m.Value : m.Value, out _)).ToList();
            if (matches.Count == 0) return;
            var start = IndexOf(Selection.Start);
            var length = SelectionLength;
            BeginChange();
            try
            {
                foreach (var match in matches.AsEnumerable().Reverse())
                {
                    var from = match.run.ContentStart.GetPositionAtOffset(match.Index)!;
                    var to = from.GetPositionAtOffset(match.Value.Length)!;
                    var uri = new Uri(match.Value.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + match.Value : match.Value);
                    var link = new Hyperlink(from, to) { NavigateUri = uri };
                    WireLink(link);
                }
                Select(start, length);
            }
            finally { EndChange(); }
        }
        finally
        {
            _loading = wasLoading;
            _detectingLinks = false;
        }
        if (!_loading) ContentEdited?.Invoke();
    }

    public async Task InsertAttachmentAsync(string path)
    {
        if (Attachments == null) throw new InvalidOperationException("Attachment storage is not ready.");
        var position = CaretPosition;
        var file = await Attachments.SaveAsync(path);
        ApplyTemplate();
        BeginChange();
        try
        {
            var container = CreateAttachmentInline(new NotePart(Path.GetFileName(path), AttachmentFile: file), position);
            CaretPosition = container.ElementEnd;
        }
        finally { EndChange(); }
        ContentEdited?.Invoke();
    }

    private InlineUIContainer CreateAttachmentInline(NotePart part, TextPointer? position = null)
    {
        var host = new Grid { Children = { CreateAttachment(part) } };
        var container = position == null ? new InlineUIContainer(host) : new InlineUIContainer(host, position);
        container.BaselineAlignment = BaselineAlignment.Center;
        container.Tag = part;
        WireAttachment((Button)host.Children[0], container);
        return container;
    }

    private Button CreateAttachment(NotePart part)
    {
        var button = new Button
        {
            Content = "📎 " + part.Text, ToolTip = "Open attached file; right-click to rename or remove",
            Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 3, 0, 3),
            MaxWidth = Math.Max(40, ActualWidth - 12), Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        return button;
    }

    private void WireAttachment(Button button, InlineUIContainer container)
    {
        if (_wiredAttachments.TryGetValue(button, out _)) return;
        _wiredAttachments.Add(button, new object());
        // WPF undo restores the button without its style or foreground binding.
        if (TryFindResource("NoteAttachmentButton") is Style style) button.Style = style;
        button.SetBinding(ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });
        NotePart Part() => (NotePart)container.Tag;
        void Open()
        {
            try
            {
                var path = Attachments?.Resolve(Part().AttachmentFile!) ?? throw new IOException("Attachment storage is not ready.");
                if (!File.Exists(path)) throw new FileNotFoundException("This attachment is missing. Please attach the file again.");
                OpenTarget(path);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to open attachment"); }
        }
        button.Click += (_, _) => Open();
        var menu = NewInlineMenu();
        AddAction(menu, "Open attachment", Open);
        AddAction(menu, "Rename attachment", () =>
        {
            var part = Part();
            var label = AskLabel(part.Text);
            if (label == null) return;
            BeginChange();
            try
            {
                var position = container.ElementStart;
                new TextRange(container.ElementStart, container.ElementEnd).Text = "";
                CreateAttachmentInline(part with { Text = label }, position);
            }
            finally { EndChange(); }
        });
        menu.Items.Add(new Separator());
        AddAction(menu, "Remove attachment", () =>
        {
            BeginChange();
            try { new TextRange(container.ElementStart, container.ElementEnd).Text = ""; }
            finally { EndChange(); }
        });
        ((MenuItem)menu.Items[^1]).Tag = "Destructive";
        button.ContextMenu = menu;
        System.Windows.Automation.AutomationProperties.SetName(button, Part().Text);
    }

    private static ContextMenu NewInlineMenu()
    {
        var menu = new ContextMenu();
        AppMenus.EnableOverlayDismissal(menu);
        return menu;
    }

    private static void AddAction(ContextMenu menu, string label, Action action)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private void OpenTarget(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Unable to open"); }
    }

    private string? AskLabel(string current)
    {
        var input = new TextBox { Text = current, Margin = new Thickness(0, 8, 0, 16), MaxLength = 200 };
        input.SetResourceReference(StyleProperty, "SearchBox");
        var save = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(16, 6, 16, 6), HorizontalAlignment = HorizontalAlignment.Right };
        save.SetResourceReference(StyleProperty, "PrimaryButton");
        var panel = new StackPanel { Margin = new Thickness(20), Children = { new TextBlock { Text = "Display name" }, input, save } };
        var surface = new ContinuousSurface { Margin = new Thickness(12), Child = panel };
        surface.SetResourceReference(StyleProperty, "GlassSurface");
        var dialog = new Window { Title = "Rename", Width = 360, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = surface, ShowInTaskbar = false };
        dialog.SetResourceReference(BackgroundProperty, "BackgroundBrush");
        dialog.SetResourceReference(ForegroundProperty, "PrimaryTextBrush");
        save.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(input.Text)) dialog.DialogResult = true; };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }
}
