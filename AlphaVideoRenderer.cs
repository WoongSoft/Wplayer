using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FFmpeg.AutoGen;

namespace ID660
{
    public sealed class AlphaVideoRenderer : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private readonly SemaphoreSlim renderGate = new(1, 1);

        private unsafe AVFormatContext* formatContext;
        private unsafe AVCodecContext* codecContext;
        private unsafe AVFrame* decodedFrame;
        private unsafe AVFrame* convertedFrame;
        private unsafe AVPacket* packet;
        private unsafe SwsContext* swsContext;
        private unsafe byte* convertedBuffer;
        private byte[]? managedBuffer;
        private int convertedBufferSize;
        private int convertedStride;
        private int videoStreamIndex;
        private AVRational timeBase;
        private int width;
        private int height;
        private long lastDecodedPts = long.MinValue;
        private double seekThresholdSeconds = 0.5d;
        private bool endOfStream;
        private bool disposed;
        private AVPixelFormat currentSourcePixelFormat = AVPixelFormat.AV_PIX_FMT_NONE;
        private AVPixelFormat streamPixelFormat = AVPixelFormat.AV_PIX_FMT_NONE;

        public AlphaVideoRenderer(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                throw new ArgumentException("The video path for alpha rendering is empty.", nameof(sourcePath));
            }

