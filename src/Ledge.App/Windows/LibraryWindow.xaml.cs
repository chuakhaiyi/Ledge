namespace Ledge.App.Windows;

using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using Ledge.App.Services;
using Ledge.Core.Services;
using Ledge.Core.Models;

public partial class LibraryWindow : Window
{
    private readonly NoteStore _noteStore;
    private readonly SettingsStore _settingsStore;
    private readonly ObservableCollection<NoteRow> _allRows = [];
    private readonly List<ListView> _sectionLists = [];
    private ICollectionView? _pinnedView;
    private ICollectionView? _notesView;
    private ICollectionView? _archivedView;
    private string _currentSearch = "";
    private NoteSortMode _sortMode = NoteSortMode.ModifiedDesc;
    private bool _showArchived = false;
    private string? _tagFilter;
    private bool _updatingTags;
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly Ledge.App.Controls.SettingsPanel _settingsPanel;
    private CancellationTokenSource? _searchCancellation;
    private int _searchGeneration;
    private bool _closed, _searchInteracting;
    private SearchHit[]? _pendingResults;
    private SearchDocument[] _requestedDocuments = [];

    public NoteSortMode SortMode
    {
        get => _sortMode;
        set
        {
            if (_sortMode != value)
            {
                _sortMode = value;
                RefreshFilters();
            }
        }
    }

