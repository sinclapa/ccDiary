# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

`.github/copilot-instructions.md` is a near-duplicate of this file for GitHub Copilot. When you change shared guidance here, mirror it there.

## Project Overview

ccDiary is a full-stack diary application — ASP.NET Core 8 API + Vue 3/Vuetify SPA, deployed to Azure (Functions Flex Consumption + Static Web Apps + Table/Blob Storage), authenticated with Microsoft Entra ID.

## Technology Stack

### Backend (API)

- Framework: ASP.NET Core 8 (target framework: net8.0), nullable + implicit usings enabled
- Architecture: RESTful API with URL-segment API versioning, thin controllers over an injected service layer
- Storage: Azure Table + Blob Storage via `Azure.Data.Tables` / `Azure.Storage.Blobs` (Azurite locally and in CI). No ORM and no migrations — see `docs/data-model.md`
- Authentication: Microsoft Identity Web 4.3.0 (JWT Bearer via Microsoft Entra ID, config section "Entra")
- Observability: Serilog + OpenTelemetry (OTLP) + Steeltoe actuators

### Frontend (UI)

- Framework: Vue 3 (`<script setup>`, Composition API)
- Styling: Vuetify 4
- Build Tool: Vite 8 (Rolldown)
- Language: TypeScript
- State Management: Pinia
- Authentication: @azure/msal-browser
- Maps: Leaflet
- Observability: Grafana Faro (RUM)

### Infrastructure & DevOps

- IaC: Bicep (targeting Azure subscription scope)
- Containerization: Docker for local development only (`src/api/docker-compose.yml`). Nothing in Azure runs a container image — the API ships as a zip package
- Cloud Platform: Microsoft Azure (Functions Flex Consumption hosts the API, Table + Blob Storage, Static Web Apps, Key Vault, Entra ID)
- Code Quality: SonarCloud (3 separate projects: API, UI, Infra — quality gate blocks CI on failure)

## Repository Structure

```
ccDiary/
├── data/                              # Database initialization & sample data
├── deploy/                            # Bicep: main / resourceGroup / functionApp / *RoleAssignments
├── scripts/                           # Setup and deployment scripts
└── src/
    ├── api/                           # ccDiary.sln
    │   ├── ccDiaryApi/
    │   │   ├── Authorization/         # AppUserEnrichmentMiddleware (DB role → claim)
    │   │   ├── Controllers/v1/        # API v1 controllers
    │   │   ├── Data/
    │   │   │   ├── Storage/           # TableStore, BlobStore, StorageKeys, TableJson
    │   │   │   └── Model/             # Entities + enums + PagedResultDto
    │   │   ├── Endpoints/             # Minimal-API endpoints (assembly info)
    │   │   ├── Extensions/            # OTel, request logging, claims, app builder
    │   │   ├── Health/                # Steeltoe IHealthContributor implementations
    │   │   ├── Infrastructure/       # StorageBootstrapper (creates tables/containers at boot)
    │   │   └── Services/              # Business logic behind I*Service interfaces
    │   ├── ccDiaryApiTest/            # MSTest: Integration/ (WebApplicationFactory) + v1/ (unit)
    │   └── ccDiary.Migrate/           # One-shot SQL -> storage migration tool (--verify gates it)
    └── ui/
        ├── e2e/                       # Playwright specs
        ├── public/                    # config.js runtime config + static files
        ├── tests/                     # Vitest specs mirroring src/ layout
        └── src/
            ├── components/            # Auto-registered globally (no imports needed)
            ├── composables/           # Reusable logic + co-located __tests__/
            ├── pages/                 # File-based routing (vue-router 5, `vue-router/vite`)
            ├── services/{authentication,models,modules}/
            ├── stores/                # Pinia stores (auth, app, apiStatus)
            ├── layouts/ plugins/ router/ styles/ utils/ assets/
```

Note: UI unit tests live in **two** places — `src/ui/tests/**` (components, pages, services, stores) and co-located `__tests__/` folders under `src/composables`, `src/utils`, `src/plugins`. Follow whichever convention the neighbouring code already uses. Both must stay classed as tests in `sonar-project.properties` (`sonar.test.inclusions`): Vitest never reports test files, so a spec Sonar counts as source is 0% covered and drags the quality gate down.

## Architecture — things you need multiple files to see

### Authorization: roles come from the database, not the JWT

This is the single most important cross-cutting flow. Entra tokens carry **no** app roles. Instead:

1. `UseAuthentication()` validates the JWT and populates `ClaimsPrincipal`.
2. `AppUserEnrichmentMiddleware` (`UseAppUserEnrichment()`) reads the `oid` claim (`ClaimsPrincipalExtensions.GetOid()`), looks up the `AppUser` row via `IUserService`, and **adds a `ClaimTypes.Role` claim** from `AppUser.Role`.
3. `UseAuthorization()` then evaluates the policies registered in `Program.cs`:
   - `DiaryAdmin` → requires role `DiaryAdmin`
   - `DiaryContributor` → requires `DiaryAdmin` **or** `DiaryContributor`

The middleware order in `Program.cs` is load-bearing: `UseAuthentication` → `UseObservabilityUserContext` → `UseAppUserEnrichment` → `UseAuthorization`. Moving enrichment after `UseAuthorization` silently breaks every policy-protected endpoint.

A user with no `AppUser` row is authenticated but role-less — they can read but not write, and the UI routes them to the access-request/register flow (`AccessRequestController` → `EmailService`/`GraphService` invite).

Admins manage users on the admin page's Users tab (`Admin/Users`, `Admin/SetRole/{userId}`, `Admin/RemoveUser/{userId}`). An admin cannot change their own role or remove themselves, which is also what guarantees at least one admin remains. **Removing a user also moves their approved requests to Declined** (`RevokeApprovalsAsync`): first sign-in admits anyone with an approved request for their address, so deleting only the `AppUser` row would let them straight back in. Removal does not delete their diaries.

