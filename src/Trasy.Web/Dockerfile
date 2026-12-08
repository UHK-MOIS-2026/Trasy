# Production Blazor WebAssembly + same-origin Caddy reverse proxy.
# Build context is the repository root; the runtime needs no .NET SDK.
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /src
COPY src/Trasy.Web/Trasy.Web.csproj src/Trasy.Web/
RUN dotnet restore src/Trasy.Web/Trasy.Web.csproj
COPY src/Trasy.Web/ src/Trasy.Web/
RUN dotnet publish src/Trasy.Web/Trasy.Web.csproj -c Release -o /out --no-restore

FROM caddy:2-alpine
COPY deploy/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /out/wwwroot /srv
# The base configuration is same-origin even if a client starts without loading
# the environment-specific Blazor configuration. No localhost API URL is baked in.
COPY src/Trasy.Web/wwwroot/appsettings.Production.json /srv/appsettings.json
ENV SITE_ADDRESS=:80
EXPOSE 80 443
