# Project Handoff

## Project Goal

Create a maintainable desktop utility for FUCHS_YK Opcenter engineering work. The tool should reduce manual Visual Studio and Opcenter web operations for solution build and App publish/deploy workflows.

## Completed Content

- Created WPF project targeting `net9.0-windows`.
- Implemented Build tab:
  - Local Lib/App solution discovery.
  - Checkbox selection.
  - Compile-order sorting from `编译顺序.xlsx`.
  - Siemens Reference Manager package restore before build.
  - MSBuild rebuild.
  - Build log and progress bar.
  - Windows taskbar progress.
- Implemented Publish tab:
  - Username, Password, Host inputs.
  - OAuth token acquisition using fixed client Basic Auth and user form credentials.
  - Remote App loading from engineering OData service.
  - Displays `ShortName`, publishes with `ProjectName`.
  - Staged publish workflow with six visible stages.
  - Host status display.
  - Stop/deploy/start sequencing with deploy allowed when host is stopped from logical or monitoring status.
  - Database scaffold attempted and skipped on failure.

## Incomplete Content

- No automated tests yet.
- No cancellation button for long publish/build operations.
- No persisted settings for Host/User/Plant/HostName.
- No robust official database-update detection before scaffold.
- UI and orchestration are still concentrated in `MainWindow.xaml.cs`.

## Current Problems

- Publish workflow depends on a live Opcenter environment and exact host state semantics.
- `ScaffoldDatabaseCommand` is optimistic: errors are skipped by design.
- OAuth client credential is hardcoded because it was found in existing local code and verified against the environment.
- Several environment paths are hardcoded for the current machine.

## Risks

- Opcenter command response schemas may vary by version.
- Host status polling may need additional accepted states.
- Storing default password in UI is convenient but sensitive and should be moved to secure settings.
- Build may fail if Visual Studio or Siemens tooling path changes.

## Technical Debt

- `MainWindow.xaml.cs` is large and mixes UI, parsing, process execution, and HTTP orchestration.
- No MVVM separation.
- No typed DTOs for most OData command responses.
- No retry policy beyond polling loops.

## Recent Modifications

- Added Publish stage indicators.
- Hid status polling endpoints from Publish Log.
- Changed database update to attempt `ScaffoldDatabaseCommand` and skip on failure.
- Changed deploy wait condition to accept stopped logical/monitoring status, not full internal stopped status.

## Current Priority

Stabilize publish orchestration with real Opcenter command responses. The next useful work is to extract HTTP and host status logic into testable services and add tests for parsing and state transitions.

