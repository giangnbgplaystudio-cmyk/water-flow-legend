---
name: use-layout-group
description: Build and fix UI screen layouts in this Unity project using HorizontalLayoutGroup / VerticalLayoutGroup / GridLayoutGroup instead of hand-placed anchoredPositions. Use whenever arranging a screen into rows, columns, cards or lists; wrapping several elements in a shared parent; converting an absolutely-positioned screen to a layout-driven one; adding or removing elements from an existing layout; or debugging layout symptoms — text that renders far smaller than its fontSize, one child eating the whole row, rows squashed or overlapping, a popup that won't size to its content, or a runtime-populated list that looks collapsed in the editor.
---

# Layout Groups

Screens here are composed, not positioned. When a design shows things stacked, side by side, or
gridded, express that as nested layout groups so the arrangement survives text length changes,
localization, added/removed elements, and different device aspect ratios. A screen built from
hand-tuned `anchoredPosition` values looks right exactly once — on the machine it was authored on,
with the string it was authored with.

Composition also has to hold for **prefab instances**: `screen_settings` shows the same
`row_setting_toggle` prefab four times with different icons and labels of different widths. Only a
layout can absorb that.

Pair this with the `use-ui-templates` skill — that one decides *what* the pieces are (template
instances, never hand-built buttons/texts), this one decides *how they are arranged*. It also owns
the rule for **which sprite a popup frame/panel/card may use** (one folder only:
`Common/Visuals/UI_common/popup/`) — read it before you assign a background sprite to any box you
create here.

## The nesting pattern

One group per visual grouping, nested. Read the mock and name each box you see:

```
group_rewards            HorizontalLayoutGroup   ← the row of columns
  group_claim            VerticalLayoutGroup     ← one column
    card                   Image + LayoutElement(h)
      icon                 (free-positioned inside the card — card has no layout group)
    tag_amount           HorizontalLayoutGroup   ← icon + number pill
      icon_money
      text_amount
    button_claim         (template instance)
  group_x2               VerticalLayoutGroup     ← the other column, same shape
    ...
```

Two rules make this readable:

- **A group only lays out its direct children.** Anything that must be free-positioned (an icon
  centred on a card, a badge in a corner) goes *inside* a plain child that has no layout group.
  Above, `card` is the escape hatch that lets `icon` sit wherever it likes.
- **Give sibling groups the same internal shape** when they're variants of each other. `group_claim`
  and `group_x2` have identical structure and differ only in sprites and numbers — that is what makes
  the row look deliberate rather than assembled.

Do not add a group "just in case". A node whose children are already positioned correctly by its
parent's group does not need its own.

## LayoutElement is the sizing contract

A LayoutGroup **drives** its direct children's `anchorMin`, `anchorMax`, `anchoredPosition` and
`sizeDelta` on every rebuild. The values you see serialized on a layout-driven child are leftovers;
editing them does nothing. Unity greys them out in the inspector for exactly this reason.

So size children through `LayoutElement`:

| Field | Meaning |
|---|---|
| `preferredWidth/Height` | "I'd like this much." The normal knob. |
| `minWidth/Height` | Floor when space runs short — the group interpolates preferred→min as it gets squeezed. |
| `flexibleWidth/Height` | Share of *leftover* space. `-1` = none. |
| `ignoreLayout` | Take me out of the flow entirely (background images, overlays). |

**`flexible` is the one that surprises people.** A child with `flexibleWidth = 1` absorbs all the
slack in the row. That is what you want for a label that should push a switch to the far edge. It is
exactly what you do *not* want when a text and an icon should sit together as a centred pair — give
the pair no flex at all and let the group's `childAlignment` centre them. A single stray
`flexibleWidth = 1` is the usual reason something is jammed against one side.

`childControlWidth/Height` = "the group decides the child's size" (usually yes, so LayoutElement is
respected). `childForceExpandWidth/Height` = "spread leftover space across children" — think of it as
flex applied to everyone at once.

## Gotchas that cost real debugging time

### A nested group with `childForceExpand` claims the leftover space for itself

A `LayoutGroup` is itself an `ILayoutElement`. When a row's own Horizontal/VerticalLayoutGroup has
`childForceExpandWidth/Height = true`, the row reports `flexibleWidth/Height = 1` **for itself** — and
`LayoutElement.flexibleHeight = -1` means "no opinion", so that 1 goes straight through to the outer
group. The row then soaks up every pixel of slack in the column even though you gave it a
`preferredHeight`.

Symptom: fixed rows render at roughly twice the height you set, and the one child that was supposed to
grow (a list panel, a scroll area) sits at its `minHeight`. In `screen_admin` three 84px rows came out
at 156.8px each and the reward tray got 272px instead of 491px.

