using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using UoFiddler.CrossPlatform.Assets;

namespace UoFiddler.CrossPlatform;

public sealed class MainWindow : Window
{
    private readonly Grid _workspace = new() { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
    private readonly TextBlock _folder = new() { Text = "Open your Ultima Online client folder to begin.", TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _status = new() { Text = "Experimental macOS port · full feature and plugin parity is in progress.", TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _kind = new() { ItemsSource = Enum.GetValues<AssetKind>(), SelectedIndex = 0, MinWidth = 130 };
    private readonly TextBox _search = new() { PlaceholderText = "Filter by ID (decimal or 0x hex) or name", MinWidth = 280 };
    private readonly ListBox _entries = new();
    private readonly Image _preview = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _details = new() { Text = "Select an entry to preview it.", TextWrapping = TextWrapping.Wrap };
    private readonly Slider _zoom = new() { Minimum = 1, Maximum = 8, Value = 2, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 150 };
    private readonly Button _export;
    private readonly Button _import;
    private readonly Button _save;
    private readonly Button _cancel = new() { Content = "Cancel loading", IsVisible = false };
    private AssetSession? _session;
    private IReadOnlyList<AssetEntry> _allEntries = [];
    private Bitmap? _bitmap;
    private int _imageWidth;
    private int _imageHeight;
    private bool _busy;
    private bool _closeApproved;
    private bool _closePrompt;
    private CancellationTokenSource? _loading;

    public MainWindow(string? clientDirectory = null)
    {
        Title = "UOFiddler · macOS preview";
        Width = 1120;
        Height = 780;
        MinWidth = 800;
        MinHeight = 540;
        var open = ActionButton("Open client…", OpenClientAsync);
        _export = ActionButton("Export PNG…", ExportAsync);
        _import = ActionButton("Replace from image…", ImportAsync);
        _save = ActionButton("Save changes to copy…", SaveAsync);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 12) };
        toolbar.Children.Add(open);
        toolbar.Children.Add(_kind);
        toolbar.Children.Add(_export);
        toolbar.Children.Add(_import);
        toolbar.Children.Add(_save);
        _workspace.Children.Add(toolbar);

        _folder.Margin = new Thickness(16, 0, 16, 12);
        Grid.SetRow(_folder, 1);
        _workspace.Children.Add(_folder);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("320,5,*"), Margin = new Thickness(16, 0, 16, 12) };
        var browser = new DockPanel();
        _search.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(_search, Dock.Top);
        browser.Children.Add(_search);
        browser.Children.Add(_entries);
        body.Children.Add(browser);
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, HorizontalAlignment = HorizontalAlignment.Stretch };
        Grid.SetColumn(splitter, 1);
        body.Children.Add(splitter);

