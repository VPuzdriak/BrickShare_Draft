# BrickShare

A course that teaches .NET developers to provision and run resources on Azure. The example is the backend of a LEGO set rental shop. No UI.

## Where things are
- `course/README.md`: the plan. Stack, services, business rules, episodes, "Done when", and notes for the scripts.
- `course/episodes/NN-title-in-kebab-case.md`: one script per episode.
- `Progress.md`: state of each episode.

## Who does what
- **The user writes the source code.** Do not write or change it unless asked.
- **Claude writes the episode scripts** and checks the code.

## Workflow
| Ask | What Claude does |
|---|---|
| "Write the next script" | Takes the first episode in `Progress.md` with no `Script` tick, writes it, ticks `Script` |
| "Verify episode N" | Checks the code against "Done when". Ticks `Verified`, or records the gaps under Notes in `Progress.md` |

`Implemented` belongs to the user. Tick it only when the user says so.

## Writing scripts
- 10 to 15 minutes each, with code samples where the episode has code.
- Code samples follow the style of the code in `src/` and `tests/`: read it before writing a script.
- Application code is written test first: show the failing test, then the code that passes it. See "Testing" in `course/README.md`.
- If a script would run over 15 minutes, split the episode at a logical stopping point and continue in the next one. Renumber the later episodes in `course/README.md`, `Progress.md` and any script that mentions them.
- Plain English for the screen and the narration.
- Follow the stack, the domain model, the business rules and "Notes for the scripts" in `course/README.md`.
- If the plan is wrong or contradicts itself, say so. Do not silently work around it.

## Hard limits
- **Azure is read-only.** Never create, change, delete or deploy anything, whether through `az`, `azd`, Terraform or any other tool.
- **Git is read-only.** Never stage, commit, push, merge, switch branches, or add or remove worktrees. The same goes for changes through `gh`.

When a change is needed, give the user the command to run.

`.claude/settings.json` and `.claude/hooks/guard_readonly.py` enforce these limits for shell commands. They catch mistakes and are not a sandbox, so the limits apply even where the hook would not notice. Do not edit these two files or work around them unless the user asks.