**It also deletes their Entra account, but only a guest** (`GraphService.RemoveGuestAsync`): it looks the `oid` up and deletes it only when `userType` is `Guest`, so a member of the tenant is never deleted from here. That needs the app's Graph application permissions `User.Read.All` and `User.DeleteRestore.All` beside `User.Invite.All`, granted by `entraSetup.ps1`: run `buildInfrastructure.ps1` for an environment before deploying this to it. A Graph failure does not undo the removal; the response's `entraAccount` (`removed`, `not-found`, `not-guest`, `not-configured`, `failed`) tells the page, which warns the admin to delete the account by hand. Once the account is gone (`removed` or `not-found`) the email claim row is released (`ReleaseEmailAsync`), because a fresh approval sends a new invitation and they come back with a new `oid`. When the account stays, the claim is kept, so a fresh approval re-admits that same account. A deleted guest sits in Entra's recycle bin for 30 days.

Each admin tab has its own address (`/admin/pending`, `/admin/approved`, `/admin/declined`, `/admin/users`; plain `/admin` is Pending), from the optional-parameter page `pages/admin/[[tab]].vue`. A link opened in a new tab arrives before the role is known, because MSAL starts up and the role is fetched in `AppHeader`, which renders only after the first navigation. So the router guard turns non-admins away only once `authStore.roleResolved` is true: set by a role lookup that succeeded or by `setSignedOut()` (not by one the API could not answer). Until then the page waits for the role itself and sends anyone who is not an admin home. A guard that checked `isAdmin` alone bounced every deep link to `/`.

`UserService.SeedBootstrapAdminAsync()` runs once at startup to create the first admin. Note: personal Microsoft accounts get a different OID in issued JWTs than `az ad signed-in-user show` reports — decode a real token to get the seed OID.

### Enum serialization is kebab-case across the wire

`Program.cs` registers `JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower)`. So `AppRole.DiaryAdmin` serialises as `"diary-admin"`, which is exactly what `src/ui/src/stores/auth.ts` compares against. Renaming a C# enum member is a breaking API change — grep the UI for the kebab-case string.

### UI runtime configuration (build once, deploy anywhere)

The UI is built once and configured at deploy time, not build time:

- `public/config.js` sets `globalThis.APP_CONFIG` with every key as the literal `'__PLACEHOLDER__'`.
- CI rewrites `dist/config.js` per environment during the Static Web App deploy.
- `utils/appConfig.ts` → `getAppConfigField(name)` resolves in order: `APP_CONFIG[name]` (if not the placeholder) → `import.meta.env[name]` → the sentinel `'NOT_SET'`.

Consequences: **optional features are gated on `!== 'NOT_SET'`** (e.g. Faro in `plugins/faro.ts`), and any new runtime setting must be added to `public/config.js` *and* the CI substitution step, not just to `.env`.

Locally, Vite modes supply the values: `.env.dev` (`npm run dev`, API on `https://localhost:7183`) and `.env.devcompose` (`npm run devcompose`, API on `:7184`). Secrets live in the gitignored `.env.*.local` files.

### Sign-in responses land on a bridge page, not the app

MSAL 5 sends every sign-in response to `redirect.html`, a second Vite entry (`src/redirect.ts`) that only calls `broadcastResponseToMainFrame()`. That hands a popup sign-in or a silent renewal back to the window that started it, and sends the redirect fallback (popups blocked) back to the page it left. `msalConfig.ts` sets `redirectUri` to `<origin>/redirect.html`.

**Every origin the site is served from must list that URI in its Entra app registration**, beside the root. A missing one fails sign-in with `AADSTS50011` (redirect URI mismatch). `buildInfrastructure.ps1` registers it for the static site and the custom domain, `setuplocal.ps1` for `localhost:8080`, and the PR preview step in `build-and-test.yml` for each preview, which `entra-cleanup.yml` removes again. `entraSetup.ps1` keeps the URIs of those live previews when it rewrites the list, so re-running the infrastructure does not sign open previews out. A new hostname (another custom domain, say) needs both URIs.

### Signing out is local; switching account goes through Microsoft's picker

Sign-out only clears this tab's MSAL cache. Microsoft's own session survives, so a plain sign-in afterwards would quietly reuse the same account. Two things let someone choose another one:

- **Switch account** in the header's account menu calls `login({ selectAccount: true })`, which sends `prompt: 'select_account'` (the redirect fallback too). Closing the picker (`user_cancelled`) is not an error and leaves the current account signed in.
- **Signing out** sets `ccdiary:choose-account` in localStorage, so the next sign-in shows the picker once. A successful sign-in clears it.

MSAL keeps every account signed in during a tab's life. So `adoptAccount` makes the new account the **active account** and clears the others from the cache. `getToken` and the header both read `getActiveAccount()`; `getAllAccounts()[0]` is only the fallback. Reading the first account directly would keep sending the old account's token after a switch. The header then reloads the role (the new account may have none) and leaves `/admin` if it is not an admin.

A personal Microsoft account's token has no `preferred_username`, so `AccountInfo.username` is empty for it. The menu falls back to the email on the app's own `AppUser` record.

### Map / journey feature is proxied and cached server-side

Diary entries can pin a location (`MapLocation`, `ShowMap`) or draw a journey (`FromLocation`/`ToLocation`, `ShowJourney`, `JourneyMode`). The browser never calls OSM services directly — `MapTileController` proxies them so the app can set a compliant User-Agent (the named `"MapTileProxy"` HttpClient) and cache responses in SQL:

