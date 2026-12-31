# Data Pipeline Service

Imports sales records from CSV files into PostgreSQL. Built with .NET 10, ASP.NET Core and EF Core.

**Status:** Phase 1 of 6 (project setup and database). CSV upload comes next.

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

## Tests

`dotnet test` runs everything. Integration tests use the `datapipeline_test` database.
