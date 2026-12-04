namespace Ledge.App.Tests;

using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ledge.App.Windows;
using Ledge.Core.Models;
using Ledge.Core.Services;
using Xunit;

/// <summary>
/// Sharp (2x) pictures of Ledge with friendly sample notes, for the website. Runs only when LEDGE_MARKETING_DIR is set,
/// and on its own (dotnet test --filter MarketingShots), because WPF allows one App per process.
/// </summary>
public class MarketingShots
{
    [Fact]
    public void SaveWebsitePictures()
    {
        var output = Environment.GetEnvironmentVariable("LEDGE_MARKETING_DIR");
        if (output == null) return;
        Directory.CreateDirectory(output);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var directory = Path.Combine(Path.GetTempPath(), "Ledge-marketing-" + Guid.NewGuid());
            try
            {
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var name in new[] { "Colors.Light", "Styles", "Templates" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/{name}.xaml") });
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var persistence = new FilePersistence(Settings.Default, directory);
                var settings = new SettingsStore(persistence, Settings.Default with { DockEdge = DockEdge.Right });
                using var store = new NoteStore(persistence);
                store.Add("Trip to Lisbon\nPack the plug adapter and the blue jacket.", NoteColor.Moss);
                store.Add("Gift ideas\nA pottery class, a good umbrella.", NoteColor.Blush);
                store.Add("Monday call\nAsk about the new printer and the March rota.", NoteColor.Sky);
                var groceries = store.Add("Groceries\n- Oat milk\n- Lemons\n- Rye bread\n- Basil", NoteColor.Butter);
                store.Add("Dentist\nTuesday after 3, bring the form.", NoteColor.Clay);
                store.Pin(groceries);
                groceries = store.Notes.Single(n => n.Id == groceries.Id);

                var library = new LibraryWindow(store, settings) { Width = 760, Height = 620 };
                library.Show();
                Pump(900);
                Save(library, Path.Combine(output, "library.png"));
                foreach (var theme in new[] { "Dark", "Paper", "Midnight" })
                {
                    var colors = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Ledge.App;component/Resources/Colors.{theme}.xaml") };
                    app.Resources.MergedDictionaries.Add(colors);
                    Pump(600);
                    Save(library, Path.Combine(output, $"library-{theme.ToLowerInvariant()}.png"));
                    app.Resources.MergedDictionaries.Remove(colors);
                }
                library.Close();

                var note = new NoteWindow(groceries, store, settings) { Width = 300, Height = 330 };
                note.Show();
                Pump(900);
                Save(note, Path.Combine(output, "note.png"));
                note.Close();

                var dock = new DockWindow(store, settings);
                dock.Show();
                Pump(600);
                typeof(DockWindow).GetMethod("Peek", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dock, null);
                Pump(1200);
                Save(dock, Path.Combine(output, "dock.png"));
                dock.Close();
                app.Shutdown();
            }
            catch (Exception exception) { failure = exception; }
            finally { try { Directory.Delete(directory, true); } catch (IOException) { } }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "Taking the pictures hung.");
        if (failure != null) throw failure;
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Renders the window at twice its size, so the website pictures stay sharp on high-resolution screens.</summary>
    private static void Save(Window window, string path)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * 2), (int)Math.Ceiling(window.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
