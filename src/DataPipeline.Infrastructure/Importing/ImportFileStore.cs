using Microsoft.Extensions.Options;

namespace DataPipeline.Infrastructure.Importing;

/// <summary>Keeps uploaded files on disk. Files are named by job ID, never by the user's file name.</summary>
public class ImportFileStore(IOptions<ImportOptions> options)
{
    private readonly string _folder = Path.GetFullPath(options.Value.StoragePath);

    /// <returns>The number of bytes saved.</returns>
    public async Task<long> SaveAsync(Guid jobId, Stream content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_folder);
        try
        {
            await using var file = new FileStream(PathFor(jobId), FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 81920, useAsync: true);
            await content.CopyToAsync(file, cancellationToken);
            return file.Length;
        }
        catch
        {
            Delete(jobId);
            throw;
        }
    }

    public Stream OpenRead(Guid jobId) => new FileStream(PathFor(jobId), FileMode.Open, FileAccess.Read,
        FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);

    public void Delete(Guid jobId)
    {
        if (File.Exists(PathFor(jobId)))
            File.Delete(PathFor(jobId));
    }

    private string PathFor(Guid jobId) => Path.Combine(_folder, $"{jobId}.csv");
}
