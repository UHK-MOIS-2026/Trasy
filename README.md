# Trasy (MOIS - UHK)

Trasy pomáhají turistům naplánovat pěší výlet, když znají místo startu a vzdálenost, kterou chtějí ujít, ale nemají vybraný cíl. Aplikace porovná okruhy podle délky a zajímavých míst v okolí. Turista si může vybrat zastávky, uložit výlet a sdílet jej s dalšími lidmi. Aplikaci lze ovládat formulářem nebo česky formulovaným požadavkem. Očekávaným přínosem je kratší příprava výletu a snazší objevování míst.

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

### 1.1 Big Picture

```mermaid
flowchart LR
    guest[Turista bez účtu] -->|Naplánuje výlet nebo prohlédne veřejné trasy| app[Trasy]
    member[Přihlášený turista] -->|Navíc ukládá, sdílí, hodnotí a přidává oblíbené| app
    app -->|Vyhledání startu| geo[Nominatim]
    app -->|Výpočet pěších okruhů a zastávek| routing[openrouteservice]
    app -->|Mapový podklad a zdroj zajímavých míst| osm[OpenStreetMap]
    app -->|Interpretace českého zadání a výběr nástrojů| model[Ollama nebo Groq]
```

### 1.2 Model případů užití

Turista bez účtu může plánovat a číst veřejný obsah. Přihlášený turista má navíc přístup ke svým trasám a oblíbeným. Vlastník je role přihlášeného turisty vůči konkrétní trase. AI může volat nástroje jen v rozsahu oprávnění uživatele a aktuálního kontextu.

| Případ užití | Aktér a předpoklad | Průběh a výsledek | Alternativa |
|---|---|---|---|
| UC1 – Ručně naplánovat výlet (`/`, `/navrhy`) | Turista | Vybere start, délku a případně preference. Dostane seřazené varianty s délkou, časem a POI. | Při neplatném vstupu upraví zadání. |
| UC2 – Vybrat okruh a zastávky (`/navrhy`, `/zastavky`, `/mapa`) | Turista s návrhy, pro přepočet je nutný openrouteservice | Porovná varianty, vybere jednu a může přepočítat okruh přes zvolená POI. Výsledek vidí v mapě. | Při chybě přepočtu může zrušit výběr zastávek a zobrazit původní okruh. |
| UC3 – Vytvořit účet a přihlásit se (`/registrace`, `/prihlaseni`) | Turista bez účtu | Zadá e-mail a heslo. Po úspěchu může pokračovat k původní akci, například k uložení trasy. | Při chybě vidí zprávu a může zadání opravit. |
| UC4 – Uložit a spravovat trasu (`/mapa`, `/ulozene`, `/trasy/{id}`) | Přihlášený turista s vybraným okruhem | Pojmenuje trasu a uloží ji. Jako vlastník může upravit údaje a viditelnost nebo potvrdit smazání. | Soukromou trasu ostatní uživatelé neuvidí. |
| UC5 – Najít a prohlédnout veřejnou trasu (`/komunita`, `/trasy/{id}`) | Turista | Určí oblast a volitelné filtry. Ze seznamu otevře detail s mapou, POI a hodnocením. | Při prázdném výsledku změní oblast nebo filtry. |
| UC6 – Přidat trasu do oblíbených a ohodnotit ji (`/trasy/{id}`, `/oblibene`) | Přihlášený turista na cizí veřejné trase | Přidá trasu do oblíbených nebo ji ohodnotí 1–5. Může obě akce změnit nebo zrušit. | Po zneveřejnění se trasa ostatním v oblíbených nezobrazí. |
| UC7 – Naplánovat a ovládat výlet pomocí AI (`/`, `/navrhy`, `/mapa`, `/komunita`, `/trasy/{id}`) | Turista s dostupným AI poskytovatelem | Popíše výlet česky. AI spustí plánování přes vlastní MCP. Příkazem může například vybrat variantu, najít veřejné trasy v okolí nebo po přihlášení uložit aktuální trasu. | Nejednoznačné zadání vyžaduje upřesnění, smazání potvrzení. |

---

## 2. Technická dokumentace

### 2.1 Architektura systému
Modulární monolit – jeden projekt `Trasy.Api`, moduly jsou složky `Modules/*` a každý se registruje vlastní dvojicí `Add*Module()` / `Map*Endpoints()` (viz ADR-006).

