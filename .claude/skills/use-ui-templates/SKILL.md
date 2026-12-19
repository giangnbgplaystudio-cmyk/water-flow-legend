---
name: use-ui-templates
description: 'Build UI screens/popups/buttons in this Unity project from the shared template prefabs in Features/_Top/Common/Resources/Templates (projects on the UI Kit package: Assets/_Project/Visuals/ArtAsset/UIKit/Templates), and source popup frame/panel/card sprites only from Common/Visuals/UI_common/popup (UI Kit: Visuals/ArtAsset/UIKit/Visuals/UI_common/popup). Use whenever creating a new screen prefab, popup, button, money bar, slider, text label, or notification badge; whenever picking the background sprite for a popup panel, card, row or section box; and whenever an Image''s sprite has gone None — never build raw UI GameObjects from scratch when a template exists, and never pull a popup frame from another feature''s Visuals folder.'
---

# Using UI Templates

All new UI is composed from the shared template prefabs under:

```
Assets/_Project/Features/_Top/Common/Resources/Templates/
```

**Path binding.** Two layouts exist; every path in this skill is written for the first one — map it when the
project uses the second:

| Layout | Templates root | Shared UI art (`UI_common`) | Scripts on the prefabs |
|---|---|---|---|
| Layout A (legacy, `Features/_Top/Common/...`) | `Assets/_Project/Features/_Top/Common/Resources/Templates/` | `Features/_Top/Common/Visuals/UI_common/` | `Features/_Top/Common/Scripts`, `Game/Core/Modules/UI` |
| Layout B (UI Kit package, `Assets/_Project/Visuals/ArtAsset/UIKit/...`) | `Assets/_Project/Visuals/ArtAsset/UIKit/Templates/` | `Assets/_Project/Visuals/ArtAsset/UIKit/Visuals/UI_common/` | the UI Kit package (`<company>.uikit`, its own assembly) |

