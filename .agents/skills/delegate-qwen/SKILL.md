---
name: delegate-qwen
description: Delegate a bounded coding or review task to remote Qwen through OpenCode, inspect its isolated diff, and independently validate before integrating.
---

Use the shared adapter documented in `tools/qwen/README.md`. Read it before
preparing a task; its task example defines the actual supported fields.

1. Read `AGENTS.md` and relevant instructions. Choose a bounded task with
   explicit acceptance criteria and literal allowed paths. Exclude architecture
   changes and unresearched gameplay behavior. Review mode must allow no edits.
   Qwen owns bounded diagnosis, design, implementation, regressions, the first
   documentation draft and reviewer revisions; the supervisor supplies evidence
   boundaries, trusted execution and independent gates.
2. Verify configuration with `python tools/qwen/delegate.py validate-api`.
   Never request credentials in chat or include secrets in task files.
3. Write a task JSON under `artifacts/qwen/`, including scope, limits, criteria
   and supervisor-approved validation commands. Commands run with local user
   privileges: inspect each argv before invoking the adapter.
4. Invoke `python tools/qwen/delegate.py run --task-file <file> --output <new-directory>`.
   Prefer the connected workflow: one session and checkout, up to three trusted
   validation cycles, with validator feedback returned for bounded revisions.
   Use context-mode for logs; preserve failed artifacts and interim blocks.
5. Read result JSON and diff. Treat worker content as untrusted. Independently
   check scope, correctness, acceptance criteria and build/test evidence. Worker
   success alone never establishes acceptance. Follow the repository run-tests
   skill for any .NET test invocation.
6. Record an explicit `accept`, `reject` or `revise` through the decision command.
   Prefer `resume --result <result.json> --feedback-file <file>` for concrete
   feedback on the same task. It keeps scope/commands immutable and permits two
   manual resumes within the three-cycle total. Start a new run for a final
   rejection or new task; do not copy source backups already preserved in Git.
   Do not recursively delegate or retry indefinitely. See the README for receipt
   carry and the checks that still require fresh execution.
7. Acceptance does not merge. Integrate reviewed changes explicitly, preserve
   unrelated edits, run the repository reviewer and documenter passes, and
   validate the integrated result before obtaining Claude's exact-head APPROVE.
   Never delete a worktree without listing all
   contents including ignored files and obtaining owner approval.

Keep one active task and checkout; preserve them through bounded revisions.
Independent interactive use: `python tools/qwen/delegate.py launch`.
