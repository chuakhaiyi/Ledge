namespace Ledge.Core.Services;

using Ledge.Core.Models;

/// <summary>The notes a brand-new user finds on first start: a welcome and a short tour of Ledge.</summary>
public static class WelcomeNotes
{
    public const string WelcomeText =
        "Welcome to Ledge\n\n" +
        "Ledge keeps quick notes at the edge of your screen. Everything stays on this PC: no account, no cloud.\n\n" +
        "- Pinned notes sit in the dock at the side of your screen.\n" +
        "- Click a note to open it. Type, and it saves by itself.\n" +
        "- Open the note \"How to use Ledge\" for a one-minute tour.\n\n" +
        "Finished with this note? Right-click it and choose Delete note.";

    public const string TutorialText =
        "How to use Ledge\n\n" +
        "1. New note: press Ctrl+Alt+N, or click + in the dock.\n" +
        "2. All notes: press Ctrl+Alt+A to search and sort every note.\n" +
        "3. Dock: press Ctrl+Alt+D to open it from the keyboard.\n" +
        "4. Pin a note with the pin button so it stays in the dock.\n" +
        "5. Change a note's colour with the colour button, or press Ctrl+.\n" +
        "6. Add pictures and files with the Insert image and Attach file buttons in a note.\n" +
        "7. Right-click a note for more, such as Delete note.\n\n" +
        "Lists\n" +
        "- Start a line with - or 1. and a space to begin a list.\n" +
        "- Press Enter for the next item, and Enter twice to finish.\n" +
        "- Tab indents an item; Shift+Tab moves it back.\n\n" +
        "Settings let you change the theme, the dock edge, the note font and these shortcuts.";

    /// <summary>Adds the welcome and tour notes, pinned so they show in the dock, and returns the welcome note.</summary>
    public static Note AddTo(NoteStore store)
    {
        // Added tutorial first: the newest note is listed first, so the welcome note ends up on top.
        store.Pin(store.Add(TutorialText, NoteColor.Sky));
        var welcome = store.Add(WelcomeText, NoteColor.Butter);
        store.Pin(welcome);
        return store.Notes.Single(n => n.Id == welcome.Id);
    }
}
