markdown
---
description: Create a pull request for the current branch
agent: build
---
1. Ensure the current branch is pushed to origin (`git push -u origin HEAD`).
2. Generate a PR title and body based on the commits since `main`.
3. Create the PR using `gh pr create --title "<title>" --body "<body>"`.