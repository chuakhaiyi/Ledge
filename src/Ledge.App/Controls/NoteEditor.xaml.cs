namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ledge.Core.Models;
using Ledge.App.Services;
using Ledge.Core.Services;
using System.Windows.Data;

public partial class NoteEditor : UserControl
{
    public static readonly DependencyProperty NoteProperty =
        DependencyProperty.Register(nameof(Note), typeof(Note), typeof(NoteEditor),
            new PropertyMetadata(null, OnNoteChanged));

    public Note? Note
    {
        get => (Note?)GetValue(NoteProperty);
        set => SetValue(NoteProperty, value);
    }

    public event Action<string, NotePart[]>? ContentChanged;
    private bool _loadingContent, _publishingContent;
    public event Action<string>? ColorChanged;
    public event Action? DeleteRequested;
    public event Action? PinToggled;
    public event Action? CloseRequested;
    public event Action? NewNoteRequested;

    private readonly ColorChip[] _colorChips;

    public NoteEditor()
    {
        _colorChips = NoteColorExtensions.Presets.Select(choice => new ColorChip(choice.Name)).ToArray();

        InitializeComponent();
        TextBox.ContentEdited += OnContentEdited;
        TextBox.ContextMenu = AppMenus.TextEditing(TextBox);
        TextBox.PreviewKeyDown += OnListKeyDown;
        Loaded += OnLoaded;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !ColorPopup.IsOpen) return;
            ClosePalette();
            e.Handled = true;
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        TextBox.Focus();
        TextBox.CaretIndex = TextBox.Text.Length;
    }

    public void ConfigureTypography(SettingsStore settings)
    {
        TextBox.Images = new NoteImages(System.IO.Path.GetDirectoryName(settings.DataPath)!);
        TextBox.Attachments = new NoteAttachments(System.IO.Path.GetDirectoryName(settings.DataPath)!);
        if (Note != null) LoadNote(Note);
        TextBox.SetBinding(Control.FontFamilyProperty, new Binding(nameof(SettingsStore.NoteFontFamily)) { Source = settings, Mode = BindingMode.OneWay });
        TextBox.SetBinding(Control.FontSizeProperty, new Binding(nameof(SettingsStore.NoteFontSize)) { Source = settings, Mode = BindingMode.OneWay });
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Tab or Key.Back)) return;
        if (TextBox.SelectionLength != 0 || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0) return;
        var edit = ListEditing.Edit(TextBox.Text, TextBox.CaretIndex, e.Key.ToString(), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        if (edit is not { } change) return;
        TextBox.BeginChange();
        try
        {
            TextBox.Select(change.Start, change.Length);
            TextBox.SelectedText = change.Text;
            TextBox.Select(change.Caret, 0);
        }
        finally { TextBox.EndChange(); }
        e.Handled = true;
    }

    private static void OnNoteChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is NoteEditor editor && e.NewValue is Note note)
        {
            if (editor.TextBox == null) return;
            // A store update may reach the binding after the editing callback has returned.
            if (!editor._publishingContent && !editor.TextBox.ReadContent().SequenceEqual(note.Content ?? [new NotePart(note.Text)]))
                editor.LoadNote(note);
            if (e.OldValue is not Note old || old.Color != note.Color)
            {
                editor.UpdateColorIndicator(note.Color);
                editor.UpdateColorSelection(note.Color);
            }
            if (e.OldValue is not Note previous || previous.Pinned != note.Pinned) editor.UpdatePinIndicator(note.Pinned);
        }
    }

    private void LoadNote(Note note)
    {
        _loadingContent = true;
        try { TextBox.LoadContent(note.Content ?? [new NotePart(note.Text)]); }
        finally { _loadingContent = false; }
    }

    private void OnContentEdited()
    {
        if (_loadingContent || Note == null) return;
        var parts = TextBox.ReadContent();
        _publishingContent = true;
        try { ContentChanged?.Invoke(string.Concat(parts.Select(p => p.ImageFile == null ? p.Text : "\n")), parts); }
        finally { _publishingContent = false; }
    }

    private void InsertImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg", Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        try { TextBox.InsertImageFile(dialog.FileName); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Unable to insert image"); }
    }

    private async void AttachFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Attach file", Filter = "All files (*.*)|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        AttachFileButton.IsEnabled = false;
        try { await TextBox.InsertAttachmentAsync(dialog.FileName); }
        catch (Exception ex) { MessageBox.Show(Window.GetWindow(this), ex.Message, "Unable to attach file"); }
        finally { AttachFileButton.IsEnabled = true; }
    }

    private void ColorButton_Click(object sender, RoutedEventArgs e)
    {
        ColorChoices.ItemsSource = _colorChips;
        ColorPopup.IsOpen = !ColorPopup.IsOpen;
    }

    private void ColorPopup_Opened(object? sender, EventArgs e)
    {
        PaletteSlide.Y = 8;
        SpringMotion.To(PaletteSlide, TranslateTransform.YProperty, 0);
        ColorChoices.UpdateLayout();
        if (ColorChoices.ItemContainerGenerator.ContainerFromIndex(0) is ContentPresenter first)
            first.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    private void ColorPopup_Closed(object? sender, EventArgs e)
    {
        SpringMotion.Stop(PaletteSlide);
        ColorButton.Focus();
    }

    private void ColorChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ColorChip chip)
        {
            ColorChanged?.Invoke(chip.Color);
            ColorPopup.IsOpen = false;
        }
    }

    private void CustomColor_Click(object sender, RoutedEventArgs e)
    {
        ColorPopup.IsOpen = false;
        if (Note != null) App.GetService<WindowManager>().SetCustomColor(Note, Window.GetWindow(this));
    }

    private void NewNoteButton_Click(object sender, RoutedEventArgs e)
    {
        NewNoteRequested?.Invoke();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke();
    }

    private void PinButton_Click(object sender, RoutedEventArgs e)
    {
        PinToggled?.Invoke();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        DeleteRequested?.Invoke();
    }

    public void UpdateColorIndicator(string color)
    {
        NoteSurface.Background = ContinuousSurface.NotePaperFill(color);
        ColorIndicator.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.ToHex()));
        var foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.ToForegroundHex()));
        TextBox.Foreground = foreground;
        TextBox.CaretBrush = foreground;
    }

    private void UpdateColorSelection(string color)
    {
        foreach (var chip in _colorChips)
        {
            chip.IsSelected = string.Equals(chip.Color, color, StringComparison.OrdinalIgnoreCase);
        }
    }

    public void UpdatePinIndicator(bool pinned)
    {
        PinDot.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        PinText.Visibility = pinned ? Visibility.Visible : Visibility.Collapsed;
        PinIcon.Fill = pinned ? (Brush)FindResource("AccentBrush") : Brushes.Transparent;
        PinButton.ToolTip = pinned ? "Unpin note from dock" : "Pin note to dock";
    }

    public void ClosePalette() => ColorPopup.IsOpen = false;

    public void FocusEditor()
    {
        TextBox.Focus();
        TextBox.CaretIndex = TextBox.Text.Length;
    }
}
