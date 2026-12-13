---
name: tdd
description: Apply test-driven development in this .NET repository using one red-green-refactor cycle per behavior.
---

# TDD — Red, Green, Refactor

Adapted from [codewithmukesh/dotnet-agent-kit: skills/tdd](https://github.com/codewithmukesh/dotnet-agent-kit/blob/main/skills/tdd/SKILL.md).

Use for requested TDD, new behavior with clear acceptance criteria, or bug fixes with an observable regression. Skip documentation, scaffolding without logic, and trivial configuration changes. Follow `testing-quality` and reuse the existing test projects, framework and fixtures. Do not introduce test dependencies solely because upstream examples use them.

1. **Red:** Choose one observable behavior. Add one focused test and run it in the relevant test project (for example, `dotnet test <test-project> --filter <test-filter>`). Confirm it fails for the intended reason rather than an unrelated build or setup failure.
2. **Green:** Implement the minimum change that satisfies the behavior and rerun the same test. Preserve service boundaries: test Domain invariants directly, Application behavior at the handler boundary, and HTTP or persistence behavior with the appropriate integration tests.
3. **Refactor:** Improve the design while keeping the test green. Rerun affected tests after changes. Repeat the cycle for each additional behavior and run the relevant verification at the end.

Report the tests actually executed and any blocked verification. Issue branching, review and publishing are governed by `AGENTS.md` and `git-github-workflow`.
