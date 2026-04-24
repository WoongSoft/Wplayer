using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace ID660
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel viewModel;
        private readonly IVideoPlaybackService videoPlaybackService;
        private readonly VideoDrawing videoDrawing;
        private bool isFullScreen;
        private bool isVideoOnlyMode;
        private WindowState previousWindowState;
        private WindowStyle previousWindowStyle;
        private ResizeMode previousResizeMode;
        private bool previousTopmost;
        private Rect previousWindowBounds;
        private double previousMinWidth;
        private double previousMinHeight;
        private Thickness previousVideoChromeInsets;
        private Rect videoOnlyInitialBounds;
        private bool isVideoSizeLocked;
        private Size lockedVideoSize;
        private const double TitleBarHeight = 44d;
        private const uint MonitorDefaultToNearest = 2;
        private const double VideoOnlyMoveTolerance = 0.5d;

        public MainWindow(MainViewModel viewModel, IVideoPlaybackService videoPlaybackService)
        {
            InitializeComponent();
            DataContext = viewModel;
            this.viewModel = viewModel;
            this.videoPlaybackService = videoPlaybackService;
            videoDrawing = new VideoDrawing
            {
                Player = this.videoPlaybackService.Player,
                Rect = new Rect(0, 0, 1280, 720)
            };
            VideoHost.Source = new DrawingImage(videoDrawing);
            this.videoPlaybackService.PlaybackStateChanged += OnPlaybackStateChanged;
            this.viewModel.PropertyChanged += OnViewModelPropertyChanged;
            Closed += OnClosed;
            PreviewMouseLeftButtonDown += OnWindowPreviewMouseLeftButtonDown;
            
            CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (s, e) => SystemCommands.CloseWindow(this)));
            CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (s, e) => SystemCommands.MaximizeWindow(this), (s, e) => e.CanExecute = ResizeMode == ResizeMode.CanResize || ResizeMode == ResizeMode.CanResizeWithGrip));
            CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (s, e) => SystemCommands.MinimizeWindow(this), (s, e) => e.CanExecute = ResizeMode != ResizeMode.NoResize));
            CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand, (s, e) => SystemCommands.RestoreWindow(this), (s, e) => e.CanExecute = ResizeMode == ResizeMode.CanResize || ResizeMode == ResizeMode.CanResizeWithGrip));
            
            UpdateTitleBarVisibility(true);
            ApplyWindowMode();
        }

        private void OnPlaybackStateChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(UpdateVideoBounds);
        }

        private void UpdateVideoBounds()
        {
            var width = Math.Max(videoPlaybackService.NaturalVideoWidth, 1);
            var height = Math.Max(videoPlaybackService.NaturalVideoHeight, 1);
            videoDrawing.Rect = new Rect(0, 0, width, height);
        }

        private void OnClosed(object? sender, EventArgs e)
        {
            videoPlaybackService.PlaybackStateChanged -= OnPlaybackStateChanged;
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            PreviewMouseLeftButtonDown -= OnWindowPreviewMouseLeftButtonDown;
            Closed -= OnClosed;
        }

        private void OnWindowPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            WindowChromeOptions.TryStartWindowDrag(this, e);
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.IsFullScreen)
                || e.PropertyName == nameof(MainViewModel.IsVideoOnlyMode))
            {
                ApplyWindowMode();
            }
        }

        private async void ApplyWindowMode()
        {
            if (viewModel.IsFullScreen)
            {
                ApplyVideoOnlyState(false);
                ApplyFullScreenState(true);
            }
            else if (viewModel.IsVideoOnlyMode)
            {
                ApplyFullScreenState(false);
                await ApplyVideoOnlyStateAsync(true);
            }
            else
            {
                ApplyFullScreenState(false);
                ApplyVideoOnlyState(false);
            }

            UpdateTitleBarVisibility(!viewModel.IsWindowChromeHidden);
        }

        private void ApplyVideoOnlyChromeState(bool shouldBeVideoOnly)
        {
            if (shouldBeVideoOnly == isVideoOnlyMode)
            {
                return;
            }

            CloseOpenMenus();
            UnlockVideoSize();
            SetVideoTransitionState(false);
            ApplyVideoOnlyVisualState(shouldBeVideoOnly);
            UpdateLayout();
            isVideoOnlyMode = shouldBeVideoOnly;
        }

        private void CloseOpenMenus()
        {
            CloseMenuItems(TopMenu.Items);
            Focus();
            Keyboard.Focus(this);
        }

        private static void CloseMenuItems(ItemCollection items)
        {
            foreach (var item in items)
            {
                if (item is not MenuItem menuItem)
                {
                    continue;
                }

                menuItem.IsSubmenuOpen = false;

                if (menuItem.HasItems)
                {
                    CloseMenuItems(menuItem.Items);
                }
            }
        }

        private void ApplyFullScreenState(bool shouldBeFullScreen)
        {
            if (shouldBeFullScreen == isFullScreen)
            {
                return;
            }

            if (shouldBeFullScreen)
            {
                CloseOpenMenus();
                CaptureCurrentWindowState();

                var monitorBounds = GetCurrentMonitorBounds();

                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                MinWidth = 0d;
                MinHeight = 0d;
                Topmost = true;
                Left = monitorBounds.Left;
                Top = monitorBounds.Top;
                Width = monitorBounds.Width;
                Height = monitorBounds.Height;
                isFullScreen = true;
                return;
            }

            RestorePreviousWindowState();
            isFullScreen = false;
        }

        private void ApplyVideoOnlyState(bool shouldBeVideoOnly)
        {
            if (shouldBeVideoOnly == isVideoOnlyMode)
            {
                return;
            }

            if (shouldBeVideoOnly)
            {
                CloseOpenMenus();
                var videoScreenRect = GetVideoHostScreenRect();
                CaptureCurrentWindowState();
                CaptureVideoOnlyRestoreState(videoScreenRect);
                UpdateLayout();
                var targetBounds = GetVideoOnlyWindowBounds();

                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                MinWidth = 0d;
                MinHeight = 0d;
                Topmost = false;
                ApplyVideoOnlyVisualState(true);
                ApplyVideoOnlyBounds(targetBounds);
                UpdateLayout();
                videoOnlyInitialBounds = targetBounds;
                isVideoOnlyMode = true;
                return;
            }

            var currentVideoBounds = GetVideoHostScreenRect();
            var shouldRestoreFromCurrentVideoBounds = HasVideoOnlyWindowMoved();
            UnlockVideoSize();
            ApplyVideoOnlyVisualState(false);
            SetVideoTransitionState(false);

            if (shouldRestoreFromCurrentVideoBounds)
            {
                RestoreWindowStateFromCurrentVideoBounds(currentVideoBounds);
            }
            else
            {
                RestorePreviousWindowState();
            }

            UpdateLayout();
            isVideoOnlyMode = false;
        }

        private async Task ApplyVideoOnlyStateAsync(bool shouldBeVideoOnly)
        {
            if (!shouldBeVideoOnly || shouldBeVideoOnly == isVideoOnlyMode)
            {
                ApplyVideoOnlyState(shouldBeVideoOnly);
                return;
            }

            CloseOpenMenus();

            var videoScreenRect = GetVideoHostScreenRect();
            lockedVideoSize = GetCurrentVideoDisplaySize();

            CaptureCurrentWindowState();
            CaptureVideoOnlyRestoreState(videoScreenRect);
            LockCurrentVideoSize(lockedVideoSize);
            SetVideoTransitionState(true);
            UpdateTitleBarVisibility(false);
            await WaitForRenderAsync();

            var targetBounds = new Rect(
                videoScreenRect.Left,
                videoScreenRect.Top,
                lockedVideoSize.Width,
                lockedVideoSize.Height);

            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            MinWidth = 0d;
            MinHeight = 0d;
            Topmost = false;
            ApplyVideoOnlyVisualState(true);
            ApplyVideoOnlyBounds(targetBounds);
            UpdateLayout();
            videoOnlyInitialBounds = targetBounds;
            isVideoOnlyMode = true;

            await WaitForRenderAsync();
            SetVideoTransitionState(false);
        }

        private void ApplyVideoOnlyBounds(Rect targetBounds)
        {
            Left = targetBounds.Left;
            Top = targetBounds.Top;
            Width = targetBounds.Width;
            Height = targetBounds.Height;
        }

        private void ApplyVideoOnlyVisualState(bool isEnabled)
        {
            if (isEnabled)
            {
                Background = Brushes.Transparent;
                BorderBrush = Brushes.Transparent;
                return;
            }

            ClearValue(BackgroundProperty);
            ClearValue(BorderBrushProperty);
        }

        private void SetVideoTransitionState(bool isActive)
        {
            if (FindName("ContentRoot") is UIElement contentRoot)
            {
                contentRoot.Visibility = isActive ? Visibility.Hidden : Visibility.Visible;
            }

            if (FindName("WindowTransitionOverlay") is UIElement transitionOverlay)
            {
                transitionOverlay.Visibility = isActive ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void LockCurrentVideoSize(Size renderedVideoSize)
        {
            if (renderedVideoSize.Width <= 0d || renderedVideoSize.Height <= 0d)
            {
                UnlockVideoSize();
                return;
            }

            VideoHost.Width = renderedVideoSize.Width;
            VideoHost.Height = renderedVideoSize.Height;
            VideoHost.HorizontalAlignment = HorizontalAlignment.Center;
            VideoHost.VerticalAlignment = VerticalAlignment.Center;
            isVideoSizeLocked = true;
        }

        private void UnlockVideoSize()
        {
            if (!isVideoSizeLocked)
            {
                return;
            }

            VideoHost.ClearValue(WidthProperty);
            VideoHost.ClearValue(HeightProperty);
            VideoHost.ClearValue(HorizontalAlignmentProperty);
            VideoHost.ClearValue(VerticalAlignmentProperty);
            isVideoSizeLocked = false;
            lockedVideoSize = default;
        }

        private Task WaitForRenderAsync()
        {
            return Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render).Task;
        }

        private void CaptureCurrentWindowState()
        {
            previousWindowState = WindowState;
            previousWindowStyle = WindowStyle;
            previousResizeMode = ResizeMode;
            previousTopmost = Topmost;
            previousWindowBounds = GetCurrentWindowBounds();
            previousMinWidth = MinWidth;
            previousMinHeight = MinHeight;
        }

        private void RestorePreviousWindowState()
        {
            WindowState = WindowState.Normal;
            MinWidth = previousMinWidth;
            MinHeight = previousMinHeight;
            Left = previousWindowBounds.Left;
            Top = previousWindowBounds.Top;
            Width = previousWindowBounds.Width;
            Height = previousWindowBounds.Height;
            ResizeMode = previousResizeMode;
            WindowStyle = previousWindowStyle;
            Topmost = previousTopmost;
            WindowState = previousWindowState;
        }

        private void RestoreWindowStateFromCurrentVideoBounds(Rect currentVideoBounds)
        {
            var targetBounds = GetWindowBoundsFromVideoBounds(currentVideoBounds);

            WindowState = WindowState.Normal;
            MinWidth = previousMinWidth;
            MinHeight = previousMinHeight;
            Left = targetBounds.Left;
            Top = targetBounds.Top;
            Width = targetBounds.Width;
            Height = targetBounds.Height;
            ResizeMode = previousResizeMode;
            WindowStyle = previousWindowStyle;
            Topmost = previousTopmost;
        }

        private void CaptureVideoOnlyRestoreState(Rect videoBounds)
        {
            var windowBounds = GetCurrentWindowBounds();
            previousVideoChromeInsets = new Thickness(
                Math.Max(0d, videoBounds.Left - windowBounds.Left),
                Math.Max(0d, videoBounds.Top - windowBounds.Top),
                Math.Max(0d, windowBounds.Right - videoBounds.Right),
                Math.Max(0d, windowBounds.Bottom - videoBounds.Bottom));
        }

        private bool HasVideoOnlyWindowMoved()
        {
            return Math.Abs(Left - videoOnlyInitialBounds.Left) > VideoOnlyMoveTolerance
                || Math.Abs(Top - videoOnlyInitialBounds.Top) > VideoOnlyMoveTolerance;
        }

        private Rect GetWindowBoundsFromVideoBounds(Rect videoBounds)
        {
            if (videoBounds.Width <= 0d || videoBounds.Height <= 0d)
            {
                return previousWindowBounds;
            }

            var width = Math.Max(videoBounds.Width + previousVideoChromeInsets.Left + previousVideoChromeInsets.Right, previousMinWidth);
            var height = Math.Max(videoBounds.Height + previousVideoChromeInsets.Top + previousVideoChromeInsets.Bottom, previousMinHeight);
            var left = videoBounds.Left - previousVideoChromeInsets.Left;
            var top = videoBounds.Top - previousVideoChromeInsets.Top;
            return new Rect(left, top, width, height);
        }

        private Rect GetCurrentWindowBounds()
        {
            var restoreBounds = RestoreBounds;
            if (!restoreBounds.IsEmpty && restoreBounds.Width > 0d && restoreBounds.Height > 0d)
            {
                return restoreBounds;
            }

            var width = Width > 0d ? Width : ActualWidth;
            var height = Height > 0d ? Height : ActualHeight;
            return new Rect(Left, Top, Math.Max(width, MinWidth), Math.Max(height, MinHeight));
        }

        private Rect GetCurrentMonitorBounds()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
                if (monitor != IntPtr.Zero)
                {
                    var monitorInfo = new MonitorInfo();
                    if (GetMonitorInfo(monitor, monitorInfo))
                    {
                        return new Rect(
                            monitorInfo.Monitor.Left,
                            monitorInfo.Monitor.Top,
                            monitorInfo.Monitor.Right - monitorInfo.Monitor.Left,
                            monitorInfo.Monitor.Bottom - monitorInfo.Monitor.Top);
                    }
                }
            }

            return new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
        }

        private Rect GetCurrentMonitorWorkArea()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                var monitor = MonitorFromWindow(handle, MonitorDefaultToNearest);
                if (monitor != IntPtr.Zero)
                {
                    var monitorInfo = new MonitorInfo();
                    if (GetMonitorInfo(monitor, monitorInfo))
                    {
                        return new Rect(
                            monitorInfo.WorkArea.Left,
                            monitorInfo.WorkArea.Top,
                            monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left,
                            monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top);
                    }
                }
            }

            var workArea = SystemParameters.WorkArea;
            return new Rect(workArea.Left, workArea.Top, workArea.Width, workArea.Height);
        }

        private Rect GetVideoOnlyWindowBounds()
        {
            return GetVideoOnlyWindowBounds(GetCurrentVideoDisplaySize());
        }

        private Rect GetVideoOnlyWindowBounds(Size renderedVideoSize)
        {
            if (renderedVideoSize.Width <= 0d || renderedVideoSize.Height <= 0d)
            {
                return GetCurrentWindowBounds();
            }

            var videoBounds = GetVideoHostScreenRect();
            return videoBounds.Width > 0d && videoBounds.Height > 0d
                ? new Rect(videoBounds.Left, videoBounds.Top, renderedVideoSize.Width, renderedVideoSize.Height)
                : GetCurrentWindowBounds();
        }

        private Rect GetVideoHostScreenRect()
        {
            var actualWidth = VideoHost.ActualWidth;
            var actualHeight = VideoHost.ActualHeight;
            if (actualWidth <= 0d || actualHeight <= 0d)
            {
                var fallback = GetCurrentWindowBounds();
                return new Rect(fallback.Left, fallback.Top, fallback.Width, fallback.Height);
            }

            try
            {
                var topLeft = VideoHost.PointToScreen(new Point(0, 0));
                if (PresentationSource.FromVisual(VideoHost)?.CompositionTarget is { } compositionTarget)
                {
                    topLeft = compositionTarget.TransformFromDevice.Transform(topLeft);
                }

                return new Rect(
                    topLeft.X,
                    topLeft.Y,
                    actualWidth,
                    actualHeight);
            }
            catch (InvalidOperationException)
            {
                var fallback = GetCurrentWindowBounds();
                return new Rect(fallback.Left, fallback.Top, fallback.Width, fallback.Height);
            }
        }

        private Size GetCurrentVideoDisplaySize()
        {
            var actualWidth = VideoHost.ActualWidth;
            var actualHeight = VideoHost.ActualHeight;
            if (actualWidth > 0d && actualHeight > 0d)
            {
                return new Size(actualWidth, actualHeight);
            }

            return GetRenderedVideoSize();
        }

        private Size GetRenderedVideoSize()
        {
            var hostWidth = VideoHost.ActualWidth;
            var hostHeight = VideoHost.ActualHeight;
            var videoWidth = videoPlaybackService.NaturalVideoWidth;
            var videoHeight = videoPlaybackService.NaturalVideoHeight;

            if (hostWidth <= 0d || hostHeight <= 0d || videoWidth <= 0 || videoHeight <= 0)
            {
                return new Size(Math.Max(videoWidth, 0), Math.Max(videoHeight, 0));
            }

            var aspectRatio = (double)videoWidth / videoHeight;
            var renderedWidth = hostWidth;
            var renderedHeight = renderedWidth / aspectRatio;

            if (renderedHeight > hostHeight)
            {
                renderedHeight = hostHeight;
                renderedWidth = renderedHeight * aspectRatio;
            }

            return new Size(renderedWidth, renderedHeight);
        }

        private void UpdateTitleBarVisibility(bool isVisible)
        {
            WindowChromeOptions.SetIsTitleBarVisible(this, isVisible);

            if (WindowChrome.GetWindowChrome(this) is { } windowChrome)
            {
                if (windowChrome.IsFrozen)
                {
                    windowChrome = (WindowChrome)windowChrome.Clone();
                    WindowChrome.SetWindowChrome(this, windowChrome);
                }
                windowChrome.CaptionHeight = isVisible ? TitleBarHeight : 0d;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, MonitorInfo lpmi);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private sealed class MonitorInfo
        {
            public int Size = Marshal.SizeOf<MonitorInfo>();
            public NativeRect Monitor;
            public NativeRect WorkArea;
            public uint Flags;
        }
    }
}