On any row that must keep its `preferredHeight`, pin the flex **explicitly** — `-1` is not `0` here:

```csharp
var le = row.AddComponent<LayoutElement>();
le.preferredHeight = 84;
le.flexibleHeight  = 0;   // NOT -1 — the row's own group would report 1
```

### Best Fit fights the layout and loses

`Text.resizeTextForBestFit` sizes the font to fit the rect. But under a layout group the rect comes
*from* the layout, which sized it by asking the Text how much room it wants — and a best-fit Text
answers conservatively. The two negotiate downward and you get text rendering far smaller than the
`fontSize` you set, no matter how large you set it.

For any layout-driven label, turn Best Fit **off**, set `fontSize` explicitly, and set overflow to
`Overflow` so the glyphs aren't clipped while the layout settles:

```csharp
t.resizeTextForBestFit = false;
t.fontSize = 48;
t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Overflow;
t.verticalOverflow   = UnityEngine.VerticalWrapMode.Overflow;
```

Best Fit is still fine for text in a **fixed-size** box that the layout doesn't touch — a label
stretched inside a card, a number inside a button's `container`.

**Exception — a string filled at runtime inside a fixed face** (button label with a count, cost,
localized format). `Overflow` there lets a long string ("Watch Ad (2/2)", German twice that) draw
straight over the sibling icon and off the button. Pin the rect instead, so the layout no longer asks
the Text for its size, and then Best Fit is safe:

```csharp
var le = t.GetComponent<UnityEngine.UI.LayoutElement>();
le.preferredWidth  = faceInnerWidth - iconWidth - spacing;   // the room actually left beside the icon
le.preferredHeight = faceInnerHeight;
t.resizeTextForBestFit = true; t.resizeTextMaxSize = 60; t.resizeTextMinSize = 24;   // max = design size
t.horizontalOverflow = UnityEngine.HorizontalWrapMode.Wrap;
t.verticalOverflow   = UnityEngine.VerticalWrapMode.Truncate;
```

Measured: short strings keep the full 60pt ("50"), long ones shrink/wrap inside the box (`Werbung
ansehen (99/99)` → 31pt, 2 lines). Test with the longest string of every language, in every state the
controller toggles — `merge-psd-ui` ships `scripts/12-text-fit-stress.cs` for that.

### Converting an absolute screen: recompute the spacing

Screens built before layout groups often have rows with `sizeDelta = (0,0)` whose children are
absolutely positioned and visually overflow the row. The parent group's `spacing` was then tuned to
space out those *zero-height* rows — it silently encodes the row height.

The moment you make those rows layout-driven they claim their real height, and the old spacing
double-counts: everything gets squeezed. In `screen_settings` this showed up as buttons rendering at
63px instead of 105.8px.

After converting, recompute spacing from the real numbers:

```
spacing = (container height − padding − Σ child preferred heights) / (child count − 1)
```

If that comes out negative, the container is genuinely too small — grow it or shrink the children;
don't paper over it with a smaller spacing.

### You cannot reparent inherited prefab objects

Only objects **added in this prefab** can be moved into a new layout parent. Objects inherited from
the base prefab or a template cannot — `SetParent` appears to work in memory and is then silently
dropped by `SaveAsPrefabAsset`. Check before planning the restructure:

```csharp
UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(go) == null   // null → added here, free to move
```

If the object you need to wrap is inherited, restructure in the prefab that owns it instead. See the
`use-ui-templates` skill for the full rule — it also covers why unpacking is never the answer.

### Icons need preserveAspect

A `LayoutElement` box is rarely the sprite's aspect ratio, and a stretched icon is instantly obvious.
Set `preserveAspect = true` on any Image whose size is layout-driven.

### Press feel and layout groups

`ButtonPressFeel` sinks the button's inner `container`. If that `container` is a direct child of a
LayoutGroup the group fights the tween, so the feel degrades to squash-only. A button *root* sitting
inside a layout group is fine — that's the normal case. Only worry if you're putting a LayoutGroup
directly on a button root.

## Popup content stack

The house pattern for a popup whose height should follow its content (`screen_settings`,
`screen_language`, `screen_offline_earning` all use it):

```
popup_container   VerticalLayoutGroup + ContentSizeFitter(vertical = PreferredSize)
  bg                    LayoutElement.ignoreLayout = true   ← frame art, not a stack item
  top_container_popup   LayoutElement.ignoreLayout = true   ← header overlaps the frame top
  <content block 1>
  <content block 2>
```

- `bg` and `top_container_popup` are decoration anchored to the frame; leaving them in the flow would
  make the stack shove content down by the header's height twice.
- The VerticalLayoutGroup's **top padding must clear the header** — around `190` for the standard
  `popup_template` header. Copy the values from `screen_settings` rather than re-deriving them.
