namespace DataPipeline.Infrastructure.Importing;

/// <summary>The file cannot be imported. The message is safe to show to the user.</summary>
public class InvalidImportException(string message) : Exception(message);
