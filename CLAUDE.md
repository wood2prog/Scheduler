# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

All commands run from the repo root against `Scheduler.slnx`.

- Build: `dotnet build`
- Run: `dotnet run --project src/Scheduler/Scheduler.csproj`
- Restore packages: `dotnet restore`

- Test: `dotnet test` (xUnit project at `tests/Scheduler.Tests`, part of `Scheduler.slnx`).

Tests target the `Application`, `Data` and `Domain` layers directly; the only UI test is `JobEditorPanelTests`, which checks what the (never shown) editor saves. Pure phase/report logic takes "today" as a parameter, so tests use a fixed date (`TestJobs.Origin`); `JobService` reads the real clock, so its tests build dates relative to `DateTime.Today`. `Data` tests run the real `SqliteJobRepository` against a throwaway temp file, including migrating older database schemas. The test project targets `net10.0-windows` because it references the WinForms project. When changing phase, report, pin, or schema logic, add or update tests alongside it.

The app is Windows-only (WinForms, `net10.0-windows`) and must be built/run on Windows.

### Building the installer

`.\build-installer.ps1` publishes `src/Scheduler/Scheduler.csproj` as a self-contained win-x64 build, then packages it into `installer\bin\x64\Release\SchedulerSetup.msi` via the WiX project at `installer/Scheduler.Installer.wixproj`. The WiX v6 SDK and its UI extension are restored from NuGet by the `.wixproj`, so no global `wix` tool is needed. `installer/Package.wxs` is intentionally not part of `Scheduler.slnx` — it depends on publish output existing first, which doesn't fit a plain `dotnet build` of the solution, so it's built as a separate step by the script. `installer/Scheduler.Installer.wixproj` relies on the WiX SDK's default `**/*.wxs` glob, so don't add an explicit `<Compile Include="Package.wxs" />` — that duplicates the source and fails the build with "Multiple entry sections" (WIX0089).

## Architecture

Single project (`src/Scheduler/Scheduler.csproj`, target `net10.0-windows`) organized into four layers by folder/namespace, per the spec in `Specs.txt`. There are no inter-project boundaries — layering is enforced by convention (namespace and one-way dependency direction), not by separate assemblies. Keep it that way; do not split into multiple projects unless the app's scope grows substantially.

Dependency direction: `UI -> Application -> Domain`, and `Data -> Application -> Domain`. `Domain` and `Application` have no dependency on `Data` or `UI`.

- **Domain/** (`Scheduler.Domain`) — `Job.cs`: the plain data class (Id, Name, StartDate, EndDate, Completed, pin flags, and the optional phase fields Phase/ConstructionStartDate/ManufacturingStartDate/FinishingStartDate/AssemblyStartDate/DeliveryStartDate/DeliveryTargetDate — see `docs/phases-plan.md`; `Phase` null means the job is unphased). `Stored` holds the job as it was read, before pins were applied, for the overwrite check; it is not a column. No behavior beyond copying and comparing, no dependencies on other layers.
- **Application/** (`Scheduler.Application`) — `IJobRepository.cs` (persistence abstraction), `JobService.cs` (sorting/orchestration logic, `JobSortOrder` enum), `JobPhases.cs` (phase rules: `JobStage`, changing stage, the `ConstructionStep`s inside Construction (the current step is the latest one with a date, never stored separately), computing `PhaseSegment`s, seam moves) and `DurationReport.cs` (bell-curve report statistics). The UI and Data layers both depend on this layer; it depends on nothing else in the app.
- **Data/** (`Scheduler.Data`) — `SqliteJobRepository.cs`: the only SQLite-aware code. Implements `IJobRepository` using `Microsoft.Data.Sqlite` directly (no ORM). Creates or upgrades the `Jobs` table on first connection: append schema changes to `Migrations` (all pending ones run in one transaction), never edit an earlier one. An older app version may still open a newer database, so new columns must be nullable or have a default. Dates are stored as ISO 8601 strings (`DateTime.ToString("O")`), some with a local UTC offset. Connections are not pooled, so the file is closed between calls.
- **UI/** (`Scheduler.UI`) � `MainForm.cs`: the shell form, built entirely in code (no `.Designer.cs`). Takes a `JobService` via constructor injection and hosts the chart, the sort/report toolbar and the editor. `JobEditorPanel.cs` is the add/edit form; edits go through a draft copy of the job (`_draft`), not the controls directly, and which fields apply at each stage comes from `Application/StageFields.cs`. Combo boxes hold `ComboOption<T>` items (`ComboOption.cs`) and are read by value, never by index. `GanttChartPanel.cs` draws the chart (phase segments, delivery marker, seam dragging), using `GanttLayout.cs` (pure, tested day/row/seam geometry); `ReportForm.cs`/`DurationReportPanel.cs` show the reports. `AboutForm.cs` is the About window opened from the logo button in the top-right corner; it shows the version from `<Version>` in `Scheduler.csproj`, which must be bumped together with `Version` in `installer/Package.wxs`.
- **Program.cs** — the composition root. Wires up `SqliteJobRepository -> JobService -> MainForm` and starts the WinForms message loop. The SQLite file lives at `Documents/Scheduler/scheduler.db` (per-user, easy to find/back up; the `SCHEDULER_DATA_DIR` environment variable points a test run at another folder — not next to the executable, which may be read-only once installed).

**Outside changes:** other programs may edit the database while the app is open, so nothing may assume the loaded jobs are current.
- `MainForm` polls `JobService.HasOutsideChanges()` every 3 seconds (not while a seam is dragged or a dialog is open) and redraws only if something differs. `JobEditorPanel.ShowOutsideChanges()` then reloads the open job unless the user has edits in it. Read errors in the poll are ignored until the next tick.
- `UpdateJob`, `MovePhaseStart` and `DeleteJob` write only if the stored job still equals `Job.Stored`; the check and the write share one `BEGIN IMMEDIATE` transaction in `SqliteJobRepository`. On a conflict `ConflictDialog` asks the user. Always compare stored values, never displayed ones: pins and running jobs are moved to today in memory.
- A new `Job` field must also be added to `Job.HasSameValues` (a test fails if it isn't).
- An external script (`schedule_edit.py`, outside this repo) repeats the rules of `JobPhases.ChangeStage` and `ChangeStep`, `JobService.ApplyPins` and `StageFields`, and refuses to run on another schema version. Tell the user it needs the same change when any of these change.

**Naming gotcha:** the `Scheduler.Application` namespace collides with `System.Windows.Forms.Application`. Any code with `using Scheduler.Application;` that also needs the WinForms `Application` class (e.g. `Application.Run(...)`) must fully qualify it as `System.Windows.Forms.Application`, as done in `Program.cs`.

When extending this app, keep new logic in the layer it belongs to: sorting/filtering/business rules go in `Application`, persistence details stay in `Data` behind `IJobRepository`, and `UI` should only call into `JobService` — it should not talk to `SqliteJobRepository` or raw SQL directly.
