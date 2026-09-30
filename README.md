# Trasy (MOIS - UHK)

> **Jediný zdroj pravdy (Single Source of Truth - SSOT)**  
> Tento dokument představuje kompletní technickou dokumentaci, zadání a historii rozhodnutí projektu Trasy. Veškeré změny v kódu, architektuře nebo postupu musí být reflektovány v tomto souboru před každým commitem.

---

## 1. Zadání projektu
- **Předmět**: MOIS (Metody optimalizace informačních systémů / UHK)
- **Téma**: Trasy
- **Cíl projektu**: *(Bude specifikováno podle oficiálního zadání – např. optimalizace tras, plánování cest, grafové algoritmy, analýza dopravních/síťových dat).*
- **Funkční požadavky**:
  - *(Doplní se dle zadání)*
- **Nefunkční požadavky**:
  - *(Doplní se dle zadání)*

---

## 2. Technická dokumentace

### 2.1 Architektura systému
- Přehled architektury a jednotlivých modulů systému.
- *(Bude doplněno po zvolení technologického stacku a návrhu systému).*

### 2.2 Použité technologie
- **Verzování**: Git (s pre-commit hookem pro kontrolu dokumentace)
- **AI Agent pravidla**: [AGENTS.md](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/AGENTS.md)
- *(Programovací jazyk, knihovny a frameworky budou specifikovány).*

### 2.3 Datové struktury a modely
- Popis datového modelu pro reprezentaci tras, uzlů, hran a parametrů optimalizace.

---

## 3. Seznam rozhodnutí (Architecture Decision Log)

Tato sekce eviduje všechna klíčová architektonická, návrhová a procesní rozhodnutí.

| ID | Datum | Rozhodnutí | Kontext a odůvodnění | Důsledky / Stav |
|---|---|---|---|---|
| **ADR-001** | 2026-09-30 | README.md jako jediný zdroj pravdy (SSOT) | Potřeba udržet veškerou dokumentaci, zadání a rozhodnutí na jednom místě bez fragmentace. | Schváleno; povinnost aktualizace před každým commitem. |
| **ADR-002** | 2026-09-30 | Striktní zákaz samostatného `git push` pro agenty | Bezpečnost a kontrola nad vzdáleným repozitářem uživatelem. | Schváleno; push je povolen výhradně na explicitní povel uživatele v [AGENTS.md](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/AGENTS.md). |
| **ADR-003** | 2026-09-30 | Vynucení kontroly dokumentace přes Git Pre-Commit Hook | Prevence zapomenutí aktualizace dokumentace při commitech. | Zaveden hook v `.githooks/pre-commit` kontrolovaný gitem. |

---

## 4. Postup implementace a deník změn (Progress Log)

### Milníky
- [x] **Milník 0**: Inicializace repozitáře, nastavení agentních pravidel ([AGENTS.md](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/AGENTS.md)), SSOT [README.md](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/README.md) a Git hooků.
- [ ] **Milník 1**: Definice přesného zadání a specifikace technologií.
- [ ] **Milník 2**: Návrh datových struktur a základního API/jádra pro trasy.
- [ ] **Milník 3**: Implementace algoritmů a optimalizačních metod.
- [ ] **Milník 4**: Testování, vizualizace a vyhodnocení.

### Záznamy o postupu (Changelog)
- **2026-09-30**:
  - Inicializován git repozitář.
  - Vytvořen [AGENTS.md](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/AGENTS.md) s pravidly pro AI asistenty: zákaz pushování bez explicitního povelu, pravidlo SSOT v README.md, kontrola před commitem.
  - Vytvořen pre-commit hook v `.githooks/pre-commit` nastavený jako výchozí pro repozitář (`core.hooksPath`).
  - Založena základní struktura [README.md](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/README.md) jako SSOT včetně sekcí Zadání, Technická dokumentace, Rozhodnutí a Postup.
  - Přidán základní [.gitignore](file:///Users/janhes/Documents/UHK/Navazující/MOIS/Trasy/.gitignore).

---

## 5. Jak spustit a přispívat do projektu

### Nastavení Git Hooků
Repozitář má předpřipravené hooky ve složce `.githooks`. Po naklonování repozitáře stačí jednorázově spustit:
```bash
git config core.hooksPath .githooks
chmod +x .githooks/pre-commit
```
Hook automaticky zajistí, že žádný commit neprojde bez aktualizace `README.md`.
