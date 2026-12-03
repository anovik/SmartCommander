using Avalonia.Controls;
using Avalonia.Input;
using Serilog;
using SmartCommander.Plugins;
using SmartCommander.ViewModels;
using SmartCommander.Views;
using System;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace SmartCommander;

// Non-modal: any number of viewers can be open next to the main window.
public partial class ViewerWindow : Window
{
    private bool _closed;
    private ListerPluginHost? _pluginHost;
    private ViewerViewModel? _viewModel;

    public ViewerWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel != null)
        {
            _viewModel.DisplayOptionsChanged -= OnDisplayOptionsChanged;
        }
        _viewModel = DataContext as ViewerViewModel;
        if (_viewModel != null)
        {
            _viewModel.DisplayOptionsChanged += OnDisplayOptionsChanged;
            TextView.WordWrap = _viewModel.WrapText;
        }
    }

    // Esc while a plugin has focus arrives through ListerPluginHost.EscapePressed instead.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Close();
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && OperatingSystem.IsWindows())
        {
            // Release the plugin (and its hold on the file) before Closed completes.
            _pluginHost?.CloseListerWindow();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
        _viewModel?.NotifyClosed();
    }

    private void OnDisplayOptionsChanged(object? sender, EventArgs e)
    {
        if (_viewModel == null)
        {
            return;
        }
        TextView.WordWrap = _viewModel.WrapText;
        if (OperatingSystem.IsWindows())
        {
            _pluginHost?.SendNewParams(_viewModel.ShowFlags);
        }
    }

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        if (_viewModel == null)
        {
            return;
        }
        if (OperatingSystem.IsWindows() && ListerPluginRegistry.HasConfiguredPlugins
            && await TryShowByPluginAsync(_viewModel))
        {
            return;
        }
        await _viewModel.LoadTextAsync();
    }

    // Offers the file to the lister plugins whose detect string matches it. False when there are
    // no candidates (nothing native happens then); if all candidates decline, the text is loaded
    // once they have.
    [SupportedOSPlatform("windows")]
    private async Task<bool> TryShowByPluginAsync(ViewerViewModel viewModel)
    {
        string filePath = viewModel.Filename;
        long size;
        byte[] header;
        try
        {
            (size, header) = await ReadHeaderAsync(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warning(ex, "Could not read {File} for lister plugin detection", filePath);
            return false;
        }
        if (_closed)
        {
            return true;
        }

        var candidates = ListerPluginRegistry.GetCandidates(filePath, size, header);
        if (candidates.Count == 0)
        {
            return false;
        }

        var host = new ListerPluginHost(candidates, filePath, viewModel.ShowFlags);
        // The text editor stays under the plugin window until a plugin accepts the file; then it's
        // hidden so Tab can't land on it.
        host.Accepted += (_, _) => TextView.IsVisible = false;
        host.Declined += async (_, _) =>
        {
            GridPanel.Children.Remove(host);
            _pluginHost = null;
            if (!_closed)
            {
                await viewModel.LoadTextAsync();
            }
        };
        host.EscapePressed += (_, _) => Close();
        _pluginHost = host;
        GridPanel.Children.Add(host);
        return true;
    }

    // Size plus the first DetectContext.HeaderSize bytes, for detect strings ([n], FIND).
    // Direct I/O in the view layer, like ArchiveService: plugins need a local path anyway.
    private static async Task<(long Size, byte[] Header)> ReadHeaderAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);
        long size = stream.Length;
        var header = new byte[(int)Math.Min(DetectContext.HeaderSize, size)];
        int read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
        return (size, read == header.Length ? header : header[..read]);
    }
}