    public LibraryWindow(NoteStore noteStore, SettingsStore settingsStore)
    {
        _noteStore = noteStore;
        _settingsStore = settingsStore;
        InitializeComponent();
        Ledge.App.Controls.WindowCaption.Apply(this, captionHeight: 62, resizable: true);
        CaptionHost.Content = Ledge.App.Controls.WindowCaption.Buttons(this);
        _settingsPanel = new Ledge.App.Controls.SettingsPanel(settingsStore);
        SettingsHost.Content = _settingsPanel;
        ConfigureList(SearchResults);
        SearchResults.PreviewKeyDown += (_, _) => _searchInteracting = true;
        SearchResults.PreviewMouseDown += (_, _) => _searchInteracting = true;

        _noteStore.PropertyChanged += OnNotesChanged;
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); RefreshList(); };
        Closed += (_, _) =>
        {
            _closed = true; _previewTimer.Stop(); _searchCancellation?.Cancel(); _searchCancellation?.Dispose();
            _noteStore.PropertyChanged -= OnNotesChanged;
        };
    }

    private void OnNotesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(NoteStore.Notes)) return;
        Dispatcher.Invoke(() =>
        {
            var notes = _noteStore.Notes;
            if (_currentSearch.Length > 0)
            {
                var current = notes.ToDictionary(n => n.Id);
                if (SearchResults.ItemsSource is NoteRow[] rows)
                {
                    var valid = rows.Where(r => current.TryGetValue(r.Note.Id, out var n) && n.Text == r.Note.Text).ToArray();
                    if (valid.Length != rows.Length) SearchResults.ItemsSource = valid;
                    foreach (var row in SearchResults.Items.OfType<NoteRow>()) row.Update(current[row.Note.Id]);
                }
                // Dictionary lookups keep each keystroke linear; nested scans lagged typing with large libraries.
                var requested = _requestedDocuments.ToDictionary(d => d.Id, d => d.Text);
                if (notes.Count != requested.Count || notes.Any(n => !requested.TryGetValue(n.Id, out var text) || text != SearchText(n))) QueueSearch(750);
                return;
            }
            var shown = RowsById();
            var immediate = notes.Count != shown.Count || notes.Any(n => !shown.TryGetValue(n.Id, out var r) || r.Note.Color != n.Color || r.Note.Pinned != n.Pinned || r.Note.Archived != n.Archived
                || !ReferenceEquals(r.Note.Tags, n.Tags) || r.Note.ReminderAt != n.ReminderAt || r.Note.IsSealed != n.IsSealed);
            if (immediate) { _previewTimer.Stop(); RefreshList(); }
            else if (notes.Any(n => shown.TryGetValue(n.Id, out var r) && r.Note.Text != n.Text))
            { _previewTimer.Stop(); _previewTimer.Start(); }
        });
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Populate sort mode combo box
        SortComboBox.ItemsSource = new[]
        {
            new { Value = NoteSortMode.ModifiedDesc, Label = "Last edited" },
            new { Value = NoteSortMode.CreatedDesc, Label = "Newest first" },
            new { Value = NoteSortMode.Color, Label = "Color" },
            new { Value = NoteSortMode.Alphabetical, Label = "A to Z" }
        };
        SortComboBox.DisplayMemberPath = "Label";
        SortComboBox.SelectedValuePath = "Value";
        SortComboBox.SelectedValue = _sortMode;
        
        RefreshList();
        if (LibraryContent.IsVisible) SearchBox.FocusSearch();
    }

    public void ShowSettings()
    {
        LibraryContent.Visibility = Visibility.Collapsed;
        SettingsHost.Visibility = Visibility.Visible;
        SettingsNavigation.IsChecked = true;
        SettingsNavigation.Focus();
    }

    public void ShowNotes()
    {
        SettingsHost.Visibility = Visibility.Collapsed;
        LibraryContent.Visibility = Visibility.Visible;
        NotesNavigation.IsChecked = true;
        SearchBox.FocusSearch();
    }

    private void NotesNavigation_Click(object sender, RoutedEventArgs e) => ShowNotes();
    private void SettingsNavigation_Click(object sender, RoutedEventArgs e) => ShowSettings();

    private void RefreshList()
    {
        if (_currentSearch.Length > 0) { QueueSearch(250); return; }
        var notes = _noteStore.Notes;
        var shown = RowsById();
        var sameSections = notes.Count == shown.Count && notes.All(n => shown.TryGetValue(n.Id, out var r) && r.Note.Pinned == n.Pinned && r.Note.Archived == n.Archived);
        if (sameSections && _notesView != null && string.IsNullOrEmpty(_currentSearch))
        {
            foreach (var note in notes) shown[note.Id].Update(note);
            _pinnedView?.Refresh(); _notesView.Refresh(); _archivedView?.Refresh();
            return;
        }
        _allRows.Clear();

        foreach (var note in _noteStore.Notes)
        {
            _allRows.Add(new NoteRow(note));
        }
        UpdateTagChoices();

        BuildViews();
        BuildUI();
    }

    private void UpdateTagChoices()
    {
        var tags = _noteStore.Notes.SelectMany(n => n.Tags ?? []).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (_tagFilter != null && !tags.Contains(_tagFilter, StringComparer.OrdinalIgnoreCase)) _tagFilter = null;
        _updatingTags = true;
        TagComboBox.ItemsSource = new[] { "All tags" }.Concat(tags.Select(t => "#" + t)).ToList();
        TagComboBox.SelectedIndex = _tagFilter == null ? 0 : tags.FindIndex(t => t.Equals(_tagFilter, StringComparison.OrdinalIgnoreCase)) + 1;
        TagComboBox.Visibility = tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _updatingTags = false;
    }

    private void TagComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingTags || TagComboBox.SelectedItem is not string choice) return;
        _tagFilter = TagComboBox.SelectedIndex <= 0 ? null : choice.TrimStart('#');
        BuildViews();
        BuildUI();
    }

    private Dictionary<string, NoteRow> RowsById()
    {
        var rows = new Dictionary<string, NoteRow>(_allRows.Count);
        foreach (var row in _allRows) rows.TryAdd(row.Note.Id, row);
        return rows;
    }

    private void BuildViews()
    {
        _pinnedView = new ListCollectionView(_allRows.Where(r => r.Note.Pinned && !r.Note.Archived).ToList());
        _notesView = new ListCollectionView(_allRows.Where(r => !r.Note.Pinned && !r.Note.Archived).ToList());
        _archivedView = new ListCollectionView(_allRows.Where(r => r.Note.Archived).ToList());

        ApplyFilterAndSort(_pinnedView);
        ApplyFilterAndSort(_notesView);
        ApplyFilterAndSort(_archivedView);
    }

    private void ApplyFilterAndSort(ICollectionView view)
    {
        var tag = _tagFilter;
        view.Filter = string.IsNullOrEmpty(_currentSearch) && tag == null
            ? null
            : o => o is NoteRow row && row.Note.Text.ToLowerInvariant().Contains(_currentSearch)
                && (tag == null || row.Note.Tags?.Contains(tag, StringComparer.OrdinalIgnoreCase) == true);

        view.SortDescriptions.Clear();
        switch (_sortMode)
        {
            case NoteSortMode.ModifiedDesc:
                view.SortDescriptions.Add(new SortDescription("Note.ModifiedAt", ListSortDirection.Descending));
                break;
            case NoteSortMode.CreatedDesc:
                view.SortDescriptions.Add(new SortDescription("Note.CreatedAt", ListSortDirection.Descending));
                break;
            case NoteSortMode.Color:
                view.SortDescriptions.Add(new SortDescription("Note.Color", ListSortDirection.Ascending));
                break;
            case NoteSortMode.Alphabetical:
                view.SortDescriptions.Add(new SortDescription("Note.Text", ListSortDirection.Ascending));
                break;
        }
    }

    private void BuildUI()
    {
        _sectionLists.Clear();
        _sectionLists.Add(SearchResults);
        NotesPanel.Children.Clear();
        var anyShown = new[] { _pinnedView, _notesView, _archivedView }.Any(v => v?.Cast<NoteRow>().Any() == true);
        if (_allRows.Count == 0 || !anyShown)
        {
            NotesPanel.Children.Add(new TextBlock
            {
                Text = _allRows.Count == 0 ? "No notes yet. Create a note to get started." : _tagFilter != null ? $"No notes tagged #{_tagFilter}." : "No notes match your search.",
                Style = (Style)FindResource("SecondaryText"),
                Margin = new Thickness(0, 24, 0, 0)
            });
        }

        if (_pinnedView is not null && _pinnedView.Cast<NoteRow>().Any())
        {
            AddSection("Pinned", _pinnedView);
        }

        if (_notesView is not null && _notesView.Cast<NoteRow>().Any())
        {
            AddSection("Notes", _notesView);
        }

        if (_archivedView is not null && _archivedView.Cast<NoteRow>().Any())
        {
            var header = AddSection("Archived", _archivedView, isCollapsed: !_showArchived);
            header.Collapsed += (_, _) => _showArchived = false;
            header.Expanded += (_, _) => _showArchived = true;
        }
    }

    private Expander AddSection(string title, ICollectionView view, bool isCollapsed = false)
    {
        var count = view.Cast<NoteRow>().Count();
        var expander = new Expander
        {
            Header = new TextBlock
            {
                Text = title + (title == "Archived" ? $" ({count})" : ""),
                Style = (Style)FindResource("SectionHeaderStyle"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            },
            IsExpanded = !isCollapsed,
            Margin = new Thickness(0, 0, 0, 22)
        };

        var listView = new ListView
        {
            Style = (Style)FindResource("NotesListStyle"),
            ItemsSource = view,
            MaxHeight = 360,
            ItemTemplate = (DataTemplate)FindResource("NoteRowTemplate"),
            BorderThickness = new Thickness(0)
        };
        ConfigureList(listView);
        expander.Content = listView;
        NotesPanel.Children.Add(expander);
        return expander;
    }

    private void ConfigureList(ListView listView)
    {
        _sectionLists.Add(listView);
        listView.SelectionMode = SelectionMode.Single;
        listView.SelectionChanged += (_, e) =>
        {
            if (e.AddedItems.Count == 0) return;
            foreach (var other in _sectionLists.Where(other => other != listView)) other.SelectedItem = null;
        };
        listView.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(listView, source) is ListViewItem item)
            {
                item.IsSelected = true;
                item.Focus();
            }
        };
        // ContextMenuService must find a menu before its first opening event.
        listView.ContextMenu = new ContextMenu { StaysOpen = false };
        listView.ContextMenu.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            listView.ContextMenu.IsOpen = false;
            e.Handled = true;
        };

        listView.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && listView.SelectedItem is NoteRow row) OpenNote(row.Note);
        };
        listView.MouseDoubleClick += (_, e) =>
        {
            if (listView.SelectedItem is NoteRow row)
            {
                OpenNote(row.Note);
            }
        };

        listView.ContextMenuOpening += (_, e) =>
        {
            if (listView.SelectedItem is not NoteRow row) { e.Handled = true; return; }
            object[] items =
            [
                new MenuItem { Header = row.Note.Pinned ? "Unpin" : "Pin", Command = new RelayCommand(() => TogglePin(listView)) },
                new MenuItem { Header = row.Note.Archived ? "Restore" : "Archive", Command = new RelayCommand(() => ToggleArchive(listView)) },
                new MenuItem { Header = "Export…", Command = new RelayCommand(() => ExportNote(row)) },
                new MenuItem { Header = "Copy text", Command = new RelayCommand(() => CopyText(listView)) },
                new Separator(),
                .. Ledge.App.Controls.AppMenus.ProNoteItems(() => _noteStore.Notes.FirstOrDefault(n => n.Id == row.Note.Id), () => this),
                new Separator(),
                new MenuItem { Header = "Delete", Tag = "Destructive", Command = new RelayCommand(() => DeleteNote(listView)) }
            ];
            listView.ContextMenu.ItemsSource = items;
        };

    }

    private void SearchBox_SearchTextChanged(string query)
    {
        _currentSearch = query?.Trim() ?? "";
        _searchInteracting = false;
        foreach (var list in _sectionLists) list.SelectedItem = null;
        BrowseScroll.Visibility = _currentSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchResults.Visibility = _currentSearch.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SortComboBox.IsEnabled = _currentSearch.Length == 0;
        QueueSearch(250);
        if (_currentSearch.Length == 0) RefreshList();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { _searchInteracting = false; QueueSearch(0); e.Handled = true; }
        else if (e.Key == Key.Down && SearchResults.Items.Count > 0)
        { _searchInteracting = true; SearchResults.SelectedIndex = 0; SearchResults.Focus(); e.Handled = true; }
    }

    private void ApplySearch_Click(object sender, RoutedEventArgs e)
    {
        _searchInteracting = false;
        if (_pendingResults is { } hits) ShowResults(hits);
    }

    private void QueueSearch(int delay)
    {
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = new CancellationTokenSource();
        var generation = ++_searchGeneration;
        _pendingResults = null;
        ApplySearchButton.Visibility = Visibility.Collapsed;
        if (_closed) return;
        if (_currentSearch.Length == 0)
        { SearchResults.ItemsSource = null; SearchStatus.Text = ""; return; }
        _requestedDocuments = _noteStore.Notes.Select(n => new SearchDocument(n.Id, SearchText(n))).ToArray();
        _ = RunSearchAsync(_requestedDocuments, _currentSearch, generation, delay, _searchCancellation.Token);
    }

    private async Task RunSearchAsync(SearchDocument[] documents, string query, int generation, int delay, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(delay, cancellation);
            var keyword = await Task.Run(() => KeywordSearch.Rank(documents, query), cancellation);
            if (_closed || generation != _searchGeneration) return;
            ShowResults(keyword.Take(20).ToArray());
            SearchStatus.Text = keyword.Length == 0 ? "No matches" : "";
        }
        catch (OperationCanceledException) { }
    }

    private void ShowResults(SearchHit[] hits)
    {
        if (_searchInteracting && SearchResults.Items.Count > 0)
        {
            _pendingResults = hits;
            ApplySearchButton.Visibility = Visibility.Visible;
            return;
        }
        var current = _noteStore.Notes.ToDictionary(n => n.Id);
        var selectedId = (SearchResults.SelectedItem as NoteRow)?.Note.Id;
        SearchResults.ItemsSource = hits.Where(h => current.ContainsKey(h.Id)).Select(h => new NoteRow(current[h.Id]) { Excerpt = h.Excerpt, QueryText = _currentSearch }).ToArray();
        SearchResults.SelectedItem = SearchResults.Items.OfType<NoteRow>().FirstOrDefault(r => r.Note.Id == selectedId);
        _pendingResults = null;
        ApplySearchButton.Visibility = Visibility.Collapsed;
    }

    private void RefreshFilters()
    {
        if (_currentSearch.Length > 0) return;
        if (_pinnedView == null || _notesView == null || _archivedView == null) return;
        ApplyFilterAndSort(_pinnedView);
        ApplyFilterAndSort(_notesView);
        ApplyFilterAndSort(_archivedView);
        BuildUI(); // Rebuild to update Archived count in header
    }

    private void NewNote_Click(object sender, RoutedEventArgs e)
    {
        var windowManager = App.GetService<WindowManager>();
        windowManager.CreateNewNote();
    }

    private static string SearchText(Note note) => note.Tags is { Length: > 0 } ? note.Text + "\n" + NoteTags.Format(note.Tags) : note.Text;

    private void OpenNote(Note note)
    {
        var windowManager = App.GetService<WindowManager>();
        windowManager.ShowNoteWindow(note);
    }

    private void TogglePin(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            if (_noteStore.Notes.FirstOrDefault(n => n.Id == row.Note.Id) is { } current)
                _noteStore.Update(current with { Pinned = !current.Pinned });
        }
    }

    private void ToggleArchive(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            if (_noteStore.Notes.FirstOrDefault(n => n.Id == row.Note.Id) is not { } current) return;
            if (current.Archived) _noteStore.Unarchive(current);
            else _noteStore.Archive(current);
        }
    }

    private void DeleteNote(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            // Same path as the dock: closes the note's window (so typing is not lost) and offers Undo.
            App.GetService<WindowManager>().DeleteNote(row.Note);
        }
    }

    private bool RefuseSealed(Note note)
    {
        if (!note.IsSealed) return false;
        MessageBox.Show(this, "This note is locked. Open it with its password first.", "Ledge", MessageBoxButton.OK, MessageBoxImage.Information);
        return true;
    }

    private void CopyText(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            if (_noteStore.Notes.FirstOrDefault(n => n.Id == row.Note.Id) is { } note && !RefuseSealed(note))
                Ledge.App.Controls.AppMenus.TryCopy(note.Text);
        }
    }

    private void SortComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
{
    if (SortComboBox.SelectedValue is NoteSortMode mode)
    {
        _sortMode = mode;
        RefreshFilters();
    }
}

