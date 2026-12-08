---
name: trasy-ai-mcp
description: Uprav nebo diagnostikuj AI plánování Trasy přes Ollamu a MCP. Použij pro tool calling, validaci modelových argumentů a chyby AI integrace; odděl deterministické testy od živého ověření modelu.
---

# AI plánování a MCP Trasy

Přečti [README 5.8](../../../README.md#58-ai-plánování-přes-ollamu-a-mcp) a [pravidla](../../../AGENTS.md). Prohlédni `src/Trasy.Api/Modules/Ai/` a testy v `tests/Trasy.Tests/Integration/AiPlanningTests.cs`.

- Urči hranici chyby: FE request → `AiPlanningService` → Ollama → validované volání MCP → `PlanningTools` → plánovací služba. Model navrhuje volání, ale spouští jej backend. Nevytvářej cestu, která bere GeoJSON nebo výsledek plánování přímo z textu modelu.
- Zachovej serverem řízený start, počet alternativ a aktivitu podle README. Model nesmí volit serverové URL, připojení k DB ani oprávnění. Změna instrukcí modelu nenahrazuje validaci argumentů v backendu ani autorizaci případné nově přidané operace.
- Oprav konkrétní pozorované selhání. U změn parsování nebo nástrojů přidej řízené případy pro úspěch, upřesnění bez volání plánování a relevantní neplatný/chybný výstup. Existující `AiPlanningTests` ověřují skutečný MCP HTTP transport s falešnou Ollamou a POI; nepotřebují živý model ani Docker.
- Nejprve spusť cíleně `dotnet test tests/Trasy.Tests/Trasy.Tests.csproj --filter FullyQualifiedName~Trasy.Tests.Integration.AiPlanningTests` s vybraným SDK 10.0.404. REST kontrakt řeš podle README 2.4 pouze tehdy, pokud se mění; MCP schéma je samostatné rozhraní a kontroluje se přes nástrojové testy.
- Po integraci patří backendová změna do společného `verify` podle README 5.9. Regenerace OpenAPI a běžné ověření musí běžet odděleně.
- Pokud úkol vyžaduje živý model, ověř připravenost přes `doctor --require-backend --require-ai` (syntaxe podle platformy v README 5.9) a následně skutečný požadavek podle OpenAPI. Hostitelská diagnostika sama neprokazuje spojení API kontejneru s Ollamou. Ověř úplné i neúplné zadání; rozliš demo geometrii a ORS režim. Dostupnost API není důkazem, že se model správně rozhoduje.

Výsledek označ zvlášť jako řízený test, živá inference a případné ověření UI. Předej použité scénáře, výsledky, zbývající omezení a podklady pro README; nevyvozuj spolehlivost modelu z jedné úspěšné odpovědi.
