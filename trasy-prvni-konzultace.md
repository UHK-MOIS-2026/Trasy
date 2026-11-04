# Route Planner – návrh projektu pro první konzultaci

## 1. High-level popis projektu

Pracovní název projektu: **Route Planner**

Aplikace bude sloužit k plánování pěších výletů. Na rozdíl od klasické navigace, kde uživatel zadává bod A a bod B, uživatel zadá především:

- výchozí místo,
- požadovanou délku trasy,
- druh aktivity,
- případně preferované typy míst.

Systém následně vytvoří několik vhodných tras v okolí, zobrazí je na mapě a doplní informace o zajímavých místech na trase.

Registrovaný uživatel si může trasy ukládat, přidávat je mezi oblíbené, zveřejňovat je a hodnotit veřejné trasy ostatních uživatelů.

Vedle klasického ovládání bude aplikace obsahovat **AI asistenta**, který dokáže aplikaci ovládat pomocí přirozeného jazyka. AI bude prostřednictvím MCP volat stejné aplikační operace, jaké jsou dostupné z běžného UI.

---

## 2. MVP

### Součást MVP

Pro první verzi bude rozsah omezen tak, aby bylo možné implementovat plně funkční jádro aplikace.

| Oblast | Funkcionalita |
|---|---|
| Mapa | Zobrazení interaktivní mapy |
| Plánování | Generování okružních tras |
| Aktivita | Pěší |
| Parametry | Start + požadovaná vzdálenost |
| POI | Zobrazení zajímavých míst v okolí trasy |
| Výsledky | Několik alternativních tras |
| Detail | Délka, odhad času, POI, případně převýšení |

Druhé kolo

| Oblast | Funkcionalita |
|---|---|
| Účet | Registrace a přihlášení |
| Trasy | Uložení trasy |
| Oblíbené | Přidání/odebrání oblíbené trasy |
| Komunita | Zveřejnění trasy |
| Hodnocení | Rating veřejné trasy 1–5 |
| Vyhledávání | Veřejné trasy v okolí |
| AI | Ovládání funkcí aplikace přirozeným jazykem |
| MCP | Vlastní MCP rozhraní nad aplikačními use cases |

### Mimo MVP / pokud zbude čas

- export do GPX / Mapy.com,
- pokročilá integrace počasí.

---

## 3. Základní scénáře bez AI

### 3.1 Scénář A – vygenerování výletu

Uživatel otevře aplikaci a vybere výchozí místo, například Hradec Králové.

Zadá:

```text
Aktivita: Pěší
Vzdálenost: 20 km
Start: Hradec Králové
```

Backend získá několik variant tras, například:

```text
Trasa A – 19,3 km
Trasa B – 20,7 km
Trasa C – 21,1 km
```

Pro každou trasu aplikace zjistí POI v jejím okolí.

Výsledkem může být:

```text
Trasa A
19,3 km
4 h 35 min

Zajímavosti:
- Rozhledna
- Zámek
- Přírodní rezervace
```

Uživatel vybranou trasu otevře na mapě.

---

### 3.2 Scénář B – výběr podle zájmů

Uživatel zadá:

```text
Start: Adršpach

Aktivita:
Pěší

Vzdálenost:
15 km

Zajímá mě:
- příroda
- vyhlídky
- historická místa
```

Systém vygeneruje několik tras a jednotlivým variantám přidělí score.

Například:

```text
Trasa A
14,8 km
6 zajímavých míst
Score: 91 %

Trasa B
15,4 km
4 zajímavá místa
Score: 82 %

Trasa C
14,2 km
3 zajímavá místa
Score: 73 %
```

Routing engine řeší samotný výpočet průjezdné trasy.

**Naše aplikace řeší výběr, obohacení a ranking tras.**

---

### 3.3 Scénář C – komunitní trasy

Uživatel otevře mapu a zvolí možnost:

> Trasy v okolí

Aplikace použije jeho zvolenou pozici a například poloměr 10 km.

Z databáze vyhledá veřejné uložené trasy.

Například:

