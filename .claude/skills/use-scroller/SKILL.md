---
name: use-scroller
description: Build and fix scrollable lists (EnhancedScroller-backed) in this Unity project through BaseScroller/BaseCellView. Use whenever you add a list/grid of cells, populate one at runtime, scroll/jump to an item, react to a cell tap, nest a list inside a cell, or debug list symptoms — blank list after reopening, cells stretched to the wrong size, ScrollTo doing nothing, list showing stale data. Any cell the player can tap MUST center itself in the view when tapped.
---

# Scrollable lists

Every list goes through the wrappers in `Assets/_Project/Game/Core/Modules/UI/Scroller/`:

| Type | Role |
|---|---|
| `BaseScroller<TData, TCell>` | MonoBehaviour on the list object. Owns data, feeds EnhancedScroller, handles reload/scroll. |
| `BaseCellView<TData>` | Base for cell view components. Holds `Data`, `DataIndex`, `ScrollHost`. |
| `ICellScrollHost` | The scroller as seen by a cell — `CenterOnCell(dataIdx)`. Exists because `BaseScroller` is generic and a cell can't name both type params. |

**Never talk to `EnhancedScroller` directly from feature code** (no `ReloadData`, `JumpToDataIndex`,
`RefreshActiveCellViews` at call sites). The wrapper exists because every one of those calls has a trap
attached — see *Gotchas*.

## Building a list

```csharp
public class MyScroller : BaseScroller<MyRowData, MyRowCellView>
{
    public void Load(List<MyRowData> rows) => SetData(rows, resetScrollPosition: true);
}

public class MyRowCellView : BaseCellView<MyRowData>, IPointerClickHandler
{
    public override void SetData(int dataIdx, MyRowData data)
    {
        base.SetData(dataIdx, data);   // sets Data + DataIndex — always call base first
        UpdateDisplay();
    }

    public void OnPointerClick(PointerEventData eventData) => CenterInView();
}
```

Inspector: assign `scroller` (the `EnhancedScroller` component), `cellPrefab`, and `cellSize`.
`cellSize` must be the **real** size along the scroll axis — EnhancedScroller positions everything from
`GetCellViewSize`, and the centering math reads it too. Override `GetCellViewSize` for variable sizes.

API surface you should be using:

- `SetData(list, resetScrollPosition)` — replace the data and rebuild.
- `RefreshActiveCells()` — same data, re-render visible cells (after a stat/money change).
- `ScrollTo(dataIdx, scrollerOffset, cellOffset, tweenType, tweenTime)` — top/left aligned by default.
- `CenterOnCell(dataIdx)` — put that cell in the middle of the viewport, tweened.
- `OnCellCreated` — hook fired for every cell the scroller builds.

## RULE: a tappable cell centers itself when tapped

A cell peeking a few pixels into the viewport is still tappable, and the player *will* tap it. If the
list stays put, they tapped something they cannot read. So: **any cell that responds to a tap must pull
itself into the middle of the view.**

1. Implement `IPointerClickHandler` on the cell view and call `CenterInView()`.
2. `CenterInView()` routes to `ScrollHost.CenterOnCell(DataIndex)` → `ScrollTo(idx, 0.5f, 0.5f, easeOutQuad, 0.25f)`.
   0.5/0.5 = half viewport + half cell = centered; EnhancedScroller clamps it, so the first/last cell
   just travels to the edge instead of overshooting.
3. Always **tween** — never `immediate`. A list that teleports loses the player.

Wiring `ScrollHost`: `BaseScroller.GetCellView` sets it. **If you override `GetCellView` and don't call
base, you must set `cell.ScrollHost = this;` yourself** — otherwise `CenterInView()` silently does
nothing (`ScrollHost` is null).

### What the click handler does and does not catch

- **Buttons inside the cell swallow the tap.** A `Button` handles pointer-down, so it becomes the press
  target and the cell root's `IPointerClickHandler` never fires — action buttons keep their exact
  behavior, no regression. It holds even for `interactable = false` buttons (the component still counts
  as a handler), so a tap on a disabled button neither acts nor centers.
- **Dragging never counts as a tap.** When a drag starts, the EventSystem cancels the press
  (`eligibleForClick = false`), so scrolling the list never centers anything.
- Consequence: in button branches that **keep the screen open** (e.g. "not enough money" → toast), call
  `CenterInView()` explicitly before the toast — the player tapped a sliver and deserves to see why it
  didn't work.
- The cell root needs no `Image` of its own: the raycast hits a child graphic and the pointer event
  bubbles up to the first ancestor that handles it. Children with `raycastTarget = false` are dead zones.

### Nested lists (a list inside a cell)

