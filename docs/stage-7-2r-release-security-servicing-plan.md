# Phase 7.2R release security and toolchain servicing plan

**16 December 2026 · Ready for remediation approval.** The user closed Phase 7.2 for local integration. Stages 6A, 6B and 6C retain their acceptance and historical evidence. The 226-test Release suite, shared-shutdown regression, published Kestrel and IIS Express results belong to Stage 6C. No new build or integration run was needed for this assessment. Infrastructure preparation requires a subsequent decision.

## Security decision

The current graphs have **14 distinct advisories** across three transitive packages. The Windows framework-dependent publish obtains the three assemblies from the worker's ASP.NET Core shared framework. Service the package graphs and verify the worker runtime independently. The local 10.0.16 framework is already on the December security patch. No evidence establishes a compromised key ring or justifies replacing certificates, keys or the encryption model.

The read-only command below exited 0 and listed vulnerabilities. The first sandbox invocation failed accessing the SDK telemetry registry. The successful retry used telemetry opt-out and approved external access. Official advisory records and target package manifests were retrieved separately.

```powershell
dotnet list Eterna.slnx package --vulnerable --include-transitive --no-restore --source https://api.nuget.org/v3/index.json
```

### Confirmed advisory inventory

DP = Microsoft.AspNetCore.DataProtection, XML = System.Security.Cryptography.Xml, Pkcs = System.Security.Cryptography.Pkcs. Ranges below are inclusive on the lines resolved by Eterna. The proposed serviced line is **10.0.16** throughout. Remove the Web 9.x design-time path by servicing its parent. The first fixed patches are useful for interpreting evidence and are below the December release.

