# Trasy (MOIS - UHK)

> **Jediný zdroj pravdy (Single Source of Truth - SSOT)**  
> Tento dokument představuje kompletní technickou dokumentaci, zadání a historii rozhodnutí projektu Trasy. Veškeré změny v kódu, architektuře nebo postupu musí být reflektovány v tomto souboru před každým commitem.

---

## 1. Zadání projektu
- **Předmět**: MOIS (Metody optimalizace informačních systémů / UHK)
- **Téma**: Trasy – pracovní název **Route Planner**
- **Podklad**: návrh z první konzultace – [trasy-prvni-konzultace.md](trasy-prvni-konzultace.md) (scénáře, diagramy, odůvodnění technologií).
- **Cíl projektu**: SPA aplikace pro plánování pěších a cyklistických výletů. Uživatel nezadává cíl, ale **start, požadovanou délku, aktivitu a případně preference** (příroda, vyhlídky, historie…). Backend vygeneruje několik okružních tras, obohatí je o zajímavá místa (POI) z OpenStreetMap a **seřadí je podle vhodnosti**. Registrovaní uživatelé si trasy ukládají, zveřejňují, přidávají do oblíbených a hodnotí. Aplikaci lze ovládat i přirozeným jazykem – LLM volá přes vlastní **MCP server** stejné use cases jako UI.
- **Funkční požadavky – MVP (1. kolo)**:
  - interaktivní mapa, generování okružních tras (pěší + kolo) ze startu a vzdálenosti,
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
    └── RoutePlanning/                 # IRouteGenerator (+ OpenRouteService…, SyntheticLoop…), RouteRanker