```text
Okruh kolem Hradce
22,1 km
★★★★☆ 4,4
18 hodnocení

Výlet kolem Labe
31,4 km
★★★★★ 4,8
42 hodnocení
```

Uživatel může:

- zobrazit trasu,
- přidat ji mezi oblíbené,
- ohodnotit ji.

---

### 3.4 Scénář D – vlastní uložená trasa

Uživatel vygeneruje trasu a vybere jednu z nabízených možností.

Klikne na:

> Uložit trasu

Trasa se přiřadí jeho účtu.

Trasa může být:

```text
Private
```

nebo:

```text
Public
```

Soukromá trasa je viditelná pouze vlastníkovi.

Veřejná trasa se může zobrazovat ostatním uživatelům ve vyhledávání komunitních tras.

---

## 4. Scénáře s AI

AI nebude sama generovat geografickou trasu.

AI bude fungovat jako **orchestrátor aplikace**.

```text
Uživatel
   ↓
AI
   ↓
MCP tools
   ↓
Business logika aplikace
   ↓
Routing / databáze / externí služby
```

---

### 4.1 AI scénář A – plánování přirozeným jazykem

Uživatel napíše:

> Chtěl bych dnes jít tak 20 km kolem Hradce. Preferuji přírodu a nějakou vyhlídku.

AI rozpozná přibližně:

```text
activity = hiking
location = Hradec Králové
distance = 20 km

preferences =
[
    nature,
    viewpoint
]
```

Následně AI pomocí MCP zavolá například:

```text
GenerateRoutes(...)
```

Backend vygeneruje alternativy.

AI může odpovědět:

> Našel jsem tři trasy mezi 18,9 a 21,2 km. Doporučil bych druhou variantu, protože vede kolem dvou přírodních lokalit a vyhlídky.

Současně se trasy zobrazí na mapě.

---

### 4.2 AI scénář B – navazující konverzace

Uživatel:

> Ukaž mi raději tu kratší.

AI zavolá:

```text
GetRoute(...)
```

Aplikace zvýrazní konkrétní trasu.

Uživatel:

> Ulož mi ji.

AI zavolá:

```text
SaveRoute(...)
```

Uživatel:

> Přidej ji i do oblíbených.

AI zavolá:

```text
AddFavorite(...)
```

Tím AI skutečně **ovládá aplikaci**, nikoli pouze odpovídá v chatbotu.

---

### 4.3 AI scénář C – hledání komunitních tras

Uživatel:

> Najdi mi nejlépe hodnocenou cyklotrasu kolem Hradce do 40 km.

AI převede požadavek na parametry:

```text
activity = cycling
location = Hradec Králové
maxDistance = 40 km
sort = rating
```

A zavolá:

```text
SearchCommunityRoutes(...)
```

Výsledky se zobrazí na mapě.

---

### 4.4 AI scénář D – počasí?

Pokud bude implementována integrace počasí, uživatel může napsat:

> Která z těch tras je nejlepší na zítřek?

AI může zavolat:

```text
GetWeather(...)
```

A následně spojit:

```text
trasa
+
předpověď
+
délka
+
POI
+
hodnocení
```

Výsledná odpověď může vypadat například:

> Doporučil bych trasu B. Má 24 km, hodnocení 4,7/5 a na dané trase je mezi 10–15 hodinou předpovídána nejnižší pravděpodobnost srážek.

Tato funkcionalita může být zařazena jako rozšíření MVP.

---

## 5. MCP

MCP nebude obsahovat vlastní business logiku.

Bude fungovat jako **AI rozhraní nad aplikací**.

```text
                     ┌───────────────┐
                     │      LLM      │
                     └───────┬───────┘
                             │
                            MCP
                             │
                     ┌───────▼───────┐
                     │  MCP Server   │
                     └───────┬───────┘
                             │
                    Application layer
                             │
        ┌────────────────────┼───────────────────┐
        ▼                    ▼                   ▼
 Route Planning          Community           Users
```

MCP server bude implementovaný v .NET a může být součástí ASP.NET Core backendu.

### Příklady MCP tools

