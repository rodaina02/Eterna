# Phase 7.2 Stage 6B — published application and Windows integration

**Local PASS formally approved and closed by the user on 15 December 2026.** The published DLL passed on Windows Kestrel and IIS Express. Database-backed runs used Development with persistent encrypted Data Protection. Production and Staging were tested for configuration rejection only.

The closure covers local integration only. The shutdown findings below remain part of the historical record. See the [Stage 6C follow-up](stage-6c-lifecycle-and-final-integration-report.md) for the later correction and focused rerun.

15 December 2026 · `chore/remove-docker-verification-workflow` · `69f69a7510ad30ed0e9d15c273d12412ba388fc3`

The user formally closed [Stage 6A](stage-6a-postgresql-integration-report.md) for native PostgreSQL integration. Its FAIL → PARTIAL PASS → FAIL → PASS history stands. [Stage 6B](stage-6-integration-validation-plan.md) covers the published application on Windows. The user subsequently authorized [Stage 6C](stage-6c-lifecycle-and-final-integration-report.md) for local lifecycle correction and acceptance only.

## B1–B2 · Release artifact

The Windows x64 host reported 10.0.26300.0, PowerShell 7.6.9 and Python 3.15.2. All seven projects target `net10.0`. No repository `global.json` was found. `dotnet --list-sdks` showed 8.0.134, 9.0.317, 9.0.321 and 11.0.101. `dotnet --version` selected **11.0.101**. The missing .NET 10 SDK remains a release reproducibility limitation. `dotnet --list-runtimes` showed both Microsoft.NETCore.App and Microsoft.AspNetCore.App 8.0.30, 8.0.34, 9.0.19, 9.0.23, 10.0.16 and 11.0.1. `dotnet ef --version` returned 10.0.12.

The unique disposable root was `C:\Projects\Eterna\.stage6b-0ebb4d7c70bc4d63a12b8af9d566695d`. The publish exited 0 with three NU1900 warnings and in-process MSBuild fallback. No RID, trimming, single-file or self-contained deployment was enabled.

```powershell
dotnet publish src/Eterna.Web/Eterna.Web.csproj -c Release --no-restore --self-contained false -o C:\Projects\Eterna\.stage6b-0ebb4d7c70bc4d63a12b8af9d566695d\publish -m:1
```

The publish contained **193 files, 22,421,387 bytes**. `Eterna.Web.dll` SHA-256 was `F22D7A0B40FD8652425B3EBFFF8FBE5D7E5CCA4A1087DA39CECD76C3326D067F`.

| Area | Manifest summary |
|---|---|
| Root, 22 files | Four Eterna assemblies and symbols, apphost, appsettings and Production JSON, deps/runtimeconfig/static web asset JSON, web.config, FluentValidation, EF Core, Abstractions, Relational, Data Protection EF, Npgsql and Npgsql provider DLLs |
| BuildHost-net472 and BuildHost-netcore | 25 and 21 files respectively, including Roslyn MSBuild hosts and localization resources |
| wwwroot, 125 files | 13 CSS, 16 JS including GSAP and ScrollTrigger, 29 PNG, 1 JPG, 2 Coolvetica OTF, 31 Brotli, 31 gzip and two .gitkeep placeholders |

The runtime configuration requests Microsoft.NETCore.App and Microsoft.AspNetCore.App 10.0.0 with server GC. The local installed 10.x patch is 10.0.16. The dependency manifest resolves Npgsql, EF Core and Data Protection EF integration at 10.0.0. BuildHost payloads, four PDBs and placeholders merit packaging review before release. No files were stripped. Publishing does not clear dependency advisories.

The generated `web.config` uses a wildcard handler, `AspNetCoreModuleV2`, `processPath="dotnet"`, `arguments=".\Eterna.Web.dll"`, `hostingModel="inprocess"`, disabled stdout logging and no environment overrides. The apphost EXE is present but the IIS command uses the DLL. This matches the framework-dependent strategy in the [deployment runbook](production-deployment-runbook.md). Full IIS appcmd and system ANCM were absent at the inspected locations. IIS Express 10.0.26013.1000 and its ANCM V2 21.0.26323.1 were present.

Filename, settings, text and binary indicator checks found no material credentials, local connection settings, private key/PFX, Development appsettings, user secrets files, source-control directories, test assemblies, integration fixtures or provisioning SQL. Seven apparent token prefixes in Eterna.Web.dll were internal substrings of generated AspNetCore identifiers. No standalone token matched. This scoped inspection cannot guarantee absence of every possible secret.

## B3 · Published configuration rejection

