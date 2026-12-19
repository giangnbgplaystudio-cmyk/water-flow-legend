# Merge-2 genre checklist

Use in Phase 2 to make sure the systems map misses nothing standard, and in Phase 3 as the question bank for each system. A row the game deliberately does not have goes into the concept's anti-pillars or "cut" list, never silently dropped.

## Board
- Size (columns × rows), fixed or expandable; locked/blocked cells and how they open
- What can sit on a cell: item, generator, chest, bubble, blocker, cobweb/crate
- Drag rules: swap, merge on drop, drop on occupied non-matching cell, drop outside board
- Merge rule: 2 same → 1 next tier; what happens at max tier; can 3 or 5 merge give a bonus
- Full board behaviour: what spawns where, what the player is told
- Storage / inventory outside the board, slot count, how slots are bought
- Selling / deleting items and what it returns

## Items & chains
- Chain list: theme, tier count per chain, which tiers are orders, which are generators
- Item id scheme (e.g. `{chain:4}{tier:2}`), display name rule
- Item info popup: what it shows (chain preview, where it comes from)

## Generators
- Tap cost (energy per tap), output table per generator tier (chain + tier + probability)
- Capacity / charges and recharge time, or infinite
- Generator merge (generator tiers) and what changes per tier
- Cooldown, "boost" or "x2" states

## Energy
- Max, regen rate, overflow from rewards, sources (time, level up, ads, IAP, items), what is free

## Orders
- Who orders (character/customer), slots on screen at once
- Order composition: item count, tier range, how difficulty scales, pools per chapter
- Reward: currency, xp, items; big-order bonus
- Refresh / skip / expiry rules
- How orders steer which chains the player must work on

## Currencies & progression
- Each currency: faucets, sinks, per-hour estimate
- Player level / xp, what levels unlock
- Chapter / area progression gates

## Building (outside scene)
- Building structure: floors, parts per floor, cost per part, order of parts (fixed or free)
- What the player sees per build (animation, ruined → restored states), next floor preview
- Floor-complete reward, chapter transitions, what happens after the last floor

## Story & characters
- Cast, who speaks when (floor start, floor complete, special orders)
- Dialogue length budget, skip rules

## Rewards & chests
- Chest types, contents tables, pity rules; level-up reward; daily/login if any

## Onboarding
- First 3 minutes step by step; which systems unlock when

## Meta / retention (only if in MVP)
- Daily tasks, events, notifications, offline progress

## Monetization (only if in MVP)
- What is sold, what ads give, the rule that keeps it fair (anti-pillar)

## Save & session
- What persists, resume mid-drag/mid-animation, app killed during reward, clock changes
