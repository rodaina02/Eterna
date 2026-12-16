# Phase 7.2 Stage 6C — lifecycle and local integration

16 December 2026 · `chore/remove-docker-verification-workflow` · `69f69a7510ad30ed0e9d15c273d12412ba388fc3` plus working-tree changes.

The user formally closed [Stage 6A](stage-6a-postgresql-integration-report.md) for local PostgreSQL and [Stage 6B](stage-6b-published-integration-report.md) for the Windows published application and IIS Express. The historical results, intermediate failures and limits in both reports stand. This follow-up covers local lifecycle acceptance only.

**Stage 6C PASS at local scope.** The user formally approved Stage 6C and closed Phase 7.2 at the local integration level on 16 December 2026. The [Phase 7.2R servicing plan](stage-7-2r-release-security-servicing-plan.md) records the separate release gate. One IIS startup timeout remains unexplained. The instrumented run met the original assertions and deadlines. Hosted acceptance and release security remain open.

## Evidence and attribution

| Earlier failure | Evidence and boundary |
|---|---|
| HealthAndRecoveryTests.Transient_database_outage_recovers_after_retry_interval_and_restores_readiness | Reported disposed CTS during factory teardown at `StopAsync → CancelAsync`. No evidence of a failed database retry in that trace. |
| HealthAndRecoveryTests.Fatal_maintenance_timer_failure_marks_readiness_503_and_stops_cleanly_without_throwing | Original plan records the same disposal symptom. Onboarding records a failure followed by isolated and full passes. No original stack or test result file was recovered to independently establish the specific interleaving. |
| HostingCompatibilityTests.Design_system_is_available_in_development_and_unroutable_outside_development | Stage 6A recorded `ObjectDisposedException` at former line 656. Full suite then had 25 Application, 59 Infrastructure and 133 Web passes plus one Web failure. Stage 6B's 115 focused passes left the defect open. |

**Confirmed defect.** The old synchronous disposal path disposed the CTS independently of the asynchronous stop path. Its reference remained non-null. A later stop therefore passed the null guard and attempted cancellation on a disposed source. Direct disposal could also release resources before maintenance drained. Two stops alone do not establish this failure.

```csharp
// Former independent paths, abbreviated
await _maintenanceCts.CancelAsync();
await _maintenanceTask.WaitAsync(cancellationToken);
// Dispose
_maintenanceCts?.Dispose();
```