Each process used `dotnet Eterna.Web.dll` from the publish root, explicit environment, synthetic values, a unique loopback URL and no inherited application credentials. The reserved `.invalid` placeholder appeared only in inputs designed to fail validation before any database use. Each case exited 3762504530 with its expected configuration diagnostic before serving HTTP. The harness checked log content against generated secrets and verified port release.

| Published rejection cases | Production | Staging |
|---|---|---|
| Missing/empty connection and malformed connection | 2/2 | 2/2 |
| localhost and numeric loopback | 2/2 | 2/2 |
| TLS disabled and pooling disabled | 2/2 | 2/2 |
| Missing certificate, bad Base64, wrong PFX password and expired primary | 4/4 | 4/4 |

The Production/Staging validator remained intact. Successful database-backed startup in these environments requires a separately authorized non-loopback endpoint. Hosted HTTPS, production cookie flags and the public design-system restriction require further live validation. The targeted factory tests separately cover non-Development startup initialization guards and routing.

## B4 · Database fixture and environment

`tests/integration/stage-6b-published.py` creates its own disposable, positively identified PostgreSQL 16.6 cluster. It verifies the data directory as postgres and checks server version, user, address, port and database in the same psql session before writes. It uses generated SCRAM credentials, explicit parameters and ON_ERROR_STOP. Only `eterna_app` is supplied to the published site. The regular Development instance on port 5432 is excluded.

The database-backed site ran in **Development** with `Database__AutoInitializeInDevelopment=false`, `DataProtection__PersistKeysToDatabaseInDevelopment=true`, `Eterna.Web` application name, Base64 RSA-2048 test PFX material, synthetic secrets and loopback HTTP. The fixture used a 1-second recovery interval and 5-second maintenance interval. No certificate-store installation was required. No automatic migrations or seed rows appeared. Missing tables caused the documented Development key-store startup exception and no listener. Readiness before migration therefore cannot be queried on this Development path.

The reviewed 01 script established dedicated roles. The probe then applied the generated `20260913124919_InitialCreate` and `20261129222505_InitialDataProtection` SQL as migrator followed by unchanged 02 and 03. Each history contained one entry. Clients, contact submissions and keys were empty before fixture data or bootstrap. One synthetic featured client used the existing `cudds` slug to prove that the homepage read PostgreSQL instead of returning only fallback content.

## B5–B7, B10, B12 · HTTP and key lifecycle

The successful Development fixture used loopback port 55758 for PostgreSQL. The initial process reached liveness in 12.629 s on this host. The second instance took 16.581 s, the restart 14.445 s, the overlap process 10.447 s and recovery 14.437 s. These observations include probe and host overhead. They are not hosted performance guarantees. PostgreSQL showed one `eterna_app` backend at the bootstrap sample with a pool maximum of five.

| Published check | Observed result |
|---|---|
| Empty store | One persisted key with encryptedSecret and CipherValue, no plaintext masterKey element. The probe compared the complete XML aggregate digest in memory across restarts without printing key material. |
| Healthy | `/health` and `/health/live` returned 200 healthy. `/health/ready` returned 200 ready with both checks healthy. |
| Outage | Only the fixture PostgreSQL process stopped. Both liveness endpoints returned 200. Readiness was 503 unready, database unhealthy and Data Protection database_unavailable. The JSON contained only the expected status/check fields. |
| Recovery | PostgreSQL restarted on the same port. Readiness returned to 200 in the original application process with the same key. |
| Continuity | A previously issued antiforgery cookie/token pair reached field validation on a second simultaneous instance after bootstrap, after process restart and with a new primary plus original previous certificate. |
| Wrong decryption certificate | A different primary alone failed startup and left the store unchanged. |
| Corrupt store | One injected malformed XML row caused fail-closed startup without replacing the ring. Removing just that test row restored the original digest. The next process was ready and accepted the original token. |
| Shutdown | Each successful Kestrel worker received a targeted console signal, reported shutdown and exited 0. No observed disposal exception. |

No ephemeral fallback was observed on the persistence path. Overlap proves previous-certificate decryption, not actual future key generation at the rotation deadline or concurrent initialization of an empty store.

## B5, B8 · Published site

