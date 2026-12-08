# Trasy – výstupní dokumentace

## Funkční analýza

### Big Picture a úvod

Trasy pomáhají turistům naplánovat pěší výlet, když znají start a požadovanou délku, ale ještě nemají vybraný cíl. Aplikace seřadí okruhy podle délky a zajímavých míst v okolí. Turista vybere trasu a zastávky na mapě. Po přihlášení si může výlet uložit nebo ho sdílet s ostatními. Zadání lze vyplnit ručně nebo ho popsat česky pomocí AI.

Například při plánování osmikilometrového výletu z Hradce Králové může turista porovnat délku a čas několika okruhů, vybrat variantu s vyhlídkou a nechat trasu přepočítat přes tuto zastávku. Po zveřejnění najdou výlet i ostatní turisté hledající v okolí stejného startu.

<!-- mermaid-checked: no \n, no em-dash/en-dash, no {} in labels, subgraphs are id["label"], arrows are -->|"label"|, all subgraphs closed by end, ids unique -->
```mermaid
flowchart LR
    guest["Turista bez účtu"] -->|"plánuje a hledá veřejné trasy"| web["Výletník"]
    user["Přihlášený turista"] -->|"ukládá, sdílí a hodnotí"| web
    web -->|"požadavky REST API"| api["Backend API"]
    web -->|"mapové dlaždice"| osmTiles["Dlaždice OpenStreetMap"]
    api -->|"čte a ukládá data"| services["Aplikační logika"]
    services -->|"uživatelé, trasy a POI"| db[("PostgreSQL a PostGIS")]
    api -->|"vyhledání startu"| geo["Nominatim"]
    services -->|"reálné trasy a přepočet"| routing["openrouteservice"]
    services -->|"náhradní návrhy bez ORS"| fallback["Syntetický generátor"]
    osmData["Data OSM z Geofabriku"] -->|"zdroj POI"| importer["Import POI"]
    importer -->|"ukládá vybraná místa"| db
    api -->|"české zadání"| ai["Ollama nebo Groq"]
    ai -->|"návrh volání nástroje"| api
    api -->|"ověřené volání"| mcp["MCP nástroje"]
    mcp -->|"používají stejné funkce"| services
```

### UC model

| Případ užití | Aktér a předpoklad | Průběh a výsledek | Alternativa |
|---|---|---|---|
| UC1 – Naplánovat výlet ručně | Turista | Zadá start, délku a volitelné preference. Dostane seřazené okruhy s odhadem času a zajímavými místy (POI). | Neplatné zadání může opravit. |
| UC2 – Vybrat okruh a zastávky | Turista s návrhy | Porovná okruhy na mapě a může jeden přepočítat přes zvolená POI. | Při nedostupném přepočtu může pokračovat s původním okruhem. |
| UC3 – Vytvořit účet a přihlásit se | Turista bez přihlášení | Zaregistruje se nebo se přihlásí e-mailem a heslem. Potom může pokračovat v rozpracované akci. | Při chybě vidí zprávu a může zadání opravit. |
| UC4 – Uložit a spravovat trasu | Přihlášený turista s vybraným okruhem | Uloží trasu do svého účtu. Jako vlastník ji může upravit, zveřejnit nebo po potvrzení smazat. | Trasu může ponechat soukromou. |
| UC5 – Najít a prohlédnout veřejnou trasu | Turista | Určí oblast a filtry. Ze seznamu otevře detail s mapou, POI a hodnocením. | Při prázdném výsledku změní oblast nebo filtry. |
| UC6 – Přidat trasu do oblíbených nebo ji ohodnotit | Přihlášený turista na cizí veřejné trase | Přidá trasu do oblíbených nebo ji ohodnotí 1–5. | Oblíbenou trasu může odebrat. Hodnocení může změnit nebo zrušit. |
| UC7 – Naplánovat a ovládat výlet pomocí AI | Turista s dostupným AI poskytovatelem | Česky zadá výlet nebo příkaz. AI přes MCP spustí plánování, vybere variantu nebo po přihlášení uloží aktuální trasu. | Při neúplném zadání AI požádá o upřesnění. |

**Uživatelský průchod plánováním (UC1, UC2, UC4)**

| Obrazovka | Hlavní akce uživatele |
|---|---|
| Zadání | Zvolí start adresou, polohou nebo bodem na mapě. Doplní délku a zájmy. |
| Návrhy tras | Na mapě a v seznamu porovná okruhy podle délky, času a míst po cestě. |
| Výběr zastávek | Vybere místa v seznamu nebo na mapě a potvrdí přepočet okruhu. |
| Trasa na mapě | Zkontroluje výsledný okruh a pořadí zastávek. Po přihlášení trasu pojmenuje a uloží. |

