# Session notes

## 2026-12-31: "Final assembly" renamed to "Assembly"

- The shop cuts, then sands and finishes the parts, and only then assembles. Assembly now covers first assembly
  (cases and face frames) and finish assembly (hardware, doors and drawers); Manufacturing means cutting.
- Labels only. The enum value is still `ConstructionStep.FinalAssembly`; no schema or rule change.
- `schedule_edit.py` and `snapshot.py` (outside this repo) use the new name; `--step` still accepts the old one.
- Version 1.7.1.

## 2026-12-30: Sort by progress

- New `JobSortOrder.Progress`, "Progress" in the Sort by dropdown; remembered between runs like the others.
- Order: finished, Delivery, Final Assembly, Finishing, Manufacturing, Released, Design, unfinished jobs
  without phases, Prospects. Within one step, the job that entered it first comes first; finished jobs
  and jobs without phases go by end date.
- Prospects stay last in every sort, as before.
- Released as 1.7.0.
- Building the installer can write through hard links: `SchedulerSetup-1.4.1.msi` in the output folder was
  linked to the build output and got overwritten. Keep old installers as real copies (`Copy-Item`).
