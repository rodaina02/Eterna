# Phase 7.2R servicing execution

16 December 2026. **PARTIAL PASS.** Approved SDK and dependency remediation completed. Required IIS offline acceptance failed and remains open. Phase 7.2 historical local approvals stand. Phase 7.3 and deployment remain unauthorized.

## Installed and selected SDK

Microsoft release metadata identified Windows x64 SDK 10.0.405 and runtime 10.0.16. The 218404272-byte installer matched SHA-512 `ec357d38b3fdc215d7742902d40253b4927384c765abe0e3e066d42e0641b7bd7aa05f0b76bf1e8887e7fcb2d8796abea447c87d245c7b801262f4a354af8be3`. Authenticode was Valid, signed by Microsoft Corporation (.NET). Standard `/install /quiet /norestart /log` completed with exit 0. Installation logs and the verified installer remain in `C:\Users\rodai\AppData\Local\Temp\eterna-sdk-10.0.405-approved` for diagnosis. No reboot was requested by the returned exit code.

Root global.json contains version 10.0.405 and rollForward disable as approved. `dotnet --info` and `dotnet --version` selected it at the root, Infrastructure, Web and Infrastructure.Tests. Installed SDKs are 8.0.134, 9.0.317, 9.0.321, 10.0.405 and 11.0.101. NETCore.App and AspNetCore.App 10.0.16 remain installed. EF CLI remains 10.0.12. SDK first use reported installing an ASP.NET Core HTTPS development certificate. No trust command was executed.

## Exact dependency changes

All seven references changed from 10.0.0 to 10.0.16, preserving metadata.

- Infrastructure csproj — DataProtection.EntityFrameworkCore, EntityFrameworkCore, EntityFrameworkCore.Relational, EntityFrameworkCore.Design and Extensions.Hosting.Abstractions.
- Web csproj — EntityFrameworkCore.Design.
- Infrastructure.Tests csproj — EntityFrameworkCore.InMemory.

Fresh assets resolve DataProtection, Cryptography.Xml and Cryptography.Pkcs to 10.0.16 in Infrastructure and both Infrastructure/Web test graphs. Web contains none of these package nodes, including the former Pkcs 9.0.0 path. All seven assets files have empty logs arrays. Npgsql and its EF provider remain 10.0.0.

The explicit-source audit reported no vulnerable packages for all seven projects. All 14 advisory identifiers listed in the servicing plan are cleared from the serviced resolution. This is current feed evidence. Hosted runtime patch and module loading remain unverified. No audit suppression was applied. The historical NU1900 limitation remains in prior reports, while this fresh restore and audit succeeded.

## Commands and results

Commands ran under SDK 10.0.405 with process-level telemetry opt-out. Exits below are actual results.

| Command | Exit and evidence |
|---|---|
| `dotnet restore Eterna.slnx --force-evaluate --no-http-cache -p:NuGetAudit=true -p:NuGetAuditMode=all` | 0, seven projects, no warnings |
| `dotnet list Eterna.slnx package --vulnerable --include-transitive --no-restore --source https://api.nuget.org/v3/index.json` | 0, explicitly clear output for all seven |
| `dotnet build Eterna.slnx -c Release --no-restore` | 0, zero warnings/errors |
| `dotnet test Eterna.slnx -c Release --no-restore --verbosity minimal -m:1` | 0, 25 Application + 61 Infrastructure + 140 Web = 226 passed, zero failed/skipped |
| `dotnet test tests/Eterna.Infrastructure.Tests/Eterna.Infrastructure.Tests.csproj -c Release --no-build --filter FullyQualifiedName~ProductionDatabaseSecurityTests --verbosity minimal` | 0, 11 passed |
| `dotnet test tests/Eterna.Web.Tests/Eterna.Web.Tests.csproj -c Release --no-build --filter 'FullyQualifiedName~DataProtection\|FullyQualifiedName~Lifecycle_' --verbosity minimal` | 0, 37 passed. The shell argument used a literal pipe without the Markdown escape. |
| `dotnet publish src/Eterna.Web/Eterna.Web.csproj -c Release --no-restore --self-contained false -o .stage6b-92d34c8c805e418d9ac06f63b758721e/publish` | 0 |

One MSB3061 warning occurred in the test build deleting a BuildHost resource DLL while the earlier solution build was still running. Concurrent builds were an execution mistake. Subsequent validation was sequential. The full test result is preserved. The opt-in pool test's early return supplies no new Stage 6A live evidence.

Both `dotnet ef migrations script --project src/Eterna.Infrastructure --startup-project src/Eterna.Web --context <context> --configuration Release --no-build --output <run>/<context>.sql` commands exited 0 for EternaDbContext and DataProtectionKeyContext. Each warned that EF CLI 10.0.12 predates runtime 10.0.16. Generated scripts were executed only in disposable fixtures. Migration source and production SQL were untouched.