| HTTP smoke checks | Evidence |
|---|---|
| `/`, `/about`, `/services`, `/work`, `/technologies`, `/industries`, `/contact`, `/privacy` | All eight returned 200. The home response contained the synthetic catalog marker and six primary navigation targets. |
| Service and work details | These are in-page fragments. All four distinct links matched on Services and seven on Work, including shared page anchors. No independent detail-page routes were assumed. |
| `/sitemap.xml` and `/robots.txt` | 200, exact seven sitemap locations and a local sitemap link. Robots allows root. The homepage had no noindex marker. Enforce preview indexing controls before public access. |
| Design system and missing route | Development `/design-system` returned 200 and an unknown route returned 404. |
| Asset responses | 61/61 uncompressed CSS, JS, OTF, PNG and JPG assets returned 200 and exactly matched their published bytes. |
| Browser scope | No available Playwright, Selenium, Puppeteer or WebDriver setup was found. HTTP evidence does not establish rendering, motion, keyboard, responsive or physical-device behavior. |

Missing antiforgery token yielded 400. The form issued an HttpOnly, SameSite Strict antiforgery cookie. Invalid required fields and invalid email produced the expected messages, leaving zero submissions.

The contact-only processes loaded an external test hosting startup compiled with the installed SDK and .NET 10 reference packs. It installed a terminal fake HTTP handler in the client factory without changing the published output. The adapter executed against synthetic data. A rejecting loopback proxy provided a second outbound guard. The probe required the registration marker before submission and checked the exact local response count.

| Notification path | Published HTTP response | Database evidence |
|---|---|---|
| Fake 200 notification and confirmation | 302 to `/contact`, then “Project received.” via TempData | 1 total, 1 sent with timestamp |
| Fake 503 notification | 200 with friendly error, no provider name or confirmation attempt | 2 total, only 1 sent with timestamp |

**Release concern confirmed.** `src/Eterna.Application/Contacts/ContactSubmissionService.cs` persists before notification. The failed submission remains stored. An absent API key is insufficient to prevent collection. Gate preview submissions server-side before any real data use. Any change to retry behavior, duplicate handling or user messaging needs separate review. No real mail was sent.

## Validation record

The commands below used process-only telemetry opt-out. EF generation used Development configuration, initialization disabled, and a design-time placeholder on loopback port 1. Both generated scripts were inspected before execution. Use a **new** disposable root for any authorized rerun and inspect the clean artifact before launching it. Never point this probe at a working publish directory.

```powershell
$d = 'C:\Projects\Eterna\.stage6b-0ebb4d7c70bc4d63a12b8af9d566695d'
dotnet ef migrations script --no-build --project src/Eterna.Infrastructure/Eterna.Infrastructure.csproj --startup-project src/Eterna.Web/Eterna.Web.csproj --configuration Release --context EternaDbContext --output "$d\EternaDbContext.sql"
dotnet ef migrations script --no-build --project src/Eterna.Infrastructure/Eterna.Infrastructure.csproj --startup-project src/Eterna.Web/Eterna.Web.csproj --configuration Release --context DataProtectionKeyContext --output "$d\DataProtectionKeyContext.sql"
dotnet test tests/Eterna.Web.Tests/Eterna.Web.Tests.csproj -c Release --no-restore --filter 'FullyQualifiedName~HostingCompatibilityTests|FullyQualifiedName~HealthAndRecoveryTests|FullyQualifiedName~DataProtectionTests|FullyQualifiedName~DatabaseStartupTests|FullyQualifiedName~ContactPageTests' --verbosity minimal -m:1
dotnet test tests/Eterna.Application.Tests/Eterna.Application.Tests.csproj -c Release --no-restore --verbosity minimal -m:1
python -B -u tests/integration/stage-6b-published.py C:\Projects\Eterna\.stage6b-0ebb4d7c70bc4d63a12b8af9d566695d --startup-only
python -B -u tests/integration/stage-6b-published.py C:\Projects\Eterna\.stage6b-0ebb4d7c70bc4d63a12b8af9d566695d --integration-only
python -B -u tests/integration/stage-6b-published.py C:\Projects\Eterna\.stage6b-0ebb4d7c70bc4d63a12b8af9d566695d --iis-only
git diff --check
```

- EF generation exited 0 for both contexts, each with two NU1900 warnings and MSBuild fallback. The Web test process also used an empty Resend key and a loopback-only rejecting proxy for non-local HTTPS.
- Targeted Web tests exited 0 with 90 passed, 0 failed, 0 skipped and three NU1900 warnings. Application tests exited 0 with 25 passed, 0 failed, 0 skipped and two NU1900 warnings. Both reported the VSTEST_ARTIFACTS_DIRECTORY fallback. These are separate from the live published process results.
- NU1900 means NuGet vulnerability metadata was unavailable. Existing security advisories remain unresolved. No dependencies were changed.
- The full solution was not rerun. The previous full result remains 217 passed and 1 failed (25 Application, 59 Infrastructure, 133 Web passed). `HostingCompatibilityTests.Design_system_is_available_in_development_and_unroutable_outside_development` reported `ObjectDisposedException` for a disposed CancellationTokenSource at `DataProtectionKeyStoreWarmupHostedService.StopAsync`, `src/Eterna.Web/Hosting/DataProtectionKeyStoreWarmup.cs:656`. Keep this and the earlier maintenance/shutdown failures as Stage 6C release blockers. The targeted pass does not resolve them.

