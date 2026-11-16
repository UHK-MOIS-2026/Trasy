# Optional one-shot production POI import; no downloads or imports run during normal startup.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
COPY src/Trasy.Api/Trasy.Api.csproj src/Trasy.Api/
COPY tools/Trasy.OsmImport/Trasy.OsmImport.csproj tools/Trasy.OsmImport/
RUN dotnet restore tools/Trasy.OsmImport/Trasy.OsmImport.csproj
COPY src/Trasy.Api/ src/Trasy.Api/
COPY tools/Trasy.OsmImport/ tools/Trasy.OsmImport/
RUN dotnet publish tools/Trasy.OsmImport/Trasy.OsmImport.csproj -c Release -o /app --no-restore

# The importer references the API project and requires the ASP.NET Core shared framework.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Trasy.OsmImport.dll"]
