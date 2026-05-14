# Next Session Prompt

You are taking over the `SolutionBrowser` WPF project.

Before doing any code work:

1. Read `AGENTS.md`.
2. Read `docs/architecture.md`.
3. Read `docs/project_handoff.md`.
4. Read `docs/current_status.md`.

Then:

1. Summarize the current project state in your own words.
2. Identify the current user request and its impact area.
3. Give a short execution plan.
4. Avoid large refactors unless explicitly requested.
5. Prefer minimal, local changes consistent with the current code style.
6. Run `dotnet build` after code edits.

Current project summary:

- WPF .NET 9 desktop tool for FUCHS_YK Opcenter engineering workflows.
- Build tab scans local Lib/App solutions, sorts checked items by compile order, restores Reference Manager packages, and rebuilds with MSBuild.
- Publish tab authenticates to Opcenter, loads remote Apps, reloads selected Apps, builds solution package, stops/deploys/updates database/starts host, and displays stage status.
- Important environment constants currently live in `MainWindow.xaml.cs`.
- The main technical debt is that orchestration code is concentrated in `MainWindow.xaml.cs`.

Do not modify unrelated files. Do not do broad rewrites without confirming the plan.

