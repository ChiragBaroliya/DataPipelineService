# Data Pipeline Service

Imports sales records from CSV files into PostgreSQL. Built with .NET 10, ASP.NET Core and EF Core.

**Status:** Phase 2 of 6. CSV files can be uploaded and saved. Imports still run inside the request, and the first bad or repeated row stops the job. Row-by-row error reports come in Phase 3 and background processing in Phase 4.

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

## Tests

`dotnet test` runs everything. Integration tests use the `datapipeline_test` database.
