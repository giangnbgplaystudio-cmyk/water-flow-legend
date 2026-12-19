---
name: sync-skills-after-fix
description: 'Run right AFTER fixing a bug, changing behavior of shared code, renaming a path/API/prefab, or discovering a gotcha in this Unity project — find every skill that documented the old behavior, update it (SKILL.md + SKILL.vi.html), and record the lesson in project memory at .claude/memory/. Use whenever a fix invalidates, adds to, or is worth turning into a rule: "fixed X", "sửa bug", "đổi convention", "hoá ra phải làm thế này". Skills that teach stale behavior actively cause the next bug.'
---

# Keep skills + memory in sync with the fix

A skill that describes behavior the code no longer has is worse than no skill: the next session follows
it and re-introduces the bug. So every fix ends with this pass — it is part of the fix, not a follow-up.

Run this **after the fix compiles** (and after Play-Mode verification if it was a runtime bug), before
reporting the work as done.

**Root-cause gate:** if you cannot explain *why* the fix works — "changed X and it stopped, not sure
why" — do NOT write a rule (a wrong rule is worse than no rule). Write a short memory note marked
"not understood, needs investigation" and stop there.

## 1. Name what changed

Write down, concretely:

- **Symbols** touched — classes, methods, properties, events, enum members.
- **Paths / names** — file paths, `Resources` load paths, prefab and GameObject names, CSV columns,
  localize keys, scene names.
- **Rules** — "always do X", "never do Y", plus the *reason*, which is the part that survives.
- **Symptom → cause** — how the bug looked from the outside vs. what was actually wrong. This is what
  makes the note findable next time.

Then compress it into four lines — this is the unit that goes into a skill or memory note:

```
Symptom:    <what it looked like from outside — one sentence>
Root cause: <the REAL cause, not the place it was patched — one sentence>
Fix:        <what changed, with file:line or commit>
RULE:       <the reusable invariant, imperative form — the only part that must survive long-term>
```

## 2. Find every skill that talks about it

```bash
# from the repo root — search skill docs for the names you just changed
rg -n "SymbolName|path/fragment|prefab_name" .claude/skills
```

Then read `.claude/skills/*/SKILL.md` front-matter `description` lines and ask, per skill: *would
someone following this skill now write the bug I just fixed?* Grep misses topic overlap — a skill can
teach the wrong pattern without ever naming the symbol. Check `CLAUDE.md` the same way.

## 3. Update what you found

For each affected skill:

1. Edit `SKILL.md` — fix the rule, the code sample, and the gotcha list. Keep it **prescriptive**
   ("do this, because X"), not a changelog. No "as of 2026-xx we changed…" — write the current truth.
   **Delete the old wrong statement** — never leave the correct rule and the stale one coexisting, the
   next agent picks one at random. If an equivalent rule already exists, **strengthen it in place**
   (add the new example/threshold to that line) instead of adding a sibling bullet.
2. Edit `SKILL.vi.html` in the same folder with the *same* change, in Vietnamese. Never leave it stale —
   it is the human-facing doc the user actually reads. Code samples, paths and node names stay verbatim.
3. Widen the `description` front-matter if the fix revealed a new trigger case (a symptom the skill
   should now be invoked for). The description is the only thing that gets the skill loaded.
   **If the bug happened because the right skill was never invoked at all, the defect IS the
   `description`** — add the missing trigger phrases (Vietnamese + English), don't expand the body.
4. If a new gotcha has no home:
   - closest existing skill covers the topic → add it there as a bullet in the gotcha section;
   - it is a genuinely new area → create a new skill (`SKILL.md` + `SKILL.vi.html`, see
     `.claude/skills/` for the shape) and say so in the report.
5. Project-wide architecture or convention changes go in `CLAUDE.md` too — that file is loaded every
   session, skills only on demand.

## 4. Record it in project memory

Memory lives **in this repo**, at `.claude/memory/` (not in the user's home directory):

- One fact per file: `.claude/memory/<short-kebab-slug>.md`.
- Front-matter `name` / `description` / `metadata.type` (`user` | `feedback` | `project` | `reference`).
- Body in **English** (chat stays Vietnamese), with `**Why:**` and `**How to apply:**` for
  `feedback`/`project` notes. Link related notes with `[[slug]]`.
- Add exactly one pointer line to `.claude/memory/MEMORY.md`: `- [Title](file.md) — hook`. Never put the
  content itself in the index.
- **Check for an existing note first** (`ls .claude/memory` / grep the index) and update it instead of
  creating a near-duplicate. Delete notes the fix proved wrong.
- Don't record what the repo already states (code structure, git history, what `CLAUDE.md` says). Record
  the non-obvious: why the obvious approach fails, the symptom→cause link, the trap.

## 5. Report

When the fix gets committed, the updated SKILL.md / SKILL.vi.html / memory files belong in the **same
commit** — fix + lesson travel as one unit, so reverting the fix surfaces its rule too.

State plainly which skills were updated, which memory notes were written or corrected, and anything you
deliberately did *not* change (e.g. a skill that mentions the symbol but whose advice still holds). If a
fix contradicts a rule the user gave earlier, say so instead of silently rewriting the rule.

## Don't

- Don't rewrite a whole skill because one line went stale — smallest correct edit.
- Don't invent rules the fix doesn't support. One fix ≠ a project-wide convention unless the reason
  generalizes.
- Don't add a memory note for something that only matters inside the current conversation.

## Claude project storage

Project memory notes live in `.claude/memory/` (index: `.claude/memory/MEMORY.md`). Read existing notes before adding one, so you update instead of duplicating. Skills live in `.claude/skills/`; project-wide instructions live in `CLAUDE.md`.
