using DataPipeline.Core.Entities;
using DataPipeline.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace DataPipeline.Infrastructure.Importing;

public enum SaveResult
{
    Saved,

    /// <summary>An earlier row of the same import has this order and product.</summary>
    RepeatedInFile,

    /// <summary>A different import already saved this order and product.</summary>
    AlreadyImported
}

public class SalesRecordWriter(AppDbContext db)
{
    private sealed record SaleKey(string OrderNumber, string ProductSku);

    /// <summary>
    /// Saves the records that are not stored yet. The database's unique index finds the duplicates,
    /// so nothing about earlier rows has to be kept in memory.
    /// </summary>
    /// <returns>One result per record, in the same order.</returns>
    public async Task<SaveResult[]> SaveAsync(
        Guid jobId, IReadOnlyList<SalesRecord> records, CancellationToken cancellationToken)
    {
        if (records.Count == 0)
            return [];

        var orders = records.Select(r => r.OrderNumber).ToArray();
        var skus = records.Select(r => r.ProductSku).ToArray();
        var names = records.Select(r => r.ProductName).ToArray();
        var quantities = records.Select(r => r.Quantity).ToArray();
        var prices = records.Select(r => r.UnitPrice).ToArray();
        var dates = records.Select(r => r.SaleDate).ToArray();
        var emails = records.Select(r => r.CustomerEmail).ToArray();

        var inserted = (await db.Database.SqlQuery<SaleKey>($"""
            INSERT INTO "Records"
                ("ImportJobId", "OrderNumber", "ProductSku", "ProductName", "Quantity", "UnitPrice", "SaleDate", "CustomerEmail")
            SELECT {jobId}, * FROM unnest(
                {orders}::text[], {skus}::text[], {names}::text[], {quantities}::integer[],
                {prices}::numeric[], {dates}::date[], {emails}::text[])
            ON CONFLICT ("OrderNumber", "ProductSku") DO NOTHING
            RETURNING "OrderNumber", "ProductSku"
            """).ToListAsync(cancellationToken)).ToHashSet();

        var fromThisImport = new HashSet<SaleKey>();
        if (inserted.Count < records.Count)
        {
            fromThisImport = (await db.Database.SqlQuery<SaleKey>($"""
                SELECT r."OrderNumber", r."ProductSku"
                FROM "Records" r
                JOIN (SELECT DISTINCT * FROM unnest({orders}::text[], {skus}::text[]) AS k(o, s)) keys
                    ON r."OrderNumber" = keys.o AND r."ProductSku" = keys.s
                WHERE r."ImportJobId" = {jobId}
                """).ToListAsync(cancellationToken)).ToHashSet();
        }

        // Removing the key means only its first row counts as saved.
        return records
            .Select(r => new SaleKey(r.OrderNumber, r.ProductSku))
            .Select(key => inserted.Remove(key) ? SaveResult.Saved
                : fromThisImport.Contains(key) ? SaveResult.RepeatedInFile
                : SaveResult.AlreadyImported)
            .ToArray();
    }
}
