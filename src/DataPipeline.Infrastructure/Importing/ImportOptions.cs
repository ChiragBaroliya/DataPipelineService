namespace DataPipeline.Infrastructure.Importing;

public class ImportOptions
{
    public const string Section = "Imports";

    /// <summary>Where uploads wait until they are imported.</summary>
    public string StoragePath { get; set; } = "uploads";

    public long MaxUploadBytes { get; set; } = 1024L * 1024 * 1024;
    public int BatchSize { get; set; } = 1000;
}