On a UI Kit project (Layout B) the folder is copied in by the company package manager's **Import content** on the
UI Kit entry (it lives in the package's `Samples~/UIKit`; re-import overwrites local edits). The
scripts are identical except that every game call goes through `Game.Runtime.UiKitBridge` — wire it once
at startup (currency lookup, icon path, `Localize(key, categoryInt)`, event names, vibrate, scroll lock,
`CloseScreen`); `LocalizeHelper.Category` is an `int` there, the deVoid `CloseScreenButton` is
`UiKitCloseScreenButton`, and the template effects need the legacy UIEffect package (`<company>.uieffect-legacy`, UIEffect v3) installed.

Never hand-build buttons/popups/texts from raw `Image`+`Button`+`Text` — instantiate the matching template so styling, press feel (`ButtonPressFeel`), shadows, and localization hooks come for free, and global restyles propagate to every screen.

## Never build UI in code — no exceptions

`new GameObject(name, typeof(RectTransform), typeof(Image))`, `AddComponent<Canvas>()`, hand-set
`anchorMin`/`sizeDelta`/`sortingOrder` — none of that belongs in runtime code, **including the cases
that feel exempt**:

| Feels exempt because… | Still a prefab |
|---|---|
| "It's just an empty canvas, nothing to design." | An empty canvas *is* config: render mode, sorting order, scaler reference resolution + match mode. In a prefab those are retunable without a recompile. → `toast_layer`, `touch_fx_canvas`. |
| "It's a self-spawning HUD, not a screen." | Put the MonoBehaviour on the prefab's canvas root and `Instantiate` it from the bootstrap. → `kitchen_ready_indicator`. |
| "It's a throwaway clone destroyed after the tween." | One prefab with the `Image` pre-configured; code only copies sprite/color/size onto the clone. → `create_fly_ingredient`. |
| "It borrows its art from another prefab at runtime." | Assign the sprite in the prefab inspector. Scraping `SpriteRenderer`s out of a sibling prefab to find "the box sprite" **by child name** is silent breakage waiting for someone to rename a node. |

The split is: **the prefab owns what it looks like, code owns when it appears.** Sprites, sizes,
anchors, colors, canvas/scaler settings, sorting order, component layout → prefab. Show/hide, tweens,
event subscriptions, `onClick.AddListener` → code, driven through `[SerializeField]` references.

### Pattern: self-bootstrapping overlay HUD

For a HUD that must exist without being placed in any scene — script lives on the prefab's canvas
root, so there is exactly one object and zero code-built hierarchy:

```csharp
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
private static void Bootstrap()
{
    if (_instance != null) return;

    var prefab = ResLoader.Load(PathResourceUtils.pathKitchenReadyIndicator);
    if (prefab == null) { Debug.LogWarning("[KitchenReadyIndicator] thiếu prefab …"); return; }

    var go = Instantiate(prefab);
    go.name = "[KitchenReadyIndicator]";
    DontDestroyOnLoad(go);
    _instance = go.GetComponent<KitchenReadyIndicator>();
}
```

Live overlay prefabs, all standard scaler 1080×2400 / Expand, paths in `PathResourceUtils`:
`Prefabs/UI/kitchen_ready_indicator` (order 9000) · `Prefabs/UI/touch_fx_canvas` (15000) ·
`Prefabs/UI/toast_layer` (30000, `overrideSorting`).

**Gotcha — a bootstrapped HUD is alive from SplashScene, so it shows on the loading screen.**
`AfterSceneLoad` + `DontDestroyOnLoad` means the object exists before the player is anywhere near the
game, and its sorting order puts it above the splash art. Two things are required, not one:

```csharp
private void Awake()
{
    // Prefab keeps the content ACTIVE so the art stays editable — turn it off on the first frame.
    // The first Refresh() may be many seconds away (it only runs on events).
    if (box != null) box.gameObject.SetActive(false);
}

// …and every show-decision passes through the same gate:
bool show = hasSomethingToSay && UILoader.IsHomeReady && !UILoader.HasOpenWindow;
```

`UILoader.IsHomeReady` = Home panel is up **and** the loading overlay is down. Same rule for anything
that opens itself: listen to `EventName.HomeReady`, never `EventName.InitComplete` — InitComplete is
emitted while SplashScene is still the active scene.

**The rule bites hardest on "it's only a label".** A version line, a device id, a countdown, an empty-state
message — these feel too plain to deserve a prefab, and that is exactly when they get hand-built with
`new GameObject(...)` + `AddComponent<Text>()`. They then miss `UIShadow`, so they render flat while every
other label in the game carries the outline, and a font change never reaches them. Every label is an
instance of `text_body`; a tappable label just gets a `Button` added on top of it (the `Text` is already a
`Graphic`, so it is its own `targetGraphic` — no invisible `Image` needed). Likewise a small "X" action
button is a `button_close` instance, not a red square you drew. Only art with no template at all — a row
background, an avatar slot, a trophy icon — stays a plain `Image`.

**Gotcha — you cannot tint your way to an exact colour.** `Image.color` is a MULTIPLY over the sprite,
and every button sprite here is already a mid-tone with a warm cast (`button_normal_gray` peaks at
luminance 187) — so no tint value yields a white or a brand-exact button. When the palette has no
button in the colour you need, GENERATE a recoloured variant from an existing button PSD (map each
pixel's luminance onto a ramp around the target colour, `out = target * (L / faceLuminance)`), and
import it with the SAME `spriteBorder` as the source. Do the `press` state too, or SpriteSwap breaks.
Never replace the button with a hand-drawn flat rect — that is what makes a screen stop looking like
the game.

**Gotcha — `overrideSorting` cannot be saved through the Canvas API.** `canvas.overrideSorting = true`
is a no-op while the canvas is a *root* canvas, which it always is while you author the prefab. The
flag silently stays false and the layer sorts wrong once it's nested under another canvas. Write the
serialized field instead:

```csharp
var so = new UnityEditor.SerializedObject(prefabRoot.GetComponent<Canvas>());
so.FindProperty("m_OverrideSorting").boolValue = true;
so.ApplyModifiedPropertiesWithoutUndo();
```

## NEVER unpack a prefab instance

Do not call **Unpack** / **Unpack Completely** (`PrefabUtility.UnpackPrefabInstance`) on anything, ever —
not on a screen, not on a template instance, and not "just for a second so I can move one child".
Unpacking permanently severs the link: every later fix to the template stops reaching that copy, and
nothing in the scene shows that it happened, so the divergence is found months later.

The situation that tempts you into it: **objects inherited from a base prefab cannot be reparented.**
Worse, Unity fails at this *silently* — `SetParent` appears to succeed in memory and is then dropped by
`SaveAsPrefabAsset`, while component add/remove on the same object **does** persist. The half-applied
result looks like "the layout randomly broke".

Before planning any restructure, check what you are actually allowed to touch:

```csharp
UnityEditor.PrefabUtility.IsPartOfPrefabInstance(go);              // true  → inherited, cannot reparent
UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(go);    // null  → added here, free to move
```

Do this instead, in order of preference:

1. **Restructure in the source prefab.** Open the template that actually owns the object and change it
   there — every instance inherits the fix. Note the chain can be deep
   (`button_template → …common_txt&icon → button_purchase → button_purchase_currency&text`), and an
   inherited object may simply have been *renamed* downstream, so follow `GetCorrespondingObjectFromSource`
   to find the real owner.
2. **Add a new child instead of moving an inherited one.** Objects you add in this prefab can be parented
   freely; inherited ones cannot.
3. **Make a new variant** next to the existing templates when a genuinely new structure is needed.
4. **Solve it without the structure change.** Often there is a property-only route — e.g. animating
   `localScale` instead of `anchoredPosition` avoids needing a wrapper node at all.

If none of those work, say so and stop. A missing 8px of polish is cheaper than a silently orphaned prefab.

## Moving a component in a base prefab silently drops instance overrides

An override lives on a specific component instance. **Delete that component and re-add it on a different
GameObject and every instance override attached to it evaporates** — the `enabled` flag, tweaked field
values, everything — and the instances silently fall back to the base's defaults. Nothing warns you, and
the instances that break may be in screens you never opened.

Real case: `container`'s `HorizontalLayoutGroup` was moved down onto a new `content` node. Two buttons in
`screen_merge` (`button_sort`, `button_create_now`) had that layout group **disabled** on their instance so
they could place icon/label by hand. Their "disabled" override belonged to the deleted component, so the
new one came back enabled and re-laid-out their children — the icons visibly changed size
(`180×180 @ (0,90)` → `52×100 @ (26,-78)`, with the icon's own children spilling outside it).

So before moving/removing a component on a shared prefab, **enumerate the instances and record the state
you must reproduce**:

```csharp
// for every prefab that instantiates the template, read the component you are about to move
foreach (var t in userPrefab.GetComponentsInChildren<Transform>(true)) {
    var src = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) as GameObject;
    if (src == null || UnityEditor.AssetDatabase.GetAssetPath(src) != templatePath) continue;
    var lg = t.Find("container")?.GetComponent<LayoutGroup>();
    Debug.Log($"{userPrefab.name}/{t.name}: enabled={lg?.enabled}");
}
```

Then after the change, re-run the same scan and make the two lists match — re-applying `enabled=false`
(or the tweaked values) on the new component for exactly the instances that had them.

If the "before" state is already lost, get it back by temporarily restoring the old asset and measuring:
`cp tpl.prefab tpl.bak && git show HEAD:tpl.prefab > tpl.prefab` → enter Play mode, measure the instances
→ `mv tpl.bak tpl.prefab`. Measuring in **Play mode** matters: serialized rects in the asset are stale, only
a runtime layout rebuild shows what the user actually sees.

## Deleting a component in a template DANGLES consumer references — no error, wrong-but-plausible UI

When a template is rebuilt and a component is deleted (even if an equivalent one is re-added), every
serialized reference that consumer prefabs held **into** that component becomes a stripped ref to a
fileID that no longer exists. It resolves to `null` at runtime with **no console error** — the guard
`if (field != null)` just skips the call and the template's **placeholder content renders instead**.

Real case (2026-08): the `button_purchase` chain was rebuilt; the per-variant `MoneyBarRequireView`
components were re-created. Result: `screen_staff_info` (recruit/upgrade price), `screen_lucky_spin`
(gem cost), `screen_shop` (refresh cost) and 3 shop containers all silently showed the placeholder —
**a gem icon + `32767`** — instead of the real price. That exact symptom = a dangling
`MoneyBarRequireView` ref, or one whose `icon`/`value` sub-refs are None.

Rules that fall out of it:

- **Each `button_purchase_*` variant owns its own `MoneyBarRequireView`** on its
  `container/money_bar_require_view` node (`_ads`, `_currency`, `_free`, `_currency&text` have one;
  the base `button_purchase` and `_iap` have none — do NOT add one to the base: variants already
  carrying their own would end up with two).
- When adding that component, **wire `icon` → child `icon` (Image) and `value` → child `text_body`
  (Text)** — the component with None refs throws an NRE swallowed by its `async void SetData`, and the
  placeholder stays.
- After any template rebuild, **audit every consumer**: scan prefabs for MonoBehaviour fields of the
  affected component type and check `SerializedObject` → `objectReferenceValue == null`, then re-wire
  via `button.GetComponentInChildren<T>(true)`. Grep tip: `grep -rn "equireView: {fileID:" --include=*.prefab`.

## When the layout comes from a PSD → pair with `merge-psd-ui`

This skill decides **what** a UI element is built from (which template, which frame sprite, never raw
GameObjects); the `merge-psd-ui` skill decides **where it goes and how it is styled** when an artist hands
over a PSD. The split is strict: `merge-psd-ui` imports the PSD into a temporary `psd` node in the screen
prefab, measures every layer's centre/size in canvas units, then places/styles **template instances from
this catalogue** at those coordinates and deletes the `psd` node. A psd child is never used as UI — it is a
coordinate blueprint. So for "làm UI theo psd", "xếp UI theo PSD", "ghép psd vào prefab": run
`merge-psd-ui`, and every new text/button/badge it needs still comes from here (`text_body`,
`button_template_*`, popup frames from `UI_common/popup/`). The measured layout numbers of
`window_template` / `popup_template` / `text_body` / `button_template` live in that skill's Binding table.

## Core workflow: a new screen prefab

A screen is a **prefab variant** of a screen template, composed from template **prefab instances** (links kept, NEVER unpacked). Verified example: `screen_dish_details.prefab` is a variant of `window_template.prefab` containing instances of `popup_template`, `text_body`, `button_purchase_currency`, `button_template_icon`.

1. Create the screen root as a **variant** of:
   - `ScreenTemplates/window_template.prefab` — for **Windows** (modals/overlays, has `background_popup` + `SafeArea` container + tap-to-close)
   - `ScreenTemplates/screen_template.prefab` — for **Panels** (bare Canvas + CanvasScaler + CanvasGroup)
2. Compose the content by dragging/instantiating template prefabs as children (keep them as prefab instances; override sprites/texts/sizes per use).
3. Add the screen controller (`AWindowController<TProps>` / `APanelController<TProps>`) to the root.
4. Save into the feature's `Resources/Screen/{screenId}.prefab` (see CLAUDE.md feature structure + `ScreenIds`).

Editor automation (Unity MCP `unity_execute_code`):

```csharp
// Variant of window_template
var tpl = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
    "Assets/_Project/Features/_Top/Common/Resources/Templates/ScreenTemplates/window_template.prefab");
var inst = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(tpl);
inst.name = "screen_my_feature";
// ... add child template instances the same way (InstantiatePrefab + SetParent, false) ...
UnityEditor.PrefabUtility.SaveAsPrefabAsset(inst, "Assets/_Project/Features/MyFeature/Resources/Screen/screen_my_feature.prefab");
UnityEngine.Object.DestroyImmediate(inst);
```

`InstantiatePrefab` (not `Object.Instantiate`) is what keeps the template link — `SaveAsPrefabAsset` on a linked root produces a variant; linked children become nested prefab instances.

## Template catalog

### ScreenTemplates/
| Prefab | Use |
|---|---|
| `window_template` | Base for every Window screen. Root: Canvas/CanvasScaler/GraphicRaycaster/CanvasGroup. Children: `background_popup` (dim + tap close, `BackgroundPopup`), `container` (`SafeArea`) — put content inside `container`. |
| `screen_template` | Base for every Panel screen (bare canvas root). |

### PopupTemplates/
| Prefab | Use |
|---|---|
| `popup_template` | Standard popup frame: `popup_container` (bg + `top_container_popup` header with title text (`LocalizeHelper`), title icon, close `button_back`). |
| `popup_template_notice` | Variant of `popup_template` + `txt_desc` body + `button_container` with `btn_NO`/`btn_YES`. |
| `popup_notice_positive` / `popup_notice_negative` | Themed variants of `popup_template_notice` (confirm / warning). |
| `top_container_popup` | Header strip alone (title + close) when you need it without the frame. |
| `top_container` | Screen-style header (back button + icon + title). |
| `background_popup` | Dim background + click-to-close (`BackgroundPopup`). Already inside `window_template`. |
| `txt_title` | Title-styled Text. |

### ButtonTemplates/  (all roots: Image+Button+CanvasGroup+ButtonPressFeel+PropogateDrag)
| Prefab | Use |
|---|---|
| `button_template` | Bare base (bg_button + empty `container`). Other buttons are variants of this. |
| `button_template_icon/button_template_icon` | Icon-only button. Variants: `button_close`, `button_back`, `button_copy_text`. |
| `button_template_icon/button_template_common_txt` | Text-only button. Variant: `button_tab` (bg_normal/bg_focus + `LocalizeHelper` text). |
| `button_template_common_txt&icon` | Icon + text button. |
| `button_purchase` (+`_ads`, `_currency`, `_free`, `_iap`) | Purchase buttons embedding `money_bar_require_view` (cost icon + amount, `MoneyBarRequireView`). Pick the variant matching the cost type. |

### MoneyBarTemplates/
| Prefab | Use |
|---|---|
| `money_bar` | Full top-bar currency row (energy slider + energy/coin/gem bars, `ShowingObjectController`). |
| `button_money_bar` | One currency display (`MoneyBarView`). |
| `button_money_bar_slider` | Currency with slider fill (e.g. energy). |
| `money_bar_require_view` | "cost icon + amount" requirement display (`MoneyBarRequireView`). |

### TextTemplates/ + others
| Prefab | Use |
|---|---|
| `text_template` → `text_body` (variant) | Standard body label (Text + UIShadow). Use `text_body` for virtually all labels. |

**This project renders text with UGUI `Text`, never TextMeshPro.** Do not add `TMP_Text` /
`TextMeshProUGUI` / `TextMeshPro` to anything — not to a world-space badge, not to a dev-only overlay,
not "because TMP does outlines nicer". Every label is an instance of `text_body`; a world-space label
follows `customer_speech_bubble` (Canvas = World Space, sorting layer `TextDamage`, root scale 0.01,
`text_body` inside). Reaching for TMP also drags a font atlas asset into the diff for no reason.

**Gotcha — `supportRichText` cannot be turned on from the prefab.** `text_body` ships with rich text
OFF, and `true` happens to be `Text`'s own default, so Unity stores no override on your instance: the
asset reads back `true` while the running instance is `false` and prints `<color=…>` tags verbatim on
screen. If a label needs colour tags, set `label.supportRichText = true` in `Awake()`.
| `NotificationTemplates/notification_dot` / `notification_count` / `notification_text` | Red-dot / count badge / text badge (`NotificationView`). |
| `SliderTemplates/slider_template` / `slider_splash_template` | Progress bars (splash variant has % text). |

(`UIToolKit/` holds UI Toolkit theme files — not part of the prefab workflow.)

### Reward / list cells: `Icon_View_Template/icon_view` — re-skin it as a VARIANT

`icon_view` (`Features/_Top/Common/Resources/Templates/Icon_View_Template/`) is the cell `RewardListView`
and the quest / weekly-goal lists clone at runtime (`ResourceIconView` fills `icon` + `text_value` from a
`Resource`). Two traps when a screen wants its own look:

- The root carries an **`AspectRatioFitter` (HeightControlsWidth, ratio 1.25)** that runs AFTER the
  `GridLayoutGroup`, so a cell told to be 189x186 renders 232x186. Set `aspectRatio = cellW / cellH` on your
  variant; do not disable the component, the screens on the default grid rely on it.
- `frame_icon` ships **disabled** (sprite `ItemFrame02_Single_Navy`), `icon` stretches to the frame and
  `text_value` has Best Fit ON.

Never edit `icon_view` itself for one screen — four prefabs consume it. Save a variant beside the feature
(`Features/StarterPack/Resources/icon_view_starter_pack.prefab`), enable `frame_icon` with that feature's
frame sprite, fix the ratio, size `icon` explicitly, turn Best Fit off before setting a font size, then point
`RewardListView.itemPrefab` at the variant.

### The "NEW" tag has one look — copy it, don't invent one

Every "new item" tag in the game is the ribbon from `screen_create_result` → `badge_new`. Do NOT build
one from `notification_text`, a plain red Image, or a coloured `Label_Ribbon_White`:

| Part | Value |
|---|---|
| root `badge_new` | plain GameObject, Image sprite `label_new` (`Common/Visuals/UI_common/label/label_new.psd`), colour white, type **Sliced**, raycast off, sizeDelta **149.38 × 62** |
| child `text_new` | instance of `TextTemplates/text_body`, stretched to fill, text `NEW`, font size **34**, style **Bold**, `UIShadow` effect colour `#800E14`, `LocalizeHelper` key `create_new_badge` |

Fit it to a smaller host with **`localScale`**, never by shrinking `sizeDelta` — the sprite is 9-sliced,
so a smaller rect keeps the corner pixels at full size and the ribbon reads visibly fatter. Sizes in
use: create_result `1.0`, create_summary cell `0.75`, `dish_cell_view` `0.62`, `feature_unlock_item` `0.55`.

### Two controls the catalog does NOT have: dropdown and text input

There is no dropdown template and no input-field template. Dropping Unity's raw `Dropdown` or a bare
`InputField` into a screen is what makes it read as "editor tooling glued into the game": the default
hierarchy (`Template/Viewport/Item/Scrollbar`, white boxes, `#323232` labels) has no sprite from this
project in it, and restyling all of it is more work than not using it.

- **Dropdown → a cycling `button_template_common_txt`.** The label shows the current value and the
  click advances the enum. One template instance, no hidden hierarchy:
  ```csharp
  private void CycleKind()
  {
      int count = System.Enum.GetValues(typeof(MailRewardKind)).Length;
      _kind = (MailRewardKind)(((int)_kind + 1) % count);
      Refresh();      // label + whichever fields that kind shows/hides
  }
  ```
- **Text input → frame + two `text_body` instances.** Copy `screen_enter_name/input_name`: root gets
  `Image` (sprite `frame_base_popup_inside`, **Sliced**, tint `#D7B27D`) + `InputField`; children
  `text_value` and `text_placeholder` are `text_body` instances stretched with a 24/12 inset, white —
  the placeholder at `#FFFFFFA6` + *Italic*. Wire `targetGraphic`, `textComponent`, `placeholder`, and
  set `supportRichText = false`. Turn **Best Fit off** and set an explicit `fontSize`: with Best Fit on
  the glyphs resize as the player types and the caret drifts off the text.

`screen_admin` (Send Mail) is the reference build — a whole form of inputs, cycling selectors and
duration buttons with zero hand-drawn widgets.

## Popup frames come from one folder only

Every frame, panel, card, row background or section box that lives **inside a popup** takes its sprite
from exactly one place:

```
Assets/_Project/Features/_Top/Common/Visuals/UI_common/popup/
```

| Sprite | size | 9-slice border (L,B,R,T) | Use for |
|---|---|---|---|
| `frame_base_popup` | 277×265 | 97, 99, 87, 96 | the popup's outer frame (`bg` in `popup_template`) |
| `frame_base_popup_inside` | 94×95 | 32, 37, 36, 34 | inner content card — the warm tan panel (`#E6CFA6`) |
| `frame_base_popup_inside1` | 96×94 | 29, 36, 30, 34 | inner card, lighter/cleaner edge — rows, pills, boxed icons |
| `frame_base_popup_corner1` | 94×95 | 32, 37, 36, 34 | inner card variant |
| `frame_base_popup_top` | 94×95 | 32, 16, 36, 64 | a strip sitting at the **top** of a card (thick top border) |
| `frame_base_popup_bottom` | 94×95 | 32, 56, 36, 20 | a strip sitting at the **bottom** of a card |
| `frame_base_popup_deco` | 128×97 | 36, 20, 36, 21 | horizontal deco bar / banner inside a popup |
| `frame_header` | 451×152 | 238, 0, 168, 0 | the popup title header (no vertical slice — fixed height only) |
| `deco` | 105×98 | 51, 0, 48, 0 | small decorative strip (no vertical slice) |
| `tab_popup_on` / `tab_popup_off` | 331×99 | — | popup tabs |
| `button_close` | 103×103 | 0 | the popup close button |

**Check the border before you stretch.** `frame_header`, `deco`, `tab_popup_*` have **0 top/bottom
border** — they only slice horizontally, so stretching them vertically smears the art. They are for
fixed-height bars. For anything that changes height, use `frame_base_popup_inside` / `_inside1`,
which slice on all four sides.

**These sprites are WHITE art — you must tint them.** The frames ship as neutral white/greyscale and get
their colour from the `Image.color` of the instance. Drop one in untinted and you get a flat white box
that reads as "unstyled placeholder", not as the warm card in the mockups. Working values from
`screen_build_info`: content card `#E9D6AE`, a lighter inner/icon box `#FBF3DF`, section-label pill
(`frame_base_popup_deco`) `#C9A075` with white text.

**`popup_template`'s `container` is NOT the full popup height.** Its anchors stop at ~0.929 of
`popup_container` (the header strip owns the top), so a 1560-tall popup gives a 1449-tall content area.
Lay content out against the *container's* height — measuring from the popup's own height silently pushes
the bottom block underneath the action button.

### What is *not* a popup frame

These have their own folders and are correct where they are — do not "fix" them into the popup folder:

| Kind | Folder |
|---|---|
| Button skins (`button_normal_green1`, `button_normal_yellow2`, …) | `UI_common/button/` |
| Slider track & fill (`slider_holder`, `slider_bar_*`) | `UI_common/slider/` |
| Dividers (`dashline*`) | `UI_common/label/` |
| Item/reward icon frames (`ItemFrame02_*`), labels, emoji, picto icons | the Layer Lab package |
| Avatar frames | `Visuals/UI/UI_Avt/` |

### Why this rule exists

A card sprite pulled from another feature's `Visuals/` folder is outside anyone's ownership. When
`DishMenu/Visuals/UI_Panel_Card_Cream.png` was deleted, **seven** panel Images across `screen_my_shop`
and `screen_review` silently went `sprite: None` — no console error, no missing-reference warning,
just flat untextured rectangles that are only noticed by rendering the screen. Sourcing popup frames
from the one owned folder makes that class of breakage impossible.

To audit a screen, list every Image whose sprite path is outside the popup folder and whose
`type == Sliced` (sliced almost always means "this is a frame"), then check each hit against the
"not a popup frame" table above.

If the design needs a frame shape the folder does not have — a square-cornered card, for example —
**add the art to this folder**; do not reach into another feature for the nearest lookalike.

## Conventions baked into the templates

- **Rename each template instance to its function (snake_case, type-prefixed)** — when you drop a template into a screen, rename the instance **root** to `{type}_{function}` in snake_case, keeping the template's type word as prefix: text instances → `text_name`, `text_level`, `text_stat`, `text_role`; buttons → `button_recruit`, `button_close`, `button_prev`; images → `image_portrait`. Never leave the generic template name (`text_body`, `button_purchase_currency`, `button_template_icon`) — a hierarchy full of `text_body`, `text_body`, `text_body` is unreadable and unwireable. Renaming the root is safe — serialized references are kept by fileID, not name.
- **Node names are contracts** — but only the template's **internal** child names are contracts: controllers/styling find parts by them, so keep `bg_button`, `container`, `icon`, `text_body`, `text_title`, `popup_container`, `button_back` on the children *inside* a template instance. Rename the instance root you placed; leave its inner contract nodes alone.
- **Localized text**: template texts that ship with `LocalizeHelper` get key+category set in the inspector; for code-driven text follow the `use-localize` skill (`GameSystems.Localize`).
- **Press feel**: `Game.Runtime.ButtonPressFeel` on button roots ([UI/ButtonPressFeel.cs](Assets/_Project/Game/Core/Modules/UI/ButtonPressFeel.cs)) handles the whole press animation — don't add your own tween on top. (It replaced the old `JumpInJumpOut` + `EventTrigger` pair; it listens to pointer events itself, so no UnityEvent wiring.) It sinks the button's inner `container` and squashes the root, and **degrades automatically** — see below.
- **Don't put a LayoutGroup where it will fight an animation.** A `LayoutGroup` owns `anchoredPosition`/`sizeDelta` of its direct children and rewrites them on every rebuild (triggered by a text change, an enable/disable, a `ContentSizeFitter`…), so any tween on those properties gets slammed back mid-animation — the symptom is a button that jitters or drifts after it is clicked. `ButtonPressFeel` detects this and silently falls back to squash-only, so a button placed inside a layout group just quietly loses its sink. If you want the sink, the button's `container` must not be a direct child of a LayoutGroup — put the LayoutGroup **on the container** instead of on the button root.
- **Buttons inside scrollers**: `PropogateDrag` is already on button roots so drags pass through to the scroll view.
- **Never unpack** a template instance to tweak it (see the rule at the top). Override properties on the instance; if a new reusable look is needed, add a **variant** next to the existing templates instead.
- Screen prefab paths are loaded via `ResLoader` — any new path string goes through `PathResourceUtils` (see `use-path-resource` skill).

## Tabs: BaseTabGroup + button_tab

For any screen with tabs (role filter, category switch…), use the reusable
`Game.Runtime.BaseTabGroup<TEnum>` ([UI/Tab/BaseTabGroup.cs](Assets/_Project/Game/Core/Modules/UI/Tab/BaseTabGroup.cs)) driving `button_tab` instances —
never hand-roll tab selection/highlight in the controller.

**Tab visual** = one `button_tab` instance per tab. Its structure is the contract
BaseTabGroup expects:
```
button_tab            (Image + Button + ButtonPressFeel)
 ├─ bg_normal         → TabItem.normalState (shown when NOT selected)
 ├─ bg_focus          → TabItem.focusState  (shown when selected)
 └─ container/text_body (LocalizeHelper)     → tab label
```

**Select feel**: add `Game.Runtime.TabSelectFeel` to the tab button root for the bounce
([UI/Tab/TabSelectFeel.cs](Assets/_Project/Game/Core/Modules/UI/Tab/TabSelectFeel.cs)) — `bg_focus`
squash-and-stretches up from its bottom edge when selected. When present, the feel **owns** `bg_focus`
visibility (it needs to animate the collapse before hiding), so `BaseTabGroup` skips
`focusState.SetActive` for that tab — don't toggle `bg_focus` yourself.

**Wiring** — make a concrete subclass (BaseTabGroup is abstract & generic):
```csharp
public class StaffTabGroup : BaseTabGroup<UnitType> { }   // TEnum = your id enum
```
Put it on a row GameObject; fill `tabItems` in the inspector, one per tab:
`tabId` (enum), `tabButton` (the button_tab Button), `focusState` = `bg_focus`,
`normalState` = `bg_normal`, `container` = the panel to show for that tab.

> **`container` must not be null** — `OnValidate` calls `tabItems[default].container.SetActive(true)`.
> If all tabs share ONE content area (e.g. a single scroll list you repopulate),
> point every tab's `container` at that same object — BaseTabGroup supports shared
> containers (keeps the selected tab's container active after the deselect pass).

**Controller** subscribes to the event, never touches highlight:
```csharp
[SerializeField] private StaffTabGroup tabGroup;

protected override void OnPropertiesSet() {
    base.OnPropertiesSet();
    tabGroup.OnTabSelected += OnRoleSelected;       // fired by SelectTab()
    tabGroup.SelectTab(tabGroup.GetDefaultTab());   // initial selection
}
private void OnRoleSelected(UnitType role) { /* repopulate list for role */ }
```
`BaseTabGroup.Awake` already wires each button's `onClick` → `SelectTab(tabId)` and
`UpdateTabVisuals()` toggles `bg_focus`/`bg_normal`. Use `CurrentTab` / `GetDefaultTab()`;
override `OnTabChanged(TEnum)` instead of subscribing if the group itself owns the logic.

## Checklist for a new screen

1. Variant of `window_template` (Window) or `screen_template` (Panel).
2. Content under `container` (SafeArea), composed from template instances.
3. Controller on root extending `AWindowController<TProps>` / `APanelController<TProps>`, in `Scripts/Controller/`.
4. `TProps` (the `WindowProperties`/`PanelProperties` subclass) and every other data class/struct (DTOs, display structs) live in `Scripts/Data/`, one per file — never declared inside the controller/service file.
5. Prefab saved at `Features/{Feature}/Resources/Screen/{screenId}.prefab`; id added to `ScreenIds`.
6. All texts localized (`GameSystems.Localize` / `LocalizeHelper`); new keys queued to `LocalizePendingKeys.json` — no per-feature English fallback class.
7. Buttons wired in the controller (`onClick.AddListener` in `Start`, removed in `OnDestroy`).
8. **Close buttons:** do NOT declare a `closeButton` field per screen. Drag every close button (X, back, tap-to-close background) into the **`Close Buttons`** list on the base controller inspector (field lives on `AUIScreenController`) — the base auto-wires `onClick` → `CloseMe()` (Window pops, Panel hides) on `Awake`, and unwires on destroy. Only add a custom button field when the click does more than close.
