namespace Ledge.App.Controls;

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ledge.App.Services;
using Ledge.Core.Models;

public sealed partial class NoteDocumentBox : RichTextBox
{
    private bool _loading;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Image, object> _wiredImages = new();
    public NoteImages? Images { get; set; }
    public NoteAttachments? Attachments { get; set; }
    public event Action? ContentEdited;

    public NoteDocumentBox()
    {
        IsDocumentEnabled = true;
        Document.PagePadding = new Thickness(0);
        Document.Resources.Add(typeof(Paragraph), new Style(typeof(Paragraph))
        { Setters = { new Setter(Block.MarginProperty, new Thickness(0)) } });
        TextChanged += (_, e) =>
        {
            // WPF recreates inline controls during undo and redo. New inlines are wired at creation.
            if (e.UndoAction is UndoAction.Undo or UndoAction.Redo)
            {
                foreach (var paragraph in Document.Blocks.OfType<Paragraph>())
                    foreach (var container in Leaves(paragraph.Inlines).OfType<InlineUIContainer>())
                        if (container.Tag is NotePart part && container.Child is Grid host)
                        {
                            if (host.Children.Count == 0) host.Children.Add(part.AttachmentFile != null ? CreateAttachment(part) : CreateImage(part));
                            if (host.Children[0] is Image image) WireImage(image);
                            if (part.AttachmentFile != null && host.Children[0] is Button button) WireAttachment(button, container);
                        }
                WireLinks();
            }
            if (!_loading) ContentEdited?.Invoke();
        };
        SizeChanged += (_, _) =>
        {
            foreach (var paragraph in Document.Blocks.OfType<Paragraph>())
                foreach (var container in Leaves(paragraph.Inlines).OfType<InlineUIContainer>())
                    if (container.Child is Grid host)
                        foreach (FrameworkElement element in host.Children) element.MaxWidth = Math.Max(40, ActualWidth - 12);
        };
        DataObject.AddPastingHandler(this, OnPaste);
        AllowDrop = false;
        InitializeLinks();
        // Persist only text and images; block commands that introduce unsupported list/table formatting.
        CommandManager.AddPreviewExecutedHandler(this, (_, e) =>
        {
            if (e.Command is RoutedCommand command && command.OwnerType == typeof(EditingCommands) &&
                (command.Name.StartsWith("Toggle") || command.Name.StartsWith("Align") ||
                 command.Name.Contains("Indent") || command.Name.Contains("Font") || command.Name.Contains("List"))) e.Handled = true;
        });
    }

    private static IEnumerable<Inline> Leaves(InlineCollection inlines)
    {
        foreach (var inline in inlines)
            if (inline is Span span && inline is not Hyperlink) { foreach (var leaf in Leaves(span.Inlines)) yield return leaf; }
            else yield return inline;
    }

    public NotePart[] ReadContent()
    {
        var parts = new List<NotePart>();
        var text = new System.Text.StringBuilder();
        var hasText = false;
        void FlushText()
        {
            if (!hasText) return;
            parts.Add(new NotePart(text.ToString()));
            text.Clear();
            hasText = false;
        }
        foreach (var paragraph in Document.Blocks.OfType<Paragraph>())
        {
            if (paragraph != Document.Blocks.FirstBlock) { text.Append('\n'); hasText = true; }
            foreach (var inline in Leaves(paragraph.Inlines))
                if (inline is Run run) { text.Append(run.Text); hasText = true; }
                else if (inline is Hyperlink link)
                {
                    FlushText();
                    parts.Add(new NotePart(new TextRange(link.ContentStart, link.ContentEnd).Text, Link: link.NavigateUri?.AbsoluteUri));
                }
                else if (inline is LineBreak) { text.Append('\n'); hasText = true; }
                else if (inline is InlineUIContainer { Tag: NotePart part }) { FlushText(); parts.Add(part); }
        }
        FlushText();
        return parts.ToArray();
    }

    // Plain-text coordinates keep list handling and callers independent of WPF's formatting symbols.
    public string Text
    {
        get => string.Concat(ReadContent().Select(p => p.ImageFile == null && p.AttachmentFile == null ? p.Text : "\uFFFC"));
        set => LoadContent([new NotePart(value)]);
    }
    public int SelectionLength => Math.Abs(IndexOf(Selection.End) - IndexOf(Selection.Start));
    public int CaretIndex { get => IndexOf(CaretPosition); set => CaretPosition = PositionAt(value); }

