# git-github-workflow

OpenCode Skill for Git branch and GitHub Issue/PR lifecycle management in the `microservices` repository.

## Install

Copy this directory into:

```text
.opencode/skills/git-github-workflow/
```

The Skill ID is `git-github-workflow`.

## Required project integration

Add a rule to the root `AGENTS.md` so the workflow is loaded before `implement`:

```markdown
### Git and GitHub Issue workflow

- Before implementing any GitHub Issue or performing branch/PR/Issue-status operations, load the Skill `git-github-workflow`.
- `git-github-workflow` owns branch creation, branch naming, Issue linkage, native GitHub Issue Status transitions, PR target selection, and post-merge Issue completion.
- Load `git-github-workflow` before `implement`; `implement` must work only on the verified Issue branch and must not silently create or switch to another branch.
- The integration branch is `develop`. Task branches are created from `origin/develop`; task PRs target `develop`, unless the user explicitly approves an exception.
- Never use labels as a replacement for native GitHub Issue Status when that feature is available.
```

## Prerequisites

- Git installed.
- GitHub CLI (`gh`) installed and authenticated (`gh auth status`).
- Write permissions for repository contents and issues as required by the operation.
- The remote integration branch `develop` exists.
- GitHub native Issue Status may be in public preview and unavailable in some repositories. The Skill probes availability and does not emulate it with labels.

## Relationship with other Skills

- `implement`: implementation of one Issue on the current verified branch.
- `tdd`: test-driven workflow where applicable.
- `code-review`: review before PR readiness.
- `git-github-workflow`: Git/GitHub lifecycle and Issue tracking.
