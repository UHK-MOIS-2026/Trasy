---
name: trasy-api-change
description: Změň REST API projektu Trasy včetně validace, autorizace, regresních testů a aktuálního OpenAPI kontraktu. Použij při úpravě endpointu nebo veřejného DTO; pro samotné napojení frontendu použij trasy-leaflet-ui.
---

# Změna API a kontraktu Trasy

Přečti [pravidla](../../../AGENTS.md) a [README](../../../README.md), zejména sekce 2.4 a 5.4. Všechny příkazy spouštěj z kořene repozitáře s vybraným SDK 10.0.404.

- Nejprve popiš vstup, očekávanou odpověď a chybový stav změny. Porovnej je s `docs/openapi.json`; rozliš změnu veřejného kontraktu od interní opravy.
- V přiděleném backendovém rozsahu zachovej tenké endpointy a aplikační služby použitelné z REST i MCP. Při zásahu do uživatelských tras ověř také cizího vlastníka a nepřihlášeného uživatele. Změnu sdílené EF entity koordinuj s databázovou rolí.
- Přidej nebo uprav test konkrétního změněného chování. Prostorovou logiku ověř skutečným PostGIS přes existující integrační fixture; in-memory náhrada to neprokazuje.
- Pokud se mění kontrakt, regeneruj jej postupem z README 2.4. Pro jediného zapisovatele použij filtr `FullyQualifiedName=Trasy.Tests.Integration.FrontendIntegrationTests.OpenApiDocument_IsUpToDate`; nespouštěj regeneraci souběžně. `UPDATE_OPENAPI=1` nastav jen pro tento proces a před následnou kontrolou ji odstraň. JSON neupravuj ručně, abys pouze umlčel selhání testu.
- Zkontroluj diff `docs/openapi.json`: nové/odebrané cesty, povinná pole, enumy a statusy musí odpovídat zadání. Dopad na FE předej hlavnímu agentovi; nerozšiřuj si tím vlastnictví FE souborů.
- Po integraci spusť `verify.sh` nebo `verify.ps1` podle README 5.9 bez režimu regenerace. Při chybě prostředí použij `doctor`; neoznačuj přegenerování kontraktu za jeho ověření.

Předej změnu chování, dopad na kontrakt/klienty, skutečné výsledky testů a podklady pro rozhodnutí a changelog. Dokumentaci a git při delegované práci spravuje hlavní agent.
