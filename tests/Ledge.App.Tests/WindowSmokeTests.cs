namespace Ledge.App.Tests;

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ledge.App.Controls;
using Ledge.App.Windows;
using Ledge.App.Services;
using Hardcodet.Wpf.TaskbarNotification;
using System.Reflection;
using Ledge.Core.Models;
using Ledge.Core.Services;
using Xunit;

public class WindowSmokeTests
{
    [Fact]
    public void SettingsNotesDockAndShutdownWorkOnTheUiThread()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "Ledge-ui-test-" + Guid.NewGuid());
            try
            {
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var name in new[] { "Colors.Light", "Styles", "Templates" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/{name}.xaml") });
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var persistence = new FilePersistence(Settings.Default, directory);
                var settings = new SettingsStore(persistence, Settings.Default);
                using var store = new NoteStore(persistence);
                VerifySearch(app, directory);
                var displaySettings = new SettingsStore(new FilePersistence(Settings.Default, Path.Combine(directory, "display-check")), Settings.Default);
                using (var detector = new FullscreenDetector())
                {
                    detector.Initialize(new WindowManager(), displaySettings);
                    ((DispatcherTimer)typeof(FullscreenDetector).GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(detector)!).Stop();
                    var classify = typeof(FullscreenDetector).GetMethod("IsFullscreen", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    bool IsFullscreen(Window window) => (bool)classify.Invoke(detector, new object[] { new System.Windows.Interop.WindowInteropHelper(window).Handle })!;
                    var scale = Ledge.Native.Interop.User32.GetDpiForSystem() / 96d;
                    var displays = System.Windows.Forms.Screen.AllScreens;
                    var probe = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false };
                    foreach (var display in displays)
                    {
                        var bounds = display.Bounds;
                        probe.Left = bounds.Left / scale; probe.Top = bounds.Top / scale;
                        probe.Width = bounds.Width / scale; probe.Height = bounds.Height / scale;
                        probe.Show();
                        Pump(50);
                        displaySettings.DockMonitorId = display.DeviceName;
                        Assert.True(IsFullscreen(probe), "Fullscreen on the dock's own display must still hide it.");
                        foreach (var other in displays.Where(d => d.DeviceName != display.DeviceName))
                        {
                            displaySettings.DockMonitorId = other.DeviceName;
                            Assert.False(IsFullscreen(probe), $"An application on {display.DeviceName} {display.Bounds} must not hide the dock on {other.DeviceName} {other.Bounds}.");
                        }
                        displaySettings.DockMonitorId = display.DeviceName;
                        probe.Width -= 80;
                        Assert.False(IsFullscreen(probe));
                        probe.Width += 80;
                        Assert.True(IsFullscreen(probe));
                        displaySettings.DockMonitorId = "disconnected-display";
                        Assert.Equal(display.Primary, IsFullscreen(probe));
                    }
                    probe.Left = displays.Min(d => d.Bounds.Left) / scale;
                    probe.Top = displays.Min(d => d.Bounds.Top) / scale;
                    probe.Width = (displays.Max(d => d.Bounds.Right) - displays.Min(d => d.Bounds.Left)) / scale;
                    probe.Height = (displays.Max(d => d.Bounds.Bottom) - displays.Min(d => d.Bounds.Top)) / scale;
                    foreach (var display in displays)
                    {
                        displaySettings.DockMonitorId = display.DeviceName;
                        Assert.True(IsFullscreen(probe), "A fullscreen window spanning the dock's display must hide it.");
                    }
                    probe.WindowStyle = WindowStyle.SingleBorderWindow;
                    Assert.False(IsFullscreen(probe), "A normal window must not be classified as fullscreen.");
                    probe.WindowStyle = WindowStyle.None;
                    probe.ResizeMode = ResizeMode.CanResize;
                    probe.WindowState = WindowState.Maximized;
                    Pump(50);
                    var probeHandle = new System.Windows.Interop.WindowInteropHelper(probe).Handle;
                    Assert.True(Ledge.Native.Interop.User32.IsZoomed(probeHandle));
                    var maximizedScreen = System.Windows.Forms.Screen.FromHandle(probeHandle);
                    displaySettings.DockMonitorId = maximizedScreen.DeviceName;
                    // Custom-titlebar apps can cover the full monitor when the taskbar auto-hides.
                    var maximizedBounds = maximizedScreen.Bounds;
                    Assert.True(Ledge.Native.Interop.User32.SetWindowPos(probeHandle, 0, maximizedBounds.Left, maximizedBounds.Top,
                        maximizedBounds.Width, maximizedBounds.Height, Ledge.Native.Interop.User32.SWP_NOACTIVATE | Ledge.Native.Interop.User32.SWP_NOZORDER));
                    Assert.False(IsFullscreen(probe), "A borderless maximized application must not hide the dock, even with full-monitor bounds.");
                    probe.Close();
                }
                foreach (var paperTheme in new[] { "Light", "Dark" })
                foreach (var paperEdge in new[] { DockEdge.Left, DockEdge.Right, DockEdge.Top })
                {
                    var resources = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/Colors.{paperTheme}.xaml") };
                    app.Resources.MergedDictionaries.Add(resources);
                    var cards = new UniformGrid { Columns = 4, Margin = new Thickness(16) };
                    var gallery = new Window { Width = 840, Height = 480, Content = cards, Background = (Brush)app.FindResource("BackgroundBrush") };
                    foreach (var preset in NoteColorExtensions.Presets)
                        cards.Children.Add(new DockTab { Edge = paperEdge, Width = 160, Note = Note.Create(preset.Name + "\nPaper without a fold", preset.Name) });
                    gallery.Show();
                    Pump(100);
                    foreach (DockTab card in cards.Children)
                    {
                        var surface = (ContinuousSurface)card.FindName("TabBorder");
                        Assert.True(surface.PaperTexture);
                        Assert.IsType<SolidColorBrush>(surface.Background);
                        Assert.Null(surface.Child.Clip);
                        Assert.Null(surface.OpacityMask);
                        Assert.Null(card.FindName("PaperFold"));
                        Assert.InRange(Math.Abs(((RotateTransform)card.FindName("PaperTilt")).Angle), 0, 1.05);
                    }
                    Capture(gallery, $"paper-{paperTheme}-{paperEdge}");
                    gallery.Close();
                    app.Resources.MergedDictionaries.Remove(resources);
                }
                {
                    // An empty top dock shows its marker at the screen edge, and opening it keeps the pointer on the panel.
                    var emptyPersistence = new FilePersistence(Settings.Default, Path.Combine(directory, "empty-dock"));
                    using var emptyStore = new NoteStore(emptyPersistence);
                    var emptySettings = new SettingsStore(emptyPersistence, Settings.Default with { DockEdge = DockEdge.Top });
                    var emptyDock = new DockWindow(emptyStore, emptySettings);
                    emptyDock.Show();
                    Pump(300);
                    var mark = (FrameworkElement)emptyDock.FindName("CollapsedEmptyMark");
                    Assert.True(mark.IsVisible);
                    var markBounds = mark.TransformToAncestor(emptyDock).TransformBounds(new Rect(mark.RenderSize));
                    Assert.InRange(markBounds.Top, 0, 1);
                    emptyDock.Expand();
                    Pump(600);
                    var expanded = (FrameworkElement)emptyDock.FindName("ExpandedView");
                    var hit = emptyDock.InputHitTest(new Point(markBounds.X + markBounds.Width / 2, markBounds.Bottom - 2)) as DependencyObject;
                    Assert.True(hit != null && (hit == expanded || expanded.IsAncestorOf(hit)), "The opened panel must cover the marker the pointer just clicked.");
                    emptyDock.Close();
                }
                var deleted = store.Add("Undo countdown test");
                store.Delete(deleted);
                var toast = new ToastNotificationWindow(() => store.UndoRemaining) { Message = "Deleted. 10s to undo." };
                toast.Show();
                Pump(100);
                Assert.Equal(((SolidColorBrush)app.FindResource("AccentBrush")).Color, ((SolidColorBrush)((Border)toast.Content).Background).Color);
                var toastSurface = (Border)toast.Content;
                var toastContent = (Grid)toastSurface.Child;
                var countdown = toastContent.Children.OfType<Border>().Single();
                Assert.Equal(toastSurface.ActualWidth, countdown.ActualWidth);
                Assert.Equal(new Thickness(0), countdown.Margin);
                var outline = Assert.IsType<RectangleGeometry>(toastContent.Clip);
                Assert.Equal(new Rect(toastContent.RenderSize), outline.Rect);
                Assert.Equal(toastSurface.CornerRadius.BottomLeft, outline.RadiusX);
                Assert.Equal(toastSurface.CornerRadius.BottomRight, outline.RadiusY);
                var initialProgress = toast.CountdownFraction;
                Pump(200);
                Assert.True(toast.CountdownFraction < initialProgress);
                Assert.InRange(Math.Abs(toast.CountdownFraction - store.UndoRemaining.TotalSeconds / 10), 0, 0.05);
                Capture(toast, "delete-undo-copper");
                Assert.True(store.UndoDelete());
                Pump(100);
                Assert.False(toast.IsVisible);
                Assert.Equal(0, toast.CountdownFraction);
                store.Delete(deleted);
                var note = store.Add("Call the vet\nBook the annual check-up for Friday.", NoteColor.Moss);
                store.Add("Weekend groceries\nCoffee, tomatoes, sourdough", NoteColor.Butter);
                store.Add("An idea for later\nKeep the first version small.", NoteColor.Clay);
                var settingsWindow = new LibraryWindow(store, settings);
                settingsWindow.Show();
                settingsWindow.ShowSettings();
                settingsWindow.UpdateLayout();
                var tabs = Descendants<TabControl>(settingsWindow).Single();
                foreach (TabItem tab in tabs.Items)
                {
                    tabs.SelectedItem = tab;
                    settingsWindow.UpdateLayout();
                }
                tabs.SelectedIndex = 2;
                settingsWindow.UpdateLayout();
                Assert.Equal(4, Descendants<HotkeyEditor>(settingsWindow).Count());
                tabs.SelectedIndex = 0;
                settingsWindow.UpdateLayout();
                Pump(100);
                var combo = Descendants<ComboBox>(tabs).First(c => c.IsVisible);
                combo.IsDropDownOpen = true;
                settingsWindow.UpdateLayout();
                var dropdown = (System.Windows.Controls.Primitives.Popup)combo.Template.FindName("PART_Popup", combo);
                Assert.True(dropdown.IsOpen);
                Assert.Equal(byte.MaxValue, ((SolidColorBrush)((ContinuousSurface)dropdown.Child).Background).Color.A);
                combo.IsDropDownOpen = false;
                combo.SelectedItem = DockEdge.Left;
                Assert.Equal(DockEdge.Left, settings.DockEdge);
                Capture(settingsWindow, "settings-light");
                // Ledge draws its own title bar buttons instead of the Windows ones.
                Assert.NotNull(System.Windows.Shell.WindowChrome.GetWindowChrome(settingsWindow));
                Assert.Equal(new[] { "Minimise", "Maximise", "Close" },
                    Descendants<Button>(settingsWindow).Select(System.Windows.Automation.AutomationProperties.GetName).Where(n => n is "Minimise" or "Maximise" or "Close").ToArray());
                ScreenCapture(settingsWindow, "screen-library");
                tabs.SelectedIndex = 1;
                ScreenCapture(settingsWindow, "screen-settings-appearance");
                tabs.SelectedIndex = 3;
                ScreenCapture(settingsWindow, "screen-settings-pro");
                tabs.SelectedIndex = 0;
                settingsWindow.Dispatcher.BeginInvoke(new Action(() =>
                {
                    var upgrade = app.Windows.OfType<Window>().Single(w => w.Title == "Ledge Pro");
                    ScreenCapture(upgrade, "screen-pro-upgrade");
                    upgrade.Close();
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Assert.False(Dialogs.RequirePro(settingsWindow, ProFeature.Reminders));
                var dark = new ResourceDictionary { Source = new Uri("pack://application:,,,/Ledge.App;component/Resources/Colors.Dark.xaml") };
                app.Resources.MergedDictionaries.Add(dark);
                Assert.Equal(((SolidColorBrush)app.FindResource(GlassBackdrop.GetActive(settingsWindow) ? "GlassNativeBrush" : "MaterialBrush")).Color,
                    ((SolidColorBrush)Descendants<ContinuousSurface>(settingsWindow).First().Background).Color);
                Assert.Equal((Color)app.FindResource("GlassBaseColor"), GlassBackdrop.GetTint(settingsWindow));
                // Layered/unsupported windows retain their background; native Acrylic clears it.
                Assert.True(((SolidColorBrush)settingsWindow.Background).Color.A == 0 ||
                    ((SolidColorBrush)settingsWindow.Background).Color == ((SolidColorBrush)app.FindResource("BackgroundBrush")).Color);
                Capture(settingsWindow, "settings-dark");
                ScreenCapture(settingsWindow, "screen-library-dark");
                app.Resources.MergedDictionaries.Remove(dark);
                settingsWindow.Close();
                settingsWindow = new LibraryWindow(store, settings);
                settingsWindow.Show();
                settingsWindow.Close();

                store.Pin(note);
                note = store.Notes.Single(n => n.Id == note.Id);
                var dock = new DockWindow(store, settings);
                dock.Show();
                var noteWindow = new NoteWindow(note, store, settings);
                noteWindow.Show();
                // A pointer on a monitor left of/above the primary has negative coordinates; this used to crash the app.
                var hitTestPoint = unchecked((nint)(long)(uint)(((ushort)(short)-50 << 16) | (ushort)(short)-30));
                User32SendMessage(new System.Windows.Interop.WindowInteropHelper(noteWindow).Handle, 0x0084, 0, hitTestPoint);
                var editor = Descendants<NoteEditor>(noteWindow).Single();
                var text = Descendants<NoteDocumentBox>(editor).Single();
                var beforeImages = text.Text;
                var attachmentSource = Path.Combine(directory, "Meeting brief.txt");
                File.WriteAllText(attachmentSource, "Attachment test contents");
                text.Text = "Read https://example.com/ ";
                text.CaretIndex = text.Text.Length;
                var attaching = text.InsertAttachmentAsync(attachmentSource);
                while (!attaching.IsCompleted) Pump(10);
                attaching.GetAwaiter().GetResult();
                Pump(50);
                File.Delete(attachmentSource);
                Assert.True(((Button)editor.FindName("AttachFileButton")).IsVisible);
                void RenameInline(ContextMenu menu, int index, string label)
                {
                    text.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        var rename = app.Windows.OfType<Window>().Single(w => w.Title == "Rename");
                        Descendants<TextBox>(rename).Single().Text = label;
                        Descendants<Button>(rename).Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }));
                    ((MenuItem)menu.Items[index]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
                Assert.Single(text.ReadContent().Where(p => p.AttachmentFile != null));
                var attachmentContainer = text.Document.Blocks.OfType<System.Windows.Documents.Paragraph>().Single().Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Single();
                var attachmentButton = Assert.IsType<Button>(((Grid)attachmentContainer.Child).Children[0]);
                Capture(noteWindow, "links-and-attachments-before-rename");
                RenameInline(attachmentButton.ContextMenu, 1, "Meeting brief");
                var linked = text.Document.Blocks.OfType<System.Windows.Documents.Paragraph>().Single().Inlines.OfType<System.Windows.Documents.Hyperlink>().Single();
                RenameInline(linked.ContextMenu, 1, "Project website");
                var linkedParts = text.ReadContent();
                Assert.Equal("Project website", linkedParts.Single(p => p.Link != null).Text);
                var attachmentPart = linkedParts.Single(p => p.AttachmentFile != null);
                Assert.Equal("Meeting brief", attachmentPart.Text);
                Assert.Equal("Attachment test contents", File.ReadAllText(text.Attachments!.Resolve(attachmentPart.AttachmentFile!)));
                store.ForceSave();
                var reopenedAttachments = Task.Run(() => persistence.LoadAsync()).GetAwaiter().GetResult().Notes.Single(n => n.Id == note.Id);
                Assert.Equal(linkedParts, reopenedAttachments.Content);
                Assert.Contains("Meeting brief", reopenedAttachments.Text);
                Assert.Contains("Project website", reopenedAttachments.Text);
                Assert.DoesNotContain("https://example.com/", reopenedAttachments.Text);
                Capture(noteWindow, "links-and-attachments");
                text.LoadContent([new NotePart("Before "), attachmentPart, new NotePart(" after")]);
                Pump(50);
                Capture(noteWindow, "attachment-text-alignment");
                attachmentContainer = text.Document.Blocks.OfType<System.Windows.Documents.Paragraph>().Single().Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Single();
                attachmentButton = (Button)((Grid)attachmentContainer.Child).Children[0];
                var attachmentStyle = attachmentButton.Style;
                ((MenuItem)attachmentButton.ContextMenu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.True(text.Undo());
                Pump(50);
                attachmentContainer = text.Document.Blocks.OfType<System.Windows.Documents.Paragraph>().Single().Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Single();
                Assert.Same(attachmentStyle, ((Button)((Grid)attachmentContainer.Child).Children[0]).Style);
                Capture(noteWindow, "attachment-after-undo");
                text.Text = "Before image\nAfter image";
                text.CaretIndex = "Before image\n".Length;
                var pixels = Enumerable.Repeat((byte)180, 160 * 90 * 4).ToArray();
                var bitmap = BitmapSource.Create(160, 90, 96, 96, PixelFormats.Bgra32, null, pixels, 160 * 4);
                var paste = new DataObject();
                paste.SetData(DataFormats.Bitmap, bitmap);
                text.RaiseEvent(new DataObjectPastingEventArgs(paste, false, DataFormats.Bitmap));
                Pump(100);
                // Deliver store echoes after editing returns, as a queued WPF binding can do.
                var delayedNote = Note.Create("Before\nAfter");
                var delayedEditor = new NoteEditor { Note = delayedNote };
                delayedEditor.ConfigureTypography(settings);
                var delayedBox = (NoteDocumentBox)delayedEditor.FindName("TextBox");
                delayedEditor.ContentChanged += (value, parts) => delayedNote = delayedNote with { Text = value, Content = parts };
                delayedBox.CaretIndex = 7;
                delayedBox.InsertImage(bitmap);
                var delayedImage = delayedBox.Document.Blocks.OfType<System.Windows.Documents.Paragraph>().Single().Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Single();
                delayedEditor.Note = delayedNote;
                Assert.Same(delayedImage, delayedBox.Document.Blocks.OfType<System.Windows.Documents.Paragraph>().Single().Inlines.OfType<System.Windows.Documents.InlineUIContainer>().Single());
                ((MenuItem)((Grid)delayedImage.Child).Children.OfType<Image>().Single().ContextMenu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                delayedEditor.Note = delayedNote;
                Assert.True(delayedBox.Undo());
                delayedEditor.Note = delayedNote;
                Assert.Single(delayedBox.ReadContent().Where(p => p.ImageFile != null));
                Assert.True(delayedBox.Redo());
                delayedEditor.Note = delayedNote;
                Assert.DoesNotContain(delayedBox.ReadContent(), p => p.ImageFile != null);
                var imageNote = store.Notes.Single(n => n.Id == note.Id);
                var imagePart = Assert.Single(imageNote.Content!.Where(p => p.ImageFile != null));
                Assert.Equal("Before image\n\nAfter image", imageNote.Text);
                Assert.True(File.Exists(text.Images!.Resolve(imagePart.ImageFile!)));
                Assert.Throws<InvalidDataException>(() => text.Images.Resolve("../store.json"));
                var imageControl = Descendants<Image>(text).Single();
                Assert.True(imageControl.ActualWidth <= text.ActualWidth);
                void AssertImageClick(Image image, Window owner)
                {
                    var content = text.ReadContent();
                    image.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = Mouse.MouseDownEvent });
                    Assert.DoesNotContain(app.Windows.OfType<Window>(), w => w.Title == "Ledge — Image");
                    image.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
                    var viewer = Assert.Single(app.Windows.OfType<Window>().Where(w => w.Title == "Ledge — Image"));
                    Assert.Same(owner, viewer.Owner);
                    var original = Assert.IsAssignableFrom<BitmapSource>(((Image)((ScrollViewer)viewer.Content).Content).Source);
                    Assert.Equal(160, original.PixelWidth);
                    Assert.Equal(90, original.PixelHeight);
                    Assert.Equal(content, text.ReadContent());
                    viewer.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(viewer), 0, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
                    Assert.False(viewer.IsVisible);
                }
                AssertImageClick(imageControl, noteWindow);
                ((MenuItem)imageControl.ContextMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.Equal(192, store.Notes.Single(n => n.Id == note.Id).Content!.Single(p => p.ImageFile != null).Width);
                Capture(noteWindow, "inline-image");
                store.ForceSave();
                var savedImageNote = Task.Run(() => persistence.LoadAsync()).GetAwaiter().GetResult().Notes.Single(n => n.Id == note.Id);
                Assert.Equal(imagePart.ImageFile, savedImageNote.Content!.Single(p => p.ImageFile != null).ImageFile);
                var reopened = new NoteWindow(savedImageNote, store, settings);
                reopened.Show();
                Pump(50);
                Assert.NotNull(Descendants<Image>(Descendants<NoteDocumentBox>(reopened).Single()).Single().Source);
                AssertImageClick(Descendants<Image>(Descendants<NoteDocumentBox>(reopened).Single()).Single(), reopened);
                reopened.Close();
                // A deserialized snapshot has a new array even when its content is unchanged.
                store.Update(savedImageNote with { Content = savedImageNote.Content!.ToArray() });
                Pump(100);
                Assert.Same(imageControl, Descendants<Image>(text).Single());
                ((MenuItem)imageControl.ContextMenu.Items[^1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.DoesNotContain(text.ReadContent(), p => p.ImageFile != null);
                Assert.True(text.Undo(), "Image deletion must remain undoable after reopening another window.");
                Assert.Single(text.ReadContent().Where(p => p.ImageFile != null));
                Pump(50);
                var restoredImage = Descendants<Image>(text).Single();
                AssertImageClick(restoredImage, noteWindow);
                ((MenuItem)restoredImage.ContextMenu.Items[2]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Assert.Equal(240, text.ReadContent().Single(p => p.ImageFile != null).Width);
                var attachmentNote = store.Add("Attachment undo");
                store.SetContent(attachmentNote, savedImageNote.Text, savedImageNote.Content!);
                store.Delete(attachmentNote);
                Assert.True(store.UndoDelete());
                Assert.Single(store.Notes.Single(n => n.Id == attachmentNote.Id).Content!.Where(p => p.ImageFile != null));
                store.Archive(store.Notes.Single(n => n.Id == attachmentNote.Id));
                Assert.True(File.Exists(text.Images.Resolve(imagePart.ImageFile!)));
                text.Text = beforeImages;
                settings.NoteFontFamily = "Consolas";
                settings.NoteFontSize = 20;
                Pump(50);
                Assert.Equal("Consolas", text.FontFamily.Source);
                Assert.Equal(20d, text.FontSize);
                void AssertDockFont(string family)
                {
                    var cards = Descendants<DockTab>(dock).ToArray();
                    Assert.Contains(cards, card => card.PeekOnly);
                    foreach (var card in cards)
                        foreach (var name in new[] { "HeaderWord", "BodyText", "PeekWord" })
                            Assert.Equal(family, ((TextBlock)card.FindName(name)).FontFamily.Source);
                }
                AssertDockFont("Consolas");
                dock.Expand();
                Pump(50);
                Assert.Contains(Descendants<DockTab>(dock), card => !card.PeekOnly);
                AssertDockFont("Consolas");
                settings.NoteFontFamily = "Georgia";
                Pump(50);
                AssertDockFont("Georgia");
                settings.NoteFontFamily = "Consolas";
                dock.Collapse();
                settings.SaveAsync().GetAwaiter().GetResult();
                var savedTypography = Task.Run(() => persistence.LoadAsync()).GetAwaiter().GetResult().Settings;
                Assert.Equal("Consolas", savedTypography.NoteFontFamily);
                Assert.Equal(20d, savedTypography.NoteFontSize);
                var beforeListTest = text.Text;
                text.Text = "- apples";
                text.CaretIndex = text.Text.Length;
                var listEnter = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(noteWindow), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                text.RaiseEvent(listEnter);
                Assert.True(listEnter.Handled);
                Assert.Equal("- apples\n- ", text.Text.Replace("\r\n", "\n"));
                Assert.Equal(text.Text.Length, text.CaretIndex);
                text.Undo();
                Assert.Equal("- apples", text.Text);
                text.Text = beforeListTest;
                settings.NoteFontFamily = Settings.Default.NoteFontFamily;
                settings.NoteFontSize = Settings.Default.NoteFontSize;
                text.Text = "Updated note\nThis text must survive closing and shutdown.";
                Assert.Equal(text.Text, store.Notes.Single(n => n.Id == note.Id).Text);
                var library = new LibraryWindow(store, settings);
                library.Show();
                Pump();
                var retainedTabs = Descendants<DockTab>(dock).ToArray();
                var retainedLists = Descendants<ListView>(library).ToArray();
                foreach (var list in retainedLists.Where(l => l.Items.Count > 0))
                {
                    Assert.NotNull(list.ContextMenu);
                    list.SelectedIndex = 0;
                    Assert.Single(retainedLists.Where(l => l.SelectedItem != null));
                    var originalMenu = list.ContextMenu;
                    var opening = (ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { list, true }, null)!;
                    list.RaiseEvent(opening);
                    Assert.False(opening.Handled);
                    Assert.Same(originalMenu, list.ContextMenu);
                    Assert.Equal("Delete", ((MenuItem)list.ContextMenu!.Items[^1]).Header);
                    Assert.Equal("Destructive", ((MenuItem)list.ContextMenu.Items[^1]).Tag);
                    list.ContextMenu.IsOpen = true;
                    Pump(100);
                    Capture(list.ContextMenu, "list-menu");
                    list.ContextMenu.IsOpen = false;
                }
                var retainedSource = dock.CollapsedNotes;
                var retainedFill = ((Border)editor.FindName("NoteSurface")).Background;
                var unloads = 0;
                foreach (var tab in retainedTabs) tab.Unloaded += (_, _) => unloads++;
                var beforeTyping = retainedTabs.First(t => t.Note!.Id == note.Id).Note!.Text;
                text.Text = "Updated note\r\nA Windows line ending must not add a blank title line.";
                for (var i = 0; i < 20; i++)
                {
                    text.AppendText("x");
                    Assert.Equal(text.Text, store.Notes.Single(n => n.Id == note.Id).Text);
                    Assert.Same(retainedSource, dock.CollapsedNotes);
                    Assert.Equal(beforeTyping, retainedTabs.First(t => t.Note!.Id == note.Id).Note!.Text);
                }
                for (var i = 0; i < 20; i++) text.Text = text.Text[..^1];
                Assert.Same(retainedFill, ((Border)editor.FindName("NoteSurface")).Background);
                Pump();
                Assert.Equal(0, unloads);
                Assert.Equal(retainedTabs, Descendants<DockTab>(dock));
                Assert.Equal(retainedLists, Descendants<ListView>(library));
                Assert.Same(retainedSource, dock.CollapsedNotes);
                Assert.Null(((Border)dock.FindName("CollapsedView")).ToolTip);
                Assert.Equal(text.Text, retainedTabs.First(t => t.Note!.Id == note.Id).Note!.Text);
                foreach (var row in Descendants<Grid>(library).Where(g => g.DataContext is NoteRow && g.Children.OfType<System.Windows.Shapes.Ellipse>().Any()))
                {
                    var label = row.Children.OfType<TextBlock>().First();
                    Assert.DoesNotContain("\r", label.Text);
                    Assert.True(label.ActualHeight < label.FontSize * 2);
                    AssertCentered(row.Children.OfType<System.Windows.Shapes.Ellipse>().Single(), label, row);
                }
                AssertCentered((FrameworkElement)editor.FindName("PinDot"), (FrameworkElement)editor.FindName("PinText"), editor);
                for (var i = 0; i < 4; i++)
                {
                    ((Button)editor.FindName("PinButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dock.UpdateLayout();
                    Assert.Same(retainedSource, dock.CollapsedNotes);
                    Assert.Equal(retainedTabs, Descendants<DockTab>(dock));
                    Assert.Equal(0, unloads);
                }
                var searchControl = Descendants<Ledge.App.Controls.SearchBox>(library).Single();
                searchControl.SearchText = "query";
                searchControl.FocusSearch();
                var searchInput = Descendants<TextBox>(searchControl).Single();
                library.UpdateLayout();
                Assert.Equal(0, searchInput.CaretIndex);
                Assert.InRange(searchInput.GetRectFromCharacterIndex(0).X, 34, 41);
                searchControl.SearchText = "";
                searchControl.UpdateLayout();
                var placeholder = (TextBlock)searchControl.FindName("PlaceholderText");
                var placeholderX = placeholder.TransformToAncestor(searchControl).Transform(new Point()).X;
                var caretRight = searchInput.TransformToAncestor(searchControl).Transform(
                    searchInput.GetRectFromCharacterIndex(0).TopRight).X;
                Assert.True(placeholderX - caretRight >= 5, "Caret overlaps the placeholder.");
                Capture(searchControl, "search-placeholder");
                Assert.Equal(text.ContextMenu!.Items.OfType<MenuItem>().Select(m => m.Header), searchInput.ContextMenu!.Items.OfType<MenuItem>().Select(m => m.Header));
                Assert.All(searchInput.ContextMenu.Items.OfType<MenuItem>(), m => Assert.Same(searchInput, m.CommandTarget));
                searchInput.ContextMenu.IsOpen = true;
                Pump(100);
                Assert.IsType<ContinuousSurface>(searchInput.ContextMenu.Template.FindName("MenuSurface", searchInput.ContextMenu));
                Capture(searchInput.ContextMenu, "search-menu");
                searchInput.ContextMenu.IsOpen = false;
                var noteMenu = ((Grid)noteWindow.FindName("NoteRoot")).ContextMenu;
                Assert.Equal("Delete note", ((MenuItem)noteMenu.Items[^1]).Header);
                Assert.Equal("Destructive", ((MenuItem)noteMenu.Items[^1]).Tag);
                noteWindow.Activate();
                text.Focus();
                text.Select(0, 7);
                text.ContextMenu!.IsOpen = true;
                CommandManager.InvalidateRequerySuggested();
                Pump(100);
                text.ContextMenu.UpdateLayout();
                Assert.IsType<ContinuousSurface>(text.ContextMenu.Template.FindName("MenuSurface", text.ContextMenu));
                Assert.True(text.ContextMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Copy")).IsEnabled);
                Capture(text.ContextMenu, "text-menu");
                text.ContextMenu.IsOpen = false;
                foreach (var color in Enum.GetValues<NoteColor>())
                {
                    ((Button)editor.FindName("ColorButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var popup = (Popup)editor.FindName("ColorPopup");
                    popup.Child.UpdateLayout();
                    if (color == NoteColor.Butter) Capture((FrameworkElement)popup.Child, "color-palette");
                    var swatch = Descendants<Button>(popup.Child).Single(b => b.DataContext is ColorChip chip && chip.Color == color.ToString());
                    swatch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.False(popup.IsOpen);
                    Assert.Equal(color.ToString(), store.Notes.Single(n => n.Id == note.Id).Color);
                    Assert.Equal(color.ToString(), editor.Note!.Color);
                    dock.UpdateLayout();
                    Assert.All(Descendants<DockTab>(dock).Where(t => t.Note?.Id == note.Id), t => Assert.Equal(color.ToString(), t.Note!.Color));
                    Assert.Equal((Color)ColorConverter.ConvertFromString(color.ToHex()), ((SolidColorBrush)((Border)editor.FindName("NoteSurface")).Background).Color);
                }
                ((Button)editor.FindName("ColorButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(noteWindow), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                editor.RaiseEvent(escape);
                Assert.True(escape.Handled);
                Assert.False(((Popup)editor.FindName("ColorPopup")).IsOpen);
                Assert.True(noteWindow.IsVisible);
                Capture(noteWindow, "note");
                var originalText = text.Text;
                text.Text = string.Join("\n", Enumerable.Repeat("A longer note to check the scrollbar.", 40));
                foreach (var theme in new[] { "Light", "Dark" })
                {
                    var resources = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/Colors.{theme}.xaml") };
                    app.Resources.MergedDictionaries.Add(resources);
                    Pump(100);
                    var scrollbar = Descendants<ScrollBar>(text).Single(s => s.IsVisible && s.Orientation == Orientation.Vertical);
                    Assert.Equal(6, scrollbar.ActualWidth);
                    var thumb = Descendants<Thumb>(scrollbar).Single();
                    Assert.Equal(((SolidColorBrush)app.FindResource("ScrollbarThumbBrush")).Color, ((SolidColorBrush)thumb.Background).Color);
                    Capture(noteWindow, "scrollbar-" + theme);
                    app.Resources.MergedDictionaries.Remove(resources);
                }
                text.Text = originalText;
                noteWindow.Close();
                library.UpdateLayout();
                Assert.Contains(Descendants<TextBlock>(library), t => t.Text == "Last edited");
                Capture(library, "library");
                library.Close();
                // Cover every directed edge pair, including both top/side orientations.
                foreach (var edge in new[] { DockEdge.Left, DockEdge.Right, DockEdge.Top, DockEdge.Left, DockEdge.Top, DockEdge.Right, DockEdge.Left })
                {
                    var previousEdge = settings.DockEdge;
                    var origin = new Point(dock.Left, dock.Top);
                    var originalCards = Descendants<DockTab>(dock).Where(t => t.PeekOnly).ToArray();
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(dock).Handle;
                    var root = (Grid)dock.FindName("RootGrid");
                    var swapObserved = false;
                    var descriptor = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(DockWindow.CurrentDockEdgeProperty, typeof(DockWindow));
                    EventHandler swapped = (_, _) =>
                    {
                        Assert.Equal(0, ((ScaleTransform)root.RenderTransform).ScaleX);
                        Assert.Equal(0, ((ScaleTransform)root.RenderTransform).ScaleY);
                        swapObserved = true;
                    };
                    descriptor.AddValueChanged(dock, swapped);
                    settings.DockEdge = edge;
                    if (previousEdge != edge)
                    {
                        var scale = (ScaleTransform)root.RenderTransform;
                        var presenter = (FrameworkElement)VisualTreeHelper.GetParent(originalCards[0]);
                        var slide = (TranslateTransform)presenter.RenderTransform;
                        Assert.Equal(origin, new Point(dock.Left, dock.Top));
                        Assert.Equal(0, slide.X);
                        Assert.Equal(0, slide.Y);
                        var frames = new GifBitmapEncoder();
                        var captureTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
                        captureTimer.Tick += (_, _) => CaptureDockFrame(dock, frames);
                        if (Environment.GetEnvironmentVariable("LEDGE_CAPTURE_DIR") != null)
                        {
                            CaptureDockFrame(dock, frames);
                            captureTimer.Start();
                        }
                        Pump(120);
                        Assert.True(Math.Abs(slide.X) + Math.Abs(slide.Y) > .1, "Cards did not converge.");
                        Assert.Equal(origin, new Point(dock.Left, dock.Top));
                        dock.UpdatePosition();
                        dock.Collapse();
                        Assert.Equal(origin, new Point(dock.Left, dock.Top));
                        Pump(600);
                        // WPF completion callbacks may arrive after the nominal animation duration on busy runners.
                        for (var wait = 0; wait < 20 && !ReferenceEquals(Transform.Identity, root.RenderTransform); wait++) Pump(50);
                        captureTimer.Stop();
                        Assert.True(swapObserved, "Edge never changed at the invisible midpoint.");
                        Assert.Equal(edge, dock.CurrentDockEdge);
                        Assert.Same(Transform.Identity, root.RenderTransform);
                        Assert.Equal(hwnd, new System.Windows.Interop.WindowInteropHelper(dock).Handle);
                        Assert.Equal(originalCards, Descendants<DockTab>(dock).Where(t => t.PeekOnly).ToArray());
                        Assert.DoesNotContain(Application.Current.Windows.Cast<Window>(), w => w != dock && w.IsVisible);
                        if (Environment.GetEnvironmentVariable("LEDGE_CAPTURE_DIR") is { } captures)
                        {
                            using var output = File.Create(Path.Combine(captures, $"edge-merge-{previousEdge}-{edge}.gif"));
                            frames.Save(output);
                        }
                    }
                    descriptor.RemoveValueChanged(dock, swapped);
                    dock.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    typeof(DockWindow).GetMethod("Peek", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dock, null);
                    Pump();
                    var warmZone = (Border)dock.FindName("HoverZone");
                    Assert.True(warmZone.IsVisible && warmZone.ActualWidth > 0);
                    foreach (var tab in Descendants<DockTab>(dock).Where(t => t.PeekOnly))
                    {
                        var label = (TextBlock)tab.FindName("PeekWord");
                        Assert.True(label.IsVisible);
                        var bounds = label.TransformToAncestor(dock).TransformBounds(new Rect(label.RenderSize));
                        Assert.True(bounds.Right > 10 && bounds.Left < dock.ActualWidth - 10, $"Peek text offscreen on {edge}: {bounds}");
                    }
                    var hoverTab = Descendants<DockTab>(dock).First(t => t.PeekOnly);
                    if (edge == DockEdge.Top)
                    {
                        var topCards = Descendants<DockTab>(dock).Where(t => t.PeekOnly).ToArray();
                        foreach (var current in topCards)
                        {
                            typeof(DockTab).GetMethod("Tab_MouseEnter", BindingFlags.Instance | BindingFlags.NonPublic)!
                                .Invoke(current, new object[] { current, new MouseEventArgs(Mouse.PrimaryDevice, 0) });
                            Pump(300);
                            foreach (var next in topCards.Where(t => t != current))
                            {
                                var surface = (FrameworkElement)next.FindName("TabBorder");
                                var bounds = surface.TransformToAncestor(dock).TransformBounds(new Rect(surface.RenderSize));
                                var point = new Point(bounds.Left + 8, 12);
                                Assert.True(dock.InputHitTest(point) is DependencyObject hit && next.IsAncestorOf(hit),
                                    "Expanded top card blocks another card's hover target.");
                            }
                            typeof(DockTab).GetMethod("Tab_MouseLeave", BindingFlags.Instance | BindingFlags.NonPublic)!
                                .Invoke(current, new object[] { current, new MouseEventArgs(Mouse.PrimaryDevice, 0) });
                        }
                        Capture(dock, "top-spread");
                    }
                    var hoverSlide = (TranslateTransform)hoverTab.FindName("Slide");
                    var resting = new Point(hoverSlide.X, hoverSlide.Y);
                    var hoverEvent = new MouseEventArgs(Mouse.PrimaryDevice, 0);
                    typeof(DockTab).GetMethod("Tab_MouseEnter", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(hoverTab, new object[] { hoverTab, hoverEvent });
                    Assert.Equal(resting, new Point(hoverSlide.X, hoverSlide.Y));
                    Pump(90);
                    Assert.NotEqual(resting, new Point(hoverSlide.X, hoverSlide.Y));
                    Assert.True(Math.Abs(hoverSlide.X) + Math.Abs(hoverSlide.Y) > .1, "Hover enter snapped to its target.");
                    Pump();
                    var expanded = new Point(hoverSlide.X, hoverSlide.Y);
                    typeof(DockTab).GetMethod("Tab_MouseLeave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(hoverTab, new object[] { hoverTab, hoverEvent });
                    Assert.Equal(expanded, new Point(hoverSlide.X, hoverSlide.Y));
                    Pump(90);
                    Assert.NotEqual(expanded, new Point(hoverSlide.X, hoverSlide.Y));
                    Assert.NotEqual(resting, new Point(hoverSlide.X, hoverSlide.Y));
                    Pump();
                    var mouse = new MouseEventArgs(Mouse.PrimaryDevice, 0);
                    typeof(DockWindow).GetMethod("Window_MouseLeave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dock, new object[] { dock, mouse });
                    typeof(DockWindow).GetMethod("Window_MouseEnter", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dock, new object[] { dock, mouse });
                    Pump();
                    Assert.True(dock.IsPeeking);
                    Capture(dock, "dock-" + edge);
                }
                settings.DockEdge = DockEdge.Right;
                Pump(750);
                dock.Expand();
                Pump();
                foreach (var tab in Descendants<DockTab>(dock).Where(t => !t.PeekOnly && t.Note!.Pinned))
                    AssertCentered((FrameworkElement)tab.FindName("PinnedDot"), (FrameworkElement)tab.FindName("HeaderWord"), tab);
                Capture(dock, "dock-expanded");
                settings.DockEdge = DockEdge.Top;
                Pump(120);
                settings.DockEdge = DockEdge.Left;
                Pump(750);
                Assert.Equal(DockEdge.Left, dock.CurrentDockEdge);
                Assert.True(((FrameworkElement)dock.FindName("ExpandedView")).IsVisible);
                Assert.Same(Transform.Identity, ((Grid)dock.FindName("RootGrid")).RenderTransform);
                dock.FocusDock();
                Pump(250);
                Assert.True(((FrameworkElement)dock.FindName("ExpandedView")).IsVisible);
                var dockKey = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dock), 0, Key.Escape)
                { RoutedEvent = Keyboard.KeyDownEvent };
                dock.RaiseEvent(dockKey);
                Pump(250);
                Assert.True(dockKey.Handled);
                Assert.False(((FrameworkElement)dock.FindName("ExpandedView")).IsVisible);
                dock.FocusDock();
                Pump(250);
                typeof(DockWindow).GetMethod("Window_Deactivated", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(dock, new object?[] { dock, EventArgs.Empty });
                Pump(250);
                Assert.False(((FrameworkElement)dock.FindName("ExpandedView")).IsVisible);
                dock.Close();
                var manager = App.GetService<WindowManager>();
                manager.Initialize(store, settings);
                manager.ShowDock();
                Pump(250);
                var managedDock = Assert.Single(app.Windows.OfType<DockWindow>().Where(window => window.IsVisible));
                Assert.True(managedDock.IsVisible);
                var dockHandle = new System.Windows.Interop.WindowInteropHelper(managedDock).Handle;
                var oldMonitor = settings.DockMonitorId;
                var oldEdge = settings.DockEdge;
                var above = typeof(WindowManager).GetMethod("KeepDockAboveApplications", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var coveringApp = new Window { Title = "Maximized application regression check", WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.CanResize, ShowActivated = false, ShowInTaskbar = false, Background = Brushes.SlateGray };
                var displayScale = Ledge.Native.Interop.User32.GetDpiForSystem() / 96d;
                foreach (var display in System.Windows.Forms.Screen.AllScreens)
                {
                    coveringApp.WindowState = WindowState.Normal;
                    coveringApp.Left = display.WorkingArea.Left / displayScale;
                    coveringApp.Top = display.WorkingArea.Top / displayScale;
                    coveringApp.Width = display.WorkingArea.Width / displayScale;
                    coveringApp.Height = display.WorkingArea.Height / displayScale;
                    coveringApp.Show();
                    coveringApp.WindowState = WindowState.Maximized;
                    settings.DockMonitorId = display.DeviceName;
                    foreach (var edge in new[] { DockEdge.Left, DockEdge.Right, DockEdge.Top })
                    {
                        settings.DockEdge = edge;
                        Pump(750);
                        Assert.True(Ledge.Native.Interop.User32.SetWindowPos(dockHandle, Ledge.Native.Interop.User32.HWND_NOTOPMOST,
                            0, 0, 0, 0, Ledge.Native.Interop.User32.SWP_NOMOVE | Ledge.Native.Interop.User32.SWP_NOSIZE | Ledge.Native.Interop.User32.SWP_NOACTIVATE));
                        var active = Ledge.Native.Interop.User32.GetForegroundWindow();
                        above.Invoke(manager, null);
                        Assert.Equal(active, Ledge.Native.Interop.User32.GetForegroundWindow());
                        Assert.NotEqual(0, Ledge.Native.Interop.User32.GetWindowLongPtr(dockHandle, Ledge.Native.Interop.User32.GWL_EXSTYLE) & Ledge.Native.Interop.User32.WS_EX_TOPMOST);
                        var predecessor = new System.Windows.Interop.WindowInteropHelper(coveringApp).Handle;
                        var dockIsAbove = false;
                        for (var i = 0; i < 4096 && predecessor != 0; i++)
                        {
                            predecessor = Ledge.Native.Interop.User32.GetWindow(predecessor, 3); // GW_HWNDPREV: walk toward the front.
                            if (predecessor == dockHandle) { dockIsAbove = true; break; }
                        }
                        Assert.True(dockIsAbove, $"The {edge} dock must be in front of the maximized application on {display.DeviceName}.");
                        Assert.True(managedDock.IsVisible);
                    }
                }
                coveringApp.Close();
                settings.DockMonitorId = oldMonitor;
                settings.DockEdge = oldEdge;
                Pump(750);
                var dpi = Ledge.Native.Interop.User32.GetDpiForSystem() / 96d;
                var offscreenLeft = MonitorCatalog.GetAvailable().Min(m => m.Left) / dpi - 300;
                foreach (var edge in new[] { DockEdge.Left, DockEdge.Right, DockEdge.Top })
                {
                    settings.DockEdge = edge;
                    Pump(800);
                    managedDock.Collapse();
                    typeof(DockWindow).GetMethod("Peek", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(managedDock, null);
                    var card = Descendants<DockTab>(managedDock).First(t => t.PeekOnly);
                    store.SetPosition(store.Notes.Single(n => n.Id == card.Note!.Id), new NotePosition(offscreenLeft, 80, 280, 320));
                    typeof(DockTab).GetMethod("Tab_MouseEnter", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(card, new object[] { card, new MouseEventArgs(Mouse.PrimaryDevice, 0) });
                    Pump(600);
                    var surface = (FrameworkElement)card.FindName("TabBorder");
                    var clickPoint = surface.TranslatePoint(new Point(surface.ActualWidth / 2, surface.ActualHeight / 2), managedDock);
                    var hit = Assert.IsAssignableFrom<UIElement>(managedDock.InputHitTest(clickPoint));
                    Assert.True(card.IsAncestorOf(hit) || ReferenceEquals(card, hit), $"Dock click missed the note on {edge}.");
                    void ClickCard() => hit.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                        { RoutedEvent = Mouse.MouseDownEvent });
                    void AssertOnScreen(NoteWindow opened)
                    {
                        var bounds = new Rect(opened.Left, opened.Top, opened.Width, opened.Height);
                        Assert.Contains(MonitorCatalog.GetAvailable(), m => new Rect(m.Left / dpi, m.Top / dpi, m.Width / dpi, m.Height / dpi).Contains(bounds));
                    }
                    ClickCard();
                    Pump(200);
                    var opened = Assert.Single(app.Windows.OfType<NoteWindow>());
                    Assert.Equal(card.Note!.Id, opened.Note!.Id);
                    AssertOnScreen(opened);
                    opened.Left = offscreenLeft;
                    opened.WindowState = WindowState.Minimized;
                    ClickCard();
                    Pump(200);
                    Assert.Same(opened, Assert.Single(app.Windows.OfType<NoteWindow>()));
                    Assert.Equal(WindowState.Normal, opened.WindowState);
                    AssertOnScreen(opened);
                    foreach (var monitor in MonitorCatalog.GetAvailable())
                    {
                        var position = new Point(monitor.Left / dpi + 20, monitor.Top / dpi + 20);
                        opened.Left = position.X;
                        opened.Top = position.Y;
                        opened.EnsureOnScreen();
                        Assert.Equal(position, new Point(opened.Left, opened.Top));
                    }
                    Capture(opened, $"dock-open-{edge}");
                    opened.Close();
                    Pump(250);
                }
                using var tray = new SystemTrayService();
                tray.Initialize(manager);
                var trayIcon = (TaskbarIcon)typeof(SystemTrayService).GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                var hover = new RoutedEventArgs(TaskbarIcon.PreviewTrayToolTipOpenEvent);
                trayIcon.RaiseEvent(hover);
                Assert.True(hover.Handled);
                Assert.Null(typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray));
                trayIcon.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayRightMouseUpEvent));
                var hoverMenu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                Assert.True(hoverMenu.IsOpen);
                Assert.Contains(hoverMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Settings"));
                trayIcon.RaiseEvent(new RoutedEventArgs(TaskbarIcon.PreviewTrayToolTipOpenEvent));
                Assert.Same(hoverMenu, typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray));
                var outsideInput = new TextBox();
                var outsideWindow = new Window { Width = 180, Height = 120, ShowInTaskbar = false, Content = outsideInput };
                outsideWindow.Show();
                // The menu opens under the pointer; a person reaching for another window moves it off the menu first.
                var outsideHandle = new System.Windows.Interop.WindowInteropHelper(outsideWindow).Handle;
                if (Ledge.Native.Interop.User32.GetWindowRect(outsideHandle, out var outsideBounds))
                    Ledge.Native.Interop.User32.SetCursorPos((outsideBounds.Left + outsideBounds.Right) / 2, (outsideBounds.Top + outsideBounds.Bottom) / 2);
                outsideWindow.Activate();
                outsideInput.Focus();
                Pump(250);
                // Windows may deny foreground activation to a background test process.
                if (Ledge.Native.Interop.User32.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(outsideWindow).Handle)
                    Assert.False(hoverMenu.IsOpen);
                else
                    hoverMenu.IsOpen = false;
                outsideWindow.Close();
                typeof(SystemTrayService).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null);
                var hideMenu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                Assert.False(hideMenu.StaysOpen);
                Pump(100);
                var hookField = typeof(SystemTrayService).GetField("_mouseHook", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.True((nint)hookField.GetValue(tray)! != 0, $"Hook missing: open={hideMenu.IsOpen}, hwnd={typeof(SystemTrayService).GetField("_menuHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)}, error={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");
                var popupSource = Assert.IsType<System.Windows.Interop.HwndSource>(PresentationSource.FromVisual(hideMenu));
                Assert.True(Ledge.Native.Interop.User32.GetWindowRect(popupSource.Handle, out var menuBounds));
                var dismissClick = typeof(SystemTrayService).GetMethod("DismissOnOutsideClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
                dismissClick.Invoke(tray, new object[] { new Ledge.Native.Interop.User32.POINT
                    { X = menuBounds.Left + 5, Y = menuBounds.Top + 5 } });
                Pump(50);
                Assert.True(hideMenu.IsOpen);
                dismissClick.Invoke(tray, new object[] { new Ledge.Native.Interop.User32.POINT
                    { X = menuBounds.Left - 5, Y = menuBounds.Top } });
                Pump(350); // Includes the popup's closing animation before checking cleanup.
                Assert.False(hideMenu.IsOpen); // No focus/deactivation or WPF capture event required.
                Assert.Equal((nint)0, (nint)hookField.GetValue(tray)!);
                // Pressing an item in a menu opened from the hidden-icons flyout closes that flyout and moves the
                // foreground before the click lands; the menu must stay open so the item still runs.
                typeof(SystemTrayService).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null);
                var flyoutMenu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                Pump(100);
                Assert.True(Ledge.Native.Interop.User32.GetWindowRect(((System.Windows.Interop.HwndSource)PresentationSource.FromVisual(flyoutMenu)).Handle, out var flyoutBounds));
                var checkForeground = typeof(SystemTrayService).GetMethod("CheckForegroundChange", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var otherApp = new System.Windows.Interop.WindowInteropHelper(managedDock).Handle;
                var baseline = (nint)checkForeground.Invoke(tray, new object[] { flyoutMenu, (nint)1, otherApp,
                    new Ledge.Native.Interop.User32.POINT { X = flyoutBounds.Left + 5, Y = flyoutBounds.Top + 5 } })!;
                Assert.True(flyoutMenu.IsOpen, "A press on the menu must not close it before the item's click arrives.");
                Assert.Equal(otherApp, baseline);
                checkForeground.Invoke(tray, new object[] { flyoutMenu, (nint)1, otherApp,
                    new Ledge.Native.Interop.User32.POINT { X = flyoutBounds.Left - 50, Y = flyoutBounds.Top } });
                Assert.False(flyoutMenu.IsOpen, "Switching to another app away from the menu still closes it.");
                Pump(350);
                typeof(SystemTrayService).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null);
                hideMenu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                var outsideClick = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                { RoutedEvent = Mouse.PreviewMouseDownOutsideCapturedElementEvent };
                hideMenu.RaiseEvent(outsideClick);
                Pump(100);
                Assert.False(hideMenu.IsOpen);
                typeof(SystemTrayService).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null);
                hideMenu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                var hideItem = hideMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Hide notes"));
                hideItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Pump(100);
                Assert.False(managedDock.IsVisible);
                typeof(SystemTrayService).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null);
                var unhideMenu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                var unhideItem = unhideMenu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Unhide notes"));
                unhideItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Pump(250);
                Assert.True(managedDock.IsVisible);
                for (var i = 0; i < 2; i++)
                {
                    if (i == 1) app.Resources.MergedDictionaries.Add(dark);
                    typeof(SystemTrayService).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tray, null);
                    var menu = (ContextMenu)typeof(SystemTrayService).GetField("_contextMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                    Assert.Equal(PlacementMode.MousePoint, menu.Placement);
                    menu.UpdateLayout();
                    Assert.False(menu.StaysOpen);
                    Assert.IsType<ContinuousSurface>(menu.Template.FindName("MenuSurface", menu));
                    Assert.Equal(2, menu.Items.OfType<Separator>().Count());
                    foreach (var separator in menu.Items.OfType<Separator>())
                    {
                        var rule = (Border)separator.Template.FindName("Rule", separator);
                        Assert.NotNull(rule);
                        Assert.True(rule.ActualWidth >= menu.ActualWidth - 40, $"Divider too short: {rule.ActualWidth} / {menu.ActualWidth}");
                    }
                    foreach (var separator in menu.Items.OfType<Separator>())
                    {
                        var rule = (Border)separator.Template.FindName("Rule", separator);
                        Assert.Equal(((SolidColorBrush)app.FindResource("MenuDividerBrush")).Color, ((SolidColorBrush)rule.Background).Color);
                    }
                    Capture(menu, i == 0 ? "tray-menu" : "tray-menu-dark");
                    menu.Items.OfType<MenuItem>().Single(m => Equals(m.Header, "Settings"))
                        .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var unified = Assert.Single(app.Windows.OfType<LibraryWindow>());
                    Assert.True(((ContentControl)unified.FindName("SettingsHost")).IsVisible);
                    var icon = (TaskbarIcon)typeof(SystemTrayService).GetField("_notifyIcon", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tray)!;
                    icon.RaiseEvent(new RoutedEventArgs(TaskbarIcon.TrayMouseDoubleClickEvent));
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    Assert.Same(unified, Assert.Single(app.Windows.OfType<LibraryWindow>()));
                    Assert.False(((ContentControl)unified.FindName("SettingsHost")).IsVisible);
                    unified.Close();
                }
                app.Resources.MergedDictionaries.Remove(dark);
                // This used to deadlock with a DispatcherSynchronizationContext.
                store.ForceSave();
                settings.SaveAsync().GetAwaiter().GetResult();
                Assert.Contains("Updated note", File.ReadAllText(persistence.GetStorePath()));
                app.Shutdown();
            }
            catch (Exception exception) { failure = exception; Console.WriteLine(exception); }
            finally
            {
                Application.Current?.Shutdown();
                Dispatcher.CurrentDispatcher.InvokeShutdown();
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(180)), "UI construction or shutdown hung."); // screenshot runs (LEDGE_CAPTURE_DIR) take longer
        Assert.Null(failure);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T item) yield return item;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    private static void AssertCentered(FrameworkElement dot, FrameworkElement label, Visual ancestor)
    {
        var dotCenter = dot.TransformToAncestor(ancestor).Transform(new Point(0, dot.ActualHeight / 2)).Y;
        var labelCenter = label.TransformToAncestor(ancestor).Transform(new Point(0, label.ActualHeight / 2)).Y;
        Assert.InRange(Math.Abs(dotCenter - labelCenter), 0, 1);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint User32SendMessage(nint hwnd, int message, nint wParam, nint lParam);

    private static void Pump(int milliseconds = 600)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void CaptureDockFrame(Window dock, GifBitmapEncoder frames)
    {
        // Render the actual clipped window, at its screen position, without auto-fitting
        // a VisualBrush (which would hide position and clipping regressions).
        var screen = SystemParameters.WorkArea;
        var width = 800;
        var ratio = width / screen.Width;
        var height = (int)(screen.Height * ratio);
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(Brushes.DimGray, null, new Rect(0, 0, width, height));
            drawing.DrawImage(Snapshot(dock), new Rect((dock.Left - screen.Left) * ratio,
                (dock.Top - screen.Top) * ratio, dock.ActualWidth * ratio, dock.ActualHeight * ratio));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var metadata = new BitmapMetadata("gif");
        metadata.SetQuery("/grctlext/Delay", (ushort)3);
        frames.Frames.Add(BitmapFrame.Create(bitmap, null, metadata, null));
    }

    [Fact]
    public void SpringSettlesAndRetargetsWithoutResettingVelocity()
    {
        double value = 0, velocity = 0;
        var maximum = 0.0;
        for (var i = 0; i < 120; i++)
        {
            SpringMotion.Advance(ref value, ref velocity, 100, 1.0 / 60);
            maximum = Math.Max(maximum, value);
        }
        Assert.InRange(maximum, 100.01, 105);
        Assert.InRange(value, 99.999, 100.001);
        SpringMotion.Advance(ref value, ref velocity, 0, .05);
        Assert.True(velocity < 0 && value > 0);
        for (var i = 0; i < 60; i++) SpringMotion.Advance(ref value, ref velocity, 50, 1.0 / 30);
        Assert.InRange(value, 49.999, 50.001);
    }

    private static void VerifySearch(Application app, string directory)
    {
        var persistence = new FilePersistence(Settings.Default, Path.Combine(directory, "search"));
        var settings = new SettingsStore(persistence, Settings.Default);
        using var store = new NoteStore(persistence);
        var interview = store.Add("Recruiter call checklist\nReview the job description, rehearse examples of teamwork and prepare questions about the role.");
        var invoice = store.Add("Invoice INV-2026-118\nAsk accounts about the overdue invoice.");
        store.Archive(invoice);
        var window = new LibraryWindow(store, settings);
        window.Show();
        Pump(300);
        var search = (Ledge.App.Controls.SearchBox)window.FindName("SearchBox");
        var results = (ListView)window.FindName("SearchResults");
        search.SearchText = "INV-2026-118";
        Pump(750);
        // Search runs in the background; on a busy machine the first results can take longer.
        for (var wait = 0; wait < 30 && !results.Items.OfType<NoteRow>().Any(); wait++) Pump(100);
        Assert.Equal(invoice.Id, Assert.Single(results.Items.OfType<NoteRow>()).Note.Id);
        Assert.Contains("Archived", ((NoteRow)results.Items[0]).SearchMetaText);
        Assert.Contains("INV-2026-118", ((NoteRow)results.Items[0]).PreviewText + ((NoteRow)results.Items[0]).Excerpt);
        search.SearchText = "invoice";
        search.SearchText = "teamwork";
        Pump(750);
        Assert.Equal(interview.Id, Assert.Single(results.Items.OfType<NoteRow>()).Note.Id);
        store.Delete(interview);
        Assert.Empty(results.Items);
        Pump(800);
        Assert.Empty(results.Items);
        store.UndoDelete();
        Pump(1000);
        Assert.Equal(interview.Id, Assert.Single(results.Items.OfType<NoteRow>()).Note.Id);
        search.SearchText = "zzzz-no-such-word";
        Pump(750);
        Assert.Empty(results.Items);
        Assert.Equal("No matches", ((TextBlock)window.FindName("SearchStatus")).Text);

        // Pro: tags filter the list and are searchable, locked notes show no text, Pro menu items are offered.
        search.SearchText = "";
        Pump(300);
        var tagged = store.Notes.First(n => n.Id == interview.Id);
        store.SetTags(tagged, ["jobs"]);
        var secret = store.Add("my secret plan");
        store.LockNote(secret, "pw1234");
        store.Relock(secret.Id);
        Pump(500);
        var tagBox = (ComboBox)window.FindName("TagComboBox");
        Assert.Equal(Visibility.Visible, tagBox.Visibility);
        tagBox.SelectedIndex = 1;
        Pump(200);
        var shownRows = Descendants<ListView>((DependencyObject)window.FindName("NotesPanel")).SelectMany(l => l.Items.OfType<NoteRow>()).ToList();
        Assert.Equal(interview.Id, Assert.Single(shownRows).Note.Id);
        tagBox.SelectedIndex = 0;
        Pump(200);
        var lockedRow = Descendants<ListView>((DependencyObject)window.FindName("NotesPanel")).SelectMany(l => l.Items.OfType<NoteRow>()).Single(r => r.Note.Id == secret.Id);
        Assert.Equal("Locked note", lockedRow.PreviewText);
        search.SearchText = "#jobs";
        Pump(750);
        Assert.Equal(interview.Id, Assert.Single(results.Items.OfType<NoteRow>()).Note.Id);
        search.SearchText = "secret";
        Pump(750);
        Assert.Empty(results.Items);
        var proItems = Ledge.App.Controls.AppMenus.ProNoteItems(() => store.Notes.First(n => n.Id == secret.Id), () => window).OfType<MenuItem>().ToList();
        Assert.Equal(4, proItems.Count);
        Assert.Contains(proItems, i => (string)i.Header == "Remove password…");
        Assert.Contains(proItems, i => i.InputGestureText == "Pro");
        foreach (var theme in new[] { "Midnight", "Paper" })
        {
            var colors = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/Colors.{theme}.xaml") };
            Assert.IsType<SolidColorBrush>(colors["PrimaryTextBrush"]);
            app.Resources.MergedDictionaries.Add(colors);
            Capture(window, "library-theme-" + theme);
            app.Resources.MergedDictionaries.Remove(colors);
        }

        // Paper and Midnight draw their own pattern on window backgrounds; Light and Dark draw none.
        foreach (var (theme, patterned) in new[] { ("Light", false), ("Dark", false), ("Paper", true), ("Midnight", true) })
        {
            var colors = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/Colors.{theme}.xaml") };
            app.Resources.MergedDictionaries.Add(colors);
            window.UpdateLayout();
            Assert.Equal(patterned, Descendants<ContinuousSurface>(window).First().Decoration != null);
            if (patterned && Environment.GetEnvironmentVariable("LEDGE_CAPTURE_DIR") != null)
            {
                // The same view with a note selected, then Settings > Appearance, to check boxes stay visible on the pattern.
                search.SearchText = "";
                Pump(300);
                var notesList = Descendants<ListView>(window).First(l => l.IsVisible && l.Items.Count > 0);
                notesList.SelectedIndex = 0;
                ScreenCapture(window, "screen-theme-" + theme);
                var settingsNavigation = (RadioButton)window.FindName("SettingsNavigation");
                settingsNavigation.IsChecked = true;
                settingsNavigation.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Pump(200);
                Descendants<TabControl>(window).First(t => t.IsVisible).SelectedIndex = 1;
                ScreenCapture(window, "screen-settings-" + theme);
                var notesNavigation = (RadioButton)window.FindName("NotesNavigation");
                notesNavigation.IsChecked = true;
                notesNavigation.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Pump(200);
            }
            app.Resources.MergedDictionaries.Remove(colors);
        }

        // The colour picker turns what you drag into the colour you see, and back again.
        var sample = Color.FromRgb(0xF4, 0xA2, 0x61);
        var (hue, saturation, value) = ColorPicker.ToHsv(sample);
        Assert.Equal(sample, ColorPicker.FromHsv(hue, saturation, value));
        // Custom themes stay readable whatever colours are picked.
        foreach (var accent in new[] { Colors.Yellow, Colors.White, Color.FromRgb(0x2F, 0x6F, 0x8F) })
        {
            Assert.True(CustomPalette.Contrast(Colors.White, CustomPalette.ButtonSafe(accent)) >= 3);
            foreach (var background in new[] { Colors.White, Colors.Black, Color.FromRgb(0x80, 0x80, 0x80) })
                Assert.True(CustomPalette.Contrast(CustomPalette.Readable(CustomPalette.ButtonSafe(accent), background), background) >= 4.5);
        }

        void CaptureDialog(string title, string name, Action show)
        {
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = app.Windows.OfType<Window>().Last(w => w.Title == title && w.IsVisible);
                ScreenCapture(dialog, name);
                dialog.Close();
            }), DispatcherPriority.ApplicationIdle);
            show();
        }
        CaptureDialog("Colour", "screen-colour-picker", () => Assert.Null(Dialogs.CustomColor(window, "Butter")));
        CaptureDialog("Custom theme", "screen-custom-theme", () => Assert.Null(Dialogs.CustomTheme(window, "#1B2433", "#C2872E", ThemeTexture.Stars)));
        CaptureDialog("Version history", "screen-version-history", () => Assert.Null(Dialogs.VersionHistory(window, new[]
        {
            new NoteVersion(DateTime.UtcNow.AddMinutes(-40), "Shopping list\n- milk\n- eggs", null),
            new NoteVersion(DateTime.UtcNow.AddDays(-1), "Shopping list\n- milk", null),
        })));
        CaptureDialog("Version history", "screen-locked-history", () =>
            Dialogs.Info(window, "Version history", "Locked notes do not keep earlier versions, because those copies would not be encrypted."));
        window.Close();
    }

    private static void Capture(FrameworkElement window, string name, bool settle = true)
    {
        if (settle) Pump();
        window.UpdateLayout();
        var directory = Environment.GetEnvironmentVariable("LEDGE_CAPTURE_DIR");
        if (directory == null) return;
        Directory.CreateDirectory(directory);
        SaveSnapshot(Snapshot(window), Path.Combine(directory, name + ".png"));
    }

    /// <summary>Grabs the window as it really looks on screen, including the glass and the title bar, which RenderTargetBitmap cannot see.</summary>
    private static void ScreenCapture(Window window, string name)
    {
        var directory = Environment.GetEnvironmentVariable("LEDGE_CAPTURE_DIR");
        if (directory == null) return;
        Directory.CreateDirectory(directory);
        var wasTopmost = window.Topmost;
        window.Topmost = true; // other windows on the desktop must not cover the grab
        Pump(400);
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var oldAwareness = SetThreadDpiAwarenessContext(-4); // real pixels, whatever the display scaling
        GetWindowRect(handle, out var rect);
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, rect.Right - rect.Left, rect.Bottom - rect.Top);
        var previous = SelectObject(memory, bitmap);
        BitBlt(memory, 0, 0, rect.Right - rect.Left, rect.Bottom - rect.Top, screen, rect.Left, rect.Top, 0x00CC0020 | 0x40000000);
        SelectObject(memory, previous);
        SetThreadDpiAwarenessContext(oldAwareness);
        window.Topmost = wasTopmost;
        var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        DeleteObject(bitmap);
        DeleteDC(memory);
        ReleaseDC(0, screen);
        SaveSnapshot(source, Path.Combine(directory, name + ".png"));
    }

    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool BitBlt(nint dest, int x, int y, int width, int height, nint source, int sx, int sy, int operation);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);

    private static RenderTargetBitmap Snapshot(FrameworkElement window)
    {
        var bitmap = new RenderTargetBitmap((int)(window.ActualWidth + window.Margin.Left + window.Margin.Right), (int)(window.ActualHeight + window.Margin.Top + window.Margin.Bottom), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        return bitmap;
    }

    private static void SaveSnapshot(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
