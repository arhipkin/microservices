---
name: git-github-workflow
description: Use for Git and GitHub work tied to repository Issues: inspect issue readiness, create or reuse issue-linked branches from origin/develop, apply branch and commit naming conventions, manage native GitHub Issue statuses, prepare pull requests targeting develop, and verify completion without bypassing GitHub's built-in issue-development workflow.
---

# Git and GitHub Issue Workflow

## Purpose

This skill defines the repository's operational workflow for implementing GitHub Issues in the `microservices` monorepo. It complements (and does not replace) `implement`, `tdd`, and `code-review`.

**Repository policy:** implementation branches are created from `develop`, and implementation pull requests target `develop`, unless the user explicitly approves a different target for a particular change.

Use GitHub's native issue/branch/PR relationships. Do not replace them with labels or text-only conventions when a native mechanism exists.

## When to use

Load this skill before:
- implementing a GitHub Issue;
- creating, switching, renaming, or deleting a task branch;
- changing an Issue's workflow status;
- creating or updating a PR associated with an Issue;
- completing or closing an Issue after implementation.

Load this skill before the user manually launches `/implement`. Load `tdd` and project-specific skills as applicable. The user starts `/code-review` manually in a new session with a different model; review uses the PR metadata to determine the base when a PR exists. Commit, push, PR creation and merge each require an explicit user request.

## Non-negotiable safeguards

1. Never implement directly on `main`, `master`, or `develop`.
2. Never silently use `main` as a fallback when `develop` is missing. Stop and report the problem.
3. Never switch branches with uncommitted changes. Do not stash, reset, clean, discard, or overwrite work without explicit user approval.
4. Never start an Issue whose state is closed, whose required blockers remain open, or whose acceptance criteria are materially ambiguous.
5. Never reuse a branch that belongs to a different Issue.
6. Never force-push, rewrite shared history, delete a remote branch, merge a PR, or close an Issue without explicit authorization, except for status transitions expressly authorized by the user's established workflow.
7. Do not mark an Issue Done before the agreed completion point and successful verification.
8. Do not claim a GitHub status changed unless the API response or a subsequent read confirms it.
9. Do not invent labels or use status labels as a substitute for native GitHub Issue Status.
10. If authentication, permissions, GitHub status availability, or required tooling is missing, stop the affected operation and report the exact blocker. Do not silently downgrade to a different workflow.

## 1. Resolve repository and Issue context

Before changing Git state or GitHub state:

1. Confirm the repository root and repository identity.
2. Run `gh auth status` and confirm the intended GitHub account/host is authenticated. Never print or expose credentials.
3. Confirm repository identity and default branch with `gh repo view --json nameWithOwner,defaultBranchRef`.
4. Read the Issue with `gh issue view <number> --json number,title,body,state,labels,assignees,milestone,projectItems,subIssues,subIssuesSummary,blockedBy,blocking,url` (if a field is unsupported by the installed CLI version, retry with supported fields).
5. Check blocker relationships and verify that every required blocker is complete.
6. Confirm the Issue is open and the task is within its approved scope.
7. Run `git status --short --branch`. If the working tree is not clean, stop and ask how to handle the changes. Never hide this by stashing automatically.
8. Fetch remote refs: `git fetch origin --prune`.
9. Verify `origin/develop` exists. If it does not, stop and ask for the correct integration branch; do not substitute `origin/main`.

Use the repository and Issue number explicitly in `gh` commands when there is any ambiguity (`-R OWNER/REPO`). Do not assume the current directory's Git remote identifies the intended repository without checking it.

## 2. Branch naming convention

Use this format:

`<type>/<issue-number>-<short-kebab-case-description>`

Examples:
- `feat/123-user-registration`
- `fix/245-refresh-token-rotation`
- `refactor/318-identity-module-boundaries`
- `test/402-grpc-contract-tests`
- `docs/517-update-identity-spec`
- `build/620-central-package-management`
- `ci/711-add-validation-workflow`
- `chore/805-update-tooling`