## Published regression evidence

The existing `python tests/integration/stage-6b-published.py <run> --lifecycle-only` exited 0. PostgreSQL 16.6 port 59372 was isolated and verified. Both migration histories had one entry. Kestrel ports 62449 and 60680 passed liveness/readiness, encrypted empty-store bootstrap, runtime identity access, database outage 503 and recovery 200, preserved key fingerprint and antiforgery pair, exit 0 and zero runtime sessions. Both listeners and the fixture were cleaned.

The `--iis-only` command exited 1. PostgreSQL port 55050 and Kestrel port 50453 were isolated. IIS Express port 25435 started in 7622 ms. ANCM V2 passed liveness/readiness, catalog, encrypted-key and antiforgery continuity. At probe line 558 it raised `RuntimeError: IIS offline transition not demonstrated`. The existing 25-second conjunction requires HTTP 503, S6B_OFFLINE response body and zero eterna_app sessions. Output does not identify the unmet condition. IIS subsequently exited 0, its listener closed, PostgreSQL stopped and the fixture was removed. This is an unresolved required acceptance failure. There is insufficient evidence to attribute it to the package changes or the lifecycle implementation. No timeout/assertion changes or green-result rerun occurred. Smallest next investigation is diagnostic capture of each conjunct and ANCM shutdown timing in one isolated fixture before proposing a production change.

A separate disposable source copy preserved current application code with the seven approved version changes reversed where relevant to source projects. SDK 10.0.405 published that pre-servicing baseline successfully. Expected NU1902/NU1903/NU1904 findings reproduced the old dependency risks in that copy. The original repository was never reverted. An in-memory copy of the existing lifecycle probe switched its PUB path from baseline-publish during bootstrap to serviced publish during restart, preserving its database, certificate, key fingerprint and antiforgery pair. PostgreSQL port 49680, baseline Kestrel 60154 and serviced Kestrel 57848 passed. Both hosts exited 0 with zero sessions and listeners closed. The same shared runtime 10.0.16 served both artifacts. This verifies package/artifact continuity without claiming a shared-framework version upgrade test. No real email calls occurred.

## Artifact and cleanup

Serviced publish contained 147 files, 18206992 bytes, compared with historical 193 files. It retains four PDBs and two .gitkeep placeholders. BuildHost directories disappeared as a result of the serviced dependency graph's publish behavior. No explicit exclusion or deletion was added. Web deps has 11 libraries and DP EF/EF Core/Relational 10.0.16, with Npgsql/provider 10.0.0. ANCM V2, processPath dotnet, Eterna.Web.dll and inprocess hosting were verified. No PFX/P12, SQL, test assemblies, development settings or secret-named files appeared. Text configuration scans found no password, private-key or Resend-key patterns. Runtimeconfig remains net10.0 framework-dependent.

All three probes removed their own fixtures. The exact run root `.stage6b-92d34c8c805e418d9ac06f63b758721e` was removed after checking its resolved path, absence of reparse points and postmaster.pid. This removed only new source copies, publishes and generated migration SQL. The pre-existing `.stage6b-71b5f4e847684df092b01714de36c6ad` and its artifacts remain present.

## Scope and final state

Branch remains chore/remove-docker-verification-workflow at 69f69a7510ad30ed0e9d15c273d12412ba388fc3. Initial state was eight modified tracked files and 36 untracked files, nothing staged. This task changes three csproj files, adds global.json and this report, and updates the servicing plan and onboarding. Existing work is preserved. No application/runtime source, frontend, schema, migrations, production SQL, Npgsql, NuGet source configuration or lock file was changed. No localhost:5432 connection, remote infrastructure access, real email, other software installation, Git staging/commit/push/merge, purchase, deployment or Phase 7.3 work occurred.

Remaining acceptance is the failed IIS offline transition. Provider authority, Supavisor, TLS, Data API isolation, MonsterASP runtime/worker/certificate/recycling/memory/cold-start checks and hosting terms remain deferred. Phase 7.4 privacy, preview controls, email/canonical configuration and browser/device review remain open. Production readiness is unestablished.

## Final targeted IIS acceptance

**FAIL for the original IIS Express HTTP acceptance condition.** Security and toolchain remediation are accepted by the user. The original uninstrumented failure remains recorded above. The second diagnostic execution reproduced the assertion failure and identified the missing condition.

The original observer started a single 25-second window after closing the marker file. It waited synchronously on each HTTP request with a 12-second socket timeout. It queried PostgreSQL only after a 503 with the test marker and silently ignored OSError. It recorded neither the final response nor a separate database count. An attempt started near the deadline could return after it. The updated observer samples PostgreSQL independently, records HTTP status and marker presence or exception type, and requires the marked 503 and a subsequent zero-session observation inside the original window. The query scopes pg_stat_activity to the fixture database and eterna_app. The diagnostic psql session runs as postgres and is excluded. Logged database details are count, state and wait category only. Native process exit is observed separately from the HTTP and database conditions.

