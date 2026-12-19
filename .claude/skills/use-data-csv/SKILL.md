---
name: use-data-csv
description: Add or edit CSV-backed config data (ScriptableObject collections) in this Unity project. Use whenever you create a balance/config table, add a data CSV, define a *Collection/*Model pair, or touch the CSV→SO import pipeline. Each feature's CSV lives inside that feature's own Csv/ folder and auto-imports into a generated .asset.
---

# CSV-backed config data

Config/balance data is authored as **CSV** and auto-converted to a **ScriptableObject** on import
by `BasePostProcessor` ([Assets/_Project/Game/Core/Modules/CsvReader/BasePostProcessor.cs](Assets/_Project/Game/Core/Modules/CsvReader/BasePostProcessor.cs)).
You never create the `.asset` by hand — edit the CSV, let Unity import.

## Per-feature folder convention (IMPORTANT)

Each feature/system owns its data. The CSV lives in a **`Csv/` folder that is a sibling of
`Scripts/`, `Resources/`, `Visuals/`** inside the owner folder:

```
Features/Staff/
├── Csv/                         # ← author CSV here
│   ├── StaffInfo.csv
│   └── StaffUpgrade.csv
├── Resources/Collection/Staff/  # ← .asset auto-generated here (do not hand-edit)
│   ├── StaffInfo.asset
│   └── StaffUpgrade.asset
├── Scripts/
└── Visuals/
```

The owner can be a Feature (`Features/Staff/`) **or** a Game system (`Game/Area/`, `Game/Gameplay/GeneralConfig/`).
The rule, applied by the postprocessor:

```
{Owner}/Csv/{Name}.csv   →   {Owner}/Resources/Collection/{OwnerFolderName}/{Name}.asset
```

…so the runtime **load path is `Collection/{OwnerFolderName}/{Name}`**. `{OwnerFolderName}` is the
folder directly containing `Csv/` (e.g. `Staff`, `Cashier`, `Area`, `GeneralConfig`).

## Naming (drives everything by reflection)

For a CSV named `Foo.csv` you must have, in the global namespace:

- `public class FooCollection : ScriptableObject { public FooModel[] dataGroups; }`
- `[Serializable] public class FooModel { ... }`  (one public field per CSV column)

Both classes live in the feature's `Scripts/Data/` folder. The `Collection` and `Model` suffixes are
mandatory — `BasePostProcessor` resolves `Type.GetType("Foo" + "Collection")` / `"Foo" + "Model"`.
Because it uses **unqualified** `Type.GetType`, both classes MUST be in the **global namespace**
(no `namespace {...}` wrapper) — a namespaced Collection/Model silently fails to resolve → no `.asset`.

### Single-row config → singular `dataGroup` (NOT an array)

`CsvReader.CreateArray` returns a **single object when there is exactly 1 data row**, and an **array
when there are ≥2**. So the collection field type must match the row count:

- **Multi-row** table (staff list, tiers…) → `public FooModel[] dataGroups;`
- **Single-row** config (one settings row, one pack…) → `public FooModel dataGroup;` (singular, no `[]`)

`BasePostProcessor` assigns to whichever field's type matches `FooModel` **or** `FooModel[]`. Getting
this wrong is the #1 gotcha: a 1-row CSV into a `dataGroups[]` field throws
("Chỉ có một phần tử…") and leaves it empty; padding with a blank 2nd row is WRONG — use singular
`dataGroup`. See `MergeConfigCollection` (singular). Access it as `DataManager.Foo.dataGroup`.

### Model inheritance

A `{Name}Model` MAY inherit a shared base (e.g. `class StarterPackModel : PackTemplateModel {}`).
`CsvReader` binds via `type.GetFields(Public|Instance)` which **includes inherited public fields**, so
CSV columns map onto the base's fields too — the subclass can be empty or add feature-specific fields.
(The base — e.g. `PackTemplateModel` — must also be global namespace.)

## Access at runtime

`CsvAssetDir` ([Assets/_Project/Core/Modules/CsvReader/CsvAssetDir.cs](Assets/_Project/Core/Modules/CsvReader/CsvAssetDir.cs))
is **auto-generated** on every CSV import (by `AssetPathGenerate`) — never hand-maintain it; it maps each
collection name to its load path. Read data through `DataManager`:

```csharp
// DataManager.cs (partial) — add one property per collection
public static FooCollection Foo => Get<FooCollection>();
```

`DataManager.Get<T>()` looks up `CsvAssetDir.{T-without-Collection}` and loads via `ResLoader`.

## CSV format rules (the parser is custom — read these)

`CsvReader.Deserialize` ([…/CsvReader/CsvReader.cs](Assets/_Project/Game/Core/Modules/CsvReader/CsvReader.cs)):

- **Header row** = column names, must be **lowercase snake_case**; mapped to model fields by collapsing
  `snake_case → camelCase` (`upgrade_cost_number` → `upgradeCostNumber`). Order-independent.
- **Enums** are parsed **by name** (`stat_type` cell = `MoveSpeed`; `location` = `Lobby`).
- **Array fields in one cell** (`int[]`, `string[]`, enum arrays): elements separated by `,` or `|`
  (`~` also splits). It first tries `,`; if that yields ≤1 element it retries with `|` — so inside a
  quoted cell either works. Elements are converted per-type (`Convert.ChangeType` / enum by name).
- **Arrays / nested rows**: a parent row carries the top-level fields; following rows with the parent's
  key column **left blank** become array elements (see `StaffUpgrade.csv`: one `id`, many `level` rows).
- **Nested object pitfall**: a nested object field (e.g. a `Resource`) is flattened by the sub-object's
  **raw field names** (`type`, `id`, `number`) — NOT a `cost_` prefix — and `Resource.id` then collides
  with the model's own `id` column. **Do not put a `Resource` field next to an `id`.** Instead store
  primitive columns (`hire_type/hire_id/hire_number`) + expose a `Resource` property
  (`public Resource HirePrice => new Resource(hireType, hireId, hireNumber);`). See `StaffInfoModel`,
  `UnitLevelConfig`. (`AreaConfigModel` can use raw `type,id,number` only because it has no top-level `id`.)
- Avoid `/` in any cell — `ParseCsv` drops rows containing `/`.
- `ICsvCustomData` collections (e.g. `LanguageData`) implement custom `ImportData(string)` instead.

### Array of complex objects (e.g. `Resource[]` rewards) in CSV

Works via the nested-rows mechanism: **column 0 is the parent key** (non-empty starts a new record,
blank continues the current record's array). The element's own fields become columns; the parser reads
each element from consecutive rows. So one parent record spans multiple rows:

```
product_id,price,sale,type,id,number          ← col0 (product_id) = parent key; type/id/number = Resource
com.company.game.starter_pack,USD1.99,0,1,1,300000   ← parent + reward[0]  (Cash 300000)
,,,1,2,80                                            ← blank parent cols → reward[1] (Gem 80)
```
maps to `PackTemplateModel { Resource[] rewards; float sale; string productId; string price; }` with
`rewards=[{1,1,300000},{1,2,80}]`. Because it's 1 pack → 1 record → singular `dataGroup`.

⚠️ **The parent model must NOT declare fields named the same as the element's** (`Resource` uses
`type/id/number` → the model may not have `id`/`type`/`number`; CsvReader maps columns by name
**globally**, so they'd collide). Put the array first / use distinct parent column names.
When you only need ONE Resource (not an array), prefer the primitive-columns + `Resource` property
trick instead (e.g. `GrowthFund.csv`: `free_type,free_id,free_number,paid_type,paid_id,paid_number`
→ `FreeReward`/`PaidReward` properties) — no collision, one row per record.

## Steps to add a new data table

1. Pick the owner folder (the Feature/system that uses it). Create `{Owner}/Csv/` if missing.
2. Write `{Owner}/Csv/{Name}.csv` with a lowercase snake_case header.
3. Add `{Name}Collection` (`ScriptableObject`) + `{Name}Model` in `{Owner}/Scripts/Data/`, **global
   namespace**. Field: `public {Name}Model[] dataGroups;` for a multi-row table, or
   `public {Name}Model dataGroup;` (singular) for a **1-row** config. Model may subclass a shared base.
4. Add `public static {Name}Collection {Name} => Get<{Name}Collection>();` to `DataManager`.
5. Let Unity import → `.asset` appears under `{Owner}/Resources/Collection/{Owner}/`, and `CsvAssetDir`
   regenerates. Read via `DataManager.{Name}`.

## Localization is separate

Localize CSVs are NOT in a `Csv/` folder — they live in `Resources/LocalizationData/{lang}/` and are
handled by a dedicated branch + the downloader. Use the `use-localize` skill for those.

Manual bulk reimport: `CsvImportManager.ImportAllData()` scans every `*/Csv/*.csv` project-wide.