## Technický design

### Popis architektury

Frontend je SPA v **Blazor WebAssembly**. Leaflet vykresluje mapu, okruhy a zastávky. Backend je **modulární monolit v ASP.NET Core 10**. REST API a vlastní MCP volají stejné aplikační služby, takže ruční i AI ovládání používají stejná pravidla a běží v jednom nasaditelném backendu. Aplikační služby pracují s databází přes EF Core a s externími službami přes rozhraní.

| Modul | Odpovědnost |
|---|---|
| Identity | Účty, přihlášení a identita uživatele. Prohlížeč používá HttpOnly cookie. |
| Places | Vyhledání startu přes Nominatim a poskytování POI importovaných z OpenStreetMap. |
| RoutePlanning | Výpočet a přepočet pěších okruhů přes openrouteservice. Návrhy řadí podle shody délky a POI. |
| Community | Uložené a veřejné trasy, oprávnění vlastníka, oblíbené a hodnocení. |
| Ai | Zpracování českého zadání přes Ollamu nebo Groq. Backend ověří argumenty a provede povolenou akci přes MCP. |

Backend je členěný na vstupní rozhraní REST a MCP, aplikační služby a přístup k datům a externím poskytovatelům. Například ukládání z formuláře i uložení přes AI používá stejnou službu a řídí se oprávněními přihlášeného uživatele.

**Jak vznikne návrh trasy**

1. Plánovač odešle start a požadovanou délku do openrouteservice a získá několik pěších okruhů.
2. Pro každý okruh vyhledá v PostGIS zajímavá místa do 500 metrů od trasy.
3. Kandidáty seřadí podle shody délky a nabídky zajímavých míst. Skóre zohledňuje hustotu míst i zastoupení kategorií.
4. Pro přepočet si uživatel může vybrat až deset zastávek. Výběr a výslednou geometrii ověří backend.

Tvary požadavků a odpovědí popisuje [kontrakt OpenAPI](openapi.json).

### Doménový / datový model

| Entita | Úloha a vztahy |
|---|---|
| Uživatel | Vlastní uložené trasy a spravuje svá hodnocení a oblíbené. |
| Trasa | Má jednoho vlastníka, geometrii, start, délku, odhad času a viditelnost. |
| Zajímavé místo (POI) | Má polohu a kategorii. Jedno místo může ležet u více tras. Vazba trasa–POI ukládá vzdálenost místa od trasy. |
| Oblíbená trasa a hodnocení | Spojují uživatele s trasou. Každý uživatel může trase dát jedno hodnocení od 1 do 5. |

Soukromou trasu vidí pouze vlastník. Trasy a POI se ukládají do PostgreSQL s PostGIS. Prostorové typy umožňují vyhledat místa v okolí trasy nebo trasy v okolí startu podle vzdálenosti v metrech.

```mermaid
erDiagram
    UZIVATEL ||--o{ TRASA : vlastni
    UZIVATEL ||--o{ HODNOCENI : pridava
    TRASA ||--o{ HODNOCENI : ziskava
    UZIVATEL ||--o{ OBLIBENA_TRASA : uklada
    TRASA ||--o{ OBLIBENA_TRASA : je_v
    TRASA ||--o{ TRASA_POI : propojuje
    POI ||--o{ TRASA_POI : je_v
```

Hodnocení a oblíbené používají dvojici uživatel–trasa jako klíč. Opakované hodnocení tak mění existující známku. Prostorové indexy nad geometrií tras, jejich starty a polohou POI zrychlují vyhledávání podle vzdálenosti.

### Návrh infrastruktury

- **Lokální vývoj** používá Docker Compose pro API a PostGIS. Blazor a Ollama mohou běžet přímo na počítači vývojáře.
- **Vlastní server** může provozovat API, PostGIS a frontend v Docker Compose. Caddy poskytuje frontend a předává požadavky API. Databáze ukládá data do trvalého svazku.
- **Cloudové nasazení** poskytuje frontend přes Cloudflare Workers, API na Renderu a databázi PostgreSQL s PostGIS v Supabase. Worker předává požadavky API pod stejnou doménou jako frontend. Model běží přes Groq.
- **Nasazení a provoz** řídí GitHub Actions. Po úspěšných kontrolách a při povoleném nasazování provede migrace, nasadí backend a potom frontend. Stav API a databáze ověřuje `/health`.

Kontroly v CI sestavují řešení a spouštějí jednotkové a integrační testy. Databázové testy používají dočasný PostGIS. Kontrola OpenAPI porovnává uložený kontrakt s verzí vygenerovanou aplikací.

Konfiguraci a postup popisuje [návod k nasazení](../DEPLOYMENT.md).
