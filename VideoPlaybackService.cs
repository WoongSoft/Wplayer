using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ID660
{
    public sealed class VideoPlaybackService : IVideoPlaybackService
    {
        private readonly MediaPlayer mediaPlayer;
        private readonly DispatcherTimer alphaPlaybackTimer;
        private TaskCompletionSource<MediaOpenResult>? mediaOpenedCompletionSource;
        private AlphaVideoRenderer? alphaVideoRenderer;
        private string? currentVideoPath;
        private string? pendingVideoPath;
        private string? pendingPlaybackPath;
        private string? temporaryPlaybackPath;
        private string statusMessage = string.Empty;
        private bool isVideoLoaded;
        private bool isPlaying;
        private bool isAlphaPlaybackEnabled;
        private bool isAlphaPlaybackActive;

        public event EventHandler? PlaybackStateChanged;
        public event Action<string>? PlaybackErrorOccurred;

        public VideoPlaybackService()
        {
            mediaPlayer = new MediaPlayer();
            alphaPlaybackTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };
            mediaPlayer.MediaOpened += OnMediaOpened;
            mediaPlayer.MediaEnded += OnMediaEnded;
            mediaPlayer.MediaFailed += OnMediaFailed;
            alphaPlaybackTimer.Tick += OnAlphaPlaybackTimerTick;
        }

        public string? CurrentVideoPath => currentVideoPath;

        public string StatusMessage => statusMessage;

        public bool IsVideoLoaded => isVideoLoaded;

        public bool IsPlaying => isPlaying;

        public bool IsAlphaPlaybackEnabled => isAlphaPlaybackEnabled;

        public bool IsAlphaPlaybackActive => isAlphaPlaybackActive;

        public TimeSpan Duration => mediaPlayer.NaturalDuration.HasTimeSpan
            ? mediaPlayer.NaturalDuration.TimeSpan
            : TimeSpan.Zero;

        public TimeSpan Position => mediaPlayer.Position;

        public int NaturalVideoWidth => mediaPlayer.NaturalVideoWidth > 0
            ? mediaPlayer.NaturalVideoWidth
            : alphaVideoRenderer?.Width ?? 0;

        public int NaturalVideoHeight => mediaPlayer.NaturalVideoHeight > 0
            ? mediaPlayer.NaturalVideoHeight
            : alphaVideoRenderer?.Height ?? 0;

        public double Volume => mediaPlayer.Volume;

        public bool IsMuted => mediaPlayer.IsMuted;

        public ImageSource? AlphaFrameSource => alphaVideoRenderer?.FrameSource;

        public MediaPlayer Player => mediaPlayer;

        public async Task LoadAsync(string videoPath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(videoPath) || !File.Exists(videoPath))
            {
                throw new FileNotFoundException("The video file could not be found.", videoPath);
            }

            StopAlphaPlaybackTimer();
            mediaPlayer.Close();
            CleanupTemporaryPlaybackFile();
            DisposeAlphaRenderer();
            pendingVideoPath = videoPath;
            pendingPlaybackPath = videoPath;
            currentVideoPath = null;
            isVideoLoaded = false;
            isPlaying = false;
            statusMessage = $"Loading {Path.GetFileName(videoPath)}.";
            RaisePlaybackStateChanged();

            try
            {
                var openedNatively = await TryOpenAsync(videoPath, videoPath, cancellationToken);
                if (openedNatively)
                {
                    UpdateAlphaPlaybackState();
                    return;
                }

                statusMessage = $"Converting {Path.GetFileName(videoPath)} to a playable format.";
                RaisePlaybackStateChanged();

                var convertedPlaybackPath = await ConvertToPlaybackCompatibleAsync(videoPath, cancellationToken);
                temporaryPlaybackPath = convertedPlaybackPath;

                var openedWithFallback = await TryOpenAsync(convertedPlaybackPath, videoPath, cancellationToken);
                if (!openedWithFallback)
                {
                    throw CreateOpenFailedException(videoPath);
                }

                UpdateAlphaPlaybackState();
            }
            catch
            {
                pendingVideoPath = null;
                pendingPlaybackPath = null;
                mediaOpenedCompletionSource = null;
                mediaPlayer.Close();
                CleanupTemporaryPlaybackFile();
                DisposeAlphaRenderer();
                isAlphaPlaybackActive = false;
                throw;
            }
        }

        public void Play()
        {
            if (!isVideoLoaded)
            {
                statusMessage = "No video is available to play. Load a video first.";
                RaisePlaybackStateChanged();
                RaisePlaybackErrorOccurred(statusMessage);
                return;
            }

            try
            {
                mediaPlayer.Play();
                isPlaying = true;
                SyncAlphaPlaybackTimer();
                statusMessage = $"Playing {Path.GetFileName(currentVideoPath)}.";
                RaisePlaybackStateChanged();
            }
            catch (Exception ex)
            {
                isPlaying = false;
                statusMessage = string.IsNullOrWhiteSpace(currentVideoPath)
                    ? $"Could not play the video. {ex.Message}"
                    : $"Could not play {Path.GetFileName(currentVideoPath)}. {ex.Message}";
                RaisePlaybackStateChanged();
                RaisePlaybackErrorOccurred(statusMessage);
            }
        }

        public void Pause()
        {
            if (!isVideoLoaded)
            {
                return;
            }

            mediaPlayer.Pause();
            isPlaying = false;
            StopAlphaPlaybackTimer();
            statusMessage = $"Paused {Path.GetFileName(currentVideoPath)}.";
            RaisePlaybackStateChanged();
        }

        public void Stop()
        {
            if (string.IsNullOrWhiteSpace(currentVideoPath))
            {
                return;
            }

            mediaPlayer.Stop();
            isPlaying = false;
            StopAlphaPlaybackTimer();
            _ = RenderAlphaFrameAsync(TimeSpan.Zero);
            statusMessage = $"Stopped {Path.GetFileName(currentVideoPath)}.";
            RaisePlaybackStateChanged();
        }

        public void Seek(TimeSpan position)
        {
            if (!isVideoLoaded)
            {
                return;
            }

            var duration = Duration;
            var clampedPosition = position < TimeSpan.Zero
                ? TimeSpan.Zero
                : duration > TimeSpan.Zero && position > duration
                    ? duration
                    : position;

            mediaPlayer.Position = clampedPosition;
            _ = RenderAlphaFrameAsync(clampedPosition);
            RaisePlaybackStateChanged();
        }

        public void SetVolume(double volume)
        {
            mediaPlayer.Volume = Math.Max(0d, Math.Min(1d, volume));
            if (mediaPlayer.Volume > 0d && mediaPlayer.IsMuted)
            {
                mediaPlayer.IsMuted = false;
            }

            RaisePlaybackStateChanged();
        }

        public void ToggleMute()
        {
            mediaPlayer.IsMuted = !mediaPlayer.IsMuted;
            RaisePlaybackStateChanged();
        }

        public void ToggleAlphaPlayback()
        {
            isAlphaPlaybackEnabled = !isAlphaPlaybackEnabled;

            if (!isAlphaPlaybackEnabled)
            {
                isAlphaPlaybackActive = false;
                StopAlphaPlaybackTimer();
                statusMessage = "Alpha channel playback disabled.";
                RaisePlaybackStateChanged();
                return;
            }

            statusMessage = isVideoLoaded
                ? "Alpha channel playback enabled."
                : "Alpha channel playback enabled. It will apply when the next video is loaded.";

            try
            {
                UpdateAlphaPlaybackState();
            }
            catch (Exception ex)
            {
                isAlphaPlaybackEnabled = false;
                isAlphaPlaybackActive = false;
                StopAlphaPlaybackTimer();
                statusMessage = $"Could not enable alpha channel playback. {ex.Message}";
                RaisePlaybackStateChanged();
                RaisePlaybackErrorOccurred(statusMessage);
                return;
            }

            RaisePlaybackStateChanged();
        }

        public void Dispose()
        {
            mediaPlayer.MediaOpened -= OnMediaOpened;
            mediaPlayer.MediaEnded -= OnMediaEnded;
            mediaPlayer.MediaFailed -= OnMediaFailed;
            alphaPlaybackTimer.Tick -= OnAlphaPlaybackTimerTick;
            StopAlphaPlaybackTimer();
            mediaPlayer.Close();
            CleanupTemporaryPlaybackFile();
            DisposeAlphaRenderer();
        }

        private void OnMediaOpened(object? sender, EventArgs e)
        {
            currentVideoPath = pendingVideoPath;
            pendingVideoPath = null;
            pendingPlaybackPath = null;
            isVideoLoaded = true;
            isPlaying = true;
            SyncAlphaPlaybackTimer();
            statusMessage = $"Playing {Path.GetFileName(currentVideoPath)} ({NaturalVideoWidth}x{NaturalVideoHeight}, {FormatTime(Duration)})";
            mediaPlayer.Play();
            mediaOpenedCompletionSource?.TrySetResult(MediaOpenResult.Success());
            mediaOpenedCompletionSource = null;
            RaisePlaybackStateChanged();
        }

        private void OnMediaEnded(object? sender, EventArgs e)
        {
            mediaPlayer.Stop();
            isPlaying = false;
            StopAlphaPlaybackTimer();
            statusMessage = string.IsNullOrWhiteSpace(currentVideoPath)
                ? string.Empty
                : $"Playback finished for {Path.GetFileName(currentVideoPath)}.";
            RaisePlaybackStateChanged();
        }

        private void OnMediaFailed(object? sender, ExceptionEventArgs e)
        {
            var failedVideoName = Path.GetFileName(pendingVideoPath ?? currentVideoPath);
            isVideoLoaded = false;
            isPlaying = false;
            isAlphaPlaybackActive = false;
            StopAlphaPlaybackTimer();
            currentVideoPath = null;
            pendingVideoPath = null;
            pendingPlaybackPath = null;
            mediaPlayer.Close();
            statusMessage = string.IsNullOrWhiteSpace(failedVideoName)
                ? "The file could not be loaded as a valid video. Check the file format or whether the file is damaged."
                : $"{failedVideoName} could not be loaded as a valid video. Check the file format or whether the file is damaged.";
            var isOpening = mediaOpenedCompletionSource is not null;
            mediaOpenedCompletionSource?.TrySetResult(MediaOpenResult.Failed());
            mediaOpenedCompletionSource = null;
            RaisePlaybackStateChanged();
            if (!isOpening)
            {
                RaisePlaybackErrorOccurred(statusMessage);
            }
        }

        private async void OnAlphaPlaybackTimerTick(object? sender, EventArgs e)
        {
            if (!isPlaying || !isAlphaPlaybackActive)
            {
                return;
            }

            try
            {
                await RenderAlphaFrameAsync(mediaPlayer.Position);
            }
            catch (Exception ex)
            {
                StopAlphaPlaybackTimer();
                isAlphaPlaybackActive = false;
                statusMessage = $"Could not render the alpha channel frame. {ex.Message}";
                RaisePlaybackStateChanged();
                RaisePlaybackErrorOccurred(statusMessage);
            }
        }

        private async Task<bool> TryOpenAsync(string playbackPath, string originalVideoPath, CancellationToken cancellationToken)
        {
            pendingPlaybackPath = playbackPath;
            pendingVideoPath = originalVideoPath;
            var openCompletionSource = new TaskCompletionSource<MediaOpenResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            mediaOpenedCompletionSource = openCompletionSource;

            using var registration = cancellationToken.Register(() => openCompletionSource.TrySetCanceled(cancellationToken));
            mediaPlayer.Open(new Uri(playbackPath, UriKind.Absolute));
            var openResult = await openCompletionSource.Task;
            if (openResult.IsSuccess)
            {
                return true;
            }

            return false;
        }

        private async Task RenderAlphaFrameAsync(TimeSpan position)
        {
            if (!isAlphaPlaybackActive || alphaVideoRenderer is null)
            {
                return;
            }

            await alphaVideoRenderer.RenderFrameAsync(position);
        }

        private void UpdateAlphaPlaybackState()
        {
            if (!isAlphaPlaybackEnabled || string.IsNullOrWhiteSpace(currentVideoPath))
            {
                isAlphaPlaybackActive = false;
                StopAlphaPlaybackTimer();
                return;
            }

            alphaVideoRenderer ??= new AlphaVideoRenderer(currentVideoPath);
            isAlphaPlaybackActive = alphaVideoRenderer.HasAlphaChannel;

            if (!isAlphaPlaybackActive)
            {
                StopAlphaPlaybackTimer();
                statusMessage = $"{Path.GetFileName(currentVideoPath)} does not contain an alpha channel, so standard playback will be used.";
                return;
            }

            _ = RenderAlphaFrameAsync(mediaPlayer.Position);
            SyncAlphaPlaybackTimer();
        }

        private void DisposeAlphaRenderer()
        {
            alphaVideoRenderer?.Dispose();
            alphaVideoRenderer = null;
        }

        private void SyncAlphaPlaybackTimer()
        {
            if (isAlphaPlaybackActive && isPlaying)
            {
                if (!alphaPlaybackTimer.IsEnabled)
                {
                    alphaPlaybackTimer.Start();
                }

                return;
            }

            StopAlphaPlaybackTimer();
        }

        private void StopAlphaPlaybackTimer()
        {
            if (alphaPlaybackTimer.IsEnabled)
            {
                alphaPlaybackTimer.Stop();
            }
        }

        private static async Task<string> ConvertToPlaybackCompatibleAsync(string inputPath, CancellationToken cancellationToken)
        {
            var ffmpegPath = FfmpegAutoGenBootstrapper.GetExecutablePath("ffmpeg.exe");
            var tempDirectory = Path.Combine(Path.GetTempPath(), "ID660", "PlaybackCache");
            Directory.CreateDirectory(tempDirectory);

            var outputPath = Path.Combine(
                tempDirectory,
                $"{Path.GetFileNameWithoutExtension(inputPath)}_{Guid.NewGuid():N}.mp4");

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                }
            };

            process.StartInfo.ArgumentList.Add("-hide_banner");
            process.StartInfo.ArgumentList.Add("-y");
            process.StartInfo.ArgumentList.Add("-i");
            process.StartInfo.ArgumentList.Add(inputPath);
            process.StartInfo.ArgumentList.Add("-map");
            process.StartInfo.ArgumentList.Add("0:v:0");
            process.StartInfo.ArgumentList.Add("-map");
            process.StartInfo.ArgumentList.Add("0:a:0?");
            process.StartInfo.ArgumentList.Add("-c:v");
            process.StartInfo.ArgumentList.Add("libx264");
            process.StartInfo.ArgumentList.Add("-preset");
            process.StartInfo.ArgumentList.Add("veryfast");
            process.StartInfo.ArgumentList.Add("-pix_fmt");
            process.StartInfo.ArgumentList.Add("yuv420p");
            process.StartInfo.ArgumentList.Add("-movflags");
            process.StartInfo.ArgumentList.Add("+faststart");
            process.StartInfo.ArgumentList.Add("-c:a");
            process.StartInfo.ArgumentList.Add("aac");
            process.StartInfo.ArgumentList.Add(outputPath);

            process.Start();

            using var cancellationRegistration = cancellationToken.Register(() =>
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(true);
                    }
                }
                catch (InvalidOperationException)
                {
                }
            });

            var outputTextTask = process.StandardOutput.ReadToEndAsync();
            var errorTextTask = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync(cancellationToken);
            var outputText = await outputTextTask;
            var errorText = await errorTextTask;

            if (process.ExitCode == 0 && File.Exists(outputPath))
            {
                return outputPath;
            }

            TryDeleteFile(outputPath);
            var message = string.IsNullOrWhiteSpace(errorText)
                ? outputText
                : errorText;
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(message)
                ? $"Could not convert {Path.GetFileName(inputPath)} to a playable format."
                : message.Trim());
        }

        private static InvalidOperationException CreateOpenFailedException(string videoPath)
        {
            return new InvalidOperationException($"Could not play {Path.GetFileName(videoPath)}. Check the file format or whether the file is damaged.");
        }

        private void CleanupTemporaryPlaybackFile()
        {
            var fileToDelete = temporaryPlaybackPath;
            temporaryPlaybackPath = null;

            if (string.IsNullOrWhiteSpace(fileToDelete))
            {
                return;
            }

            TryDeleteFile(fileToDelete);
        }

        private static void TryDeleteFile(string? filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return;
            }

            try
            {
                File.Delete(filePath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void RaisePlaybackStateChanged()
        {
            Application.Current?.Dispatcher.InvokeAsync(() => PlaybackStateChanged?.Invoke(this, EventArgs.Empty));
        }

        private void RaisePlaybackErrorOccurred(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            Application.Current?.Dispatcher.InvokeAsync(() => PlaybackErrorOccurred?.Invoke(message));
        }

        private static string FormatTime(TimeSpan value)
        {
            return value.TotalHours >= 1
                ? value.ToString(@"hh\:mm\:ss")
                : value.ToString(@"mm\:ss");
        }

        private readonly record struct MediaOpenResult(bool IsSuccess)
        {
            public static MediaOpenResult Success() => new(true);

            public static MediaOpenResult Failed() => new(false);
        }
    }
}
