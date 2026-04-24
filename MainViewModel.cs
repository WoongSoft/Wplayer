using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace ID660
{
    public sealed class MainViewModel : ObservableObject
    {
        private readonly IFileDialogService fileDialogService;
        private readonly IVideoPlaybackService videoPlaybackService;
        private readonly IServiceProvider serviceProvider;
        private readonly RelayCommand loadVideoCommand;
        private readonly RelayCommand openExportDialogCommand;
        private readonly RelayCommand playCommand;
        private readonly RelayCommand pauseCommand;
        private readonly RelayCommand stopCommand;
        private readonly RelayCommand togglePlayPauseCommand;
        private readonly RelayCommand toggleMuteCommand;
        private readonly RelayCommand toggleFullScreenCommand;
        private readonly RelayCommand toggleVideoOnlyModeCommand;
        private readonly RelayCommand beginTimelineInteractionCommand;
        private readonly RelayCommand endTimelineInteractionCommand;
        private readonly RelayCommand selectDarkThemeCommand;
        private readonly RelayCommand selectLightThemeCommand;
        private readonly DispatcherTimer playbackTimer;

        private string statusMessage = string.Empty;
        private bool isBusy;
        private double currentPositionSeconds;
        private double durationSeconds;
        private string currentPositionText = "00:00";
        private string durationText = "00:00";
        private bool isTimelineInteracting;
        private bool isFullScreen;
        private bool isVideoOnlyMode;
        private double volumePercent = 100d;
        private ThemeMode selectedThemeMode;

        public MainViewModel(
            IFileDialogService fileDialogService,
            IVideoPlaybackService videoPlaybackService,
            IServiceProvider serviceProvider)
        {
            this.fileDialogService = fileDialogService;
            this.videoPlaybackService = videoPlaybackService;
            this.serviceProvider = serviceProvider;

            loadVideoCommand = new RelayCommand(ExecuteLoadVideo, () => !IsBusy);
            openExportDialogCommand = new RelayCommand(ExecuteOpenExportDialog, () => !IsBusy && IsVideoLoaded);
            playCommand = new RelayCommand(ExecutePlay, () => !IsBusy && CanControlPlayback && !IsPlaying);
            pauseCommand = new RelayCommand(ExecutePause, () => !IsBusy && IsPlaying);
            stopCommand = new RelayCommand(ExecuteStop, () => !IsBusy && CanControlPlayback && CurrentPositionSeconds > 0);
            togglePlayPauseCommand = new RelayCommand(ExecuteTogglePlayPause, () => !IsBusy && CanControlPlayback);
            toggleMuteCommand = new RelayCommand(ExecuteToggleMute, () => !IsBusy);
            toggleFullScreenCommand = new RelayCommand(ExecuteToggleFullScreen);
            toggleVideoOnlyModeCommand = new RelayCommand(ExecuteToggleVideoOnlyMode, () => !IsBusy && (IsVideoLoaded || IsVideoOnlyMode));
            beginTimelineInteractionCommand = new RelayCommand(BeginTimelineInteraction);
            endTimelineInteractionCommand = new RelayCommand(EndTimelineInteraction);
            selectDarkThemeCommand = new RelayCommand(() => ExecuteSelectTheme(ThemeMode.Dark));
            selectLightThemeCommand = new RelayCommand(() => ExecuteSelectTheme(ThemeMode.Light));
            selectedThemeMode = Application.Current is App app ? app.CurrentThemeMode : ThemeMode.Dark;

            playbackTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(200)
            };
            playbackTimer.Tick += OnPlaybackTimerTick;
            playbackTimer.Start();

            this.videoPlaybackService.PlaybackStateChanged += OnPlaybackStateChanged;
            this.videoPlaybackService.PlaybackErrorOccurred += OnPlaybackErrorOccurred;
        }

        public string Title => "SkiaSharp + GPU + FFmpeg Video Player";

        public string StatusMessage
        {
            get => statusMessage;
            private set => SetProperty(ref statusMessage, value);
        }

        public string LoadedVideoName => string.IsNullOrWhiteSpace(videoPlaybackService.CurrentVideoPath)
            ? string.Empty
            : Path.GetFileName(videoPlaybackService.CurrentVideoPath);

        public bool IsVideoLoaded => videoPlaybackService.IsVideoLoaded;

        public bool CanControlPlayback => videoPlaybackService.IsVideoLoaded;

        public bool IsPlaying => videoPlaybackService.IsPlaying;

        public Visibility VideoHostVisibility => videoPlaybackService.IsAlphaPlaybackActive
            ? Visibility.Collapsed
            : Visibility.Visible;

        public Visibility AlphaVideoHostVisibility => videoPlaybackService.IsAlphaPlaybackActive
            ? Visibility.Visible
            : Visibility.Collapsed;

        public ImageSource? AlphaFrameSource => videoPlaybackService.AlphaFrameSource;

        public double CurrentPositionSeconds
        {
            get => currentPositionSeconds;
            set
            {
                var clampedSeconds = ClampTimelineSeconds(value);
                if (!SetProperty(ref currentPositionSeconds, clampedSeconds))
                {
                    return;
                }

                CurrentPositionText = FormatTime(TimeSpan.FromSeconds(clampedSeconds));

                if (!isTimelineInteracting || !CanControlPlayback)
                {
                    return;
                }

                videoPlaybackService.Seek(TimeSpan.FromSeconds(clampedSeconds));
                stopCommand.NotifyCanExecuteChanged();
            }
        }

        public double DurationSeconds
        {
            get => durationSeconds;
            private set => SetProperty(ref durationSeconds, value);
        }

        public string CurrentPositionText
        {
            get => currentPositionText;
            private set => SetProperty(ref currentPositionText, value);
        }

        public string DurationText
        {
            get => durationText;
            private set => SetProperty(ref durationText, value);
        }

        public bool IsFullScreen
        {
            get => isFullScreen;
            private set
            {
                if (!SetProperty(ref isFullScreen, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(PlaybackChromeVisibility));
                OnPropertyChanged(nameof(IsWindowChromeHidden));
                OnPropertyChanged(nameof(IsClientAreaDragEnabled));
            }
        }

        public bool IsVideoOnlyMode
        {
            get => isVideoOnlyMode;
            private set
            {
                if (!SetProperty(ref isVideoOnlyMode, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(PlaybackChromeVisibility));
                OnPropertyChanged(nameof(IsWindowChromeHidden));
                OnPropertyChanged(nameof(IsClientAreaDragEnabled));
            }
        }

        public double VolumePercent
        {
            get => volumePercent;
            set
            {
                var clampedValue = Math.Max(0d, Math.Min(100d, value));
                if (!SetProperty(ref volumePercent, clampedValue))
                {
                    return;
                }

                videoPlaybackService.SetVolume(clampedValue / 100d);
                OnPropertyChanged(nameof(VolumeIcon));
            }
        }

        public string VolumeIcon => videoPlaybackService.IsMuted || VolumePercent <= 0d
            ? "🔇"
            : VolumePercent < 50d
                ? "🔉"
                : "🔊";

        public Visibility PlaybackChromeVisibility => IsFullScreen || IsVideoOnlyMode
            ? Visibility.Collapsed
            : Visibility.Visible;

        public bool IsWindowChromeHidden => IsFullScreen || IsVideoOnlyMode;

        public bool IsClientAreaDragEnabled => IsVideoOnlyMode && !IsFullScreen;

        public Visibility VideoOverlayVisibility => IsVideoLoaded ? Visibility.Collapsed : Visibility.Visible;

        public bool IsBusy
        {
            get => isBusy;
            private set
            {
                if (!SetProperty(ref isBusy, value))
                {
                    return;
                }

                loadVideoCommand.NotifyCanExecuteChanged();
                openExportDialogCommand.NotifyCanExecuteChanged();
                playCommand.NotifyCanExecuteChanged();
                pauseCommand.NotifyCanExecuteChanged();
                stopCommand.NotifyCanExecuteChanged();
                togglePlayPauseCommand.NotifyCanExecuteChanged();
                toggleVideoOnlyModeCommand.NotifyCanExecuteChanged();
            }
        }

        public RelayCommand LoadVideoCommand => loadVideoCommand;

        public RelayCommand OpenExportDialogCommand => openExportDialogCommand;

        public RelayCommand PlayCommand => playCommand;

        public RelayCommand PauseCommand => pauseCommand;

        public RelayCommand StopCommand => stopCommand;

        public RelayCommand TogglePlayPauseCommand => togglePlayPauseCommand;

        public RelayCommand ToggleMuteCommand => toggleMuteCommand;

        public RelayCommand ToggleFullScreenCommand => toggleFullScreenCommand;

        public RelayCommand ToggleVideoOnlyModeCommand => toggleVideoOnlyModeCommand;

        public RelayCommand BeginTimelineInteractionCommand => beginTimelineInteractionCommand;

        public RelayCommand EndTimelineInteractionCommand => endTimelineInteractionCommand;

        public RelayCommand SelectDarkThemeCommand => selectDarkThemeCommand;

        public RelayCommand SelectLightThemeCommand => selectLightThemeCommand;

        public bool IsDarkThemeSelected => selectedThemeMode == ThemeMode.Dark;

        public bool IsLightThemeSelected => selectedThemeMode == ThemeMode.Light;

        private async void ExecuteLoadVideo()
        {
            var selectedPath = fileDialogService.OpenVideoFile();
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                return;
            }

            try
            {
                IsBusy = true;
                StatusMessage = "Loading video.";
                await videoPlaybackService.LoadAsync(selectedPath);
                SyncPlaybackState();
            }
            catch (Exception ex)
            {
                StatusMessage = ex.Message;
                MessageBox.Show(
                    ex.Message,
                    "Load Video",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            finally
            {
                IsBusy = false;
                openExportDialogCommand.NotifyCanExecuteChanged();
            }
        }

        private void ExecuteOpenExportDialog()
        {
            var videoPath = videoPlaybackService.CurrentVideoPath;
            if (!IsVideoLoaded || string.IsNullOrWhiteSpace(videoPath))
            {
                return;
            }

            var dialogViewModel = serviceProvider.GetRequiredService<VideoExportDialogViewModel>();
            dialogViewModel.Initialize(videoPath);

            var dialog = new VideoExportDialog(dialogViewModel)
            {
                Owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window is MainWindow)
                    ?? Application.Current?.MainWindow
            };

            dialog.ShowDialog();
            StatusMessage = dialogViewModel.StatusMessage;
        }

        private void BeginTimelineInteraction()
        {
            if (!CanControlPlayback)
            {
                return;
            }

            isTimelineInteracting = true;
        }

        private void EndTimelineInteraction()
        {
            if (!CanControlPlayback)
            {
                isTimelineInteracting = false;
                return;
            }

            isTimelineInteracting = false;
            UpdateTimelineState();
        }

        private void ExecutePlay()
        {
            if (!CanControlPlayback)
            {
                ShowPlaybackErrorMessage("No video is available to play. Load a video first.");
                return;
            }

            videoPlaybackService.Play();
            SyncPlaybackState();
        }

        private void ExecutePause()
        {
            videoPlaybackService.Pause();
            SyncPlaybackState();
        }

        private void ExecuteStop()
        {
            videoPlaybackService.Stop();
            SyncPlaybackState();
        }

        private void ExecuteTogglePlayPause()
        {
            if (IsPlaying)
            {
                ExecutePause();
                return;
            }

            ExecutePlay();
        }

        private void ExecuteToggleMute()
        {
            videoPlaybackService.ToggleMute();
            SyncPlaybackState();
        }

        private void ExecuteToggleFullScreen()
        {
            if (!IsFullScreen)
            {
                IsVideoOnlyMode = false;
                IsFullScreen = true;
                return;
            }

            IsFullScreen = false;
        }

        private void ExecuteToggleVideoOnlyMode()
        {
            if (!IsVideoOnlyMode)
            {
                IsFullScreen = false;
                IsVideoOnlyMode = true;
                return;
            }

            IsVideoOnlyMode = false;
        }

        private void ExecuteSelectTheme(ThemeMode mode)
        {
            if (Application.Current is not App app)
            {
                return;
            }

            app.ApplyTheme(mode);
            selectedThemeMode = mode;
            OnPropertyChanged(nameof(IsDarkThemeSelected));
            OnPropertyChanged(nameof(IsLightThemeSelected));
        }

        private void OnPlaybackTimerTick(object? sender, EventArgs e)
        {
            if (!CanControlPlayback)
            {
                return;
            }

            UpdateTimelineState();
        }

        private void OnPlaybackStateChanged(object? sender, EventArgs e)
        {
            SyncPlaybackState();
        }

        private void OnPlaybackErrorOccurred(string message)
        {
            if (IsBusy || string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            ShowPlaybackErrorMessage(message);
        }

        private void SyncPlaybackState()
        {
            StatusMessage = videoPlaybackService.StatusMessage;
            OnPropertyChanged(nameof(LoadedVideoName));
            OnPropertyChanged(nameof(IsVideoLoaded));
            OnPropertyChanged(nameof(CanControlPlayback));
            OnPropertyChanged(nameof(IsPlaying));
            OnPropertyChanged(nameof(VideoHostVisibility));
            OnPropertyChanged(nameof(AlphaVideoHostVisibility));
            OnPropertyChanged(nameof(AlphaFrameSource));
            OnPropertyChanged(nameof(VideoOverlayVisibility));
            VolumePercent = videoPlaybackService.Volume * 100d;
            OnPropertyChanged(nameof(VolumeIcon));
            openExportDialogCommand.NotifyCanExecuteChanged();
            playCommand.NotifyCanExecuteChanged();
            pauseCommand.NotifyCanExecuteChanged();
            stopCommand.NotifyCanExecuteChanged();
            toggleMuteCommand.NotifyCanExecuteChanged();
            toggleVideoOnlyModeCommand.NotifyCanExecuteChanged();
            UpdateTimelineState();
        }

        private static void ShowPlaybackErrorMessage(string message)
        {
            MessageBox.Show(
                message,
                "Video Playback",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private void UpdateTimelineState()
        {
            var duration = videoPlaybackService.Duration;
            DurationSeconds = Math.Max(duration.TotalSeconds, 0d);
            DurationText = FormatTime(duration);

            if (isTimelineInteracting)
            {
                return;
            }

            var position = videoPlaybackService.Position;
            var clampedSeconds = DurationSeconds > 0d
                ? Math.Min(position.TotalSeconds, DurationSeconds)
                : 0d;

            CurrentPositionSeconds = clampedSeconds;
            stopCommand.NotifyCanExecuteChanged();
        }

        private double ClampTimelineSeconds(double seconds)
        {
            if (seconds < 0d)
            {
                return 0d;
            }

            if (DurationSeconds <= 0d)
            {
                return seconds;
            }

            return Math.Min(seconds, DurationSeconds);
        }

        private static string FormatTime(TimeSpan value)
        {
            return value.TotalHours >= 1
                ? value.ToString(@"hh\:mm\:ss")
                : value.ToString(@"mm\:ss");
        }
    }
}
