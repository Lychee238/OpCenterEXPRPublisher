# AGENTS.md

## Project Goal

SolutionBrowser is a WPF desktop utility for FUCHS_YK Opcenter engineering workflows. It supports local solution build automation and remote App publish/deploy orchestration.

## Project Architecture

- `MainWindow.xaml`: Build and Publish UI.
- `MainWindow.xaml.cs`: Current orchestration logic for discovery, Excel parsing, build, auth, publish, status polling, and logging.
- `SolutionBrowser.csproj`: WPF .NET 9 project.
- `docs/`: Required engineering context for future AI work.

## Code Standards

- Use C# nullable-aware style.
- Keep names explicit and consistent with Opcenter domain terms.
- Prefer small helper methods over adding more long inline blocks.
- Do not log credentials or tokens.
- Preserve current WPF style unless redesign is requested.

## Directories Not To Modify Casually

- `bin/` and `obj/`: generated output, ignored by Git.
- `.git/`: repository internals.
- External paths under `C:\FUCHS_YK`, `C:\Program Files`, and Desktop documents must not be edited unless explicitly requested.

## Before Modifying Code

1. Read:
   - `AGENTS.md`
   - `docs/architecture.md`
   - `docs/project_handoff.md`
   - `docs/current_status.md`
2. Inspect the relevant source files.
3. Identify impact scope.
4. Prefer the smallest useful diff.

## After Modifying Code

1. Run `dotnet build`.
2. Update docs if behavior or workflow changes.
3. Summarize changed files and verification.
4. Do not leave the app running if it blocks rebuilds unless the user asked to view it.

## Required Reading For New AI Sessions

- `AGENTS.md`
- `docs/architecture.md`
- `docs/project_handoff.md`
- `docs/current_status.md`
- `docs/decisions.md`

## Git Workflow

- Check `git status --short` before edits.
- Do not revert user changes.
- Keep commits focused.
- Use conventional-style commit messages.

## Test Requirements

- At minimum, run `dotnet build`.
- For Publish changes, manually verify token/App loading if the Opcenter service is reachable.
- Add tests before significant parsing or workflow refactors.

## Prohibited Actions

- Do not perform large unplanned refactors.
- Do not modify unrelated files.
- Do not rewrite `MainWindow.xaml.cs` wholesale unless the user requests a refactor.
- Do not commit build outputs, logs, credentials, or local IDE state.
- Do not change hardcoded environment constants without considering existing FUCHS_YK workflow expectations.

