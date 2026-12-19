---
name: use-base-ui
description: Build and wire UI in this Unity project (Fish Eat All on Project-Base) with the Base UI system in Assets/01_Base — popups via BaseBox + BoxFactory + BoxController, the in-game HUD in GameScene (goal slots RequirementUI, level, timer, warning, item/booster bar), the ready-made popups (WinBox, ReviveBox, LoseBox, PasueBox, SettingBox, BuyItemBox, ConfirmBox, ShopBox), coin fly (MoneyEffectController), top bars (CoinTopUI), Localization / UILocalize, SoundManager UI sounds, SafeArea, and the art-replacement rule. Use whenever creating a popup or panel, showing a win / lose / revive / pause / buy popup, feeding gameplay data into the HUD, flying coins / icons into the HUD, localizing UI text, or swapping placeholder UI art. Do NOT hand-build a parallel UI system (own HUD canvas, own popup manager) — extend the Base one.
---

# Base UI (Project-Base)

Every screen and popup goes through the Base UI system in `Assets/01_Base`. Gameplay code (`Assets/02_Gameplay`) only **feeds data** into it. Never build a second HUD canvas or popup manager next to it.

Source docs in the repo (read when the detail matters): `Assets/01_Base/Deploy/Docs/BoxController/README_BoxSystem.md`, `.../Docs/Core/GameFlow/README_GameFlow.md`, `.../Docs/GamePlay/Items/README_Item.md`.

## Where things are

| What | Path |
|---|---|
| Popup base / stack / factory | `01_Base/Deploy/View/BoxController/BaseBox.cs`, `Controller/BoxController/BoxController.cs`, `BoxFactory.cs`, `BaseScene.cs` |
| Popup scripts | `01_Base/Deploy/View/Popups/<Name>Box/<Name>Box.cs` |
| Popup prefabs | `Assets/Resources/UI/Popups/<Name>Box.prefab` (loaded by `Resources` path `UI/Popups/<Name>Box`) |
| In-game HUD | `01_Base/Deploy/Controller/GamePlayController/GameScene.cs` (on the GamePlay scene) |
| Goal slot | `01_Base/Deploy/View/UI/GamePlay/RequirementUI.cs` |
| Item / booster bar | `ItemController`, `ItemBase`, `ItemUI` (see README_Item.md) |
| Coin fly / text fly | `01_Base/Deploy/Controller/Utility/EffectMoney/MoneyEffectController.cs` → `GameController.Instance.moneyEffectController` |
| Top bars (Home) | `01_Base/Deploy/View/Home/UI/TopUI/CoinTopUI.cs`, `HealthTopUI.cs`, `BaseTopButtonGUI.cs` |
| Localization | `Localization.Get(key)`; components `UILocalize`, `UILocalizeToUpper`, `UILocalizeWithNumber` on Text |
| Sounds | `SoundManager.PlayUI(SoundId.X)` |
| **UI templates** (text, buttons, coin bar) | `Assets/01_Base/Res/Templates/` — `Text`, `Button`, `ButtonBlue`, `ButtonYellow`, `CurrencyBar` (see §1b) |
| PSD layer CSV → layout | `Assets/02_Gameplay/Res/Editor/PsdToUnity.cs` (right-click the CSV → `Assets/PsdToUnity/...`); full merge procedure: skill `merge-psd-ui` |
| Safe area | `Crystal.SafeArea` (component), `SafeAreaTop` |

## 1. New popup

```csharp
public class FishResultBox : BaseBox
{
    public const string PATH_RESOURCE = "UI/Popups/FishResultBox";
    public static FishResultBox Setup() => BoxFactory.Get<FishResultBox>(PATH_RESOURCE);

    protected override void OnAwake() { /* AddListener on buttons — once */ }
    protected override void OnStart() { /* refresh data — every open */ }
}

FishResultBox.Setup().Show();                       // open
var box = BoxFactory.GetInstance<FishResultBox>(FishResultBox.PATH_RESOURCE); // set data first
box.SetData(...); box.gameObject.SetActive(true); box.Show();
box.Close();                                         // close (anim + leaves the stack)
```