Jeden proces umožňuje REST a MCP sdílet stejné aplikační služby a provozovat backend jako jeden celek. Moduly oddělují odpovědnosti na úrovni kódu. Sdílený `AppDbContext` zajišťuje společné schéma, vztahy a transakce. Izolace modulů je organizační a neověřuje se na úrovni sestavení. ASP.NET Core poskytuje Identity a HTTP API v jednom stacku, PostGIS provádí metrické prostorové dotazy nad trasami a POI a Blazor WebAssembly s Leafletem řeší navigaci v SPA a interaktivní mapu. Provozní varianty popisují [sekce 5.10](#510-produkční-stack-jedním-příkazem) a [návod k cloudovému nasazení](DEPLOYMENT.md).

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
compose.yaml                           # produkce: db + api + web (Caddy); compose.development.yaml = dev db + api; start-backend.cmd/.ps1/.sh, stop-backend.cmd/.sh
tests/Trasy.Tests/
├── Unit/                              # Geo, generátory, ranking, mapování OSM tagů, ORS klient, čistý stav FE průvodce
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
1. `IRouteGenerator` vytvoří N okružních kandidátů: `OpenRouteServiceRouteGenerator` (ORS `round_trip` po reálných cestách, jeden request na alternativu s jiným `seed`, profil `foot-hiking`; při ≥ 2 alternativách cílí poslední na kratší okruh 75–100 % požadované délky (ADR-040), vrací i stoupání) – použije se automaticky, je-li nastaven `Routing:OpenRouteService:ApiKey`; jinak offline `SyntheticLoopRouteGenerator` (deterministické „zvlněné kružnice“ přes start, bez reálných cest). Použitý generátor se vypíše do logu při startu.
2. Pro každého kandidáta `IPoiProvider` najde POI do **500 m** od trasy (PostGIS `ST_DWithin` nad geography).
3. `RouteRanker` spočítá skóre 0–100: **40 %** shoda délky s cílem (lineárně klesá na 0 při odchylce ≥ 25 %), **60 %** POI. POI složka = **70 % hustota + 30 % pokrytí kategorií**. Relevantní jsou preferované kategorie, nebo všech šest kategorií bez preferencí. Pro každou kategorii se počítá `d = počet POI / skutečná délka v km` a příspěvek `d / (1 + d)`; hustota je průměr příspěvků **včetně nulových kategorií**. Pokrytí je podíl relevantních kategorií s alespoň jedním POI. Další POI stejné kategorie mají klesající přínos; 1 POI/km dává poloviční hustotní příspěvek, ne plné skóre. Preference jsou bez duplicit, nerozlišují velikost písmen. Odstraněna tvrdá saturace na 3/5 POI (ADR-031).
   - Řadí se podle nezaokrouhleného skóre ze všech nalezených POI; až odpověď obsahuje celé číslo, takže dvě stejně zobrazená skóre mohou mít rozdílné pořadí. UI uvádí „skóre X / 100“; nejde o statistickou pravděpodobnost vhodnosti. Limit 50 POI v odpovědi výpočet neovlivňuje.
4. Kandidáti se vrátí seřazení; neukládají se – klient vybraného pošle na `POST /api/routes`.
5. Odpovědi obsahují nejvýše **50 POI** (`pois`) a celkový počet (`poiCount`); detail vybírá nejbližší, generování nejdřív POI preferovaných kategorií (nejbližší první) a pak ostatní nejbližší, přepočet zvolené zastávky, potom preferované a nakonec ostatní – s daty celé ČR projde městský okruh i stovkami podniků (ADR-017, ADR-042).

**Přepočet přes zastávky** (`POST /api/planning/recalculate`, ADR-032):
- Vstup: původní uzavřený GeoJSON okruh (`geometry`, nejvýše 20 000 bodů a 300 km), 1–10 různých `stopIds`, původní cílová délka `distanceKm` (1–200) a volitelné `preferences`. API je anonymní a nic neukládá.
- Backend načte skutečná POI podle ID a v PostGIS ověří vzdálenost do 500 m od původního okruhu. Souřadnice zastávek neurčuje klient. Zastávky se řadí podle projekce podél původní geometrie; sedm pomocných kotev přibližně zachová tvar okruhu. Začátek i konec směrují na původní start.
- `IWaypointRouteGenerator` volá ORS `foot-hiking` s uspořádanými souřadnicemi, bez `round_trip`; bod se přichytí k dostupné cestě nejvýše do 100 m. Začátek/konec geometrie se proto mohou od původního bodu o tuto toleranci lišit. [ORS directions](https://giscience.github.io/openrouteservice/hosted-api-restrictions) dovoluje nejvýše 50 waypointů; tento algoritmus jich používá nejvýše 19. Jde o přibližné zachování okruhu, nikoli optimalizaci pořadí zastávek nebo záruku původní délky.
- Výstup: `{ route: RouteCandidateDto, orderedStopIds: Guid[] }` s novou geometrií, skutečnou délkou/časem, dostupným stoupáním, skóre a aktualizovanými POI. Kontroluje se uzavření, start a vzdálenost zvolených POI do 100 m od nové trasy; zvolené zastávky se zachovají v odpovědi i při limitu 50 POI. Nenapojitelná zastávka nebo neplatný vstup → 400, chybná externí odpověď → 502, nedostupná služba / chybějící klíč ORS → 503. Bez ORS se nevytvářejí falešné přímé spojnice.
- Frontend `/zastavky` nabízí explicitní přepočet a obnovení původního okruhu. Zastávky lze vybírat checkboxem v seznamu i kliknutím na tečku v mapě (stejná pravidla, limit 10 vysvětlí hláška; seznam se posune na zvolenou položku). Neodesílá požadavek po každém checkboxu. Než se potvrdí změněný výběr, nelze přejít k uložení nezměněné geometrie. Selhání/zrušení zachová původní/poslední potvrzenou trasu i výběr; přepnutí na jiného kandidáta výběr resetuje. Ukládá se nová geometrie, nikoli samostatný itinerář zastávek do DB.

Chyby externích služeb: nedostupný start (ORS kód 2010) → `400`; rate limit / výpadek → `503`; ostatní → `502`.

### 2.2 Použité technologie
| Vrstva | Technologie | Stav |
|---|---|---|
| Backend | ASP.NET Core 10 (Minimal APIs), C# | ✅ |
| ORM | Entity Framework Core 10 + Npgsql, NetTopologySuite, snake_case konvence | ✅ |
| Databáze | PostgreSQL 17 + PostGIS 3.5 (image `postgis/postgis:17-3.5`) | ✅ |
| Auth | ASP.NET Core Identity – `MapIdentityApi`; prohlížeč: HttpOnly cookie, ostatní klienti: bearer token | ✅ |
| API dokumentace | Swagger / Swashbuckle (`/swagger`, Development nebo `Swagger:Enabled`), [docs/openapi.json](docs/openapi.json) | ✅ |
| Testy | xUnit, `WebApplicationFactory`, Testcontainers (PostGIS) | ✅ |
| Lokální prostředí | Docker Compose – `db` + `api`, startovací skripty | ✅ |
| Routing | openrouteservice (veřejné API, klíč) | ✅ (bez klíče fallback `SyntheticLoopRouteGenerator`) |
| POI | OSM extrakt ČR (Geofabrik) → vlastní importér (OsmSharp) → PostGIS | ✅ |
| Geocoding | Nominatim za `IGeocodingProvider`, výběr bodu v mapě a geolokace prohlížeče | ✅ |
| Frontend | Blazor WebAssembly + **Leaflet** (OSM rastrové dlaždice) | ✅ plánování, účty, detail/správa tras a komunitní obrazovky |
| AI | Ollama (`qwen3:8b`) nebo Groq, tool calling + MCP server (C# MCP SDK) | ✅ textové plánování, navazující příkazy, autorizované ukládání a správa přes MCP |
| Kontejnerizace API | Docker / Docker Compose (`src/Trasy.Api/Dockerfile`, služba `api`) | ✅ produkční Compose včetně frontendu; veřejná doména/TLS se nastavuje při nasazení |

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

**Business pravidla**: soukromá trasa je viditelná jen vlastníkovi (ostatním `404`); upravit/smazat smí jen vlastník (`403`); hodnotit lze jen veřejnou cizí trasu (opakované hodnocení = změna); oblíbené jsou idempotentní a trasa zneveřejněná vlastníkem z cizích oblíbených zmizí. Jméno autora v seznamu a detailu je zobrazované jméno z profilu nebo výchozí „Uživatel“ (ADR-041).

### 2.4 REST API
| Metoda a cesta | Auth | Popis |
|---|---|---|
| `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh` | – | Identity API; `login?useCookies=true` nastaví cookie `trasy.auth` (prohlížeč), bez parametru vrací `accessToken` + `refreshToken` |
| `POST /api/auth/logout` | ✔ | odhlášení (smaže cookie); tělo `{}` |
| `GET /api/auth/manage/info` | ✔ | e-mail a stav potvrzení (Identity API) |
| `GET` / `PUT /api/users/me` | ✔ | profil, změna `displayName` |
| `GET /api/places/search?q=` | – | explicitní vyhledání adresy/místa (3–200 znaků), nejvýše 5 výsledků `{ name, lat, lon }`; chyby 400/502/503 |
| `POST /api/planning/generate` | – | `{ start: {lat, lon}, activityType, distanceKm, preferences[], alternatives }` → seřazení kandidáti s GeoJSON a POI |
| `POST /api/planning/recalculate` | – | `{ geometry, stopIds[], distanceKm, preferences[] }` → `{ route, orderedStopIds }`; okruh přes 1–10 vybraných POI |
| `POST /api/ai/plan` | – | `{ prompt, start?: {lat, lon}, alternatives }` → `Ready` s parametry, kandidáty a `resolvedStartName`, nebo `NeedsClarification`; chybějící/null start se hledá podle promptu |
| `POST /api/ai/command` | pro zápisy | jeden navazující příkaz nad aktuálním kontextem trasy; výběr, uložení, komunitní operace a správa |
| `POST /api/ai/command/confirm` | ✔ | potvrzení konkrétního smazání tokenem, bez nové inference |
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

**Výběr startu:** frontend vyhledává pouze tlačítkem (bez autocomplete), výsledkem je jméno a souřadnice. Nominatim běží za backendovým `IGeocodingProvider`; konfigurace `Geocoding:Nominatim:BaseUrl` a `UserAgent`. Cache má limit 256 dotazů a expiraci 15 minut, globální limiter v jednom procesu nejvýše 1 požadavek/s; souběžné necachované hledání vrací 503. Pro více replik je nutný sdílený limiter. Dodržujte [Nominatim Usage Policy](https://operations.osmfoundation.org/policies/nominatim/): identifikace aplikace, atribuce OSM, explicitní hledání a žádné důvěrné údaje.

---

## 3. Seznam rozhodnutí (Architecture Decision Log)

Tato sekce eviduje všechna klíčová architektonická, návrhová a procesní rozhodnutí.

| ID | Datum | Rozhodnutí | Kontext a odůvodnění | Důsledky / Stav |
|---|---|---|---|---|
| **ADR-001** | 2026-09-30 | README.md jako jediný zdroj pravdy (SSOT) | Potřeba udržet veškerou dokumentaci, zadání a rozhodnutí na jednom místě bez fragmentace. | Schváleno; povinnost aktualizace před každým commitem. |
| **ADR-002** | 2026-09-30 | Striktní zákaz samostatného `git push` pro agenty | Bezpečnost a kontrola nad vzdáleným repozitářem uživatelem. | Schváleno; push je povolen výhradně na explicitní povel uživatele v [AGENTS.md](AGENTS.md). |
| **ADR-003** | 2026-09-30 | Vynucení kontroly dokumentace přes Git Pre-Commit Hook | Prevence zapomenutí aktualizace dokumentace při commitech. | Zaveden hook v `.githooks/pre-commit` kontrolovaný gitem. |
| **ADR-004** | 2026-10-29 | Git záznamy (commity, větve, PR, review) výhradně anglicky, formát Conventional Commits | Jednotná a dohledatelná historie, standard v oboru. | Pravidlo v [AGENTS.md](AGENTS.md) (sekce 2.5); README a komunikace zůstávají česky. |
| **ADR-005** | 2026-10-29 | Backend: ASP.NET Core 9 Minimal APIs + EF Core 9 + Npgsql + PostgreSQL 17/PostGIS 3.5 | Odpovídá návrhu z konzultace; .NET 9 byl tehdy dostupný týmu. | Původní verze byla nahrazena dle ADR-035. |
| **ADR-006** | 2026-10-29 | Modulární monolit jako **jeden projekt** se složkami `Modules/*` a aplikačními službami nezávislými na HTTP | Projekt na modul je pro školní rozsah zbytečná režie; služby bez HTTP závislostí půjde volat z MCP tools. | Rozdělení do projektů lze udělat později bez změny logiky. |
| **ADR-007** | 2026-10-29 | Dev databáze přes Docker Compose (jen služba `db`, host port **5433**); API běží na hostu; migrace + seed při startu řízené konfigurací | Nativní PostGIS na Windows je pracný, tým bude Docker používat. Port 5433 předchází kolizím s lokálním PostgreSQL. Připojení přes `ConnectionStrings__Default`. | Pozdější kontejnerizace API = přidat službu `api` do `compose.yaml` (viz 5.5) bez změn kódu. |
| **ADR-008** | 2026-10-29 | Všechny prostorové sloupce jako `geography(…, 4326)` (i geometrie trasy, v návrhu `geometry`) + GiST indexy | `ST_DWithin` / `ST_Distance` přímo v metrech (POI do 500 m, trasy do X km) bez transformací souřadnic. | Mírně pomalejší než `geometry`, pro rozsah projektu zanedbatelné. |
| **ADR-009** | 2026-10-29 | Autentizace přes ASP.NET Core Identity `MapIdentityApi` (vestavěné bearer tokeny místo vlastního JWT) | Hotová registrace/login/refresh bez vlastní kryptografie; návrh počítal s JWT. | Tokeny jsou neprůhledné (Data Protection). Bude-li MCP potřebovat standardní JWT, vymění se jen modul Identity. Prohlížeč používá cookie (ADR-018). |
| **ADR-010** | 2026-10-29 | Generování tras za `IRouteGenerator`, pro demo offline `SyntheticLoopRouteGenerator`; POI za `IPoiProvider` z tabulky `pois` | Demo bez API klíčů a závislosti na externích službách; ranking, POI dotazy i ukládání fungují jako s reálnými daty. | Doplněno ORS (ADR-016) a import POI z OSM (ADR-015, nahrazuje plán s Overpass). |
| **ADR-011** | 2026-10-29 | Skóre kandidáta = 40 % shoda délky + 60 % POI (preferované kategorie) | Jednoduché, vysvětlitelné, testovatelné (`RouteRanker`). | POI složku aktualizuje ADR-031; zbývá empiricky vyhodnotit váhy. Později lze přidat převýšení, hodnocení, počasí. |
| **ADR-012** | 2026-10-29 | snake_case názvy tabulek/sloupců (`EFCore.NamingConventions`) | Idiomatické pro PostgreSQL, pohodlné ruční SQL dotazy. | Identity tabulky se jmenují `asp_net_users` apod. |
| **ADR-013** | 2026-10-29 | Integrační testy celého API proti skutečnému PostGIS v Testcontainers | Prostorové dotazy nelze věrně testovat in-memory providerem. | Spuštění testů vyžaduje běžící Docker. |
| **ADR-014** | 2026-10-29 | Mapa ve frontendu: **Leaflet** místo MapLibre GL JS | Aplikace vykresluje jen pár linií tras a markerů POI; Leaflet je jednodušší, menší, s bohatými pluginy (clustering, výškový profil, GPX) a snadným JS interopem z Blazoru. MapLibre (vektorové dlaždice, WebGL, 3D) nepotřebujeme. | Backend beze změny (GeoJSON). Dlaždice `tile.openstreetmap.org` jen pro vývoj/demo (usage policy, povinná atribuce „© OpenStreetMap contributors“); při reálném provozu přepnout na poskytovatele s free tierem (Mapy.com, Thunderforest, MapTiler) – změna URL. |
| **ADR-015** | 2026-10-29 | Data postavená na OSM: do PostGIS se importují jen **vyfiltrovaná POI celé ČR** vlastním .NET importérem (OsmSharp); ne celé OSM, ne Overpass za běhu | Plný import ČR (osm2pgsql) by měl odhadem 10–20 GB a desítky minut a aplikace by většinu dat nevyužila; routing čte surový extrakt sám. Overpass za běhu je pomalý a omezený. Vlastní importér nepotřebuje nativní nástroje ani Docker a mapování tagů je testovatelné. | Import ČR trvá jednotky minut a málo paměti (viz changelog). Relace (multipolygony) zatím přeskočeny. Licence ODbL: atribuce v UI povinná. |
| **ADR-016** | 2026-10-29 | Routing přes **veřejné openrouteservice API** (`round_trip`) za `IRouteGenerator`; bez API klíče automaticky offline generátor | Reálné trasy po cestách hned, bez vlastní infrastruktury. Free tier (~2 000 req/den, 40/min) na školní projekt stačí (1 request na alternativu). | Klíč jen v user-secrets / env. Později self-hosted GraphHopper/ORS nad stejným extraktem v Dockeru = jen nová implementace / jiná `BaseUrl`. |
| **ADR-017** | 2026-10-29 | Odpovědi s POI omezeny na 50 nejbližších + `poiCount` | S daty celé ČR mají městské trasy stovky POI; odpověď by zbytečně rostla. | `route_pois` dál ukládá všechna POI do 500 m; ranking počítá se všemi. Při přepočtu mají v odpovědi přednost zvolené zastávky (ADR-032), při generování i přepočtu POI zvolených kategorií (ADR-042). |
| **ADR-018** | 2026-10-29 | Frontend se přihlašuje **HttpOnly cookie** (`login?useCookies=true`), ne bearer tokenem v prohlížeči | Token v `localStorage` ukradne každá XSS chyba; HttpOnly cookie JavaScript nepřečte. Náklad je malý: CORS s credentials + jeden `DelegatingHandler` ve FE (vzor Microsoftu). CSRF: cookie `SameSite=Lax` + JSON API vyžadující CORS preflight; logout vyžaduje JSON tělo. | Bearer tokeny zůstávají pro testy, `.http`, budoucí MCP. Klíče Data Protection perzistovány (`DataProtection:KeysPath`, volume `trasy-keys`), restart kontejneru neodhlásí uživatele. |
| **ADR-019** | 2026-10-29 | API kontejnerizováno hned (`Dockerfile` + služba `api` v `compose.yaml`) + startovací skripty s kontrolou prerekvizit | FE tým má minimum programátorských zkušeností a pracuje přes AI agenty – jeden příkaz / dvojklik je nejspolehlivější. Healthcheck přes bash `/dev/tcp` (runtime image nemá curl) umožňuje `docker compose up --wait`. | Původní Compose běžel v Development; toto prostředí nyní zachovává `compose.development.yaml`, produkci přidává ADR-034. Backend vývojáři dál `docker compose up -d db` + `dotnet run`. |
| **ADR-020** | 2026-10-29 | API kontrakt jako soubor `docs/openapi.json` hlídaný testem | Agenti FE pracují mnohem lépe s přesným kontraktem v repozitáři než s běžícím Swaggerem nebo odhadem. Test zabrání tichému rozjetí kontraktu a kódu. | Při změně API nutné přegenerovat (příkaz v sekci 2.4). |
| **ADR-021** | 2026-10-29 | Bezpečnostní hardening **odložen** do přípravy nasazení | Pro lokální vývoj a demo nepotřebné; nic z toho neblokuje FE. Odložení nezvyšuje pracnost – jde o konfiguraci, ne o změnu architektury. | Před nasazením: HTTPS/HSTS (nebo TLS na reverse proxy), rate limiting `/api/auth/*`, politika hesel (rozhodnuto ponechat výchozí, ADR-039), produkční konfigurace compose (ne Development, tajná hesla), případně potvrzení e-mailu a obecné odpovědi proti zjišťování existence účtů. |
| **ADR-022** | 2026-11-01 | Frontend „Výletník“: průvodce o 4 krocích (Zadání → Návrhy tras → Co chci vidět → Trasa na mapě) podle návrhu UI „Plánovač výletů“, s nádechem drátového modelu; Leaflet 1.9.4 z CDN (unpkg, SRI) přes JS modul `wwwroot/js/map.js` | Odpovídá schválenému návrhu UI; drátěné prvky (čárkované obrysy, poznámky ✎) vizuálně odlišují, co API zatím neumí. Leaflet z CDN = žádný NuGet wrapper, minimální interop (`init`/`render`/`dispose`). | Volný text zadání je zatím jen poznámka (AI rozbor v API chybí), start z předvoleb (chybí geocoding), přepočet přes zastávky doplněn v ADR-032 a cookie ukládání je již implementované. Bez internetu se nenačte Leaflet ani dlaždice. |
| **ADR-023** | 2026-11-03 | Projektoví specialisté Codexu v `.codex/agents/*.toml`: frontend, backend, database, devops a reviewer | Specializované instrukce odpovídají modulům projektu; model a oprávnění se dědí z hlavní relace, nejvýše čtyři podřízení agenti současně. | Hlavní agent koordinuje vlastnictví souborů, dokumentaci a git operace. Reviewer má zákaz editace v instrukcích, nikoli oddělený sandbox. Použití viz 5.7. |
| **ADR-024** | 2026-11-03 | První AI ovládání přes nativní Ollamu (`qwen3:8b`) a skutečné MCP volání nástroje `generate_routes` | Lokální model bez placeného API; nativní Ollama na macOS využije Apple GPU. MCP zpřístupňuje stejnou RoutePlanningService jako REST. | Start určuje formulář/backend nebo nově prompt přes serverový geocoding (ADR-030); počet alternativ zůstává z formuláře. Model rozpoznává parametry výletu (pěší režim dle ADR-025). Chybějící údaje vyžadují upřesnění; navazující zápisové operace doplňuje ADR-033. Ruční režim zůstává dostupný bez Ollamy; konfigurace a použití viz 5.8. |
| **ADR-025** | 2026-11-14 | Zaměření projektu výhradně na pěší turistiku | Zadání, návrh první konzultace, generátory, demo data, API, AI/MCP a UI podporují pěší okruhy. | `activityType` zůstává kvůli kompatibilitě s jedinou hodnotou `Hiking`. AI dostává jen parametry délky a preferencí; aktivitu doplní backend. Existující záznamy jiných aktivit se zachovají, ale dotazy je skryjí; změna nevyžaduje reset databáze. |
| **ADR-026** | 2026-11-14 | Společná diagnostika a ověření pro vývojáře i agenty; sjednocení .NET SDK pomocí `global.json` | Opakované problémy s více instalacemi .NET a běžícími službami zdržují ověření změn. | Výběr SDK aktualizován dle ADR-035. Skripty `doctor` kontrolují prostředí, `verify` sestaví solution a spustí testy včetně OpenAPI; viz 5.9. |
| **ADR-027** | 2026-11-14 | Projektové skills pro API, Leaflet a AI/MCP a GitHub Actions pro Linux a Windows | Opakované postupy a jednotné automatické kontroly pomáhají agentům i vývojářům zachytit regresi. | Skills jsou v `.agents/skills/`; Linux CI používá `verify.sh` s PostGIS, Windows sestavuje solution a spouští unit testy. Živý model ani běžící aplikace nejsou součástí CI. Viz 5.9. |

| **ADR-028** | 2026-11-15 | Výběr startu adresou přes backendový Nominatim, mapou nebo geolokací prohlížeče | Jednotný start pro ruční i AI plánování; geolokace pouze na kliknutí, bez reverse geocodingu. | Explicitní hledání bez autocomplete, cache a limiter dle podmínek Nominatim; aktuální poloha vyžaduje souhlas a HTTPS/localhost. |

| **ADR-029** | 2026-11-15 | Správa a komunitní obrazovky používají existující REST kontrakt a sdílený cookie klient | Detail rozlišuje vlastníka a veřejného čtenáře; server zůstává autoritou oprávnění. | Smazání s potvrzením, obnova detailu po mutaci, zachování draftu při komunitních akcích, bez změny API/DB. |

| **ADR-030** | 2026-11-15 | AI start z promptu s volitelným přepnutím na mapu | Uživatel volí zdroj startu checkboxem, server nedůvěřuje modelovým souřadnicím. | Null/chybějící `AiPlanRequest.start` = extrakce názvu a serverový geocoding; jediný výsledek, jinak upřesnění. Ne-null bod má přednost. Ruční UI délka 1–99 celých km, bez předvoleb a obtížnosti. |

| **ADR-031** | 2026-11-15 | Ranking podle hustoty a pokrytí relevantních kategorií s plynule klesajícím přínosem POI | Tvrdé prahy 3/5 POI nerozlišovaly bohatší kandidáty a zvýhodňovaly početné kategorie. | Zachováno 40 % délka / 60 % POI; POI = 70 % průměr kategoriálních hustot `d/(1+d)` + 30 % pokrytí. Pořadí z raw skóre, zaokrouhlení pouze pro odpověď. Váhy jsou vysvětlitelná heuristika, empirické vyhodnocení zbývá. |

| **ADR-032** | 2026-11-15 | Přepočet okruhu přes vybraná POI pomocí ORS waypoint routingu | Samotné označení zastávek dosud neměnilo geometrii. | Max. 10 zastávek z okolí původní trasy, pořadí podél původního okruhu a sedm pomocných kotev, snap do 100 m. Bez ORS explicitní nedostupnost. Frontend rozlišuje původní, přepočítanou a nepotvrzenou trasu; bez migrace a změny MCP. |

| **ADR-033** | 2026-11-15 | Navazující AI příkazy přes validované MCP nástroje a aktuální kontext UI | Zájmeno „ji“ a výběr varianty musí vést ke skutečné operaci se stejnými oprávněními jako REST. | Jeden příkaz na tah, server doplňuje ID/geometrii a předává skutečnou identitu jen loopback MCP. Zápisy autorizuje každý nástroj; smazání v aplikaci vyžaduje actor-bound token a druhé potvrzení. UI chrání snímek stavu a nedělá automatický replay zápisů. |

| **ADR-034** | 2026-11-15 | Výchozí produkční Compose: PostGIS + API + publikovaný Blazor/Caddy; nativní Ollama | Jediný start bez potřeby SDK na hostiteli, stejné originy pro cookie, zachování hostitelského GPU. | Povinné DB heslo, nové oddělené volumes, bez demo dat a veřejných DB/API portů. Vývojový Compose samostatný; TLS volitelnou doménou, základní produkční limity a politika hesel. |

| **ADR-035** | 2026-11-16 | Přechod solution na .NET 10 LTS a přesné SDK 10.0.404 | Podpora .NET 9 skončila; sjednocení SDK zajišťuje stejné sestavování. | Projekty, balíčky, migrační nástroj a Docker obrazy používají .NET 10; `global.json` nepovoluje automatický výběr jiné verze SDK. |

| **ADR-036** | 2026-11-16 | Volitelná Groq inference a CI řízené cloudové nasazení z `dev` | Umožnit cloudové spuštění bez lokální Ollamy a zachovat cookie přihlášení mezi hostingy. | Ollama zůstává výchozí; Groq odpovědi procházejí stávající MCP validací. Cloudflare Worker zajišťuje stejný origin, migrace běží v CI před backendem a deployment je explicitně zapínaný. Bezplatný Render nemá trvalé klíče relací. Postup a omezení: [DEPLOYMENT.md](DEPLOYMENT.md). |

| **ADR-037** | 2026-11-17 | Jednotný vzhled frontendu podle návrhu „Formulář B · Tři kroky“, plná patička (varianta B) a tmavý režim přes CSS proměnné | Tým v návrzích UI (artefakt „Plánovač výletů – návrhy UI“) zvolil variantu B formuláře a patičky; aplikace měla nejednotné zaoblení, velikosti a mezery. | Barvy, zaoblení (18/12 px), výšky ovládacích prvků (44/48 px) a mezery jsou proměnné v `app.css`; obě varianty zadání používají číslované karty. Patička jen na stránkách s posunem, ne na mapových krocích. Tmavý režim sleduje systém, ruční volba se ukládá do `localStorage` (pouze vzhled, žádná autentizační data). Písmo zůstává systémové (Segoe UI), fonty z návrhu nejsou načítány z externího serveru. |
| **ADR-038** | 2026-11-25 | Uživatelské rozhraní pouze česky, včetně zpráv z backendu | Frontend zobrazuje chybové a validační zprávy API (ASP.NET Identity, validace, externí služby, titulky ProblemDetails) beze změny; anglické texty se tak dostávaly do UI. Lokalizační infrastruktura (resx, `IStringLocalizer`) zatím není potřeba, protože jiný jazyk se nepodporuje. | Texty pro uživatele jsou česky přímo v kódu: `CzechIdentityErrorDescriber`, `ProblemTitles` (titulky podle stavového kódu včetně odpovědí generovaných frameworkem) a zprávy služeb. Anglicky zůstávají texty pro vývojáře a model: konfigurační chyby, logy, popisy nástrojů MCP pro LLM. Detail chyb externích služeb se loguje, uživatel dostane českou zprávu se stavovým kódem. Při přidání dalšího jazyka nahradit texty lokalizací. |
| **ADR-039** | 2026-12-02 | Politika hesel zůstává výchozí z ASP.NET Identity: min. 6 znaků, velké a malé písmeno, číslice a speciální znak | Odpovídá kódu i nápovědě registrace; zmínky o min. 10 znacích (changelog 2026-11-15, ADR-021) kód nikdy neimplementoval. | Žádná změna kódu. Případné zpřísnění = `IdentityOptions.Password` + texty v registraci a README 6.4. |
| **ADR-040** | 2026-12-02 | Při ≥ 2 alternativách nabídne plánovač jednu kratší variantu (75–100 % požadované délky), ostatní zůstávají na plné délce | ORS `round_trip` délku jen přibližuje a v kopcovitém terénu ji výrazně překračuje (o 30–80 %); uživatel tak neměl na výběr kratší okruh. | Poslední alternativa cílí na 90 %. ORS mění tvar okruhu s požadovanou délkou, proto se hledá v kolech o 1, 2 a 2 požadavcích (různé `seed`) a každé další kolo opraví délku mediánem dosavadního překročení. Když se nic netrefí, použije se okruh nejbližší požadované délce (nikdy výrazně kratší). Náklad: 3 ORS požadavky na rovině, nejvýše 7 v kopcích (free tier 40/min). Synthetic generator beze změny. |
| **ADR-041** | 2026-12-08 | Identita autora v komunitě vychází ze zobrazovaného jména | Přihlašovací identita obsahuje e-mail a registrace nevyžaduje zobrazované jméno. | Seznamy i detail používají uložené `DisplayName` nebo „Uživatel“. Pravidlo platí i pro stávající účty bez změny jejich dat. |
| **ADR-042** | 2026-12-08 | Limit 50 POI v odpovědi plánování upřednostňuje zvolené kategorie | V centru města zaplnilo 50 nejbližších POI občerstvení; zvolená „Historie“ se tak v návrzích, zastávkách ani na mapě neobjevila, ačkoli skóre ji započítalo. Alternativa „generovat víc okruhů a vybírat podle POI“ by násobila ORS požadavky (free tier). | Generování a přepočet řadí před limit POI preferovaných kategorií, uvnitř skupin podle vzdálenosti; bez preferencí beze změny. Tvar API a OpenAPI stejné, platí i pro AI (MCP `generate_routes`). Samotné okruhy se dál generují bez ohledu na POI a preference ovlivňují jen pořadí kandidátů. Frontend z preferencí odvozuje název okruhu a ukazuje počty míst podle zájmů. |
| **ADR-043** | 2026-12-08 | Zvolené kategorie POI mají vlastní barvu na mapě i ve štítcích | Uživatel na mapě nepoznal, které tečky odpovídají jeho zájmům; všechna POI byla bílá a UI už používá tmavě zelenou. | Paleta v `PlanState.Categories`: příroda `#66a832`, voda `#1e9bd7`, vyhlídky `#8e44ad`, historie `#a0522d`, kultura `#d63384`, občerstvení `#f57c00` – odlišná od zelené UI i barev tras (červená, modrá, žlutá, zelená). Barvu dostávají jen kategorie, pro které byly návrhy naplánovány; ostatní POI zůstávají bílé. Štítky mají tónované pozadí a text v barvě písma motivu, čitelné ve světlém i tmavém režimu. |

---

## 4. Postup implementace a deník změn (Progress Log)

### Milníky
- [x] **Milník 0**: Inicializace repozitáře, nastavení agentních pravidel ([AGENTS.md](AGENTS.md)), SSOT [README.md](README.md) a Git hooků.
- [x] **Milník 1**: Definice přesného zadání a specifikace technologií (první konzultace).
- [x] **Milník 2**: Návrh datových struktur a základního API/jádra pro trasy – *backend demo* (DB model, migrace, seed, komunitní API, generování se stubem).
- [ ] **Milník 3**: Implementace algoritmů a optimalizačních metod – ✅ reálný routing (openrouteservice), ✅ POI z OSM (celá ČR), ✅ geocoding, ✅ hustota/rozmanitost rankingu, ⏳ vyhodnocení vah nad reprezentativními daty.
- [ ] **Milník 4**: Frontend (Blazor + Leaflet), AI/MCP, Docker a workflow jsou implementované. Veřejný `/health` vrátil `Healthy`. Zbývá projít prezentační scénář na cílovém nasazení.
- [ ] **Milník 5**: Testování, vizualizace a vyhodnocení.

### Další kroky (backend / DB)
1. Geocoding je hotový; před provozem více API replik zajistit sdílené omezení požadavků nebo jiného poskytovatele.
2. **Vyhodnocení rankingu nad reálnými daty** – hustota POI na km, rozmanitost a plynulá saturace jsou implementované (ADR-031). Ověřit váhy na reprezentativní sadě městských a přírodních tras nad importem ČR a porovnat s uživatelským hodnocením. Případně doplnit relace (multipolygony) v importu.
3. Navazující AI příkazy jsou implementované (ADR-033); rozšiřovat reprezentativní sadu živých českých zadání a vyhodnotit četnost žádostí o upřesnění / chyb modelu.
4. Ověřit první běh GitHub Actions; volitelně self-hosted GraphHopper/ORS nad extraktem ČR a pravidelný re-import POI.
5. Produkční Compose a základ zabezpečení jsou připravené (5.10, ADR-034). Pro veřejný provoz nastavit doménu/TLS, provozní zálohy a podle potřeb e-mailové ověřování; ověřit skutečný cílový server.

### Záznamy o postupu (Changelog)

- **2026-12-08 – barevné odlišení zvolených kategorií (ADR-043):**
  - Štítky zvolených kategorií (souhrn zadání, řádek „Vaše zájmy“ na kartě návrhu, seznam zastávek, pořadí zastávek na výsledné mapě) mají barvu své kategorie. Nová komponenta `CategoryChip`, barvy v `PlanState.Categories`.
  - Na mapě návrhů, zastávek a výsledné trasy jsou POI zvolených kategorií větší tečky v barvě kategorie s bílým okrajem, vykreslené nad ostatními. Vybraná zastávka si barvu ponechá a dostane tmavý silnější okraj. Legenda návrhů vysvětluje barvy a je posunutá vpravo od tlačítek přiblížení, která ji dřív překrývala. Detail uložené trasy beze změny (preference se neukládají).
  - Ověřeno: build frontendu bez varování, 9 testů `PlanState` (nový test: barvu dostanou jen naplánované kategorie a barvy jsou různé). Skutečné `map.js` a `app.css` z dev serveru vykreslené v headless Chrome nad testovací scénou ve světlém i tmavém režimu (screenshoty). Celý průchod aplikací v prohlížeči agent neproklikal (chybí nástroj pro ovládání prohlížeče).

- **2026-12-08 – zvolené kategorie POI se projeví v návrzích (ADR-042):**
  - Problém: výběr „Co chcete cestou vidět?“ měnil jen skóre. Nasazená verze vrátila pro Hradec Králové (8 km) s „Historií“ i bez ní stejné okruhy i stejných 50 míst (37 občerstvení, žádné historické), protože odpověď obsahovala 50 nejbližších POI bez ohledu na kategorii.
  - Backend: `RoutePlanningService.PreferredFirst` řadí před limit 50 POI místa zvolených kategorií; používá ho generování (REST i AI/MCP) a přepočet přes zastávky (za zvolenými zastávkami). Kontrakt API beze změny.
  - Frontend: název okruhu vychází ze zvolených kategorií nalezených u trasy (na kartách, zastávkách, mapě, v AI kontextu i jako výchozí název při uložení). Karta návrhu ukazuje řádek „Vaše zájmy: Historie 4 · Kultura 0“ a seznam zastávek zvýrazňuje štítky zvolených kategorií.
  - Ověřeno: `verify.ps1` – build bez varování, 226 testů včetně OpenAPI (nové testy pořadí POI s preferencemi a bez nich; upraven test, který dřív vyžadoval vynechání preferovaných POI). Lokální API s demo daty vrací při „Historii“ historická místa na prvních místech. Proti POI celé ČR ani v prohlížeči agent neověřoval (lokálně jen demo POI, prohlížeč nebyl dostupný). Na nasazené verzi se změna projeví až po nasazení.

- AI plánování se startem z mapy nabízí volbu Moje poloha. U jednoduchého zadání typu „17 km okruh“ může backend při zbytečné žádosti modelu o upřesnění použít zadanou délku a bod z mapy.

- Ruční import POI po přerušení navazuje na staženou část stejné datované verze extraktu Geofabrik. Před importem ověřuje velikost souboru.

- Ruční workflow importuje POI do Supabase ze současného extraktu ČR. Sdílí zámek s nasazením, zachovává existující POI a neaplikuje migrace.

- **2026-12-08 – kontrola požadavků a kritérií MOIS:** doplněno manažerské shrnutí, aktuální Big Picture, sedm vizuálních případů užití a zdůvodnění architektury. Seznam a detail tras chrání přihlašovací e-mail autora (ADR-041), Leaflet zobrazuje názvy POI jako text a generování vrací validační chybu pro `null` v seznamu preferencí. Odstraněn prázdný soubor historie editoru ze statických podkladů. `verify.sh` prošlo bez varování se 220 testy včetně OpenAPI; prošly i 4 testy proxy a 3 testy diagnostiky migrací.
  - Živě ověřeno vyhledání Hradce Králové přes Nominatim, pěší okruh přes ORS a Ollama (`qwen3:8b`) s vlastním MCP. Úplné české zadání vrátilo dva návrhy, navazující příkaz vybral druhý a zadání bez délky vyžádalo upřesnění. Veřejný `/health` vrátil `Healthy`.
  - V Chrome nad dočasným PostGIS prošlo ruční plánování, přepočet zastávky, registrace s návratem k trase, uložení, zveřejnění, komunitní hledání, oblíbené a hodnocení. Leaflet zachoval doslovný popisek POI a API vrátilo `400` s chybou `preferences` pro neplatnou položku.

- **2026-12-08 – výstupní dokumentace:** Big Picture v `docs/vystupni-dokumentace.md` nyní zobrazuje databázi, samostatný tok mapových dlaždic a importu POI z OSM, napojení AI/MCP a volitelný routing přes openrouteservice nebo syntetický generátor. Pro název aplikace v diagramu je použito „Výletník“. Jde o zpřesnění dokumentace, nikoli změnu architektury.

- **2026-12-02 – kratší varianta trasy, politika hesel (ADR-039, ADR-040):**
  - `OpenRouteServiceRouteGenerator`: při ≥ 2 alternativách hledá poslední z nich okruh 75–100 % požadované délky (cíl 90 %), ostatní jsou jako dříve. První verze s jedním okruhem a korekcí podle jeho překročení v Adršpachu přestřelila na 4,6 km pro 10 km; finální verze zkouší více tvarů, opravuje mediánem a při neúspěchu nikdy nevrátí výrazně kratší okruh. Varianta se 3 okruhy na kolo narazila v rychlém testu na limit ORS (429 → 503), proto kola 1–2–2.
  - Testy (falešné ORS): přesná délka, 50% překročení s korekcí, přeskok „příliš dlouhá ↔ příliš krátká“ (fallback na nejbližší k cíli), limit počtu kol; 27 testů routingu prošlo.
  - Živě (ORS, 6 plánování po 15 s): Hradec 10 km → 9,9 km (3 požadavky), Adršpach 15 km → 12,8 km (7), Špindlerův Mlýn 12 km → 10,7 km (5), Praha-Petřín 8 km → 7,2 km (5), Kutná Hora 20 km → 18,6 km (3); Adršpach 10 km kratší variantu nenašel (13,3/13,5/17,8 km, 7 požadavků) – správně bez příliš krátkého okruhu.
  - Politika hesel zůstává výchozí 6+ (ADR-039), ADR-021 upraveno.

- **2026-11-25 – čeština v celém UI, návrat k trase po registraci (ADR-038):**
  - Anglické hlášky v UI pocházely z backendu. Nově česky: chyby ASP.NET Identity (`CzechIdentityErrorDescriber` – pravidla hesla, obsazený e-mail ad.), 44 zpráv validace, oprávnění, vyhledávání míst a plánování tras v 10 souborech API a titulky ProblemDetails podle stavového kódu (`ProblemTitles`, platí i pro odpovědi generované frameworkem, např. 401 a 429). Chyba ORS uživateli ukáže českou zprávu se stavovým kódem, detail poskytovatele se loguje jako varování. Texty frontendu i validace formulářů už české byly.
  - Registrace při ukládání trasy: odkaz „Zaregistrujte se“ na přihlašovací stránce zahazoval `returnUrl` a registrace vždy vedla na úvod, takže naplánovaná trasa se zdánlivě ztratila. Nově odkazy mezi přihlášením a registrací `returnUrl` přenášejí (sdílený `ReturnUrls` s původní ochranou proti odkazům mimo aplikaci) a po registraci se uživatel vrátí na mapu s otevřeným formulářem uložení.
  - Registrace zobrazí všechna nesplněná pravidla hesla najednou místo jen prvního.
  - Pozn.: politika hesel zůstává výchozí z Identity (min. 6 znaků, velké/malé písmeno, číslice, speciální znak); dřívější zmínka o min. 10 znacích v changelogu 2026-11-15 neodpovídá kódu.
  - Ověřeno: nový integrační test českých zpráv (slabé heslo, obsazený e-mail, 401, validace); v Edge (Playwright) plánování → mapa → Uložit → přihlášení → Zaregistrujte se → slabé heslo (4 české zprávy) → registrace → návrat na `/mapa?ulozit=true` se stejnou trasou → uložení. `verify.ps1`: build bez varování, 214 testů prošlo.

- **2026-11-25 – „Zobrazit trasu na mapě“ bez zastávek, mezera v kartě mapy:**
  - Na `/zastavky` je tlačítko „Zobrazit trasu na mapě“ dostupné vždy, když není zaškrtnutá žádná zastávka. Pokud uživatel po přepočtu vše odškrtl, pokračuje s původním okruhem (obnoví se před přechodem). Nepotvrzený neprázdný výběr dál blokuje přechod, aby se nezobrazila/neuložila trasa bez zvolených zastávek. Stavová hláška pro prázdný výběr už nežádá přepočet.
  - Plovoucí karta výsledné mapy (`/mapa`) neměla mezi tlačítky a panelem „Pokračovat pomocí AI“ mezeru; panel má nově odstup 1,5 rem.
  - Ověřeno v Edge (Playwright): nic nezaškrtnuto → povoleno; zaškrtnuto bez přepočtu → zakázáno; po přepočtu → povoleno (9,8 km); po přepočtu vše odškrtnuto → povoleno a mapa ukazuje původní okruh (9,9 km); mezera 23 px, vizuální kontrola screenshotem, bez chyb konzole.

- **2026-11-25 – výběr zastávek kliknutím do mapy:**
  - Na `/zastavky` tečka POI v mapě zaškrtne/odškrtne odpovídající místo v seznamu (stejné `Toggle` jako checkbox: limit 10 s vysvětlující hláškou, během přepočtu se ignoruje). Tooltip tečky uvádí „kliknutím vyberete/odeberete“, klikací tečky jsou o 1 px větší a seznam se posune na zvolenou položku (fokus checkboxu). `LeafletMap` má volitelný `OnPoiClick`; ostatní mapy zůstávají beze změny.
  - Vlajka startu na mapě s klikacími tečkami nepřijímá kliknutí – trasy začínají v místech s nejhustšími POI a vlajka (28 px) jinak zakrývala tečky kolem startu.
  - Opraveno: rychlý odchod ze stránky během animovaného přiblížení mapy (`fitBounds`) vyhodil v Leafletu nezachycenou chybu `Cannot read properties of undefined (reading '_leaflet_pos')`. Přiblížení na obsah scény je nově bez animace; uživatelské zoomování animované zůstává.
  - Ověřeno v Edge (Playwright): klik na tečku 9 px od středu vlajky vybere právě dané místo (počítadlo 1/10, plná tečka, položka v seznamu viditelná a zaměřená), druhý klik výběr zruší; bez chyb konzole a chybového pruhu, chyba `_leaflet_pos` se v opakovaných bězích již neobjevila. Limit 10 zastávek přes mapu nebyl živě proklikán. Release build frontendu bez varování, 8 testů `PlanState` prošlo.

- **2026-11-25 – AI plánování: „AI vrátila neplatné plánovací parametry“:**
  - Příčina 1: `qwen3:8b` u promptu bez zájmů vynechává prázdné pole `preferences` (Ollama nevynucuje `required` ze schématu). Backend chybějící klíč považoval za neplatnou odpověď. Nově chybějící `preferences` = žádné preference; explicitní `null` a ostatní kontroly argumentů modelu zůstávají beze změny.
  - Příčina 2: po opravě 1 končil prompt „…na Velkém náměstí v Hradci Králové“ žádostí o upřesnění. Nominatim pro jedno náměstí vrací více OSM objektů (plocha, pěší komunikace, bod) do ~70 m od sebe a pravidlo „právě jeden výsledek“ je považovalo za nejednoznačné. Nově výsledky do 1 km od prvního (`SamePlaceRadiusMeters`) tvoří jedno místo a použije se první (nejrelevantnější); stejnojmenná místa v různých obcích dál vyžadují upřesnění.
  - Testy: nový test vynechaných preferencí (reálná odpověď modelu; bez opravy selhává) a test více výsledků jednoho místa; test nejednoznačného startu používá realisticky vzdálené obce (dříve shodné souřadnice). 78 AI testů prošlo.
  - Živě (qwen3:8b na CPU, ORS, Nominatim): zadaný prompt → Ready, 15 km, 3 reálné okruhy (12,8 s); „8 km z Velkého náměstí“ bez obce → správně upřesnění; Adršpach s přírodou a vyhlídkami → Ready s preferencemi. Pozorování: ORS `round_trip` u Adršpachu vrátil pro 10 km okruhy 15–16 km (nižší skóre délky) – samostatné téma.

- **2026-11-25 – nová adresa openrouteservice API:**
  - Plánování končilo chybou `openrouteservice failed (410): Gone`. HeiGIT 2026-11-24 vypnul `api.openrouteservice.org` ve prospěch `api.heigit.org/<služba>/<verze>` ([oznámení](https://ask.openrouteservice.org/t/deprecating-api-openrouteservice-org-in-favour-of-api-heigit-org/7912)); stará adresa vrací 410 všem požadavkům bez ohledu na klíč.
  - Výchozí `Routing:OpenRouteService:BaseUrl` (kód i `appsettings.json`) změněn na `https://api.heigit.org/openrouteservice`. Existující API klíče, hlavička `Authorization`, formát požadavku/odpovědi, `round_trip` i profil `foot-hiking` zůstávají beze změny. Kdo má `BaseUrl` přepsané v prostředí (např. nasazení), musí ho upravit také.
  - Nový test ověřuje, že základní URL s cestou (`/openrouteservice`) se při skládání endpointu zachová; 20 testů ORS/waypoint routingu prošlo.
  - Živě ověřeno s klíčem z `.env` přes API v Dockeru: generování 3 okruhů z Hradce Králové (10 km) za 0,7 s – reálné cesty (320–430 bodů geometrie), převýšení 66–85 m; přepočet přes 2 zastávky za 0,4 s (10,1 km). Log API hlásí `OpenRouteServiceRouteGenerator`.

- **2026-11-25 – oprava „Nastala neočekávaná chyba“ a dvojitých požadavků (větev `fix/ai-route-generation`):**
  - Příčina: `MainLayout` vkládal `@Body` do různých obalových prvků podle kroku (mapové kroky 2–4 vs. ostatní stránky). Při přechodu mezi nimi Blazor stránku zrušil a vytvořil znovu. První instance stihla odeslat požadavek (generování, komunitní hledání), který se pak zrušil, a druhá ho odeslala znovu – s ORS klíčem tedy 6 místo 3 volání routingu, s AI souběžné volání modelu. Rušená mapa navíc volala Leaflet na již odstraněném prvku: `Map container not found` → neošetřená výjimka → žlutý pruh chyby.
  - Oprava: obal `@Body` je jediný prvek, mění se jen jeho třída (`app-fill` s `display: contents` na mapových krocích, jinak `app-scroll`); patička je sourozenec za stránkou. `LeafletMap` po načtení JS modulu kontroluje, zda nebyla mezitím zrušena, a `map.js` neinicializuje mapu na odpojeném prvku. Odstraněn odkaz na neexistující `Trasy.Web.styles.css` (projekt nemá scoped CSS, každé načtení končilo 404).
  - Ověřeno v Edge (Playwright, mimo repozitář) průchodem ruční zadání → návrhy → zastávky → mapa → zpět → Trasy v okolí: před opravou zrušený + opakovaný `POST /api/planning/generate`, chyba `Map container not found` a viditelný chybový pruh; po opravě jediný požadavek na každé stránce, žádná chyba konzole ani pruh, vzhled mapových i běžných stránek beze změny (screenshoty). Release build frontendu bez chyb a varování.
  - Trasy nekopírující cesty OSM nejsou chyba kódu: v `.env` chybí `ORS_API_KEY`, API proto používá `SyntheticLoopRouteGenerator` (log „Route generator: SyntheticLoopRouteGenerator“). Reálné trasy vyžadují klíč (sekce 5.3).

- AI má výslovný pokyn vyhledávat české obce v základním tvaru. Při HTTP 429 plánovač zobrazí srozumitelnou výzvu k vyčkání a využije údaj `Retry-After`, pokud je dostupný.

- Docker API při nastaveném `PORT` spouští listener na `0.0.0.0:$PORT` a vypíše cílovou adresu do logu. Interní MCP bez vlastního přepsání používá stejný port.

- Push spouští CI pouze na větvi `dev`, aby push do pracovní větve s otevřeným PR nespouštěl druhou sadu stejných kontrol.

- CI a nasazovací workflow mají časové limity jednotlivých kroků; čekání na Render zůstává omezené na 25 minut a kontroly commitu na 45 sekund.

- Registrace vyžaduje minimálně 6 znaků hesla ve všech prostředích.
- Groq chyby HTTP 400 a 404 se rozlišují od dočasné nedostupnosti, aby bylo možné zkontrolovat model a jeho konfiguraci.

- Kontrola nastavení deploymentu vypíše názvy všech chybějících GitHub Actions secrets a proměnných bez jejich hodnot.

- **2026-11-22 – Cloudflare Workers:** Workflow nasazuje Blazor a proxy na existující Worker. ADR-036 nyní používá Workers Static Assets a GitHub proměnné `CLOUDFLARE_WORKER_NAME` a `CLOUDFLARE_BACKEND_ORIGIN`. Podrobnosti jsou v [DEPLOYMENT.md](DEPLOYMENT.md).

- Migrační job obnovuje NuGet závislosti API před spuštěním EF; samostatný runner neobsahuje `obj/project.assets.json` z předchozího CI jobu.

- Diagnostika neúspěšné migrace může na výslovné nastavení samostatného hesla uložit šifrovaný artifact s výstupem EF; otevřený výstup může obsahovat citlivé údaje. Bez hesla se artifact nevytváří.

- Migrační krok GitHub Actions používá `PGPASSWORD`; při selhání vypisuje pouze předem povolené kódy PostgreSQL a typy chyb, nikoli původní chybový výstup obsahující potenciálně citlivé údaje.

- Migrační krok v GitHub Actions při chybě vypíše pouze předdefinovanou diagnostickou kategorii bez detailů, které by mohly obsahovat přihlašovací údaje.

- Automatické EF migrace ze zkontrolovaného commitu před nasazením backendu používají oddělené GitHub secrets a při chybě zastaví deployment. Po sjednocení podmínek workflow je spuštění nadále vázáno na `ENABLE_PRODUCTION_DEPLOY=true` a push do `dev`; nutná je kontrola kompatibility a záloha databáze.

- **2026-11-17 – jednotný vzhled frontendu, patička a tmavý režim (ADR-037):**
  - Ruční zadání přepracováno podle návrhu B na tři číslované kroky (start s vyhledáním/polohou/sbalitelnou mapou, délka posuvníkem 1–99 km s rychlými volbami a orientačním časem při 4 km/h, zájmy jako dlaždice s ikonami) a přilepenou lištu se shrnutím. AI zadání používá stejné karty (popis, start); přepínač režimů je nad formulářem pro oba režimy. Chování odesílání a validace zůstává.
  - Styl sjednocen napříč aplikací: společné proměnné pro barvy, zaoblení, výšky prvků a mezery, jednotná tlačítka, pole, karty, nadpisy, zastávky a krokový ukazatel. Panel mapových obrazovek rozšířen na 480 px, dlouhá adresa startu v souhrnu se zalamuje.
  - Přidána patička `SiteFooter` (o aplikaci, navigace, zdroje dat, licence ODbL) na stránkách s posunem; obsah a patička rolují společně. Mapové kroky 2–4 patičku nemají.
  - Tmavý režim: tmavé hodnoty proměnných podle `prefers-color-scheme` nebo ruční volby tlačítkem v horní liště (`ThemeToggle`, uloženo v `localStorage`), ztmavené mapové dlaždice a ovládací prvky Leafletu, nastavení vzhledu před prvním vykreslením bez probliknutí.
  - Ověřeno: build frontendu bez chyb a varování, dev server vrací stránku i nové styly. GUI v prohlížeči nebylo v této relaci ověřeno (prohlížeč nebyl dostupný); vizuální kontrolu provedl uživatel průběžně na screenshotech.

- Nasazení je v samostatném znovupoužitelném workflow `deploy.yml`, které `ci.yml` volá až po úspěchu obou kontrol při povoleném pushi do `dev`; sdílí stejný commit a výslovně předané secrets.

- **2026-11-16 – příprava cloudového provozu a Groq:** Cloudflare Pages přes same-origin proxy, backend na Renderu a Supabase/PostGIS mají postup v [DEPLOYMENT.md](DEPLOYMENT.md). GitHub Actions po úspěšných kontrolách může po explicitním zapnutí nasadit ověřený commit z `dev`. Ollama zůstává výchozí, alternativní Groq používá backendový klíč a překlad tool calls do stávající validace MCP. Render Free nemá trvalé souborové úložiště pro klíče relací a cloudové služby ani živý Groq nejsou tímto nastavením ověřené.
  - `verify.sh` prošlo 207 testy včetně mock Groq, MCP a izolované PostGIS databáze; tři testy proxy prošly, frontend publish a Docker build API také. Krátká přímá odpověď lokální Ollamy fungovala; živé Groq a cloudové nasazení nebyly provedeny.

- **2026-11-16 – .NET 10:** Všechny projekty, balíčky Microsoft/EF, EF nástroj, Docker obrazy i diagnostika přešly na .NET 10; `global.json` vyžaduje přesně SDK 10.0.404. OpenAPI zachovává výchozí hodnoty veřejného vyhledávání i po změně frameworkových metadat. `verify.sh` prošlo všemi 181 testy, kontrola EF modelu nehlásí změny proti poslední migraci. Sestavení tří Docker obrazů a samostatný dočasný produkční Compose start (DB, API, web a `/health`) prošly. Cloudové nasazení není součástí této změny.

- OpenAPI výslovně dokumentuje validační odpověď 400 endpointu Identity `resendConfirmationEmail` pomocí cíleného filtru, aby se kontrakt neměnil podle metadat vestavěného endpointu. Test OpenAPI nadále porovnává celý dokument a nově běží bez databáze; CI vypisuje `dotnet --info` na Linuxu i Windows. Příčinou rozdílu je pravděpodobně verze ASP.NET Core runtime, přesná verze CI se ověří z dalšího běhu.
- Linux CI při rozdílu OpenAPI uloží skutečnou odpověď Swaggeru jako artifact `linux-generated-openapi` (7 dní); test zůstává neúspěšný a ostatní kontroly pokračují beze změny.
- Časový limit geokódování po probuzení časovače znovu kontroluje monotónní hodiny; předčasné probuzení na Windows již nezkrátí sekundový odstup.
- Kontrola OpenAPI nyní při rozdílu vypíše první odlišné znaky, aby bylo možné diagnostikovat selhání na jiném operačním systému. Linuxové selhání CI zatím čeká na určení příčiny.
- **2026-11-15 (produkční Docker Compose)**:
  - Výchozí `docker compose up -d` sestaví chybějící obrazy a spustí DB, API a Release frontend za Caddy. Ollama zůstává nativní; API používá host.docker.internal. Produkční i vývojová data jsou oddělená, `.env` se nemění automaticky.
  - Přidán same-origin API klient, proxy s blokováním interního MCP/Swagger, SPA fallback a cache hlavičky, volitelné veřejné TLS a kontejnerový OSM importér. Vývojové skripty a diagnostika mají explicitní vývojový Compose.
  - Produkční baseline: bez demo seedu, povinné DB heslo skládané Npgsql builderem, hesla min10, konfigurovatelné Secure cookies a globální rozpočty auth/AI/planning s429. Výchozí HTTP porty jsou jen na `127.0.0.1`; pro veřejné TLS se explicitně nastaví veřejná adresa, doména, porty 80/443 a `REQUIRE_HTTPS=true`.
  - Finální `verify.sh`: oba Compose soubory validní, solution bez chyb a varování, všech 181 testů prošlo včetně kontroly OpenAPI. Syntaxe upravených shell/PowerShell skriptů prošla.
  - Ověřeno samostatným produkčním stackem s vlastními testovacími volumes: sestavení API, publikovaného Blazoru/Caddy i importéru; všechny služby healthy. Prošlo 18 HTTP kontrol (SPA deep-link, same-origin konfigurace a cache, blokované MCP/Swagger a API 404, registrace/HttpOnly login/logout, žádný demo seed, AI přes hostitelskou Ollamu) a 2 kontroly rozpočtů 429 + Retry-After. Nativní qwen3:8b při testu hlásil 100 % GPU. Veřejný certifikát ani Linux GPU runtime nebyly ověřeny; Caddy konfigurace pro doménu prošla validací. GUI/Chrome se netestovalo.

- **2026-11-15 (navazující AI ovládání)**:
  - Dokončeny příkazy pro výběr varianty, soukromé uložení, oblíbené, hodnocení, přejmenování, zveřejnění/zneveřejnění, veřejné hledání a potvrzené smazání. Přidány REST kontrakty command/confirm a autorizované MCP nástroje sdílející existující aplikační služby.
  - Panel napojen do návrhů, výsledné mapy, detailu a komunitního hledání; paměťový návrat rozepsaného příkazu po loginu, žádné automatické zápisy po přihlášení. Opožděné odpovědi neovlivní nový stav a ruční drafty se zachovávají. Potvrzení smazání je oddělené od inference.
  - Nezávislá statická kontrola zachytila a opraveny byly ztráta nesouvisejících rozepsaných polí a neověřené tvrzení modelu o úspěchu bez nástroje. MCP HTTP klient zakazuje sdílené cookies i redirecty při předávání identity.
  - OpenAPI přegenerováno samostatně; finální `verify.sh` prošlo: celá solution bez chyb/varování a všech 173 testů včetně aktuálnosti OpenAPI. Nové testy používají řízenou Ollamu, skutečný MCP HTTP transport a PostGIS; pokrývají cookie/bearer identitu, anonymní zákaz všech zápisů, vlastnictví a viditelnost, chybné modelové argumenty, neveřejné ukládání bez duplikace a smazání s chybným/expirujícím/cizím potvrzením.
  - Živý `qwen3:8b` přes HTTP: výběr druhé varianty, soukromé uložení skutečné přepočítané geometrie, přidání do oblíbených, opakované uložení bez kopie, příprava a samostatné potvrzení smazání i veřejné hledání uspěly. Dočasná testovací trasa byla odstraněna. Jde o konkrétní živé scénáře, nikoli záruku správnosti všech formulací. GUI/Chrome se na výslovný pokyn uživatele netestovalo.

- **2026-11-15 (přepočet okruhu přes zastávky)**:
  - Přidáno anonymní plánovací API pro přepočet původního okruhu přes 1–10 existujících POI a ORS waypoint routing. Prostorová validace probíhá v PostGIS; aktualizuje se geometrie, délka, čas, skóre a POI bez automatického ukládání.
  - Ve frontendu explicitní přepočet, zrušení požadavku, návrat k původnímu okruhu, zachování výběru při chybě a zákaz uložení zastaralé trasy po změně checkboxů. Výsledná mapa i uložení používají přepočítanou geometrii; zastávky se zobrazují v pořadí z backendu. Návrhy po úpravě ponechávají původní pořadí, upravená varianta má vlastní označení bez tvrzení o nejlepším skóre.
  - Ochrana proti opožděnému výsledku ukládání při změně trasy nebo odchodu ze stránky; nové regresní testy čistého `PlanState` linkují přímo frontendové C# zdroje do testovacího projektu a nevyžadují prohlížeč.
  - OpenAPI regenerováno samostatně. Finální `verify.sh` prošlo: celá solution bez chyb a varování a všech 153 testů. Cílených 24 testů routingu/přepočtu včetně reálných PostGIS dotazů a řízeného ORS prošlo; společný běh zahrnul i 8 nových stavových testů frontendu. Nezávislá statická kontrola a oprava nalezených návazností dokončeny.
  - Živý ORS přes HTTP s lokálními POI: okruh v Hradci Králové se změnil z 9 892 m / 7 122 s na 9 617 m / 6 924 s, nová geometrie je uzavřená a změněná; katedrála je 2 m a muzeum 8 m od nové trasy. GUI/Chrome se na výslovný pokyn uživatele netestovalo.

- **2026-11-15 (ranking podle hustoty a rozmanitosti POI)**:
  - Zrušena saturace již od 3/5 POI. Skóre zohledňuje skutečnou délku, hustotu v jednotlivých relevantních kategoriích a jejich pokrytí; nepreferované kategorie nepřispívají. Výpočet používá všechna POI před limitem odpovědi a kandidáty řadí před zaokrouhlením.
  - UI pojmenovává index jako skóre / 100. API kontrakt zůstává shodný; chybná délka od generátoru se hlásí jako externí chyba. Nové testy ověřují odstranění saturace, rovnováhu kategorií, normalizaci délkou a orchestraci pořadí i limitu POI.
  - Finální `verify.sh`: celá solution bez chyb/varování a všech 125 testů prošlo, včetně aktuálnosti OpenAPI. Nezávislá statická kontrola bez nálezů; cíleně prošlo 24 unit testů rankeru a ve společném běhu 3 nové testy orchestrace s pevnými kandidáty/POI (nikoli prostorová simulace PostGIS).
  - Živé HTTP porovnání ORS se stejnými geometriemi a lokálními POI: městské 10km zadání v Hradci (6–7 POI u kandidáta) změnilo skóre 98/98/83 na 61/56/42. Adršpach měl v lokální DB nulové POI a ORS kandidáty mimo toleranci délky, proto obě verze správně zůstaly na 0. Jde o malý lokální vzorek, nikoli vyhodnocení celého importu ČR ani důkaz optimálních vah. GUI/Chrome se na pokyn uživatele netestovalo.

- **2026-11-15 (pozadí zadání)**: dekorativní mapa na pozadí je vždy viditelná i při vypnutém checkboxu AI startu z mapy. Checkbox ovládá pouze interaktivní výběr startu. GUI se na pokyn uživatele netestovalo.
- **2026-11-15 (AI start z promptu a zjednodušení zadání)**:
  - AI režim standardně hledá start podle promptu; checkbox zobrazí mapu a přepne na autoritativní vybraný bod. Chybějící, nenalezená či nejednoznačná místa vyžadují upřesnění bez generování kandidátů.
  - Odstraněny rychlé předvolby lokalit a výletů; ruční zadání místo obtížnosti nabízí celou vzdálenost 1–99 km. Start a způsob jeho zadání se zachovávají při upřesnění i opakování požadavku.
  - OpenAPI přegenerováno samostatně; finální `verify.sh` sestavil solution bez chyb/varování a všech 102 testů prošlo. Cíleně prošlo 39 AI testů s řízenou Ollamou/geocodingem a skutečným MCP transportem. Dočasný kontrolní program ověřil 12 stavových scénářů frontendu včetně režimu startu, upřesnění, serverového výsledku a hranic vzdálenosti.
  - Živý `qwen3:8b` přes HTTP + Nominatim + ORS: 3km okruh z Adršpachu → Ready s nalezeným startem; prompt se startem v Praze + mapový bod v Hradci Králové → Ready z Hradce. Bez uvedení místa → NeedsClarification bez kandidátů; model chybějící místo interpretoval jako nejednoznačné, takže formulace doplňující výzvy nebyla přesná. Živá inference není zárukou správnosti všech promptů. GUI/Chrome se na pokyn uživatele netestovalo.

- **2026-11-15 (správa a komunitní trasy ve frontendu)**:
  - Seznam vlastních tras otevírá `/trasy/{id}` s mapou, POI, délkou, časem, dostupným převýšením a hodnocením. Vlastník může změnit název/popisek, zveřejnění a po výslovném potvrzení trasu smazat.
  - `/komunita` hledá veřejné pěší trasy kolem vybraného místa; filtruje okolí a délku, řadí podle hodnocení/vzdálenosti/novosti a vrací nejvýše 50 položek. `/oblibene` zobrazuje vlastní oblíbené; přidání/odebrání a hodnocení 1–5 včetně změny/zrušení je v detailu. Vlastní ani soukromou trasu UI nenabízí hodnotit.
  - Sdílený cookie klient zpracovává validaci, 401/403/404 a síťové chyby; přihlášení vrací na původní detail/seznam. Komunitní operace zachovávají rozepsané úpravy. Smazání právě uloženého kandidáta uvolní jeho opětovné uložení v plánovači.
  - Finální build frontendu prošel bez chyb a varování; prošla nezávislá statická kontrola a 12 kontrol HTTP klienta s řízenými odpověďmi (dočasný kontrolní program, nikoli trvalá regresní sada). GUI včetně Leaflet interopu se podle výslovného pokynu uživatele netestovalo.

- **2026-11-15 (výběr startu)**:
  - Přidáno vyhledání adresy/místa přes Nominatim, výběr souřadnic kliknutím do mapy a lokalizace na výslovné kliknutí uživatele; předvolby zůstávají dostupné. Vybraný start používá ruční i AI plánování.
  - Geolokace potřebuje HTTPS nebo localhost, souhlas prohlížeče a dostupnou polohovou službu; UI zobrazuje přesnost a chyby. Souřadnice se neposílají na reverse geocoding.
  - V Chromu ověřeno prázdné hledání, kliknutí do mapy, živé vyhledání a výběr Adršpachu i zachování startu po odchodu a návratu. Konzole bez chyb/varování. Získání skutečné polohy a oprávnění prohlížeče nebylo živě ověřeno.
  - API má validaci, timeout a mapování výpadků; OpenAPI přegenerováno. Společné `verify.sh` prošlo: build bez varování a všech 94 testů (18 nových geocoding testů s řízenými HTTP odpověďmi).

- **2026-11-14 (frontend – uložení naplánované trasy)**:
  - Výslednou trasu lze pojmenovat a uložit jako soukromou přes `POST /api/routes`; po úspěchu UI zabrání opakovanému uložení stejného kandidáta a nabídne přechod do uložených tras.
  - Nepřihlášený uživatel je přesměrován na cookie přihlášení a následně se vrátí přímo k otevřenému formuláři na mapě. Vypršená relace se řeší stejným návratem, chyby API zůstávají zobrazené u formuláře.
  - Ověřeno frontendovým buildem bez chyb a varování a skutečným GUI scénářem v Chromu: plánování → mapa → přihlášení demo účtem → uložení → zobrazení nové soukromé trasy v seznamu. Konzole zůstala bez chyb a varování.
- **2026-11-14 (GUI průchod a sjednocení Blazor runtime)**:
  - V Chromu ověřen celý ruční tok plánování přes návrhy, výběr zastávek a výslednou Leaflet mapu včetně atribuce OSM, dále validace účtu, přihlášení demo uživatele, návrat na uložené trasy a odhlášení.
  - Živá Ollama `qwen3:8b` správně zpracovala úplné zadání přes MCP a ORS; neúplné zadání bez délky zobrazilo žádost o upřesnění bez vytvoření trasy.
  - Frontend nyní explicitně používá WebAssembly runtime `9.0.22`, shodný s balíčky Blazoru. Tím se odstranilo míchání runtime souborů `9.0.13` a `9.0.22` a související varování v konzoli; následný build prošel bez varování a čistý běh v Chromu neměl chyby ani varování konzole.
- **2026-11-14 (frontend – registrace a přihlášení)**:
  - Přidány obrazovky registrace a přihlášení, automatické přihlášení po registraci, odhlášení a stav účtu v horní liště.
  - Frontend ověřuje relaci přes `GET /api/users/me`; autentizace používá výhradně HttpOnly cookie a `CookieHandler`, bez ukládání hesel nebo tokenů do browser storage (ADR-018).
  - Nepřihlášený uživatel se ze stránky uložených tras dostane přímo na přihlášení a po úspěchu se vrátí zpět. Samotné ukládání nově naplánované trasy z UI zůstává dalším krokem.
  - Ověřeno sestavením celé solution bez chyb a varování a průchodem všech 76 testů včetně kontroly aktuálnosti OpenAPI. Po nezávislé kontrole byly doplněny bezpečné návratové URL, obnova vypršené relace a obsluha timeoutů či neplatné odpovědi; následný build frontendu prošel bez varování. Vizuální scénář v prohlížeči nebylo možné v této relaci spustit, protože browser nebyl dostupný.
- **2026-11-14 (projektové skills a CI)**:
  - Přidány tři projektové skills pro změny API/OpenAPI, Blazor/Leaflet a AI/MCP. Nezávislá statická kontrola nenašla blokující chyby.
  - Připraven GitHub Actions workflow pro úplné ověření na Linuxu a build s unit testy na Windows (ADR-027). Skutečný běh na GitHubu zatím nebyl proveden.
  - Lokálně prošlo `verify.sh`: celá solution bez chyb a varování a všech 76 testů. Filtr unit testů pro Windows job vybral na macOS 28 úspěšných testů. Prošel validátor všech tří skills a syntaktická kontrola YAML; runtime Windows a GitHub Actions zatím ověřen nebyl.
- **2026-11-14 (vývoj s agenty – společné kontroly)**:
  - Přidány skripty `doctor.sh` / `doctor.ps1` pro diagnostiku a `verify.sh` / `verify.ps1` pro sestavení a testy. Explicitní cesta k .NET řeší více paralelních instalací; runtime služby se při diagnostice samy nespouštějí.
  - `global.json` vybírá stabilní SDK 9.0. Doplněny podmínky dokončení úkolu a koordinace ověřování v AGENTS.md, příkazy a šablona zadání v sekci 5.9 (ADR-026).
  - Ověřeno: skutečné `verify.sh` sestavilo celou solution bez varování a všech 76 testů prošlo; hash OpenAPI zůstal stejný. Obě varianty `doctor` ověřeny proti běžícím službám s 0 chybami/varováními. Prošlo 46 řízených kontrol úspěchu, selhání a neplatných odpovědí. PowerShell ověřen v 7.5.3 na macOS a staticky pro kompatibilitu s 5.1; běh na Windows zatím neověřen.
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
- .NET SDK **10.0.404** a runtime `Microsoft.NETCore.App` / `Microsoft.AspNetCore.App` 10 (vývoj backendu i Blazor frontendu). `global.json` vyžaduje přesně SDK 10.0.404; jiné verze se automaticky nevyberou. Při více instalacích použijte diagnostiku ze sekce 5.9.

### 5.2 Spuštění backendu
**Celý backend v Dockeru** (frontend, demo): `start-backend.cmd` / `./start-backend.sh`, případně `docker compose -f compose.development.yaml up -d --build --wait`. Po změně backend kódu stačí skript spustit znovu (image se přestaví).

**Vývoj backendu** (API na hostu, rychlé změny / debugger):
```bash
docker compose -f compose.development.yaml up -d --wait db              # jen PostgreSQL + PostGIS na localhost:5433
docker compose -f compose.development.yaml stop api                     # pokud běží API kontejner (port 5073)
dotnet tool restore                         # dotnet-ef
dotnet run --project src/Trasy.Api --launch-profile http
```
- Swagger: <http://localhost:5073/swagger>, health: <http://localhost:5073/health>
- V prostředí Development se při startu aplikují migrace a naplní demo data (`Database:ApplyMigrationsOnStartup`, `Database:SeedDemoData`).
- Demo účty (heslo `Demo123!`): `demo@trasy.demo`, `anna@trasy.demo`, `petr@trasy.demo`.
- Průchod demem krok za krokem: [src/Trasy.Api/Trasy.Api.http](src/Trasy.Api/Trasy.Api.http) (VS Code REST Client / Rider / Visual Studio).
- Reset databáze: `docker compose -f compose.development.yaml down -v`.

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
Pro společné ověření solution použijte `./verify.sh`, na Windows `powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1` (podrobnosti 5.9). Samostatné příkazy pro cílenou práci:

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

Produkční `compose.yaml` obsluhuje frontend a API přes stejný origin s Caddy, bez potřeby CORS. Vývoj používá samostatný `compose.development.yaml`. Produkční postup viz 5.10.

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
   docker compose -f compose.development.yaml up -d --build --wait
   dotnet run --project src/Trasy.Web --launch-profile http
   ```

3. Na `http://localhost:5129` zvolte AI zadání a napište například **„Chci pěší okruh 10 km se startem v Adršpachu, preferuji přírodu a vyhlídky.“** Bez zaškrtnutí **Vybrat start na mapě** rozpozná model start z promptu a backend jej ověří geocodingem. Zaškrtnutí zobrazí mapu; její bod má přednost před názvem místa v promptu. Aktivita je vždy pěší (`Hiking`). Rychlý výběr lokalit a přednastavené výlety byly odstraněny. Ruční režim používá výběr startu adresou/mapou/polohou a celočíselnou vzdálenost **1–99 km** místo obtížnosti.
4. Aplikace zobrazí rozpoznané parametry a návrhy na mapě. Pokud chybí vzdálenost nebo start, případně je místo nenalezené či nejednoznačné, požádá o doplnění zadání; nejde zatím o vícetahový chat. Celé upravené zadání odešlete znovu. První načtení modelu může trvat déle.

Tok: **Blazor → `/api/ai/plan` → Ollama (návrh volání) → backendový MCP klient → `/mcp` → `generate_routes` → RoutePlanningService → POI a ranking → mapa**. Model nemá přístup do DB a nevytváří souřadnice trasy. GeoJSON a kandidáti pocházejí z plánovací služby a neposílají se zpět do modelu k přepisování.

Ollama dostává schéma s délkou a preferencemi; pouze při startu z promptu navíc `startPlace` (název/adresa, nikoli souřadnice). Backend přes `IGeocodingProvider` vyžaduje právě jeden výsledek; více výsledků nevybírá automaticky. Volání geocodingu se řídí stejným limiterem/cache jako ruční hledání a název startu opouští aplikaci směrem k Nominatim. Start z mapy je autoritativní, modelové souřadnice a pokusy změnit start v mapovém režimu se odmítají. Souřadnice, počet alternativ a aktivitu `Hiking` předává MCP pouze backend. Ready obsahuje `parameters.start` a v textovém režimu také `resolvedStartName`; frontend je používá v dalších krocích i při uložení. Omezení 1–99 celých km platí pro ruční UI; veřejný plánovací kontrakt a AI dál umožňují délku 1–200 km. V přímém REST/MCP volání je jedinou podporovanou aktivitou `Hiking`; ostatní hodnoty se odmítají. Starší uložené záznamy s nepodporovanou aktivitou jsou odfiltrované i ze souvisejících hodnocení, oblíbených a vazeb POI. Data se nemažou ani nepřevádějí na jiný druh výletu.

MCP endpoint je oddělený od REST/OpenAPI kontraktu. Vedle anonymního `generate_routes` nyní nabízí nástroje pro navazující ovládání (ADR-033). Parametry i oprávnění kontroluje backend; nástroje volají stejné `RouteService` a `CommunityService` jako REST API.

**Navazující ovládání:** panel „Pokračovat pomocí AI“ je na návrzích, výsledné mapě, detailu uložené trasy a v komunitním hledání. Funguje i nad trasou naplánovanou ručně. Zpracovává jeden příkaz najednou nad aktuálním stavem; není to obecný chat ani automatické řetězení více zápisů.

| Příklad příkazu | Chování |
|---|---|
| „Vyber druhou trasu“ / „Vyber B“ | Výběr aktuální varianty; model používá pořadí od 1, odpověď index od 0. Po AI hledání se číslo vztahuje k nalezeným veřejným trasám a otevře detail. |
| „Ulož ji jako Výlet do lesa“ | Uloží skutečnou vybranou geometrii soukromě, včetně případného přepočtu přes zastávky. Už uloženou trasu znovu nevytváří; přejmenování je samostatný příkaz. |
| „Přidej ji do oblíbených“ / „Odeber ji z oblíbených“ | Operace nad aktuální uloženou trasou. |
| „Ohodnoť ji čtyřmi hvězdičkami“ / „Zruš moje hodnocení“ | Hodnocení 1–5 cizí veřejné trasy nebo odstranění vlastního hodnocení. |
| „Přejmenuj ji na Lesní okruh“ / „Zveřejni ji“ / „Zneveřejni ji“ | Jen vlastní trasa; ostatní rozepsaná pole ručního formuláře zůstávají zachovaná. |
| „Najdi veřejné trasy v okolí do 10 km“ | Hledání kolem aktuálního startu, nejvýše 20 výsledků, volitelné délky a řazení Rating/Distance/Newest. Start se navazujícím příkazem nemění. |
| „Smaž tuto trasu“ | Nejdřív zobrazí konkrétní potvrzení; smazání proběhne až po tlačítku „Ano, smazat trasu“. |

`POST /api/ai/command` přijímá `{ prompt, context: { candidateCount, selectedIndex?, currentRoute?, savedRouteId?, start? } }`. `currentRoute` má tvar `SaveRouteRequest`; jde o snímek skutečného návrhu z UI, který pro model zůstává skrytý. Odpověď `AiCommandResponse` obsahuje `status` (`Completed`, `NeedsClarification`, `RequiresLogin`, `RequiresConfirmation`), `message`, `action` a dle operace `selectedIndex`, `savedRouteId`, `route`, `routes` nebo `confirmationToken`. Model dodává pouze hodnoty konkrétního příkazu (číslo varianty, název, známku, filtry); nemůže dodávat ID uživatele/trasy, geometrii, souřadnice ani URL. Neznámé/duplicitní argumenty a nepovolené nástroje se odmítají. Samotný text modelu bez nástroje nikdy není důkazem provedení – odpověď výslovně uvádí „Příkaz nebyl proveden“.

Výběr a veřejné hledání nevyžadují přihlášení. Ostatní příkazy vyžadují aktuální identitu; původní cookie/bearer se posílá pouze ověřenému lokálnímu MCP endpointu, nikdy Ollamě. HTTP klient MCP nepoužívá sdílený CookieContainer ani automatická přesměrování. Každý zápisový MCP nástroj sám načítá identitu z autentizovaného HTTP kontextu a v aplikačních službách znovu ověřuje viditelnost/vlastnictví. Přímý anonymní MCP zápis není povolen.

`POST /api/ai/command/confirm` přijímá `{ confirmationToken }`, model znovu nevolá. Token chráněný Data Protection váže konkrétní smazání na uživatele, ID trasy a expiraci 2 minuty; při provedení se vlastnictví kontroluje znovu. Token se neukládá do browser storage; změna trasy/účtu, jiný příkaz, zrušení nebo odchod ze stránky potvrzení v UI zneplatní. Přímý MCP nástroj `delete_route` je označený jako destruktivní a jeho externí klient musí předem získat souhlas uživatele.

Frontend drží nejvýše šest posledních výměn pouze v komponentě a rozepsaný příkaz v paměťovém `PlanState` pro návrat z přihlášení; nic automaticky neopakuje. Po změně trasy/revize/účtu nepoužije opožděnou odpověď a nepřepíše nový výběr. Manuální a AI zápisy jsou v dané obrazovce vzájemně blokované během zpracování. Při timeoutu/síťové chybě mohl zápis už proběhnout: před opakováním uživatel ověří detail nebo uložené trasy. Přepočet zastávek musí být potvrzený před AI uložením. Historie panelu se neposílá modelu; navázání vychází z aktuálního kontextu, ne z libovolné starší konverzace.

V `.env` lze pro Compose změnit `OLLAMA_BASE_URL` a `OLLAMA_MODEL` podle `.env.example`. Pro běh API přes `dotnet run` slouží nastavení `Ai:Ollama` a `Ai:McpEndpoint` z tabulky 5.5. Ollama model musí být dostupný z procesu API; `localhost` uvnitř kontejneru označuje kontejner, proto Compose používá `host.docker.internal`. Připojení k Ollamě nevyžaduje lokální API klíč. MCP URL se konfiguruje na serveru, není součástí promptu ani klientského požadavku.

Bez Ollamy lze použít ruční plánování. Bez ORS klíče se i v AI režimu používají syntetické demo okruhy, nikoli reálné cesty (viz 5.3). Pro testy AI se používají řízené falešné odpovědi modelu; běžné `dotnet test` proto nevyžaduje Ollamu, ale integrační testy vyžadují Docker.

### 5.9 Diagnostika, společné ověření a zadávání práce agentům

**macOS / Linux:**

```bash
./doctor.sh
./verify.sh
```

**Windows (Windows PowerShell 5.1 nebo PowerShell 7):**

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\doctor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
```

Skripty lze spustit z libovolného pracovního adresáře pomocí jejich cesty; samy zvolí kořen repozitáře. `--help` / `-Help` vypíše aktuální přepínače bez požadavku na běžící služby.

`doctor` kontroluje vybrané .NET SDK i oba runtime 10, Docker daemon, Compose a syntaxi Compose konfigurace. Dále hlásí dostupnost databázového kontejneru, odpověď API `/health`, dostupnost modelu v Ollamě a zjištěný režim generování tras. Neověřitelný routing či nerozpoznanou odpověď Ollamy označí `UNKNOWN`. HTTP kontroly běží z hostitelského počítače s časovým limitem 5 sekund; neprokazují komunikaci API kontejneru s Ollamou ani správnou AI inference. Kontroly mají stavy `OK`, `WARN`, `FAIL`. Chyby nástrojů končí návratovým kódem 1; nedostupné API/DB/Ollama jsou při běžné předstartovní diagnostice varování. Pro povinnou připravenost konkrétní integrace použijte:

```bash
./doctor.sh --require-backend --require-ai
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\doctor.ps1 -RequireBackend -RequireAi
```

`verify` vyžaduje dostupný Docker pro Testcontainers. Sestaví celou `Trasy.sln` včetně frontendu a importéru a potom spustí celou testovací sadu bez opakovaného sestavení. Existující test hlídá, že `docs/openapi.json` odpovídá backendu. Běžící aplikace ani Ollama k těmto testům potřeba nejsou. Úspěch se hlásí pouze po úspěšném dokončení všech kroků; chyba buildu, testů či prostředí vrací nenulový kód.

Ověření **nepřegenerovává OpenAPI**. Pokud je zděděná proměnná `UPDATE_OPENAPI=1`, `verify` skončí s chybou, aby test nemohl přepsáním kontraktu skrýt nesoulad. Záměrnou regeneraci proveďte samostatně podle sekce 2.4, proměnnou poté odstraňte a ověření zopakujte.

Při více instalacích .NET zadejte konkrétní spustitelný soubor. Například na Macu s Microsoft instalací mimo Homebrew:

```bash
./doctor.sh --dotnet /usr/local/share/dotnet/dotnet
./verify.sh --dotnet /usr/local/share/dotnet/dotnet
```

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\doctor.ps1 -DotnetPath 'C:\Program Files\dotnet\dotnet.exe'
```

Skripty neinstalují software, nestartují služby, nemění databázová data aplikace, neprovádějí git operace ani nevypisují tajné hodnoty. `verify` vytváří běžné výstupy buildu/testů a Testcontainers používá vlastní dočasné databáze. Unixová diagnostika používá běžné nástroje `sh`, `awk` a `curl`; PowerShell varianta využívá vestavěné HTTP a JSON příkazy. Sdílená implementace kontrol je v `scripts/check-common.sh` a `scripts/Check-Common.ps1`, konzervativní rozpoznání odpovědi Ollamy pro Unix v `scripts/check-ollama-tags.awk`; znalosti projektu zůstávají v tomto README.

Při změně API, DB, infrastruktury nebo více vrstev spouští hlavní agent společné ověření po integraci práce specialistů. Pro malou frontendovou změnu stačí build frontendu a kontrola dotčeného scénáře v prohlížeči. U čisté dokumentace stačí kontrola obsahu, odkazů a diffu. Neprovedené nebo blokované kontroly musí být uvedené v reportu; úspěšný build sám nepotvrzuje správné chování UI ani živého modelu.

Pro zadání úkolu lze použít tuto stručnou šablonu:

```text
Cíl: Jaké chování má uživatel získat?
Rozsah: Které části projektu se mají upravit?
Hotovo, když: Konkrétní ověřitelné podmínky včetně důležitého chybového stavu.
Ověření: Které existující testy nebo uživatelský scénář to prokážou?
Omezení: Relevantní závislosti a věci mimo rozsah.
```

**Projektové skills** jsou opakovatelné postupy, které může Codex vybrat podle úkolu nebo je lze vyvolat jménem v zadání:

| Skill | Použití |
|---|---|
| [`trasy-api-change`](.agents/skills/trasy-api-change/SKILL.md) | Změna REST API, testů a OpenAPI kontraktu. |
| [`trasy-leaflet-ui`](.agents/skills/trasy-leaflet-ui/SKILL.md) | Práce na Blazoru a Leafletu podle existujícího API. |
| [`trasy-ai-mcp`](.agents/skills/trasy-ai-mcp/SKILL.md) | AI plánování, MCP a rozlišení řízených testů od živého modelu. |

Například: „Použij `$trasy-ai-mcp` a ověř zpracování neplatné odpovědi modelu.“ Skills doplňují `AGENTS.md` a README; nemění přidělený rozsah ani oprávnění. Codex je načítá z `.agents/skills/`; pokud se nová skill nezobrazí, začněte novou relaci nebo restartujte klienta.

**CI:** [`.github/workflows/ci.yml`](.github/workflows/ci.yml) se spouští při pushi do větve `dev`, při otevření, aktualizaci nebo znovuotevření pull requestu do libovolné větve a ručně. Linux sestaví celou solution a spustí všechny testy přes `verify.sh`, včetně skutečného PostGIS v Testcontainers a kontroly OpenAPI. Windows sestaví celou solution a spustí pouze unit testy bez Dockeru. Testy používají řízené odpovědi AI; neověřují živou Ollamu, ORS ani chování UI v prohlížeči.

Další etapa: automatizované uživatelské a AI scénáře.

---

### 5.10 Produkční stack jedním příkazem

Výchozí `compose.yaml` sestavuje **db + api + web**. Frontend se publikuje v Release a Caddy poskytuje statické soubory i proxy `/api/*` a `/health` do API. Prohlížeč používá API na stejném originu (`ApiBaseUrl: "/"`), nikoli `localhost:5073`. DB/API nemají veřejné porty; `/mcp` a `/swagger` proxy nepublikuje. Ollama **zůstává nativně na hostiteli**, není službou Compose.

**Jednorázové nastavení:** do svého `.env` doplňte vlastní silné `POSTGRES_PASSWORD` (doporučeno alespoň 16 náhodných znaků; bez hodnoty Compose odmítne start). Vzor je `.env.example`; existující `.env` s klíčem ORS nepřepisujte. Heslo s `$` uveďte v `.env` v jednoduchých uvozovkách. API a importér předávají heslo odděleným `DatabaseConnectionPassword` a bezpečně skládají Npgsql connection string, takže interpunkce nemění jeho parametry. Heslo zůstává mimo Git a není součástí obrazu; rozbalené `docker compose config` může obsahovat tajné hodnoty, proto sdílejte jen výstup `config --quiet`.

Spusťte Ollamu a jednou stáhněte `qwen3:8b` (`ollama pull qwen3:8b`). Pak:

```bash
docker compose up -d
```

První start chybějící obrazy sestaví. Web otevřete na **http://localhost:8080**; Docker Desktop musí běžet. Pro čekání na healthcheck použijte `docker compose up -d --wait`. Po změně zdrojů je nutné **`docker compose up -d --build --wait`**; samotné `up` existující obrazy automaticky nepřestavuje. API se spouští v Production, aplikuje migrace, ale **nevytváří demo účty ani POI**. Uživatel se musí zaregistrovat. Bez ORS klíče zůstává syntetický generátor; přepočet zastávek vyžaduje ORS. Bez běžící Ollamy funguje ruční režim, AI hlásí nedostupnost. Zdravý stack neznamená automaticky zdravý externí model.

Produkční projekt má název `trasy-production`, vlastní volumes `trasy-production_db`, `trasy-production_keys`, `trasy-production_caddy-data` a `trasy-production_caddy-config`. Stávající vývojový projekt `trasy` a jeho data se nemažou ani automaticky nepřesouvají. Změna hesla v `.env` **nemění heslo již inicializované databáze** – rotaci proveďte také v PostgreSQL. Nedělejte reset volumes jen kvůli změně konfigurace.

**Veřejné HTTPS:** nastavte DNS své domény na server a zpřístupněte porty 80/443. Do `.env` patří například:

```dotenv
SITE_ADDRESS=trasy.example.cz
WEB_BIND_ADDRESS=0.0.0.0
WEB_HTTP_PORT=80
WEB_HTTPS_PORT=443
REQUIRE_HTTPS=true
```

Pak znovu spusťte Compose s přestavbou. Caddy automaticky vyřídí a obnovuje certifikát; jeho data musí zůstat v persistentním volume. `REQUIRE_HTTPS=true` vynutí Secure cookie i za TLS proxy. Výchozí localhost HTTP slouží pro lokální ověření, publikuje porty pouze na `127.0.0.1` a tuto hodnotu nechává false. Veřejné nasazení vyžaduje také `WEB_BIND_ADDRESS=0.0.0.0`. Automatické veřejné TLS nelze ověřit bez skutečné domény a příslušného DNS/portů.

Produkční baseline zachovává HttpOnly/Lax cookie, nová hesla vyžadují alespoň 6 znaků a zavádí globální rozpočty **120 auth požadavků/min** a **30 POST AI/planning požadavků/min za API instanci**, bez fronty (429 + Retry-After). Nejde o per-IP limit; nedůvěřujeme libovolným forwarded hlavičkám proxy. Limity lze měnit `Security__AuthRequestsPerMinute` / `Security__ExpensiveRequestsPerMinute`. Při více instancích musí být limit sdílený; platí i dřívější požadavek na sdílený Nominatim limiter. Potvrzování e-mailů, služba rozesílání e-mailů a automatické zálohy nejsou tímto nasazením zavedené.

**Ollama na hostiteli:** API používá `http://host.docker.internal:11434` (lze změnit `OLLAMA_BASE_URL`). Compose obsahuje `host-gateway` i pro Linux. Na Linuxu musí Ollama naslouchat na rozhraní dostupném z Dockeru, nestačí výchozí loopback; `OLLAMA_HOST` nastavte na příslušnou hostitelskou adresu a přístup omezte na Docker síť/firewall, nepublikujte port 11434 do internetu. Přesné nastavení podle OS a kontrolu skutečného využití GPU pomocí `ollama ps` popisuje [oficiální FAQ Ollamy](https://docs.ollama.com/faq). Na macOS Docker Desktop nepředává GPU Ollamě v kontejneru, proto nativní proces zachováváme.

**POI a údržba:** nový produkční volume je prázdný. Stažený `.pbf` vložte do `data/osm/` a import spusťte kontejnerově bez zveřejnění DB portu:

```bash
docker compose --profile tools build importer
docker compose run --rm importer /data/czech-republic-latest.osm.pbf
```

Importér používá stejnou databázi a heslo a vstupní data má read-only. Před importem existujících dat vytvořte zálohu; vlastní import je aktualizace POI, nikoli migrace uživatelů/uložených tras z vývojové DB.

```bash
# Záloha databáze (soubor obsahuje uživatelská data, uchovávejte jej bezpečně)
docker compose exec -T db pg_dump -U trasy -d trasy > trasy-backup.sql
# Stav a bezpečný health probe
docker compose ps
curl http://localhost:8080/health
# Diagnostika produkce z hostu
./doctor.sh --compose-file compose.yaml --api-url http://localhost:8080 --require-backend --require-ai
# Zastavení bez smazání persistentních dat
docker compose down
```

`doctor` na Windows přijímá ekvivalentně `-ComposeFile compose.yaml -ApiUrl http://localhost:8080`. Běžné `verify` validuje oba Compose soubory; pro kontrolu produkční syntaxe používá pouze v podřízeném příkazu zástupné heslo a nic s ním nespouští, takže CI nepotřebuje produkční tajné hodnoty. Vývojové start/stop skripty nadále používají `compose.development.yaml`, API `localhost:5073` a DB `localhost:5433`; ruční Blazor běží přes `dotnet run` jako dříve. Produkční a vývojový stack mohou běžet souběžně.

## 6. Pro frontend tým (rychlý start)

Tato sekce je psaná tak, aby ji šlo předat AI agentovi („přečti si README sekci 6 a AGENTS.md“). Backend dělat nemusíte – stačí ho spustit a volat jeho API.

### 6.1 Jednorázová příprava
1. Nainstalujte **Docker Desktop** (<https://www.docker.com/products/docker-desktop/>), jednou ho spusťte a počkejte na „Engine running“.
   - **Mac s Apple Silicon (M1–M4)**: v Docker Desktop → Settings → General zapněte „Use Rosetta for x86_64/amd64 emulation on Apple Silicon“ (bývá zapnuto). Databázový image existuje jen pro amd64 a běží emulovaně – funguje, jen první start je pomalejší.
2. Nainstalujte **.NET SDK 10.0.404** (<https://dotnet.microsoft.com/download/dotnet/10.0>) – potřeba pro Blazor.
3. Naklonujte repozitář a v jeho složce jednou spusťte `git config core.hooksPath .githooks` (zapne kontrolu README před commitem).

### 6.2 Spuštění backendu
- **Windows**: dvojklik na `start-backend.cmd` (agent: `powershell -ExecutionPolicy Bypass -File .\start-backend.ps1`).
- **macOS / Linux**: `./start-backend.sh`.
- První spuštění trvá několik minut (stahují se image). Skript sám spustí Docker Desktop, pokud neběží, a na konci vypíše adresy.
- Ověření: <http://localhost:5073/swagger> se otevře. **Zastavení**: `stop-backend.cmd` / `./stop-backend.sh`. **Smazání všech dat** (vrátí demo data): `docker compose -f compose.development.yaml down -v`. **Logy**: `docker compose -f compose.development.yaml logs -f api`.
- Demo účty, heslo `Demo123!`: `demo@trasy.demo`, `anna@trasy.demo`, `petr@trasy.demo`. Demo data jsou kolem **Hradce Králové** (50.2092, 15.8328) – tam zkoušejte generování a hledání tras.
- Import POI z OSM ani klíč k openrouteservice pro práci na UI **nepotřebujete** (bez klíče se generují jednoduché demo okruhy).

### 6.3 Kde psát kód
- Frontend je v **`src/Trasy.Web`** (Blazor WebAssembly standalone) a už je součástí `Trasy.sln`.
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
- Kategorie POI: `nature`, `viewpoint`, `historic`, `culture`, `water`, `food` (vhodné pro ikonky / filtry). Odpověď obsahuje max. 50 POI, celkový počet je `poiCount`; generování nejprve vrací POI zvolených kategorií (`preferences`), přepočet zvolené zastávky, pak POI zvolených kategorií a nakonec další nejbližší (ADR-042).
- Výčty se posílají jako text: `activityType` = `Hiking`, `sort` = `Rating` | `Distance` | `Newest`.

### 6.6 Typické obrazovky → endpointy
| Obrazovka | Endpointy |
|---|---|
| Naplánovat výlet | `POST /api/planning/generate` → zobrazit kandidáty (seřazené, `score`, `pois`) → „Uložit“ = `POST /api/routes` s `geometry`, `distanceMeters`, `durationSeconds` vybraného kandidáta |
| Přepočet zastávek | `POST /api/planning/recalculate` s původní `geometry`, `stopIds`, cílovou délkou a preferencemi → nová `route` a `orderedStopIds`; vyžaduje ORS |
| Trasy v okolí | `GET /api/routes/public?lat=…&lon=…&radiusKm=10&sort=Rating` |
| Detail trasy | `GET /api/routes/{id}` (obsahuje `isFavorite`, `myRating`, `averageRating`) |
| Moje trasy | `GET /api/routes/mine`; zveřejnit/přejmenovat `PATCH /api/routes/{id}` `{ "isPublic": true }`; smazat `DELETE` |
| Hodnocení / oblíbené | `PUT /api/routes/{id}/rating` `{ "value": 1–5 }`; `PUT`/`DELETE /api/routes/{id}/favorite`; seznam `GET /api/favorites` |

**Frontendové obrazovky:** `/ulozene` (vlastní seznam), `/trasy/{id}` (mapa, POI a správa vlastní trasy), `/komunita` (veřejné hledání kolem startu vybraného adresou/mapou/polohou), `/oblibene` (oblíbené přihlášeného uživatele). Odkazy jsou v horní navigaci a kartách. Zveřejnění je součástí formuláře správy; smazání vyžaduje druhé potvrzení. Hodnocení cizí veřejné trasy lze vytvořit, změnit i zrušit. Chyby a prázdné výsledky mají vlastní stav a opakování načtení.

### 6.7 Chyby
Všechny chyby mají formát ProblemDetails: `{ "status", "title", "detail" }`, validační `400` navíc `"errors": { "pole": ["zpráva"] }` – zobrazte zprávy u příslušných polí. `401` = přihlásit se, `403` = nepatří vám, `404` = neexistuje nebo je soukromá, `502`/`503` = problém s routing službou (zkusit později).

### 6.8 Stav funkcí a omezení
- Vyhledání adresy/místa, kliknutí do mapy i aktuální poloha jsou dostupné v zadání výletu. AI umí určit start z názvu v promptu přes serverový geocoding.
- Detail, uložení a zveřejnění tras, komunitní hledání, oblíbené a hodnocení byly ověřeny v Chrome nad místním API a dočasným PostGIS.
- AI podporuje navazující výběr, ukládání, komunitní operace a správu aktuální trasy (5.8); obecný vícetahový chat s pamětí starších plánů a změna parametrů generování navazující větou nejsou implementované.
- Ranking již zohledňuje hustotu a pokrytí kategorií; zbývá vyhodnotit nastavené váhy na reprezentativní sadě skutečných tras.

### 6.9 Když něco nefunguje
| Problém | Řešení |
|---|---|
| Skript hlásí obsazený port 5073 nebo 5433 | Jiný program ho používá (např. `dotnet run` API). Zastavte ho, nebo `docker ps` a zastavte cizí kontejner. |
| V prohlížeči „CORS error“ / „Failed to fetch“ | Běží backend? Volá FE přesně `http://localhost:5073`? Má request `CookieHandler`? FE musí běžet na `localhost` (ne IP adrese). |
| Po přihlášení `401` | Chybí `?useCookies=true` u loginu nebo `CookieHandler` u requestu. |
| Frontend se zasekne na „97 %“ načítání | Dev server běží se starým buildem. Zastavte `dotnet run` (Ctrl+C), spusťte znovu a v prohlížeči dejte Ctrl+F5. |
| Divná / stará data | `docker compose -f compose.development.yaml down -v` a znovu `start-backend`. |
| Mac: DB nenaběhne, hláška o `platform` / `amd64` / `exec format error` | Zapněte Rosetta emulaci (6.1) a restartujte Docker Desktop. |
| Build frontendu na Windows padá s `ApplyCompressionNegotiation … An item with the same key has already been added` | Cesta byla zadaná s malým písmenem disku (`d:\Trasy\...`). Spusťte build z kořene repozitáře s relativní cestou: `dotnet build src/Trasy.Web`. |
| Commit odmítnut hláškou o README | Přidejte do README (sekce 4, Changelog) řádek o změně a `git add README.md`. Commit zprávy **anglicky**. |
