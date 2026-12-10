- When starting a new task, work on a new branch from `develop`, and commit your changes at the end of the task with a meaningful commit message. However, if `develop` is behind `master`, or there are other active/unmerged branches ahead of `develop`, pause and ask which branch to branch from.

- Add appropriate prefixes to branches such as `fix/` `feature/` etc. 

- Do not create new branches while working on the same task, even if the task takes multiple user-assistant iterations.

- Always be consistent, and follow the existing app's theme, structure, wording, coding standards, prefer using existing modules and paths if applicable rather than re-inventing the wheel. At the end verify that the added features match the app's style.

- If asked to fix a certain bug, look for similar bugs across the app, and if found prompt the user whether they'd like to fix them.

- If asked a question, just answer the question; do not make changes unless requested.

- Do not edit CHANGELOG.md unless explicitly asked to.