- Prefab **must** live under a `Resources` folder; `PATH_RESOURCE` is the path without `Resources/` and without `.prefab`.
- `BoxFactory` keeps one instance per path and recreates it after a scene change. `BoxFactory.Release(path)` frees a heavy popup.
- Fastest way to make the prefab from a mockup: **Tools > Base Project > Image Layout Scanner** → Scan → *Tạo Popup* → *Build Popup*. Name part images `btn_xxx` / `btn_close` so buttons and the close button are wired automatically.
- Callbacks: `box.OnCloseBox`, `box.OnAppearDone`, `box.OnCloseDone` (UnityAction).

### BaseBox fields that matter

| Field | Use |
|---|---|
| `mainPanel` | the panel that animates |
| `isPopup` | own Canvas on sorting layer `Popup` (normal for popups) |
| `isNotStack` | not in the Back stack (HUD-like panels, toasts) |
| `isAnim` + `animType` (None / Scale / Fade / SlideUp) | open / close animation, `durationAppear` / `durationClose` |
| `isCloseByBackKey` | Android Back closes it |
| `buttonDim` + `isCloseOnClickDim` | tap outside to close |
| `isPlaySoundOpenClose` | plays `SoundId.UIPopupOpen` / `UIPopupClose` |

`BoxController.Instance.IsShowingPopup()` / `GetTopBox()` / `CountBox` — check before showing gameplay popups.

## 1b. Shared UI templates — every text, button and coin bar is an instance

`Assets/01_Base/Res/Templates/` holds the project's building blocks. Place them with
`PrefabUtility.InstantiatePrefab(template, parent)` (in a script, inside `LoadPrefabContents`) or by dragging the
prefab in the Editor — **never** `Object.Instantiate` / a bare `new GameObject` + `Text`/`Button`, which cuts the
link and the template can no longer restyle that node.

| Template | What it is | Override per use |
|---|---|---|
| `Text` | UGUI `Text`, FredokaOne 60, white, `Outline` navy `#1A246B`, Overflow×2, no raycast | text, size, colour, alignment, Outline colour (disable for flat text); add `UILocalize` / `UILocalizeFirstUpper` + `key` for static captions |
| `Button` | green face (435×193), `Image` + `Button` + `UIButtonSound`, child `Label` = `Text` instance (outline `#1F6E12`) | rect, `Label` text/size, sprite only when the design's face differs; extras (ads icon, coin icon, `Shadow`) as children |
| `ButtonBlue`, `ButtonYellow` | **variants** of `Button` (blue face / yellow face 420×186, matching label outline) | same as `Button` — editing `Button` updates both |
| `CurrencyBar` | coin bar 265×110: `Bg`, `CoinIcon`, `PlusIcon`, `ValueTxt`; `CoinTopUI` wired (`valueText`, `plusImage`, `plusButton`) | position only; shows `UseProfile.Coin` on enable, the plus/shop click needs `Init()` from code |

- Pick the button template by face colour so label outline already matches; icon-only buttons (close X) = `Button`
  with the icon as sprite and `Label` inactive.
- Name instances in PascalCase with a role suffix: `ContinueBtn`, `LevelTxt`, `CoinGroup`, `AdsIcon`.
- Listeners: `[SerializeField] Button` on the Box + `AddListener` in `OnAwake` — no persistent `onClick` in prefabs.
- Template art lives in `Templates/Sprites/` (PascalCase). Change the look in the template, not per screen.
- Game popups are plain prefabs (no builder); new text/buttons in them are template instances too.
- Localization: first launch is always **English** (`LocalizeService.Init`, no system-language detection); the player switches in Setting > Language. Keys live in `Assets/Resources/Localization.txt` (English) + `Localization-<Language>.txt` (`key,value`, no commas in values) — add a new key to **all 15 files**, or other languages show the raw key.
- Examples: `Assets/Resources/UI/Popups/LoseBox|ReviveBox|WinBox.prefab` (classes `SpongeLoseBox`, `SpongeReviveBox`, `SpongeWinBox`).

