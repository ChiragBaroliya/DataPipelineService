# Data Pipeline Service

Imports sales records from CSV files into PostgreSQL. Built with .NET 10, ASP.NET Core and EF Core.

**Status:** Phase 5 of 6. Imports retry temporary database problems and can be cancelled. The 1-million-row test and Docker packaging come in Phase 6.

## Setup

You need the .NET 10 SDK and PostgreSQL.

1. Create a login and two databases, as a PostgreSQL admin:

   ```sql
   CREATE ROLE datapipeline LOGIN PASSWORD '<your password>';
   CREATE DATABASE datapipeline OWNER datapipeline;
   CREATE DATABASE datapipeline_test OWNER datapipeline;
   ```

2. Save the connection strings outside the project:

   ```
   dotnet user-secrets set "ConnectionStrings:Database" "Host=localhost;Port=5432;Database=datapipeline;Username=datapipeline;Password=<your password>" --project src/DataPipeline.Api
   dotnet user-secrets set "ConnectionStrings:TestDatabase" "Host=localhost;Port=5432;Database=datapipeline_test;Username=datapipeline;Password=<your password>" --project src/DataPipeline.Api
   ```

3. Start the API: `dotnet run --project src/DataPipeline.Api --launch-profile http`

In Development, the API creates the tables on startup. Check it at <http://localhost:5297/health>.

### PostgreSQL in Docker (optional)

Copy `.env.example` to `.env`, set `POSTGRES_PASSWORD`, and run `docker compose up -d --wait`. This creates the `datapipeline` login and database on port **5433**. Create `datapipeline_test` yourself, and use port 5433 in both connection strings.

## Import a file

Make a sample file with 10,000 rows, then upload it:

```
dotnet run --project tools/DataPipeline.SampleData -- sample-data/sales.csv 10000
curl.exe -F "file=@sample-data/sales.csv" http://localhost:5297/api/imports
```

On macOS or Linux, use `curl`. Add a third number to the first command to make that percentage of rows bad.

The file needs these columns, in any order: `OrderNumber`, `ProductSku`, `ProductName`, `Quantity`, `UnitPrice`, `SaleDate` (like `2026-01-31`) and `CustomerEmail` (may be blank).

| Setting | Default | Purpose |
|---|---|---|
| `Imports:StoragePath` | `uploads` | Holds each file until its import ends |
| `Imports:MaxUploadBytes` | 1 GB | Largest allowed request |
| `Imports:BatchSize` | 1000 | Rows saved at a time |
| `Imports:MaxRetries` | 6 | Retries after a temporary database problem |
| `Imports:RetryDelay` | `00:00:01` | First wait; it doubles each time, up to 15 seconds |

The upload returns `202 Accepted` with a job ID straight away, and the import runs in the background. Follow it with:

| Endpoint | Purpose |
|---|---|
| `GET /api/imports` | All jobs, newest first (`page`, `pageSize`) |
| `GET /api/imports/{id}` | Status and row counts, updated after every batch |
| `GET /api/imports/{id}/errors` | Rows that could not be imported (`page`, `pageSize`) |
| `POST /api/imports/{id}/cancel` | Stops a waiting or running job; `409` if it has already finished |

While a job runs, `totalRows` is the number of rows read so far.

Jobs run one at a time, oldest first. If the API stops during an import, the job continues from its last saved batch when the API starts again. Run only one copy of the API against a database.

A cancelled job keeps the rows it has already saved. Upload the file again to import the rest; saved rows are skipped.

If the database is briefly unavailable, the import tries again with growing waits. After the last retry the job stays `Running`, and it continues once the database is back. Rows are not lost or counted twice.

### Bad and repeated rows

A bad row does not stop the import. See the bad rows, with their row number, reasons and original text:

```
curl.exe "http://localhost:5297/api/imports/<job id>/errors?page=1&pageSize=50"
```

`pageSize` can be up to 200. Row numbers count the header as row 1.

A sale is identified by `OrderNumber` and `ProductSku` together:

- Repeated within one file: the first row is saved and later ones are reported as errors (`failedRows`).
- Already saved by an earlier import: the row is skipped and counted in `skippedRows`, so importing a file again adds nothing.

The whole job fails only if the file cannot be read, for example when a column is missing.

## Tests

`dotnet test` runs everything. Integration tests use the `datapipeline_test` database.
