# Nasazení Trasy: Cloudflare Workers, Render, Supabase a Groq

Tento postup předpokládá, že máte oprávnění spravovat repozitář a jednotlivé účty. Výchozí CI/CD je připraveno, ale jeho aktivaci provedete vy. Větev pro nasazení je `dev`. Přesný stav projektu a architekturu najdete také v [README.md](README.md).

## Důležitá omezení bezplatných služeb

Render Free [uspává službu po 15 minutách](https://render.com/docs/free); probuzení může trvat přibližně minutu. Souborový systém je dočasný, včetně klíčů ASP.NET Data Protection: po uspání/restartu mohou být uživatelé odhlášeni a potvrzovací tokeny neplatné. Render tento tarif nedoporučuje pro spolehlivý produkční provoz. Supabase může [pozastavit neaktivní Free projekt](https://supabase.com/docs/guides/platform/free-project-pausing); data pravidelně zálohujte samostatně. Volání proxy podléhají limitům Workers. Groq Free má omezený počet požadavků a tokenů; skutečné limity ověřte ve svém účtu na [Limits](https://console.groq.com/settings/limits).

Lokální Ollama na vašem počítači není z Renderu dostupná. Pro cloud nastavte Groq, pro lokální vývoj zůstává Ollama. Bez ORS klíče se generují ukázkové trasy; přepočet přes zastávky ORS vyžaduje. Nová DB je prázdná, POI je třeba samostatně importovat.

## 1. Supabase a databázové migrace

1. Na [Supabase](https://supabase.com/) vytvořte Free organizaci a nový projekt, vyberte region a bezpečně si uložte heslo databáze. Pro první ověření použijte novou databázi, nikoli jedinou kopii stávajících dat.
2. V nastavení API vypněte **Data API**: tabulky v `public` obsahují i Identity data a aplikace nepotřebuje Supabase REST. Pokud je nutné Data API používat, je nejprve nutné samostatně nastavit a ověřit oprávnění a RLS. Viz [zabezpečení Data API](https://supabase.com/docs/guides/api/securing-your-api).
3. Podle [PostGIS návodu](https://supabase.com/docs/guides/database/extensions/postgis) povolte rozšíření ve schématu `extensions`. Pokud již existuje, zjistěte jeho umístění a nic nemažte ani nepřesouvejte. Stávající migrace používají nekvalifikované prostorové typy a funkce, proto při umístění do `extensions` nastavte `Search Path=public,extensions`.
4. V **Connect** vyberte Session pooler a opište přesný host, port, databázi a uživatelské jméno. Session pooler používá IPv4, typicky port 5432; přímý Free endpoint může vyžadovat IPv6. Při přímé dostupnosti je vhodný pro migrace, jinak použijte session pooler; transaction pooler nemusí podporovat potřebnou práci se sessions. Viz [připojení Supabase](https://supabase.com/docs/guides/database/connecting-to-postgres).
5. Pro Npgsql nastavte connection string bez hesla, např. `Host=<pooler-host>;Port=5432;Database=postgres;Username=<pooler-user>;SSL Mode=VerifyFull;Search Path=public,extensions`. Skutečné údaje a heslo zadejte do prostředí služby, nikoliv do Git repozitáře. Při připojování ověřte TLS a práva role; tyto hodnoty jsou pouze vzor.
6. Migrace se při povoleném deploymentu provádějí v GitHub Actions před nasazením backendu. Před sloučením každé migrace zkontrolujte SQL a připravte zálohu; automatické provedení nezaručuje nedestruktivnost. Následuje alternativní ruční postup. Automatická migrace při startu hostovaného backendu ani demo seed nejsou zapnuté. Z kořene repozitáře na počítači s SDK 10.0.404 spusťte `dotnet tool restore`. Do prostředí procesu bezpečně nastavte `ConnectionStrings__Default` (Npgsql řetězec bez hesla) a `DatabaseConnectionPassword` (heslo), dále `ASPNETCORE_ENVIRONMENT=Production`, `Database__ApplyMigrationsOnStartup=false`, `Database__SeedDemoData=false`. Nepište hodnoty do sdílené shell historie. Pak:

```bash
dotnet ef migrations list --project src/Trasy.Api
dotnet ef migrations script --idempotent --project src/Trasy.Api --output /tmp/trasy-migrations.sql
# Až po kontrole SQL, záloze a vašem rozhodnutí migraci provést:
dotnet ef database update --project src/Trasy.Api
```

U existující databáze ověřte i historii `__EFMigrationsHistory` a vlastnictví tabulek. Nikdy nepoužívejte reset volumes, `EnsureDeleted`, `database drop` ani `DROP EXTENSION ... CASCADE` jako součást deploymentu.

### Ruční import POI do Supabase

Jakmile je [workflow importu](.github/workflows/import-pois.yml) dostupné ve výchozí větvi repozitáře, otevřete **GitHub → Actions → Import production POIs → Run workflow**, vyberte větev `dev` a zaškrtněte potvrzení importu. Workflow používá existující secrets `SUPABASE_MIGRATION_CONNECTION` a `SUPABASE_MIGRATION_PASSWORD`. Zkontrolujte, že míří do databáze použité na Renderu.

Import stáhne aktuální extrakt ČR z Geofabriku. Body přidá nebo aktualizuje podle OSM ID, zachová dříve uložené body a přepočítá vazby na uložené trasy v jedné transakci. Čekající migrace musí nejprve provést běžné nasazení. Import a produkční deployment neběží souběžně. Po úspěchu ověřte v Supabase SQL Editoru počet importovaných bodů pomocí `SELECT COUNT(*) FROM public.pois WHERE external_id LIKE 'osm:%';`. Aktualizaci provedete stejným ručním spuštěním.

## 2. Render: backend

V [Render](https://render.com/) vytvořte Web Service na Free plánu a připojte GitHub repozitář s větví `dev`. Runtime zvolte Docker, build context kořen repozitáře a Dockerfile `src/Trasy.Api/Dockerfile`; health check path `/health`. Při vytvoření služby může poskytovatel zahájit první deploy: pokračujte teprve, až se rozhodnete jej povolit. Nastavte automatické deploye dle části GitHub Actions níže, aby testy předcházely nasazení a nevznikaly duplicity.

V Render → Environment nastavte alespoň `ASPNETCORE_ENVIRONMENT=Production`, `ConnectionStrings__Default` a `DatabaseConnectionPassword` ze Supabase, `Database__ApplyMigrationsOnStartup=false`, `Database__SeedDemoData=false`, `Security__RequireHttps=true`, `Ai__Provider=Groq` a `GROQ_API_KEY` z Groq Console. Render přiděluje `PORT`. Volitelně nastavte `Routing__OpenRouteService__ApiKey` podle svého ORS účtu. Změny nastavení se projeví až v nově nasazené instanci. Hesla ani API klíče neukládejte do Git repozitáře.

V nastavení služby ponechte pole Docker Command prázdné, aby se použil startovací skript image. Při startu skript vypíše `Starting Trasy API on 0.0.0.0:10000 (PORT)` (číslo odpovídá přidělenému portu). Po úspěšném navázání portu Kestrel vypíše `Now listening on`. Pokud vidíte oba řádky a nasazení přesto selže, zkontrolujte události v Renderu a odpověď `/health`, která ověřuje i databázi.

## 3. Cloudflare Workers

V Cloudflare → Workers & Pages otevřete existující Worker `trasy`. Jeho jméno použijte jako `CLOUDFLARE_WORKER_NAME` a HTTPS adresu Renderu uložte do `CLOUDFLARE_BACKEND_ORIGIN` v GitHub Actions Variables. Workflow předá tuto adresu Workeru jako `BACKEND_ORIGIN`. Zadejte například `https://<sluzba>.onrender.com` bez `/api`. Adresa je veřejná.

Pro API token použijte **Account → Workers Scripts → Edit**, omezené na účet s Workerem. Do `CLOUDFLARE_ACCOUNT_ID` patří ID téhož účtu. Pokud má Worker zapnuté vlastní Git sestavování a nasazování, vypněte automatické nasazení v Cloudflare, aby publikování řídilo jen GitHub Actions.

`./scripts/build-worker.sh` publikuje Blazor do `build/worker/wwwroot`. `wrangler.jsonc` nastavuje SPA routing a předávání `/api` a `/health` na Render pod stejnou doménou, tedy i se stávajícími přihlašovacími cookies. Workflow používá `wrangler deploy`. U stávajícího Workeru `trasy` v účtu `michalsyriste` lze dál používat `trasy.michalsyriste.workers.dev`. [Nasazování Workers](https://developers.cloudflare.com/workers/static-assets/)

## 4. Groq a Ollama

V [Groq Console](https://console.groq.com/) vytvořte účet a API klíč. Pro cloud používejte `qwen/qwen3.8-27b`, endpoint `https://api.groq.com/openai/v1` a `GROQ_API_KEY` pouze v backendovém prostředí Renderu. Model je dle [Groq dokumentace](https://console.groq.com/docs/model/qwen/qwen3.8-27b) preview a podporuje tool calling i JSON; dostupnost a limity se mohou měnit. Po nastavení nasaďte backend a skutečnou funkci ověřte uživatelským AI zadáním; výsledek testů s mocky živý model nedokazuje.

V Renderu zadejte `Ai__Provider=Groq` a `GROQ_API_KEY`. Volitelná nastavení jsou `Ai__Groq__Model`, `Ai__Groq__BaseUrl`, `Ai__Groq__MaxRetries` (výchozí 1, nejvýše 2), `Ai__Groq__MaxOutputTokens` a `Ai__TimeoutSeconds`. Limit organizace ověřte v Groq Console; hodnoty se liší podle plánu a mohou se změnit. Při výpadku nebo 429 je opakování omezené; delší `Retry-After` se nečeká, uživatel dostane chybu.

Lokálně ponechte Ollamu a model `qwen3:8b`, viz README. Pro Groq při `dotnet run` nastavte `Ai__Provider=Groq` a klíč `GROQ_API_KEY` v prostředí, případně použijte .NET User Secrets pod klíčem `Ai:Groq:ApiKey`. Při spuštění přes Compose použijte `AI_PROVIDER=Groq` a `GROQ_API_KEY` ve vlastním ignorovaném `.env`; zpět na lokální model přepnete nastavením `AI_PROVIDER=Ollama`. Nesdílejte logy nebo snímky s klíči.

## 5. Ověření, obnova a řešení potíží

- Zkontrolujte GitHub Actions (oba kontrolní joby a deploy), Render dashboard a nasazení Workeru. Na adrese Workeru ověřte `/health`, přímé otevření vnořené stránky, registraci, přihlášení a uložení trasy. Nejde o součást automatického CI.
- Chyby 502/503: ověřte GitHub proměnnou `CLOUDFLARE_BACKEND_ORIGIN`, dostupnost Renderu a jeho logy. Změna proměnné se projeví při dalším nasazení Workeru.
- Chyby připojení DB: zkontrolujte heslo, TLS, port, session pooler, nastavení `Search Path`, PostGIS, práva a migrace. Nestahujte ani nesdílejte logy obsahující tajné hodnoty.
- Volitelně lze při neúspěšné migraci získat šifrovaný artifact `encrypted-migration-diagnostic`: nastavte v GitHub Actions secret `MIGRATION_DIAGNOSTIC_PASSPHRASE` na samostatné dlouhé náhodné heslo (nejméně 32 znaků), které není databázovým heslem. Artifact se uchovává jeden den. Heslo ani dešifrovaný výstup nesdílejte; před sdílením konkrétní chyby odstraňte citlivé údaje. Bez tohoto secretu artifact nevzniká.
- Chyby AI: ověřte výběr providera, správný název modelu, klíč a limity Groq účtu. Při 429 vyčkejte; při 401/403 opravte oprávnění nebo klíč. Testy bez klíče neověřují dostupnost živé služby.
- CI má limity jednotlivých kroků a celého jobu. Migrace mají 10 minut, čekání na stav Renderu 25 minut a nasazení Workeru 10 minut. Při vypršení se další kroky nespustí. Časový limit pouze ukončí čekání GitHub Actions: Render nebo Cloudflare mohou již přijaté nasazení dokončit nezávisle, proto před opakováním zkontrolujte jejich stav a commit. Při přerušení migrace ověřte její skutečný stav v databázi před dalším pokusem.
- Pokud Render ukončí start a log uvádí `TaskCanceledException` v Kestrelu, zkontrolujte také předchozí a navazující události deploymentu v Renderu, zejména timeout, ruční zrušení, port a health check. Samotná tato výjimka neprokazuje konkrétní příčinu. Render musí mít povolenou vazbu na `PORT` a jeho health check má používat `/health`; tento endpoint ověřuje také připojení k databázi. V produkci ponechte `Database__ApplyMigrationsOnStartup=false` a `Database__SeedDemoData=false`, migrace provádí CI před nasazením.
- Groq výchozí model `qwen/qwen3.8-27b` není totožný s lokálním `qwen3:8b`. Ověřte také případné přepsání `Ai__Groq__Model` v Renderu. Při startu z textu může geokódování vrátit více shod a vyžádat upřesnění; volba startu na mapě tento krok přeskočí. HTTP 400/404 od Groqu znamená odmítnutý požadavek a vyžaduje kontrolu modelu a jeho konfigurace.
- Nasazení dvou služeb není atomické; u změn API zachovejte kompatibilitu mezi verzemi. Při chybě zkontrolujte oba dashboardy. Rollback proveďte prostřednictvím historie deploymentů poskytovatelů a zároveň ověřte kompatibilitu databázového schématu; žádný rollback nesmí automaticky mazat DB.

## 6. GitHub Actions a bezpečná aktivace nasazování

V GitHub repozitáři přejděte na Settings → Secrets and variables → Actions. Nejprve zkontrolujte `.github/workflows/ci.yml`, nastavte následující položky a zatím nepovolujte deployment:

| Typ | Název | Kde získat |
| --- | --- | --- |
| Secret | `CLOUDFLARE_API_TOKEN` | Cloudflare API token s oprávněním upravovat Workers Scripts v příslušném účtu |
| Secret | `CLOUDFLARE_ACCOUNT_ID` | ID účtu v Cloudflare dashboardu |
| Secret | `RENDER_DEPLOY_HOOK_URL` | Render služba → Settings → Deploy Hook; celé URL je tajné |
| Secret | `RENDER_API_KEY` | Render účet → API Keys; pro čtení stavu deploymentu |
| Secret | `SUPABASE_MIGRATION_CONNECTION` | Npgsql připojovací řetězec k Supabase session pooleru bez hesla, včetně TLS a search path |
| Secret | `SUPABASE_MIGRATION_PASSWORD` | Heslo databázového účtu pro migrace |
| Variable | `CLOUDFLARE_WORKER_NAME` | Název existujícího Workeru, např. `trasy` |
| Variable | `CLOUDFLARE_BACKEND_ORIGIN` | HTTPS adresa služby na Renderu bez cesty |
| Variable | `RENDER_SERVICE_ID` | ID služby `srv-...` v Render dashboardu |
| Variable | `ENABLE_PRODUCTION_DEPLOY` | `true` pouze až se rozhodnete automatické nasazení povolit |

Na Renderu nastavte Auto-Deploy **Off** a na Workeru vypněte automatické Git nasazování. Render nabízí `After CI Checks Pass`, ale zde jej záměrně nepoužíváme současně s deploy hookem: GitHub Actions potřebuje po dokončení všech povinných kontrol spustit přesný otestovaný commit a vyčkat na jeho stav `live`, než nasadí Worker. Jinak by mohlo dojít ke dvojímu nasazení. [Render považuje také skipped checks za úspěšné](https://render.com/docs/deploys#configuring-auto-deploys), takže je důležité nepovažovat samotné povolení této volby za důkaz, že všechny požadované joby skutečně proběhly.

Workflow `ci.yml` běží při pushi a PR. Jeho job nasazení volá samostatný znovupoužitelný `deploy.yml` pouze při pushi do `dev`, po úspěšných kontrolách Linuxu i Windows a při nastavení `ENABLE_PRODUCTION_DEPLOY=true`. Volané workflow používá stejný commit jako CI. Nejprve sestaví frontend, poté aplikuje EF migrace ze stejného commitu na Supabase pomocí dvou databázových secrets; při chybě zastaví nasazení. Následně požádá Render o nasazení testovaného SHA, kontroluje jeho stav a po úspěchu nasadí stejný commit na Workers. Aktivace proměnné sama workflow nespustí; další push do `dev` spustí celý proces. Ruční spuštění CI nedělá deployment, slouží pouze ke kontrolám. Dashboardové ruční nasazení obejde CI, proto jej používejte jen po samostatném ověření a se znalostí rizik.

Workflow kontroluje, zda `dev` stále ukazuje na ověřený commit. Render může odpovědět HTTP 202 a zařadit nasazení bez jeho ID: workflow pak frontend nenapublikuje, ale zařazený backend může později doběhnout. Totéž platí při zrušení nebo timeoutu workflow. Pokud se to stane, zkontrolujte Render i Workers před opakováním; deployment obou služeb není atomický.

Pro ochranu interního MCP nastavte v Renderu `Security__RequireMcpSecret=true` a `Security__McpSecret` na náhodný base64url řetězec alespoň 43 znaků. Vygenerovat jej lze pomocí `openssl rand -base64 32 | tr '+/' '-_' | tr -d '=\n'`. Hodnotu uložte pouze do Render Environment; při ztrátě vygenerujte novou a znovu nasaďte službu. Výchozí lokální režim ochranu nevyžaduje, protože lokální Docker MCP veřejně nepublikuje.

**Před aktivací:** Ověřte, že oba databázové secrets míří do stejného Supabase projektu jako konfigurace Renderu, že je zapnutý PostGIS a že účet pro migrace má potřebná oprávnění. Před aktivací nasaďte změny workflow do GitHubu a nastavte secrets; `ENABLE_PRODUCTION_DEPLOY=true` povolí nasazení při dalším pushi do `dev`. Migrace již provedené před selháním nebo přerušením workflow se automaticky nevracejí; před opakováním zkontrolujte stav databáze a zajistěte zpětnou kompatibilitu schématu se stále běžícím backendem.
