# Repository Guidelines

## Project Structure

The solution `src/ZoppaMermaidViewer.slnx` contains one WPF application in
`src/ZoppaMermaidViewer/`. It targets `net10.0-windows`. Use `App.xaml` for
startup configuration and shared resources. Define the main window layout in
`MainWindow.xaml` and its event handlers in `MainWindow.xaml.cs`. The window
currently contains an empty grid. There is no dedicated asset directory.

Keep generated output and local Visual Studio settings out of contributions.
These include `bin/`, `obj/`, `.vs/`, and `*.csproj.user`.

## Build and Run

Use Windows with the .NET 10 SDK. Run these commands from the workspace root.

- `dotnet build src/ZoppaMermaidViewer.slnx` restores dependencies and builds the Debug configuration.
- `dotnet run --project src/ZoppaMermaidViewer` builds and launches the desktop app.
- `dotnet build src/ZoppaMermaidViewer.slnx -c Release` checks the Release configuration.

## Coding Style

Use four spaces per indentation level in C# and XAML. Follow the existing
block-scoped namespaces and place C# opening braces on separate lines.
Use PascalCase for types, methods, and properties, and camelCase for parameters
and local variables. Keep each XAML file paired with its matching code-behind
file and ensure `x:Class` matches the fully qualified partial class name.

Nullable reference types and implicit usings are enabled. Address new nullable
warnings. No project-specific formatter or linter is configured.

## Testing

The solution has no automated test project, test framework, or coverage target.
After a build, launch the app, resize the window, exercise changed controls,
and verify that the app closes cleanly. Record the results in your pull request.

If adding automated tests, include the test project in the solution, use names
such as `Method_Scenario_ExpectedResult`, and run `dotnet test src/ZoppaMermaidViewer.slnx`.
When adding tests for a feature, include abnormal or invalid input cases as well
as successful cases. Cover relevant boundary conditions and verify that invalid
input is rejected or handled as expected.

## Commits and Pull Requests

Git history is unavailable in this workspace. As a default, use short imperative
subjects such as `Add zoom controls to the main window`. Keep each commit focused
on one change. In pull requests, explain the user-visible effect, link any
related issue, and include screenshots for layout changes.