| Upstream | Purpose | Cached in |
|---|---|---|
| OSM tile servers | Raster tiles | blob `mapcache/tiles/{source}/{z}/{x}/{y}` |
| Nominatim | Geocoding | table `geocodingcache`, row key `SHA256(normalised query)` |
| OSRM | Routing | blob `mapcache/routes/{profile}/{quantised coords}.json` |

Tiles and routes are blobs rather than table rows for three reasons: they exceed the 64 KB property cap, a blob's own last-modified timestamp serves as the expiry clock, and a **lifecycle policy evicts them automatically after 90 days** — the relational version had no eviction at all and grew without bound.

Route keys quantise coordinates to six decimal places so the lookup is an exact-match fetch. Adding a map data source means a new key shape in `StorageKeys`, not a schema change.

### Storage bootstrap on startup

There are no migrations. `StorageBootstrapper` is an `IHostedService` that creates the six tables and three containers if absent, records the running version in the `appinfo` row, and seeds the first administrator. Creating something that already exists is idempotent, so every replica runs it on every boot and a scale-out cannot race.

Throwing there stops the host, which the deploy workflow already treats as a failed revision — that is what replaces the old pending-migrations gate. `StorageHealthContributor` then point-reads the `appinfo` row, so a missing bootstrap shows up as a DOWN health check rather than a silently empty application.

Nothing on the platform polls that check any more. `/health/startup` (`StartupProbeEndpoint`) is still served: it reads a `StartupReadiness` flag the bootstrapper sets when it finishes, from a branch mounted ahead of the rest of the pipeline, so it answers without JIT-compiling logging, auth or MVC and without touching storage. It's kept as a dependency-free readiness signal for diagnostics — the Container App probes it was written for are gone.

### Hosting: the API runs as a Functions custom handler

The API is an ordinary ASP.NET Core app, and nothing in `Program.cs` knows it is hosted by Azure Functions. Three files at the root of `ccDiaryApi` make it one:

- `host.json` declares a **custom handler** with `enableProxyingHttpRequest`, so the Functions host forwards raw HTTP rather than a binding payload, and sets `routePrefix: ""` so the app's own `api/v1/...` routes are unchanged.
- `proxy/function.json` is a single catch-all HTTP trigger (`route: "{*path}"`, anonymous) — the app still does its own authentication.
- `run.sh` execs the published binary with `--urls http://127.0.0.1:$FUNCTIONS_CUSTOMHANDLER_PORT`, the port the host assigns per instance.

Two consequences are not visible from the app's own code:

- **CORS must be configured on the platform** (`siteConfig.cors.allowedOrigins`). The Functions front end answers preflight `OPTIONS` itself and never forwards it, so `app.UseCors` never sees it and the browser blocks every authenticated call.
- **The package must be zipped on Linux.** The published `ccDiaryApi` and `run.sh` need their executable bit, which a zip built on Windows drops; the host then cannot start the handler.

**Responses are compressed by the app, not the platform.** Nothing in front of the function app compresses, so `UseResponseCompression()` (Brotli at `Optimal`, then gzip at `Fastest`) is what keeps egress down — entries carry their images as inline base64 JSON. It sits straight after `UseStartupProbe()`, so the probe stays dependency-free and everything else, Swagger included, is compressed. Images (map tiles) are excluded by MIME type since they are already compressed. Brotli's `Fastest` came out larger than gzip on `swagger.json`, which is why it is not used.

**Data Protection keys are not persisted, on purpose.** The API authenticates with bearer tokens only (no cookies, sessions or antiforgery), so nothing it issues depends on those keys, and `Program.cs` already uses `UseEphemeralDataProtectionProvider()`. The default file key store still warns on every instance start that `~/.aspnet/DataProtection-Keys` may not outlive the container, so `Program.cs` raises that one logger (`FileSystemXmlRepository`) to Error. **Adding a cookie-based feature changes this**: persist the keys (blob storage, protected with Key Vault) first, or every restart or scale-out signs everyone out.

Why this hosting at all: the cold start. On Container Apps a wake measured ~23 s median, 13–22 s of it Azure scheduling a pod, pulling the image and building a sandbox before the process started. Flex Consumption draws instances from a pre-provisioned pool, which measured **~3.6 s median** for the same application (prod: 3.48–3.78 s).

Rolling back a bad deploy means uploading a previous release's `func-package.zip` to the deployment container, syncing triggers and restarting — a couple of minutes. The Container App that served as the fallback during the migration was removed once all three environments were stable.

### UI auto-imports and generated files

`vite.config.mts` wires up auto-imports; do not add manual imports for these, and **never hand-edit the generated `.d.ts` files** (`src/components.d.ts`, `src/auto-imports.d.ts`, `src/typed-router.d.ts` — they are regenerated on build/dev):

- Every `.vue` file in `src/components` is a global component
- Vue APIs (`ref`, `computed`, …) and `useRoute`/`useRouter` are globally available
- Vuetify components are auto-imported
- `@/` aliases to `src/`

### Database Models

| Model | Table | Notes |
|---|---|---|
| `DiaryDto` | Diary | DiaryId (Guid PK), Title (5–50), Author (≤50), Description, **OwnerId**, `IsHidden` |
| `DiaryEntryDto` | DiaryEntry | Date, Location, Entry, map fields, journey fields, `Images` (up to 10, base64 inline; `ImageData`/`ImageContentType` repeat the first), DiaryId FK |
| `AppUserDto` | AppUser | EntraObjectId (the `oid`), DisplayName, Email, `AppRole` |
| `AccessRequestDto` | AccessRequest | Registration requests + `RequestStatus`, invite redeem URL |
| `MapTileCacheDto` / `GeocodingCacheDto` / `RoutingCacheDto` | *Cache | Server-side caches for the map proxy |
| `AppInfoDto` | AppInfo | `DatabaseLastUpdated`, surfaced by `AppInfoController` |
| `DiaryArchiveDto` | (composite) | Diary + `List<DiaryEntryDto>` |
| `PagedResultDto<T>` | (transport) | `Items`, `TotalCount`, `Page`, `PageSize` |

