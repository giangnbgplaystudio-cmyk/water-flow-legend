---
name: use-event-manager
description: Emit and listen to cross-system events in this Unity project via TigerForge EventManager. Use whenever wiring an event between systems/screens/features (emit, listen, pass payload data), adding a new event-name constant, choosing where an event constant lives, or debugging an event that never fires or whose listener receives null data. Covers the
---

# TigerForge EventManager

Cross-system communication goes through `TigerForge.EventManager`
([Assets/_Project/3rdParty/TigerForge/EasyEventManager/EasyEventManager.cs](Assets/_Project/3rdParty/TigerForge/EasyEventManager/EasyEventManager.cs)).
Events are identified by string constants — never raw string literals at call sites.

## Where event-name constants live (this repo's convention)

Two patterns, both files named `{Area}EventName.cs`:

- **System / core / gameplay events** → extend the shared partial class:
  ```csharp
  // e.g. Game/Systems/SystemEventName.cs, Game/Area/AreaEventName.cs
  public partial class EventName
  {
      public const string LoadScene = "LoadScene";
  }
  ```
  Usage: `EventName.LoadScene`. Existing parts: `SystemEventName`, `ScreenEventName`,
  `ResourceEventName`, `AdsEventName`, `LocalizeEventName`, `AreaEventName`, `GamegplayEventName`, `SplashEventName`.
- **Feature-local events** → a standalone static class inside the feature:
  ```csharp
  // e.g. Features/Quest/Scripts/Controller/QuestEventName.cs
  public static class QuestEventName
  {
      public const string QuestUpdated = "QuestUpdated";
  }
  ```
  Usage: `QuestEventName.QuestUpdated`. Pick this for events only that feature and its
  listeners care about.

All members are `public const string`. **Payload DTO classes** (e.g. `MergeItemMergedData`)
belong in the feature's `Scripts/Data/` folder per project convention — not inline next to the
event names.

## Listen / stop — always paired

```csharp
private void OnEnable()  => EventManager.StartListening(QuestEventName.QuestUpdated, Refresh);
private void OnDisable() => EventManager.StopListening(QuestEventName.QuestUpdated, Refresh);
```

In screen controllers, `WillShow`/`WillHide` work too — the rule is: whatever registers must
symmetrically unregister, or you leak listeners on destroyed objects.

## Emit

```csharp
EventManager.EmitEvent(EventName.LoadScene);            // simple trigger
EventManager.EmitEvent(EventName.LoadScene, 0.5f);      // delayed (seconds)
```

### ⚠️ THE TRAP — passing payload data

`EmitEvent` has an `(string eventName, object sender)` overload. Passing your payload as the
second argument compiles fine, fires the event, and the listener's `GetData` returns **null** —
the object went into *sender*, not *data*. **This silently killed three features in this repo
before it was caught.**

```csharp
EventManager.EmitEvent(QuestEventName.QuestUpdated, payload);        // ❌ payload LOST (it's the sender)
EventManager.EmitEventData(QuestEventName.QuestUpdated, payload);    // ✅ payload delivered
EventManager.EmitEventData(QuestEventName.QuestUpdated, payload, 0.5f); // ✅ with delay
```

Rule: **the moment an event carries data, the word at the call site must be `EmitEventData`**
(or `EmitEventDataGroup`). Reserve `EmitEvent` for parameterless triggers.

## Read payload in the listener

```csharp
int category   = EventManager.GetInt(QuestEventName.QuestUpdated);       // default 0
MyData payload = EventManager.GetData<MyData>(QuestEventName.QuestUpdated); // default null
```

Available: `GetData`, `GetData<T>`, `GetInt`, `GetFloat`, `GetBool`, `GetString`,
`GetVector2`, `GetGameObject`, `GetSender`. All return a safe default when nothing was set.

### Multiple values — DataGroup

```csharp
EventManager.EmitEventDataGroup("MyEvent", value1, value2, value3);

var data = EventManager.GetDataGroup("MyEvent");
int a    = data[0].ToInt();
string b = data[1].ToString();
MyClass c = data[2].ToData<MyClass>();
```

Prefer a small DTO class + `EmitEventData` over a DataGroup when the values travel together —
typed, greppable, and the DTO lives in `Scripts/Data/`.

## Batch listening — EventsGroup

```csharp
private readonly EventsGroup _events = new EventsGroup();

private void OnEnable()
{
    _events.Add(QuestEventName.QuestUpdated, OnQuestUpdated);
    _events.Add(EventName.AreaUnlocked, OnAreaUnlocked);
    _events.StartListening();
}
private void OnDisable() => _events.StopListening();
```

## Utilities

```csharp
EventManager.EventExists("MyEvent");     // any listener registered?
EventManager.PauseListening("MyEvent");  // mute without unregistering
EventManager.RestartListening("MyEvent");
EventManager.Dispose("MyEvent");         // clear stored data (listeners stay)
```

## Pitfalls checklist

- ⚠️ `EmitEvent(name, payload)` = payload lost — use `EmitEventData` (see trap above).
- **Emitting before any listener registered** does nothing for triggers — no queueing. If a
  feature "never reacts", check registration order first (e.g. listener in a scene that isn't
  loaded yet).
- **An event constant nobody emits** is dead: listeners sit silent with no error
  (this repo shipped `AreaUnlocked` with listeners but no emitter — 27 quests stuck).
  When adding a listener for an existing constant, grep for at least one `Emit` of it.
- **No event loops** — event A's handler emitting B whose handler re-emits A hangs the game.
- New constants go in the right home (partial `EventName` vs `{Feature}EventName`) — never
  inline `"someString"` at the call site.