tools/Trasy.OsmImport/                 # konzolový import POI z OSM extraktu (.pbf) do DB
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
1. `IRouteGenerator` vytvoří N okružních kandidátů: `OpenRouteServiceRouteGenerator` (ORS `round_trip` po reálných cestách, jeden request na alternativu s jiným `seed`, profil `foot-hiking` / `cycling-regular`, vrací i stoupání) – použije se automaticky, je-li nastaven `Routing:OpenRouteService:ApiKey`; jinak offline `SyntheticLoopRouteGenerator` (deterministické „zvlněné kružnice“ přes start, bez reálných cest). Použitý generátor se vypíše do logu při startu.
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
| Auth | ASP.NET Core Identity – `MapIdentityApi` (bearer tokeny) | ✅ |
| API dokumentace | Swagger / Swashbuckle (`/swagger`, jen Development) | ✅ |
| Testy | xUnit, `WebApplicationFactory`, Testcontainers (PostGIS) | ✅ |
| Dev DB | Docker Compose – pouze služba `db` | ✅ |
| Routing | openrouteservice (veřejné API, klíč) | ✅ (bez klíče fallback `SyntheticLoopRouteGenerator`) |
| POI | OSM extrakt ČR (Geofabrik) → vlastní importér (OsmSharp) → PostGIS | ✅ |
| Geocoding | Nominatim za `IGeocodingProvider` | ⏳ |
| Frontend | Blazor WebAssembly + **Leaflet** (OSM rastrové dlaždice) | ⏳ (jiný člen týmu) |
| AI | LLM s tool calling + MCP server (C# MCP SDK) | ⏳ |
| Kontejnerizace API | Docker / Docker Compose | ⏳ (připraveno, viz 5.5) |

- **Verzování**: Git (s pre-commit hookem pro kontrolu dokumentace), git záznamy anglicky (ADR-004)
- **AI Agent pravidla**: [AGENTS.md](AGENTS.md)

### 2.3 Datové struktury a modely
Všechny prostorové sloupce jsou `geography(…, 4326)` → vzdálenosti v metrech (ADR-008). Souřadnice v API: body jako `{ "lat", "lon" }`, geometrie trasy jako **GeoJSON LineString** (`[lon, lat]`, přímo použitelné v Leafletu přes `L.geoJSON()`; pozor, `L.latLng`/markery berou pořadí `[lat, lon]`).

| Tabulka | Klíčové sloupce | Poznámky |
|---|---|---|
| `asp_net_users` (+ ostatní Identity tabulky) | `id uuid`, `email`, `display_name`, `created_at` | ASP.NET Core Identity, `AppUser : IdentityUser<Guid>` |
| `routes` | `id`, `owner_id → users`, `name`, `description`, `activity_type` (`Hiking`/`Cycling`), `distance_meters`, `duration_seconds`, `elevation_gain_meters?`, `geometry geography(LineString)`, `start_location geography(Point)`, `is_public`, `created_at`, `updated_at` | GiST indexy na `geometry` a `start_location`; index `(is_public, activity_type)` |
| `pois` | `id`, `external_id` (unique, např. `osm:node/123`, `demo:bila-vez`), `name`, `category`, `location geography(Point)`, `metadata jsonb` | kategorie: `nature`, `viewpoint`, `historic`, `culture`, `water`, `food` |
| `route_pois` | PK `(route_id, poi_id)`, `distance_from_route_meters` | plní se automaticky při uložení trasy (POI do 500 m) |
| `favorites` | PK `(user_id, route_id)`, `created_at` | M:N User–Route |
| `ratings` | PK `(user_id, route_id)`, `value`, `created_at`, `updated_at` | PK = `UNIQUE(UserId, RouteId)`; `CHECK value BETWEEN 1 AND 5` |

**Business pravidla**: soukromá trasa je viditelná jen vlastníkovi (ostatním `404`); upravit/smazat smí jen vlastník (`403`); hodnotit lze jen veřejnou cizí trasu (opakované hodnocení = změna); oblíbené jsou idempotentní a trasa zneveřejněná vlastníkem z cizích oblíbených zmizí.

### 2.4 REST API
| Metoda a cesta | Auth | Popis |
|---|---|---|
| `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh` | – | Identity API; login vrací `accessToken` + `refreshToken` |
| `GET` / `PUT /api/users/me` | ✔ | profil, změna `displayName` |
| `POST /api/planning/generate` | – | `{ start: {lat, lon}, activityType, distanceKm, preferences[], alternatives }` → seřazení kandidáti s GeoJSON a POI |
| `POST /api/routes` | ✔ | uložení trasy (typicky vybraného kandidáta) |
| `GET /api/routes/mine` | ✔ | moje trasy |
| `GET /api/routes/public?lat&lon&radiusKm&activity&minLengthKm&maxLengthKm&sort=Rating\|Distance\|Newest&take` | – | komunitní trasy se startem v okruhu |
| `GET /api/routes/{id}` | volitelně | detail (geometrie, POI, průměr hodnocení, `isFavorite`, `myRating`) |
| `PATCH /api/routes/{id}`, `DELETE /api/routes/{id}` | ✔ vlastník | přejmenování / zveřejnění / smazání |
| `PUT` / `DELETE /api/routes/{id}/rating` | ✔ | hodnocení 1–5 |
| `PUT` / `DELETE /api/routes/{id}/favorite` | ✔ | oblíbené |
| `GET /api/favorites` | ✔ | moje oblíbené |
| `GET /health` | – | health check včetně DB (pro budoucí Docker healthcheck) |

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
| **ADR-009** | 2026-10-29 | Autentizace přes ASP.NET Core Identity `MapIdentityApi` (vestavěné bearer tokeny místo vlastního JWT) | Hotová registrace/login/refresh bez vlastní kryptografie; návrh počítal s JWT. | Tokeny jsou neprůhledné (Data Protection). Bude-li FE/MCP potřebovat standardní JWT, vymění se jen modul Identity. |
| **ADR-010** | 2026-10-29 | Generování tras za `IRouteGenerator`, pro demo offline `SyntheticLoopRouteGenerator`; POI za `IPoiProvider` z tabulky `pois` | Demo bez API klíčů a závislosti na externích službách; ranking, POI dotazy i ukládání fungují jako s reálnými daty. | Doplněno ORS (ADR-016) a import POI z OSM (ADR-015, nahrazuje plán s Overpass). |
| **ADR-011** | 2026-10-29 | Skóre kandidáta = 40 % shoda délky + 60 % POI (preferované kategorie) | Jednoduché, vysvětlitelné, testovatelné (`RouteRanker`). | Váhy lze ladit; později lze přidat převýšení, hodnocení, počasí. |
| **ADR-012** | 2026-10-29 | snake_case názvy tabulek/sloupců (`EFCore.NamingConventions`) | Idiomatické pro PostgreSQL, pohodlné ruční SQL dotazy. | Identity tabulky se jmenují `asp_net_users` apod. |
| **ADR-013** | 2026-10-29 | Integrační testy celého API proti skutečnému PostGIS v Testcontainers | Prostorové dotazy nelze věrně testovat in-memory providerem. | Spuštění testů vyžaduje běžící Docker. |
| **ADR-014** | 2026-10-29 | Mapa ve frontendu: **Leaflet** místo MapLibre GL JS | Aplikace vykresluje jen pár linií tras a markerů POI; Leaflet je jednodušší, menší, s bohatými pluginy (clustering, výškový profil, GPX) a snadným JS interopem z Blazoru. MapLibre (vektorové dlaždice, WebGL, 3D) nepotřebujeme. | Backend beze změny (GeoJSON). Dlaždice `tile.openstreetmap.org` jen pro vývoj/demo (usage policy, povinná atribuce „© OpenStreetMap contributors“); při reálném provozu přepnout na poskytovatele s free tierem (Mapy.com, Thunderforest, MapTiler) – změna URL. |
| **ADR-015** | 2026-10-29 | Data postavená na OSM: do PostGIS se importují jen **vyfiltrovaná POI celé ČR** vlastním .NET importérem (OsmSharp); ne celé OSM, ne Overpass za běhu | Plný import ČR (osm2pgsql) by měl odhadem 10–20 GB a desítky minut a aplikace by většinu dat nevyužila; routing čte surový extrakt sám. Overpass za běhu je pomalý a omezený. Vlastní importér nepotřebuje nativní nástroje ani Docker a mapování tagů je testovatelné. | Import ČR trvá jednotky minut a málo paměti (viz changelog). Relace (multipolygony) zatím přeskočeny. Licence ODbL: atribuce v UI povinná. |
| **ADR-016** | 2026-10-29 | Routing přes **veřejné openrouteservice API** (`round_trip`) za `IRouteGenerator`; bez API klíče automaticky offline generátor | Reálné trasy po cestách hned, bez vlastní infrastruktury. Free tier (~2 000 req/den, 40/min) na školní projekt stačí (1 request na alternativu). | Klíč jen v user-secrets / env. Později self-hosted GraphHopper/ORS nad stejným extraktem v Dockeru = jen nová implementace / jiná `BaseUrl`. |
| **ADR-017** | 2026-10-29 | Odpovědi s POI omezeny na 50 nejbližších + `poiCount` | S daty celé ČR mají městské trasy stovky POI; odpověď by zbytečně rostla. | `route_pois` dál ukládá všechna POI do 500 m; ranking počítá se všemi. |

---

## 4. Postup implementace a deník změn (Progress Log)

### Milníky
- [x] **Milník 0**: Inicializace repozitáře, nastavení agentních pravidel ([AGENTS.md](AGENTS.md)), SSOT [README.md](README.md) a Git hooků.
- [x] **Milník 1**: Definice přesného zadání a specifikace technologií (první konzultace).
- [x] **Milník 2**: Návrh datových struktur a základního API/jádra pro trasy – *backend demo* (DB model, migrace, seed, komunitní API, generování se stubem).
- [ ] **Milník 3**: Implementace algoritmů a optimalizačních metod – ✅ reálný routing (openrouteservice), ✅ POI z OSM (celá ČR), ⏳ geocoding, ⏳ ladění rankingu.
- [ ] **Milník 4**: Frontend (Blazor + Leaflet), AI/MCP, Docker pro celou aplikaci, CI.
- [ ] **Milník 5**: Testování, vizualizace a vyhodnocení.

### Další kroky (backend / DB)
1. `IGeocodingProvider` + Nominatim, endpoint `GET /api/places/search?q=` (vyhledání „Adršpach“).
2. **Ladění rankingu nad reálnými daty** – s POI celé ČR mají kandidáti skóre 96–99 (POI složka se saturuje už od 3 preferovaných POI), ranking je tak prakticky nerozlišuje. Návrh: hustota POI na km, rozmanitost kategorií, váhy kategorií, převýšení z ORS. Případně relace (multipolygony) v importu.
3. Domluvit s FE: CORS, formát tokenu (ADR-009), sdílené DTO, atribuce OSM v Leafletu.
4. MCP server nad stávajícími službami (`GenerateRoutes`, `SaveRoute`, `SearchCommunityRoutes`, `RateRoute`, `AddFavorite`…).
5. S Docker vlastníkem: služba `api` v `compose.yaml` + Dockerfile, volitelně self-hosted GraphHopper/ORS nad extraktem ČR, job na pravidelný re-import POI, GitHub Actions (build + testy).

### Záznamy o postupu (Changelog)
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
- .NET SDK 9
- Docker Desktop (databáze a integrační testy)

### 5.2 Spuštění backendu
```bash
docker compose up -d --wait db              # PostgreSQL + PostGIS na localhost:5433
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
dotnet user-secrets set "Routing:OpenRouteService:ApiKey" "<klíč>" --project src/Trasy.Api
```
Bez kroku 1 zůstávají demo POI, bez kroku 2 se trasy generují offline (`SyntheticLoopRouteGenerator`). Pro aktualizaci dat stačí stáhnout nový extrakt a import spustit znovu.

### 5.4 Testy a migrace
```bash
dotnet test                                                      # vyžaduje běžící Docker (Testcontainers)
dotnet ef migrations add <Name> --project src/Trasy.Api --output-dir Infrastructure/Persistence/Migrations
```

### 5.5 Pozdější kontejnerizace API (připraveno)
Aplikace bere connection string z `ConnectionStrings__Default` a migrace/seed řídí přes `Database__ApplyMigrationsOnStartup` / `Database__SeedDemoData`. Stačí přidat Dockerfile a službu do `compose.yaml`, např.:
```yaml
  api:
    build: { context: ., dockerfile: src/Trasy.Api/Dockerfile }
    environment:
      ConnectionStrings__Default: Host=db;Port=5432;Database=trasy;Username=trasy;Password=trasy
      Database__ApplyMigrationsOnStartup: "true"
    depends_on: { db: { condition: service_healthy } }
```

### 5.6 Nastavení Git Hooků
Repozitář má předpřipravené hooky ve složce `.githooks`. Po naklonování repozitáře stačí jednorázově spustit:
```bash
git config core.hooksPath .githooks
chmod +x .githooks/pre-commit
```
Hook automaticky zajistí, že žádný commit neprojde bez aktualizace `README.md`.
