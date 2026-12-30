# Session notes

## 2026-12-30: Sort by progress

- New `JobSortOrder.Progress`, "Progress" in the Sort by dropdown; remembered between runs like the others.
- Order: finished, Delivery, Final Assembly, Finishing, Manufacturing, Released, Design, unfinished jobs
  without phases, Prospects. Within one step, the job that entered it first comes first; finished jobs
  and jobs without phases go by end date.
- Prospects stay last in every sort, as before.
- Released as 1.7.0.
- Building the installer can write through hard links: `SchedulerSetup-1.4.1.msi` in the output folder was
  linked to the build output and got overwritten. Keep old installers as real copies (`Copy-Item`).
