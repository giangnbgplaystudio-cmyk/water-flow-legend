---
name: use-path-resource
description: Centralize Resources/asset path strings in this Unity project. Use whenever you create, hardcode, or reference a path string used to load an asset (ResLoader/Resources.Load/Addressables key, prefab path, icon path, config path). All such paths must be declared as constants in PathResourceUtils and referenced from there — never inlined at the call site.
---

# Using Path Resource Constants

All asset/resource path strings must live as constants in **`PathResourceUtils`**
([Assets/_Project/Game/Core/Utils/PathResourceUtils.cs](Assets/_Project/Game/Core/Utils/PathResourceUtils.cs)).
Never declare a path string (a `const`/inline literal used to load an asset) inside a service,
controller, or manager. Declare it once in `PathResourceUtils`, then reference it at every call site.

`PathResourceUtils` is in the **global namespace** — callable from anywhere, no `using` needed.

## When this applies

- Any string passed to `ResLoader.LoadAsync` / `Resources.Load` / an Addressables key.
- Prefab paths, icon paths, config collection paths, etc.
- Both plain paths and `string.Format` templates with `{0}`, `{1}` placeholders.

If you catch yourself writing a path literal next to a load call, stop and move it to `PathResourceUtils`.

## Naming convention

Match the existing fields: `camelCase`, grouped by a `// Category` comment.
Prefix path templates with `path` (e.g. `pathDishIcon`, `pathAreaPrefab`); icon lookups use `icon*`.
For `string.Format` templates, document the placeholders in the comment.

```csharp
public class PathResourceUtils
{
    // Dish - format: {0} = dishId
    public const string pathDishIcon = "Icons/Dish/dish_{0}";

    // Area - format: {0} = AreaType, {1} = Level
    public const string pathAreaPrefab = "Prefabs/World/{0}/{1}/{2}_lv_{3}";
}
```

## Call site

```csharp
// GOOD — reference the constant, format placeholders at the call site
string path = string.Format(PathResourceUtils.pathDishIcon, dishId);
return await ResLoader.LoadAsync<Sprite>(path, ct);

// BAD — never declare a path literal in a service/controller
private const string DishIconPathFormat = "Icons/Dish/dish_{0}";   // ❌ move to PathResourceUtils
```

## Steps when adding a new path

1. Add a `public const string` to `PathResourceUtils` under the right `// Category` group, with a
   comment documenting any `{0}`/`{1}` placeholders.
2. Replace every inline literal with `PathResourceUtils.<name>` (use `string.Format` when templated).
3. Remove any now-dead local path constants from the service/controller.