```text
SearchLocation
GenerateRoutes
GetRouteDetail
SearchCommunityRoutes
RateRoute
GetFavorites
GetWeather
```

AI nebude mít přímý přístup k databázi.


```text
AI
 ↓
MCP
 ↓
Application Service
 ↓
Repository
 ↓
PostgreSQL
```

Tím zůstává autorizace a business logika na backendu.

---

## 6. Zdroje dat

Je potřeba rozlišit několik typů dat.

### 6.1 OpenStreetMap

OpenStreetMap bude hlavním zdrojem geografických dat:

- silnice,
- cesty,
- cyklostezky,
- pěší cesty,
- budovy,
- řeky,
- lesy,
- POI,
- další mapové prvky.

---

### 6.2 Routing

Samotný výpočet trasy nebude probíhat přímo nad raw OSM daty.

Použije se routing engine / API, například:

**openrouteservice**

Vstup:

```text
start
activity
target distance
routing parameters
```

Výstup:

```text
geometry
distance
duration
elevation
...
```

---

### 6.3 POI

Zajímavá místa lze pro prototyp získávat z OpenStreetMap přes **Overpass API**.

Příklady OSM tagů:

```text
historic=castle
tourism=viewpoint
natural=peak
tourism=attraction
amenity=restaurant
amenity=cafe
```

Backend následně může zjistit například:

> Jaké POI jsou maximálně 500 metrů od dané trasy?

---

### 6.4 Geocoding

Když uživatel napíše:

> Adršpach

je potřeba převést text na:

```text
latitude
longitude
```

K tomu lze využít například **Nominatim** nebo jiného geocoding providera.

Backend by měl používat abstrakci:

```text
IGeocodingProvider
```

aby bylo možné konkrétní službu později změnit.

---

## 7. Zobrazení mapy

Frontend bude vytvořen jako:

**Blazor WebAssembly**

Mapová část bude implementována pomocí:

**Leaflet**

přes JavaScript interoperability.

Leaflet je knihovna pro interaktivní 2D mapy. Umožní zobrazit rastrové mapové dlaždice, vykreslit alternativní trasy a přidat značky zajímavých míst (POI). Pro tento rozsah aplikace nabízí jednoduché propojení s Blazorem bez potřeby WebGL nebo 3D map.

Pro vývoj a demo použijeme rastrové dlaždice OpenStreetMap. Na mapě musí být vždy viditelná atribuce „© OpenStreetMap contributors“; pro reálný provoz zvolíme poskytovatele dlaždic podle podmínek a očekávané zátěže.

Komunikace:

```text
Blazor WASM
      ↓
JS interop
      ↓
Leaflet
```

Backend vrátí geometrii trasy ve formátu GeoJSON LineString, který Leaflet vykreslí pomocí `L.geoJSON()`:

```text
API
 ↓
GeoJSON
 ↓
Blazor
 ↓
Leaflet
 ↓
vykreslení trasy
```

---

## 8. Uživatelé a autentizace

Registrace uživatele bude obsahovat například:

```text
E-mail
Heslo
Display name
```

Pro správu uživatelů bude použito:

**ASP.NET Core Identity**

Není důvod implementovat vlastní bezpečné hashování hesel a správu uživatelů.

Autentizace bude řešena pomocí:

- cookies, nebo
- JWT,

podle konkrétního způsobu hostování Blazor WASM aplikace a backendu.

---

## 9. Ukládání oblíbených tras

Mezi entitami `User` a `Route` bude vztah M:N.

```text
Favorite
--------
UserId
RouteId
CreatedAt
```

Jeden uživatel může mít mnoho oblíbených tras.

Jednu trasu může mít v oblíbených mnoho uživatelů.

---

## 10. Rating tras

Každý přihlášený uživatel může veřejnou trasu ohodnotit hodnotou například:

```text
1–5
```

Datově:

```text
Rating
------
UserId
RouteId
Value
CreatedAt
UpdatedAt
```

Důležitý databázový constraint:

```text
UNIQUE(UserId, RouteId)
```