`screen_build` is the reference case: a vertical row list where each row hosts a horizontal level list.
Tapping the inner cell must center **both** axes, or you fix one direction and leave the other off-screen:

```csharp
public void OnPointerClick(PointerEventData eventData)
{
    CenterInView();                                       // inner: center the cell in its row
    GetComponentInParent<AreaRowCellView>()?.CenterInView(); // outer: center the row in the list
}
```

Prefer `ScrollHost` / `GetComponentInParent<TOuterCellView>()` over
`GetComponentInParent<EnhancedScroller>()` — with nested lists a hierarchy search grabs the wrong
scroller depending on where the component sits.

### Section headers (a second cell type in one list)

`screen_build` groups rows under "Essentials / Income / Decor" headers (`AreaUpgradeScroller`, 2026-11-22). The
pattern, so the next list does not reinvent it:

- The header is a **row in the data list**, flagged on the row data (`AreaRowData.isHeader`, `areaIdentify == null`),
  not a child stuck on top of the first cell — the cell prefab's children stretch, so growing a cell to fit a header
  stretches everything in it.
- Override `GetCellViewSize` (header height) and `GetCellView`: header rows come from their own prefab
  (`scroller.GetCellView(headerPrefab)`), every other row goes to `base.GetCellView`, which keeps `ScrollHost`,
  `SetData` and `OnCellCreated` wiring for the real cells.
- **Give every cell prefab its own `cellIdentifier`.** EnhancedScroller recycles by identifier; two prefabs that both
  leave it empty share one pool, and a recycled header comes back as a row (or the reverse). `area_row` = `area_row`,
  `area_section_header` = `area_section_header`.
- Any loop over `Data` must skip header rows (null identity) — `ApplyPendingFocus` / tutorial scroll compare ids, so
  they pass naturally; a loop that dereferences the id would not.
- Sort once when the list loads (`SetData(..., true)`), never on money/resource ticks: a list that re-sorts while the
  player reads it jumps under their finger.

## Gotchas (each one cost a real bug)

- **Never drive the scroller while the object is inactive.** Reload/Jump/Refresh on an un-laid-out
  RectTransform half-applies: `ScrollRect.content` ends up somewhere the cells aren't and the list opens
  **blank with the data intact**. `BaseScroller` guards with `CanDriveScroller` and rebuilds in
  `OnEnable` — keep that contract, don't add "just reload it anyway" paths.
- **`OnEnable` in a subclass must be `protected override` + `base.OnEnable()`.** A `private void
  OnEnable()` *hides* the base one (Unity calls the most-derived only) and you lose the rebuild-on-show.
  Same for `Start`/`Awake`.
- **Don't read `EnhancedScroller.ScrollRect`.** That property returns a field only assigned in
  `EnhancedScroller.Awake`, and component order on one GameObject is not guaranteed — reading early
  gives null and whatever depended on it silently never runs. Use `ScrollRectComponent`
  (`GetComponent<ScrollRect>()`).
- **Cell sizes come from the runtime `Container`'s layout group.** EnhancedScroller hardcodes
  `childForceExpand` on both axes, which inflates cells along the scroll axis (a 340px cell became
  1737px). `EnsureContainerLayout()` re-forces the flags after every reload and rebuilds a frame later
  via `QueueContainerRebuild()` — nested lists need that one-frame delay because the row has no height
  yet when it loads its inner list. Don't rebuild synchronously there.
- **`ScrollTo(..., immediate)` deliberately uses `ReloadData(factor)`, not `JumpToDataIndex`.** Jump only
  moves the content and waits for `ScrollRect.onValueChanged`, which fires from `ScrollRect.LateUpdate` —
  and while the tutorial lock has `ScrollRect.enabled = false`, that never comes: content moves, cells
  stay, list looks empty.
- **Tutorial running = no auto-centering.** `CenterOnCell` returns early while `TutorialService.IsRunning`
  (ScrollRect disabled → a tween would blank the list, and the tutorial is already driving the view).
  `ApplyTutorialScrollLock()` is what disables dragging; call it from `OnEnable` *and* `LateUpdate` —
  cells recycle and tabs toggle, so a single hook misses.
- **A `ScrollTo` issued while hidden is remembered** (`_pendingScrollIndex`) and replayed on `OnEnable`,
  top-aligned. If a feature needs "focus this item on open", set the pending target and re-apply it after
  `SetData` (see `AreaUpgradeScroller.ApplyPendingFocus`) — `SetData(reset: true)` would otherwise undo it.
- **Cells are recycled.** Anything async inside a cell (icon loading) must re-check that `Data` still
  matches what it was fetched for before assigning, or you get the previous row's art.
