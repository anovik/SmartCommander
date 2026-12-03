using ReactiveUI;
using Serilog;
using SmartCommander.Assets;
using SmartCommander.Models;
using SmartCommander.Plugins;
using SmartCommander.Services;
using System;
using System.IO;
using System.Threading.Tasks;

namespace SmartCommander.ViewModels
{
    public class ViewerViewModel : ViewModelBase
    {
        // Display options are shared by all viewers; a change in one is applied in every open one.
        private static event EventHandler? SharedDisplayOptionsChanged;

        private readonly TaskCompletionSource _closed = new();
        private Task _loadTask = Task.CompletedTask;
        private string _text = "";

        public ViewerViewModel(string filename)
        {
            Filename = filename;
            SharedDisplayOptionsChanged += OnSharedDisplayOptionsChanged;
        }

        public string Filename { get; }

        public string Text
        {
            get => _text;
            set => this.RaiseAndSetIfChanged(ref _text, value);
        }

        // Completes when the viewer window has closed and nothing reads the file any more.
        public Task Closed => _closed.Task;

        // Raised when a display option changes, so the window can apply it to what it shows.
        public event EventHandler? DisplayOptionsChanged;

        // Display options, shared by all viewers and saved at once.
        public bool WrapText
        {
            get => OptionsModel.Instance.ListerWrapText;
            set => SetDisplayOption(value, OptionsModel.Instance.ListerWrapText, v => OptionsModel.Instance.ListerWrapText = v);
        }

        public bool FitToWindow
        {
            get => OptionsModel.Instance.ListerFitToWindow;
            set => SetDisplayOption(value, OptionsModel.Instance.ListerFitToWindow, v => OptionsModel.Instance.ListerFitToWindow = v);
        }

        public bool FitLargerOnly
        {
            get => OptionsModel.Instance.ListerFitLargerOnly;
            set => SetDisplayOption(value, OptionsModel.Instance.ListerFitLargerOnly, v => OptionsModel.Instance.ListerFitLargerOnly = v);
        }

        public bool Center
        {
            get => OptionsModel.Instance.ListerCenter;
            set => SetDisplayOption(value, OptionsModel.Instance.ListerCenter, v => OptionsModel.Instance.ListerCenter = v);
        }

        public int ShowFlags => ListerShowFlags.From(WrapText, FitToWindow, FitLargerOnly, Center,
            OptionsModel.Instance.IsDarkThemeEnabled);

        // Only called when no lister plugin shows the file.
        public Task LoadTextAsync()
        {
            _loadTask = LoadTextCoreAsync();
            return _loadTask;
        }

        // Never throws: callers are async void window handlers. Besides I/O errors, a file near the
        // size cap can fail with OutOfMemoryException.
        private async Task LoadTextCoreAsync()
        {
            try
            {
                Text = await ViewerTextReader.ReadAsync(Filename) ?? Resources.TooLargeSize;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Could not read {File} for the viewer", Filename);
                Text = DescribeException(ex);
            }
        }

        // The window can close while the text is still being read; Closed waits for the read so
        // the FTP view's temp-folder delete doesn't hit an open file.
        internal async void NotifyClosed()
        {
            SharedDisplayOptionsChanged -= OnSharedDisplayOptionsChanged;
            await _loadTask;
            _closed.TrySetResult();
        }

        private void OnSharedDisplayOptionsChanged(object? sender, EventArgs e)
        {
            this.RaisePropertyChanged(nameof(WrapText));
            this.RaisePropertyChanged(nameof(FitToWindow));
            this.RaisePropertyChanged(nameof(FitLargerOnly));
            this.RaisePropertyChanged(nameof(Center));
            DisplayOptionsChanged?.Invoke(this, EventArgs.Empty);
        }

        private static void SetDisplayOption(bool value, bool current, Action<bool> store)
        {
            if (value == current)
            {
                return;
            }
            store(value);
            try
            {
                OptionsModel.Instance.Save();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The option still applies for this session.
                Log.Warning(ex, "Could not save the viewer display options");
            }
            SharedDisplayOptionsChanged?.Invoke(null, EventArgs.Empty);
        }
    }
}
