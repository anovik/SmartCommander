using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveUI.Avalonia;
using MsBox.Avalonia.Enums;
using ReactiveUI;
using Serilog;
using SmartCommander.Models;
using SmartCommander.ViewModels;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading.Tasks;

namespace SmartCommander.Views
{
    public partial class MainWindow : ReactiveWindow<MainWindowViewModel>
    {
        // Created fresh for each run of operations and closed when they finish, never hidden and
        // re-shown: on Linux/X11 a re-shown window intermittently came back unpainted (only the
        // title bar visible) and unresponsive.
        private OperationsWindow? operationsWindow;
        private readonly DispatcherTimer _operationsShowTimer =
            new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private bool _showOperationsWhenVisible;
        private bool _closeConfirmedAndCancelling;
        private bool _endingFtpEditsBeforeClose;
        private bool _openedEventsWired;
        private readonly List<ViewerWindow> _viewers = [];
        public MainWindow()
        {
            Opened += OnOpened;
            // Coming back from the editor offers a pending FTP upload at once rather than on
            // the next poll.
            Activated += (s, e) => (DataContext as MainWindowViewModel)?.WakeFtpEditWatch();
            InitializeComponent();

            this.WhenActivated(d => d(ViewModel!.ShowCopyDialog.RegisterHandler(
              interaction => DoShowDialogAsync<CopyMoveViewModel, CopyMoveWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowOptionsDialog.RegisterHandler(
                interaction => DoShowDialogAsync<OptionsViewModel, OptionsWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.LeftFileViewModel.ShowViewerDialog.RegisterHandler(ShowViewer)));
            this.WhenActivated(d => d(ViewModel!.RightFileViewModel.ShowViewerDialog.RegisterHandler(ShowViewer)));
            this.WhenActivated(d => d(ViewModel!.ShowSearchDialog.RegisterHandler(
                interaction => DoShowDialogAsync<FileSearchViewModel, FileSearchWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowAboutDialog.RegisterHandler(
                interaction => DoShowDialogAsync<AboutViewModel, AboutWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowFtpConnectDialog.RegisterHandler(
                interaction => DoShowDialogAsync<FtpConnectViewModel, FtpConnectWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowZipOptionsDialog.RegisterHandler(
                interaction => DoShowDialogAsync<ZipOptionsViewModel, ZipOptionsWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowPasswordPromptDialog.RegisterHandler(
                interaction => DoShowDialogAsync<PasswordPromptViewModel, PasswordPromptWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowChecksumDialog.RegisterHandler(
                interaction => DoShowDialogAsync<ChecksumViewModel, ChecksumWindow>(interaction)
            )));
            this.WhenActivated(d => d(ViewModel!.ShowPropertiesDialog.RegisterHandler(
                interaction => DoShowDialogAsync<PropertiesViewModel, PropertiesWindow>(interaction)
            )));

            _operationsShowTimer.Tick += (s, e) =>
            {
                _operationsShowTimer.Stop();
                ShowOperationsWindow();
                UpdateOperationsIndicator();
            };

            Closing += async (s, e) =>
            {
                try
                {
                    await HandleClosingAsync(e);
                }
                catch (Exception ex)
                {
                    Log.Error(ex, "Unhandled exception in MainWindow.Closing");
                }
            };
        }

        private async Task HandleClosingAsync(WindowClosingEventArgs e)
        {
            if (!e.IsProgrammatic)
            {
                // A close already confirmed is draining operations in the background; a second
                // X-click racing that drain must not stack another confirmation dialog.
                // Same for a close that is still asking about unsent FTP edits.
                if (_closeConfirmedAndCancelling || _endingFtpEditsBeforeClose)
                {
                    e.Cancel = true;
                    return;
                }

                MainWindowViewModel? vm = DataContext as MainWindowViewModel;
                if (vm != null)
                {
                    // Unsent FTP edits get their upload prompt before the local copies are
                    // deleted. The close is cancelled for the wait and redone below.
                    bool endedFtpEdits = false;
                    if (vm.HasFtpEditSessions)
                    {
                        e.Cancel = true;
                        _endingFtpEditsBeforeClose = true;
                        try
                        {
                            await vm.EndFtpEditSessionsAsync();
                        }
                        finally
                        {
                            _endingFtpEditsBeforeClose = false;
                        }
                        endedFtpEdits = true;
                    }

                    if (vm.ActiveOperations.Count > 0)
                    {
                        e.Cancel = true;
                        var messageBoxWindow = MsBox.Avalonia.MessageBoxManager
                        .GetMessageBoxStandard(Assets.Resources.Alert,
                            Assets.Resources.StopBackground + Environment.NewLine,
                            ButtonEnum.YesNo,
                            MsBox.Avalonia.Enums.Icon.Question);
                        var result = await messageBoxWindow.ShowWindowDialogAsync(this);
                        if (result == ButtonResult.Yes)
                        {
                            _closeConfirmedAndCancelling = true;
                            await vm.CancelAllOperationsAndWaitAsync();
                            this.Close();
                        }
                        else
                        {
                            return;
                        }
                    }
                    else if (endedFtpEdits)
                    {
                        this.Close();
                    }
                }
            }
        }

        private async Task DoShowDialogAsync<T1, T2>(IInteractionContext<T1, T1?> interaction)
            where T2 : Window, new()
        {
            var dialog = new T2();
            dialog.DataContext = interaction.Input;
            dialog.Activate();

            var result = await dialog.ShowDialog<T1>(this);
            interaction.SetOutput(result);
        }

        // Viewers are independent, unowned windows (like Total Commander's Lister): they can go
        // behind the main window. The interaction completes as soon as the viewer is open; the
        // caller awaits ViewerViewModel.Closed for the close.
        private void ShowViewer(IInteractionContext<ViewerViewModel, ViewerViewModel?> interaction)
        {
            // Opened at the main window's position so it maximizes on the same screen.
            var viewer = new ViewerWindow
            {
                DataContext = interaction.Input,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Position = Position,
            };
            _viewers.Add(viewer);
            viewer.Closed += (s, e) => _viewers.Remove(viewer);
            viewer.Show();
            interaction.SetOutput(interaction.Input);
        }

        private void OnOpened(object? sender, EventArgs e)
        {
            if (OptionsModel.Instance.SaveWindowPositionSize &&
                OptionsModel.Instance.Left > -1 &&
                OptionsModel.Instance.Width > -1 &&
                OptionsModel.Instance.Top > -1 &&
                OptionsModel.Instance.Height > -1)
            {               
                if (OptionsModel.Instance.IsMaximized)
                {
                    WindowState = WindowState.Maximized;
                }
                else
                {
                    WindowState = WindowState.Normal;                    
                    Position = new PixelPoint((int)OptionsModel.Instance.Left, (int)OptionsModel.Instance.Top);
                    Width = OptionsModel.Instance.Width;
                    Height = OptionsModel.Instance.Height;
                }
            }

            if (_showOperationsWhenVisible)
            {
                _showOperationsWhenVisible = false;
                ShowOperationsWindow();
            }

            // Opened fires again on every Show() following a Hide() (tray minimize/restore,
            // second-instance activation) even though DataContext hasn't changed, so the
            // handlers below must only be wired once per window lifetime.
            if (_openedEventsWired)
            {
                return;
            }

            MainWindowViewModel? vm = DataContext as MainWindowViewModel;

            if (vm != null)
            {
                _openedEventsWired = true;

                vm.ActiveOperations.CollectionChanged += OnActiveOperationsChanged;
                LeftPane.DataContext = vm.LeftFileViewModel;
                RightPane.DataContext = vm.RightFileViewModel;

                LeftPane.TabPressed += (s, e) => RightPane.FocusGrid();
                RightPane.TabPressed += (s, e) => LeftPane.FocusGrid();

                vm.MessageBoxRequest += View_MessageBoxRequest;
                vm.LeftFileViewModel.MessageBoxRequest += View_MessageBoxRequest;
                vm.RightFileViewModel.MessageBoxRequest += View_MessageBoxRequest;

                vm.MessageBoxInputRequest += View_MessageBoxInputRequest;
                vm.LeftFileViewModel.MessageBoxInputRequest += View_MessageBoxInputRequest;
                vm.RightFileViewModel.MessageBoxInputRequest += View_MessageBoxInputRequest;
            }
        }

        // Show/hide is driven by the ActiveOperations collection itself (the single source of
        // truth the window binds to), not by a separate progress event. The collection is only
        // mutated on the UI thread, so no marshaling is needed here.
        private void OnActiveOperationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Add)
            {
                // Shown after a short delay so operations that finish almost instantly never
                // flash it open and shut. Every add also re-surfaces the window if the user
                // closed it with X while operations were running.
                _operationsShowTimer.Start();
            }
            else if ((DataContext as MainWindowViewModel)?.ActiveOperations.Count == 0)
            {
                CloseOperationsWindow();
            }
            UpdateOperationsIndicator();
        }

        private void ShowOperationsWindow(bool activate = false)
        {
            if (DataContext is not MainWindowViewModel vm || vm.ActiveOperations.Count == 0)
            {
                return;
            }
            if (operationsWindow != null)
            {
                return;
            }
            // Show(this) throws for a hidden owner: the delay may have let the user minimize to
            // the tray. OnOpened shows it once the main window is back.
            if (!IsVisible)
            {
                _showOperationsWhenVisible = true;
                return;
            }
            var window = new OperationsWindow
            {
                DataContext = vm,
                // The delayed show must not pull keyboard focus away from the file pane; a click
                // on the indicator asked for the window, so that one may take it.
                ShowActivated = activate,
            };
            window.Closed += (s, e) =>
            {
                if (operationsWindow == window)
                {
                    operationsWindow = null;
                }
                UpdateOperationsIndicator();
            };
            operationsWindow = window;
            // Owned: stays above MainWindow without blocking it.
            window.Show(this);
        }

        // The only sign of running operations once the Operations window has been closed with X.
        // Stays hidden while the show delay is pending so quick operations never flash it.
        private void UpdateOperationsIndicator()
        {
            int count = (DataContext as MainWindowViewModel)?.ActiveOperations.Count ?? 0;
            OperationsIndicator.IsVisible = count > 0 && operationsWindow == null &&
                !_operationsShowTimer.IsEnabled && !_showOperationsWhenVisible;
            OperationsIndicator.Content = string.Format(Assets.Resources.OperationsRunning, count);
        }

        private void OperationsIndicator_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            ShowOperationsWindow(activate: true);
            UpdateOperationsIndicator();
        }

        private void CloseOperationsWindow()
        {
            _operationsShowTimer.Stop();
            _showOperationsWhenVisible = false;
            operationsWindow?.Close();
            operationsWindow = null;
        }

        protected override void OnClosed(EventArgs e)
        {
            // Also covers programmatic closes (tray Exit), which skip HandleClosingAsync's
            // checks; a still-running timer would otherwise fire against the closed window.
            CloseOperationsWindow();
            // Unowned viewers would otherwise keep the app running after the main window closed.
            foreach (var viewer in _viewers.ToArray())
            {
                viewer.Close();
            }
            if (DataContext is MainWindowViewModel vm)
            {
                foreach (var folder in vm.EndFtpEditSessionsOnExit())
                {
                    TempViewFiles.TryDelete(folder);
                }
            }
            base.OnClosed(e);
        }

        void View_MessageBoxRequest(object? sender, MvvmMessageBoxEventArgs e)
        {
            e.Show(this);
        }

        void View_MessageBoxInputRequest(object? sender, MvvmMessageBoxEventArgs e)
        {
            e.ShowInput(this);
        }
    }
}
