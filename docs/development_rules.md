# Development Rules

## Naming Rules

- Use PascalCase for classes, methods, records, and public properties.
- Use `_camelCase` for private fields.
- Use descriptive names matching Opcenter concepts: `HostStatus`, `PublishStageItem`, `SolutionItem`.

## Component Rules

- Keep UI layout in XAML.
- Keep event handlers thin when adding new logic; prefer extracting services before adding large workflows.
- Do not add a frontend framework or third-party UI library without a specific need.

## File Organization Rules

- Keep project source files in the repository root until services are extracted.
- Put engineering documentation in `docs/`.
- Do not commit `bin/`, `obj/`, logs, or machine-local IDE state.

## Error Handling Rules

- User-triggered operations must show a clear UI status and write details to the relevant log box.
- HTTP command failures should include endpoint, status code, and response body when appropriate.
- Polling endpoints should stay quiet unless status changes or an error occurs.

## Logging Rules

- Build Log is for Reference Manager restore and MSBuild output.
- Publish Log is for user-relevant publish commands and outcomes.
- Do not log passwords or access tokens.
- Do not log noisy polling request/response payloads.

## Git Commit Rules

- Use concise conventional-style messages:
  - `feat: ...`
  - `fix: ...`
  - `docs: ...`
  - `refactor: ...`
  - `test: ...`
- Keep commits focused on one logical change.

## Testing Rules

- Run `dotnet build` before committing code changes.
- For publish workflow changes, test token retrieval and App loading against the target host.
- Add unit tests before large refactors.

## AI Code Modification Rules

- Read `AGENTS.md` and docs before editing.
- Analyze impact scope before changing files.
- Prefer minimal diffs and local changes.
- Do not rewrite large files unless the user asks or the design requires it.
- Do not modify unrelated files.
- Update docs when workflow behavior changes.

