# SolutionBrowser

## Project Overview

SolutionBrowser is a Windows WPF utility for Opcenter/SimaticIT engineering work on the FUCHS_YK environment. It helps operators and developers browse local Lib/App solutions, build selected solutions in the correct compile order, and publish selected Opcenter Apps through engineering and administration OData commands.

## Goals

- Show local Lib solutions from `C:\FUCHS_YK\FunctionalBlocks`.
- Show local App solutions from `C:\FUCHS_YK\Projects`.
- Build only checked solutions, sorted by the compile order workbook.
- Restore Opcenter Reference Manager packages before each build.
- Publish Apps loaded from the Opcenter engineering service.
- Guide publish execution through visible stages and host status.

## Tech Stack

- .NET 9
- WPF on `net9.0-windows`
- MSBuild from Visual Studio 2022 Community
- Siemens Opcenter/SimaticIT Reference Manager MSBuild target
- HTTP/OData calls via `HttpClient`
- OpenXML `.xlsx` parsing through `System.IO.Compression` and XML APIs

## Project Structure

```text
SolutionBrowser/
  App.xaml
  App.xaml.cs
  AssemblyInfo.cs
  MainWindow.xaml
  MainWindow.xaml.cs
  SolutionBrowser.csproj
  README.md
  AGENTS.md
  docs/
```

## How to Start

Build and run from the project root:

```powershell
dotnet build
.\bin\Debug\net9.0-windows\SolutionBrowser.exe
```

The app expects this machine layout:

- `C:\FUCHS_YK\FunctionalBlocks`
- `C:\FUCHS_YK\Projects`
- `C:\Users\Administrator\Desktop\编译顺序.xlsx`
- `C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe`
- `C:\Program Files\Siemens\SimaticIT\Unified\bin\Siemens.SimaticIt.ReferenceManager.targets`

## How to Develop

1. Read `AGENTS.md` and `docs/*` before changing code.
2. Keep changes local and narrowly scoped.
3. Build with `dotnet build`.
4. Test Build and Publish workflows manually against the target Opcenter environment when changing orchestration logic.
5. Update docs when behavior or workflow changes.

## Current Progress

- WPF application created.
- Build tab implemented with Lib/App checklists.
- Build order is derived from `编译顺序.xlsx`.
- Build uses Reference Manager package restore, then MSBuild rebuild.
- Page and Windows taskbar build progress are implemented.
- Publish tab implemented with authentication inputs, remote App loading, staged publish workflow, and host status display.

## Next Plan

- Add a safer database update decision based on official Opcenter command response fields.
- Improve publish stage visuals and add retry/cancel controls.
- Add automated unit tests for Excel parsing, App parsing, host status parsing, and build ordering.
- Move environment constants into a configuration file or settings panel.

