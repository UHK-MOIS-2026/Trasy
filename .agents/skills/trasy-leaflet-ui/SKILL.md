---
name: trasy-leaflet-ui
description: Implementuj nebo oprav Blazor a Leaflet UI projektu Trasy podle existujícího OpenAPI. Použij pro mapu, výběr trasy, stav průvodce a napojení FE na API; chybějící backendový kontrakt předej backendu.
---

# Blazor a Leaflet Trasy

Přečti [pravidla FE](../../../AGENTS.md) a [rychlý start](../../../README.md#6-pro-frontend-tým-rychlý-start). Tvary requestů a odpovědí ber z [OpenAPI](../../../docs/openapi.json). Aplikační úpravy patří do `src/Trasy.Web`.

- Urči dotčený krok průvodce a očekávané chování při načítání, úspěchu a chybě. Pokud kontrakt potřebná data neposkytuje, předej přesný požadavek hlavnímu agentovi pro backend; nevymýšlej endpoint ani náhradní data jako hotovou funkci.
- Před změnou stavu prohlédni `Services/PlanState.cs` a příslušnou stránku. U mapy navazuj na `Components/LeafletMap.razor`, `Services/MapScenes.cs` a `wwwroot/js/map.js`; nevytvářej druhý životní cyklus mapy.
- Zachovej převod GeoJSON `[lon, lat]` na Leaflet `[lat, lon]`, viditelnou atribuci OSM, reakci na změnu výběru a uvolnění mapy i JS/.NET referencí při opuštění stránky. Ověř i návrat na stránku a opakované vykreslení, pokud se změna týká mapy.
- Při práci s přihlášením navazuj na `CookieHandler` a cookie login z README 6.4. Zobraz srozumitelně neautorizovaný stav a chybu API.
- Sestav `src/Trasy.Web/Trasy.Web.csproj` vybraným SDK 10.0.404. V dostupném prohlížeči projdi změněný scénář, včetně relevantního chybového stavu; samotný build neověří JS interop ani kliknutí do mapy. Nedostupnost prohlížeče uveď jako omezení.

Předej upravené soubory, skutečné kroky a výsledky ověření a podklady pro README. Test nového scénáře navrhni tam, kde zachytí regresi; nevytvářej automatizaci kontrolující jen text implementace.