Fresh Release publish succeeded under SDK 10.0.405 with the same command as above, using disposable root .stage6b-20691aa0d4b142e28c9e603f1d1509ad. Both executions used `python -u tests/integration/stage-6b-published.py <run-root> --iis-only`. Each started fresh PostgreSQL 16.6 and Kestrel/IIS Express processes. Both migrated the fixture, passed healthy liveness/readiness, and verified catalog access and continuity of the encrypted key and the Kestrel antiforgery pair in IIS. Times below are seconds from closing the offline marker. The healthy liveness/readiness timestamp preceded the marker.

| Execution | Healthy before marker | First HTTP start | Marked 503 | First zero sessions | Native exit and result |
|---|---:|---:|---:|---:|---|
| 1, PostgreSQL 50728, IIS 27704 | 1.593 s | +0.012 s | +0.097 s | +0.220 s | Quit requested +0.250 s, exit 0 observed +2.581 s. Probe exit 0. |
| 2, PostgreSQL 51950, IIS 37636 | 1.618 s | +0.016 s | No 503 or marker | +0.234 s | PID 1808 already exited 0 at first cleanup poll +25.623 s. Probe exit 1. |

Execution 2 logged five ConnectionResetError results followed by ConnectionRefusedError. The last HTTP attempt began +23.396 s and returned refused +25.421 s. The extra socket wait did not extend the acceptance deadline. PostgreSQL stayed at the observed zero count. The loop stopped before a third execution because the failure reproduced and its missing condition was clear.

Both run-scoped Windows ANCM event sets include 1032 (successful startup) and 1012 (application recycled after detecting app_offline.htm). Event 1012 occurred at 15:28:17 for execution 1 and 15:29:09 for execution 2. IIS Express console trace confirmed URL registration. Its process ended before any cleanup signal was needed for execution 2. The marker was detected and shutdown released the runtime connections. The native listener went away before the probe could observe a marked 503. This identifies local hosting behavior and an acceptance assumption about the availability of an HTTP endpoint during shutdown. The exact native timing that let the first run serve a page remains unproven. The original uninstrumented failure lacked the evidence to establish the same sequence independently.

