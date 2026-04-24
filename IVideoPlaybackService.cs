using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace ID660
{
    public interface IVideoPlaybackService : IDisposable
    {
        event EventHandler? PlaybackStateChanged;
        event Action<string>? PlaybackErrorOccurred;

        string? CurrentVideoPath { get; }
        string StatusMessage { get; }
        bool IsVideoLoaded { get; }
        bool IsPlaying { get; }
        bool IsAlphaPlaybackEnabled { get; }
        bool IsAlphaPlaybackActive { get; }
        TimeSpan Duration { get; }
        TimeSpan Position { get; }
        int NaturalVideoWidth { get; }
        int NaturalVideoHeight { get; }
        double Volume { get; }
        bool IsMuted { get; }
        ImageSource? AlphaFrameSource { get; }
        MediaPlayer Player { get; }

        Task LoadAsync(string videoPath, CancellationToken cancellationToken = default);
        void Play();
        void Pause();
        void Stop();
        void Seek(TimeSpan position);
        void SetVolume(double volume);
        void ToggleMute();
        void ToggleAlphaPlayback();
    }
}
