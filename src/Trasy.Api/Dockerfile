# Trasy API image. Build context = repository root (see compose.yaml).

FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
# Restore first so the package layer is cached until the project file changes.
COPY src/Trasy.Api/Trasy.Api.csproj src/Trasy.Api/
RUN dotnet restore src/Trasy.Api/Trasy.Api.csproj
COPY src/Trasy.Api/ src/Trasy.Api/
RUN dotnet publish src/Trasy.Api/Trasy.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15
WORKDIR /app
# Data Protection keys (auth cookies/tokens) live in a volume mounted here; the non-root user must own it.
RUN mkdir /keys && chown "$APP_UID" /keys
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/keys
EXPOSE 8080
ENTRYPOINT ["dotnet", "Trasy.Api.dll"]
