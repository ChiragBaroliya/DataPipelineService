namespace DataPipeline.Infrastructure.Importing;

public class ImportOptions
{
    public const string Section = "Imports";

    /// <summary>Where uploads wait until they are imported.</summary>
    public string StoragePath { get; set; } = "uploads";

    public long MaxUploadBytes { get; set; } = 1024L * 1024 * 1024;
    public int BatchSize { get; set; } = 1000;

    /// <summary>How often to try again when the database is temporarily unavailable.</summary>
    public int MaxRetries { get; set; } = 6;

    /// <summary>Wait before the first retry. It doubles each time, up to 15 seconds.</summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);
}
