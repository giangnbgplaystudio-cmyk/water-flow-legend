---
name: use-progress-thread
description: Run timed/repeating gameplay logic (countdowns, cooldowns, progress bars, periodic ticks) in this Unity project via the ProgressThread fluent API instead of MonoBehaviour.Update timers or coroutines. Use whenever you need "after N seconds do X", "every N seconds do X", or drive a progress/slider over time. Always Dispose the thread when the owning object is disabled/destroyed.
---

# Using ProgressThread

For any time-based logic — a one-shot delay, a repeating tick, a progress/slider that fills
over time — use the **ProgressThread** fluent API (`Assets/_Project/Game/Core/Modules/Threads/ProgressThread/`)
instead of hand-rolling `Time.deltaTime` accumulators in `Update` or spinning coroutines.

The fluent methods are extension methods in **`ThreadService`** (namespace `Game.Runtime`) — add
`using Game.Runtime;` to the file, otherwise `Timer`/`Interval`/`Subscribe`/`Start`/`Stop`/`Dispose`
won't resolve.

## Timer vs Interval — pick the right one

- **`Timer(seconds)`** — *hẹn giờ một lần*. Counts to `seconds` once, fires the `Subscribe` callback
  **exactly once**, then stops. Use for "after N seconds, do X".
- **`Interval(seconds)`** — *lặp lại*. Every `seconds` it fires the `Subscribe` callback and restarts —
  loops forever until you `Stop()`/`Dispose()` it. Use for "every N seconds, do X" and for driving a
  progress bar in discrete ticks.

There are `TimerInBattle` / `IntervalInBattle` variants that run on the **gameplay lifecycle**
(auto-cleared on scene change). Prefer those for logic that only lives inside the battle scene.

## Core rules

1. **Always assign the result back.** The extension methods dispose the old thread and return a new
   one — `_thread = _thread.Interval(...)...`. Never call them without reassigning.
2. **Always Dispose on disable/destroy.** Hold the thread in a field and dispose it in `OnDisable`
   *and* `OnDestroy`. Also chain `.AddTo(this)` so it self-disposes if the MonoBehaviour goes
   inactive. Leaking a thread = it keeps ticking after the object is gone.
3. `ThreadType.ChangeTimeScale` (default) respects `Time.timeScale` (pauses with the game);
   `IgnoreTimeScale` keeps running while paused.

## Fluent API

```csharp
using Game.Runtime;

// One-shot: after 5s call OnDone once (auto-stops). Optionally tick UI each frame.
_thread = _thread.Timer(5f, "countdown")
    .AddTo(this)
    .SubscribePerFrame(UpdateTimeText)   // every frame while running
    .Subscribe(OnDone)                   // once, when it reaches 5s
    .Start();

// Repeating: every 1s call OnTick, forever until stopped.
_thread = _thread.Interval(1f, "spawn")
    .AddTo(this)
    .Subscribe(OnTick)
    .Start();
```

Useful members: `CooldownCurrent.Value` / `CooldownMax.Value` (elapsed / total, `ObservableFloat`),
`GetTimeRemaining()`, `IsRunning()`, `Restart()`, `Stop()`, `Dispose()`.

## Progress bar over a duration — use Timer + SubscribePerFrame (smooth)

A bar that fills continuously over a known duration is a **one-shot countdown** whose progress you
read every frame — so use **`Timer(duration)` + `SubscribePerFrame`**, NOT `Interval`. `Interval`
fires at most once per frame and restarts each tick, so it produces a stepped/chunky bar. Read the
ratio `CooldownCurrent / CooldownMax` each frame for a framerate-smooth fill:

```csharp
public void PlayProgress(float duration, int tickCount)
{
    _tickCount = tickCount;            // <= 0 => fully smooth; > 0 => quantize to N steps
    DisposeThread();
    slider.minValue = 0f; slider.maxValue = 1f; slider.value = 0f;

    _thread = _thread.Timer(duration, "progress")
        .AddTo(this)
        .SubscribePerFrame(OnFrame)   // every frame -> smooth
        .Subscribe(OnDone)            // once, at 100%
        .Start();
}

private void OnFrame()
{
    if (_thread == null) return;
    float max = _thread.CooldownMax.Value;
    float p = max > 0f ? Mathf.Clamp01(_thread.CooldownCurrent.Value / max) : 0f;
    slider.value = _tickCount > 0 ? Mathf.Round(p * _tickCount) / _tickCount : p;
}

private void OnDone()     => slider.value = 1f;
private void OnDisable()  => DisposeThread();
private void OnDestroy()  => DisposeThread();
private void DisposeThread()
{
    if (_thread != null) { _thread.Dispose(); _thread = null; }
}
```

> Use `Interval` only for genuinely repeating discrete events ("spawn every 2s"), not for a smooth
> bar. `Interval` is capped at one fire per frame, so it can't be smoother than per-frame anyway.

The same shape drives a **radial/circular** progress just as well — the only change is the widget you
write to: an `Image` with `type = Filled` and `fillMethod = Radial360`, where `image.fillAmount = p`
replaces `slider.value = p`. Nothing about the thread changes.

## Dispose / loop gotchas

- **Dispose-from-inside-callback:** `Subscribe` wraps your callback as `Stop()` then your code; an
  `Interval` then `Restart()`s. To end an `Interval` loop from inside the tick, set
  `CallBackForLoop = null` (cancels the restart) and `Stop()` — do **not** `Dispose()` mid-callback,
  the pending `Restart()` would hit a disposed thread.
- A one-shot `Timer` auto-stops at the end, so no loop-cancel dance is needed.

## Real references

- One-shot: [PopupPolicy.cs](Assets/_Project/Game/Core/Launcher/Loading/PopupPolicy.cs) — `Timer(5).SubscribePerFrame(...).Subscribe(...).Start()`.
- Radial progress, one run per dish: [KitchenCookWidget.cs](Assets/_Project/Game/Gameplay/Utils%26Manager/Restaurant/KitchenCookWidget.cs) — `Timer(dishDuration)` + `SubscribePerFrame` driving `Image.fillAmount` on a Radial360 ring; the caller restarts it for each new dish.