- With `ContentSizeFitter` vertical = PreferredSize, the popup grows and shrinks with its content, so
  a longer localized string or an extra row can't push anything outside the frame.

## Runtime-populated lists

A list filled at runtime (`GridLayoutGroup` of language rows, scroller content) reports a preferred
size of ~0 at author time, because the only child is the disabled template. With a ContentSizeFitter
above it the popup collapses in the editor even though runtime is correct.

Two honest options:

1. **Accept the collapsed editor view.** Runtime is right; the prefab just looks small. Zero
   maintenance.
2. **Pin a `LayoutElement`** with the size the full list will occupy. The editor then matches runtime
   — but the number is derived from the item count and *will* rot when that count changes.

If you pin it, write the derivation next to it so the next person can redo the arithmetic:

```
// 16 languages → 2 cols × 409 + 36 spacing = 854 wide
//                8 rows × 105 + 7 × 25     = 1015 tall
// Changing SettingsService.SupportedLanguages means changing these.
```

Say which option you chose and why — a silently pinned magic number is the failure mode here.

## Building it through the Unity MCP

Layout work is inspector work, so drive it with `unity_execute_code` against the prefab asset. Load
prefab contents, edit, save, unload — never leave a prefab stage open.

```csharp
string P = "Assets/_Project/Features/<Feature>/Resources/Screen/<screen>.prefab";
var contents = UnityEditor.PrefabUtility.LoadPrefabContents(P);
try {
  var parent = contents.transform.Find("container/popup_x/popup_container");

  var go = new UnityEngine.GameObject("group_rewards", typeof(UnityEngine.RectTransform));
  go.layer = 5;                                   // UI layer, or it won't render
  var rt = go.transform as UnityEngine.RectTransform;
  rt.SetParent(parent, false);                    // false = keep local values, don't preserve world pos

  var h = go.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
  h.spacing = 30; h.childAlignment = UnityEngine.TextAnchor.UpperCenter;
  h.childControlWidth = true;  h.childControlHeight = true;
  h.childForceExpandWidth = true; h.childForceExpandHeight = false;

  var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
  le.preferredHeight = 636;

  UnityEditor.PrefabUtility.SaveAsPrefabAsset(contents, P);
} finally { UnityEditor.PrefabUtility.UnloadPrefabContents(contents); }
```

Moving an existing element into a new group is just `SetParent(newGroup, false)` — its component
references survive because Unity tracks them by fileID, not by path. That is what makes this
restructure cheap: reparenting an object keeps every `[SerializeField]` pointing at it intact, so
controller wiring does not need to be redone. **Replacing** an object does not — see
`use-ui-templates` on re-applying instance overrides after a swap.

## Verifying — measure, don't eyeball the asset

Serialized rects on layout-driven children are stale by definition, so reading the asset tells you
nothing. Force a rebuild and read the resulting rects:

```csharp
UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(root as UnityEngine.RectTransform);
UnityEngine.Canvas.ForceUpdateCanvases();
UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(root as UnityEngine.RectTransform);
foreach (UnityEngine.RectTransform c in group)
    UnityEngine.Debug.Log(c.name + " = " + c.rect.size);
```

Rebuild twice: the first pass settles child sizes, the second lets parents that depend on them
(ContentSizeFitter) catch up.

Check the numbers against intent — a button at `352.1 × 63.4` when the design says `105.8` is the
squashed-spacing bug above, and it is far easier to catch in a printed number than in a screenshot.

Then look at it. Screen prefabs use a Screen Space **Overlay** canvas, which renders straight to the
screen buffer, so scene-view captures come back blank. Render it in a throwaway preview scene
instead: `LoadPrefabContents` → add a camera with `cam.scene = contents.scene` → switch the canvas to
`ScreenSpaceCamera` → `Render()` into a RenderTexture → `EncodeToPNG` → `UnloadPrefabContents` to
discard every change. Because nothing is saved, the same trick renders arbitrary states (a toggle
off, a list populated with 16 fake rows) without touching the asset.

## Checklist

1. Name the boxes in the design; one layout group per box, nested.
2. Anything free-positioned goes inside a plain child, not as a direct child of a group.
3. Size through `LayoutElement`; `ignoreLayout` for background art.
4. No `flexible` on things that should stay centred as a group.
5. Best Fit off on layout-driven text; explicit `fontSize` — except runtime-filled labels in a fixed face: pin the rect with `LayoutElement` preferred W/H, Best Fit on (max = design size), Wrap + Truncate.
6. `preserveAspect` on layout-driven icons.
7. Converting from absolute? Recompute spacing from child preferred heights.
8. Check `GetCorrespondingObjectFromSource` before planning to reparent anything.
9. Rebuild twice and print `rect.size`; then render to PNG and look.
