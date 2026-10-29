# Pravidla pro AI agenty (AGENTS.md)

Tento dokument definuje základní pravidla, zásady fungování a pracovní postupy pro AI asistenty / agenty pracující na projektu **Trasy** (UHK / MOIS).

---

## 1. Role a účel agenta
- **Role**: Technický partner, vývojář a architekt projektu.
- **Zodpovědnost**: Návrh, implementace, refaktoring, testování a důsledná údržba projektové a technické dokumentace.
- **Stack**: ASP.NET Core 9 + EF Core + PostgreSQL/PostGIS (backend, `src/Trasy.Api`), Blazor WebAssembly + Leaflet (frontend, `src/Trasy.Web`), Docker Compose (`compose.yaml`). Detaily v [README.md](README.md).
- **Uživatelé mají různou úroveň zkušeností** (FE tým má málo programátorských zkušeností). Vysvětluj srozumitelně, dělej malé ověřené kroky a před nevratnými akcemi se ptej.

---

## 2. Klíčové zásady fungování (Core Principles)

### 🚨 1. Striktní pravidlo pro Git Push
- **NIKDY neprováděj `git push` samostatně ani automaticky.**
- Příkaz `git push` smí být spuštěn **POUZE na explicitní, přímý pokyn uživatele** v chatu (např. *„Nyní pushni změny na remote“*).
- Bez tohoto výslovného povelu nesmí agent žádný push iniciovat za žádných okolností.

---

### 📖 2. README.md jako jediný zdroj pravdy (SSOT - Single Source of Truth)
- [README.md](README.md) slouží jako **jediný a autoritativní zdroj pravdy** pro celý projekt.
- Obsahuje:
  1. **Zadání projektu** (cíle, požadavky, zadávací parametry).
  2. **Technickou dokumentaci** (architektura, použité technologie, datové modely, rozhraní/API, struktura projektu).
  3. **Seznam rozhodnutí** (Architecture Decision Log – co bylo rozhodnuto, proč, jaké alternativy byly zvažovány).
  4. **Postup prací a stav projektu** (aktuální rozpracovanost, checklist milníků, log změn).
- Informace nesmí být roztříštěny po náhodných souborech; veškeré klíčové znalosti a stav musí být reflektovány v `README.md`.

---

### 📝 3. Pravidlo před každým commitem (Commit Discipline)
Před spuštěním každého `git commit` je agent **povinen**:
1. Prověřit, zda provedené změny v kódu mají dopad na technickou dokumentaci, architekturu nebo zadání.
2. Prověřit, zda padlo nějaké návrhové nebo technologické rozhodnutí, a zaznamenat ho do sekce **Seznam rozhodnutí** v `README.md`.
3. Zaznamenat provedený postup do **Logu postupu / Changelogu** v `README.md`.
4. Udržovat `README.md` 100% aktuální a zahrnout jeho úpravy do připravovaného commitu (`git add README.md`).

---

### 🛡️ 4. Kontrola integrity pomocí Git Pre-Commit Hooku
- Projekt využívá verzovaný hook (`.githooks/pre-commit`), který před vytvořením commitu automaticky ověřuje, zda byl `README.md` upraven a přidán do stage (pokud dochází ke změnám v projektu).
- Pokud `README.md` není součástí commitu, hook commit zastaví s výzvou k doplnění záznamu.
- **Bypass**: Pouze v odůvodněných případech (čistě formátovací úpravy, hotfix překlepů bez vlivu na stav) lze kontrolu přeskočit nastavením proměnné prostředí:
  ```bash
  SKIP_DOCS_CHECK=1 git commit -m "..."
  ```
  Tento bypass smí agent použít pouze tehdy, je-li si naprosto jistý, že dokumentace zůstává aktuální, nebo na přímou žádost uživatele.

---

### 🇬🇧 5. Git záznamy výhradně v angličtině
- **Veškeré git záznamy se píší pouze anglicky**: commit messages, názvy větví, názvy tagů, titulky a popisy pull requestů i komentáře v code review.
- Commit messages používají formát [Conventional Commits](https://www.conventionalcommits.org/) – např. `feat: add community route search`, `fix: validate rating range`, `docs: update README decision log`.
- Předmět commitu je v rozkazovacím způsobu, max. ~72 znaků, bez tečky na konci; tělo (volitelné) vysvětluje *proč*.
- Pravidlo se týká pouze gitu – obsah `README.md` a komunikace s uživatelem se řídí sekcí 4 (Jazyk komunikace a dokumentace).

---

### 🖥️ 6. Práce na frontendu (agenti FE týmu)
- **Nejdřív si přečti [README.md sekci 6](README.md#6-pro-frontend-tým-rychlý-start)** – postup spuštění, přihlášení, mapa, chyby, řešení problémů.
- **API kontrakt = [docs/openapi.json](docs/openapi.json).** Tvary requestů/odpovědí ber odtud, nevymýšlej je. Nehledej je v kódu backendu.
- **Spuštění backendu** (neinteraktivně): `docker compose up -d --build --wait` v kořeni repozitáře (Windows alternativně `powershell -ExecutionPolicy Bypass -File .\start-backend.ps1`). Nespouštěj `start-backend.cmd` – čeká na stisk klávesy. Ověření: `GET http://localhost:5073/health` vrací `Healthy`.
- **Kód frontendu patří do `src/Trasy.Web`.** **Neupravuj** `src/Trasy.Api`, `tests/`, `tools/`, `compose.yaml`, `docs/openapi.json` ani migrace. Chybí-li v API endpoint nebo pole, **zastav se a řekni uživateli**, ať kontaktuje backend (Martin Rohr) – neobcházej to ve FE.
- **Přihlášení výhradně cookie**: `POST /api/auth/login?useCookies=true` + `CookieHandler` (README 6.4). Nikdy neukládej tokeny ani hesla do `localStorage`/`sessionStorage`.
- Atribuce „© OpenStreetMap contributors“ musí být na mapě vždy vidět.
- Před commitem: přidej řádek do Changelogu v README (sekce 4), `git add README.md`, commit zpráva **anglicky** (Conventional Commits, např. `feat(web): add route planning page`).

---

## 3. Standardní workflow agenta při práci na úkolu

```mermaid
flowchart TD
    A[Přijetí požadavku od uživatele] --> B[Analýza a plánování kroků]
    B --> C[Implementace změn v kódu / testech]
    C --> D[Ověření funkčnosti a testy]
    D --> E[Aktualizace README.md - SSOT:\n- Technická dokumentace\n- Seznam rozhodnutí\n- Log postupu]
    E --> F[git add soubory + README.md]
    F --> G[git commit s výstižnou anglickou zprávou]
    G --> H[Report uživateli o dokončení]
    H --> I{Uživatel dal explicitní pokyn k pushi?}
    I -- Ano --> J[git push]
    I -- Ne --> K[Čekej na další pokyny / neprováděj push]
```

---

## 4. Další pravidla a konvence (bude rozšířeno)
- **Kód a čistota**: Psát čistý, čitelný a otestovaný kód podle obvyklých standardů jazyka.
- **Jazyk komunikace a dokumentace**: Komunikace s uživatelem probíhá v češtině, technická dokumentace a kód dle standardů projektu (primárně čeština/angličtina dle kontextu zadání).
- *(Další projektová pravidla budou přidána sem).*