### Probe diagnostics and cleanup

- An initial unfiltered probe exited 1 because the 2-second refusal check expired. The port refused at 2.04 seconds on recheck. The probe now tests exclusive rebinding after rejected startups and allows 8 seconds for TCP refusal after service stops. The startup-only run exited 0 for all 20 cases.
- The first integration-only run exited 1 on a 90-second pg_ctl capture timeout. The exact disposable postmaster PID 46136, path, command line and port 49403 were verified. Fast and immediate pg_ctl stops could not signal it. Only that postmaster was terminated, its exit and zero listeners verified, and its exact fixture removed. The launcher now avoids inherited capture pipes.
- The next integration-only run completed all Kestrel assertions before IIS Express exited 3221225480 (0xC0000008) before liveness on port 62243. The probe exited 1. Its PostgreSQL port 55758 closed. A read-only Documents directory prevented initial fixture removal. Exact-path cleanup succeeded and the probe now handles read-only entries under its own root. A separate sandboxed IIS-only run with private console handles reproduced the same pre-liveness exit on port 55526. Its PostgreSQL listener 58176 closed and the fixture was removed.
- Outside the sandbox the first IIS-only process exited 0 on port 60612 without serving HTTP (probe exit 1). Captured diagnostics on the next attempt showed URL registration denied with 0x80070005 on 60661 (probe exit 1). No HTTP.sys reservations, firewall changes or IIS installations were made. Database listeners 60584 and 60628 closed.
- A literal 127.0.0.1 binding with no host-header constraint and a verified free port below the Windows dynamic range worked. IIS Express on 37557 passed liveness, readiness, catalog and cross-process antiforgery checks. The private console interrupt ended the native worker with exit 3221225786 (0xC000013A). The probe correctly returned 1 for unclean shutdown. The listener and PostgreSQL port 56471 closed. No managed disposal stack was reported.
- Final `--iis-only` exited **0** outside the sandbox. The probe used a private copy of the generated artifact and the IIS Express template with an isolated applicationhost.config, on 127.0.0.1:22914. Kestrel on 65376 created the key and token. IIS Express reached liveness in 14.472 s, served both liveness routes and readiness at 200, rendered the synthetic catalog entry and accepted the original token with the same key digest. The [ANCM offline mechanism](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/aspnet-core-module?view=aspnetcore-10.0#app_offlinehtm) served the test marker with 503 and runtime database sessions reached zero. The IIS Express quit command then exited 0. The probe checks native exit, HTTP and database evidence independently of the Kestrel console message. All listeners including PostgreSQL 65340 closed.
- Final `--integration-only` exited **0** with PostgreSQL 56473. After separating the host modes it repeated all published Kestrel assertions independently of IIS. Both migration histories, role checks at connection time, the 61 assets, outage and recovery, shared key continuity and both notification paths passed. All successful Kestrel processes exited 0 with the shutdown message. The database listener closed and the fixture was removed.
- After verifying the original entry hash, byte count, file count, allowed paths and absence of reparse points, the exact disposable root was removed. No publish, private IIS configuration, temporary code, credentials, generated certificates, migration scripts or database directories remain. No installation, production code, migrations, provisioning SQL, Stage 4 tests, provider resources, existing database, Git index or deployment was changed.

## Verdict and remaining boundaries

**Stage 6B PASS for local published application and Windows IIS Express validation.** No blocking local application or packaging defect was established. The following gates reflect the original run. Formal local closure does not authorize deployment.

- The exercise used the Windows test identity. Full IIS/ANCM under a hosted worker identity, PFX loading there, trusted proxy handling, TLS, runtime patch level, idle stop/recycle, memory limits and long-running maintenance (B9) still need hosted acceptance. A second initialized local process does not prove hosted scale-out.
- Phase 7.3 still needs actual Supabase version and provisioning authority, Supavisor custom-role session pooling, external TLS, Data API/PostgREST isolation and MonsterASP connectivity to Supabase and Resend. No remote connection or real delivery was tested. Optional Docker portability (B11) was outside scope.
- Resolve the existing Stage 6C shutdown finding, security advisories, provider eligibility, privacy, contact controls, preview noindex and canonical host before release. The current site allows indexing. No production readiness claim is made.
