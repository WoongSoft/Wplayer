using System.Threading;
using System.Threading.Tasks;

namespace ID660
{
    public interface IVideoExportService
    {
        Task ExportAsync(string inputPath, string outputPath, VideoExportOptions options, CancellationToken cancellationToken = default);
    }
}
