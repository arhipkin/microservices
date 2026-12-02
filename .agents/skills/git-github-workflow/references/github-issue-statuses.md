# Native GitHub Issue Statuses

## Distinguish the three concepts

1. **Issue state**: Open or Closed.
2. **Native Issue Status**: Backlog, Todo, In progress, In review, Done, Not planned, Duplicate.
3. **GitHub Projects Status field**: a project field that may synchronize with native Issue Status when sync is enabled.

Do not substitute labels for these native statuses.

GitHub Issue Status is currently documented as public preview and may not be rolled out to every repository/account. Probe the repository's planning statuses before attempting updates:

```bash
gh api repos/OWNER/REPO/planning-statuses
```

If unavailable (`404`), do not emulate with labels. If permission is denied, report it.

## Update the native Issue Status

The REST API's Update an issue endpoint accepts a `status` property. Using authenticated GitHub CLI:

```bash
gh api repos/OWNER/REPO/issues/123 \
  --method PATCH \
  -H "Accept: application/vnd.github+json" \
  -f status='In progress'
```

Read the Issue back after an update to verify `state` and `status`:

```bash
gh api repos/OWNER/REPO/issues/123 --jq '{number, state, status}'
```

Setting `Done`, `Not planned`, or `Duplicate` closes the Issue with the corresponding reason. Setting an open status can reopen a closed Issue, so never send a status update without checking the current Issue state and the intended transition.

## Recommended lifecycle for this repository

| Trigger | Native Issue Status | Issue state |
|---|---|---|
| Waiting in backlog | Backlog | Open |
| Explicitly planned/assigned | Todo | Open |
| Implementation started | In progress | Open |
| PR ready for review | In review | Open |
| PR merged into `develop`, AC and DoD satisfied | Done | Closed |

A linked open Draft PR normally moves the Issue to In progress. A linked PR marked ready for review normally moves it to In review. Verify automatic transitions rather than assuming them.

Do not mark Done before the PR is merged and the agreed Definition of Done is met.

## Projects synchronization

Status sync between a Project's Status field and native Issue Status is configurable and may be off. Check the Project's workflow/settings before treating its field as synchronized. If sync is on, avoid making duplicate conflicting updates through both surfaces.
