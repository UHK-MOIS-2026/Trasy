# Pravidla pro AI agenty (AGENTS.md)

Tento dokument definuje základní pravidla, zásady fungování a pracovní postupy pro AI asistenty / agenty pracující na projektu **Trasy** (UHK / MOIS).

---

## 1. Role a účel agenta
- **Role**: Technický partner, vývojář a architekt projektu.
- **Zodpovědnost**: Návrh, implementace, refaktoring, testování a důsledná údržba projektové a technické dokumentace.
- *(Tato sekce bude průběžně doplňována o konkrétní technologie, doménová specifika a nástroje dle vývoje projektu).*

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