Jeden uživatel tedy může mít pro jednu trasu pouze jedno aktuální hodnocení, které může později změnit.

---

## 11. Technologie

| Vrstva | Technologie |
|---|---|
| Frontend | Blazor WebAssembly |
| UI | Razor Components |
| Mapa | Leaflet (rastrové dlaždice OpenStreetMap) |
| FE ↔ BE | REST API / JSON |
| Backend | ASP.NET Core |
| Jazyk | C# / .NET |
| Architektura | Modular Monolith |
| ORM | Entity Framework Core |
| Databáze | PostgreSQL |
| Geografická data DB | PostGIS |
| Auth | JWT |
| Routing | openrouteservice |
| Mapová data | OpenStreetMap |
| POI | OpenStreetMap / Overpass API |
| Geocoding | Nominatim / provider abstraction |
| AI | LLM podporující tool calling |
| AI komunikace | MCP server |
| MCP | C# MCP SDK |
| Volitelně počasí | Open-Meteo |
| Kontejnerizace | Docker / Docker Compose |
| Source control | GitHub / GitLab |
| CI/CD | GitHub Actions / GitLab CI |

---

## 12. Architektura

Projekt bude implementován jako **modulární monolit**.

Microservices nejsou pro rozsah školního projektu nutné.

Navržené moduly:

```text
Backend
│
├── Identity
│   ├── Registration
│   └── Authentication
│
├── RoutePlanning
│   ├── Route generation
│   ├── Route ranking
│   └── Route details
│
├── Places
│   ├── POI
│   └── Geocoding
│
├── Community
│   ├── Public routes
│   ├── Ratings
│   └── Favorites
│
├── AI
│   ├── AI Orchestrator
│   └── MCP
│
└── Integrations
    ├── OpenRouteService
    ├── OSM / Overpass
    ├── Nominatim
    └── Open-Meteo
```

Vše bude stále běžet jako jedna ASP.NET Core aplikace.

Moduly budou představovat logické oddělení jednotlivých oblastí aplikace.

---

## 13. Diagram komunikace

```mermaid
flowchart TB

    U[Uživatel]

    FE[Blazor WebAssembly]
    MAP[Leaflet]

    API[ASP.NET Core REST API]

    AI[AI Orchestrator]
    MCP[MCP Server]

    APP[Application / Business Logic]

    DB[(PostgreSQL + PostGIS)]

    ROUTING[openrouteservice]
    OSM[OpenStreetMap / Overpass]
    GEO[Nominatim]
    WEATHER[Open-Meteo]

    LLM[LLM Provider]

    U --> FE
    FE --> MAP
    FE -->|REST / JSON| API

    API --> APP
    APP --> DB

    APP --> ROUTING
    APP --> OSM
    APP --> GEO
    APP --> WEATHER

    FE -->|AI request| API
    API --> AI
    AI --> LLM
    LLM -->|Tool calls| MCP
    MCP --> APP
```

### Standardní ovládání

```text
User
 ↓
Blazor
 ↓
REST API
 ↓
Application
```

### AI ovládání

```text
User
 ↓
AI chat
 ↓
LLM
 ↓
MCP
 ↓
Application
```

Obě cesty používají stejnou business logiku.

---

## 14. Datový model

```mermaid
erDiagram

    USER ||--o{ ROUTE : creates
    USER ||--o{ FAVORITE : has
    ROUTE ||--o{ FAVORITE : receives

    USER ||--o{ RATING : creates
    ROUTE ||--o{ RATING : receives

    ROUTE ||--o{ ROUTE_POI : contains
    POI ||--o{ ROUTE_POI : belongs_to


    USER {
        uuid Id PK
        string Email
        string DisplayName
        datetime CreatedAt
    }

    ROUTE {
        uuid Id PK
        uuid OwnerId FK
        string Name
        string ActivityType
        double DistanceMeters
        double DurationSeconds
        double ElevationGain
        geometry Geometry
        geography StartLocation
        boolean IsPublic
        datetime CreatedAt
    }

    POI {
        uuid Id PK
        string ExternalId
        string Name
        string Category
        geography Location
        jsonb Metadata
    }

    ROUTE_POI {
        uuid RouteId FK
        uuid PoiId FK
        double DistanceFromRoute
    }

    FAVORITE {
        uuid UserId FK
        uuid RouteId FK
        datetime CreatedAt
    }

    RATING {
        uuid UserId FK
        uuid RouteId FK
        int Value
        datetime CreatedAt
        datetime UpdatedAt
    }
```

