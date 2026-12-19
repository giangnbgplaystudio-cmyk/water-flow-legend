---
name: use-coinfly
description: Play the flying-coins-to-HUD effect in this Unity project via the <RootNamespace>.CoinFly static facade — coins fly from a source to a currency's MoneyBarView and the bar's number ticks up as they land. Use whenever a reward/purchase/payout should animate into the money bar (bill payout, cashier pay, quest reward, energy refill, shop grant, pickup-to-HUD). Add the real currency FIRST; CoinFly is visual only.
---

# Using CoinFly

Any time a currency amount should visually **fly into the on-screen money bar** and make the
number count up, use the **`<RootNamespace>.CoinFly`** static facade
(`Assets/_Project/Game/Core/CoinFly/`) — do NOT hand-roll DOTween coins or bump the number yourself.

Add `using <RootNamespace>.CoinFly;` to the file. `<RootNamespace>` is the project's own root namespace —
check the actual one first (grep for `class CoinFly` and read its `namespace` line).

## The one rule: add the currency FIRST, CoinFly is visual only

CoinFly does **not** grant currency. It reads the target `MoneyBarView.Resource.number` as the
*final* value, computes `before = final - amount`, resets the bar to `before`, then reveals up to
`final` one step per coin. So the flow is always:

```csharp
MoneyService.Add(MoneyTypes.Gem, amount);            // 1) grant real currency (fires UpdateResource → bar = final)
CoinFly.PlayToWalletFromCenter((int)MoneyTypes.Gem, amount);  // 2) visual: reset to before, count up to final
```

If you call CoinFly without adding first, `before = 0 - amount` and the reveal is wrong.

## Pick the entry point

```csharp
// Most common — coins spawn at SCREEN CENTER, fly to the money bar of that currency.
CoinFly.PlayToWalletFromCenter((int)MoneyTypes.Cash, total);

// From a world/UI position (e.g. the cell/unit that produced the reward).
CoinFly.PlayToWallet(worldPos,  (int)MoneyTypes.Coin, amount);   // Vector3 origin
CoinFly.PlayToWallet(originTransform, (int)MoneyTypes.Coin, amount);   // Transform origin

// All of the above take an optional Action onComplete (fires when the last coin lands).
CoinFly.PlayToWalletFromCenter((int)MoneyTypes.Gem, amount, onComplete: () => DoNext());
```

`currencyId` is always `(int)MoneyTypes.X`. The target bar is found by
`FindObjectsByType<MoneyBarView>` matching `MoneyBarView.currencyId` — **inactive bars are skipped**,
so only the currently visible bar of that currency receives the effect (safe when a currency has
more than one bar prefab in the scene, only one active).

## Flying to something that is NOT a money bar (named CoinFlyTarget)

For a non-currency destination (a HUD button, a slot…), put a `CoinFlyTarget` component on the
destination in its screen prefab and give it an id, then use the generic `CoinFly.Play` with
`countOverride = 1` and your own sprite. Reference implementation:
`MergeDropPickup.TryFlyToMergeButton` — dropped merge ingredients fly to the home Merge button
(`CoinFlyTarget` id `merge_button` on `button_merge` in screen_home):

```csharp
if (!CoinFlyTarget.TryGet("merge_button", out var target)) return false;   // fall back to a local anim
var cfg = (CoinFlySettings.Instance.Config ?? new CoinFlyConfig()).Clone();
cfg.spawnScatter = 0f; cfg.burstOutDuration = 0f;                          // single icon → no burst phase
CoinFly.Play(new CoinFlyRequest {
    from = Camera.main.WorldToScreenPoint(worldPos),   // WORLD origin must be converted to screen point
    to = target.position,                              // latch once — don't pass toTransform (bar may slide)
    prefab = CoinFlySettings.Instance.CoinPrefab,
    parent = target.GetComponentInParent<Canvas>().transform,
    spriteOverride = mySprite, countOverride = 1, config = cfg,
});
```

