# Syncfusion.Telemetry: Telemetry stays enabled in Release desktop builds

A minimal WPF (.NET Framework 4.8) repro demonstrating that `Syncfusion.Telemetry` (bundled transitively with `Syncfusion.SfChart.WPF` `35.1.46`) remains **enabled by default** and attempts to send outbound telemetry to Azure Application Insights from **deployed Release desktop applications** running without a debugger.

Syncfusion.SfChart.WPF `35.1.46` (latest on nuget.org), .NET Framework 4.8.

![Release build without a debugger attempting 11 outbound connections to eastus-8.in.applicationinsights.azure.com:443](screenshot.png)

## Documented vs. actual behavior

The [Syncfusion Essential Studio Telemetry documentation](https://help.syncfusion.com/common/essential-studio/telemetry) states:

> Telemetry is automatically disabled in production environments. No data is collected from deployed applications or end users.

And under **Telemetry in Development Mode Only**:

> Telemetry is designed to run only in development environments.
>
> - Enabled by default during development
> - Automatically disabled in production builds
> - No data is collected from deployed applications
>
> This ensures that telemetry does not affect your application users or production systems

**Actual behavior:** In a Release build of a WPF desktop application launched directly on a normal Windows machine (no debugger, no `DOTNET_ENVIRONMENT` / `ASPNETCORE_ENVIRONMENT`, no CI/cloud variables), `Telemetry.IsTelemetryEnabled` is `True`, the detected environment is `"Development"`, and instantiating a single `SfChart` immediately triggers multiple outbound HTTPS connection attempts to `eastus-8.in.applicationinsights.azure.com:443`.

## Steps to reproduce

1. Build the solution in **Release** mode:
   ```powershell
   dotnet build SyncfusionTelemetryReleaseRepro.sln -c Release
   ```
   (Or open `SyncfusionTelemetryReleaseRepro.sln` in Visual Studio, switch to **Release**, and build.)
2. Run the compiled Release executable **without a debugger** (outside CI environments where `CI` / `BUILD_NUMBER` etc. are set):
   ```powershell
   .\SyncfusionTelemetryReleaseRepro\bin\Release\net48\SyncfusionTelemetryReleaseRepro.exe
   ```
   *(Optional: set `SYNCFUSION_LICENSE_KEY` to suppress the trial banner.)*

To inspect outbound traffic safely without Fiddler/Wireshark and without sending any data over the network, the app starts a local loopback proxy (`127.0.0.1`) via `WebRequest.DefaultWebProxy` before loading Syncfusion, logs each incoming request line, and rejects the tunnel with `502 Bad Gateway`.

**Expected:** In a Release build running without a debugger, telemetry is automatically disabled and no outbound requests are attempted.

**Actual:**
- `Build configuration`: `Release`
- `Debugger.IsAttached`: `False`
- `Telemetry.IsTelemetryEnabled`: `True`
- `Detected environment`: `Development`
- Multiple `CONNECT eastus-8.in.applicationinsights.azure.com:443 HTTP/1.1` attempts are logged as soon as `SfChart` initializes.

### Comparing with explicit `Telemetry.Disable()`

Run the same Release executable with `--disable`:
```powershell
.\SyncfusionTelemetryReleaseRepro\bin\Release\net48\SyncfusionTelemetryReleaseRepro.exe --disable
```
This calls `Syncfusion.Telemetry.Telemetry.Disable()` before creating any Syncfusion controls; `Telemetry.IsTelemetryEnabled` becomes `False` and **0** outbound requests are attempted.

## Root cause

In `Syncfusion.Telemetry.dll` (`35.1.46`):

1. `Telemetry.IsTelemetryEnabled` initializes to `!IsDesignerMode()`, which is `true` for any regular desktop executable (only IDE designers such as `devenv`, `xdesproc`, `wpfsurface`, `designtoolsserver`, and `riderwpfpreviewerlauncher` return `true`).
2. `Telemetry.TrackComponent()` and `Telemetry.TrackFeature()` gate on `TelemetryEnvironmentDetector.GetEnvironment().ToLower().Contains("development")`.
3. `TelemetryEnvironmentDetector.GetEnvironment()` does **not** check whether the application is a Release build or whether a debugger is attached. It checks only:
   - CI variables (`CI`, `CONTINUOUS_INTEGRATION`, `BUILD_NUMBER`, `RUN_ID`, `TF_BUILD`, `GITHUB_ACTIONS`, `GITLAB_CI`, `CIRCLECI`, `JENKINS_URL`, `TRAVIS`, `APPVEYOR`, `BUILDKITE`) → `"CI"`
   - Automated test variables (`RUNNING_TESTS`, `AUTOMATED_TESTS`, `NUNIT_RUNNER`, `XUNIT_RUNNER`, `TEST_MODE`) → `"AutomatedTests"`
   - `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`
   - Web/cloud hosting variables (`WEBSITE_INSTANCE_ID`, `WEBSITE_DEPLOYMENT_ID`, `APPSETTING_WEBSITE_SITE_NAME`, `KUBERNETES_SERVICE_HOST`, `DOCKER_HOST`, `RAILWAY_ENVIRONMENT_NAME`, `RENDER_INSTANCE_ID`, `HEROKU_DYNO_ID`, `AWS_LAMBDA_FUNCTION_NAME`, `SERVER_PORT`) → `"Production"`
   - **Default fallback when none of the above are set:** `"Development"`.
4. Standard deployed Windows desktop applications (WPF / WinForms) do not set cloud-hosting or ASP.NET environment variables, so every end-user installation is misclassified as `"Development"` and attempts to send telemetry to `https://eastus-8.in.applicationinsights.azure.com/v2/track`.

Additionally, `Syncfusion.Telemetry.dll` cannot simply be omitted from deployment because Syncfusion WPF assemblies (e.g., `Syncfusion.SfChart.WPF.dll`, `Syncfusion.SfSkinManager.WPF.dll`, `Syncfusion.Shared.WPF.dll`) hold a direct compile-time assembly reference to `Syncfusion.Telemetry` (including `Syncfusion.Telemetry.ComponentName` in fields and static constructors).

## Compliance and regulatory impact

Shipping an assembly that initiates unexpected outbound connections from deployed end-user installations creates concrete legal and compliance risks for European software and instrument manufacturers:

- **EU data privacy law (GDPR & ePrivacy):** Undeclared outbound HTTPS traffic from customer machines to a US-hosted Azure endpoint (`eastus-8.in.applicationinsights.azure.com`) exposes end-user IP addresses alongside hashed machine identifiers and system metadata. This conflicts with GDPR principles of **transparency, data minimization (Art. 5), and data protection by design and by default (Art. 25)** — especially when vendor documentation explicitly states that no data is collected from deployed applications or end users.
- **EU Cyber Resilience Act (CRA):** Products with digital elements placed on the EU market must be delivered with a **secure-by-default** configuration, minimize attack surface and unnecessary components, document all third-party components in an **SBOM**, and avoid undocumented outbound network connections.
- **Regulated and air-gapped environments:** Even after calling `Telemetry.Disable()`, being forced to deploy an assembly named `Syncfusion.Telemetry.dll` containing a hardcoded Azure Application Insights ingestion endpoint raises avoidable red flags during customer security, firewall, and SBOM audits.

## Workaround

Call `Syncfusion.Telemetry.Telemetry.Disable()` once at application startup before creating any Syncfusion controls or calling other Syncfusion APIs.

## Suggested fix

1. **Disable telemetry by default for deployed / Release desktop builds:** Do not assume `"Development"` when no cloud/CI environment variables are set. To match the documentation, telemetry should only run during actual local development (e.g., when explicitly opted in or under an attached debugger / IDE).
2. **Allow applications to omit `Syncfusion.Telemetry.dll` from deployment:**
   - **Preferred (matches the "development-only" documentation):** Move development-only telemetry out of runtime `lib/` dependencies entirely (e.g., into dev-time tooling / analyzers / a `developmentDependency="true"` package) so it is never shipped with customer applications.
   - **Minimal runtime change:** Make `Syncfusion.Telemetry.dll` optional at runtime:
     1. Replace `Syncfusion.Telemetry.ComponentName` in each UI assembly's `TelemetryService` fields and constructors with a `string` or internal enum/integer so loading controls does not require `Syncfusion.Telemetry.dll`.
     2. Check once whether `Syncfusion.Telemetry` is present (via reflection/cached delegates or a `[MethodImpl(MethodImplOptions.NoInlining)]` helper catching `FileNotFoundException`) and treat telemetry as a permanent no-op when the assembly is absent.
     3. Support excluding the runtime asset (e.g., via `<PackageReference Include="Syncfusion.Telemetry" ExcludeAssets="runtime" />` or an MSBuild property such as `<SyncfusionDisableTelemetry>true</SyncfusionDisableTelemetry>`) so customers do not have to install `Syncfusion.Telemetry.dll` at all.
