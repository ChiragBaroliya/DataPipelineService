# Data Pipeline Service

[![CI](https://github.com/ChiragBaroliya/DataPipelineService/actions/workflows/ci.yml/badge.svg)](https://github.com/ChiragBaroliya/DataPipelineService/actions/workflows/ci.yml)

A Web API that imports large CSV files of sales records into PostgreSQL. Upload a file, get a job ID back at once, and follow the import while it runs in the background.

- **Flat memory use:** rows are read one at a time and saved 1,000 at a time. A million rows need about as much memory as 100,000.
- **Bad rows don't stop an import:** each one is reported with its row number and reasons.
- **No duplicates:** importing the same file twice adds nothing.
- **Recovers by itself:** an import continues after a database outage or an API restart, without losing or repeating rows.

Built with .NET 10, ASP.NET Core, EF Core, PostgreSQL, Polly, CsvHelper and xUnit.

## Quick start with Docker

You need Docker, and the .NET 10 SDK to make a sample file.

1. Copy `.env.example` to `.env` and set `POSTGRES_PASSWORD`, using only letters and digits.
2. Start the API and database:

   ```
   docker compose up --build --detach --wait
   ```

3. Check <http://localhost:8080/health>, then [import a file](#import-a-file) using port **8080**.

## Run without Docker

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

3. Start the API:

   ```
   dotnet run --project src/DataPipeline.Api --launch-profile http
   ```

4. Check <http://localhost:5297/health>.

## Import a file

These examples use port 5297. With Docker, use 8080. On macOS or Linux, use `curl` instead of `curl.exe`.

Make a sample file with 10,000 rows, 5% of them bad, and upload it:

```
dotnet run --project tools/DataPipeline.SampleData -- sample-data/sales.csv 10000 5
curl.exe -F "file=@sample-data/sales.csv" http://localhost:5297/api/imports
```

The response contains the job's `id`. Use it to follow the import and see the bad rows:

```
curl.exe http://localhost:5297/api/imports/<id>
curl.exe http://localhost:5297/api/imports/<id>/errors
```

```json
{ "rowNumber": 45, "reason": "UnitPrice must be a number", "rawData": "ORD-000000044,SKU-001,Keyboard,3,abc,2025-03-01,customer4886@example.com" }
```

### File format

The first row must name these columns, in any order.

| Column | Rules |
|---|---|
| `OrderNumber` | Required, up to 50 characters |
| `ProductSku` | Required, up to 50 characters |
| `ProductName` | Required, up to 200 characters |
| `Quantity` | Whole number above 0 |
| `UnitPrice` | 0 or more, at most 2 decimal places |
| `SaleDate` | Date like `2026-01-31` |
| `CustomerEmail` | Valid email address, or blank |

### Repeated sales

`OrderNumber` and `ProductSku` together identify a sale.

- **Repeated within one file:** the first is saved, and later ones are reported as errors (`failedRows`).
- **Saved by an earlier import:** the row is skipped and counted in `skippedRows`.

## API

| Method | Endpoint | Purpose |
|---|---|---|
| POST | `/api/imports` | Upload a CSV file. Returns `202 Accepted` with the job |
| GET | `/api/imports` | List jobs, newest first |
| GET | `/api/imports/{id}` | Status and row counts, updated after every batch |
| GET | `/api/imports/{id}/errors` | Rows that could not be imported |
| POST | `/api/imports/{id}/cancel` | Stop a waiting or running job. Returns `409` if it has finished |
| GET | `/health` | Whether the API can reach the database |

The two lists take `page` and `pageSize` (up to 200). In Development, the OpenAPI description is at `/openapi/v1.json`.

A job is `Pending`, `Running`, `Completed`, `Failed` or `Cancelled`. A job with bad rows still ends as `Completed`. It becomes `Failed` only if the file cannot be read, for example when a column is missing, or after an unexpected error.

A cancelled job keeps the rows it has already saved. Upload the file again to import the rest.

## Design

```mermaid
flowchart LR
    client([Client])
    subgraph api [API process]
        endpoints[Import endpoints]
        worker[Background worker]
        reader[CSV reader<br/>one row at a time]
        validator[Validator]
        writer[Batch writer<br/>1,000 rows, with retries]
    end
    files[(Uploaded files)]
    subgraph db [PostgreSQL]
        jobs[(ImportJobs)]
        records[(Records)]
        errors[(ImportErrors)]
    end

    client -->|upload, status, cancel| endpoints
    endpoints -->|store file| files
    endpoints -->|add or cancel job| jobs
    jobs -->|next job| worker
    worker --> reader
    files --> reader
    reader --> validator --> writer
    writer -->|good rows| records
    writer -->|bad rows| errors
    writer -->|row counts| jobs
```

- **The `ImportJobs` table is the queue**, so waiting jobs survive a restart. Jobs run one at a time, oldest first.
- **Each batch is one transaction** that saves the good rows, bad rows and job counts together. The counts therefore say exactly where to continue after an interruption.
- **Each batch locks its job's row** and reads it again. A retry can see whether the previous attempt was really saved, and a cancel can never overlap with saving.
- **A unique index finds duplicates**, so earlier rows never have to be kept in memory.
- **Files go straight from the request to disk**, and are deleted when the import ends.

### Limits

- Run only one copy of the API against a database. The worker assumes that any `Running` job is its own.
- There is no login yet, so do not expose the API to the internet.

## Settings

Set these in `appsettings.json` or as environment variables, such as `Imports__BatchSize`.

| Setting | Default | Purpose |
|---|---|---|
| `ConnectionStrings:Database` | none | PostgreSQL connection. Keep it out of the code |
| `Database:MigrateOnStartup` | `false` | Creates or updates the tables at startup. On in Development and Docker Compose |
| `Imports:StoragePath` | `uploads` | Holds each file until its import ends |
| `Imports:MaxUploadBytes` | 1 GB | Largest allowed upload |
| `Imports:BatchSize` | 1000 | Rows saved at a time |
| `Imports:MaxRetries` | 6 | Retries after a temporary database problem |
| `Imports:RetryDelay` | `00:00:01` | First wait. It doubles each time, up to 15 seconds |

If the database is still unavailable after the last retry, the job stays `Running` and continues once the database is back.

## Tests

`dotnet test` runs 37 unit tests and 30 integration tests. The integration tests run the real API against the `datapipeline_test` database, which they empty first. They cover crash recovery, lost connections and cancelling.

Every push also builds the Docker image on GitHub Actions and imports a file with it.

### Large file results

Measured on a laptop with an Intel Core i5-6300U and 16 GB of memory, running PostgreSQL 18 on the same machine. The API was a Release build, started fresh for each file size. About 5% of the rows were bad.

| Import | Time | Saved | Failed | Skipped | API peak memory |
|---|---|---|---|---|---|
| 100,000 rows (7.5 MB) | 19 s | 94,920 | 5,080 | 0 | 160 MB |
| 1,000,000 rows (75 MB) | 91 s | 949,998 | 50,002 | 0 | 179 MB |
| The same 1,000,000 rows again | 45 s | 0 | 50,002 | 949,998 | 179 MB |

Ten times more rows used 12% more memory.

## Project layout

| Folder | Contents |
|---|---|
| `src/DataPipeline.Api` | Endpoints and startup |
| `src/DataPipeline.Core` | Entities and job status rules |
| `src/DataPipeline.Infrastructure` | Database, CSV reading, validation and background worker |
| `tests` | Unit and integration tests |
| `tools/DataPipeline.SampleData` | Sample file generator |

## License

This project is licensed under the [MIT License](LICENSE).