The application ends in `app.Run()`. [WebApplicationFactory disposal](https://github.com/dotnet/aspnetcore/blob/v10.0.0/src/Mvc/Mvc.Testing/src/WebApplicationFactory.cs#L722-L748) stops and disposes the host. The [host run loop](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/Microsoft.Extensions.Hosting.Abstractions/src/HostingAbstractionsHostExtensions.cs#L60-L105) also reacts to stopping, stops and disposes. This provides a plausible schedule for a late stop. The control below forces the ordering. It cannot reconstruct which thread won in each historical run. There is no need to posit shared static state, a bad clock, or repeated timer construction to reproduce it.

## Ownership after correction

The inspected working tree already contained the shared shutdown implementation in `src/Eterna.Web/Hosting/DataProtectionKeyStoreWarmup.cs` and five focused cases in `tests/Eterna.Web.Tests/HealthAndRecoveryTests.cs`. These were preserved and tested. A sixth case now exercises partial startup with the real service captured during DI activation.

```csharp
public Task StopAsync(CancellationToken cancellationToken) =>
    ShutdownAsync().WaitAsync(cancellationToken);

public ValueTask DisposeAsync() => new(ShutdownAsync());
public void Dispose() => ShutdownAsync().GetAwaiter().GetResult();

// Inside the per-instance lock
return _shutdown ??= StopMaintenanceAsync();

// Inside StopMaintenanceAsync
using (_maintenanceCts)
{
    await Task.WhenAll(_maintenanceCts.CancelAsync(), _maintenanceTask).ConfigureAwait(false);
}
```

1. Each persistent host resolves a singleton warm-up service and one hosted maintenance service. The latter owns one CTS and a completed task sentinel. Host startup awaits warm-up on the startup token. A rejected key ring or failed Development read starts no timer. Successful startup (including recoverable non-Development unavailability) publishes the loop under the lifecycle lock unless shutdown has begun. The host starts a service once. Concurrent repeated starts and disposal of DI during an active host start are outside this contract.
2. The loop owns and disposes its `PeriodicTimer`. Maintenance, startup and request recovery share the DI-owned warm-up singleton's semaphore. The request token belongs to the readiness request. There is no linked maintenance source. The periodic check respects the retry cooldown and avoids an occupied gate. Only requested cancellation is normal shutdown. Unexpected tick failure records unhealthy state and allows retry. Fatal loop failure records unhealthy state and logs the exception type. A successful database ping alone cannot clear either condition.
3. Stop and both disposal paths join one task. Caller deadlines cancel only the wait. The shared operation observes callbacks and the loop even after a caller times out. Joining before CTS disposal avoids late cancellation and premature dependency release. Disposal can still wait on synchronous repository I/O. It cannot interrupt that I/O or guarantee a provider shutdown deadline. Continuations on the shutdown path avoid synchronization-context capture.
4. DI disposes the warm-up singleton's semaphore and the certificate bundle. The certificate lifecycle service forces the bundle's resolution. The loader cleans up failed loads. Maintenance never disposes certificates. The stable `Eterna.Web` identity, encrypted PostgreSQL repository, RSA primary and previous certificates, 90-day lifetime, 14-day lead, bounded retries, serialized single-instance bootstrap, revocation, expiry, corruption handling and prohibition on persistent-mode ephemeral fallback remain unchanged.

## Controlled regression

A fresh private control tree used the working sources with only the former CTS fields, launch, stop and disposal from HEAD reconstructed around the Stage 4 loop. The test used a real factory, synthetic RSA certificate and in-memory XML repository. The working files were never reverted. From that control tree:

```text
dotnet test tests/Eterna.Web.Tests/Eterna.Web.Tests.csproj -c Release --no-restore -m:1 --filter FullyQualifiedName~Lifecycle_late_stop --verbosity minimal
Exit 1, 1 failed of 1
System.ObjectDisposedException : The CancellationTokenSource has been disposed.
   at Eterna.Web.Hosting.DataProtectionKeyStoreWarmupHostedService.StopAsync(CancellationToken cancellationToken) in src/Eterna.Web/Hosting/DataProtectionKeyStoreWarmup.cs:line 656
   at Eterna.Web.Tests.HealthAndRecoveryTests.Lifecycle_late_stop_after_factory_disposal_is_idempotent() in tests/Eterna.Web.Tests/HealthAndRecoveryTests.cs:line 752
```

The line numbers above belong to the control. The same late stop passed on the shared shutdown path. The focused set passed 8/8 before the partial-startup addition, then 9/9 including all three historical tests. Tests use bounded gates, a manual timer and actual hosted services. They cover repeated and overlapping waits, one expired stop deadline, concurrent disposal, blocked reads during maintenance and retry, request-owned recovery, two independent factories and synchronous disposal without prior stop. The invalid ring case verifies no timer and unchanged storage. The fatal timer case forces a constructor failure, checks 503 despite a healthy database, explicitly revalidates, then shuts down the completed loop. The join observes completion directly. No global unobserved-task event or GC timing is used as a test oracle.

```powershell
dotnet test tests/Eterna.Web.Tests/Eterna.Web.Tests.csproj -c Release --no-restore -m:1 --filter 'FullyQualifiedName~Lifecycle_|FullyQualifiedName~Transient_database_outage_recovers|FullyQualifiedName~Fatal_maintenance_timer_failure|FullyQualifiedName~Design_system_is_available_in_development' --verbosity minimal --blame-hang-timeout 90s
```

The focused commands exited 0. Five consecutive fresh test-host runs of the final command with `--no-build` added gave **45/45**. Each iteration used one MSBuild node, xUnit default collection scheduling and a 90-second hang guard. The same class runs sequentially, with explicit overlap inside the gated tests. Five process lifetimes exercise repeated teardown while the gates force the contested order every run. Reported durations were 6, 9, 10, 8 and 22 seconds, 109.45 seconds elapsed including startup. No failures, skips, timeouts or unexpected exceptions. No retries on failure.

## Release and focused Windows regression

```powershell
dotnet build Eterna.slnx -c Release --no-restore --verbosity minimal -m:1
dotnet test Eterna.slnx -c Release --no-build --no-restore --verbosity minimal -m:1
$d='C:\Projects\Eterna\.stage6b-8afab8f5b10245d690a4e6e76c2fc1aa'
dotnet publish src/Eterna.Web/Eterna.Web.csproj -c Release --no-restore --self-contained false -o "$d\publish" -m:1
foreach ($ctx in 'EternaDbContext','DataProtectionKeyContext') {
    dotnet ef migrations script --no-build --project src/Eterna.Infrastructure/Eterna.Infrastructure.csproj --startup-project src/Eterna.Web/Eterna.Web.csproj --configuration Release --context $ctx --output "$d\$ctx.sql"
}
python -B -u tests/integration/stage-6b-published.py C:\Projects\Eterna\.stage6b-8afab8f5b10245d690a4e6e76c2fc1aa --lifecycle-only
python -B -u tests/integration/stage-6b-published.py C:\Projects\Eterna\.stage6b-8afab8f5b10245d690a4e6e76c2fc1aa --iis-only
```

The Release build exited 0 with six NU1900 warnings and no errors. One final solution run exited 0. **226 passed, zero failed or skipped** (25 Application, 61 Infrastructure, 140 Web). Relative to the historical 218 tests, Infrastructure added two cases and Web added six. The opt-in Stage 6A Npgsql connection variable was unset, so the early-return pool test supplies no new live evidence. Web tests used synthetic fixtures. VSTest reported its private artifacts directory fallback. MSBuild fell back to in-process execution when its server timed out. NU1900 also appeared during focused builds, publish and EF generation.

Publish and both SQL generations exited 0. EF design-time used Development, auto-init off, a dummy loopback port 1 target and disposable APPDATA. The 193-file, 22,423,039-byte framework-dependent publish targets net10.0 with ANCM V2 in-process and `dotnet .\Eterna.Web.dll`. Web DLL SHA-256 was `EE6BA2A099B2DDD1385F73CFB0C604EA42C2139CE05948F9BBCFADCCA7A20B7A`. No PFX, PEM, key, SQL, secrets.json or Development settings files were found. Stage 6B retains the broader security and asset inspection.

Both probes use the existing Windows harness, a fresh loopback-only PostgreSQL 16.6 data directory per invocation, explicit run-specific SCRAM credentials and a same-session host, version, port, database and identity guard. The cluster administrator also checks the data directory before writes. Port 5432 is excluded. Step 1 ran as fixture administrator, reviewed migrations and Steps 2/3 as migrator. The application used only `eterna_app` with automatic initialization disabled, synthetic PFX and persistent keys in **Development**. Startup rejection, full asset checks, mail delivery and the authority matrix were outside this focused run.

- Kestrel `--lifecycle-only` exited 0. Database port 60901, application ports 50511 and 56606. One encrypted key, first liveness and readiness 200, one runtime connection. Stopping the fixture left live endpoints 200 and readiness 503 (database unhealthy, Data Protection healthy). Restart restored readiness 200. The key fingerprint and original antiforgery pair survived the application restart. Both shutdowns logged stopping, exited 0 and left no runtime sessions. Listener closure and fixture removal were verified.
- IIS Express `--iis-only` ran outside the sandbox because the Stage 6B sandbox exits before startup. An initial command-construction error (`undefined--iis-only`, exit 1) launched nothing. The first actual probe **exited 1**. The Kestrel baseline on 52127 became live in 24.382 s and shut down with zero sessions. On port 26997 IIS registered its URL, but the harness never observed liveness inside its 35-second polling window (12-second HTTP timeout). The quit command did not complete, the private console fallback signaled the process, and it exited 3221225786 (0xC000013A). `app` raised `RuntimeError: iis-express never became live` at former line 315, followed by `AssertionError: Unclean shutdown` at former line 343. No disposed-source exception appeared. The database listener on 60339 and both application listeners closed and the fixture was removed. The sandbox denied event access. A run-scoped read found ANCM information event 1032 reporting success at 00:29:47. That event does not establish an HTTP response. No offline transition was verified on this attempt.
- The diagnostic run added sanitized attempt counts, exception class counts and elapsed startup time to `tests/integration/stage-6b-published.py`. No timeouts or assertions changed. Same DLL and IIS-only command, new fixture on 60762. Kestrel 57311 became live in 4.402 s on attempt two after one refused connection, then exited 0 with no sessions. IIS Express 37874 responded on attempt one in 6.457 s. Both live URLs and readiness returned 200. The synthetic catalog row, encrypted key fingerprint and original Kestrel antiforgery pair were valid under IIS. The private offline marker produced 503 and zero runtime sessions. IIS exited 0, all listeners closed, fixture removed, probe exit 0. Native IIS output lacked the Kestrel shutdown text. Offline response, session count and exit status are the shutdown evidence.
- The initial slow run's cause remains unknown. It does not establish an application disposal failure. Keep cold-start latency and native shutdown under observation. No guarantee of repeatable provider startup or successful Production database startup follows from this run.

## Preservation and cleanup

The inspected tree differed from the handover. There were eight tracked modifications (+577/−95), 34 untracked files and no staged changes. It already included the lifecycle correction, partial status updates, focused probe modes and two SQL files in the pre-existing `.stage6b-71b5f4e847684df092b01714de36c6ad` directory. That directory was preserved. Each live fixture verified listener closure and removed its own temporary data. The new control tree, EF scripts and publish were removed after checking the exact run path, children, absence of reparse points and DLL hash. The run root was confirmed absent.

## Read-only dependency assessment

`dotnet --list-sdks`, `dotnet --version`, `dotnet --list-runtimes` and `dotnet ef --version` confirmed SDK 11.0.101, EF CLI 10.0.12 and both .NET and ASP.NET Core 10.0.16. SDKs 8.0.134 and 9.0.317/321 are also installed. No .NET 10 SDK or repository SDK pin. A reproducible release still needs a separately authorized supported .NET 10 SDK aligned with CI and a new release validation.

The sandbox blocked registry/cache inspection. A read-only retry located `vuln_data_base.dat` (881055 bytes), update (2 bytes) and index (505 bytes) dated 15 December. The public [NuGet vulnerability index](https://api.nuget.org/v3/vulnerabilities/index.json) and data pages were reachable for the separate read-only assessment (base 12 December, update 15 December). The following exited 0 while reporting vulnerabilities. NU1900 in existing restore assets remains an audit limitation. No restore, warning suppression or package change was used to clear it.

```text
dotnet list Eterna.slnx package --vulnerable --include-transitive --no-restore --source https://api.nuget.org/v3/index.json
```

Infrastructure declares DataProtection.EntityFrameworkCore, EF Core and the Npgsql provider at 10.0.0. Web declares EF Design 10.0.0. Their assets resolve those references and Npgsql 10.0.0. The 14-library published manifest and recursive file inventory include DataProtection.**EntityFrameworkCore** 10.0.0 (file 10.0.25.52411). The three flagged libraries below have no individual publish entries or loose DLLs. They are available from Microsoft.AspNetCore.App 10.0.16 (each file 10.0.1626.57010). Runtime configuration requests the 10.0.0 shared framework baselines. This is assembly supply evidence, without process module tracing or any hosted version inference.

| Transitive finding from assets and NuGet | Advisory ranges for the relevant major |
|---|---|
| Microsoft.AspNetCore.DataProtection 10.0.0 in Infrastructure and both Infrastructure/Web test graphs | [Critical GHSA-9mv3-2cwr-p262](https://github.com/advisories/GHSA-9mv3-2cwr-p262) through 10.0.6 |
| System.Security.Cryptography.Pkcs 10.0.0 in those graphs and 9.0.0 in Web | [High GHSA-846f-f764-76mx](https://github.com/advisories/GHSA-846f-f764-76mx) and [moderate GHSA-2fmv-rv2c-59x7](https://github.com/advisories/GHSA-2fmv-rv2c-59x7) through 10.0.12 and 9.0.20 |
| System.Security.Cryptography.Xml 10.0.0 in Infrastructure and both Infrastructure/Web test graphs | Eleven high findings. Through 10.0.5 (GHSA-37gx-xxp4-5rgx, w3x6-4m5h-cxqf, 6588-8gv4-xfgh), 10.0.9 ([GHSA-23rf-6693-g89p](https://github.com/advisories/GHSA-23rf-6693-g89p), cvvh-rhrc-wg4q, g8r8-53c2-pm3f, 8q5v-6pqq-x66h, mmjf-rqrv-855v), 10.0.12 (7hqp-7c5m-4vq6, r955-8q5j-3h83, c399-9853-6jmj). |

The local shared patch exceeds those ranges. The vulnerable package resolutions remain open. Separately authorize servicing the parent packages, removing the old Pkcs resolution and validating all graphs on supported patches (at least 10.0.7 for Data Protection, 10.0.13 for Pkcs and XML against this feed). Repeat restore audit, tests, artifact and worker inspection before release. Reassess against then-current advisories.

## Gates outside local acceptance

- Confirm Supabase version, role authority, Supavisor custom logins, external TLS, Data API/PostgREST isolation and backups. Confirm the MonsterASP worker patch, full IIS identity, PFX access, recycling, idle restart, memory, outbound PostgreSQL and Resend access, HTTPS and trusted proxy behavior. Provider terms and commercial eligibility still gate any Free preview.
- Preview noindex is not automatic and robots allows root indexing. Review canonical host, privacy, verified sender, server-enforced submission controls, browser/device visuals and packaging (Roslyn BuildHost directories, PDBs and placeholders). A failed notification can follow storage. Missing Resend credentials do not disable collection.
- No Phase 7.3 work, hosting, deployment, purchase, remote CI, existing database access, live email, installation, configuration change, migration edit, SQL edit, dependency update, frontend change or Git staging/commit/push. Public vulnerability metadata checks were separate from hosted infrastructure.
