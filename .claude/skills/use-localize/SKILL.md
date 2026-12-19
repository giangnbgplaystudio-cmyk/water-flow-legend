---
name: use-localize
description: Apply localization to user-facing UI strings in this Unity project. Use whenever wiring text in a screen/controller, replacing a hardcoded string with a localized one, formatting a localized string with dynamic values, or adding a new localization key. Localization always goes through GameSystems.Localize backed by a Google Sheet.
---

# Using Localization

All user-facing strings must be localized through `GameSystems.Localize`. Never hardcode display strings.

## API

```csharp
// GameSystems is in the GLOBAL namespace — callable from anywhere, no using needed.
public static string Localize(string key, LocalizeCategory category = LocalizeCategory.Common)
```

- `key` — the row key in the localization sheet (snake_case, e.g. `order_title`).
- `category` — `LocalizeCategory` enum; defaults to `Common`. Each enum value maps to a sheet tab / CSV file, lowercased: `Common` → `common`, `Menu` → `menu`.
- If the key is missing, it returns `"#{Category}: {key}"` as a visible fallback (note the leading `#` = `GameSystems.MissingKeyPrefix`) — so a missing key shows up loudly in-game and is greppable in screenshots/logs.

## No fallback layers — call `GameSystems.Localize` directly

Do **NOT** build per-feature fallback wrappers (e.g. a `StaffLoc.T(key)` class holding an English `Dictionary` to use when a key is missing). The single source of truth is the Google Sheet; the built-in `"#{Category}: {key}"` is the *only* fallback, and it is deliberately loud so missing keys get noticed and queued.

- Wire UI text with `GameSystems.Localize(key[, category])` (and `string.Format` for dynamic values) at the call site.
- If a key doesn't exist yet, **queue it** to `LocalizePendingKeys.json` and process it — never paper over it with a local English default.
- A loud `"#Common: staff_title"` on screen is the intended signal that the key still needs to be pushed/downloaded — not a bug to hide behind a fallback dictionary.

## Static string (no parameters)

```csharp
label.text = GameSystems.Localize("staff");                       // Common
label.text = GameSystems.Localize("some_menu_key", LocalizeCategory.Menu);
```

## Dynamic string (with values) — use string.Format

The localized value itself is the format string and contains `{0}`, `{1}`, … placeholders.
The sheet stores e.g. `order_title = "Order: {0}"`. Fill placeholders with `string.Format`:

```csharp
orderText.text = string.Format(GameSystems.Localize("order_title"), bill.orderNumber);
```

Prefer a small helper when a class sets several formatted labels (see `ScreenBillPopup.SetLocalizedText`):

```csharp
private static void SetLocalizedText(Text label, string key, params object[] args)
{
    if (label == null) return;
    label.text = string.Format(GameSystems.Localize(key), args);
}
```

**Rules for placeholders:** the placeholder tokens (`{0}`, `{1}`) MUST be identical across every language column in the sheet. When adding/translating a key with dynamic values, keep the tokens verbatim — never translate or reorder them unless the translation genuinely needs a different argument order (then use `{1} {0}` etc., same indices).

## Adding a NEW key

Two supported paths — both end up in the Google Sheet, which is the single source of truth.

1. **From Unity (designer flow):** put a `LocalizeHelper` on the Text/TMP object, set `Key` + `Category`, press the inspector button **"Queue Key → Localize Sheet"**. It appends `{category, key, english}` to `LocalizePendingKeys.json` at the repo root.
   On projects using the UI Kit package (`<company>.uikit`) `LocalizeHelper.Category` is an `int` (0 = Common…) and both the lookup and the queue button go through `UiKitBridge.Localize` / `UiKitBridge.QueueLocalizeKey` — wire them or the button only logs a warning.

2. **From code (developer flow):** if you introduce `GameSystems.Localize("new_key")` in code, the key must exist in the sheet. Either add it manually, or append an entry to `LocalizePendingKeys.json`:
   ```json
   { "entries": [ { "category": "Common", "key": "new_key", "english": "New Key" } ] }
   ```

Then ask Claude to **"xử lý file localize"** — Claude translates all 17 languages and pushes rows to the sheet via the Sheets API (`google-sheets` MCP when available, otherwise direct REST with the service account key `Keys/careful-engine-282714-10340db3d62a.json` — write with `valueInputOption=RAW`, fill col A + C:S, leave col B alone), dedupes, and clears the queue. Full procedure: see the `localize-google-sheet-workflow` memory.

## After editing the sheet

Run **LocalizeDownloader** (`LocalizeDownloader.asset` → "Download Data Language") to regenerate the per-language CSVs the game loads at runtime. A new key won't appear in-game until the CSVs are re-downloaded.

## Checklist when localizing a screen

If Vietnamese text data is correct but a tone is missing visually, inspect the actual font glyph
before changing localization. The local Fredoka fonts have repaired horns, d-strokes and hook-above
tones; preserve those repairs. Old composites reused `quoteright` for both the small horn and the
larger tone: classify components by transform and role, never name alone. Verify `Cửa hàng`, `Bỏ qua`,
`ỏ ủ ở ử Ỏ Ủ Ở Ử` in Regular/SemiBold/Bold using Unity UGUI and preserve cmap, advances and GUIDs.
The targeted repair/check is `Tools/Fonts/repair_fredoka_hook_tones.py` (check-only by default).

1. Replace each hardcoded display string with `GameSystems.Localize(key[, category])`.
2. For strings with runtime values, wrap in `string.Format(...)` and ensure the sheet value has matching `{0}` placeholders.
3. Ensure every key used in code exists in the sheet (queue + process any new ones).
4. Leave non-display strings (ids, asset names, debug logs) untouched.
5. Re-download localization CSVs so the keys resolve in-game.
