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
using Ledge.Search;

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
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly SearchClient _searchClient;
    private readonly Ledge.App.Controls.SettingsPanel _settingsPanel;
    private CancellationTokenSource? _searchCancellation;
    private int _searchGeneration;
    private bool _closed, _searchInteracting, _smartFailed;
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

    public LibraryWindow(NoteStore noteStore, SettingsStore settingsStore, SearchClient? searchClient = null)
    {
        _noteStore = noteStore;
        _settingsStore = settingsStore;
        InitializeComponent();
        _settingsPanel = new Ledge.App.Controls.SettingsPanel(settingsStore);
        SettingsHost.Content = _settingsPanel;
        var storeIdentity = SemanticIndex.Hash(Path.GetFullPath(settingsStore.DataPath).ToUpperInvariant());
        var cacheRoot = settingsStore.PortableMode ? Path.Combine(Path.GetDirectoryName(settingsStore.DataPath)!, "Search")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ledge", "Search");
        _searchClient = searchClient ?? new SearchClient(Environment.ProcessPath!, Path.Combine(AppContext.BaseDirectory, "models", "search"), Path.Combine(cacheRoot, storeIdentity, "index.json"));
        ConfigureList(SearchResults);
        SearchResults.PreviewKeyDown += (_, _) => _searchInteracting = true;
        SearchResults.PreviewMouseDown += (_, _) => _searchInteracting = true;
        _settingsPanel.RebuildSearchRequested += RebuildSearch;
        _settingsStore.PropertyChanged += OnSearchSettingsChanged;
        UpdateSearchMode();

        _noteStore.PropertyChanged += OnNotesChanged;
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); RefreshList(); };
        Closed += (_, _) =>
        {
            _closed = true; _previewTimer.Stop(); _searchCancellation?.Cancel(); _searchCancellation?.Dispose();
            _searchClient.Dispose(); _noteStore.PropertyChanged -= OnNotesChanged;
            _settingsStore.PropertyChanged -= OnSearchSettingsChanged; _settingsPanel.RebuildSearchRequested -= RebuildSearch;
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
                if (notes.Count != _requestedDocuments.Length || notes.Any(n => !_requestedDocuments.Any(d => d.Id == n.Id && d.Text == n.Text))) QueueSearch(750);
                return;
            }
            var immediate = notes.Count != _allRows.Count || notes.Any(n => !_allRows.Any(r => r.Note.Id == n.Id && r.Note.Color == n.Color && r.Note.Pinned == n.Pinned && r.Note.Archived == n.Archived));
            if (immediate) { _previewTimer.Stop(); RefreshList(); }
            else if (notes.Any(n => _allRows.Any(r => r.Note.Id == n.Id && r.Note.Text != n.Text)))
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
        var sameSections = notes.Count == _allRows.Count && notes.All(n => _allRows.Any(r => r.Note.Id == n.Id && r.Note.Pinned == n.Pinned && r.Note.Archived == n.Archived));
        if (sameSections && _notesView != null && string.IsNullOrEmpty(_currentSearch))
        {
            foreach (var row in _allRows) row.Update(notes.Single(n => n.Id == row.Note.Id));
            _pinnedView?.Refresh(); _notesView.Refresh(); _archivedView?.Refresh();
            return;
        }
        _allRows.Clear();

        foreach (var note in _noteStore.Notes)
        {
            _allRows.Add(new NoteRow(note));
        }

        BuildViews();
        BuildUI();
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
        view.Filter = string.IsNullOrEmpty(_currentSearch)
            ? null
            : o => o is NoteRow row && row.Note.Text.ToLowerInvariant().Contains(_currentSearch);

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
        if (_allRows.Count == 0 || !_allRows.Any(r => r.Note.Text.ToLowerInvariant().Contains(_currentSearch)))
        {
            NotesPanel.Children.Add(new TextBlock
            {
                Text = _allRows.Count == 0 ? "No notes yet. Create a note to get started." : "No notes match your search.",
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
            listView.ContextMenu.ItemsSource = new object[]
            {
                new MenuItem { Header = row.Note.Pinned ? "Unpin" : "Pin", Command = new RelayCommand(() => TogglePin(listView)) },
                new MenuItem { Header = row.Note.Archived ? "Restore" : "Archive", Command = new RelayCommand(() => ToggleArchive(listView)) },
                new MenuItem { Header = "Export…", Command = new RelayCommand(() => ExportNote(row)) },
                new MenuItem { Header = "Copy text", Command = new RelayCommand(() => CopyText(listView)) },
                new Separator(),
                new MenuItem { Header = "Delete", Tag = "Destructive", Command = new RelayCommand(() => DeleteNote(listView)) }
            };
        };

    }

    private void SearchBox_SearchTextChanged(string query)
    {
        if (_searchClient == null) return;
        _currentSearch = query?.Trim() ?? "";
        _searchInteracting = false;
        foreach (var list in _sectionLists) list.SelectedItem = null;
        BrowseScroll.Visibility = _currentSearch.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchResults.Visibility = _currentSearch.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SortComboBox.IsEnabled = _currentSearch.Length == 0;
        QueueSearch(250);
        if (_currentSearch.Length == 0) RefreshList();
    }

    private void UpdateSearchMode()
    {
        SmartMode.IsEnabled = _settingsStore.SmartSearchEnabled;
        SmartMode.IsChecked = _settingsStore.SmartSearchEnabled && _settingsStore.UseSmartSearch;
        KeywordMode.IsChecked = SmartMode.IsChecked != true;
    }

    private void OnSearchSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(SettingsStore.UseSmartSearch) or nameof(SettingsStore.SmartSearchEnabled))) return;
        UpdateSearchMode();
        _smartFailed = false;
        if (!_settingsStore.SmartSearchEnabled) _searchClient.Stop();
        _searchInteracting = false;
        QueueSearch(0);
    }

    private void SearchMode_Click(object sender, RoutedEventArgs e)
    {
        _settingsStore.UseSmartSearch = sender == SmartMode;
        UpdateSearchMode();
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { _searchInteracting = false; QueueSearch(0); e.Handled = true; }
        else if (e.Key == Key.Down && SearchResults.Items.Count > 0)
        { _searchInteracting = true; SearchResults.SelectedIndex = 0; SearchResults.Focus(); e.Handled = true; }
    }

    private void RetrySearch_Click(object sender, RoutedEventArgs e) { _smartFailed = false; QueueSearch(0); }
    private void ApplySearch_Click(object sender, RoutedEventArgs e)
    {
        _searchInteracting = false;
        if (_pendingResults is { } hits) ShowResults(hits);
    }

    private void RebuildSearch()
    {
        _settingsStore.SmartSearchEnabled = true;
        _smartFailed = false;
        QueueSearch(0, rebuild: true);
    }

    private void QueueSearch(int delay, bool rebuild = false)
    {
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = new CancellationTokenSource();
        var generation = ++_searchGeneration;
        _pendingResults = null;
        ApplySearchButton.Visibility = RetrySearchButton.Visibility = Visibility.Collapsed;
        if (_closed) return;
        if (_currentSearch.Length == 0 && !rebuild)
        { SearchResults.ItemsSource = null; SearchStatus.Text = "English · on this PC"; return; }
        _requestedDocuments = _noteStore.Notes.Select(n => new SearchDocument(n.Id, n.Text)).ToArray();
        _ = RunSearchAsync(_requestedDocuments, _currentSearch, generation, delay, rebuild, _searchCancellation.Token);
    }

    private async Task RunSearchAsync(SearchDocument[] documents, string query, int generation, int delay, bool rebuild, CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(delay, cancellation);
            var keyword = await Task.Run(() => KeywordSearch.Rank(documents, query), cancellation);
            if (_closed || generation != _searchGeneration) return;
            if (!rebuild) ShowResults(keyword.Take(20).ToArray());
            var smart = rebuild || (_settingsStore.SmartSearchEnabled && _settingsStore.UseSmartSearch);
            if (!smart || _smartFailed || query.Length > 2048)
            {
                SearchStatus.Text = _smartFailed ? "Smart unavailable · keyword matches" : keyword.Length == 0 ? "No keyword matches" : "Keywords · relevance";
                RetrySearchButton.Visibility = _smartFailed ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            SearchStatus.Text = "Preparing Smart search…";
            var progress = new Progress<(int Done, int Total)>(p =>
            {
                if (_closed || generation != _searchGeneration) return;
                SearchStatus.Text = $"Preparing notes · {p.Done}/{p.Total}";
                if (rebuild) _settingsPanel.SetSearchStatus(SearchStatus.Text);
            });
            var response = await Task.Run(() => _searchClient.SearchAsync(documents, query, rebuild, progress, cancellation), cancellation);
            if (_closed || generation != _searchGeneration) return;
            _smartFailed = response.Kind != "done";
            RetrySearchButton.Visibility = _smartFailed ? Visibility.Visible : Visibility.Collapsed;
            if (_smartFailed)
            {
                SearchStatus.Text = response.Status ?? "Smart unavailable · keyword matches";
                if (rebuild) _settingsPanel.SetSearchStatus(SearchStatus.Text);
                return;
            }
            var semantic = response.Hits ?? [];
            var hits = KeywordSearch.Fuse(semantic.Length > 0 ? keyword : keyword.Where(h => h.Literal).ToArray(), semantic);
            SearchStatus.Text = hits.Length == 0 && query.Length > 0 ? "No close matches · try Keywords or different words" : response.Status;
            if (rebuild) _settingsPanel.SetSearchStatus("Search index rebuilt. All notes remain unchanged.");
            if (query.Length > 0) ShowResults(hits);
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) when (_closed) { }
        catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException)
        {
            if (_closed || generation != _searchGeneration) return;
            _smartFailed = true;
            SearchStatus.Text = "Smart unavailable · keyword search remains available";
            RetrySearchButton.Visibility = Visibility.Visible;
        }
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

    private void OpenNote(Note note)
    {
        var windowManager = App.GetService<WindowManager>();
        windowManager.ShowNoteWindow(note);
    }

    private void TogglePin(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            var current = _noteStore.Notes.Single(n => n.Id == row.Note.Id);
            _noteStore.Update(current with { Pinned = !current.Pinned });
        }
    }

    private void ToggleArchive(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            if (row.Note.Archived)
            {
                _noteStore.Unarchive(_noteStore.Notes.Single(n => n.Id == row.Note.Id));
            }
            else
            {
                _noteStore.Archive(_noteStore.Notes.Single(n => n.Id == row.Note.Id));
            }
        }
    }

    private void DeleteNote(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            _noteStore.Delete(row.Note);
        }
    }

    private void CopyText(ListView listView)
    {
        if (listView.SelectedItem is NoteRow row)
        {
            Clipboard.SetText(_noteStore.Notes.Single(n => n.Id == row.Note.Id).Text);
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
        if (note == null) return;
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
    public string PreviewText => Note.Text.Split('\n')[0].TrimEnd('\r');
    public string MetaText => $"{Note.Color.DisplayName()} · {GetRelativeTime(Note.ModifiedAt)}";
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
