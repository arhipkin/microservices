markdown
---
description: Commit staged changes with Conventional Commits
agent: build
---
1. Analyze the staged changes (`git diff --cached`).
2. Generate a commit message in Conventional Commits format (`feat:`, `fix:`, etc.).
3. The first line must be under 50 chars. Use imperative mood.
4. Execute the commit: `git commit -m "<message>"`.
Do NOT fix merge conflicts. Abort if conflicts exist.