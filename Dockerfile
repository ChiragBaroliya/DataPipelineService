FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

# Restore first, so package downloads are cached until a project file changes.
COPY src/DataPipeline.Api/*.csproj src/DataPipeline.Api/
COPY src/DataPipeline.Core/*.csproj src/DataPipeline.Core/
COPY src/DataPipeline.Infrastructure/*.csproj src/DataPipeline.Infrastructure/
RUN dotnet restore src/DataPipeline.Api

COPY src/ src/
RUN dotnet publish src/DataPipeline.Api --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# Uploads live in a volume, so waiting imports survive a new container.
RUN mkdir -p /data/uploads && chown -R $APP_UID /data
ENV Imports__StoragePath=/data/uploads
VOLUME /data/uploads

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "DataPipeline.Api.dll"]
