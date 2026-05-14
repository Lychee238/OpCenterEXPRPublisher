# Architecture

## System Architecture

SolutionBrowser is a single-process WPF desktop app. The UI and orchestration currently live in `MainWindow.xaml` and `MainWindow.xaml.cs`. The application has two primary workflows:

- Build workflow: local filesystem scan, compile-order parsing, Reference Manager restore, MSBuild rebuild.
- Publish workflow: OAuth token acquisition, App retrieval, staged OData command execution, host status polling.

## Directory Responsibilities

```text
SolutionBrowser.csproj
  Defines the WPF .NET 9 Windows executable.

App.xaml / App.xaml.cs
  WPF application bootstrap.

MainWindow.xaml
  UI layout for Build and Publish tabs.

MainWindow.xaml.cs
  Application state, file scanning, Excel parsing, build orchestration,
  publish orchestration, HTTP calls, log output, and stage status.

docs/
  Engineering handoff, architecture, current status, decisions, and AI rules.
```

## Module Relationships

- `MainWindow` owns all runtime state:
  - `_libSolutions`
  - `_appSolutions`
  - `_publishApps`
  - `_libLevels`
  - `_dependencies`
  - `_publishStages`
- `SolutionItem` represents local and remote solution/app entries.
- `PublishStageItem` drives the publish stage UI.
- `HostStatus` normalizes monitoring response fields into workflow predicates such as `IsStarted`, `IsStopping`, and `CanDeploy`.

## Data Flow

Build flow:

1. Scan `.sln` files under `C:\FUCHS_YK\FunctionalBlocks` and `C:\FUCHS_YK\Projects`.
2. Parse `C:\Users\Administrator\Desktop\编译顺序.xlsx`.
3. User checks Lib/App entries.
4. Checked Libs are sorted by workbook level; Apps are built after Libs.
5. For each selected solution:
   - Run Siemens Reference Manager restore target.
   - Detect changed `SimaticITPackages`.
   - Run MSBuild `Rebuild`.
6. Progress updates page progress bar and Windows taskbar progress.

Publish flow:

1. User enters Username, Password, and Host.
2. Load Apps obtains OAuth token with fixed client Basic Auth and user credentials in form body.
3. App list is loaded from `RetrieveSolutionAppsFunction`; `ShortName` is displayed and `ProjectName` is used as command `AppName`.
4. User checks Apps and clicks Publish.
5. Publish executes staged commands:
   - Reload App
   - Build Solution
   - Stop Host if needed
   - Deploy
   - Update Database
   - Start Host
6. Host status is polled through administration and monitoring endpoints; polling requests are intentionally hidden from Publish Log.

## API Flow

Authentication:

- `POST http://{Host}/sit-auth/OAuth/Token`
- Header: fixed client Basic Auth `s6BhdRkqt3:gX1fBat3bV`
- Body: `grant_type=password&username={Username}&password={Password}&scope=global`

Publish App loading:

- `GET http://{Host}/sit-svc/engineering/odata/RetrieveSolutionAppsFunction(function=@x)?@x=%7B%7D`

Publish commands:

- `ReloadSolutionAppCommand`
- `BuildSolutionPackageCommand`
- `StopCommand`
- `PreChecksForDeployCommand`
- `DeployCommand`
- `ScaffoldDatabaseCommand`
- `StartCommand`

Host status:

- `POST GetHostsInfoCommand`
- `GET /sit-svc/monitoring?PlantId=WT`

## State Management

State is currently held directly in `MainWindow` fields. WPF bindings use mutable POCOs:

- `SolutionItem.IsChecked`
- `SolutionItem.IsPublishChecked`
- `PublishStageItem.State`

No MVVM framework is currently used. This is acceptable for the current tool size but is a known technical debt.

## Core Dependencies

- WPF controls and taskbar progress via `System.Windows` and `System.Windows.Shell`.
- `HttpClient` for Opcenter service calls.
- `JsonDocument` for dynamic OData response parsing.
- `ZipFile` and `XDocument` for reading `.xlsx` OpenXML content.
- External Siemens MSBuild target:
  `Siemens.SimaticIt.ReferenceManager.targets`.