Allowed type prefixes:
- `feat` — user-visible capability or new behavior;
- `fix` — defect correction;
- `refactor` — behavior-preserving restructuring;
- `test` — test-only work;
- `docs` — documentation-only work;
- `build` — build tooling and dependency/build configuration;
- `ci` — CI workflow changes;
- `chore` — maintenance that does not fit the categories above.

Keep the description concise, lowercase, and in kebab-case. Derive it from the Issue title without copying punctuation, spaces, or overly long wording. The Issue number is mandatory. Do not invent a different number or reuse a branch name.

## 3. Create an Issue-linked branch from develop

Prefer GitHub CLI's native command because it creates a branch associated with the Issue's **Development** section and records the intended PR base:

```bash
gh issue develop <issue-number> \
  --base develop \
  --name <type>/<issue-number>-<short-description> \
  --checkout
```

Before running it:
- inspect existing Issue-linked branches with `gh issue develop <issue-number> --list`;
- check local and remote branch-name collisions;
- if an appropriate branch already exists and is linked to this Issue, verify its base and reuse it;
- if a similarly named branch belongs to another task or its origin cannot be established, stop and ask;
- ensure the worktree is clean.

After creation, verify:
- the current branch has the expected name;
- its upstream/base relationship is correct;
- it was created from the latest fetched `origin/develop` (inspect the merge-base/log if needed);
- GitHub shows the linked branch in the Issue's Development section (`gh issue develop <number> --list`).

Do not replace `gh issue develop` with a plain `git switch -c` unless the native command is unavailable or the user explicitly requests a manual workflow. If a fallback is unavoidable, state that the native Issue-to-branch link may be absent and establish/verify the link through GitHub before proceeding.

Never work on `develop`, `main`, or `master` directly. If the current branch is unrelated to the Issue, stop and create or switch to the correct Issue branch only after confirming the worktree is clean.

## 4. Native GitHub Issue Status lifecycle

GitHub Issue Status is distinct from repository labels and from the GitHub Projects `Status` field. GitHub's Issue Status feature is currently a public preview and may not be enabled for every repository.

The intended lifecycle for this repository is:

| Event | Issue status | Issue state |
|---|---|---|
| Issue created / awaiting work | `Backlog` or `Todo` | Open |
| Agent starts implementation | `In progress` | Open |
| PR is ready for human review | `In review` | Open |
| PR is merged into `develop` and the task's Definition of Done is met | `Done` | Closed as completed |
| Work is explicitly rejected/cancelled | `Not planned` | Closed as not planned |
| Confirmed duplicate | `Duplicate` | Closed as duplicate |

Do not assign a person or Copilot merely to force a status transition. Assignment is a separate ownership decision.

### 4.1 Detect status support

Read available Issue statuses before changing them:

```bash
gh api repos/<owner>/<repo>/planning-statuses
```

If the endpoint returns `404`, the native Issue Status feature is not available for this repository/account at the moment. Do not emulate it with labels. Report the limitation and continue only with the operations that are available. If permission is denied, report the permission requirement instead of pretending the transition succeeded.

### 4.2 Set In progress when work starts

After the Issue is validated and the Issue-linked branch is created, set the native Issue Status to `In progress` using the supported REST API through authenticated GitHub CLI:

```bash
gh api repos/<owner>/<repo>/issues/<issue-number> \
  --method PATCH \
  -H "Accept: application/vnd.github+json" \
  -f status='In progress'
```

Then read the Issue back and verify both `state` and `status`. The Issue must remain open. If the update is rejected or ignored, report the error; do not substitute an `in-progress` label.

GitHub may also move an Issue to `In progress` automatically when an open Draft PR is linked. A branch link by itself should not be assumed to trigger this status transition.

### 4.3 Set / verify In review

When the linked PR is marked ready for review, GitHub normally moves the Issue to `In review` automatically. Verify the status after the PR transition. If GitHub does not perform the transition but native Issue Status is available and the agent has permission, update it through the same REST endpoint with `status='In review'` and verify the result.