## 2. In-game HUD — feed `GameScene`, do not replace it

`GamePlayController.Instance.gameScene` (a `GameScene : BaseScene`) owns the level text, timer, goal slots, pause button and item bar.

In this game the HUD is `SpongeGameScene : GameScene`, a UI prefab at `Assets/02_Gameplay/Res/Prefabs/UI/GameScene.prefab` (level text, Moves box, level progress bar, Undo/Replay, cheat LV). Edit the prefab itself: it is the source of truth, and `LevelSceneBuilder` only instantiates it and sets the canvas camera, which is a scene reference. Gameplay feeds it with `SetMoves(left)` and `SetProgress(0..1, instant)`. `SpongeGamePlayController.Update` pushes `LevelManager.Progress` every frame, and the bar eases toward the new value on its own. The bar sits in the groove on the front of the grinder (3D, bottom of the screen). The grinder reports that groove with `SpongeGrinder.TryGetTrack`, and every frame `SpongeGameScene.LateUpdate` projects it to canvas space and places/sizes `progressGroup` on it, so it fits any aspect ratio. Without a grinder, the bar stays where the prefab puts it (bottom-centre). The grinder's own world-space bar (`showProgress`) is off.

```csharp
var hud = GamePlayController.Instance.gameScene;
hud.Init();                                     // once per scene (level text, pause, listeners)
hud.ResetState();                               // before a (re)start
// goals: id = any stable int per goal (e.g. index in LevelData.goals)
hud.SpawnRequirement(id, food.icon, required);  // one slot per goal
StartCoroutine(hud.ShowRequirement());          // slides slots in once state == Playing
hud.GetRequirementUI(id).AddRequire(id, remaining);    // number bump when a goal ticks down
hud.GetRequirementUI(id).CompleteRequireTicked(id);    // show the tick when it hits 0
hud.GetRequirementUI(id).CompleteRequire(id); hud.ReSortRequirement(); // fly the slot out and close the gap
// timer
hud.ShowTimePlayGame(timeLeft);                 // every frame (formats mm:ss)
hud.ActiveWarningTime();                        // once at the warning threshold (red blink)
```

- `GamePlayController` subclasses (here `FishGamePlayController`) override the bridge methods (`InitLevel`, `OnWinLevel`, `OnLoseLevel`, `AddTimePlayLevel`, `PauseLevel`, `ReviveLevel`, `OnReplayLevel`) — Base popups call these.
- `state` must be `StateGame.Playing` while playing: `PasueBox`, `ShowRequirement`, items and challenges check it.
- Boosters are Base **items**: create them with **Tools > Base Project > Item > Item Manager**, write the effect in `ActiveItemHandle()`; `GameScene.SpawnItemsUI` builds the buttons; `BuyItemBox.Setup().Show(giftType)` is the "+" buy popup.

## 3. Ready-made popups

Only these prefabs remain in `Assets/Resources/UI/Popups/` — the game runs `LoadingScene_Main` → `GamePlay` only (no Home scene in the build), so every popup reachable only from Home, minigames or challenges was deleted. Their Base classes still compile but `Setup()` would log "Không tìm thấy" and return null: do not call them; build a game-side box instead.

