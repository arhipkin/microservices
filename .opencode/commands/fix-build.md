markdown
---
description: Build and fix compiler errors autonomously
agent: build
---
1. Run `dotnet build`.
2. If successful, stop.
3. If there are errors, use `cwm-roslyn-navigator` (`get_diagnostics`) to understand them.
4. Modify the code to fix the errors.
5. Repeat until `dotnet build` succeeds. Do not stop until the build is green.