# Branching and Commit Conventions

## Repository branching policy

- Integration base: `develop`.
- Create short-lived task branches from the latest `origin/develop`.
- Do not commit directly to `develop`, `main`, or `master`.
- Open task PRs against `develop` unless the user explicitly approves another target.
- Use one Issue per branch/PR by default. Combine Issues only when the user has approved a tightly coupled implementation unit.

## Branch format

`<type>/<issue-number>-<short-kebab-case-description>`

Examples:

```text
feat/123-user-registration
fix/245-refresh-token-rotation
refactor/318-identity-module-boundaries
test/402-grpc-contract-tests
docs/517-update-identity-spec
build/620-central-package-management
ci/711-add-validation-workflow
chore/805-update-tooling
```

Branch type prefixes are a repository convention, not a universal GitHub requirement. Keep them aligned with Conventional Commit types where practical.

## GitHub-native issue branch

Use `gh issue develop <number> --base develop --name <branch> --checkout`. This records the branch in the Issue's Development section and configures the intended base for the PR workflow. Verify the link with `gh issue develop <number> --list`.

## Conventional Commits

```text
feat(identity): add user registration
fix(gateway): preserve correlation id on proxy response
refactor(identity): isolate token persistence
test(identity): cover refresh token rotation
docs(architecture): clarify grpc contract ownership
```


Keep each commit focused. Never rewrite shared/pushed history without explicit approval.