Always keep a visible fallback when the target is missing — a collect that shows nothing reads as
"the tap did nothing".

## What the bar does during the burst

The reveal drives `MoneyBarView.BeginReveal / SetDisplayed / EndReveal`, each calling the bar's
`UpdateNumber()` → `FormatValue(shown)`. Coins fly into the bar's **icon** (`bar.icon`), not the
whole bar. Nothing else to wire — just make sure a `MoneyBarView` with the right `currencyId` is
active in the scene.

## Customizing how a bar shows its number (FormatValue)

`MoneyBarView.FormatValue(long shown)` is `protected virtual` (default `Utils.FormatNumber`).
Subclass to change the display without touching the reveal logic — it stays correct during CoinFly
too. Example: the merge energy bar shows `cur/max`:

```csharp
// EnergyMoneyBarView.cs  (namespace Game.Runtime)
public class EnergyMoneyBarView : MoneyBarView
{
    protected override string FormatValue(long shown) => shown + "/" + MergeService.EnergyMax;
}
```

Swap the component on the bar prefab from `MoneyBarView` to the subclass (it's still a
`MoneyBarView`, so CoinFly finds it). Prefer **capture fields → DestroyImmediate old → AddComponent
subclass → restore icon/value/currencyId/frame/isEnableFrame**; changing `m_Script` via
SerializedObject on a prefab asset does **not** persist reliably here.

## Setup / gotchas

- Requires a `CoinFlySettings` asset (with a coin prefab) in a `Resources` folder, and a
  `CoinFlyRunner` singleton (auto). Missing settings → CoinFly logs a warning, calls `onComplete`,
  and no-ops (safe).
- **Flying icon auto-matches the currency.** `PlayToWallet*` sets `CoinFlyRequest.spriteOverride` to
  the target bar's `icon.sprite`, so energy flies the energy icon, gem flies gem, etc. — no caller
  work. (One shared coin prefab; the sprite is swapped per burst, and reset to the prefab default
  when no override.) For the generic `CoinFly.Play(...)` path, pass `spriteOverride` yourself if you
  want a specific sprite.
- Returns a `CoinFlyHandle` (`Total`/`Arrived`/`IsDone`/`Completed` event) if you need to track the
  burst; usually you can ignore it or use the `onComplete` callback.
- Advanced: `CoinFly.Play(from, to, prefab, parent, config, onComplete)` and
  `CoinFly.PlayTo("wallet", from, prefab, parent, ...)` (named `CoinFlyTarget`) for non-money-bar
  targets. The `PlayToWallet*` helpers are the game-specific convenience layer over these.

## Real references

- Center burst: [ScreenBillPopup.cs](Assets/_Project/Features/BillPopup/Scripts/Controller/ScreenBillPopup.cs), [CashierCollectPaymentState.cs](Assets/_Project/Game/Gameplay/Unit/Cashier/States/CashierCollectPaymentState.cs) — `PlayToWalletFromCenter((int)MoneyTypes.Cash, total)`.
- From a cell world pos: [CurrencyRewardMechanic.cs](Assets/_Project/Features/Merge/Scripts/Controller/Mechanics/CurrencyRewardMechanic.cs) — `PlayToWallet(GetCellWorldPos(i), (int)type, amount)`.
- Purchase refill + custom bar: [ScreenMergeEnergy.cs](Assets/_Project/Features/Merge/Scripts/Controller/ScreenMergeEnergy.cs) (add energy then `PlayToWalletFromCenter((int)MoneyTypes.Energy, amount)`) + [EnergyMoneyBarView.cs](Assets/_Project/Features/Merge/Scripts/Controller/EnergyMoneyBarView.cs).
- Facade/impl: [CoinFly.cs](Assets/_Project/Game/Core/CoinFly/CoinFly.cs), [CoinFlyWallet.cs](Assets/_Project/Game/Core/CoinFly/CoinFlyWallet.cs).
