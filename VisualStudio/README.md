# Application Insights Tracer for Visual Studio

A Visual Studio extension (VSIX) that connects to an Azure Application Insights resource you choose and shows its telemetry where you write code.

| Where | What you see |
| --- | --- |
| **Code editor** | Squiggles and margin glyphs on methods (and exact lines, when symbols were deployed) that throw exceptions, fail or are slow. Hover for counts and timings. |
| **CodeLens** | Above each method with telemetry: `App Insights: 42 exceptions · 1,204 requests · p95 1.20 s · 3.1% failed`. Click for the breakdown. |
| **Error List** | Exceptions, failing and slow requests, failing and slow dependencies, and failing availability tests, as warnings. Double-click to jump to code. |
| **Dashboard** | *Tools > Application Insights Tracer*: headline numbers plus tabs for exceptions, performance, dependencies, availability and metrics (performance counters and custom metrics). |

Supports Visual Studio 2022 (17.0 and later) and Visual Studio 2026. C# only.

> **Status:** this code was written without access to a Windows build machine, so it has not been compiled or run yet. Expect to fix a few build errors on the first build; the notes under *If the build fails* cover the most likely ones.

## Build and run

Requirements: Visual Studio 2022 or 2026 with the **Visual Studio extension development** workload.

1. Open `AppInsights.VS.Tracer.sln`.
2. Set **AppInsights.VS.Tracer** as the startup project and press **F5**. A second "experimental" Visual Studio starts with the extension loaded.
3. To install it for real, build in Release and double-click `src\AppInsights.VS.Tracer\bin\Release\AppInsights.VS.Tracer.vsix`.

The unit tests (`tests\AppInsights.VS.Tracer.Core.Tests`) cover the logic that maps telemetry to code and run with `dotnet test` or Test Explorer.

## First use

1. Open the solution whose telemetry you want to see.
2. **Tools > Select Application Insights Resource...**
3. Sign in if asked, pick a resource, and choose **Connect**. The choice is remembered.
4. The dashboard opens and the editor, CodeLens and Error List fill in once the first load finishes.

### Signing in

The extension uses your own Azure account; there are no keys to configure. By default it tries, in order: the account signed in to Visual Studio, the Azure CLI (`az login`), then a browser sign-in. Change this under **Tools > Options > Application Insights Tracer > Authentication**:

- **Auto** (default) as above.
- **AzureCli** uses only the Azure CLI.
- **InteractiveBrowser** always uses a browser sign-in. Choose this to use a different account from the one Visual Studio is signed in with.

Set **Tenant ID** if the resource lives in a tenant other than your home tenant.

Your account needs read access to the resource (the built-in **Reader** or **Monitoring Reader** role is enough). Role changes can take a while to reach the query API.

## How telemetry is matched to code

- **Exceptions** are matched by method name. Stack-trace names are converted back to source names, so async methods, lambdas, local functions, nested and generic types all resolve to the method you wrote. Each exception is attributed to the method Application Insights blames and to the method that actually threw.
- **Exact lines** are used when the stack trace has file and line information, which requires PDBs to be deployed with the application. Without them the method name is marked instead.
- **Requests** are matched to:
  - MVC and Web API actions by name (`GET Home/Index`, `GET Values/Get [id]`),
  - attribute routes (`[Route("api/[controller]")]` with `[HttpGet("{id}")]` matches `GET /api/orders/{id}`),
  - minimal API endpoints (`app.MapGet("/todos/{id}", ...)`),
  - Azure Functions (`[Function("Name")]` or `[FunctionName("Name")]`).
- **Dependencies, availability tests and metrics** have no place in code, so they appear in the dashboard and the Error List only.

## Options

**Tools > Options > Application Insights Tracer**

| Setting | Default | Meaning |
| --- | --- | --- |
| Time range (hours) | 24 | How far back telemetry is analysed. Also on the dashboard. |
| Auto-refresh interval (minutes) | 5 | 0 turns it off. |
| Slow request p95 (ms) | 1000 | Requests at or above this are flagged as slow. |
| Slow dependency p95 (ms) | 1000 | Same for dependency calls. |
| Failure rate (%) | 5 | Requests and dependencies failing at or above this rate are flagged. |
| Availability (%) | 99 | Availability tests below this are flagged. |
| Minimum samples | 5 | Operations called fewer times than this are never flagged. |
| Display switches | on | Squiggles, margin glyphs, CodeLens, Error List, and CodeLens on every method. |

Squiggle colours are under **Tools > Options > Environment > Fonts and Colors** ("Application Insights: ...").

## Known limitations

- C# only. Route prefixes added in code (`MapGroup`, conventions, areas) are not followed, so those endpoints may not match their requests.
- Request problems appear in the editor and CodeLens for files that are open; in the Error List they are listed without a source location.
- CodeLens decides whether to show an indicator when a file is opened or edited. If a method gains telemetry later, its indicator appears the next time the file is edited or reopened. Indicators that are showing update on their own within about 30 seconds of a refresh.
- The query returns the top 200 exception problems, 300 operations and 200 dependencies by volume.

## If the build fails

- **NuGet version conflicts** between `Microsoft.VisualStudio.SDK` and `Microsoft.VisualStudio.LanguageServices`: both are pinned to the versions that shipped with Visual Studio 17.0 so the extension loads on every supported version. If restore complains, raise both together (for example SDK 17.8.x with LanguageServices 4.8.0) and raise the lower bound in `source.extension.vsixmanifest` to match.
- **`Microsoft.VSSDK.BuildTools`** floats on `17.*`. Pin it to the newest 17.x version if you want repeatable builds.
- **CodeLens API names** (`TracerCodeLensProvider.cs`) and **Azure.Identity types** (`TokenProviders.cs`) are the two places most likely to need a small fix against the exact package versions.

## If sign-in fails inside Visual Studio

Azure.Identity ships inside the VSIX, but Visual Studio may already have loaded different versions of its dependencies. If that causes a load failure the extension switches to the Azure CLI automatically. You can also force that: set **Authentication** to **AzureCli** and run `az login` once.

## Project layout

```
src/AppInsights.VS.Tracer.Core      netstandard2.0. No Visual Studio dependencies.
  Auth/                             Token provider interface and the Azure CLI provider
  Rest/                             Resource discovery (Resource Graph / ARM) and the query client
  Telemetry/                        KQL queries and the snapshot loader
  Mapping/                          Stack-frame name normalising, route matching, the issue index
src/AppInsights.VS.Tracer           The VSIX: package, commands, options, dashboard, resource picker,
                                    editor taggers, Error List, CodeLens callback
src/AppInsights.VS.Tracer.CodeLens  CodeLens provider (Visual Studio runs it in a separate process)
tests/AppInsights.VS.Tracer.Core.Tests
```

Data flow: `TracerStore` holds the connected resource, the latest `TelemetrySnapshot` and the `CodeIssueIndex` built from it. The editor taggers, CodeLens callback, Error List and dashboard all read from the store and update when it raises `Changed`.

## Privacy

The extension only reads. It calls Azure Resource Manager to list resources and the Application Insights query API to run the queries in `Telemetry/Queries.cs`. Telemetry stays in memory; the only things written to disk are your options, the selected resource, and (for browser sign-in) a record of which account was used. Tokens are kept in the operating system's protected token cache.
