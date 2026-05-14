# Current Status

## Current Development Stage

Functional prototype with active workflow refinement. The tool is usable but not yet hardened with tests, configuration persistence, or service separation.

## Current In-Progress Task

Stabilizing the Publish workflow for Opcenter deployment:

- Remote App loading.
- Token acquisition.
- Host status-aware stop/deploy/start sequence.
- Stage status display.
- Database scaffold skip behavior.

## Current Blockers

- No confirmed official response field for determining when database scaffold is required.
- Long-running command timing depends on Opcenter host state.
- No automated test coverage.

## Recently Modified Files

- `MainWindow.xaml`
- `MainWindow.xaml.cs`
- `.gitignore`
- `README.md`
- `docs/*`
- `AGENTS.md`

## Next Actions

1. Manually validate the full Publish workflow against `localhost` or `expr2407`.
2. Capture real responses for `PreChecksForDeployCommand`, `DeployCommand`, and `ScaffoldDatabaseCommand`.
3. Extract parsing and workflow state logic into separate classes.
4. Add unit tests for parsing, sorting, and host status conditions.