Dates are stored and returned as UTC via `UtcDateTimeJsonConverter` on the storage serializer.

### API surface

- Route pattern: `api/v{version:apiVersion}/[controller]/[action]`, current version `1.0`
- Controllers: Diary, DiaryEntry, DiaryArchive, Admin (`DiaryAdmin` policy), AccessRequest, User, MapTile, AppInfo
- Diary and entry reads are anonymous (archive export needs a signed-in caller); writes require the `DiaryContributor` policy
- **Hidden diaries:** `DiaryDto.IsHidden` hides a diary and everything in it from the public. Every read of a hidden diary — the diary, its entries, dates, text search and archive export — answers **404** unless the caller is an admin or the contributor who owns it (`OwnerId` matches their `oid` and they still hold `DiaryContributor`); other contributors are treated like the public. The diary list drops it before paging and counting. The rule lives in `IDiaryVisibility`, which turns the caller into a per-diary predicate once per request; `[RequireVisibleDiary]` applies it to actions keyed by a `diaryId` route value, and `DiaryEntry/Get/{diaryEntryId}` checks the entry's diary inline. **A new read endpoint keyed by a diary must carry `[RequireVisibleDiary]`** — `HiddenDiaryIntegrationTest` lists every read URL and is where to add it. `IsHidden` is a `bool?` so that leaving it out is not the same as sending false: a create without it is visible, and an update or archive import without it keeps the stored value (old archives such as `data/test_data.json` predate it). Don't make it `[JsonRequired]`, which Sonar's S6964 suggests — those imports would then fail. It works on anonymous endpoints because the UI sends its token on every call.
- **Rate limits:** `AccessRequest/Submit` (10 an hour) and all of `MapTile/*` (burst 600, then 10/s) are limited per caller by `[EnableRateLimiting]` with the policies in `RateLimiting/`; a refusal is a **429** with `Retry-After` and a `message` the register page shows. The caller is the first address in **`Client-IP`**, which the platform's front end sets and a caller cannot forge (a private address sent in it to dev arrived as the sender's public one). It is trusted only on a loopback connection, i.e. from the Functions host; otherwise the connection's address after `UseForwardedHeaders` is used (`ClientAddress.Resolve`). Do not key on the connection's address, even after `UseForwardedHeaders`: behind the host it is loopback, which put every caller in one allowance until the dev logs showed it. IPv6 callers are keyed by /64. `ClientAddressReporter` logs, once per kind per instance, whether those addresses are `Public`, `Private` or `Loopback` — never the address — so a platform change that brings the shared allowance back shows up in Loki (`|= "Rate limiting keys callers by"`). Separately, `UpstreamThrottle` holds the app's own cache-miss calls to Nominatim and OSRM to one a second, queueing five. The limiters are in memory, so each instance counts alone. Tests: the factory raises the limits; `RateLimitingIntegrationTest` lowers them and addresses requests as the platform does — over loopback, with the caller in `Client-IP` (test requests arrive over loopback via `LoopbackConnectionStartupFilter`, as the host's do)
- **Invitations land on the site the request came from.** `AccessRequest/Submit` records the request's `Origin` as `RequestedFrom`, but only if `InviteRedirect.AllowedOrigin` accepts it: the site in `Graph:InviteRedirectUrl`, a PR preview of that Static Web App (`purple-wave-0565cac03-179.westeurope.6.azurestaticapps.net` for `purple-wave-0565cac03.6.azurestaticapps.net`: the PR number joins the first label and the region comes after it), or an origin in `Graph:InviteRedirectOrigins` (the custom domain in prod). Approval passes that site to Graph as the invite's redirect, falling back to `Graph:InviteRedirectUrl` for older requests or unknown sites. Keep the allow-list: anyone can call Submit with any `Origin`, and Microsoft sends the approved invitee wherever the invitation says. The invitation **email** links to that site, not to Microsoft's redeem URL: a branded email whose only link is a Microsoft sign-in page was filed as junk despite SPF/DKIM/DMARC passing. Signing in through the tenant authority accepts the invitation (just-in-time redemption). The email also carries a plain-text part and a Message-Id on the sender's domain.
- `DiaryArchive/Import` requires the `ArchiveImport` policy outside the local environments (it can overwrite any diary it names): an admin, or the application's own app-only token, which is how the deploy pipeline seeds each environment before its end-to-end run. Locally it stays anonymous so an archive loads without a token
- Swagger at `/swagger`, Steeltoe actuators at `/actuator`, assembly info at `/api/assembly-info`

## Development Commands

### Backend API (`src/api`)

```powershell
dotnet build ccDiary.sln
dotnet run --project ccDiaryApi\ccDiaryApi.csproj
dotnet format .\ccDiary.sln
dotnet test ccDiary.sln -c Release --settings ccDiary.runsettings --collect:"XPlat Code Coverage" --results-directory .\TestResults\coverage-api

# Single test class / single test
dotnet test ccDiary.sln --filter "FullyQualifiedName~DiaryControllerTest"
dotnet test ccDiary.sln --filter "FullyQualifiedName~DiaryControllerTest.GetDiaries_ReturnsOk"

# Migration tool (SQL -> storage; --verify is the acceptance gate)
dotnet run --project ccDiary.Migrate -- --source "<sql>" --dest <account> --dry-run
dotnet run --project ccDiary.Migrate -- --source "<sql>" --dest <account> --verify
```

