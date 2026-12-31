using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Importing;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace DataPipeline.Api.Imports;

public static class ImportEndpoints
{
    private const int MaxPageSize = 200;

    public static void MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        var imports = app.MapGroup("/api/imports").WithTags("Imports");

        imports.MapPost("/", UploadAsync)
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<ImportJobResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);

        imports.MapGet("/{id:guid}/errors", GetErrorsAsync)
            .Produces<ImportErrorsPage>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> UploadAsync(
        HttpRequest request, AppDbContext db, ImportFileStore files, ImportProcessor processor,
        CancellationToken cancellationToken)
    {
        ImportJob job;
        try
        {
            // Read the request directly: IFormFile would write a second copy to the temp folder first.
            var (fileName, content) = await FindFileAsync(request, cancellationToken);
            if (fileName is null || content is null)
                return BadRequest("Send one CSV file as multipart/form-data.");
            if (!fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Only .csv files are accepted.");
            if (fileName.Length > 255)
                return BadRequest("The file name is too long.");

            job = new ImportJob { FileName = fileName };
            if (await files.SaveAsync(job.Id, content, cancellationToken) == 0)
            {
                files.Delete(job.Id);
                return BadRequest("The file is empty.");
            }
        }
        catch (BadHttpRequestException exception)
        {
            return Results.Problem(exception.Message, statusCode: exception.StatusCode);
        }
        catch (Exception exception) when (exception is InvalidDataException || IsCutOff(exception))
        {
            return BadRequest("The upload is incomplete or malformed.");
        }

        try
        {
            db.ImportJobs.Add(job);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            files.Delete(job.Id);
            throw;
        }

        // The upload is safely stored, so finish the import even if the client disconnects.
        job = await processor.RunAsync(job.Id, CancellationToken.None);
        return Results.Ok(ImportJobResponse.From(job));
    }

    private static async Task<IResult> GetErrorsAsync(
        Guid id, AppDbContext db, CancellationToken cancellationToken, int page = 1, int pageSize = 50)
    {
        if (page < 1 || pageSize is < 1 or > MaxPageSize)
            return BadRequest($"page must be at least 1, and pageSize between 1 and {MaxPageSize}.");

        var offset = (page - 1L) * pageSize;
        if (offset > int.MaxValue)
            return BadRequest("page is too large.");

        if (!await db.ImportJobs.AnyAsync(j => j.Id == id, cancellationToken))
            return Results.Problem("There is no import with this ID.", statusCode: StatusCodes.Status404NotFound);

        var errors = db.ImportErrors.Where(e => e.ImportJobId == id);
        var totalCount = await errors.LongCountAsync(cancellationToken);
        var items = await errors
            .OrderBy(e => e.RowNumber).ThenBy(e => e.Id)
            .Skip((int)offset).Take(pageSize)
            .Select(e => new ImportErrorResponse(e.RowNumber, e.Reason, e.RawData))
            .ToListAsync(cancellationToken);

        return Results.Ok(new ImportErrorsPage(items, page, pageSize, totalCount));
    }

    private static async Task<(string? FileName, Stream? Content)> FindFileAsync(
        HttpRequest request, CancellationToken cancellationToken)
    {
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType)
            || HeaderUtilities.RemoveQuotes(contentType.Boundary).Value is not { Length: > 0 } boundary)
            return default;

        var reader = new MultipartReader(boundary, request.Body);
        while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
        {
            if (section.AsFileSection() is { FileStream: { } stream } file)
                return (Path.GetFileName(file.FileName), stream);
        }

        return default;
    }

    /// <summary>
    /// A cut-off upload is a plain IOException. Disk errors, such as a full disk, are too, but they carry
    /// the operating system's error code and must stay server errors.
    /// </summary>
    private static bool IsCutOff(Exception exception) =>
        exception is IOException && exception.HResult == new IOException().HResult;

    private static IResult BadRequest(string detail) =>
        Results.Problem(detail, statusCode: StatusCodes.Status400BadRequest);
}