        var inspector = new DockPanel { Margin = new Thickness(16, 0, 0, 0) };
        var footer = new StackPanel { Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
        footer.Children.Add(_details);
        var zoom = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        zoom.Children.Add(new TextBlock { Text = "Zoom", VerticalAlignment = VerticalAlignment.Center });
        zoom.Children.Add(_zoom);
        footer.Children.Add(zoom);
        DockPanel.SetDock(footer, Dock.Bottom);
        inspector.Children.Add(footer);
        RenderOptions.SetBitmapInterpolationMode(_preview, BitmapInterpolationMode.None);
        inspector.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#353942")),
            CornerRadius = new CornerRadius(6),
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = _preview
            }
        });
        Grid.SetColumn(inspector, 2);
        body.Children.Add(inspector);
        Grid.SetRow(body, 2);
        _workspace.Children.Add(body);

        var root = new DockPanel();
        var statusBar = new DockPanel { Margin = new Thickness(16, 8) };
        DockPanel.SetDock(_cancel, Dock.Right);
        statusBar.Children.Add(_cancel);
        statusBar.Children.Add(_status);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);
        root.Children.Add(_workspace);
        Content = root;

        _kind.SelectionChanged += async (_, _) => await ExecuteAsync(LoadEntriesAsync);
        _entries.SelectionChanged += async (_, _) => await ExecuteAsync(PreviewAsync);
        _search.TextChanged += (_, _) => FilterEntries();
        _zoom.PropertyChanged += (_, e) => { if (e.Property.Name == nameof(Slider.Value)) UpdateZoom(); };
        _cancel.Click += (_, _) => _loading?.Cancel();
        Closing += OnClosing;
        Closed += (_, _) => { _bitmap?.Dispose(); _session?.Dispose(); };
        Opened += async (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(clientDirectory))
            {
                await ExecuteAsync(() => LoadClientAsync(clientDirectory));
            }
        };
        UpdateButtons();
    }

    private AssetKind Kind => (AssetKind)(_kind.SelectedItem ?? AssetKind.Items);

    private Button ActionButton(string text, Func<Task> action)
    {
        var button = new Button { Content = text };
        button.Click += async (_, _) => await ExecuteAsync(action);
        return button;
    }

    private async Task ExecuteAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        var previousFocus = FocusManager?.GetFocusedElement();
        _workspace.IsEnabled = false;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Loading cancelled.";
        }
        catch (Exception exception)
        {
            // Event handlers are the UI error boundary; keep the session and in-memory edits alive.
            _status.Text = $"Could not complete the operation: {exception.Message}";
        }
        finally
        {
            _busy = false;
            _workspace.IsEnabled = true;
            UpdateButtons();
            previousFocus?.Focus();
        }
    }

    private async Task OpenClientAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose Ultima Online client folder", AllowMultiple = false });
        if (folders.Count == 0) return;
        using var folder = folders[0];
        string path = folder.TryGetLocalPath() ?? throw new IOException("Choose a local client folder.");
        if (_session?.HasChanges == true && !await ConfirmDiscardAsync()) return;
        await LoadClientAsync(path);
    }

    private async Task LoadClientAsync(string path)
    {
        _status.Text = "Opening client…";
        AssetSession next = await Task.Run(() => new AssetSession(path));
        _session?.Dispose();
        _session = next;
        _folder.Text = next.RootDirectory;
        await LoadEntriesAsync();
    }

    private async Task LoadEntriesAsync()
    {
        ClearPreview();
        _allEntries = [];
        _entries.ItemsSource = null;
        if (_session == null) return;
        _status.Text = $"Reading {Kind.ToString().ToLowerInvariant()}…";
        using var cancellation = new CancellationTokenSource();
        _loading = cancellation;
        _cancel.IsVisible = true;
        try
        {
            AssetSession session = _session;
            AssetKind kind = Kind;
            _allEntries = await Task.Run(() => session.List(kind, cancellation.Token));
            FilterEntries();
            await PreviewAsync();
            _status.Text = $"{_allEntries.Count:N0} {kind.ToString().ToLowerInvariant()} loaded.";
        }
        finally
        {
            _loading = null;
            _cancel.IsVisible = false;
        }
    }

    private void FilterEntries()
    {
        int? selectedId = (_entries.SelectedItem as AssetEntry)?.Id;
        var visible = _allEntries.Where(entry => entry.Matches(_search.Text ?? "")).ToArray();
        _entries.ItemsSource = visible;
        _entries.SelectedItem = visible.FirstOrDefault(entry => entry.Id == selectedId) ?? visible.FirstOrDefault();
        if (visible.Length == 0) ClearPreview();
        UpdateButtons();
    }

    private async Task PreviewAsync()
    {
        ClearPreview();
        if (_session == null || _entries.SelectedItem is not AssetEntry entry) return;
        AssetSession session = _session;
        AssetKind kind = Kind;
        byte[] png = await Task.Run(() =>
        {
            using var stream = new MemoryStream();
            session.Export(kind, entry.Id, stream);
            return stream.ToArray();
        });
        using var input = new MemoryStream(png);
        _bitmap = new Bitmap(input);
        _imageWidth = _bitmap.PixelSize.Width;
        _imageHeight = _bitmap.PixelSize.Height;
        _preview.Source = _bitmap;
        _details.Text = $"{kind}  ·  0x{entry.Id:X4} ({entry.Id})  ·  {_imageWidth} × {_imageHeight} px";
        UpdateZoom();
    }

    private void ClearPreview()
    {
        _preview.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        _details.Text = "Select an entry to preview it.";
    }

    private void UpdateZoom()
    {
        _preview.Width = _imageWidth * _zoom.Value;
        _preview.Height = _imageHeight * _zoom.Value;
    }

    private async Task ExportAsync()
    {
        if (_session == null || _entries.SelectedItem is not AssetEntry entry) return;
        using IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export PNG", SuggestedFileName = $"{Kind}-0x{entry.Id:X4}.png", DefaultExtension = "png",
            FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }]
        });
        if (file == null) return;
        // Encode before opening/truncating the destination.
        using var encoded = new MemoryStream();
        AssetKind kind = Kind;
        await Task.Run(() => _session.Export(kind, entry.Id, encoded));
        encoded.Position = 0;
        await using Stream output = await file.OpenWriteAsync();
        if (output.CanSeek) output.SetLength(0);
        await encoded.CopyToAsync(output);
        _status.Text = $"Exported {file.Name}.";
    }

    private async Task ImportAsync()
    {
        if (_session == null || _entries.SelectedItem is not AssetEntry entry) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Replace selected entry from an image", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.bmp"] }]
        });
        if (files.Count == 0) return;
        using IStorageFile file = files[0];
        await using Stream input = await file.OpenReadAsync();
        AssetKind kind = Kind;
        await Task.Run(() => _session.Import(kind, entry.Id, input));
        await PreviewAsync();
        _status.Text = $"Replaced {kind} 0x{entry.Id:X4} in memory. Save changes to a copy to keep the edit.";
    }

    private async Task SaveAsync()
    {
        if (_session?.HasChanges != true) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose parent folder for a new output copy", AllowMultiple = false
        });
        if (folders.Count == 0) return;
        using var folder = folders[0];
        string parent = folder.TryGetLocalPath() ?? throw new IOException("Choose a local output folder.");
        _status.Text = "Saving changed client files to a new folder…";
        string output = await Task.Run(() => _session.SaveCopy(parent));
        _status.Text = $"Saved changed files to {output}";
    }

    private void UpdateButtons()
    {
        bool selected = _session != null && _entries.SelectedItem is AssetEntry;
        _export.IsEnabled = selected;
        _import.IsEnabled = selected && Kind != AssetKind.Lights;
        _save.IsEnabled = _session?.HasChanges == true;
        Title = $"UOFiddler · macOS preview{(_session?.HasChanges == true ? " · unsaved changes" : "")}";
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeApproved) return;
        if (_busy)
        {
            e.Cancel = true;
            _loading?.Cancel();
            _status.Text = "Please wait for the current operation to finish before closing.";
            return;
        }
        if (_session?.HasChanges != true) return;
        e.Cancel = true;
        if (_closePrompt) return;
        _closePrompt = true;
        try
        {
            if (await ConfirmDiscardAsync())
            {
                _closeApproved = true;
                Close();
            }
        }
        finally
        {
            _closePrompt = false;
        }
    }

    private Task<bool> ConfirmDiscardAsync()
    {
        var dialog = new Window { Title = "Unsaved changes", Width = 450, Height = 180, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = "Discard your unsaved edits? Choose Keep editing to save them first.", TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        var keep = new Button { Content = "Keep editing", IsDefault = true, IsCancel = true };
        var discard = new Button { Content = "Discard edits" };
        keep.Click += (_, _) => dialog.Close(false);
        discard.Click += (_, _) => dialog.Close(true);
        buttons.Children.Add(keep);
        buttons.Children.Add(discard);
        panel.Children.Add(buttons);
        dialog.Content = panel;
        return dialog.ShowDialog<bool>(this);
    }
}
