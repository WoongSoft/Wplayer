using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;

namespace ID660
{
    public sealed class VideoExportDialogViewModel : ObservableObject
    {
        private readonly IFileDialogService fileDialogService;
        private readonly IVideoExportService videoExportService;
        private readonly IVideoPlaybackService videoPlaybackService;
        private readonly RelayCommand browseOutputPathCommand;
        private readonly RelayCommand saveCommand;
        private readonly RelayCommand closeCommand;

        private readonly IReadOnlyList<VideoExportChoiceOption> availableVideoExportCodecs;
        private readonly IReadOnlyList<VideoExportChoiceOption> availableVideoExportPixelFormats;
        private readonly IReadOnlyList<VideoExportChoiceOption> availableVideoExportPresets;
        private readonly IReadOnlyList<VideoExportResolutionOption> videoExportResolutions;

        private string title = "Save Video";
        private string sourceVideoPath = string.Empty;
        private string outputVideoPath = string.Empty;
        private string statusMessage = "Ready.";
        private bool isExporting;
        private bool showVideoExportHelp = true;
        private bool includeSourceAudio = true;
        private string customVideoExportWidth = string.Empty;
        private string customVideoExportHeight = string.Empty;
        private double videoExportQuality = 23d;
        private string estimatedVideoExportSizeText = "The estimated size is calculated from the source file information.";
        private VideoExportChoiceOption? selectedVideoExportCodec;
        private VideoExportChoiceOption? selectedVideoExportPixelFormat;
        private VideoExportChoiceOption? selectedVideoExportPreset;
        private VideoExportResolutionOption? selectedVideoExportResolution;

        public event EventHandler? RequestClose;

        public VideoExportDialogViewModel(
            IFileDialogService fileDialogService,
            IVideoExportService videoExportService,
            IVideoPlaybackService videoPlaybackService)
        {
            this.fileDialogService = fileDialogService;
            this.videoExportService = videoExportService;
            this.videoPlaybackService = videoPlaybackService;

            availableVideoExportCodecs = new[]
            {
                new VideoExportChoiceOption("H.264", "libx264", "Provides the best playback compatibility."),
                new VideoExportChoiceOption("H.265", "libx265", "Can produce smaller files at the same quality.")
            };

            availableVideoExportPixelFormats = new[]
            {
                new VideoExportChoiceOption("YUV 4:2:0", "yuv420p", "Works well in most players and editors."),
                new VideoExportChoiceOption("YUV 4:2:2", "yuv422p", "Preserves more color information but may reduce compatibility."),
                new VideoExportChoiceOption("YUV 4:4:4", "yuv444p", "Reduces color loss but can increase file size.")
            };

            availableVideoExportPresets = new[]
            {
                new VideoExportChoiceOption("Ultrafast", "ultrafast", "Fastest export speed, but the file can become larger."),
                new VideoExportChoiceOption("Fast", "fast", "Balances export speed and file size."),
                new VideoExportChoiceOption("Medium", "medium", "Recommended default preset."),
                new VideoExportChoiceOption("Slow", "slow", "Takes longer but can compress more efficiently.")
            };

            videoExportResolutions = new[]
            {
                new VideoExportResolutionOption("Keep Original", null, null, "Uses the source video resolution."),
                new VideoExportResolutionOption("1920 x 1080", 1920, 1080, "Exports at Full HD resolution."),
                new VideoExportResolutionOption("1280 x 720", 1280, 720, "Exports at HD resolution."),
                new VideoExportResolutionOption("854 x 480", 854, 480, "SD resolution that is useful for reducing file size."),
                new VideoExportResolutionOption("Custom", null, null, "Enter the width and height manually.", isCustom: true)
            };

            browseOutputPathCommand = new RelayCommand(ExecuteBrowseOutputPath, () => !IsExporting && !string.IsNullOrWhiteSpace(SourceVideoPath));
            saveCommand = new RelayCommand(ExecuteSave, () => CanSave);
            closeCommand = new RelayCommand(() => RequestClose?.Invoke(this, EventArgs.Empty), () => !IsExporting);

            selectedVideoExportCodec = availableVideoExportCodecs[0];
            selectedVideoExportPixelFormat = availableVideoExportPixelFormats[0];
            selectedVideoExportPreset = availableVideoExportPresets[2];
            selectedVideoExportResolution = videoExportResolutions[0];
        }

        public string Title
        {
            get => title;
            set => SetProperty(ref title, value);
        }