    private IEnumerable<(TextPointer Start, TextPointer End, string Text)> Segments()
    {
        foreach (var paragraph in Document.Blocks.OfType<Paragraph>())
        {
            if (paragraph != Document.Blocks.FirstBlock)
                yield return (paragraph.ElementStart, paragraph.ContentStart, "\n");
            foreach (var inline in Leaves(paragraph.Inlines))
                if (inline is Run run) yield return (run.ContentStart, run.ContentEnd, run.Text);
                else if (inline is Hyperlink link)
                {
                    // Braces matter: without them the branches below bound to the inner if and images/line breaks were skipped.
                    foreach (var child in Leaves(link.Inlines))
                        if (child is Run linkedRun) yield return (linkedRun.ContentStart, linkedRun.ContentEnd, linkedRun.Text);
                }
                else if (inline is LineBreak) yield return (inline.ElementStart, inline.ElementEnd, "\n");
                else if (inline is InlineUIContainer) yield return (inline.ElementStart, inline.ElementEnd, "\uFFFC");
        }
    }

    private int IndexOf(TextPointer pointer)
    {
        var index = 0;
        foreach (var segment in Segments())
        {
            if (pointer.CompareTo(segment.Start) <= 0) return index;
            if (pointer.CompareTo(segment.End) < 0) return index + Math.Min(segment.Text.Length, segment.Start.GetOffsetToPosition(pointer));
            index += segment.Text.Length;
        }
        return index;
    }

    private TextPointer PositionAt(int index)
    {
        index = Math.Clamp(index, 0, Text.Length);
        foreach (var segment in Segments())
        {
            if (index <= segment.Text.Length)
            {
                if (index != segment.Text.Length) return segment.Start.GetPositionAtOffset(index, LogicalDirection.Forward)!;
                return segment.End.Parent is Run { Parent: Hyperlink link } run && ReferenceEquals(link.Inlines.LastInline, run)
                    ? link.ElementEnd : segment.End;
            }
            index -= segment.Text.Length;
        }
        return Document.ContentEnd;
    }

    public void Select(int start, int length) => Selection.Select(PositionAt(start), PositionAt(start + length));
    public string SelectedText { get => Selection.Text; set => Selection.Text = value; }

    public void LoadContent(NotePart[] parts)
    {
        _loading = true;
        try
        {
            Document.Blocks.Clear();
            var paragraph = new Paragraph { Margin = new Thickness(0) };
            Document.Blocks.Add(paragraph);
            foreach (var part in parts)
                if (part.AttachmentFile != null) paragraph.Inlines.Add(CreateAttachmentInline(part));
                else if (part.ImageFile != null) paragraph.Inlines.Add(CreateImageInline(part));
                else if (TryWebUri(part.Link, out var uri)) paragraph.Inlines.Add(CreateLink(part.Text, uri));
                else paragraph.Inlines.Add(new Run(part.Text));
            DetectLinks();
        }
        finally { _loading = false; }
        ContentEdited?.Invoke();
    }

    private InlineUIContainer CreateImageInline(NotePart part, TextPointer? position = null)
    {
        // Undo copies inline metadata directly, while newer WPF readers may discard serialized bitmap sources.
        var host = new Grid { Children = { CreateImage(part) } };
        var container = position == null ? new InlineUIContainer(host) : new InlineUIContainer(host, position);
        container.Tag = part;
        return container;
    }