| Popup prefab | Class / open | Calls back into gameplay |
|---|---|---|
| `WinBox` | `SpongeWinBox.Setup().Show(level, coin, chestFrom, chestTo, chestMax)` | Continue / x2 → next level (`OnSuggetEndLevel`) |
| `ReviveBox` | `SpongeReviveBox.Setup().Show(bands, price, progress, onRevive, onGiveUp)` — opened by `SpongeGamePlayController` when the player runs out of bands (`reviveBands`, `reviveCoinPrice`, `maxRevives` on the controller) | `onRevive` → `LevelManager.Revive(bands)`; `onGiveUp` → `OnLoseLevel()` |
| `LoseBox` | `SpongeLoseBox.Setup().Show()` | Try Again → reload `GamePlay`; Home → `GameFlow.ResolveScene(HOME_SCENE)` (interstitial per segment config) |
| `PasueBox` (+ `SettingBox`, `QuitLevelBox`, `LanguageBox`, `TrackingBox`, `RateGameBox`) | `PasueBox.Setup().Show()` from the HUD pause button | `PauseLevel(bool)` |
| `ShopBox` | `EventName.OPEN_SHOP` (CurrencyBar plus, revive without enough coins) | — |
| `ConfirmBox`, `WaitingBox`(+`WaitingBoxSmall`), `RewardIAPBox` | ads / IAP / login code | — |

Game popup prefabs are named **without** the `Sponge` prefix; the classes keep it (`SpongeArt` namespace, so they never clash with Base `WinBox`/`LoseBox`/`ReviveBox`).

**Coupling warning (Base `WinBox` class, not used here):** `WinBox.Show` reads `GamePlayController.Instance.iqScorePassController`, `challengeGameplayController.scoreItems` and `eventSaleController.scoreItems`. Those controllers must exist in the GamePlay scene (they do in `GamePlay_Main`), or guard / subclass the box. Prefer a thin subclass (`FishWinBox : WinBox`) over editing Base popups when the game needs different content.

## 4. Coins, icons, text flying into the HUD

```csharp
var fx = GameController.Instance.moneyEffectController;
fx.SpawnEffect_GoDestination(worldOrUiPos, GiftType.Coin, amount, onArrive, coinTopUiPos);
fx.SpawnEffectText_FlyUp(pos, "+5", Color.white);
```
Grant the currency first (`GameController.Instance.dataContain.giftDatabase.Claim(GiftType.Coin, n)`), the effect is visual only.

## 5. Text, sound, layout

- Never hard-code player-facing text: `Localization.Get("s_key")` or put `UILocalize` (key) on the Text. Add keys to `Assets/Resources/Localization.txt` (and the per-language files).
- UI sounds: `SoundManager.PlayUI(SoundId.UIButton…)`; buttons get `UIButtonSound`.
- Screens with notches: put `SafeArea` on the root panel under the Canvas.

## 6. Placeholder art → real art

Placeholder UI sprites (ripped Ant Swarm UI in `Assets/02_Gameplay/Res/Textures/UI/`, listed file by file in `Docs/ripped-assets.md` and in the "Ripped assets" block of `.gitignore`) are referenced by GUID. The artist **overwrites the PNG content in place and keeps the `.meta`** → every prefab picks up the new art. Then delete that file's two lines from the "Ripped assets" block of `.gitignore` and commit it. Never commit a file that is still listed there.

## Red flags

| Thought | Do instead |
|---|---|
| "I'll make a quick Canvas with my own Text for the timer" | `GameScene.ShowTimePlayGame` |
| "I'll write a PopupManager" | `BaseBox` + `BoxFactory` |
| "Edit WinBox to remove BirdSort stuff" | subclass it, or guard nulls in a Fish-specific box |
| "Load the popup with Instantiate(Resources.Load…)" | `BoxFactory.Get<T>(PATH_RESOURCE)` (keeps one instance + stack) |
| "string literal for a button label" | Localization key |
| "I'll add a Text / Button component to a new GameObject" | Instance of `Templates/Text` / `Button` / `ButtonBlue` / `ButtonYellow` (§1b) |
| "I'll rebuild the coin bar from the PSD layers" | Instance of `Templates/CurrencyBar` |