        public string SourceVideoPath
        {
            get => sourceVideoPath;
            private set
            {
                if (!SetProperty(ref sourceVideoPath, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(SourceVideoName));
                OnPropertyChanged(nameof(CustomVideoExportResolutionHintText));
                NotifyCommandStateChanged();
                RefreshEstimatedOutput();
            }
        }

        public string SourceVideoName => string.IsNullOrWhiteSpace(SourceVideoPath)
            ? "No source selected"
            : Path.GetFileName(SourceVideoPath);

        public string OutputVideoPath
        {
            get => outputVideoPath;
            set
            {
                if (!SetProperty(ref outputVideoPath, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(CanSave));
                NotifyCommandStateChanged();
            }
        }

        public string StatusMessage
        {
            get => statusMessage;
            set => SetProperty(ref statusMessage, value);
        }

        public bool IsExporting
        {
            get => isExporting;
            private set
            {
                if (!SetProperty(ref isExporting, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(CanSave));
                OnPropertyChanged(nameof(SaveVideoButtonText));
                NotifyCommandStateChanged();
            }
        }

        public bool ShowVideoExportHelp
        {
            get => showVideoExportHelp;
            set
            {
                if (!SetProperty(ref showVideoExportHelp, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(VideoExportHelpVisibility));
            }
        }

        public string VideoExportHelpText => "A codec defines how the video is compressed. Lowering the resolution or quality can reduce file size, and turning off source audio saves the video without sound.";

        public Visibility VideoExportHelpVisibility => ShowVideoExportHelp ? Visibility.Visible : Visibility.Collapsed;

        public Visibility VideoExportDescriptionsVisibility => Visibility.Visible;

        public Visibility VideoExportCodecVisibility => Visibility.Visible;

        public IReadOnlyList<VideoExportChoiceOption> AvailableVideoExportCodecs => availableVideoExportCodecs;

        public VideoExportChoiceOption? SelectedVideoExportCodec
        {
            get => selectedVideoExportCodec;
            set
            {
                if (!SetProperty(ref selectedVideoExportCodec, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(VideoExportCodecDescription));
                RefreshEstimatedOutput();
            }
        }

        public string VideoExportCodecDescription => SelectedVideoExportCodec?.Description ?? string.Empty;

        public Visibility VideoExportPixelFormatVisibility => Visibility.Visible;

        public IReadOnlyList<VideoExportChoiceOption> AvailableVideoExportPixelFormats => availableVideoExportPixelFormats;

        public VideoExportChoiceOption? SelectedVideoExportPixelFormat
        {
            get => selectedVideoExportPixelFormat;
            set
            {
                if (!SetProperty(ref selectedVideoExportPixelFormat, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(VideoExportPixelFormatDescription));
            }
        }

        public string VideoExportPixelFormatDescription => SelectedVideoExportPixelFormat?.Description ?? string.Empty;

        public Visibility VideoExportPresetVisibility => Visibility.Visible;

        public string VideoExportPresetLabel => "Encoding Preset";

        public IReadOnlyList<VideoExportChoiceOption> AvailableVideoExportPresets => availableVideoExportPresets;

        public VideoExportChoiceOption? SelectedVideoExportPreset
        {
            get => selectedVideoExportPreset;
            set
            {
                if (!SetProperty(ref selectedVideoExportPreset, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(VideoExportPresetDescription));
            }
        }

        public string VideoExportPresetDescription => SelectedVideoExportPreset?.Description ?? string.Empty;

        public IReadOnlyList<VideoExportResolutionOption> VideoExportResolutions => videoExportResolutions;

        public VideoExportResolutionOption? SelectedVideoExportResolution
        {
            get => selectedVideoExportResolution;
            set
            {
                if (!SetProperty(ref selectedVideoExportResolution, value))
                {
                    return;
                }

                ApplyResolutionSelection(value);
                OnPropertyChanged(nameof(VideoExportResolutionDescription));
                OnPropertyChanged(nameof(CustomVideoExportResolutionHintText));
                RefreshEstimatedOutput();
            }
        }

        public string VideoExportResolutionDescription => SelectedVideoExportResolution?.Description ?? string.Empty;

        public string CustomVideoExportWidth
        {
            get => customVideoExportWidth;
            set
            {
                if (!SetProperty(ref customVideoExportWidth, value))
                {
                    return;
                }

                RefreshEstimatedOutput();
            }
        }

        public string CustomVideoExportHeight
        {
            get => customVideoExportHeight;
            set
            {
                if (!SetProperty(ref customVideoExportHeight, value))
                {
                    return;
                }

                RefreshEstimatedOutput();
            }
        }

        public string CustomVideoExportResolutionHintText
        {
            get
            {
                var originalWidth = videoPlaybackService.NaturalVideoWidth;
                var originalHeight = videoPlaybackService.NaturalVideoHeight;
                var originalText = originalWidth > 0 && originalHeight > 0
                    ? $"The source resolution is {originalWidth} x {originalHeight}."
                    : "You can keep the source resolution or enter a custom size.";

                if (SelectedVideoExportResolution?.IsCustom == true)
                {
                    return $"Custom size is selected. {originalText}";
                }

                return originalText;
            }
        }

        public Visibility VideoExportQualityVisibility => Visibility.Visible;

        public string VideoExportQualitySectionTitle => "Quality";

        public string VideoExportQualityLabel => "CRF Value";

        public double VideoExportQualityMinimum => 18d;

        public double VideoExportQualityMaximum => 32d;

        public double VideoExportQuality
        {
            get => videoExportQuality;
            set
            {
                var clampedValue = Math.Max(VideoExportQualityMinimum, Math.Min(VideoExportQualityMaximum, Math.Round(value)));
                if (!SetProperty(ref videoExportQuality, clampedValue))
                {
                    return;
                }

                OnPropertyChanged(nameof(VideoExportQualityText));
                OnPropertyChanged(nameof(VideoExportQualityDescription));
                RefreshEstimatedOutput();
            }
        }

        public string VideoExportQualityText => VideoExportQuality switch
        {
            <= 19d => "Very High",
            <= 22d => "High",
            <= 26d => "Standard",
            <= 29d => "Low",
            _ => "Very Low"
        };

        public string VideoExportQualityDescription => $"The current value is {VideoExportQuality:0}. Lower values improve quality but may increase file size.";

        public bool IncludeSourceAudio
        {
            get => includeSourceAudio;
            set
            {
                if (!SetProperty(ref includeSourceAudio, value))
                {
                    return;
                }

                RefreshEstimatedOutput();
            }
        }

        public string EstimatedVideoExportSizeText
        {
            get => estimatedVideoExportSizeText;
            private set => SetProperty(ref estimatedVideoExportSizeText, value);
        }

        public string SaveVideoButtonText => IsExporting ? "Saving..." : "Save";

        public bool CanSave => !IsExporting
            && !string.IsNullOrWhiteSpace(SourceVideoPath)
            && !string.IsNullOrWhiteSpace(OutputVideoPath);

        public RelayCommand BrowseOutputPathCommand => browseOutputPathCommand;

        public RelayCommand SaveCommand => saveCommand;

        public RelayCommand CloseCommand => closeCommand;

        public void Initialize(string sourcePath)
        {
            SourceVideoPath = sourcePath;
            SelectedVideoExportCodec = availableVideoExportCodecs[0];
            SelectedVideoExportPixelFormat = availableVideoExportPixelFormats[0];
            SelectedVideoExportPreset = availableVideoExportPresets[2];
            SelectedVideoExportResolution = videoExportResolutions[0];
            VideoExportQuality = 23d;
            IncludeSourceAudio = true;
            OutputVideoPath = BuildSuggestedOutputPath(sourcePath, ".mp4");
            StatusMessage = "Review the export settings, then select Save.";
            RefreshEstimatedOutput();
        }

        private void ExecuteBrowseOutputPath()
        {
            var suggestedPath = string.IsNullOrWhiteSpace(OutputVideoPath)
                ? BuildSuggestedOutputPath(SourceVideoPath, ".mp4")
                : OutputVideoPath;
            var selectedPath = fileDialogService.SaveVideoFile(suggestedPath);
            if (!string.IsNullOrWhiteSpace(selectedPath))
            {
                OutputVideoPath = selectedPath;
            }
        }

        private async void ExecuteSave()
        {
            if (!CanSave)
            {
                return;
            }

            try
            {
                IsExporting = true;
                var options = BuildExportOptions();
                OutputVideoPath = Path.ChangeExtension(OutputVideoPath, options.ContainerExtension);
                StatusMessage = "Saving the video with FFmpeg.";
                await videoExportService.ExportAsync(SourceVideoPath, OutputVideoPath, options);
                StatusMessage = "Video export completed.";
                RequestClose?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                StatusMessage = ex.Message;
            }
            finally
            {
                IsExporting = false;
            }
        }

        private VideoExportOptions BuildExportOptions()
        {
            var resolution = GetValidatedResolution();
            var containerExtension = GetOutputContainerExtension(OutputVideoPath);
            return new VideoExportOptions
            {
                ContainerExtension = containerExtension,
                VideoCodec = SelectedVideoExportCodec?.Value ?? "libx264",
                PixelFormat = SelectedVideoExportPixelFormat?.Value ?? "yuv420p",
                Preset = SelectedVideoExportPreset?.Value ?? "medium",
                Crf = (int)Math.Round(VideoExportQuality),
                IncludeAudio = IncludeSourceAudio,
                Width = resolution.width,
                Height = resolution.height
            };
        }

        private (int? width, int? height) GetValidatedResolution()
        {
            if (string.IsNullOrWhiteSpace(CustomVideoExportWidth) && string.IsNullOrWhiteSpace(CustomVideoExportHeight))
            {
                return (null, null);
            }

            if (!int.TryParse(CustomVideoExportWidth, NumberStyles.Integer, CultureInfo.InvariantCulture, out var width) || width <= 0)
            {
                throw new InvalidOperationException("Enter a width greater than 0.");
            }

            if (!int.TryParse(CustomVideoExportHeight, NumberStyles.Integer, CultureInfo.InvariantCulture, out var height) || height <= 0)
            {
                throw new InvalidOperationException("Enter a height greater than 0.");
            }

            return (width, height);
        }

        private void ApplyResolutionSelection(VideoExportResolutionOption? option)
        {
            if (option is null)
            {
                return;
            }

            if (option.IsOriginal)
            {
                CustomVideoExportWidth = string.Empty;
                CustomVideoExportHeight = string.Empty;
                return;
            }

            if (option.IsCustom)
            {
                return;
            }

            CustomVideoExportWidth = option.Width?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CustomVideoExportHeight = option.Height?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private void RefreshEstimatedOutput()
        {
            if (string.IsNullOrWhiteSpace(SourceVideoPath) || !File.Exists(SourceVideoPath))
            {
                EstimatedVideoExportSizeText = "The source file could not be found.";
                return;
            }

            var sourceSize = new FileInfo(SourceVideoPath).Length;
            if (sourceSize <= 0)
            {
                EstimatedVideoExportSizeText = "The source file size could not be determined.";
                return;
            }

            var sourceWidth = Math.Max(videoPlaybackService.NaturalVideoWidth, 1);
            var sourceHeight = Math.Max(videoPlaybackService.NaturalVideoHeight, 1);
            var resolution = TryGetResolutionForEstimate();
            var targetWidth = resolution.width ?? sourceWidth;
            var targetHeight = resolution.height ?? sourceHeight;
            var resolutionFactor = (double)(targetWidth * targetHeight) / (sourceWidth * sourceHeight);
            var qualityFactor = Math.Pow(2d, (23d - VideoExportQuality) / 6d);
            var codecFactor = SelectedVideoExportCodec?.Value == "libx265" ? 0.72d : 1d;
            var audioFactor = IncludeSourceAudio ? 1d : 0.88d;
            var formatFactor = GetOutputContainerExtension(OutputVideoPath) == ".mkv" ? 1.02d : 1d;
            var estimatedSize = sourceSize * Math.Max(0.15d, resolutionFactor * qualityFactor * codecFactor * audioFactor * formatFactor);
            var ratio = estimatedSize / sourceSize * 100d;
            EstimatedVideoExportSizeText = $"Estimated size: {FormatSize(estimatedSize)}. About {ratio:0}% of the source size.";
        }

        private (int? width, int? height) TryGetResolutionForEstimate()
        {
            if (int.TryParse(CustomVideoExportWidth, NumberStyles.Integer, CultureInfo.InvariantCulture, out var width) && width > 0
                && int.TryParse(CustomVideoExportHeight, NumberStyles.Integer, CultureInfo.InvariantCulture, out var height) && height > 0)
            {
                return (width, height);
            }

            return (null, null);
        }

        private static string GetOutputContainerExtension(string outputPath)
        {
            var extension = Path.GetExtension(outputPath);
            if (string.IsNullOrWhiteSpace(extension))
            {
                return ".mp4";
            }

            return extension.ToLowerInvariant();
        }

        private static string BuildSuggestedOutputPath(string sourcePath, string extension)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                return string.Empty;
            }

            var directory = Path.GetDirectoryName(sourcePath) ?? AppContext.BaseDirectory;
            var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(sourcePath);
            return Path.Combine(directory, $"{fileNameWithoutExtension}_export{extension}");
        }

        private static string FormatSize(double sizeInBytes)
        {
            var suffixes = new[] { "B", "KB", "MB", "GB", "TB" };
            var value = sizeInBytes;
            var suffixIndex = 0;
            while (value >= 1024d && suffixIndex < suffixes.Length - 1)
            {
                value /= 1024d;
                suffixIndex++;
            }

            return $"{value:0.0} {suffixes[suffixIndex]}";
        }

        private void NotifyCommandStateChanged()
        {
            browseOutputPathCommand.NotifyCanExecuteChanged();
            saveCommand.NotifyCanExecuteChanged();
            closeCommand.NotifyCanExecuteChanged();
        }
    }
}