`RestorePackagesWithLockFile` is on — adding or bumping a NuGet package must update `packages.lock.json` (run a normal `dotnet restore`), or CI's locked restore fails.

### Frontend UI (`src/ui`)

```powershell
npm install
npm run dev            # Vite on port 8080 (strictPort), mode "dev"
npm run devcompose     # against the docker-compose API
npm run build          # vue-tsc --noEmit && vite build — type errors fail the build
npm run lint           # eslint --fix (ESLint 10 flat config: eslint.config.mjs)
npm run test:ci        # vitest run + junit + coverage

# Single test file / single test name
npx vitest run tests/components/DiaryTimeline.spec.ts
npx vitest run -t "renders the timeline"
npx vitest tests/stores/auth.spec.ts    # watch mode
```

### End-to-end tests (`src/ui`)

Playwright auto-starts `npm run dev` unless `PLAYWRIGHT_BASE_URL` is set; the API must be running separately.

```powershell
npm run test:e2e
npx playwright test e2e/home.spec.ts
npx playwright test --grep "cookie preferences"
```

### Scripts (`scripts`)

| Script | Description |
|---|---|
| buildAllInfrastructure.ps1 | Deploy dev → staging → prod sequentially; **stops at the first failure** |
| buildInfrastructure.ps1 | Provision one environment end to end (bicep, Entra, RBAC, GitHub secrets/variables) |
| entraSetup.ps1 | Create or update the Entra app registration; called by the two setup scripts |
| startLocal.ps1 | Ensure Azurite, then run API and UI if not already running |
| stopLocal.ps1 | Kill UI and API processes (preserves VS Code and Visual Studio) |
| run-coverage-summary.ps1 | Ensure Azurite, then run coverage for API and UI |
| setuplocal.ps1 | Setup local environment |

Ordering in `buildAllInfrastructure.ps1` is deliberate: each environment rehearses the next, so a dev failure is evidence prod should not be attempted. Remaining environments are reported as `Skipped`, not omitted.

#### Re-running `buildInfrastructure.ps1` against a live environment

The template is **authoritative for the function app's settings**: ARM replaces `siteConfig.appSettings` wholesale, so the script passes the complete set (`functionAppSettings`, plus `functionAppSecretUris` for the three credentials) and the deploy workflows set none of them. A name missing from the script is removed from the app, which is why there is no read-back plumbing — nothing else writes them.

The deployment runs **twice**, and most settings depend on the second pass. The function app and static site FQDNs feed the Entra app registration, which yields the client id and secret, so the first pass deploys the app with only its host storage setting and the second carries the real configuration.

#### Rolling an environment onto Flex Consumption

Per environment:

1. `buildInfrastructure.ps1 -EnvironmentParam <env>` — creates the function app, plan, Key Vault and deployment container, grants the data-plane roles (including Storage Blob Data Contributor to the CI principal, which the package upload needs), writes the secrets, and repoints that environment's `API_URL`.
2. Deploy the package. Nothing serves until a zip is in the deployment container: upload it as `released-package.zip`, call `syncfunctiontriggers`, then restart.
3. Let CI redeploy the UI. `API_URL` is baked into `dist/config.js` at deploy time, so a site calls whatever URL was current when it was last deployed — a PR build for dev, a push to main for staging and, once staging passes, prod.

Step 3 is what points traffic at the app, so a new environment has no outage window: the function app can sit empty until the UI knows about it.

For prod, run the infrastructure and deploy the package **before** merging the change that needs it. A merge that passes staging deploys prod with no manual step, so the site only switches to an API that has already been verified.


#### Credentials

- `az ad app credential reset` returns `appId`/`password`/`tenant` and **no `keyId`**, so the credentials to retire are captured *before* the new one is issued. Identifying the survivor from the reset output yields null and deletes everything.
- An app registration caps at two secrets. `entraSetup.ps1` mints one only when passed `-CreateClientSecret` (`setuplocal.ps1` does, `buildInfrastructure.ps1` does not, since it issues its own), and evicts only secrets it created.
- The **function app holds no credential of its own**: the same three values go into Key Vault, and its settings carry `@Microsoft.KeyVault(SecretUri=...)` references that the platform resolves with the app's managed identity. An inline settings value would be readable by anyone who can run `az functionapp config appsettings list`, which is why they are never stored there. The vault is RBAC-authorised, so the script grants itself Key Vault Secrets Officer before writing and the app Key Vault Secrets User to read.
- The **CI service principal needs a data-plane role too**. It holds Contributor on the resource group, which manages the storage account but cannot write a blob — and the deploy workflows upload the function app's package to the deployment container on an account with shared-key access disabled. `buildInfrastructure.ps1` grants it Storage Blob Data Contributor; without that the upload fails with 403.
- **The CI identity has no password at all.** `ca-ccdiary-<env>-credentials` carries a federated credential (`github-actions-<env>`) trusting `https://token.actions.githubusercontent.com` for the subject `repo:sinclapa/ccDiary:environment:<env>`, and `azure/login` presents the token GitHub mints for the run instead of a stored secret. The jobs that sign in therefore need `id-token: write`, and `vars.AZURE_CLIENT_ID` / `vars.TENANT_ID` / `vars.AZURE_SUBSCRIPTION_ID` are identifiers, not credentials. There is no `AZURE_CREDENTIALS` secret and nothing to rotate.
- The subject pins the exchange to one repository **and one environment**, so the environments' deployment branch policies are what decide which refs can obtain it: `prod` allows `main` and `v*` tags, `staging` allows `main`, and `dev` is open because PR previews deploy from feature branches. Widening a policy widens who can reach that environment's Azure access.
- **Graph and API tokens are federated too.** `ccdiary-<env>` carries its own `github-actions-<env>` credential, and `.github/actions/entra-token` exchanges the run's OIDC token for an app-only token of whatever scope a step needs — Graph for the preview redirect steps, the API's own audience for seeding before the end-to-end run. The app's client secret still exists, but only in Key Vault, where `GraphService` reads it; CI never gets a copy.
- **Every PR runs in the `dev` environment**, so anything stored as a dev secret is reachable from any branch in the repo. Only `AZURE_STATIC_WEB_APPS_API_TOKEN` remains there. Adding a secret that a workflow does not read puts it within reach for nothing — the application's own configuration belongs in Key Vault.