            SourcePath = sourcePath;
            dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            FfmpegAutoGenBootstrapper.EnsureInitialized();
            unsafe
            {
                InitializeDecoder();
            }
            FrameSource = dispatcher.CheckAccess()
                ? CreateFrameSource()
                : dispatcher.Invoke(CreateFrameSource);
        }

        public string SourcePath { get; }

        public WriteableBitmap FrameSource { get; }

        public int Width => width;

        public int Height => height;

        public bool HasAlphaChannel
        {
            get
            {
                unsafe
                {
                    return PixelFormatHasAlpha(currentSourcePixelFormat)
                        || PixelFormatHasAlpha(streamPixelFormat);
                }
            }
        }

        public async Task RenderFrameAsync(TimeSpan position, CancellationToken cancellationToken = default)
        {
            if (disposed)
            {
                return;
            }

            if (!await renderGate.WaitAsync(0, cancellationToken))
            {
                return;
            }

            try
            {
                var rendered = await Task.Run(() => DecodeFrame(position), cancellationToken);
                if (!rendered || managedBuffer is null)
                {
                    return;
                }

                await dispatcher.InvokeAsync(
                    () => FrameSource.WritePixels(
                        new Int32Rect(0, 0, Width, Height),
                        managedBuffer,
                        convertedStride,
                        0),
                    DispatcherPriority.Render,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                renderGate.Release();
            }
        }

        public unsafe void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            renderGate.Dispose();
            ReleaseConversionResources();

            if (packet != null)
            {
                AVPacket* localPacket = packet;
                ffmpeg.av_packet_free(&localPacket);
                packet = null;
            }

            if (decodedFrame != null)
            {
                AVFrame* localDecodedFrame = decodedFrame;
                ffmpeg.av_frame_free(&localDecodedFrame);
                decodedFrame = null;
            }

            if (convertedFrame != null)
            {
                AVFrame* localConvertedFrame = convertedFrame;
                ffmpeg.av_frame_free(&localConvertedFrame);
                convertedFrame = null;
            }

            if (codecContext != null)
            {
                AVCodecContext* localCodecContext = codecContext;
                ffmpeg.avcodec_free_context(&localCodecContext);
                codecContext = null;
            }

            if (formatContext != null)
            {
                AVFormatContext* localFormatContext = formatContext;
                ffmpeg.avformat_close_input(&localFormatContext);
                formatContext = null;
            }
        }

        private unsafe void InitializeDecoder()
        {
            ffmpeg.avformat_network_init();

            AVFormatContext* localFormatContext = null;
            ThrowIfFailed(ffmpeg.avformat_open_input(&localFormatContext, SourcePath, null, null), "Could not open the video input.");
            formatContext = localFormatContext;
            ThrowIfFailed(ffmpeg.avformat_find_stream_info(formatContext, null), "Could not read the video stream information.");

            videoStreamIndex = ffmpeg.av_find_best_stream(formatContext, AVMediaType.AVMEDIA_TYPE_VIDEO, -1, -1, null, 0);
            if (videoStreamIndex < 0)
            {
                throw new InvalidOperationException("Could not find a video stream.");
            }

            var videoStream = formatContext->streams[videoStreamIndex];
            timeBase = videoStream->time_base;
            seekThresholdSeconds = GetSeekThresholdSeconds(videoStream);
            width = videoStream->codecpar->width;
            height = videoStream->codecpar->height;
            streamPixelFormat = (AVPixelFormat)videoStream->codecpar->format;

            var codec = ffmpeg.avcodec_find_decoder(videoStream->codecpar->codec_id);
            if (codec == null)
            {
                throw new InvalidOperationException("Could not find a video decoder.");
            }

            codecContext = ffmpeg.avcodec_alloc_context3(codec);
            if (codecContext == null)
            {
                throw new InvalidOperationException("Could not create the video decoder context.");
            }

            ThrowIfFailed(ffmpeg.avcodec_parameters_to_context(codecContext, videoStream->codecpar), "Could not initialize the video decoder.");
            ThrowIfFailed(ffmpeg.avcodec_open2(codecContext, codec, null), "Could not open the video decoder.");

            decodedFrame = ffmpeg.av_frame_alloc();
            convertedFrame = ffmpeg.av_frame_alloc();
            packet = ffmpeg.av_packet_alloc();
            if (decodedFrame == null || convertedFrame == null || packet == null)
            {
                throw new InvalidOperationException("Could not prepare the video frame buffers.");
            }

            currentSourcePixelFormat = codecContext->pix_fmt;
        }

        private WriteableBitmap CreateFrameSource()
        {
            var width = Math.Max(Width, 1);
            var height = Math.Max(Height, 1);
            return new WriteableBitmap(width, height, 96d, 96d, PixelFormats.Bgra32, null);
        }

        private unsafe bool DecodeFrame(TimeSpan position)
        {
            ThrowIfDisposed();

            var targetPts = PositionToPts(position);
            if (ShouldSeek(targetPts))
            {
                Seek(targetPts);
            }
            else if (lastDecodedPts != long.MinValue && targetPts <= lastDecodedPts)
            {
                return false;
            }

            while (ffmpeg.av_read_frame(formatContext, packet) >= 0)
            {
                try
                {
                    if (packet->stream_index != videoStreamIndex)
                    {
                        continue;
                    }

                    ThrowIfFailed(ffmpeg.avcodec_send_packet(codecContext, packet), "Could not send the video packet to the decoder.");

                    while (true)
                    {
                        var receiveResult = ffmpeg.avcodec_receive_frame(codecContext, decodedFrame);
                        if (receiveResult == ffmpeg.AVERROR(ffmpeg.EAGAIN))
                        {
                            break;
                        }

                        if (receiveResult == ffmpeg.AVERROR_EOF)
                        {
                            endOfStream = true;
                            return false;
                        }

                        ThrowIfFailed(receiveResult, "Could not decode the video frame.");

                        var decodedPts = GetFramePts(decodedFrame);
                        if (decodedPts < targetPts)
                        {
                            lastDecodedPts = decodedPts;
                            ffmpeg.av_frame_unref(decodedFrame);
                            continue;
                        }

                        EnsureConversionResources(decodedFrame);
                        var sourceData = new byte_ptrArray4();
                        var sourceLineSize = new int_array4();
                        var destinationData = new byte_ptrArray4();
                        var destinationLineSize = new int_array4();

                        for (uint index = 0; index < 4; index++)
                        {
                            sourceData[index] = decodedFrame->data[index];
                            sourceLineSize[index] = decodedFrame->linesize[index];
                            destinationData[index] = convertedFrame->data[index];
                            destinationLineSize[index] = convertedFrame->linesize[index];
                        }

                        ffmpeg.sws_scale(
                            swsContext,
                            sourceData,
                            sourceLineSize,
                            0,
                            decodedFrame->height,
                            destinationData,
                            destinationLineSize);

                        Marshal.Copy((IntPtr)convertedFrame->data[0], managedBuffer!, 0, convertedBufferSize);
                        lastDecodedPts = decodedPts;
                        ffmpeg.av_frame_unref(decodedFrame);
                        return true;
                    }
                }
                finally
                {
                    ffmpeg.av_packet_unref(packet);
                }
            }

            endOfStream = true;
            return false;
        }

        private unsafe void EnsureConversionResources(AVFrame* sourceFrame)
        {
            var sourcePixelFormat = (AVPixelFormat)sourceFrame->format;
            if (swsContext != null
                && convertedBuffer != null
                && currentSourcePixelFormat == sourcePixelFormat
                && sourceFrame->width == Width
                && sourceFrame->height == Height)
            {
                return;
            }

            ReleaseConversionResources();

            currentSourcePixelFormat = sourcePixelFormat;
            convertedStride = sourceFrame->width * 4;
            convertedBufferSize = convertedStride * sourceFrame->height;
            managedBuffer = new byte[convertedBufferSize];
            convertedBuffer = (byte*)ffmpeg.av_malloc((ulong)convertedBufferSize);
            if (convertedBuffer == null)
            {
                throw new InvalidOperationException("Could not allocate the alpha frame buffer.");
            }

            convertedFrame->data[0] = convertedBuffer;
            convertedFrame->linesize[0] = convertedStride;

            for (uint index = 1; index < 8; index++)
            {
                convertedFrame->data[index] = null;
                convertedFrame->linesize[index] = 0;
            }

            swsContext = ffmpeg.sws_getContext(
                sourceFrame->width,
                sourceFrame->height,
                sourcePixelFormat,
                sourceFrame->width,
                sourceFrame->height,
                AVPixelFormat.AV_PIX_FMT_BGRA,
                ffmpeg.SWS_BILINEAR,
                null,
                null,
                null);

            if (swsContext == null)
            {
                throw new InvalidOperationException("Could not initialize the alpha frame converter.");
            }
        }

        private unsafe void Seek(long targetPts)
        {
            var seekTarget = Math.Max(targetPts, 0L);
            ThrowIfFailed(ffmpeg.av_seek_frame(formatContext, videoStreamIndex, seekTarget, ffmpeg.AVSEEK_FLAG_BACKWARD), "Failed to seek the alpha frame.");
            ffmpeg.avcodec_flush_buffers(codecContext);
            ffmpeg.av_frame_unref(decodedFrame);
            ffmpeg.av_packet_unref(packet);
            lastDecodedPts = long.MinValue;
            endOfStream = false;
        }

        private bool ShouldSeek(long targetPts)
        {
            if (endOfStream)
            {
                return true;
            }

            if (lastDecodedPts == long.MinValue)
            {
                return true;
            }

            if (targetPts < lastDecodedPts)
            {
                return true;
            }

            return PtsToSeconds(targetPts - lastDecodedPts) > seekThresholdSeconds;
        }

        private unsafe long PositionToPts(TimeSpan position)
        {
            var clampedSeconds = Math.Max(position.TotalSeconds, 0d);
            var timeBaseSeconds = ffmpeg.av_q2d(timeBase);
            return timeBaseSeconds <= 0d
                ? 0L
                : (long)Math.Round(clampedSeconds / timeBaseSeconds, MidpointRounding.AwayFromZero);
        }

        private unsafe double PtsToSeconds(long pts)
        {
            return pts <= 0L
                ? 0d
                : pts * ffmpeg.av_q2d(timeBase);
        }

        private static unsafe long GetFramePts(AVFrame* frame)
        {
            if (frame->best_effort_timestamp != ffmpeg.AV_NOPTS_VALUE)
            {
                return frame->best_effort_timestamp;
            }

            if (frame->pts != ffmpeg.AV_NOPTS_VALUE)
            {
                return frame->pts;
            }

            return 0L;
        }

        private unsafe void ReleaseConversionResources()
        {
            if (swsContext != null)
            {
                ffmpeg.sws_freeContext(swsContext);
                swsContext = null;
            }

            if (convertedBuffer != null)
            {
                ffmpeg.av_free(convertedBuffer);
                convertedBuffer = null;
            }

            managedBuffer = null;
            convertedBufferSize = 0;
            convertedStride = 0;
        }

        private void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
        }

        private static unsafe double GetSeekThresholdSeconds(AVStream* stream)
        {
            var frameRate = GetFrameRate(stream);
            if (frameRate <= 0d)
            {
                return 0.5d;
            }

            return Math.Max(1d / frameRate * 3d, 0.15d);
        }

        private static unsafe double GetFrameRate(AVStream* stream)
        {
            var frameRate = ffmpeg.av_q2d(stream->avg_frame_rate);
            if (frameRate > 0d)
            {
                return frameRate;
            }

            frameRate = ffmpeg.av_q2d(stream->r_frame_rate);
            return frameRate > 0d ? frameRate : 0d;
        }

        private static unsafe bool PixelFormatHasAlpha(AVPixelFormat pixelFormat)
        {
            if (pixelFormat == AVPixelFormat.AV_PIX_FMT_NONE)
            {
                return false;
            }

            var descriptor = ffmpeg.av_pix_fmt_desc_get(pixelFormat);
            return descriptor != null && (descriptor->flags & ffmpeg.AV_PIX_FMT_FLAG_ALPHA) != 0;
        }

        private static unsafe void ThrowIfFailed(int errorCode, string message)
        {
            if (errorCode >= 0)
            {
                return;
            }

            throw new InvalidOperationException($"{message} {GetErrorText(errorCode)}");
        }

        private static unsafe string GetErrorText(int errorCode)
        {
            const int BufferSize = 1024;
            var buffer = stackalloc byte[BufferSize];
            ffmpeg.av_strerror(errorCode, buffer, (ulong)BufferSize);

            var length = 0;
            while (length < BufferSize && buffer[length] != 0)
            {
                length++;
            }

            return Encoding.UTF8.GetString(buffer, length);
        }
    }
}
