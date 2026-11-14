# Trasy (MOIS - UHK)

> **Jediný zdroj pravdy (Single Source of Truth - SSOT)**  
> Tento dokument představuje kompletní technickou dokumentaci, zadání a historii rozhodnutí projektu Trasy. Veškeré změny v kódu, architektuře nebo postupu musí být reflektovány v tomto souboru před každým commitem.

> **🖥️ Frontend tým:** začněte v [sekci 6 – Pro frontend tým](#6-pro-frontend-tým-rychlý-start). Backend spustíte dvojklikem na `start-backend.cmd` (Windows) nebo `./start-backend.sh` (macOS/Linux).

---

## 1. Zadání projektu
- **Předmět**: MOIS (Metody optimalizace informačních systémů / UHK)
- **Téma**: Trasy – pracovní název **Route Planner**
- **Podklad**: návrh z první konzultace – [trasy-prvni-konzultace.md](trasy-prvni-konzultace.md) (scénáře, diagramy, odůvodnění technologií).
- **Cíl projektu**: SPA aplikace pro plánování pěších výletů. Uživatel nezadává cíl, ale **start, požadovanou délku a případně preference** (příroda, vyhlídky, historie…). Backend vygeneruje několik okružních tras, obohatí je o zajímavá místa (POI) z OpenStreetMap a **seřadí je podle vhodnosti**. Registrovaní uživatelé si trasy ukládají, zveřejňují, přidávají do oblíbených a hodnotí. Aplikaci lze ovládat i přirozeným jazykem – LLM volá přes vlastní **MCP server** stejné use cases jako UI.
- **Funkční požadavky – MVP (1. kolo)**:
  - interaktivní mapa, generování pěších okružních tras ze startu a vzdálenosti,
  - několik alternativ s detailem (délka, odhad času, POI, případně převýšení),
  - zobrazení POI v okolí trasy.
- **Funkční požadavky – 2. kolo**:
  - registrace a přihlášení, uložení trasy (soukromá / veřejná), oblíbené trasy,
  - hodnocení veřejných tras 1–5 (jeden uživatel = jedno hodnocení trasy), vyhledávání veřejných tras v okolí,
  - AI ovládání aplikace přes MCP.
- **Mimo MVP**: export GPX / Mapy.com, pokročilá integrace počasí (Open-Meteo).
- **Nefunkční požadavky**:
  - modulární monolit (jedna ASP.NET Core aplikace), business logika sdílená REST API i MCP,
  - AI nemá přímý přístup k DB (AI → MCP → aplikační služba → repozitář → PostgreSQL),
  - externí služby za abstrakcemi (routing, POI, geocoding) – lze je vyměnit,
  - kontejnerizace (Docker / Docker Compose), CI/CD (GitHub Actions).

### Rozdělení práce
| Oblast | Zodpovědnost |
|---|---|
| Backend / DB | Martin Rohr |
| Frontend (Blazor WASM + Leaflet), Docker, AI/MCP | *(doplní tým)* |

---

## 2. Technická dokumentace

### 2.1 Architektura systému
Modulární monolit – jeden projekt `Trasy.Api`, moduly jsou složky `Modules/*` a každý se registruje vlastní dvojicí `Add*Module()` / `Map*Endpoints()` (viz ADR-006).

```text
src/Trasy.Api/
├── Program.cs                         # složení modulů, Swagger, error handling
├── Shared/                            # Geo (SRID 4326, haversine), GeoJSON DTO, chyby → ProblemDetails
├── Infrastructure/Persistence/        # AppDbContext, konfigurace entit, migrace, DemoDataSeeder
└── Modules/
    ├── Identity/                      # AppUser, /api/auth (ASP.NET Identity), /api/users/me
    ├── Places/                        # Poi, IPoiProvider (+ DatabasePoiProvider)
    │   └── Osm/                       # OsmPoiMapper (tagy → kategorie), OsmPoiExtractor, OsmPoiImporter
    ├── Community/                     # SavedRoute, Rating, Favorite, RouteService, CommunityService
    ├── Ai/                            # Ollama orchestrátor, MCP server a klient, AI plánování
    └── RoutePlanning/                 # IRouteGenerator (+ OpenRouteService…, SyntheticLoop…), RouteRanker
src/Trasy.Api/Dockerfile               # image API (build kontext = kořen repozitáře)
tools/Trasy.OsmImport/                 # konzolový import POI z OSM extraktu (.pbf) do DB
docs/openapi.json                      # API kontrakt pro frontend (generovaný, hlídaný testem)
compose.yaml                           # db (PostGIS) + api; start-backend.cmd/.ps1/.sh, stop-backend.cmd/.sh
tests/Trasy.Tests/
├── Unit/                              # Geo, generátory, ranking, mapování OSM tagů, ORS klient
└── Integration/                       # celé API a OSM import proti PostGIS v Testcontainers
```

**OSM data (ADR-015)**: do DB se **neimportuje celé OSM**, jen vyfiltrovaná POI. Extrakt ČR z Geofabriku (`czech-republic-latest.osm.pbf`, ~907 MiB) zpracuje `tools/Trasy.OsmImport` ve dvou průchodech (1. POI uzly + POI cesty a ID jejich uzlů, 2. souřadnice jen těchto uzlů → bod uvnitř plochy / prostřední vrchol). Výsledek jde přes `COPY` do dočasné tabulky a v jedné transakci: upsert podle `external_id` (`osm:node/…`, `osm:way/…`) → smazání OSM POI, která z extraktu zmizela → (volitelně) smazání demo POI → přepočet `route_pois` pro všechny uložené trasy. Import je idempotentní, pro aktualizaci stačí stáhnout čerstvý extrakt a spustit znovu. Relace (velké multipolygony) se zatím přeskakují.

| Kategorie | OSM tagy (první shoda vyhrává; bez `name` se přeskakuje, pokud není uvedeno náhradní jméno) |
|---|---|
| `viewpoint` | `tourism=viewpoint` („Vyhlídka“), `man_made=tower` + `tower:type=observation` („Rozhledna“) |
| `historic` | `historic=castle\|ruins\|fort\|manor\|archaeological_site\|city_gate\|monument\|battlefield\|tower` |
| `culture` | `tourism=museum\|gallery\|zoo\|attraction\|theme_park` |
| `nature` | `natural=peak\|cave_entrance\|rock\|stone\|spring\|saddle`, `leisure=nature_reserve\|park\|garden` |
| `water` | `waterway=waterfall` („Vodopád“), `natural=water` |
| `food` | `amenity=restaurant\|cafe\|pub\|biergarten` |

Záměrně vynecháno: boží muka / kříže, drobné pomníky, fast food – v ČR jich jsou desetitisíce a přehlušily by ranking. Jméno se bere z `name:cs`, jinak `name`; všechny tagy se ukládají do `metadata` (jsonb).

**Vrstvení**: endpoint (tenký, HTTP) → aplikační služba (`RouteService`, `CommunityService`, `RoutePlanningService`; nezávislá na HTTP, aby ji mohly volat i MCP tools) → `AppDbContext` / poskytovatelé (`IRouteGenerator`, `IPoiProvider`).  
Služby hlásí chyby výjimkami `DomainValidationException` / `NotFoundException` / `ForbiddenException`, které `AppExceptionHandler` převádí na `400` / `404` / `403` ve formátu ProblemDetails.

**Generování trasy** (`POST /api/planning/generate`):
1. `IRouteGenerator` vytvoří N okružních kandidátů: `OpenRouteServiceRouteGenerator` (ORS `round_trip` po reálných cestách, jeden request na alternativu s jiným `seed`, profil `foot-hiking`, vrací i stoupání) – použije se automaticky, je-li nastaven `Routing:OpenRouteService:ApiKey`; jinak offline `SyntheticLoopRouteGenerator` (deterministické „zvlněné kružnice“ přes start, bez reálných cest). Použitý generátor se vypíše do logu při startu.
2. Pro každého kandidáta `IPoiProvider` najde POI do **500 m** od trasy (PostGIS `ST_DWithin` nad geography).
3. `RouteRanker` spočítá skóre 0–100: **40 %** shoda délky s cílem (0 bodů při odchylce ≥ 25 %), **60 %** POI (s preferencemi se počítají jen preferované kategorie, plné skóre od 3 POI; bez preferencí jakékoli, plné od 5).
4. Kandidáti se vrátí seřazení; neukládají se – klient vybraného pošle na `POST /api/routes`.
5. Odpovědi obsahují nejvýše **50 nejbližších POI** (`pois`) a celkový počet (`poiCount`) – s daty celé ČR projde městský okruh i stovkami podniků (ADR-017).

Chyby externích služeb: nedostupný start (ORS kód 2010) → `400`; rate limit / výpadek → `503`; ostatní → `502`.

### 2.2 Použité technologie
| Vrstva | Technologie | Stav |
|---|---|---|
| Backend | ASP.NET Core 9 (Minimal APIs), C# 13 | ✅ |
| ORM | Entity Framework Core 9 + Npgsql, NetTopologySuite, snake_case konvence | ✅ |
| Databáze | PostgreSQL 17 + PostGIS 3.5 (image `postgis/postgis:17-3.5`) | ✅ |
| Auth | ASP.NET Core Identity – `MapIdentityApi`; prohlížeč: HttpOnly cookie, ostatní klienti: bearer token | ✅ |
| API dokumentace | Swagger / Swashbuckle (`/swagger`, Development nebo `Swagger:Enabled`), [docs/openapi.json](docs/openapi.json) | ✅ |
| Testy | xUnit, `WebApplicationFactory`, Testcontainers (PostGIS) | ✅ |
| Lokální prostředí | Docker Compose – `db` + `api`, startovací skripty | ✅ |
| Routing | openrouteservice (veřejné API, klíč) | ✅ (bez klíče fallback `SyntheticLoopRouteGenerator`) |
| POI | OSM extrakt ČR (Geofabrik) → vlastní importér (OsmSharp) → PostGIS | ✅ |
| Geocoding | Nominatim za `IGeocodingProvider` | ⏳ |
| Frontend | Blazor WebAssembly + **Leaflet** (OSM rastrové dlaždice) | ⏳ (jiný člen týmu) |
| AI | Ollama (`qwen3:8b`), tool calling + MCP server (C# MCP SDK) | ✅ textové plánování; navazující ovládání a ukládání ⏳ |
| Kontejnerizace API | Docker / Docker Compose (`src/Trasy.Api/Dockerfile`, služba `api`) | ✅ (produkční nasazení ⏳) |

- **Verzování**: Git (s pre-commit hookem pro kontrolu dokumentace), git záznamy anglicky (ADR-004)
- **AI Agent pravidla**: [AGENTS.md](AGENTS.md)

### 2.3 Datové struktury a modely
Všechny prostorové sloupce jsou `geography(…, 4326)` → vzdálenosti v metrech (ADR-008). Souřadnice v API: body jako `{ "lat", "lon" }`, geometrie trasy jako **GeoJSON LineString** (`[lon, lat]`, přímo použitelné v Leafletu přes `L.geoJSON()`; pozor, `L.latLng`/markery berou pořadí `[lat, lon]`).

| Tabulka | Klíčové sloupce | Poznámky |
|---|---|---|
| `asp_net_users` (+ ostatní Identity tabulky) | `id uuid`, `email`, `display_name`, `created_at` | ASP.NET Core Identity, `AppUser : IdentityUser<Guid>` |
| `routes` | `id`, `owner_id → users`, `name`, `description`, `activity_type` (`Hiking`), `distance_meters`, `duration_seconds`, `elevation_gain_meters?`, `geometry geography(LineString)`, `start_location geography(Point)`, `is_public`, `created_at`, `updated_at` | GiST indexy na `geometry` a `start_location`; index `(is_public, activity_type)` |
| `pois` | `id`, `external_id` (unique, např. `osm:node/123`, `demo:bila-vez`), `name`, `category`, `location geography(Point)`, `metadata jsonb` | kategorie: `nature`, `viewpoint`, `historic`, `culture`, `water`, `food` |
| `route_pois` | PK `(route_id, poi_id)`, `distance_from_route_meters` | plní se automaticky při uložení trasy (POI do 500 m) |
| `favorites` | PK `(user_id, route_id)`, `created_at` | M:N User–Route |
| `ratings` | PK `(user_id, route_id)`, `value`, `created_at`, `updated_at` | PK = `UNIQUE(UserId, RouteId)`; `CHECK value BETWEEN 1 AND 5` |

**Business pravidla**: soukromá trasa je viditelná jen vlastníkovi (ostatním `404`); upravit/smazat smí jen vlastník (`403`); hodnotit lze jen veřejnou cizí trasu (opakované hodnocení = změna); oblíbené jsou idempotentní a trasa zneveřejněná vlastníkem z cizích oblíbených zmizí.

### 2.4 REST API
| Metoda a cesta | Auth | Popis |
|---|---|---|
| `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh` | – | Identity API; `login?useCookies=true` nastaví cookie `trasy.auth` (prohlížeč), bez parametru vrací `accessToken` + `refreshToken` |
| `POST /api/auth/logout` | ✔ | odhlášení (smaže cookie); tělo `{}` |
| `GET /api/auth/manage/info` | ✔ | e-mail a stav potvrzení (Identity API) |
| `GET` / `PUT /api/users/me` | ✔ | profil, změna `displayName` |
| `POST /api/planning/generate` | – | `{ start: {lat, lon}, activityType, distanceKm, preferences[], alternatives }` → seřazení kandidáti s GeoJSON a POI |
| `POST /api/ai/plan` | – | `{ prompt, start: {lat, lon}, alternatives }` → `Ready` s parametry a kandidáty, nebo `NeedsClarification` s výzvou k upřesnění |
| `POST /api/routes` | ✔ | uložení trasy (typicky vybraného kandidáta) |
| `GET /api/routes/mine` | ✔ | moje trasy |
| `GET /api/routes/public?lat&lon&radiusKm&activity&minLengthKm&maxLengthKm&sort=Rating\|Distance\|Newest&take` | – | komunitní trasy se startem v okruhu |
| `GET /api/routes/{id}` | volitelně | detail (geometrie, POI, průměr hodnocení, `isFavorite`, `myRating`) |
| `PATCH /api/routes/{id}`, `DELETE /api/routes/{id}` | ✔ vlastník | přejmenování / zveřejnění / smazání |
| `PUT` / `DELETE /api/routes/{id}/rating` | ✔ | hodnocení 1–5 |
| `PUT` / `DELETE /api/routes/{id}/favorite` | ✔ | oblíbené |
| `GET /api/favorites` | ✔ | moje oblíbené |
| `GET /health` | – | health check včetně DB (používá Docker healthcheck) |

Úplný a závazný popis všech requestů a odpovědí: [docs/openapi.json](docs/openapi.json) (OpenAPI 3). Po změně API se přegeneruje příkazem `UPDATE_OPENAPI=1 dotnet test --filter OpenApiDocument`; test `OpenApiDocument_IsUpToDate` jinak selže.

**CORS**: v Development je povolen libovolný `http(s)://localhost:<port>` (`Cors:AllowAnyLocalhost`), jinak jen origins z `Cors:AllowedOrigins`; vždy s `AllowCredentials` kvůli cookie.

---

## 3. Seznam rozhodnutí (Architecture Decision Log)

Tato sekce eviduje všechna klíčová architektonická, návrhová a procesní rozhodnutí.

| ID | Datum | Rozhodnutí | Kontext a odůvodnění | Důsledky / Stav |
|---|---|---|---|---|
| **ADR-001** | 2026-09-30 | README.md jako jediný zdroj pravdy (SSOT) | Potřeba udržet veškerou dokumentaci, zadání a rozhodnutí na jednom místě bez fragmentace. | Schváleno; povinnost aktualizace před každým commitem. |
| **ADR-002** | 2026-09-30 | Striktní zákaz samostatného `git push` pro agenty | Bezpečnost a kontrola nad vzdáleným repozitářem uživatelem. | Schváleno; push je povolen výhradně na explicitní povel uživatele v [AGENTS.md](AGENTS.md). |
| **ADR-003** | 2026-09-30 | Vynucení kontroly dokumentace přes Git Pre-Commit Hook | Prevence zapomenutí aktualizace dokumentace při commitech. | Zaveden hook v `.githooks/pre-commit` kontrolovaný gitem. |
| **ADR-004** | 2026-10-29 | Git záznamy (commity, větve, PR, review) výhradně anglicky, formát Conventional Commits | Jednotná a dohledatelná historie, standard v oboru. | Pravidlo v [AGENTS.md](AGENTS.md) (sekce 2.5); README a komunikace zůstávají česky. |
| **ADR-005** | 2026-10-29 | Backend: ASP.NET Core 9 Minimal APIs + EF Core 9 + Npgsql + PostgreSQL 17/PostGIS 3.5 | Odpovídá návrhu z konzultace; .NET 9 je SDK dostupné v týmu. Minimal APIs = málo boilerplate pro demo. | Přechod na .NET 10 (LTS) je možný později jen změnou TFM a verzí balíčků. |
| **ADR-006** | 2026-10-29 | Modulární monolit jako **jeden projekt** se složkami `Modules/*` a aplikačními službami nezávislými na HTTP | Projekt na modul je pro školní rozsah zbytečná režie; služby bez HTTP závislostí půjde volat z MCP tools. | Rozdělení do projektů lze udělat později bez změny logiky. |
| **ADR-007** | 2026-10-29 | Dev databáze přes Docker Compose (jen služba `db`, host port **5433**); API běží na hostu; migrace + seed při startu řízené konfigurací | Nativní PostGIS na Windows je pracný, tým bude Docker používat. Port 5433 předchází kolizím s lokálním PostgreSQL. Připojení přes `ConnectionStrings__Default`. | Pozdější kontejnerizace API = přidat službu `api` do `compose.yaml` (viz 5.5) bez změn kódu. |
| **ADR-008** | 2026-10-29 | Všechny prostorové sloupce jako `geography(…, 4326)` (i geometrie trasy, v návrhu `geometry`) + GiST indexy | `ST_DWithin` / `ST_Distance` přímo v metrech (POI do 500 m, trasy do X km) bez transformací souřadnic. | Mírně pomalejší než `geometry`, pro rozsah projektu zanedbatelné. |
| **ADR-009** | 2026-10-29 | Autentizace přes ASP.NET Core Identity `MapIdentityApi` (vestavěné bearer tokeny místo vlastního JWT) | Hotová registrace/login/refresh bez vlastní kryptografie; návrh počítal s JWT. | Tokeny jsou neprůhledné (Data Protection). Bude-li MCP potřebovat standardní JWT, vymění se jen modul Identity. Prohlížeč používá cookie (ADR-018). |
| **ADR-010** | 2026-10-29 | Generování tras za `IRouteGenerator`, pro demo offline `SyntheticLoopRouteGenerator`; POI za `IPoiProvider` z tabulky `pois` | Demo bez API klíčů a závislosti na externích službách; ranking, POI dotazy i ukládání fungují jako s reálnými daty. | Doplněno ORS (ADR-016) a import POI z OSM (ADR-015, nahrazuje plán s Overpass). |
| **ADR-011** | 2026-10-29 | Skóre kandidáta = 40 % shoda délky + 60 % POI (preferované kategorie) | Jednoduché, vysvětlitelné, testovatelné (`RouteRanker`). | Váhy lze ladit; později lze přidat převýšení, hodnocení, počasí. |
| **ADR-012** | 2026-10-29 | snake_case názvy tabulek/sloupců (`EFCore.NamingConventions`) | Idiomatické pro PostgreSQL, pohodlné ruční SQL dotazy. | Identity tabulky se jmenují `asp_net_users` apod. |
| **ADR-013** | 2026-10-29 | Integrační testy celého API proti skutečnému PostGIS v Testcontainers | Prostorové dotazy nelze věrně testovat in-memory providerem. | Spuštění testů vyžaduje běžící Docker. |
| **ADR-014** | 2026-10-29 | Mapa ve frontendu: **Leaflet** místo MapLibre GL JS | Aplikace vykresluje jen pár linií tras a markerů POI; Leaflet je jednodušší, menší, s bohatými pluginy (clustering, výškový profil, GPX) a snadným JS interopem z Blazoru. MapLibre (vektorové dlaždice, WebGL, 3D) nepotřebujeme. | Backend beze změny (GeoJSON). Dlaždice `tile.openstreetmap.org` jen pro vývoj/demo (usage policy, povinná atribuce „© OpenStreetMap contributors“); při reálném provozu přepnout na poskytovatele s free tierem (Mapy.com, Thunderforest, MapTiler) – změna URL. |
| **ADR-015** | 2026-10-29 | Data postavená na OSM: do PostGIS se importují jen **vyfiltrovaná POI celé ČR** vlastním .NET importérem (OsmSharp); ne celé OSM, ne Overpass za běhu | Plný import ČR (osm2pgsql) by měl odhadem 10–20 GB a desítky minut a aplikace by většinu dat nevyužila; routing čte surový extrakt sám. Overpass za běhu je pomalý a omezený. Vlastní importér nepotřebuje nativní nástroje ani Docker a mapování tagů je testovatelné. | Import ČR trvá jednotky minut a málo paměti (viz changelog). Relace (multipolygony) zatím přeskočeny. Licence ODbL: atribuce v UI povinná. |
| **ADR-016** | 2026-10-29 | Routing přes **veřejné openrouteservice API** (`round_trip`) za `IRouteGenerator`; bez API klíče automaticky offline generátor | Reálné trasy po cestách hned, bez vlastní infrastruktury. Free tier (~2 000 req/den, 40/min) na školní projekt stačí (1 request na alternativu). | Klíč jen v user-secrets / env. Později self-hosted GraphHopper/ORS nad stejným extraktem v Dockeru = jen nová implementace / jiná `BaseUrl`. |
| **ADR-017** | 2026-10-29 | Odpovědi s POI omezeny na 50 nejbližších + `poiCount` | S daty celé ČR mají městské trasy stovky POI; odpověď by zbytečně rostla. | `route_pois` dál ukládá všechna POI do 500 m; ranking počítá se všemi. |
| **ADR-018** | 2026-10-29 | Frontend se přihlašuje **HttpOnly cookie** (`login?useCookies=true`), ne bearer tokenem v prohlížeči | Token v `localStorage` ukradne každá XSS chyba; HttpOnly cookie JavaScript nepřečte. Náklad je malý: CORS s credentials + jeden `DelegatingHandler` ve FE (vzor Microsoftu). CSRF: cookie `SameSite=Lax` + JSON API vyžadující CORS preflight; logout vyžaduje JSON tělo. | Bearer tokeny zůstávají pro testy, `.http`, budoucí MCP. Klíče Data Protection perzistovány (`DataProtection:KeysPath`, volume `trasy-keys`), restart kontejneru neodhlásí uživatele. |
| **ADR-019** | 2026-10-29 | API kontejnerizováno hned (`Dockerfile` + služba `api` v `compose.yaml`) + startovací skripty s kontrolou prerekvizit | FE tým má minimum programátorských zkušeností a pracuje přes AI agenty – jeden příkaz / dvojklik je nejspolehlivější. Healthcheck přes bash `/dev/tcp` (runtime image nemá curl) umožňuje `docker compose up --wait`. | Compose běží v Development (Swagger, demo data, CORS localhost) – **není** produkční konfigurace. Backend vývojáři dál `docker compose up -d db` + `dotnet run`. |
| **ADR-020** | 2026-10-29 | API kontrakt jako soubor `docs/openapi.json` hlídaný testem | Agenti FE pracují mnohem lépe s přesným kontraktem v repozitáři než s běžícím Swaggerem nebo odhadem. Test zabrání tichému rozjetí kontraktu a kódu. | Při změně API nutné přegenerovat (příkaz v sekci 2.4). |
| **ADR-021** | 2026-10-29 | Bezpečnostní hardening **odložen** do přípravy nasazení | Pro lokální vývoj a demo nepotřebné; nic z toho neblokuje FE. Odložení nezvyšuje pracnost – jde o konfiguraci, ne o změnu architektury. | Před nasazením: HTTPS/HSTS (nebo TLS na reverse proxy), rate limiting `/api/auth/*`, politika hesel (délka ≥ 10), produkční konfigurace compose (ne Development, tajná hesla), případně potvrzení e-mailu a obecné odpovědi proti zjišťování existence účtů. |
| **ADR-022** | 2026-11-01 | Frontend „Výletník“: průvodce o 4 krocích (Zadání → Návrhy tras → Co chci vidět → Trasa na mapě) podle návrhu UI „Plánovač výletů“, s nádechem drátového modelu; Leaflet 1.9.4 z CDN (unpkg, SRI) přes JS modul `wwwroot/js/map.js` | Odpovídá schválenému návrhu UI; drátěné prvky (čárkované obrysy, poznámky ✎) vizuálně odlišují, co API zatím neumí. Leaflet z CDN = žádný NuGet wrapper, minimální interop (`init`/`render`/`dispose`). | Volný text zadání je zatím jen poznámka (AI rozbor v API chybí), start z předvoleb (chybí geocoding), zastávky nemění tvar trasy, ukládání čeká na přihlášení. Bez internetu se nenačte Leaflet ani dlaždice. |
| **ADR-023** | 2026-11-03 | Projektoví specialisté Codexu v `.codex/agents/*.toml`: frontend, backend, database, devops a reviewer | Specializované instrukce odpovídají modulům projektu; model a oprávnění se dědí z hlavní relace, nejvýše čtyři podřízení agenti současně. | Hlavní agent koordinuje vlastnictví souborů, dokumentaci a git operace. Reviewer má zákaz editace v instrukcích, nikoli oddělený sandbox. Použití viz 5.7. |
| **ADR-024** | 2026-11-03 | První AI ovládání přes nativní Ollamu (`qwen3:8b`) a skutečné MCP volání nástroje `generate_routes` | Lokální model bez placeného API; nativní Ollama na macOS využije Apple GPU. MCP zpřístupňuje stejnou RoutePlanningService jako REST. | Start a počet alternativ určuje formulář/backend, model rozpoznává parametry výletu (pěší režim dle ADR-025). Chybějící údaje vyžadují upřesnění, AI nic neukládá. Ruční režim zůstává dostupný bez Ollamy; konfigurace a použití viz 5.8. |
| **ADR-025** | 2026-11-14 | Zaměření projektu výhradně na pěší turistiku | Zadání, návrh první konzultace, generátory, demo data, API, AI/MCP a UI podporují pěší okruhy. | `activityType` zůstává kvůli kompatibilitě s jedinou hodnotou `Hiking`. AI dostává jen parametry délky a preferencí; aktivitu doplní backend. Existující záznamy jiných aktivit se zachovají, ale dotazy je skryjí; změna nevyžaduje reset databáze. |

---

## 4. Postup implementace a deník změn (Progress Log)

### Milníky
- [x] **Milník 0**: Inicializace repozitáře, nastavení agentních pravidel ([AGENTS.md](AGENTS.md)), SSOT [README.md](README.md) a Git hooků.
- [x] **Milník 1**: Definice přesného zadání a specifikace technologií (první konzultace).
- [x] **Milník 2**: Návrh datových struktur a základního API/jádra pro trasy – *backend demo* (DB model, migrace, seed, komunitní API, generování se stubem).
- [ ] **Milník 3**: Implementace algoritmů a optimalizačních metod – ✅ reálný routing (openrouteservice), ✅ POI z OSM (celá ČR), ⏳ geocoding, ⏳ ladění rankingu.
- [ ] **Milník 4**: Frontend (Blazor + Leaflet), AI/MCP, ✅ Docker pro backend, ⏳ CI.
- [ ] **Milník 5**: Testování, vizualizace a vyhodnocení.

### Další kroky (backend / DB)
1. `IGeocodingProvider` + Nominatim, endpoint `GET /api/places/search?q=` (vyhledání „Adršpach“).
2. **Ladění rankingu nad reálnými daty** – s POI celé ČR mají kandidáti skóre 96–99 (POI složka se saturuje už od 3 preferovaných POI), ranking je tak prakticky nerozlišuje. Návrh: hustota POI na km, rozmanitost kategorií, váhy kategorií, převýšení z ORS. Případně relace (multipolygony) v importu.
3. Rozšířit existující MCP/AI plánování o navazující výběr variant a po doplnění přihlášení také autorizované ukládání a komunitní operace (`SaveRoute`, `SearchCommunityRoutes`, `RateRoute`, `AddFavorite`…).
4. GitHub Actions (build + testy), volitelně self-hosted GraphHopper/ORS nad extraktem ČR a pravidelný re-import POI.
5. Před nasazením bezpečnostní hardening (ADR-021).

### Záznamy o postupu (Changelog)
- **2026-11-14 (zaměření na pěší turistiku)**:
  - Sjednoceno zadání a návrh první konzultace pro pěší výlety. Upraveny generátory a odhady času, demo trasy, příklady API, OpenAPI kontrakt, testy a texty frontendu.
  - AI plánování automaticky používá `Hiking`; uživatel zadává délku a preference. API a MCP odmítají jiné aktivity, dotazy zachovávají a skrývají starší nepodporované záznamy (ADR-025).
  - Ověřeno: všech 76 testů prošlo, frontend sestaven bez chyb a varování, přestavěný backend i DB jsou healthy. OpenAPI obsahuje jen `Hiking`; kontrola zdrojů a dokumentace je bez zmínek o dříve podporované aktivitě. Živý `qwen3:8b` vytvořil pěší okruh z textu bez volby aktivity, odmítl nepodporovaný druh výletu a vyžádal chybějící délku.
- **2026-11-03 (AI plánování – první etapa)**:
  - Přidán modul AI, lokální Ollama klient a MCP nástroj pro generování tras; endpoint `POST /api/ai/plan` a aktualizovaný OpenAPI kontrakt.
  - Frontend nabízí AI i ruční zadání, zobrazuje rozpoznané parametry a umožňuje doplnit neúplný prompt. Start zůstává z předvoleb, ukládání a navazující příkazy zatím nejsou součástí AI.
  - Docker API používá nativní Ollamu přes `host.docker.internal:11434`; dostupnost `qwen3:8b` ověřena přímo z API kontejneru. Model se nepřesouvá do Dockeru.
  - Ověřeno: 71 testů bez chyb (včetně skutečného MCP HTTP transportu s řízenými odpověďmi Ollamy), build frontendu bez varování, přestavba Docker API a healthcheck. Živý `qwen3:8b`: pěší 8 km s přírodou/vyhlídkami vrací 3 kandidáty; neúplné zadání vrací `NeedsClarification`. Ovládání UI v prohlížeči neověřeno kvůli neuděleným oprávněním macOS pro Computer Use.
- **2026-11-03 (vývojové prostředí – agenti Codexu)**:
  - Přidány projektové definice pěti specialistů v `.codex/agents/`, pravidla delegování v AGENTS.md a návod s příklady v sekci 5.7 (ADR-023).
  - Zachován limit čtyř podřízených agentů a stávající MCP server pro OpenAI dokumentaci; modely, oprávnění a globální nastavení se nemění.
- **2026-11-03 (dokumentace mapy)**:
  - Návrh první konzultace (`trasy-prvni-konzultace.md`) sjednocen s ADR-014: Leaflet místo MapLibre GL JS v popisu mapy, tabulce technologií i diagramech; doplněny rastrové dlaždice OSM, povinná atribuce a vykreslení GeoJSON.
- **2026-11-01 (frontend – Výletník, první návrh UI)**:
  - Šablona Blazoru nahrazena aplikací **Výletník** (ADR-022): horní lišta s logem (turistická značka), krokovým ukazatelem a „Uložené trasy“; odstraněny `Counter`, `Weather`, `NavMenu`, Bootstrap se už nenačítá.
  - Stránky: `/` Zadání (popis, start, náročnost 6/10/15 km, kategorie POI, inspirace, „Překvapte mě“), `/navrhy` (volá `POST /api/planning/generate`, karty A/B/C v barvách turistických značek, mapa se všemi okruhy, klik na trasu = výběr), `/zastavky` (výběr POI u trasy), `/mapa` (trasa a zastávky seřazené podél okruhu), `/ulozene` (`GET /api/routes/mine`, bez přihlášení vysvětlí 401).
  - Komponenty `LeafletMap`, `Stepper`, `TrailMark`; stav průvodce ve službě `PlanState`; styly v `wwwroot/css/app.css`. Testovací tlačítko z předchozího kroku nahrazeno skutečným tokem.
  - Ověřeno: build bez varování, dev server servíruje všechny soubory, generování vrací 200 pro všechny 4 předvolené starty (POI jsou v demo datech hlavně kolem centra HK).
  - Poučení: po změně balíčků/souborů je nutné restartovat `dotnet run`, jinak se aplikace zasekne na 97 % načítání (dev server servíruje starý seznam souborů).
- **2026-11-01 (frontend – napojení na API)**:
  - Založen `src/Trasy.Web` (Blazor WebAssembly standalone, .NET 9, dev server `http://localhost:5129`) a přidán do `Trasy.sln`.
  - Napojení na backend dle 6.4: `wwwroot/appsettings.json` → `ApiBaseUrl`, `Services/CookieHandler.cs`, pojmenovaný `HttpClient` „Api“ v `Program.cs` (balíček `Microsoft.Extensions.Http` 9.0.x). DTO podle OpenAPI v `Models/` (`RouteSummaryDto`, `GeoPoint`).
  - `Home.razor`: testovací tlačítko volá `GET /api/routes/public` kolem Hradce Králové a vypíše tabulku tras / chybu. Ověřeno: build bez varování, API vrací 200 s CORS hlavičkami pro origin `http://localhost:5129`.
  - `.gitignore`: výjimka z pravidla `dist/` pro `src/Trasy.Web/wwwroot/lib/**/dist/` – jinak by se neverzoval Bootstrap a po klonu by chyběly styly.
- **2026-10-29 (podpora macOS)**:
  - `postgis/postgis:17-3.5` je publikován jen pro `linux/amd64` (ověřeno manifestem) – na Apple Silicon by stažení selhalo. Doplněno `platform: linux/amd64` u služby `db` v `compose.yaml` a stejná platforma pro testovací kontejner (Testcontainers 4.4 → 4.16, který volbu platformy podporuje). API image je multi-arch, běží nativně.
  - Návod pro Mac (Rosetta) v sekci 6.1 a 6.9. Ověřeno na M-series Macu s Docker Desktop 29.2.1 (Docker hlásí architekturu `aarch64`): `./start-backend.sh` spustil službu `db` i `api` ve stavu `healthy`; `/health` vrátil `Healthy` a Swagger UI i OpenAPI vrátily HTTP 200.
- **2026-10-29 (předání FE týmu)**:
  - Přihlášení cookie pro prohlížeč, `POST /api/auth/logout`, cookie API vrací 401/403 místo přesměrování (ADR-018).
  - CORS s credentials (localhost v Development, jinak `Cors:AllowedOrigins`); ověřeno i pro chybové odpovědi.
  - API v Dockeru: `src/Trasy.Api/Dockerfile`, služba `api` s healthcheckem, volume pro klíče Data Protection, `.env.example` pro ORS klíč (ADR-019).
  - Skripty `start-backend.cmd/.ps1/.sh` (kontrola a spuštění Dockeru, `compose up --wait`, výpis URL a účtů) a `stop-backend.cmd/.sh`; `.gitattributes` pro konce řádků skriptů.
  - Kontrakt [docs/openapi.json](docs/openapi.json) + test aktuálnosti (ADR-020); `Swagger:Enabled`.
  - Sekce 6 pro FE tým, pravidla pro FE agenty v [AGENTS.md](AGENTS.md), [CLAUDE.md](CLAUDE.md) odkazující na AGENTS.md.
  - Hardening odložen (ADR-021). 41 testů, všechny procházejí; ověřeno: start skriptem, cookie login z jiného originu, přežití přihlášení po re-create kontejneru.
  - **Zkouška čistým klonem** (prázdná složka, jen kroky ze sekce 6, `./start-backend.sh`): backend běží za 30 s (s lokálně staženými image; první běh na novém PC stahuje image – několik minut), demo data, generování, cookie login a Swagger fungují; obsazený port vede na srozumitelnou chybu skriptu.
  - Nalezeno při zkoušce: API spadlo, když DB nebyla při startu dosažitelná (DNS kontejneru). Opraveno: čekání na DB s opakováním (~30 s) + `restart: on-failure:3`; ověřeno spuštěním API se zastavenou DB.
- **2026-10-29 (OSM data, routing)**:
  - Rozhodnuto: Leaflet místo MapLibre (ADR-014), POI z OSM importem vyfiltrovaného extraktu ČR (ADR-015), routing přes veřejné openrouteservice (ADR-016), limit POI v odpovědích (ADR-017).
  - Importér POI `tools/Trasy.OsmImport` + `Modules/Places/Osm` (OsmSharp, COPY + upsert, přepočet `route_pois`).
  - **Naměřeno na extraktu ČR z 2026-10-28** (907 MiB, 107 mil. uzlů/cest): import **3 min**, ~260 MB RAM, **67 157 POI** (food 21 206, nature 19 784, water 12 380, viewpoint 6 185, culture 4 463, historic 3 139), tabulka `pois` **30 MB**, celá DB **49 MB**. Generování 3 kandidátů s POI z celé ČR: 35–350 ms.
  - `OpenRouteServiceRouteGenerator` (round_trip, výběr dle API klíče, mapování chyb na 400/502/503), user-secrets pro API klíč.
  - Odpovědi: max. 50 POI + `poiCount`.
  - 35 testů (mapování tagů, extraktor, import proti PostGIS, ORS klient s falešným HTTP), všechny procházejí. ORS proti živému API zatím neověřeno (chybí klíč).
- **2026-10-29**:
  - Přidáno pravidlo „git záznamy pouze anglicky“ do [AGENTS.md](AGENTS.md) (ADR-004); opraveny absolutní odkazy v dokumentaci na relativní.
  - Zadání doplněno z [trasy-prvni-konzultace.md](trasy-prvni-konzultace.md).
  - Založena solution `Trasy.sln`: `src/Trasy.Api` (ASP.NET Core 9) a `tests/Trasy.Tests` (xUnit); lokální nástroj `dotnet-ef` (`.config/dotnet-tools.json`).
  - Datový model (User, Route, POI, RoutePoi, Favorite, Rating) v EF Core + PostGIS, migrace `InitialCreate`.
  - Moduly Identity, Places, Community, RoutePlanning; REST API dle sekce 2.4; Swagger s bearer autentizací.
  - Demo data kolem Hradce Králové (3 uživatelé, 15 POI, 6 tras, hodnocení, oblíbené) a demo scénář [Trasy.Api.http](src/Trasy.Api/Trasy.Api.http).
  - `compose.yaml` s PostGIS pro lokální vývoj; health check `/health`.
  - 19 testů (unit + integrační přes Testcontainers), všechny procházejí.
- **2026-09-30**:
  - Inicializován git repozitář.
  - Vytvořen [AGENTS.md](AGENTS.md) s pravidly pro AI asistenty: zákaz pushování bez explicitního povelu, pravidlo SSOT v README.md, kontrola před commitem.
  - Vytvořen pre-commit hook v `.githooks/pre-commit` nastavený jako výchozí pro repozitář (`core.hooksPath`).
  - Založena základní struktura [README.md](README.md) jako SSOT včetně sekcí Zadání, Technická dokumentace, Rozhodnutí a Postup.
  - Přidán základní [.gitignore](.gitignore).

---

## 5. Jak spustit a přispívat do projektu

### 5.1 Požadavky
- Docker Desktop (vždy – databáze, API v kontejneru, integrační testy)
- .NET SDK 9 (vývoj backendu i Blazor frontendu)

### 5.2 Spuštění backendu
**Celý backend v Dockeru** (frontend, demo): `start-backend.cmd` / `./start-backend.sh`, případně `docker compose up -d --build --wait`. Po změně backend kódu stačí skript spustit znovu (image se přestaví).

**Vývoj backendu** (API na hostu, rychlé změny / debugger):
```bash
docker compose up -d --wait db              # jen PostgreSQL + PostGIS na localhost:5433
docker compose stop api                     # pokud běží API kontejner (port 5073)
dotnet tool restore                         # dotnet-ef
dotnet run --project src/Trasy.Api --launch-profile http
```
- Swagger: <http://localhost:5073/swagger>, health: <http://localhost:5073/health>
- V prostředí Development se při startu aplikují migrace a naplní demo data (`Database:ApplyMigrationsOnStartup`, `Database:SeedDemoData`).
- Demo účty (heslo `Demo123!`): `demo@trasy.demo`, `anna@trasy.demo`, `petr@trasy.demo`.
- Průchod demem krok za krokem: [src/Trasy.Api/Trasy.Api.http](src/Trasy.Api/Trasy.Api.http) (VS Code REST Client / Rider / Visual Studio).
- Reset databáze: `docker compose down -v`.

### 5.3 Reálná data: POI z OSM a routing přes openrouteservice
```bash
# 1) POI celé ČR (~907 MiB stažení; složka data/ je v .gitignore)
curl -L -o data/osm/czech-republic-latest.osm.pbf https://download.geofabrik.de/europe/czech-republic-latest.osm.pbf
dotnet run -c Release --project tools/Trasy.OsmImport -- data/osm/czech-republic-latest.osm.pbf
#    --keep-demo-pois  ponechá ruční demo POI; jiný DB: env ConnectionStrings__Default

# 2) Reálné trasy: zdarma klíč na https://openrouteservice.org/dev/#/signup, uložit mimo git
dotnet user-secrets set "Routing:OpenRouteService:ApiKey" "<klíč>" --project src/Trasy.Api   # API přes dotnet run
#    API v Dockeru: zkopírovat .env.example na .env a vyplnit ORS_API_KEY, pak znovu start-backend
```
Import POI do databáze v Dockeru funguje stejně (DB je na `localhost:5433`), stačí ho spustit z hostu.
Bez kroku 1 zůstávají demo POI, bez kroku 2 se trasy generují offline (`SyntheticLoopRouteGenerator`). Pro aktualizaci dat stačí stáhnout nový extrakt a import spustit znovu.

### 5.4 Testy a migrace
```bash
dotnet test                                                      # vyžaduje běžící Docker (Testcontainers)
dotnet ef migrations add <Name> --project src/Trasy.Api --output-dir Infrastructure/Persistence/Migrations
```

### 5.5 Konfigurace API (proměnné prostředí)
| Proměnná | Význam | Výchozí |
|---|---|---|
| `ConnectionStrings__Default` | připojení k PostgreSQL | Development: `localhost:5433`; compose: `db:5432` |
| `Database__ApplyMigrationsOnStartup`, `Database__SeedDemoData` | migrace / demo data při startu | `true` v Development |
| `Routing__OpenRouteService__ApiKey` | klíč ORS, zapíná reálný routing | prázdné → offline generátor |
| `Cors__AllowedOrigins__0…`, `Cors__AllowAnyLocalhost` | povolené originy frontendu | Development: libovolný localhost |
| `DataProtection__KeysPath` | složka klíčů pro cookie/tokeny | v kontejneru `/keys` (volume) |
| `Swagger__Enabled` | Swagger mimo Development | jen Development |
| `Ai__Ollama__BaseUrl` | adresa Ollamy (pouze backend) | host: `http://localhost:11434`; compose: `http://host.docker.internal:11434` |
| `Ai__Ollama__Model` | lokálně stažený model s tool calling | `qwen3:8b` |
| `Ai__McpEndpoint` | interní adresa MCP serveru této API instance | host: `http://localhost:5073/mcp`; compose: `http://localhost:8080/mcp` |

Frontend v Dockeru se později přidá jako další služba do `compose.yaml` (vlastní origin přidat do `Cors__AllowedOrigins`, nebo frontend i API za jeden reverse proxy – pak CORS není potřeba).

### 5.6 Nastavení Git Hooků
Repozitář má předpřipravené hooky ve složce `.githooks`. Po naklonování repozitáře stačí jednorázově spustit:
```bash
git config core.hooksPath .githooks
chmod +x .githooks/pre-commit
```
Hook automaticky zajistí, že žádný commit neprojde bez aktualizace `README.md`.

### 5.7 Specializovaní agenti Codexu

Projekt obsahuje sdílenou konfiguraci v `.codex/config.toml` a definice rolí v `.codex/agents/`. Agenti slouží pro vývoj projektu; nejde o budoucího AI asistenta uvnitř aplikace Trasy.

| Agent | Soubor | Úkol |
|---|---|---|
| `frontend` | `.codex/agents/frontend.toml` | Blazor, Leaflet, UI a napojení podle OpenAPI; aplikační změny pouze v `src/Trasy.Web`. |
| `backend` | `.codex/agents/backend.toml` | ASP.NET Core, Identity, aplikační služby a související testy; při změně API také přegenerování kontraktu. |
| `database` | `.codex/agents/database.toml` | PostGIS, prostorové dotazy, EF Core migrace a import OSM POI. |
| `devops` | `.codex/agents/devops.toml` | Docker, vývojové skripty, CI a kompatibilita macOS/Windows i ARM64/AMD64. |
| `reviewer` | `.codex/agents/reviewer.toml` | Kontrola chyb, autorizace a regresí bez editace souborů. |

**Aktivace a použití:**
1. Otevřete kořen repozitáře v aktuálním Codexu. Po přidání nebo změně definic začněte novou relaci; pokud klient stále používá staré nastavení, restartujte jej. Projektové nastavení může vyžadovat označení repozitáře jako důvěryhodného v klientu.
2. Do chatu napište úkol a požadovanou roli, například:

   ```text
   Použij agenta frontend pro opravu výběru trasy na mapě.
   Potom předej změny agentovi reviewer ke kontrole.
   ```

   ```text
   Použij agenty database a devops k analýze nativního ARM64 běhu databáze.
   Zatím pouze analyzujte kompatibilitu a navrhněte změny, nemažte data.
   ```

3. Hlavní agent zadání rozdělí a shromáždí výsledky. U větších úkolů může delegovat podle AGENTS.md; jednoduché změny řeší sám. V CLI lze podřízené relace prohlížet pomocí `/subagents`; zobrazení v IDE závisí na verzi klienta.

Každý TOML soubor obsahuje `name`, `description` a `developer_instructions`. Role dědí model, míru uvažování, MCP servery a oprávnění z hlavní relace. Nastavení nemění globální profil uživatele. Limit čtyř souběžných podřízených relací nezahrnuje hlavního agenta a neznamená, že se vždy spustí čtyři agenti. Více agentů spotřebuje více tokenů, proto se používají pro samostatné části práce nebo nezávislou kontrolu.

Specialisté nemění společnou dokumentaci ani nedělají git operace; podklady vracejí hlavnímu agentovi. Souběžné editace stejného souboru nejsou povolené. Role reviewer má zákaz editace v instrukcích, nikoli technicky oddělený sandbox. Nastavení agentů samo nespouští aplikaci ani nepřevádí databázi na ARM64.

Oficiální popis formátu a chování: [OpenAI dokumentace – Subagents](https://learn.chatgpt.com/docs/agent-configuration/subagents).

### 5.8 AI plánování přes Ollamu a MCP

1. Nainstalujte a spusťte nativní [Ollamu](https://ollama.com/), na macOS ji ponechte mimo Docker kvůli akceleraci přes Apple GPU. Jednou stáhněte model:

   ```bash
   ollama pull qwen3:8b
   ollama list
   ```

2. Spusťte nebo přestavte backend a spusťte frontend:

   ```bash
   docker compose up -d --build --wait
   dotnet run --project src/Trasy.Web --launch-profile http
   ```

3. Na `http://localhost:5129` zvolte AI zadání, vyberte start a napište například **„Chci okruh dlouhý 10 km, preferuji přírodu a vyhlídky.“** Model zpracuje délku a kategorie POI; aktivita je vždy pěší (`Hiking`). Start je vždy z formuláře, text ho nemění; vyhledávání míst zatím není implementované.
4. Aplikace zobrazí rozpoznané parametry a návrhy na mapě. Pokud chybí vzdálenost, požádá o doplnění zadání; nejde zatím o vícetahový chat. Celé upravené zadání odešlete znovu. První načtení modelu může trvat déle.

Tok: **Blazor → `/api/ai/plan` → Ollama (návrh volání) → backendový MCP klient → `/mcp` → `generate_routes` → RoutePlanningService → POI a ranking → mapa**. Model nemá přístup do DB a nevytváří souřadnice trasy. GeoJSON a kandidáti pocházejí z plánovací služby a neposílají se zpět do modelu k přepisování.

Ollama dostává schéma nástroje pouze s délkou a preferencemi. Start, počet alternativ a pevnou aktivitu `Hiking` doplní backend. V přímém REST/MCP volání je jedinou podporovanou aktivitou `Hiking`; ostatní hodnoty se odmítají. Starší uložené záznamy s nepodporovanou aktivitou jsou odfiltrované i ze souvisejících hodnocení, oblíbených a vazeb POI. Data se nemažou ani nepřevádějí na jiný druh výletu.

MCP endpoint podporuje v této etapě pouze generování bez ukládání a je oddělený od REST/OpenAPI kontraktu. Parametry a chyby se validují na backendu. AI zatím neumí ukládat, hodnotit ani mazat trasy, vybírat již vygenerovanou variantu navazující větou nebo vyhledávat místa podle názvu.

V `.env` lze pro Compose změnit `OLLAMA_BASE_URL` a `OLLAMA_MODEL` podle `.env.example`. Pro běh API přes `dotnet run` slouží nastavení `Ai:Ollama` a `Ai:McpEndpoint` z tabulky 5.5. Ollama model musí být dostupný z procesu API; `localhost` uvnitř kontejneru označuje kontejner, proto Compose používá `host.docker.internal`. Připojení k Ollamě nevyžaduje lokální API klíč. MCP URL se konfiguruje na serveru, není součástí promptu ani klientského požadavku.

Bez Ollamy lze použít ruční plánování. Bez ORS klíče se i v AI režimu používají syntetické demo okruhy, nikoli reálné cesty (viz 5.3). Pro testy AI se používají řízené falešné odpovědi modelu; běžné `dotnet test` proto nevyžaduje Ollamu, ale integrační testy vyžadují Docker.

---

## 6. Pro frontend tým (rychlý start)

Tato sekce je psaná tak, aby ji šlo předat AI agentovi („přečti si README sekci 6 a AGENTS.md“). Backend dělat nemusíte – stačí ho spustit a volat jeho API.

### 6.1 Jednorázová příprava
1. Nainstalujte **Docker Desktop** (<https://www.docker.com/products/docker-desktop/>), jednou ho spusťte a počkejte na „Engine running“.
   - **Mac s Apple Silicon (M1–M4)**: v Docker Desktop → Settings → General zapněte „Use Rosetta for x86_64/amd64 emulation on Apple Silicon“ (bývá zapnuto). Databázový image existuje jen pro amd64 a běží emulovaně – funguje, jen první start je pomalejší.
2. Nainstalujte **.NET SDK 9** (<https://dotnet.microsoft.com/download/dotnet/9.0>) – potřeba pro Blazor.
3. Naklonujte repozitář a v jeho složce jednou spusťte `git config core.hooksPath .githooks` (zapne kontrolu README před commitem).

### 6.2 Spuštění backendu
- **Windows**: dvojklik na `start-backend.cmd` (agent: `powershell -ExecutionPolicy Bypass -File .\start-backend.ps1`).
- **macOS / Linux**: `./start-backend.sh`.
- První spuštění trvá několik minut (stahují se image). Skript sám spustí Docker Desktop, pokud neběží, a na konci vypíše adresy.
- Ověření: <http://localhost:5073/swagger> se otevře. **Zastavení**: `stop-backend.cmd` / `./stop-backend.sh`. **Smazání všech dat** (vrátí demo data): `docker compose down -v`. **Logy**: `docker compose logs -f api`.
- Demo účty, heslo `Demo123!`: `demo@trasy.demo`, `anna@trasy.demo`, `petr@trasy.demo`. Demo data jsou kolem **Hradce Králové** (50.2092, 15.8328) – tam zkoušejte generování a hledání tras.
- Import POI z OSM ani klíč k openrouteservice pro práci na UI **nepotřebujete** (bez klíče se generují jednoduché demo okruhy).

### 6.3 Kde psát kód
- Frontend patří do **`src/Trasy.Web`** (Blazor WebAssembly standalone), přidejte ho do `Trasy.sln` (`dotnet sln add src/Trasy.Web`).
- **Neměňte** `src/Trasy.Api`, `tests/`, `tools/`, `compose.yaml` ani `docs/openapi.json`. Chybí-li něco v API, napište backendu (Martin Rohr).
- Adresa API: `http://localhost:5073` (nastavte jako konfiguraci, ne natvrdo v kódu, např. `wwwroot/appsettings.json` → `"ApiBaseUrl"`).
- **Přesný popis všech endpointů, requestů a odpovědí je v [docs/openapi.json](docs/openapi.json)** – agent má číst tento soubor. Interaktivně: Swagger UI.

### 6.4 Přihlášení (cookie)
Prohlížeč dostane po přihlášení HttpOnly cookie a posílá ji sám – v kódu se **neukládá žádný token**. Každý request na API musí mít zapnuté „credentials“:

```csharp
// CookieHandler.cs – přidá k requestům cookie (vzor Microsoftu „Blazor WebAssembly standalone with Identity“)
using Microsoft.AspNetCore.Components.WebAssembly.Http;

public class CookieHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return base.SendAsync(request, ct);
    }
}

// Program.cs (vyžaduje NuGet balíček Microsoft.Extensions.Http)
builder.Services.AddTransient<CookieHandler>();
builder.Services.AddHttpClient("Api", c => c.BaseAddress = new Uri(builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5073"))
    .AddHttpMessageHandler<CookieHandler>();
// v komponentách: @inject IHttpClientFactory Http  →  var api = Http.CreateClient("Api");
```

| Akce | Request | Odpověď |
|---|---|---|
| Registrace | `POST /api/auth/register` `{ "email", "password" }` | `200`; chyby `400` (heslo min. 6 znaků, velké/malé písmeno, číslice, speciální znak; e-mail obsazen) |
| Přihlášení | `POST /api/auth/login?useCookies=true` `{ "email", "password" }` | `200` + cookie; špatné údaje `401` |
| Kdo je přihlášen | `GET /api/users/me` | `200` `{ id, email, displayName, createdAt }`, nepřihlášen `401` |
| Zobrazované jméno | `PUT /api/users/me` `{ "displayName" }` | `200` |
| Odhlášení | `POST /api/auth/logout` s tělem `{}` | `204` |

Stav přihlášení v Blazoru: vlastní `AuthenticationStateProvider`, který volá `GET /api/users/me` (200 = přihlášen, 401 = ne).

### 6.5 Mapa (Leaflet) a data
- Geometrie trasy (`geometry`) je **GeoJSON LineString** – rovnou `L.geoJSON(geometry).addTo(map)`.
- Body (`start`, `location` u POI) jsou objekty `{ "lat", "lon" }` → `L.marker([p.lat, p.lon])`. Pozor: GeoJSON má pořadí `[lon, lat]`, Leaflet `[lat, lon]`.
- Dlaždice pro vývoj: `https://tile.openstreetmap.org/{z}/{x}/{y}.png` s atribucí `© OpenStreetMap contributors` (**povinné**).
- Kategorie POI: `nature`, `viewpoint`, `historic`, `culture`, `water`, `food` (vhodné pro ikonky / filtry). Odpověď obsahuje max. 50 POI, celkový počet je `poiCount`.
- Výčty se posílají jako text: `activityType` = `Hiking`, `sort` = `Rating` | `Distance` | `Newest`.

### 6.6 Typické obrazovky → endpointy
| Obrazovka | Endpointy |
|---|---|
| Naplánovat výlet | `POST /api/planning/generate` → zobrazit kandidáty (seřazené, `score`, `pois`) → „Uložit“ = `POST /api/routes` s `geometry`, `distanceMeters`, `durationSeconds` vybraného kandidáta |
| Trasy v okolí | `GET /api/routes/public?lat=…&lon=…&radiusKm=10&sort=Rating` |
| Detail trasy | `GET /api/routes/{id}` (obsahuje `isFavorite`, `myRating`, `averageRating`) |
| Moje trasy | `GET /api/routes/mine`; zveřejnit/přejmenovat `PATCH /api/routes/{id}` `{ "isPublic": true }`; smazat `DELETE` |
| Hodnocení / oblíbené | `PUT /api/routes/{id}/rating` `{ "value": 1–5 }`; `PUT`/`DELETE /api/routes/{id}/favorite`; seznam `GET /api/favorites` |

### 6.7 Chyby
Všechny chyby mají formát ProblemDetails: `{ "status", "title", "detail" }`, validační `400` navíc `"errors": { "pole": ["zpráva"] }` – zobrazte zprávy u příslušných polí. `401` = přihlásit se, `403` = nepatří vám, `404` = neexistuje nebo je soukromá, `502`/`503` = problém s routing službou (zkusit později).

### 6.8 Co zatím neexistuje
- **Vyhledání místa podle názvu** („Adršpach“) – ve Výletníku zatím vyberte start z předvoleb. Endpoint přibude (`GET /api/places/search`).
- AI zatím podporuje jednorázové plánování podle textu; navazující příkazy a ukládání přes AI přibudou později (viz 5.8).
- Skóre kandidátů jsou si s reálnými daty podobná (ladí se).

### 6.9 Když něco nefunguje
| Problém | Řešení |
|---|---|
| Skript hlásí obsazený port 5073 nebo 5433 | Jiný program ho používá (např. `dotnet run` API). Zastavte ho, nebo `docker ps` a zastavte cizí kontejner. |
| V prohlížeči „CORS error“ / „Failed to fetch“ | Běží backend? Volá FE přesně `http://localhost:5073`? Má request `CookieHandler`? FE musí běžet na `localhost` (ne IP adrese). |
| Po přihlášení `401` | Chybí `?useCookies=true` u loginu nebo `CookieHandler` u requestu. |
| Frontend se zasekne na „97 %“ načítání | Dev server běží se starým buildem. Zastavte `dotnet run` (Ctrl+C), spusťte znovu a v prohlížeči dejte Ctrl+F5. |
| Divná / stará data | `docker compose down -v` a znovu `start-backend`. |
| Mac: DB nenaběhne, hláška o `platform` / `amd64` / `exec format error` | Zapněte Rosetta emulaci (6.1) a restartujte Docker Desktop. |
| Commit odmítnut hláškou o README | Přidejte do README (sekce 4, Changelog) řádek o změně a `git add README.md`. Commit zprávy **anglicky**. |