#### Windows shell hazard

`az` is a batch file, so **cmd.exe re-parses the command line after PowerShell has stripped the quotes**. Values containing `|`, `&` or `()` break: a password is split into fragments, and JMESPath `length()` dies with `--output was unexpected at this time`. This is not reliably escapable — passing a value plainly is rejected, and passing it with embedded quotes can return exit 0 while doing nothing at all.

Consequently: secrets travel in the deployment **parameter file** (BOM-less UTF-8 via `WriteAllText`; `Set-Content` emits a BOM that az refuses), and `--query` expressions avoid parentheses — project the field and count in PowerShell instead.

## Testing

### API (MSTest + Moq)

- Unit tests in `ccDiaryApiTest/v1/`, integration tests in `ccDiaryApiTest/Integration/`.
- Integration tests use `CustomWebApplicationFactory` — boots the real `Program` against **Azurite**, with a per-fixture table and container name prefix so parallel classes cannot collide. Mocks `IGraphService`, and exposes `ClearDatabaseAsync()` (call from `[TestInitialize]`; deliberately leaves the `appinfo` row alone, since the bootstrapper writes it once at startup), `CreateAppUserAsync(oid, role)`, `DefaultUserId`, `GraphRedeemUrl`.
- Auth is faked by `TestAuthHandler`; to test a policy, seed an `AppUser` with the right `AppRole` — setting a role claim directly won't reflect the real enrichment path.
- `InternalsVisibleTo("ccDiaryApiTest")` is set, so `internal static` helpers on `Program` (e.g. `ConfigureApiVersioning`) are directly testable — that is how startup config is covered.
- `ccDiary.runsettings` excludes framework modules from coverage. Azurite must be running: `docker compose -f src/api/docker-compose.yml up -d azurite`. The storage tests **fail** rather than skip when it is absent, so CI cannot go green without it.

### Frontend (Vitest + happy-dom)

- `tests/setupTests.ts` is the global setup; `tests/plugins/vuetify-test-plugin.ts` supplies the Vuetify instance components need when mounted.
- `vuetify` and `leaflet` are inlined via `test.server.deps.inline` — needed for them to work under happy-dom.
- Coverage: v8 provider, reporters `lcov + cobertura + text + html`. Plugin bootstrap, router, generated `.d.ts`, and `main.ts` are excluded in `vite.config.mts`; don't write tests purely to cover those.
- Vitest 5 runs on Node 22 (CI pins `22.x`). A mock that the code under test calls with `new` (`FileReader`, `ResizeObserver`, …) must be a `function` or `class`, never an arrow: since Vitest 4 an arrow implementation throws `is not a constructor`, and code that catches the error quietly goes down its failure path.
- Under Vitest the Vuetify plugin runs with `styles: 'none'` (`vite.config.mts`). Tests never process CSS anyway, and the plugin's virtual stylesheet id is a Windows path on Windows, which Vite 8's module runner cannot find.
- Vuetify 4 runs with Vuetify 3's breakpoints, uppercase buttons and global margin/padding reset, so the upgrade did not redraw the app: `styles/settings.scss` (Sass breakpoints and `$button-text-transform`), `plugins/vuetify.ts` (`display.thresholds`, the same numbers for `useDisplay()`) and `styles/legacy-reset.css` (in Vuetify's `vuetify-core.reset` layer). Moving to Vuetify 4's own defaults is a design change — do it on purpose, and keep the Sass and JS breakpoints in step.
- Import router APIs from `vue-router`, not `vue-router/auto`: that virtual module is deprecated, and the module runner cannot load it. The generated `src/typed-router.d.ts` types `useRoute('/diaries/[id]')` through `vue-router`'s `TypesConfig`. File-based routing is built into vue-router 5 (`vue-router/vite`); `unplugin-vue-router` was merged into it and is not a dependency any more. That file is only regenerated by Vite, and `npm run build` runs `vue-tsc` first, so after a router upgrade run `npx vite build` (or `npm run dev`) once before type-checking.

### E2E (Playwright)