Do not set `In review` merely because a local code review started. Use it when the PR is actually ready for human review.

### 4.4 Mark Done only after merge

For this repository's proposed integration workflow, a task is complete when its PR has been merged into `develop`, all Acceptance Criteria are met, and required CI/review checks have passed. Only then set the native Issue Status to `Done` (which closes the Issue as completed) and read the Issue back to verify `state=closed` and `status=Done`.

Do not mark an Issue Done when code is merely committed, pushed, in a Draft PR, or awaiting review.

If the user defines Done differently for a particular Issue (for example, release to `main`), follow that explicit Definition of Done instead.

## 5. Commits

Prefer Conventional Commits:

`<type>(<optional-scope>): <imperative summary>`

Examples:
- `feat(identity): add user registration`
- `fix(gateway): preserve correlation id on proxy response`
- `test(identity): cover refresh token rotation`
- `docs(architecture): clarify grpc contract ownership`

Use the relevant type (`feat`, `fix`, `refactor`, `test`, `docs`, `build`, `ci`, `chore`). Keep commits focused and avoid mixing unrelated Issues. Reference the Issue in the commit body when useful (`Refs #123`), but do not use `Closes #123` as a substitute for the PR/Issue lifecycle.

Do not amend or rewrite commits that have already been pushed/shared unless the user explicitly asks.

## 6. Pull Request workflow

1. Confirm the branch is pushed to the expected remote and is the branch linked to the Issue.
2. Create the PR targeting `develop` explicitly:

```bash
gh pr create --base develop --head <branch-name>
```

3. Use a concise PR title, preferably consistent with Conventional Commits.
4. Include Summary, implementation details, Acceptance Criteria, tests/checks, architecture impact, and a reference to the Issue and Add `Closes #<number>`.
5. Verify the PR appears in the Issue's Development section. Prefer the native branch/PR relationship created by `gh issue develop`.
6. Do not merge the PR unless the user explicitly authorizes merging and repository policy permits it.

### Important: default branch versus develop

GitHub's closing keywords (`Closes #123`, `Fixes #123`, `Resolves #123`) are interpreted only when the PR targets the repository's default branch. If `develop` is not the default branch, those keywords do not create the expected link/close behavior for that PR. The Issue-linked branch should provide the Development relationship; still verify it in GitHub. After merge to non-default `develop`, use the native Issue Status API to mark Done only if that is the agreed Definition of Done.

Do not change the repository's default branch merely to make closing keywords work. That is a repository governance decision requiring explicit approval.

## 7. GitHub Projects synchronization

A GitHub Projects `Status` field is not automatically the same as the Issue Status feature. If status sync is enabled, GitHub can synchronize matching status values between the Issue and its Project item. For existing/new Projects, status sync may be disabled by default.

- Do not assume a Project exists or that its status sync is enabled.
- Do not update both the Issue Status and Project field redundantly when sync is enabled.
- If a Project board is part of the repository workflow, inspect its configuration and follow the configured source of truth.
- Never create custom workflow labels such as `in-progress` when native Issue Status is enabled and intended to be used.

## 8. Completion report

At each workflow boundary, report verified facts:
- Issue number, title, URL, state, and native status;
- blocker/dependency check;
- branch name, remote, and base (`develop`);
- whether the branch is linked to the Issue in Development;
- commit hashes;
- PR number, URL, target branch, draft/ready state, and Issue link;
- test/CI/review results;
- whether the Issue was closed, and which GitHub mechanism performed the transition.

Never state that an Issue or PR was updated without reading the resulting state back from GitHub.

## Supporting references

Read the following references when performing the corresponding work:

- [Branching and commit conventions](references/branching-and-commits.md)
- [Native GitHub Issue Status lifecycle](references/github-issue-statuses.md)
- [Issue-linked branches and PR lifecycle](references/issue-branch-and-pr-lifecycle.md)
