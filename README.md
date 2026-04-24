# ID660

A WPF-based .NET 8 video player and export tool built with SkiaSharp, FFmpeg.AutoGen, and Microsoft.Extensions.DependencyInjection.

## Features

- Load and play video files
- Play, pause, stop, and seek playback
- Volume and mute controls
- Full screen mode
- Video-only mode
- Theme switching between dark and light
- Export video with configurable:
  - codec
  - pixel format
  - encoding preset
  - resolution
  - quality/CRF
  - audio inclusion
- Alpha-channel playback support when available

## Requirements

- Windows
- .NET 8
- FFmpeg runtime binaries available to the application

## Dependencies

- FFmpeg.AutoGen 7.1.0
- Microsoft.Extensions.DependencyInjection 8.0.1
- SkiaSharp 2.88.8
- SkiaSharp.Views.WPF 2.88.8

## License Notice

This project is distributed under the GNU General Public License version 3 (GPL-3.0).
Copyright (c) 2026 WoongSoft.

### Third-Party Library Licenses

The application uses the following third-party libraries:

- FFmpeg.AutoGen
- Microsoft.Extensions.DependencyInjection
- SkiaSharp
- SkiaSharp.Views.WPF

Please review each package's own license terms before redistribution.

## Source Layout

- `App.xaml` / `App.xaml.cs` - application startup and service registration
- `MainWindow.xaml` / `MainWindow.xaml.cs` - main playback UI and window behavior
- `MainViewModel.cs` - playback commands and UI state
- `VideoPlaybackService.cs` - video loading and playback logic
- `VideoExportDialogViewModel.cs` - export dialog state and options
- `VideoExportService.cs` - FFmpeg-based export pipeline

## Notes

FFmpeg-related binaries and any required runtime files must be distributed according to their respective licenses.
