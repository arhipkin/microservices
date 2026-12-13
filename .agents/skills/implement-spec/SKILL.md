---
name: implement-spec
description: Plan the implementation order of GitHub Issues belonging to an approved spec.
disable-model-invocation: true
---

Read the approved specification and its Issues. Identify dependencies and the next ready Issue. Use `git-github-workflow` for repository operations, then ask the user to launch `/implement` for that Issue. Each Issue follows its own linked branch and PR to `develop`. Do not create an integration branch or dispatch review from this workflow.