    private FrameworkElement CreateImage(NotePart part)
    {
        var image = new Image { Stretch = Stretch.Uniform, Width = double.IsFinite(part.Width) ? Math.Clamp(part.Width, 40, 1200) : 240,
            ToolTip = "Click to view full size; right-click for image options", Cursor = Cursors.Hand, Tag = part.ImageFile };
        image.MaxWidth = Math.Max(40, ActualWidth - 12);
        System.Windows.Automation.AutomationProperties.SetName(image, "Attached image");
        try { image.Source = Images?.Load(part.ImageFile!); }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            return new TextBlock { Text = "[Image unavailable]", Tag = part.ImageFile, ToolTip = "The local image file is missing or unreadable." };
        }
        WireImage(image);
        return image;
    }

    private void WireImage(Image image)
    {
        if (image.Tag is not string file || _wiredImages.TryGetValue(image, out _)) return;
        _wiredImages.Add(image, new object());
        var part = new NotePart(ImageFile: file);
        image.MaxWidth = Math.Max(40, ActualWidth - 12);
        image.MouseLeftButtonDown += (_, e) => { OpenImage(part); e.Handled = true; };
        var menu = new ContextMenu { StaysOpen = false };
        menu.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { menu.IsOpen = false; e.Handled = true; } };
        void Add(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Open full size", () => OpenImage(part));
        Add("Smaller", () => Resize(image, .8));
        Add("Larger", () => Resize(image, 1.25));
        menu.Items.Add(new Separator());
        Add("Delete image", () =>
        {
            // WPF can host the image through a layout wrapper; its Parent is not a document address.
            var container = Document.Blocks.OfType<Paragraph>()
                .SelectMany(paragraph => Leaves(paragraph.Inlines)).OfType<InlineUIContainer>()
                .FirstOrDefault(inline => inline.Child is Grid host && host.Children.Contains(image));
            if (container == null) return;
            BeginChange();
            try { new TextRange(container.ElementStart, container.ElementEnd).Text = ""; }
            finally { EndChange(); }
        });
        ((MenuItem)menu.Items[^1]).Tag = "Destructive";
        image.ContextMenu = menu;
    }

    private void Resize(Image image, double scale)
    {
        var width = Math.Clamp(image.Width * scale, 40, 1200);
        image.Width = width;
        var container = Document.Blocks.OfType<Paragraph>()
            .SelectMany(paragraph => Leaves(paragraph.Inlines)).OfType<InlineUIContainer>()
            .FirstOrDefault(inline => inline.Child is Grid host && host.Children.Contains(image));
        if (container?.Tag is NotePart part) container.Tag = part with { Width = width };
        ContentEdited?.Invoke();
    }

    private void OpenImage(NotePart part)
    {
        try
        {
            var source = Images!.Load(part.ImageFile!, fullSize: true);
            var viewer = new Window { Title = "Ledge — Image", Width = 900, Height = 650, Owner = Window.GetWindow(this), WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new Image { Source = source, Stretch = Stretch.None } } };
            viewer.KeyDown += (_, e) => { if (e.Key == Key.Escape) viewer.Close(); };
            viewer.Show();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Unable to open image"); }
    }

    public void InsertImage(BitmapSource source)
    {
        if (Images == null) throw new InvalidOperationException("Image storage is not ready.");
        var name = Images.Save(source);
        ApplyTemplate();
        BeginChange();
        try
        {
            Selection.Text = "";
            var container = CreateImageInline(new NotePart(ImageFile: name), CaretPosition);
            CaretPosition = container.ElementEnd;
        }
        finally { EndChange(); }
        ContentEdited?.Invoke();
    }

    public void InsertImageFile(string path)
    {
        using var stream = File.OpenRead(path);
        InsertImage(NoteImages.Decode(stream));
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        e.CancelCommand();
        try
        {
            if (e.DataObject.GetDataPresent(DataFormats.Bitmap) && e.DataObject.GetData(DataFormats.Bitmap) is BitmapSource bitmap) InsertImage(bitmap);
            else if (e.DataObject.GetDataPresent(DataFormats.FileDrop) && e.DataObject.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (var file in files) InsertImageFile(file);
            }
            else if (e.DataObject.GetData(DataFormats.UnicodeText) is string text)
            {
                BeginChange();
                var wasLoading = _loading;
                _loading = true;
                try { Selection.Text = text; DetectLinks(); }
                finally { _loading = wasLoading; EndChange(); }
            }
        }
        catch (Exception ex)
        {
            var message = ex switch
            {
                InvalidDataException => ex.Message, // already written for people (size and format limits)
                NotSupportedException or FileFormatException => "Only PNG and JPEG pictures can be pasted into a note. To add other files, use the paperclip button.",
                System.Runtime.InteropServices.ExternalException => "Another program is using the clipboard. Please try pasting again.",
                IOException or UnauthorizedAccessException => "The copied file could not be opened. It may be in use by another program.",
                _ => "That content could not be pasted into the note."
            };
            MessageBox.Show(message, "Unable to paste into note", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

}
