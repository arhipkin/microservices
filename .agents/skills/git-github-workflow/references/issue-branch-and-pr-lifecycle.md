# Issue-Linked Branch and Pull Request Lifecycle

## Create a linked branch

```bash
gh issue develop 123 \
  --base develop \
  --name feat/123-user-registration \
  --checkout
```

This is the preferred approach for this repository because it creates a branch connected to the Issue's Development section and configures the intended PR base. Check existing branches first:

```bash
gh issue develop 123 --list
```

## Verify before implementation

- Current branch is the expected Issue branch.
- Branch originates from `origin/develop`.
- Working tree was clean before switching.
- The branch is linked to the intended Issue.
- All blockers are resolved.

## Open a PR

```bash
gh pr create --base develop --head feat/123-user-registration
```

Verify that GitHub shows the PR in the Issue's Development section. Prefer the native association created by the linked branch.

## Closing keywords caveat

GitHub interprets `Closes #123`, `Fixes #123`, and `Resolves #123` for automatic Issue closure only when the PR targets the repository's default branch. If a PR targets `develop` while the default branch is `main`, those closing keywords are ignored for the purpose of linking/closing the Issue.

Do not assume merging a PR into non-default `develop` closes its Issue. For this repository's proposed workflow, after a merge into `develop` and verification of the Definition of Done, explicitly set the native Issue Status to `Done` through the supported GitHub API. This also closes the Issue as completed.

Do not change the default branch to work around this limitation without explicit approval.
