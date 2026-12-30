# Next

**State (2026-12-30):** Version 1.7.0 adds the "Progress" sort (jobs furthest through the shop first).
The user confirmed the order. Committed and pushed to `main`; the installer is built.

**Context:** The ranking is `JobPhases.GetProgress` and `GetProgressDate`; `JobService.GetJobs` applies it.
No schema or phase-rule change, so `schedule_edit.py` is unaffected.

**Next step:** Nothing pending.
