---
name: implement
description: "Implement a piece of work based on a spec or set of tickets."
disable-model-invocation: true
---

Implement the work described by the user in the spec or tickets.

If the user passes a ticket reference, fetch it from the issue tracker and state its title before starting. If the reference is ambiguous, ask.

For GitHub Issues, follow `git-github-workflow`, loaded before the user starts this workflow. Use `tdd` for agreed behavior changes.

Run typechecking regularly, single test files regularly, and the full test suite once at the end.

Report the changes and checks. The user starts `/code-review` manually in a new session with a different model.

Commit only if the user explicitly requests a commit. Push, PR creation, and merge each require a corresponding explicit request.
