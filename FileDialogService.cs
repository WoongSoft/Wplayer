using Microsoft.Win32;
using System.IO;

namespace ID660
{
    public sealed class FileDialogService : IFileDialogService
    {
        private const string VideoFilter = "All Files|*.*|Video Files|*.mp4;*.mov;*.mkv;*.avi;*.wmv;*.m4v;*.webm;*.flv;*.ts;*.m2ts";
        private const string SaveVideoFilter = "MP4 Video|*.mp4|MOV Video|*.mov|MKV Video|*.mkv|All Files|*.*";

        public string? OpenVideoFile()
        {
            var dialog = new OpenFileDialog
            {
                Filter = VideoFilter,
                CheckFileExists = true,
                Multiselect = false,
                Title = "Load Video"
            };

            return dialog.ShowDialog() == true
                ? dialog.FileName
                : null;
        }

        public string? SaveVideoFile(string suggestedPath)
        {
            var initialDirectory = Path.GetDirectoryName(suggestedPath);
            var defaultExtension = GetDefaultVideoExtension(suggestedPath);
            var dialog = new SaveFileDialog
            {
                Filter = SaveVideoFilter,
                AddExtension = true,
                DefaultExt = defaultExtension,
                FilterIndex = GetVideoFilterIndex(defaultExtension),
                FileName = Path.GetFileName(suggestedPath),
                Title = "Save Video",
                OverwritePrompt = true
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            {
                dialog.InitialDirectory = initialDirectory;
            }

            return dialog.ShowDialog() == true
                ? dialog.FileName
                : null;
        }

        private static string GetDefaultVideoExtension(string suggestedPath)
        {
            return Path.GetExtension(suggestedPath)?.ToLowerInvariant() switch
            {
                ".mov" => ".mov",
                ".mkv" => ".mkv",
                _ => ".mp4"
            };
        }

        private static int GetVideoFilterIndex(string extension)
        {
            return extension switch
            {
                ".mov" => 2,
                ".mkv" => 3,
                _ => 1
            };
        }
    }
}
