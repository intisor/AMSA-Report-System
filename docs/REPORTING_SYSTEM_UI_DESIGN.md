# Reporting System UI Design

**Status:** Implemented foundation, with workflow details retained from the existing application
**Reference:** [Tajneed Frontend](https://github.com/Amsa-NGN/Tajneed_Frontend)
**Updated:** 2026-12-16

## Purpose

The reporting app is the monthly work surface attached to Tajneed identity. It should feel like the same operational product while making the reporting hierarchy, ownership, deadlines, and next action immediately legible. The interface favors a quiet, scan-friendly admin workspace over a promotional dashboard.

## Reference Findings

The Tajneed frontend source exposes these production patterns:

- `src/components/layout/app-sidebar.tsx`: collapsible left sidebar, role/permission-derived navigation, team header, profile footer.
- `src/components/layout/header.tsx`: compact utility header with sidebar toggle and separator.
- `src/components/layout/data/sidebar-data.ts`: navigation is generated from role and permission assignments.
- `src/components/ui/sidebar.tsx`: desktop collapse, mobile sheet, active navigation, keyboard support.
- `src/components/ui/button.tsx`: restrained button variants, focus-visible rings, and compact controls.
- `index.html`: Manrope and Inter font setup.
- `src/assets/amsa-logo.jpg`: official AMSA mark reused by this app.

This checkout contains the reusable shell and component source, but not a tracked application entrypoint or global theme stylesheet. Therefore, the reporting app adopts the verified navigation and interaction patterns and defines its own CSS tokens; it does not claim pixel parity with an unavailable rendered Tajneed theme.

## Design Principles

1. **Role first:** show only destinations that the authenticated role can use; display the current scope in the overview and account area.
2. **Work before analytics:** prioritize due dates, pending review, report status, and scoped lists over decorative charts.
3. **Visible progression:** use consistent status labels for draft, unit review, state review, national review, return, and acknowledgment.
4. **One task surface:** keep cycle selection, report list, selected report, and review actions within the Reports workspace.
5. **Responsive, not reduced:** preserve the same hierarchy on phones with a mobile drawer and horizontally scrollable report tables where comparison needs columns.
6. **Accessible defaults:** visible labels, keyboard-visible focus, status text in addition to color, semantic navigation, and reduced-motion support.

## Visual Tokens

| Token | Value | Use |
|---|---|---|
| `--report-sidebar` | `#143B34` | Sidebar and identity panel |
| `--report-canvas` | `#F0F3F0` | Main workspace background |
| `--report-paper` | `#FFFFFF` | Forms, lists, and work surfaces |
| `--report-ink` | `#1B2B26` | Headings and primary text |
| `--report-muted` | `#697771` | Supporting labels and metadata |
| `--report-line` | `#DCE4DE` | Dividers and control borders |
| `--report-green` | `#1F6955` | Primary actions and completed state |
| `--report-green-soft` | `#E5F0E9` | Completed state backgrounds |
| `--report-copper` | `#B95F37` | Secondary emphasis and attention |
| `--report-warning` | `#9C6A22` | Pending review |
| `--report-danger` | `#A33F37` | Returned reports and errors |

Typography uses Manrope, following the Tajneed frontend's font family. A local sans-serif fallback is provided if Google Fonts cannot load. Controls and repeated rows use compact, stable dimensions; cards remain square-cornered to a 7px radius.

## Navigation and Role Scope

| Role | Overview | Reports | Members |
|---|---:|---:|---:|
| Department officer | Yes | Own unit scope | If Tajneed permission allows |
| Unit president | Yes | Own unit scope and unit review | If Tajneed permission allows |
| State general secretary | Yes | Own state, state report drafting | If Tajneed permission allows |
| State president | Yes | Own state, state and unit review | If Tajneed permission allows |
| National leadership | Yes | National reports and acknowledgment | If Tajneed permission allows |

The sidebar follows Tajneed's grouped navigation pattern. Overview and Reports sit under Workspace; Members appears under Directory only when `CanViewUsers` is present. The signed-in identity, role, and sign-out control stay at the sidebar foot. On narrow screens the sidebar becomes a dismissible drawer.

## Screens and Journeys

### Sign-in

- AMSA mark and national reporting identity on the left at desktop; form on the right.
- Fields: Tajneed member number and password, with browser autocomplete attributes.
- Button: `Continue to reporting`; loading state reads `Checking account…`.
- Authentication errors stay adjacent to the form, announce through an alert role, and can be dismissed.
- On mobile, identity and form stack; the mark and title remain first-viewport signals.

### Overview

- Heading includes the active reporting cycle and role/scope.
- Metric strip shows only API/database-derived counts: scoped unit reports, state reports where authorized, submissions past draft, and attention count.
- Recent unit report table includes unit/state/code, department completion count, and workflow status.
- Deadline block surfaces the cycle deadline and closed/open state.
- State reviewers and national users receive the scoped state-report list.
- Empty, unavailable-cycle, unconfigured-role, and loading/error states are explicit and do not invent data.

### Reports workspace

- Cycle selector remains the first control; current/open cycle is selected by default.
- Unit and state report lists are filtered by the existing workflow service; national leadership sees the national scope.
- Selecting a report reveals department progress, audit history, and only the permitted edit/review controls.
- Unit report content stays grouped by department. Department editors show draft and submit actions, and supporting attachments when the report remains editable.
- State general secretaries draft state metrics, plans, challenges, support requests, activities, and attachments.
- State presidents see approve-to-national and return-for-changes actions only for reports awaiting their review.
- National leadership can acknowledge unit/state submissions with notes.
- Closed, future, or expired cycles disable submission actions; users can still inspect visible records.

### Member directory

- Uses the same workspace shell and role identity.
- Read and filtering controls must stay scoped to the current Tajneed permissions and avoid implying the list is a complete roster unless backend synchronization is confirmed.

## Workflow Status Vocabulary

| State | User-facing label | Primary owner/action |
|---|---|---|
| Draft | Draft | Unit officer or state GS edits |
| `SubmittedToPresident` | Awaiting review | Unit president reviews unit report; state president reviews state report |
| `SubmittedToState` | State review | State GS/president reviews unit report |
| `SubmittedToNational` | National review | National leadership reviews/acknowledges |
| `RejectedByPresident` / `RejectedByState` | Returned | Unit edits and resubmits |
| `Acknowledged` | Acknowledged | Read-only completed workflow |

State report routing is state GS submission → state president decision → national acknowledgment. A state president return is visibly distinguished from national acknowledgment and is recorded in the state report activity log.

## Attachments

The current upload interface accepts PDF, JPEG, PNG, Word, and Excel files up to 10 MB. Files are stored under the reporting app's configured local `App_Data/attachments` directory; metadata is stored in the existing SQL Server attachment tables. Upload checks enforce size, MIME allow-list, current user scope, and editable report status. Failed metadata writes remove the newly written file.

The current UI lists attachment names and sizes after upload. Download/preview, removal, retention cleanup, malware scanning, object storage, and production storage configuration remain follow-up work. Local disk storage is for development/presentation only and must not be treated as durable multi-instance production storage.

## Responsive and Accessibility Rules

- Desktop: fixed 252px sidebar, 72px sticky utility header, constrained content width.
- Tablet/mobile: drawer sidebar below 800px, scrim dismissal, no horizontal overflow in page shell.
- Report comparisons can scroll horizontally inside their table region; surrounding page remains fixed to viewport width.
- Focus indicators remain visible on links, buttons, and fields; icon-only controls must have accessible names.
- Status always includes readable text; color is supplementary.
- Reduced-motion preference disables sidebar transitions.
- Field labels stay visible rather than relying on placeholders.

## Implementation Map

| Area | Source |
|---|---|
| Workspace shell and mobile drawer | `AMSAReportingSystem/Components/Layout/MainLayout.razor`, `MainLayout.razor.css` |
| Permission-aware navigation and account footer | `AMSAReportingSystem/Components/Layout/NavMenu.razor`, `NavMenu.razor.css` |
| Shared design tokens and Bootstrap overrides | `AMSAReportingSystem/wwwroot/app.css` |
| Brand and font wiring | `AMSAReportingSystem/Components/App.razor`, `AMSAReportingSystem/wwwroot/amsa-logo.jpg` |
| Sign-in | `AMSAReportingSystem/Components/Pages/Login.razor` |
| Role-scoped overview | `AMSAReportingSystem/Components/Pages/Dashboard.razor` |
| Report editing/review and attachments | `AMSAReportingSystem/Components/Pages/Reports.razor`, `AMSAReportingSystem/Services/ReportWorkflowService.cs`, `AMSAReportingSystem/Services/ReportAttachmentService.cs` |

## Validation and Open Work

- `ReportingUiRenderTests`: validates sign-in and report page rendering.
- `ReportWorkflowServiceTests`: validates state/unit transitions and scope rules.
- Full solution tests should be run before releases; see [Testing guide](./TESTING_GUIDE.md).
- Browser review should cover sign-in, Overview, a new unit report, department submission, unit/state review, state-president approval/return, national acknowledgment, and attachment handling at desktop and mobile widths.
- The Tajneed frontend clone is a pattern reference only; no code or dependencies from it are copied except the official AMSA logo asset.
- The current package restore reports a high-severity advisory for `Microsoft.Extensions.Validation` 10.0.14; resolve through dependency review before production release.