---

## 15. Proč PostgreSQL + PostGIS

Pro projekt bude použit:

**PostgreSQL + PostGIS**


Data jsou silně relační:

```text
User
Route
Favorite
Rating
POI
```

Současně aplikace potřebuje prostorové dotazy.

Například:

- najdi veřejné trasy do 10 km od bodu,
- najdi POI maximálně 500 m od trasy,
- najdi trasy protínající určitou oblast,
- najdi trasy poblíž zvolené lokality.

PostGIS je pro podobný typ dat přímo určený.

Trasa může být uložena jako:

```text
LINESTRING
```

Start jako:

```text
POINT
```

POI jako:

```text
POINT
```

---

## 16. Datový tok při generování trasy

```text
Uživatel
    │
    │ 30 km, hiking, Hradec
    ▼
Frontend
    │
    ▼
POST /routes/generate
    │
    ▼
RoutePlanning module
    │
    ├────► Geocoding
    │
    ├────► Routing engine
    │
    └────► POI provider
                 │
                 ▼
          Route candidates
                 │
                 ▼
             Ranking
                 │
                 ▼
        API response / GeoJSON
                 │
                 ▼
              Blazor
                 │
                 ▼
             Leaflet
                 │
                 ▼
                MAP
```

---

## 17. Co je vlastní funkcionalita aplikace

Routing API neřeší celý projekt.

Externí routing engine řeší pouze výpočet průjezdné geometrie.

Naše aplikace bude řešit:

- orchestrace generování více variant,
- vyhledání POI,
- ranking kandidátů podle preferencí uživatele,
- komunitní hodnocení,
- ukládání tras,
- sdílení tras,
- vyhledávání veřejných tras,
- oblíbené trasy,
- AI ovládání celého procesu.

Zjednodušeně:

```text
Routing API
=
Jak se dostanu po cestách?


Naše aplikace
=
Kterou trasu bych si měl vybrat?
```

---

## 18. Big Picture

```text
                     ROUTE PLANNER

                           │
         ┌─────────────────┴──────────────────┐
         │                                    │
   Standard UI                           AI Assistant
         │                                    │
         │                                   MCP
         │                                    │
         └─────────────────┬──────────────────┘
                           │
                    Business Logic
                           │
          ┌────────────────┼────────────────┐
          │                │                │
      Planning         Community         Identity
          │                │                │
          │                │                │
    Routing + POI      Rating/Favorites    Users
          │                │                │
          └────────────────┼────────────────┘
                           │
                 PostgreSQL + PostGIS
                           │
                External Integrations
                           │
           OSM / Routing / Weather
```

---

## 19. Krátké představení projektu na konzultaci

> Vyvíjíme SPA aplikaci pro generování pěších výletů. Uživatel nezadává nutně konkrétní cíl, ale například startovní bod a požadovanou vzdálenost. Backend pomocí routing služby nad OpenStreetMap vytvoří několik možných okruhů, doplní k nim zajímavá místa z OSM a naše logika varianty vyhodnotí a nabídne uživateli. Trasy budou vykreslené přímo v aplikaci. Registrovaní uživatelé si je mohou ukládat, zveřejňovat, přidávat do oblíbených a hodnotit veřejné trasy. Aplikaci bude možné ovládat také přirozeným jazykem. LLM přes náš vlastní MCP server zavolá stejné use cases jako standardní frontend, například generování trasy, její uložení nebo vyhledání komunitních tras. Technologicky počítáme s Blazor WebAssembly, ASP.NET Core, modulárním monolitem a PostgreSQL s PostGIS. Externě budeme používat OpenStreetMap, routing provider a případně počasí.
