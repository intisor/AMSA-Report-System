# Presentation Readiness

**Current status: Not ready for a team presentation as a functioning reporting system.**

## Completed

- [x] Confirmed that Tajneed `GET /users` returns local user accounts, while `GET /users/{chandaNo}` is a separate external profile lookup.
- [x] Labeled the Member Directory as a Tajneed account directory, not a complete membership roster.
- [x] Removed hard-coded dashboard totals, dates, notifications, sample submissions, and no-op approval buttons.
- [x] Replaced fabricated dashboards with a role-aware reporting-workspace entry point; kept a truthful notice that analytics are not available yet.
- [x] Removed the January 2025 sample reporting-cycle seed. The migration removes that row only when no reports or related records reference it.
- [x] Applied migrations to a previously absent local reporting database; verified it has 37 seeded states and no reporting cycles or reports.
- [x] Added Tajneed GUID member identity fields and canonical unit-code storage while retaining legacy integer identifiers for existing records.
- [x] Implemented automatic current/next-month cycle creation, configurable deadlines, expiry locking, nine department forms, unit/state/national review, and GUID-based audit history.
- [x] Added scoped workflow tests for all nine departments, the approval chain, and unit-write authorization.
- [x] Normalized Tajneed state names to reporting state records, including Abuja/FCT and names without spaces.
- [x] Added backend tests for Unit, State, and National user-list scoping, in addition to the keyword-scope regression test.
- [x] Implemented StateReport draft creation, state-scoped content/activity entry, submission, National acknowledgment, reviewer visibility, and audit history.
- [x] Automated reporting-solution tests passed: 33/33, including cycle automation, UI rendering, StateReport workflow, and scope tests; Tajneed backend tests previously passed 4/4.
- [x] Confirmed that a browser reload requires signing in again.

## Required before presenting the reporting workflow

- [ ] Ask the organization whether Tajneed local accounts are an acceptable directory source or provide an authorized, complete roster source.
- [ ] Run the implemented workflow end-to-end using synthetic Tajneed Unit-, State-, and National-level accounts; API-backed browser testing remains outstanding.
- [ ] Confirm the Tajneed role-to-department mapping, especially whether `Publicity` should submit the General department report.
- [ ] Confirm whether StateReport attachments are required and approve storage, file type, size, retention, and access rules; then implement and validate them.
- [ ] Apply the reviewed reporting database migration in the intended environment and verify existing historical reports are preserved.
- [ ] Test live API access using synthetic Unit-, State-, and National-level accounts, including direct requests outside each account's scope.
- [ ] Prepare synthetic demonstration accounts and reporting records; do not use production member data or credentials in the presentation.
- [ ] Rehearse a clean startup and end-to-end demo with the intended reporting database and Tajneed API, including dependency-unavailable behavior.

## Environment notes

- The local reporting database has the identity migration applied. It remains empty of units, cycles, and reports until the app runs with cycle automation enabled. Docker is running with an isolated Tajneed test PostgreSQL container on port 5433, but the Tajneed API has not yet been configured or launched against it; live rehearsal and role-account checks remain outstanding.
- The member directory has been exercised against the isolated database previously. That does not validate the organization's production roster completeness.
- Tajneed_Backend is the organization-side identity and membership database/API; the reporting app uses a separate reporting database. Keep the analytics notice until real reporting-cycle data is available. StateReport content entry and automatic cycle provisioning are implemented but not yet rehearsed with the local API; attachment requirements and handling remain unresolved.