| Package | Advisory | CVE | NuGet severity | Affected releases | First fixed |
|---|---|---|---|---|---|
| DP | [GHSA-9mv3-2cwr-p262](https://github.com/advisories/GHSA-9mv3-2cwr-p262) | CVE-2026-40372 | Critical | 10.0.0–10.0.6 | 10.0.7 |
| Pkcs | [GHSA-846f-f764-76mx](https://github.com/advisories/GHSA-846f-f764-76mx) | CVE-2026-84008 | High | 10.0.0–10.0.12 and 9.0.0–9.0.20 | 10.0.13 and 9.0.21 |
| Pkcs | [GHSA-2fmv-rv2c-59x7](https://github.com/advisories/GHSA-2fmv-rv2c-59x7) | CVE-2026-70162 | Moderate | 10.0.0–10.0.12 and 9.0.0–9.0.20 | 10.0.13 and 9.0.21 |
| XML | [GHSA-37gx-xxp4-5rgx](https://github.com/advisories/GHSA-37gx-xxp4-5rgx) | CVE-2026-33116 | High | 10.0.0–10.0.5 | 10.0.6 |
| XML | [GHSA-w3x6-4m5h-cxqf](https://github.com/advisories/GHSA-w3x6-4m5h-cxqf) | CVE-2026-26171 | High | 10.0.0–10.0.5 | 10.0.6 |
| XML | [GHSA-6588-8gv4-xfgh](https://github.com/advisories/GHSA-6588-8gv4-xfgh) | CVE-2026-32203 | High | 10.0.0–10.0.5 | 10.0.6 |
| XML | [GHSA-cvvh-rhrc-wg4q](https://github.com/advisories/GHSA-cvvh-rhrc-wg4q) | CVE-2026-47302 | High | 10.0.0–10.0.9 | 10.0.10 |
| XML | [GHSA-g8r8-53c2-pm3f](https://github.com/advisories/GHSA-g8r8-53c2-pm3f) | CVE-2026-47304 | High | 10.0.0–10.0.9 | 10.0.10 |
| XML | [GHSA-23rf-6693-g89p](https://github.com/advisories/GHSA-23rf-6693-g89p) | CVE-2026-50648 | High | 10.0.0–10.0.9 | 10.0.10 |
| XML | [GHSA-8q5v-6pqq-x66h](https://github.com/advisories/GHSA-8q5v-6pqq-x66h) | CVE-2026-50525 | High | 10.0.0–10.0.9 | 10.0.10 |
| XML | [GHSA-mmjf-rqrv-855v](https://github.com/advisories/GHSA-mmjf-rqrv-855v) | CVE-2026-50527 | High | 10.0.0–10.0.9 | 10.0.10 |
| XML | [GHSA-7hqp-7c5m-4vq6](https://github.com/advisories/GHSA-7hqp-7c5m-4vq6) | CVE-2026-96960 | High | 10.0.0–10.0.12 | 10.0.13 |
| XML | [GHSA-r955-8q5j-3h83](https://github.com/advisories/GHSA-r955-8q5j-3h83) | CVE-2026-96958 | High | 10.0.0–10.0.12 | 10.0.13 |
| XML | [GHSA-c399-9853-6jmj](https://github.com/advisories/GHSA-c399-9853-6jmj) | CVE-2026-96959 | High | 10.0.0–10.0.12 | 10.0.13 |

Microsoft's DP FAQ gives narrower runtime conditions than the package range. Its primary case involves a loaded 10.0.6 NuGet binary on non-Windows net10.0. The secondary case consumes a net462/netstandard2.0 asset. Eterna's inspected Windows net10.0 publish matches neither. Treat the package finding as actionable without attributing this critical vulnerability to the Windows worker. For Pkcs/XML, cryptographic processing is relevant to certificate/key handling. This inventory establishes version exposure where those packages load, without establishing an externally reachable vulnerable operation. [Microsoft advisory and FAQ](https://github.com/advisories/GHSA-9mv3-2cwr-p262)

### Current dependency evidence

All seven projects target net10.0. Inspected each csproj, Directory.Build.props and all seven obj/project.assets.json target graphs. No repository central package version file, packages.lock.json, global.json or NuGet.Config was found. Microsoft.NETCore.App is implicit across the solution. Web additionally references Microsoft.AspNetCore.App through Microsoft.NET.Sdk.Web. Test harness assets and framework references must be assessed in the context of the individual project.

| Project | Direct packages from csproj (Microsoft prefixes abbreviated) | Current audit |
|---|---|---|
| Domain | None | Clear in this feed |
| Application | FluentValidation 12.1.1, Extensions.DependencyInjection.Abstractions, Logging.Abstractions and Options 10.0.0 | Clear |
| Infrastructure | AspNetCore.DataProtection.EntityFrameworkCore, EntityFrameworkCore, EFCore.Design, EFCore.Relational, Extensions.Configuration.EnvironmentVariables/FileExtensions/Json, Extensions.Hosting.Abstractions, Extensions.Http, Npgsql.EntityFrameworkCore.PostgreSQL, all 10.0.0 | DP, XML and Pkcs 10.0.0 |
| Web | EFCore.Design 10.0.0 | Pkcs 9.0.0 |
| Application.Tests | Extensions.Logging.Abstractions and Options 10.0.0 plus common test packages | Clear |
| Infrastructure.Tests | EFCore.InMemory and Extensions.Configuration 10.0.0 plus common test packages | DP, XML and Pkcs 10.0.0 |
| Web.Tests | AspNetCore.Mvc.Testing 10.0.0 plus common test packages | DP, XML and Pkcs 10.0.0 |

Common test packages are Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3 and xunit.runner.visualstudio 3.1.4. None of the three flagged packages is a direct declaration. Resolved edges explain the project differences:

- Infrastructure → DataProtection.EntityFrameworkCore → DataProtection → Cryptography.Xml → Cryptography.Pkcs (each 10.0.0). Infrastructure.Tests consumes Infrastructure. Web.Tests consumes Web → Infrastructure. Both test graphs carry the repository chain. DP persistence is used in production.
- In Infrastructure and Web, EFCore.Design 10.0.0 also brings Microsoft.Build.Tasks.Core 17.14.28 (Pkcs minimum 9.0.0, XML minimum 9.0.0) and Microsoft.CodeAnalysis.Workspaces.MSBuild 4.14.0 (Pkcs minimum 7.0.2, XML minimum 7.0.1). Infrastructure selects 10.0.0, while Web retains the 9.0.0 Pkcs tooling resolution. Test projects do not ship with the website. PrivateAssets=all limits propagation of EF Design but its content can enter the startup project's publish.
- The retained Stage 6B publish contains 193 files. Its Web deps manifest has 14 libraries, including the EF Data Protection repository 10.0.0. Neither that manifest nor the nested Roslyn BuildHost deps manifest lists any flagged library. Recursive inspection found zero loose DLLs for those three names. The runtimeconfig requests NETCore.App and AspNetCore.App 10.0.0 as baselines. Stage 6C recorded all three DLLs in local AspNetCore.App 10.0.16 with file version 10.0.1626.57010. File inventory identifies the expected assembly supplier. Hosted module paths and file versions still need observation.

### Proposed edits after authorization

Use existing PackageReferences and Microsoft patch alignment. Preserve both Design references for the migration project and startup project until tooling verification establishes redundancy. Proposed changes all start at 10.0.0. No new direct cryptography references.

| File | References to set to 10.0.16 | Expected effect and specific regression |
|---|---|---|
| src/Eterna.Infrastructure/Eterna.Infrastructure.csproj | Microsoft.AspNetCore.DataProtection.EntityFrameworkCore | Official net10.0 nuspec raises DP and EF Core minima to .16. DP raises XML to .16, XML raises Pkcs to .16. Validate key compatibility across the version change. |
| Same | Microsoft.EntityFrameworkCore, Microsoft.EntityFrameworkCore.Relational, Microsoft.EntityFrameworkCore.Design | Align runtime and design assemblies. Confirm both migration SQL generations, Npgsql queries and history names. Provider 10.0.0 explicitly accepts EF Core/Relational [10.0.0,11.0.0). |
| Same | Microsoft.Extensions.Hosting.Abstractions | DP .16 requires this direct reference at .16 or higher. Avoid direct-dependency-wins downgrade. Validate DI startup, readiness and shared shutdown. |
| src/Eterna.Web/Eterna.Web.csproj | Microsoft.EntityFrameworkCore.Design | .16 drops the direct Microsoft.Build.Tasks.Core edge and uses Roslyn Workspaces.MSBuild 5.0.0 whose net9.0 group drops both crypto edges. Expect Web Pkcs 9.0.0 to disappear. Verify actual Web assets, design-time EF commands and republished contents. |
| tests/Eterna.Infrastructure.Tests/Eterna.Infrastructure.Tests.csproj | Microsoft.EntityFrameworkCore.InMemory | Align Microsoft's EF provider with EF runtime .16. Verify the Infrastructure suite and fresh resolved graph. |

Keep unrelated packages at their declared versions unless a fresh restore demonstrates a specific conflict. In particular, keep Npgsql/provider and Mvc.Testing on the existing major and version. Do not insert speculative overrides. Stop on a downgrade, an additional vulnerable path or a changed migration and report its exact edge before expanding scope. Source metadata supports these predictions, while a fresh restore is the acceptance test. [EF Design manifest](https://api.nuget.org/v3-flatcontainer/microsoft.entityframeworkcore.design/10.0.16/microsoft.entityframeworkcore.design.nuspec) · [DP repository manifest](https://api.nuget.org/v3-flatcontainer/microsoft.aspnetcore.dataprotection.entityframeworkcore/10.0.16/microsoft.aspnetcore.dataprotection.entityframeworkcore.nuspec) · [EF package alignment](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore/10.0.16)

## Toolchain and audit

Windows x64 has SDKs 8.0.134, 9.0.317, 9.0.321 and selected 11.0.101. NETCore.App and AspNetCore.App 10.0.16 are installed. dotnet-ef reports 10.0.12. CI currently requests 10.0.x. Use the Microsoft December 8 security release **SDK 10.0.405** with .NET and ASP.NET Core runtimes 10.0.16. Leave other SDK majors installed. EF CLI 10.0.12 is on the same major and already runs locally. Check both contexts under the selected SDK. An older-tool warning is possible against EF .16. If aligning the CLI, seek separate tool-update approval for dotnet-ef 10.0.16. [Microsoft downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) · [Windows installation](https://learn.microsoft.com/en-us/dotnet/core/install/windows)

After approval, choose **SDK 10.0.405 → Windows x64 installer** on Microsoft's download page, verify the published SHA-512 on the download confirmation page against `Get-FileHash .\dotnet-sdk-10.0.405-win-x64.exe -Algorithm SHA512`, and verify the Microsoft signature using `Get-AuthenticodeSignature`. Run the verified installer with administrative approval for the machine-wide installation. From a fresh shell in the repository, verify `where.exe dotnet`, `dotnet --list-sdks`, `dotnet --list-runtimes`, `dotnet --info`, `dotnet --version` and `dotnet ef --version`.

Proposed repository-root global.json:

```json
{
  "sdk": {
    "version": "10.0.405",
    "rollForward": "disable",
    "allowPrerelease": false
  }
}
```

Exact selection makes release inputs reproducible and exposes a missing SDK immediately. Review the pin on each security release. Have CI install the exact pin before relying on it remotely (the current floating 10.0.x could advance). No workflow change or remote run is part of this assessment. [Microsoft SDK selection](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json)

**NU1900.** Six existing assets files record failure to load nuget.org's service index during restore. Domain has no such entry. The effective configs listed by restore contain nuget.org and the Visual Studio offline source, with no explicit auditSources. Current cache files include base 881055 bytes, update 2 bytes and index 505 bytes. The independent explicit-source query succeeded and the official online metadata was reachable in the approved read-only context. Existing restore logs explain how a build can repeat NU1900 while a separate audit succeeds. They do not identify the historical DNS, proxy or sandbox cause. Keep audit enabled. [NuGet audit sources and diagnostics](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages)

## Publish and repository hygiene

The two BuildHost directories match contentFiles in Microsoft.CodeAnalysis.Workspaces.MSBuild 4.14.0 reached through Web EF Design. They support Roslyn design-time project loading. No runtime project-loading requirement was identified. First inspect the .16 publish because the parent changes Roslyn. Retain the directories for this servicing change. A later packaging-only change may exclude their publish content after both design-time SQL generation and published startup pass. Keep the four project PDBs for matching stack traces and private diagnostic symbols. Keep deployment files outside public static directories. The two empty-image-directory placeholders under wwwroot/images/{portfolio,technologies}/.gitkeep can be excluded from future publish if asset checks pass. Preserve them in source. No trimming, RID, single-file or self-contained change is proposed.

| Working-tree category before this plan | Inventory |
|---|---|
| Approved tracked changes (8) | Stage 4 health/readiness document, Infrastructure csproj and DatabaseConnectivityProbe, Web Hosting DataProtectionCertificateLoader, DataProtectionKeyStoreWarmup, DataProtectionOptions and HealthEndpoints, Web HealthAndRecoveryTests |
| SQL and canonical database docs | database/production/01-roles-and-schemas.sql, 02-application-permissions.sql, 03-data-protection-permissions.sql, README.md |
| Tests and reusable probes | Infrastructure.Tests DatabaseConnectivityProbeTests, PostgresPoolResetIntegrationTests, ProductionDatabaseSecurityTests, integration/stage-6a-authority-probes.ps1 and stage-6b-published.py under tests |
| Canonical untracked docs | codex-onboarding, production-deployment-runbook, production-recovery-runbook, stage-5-supabase-production-setup, stage-6-integration-validation-plan and Stage 6A/6B/6C reports under docs |
| Repository instructions | Eight AGENTS.md (root, database, docs, tests and four src projects) and eight .agents/skills/eterna-*/SKILL.md |
| Disposable generated output | The two SQL files listed below, plus the ignored publish directory in the same run root |

No other untracked category surfaced. The generated SQL contains project migration DDL/history, with no credential marker found in the inspection. The prior artifact security review applies to the historical output. Generated outputs should stay outside source control. No unrelated file is proposed for deletion.

**Optional cleanup approval** applies solely to `.stage6b-71b5f4e847684df092b01714de36c6ad/DataProtectionKeyContext.sql` (983 bytes) and `.stage6b-71b5f4e847684df092b01714de36c6ad/EternaDbContext.sql` (2323 bytes). Retain the ignored sibling publish used for comparison unless its removal is approved separately. Do not delete the parent directory. Prefer the probes' unique temporary directories outside the checkout. No ignore change is needed.

## Remediation acceptance after approval

1. Install/verify the selected SDK, apply the SDK policy and approved csproj edits. Record exact SDK, EF CLI, framework and effective sources.
2. Run `dotnet restore Eterna.slnx --force-evaluate --no-http-cache -p:NuGetAudit=true -p:NuGetAuditMode=all`. Require successful resolution with no downgrade or NU1900/audit-source failures. Verify current vulnerability index and data pages are readable. Record audit time and source. Successful restore alone establishes package availability.
3. Repeat the explicit-source no-restore audit above. Inspect output per project for zero known direct/transitive vulnerabilities, including during test/tool resolution. An exit code of zero also occurs when findings exist. Compare the new assets for each flagged path.
4. Run `dotnet build Eterna.slnx -c Release --no-restore`, targeted Data Protection, health and lifecycle tests, then `dotnet test Eterna.slnx -c Release --no-build`. Record warnings and counts against 226. Generate both reviewed EF SQL sets without altering migrations.
5. Run `dotnet publish src/Eterna.Web/Eterna.Web.csproj -c Release --no-restore --self-contained false -o <new-private-run-directory>`. Inspect runtimeconfig, deps manifests, DLL/file versions, IIS web.config, symbols, BuildHosts and static content. Check for secrets and test artifacts without logging sensitive values.
6. With synthetic credentials/certificates on a verified disposable PostgreSQL fixture, bootstrap an old-version encrypted ring and antiforgery pair. Restart on the serviced artifact with stable Eterna.Web identity and the same database. Verify old payload decryption, previous-certificate overlap, new encryption under the primary, corrupt-ring rejection, readiness 503/200 through outage/recovery and shared shutdown. Use the existing focused Stage 6B Kestrel/IIS Express lifecycle modes, including ANCM offline stop, session and listener closure. Preserve evidence for unchanged Stage 6A authority and Stage 6B asset/startup cases. Never target localhost:5432.
7. Record audit, restore, build, test, publish and worker evidence separately. Clean only resources created by the run. Accept local servicing only when all four affected graphs are clear, the selected framework is serviced and continuity passes. Escalate new advisories or compatibility changes before release.

## Decisions still outstanding

Phase 7.3 requires separate approval after servicing. Validate Supabase version and provisioning authority, Supavisor custom roles, TLS, Data API/PostgREST isolation and backup/restore. At MonsterASP verify runtime patch and loaded assemblies, worker identity/PFX, recycling and idle shutdown, memory and cold starts (including the unexplained IIS timeout), connectivity to Supabase and Resend, HTTPS and trusted proxies. Resolve Free commercial-use and personal-data terms before public use. No purchase is authorized.

Phase 7.4 retains server-enforced contact controls, storage-before-notification failure behavior, verified Resend sender, privacy review, preview noindex/robots, canonical host, final public configuration and browser/device acceptance.

**Approval requested** for the SDK installation and exact selection policy, the listed reference updates and local verification. Decide separately whether to remove the two generated SQL files. This plan records no dependency changes or infrastructure preparation.

## Approved execution update

The user authorized SDK installation and the seven package updates. See [execution report](stage-7-2r-servicing-execution-report.md). SDK 10.0.405 is installed and pinned. Restore and audit are clear, 226 solution tests passed, and cross-version key continuity passed. Phase 7.2R is PARTIAL PASS because the required IIS offline transition failed. The earlier proposed cleanup is superseded by explicit preservation of all pre-existing Stage 6B artifacts. Phase 7.3 remains unauthorized.

The final targeted IIS investigation reproduced the original HTTP acceptance failure. ANCM detected the offline marker and IIS Express was observed to have exited cleanly at the cleanup poll. Runtime database sessions were first observed at zero 0.234 seconds after marker creation. The standalone listener closed without a marked 503 in one of two executions. The existing gate remains open for review of the proposed IIS Express versus full IIS acceptance criteria. See the [execution report](stage-7-2r-servicing-execution-report.md#final-targeted-iis-acceptance).

Phase 7.2R passed local release-security servicing and integration acceptance after three successful standalone IIS Express runs under the approved criterion. Formal closure awaits review. Full IIS and MonsterASP still require the marked HTTP 503. See the [execution report](stage-7-2r-servicing-execution-report.md#approved-standalone-iis-express-acceptance-correction). Phase 7.3 remains unauthorized.
