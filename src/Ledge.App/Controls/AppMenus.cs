namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Ledge.App.Services;

internal static class AppMenus
{
    // Another program (clipboard manager, remote desktop) can hold the clipboard; that must not crash Ledge.
    public static bool TryCopy(string text)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try { Clipboard.SetDataObject(text, true); return true; }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(50); }
        }
        MessageBox.Show("Another program is using the clipboard. Please try copying again.", "Ledge", MessageBoxButton.OK, MessageBoxImage.Information);
        return false;
    }

    public static ContextMenu TextEditing(TextBoxBase target)
    {
        var menu = new ContextMenu();
        EnableOverlayDismissal(menu);
        target.PreviewMouseRightButtonDown += (_, e) => SelectSpellingWord(target, e.GetPosition(target));
        target.ContextMenuOpening += (_, args) => AddSpellingItems(menu, target);
        void Add(string label, RoutedUICommand command, string shortcut)
            => menu.Items.Add(new MenuItem { Header = label, Command = command, CommandTarget = target, InputGestureText = shortcut });
        Add("Undo", ApplicationCommands.Undo, "Ctrl+Z");
        Add("Redo", ApplicationCommands.Redo, "Ctrl+Y");
        menu.Items.Add(new Separator());
        Add("Cut", ApplicationCommands.Cut, "Ctrl+X");
        Add("Copy", ApplicationCommands.Copy, "Ctrl+C");
        Add("Paste", ApplicationCommands.Paste, "Ctrl+V");
        Add("Delete", ApplicationCommands.Delete, "Del");
        menu.Items.Add(new Separator());
        Add("Select all", ApplicationCommands.SelectAll, "Ctrl+A");
        return menu;
    }

    private static void AddSpellingItems(ContextMenu menu, TextBoxBase target)
    {
        foreach (var item in menu.Items.OfType<MenuItem>().Where(item => item.Tag as string == "Spelling").ToList())
            menu.Items.Remove(item);
        foreach (var separator in menu.Items.OfType<Separator>().Where(separator => separator.Tag as string == "Spelling").ToList())
            menu.Items.Remove(separator);

        SpellingError? error = null;
        if (target is TextBox plain)
        {
            var index = plain.CaretIndex;
            if (index < 0 || index >= plain.Text.Length) return;
            error = plain.GetSpellingError(index);
            if (error != null) plain.Select(plain.GetSpellingErrorStart(index), plain.GetSpellingErrorLength(index));
        }
        else if (target is RichTextBox rich)
        {
            error = rich.GetSpellingError(rich.CaretPosition);
            var range = rich.GetSpellingErrorRange(rich.CaretPosition);
            if (range != null) rich.Selection.Select(range.Start, range.End);
        }
        if (error == null) return;
        var suggestions = error.Suggestions.Take(3).ToList();
        var insertAt = 0;
        foreach (var suggestion in suggestions)
        {
            var item = new MenuItem { Header = suggestion, Tag = "Spelling" };
            item.Click += (_, _) => error.Correct(suggestion);
            menu.Items.Insert(insertAt++, item);
        }

        var ignore = new MenuItem { Header = "Ignore", Tag = "Spelling" };
        ignore.Click += (_, _) => error.IgnoreAll();
        menu.Items.Insert(insertAt++, ignore);
        menu.Items.Insert(insertAt, new Separator { Tag = "Spelling" });
    }

    private static void SelectSpellingWord(TextBoxBase control, Point point)
    {
        if (control is RichTextBox rich)
        {
            var position = rich.GetPositionFromPoint(point, true);
            if (position != null) rich.CaretPosition = position;
            return;
        }
        if (control is not TextBox target) return;
        var index = target.GetCharacterIndexFromPoint(point, true);
        if (index >= 0 && index < target.Text.Length)
        {
            target.CaretIndex = index;
            var error = target.GetSpellingError(index);
            if (error != null)
                target.Select(target.GetSpellingErrorStart(index), target.GetSpellingErrorLength(index));
        }
    }

    /// <summary>Reminder, tags, history and lock actions for one note; Pro-only ones are marked "Pro" until upgraded.</summary>
    public static IEnumerable<object> ProNoteItems(Func<Ledge.Core.Models.Note?> note, Func<Window?> owner)
    {
        var windows = App.GetService<WindowManager>();
        var pro = App.GetService<ProService>().IsPro;
        MenuItem Item(string label, Action<Ledge.Core.Models.Note, Window?> action, bool proOnly = true)
        {
            var item = new MenuItem { Header = label, InputGestureText = proOnly && !pro ? "Pro" : "" };
            item.Click += (_, _) => { if (note() is { } current) action(current, owner()); };
            return item;
        }
        var current = note();
        yield return Item(current?.ReminderAt != null ? "Change reminder…" : "Remind me…", windows.EditReminder);
        yield return Item("Tags…", windows.EditTags);
        yield return Item("Version history…", windows.ShowHistory);
        yield return current?.Lock != null
            ? Item("Remove password…", windows.RemoveLock, proOnly: false)
            : Item("Lock with password…", windows.LockNote);
    }

    public static ContextMenu NoteActions(Action delete, Func<Ledge.Core.Models.Note?>? note = null)
    {
        var menu = new ContextMenu();
        EnableOverlayDismissal(menu);
        if (note != null)
        {
            // Rebuilt on each opening so labels follow the note (locked, reminder set) and the Pro state.
            menu.Opened += (_, _) =>
            {
                foreach (var old in menu.Items.OfType<FrameworkElement>().Where(i => i.Tag as string == "Pro").ToList()) menu.Items.Remove(old);
                var index = 0;
                foreach (var item in ProNoteItems(note, () => Window.GetWindow(menu.PlacementTarget)).Cast<FrameworkElement>().Append(new Separator()))
                {
                    item.Tag = "Pro";
                    menu.Items.Insert(index++, item);
                }
            };
        }
        void Add(string label, Action action, bool destructive = false)
        {
            var item = new MenuItem { Header = label, Tag = destructive ? "Destructive" : null };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Open dock", () => App.GetService<WindowManager>().FocusDock());
        Add("New note", () => App.GetService<WindowManager>().CreateNewNote());
        Add("All notes", () => App.GetService<WindowManager>().ShowLibrary());
        Add("Settings", () => App.GetService<WindowManager>().ShowSettings());
        menu.Items.Add(new Separator());
        Add("Delete note", delete, true);
        return menu;
    }

    internal static void EnableOverlayDismissal(ContextMenu menu)
    {
        menu.StaysOpen = false;
        menu.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            menu.IsOpen = false;
            e.Handled = true;
        };
    }
}
