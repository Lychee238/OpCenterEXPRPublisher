# Decisions

## Current Architecture Decisions

- Use WPF instead of web UI because the tool targets a Windows engineering workstation and needs to launch local MSBuild/tooling.
- Keep the app as a single executable with no external NuGet packages for now.
- Use direct OpenXML parsing for `.xlsx` instead of Excel COM to avoid requiring Office automation.
- Use Siemens Reference Manager MSBuild target for package restore, not generic NuGet restore.
- Use remote App list from Opcenter for Publish, not local App solutions.

## Why This Design

- The current workstation already has .NET 9, Visual Studio MSBuild, and Siemens tooling installed.
- Direct WPF is sufficient for internal operational tooling.
- Avoiding extra packages keeps deployment simple in a locked-down engineering environment.
- Reference Manager restore is required to match Visual Studio's Restore Package behavior.

## Abandoned Options

- Generic `MSBuild /t:Restore` was abandoned because it does not match Visual Studio Reference Manager package restore.
- Local Project.config-derived App list for Publish was abandoned after the service endpoint was provided.
- Waiting for all host status fields to be `Stopped` was abandoned because real status can be `Internal=Ready, Logical=Stopped, Monitoring=Stopped` and still be deployable.

## Designs That Should Not Be Changed Lightly

- Build should compile only checked items, not automatically add dependencies.
- Build should sort checked Libs by workbook compile order and place Apps after Libs.
- Publish should use remote `ShortName` for display and `ProjectName` for command `AppName`.
- Polling endpoints should not spam Publish Log.
- Database scaffold currently tries once and skips on failure.

