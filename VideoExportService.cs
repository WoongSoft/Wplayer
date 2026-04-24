using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace ID660
{
    public sealed class VideoExportService : IVideoExportService
    {
        public async Task ExportAsync(string inputPath, string outputPath, VideoExportOptions options, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
            {
                throw new FileNotFoundException("The source video could not be found.", inputPath);
            }

            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new InvalidOperationException("The output path is empty.");
            }

            options ??= new VideoExportOptions();

            var normalizedInputPath = Path.GetFullPath(inputPath);
            var normalizedOutputPath = Path.GetFullPath(Path.ChangeExtension(outputPath, options.ContainerExtension));
            if (string.Equals(normalizedInputPath, normalizedOutputPath, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Select an output path different from the source file.");
            }

            if ((options.Width.HasValue && !options.Height.HasValue) || (!options.Width.HasValue && options.Height.HasValue))
            {
                throw new InvalidOperationException("Both width and height are required for the output resolution.");
            }

            if (options.Width.HasValue && options.Width.Value <= 0 || options.Height.HasValue && options.Height.Value <= 0)
            {
                throw new InvalidOperationException("The output resolution must be greater than 0.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(normalizedOutputPath) ?? AppContext.BaseDirectory);

            var ffmpegPath = FfmpegAutoGenBootstrapper.GetExecutablePath("ffmpeg.exe");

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

            process.StartInfo.ArgumentList.Add("-y");
            process.StartInfo.ArgumentList.Add("-i");
            process.StartInfo.ArgumentList.Add(normalizedInputPath);

            if (options.Width.HasValue && options.Height.HasValue)
            {
                process.StartInfo.ArgumentList.Add("-vf");
                process.StartInfo.ArgumentList.Add($"scale={options.Width.Value}:{options.Height.Value}:flags=lanczos");
            }

            process.StartInfo.ArgumentList.Add("-c:v");
            process.StartInfo.ArgumentList.Add(options.VideoCodec);
            process.StartInfo.ArgumentList.Add("-pix_fmt");
            process.StartInfo.ArgumentList.Add(options.PixelFormat);
            process.StartInfo.ArgumentList.Add("-preset");
            process.StartInfo.ArgumentList.Add(options.Preset);
            process.StartInfo.ArgumentList.Add("-crf");
            process.StartInfo.ArgumentList.Add(options.Crf.ToString());

            if (options.IncludeAudio)
            {
                process.StartInfo.ArgumentList.Add("-c:a");
                process.StartInfo.ArgumentList.Add("aac");
            }
            else
            {
                process.StartInfo.ArgumentList.Add("-an");
            }

            process.StartInfo.ArgumentList.Add(normalizedOutputPath);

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

            if (process.ExitCode != 0)
            {
                var message = string.IsNullOrWhiteSpace(errorText)
                    ? outputText
                    : errorText;

                throw new InvalidOperationException(string.IsNullOrWhiteSpace(message)
                    ? "Video export failed."
                    : message.Trim());
            }
        }
    }
}
