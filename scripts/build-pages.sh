#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
output="$root/build/pages"

"${DOTNET_BIN:-dotnet}" publish "$root/src/Trasy.Web/Trasy.Web.csproj" -c Release -o "$output"
# Pages Functions route API requests on the browser's own origin.
cp "$root/src/Trasy.Web/wwwroot/appsettings.Production.json" "$output/wwwroot/appsettings.json"
printf 'Cloudflare Pages output: %s\n' "$output/wwwroot"
