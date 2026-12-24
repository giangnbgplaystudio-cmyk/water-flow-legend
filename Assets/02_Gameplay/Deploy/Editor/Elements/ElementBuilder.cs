using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WaterFlow.EditorTools
{
    /// <summary>
    /// Dựng dữ liệu + prefab 2D cho các phần tử theo kiểu LẮP GHÉP:
    /// 1) part prefab dùng chung (Prefabs/&lt;Group&gt;/part_&lt;id&gt;.prefab, sprite trỏ trong Sprites/manifest.json, xem README.md ở đó);
    /// 2) element prefab = các instance part LỒNG (nested prefab, không unpack), đặt theo bảng bố cục ElementCatalog.
    /// Thay PNG của part, hoặc sửa part prefab, thì mọi element dùng part đó đổi theo.
    /// Chạy lại bao nhiêu lần cũng được: sửa tại chỗ, giữ GUID của part, element, definition (kể cả prefab 1-sprite cũ).
    /// </summary>
    public static class ElementBuilder
    {
        public const string SpriteRoot = GamePaths.Sprites;
        public const string ManifestPath = SpriteRoot + "/manifest.json";
        public const string PrefabRoot = GamePaths.Prefabs;
        public const string DataRoot = GamePaths.Data;
        public const string LiquidDataDir = DataRoot + "/Liquids";
        public const string ElementDataDir = DataRoot + "/Elements";
        public const string LiquidLibraryPath = DataRoot + "/LiquidLibrary.asset";
        public const string ElementLibraryPath = DataRoot + "/ElementLibrary.asset";
        public const string RotationRootName = "RotationRoot";
        public const string BaseGroup = "Base";
        private const string PlaceholderTag = "Placeholder:";
        /// <summary>Scale gốc của element ghép từ part (part PPU 140, ống 0.4 u -> element ~1.8x thẻ cũ).
        /// 0.55 đưa 1 thẻ về ~1.5 u như prefab 1-sprite cũ. Element fallback 1-sprite đã đúng cỡ -> scale 1.</summary>
        public const float ElementScale = 0.55f;

        // ---------- menu ----------
        [MenuItem("Water Flow/Build Elements (placeholder)")]
        public static void BuildMenu()
        {
            var log = new StringBuilder();
            // Không dùng StartAssetEditing: import settings phải xong trước khi load sprite / lồng prefab.
            Build(log);
            Debug.Log(log.ToString());
        }

        [MenuItem("Water Flow/Validate Elements")]
        public static void ValidateMenu()
        {
            var report = Validate(out int problems);
            if (problems == 0) Debug.Log(report);
            else Debug.LogWarning(report);
        }

        [MenuItem("Water Flow/Log Part Usage")]
        public static void PartUsageMenu()
        {
            var ctx = Prepare(new StringBuilder());
            var sb = new StringBuilder("[Elements] Part -> elements using it:\n");
            foreach (var kv in PartUsage(ctx))
                sb.AppendLine("  " + kv.Key + " (" + kv.Value.Count + "): " + string.Join(", ", kv.Value));
            Debug.Log(sb.ToString());
        }

        // ---------- context: manifest + catalog ----------
        private class Ctx
        {
            public Dictionary<string, object> manifest;
            public bool hasManifest;
            public List<ElementSpec> specs;
            public List<PartSpec> partList = new List<PartSpec>();
            public Dictionary<string, PartSpec> parts = new Dictionary<string, PartSpec>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, ElementLayout> layouts;
            public Dictionary<string, GameObject> partPrefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            public StringBuilder log;
        }

        private struct Resolved
        {
            public PartPlacement p;
            public Vector2 pos;
            public float rot;
        }

        private static Ctx Prepare(StringBuilder log)
        {
            var ctx = new Ctx { log = log };
            ctx.manifest = LoadManifest(log, out ctx.hasManifest);
            ctx.specs = MergeSpecs(ctx.manifest, log);

            foreach (var p in ElementCatalog.BuildParts()) AddPart(ctx, p);
            MergeManifestParts(ctx);

            ctx.layouts = ElementCatalog.BuildLayouts();
            foreach (var spec in ctx.specs)
            {
                if (ctx.layouts.TryGetValue(spec.id, out var layout))
                {
                    if (spec.fromManifest && !SameList(spec.states, layout.states))
                        log.AppendLine("  i " + spec.id + ": states from layout [" + string.Join(",", layout.states) +
                                       "], manifest had [" + string.Join(",", spec.states) + "]");
                    spec.states = new List<string>(layout.states);
                    continue;
                }
                // Fallback: mỗi state = 1 part 1 sprite (sprite state của element), vẫn là part prefab lồng.
                var b = new ElementCatalog.LB().States(spec.states.ToArray());
                foreach (var st in spec.states)
                {
                    var pid = ElementCatalog.SinglePartId(spec.id, st);
                    if (!ctx.parts.ContainsKey(pid))
                    {
                        spec.sprites.TryGetValue(st, out var sp);
                        AddPart(ctx, new PartSpec
                        {
                            id = pid, group = spec.id.StartsWith("customer") ? "Customers/Parts" : "Misc", sprite = sp ?? ConventionSpritePath(spec, st), ppu = Ppu(spec),
                            size = new Vector2(ElementCatalog.CardWorldSize, ElementCatalog.CardWorldSize),
                            shape = PlaceholderShape.Rect, placeholderColor = new Color(0.75f, 0.75f, 0.8f),
                            liquidTint = spec.perLiquid && !HasLiquidArt(spec, st), isSingleFallback = true,
                        });
                    }
                    b.G(st).Part(pid, 0, 0);
                }
                ctx.layouts[spec.id] = b.Build();
            }

            foreach (var l in ctx.layouts.Values) NameObjects(l.items);
            foreach (var p in ctx.partList) if (p.IsComposite) NameObjects(p.children);

            // Part được bố cục gọi tới mà chưa khai báo: tạo part placeholder để builder không bao giờ lỗi.
            var referenced = new List<PartPlacement>();
            foreach (var l in ctx.layouts.Values) referenced.AddRange(l.items);
            foreach (var p in ctx.partList.ToArray()) if (p.IsComposite) referenced.AddRange(p.children);
            foreach (var pl in referenced)
                if (!ctx.parts.ContainsKey(pl.part))
                {
                    log.AppendLine("  ! part '" + pl.part + "' used by a layout but not declared: placeholder part created (group Misc)");
                    AddPart(ctx, new PartSpec
                    {
                        id = pl.part, group = "Misc", sprite = SpriteRoot + "/" + ElementCatalog.PartSpriteRoot + "/Misc/" + pl.part + ".png",
                        size = new Vector2(0.5f, 0.5f), placeholderColor = Color.magenta,
                    });
                }
            return ctx;
        }

        private static void NameObjects(List<PartPlacement> items)
        {
            var used = new Dictionary<string, int>();
            foreach (var p in items)
            {
                var name = PartPrefabName(p.part);
                used.TryGetValue(p.group + "/" + name, out int n);
                used[p.group + "/" + name] = n + 1;
                p.objectName = n == 0 ? name : name + " (" + n + ")";
            }
        }

        private static void AddPart(Ctx ctx, PartSpec p)
        {
            if (ctx.parts.ContainsKey(p.id)) return;
            ctx.parts[p.id] = p;
            ctx.partList.Add(p);
        }

        private static bool SameList(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>manifest "parts": id, group, sprite, drawMode, pivot, tint, sizePx, anchors. Field thiếu giữ mặc định của catalog.</summary>
        private static void MergeManifestParts(Ctx ctx)
        {
            var list = MiniJson.GetList(ctx.manifest, "parts");
            if (list == null) return;
            var info = MiniJson.GetDict(ctx.manifest, "partsInfo");
            float ppu = (float)MiniJson.GetNumber(info, "ppu", 100);
            if (ppu <= 0) ppu = 100;
            foreach (var o in list)
            {
                var d = o as Dictionary<string, object>;
                var id = MiniJson.GetString(d, "id");
                if (string.IsNullOrEmpty(id)) { ctx.log.AppendLine("  ! manifest part without id skipped"); continue; }
                if (!ctx.parts.TryGetValue(id, out var p))
                {
                    p = new PartSpec { id = id, group = "Misc", placeholderColor = Color.magenta };
                    AddPart(ctx, p);
                }
                p.fromManifest = true;
                // PPU riêng từng part (art thật của designer: 140 = ống 56 px ~ 0.4 u); thiếu thì dùng partsInfo.ppu.
                float pppu = (float)MiniJson.GetNumber(d, "ppu", 0);
                p.ppu = pppu > 0 ? pppu : ppu;
                if (d != null && d.TryGetValue("borderPx", out var bo) && bo is List<object> bl && bl.Count == 4)
                    p.borderPx = new Vector4(Convert.ToSingle(bl[0]), Convert.ToSingle(bl[1]), Convert.ToSingle(bl[2]), Convert.ToSingle(bl[3]));
                var df = ResolvePath(MiniJson.GetString(d, "deriveFrom"));
                if (df != null) p.deriveFrom = df;
                int de = (int)MiniJson.GetNumber(d, "deriveErode", -1);
                if (de >= 0) p.deriveErode = de;
                int ord = (int)MiniJson.GetNumber(d, "order", -999);
                if (ord != -999) p.order = ord;
                var g = MiniJson.GetString(d, "group");
                if (!string.IsNullOrEmpty(g)) p.group = g;
                var sp = ResolvePath(MiniJson.GetString(d, "sprite"));
                p.sprite = sp ?? p.sprite ?? SpriteRoot + "/" + ElementCatalog.PartSpriteRoot + "/" + p.group + "/" + id + ".png";
                var dm = MiniJson.GetString(d, "drawMode");
                if (!string.IsNullOrEmpty(dm)) p.tiled = dm.Equals("tiled", StringComparison.OrdinalIgnoreCase) || dm.Equals("sliced", StringComparison.OrdinalIgnoreCase);
                var tint = MiniJson.GetString(d, "tint");
                if (!string.IsNullOrEmpty(tint)) p.liquidTint = tint.Equals("liquid", StringComparison.OrdinalIgnoreCase);
                if (d != null && d.TryGetValue("pivot", out var pv) && MiniJson.TryVec2(pv, out var pivot)) p.pivot = pivot;
                if (d != null && d.TryGetValue("sizePx", out var sz) && MiniJson.TryVec2(sz, out var px)) p.size = px / p.ppu;
                if (d != null && d.TryGetValue("anchors", out var an))
                {
                    if (an is Dictionary<string, object> ad)
                    {
                        foreach (var kv in ad) if (MiniJson.TryVec2(kv.Value, out var v)) p.anchors[kv.Key] = v;
                    }
                    else if (an is List<object> al)
                    {
                        foreach (var a in al)
                        {
                            var adict = a as Dictionary<string, object>;
                            var n = MiniJson.GetString(adict, "name") ?? MiniJson.GetString(adict, "id");
                            if (n == null) continue;
                            if (MiniJson.TryVec2(adict, out var v) ||
                                (adict.TryGetValue("pos", out var pp) && MiniJson.TryVec2(pp, out v)))
                                p.anchors[n] = v;
                        }
                    }
                }
            }
        }

        // ---------- build ----------
        public static void Build(StringBuilder log)
        {
            var ctx = Prepare(log);

            EnsureFolder(LiquidDataDir);
            EnsureFolder(ElementDataDir);

            // (a) liquids
            int liquidsCreated = 0, liquidIconCount = 0;
            var liquidLib = BuildLiquids(ctx, ref liquidsCreated, ref liquidIconCount);

            // (b) parts: lá trước, part ghép sau (part ghép chỉ lồng part đã dựng).
            int partsCreated = 0, partsUpdated = 0, placeholders = 0;
            foreach (var p in ctx.partList)
                if (!p.IsComposite) BuildLeafPart(ctx, p, ref partsCreated, ref partsUpdated, ref placeholders);
            foreach (var p in ctx.partList)
                if (p.IsComposite) BuildCompositePart(ctx, p, ref partsCreated, ref partsUpdated);

            // (c, d) elements + definitions
            int created = 0, prefabsCreated = 0, prefabsUpdated = 0;
            var elementLib = LoadOrCreate<ElementLibrary>(ElementLibraryPath, ref created);
            created = 0;
            var elementList = new List<ElementDefinition>();
            foreach (var spec in ctx.specs)
            {
                var defPath = ElementDataDir + "/element_" + spec.id + ".asset";
                var existingDef = AssetDatabase.LoadAssetAtPath<ElementDefinition>(defPath);
                // Giữ GUID: nếu definition đã trỏ tới prefab (kể cả prefab 1-sprite cũ) thì sửa đúng file đó.
                var prefabPath = existingDef != null && existingDef.prefab2D != null
                    ? AssetDatabase.GetAssetPath(existingDef.prefab2D) : PrefabPath(spec);
                bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null;
                var prefab = BuildElementPrefab(ctx, spec, liquidLib, prefabPath);
                if (prefab == null) continue;
                if (existed) prefabsUpdated++; else prefabsCreated++;

                var def = LoadOrCreate<ElementDefinition>(defPath, ref created);
                def.id = spec.id;
                def.displayName = spec.displayName;
                def.category = spec.category;
                def.rules = spec.rules;
                def.fromLevel = spec.fromLevel;
                def.states = spec.states.ToArray();
                def.rotations = spec.rotations ?? new int[0];
                def.perLiquid = spec.perLiquid;
                def.liquids = spec.liquids ?? new string[0];
                def.notes = spec.notes ?? "";
                def.prefab2D = prefab;
                // Icon cho palette: ảnh nguyên element (sprite state đầu) nếu có.
                def.icon = spec.states.Count > 0 && spec.sprites.TryGetValue(spec.states[0], out var ip) ? LoadSprite(ip, Ppu(spec)) : null;
                EditorUtility.SetDirty(def);
                elementList.Add(def);
            }
            foreach (var old in elementLib.elements)
                if (old != null && !elementList.Contains(old)) elementList.Add(old);
            elementLib.elements = elementList;
            EditorUtility.SetDirty(elementLib);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var head = new StringBuilder();
            head.AppendLine("[Elements] Build Elements done (nested part prefabs).");
            head.AppendLine(ctx.hasManifest
                ? "  manifest: " + ManifestPath + " (" + (MiniJson.GetList(ctx.manifest, "elements")?.Count ?? 0) + " elements, " +
                  (MiniJson.GetList(ctx.manifest, "parts")?.Count ?? 0) + " parts)"
                : "  manifest: NOT FOUND (" + ManifestPath + "), built from the default catalog only");
            head.AppendLine("  liquids: " + ElementCatalog.Liquids.Length + " (" + liquidsCreated + " new, " + liquidIconCount + " with icon)");
            head.AppendLine("  parts: " + ctx.partList.Count + " (" + partsCreated + " created, " + partsUpdated + " updated, " +
                            placeholders + " placeholder PNG generated)");
            head.AppendLine("  elements: " + elementList.Count + " in library, " + created + " new definitions");
            head.AppendLine("  element prefabs: " + prefabsCreated + " created, " + prefabsUpdated + " updated in place");
            log.Insert(0, head.ToString());
        }

        private static LiquidLibrary BuildLiquids(Ctx ctx, ref int liquidsCreated, ref int liquidIconCount)
        {
            int dummy = 0;
            var liquidLib = LoadOrCreate<LiquidLibrary>(LiquidLibraryPath, ref dummy);
            var icons = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            var ml = MiniJson.GetList(ctx.manifest, "liquids");
            if (ml != null)
                foreach (var o in ml)
                    if (o is Dictionary<string, object> d && !string.IsNullOrEmpty(MiniJson.GetString(d, "id")))
                        icons[MiniJson.GetString(d, "id")] = d;

            var liquidList = new List<LiquidDefinition>();
            foreach (var ls in ElementCatalog.Liquids)
            {
                var def = LoadOrCreate<LiquidDefinition>(LiquidDataDir + "/liquid_" + ls.id + ".asset", ref liquidsCreated);
                def.id = ls.id;
                def.displayName = ls.displayName;
                def.color = ElementCatalog.Hex(ls.core);
                def.colorDark = ElementCatalog.Hex(ls.border);
                icons.TryGetValue(ls.id, out var mi);
                def.icon = LoadSprite(ResolvePath(MiniJson.GetString(mi, "icon")) ?? (SpriteRoot + "/UI/Liquid/" + ls.id + "_icon.png"));
                def.label = LoadSprite(ResolvePath(MiniJson.GetString(mi, "label")) ?? (SpriteRoot + "/UI/Liquid/" + ls.id + "_label.png"));
                def.material = AssetDatabase.LoadAssetAtPath<Material>(SpriteRoot + "/Liquid/liquid.mat");
                if (def.icon != null) liquidIconCount++;
                EditorUtility.SetDirty(def);
                liquidList.Add(def);
            }
            foreach (var old in liquidLib.liquids)
                if (old != null && !liquidList.Contains(old)) liquidList.Add(old);
            liquidLib.liquids = liquidList;
            EditorUtility.SetDirty(liquidLib);
            return liquidLib;
        }

        // ---------- parts ----------
        internal static string PartPrefabName(string partId) => "part_" + Snake(partId);
        internal static string PartPrefabPath(PartSpec p) => PrefabRoot + "/" + p.group + "/" + PartPrefabName(p.id) + ".prefab";

        private static void BuildLeafPart(Ctx ctx, PartSpec spec, ref int created, ref int updated, ref int placeholders)
        {
            if (!string.IsNullOrEmpty(spec.deriveFrom)) EnsureDerivedFile(spec);
            else if (EnsureSpriteFile(spec)) placeholders++;
            var sprite = LoadSprite(spec.sprite, spec.ppu, spec.isSingleFallback ? (Vector2?)null : spec.pivot, spec.tiled, spec.borderPx);
            var path = PartPrefabPath(spec);
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            var prefab = EditPrefab(path, root =>
            {
                SetPartComponent(root, spec);
                var sr = GetOrAdd<SpriteRenderer>(root);
                sr.sprite = sprite;
                sr.drawMode = spec.tiled ? SpriteDrawMode.Tiled : SpriteDrawMode.Simple;
                if (spec.tiled)
                {
                    sr.tileMode = SpriteTileMode.Continuous;
                    sr.size = sprite != null ? (Vector2)sprite.bounds.size : spec.size;
                }
                sr.color = Color.white;
                sr.sortingLayerName = "Default";
                sr.sortingOrder = spec.order;
                // Part lá không có con (xoá rác nếu có).
                for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                var tank = TankArt.IdOf(spec.id);
                if (tank != null) TankArt.Dress(root, tank);
            });
            if (prefab == null) { ctx.log.AppendLine("  ! failed to save part prefab " + path); return; }
            ctx.partPrefabs[spec.id] = prefab;
            if (existed) updated++; else created++;
        }

        private static void BuildCompositePart(Ctx ctx, PartSpec spec, ref int created, ref int updated)
        {
            var path = PartPrefabPath(spec);
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            bool existed = AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            var resolved = Resolve(ctx, spec.children);
            var prefab = EditPrefab(path, root =>
            {
                SetPartComponent(root, spec);
                var sr = root.GetComponent<SpriteRenderer>();
                if (sr != null) Object.DestroyImmediate(sr);
                SyncChildren(ctx, root.transform, resolved, null);
            });
            if (prefab == null) { ctx.log.AppendLine("  ! failed to save part prefab " + path); return; }
            ctx.partPrefabs[spec.id] = prefab;
            if (existed) updated++; else created++;
        }

        private static void SetPartComponent(GameObject root, PartSpec spec)
        {
            var part = GetOrAdd<ElementPart>(root);
            part.partId = spec.id;
            part.anchors = new List<ElementPart.Anchor>();
            foreach (var kv in spec.anchors) part.anchors.Add(new ElementPart.Anchor { name = kv.Key, position = kv.Value });
        }

        // ---------- elements ----------
        private static GameObject BuildElementPrefab(Ctx ctx, ElementSpec spec, LiquidLibrary liquids, string path)
        {
            var layout = ctx.layouts[spec.id];
            var resolved = Resolve(ctx, layout.items);
            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            var prefab = EditPrefab(path, root =>
            {
                var view = GetOrAdd<ElementView>(root);
                bool fallback = layout.items.TrueForAll(it => ctx.parts.TryGetValue(it.part, out var ps) && ps.isSingleFallback);
                var rr = root.transform.Find(RotationRootName);
                // the root scale is the size set by hand: only a new prefab, or one getting its first real art, gets the default
                if (rr == null || (!fallback && root.transform.localScale == Vector3.one))
                    root.transform.localScale = Vector3.one * (fallback ? 1f : ElementScale);
                if (rr == null)
                {
                    rr = new GameObject(RotationRootName).transform;
                    rr.SetParent(root.transform, false);
                }
                var oldSr = rr.GetComponent<SpriteRenderer>();
                if (oldSr != null) Object.DestroyImmediate(oldSr);

                var groups = new List<string> { BaseGroup };
                groups.AddRange(layout.states);
                if (layout.picture) groups.Add(ElementPart.Pipe);
                var entries = new List<ElementView.StateEntry>();
                var tinted = new List<SpriteRenderer>();
                var keep = new HashSet<Transform>();
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var gname = groups[gi];
                    var parent = HolderOf(rr, layout, gname);
                    if (parent == null)
                    {
                        parent = new GameObject(ElementPart.Picture).transform;
                        parent.SetParent(rr, false);
                    }
                    keep.Add(parent);
                    var g = parent.Find(gname);
                    if (g == null)
                    {
                        g = new GameObject(gname).transform;
                        g.SetParent(parent, false);
                    }
                    g.SetSiblingIndex(gi);
                    g.localPosition = Vector3.zero;
                    g.localRotation = Quaternion.identity;
                    g.localScale = Vector3.one;
                    keep.Add(g);
                    // Prefab 1-sprite cũ: state GameObject có SpriteRenderer riêng -> bỏ, giờ state = nhóm part.
                    var gsr = g.GetComponent<SpriteRenderer>();
                    if (gsr != null) Object.DestroyImmediate(gsr);

                    var items = resolved.FindAll(r => (string.IsNullOrEmpty(r.p.group) ? BaseGroup : r.p.group) == gname);
                    SyncChildren(ctx, g, items, tinted);
                    if (gname == BaseGroup || !layout.states.Contains(gname)) g.gameObject.SetActive(true);
                    else
                    {
                        var st = ElementStates.Of(gname);
                        if (st == ElementState.None) Debug.LogError("[Elements] " + spec.id + ": state \"" + gname + "\" chưa có trong enum ElementState.");
                        entries.Add(new ElementView.StateEntry { state = st, root = g.gameObject });
                    }
                }
                foreach (var holder in new[] { rr, layout.picture ? HolderOf(rr, layout, BaseGroup) : rr })
                    for (int i = holder.childCount - 1; i >= 0; i--)
                        if (!keep.Contains(holder.GetChild(i))) Object.DestroyImmediate(holder.GetChild(i).gameObject);

                view.elementId = spec.id;
                view.states = entries;
                view.rotationRoot = rr;
                view.allowedRotations = spec.rotations ?? new int[0];
                view.liquidTinted = tinted;
                var inferred = InferLiquid(spec, liquids);
                if (inferred != null) view.liquid = inferred;
                else if (tinted.Count > 0) view.liquid = view.liquid != null ? view.liquid : liquids.Find("water");
                else view.liquid = null;
                view.SetState(layout.states.Count > 0 ? layout.states[0] : null);
                view.SetRotationStep(view.rotationStep);
                view.ApplyLiquid();
            });
            if (prefab == null) ctx.log.AppendLine("  ! failed to save element prefab " + path);
            return prefab;
        }

        /// <summary>Object chứa nhóm part: RotationRoot; khách thì Base và các state nằm trong Picture. null = chưa có Picture.</summary>
        private static Transform HolderOf(Transform rr, ElementLayout layout, string group) =>
            layout.picture && group != ElementPart.Pipe ? rr.Find(ElementPart.Picture) : rr;

        /// <summary>Tính vị trí cuối: theo anchor (Rel) và dời ống theo pivot của sprite (pos của Arm là điểm đầu ống).</summary>
        private static List<Resolved> Resolve(Ctx ctx, List<PartPlacement> items)
        {
            var list = new List<Resolved>();
            var byName = new Dictionary<string, Resolved>();
            foreach (var p in items)
            {
                var origin = Vector2.zero;
                if (!string.IsNullOrEmpty(p.relTo))
                {
                    if (byName.TryGetValue(p.relTo, out var t) && ctx.parts.TryGetValue(t.p.part, out var tp) &&
                        tp.anchors.TryGetValue(p.relAnchor ?? "", out var a))
                        origin = t.pos + Rotate(a * t.p.scale, t.rot);
                    else
                        ctx.log.AppendLine("  ! anchor '" + p.relTo + "." + p.relAnchor + "' not found for " + p.name + " (placed at origin)");
                }
                var pos = origin + p.pos;
                if (p.isArm && ctx.parts.TryGetValue(p.part, out var part))
                    pos += Rotate(Vector2.right, p.rot) * (p.length * part.pivot.x);
                var r = new Resolved { p = p, pos = pos, rot = p.rot };
                list.Add(r);
                byName[p.name] = r;
            }
            return list;
        }

        private static Vector2 Rotate(Vector2 v, float deg)
        {
            float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>Đảm bảo dưới parent có đúng các instance part (nested prefab link) theo danh sách; xoá thứ khác.</summary>
        private static void SyncChildren(Ctx ctx, Transform parent, List<Resolved> items, List<SpriteRenderer> tinted)
        {
            var keep = new HashSet<Transform>();
            int idx = 0;
            foreach (var r in items)
            {
                if (!ctx.partPrefabs.TryGetValue(r.p.part, out var prefab) || prefab == null)
                {
                    ctx.log.AppendLine("  ! part prefab missing: " + r.p.part);
                    continue;
                }
                var t = parent.Find(r.p.objectName);
                if (t != null && !IsLinkedTo(t.gameObject, prefab))
                {
                    Object.DestroyImmediate(t.gameObject);
                    t = null;
                }
                if (t == null)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    go.name = r.p.objectName;
                    t = go.transform;
                }
                t.SetSiblingIndex(idx++);
                keep.Add(t);
                t.localPosition = new Vector3(r.pos.x, r.pos.y, 0f);
                t.localRotation = Quaternion.Euler(0f, 0f, r.rot);
                t.localScale = Vector3.one * r.p.scale;

                var sr = t.GetComponent<SpriteRenderer>();
                var src = prefab.GetComponent<SpriteRenderer>();
                if (sr == null || src == null) continue;
                if (src.drawMode != SpriteDrawMode.Simple)
                    sr.size = r.p.length > 0f ? new Vector2(r.p.length, src.size.y) : src.size;
                else if (r.p.length > 0f && src.sprite != null && src.sprite.bounds.size.x > 0.0001f)
                    t.localScale = new Vector3(r.p.length / src.sprite.bounds.size.x, 1f, 1f); // part ống không Tiled: kéo giãn
                sr.color = r.p.hasTint ? r.p.tint : src.color;
                sr.sortingOrder = src.sortingOrder + r.p.orderOffset;
                ctx.parts.TryGetValue(r.p.part, out var ps);
                if (tinted != null && !r.p.hasTint && (r.p.liquidTint || (ps != null && ps.liquidTint))) tinted.Add(sr);
            }
            for (int i = parent.childCount - 1; i >= 0; i--)
                if (!keep.Contains(parent.GetChild(i))) Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }

        private static bool IsLinkedTo(GameObject go, GameObject prefab)
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) return false;
            var src = PrefabUtility.GetCorrespondingObjectFromSource(go);
            return src != null && AssetDatabase.GetAssetPath(src) == AssetDatabase.GetAssetPath(prefab);
        }

        /// <summary>Mở prefab (tạo rỗng nếu chưa có), sửa, lưu đè cùng file -> giữ GUID.</summary>
        private static GameObject EditPrefab(string path, Action<GameObject> edit)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                var tmp = new GameObject(Path.GetFileNameWithoutExtension(path));
                PrefabUtility.SaveAsPrefabAsset(tmp, path);
                Object.DestroyImmediate(tmp);
            }
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                edit(root);
                PrefabUtility.SaveAsPrefabAsset(root, path, out bool ok);
                if (!ok) return null;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        /// <summary>Sprite của state đã mang màu chất: bình tank_liquid_*, hoặc state đặt theo id chất (tank_corner__gas...).</summary>
        private static bool HasLiquidArt(ElementSpec spec, string state)
        {
            if (spec.id.StartsWith("tank_liquid_", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var ls in ElementCatalog.Liquids)
                if (string.Equals(ls.id, state, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>tank_liquid_&lt;liquid&gt;_&lt;n&gt;out -> chất đó; element có đúng 1 chất -> chất đó.</summary>
        private static LiquidDefinition InferLiquid(ElementSpec spec, LiquidLibrary lib)
        {
            const string prefix = "tank_liquid_";
            if (spec.id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = spec.id.Substring(prefix.Length);
                int us = rest.LastIndexOf('_');
                var l = lib.Find(us > 0 ? rest.Substring(0, us) : rest);
                if (l != null) return l;
            }
            if (spec.liquids != null && spec.liquids.Length == 1) return lib.Find(spec.liquids[0]);
            return null;
        }

        // ---------- placeholder PNG ----------
        /// <summary>Thiếu PNG -> sinh placeholder đúng đường dẫn (đánh dấu md5 trong userData của importer).
        /// PNG là placeholder của mình -> sinh lại nếu hình mặc định đổi. PNG thật -> không đụng. Trả về true nếu đã ghi file.</summary>
        private static bool EnsureSpriteFile(PartSpec spec)
        {
            if (string.IsNullOrEmpty(spec.sprite)) return false;
            var full = ToFullPath(spec.sprite);
            bool exists = File.Exists(full);
            if (exists && !IsPlaceholder(spec.sprite)) return false;
            var bytes = MakePlaceholderPng(spec);
            if (exists && Md5(File.ReadAllBytes(full)) == Md5(bytes)) return false;
            EnsureFolder(Path.GetDirectoryName(spec.sprite)?.Replace('\\', '/'));
            File.WriteAllBytes(full, bytes);
            AssetDatabase.ImportAsset(spec.sprite, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(spec.sprite) is TextureImporter ti)
            {
                ti.userData = PlaceholderTag + Md5(bytes);
                ti.SaveAndReimport();
            }
            return true;
        }

        private const string DerivedTag = "Derived:";

        /// <summary>Các mép ảnh mà ống chạy ra tới (đầu ống hở); mép còn lại là thành ống.</summary>
        private static string OpenEnds(string sprite)
        {
            var n = Path.GetFileNameWithoutExtension(sprite);
            return n.StartsWith("pipe_elbow") ? "WS" : n.StartsWith("joint_tee") ? "WES" : n.StartsWith("joint_cross") ? "WENS" : "WE";
        }

        /// <summary>Khoảng cách (px) từ thành ống tới giữa lòng ống, ứng với R = 255 của ảnh *_fill.</summary>
        private const float FillDepth = 16f;

        /// <summary>Sinh PNG của part từ art nguồn (deriveFrom): alpha = lòng ống (bóng của art co vào deriveErode px),
        /// R = khoảng cách tới thành ống, để liquid.shader tô viền tối sát thành. Sinh lại khi art nguồn đổi (md5 nguồn lưu trong userData). Trả về true nếu đã ghi.</summary>
        private static bool EnsureDerivedFile(PartSpec spec)
        {
            var srcFull = ToFullPath(spec.deriveFrom);
            if (!File.Exists(srcFull)) return EnsureSpriteFile(spec);
            var srcBytes = File.ReadAllBytes(srcFull);
            var tag = DerivedTag + Md5(srcBytes) + ":" + spec.deriveErode + ":d";
            var full = ToFullPath(spec.sprite);
            if (File.Exists(full) && AssetImporter.GetAtPath(spec.sprite) is TextureImporter old && old.userData == tag) return false;

            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            src.LoadImage(srcBytes);
            int w = src.width, h = src.height, e = Mathf.Max(0, spec.deriveErode);
            var sp = src.GetPixels32();
            Object.DestroyImmediate(src);
            var solid = new bool[w * h];
            var open = OpenEnds(spec.sprite);
            for (int i = 0; i < sp.Length; i++) solid[i] = sp[i].a > 160;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // khoảng cách tới px trống gần nhất; ngoài mép ảnh chỉ tính là trống ở phía thành ống
                int reach = e + (int)FillDepth;
                float d2 = solid[y * w + x] ? reach * reach : 0f;
                for (int j = -reach; d2 > 0f && j <= reach; j++)
                for (int i = -reach; i <= reach; i++)
                {
                    if (i * i + j * j >= d2) continue;
                    int u = x + i, v = y + j;
                    if (u < 0 && open.Contains("W") || u >= w && open.Contains("E") || v < 0 && open.Contains("S") || v >= h && open.Contains("N")) continue;
                    if (u < 0 || u >= w || v < 0 || v >= h || !solid[v * w + u]) d2 = i * i + j * j;
                }
                float depth = Mathf.Sqrt(d2) - e;
                var r = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(depth / FillDepth));
                px[y * w + x] = new Color32(r, r, r, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(depth)));
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            EnsureFolder(Path.GetDirectoryName(spec.sprite)?.Replace('\\', '/'));
            File.WriteAllBytes(full, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(spec.sprite, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(spec.sprite) is TextureImporter ti)
            {
                ti.userData = tag;
                ti.SaveAndReimport();
            }
            return true;
        }

        /// <summary>PNG vẫn là placeholder do builder sinh (chưa bị art thật ghi đè).</summary>
        internal static bool IsPlaceholder(string assetPath)
        {
            if (!(AssetImporter.GetAtPath(assetPath) is TextureImporter ti) || ti.userData == null ||
                !ti.userData.StartsWith(PlaceholderTag, StringComparison.Ordinal)) return false;
            var full = ToFullPath(assetPath);
            return File.Exists(full) && ti.userData.Substring(PlaceholderTag.Length) == Md5(File.ReadAllBytes(full));
        }

        private static string Md5(byte[] data)
        {
            using (var md5 = MD5.Create())
                return BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        private static byte[] MakePlaceholderPng(PartSpec spec)
        {
            int w = Mathf.Clamp(Mathf.RoundToInt(spec.size.x * spec.ppu), 4, 1024);
            int h = Mathf.Clamp(Mathf.RoundToInt(spec.size.y * spec.ppu), 4, 1024);
            var fill = (Color32)spec.placeholderColor;
            var dark = (Color32)Color.Lerp(spec.placeholderColor, Color.black, 0.35f);
            var clear = new Color32(0, 0, 0, 0);
            var px = new Color32[w * h];
            int b = Mathf.Max(2, Mathf.Min(w, h) / 12);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f, r2 = dx * dx + dy * dy;
                bool edgeX = x < b || x >= w - b, edgeY = y < b || y >= h - b;
                Color32 c;
                switch (spec.shape)
                {
                    case PlaceholderShape.HBand: c = edgeY ? dark : fill; break; // không viền trái/phải -> lát (tile) liền
                    case PlaceholderShape.Ellipse: c = r2 > 1f ? clear : r2 > 0.72f ? dark : fill; break;
                    case PlaceholderShape.Ring: c = r2 > 1f || r2 < 0.4f ? clear : r2 > 0.85f ? dark : fill; break;
                    case PlaceholderShape.Triangle: c = Mathf.Abs(v - 0.5f) <= (1f - u) * 0.5f ? fill : clear; break;
                    case PlaceholderShape.Frame: c = edgeX || edgeY ? fill : clear; break;
                    default: c = edgeX || edgeY ? dark : fill; break;
                }
                px[y * w + x] = c;
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            var png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            return png;
        }

        // ---------- validate ----------
        public static string Validate(out int problems)
        {
            problems = 0;
            var sb = new StringBuilder();
            var ctx = Prepare(new StringBuilder());
            var lib = AssetDatabase.LoadAssetAtPath<ElementLibrary>(ElementLibraryPath);
            var liquidLib = AssetDatabase.LoadAssetAtPath<LiquidLibrary>(LiquidLibraryPath);

            if (!ctx.hasManifest) { sb.AppendLine("  ! manifest not found: " + ManifestPath); problems++; }
            if (lib == null) { sb.AppendLine("  ! element library missing: " + ElementLibraryPath + " (run Build Elements)"); problems++; }
            if (liquidLib == null) { sb.AppendLine("  ! liquid library missing: " + LiquidLibraryPath); problems++; }

            var missingPartSprites = new List<string>();
            var placeholderParts = new List<string>();
            var noPartPrefab = new List<string>();
            foreach (var p in ctx.partList)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PartPrefabPath(p));
                if (prefab == null) noPartPrefab.Add(p.id + " -> " + PartPrefabPath(p));
                else ctx.partPrefabs[p.id] = prefab;
                if (p.IsComposite || string.IsNullOrEmpty(p.sprite)) continue;
                if (!File.Exists(ToFullPath(p.sprite))) missingPartSprites.Add(p.id + "  (" + p.sprite + ")");
                else if (IsPlaceholder(p.sprite)) placeholderParts.Add(p.id + "  (" + p.sprite + ")");
                else if (prefab != null && prefab.GetComponent<SpriteRenderer>()?.sprite == null)
                    missingPartSprites.Add(p.id + " (prefab has no sprite)");
            }

            var noPrefab = new List<string>();
            var noStates = new List<string>();
            var badLinks = new List<string>();
            var notInManifest = new List<string>();
            foreach (var spec in ctx.specs)
            {
                if (ctx.hasManifest && !spec.fromManifest) notInManifest.Add(spec.id);
                var def = lib != null ? lib.Find(spec.id) : null;
                var path = def != null && def.prefab2D != null ? AssetDatabase.GetAssetPath(def.prefab2D) : PrefabPath(spec);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) { noPrefab.Add(spec.id + " -> " + path); continue; }

                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var view = root.GetComponent<ElementView>();
                    var rr = root.transform.Find(RotationRootName);
                    if (view == null || rr == null) { noPrefab.Add(spec.id + " (no ElementView / RotationRoot)"); continue; }
                    foreach (var st in spec.states)
                    {
                        var e = view.states?.Find(x => x != null && x.state == ElementStates.Of(st));
                        if (e == null || e.root == null) noStates.Add(spec.id + "." + st);
                    }
                    foreach (var p in ctx.layouts[spec.id].items)
                    {
                        string group = string.IsNullOrEmpty(p.group) ? BaseGroup : p.group;
                        var holder = HolderOf(rr, ctx.layouts[spec.id], group);
                        var g = holder != null ? holder.Find(group) : null;
                        var t = g != null ? g.Find(p.objectName) : null;
                        string where = spec.id + "/" + (g != null ? g.name : p.group) + "/" + p.objectName;
                        if (t == null) { badLinks.Add(where + ": missing (run Build)"); continue; }
                        var go = t.gameObject;
                        if (!PrefabUtility.IsPartOfPrefabInstance(go)) { badLinks.Add(where + ": UNPACKED (not a nested prefab link)"); continue; }
                        if (PrefabUtility.IsPrefabAssetMissing(go)) { badLinks.Add(where + ": BROKEN link (part prefab missing)"); continue; }
                        var src = PrefabUtility.GetCorrespondingObjectFromSource(go);
                        ctx.partPrefabs.TryGetValue(p.part, out var expected);
                        if (src == null || expected == null || AssetDatabase.GetAssetPath(src) != AssetDatabase.GetAssetPath(expected))
                            badLinks.Add(where + ": linked to " + (src != null ? AssetDatabase.GetAssetPath(src) : "nothing") + ", expected part_" + Snake(p.part));
                    }
                    foreach (var sr in rr.GetComponentsInChildren<SpriteRenderer>(true))
                        if (!PrefabUtility.IsPartOfPrefabInstance(sr.gameObject))
                            badLinks.Add(spec.id + "/" + sr.name + ": loose SpriteRenderer (unpacked or hand-added)");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            if (liquidLib != null)
                foreach (var ls in ElementCatalog.Liquids)
                {
                    var l = liquidLib.Find(ls.id);
                    if (l == null) noStates.Add("liquid " + ls.id + " (no asset)");
                    else if (l.icon == null) missingPartSprites.Add("liquid " + ls.id + " icon (" + SpriteRoot + "/UI/Liquid/" + ls.id + "_icon.png)");
                }

            problems += noPrefab.Count + noStates.Count + badLinks.Count + missingPartSprites.Count + noPartPrefab.Count + placeholderParts.Count;
            Section(sb, "Elements without prefab", noPrefab);
            Section(sb, "Missing states", noStates);
            Section(sb, "Broken / unpacked nested part links", badLinks);
            Section(sb, "Parts without prefab", noPartPrefab);
            Section(sb, "Missing part sprites", missingPartSprites);
            Section(sb, "Parts still using a generated placeholder PNG", placeholderParts);
            Section(sb, "In catalog but not in manifest (info)", notInManifest);
            sb.Insert(0, "[Elements] Validate Elements: " + ctx.specs.Count + " elements, " + ctx.partList.Count + " parts, " +
                         problems + " problem(s).\n");
            return sb.ToString();
        }

        /// <summary>Part -> các element dùng nó (kể cả gián tiếp qua part ghép như TankOutlet_n).</summary>
        private static SortedDictionary<string, List<string>> PartUsage(Ctx ctx)
        {
            var usage = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in ctx.specs)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var stack = new Stack<string>();
                foreach (var p in ctx.layouts[spec.id].items) stack.Push(p.part);
                while (stack.Count > 0)
                {
                    var id = stack.Pop();
                    if (!seen.Add(id)) continue;
                    if (ctx.parts.TryGetValue(id, out var ps) && ps.IsComposite) foreach (var c in ps.children) stack.Push(c.part);
                }
                foreach (var id in seen)
                {
                    if (!usage.TryGetValue(id, out var l)) usage[id] = l = new List<string>();
                    l.Add(spec.id);
                }
            }
            return usage;
        }

        private static void Section(StringBuilder sb, string title, List<string> items)
        {
            if (items.Count == 0) return;
            sb.AppendLine("  " + title + " (" + items.Count + "):");
            foreach (var i in items) sb.AppendLine("    - " + i);
        }

        // ---------- manifest elements ----------
        private static Dictionary<string, object> LoadManifest(StringBuilder log, out bool found)
        {
            found = false;
            var full = ToFullPath(ManifestPath);
            if (!File.Exists(full)) return null;
            try
            {
                var m = MiniJson.Parse(File.ReadAllText(full, Encoding.UTF8)) as Dictionary<string, object>;
                found = m != null;
                return m;
            }
            catch (Exception e)
            {
                log.AppendLine("  ! manifest parse error: " + e.Message);
                return null;
            }
        }

        /// <summary>Danh mục mặc định, rồi manifest ghi đè field nào có giá trị; element lạ trong manifest được thêm vào.</summary>
        private static List<ElementSpec> MergeSpecs(Dictionary<string, object> manifest, StringBuilder log)
        {
            var list = ElementCatalog.Build();
            var byId = new Dictionary<string, ElementSpec>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in list) byId[s.id] = s;

            var elements = MiniJson.GetList(manifest, "elements");
            if (elements != null)
            {
                foreach (var o in elements)
                {
                    var me = o as Dictionary<string, object>;
                    var id = MiniJson.GetString(me, "id");
                    if (string.IsNullOrEmpty(id)) { log.AppendLine("  ! manifest element without id skipped"); continue; }
                    if (!byId.TryGetValue(id, out var spec))
                    {
                        spec = new ElementSpec
                        {
                            id = id, displayName = id, category = ElementCatalog.GuessCategory(id), rules = RulesStatus.Visual,
                        };
                        byId[id] = spec;
                        list.Add(spec);
                        log.AppendLine("  + element not in catalog, added from manifest: " + id);
                    }
                    spec.fromManifest = true;
                    var dn = MiniJson.GetString(me, "displayName");
                    if (!string.IsNullOrEmpty(dn)) spec.displayName = dn;
                    var cat = MiniJson.GetString(me, "category");
                    if (!string.IsNullOrEmpty(cat))
                    {
                        if (Enum.TryParse(cat.Trim(), true, out ElementCategory c)) spec.category = c;
                        else log.AppendLine("  ! " + id + ": unknown category '" + cat + "', using " + spec.category);
                    }
                    var rules = MiniJson.GetString(me, "rules");
                    if (!string.IsNullOrEmpty(rules))
                        spec.rules = rules.Trim().Equals("gdd", StringComparison.OrdinalIgnoreCase) ? RulesStatus.Gdd : RulesStatus.Visual;
                    int from = (int)MiniJson.GetNumber(me, "fromLevel");
                    if (from > 0) spec.fromLevel = from;
                    var rots = MiniJson.GetList(me, "rotations");
                    if (rots != null && rots.Count > 0)
                    {
                        var r = new List<int>();
                        foreach (var x in rots) if (x is double dv) r.Add((int)dv);
                        if (r.Count > 0) spec.rotations = r.ToArray();
                    }
                    spec.perLiquid |= MiniJson.GetBool(me, "perLiquid");
                    var notes = MiniJson.GetString(me, "notes");
                    if (!string.IsNullOrEmpty(notes)) spec.notes = notes;

                    var mstates = MiniJson.GetList(me, "states");
                    if (mstates != null && mstates.Count > 0)
                    {
                        var states = new List<string>();
                        foreach (var so in mstates)
                        {
                            var ms = so as Dictionary<string, object>;
                            var st = MiniJson.GetString(ms, "state");
                            if (string.IsNullOrEmpty(st) || states.Contains(st)) continue;
                            states.Add(st);
                            var sp = ResolvePath(MiniJson.GetString(ms, "sprite"));
                            if (sp != null) spec.sprites[st] = sp;
                        }
                        if (states.Count > 0) spec.states = states;
                    }
                }
            }

            foreach (var spec in list)
            {
                if (spec.states.Count == 0) spec.states.Add("default");
                foreach (var st in spec.states)
                    if (!spec.sprites.ContainsKey(st)) spec.sprites[st] = ConventionSpritePath(spec, st);
            }
            return list;
        }

        /// <summary>Sprite nguyên element khi manifest không ghi: chỉ element không có bố cục (fallback 1 sprite) mới dùng,
        /// builder sinh placeholder ở đây. Có art thật thì ghi "sprite" vào manifest (như customer_mix_badge).</summary>
        internal static string ConventionSpritePath(ElementSpec spec, string state) =>
            SpriteRoot + "/" + ElementCatalog.PartSpriteRoot + "/" + spec.id + "__" + state + ".png";

        internal static string PrefabPath(ElementSpec spec) => PrefabRoot + "/" + ElementCatalog.ElementFolder(spec) + "/" + Snake(spec.id) + ".prefab";

        // ---------- helpers ----------
        /// <summary>Đường dẫn trong manifest: "Assets/..." giữ nguyên, còn lại tính từ thư mục Sprites.</summary>
        private static string ResolvePath(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return null;
            p = p.Trim().Replace('\\', '/');
            if (p.StartsWith("./")) p = p.Substring(2);
            if (p.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) return p;
            return SpriteRoot + "/" + p.TrimStart('/');
        }

        /// <summary>PPU để 1 thẻ lớn của ảnh tham chiếu = CardWorldSize unit (dùng cho sprite nguyên element / fallback).</summary>
        internal static float Ppu(ElementSpec spec) =>
            Mathf.Round(Mathf.Max(1f, spec.cardPx) / ElementCatalog.CardWorldSize);

        /// <summary>Đặt TextureImporter = Sprite / Single / PPU (+ pivot, Full Rect + Repeat cho sprite lát) — chỉ reimport khi đổi.</summary>
        private static Sprite LoadSprite(string assetPath, float ppu = 100f, Vector2? pivot = null, bool tiled = false, Vector4 border = default)
        {
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(ToFullPath(assetPath))) return null;
            var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
                ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (ti == null) return null;
            }
            ti.GetSourceTextureWidthAndHeight(out int w, out int h);
            var filter = (w > 0 && h > 0 && w <= 32 && h <= 32) ? FilterMode.Point : FilterMode.Bilinear;
            bool changed = false;
            if (ti.textureType != TextureImporterType.Sprite) { ti.textureType = TextureImporterType.Sprite; changed = true; }
            if (ti.spriteImportMode != SpriteImportMode.Single) { ti.spriteImportMode = SpriteImportMode.Single; changed = true; }
            if (!Mathf.Approximately(ti.spritePixelsPerUnit, ppu)) { ti.spritePixelsPerUnit = ppu; changed = true; }
            if (ti.filterMode != filter) { ti.filterMode = filter; changed = true; }
            if (ti.mipmapEnabled) { ti.mipmapEnabled = false; changed = true; }
            if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; changed = true; }
            if (tiled && ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; changed = true; }

            var s = new TextureImporterSettings();
            ti.ReadTextureSettings(s);
            bool sChanged = false;
            if (pivot.HasValue)
            {
                bool center = Vector2.Distance(pivot.Value, new Vector2(0.5f, 0.5f)) < 0.0001f;
                int align = center ? (int)SpriteAlignment.Center : (int)SpriteAlignment.Custom;
                if (s.spriteAlignment != align) { s.spriteAlignment = align; sChanged = true; }
                if (!center && Vector2.Distance(s.spritePivot, pivot.Value) > 0.0001f) { s.spritePivot = pivot.Value; sChanged = true; }
            }
            if (tiled && s.spriteMeshType != SpriteMeshType.FullRect) { s.spriteMeshType = SpriteMeshType.FullRect; sChanged = true; }
            if (pivot.HasValue && s.spriteBorder != border) { s.spriteBorder = border; sChanged = true; }
            if (sChanged) { ti.SetTextureSettings(s); changed = true; }
            if (changed) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static T LoadOrCreate<T>(string path, ref int createdCount) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            a.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(a, path);
            createdCount++;
            return a;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            if (slash <= 0) return;
            var parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }

        private static string ToFullPath(string assetPath) =>
            Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);

        /// <summary>Tên file prefab: "JointTBody" / "CustomerFace_happy" / "joint_l_rot" -> snake_case.</summary>
        public static string Snake(string id)
        {
            var s = System.Text.RegularExpressions.Regex.Replace(id ?? "", "([A-Z])([A-Z][a-z])", "$1_$2");
            s = System.Text.RegularExpressions.Regex.Replace(s, "([a-z0-9])([A-Z])", "$1_$2");
            return s.Replace('-', '_').Replace(' ', '_').ToLowerInvariant();
        }

        /// <summary>joint_i_rot -> JointIRot, tank_liquid_water_1out -> TankLiquidWater1out.</summary>
        public static string Pascal(string id)
        {
            var sb = new StringBuilder();
            foreach (var part in (id ?? "").Split(new[] { '_', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                sb.Append(char.ToUpperInvariant(part[0])).Append(part.Substring(1));
            return sb.ToString();
        }
    }
}
