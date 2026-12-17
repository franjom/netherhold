---
name: verify-function
description: Deep-check one DKII.EXE function record against our code and stamp it verified - re-read the whole function from disassembly, map every branch to our code, trace who writes each input, prove a real input reaches our code, then write the verdict and gaps into the record. Use when a record is to get or renew its `verified:` stamp, when `kb check` reports a stale stamp, and when the owner finds a bug in an area whose records say BUILT.
---

The skill is shared by every agent working in this repo. Its one copy is
`.agents/skills/verify-function/SKILL.md`: read that file now and follow it.