private void ExportNote(NoteRow row)
    {
        var note = _noteStore.Notes.FirstOrDefault(n => n.Id == row.Note.Id);
        if (note == null || RefuseSealed(note)) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Text files (*.txt)|*.txt|JSON files (*.json)|*.json",
            FileName = $"{GetSafeFileName(note.Text.Split('\n')[0])}.txt",
            DefaultExt = ".txt"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                if (dialog.FilterIndex == 1) // txt
                {
                    File.WriteAllText(dialog.FileName, note.Text);
                }
                else // json
                {
                    var json = System.Text.Json.JsonSerializer.Serialize(note, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                    File.WriteAllText(dialog.FileName, json);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Export failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private static string GetSafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = string.Concat(name.Where(c => !invalid.Contains(c))).Trim();
        return string.IsNullOrEmpty(safe) ? "Note" : safe[..Math.Min(50, safe.Length)];
    }

    public void ShowArchive()
    {
        ShowNotes();
        _showArchived = true;
        RefreshList();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.FocusSearch();
            e.Handled = true;
        }
    }
}

public enum NoteSortMode
{
    ModifiedDesc,
    CreatedDesc,
    Color,
    Alphabetical
}

public sealed class NoteRow : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Note Note { get; private set; }
    public string PreviewText => Note.IsSealed ? "Locked note" : Note.Text.Split('\n')[0].TrimEnd('\r');
    public string MetaText => $"{Note.Color.DisplayName()} · {GetRelativeTime(Note.ModifiedAt)}"
        + (Note.Lock != null ? " · Locked" : "")
        + (Note.ReminderAt is { } at ? $" · Reminder {at.ToLocalTime():ddd d MMM, h:mm tt}" : "")
        + (Note.Tags is { Length: > 0 } ? " · " + NoteTags.Format(Note.Tags) : "");
    public string ColorBrush => Note.Color.ToHex();
    private readonly string _excerpt = "";
    public string Excerpt
    {
        get
        {
            var newline = _excerpt.IndexOf('\n');
            return newline >= 0 && _excerpt[..newline].TrimEnd('\r') == PreviewText ? _excerpt[(newline + 1)..] : _excerpt;
        }
        init => _excerpt = value;
    }
    public string QueryText { get; init; } = "";
    public string SearchMetaText => (Note.Pinned ? "Pinned · " : "") + (Note.Archived ? "Archived · " : "") + MetaText;

    public NoteRow(Note note)
    {
        Note = note;
    }

    public void Update(Note note)
    {
        var old = Note;
        if (old == note) return;
        var preview = PreviewText;
        var meta = MetaText;
        Note = note;
        if (old.Text != note.Text || old.Color != note.Color || old.Pinned != note.Pinned || old.Archived != note.Archived) OnPropertyChanged(nameof(Note));
        if (preview != PreviewText) OnPropertyChanged(nameof(PreviewText));
        if (meta != MetaText) OnPropertyChanged(nameof(MetaText));
        OnPropertyChanged(nameof(SearchMetaText));
        if (old.Color != note.Color) OnPropertyChanged(nameof(ColorBrush));
    }

    private static string GetRelativeTime(DateTime dt)
    {
        var diff = DateTime.UtcNow - dt;
        if (diff.TotalMinutes < 1) return "just now";
        if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes}m ago";
        if (diff.TotalDays < 1) return $"{(int)diff.TotalHours}h ago";
        if (diff.TotalDays < 7) return $"{(int)diff.TotalDays}d ago";
        return dt.ToString("MMM d");
    }

    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    public event EventHandler? CanExecuteChanged;
    public RelayCommand(Action execute) => _execute = execute;
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute();
}
