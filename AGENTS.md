# AGENTS.md — Project Alexandria

Guidance for AI coding agents (and humans) working in this repository. Read this file first,
then the guide for the area you are touching:

| Read before... | File |
|---|---|
| any UI or component work (mandatory) | `skills/ui-skill.md` |
| backend work: serialization, dates, endpoints, tests, project map | `skills/backend-guide.md` |
| frontend work: data layer, polling, components, layouts | `skills/frontend-guide.md` |
| running Playwright, or judging any failing check | `skills/verification-baseline.md` |
| monitoring, incidents, jobs, service routing, domain quirks | `skills/monitoring-domain.md` |
| feature work (plan format) or work on another branch (worktrees) | `skills/agent-workflow.md` |
| staging work in chunks for review, with suggested commits | `skills/staged-review.md` |
| writing code as a GPT-based agent (blank-line rules) | `skills/gpt-readability.md` |

Alexandria is a self-hosted file/media platform (versioning, previews, streaming, monitoring).
Pre-alpha, single maintainer, local-network scale.

- `plans/` holds active living docs; finished ones are archived in `completed/`, so look there
  before assuming a referenced plan was deleted. `audit/` reports describe past snapshots.
  All three are the maintainer's local working folders and are not in the repository, so a
  fresh clone has none of them.

---

## Commands & merge gates

Backend (from repo root):

```bash
dotnet build Backend/AlexandriaBackend.slnx          # must be 0 errors
dotnet test Backend/Alexandria.Tests.Unit            # full unit suite (must be green)
dotnet test Backend/Alexandria.Tests.Unit --filter "FullyQualifiedName~Monitoring"
dotnet test Backend/Alexandria.Tests.Integration     # needs a running Docker engine
```

Frontend scripts live in `Frontend/package.json` (run from `Frontend/` with pnpm).

- Backend gates: **build 0 errors** and a **green unit suite**.
- Frontend gates: `type-check` clean on touched files, successful `build-only`, and `pnpm lint`
  with **zero new findings in touched files** (new files completely clean). Pre-existing
  findings on untouched lines stay untouched. Run `pnpm fmt` when your changes are done.
- Some checks fail on a known baseline. Before calling a failure new or old, compare test
  identities and causes against `skills/verification-baseline.md`. Never weaken a test or an
  authorization check to get green.
- Keep `skills/verification-baseline.md` current: when a check you ran shows a baseline entry
  is gone, changed, or missing, update that entry with the run's date in the same task.

---

## Rules for every task

- Never commit, push, stash-pop carelessly, or open PRs — **the maintainer handles all VCS
  mutations personally.** Read-only git commands are fine; ask before anything that changes
  git state. The one exception is staging and unstaging when asked to run
  `skills/staged-review.md`.
- Never switch branches in a checkout someone else is using. Work for another branch goes in a
  worktree made with `scripts/new-worktree.sh <branch>`, never a bare `git worktree add`.
- Do not delete or refactor code outside the declared task scope; flag surprises instead.
- Feature work follows the living-doc workflow: propose phases, record them in
  `plans/<epic>-plan.md`, implement **one phase at a time**, verify, then stop and wait for the
  go-ahead. Scope changes mid-phase go back through the user. Details: `skills/agent-workflow.md`.
  **Exception for Claude Opus models:** an approved plan may be implemented in one pass, with
  no phase split and no stop between steps. Verify once at the end; scope changes still go
  back through the user.
- **No nested ternaries** anywhere, any language. Use if/else chains, early returns, or record
  lookups.
- Frontend uses `const name = () => {}` arrow functions instead of function declarations.
- Comments explain *why*, not what, and stay minimal and self-contained: no em-dash
  separators, no references to plans, phases, or decision IDs (D1, #4, ...), and no
  line-by-line narration.
- The rules that bite most often (JSON enums and options, `DateTimeOffset` dates, domain
  exceptions, icons, loading states, charts) live in `skills/backend-guide.md` and
  `skills/frontend-guide.md`. Read the guide before touching that side.