The generated web.config uses ANCM V2 in-process hosting with stdout logging disabled and no shutdownTimeLimit override. The documented default is 10 seconds from module detection. Microsoft documents IIS Express process shutdown instead of worker recycle for hosting-model configuration changes. That reference provides context. The run-scoped observations establish the process exit for this offline-marker test. The observed clean exit and early database cleanup provide no evidence of an application shutdown defect or a slow database drain. Extending the HTTP deadline would not restore a listener that has exited. A pre-servicing comparison would not distinguish the already observed native exit from session cleanup, so no baseline was executed in this round. [ANCM module behavior](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/aspnet-core-module?view=aspnetcore-10.0#app_offlinehtm) · [IIS Express recycle behavior](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/aspnet-core-module?view=aspnetcore-3.0) · [Shutdown settings](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/iis/web-config?view=aspnetcore-10.0#attributes-of-the-aspnetcore-element)

Proposed acceptance change for separate review. Keep the 25-second window. When the standalone IIS Express host exits, require run-scoped ANCM event 1012, zero runtime sessions, exit code 0 without a cleanup signal and listener closure within that window. Measure native exit and listener closure independently during polling. Execution 2 only observed process exit at the cleanup poll, so it cannot establish when native exit completed relative to 25 seconds. Retain the marked-503 requirement against full IIS, where the IIS service can handle requests across a worker recycle. The current probe still fails if the marked 503 is missing. No application correction or deadline change is proposed. Phase 7.2R remains open for review, and hosted cold-start and offline-page behavior remain pending.

Both fixtures were removed, all six run listeners were verified closed, and the exact disposable publish root was removed. The pre-existing Stage 6B publish and both SQL files remain present. No installer files, SDK or dependency configuration, runtime source, production SQL, migrations, certificate trust or IIS system configuration were changed. No existing database or provider was accessed. Phase 7.3 and deployment remain unauthorized.


## Approved standalone IIS Express acceptance correction

**17 December 2026 · PASS at the local release-security servicing and integration level, recommended for formal closure.** The user approved the host-specific criterion. Earlier PARTIAL PASS and FAIL outcomes above remain historical results.

The standalone probe requires a closed run-specific app_offline.htm marker, Windows Application event 1012 from IIS Express AspNetCore Module V2 matching the exact native PID and private IIS publish path, zero runtime sessions in the verified fixture database, natural process exit 0 and refusal on the exact loopback listener. All observations must fall inside 25 seconds from closing the marker. HTTP, PostgreSQL, ANCM logging and listener checks run independently of native process polling. The probe records HTTP attempt timing, status and marker presence or exception type. It records PostgreSQL session counts and state/wait categories without connection details. A marked 503 remains additional standalone evidence and a requirement for future full IIS and MonsterASP acceptance. Cleanup starts after the verdict. The probe checks captured console diagnostics for unhandled exceptions and the historical disposed-source error. The native exit and available diagnostics do not establish every managed shutdown callback.

Direct evaluation of the actual acceptance predicate passed ten controlled cases. The two accepted cases were natural shutdown with and without a marked 503. It rejected refusal without ANCM evidence, zero sessions with a running process, nonzero exit, forced termination, late database cleanup, late listener closure, late process exit and late ANCM evidence.

The first diagnostic attempt with the new predicate exited 1. PostgreSQL 54366 and IIS 26265 closed, but the initial dedicated socket sampler did not observe refusal within its own 150 ms socket timeout. The HTTP sampler reported repeated refusals taking about two seconds. IIS PID 40756 exited naturally at +2.800 s, zero sessions were observed at +0.303 s, ANCM record 378701 at +3.655 s and marked 503 at +0.144 s. The final independent listener sampler uses a three-second socket timeout to capture Windows refusal without blocking the process observer. The acceptance window remains 25 seconds and late observations cannot satisfy it. The initial failed fixture was removed before the corrected series.

`dotnet --version` selected 10.0.405. Release publish used `dotnet publish src/Eterna.Web/Eterna.Web.csproj -c Release --no-restore --self-contained false -o .stage6b-f3b74dd170cb4900bc1f622edb572a09/publish` and succeeded. The manifest verified net10.0, Data Protection EF and EF Core 10.0.16, and web.config verified ANCM V2. Eterna.Web.dll SHA-256 was `286c6e75ba7cbb48ae24f2db04ff70e8e067e2bf91638858a4d655bfe86268ef`. Initial EF SQL command used an invalid `-c` alias and exited 1 before generating SQL. The corrected commands used `dotnet ef migrations script --project src/Eterna.Infrastructure --startup-project src/Eterna.Web --context <context> --configuration Release --no-build --output <run>/<context>.sql` for EternaDbContext and DataProtectionKeyContext. Both succeeded with the existing EF CLI 10.0.12 versus runtime 10.0.16 warning.

Each corrected execution ran `python -u tests/integration/stage-6b-published.py .stage6b-f3b74dd170cb4900bc1f622edb572a09 --iis-only` and exited 0. Each independently verified PostgreSQL 16.6 target identity, both migrations, health 200, catalog access, an encrypted database key, unchanged key fingerprint and the Kestrel antiforgery pair under IIS. Times are seconds after closing the marker, except startup, which is measured from IIS process launch. ANCM times are first observation of the matching event record.

| Metric | Run 1 | Run 2 | Run 3 |
|---|---:|---:|---:|
| PostgreSQL / Kestrel / IIS ports | 64302 / 64318 / 20087 | 52663 / 57991 / 36811 | 56914 / 62493 / 38045 |
| IIS startup duration | 8.909 s | 5.702 s | 5.593 s |
| ANCM event 1012 | +2.697 s, record 378707 | +2.407 s, record 378710 | +3.141 s, record 378713 |
| First HTTP attempt | +0.012 s | +0.005 s | +0.010 s |
| Marked HTTP 503 observed | +0.129 s | +0.113 s | +0.121 s |
| Zero runtime sessions | +0.286 s | +0.246 s | +0.276 s |
| Native process exit | +2.421 s | +2.508 s | +2.639 s |
| Native exit code | 0 | 0 | 0 |
| Listener closure | +3.286 s | +3.290 s | +3.546 s |
| Cleanup signal or forced termination | None | None | None |
| Acceptance | PASS | PASS | PASS |

Each corrected HTTP sequence was marked 503, connection resets and refusal. The IIS trace recorded successful URL registration and running state. No unhandled exception was detected. All four disposable fixtures and listeners closed. The exact publish root and new SQL were removed. The existing Stage 6B publish, both original SQL files and installer evidence were preserved.

The probe and four canonical documents are the only changes from this correction. SDK and dependencies were verified and kept at the approved versions. Final Git state is `chore/remove-docker-verification-workflow` at `69f69a7510ad30ed0e9d15c273d12412ba388fc3`, with 10 modified tracked files, 38 untracked files and no staged changes. Phase 7.3, remote provisioning and deployment remain unauthorized. Full IIS and MonsterASP offline responses, hosted cold starts and production readiness remain unverified.


The user formally approved and closed Phase 7.2R at the local release-security servicing and integration level on 17 December 2026. The prior FAIL and PARTIAL PASS evidence remains above. Provider and production readiness remain subject to Phase 7.3A preflight and later authorized validation.