- Chromium only, `fullyParallel: false`, 1 retry, screenshots/video retained on failure.
- Specs are locator-sensitive — a Vuetify component swap (e.g. `v-btn` refactor) usually requires updating e2e locators in the same commit.
- Locally, `npm run test:e2e` against the dev server flakes on the first test of a file: Vite compiles each page (and Vuetify's Sass) on first hit, which can outlast the test's wait. To check what CI sees, run it against a build: `npx vite build --mode dev`, `npx vite preview --mode dev --port 8080 --strictPort`, then `PLAYWRIGHT_BASE_URL=http://localhost:8080`. `AccessRequest/Submit` allows 10 an hour per caller, so restart the local API after about three full runs.

## Code Conventions

### C#

- StyleCop Analyzers are on (`AnalysisMode: Recommended`, company `CookingCode`). Every file starts with the copyright header and puts `using` directives **inside** the namespace:
  ```csharp
  // <copyright file="Foo.cs" company="CookingCode">
  // Copyright (c) CookingCode. All rights reserved.
  // </copyright>

  namespace ccDiaryApi.Services
  {
      using ccDiaryApi.Data.Model;
      ...
  ```
- Services are interface-first (`IFooService` + `FooService`) and registered `AddScoped` in `Program.cs`.
- Suppressed warnings live in the csproj `NoWarn` (1591, CA1848, NU1608, SA1516, AD0001) — prefer fixing over adding to it.
- `[ExcludeFromCodeCoverage]` requires a written `Justification`.

### Vue / TypeScript

- Always use tuple-style `defineEmits<{ change: [value: string] }>()`, not the call-signature overload form — the overload form trips the `func-call-spacing` lint rule.
- API access goes through `services/modules/*Service.ts`; components should not call `fetch` directly.
- Shared logic belongs in `src/composables` with a co-located `__tests__/` spec.

### Storage keys and schema evolution

- **The functions in `StorageKeys` are frozen.** There is no migration step: changing how a key is derived does not move existing rows, it orphans them, because lookups start addressing a location nothing was ever written to. Adding a new key shape is fine; altering an existing one is a data migration.
- A new property appears with its CLR default on rows written before it existed — that is the whole evolution mechanism. **Renaming a property silently loses its data**, so treat a rename as a migration too.
- The storage serializer deliberately disables required-property enforcement. `[JsonRequired]` is right for the HTTP contract but would turn "fall back to a default" into a hard failure when reading an older row.
- Broken-out columns exist only to be filtered on. Derive their values with `ToStoredValue()` rather than writing literals, so a filter cannot drift from the payload.

## Development Workflow

1. **Setup** — `scripts/setuplocal.ps1`
2. **Format** — `dotnet format .\ccDiary.sln` (API) / `npm run lint` (UI)
3. **Build** — `dotnet build ccDiary.sln` / `npm run build`
4. **Run** — `dotnet run --project ccDiaryApi\ccDiaryApi.csproj` / `npm run dev`
5. **Test** — `dotnet test ...` / `npm run test:ci`
6. **E2E** — with both running, `npm run test:e2e`
7. **Coverage** — must be >85% overall and >85% on branches (SonarCloud gate)

## Git Workflow

- Branch naming: lowercase, `-` separated, `a-z0-9` only
- Commit format: `type: description` (feat, fix, refactor, test, docs); breaking changes use `feat!` or a `BREAKING CHANGE` footer — CI derives the semver bump and git tag from this
- Always branch before changing anything; run tests before committing

## CI/CD (`.github/workflows/build-and-test.yml`)

Jobs: `build-prep` (semver bump + tag) → `build-api` (Sonar scan wraps build+test, then **packages the app as a Functions custom handler**: self-contained `linux-x64`, `chmod +x`, zipped on Linux) and `build-ui` (build, test, Sonar) in parallel → `deploy-and-verify` (API package, then Static Web App with `config.js` substitution, then the end-to-end run) → `create-release`.

Deploying the function app is **not** `az functionapp deploy`. That one-deploy endpoint rejects this custom-handler package — 415 for a trivial zip, 502 for the real one — so the workflow uploads the package to the deployment container as `released-package.zip`, calls `syncfunctiontriggers`, and restarts the app. Skipping the sync leaves the old routes served; skipping the restart leaves running instances on the old code.

Prod works from the release assets rather than a rebuild: `create-release` attaches `func-package.zip` next to `ui-dist.zip`, and `release-prod.yml` fetches and deploys exactly what staging ran.

**Prod deploys continuously.** Once staging's end-to-end run passes, `create-release` publishes the release and then **dispatches `release-prod.yml` from the release's tag** (`gh workflow run --ref vX.Y.Z -f tag=vX.Y.Z`). The dispatch is needed because the release is published with `GITHUB_TOKEN`, which raises no `release: published` event — but `workflow_dispatch` is one of the two events that token *may* trigger, so no personal token is involved. Drop that step and prod silently stops deploying. The `release: published` trigger stays for a release published by hand. There is **no bot account or PAT** in CI: the version tag in `build-prep` is pushed with the job's own `GITHUB_TOKEN` too, which works because no ruleset targets tags — adding a tag ruleset on `v*` needs GitHub Actions as a bypass actor. The deploy is its own workflow rather than a job in this one because `build-and-test.yml` cancels in-progress runs on the same ref: the next merge would cancel a prod deploy halfway. An infrastructure change prod depends on (a new app setting, a role) must therefore be applied with `buildInfrastructure.ps1` **before the PR merges**, not afterwards. To add a manual gate later, put required reviewers on the `prod` environment.

In prod the **API goes first and must pass its health check before the UI is deployed**. The site is what points traffic at a version, so switching it last means a function app that never comes up leaves prod wholly on the old release instead of stranding a new UI in front of a broken API. `release-prod.yml` also accepts a `workflow_dispatch` with a `tag`, which redeploys that release's assets — the rollback path, and the reason not to hand-deploy a package.

Both deploy paths share `.github/actions/deploy-function-app` (upload, sync, restart, health poll) and `.github/actions/configure-ui-runtime-config` (the `config.js` substitution). Change the composite action, not one workflow, or staging and prod drift apart.

**The API deploys before the UI in every environment**, not only in prod, and `deploy-and-verify` is one job for both plus the end-to-end run. Two reasons, and they are separate:

- *Order*: the site is what points traffic at a version, so switching it last means a failed API deploy leaves that environment on the previous version instead of stranding a new UI in front of it.
- *One job*: every PR deploys to the single dev function app. A concurrency group spanning separate jobs releases the lock between them, letting the next run deploy in the gap and leaving the tests to exercise someone else's API. The job holds a `deploy-<environment>` group throughout.

Splitting this job back up reintroduces both problems. If you rename it, update the required status checks on `main` to match, or every PR blocks waiting for a check that can no longer report.

After pushing a CI/deploy fix, report the run URL rather than polling `gh run list/view`. When a deploy fails, read the actual logs before adding more logging.

## Local Configuration

Sensitive values are never committed — use **user secrets** (`dotnet user-secrets`, id in the csproj) for local `dotnet run`, and **environment variables** for containers.

| Key | Purpose |
|---|---|
| `Storage:AccountName` | Storage account name; the function app authenticates with its managed identity, so no secret is stored |
| `Storage:ConnectionString` | Used instead of the above for Azurite locally |
| `Entra:ClientId` / `Entra:TenantId` / `Entra:ApplicationIdUri` | Entra ID app registration |
| `DisableHttpsRedirection` | Set when running behind a proxy (Codespaces, the Functions host) |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | OTLP collector base URL (optional — OTel disabled when absent) |
| `OTEL_EXPORTER_OTLP_HEADERS` | Comma-separated `key=value` auth headers for OTLP |

Environment names are matched case-insensitively in `Program.cs` for `Local`, `LocalContainer`, and `LocalCompose` — user secrets load for all of them.

In the deployed environments `Graph__ClientSecret`, `Smtp__Password` and `OTEL_EXPORTER_OTLP_HEADERS` live in Key Vault, and the app settings hold `@Microsoft.KeyVault(SecretUri=...)` references. Set them through `buildInfrastructure.ps1`, which owns both the vault and the settings.

**Azurite must be running for anything that touches storage** — it is the whole persistence tier, so the API's `StorageBootstrapper` throws and the host never starts without it. The symptom is a port timeout, not a storage error. `startLocal.ps1` and `run-coverage-summary.ps1` start it; otherwise `docker compose -p ccdiary -f src/api/docker-compose.yml up -d azurite`. Compose owns the single definition — do not `docker run` a second container, since it claims the same name.

### OpenTelemetry (API)

Configured in `OpenTelemetryExtensions.cs`. When `OTEL_EXPORTER_OTLP_ENDPOINT` is set:

- **Traces** — ASP.NET Core, HttpClient, and the Azure SDKs via `AddSource("Azure.*")` → `{endpoint}/v1/traces`
- **Metrics** — ASP.NET Core, HttpClient, runtime → `{endpoint}/v1/metrics`
- **Logs** — Serilog OTLP sink → `{endpoint}/v1/logs`

Signal paths are appended explicitly because the SDK disables auto-append when the endpoint is set programmatically. The exporter uses HTTP/Protobuf with a **batch processor** on a 2 second schedule, and `ApplicationStopping` force-flushes tracer/meter providers on SIGTERM so a scale-to-zero shutdown does not drop in-flight spans.

Tracing excludes `/swagger`, `/actuator`, `/api/assembly-info` and `/health`.

### Grafana Cloud — API (Loki)

| Property | Value |
|---|---|
| Datasource name | `grafanacloud-cookingcode-logs` |
| Datasource UID | `grafanacloud-logs` |
| Service label | `service_name="ccDiaryApi"` |

```logql
{service_name="ccDiaryApi"}
{service_name="ccDiaryApi"} | detected_level="error"
{service_name="ccDiaryApi", deployment_environment="prod"}
```

### Grafana Cloud — UI (Faro)

Configured in `src/ui/src/plugins/faro.ts`; enabled when `VITE_FARO_URL` resolves to something other than `NOT_SET`.

| Property | Value |
|---|---|
| App name | `ccdiary-ui` (primary filter in Grafana) |
| Config key | `VITE_FARO_URL` |
| Environment | `VITE_ENVIRONMENT` |

## Infrastructure as Code (Bicep)

`deploy/main.bicep` (subscription scope) → `resourceGroup.bicep` → `functionApp.bicep` (the API's host), plus `storageRoleAssignments.bicep` and `keyVaultRoleAssignment.bicep`.

The two role modules exist for the same reason: a role assignment's name must be computable at the start of a deployment, and the principal ids they grant to are module outputs. Assigning one inline fails with BCP120.

```powershell
./scripts/buildInfrastructure.ps1        # single environment
./scripts/buildAllInfrastructure.ps1     # dev, staging, prod
```

## Code Quality (SonarCloud)

Organization `cookingcode`. Quality gate failure blocks CI (`qualitygate.wait=true`). Requires >85% coverage overall and on new code branches.

| Component | Project Key | Scope | Config |
|---|---|---|---|
| **API** | `cookingcode_ccDiary_api` | `src/api/` | CLI args in the `build-api` CI job |
| **UI** | `cookingcode_ccDiary_ui` | `src/ui/src/`, `src/ui/tests/` | `sonar-project.properties` |
| **Infra** | `cookingcode_ccDiary_infra` | `deploy/`, `scripts/`, `data/`, `*.ps1` | `sonar-project-infra.properties` |

The infra project sets `sonar.coverage.exclusions=**/*`: it has no tests, and once SonarCloud began counting PowerShell lines as coverable, its new-code coverage condition failed on a commit that changed no infra file. Rules and issue detection still run in full.

Pick the project key matching the directory you are working in. After fixing issues, don't re-query `search_sonar_issues_in_projects` to verify — the server won't reflect the change yet.

**An accepted finding is marked “Won’t fix” on the issue in SonarCloud — not suppressed in code.** An in-file `// NOSONAR` comment does nothing for the `azureresourcemanager` (Bicep) analyser: it was tried on S6329 and S6380, and both raised again on the very commit that added it. The marker beside `resourceGroup.bicep`'s `identity: 'None'` only looks like it works because that issue is separately resolved as Won't fix in SonarCloud — the comment is documentation, not a suppression. A rule waiver in `sonar-project-infra.properties` does work, but it disables the rule for a whole file and hides future occurrences, so prefer the per-issue transition and leave a comment in the template saying why the design is deliberate.

---

**Last Updated**: 2026-09-12
