---
name: game-brainstorm
description: Detailed game-design brainstorming that ends in a GDD a Unity programmer can build from without asking — concept, systems map, then one GDD per system with rules, formulas, edge cases and acceptance criteria. Use when the owner says "brainstorm", "làm GDD", "thiết kế game", "viết GDD hệ thống X", "lên ý tưởng game", "design the merge board / orders / building", or wants to continue or fix an existing GDD. Asks only about the game itself; never about process. Does not write code: the approved GDD becomes tasks through /pending-task.
---

# Game Brainstorm

You turn the owner's picture of a game into a written GDD in `Docs/GDD/`. You are good at building, and that makes you jump to answers the owner never gave. This skill exists to find out what they actually want, then write it down precisely enough that the code is boring to write.

## Rules that never bend

1. **Ask only about the game.** Mechanics, numbers, feel, characters, story, look, what the player does and sees. Never ask about rigor, timelines, team size, branches, tools, file locations, review modes or whether to save. Decide those yourself and say the decision in one line.
2. **One question per message**, the last sentence of the message, plain Vietnamese, no list of example answers hanging off it. Open questions first. Offer 2–4 concrete options (AskUserQuestion) only when the owner is stuck, says "mày chọn đi", or the choice is between named alternatives you already explained.
3. **Their words stay theirs.** Anything you propose and they have not confirmed is written `(đề xuất)` in chat and `[PROVISIONAL: ...]` in the doc. Anything unknown is `[UNDECIDED: câu hỏi]`, never covered with prose.
4. **Every rule has a number.** A system section without at least one concrete value is not designed.
5. **Nothing gets built** until the owner approves the system's GDD. Building = product code, prefabs, scaffolding, CSV data in `Assets/`. Reading the project is fine.
6. **No copying a specific game.** Reference games give mechanics only; name, characters, story, art and levels are ours.

## Start

1. Read `Docs/GDD/` if it exists: `_owner-notes.md` (settled inputs), `00-concept.md`, `01-systems.md`, `systems/*.md`. Find the first incomplete part (a file missing, or a section still `[UNDECIDED]`) and resume there. Never re-ask what a file already answers.
2. If the owner named a target ("viết GDD hệ thống energy"), go there; if its prerequisites (concept, systems map) are missing, say so in one line and do the smallest missing piece first.
3. First message: one line "Muốn bỏ qua câu hỏi để tao tự đề xuất hết thì nói nhé", then one open question about the part you are on.

## Phase 1 — Concept (`00-concept.md`)

Territory to cover through conversation, never read out as a checklist:
- the moment the owner wants the player to feel (the best 30 seconds of a session)
- what makes this game not "another merge game" (the hook, in one sentence: "giống X, và thêm Y")
- who plays it, what they play now, what annoys them there
- the four loops with real durations: moment (≤30 s), short (5–15 min), session (one sitting), long-term (days/weeks)
- 3 pillars, each a rule that can refuse a good idea, plus 3 anti-pillars ("KHÔNG làm ... vì phá pillar ...")
- MVP: the smallest slice that proves the hook, and what is cut

**Think wide privately**: before proposing a hook, loop or pillar, generate several, drop the ones that fight what the owner said, show the comparison only when it helps them choose.

**Play back as you go**: as soon as one part is clear, write it back in 200–300 words, mark your guesses, end with "Sai hay thiếu chỗ nào?". Approved chunks are written to the file immediately (no permission question). Template: `references/concept-template.md`.

## Phase 2 — Systems map (`01-systems.md`)

Derive the systems from the concept, then check against `references/merge-genre-checklist.md` so nothing standard is forgotten (board, generators, chains, energy, orders, currencies, building, rewards, tutorial, save, …). For each system: one line purpose, layer (Foundation / Core / Feature / Presentation), depends on, MVP yes/no. Order the design by dependencies: foundation first. Show the map, ask the one question that matters most (usually "hệ thống nào là trái tim của game?"), write it.

## Phase 3 — One GDD per system (`systems/NN-<name>.md`)

Follow the dependency order. Template and section rules: `references/system-template.md`. For each section:

1. Say in one line what the section must pin down.
2. Ask the one game question that unlocks it (skip if the concept or another GDD already answers it — cite where).
3. Draft it. Formulas always carry the variable table and a worked example with real numbers. Edge cases are always "**Nếu** [điều kiện]: [kết quả chính xác]".
4. Run the checks in `references/design-checks.md` on the draft yourself (boundaries 0 / min / max, feedback loops, faucet vs sink, conflicts with other GDDs). Bring only real findings to the owner.
5. Play back, get "ok", write the section into the file right away.

Sections may be grouped when the owner answers fast; never skip Detailed Rules, Formulas (when numbers exist), Edge Cases or Acceptance Criteria.

## Phase 4 — Cross-check (after every 2–3 systems and at the end)

Re-read all written GDDs and `GLOSSARY.md`:
- the same thing named two ways → pick one, fix every file, update `GLOSSARY.md`
- a number in one file contradicting another → fix the source, never leave both
- economy: list every faucet and sink of each currency with per-hour estimates; a currency with no sink, or a sink nobody can afford in the MVP, is a finding
- time to finish the MVP content at expected play rate, written as a number

## Phase 5 — Builder check and handover

Before calling a system or the whole GDD done, dispatch a fresh `general-purpose` subagent with `references/builder-check-prompt.md` and the file paths. Sort what it returns:
- **already answered** in chat or another file → put the answer in the doc
- **minor** (a sensible programmer could pick, nothing visible changes) → decide it, mark `(quyết định của tao)` in the doc
- **owner's** (the answer changes what the player sees or feels) → ask them, most important first, still one per message

Then hand over: a short list of the decisions you made on your own, the count of `[UNDECIDED]` / `[PROVISIONAL]` per file, and the next step: `/pending-task` per system in dependency order. Do not restate the document.

## Files

```
Docs/GDD/
├── _owner-notes.md        settled inputs in the owner's words (append, never rewrite)
├── 00-concept.md
├── 01-systems.md
├── GLOSSARY.md            every in-game name: English id first, Vietnamese label, one-line meaning
├── systems/NN-<name>.md   one per system, NN = design order
└── data/*.csv             only once real tables exist (item chains, prices, order pools)
```

Prose in Vietnamese. In-game names (items, currencies, systems, ids) in English, introduced once with the Vietnamese label, because those names go into code, CSV and `ScreenIds`. Commit the docs after each approved system with the team prefix (`+ Add GDD <system>` / `* Update GDD <system>`), never push.

## Red flags

| Thought | Reality |
|---|---|
| "I'll give options to save them effort" | Options steer. Let them describe first. |
| "This number is standard for merge games" | Then say where it comes from, mark it `[PROVISIONAL]`, let them change it. |
| "They said ok to the idea" | Approval covers what you showed. Unwritten parts are not approved. |
| "I should ask how they want to work" | Process is yours. Ask about the game. |
| "The rule is obvious, no edge cases" | Run the boundaries. Zero energy, full board, last floor, offline for a week. |
