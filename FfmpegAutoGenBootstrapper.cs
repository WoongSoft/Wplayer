using System;
using System.IO;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;

namespace ID660
{
    public static class FfmpegAutoGenBootstrapper
    {
        public const string FfmpegFolderName = "ffmpeg-7.1.1-full_build-shared";

        private static bool initialized;
        private static readonly object SyncRoot = new();

        public static string EnsureInitialized()
        {
            EnsurePathConfigured();

            try
            {
                return GetVersion();
            }
            catch (NotSupportedException)
            {
                return string.Empty;
            }
            catch (DllNotFoundException)
            {
                return string.Empty;
            }
            catch (EntryPointNotFoundException)
            {
                return string.Empty;
            }
            catch (BadImageFormatException)
            {
                return string.Empty;
            }
        }

        public static string GetExecutablePath(string executableName)
        {
            var ffmpegBinPath = EnsurePathConfigured();
            var fullPath = Path.Combine(ffmpegBinPath, executableName);
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException($"FFmpeg executable was not found: {fullPath}", fullPath);
            }

            return fullPath;
        }

        private static string EnsurePathConfigured()
        {
            lock (SyncRoot)
            {
                var ffmpegBinPath = ResolveFfmpegBinPath();

                if (initialized)
                {
                    return ffmpegBinPath;
                }

                if (!Directory.Exists(ffmpegBinPath))
                {
                    throw new DirectoryNotFoundException($"FFmpeg binary directory was not found: {ffmpegBinPath}");
                }

                SetDllDirectory(ffmpegBinPath);
                var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                if (!currentPath.Contains(ffmpegBinPath, StringComparison.OrdinalIgnoreCase))
                {
                    Environment.SetEnvironmentVariable("PATH", ffmpegBinPath + Path.PathSeparator + currentPath);
                }

                initialized = true;
                return ffmpegBinPath;
            }
        }

        private static string ResolveFfmpegBinPath()
        {
            var executableDirectory = AppContext.BaseDirectory;
            var targetRootDirectory = Path.GetFullPath(Path.Combine(executableDirectory, "..", "..", ".."));
            var ffmpegRootDirectory = Path.Combine(targetRootDirectory, FfmpegFolderName);
            var binDirectory = Path.Combine(ffmpegRootDirectory, "bin");

            if (Directory.Exists(binDirectory))
            {
                return binDirectory;
            }

            return ffmpegRootDirectory;
        }

        private static string GetVersion()
        {
            return ffmpeg.av_version_info();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);
    }
}
