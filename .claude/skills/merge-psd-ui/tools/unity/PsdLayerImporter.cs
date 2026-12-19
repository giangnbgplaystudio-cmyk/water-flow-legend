using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

using System.IO;
using System.Collections.Generic;
using Coffee.UIExtensions;   // UIShadow: vendored UIEffect v3/v4 (3rdParty/UIEffect) — package v4 dùng Coffee.UIEffects, v5 không còn UIShadow (xem SKILL.md §Cài vào project mới)

/// <summary>
/// Unity Editor context-menu importer that reads a PSD-export CSV (produced by
/// the Photoshop "Export Layers To Files (Fast)" JSX script) and reconstructs
/// the layer hierarchy as a Unity Canvas UI hierarchy.
/// </summary>
public static class PsdLayerImporter
{
    private const string MenuPath       = "Assets/PSD Layers/Import";
    private const string RemapMenuPath  = "Assets/PSD Layers/Remap";
    private const string CleanupMenuPath = "Assets/PSD Layers/Clean Up PSD Text Files";

    // Guard flag: prevents the prefab-asset postprocessor from re-entering while
    // ApplyObjectOverride is in-flight (which itself triggers an asset re-import).
    internal static bool s_IsApplyingOverrides = false;

    // Batch mode: suppresses the confirmation dialogs so the import can be driven by
    // automation (editor scripts, CI, MCP) instead of a human clicking through.
    // Only ImportCsvBatch sets these, and it always restores them.
    private static bool s_SuppressDialogs = false;
    private static bool s_BatchReplaceExisting = true;

    /// <summary>
    /// Runs the same import as the menu item, without any dialog.
    /// </summary>
    /// <param name="csvAssetPath">Project-relative path of the layout CSV.</param>
    /// <param name="replaceExisting">
    /// true - destroy GameObjects under the Canvas whose names collide with CSV layers
    /// (same as "Replace All"); false - keep them and skip those layers ("Keep All").
    /// Ignored on a re-import, which the mapping file drives instead.
    /// </param>
    public static void ImportCsvBatch(string csvAssetPath, bool replaceExisting = true)
    {
        Object previousSelection = Selection.activeObject;
        Object csv = AssetDatabase.LoadAssetAtPath<Object>(csvAssetPath);
        if (csv == null)
        {
            Debug.LogError("PSD Import: CSV not found at " + csvAssetPath);
            return;
        }

        try
        {
            s_SuppressDialogs = true;
            s_BatchReplaceExisting = replaceExisting;
            Selection.activeObject = csv;
            ImportCsv();
        }
        finally
        {
            s_SuppressDialogs = false;
            Selection.activeObject = previousSelection;
        }
    }

    // -------------------------------------------------------------------------
    // MenuItem action
    // -------------------------------------------------------------------------

    [MenuItem(MenuPath)]
    static void ImportCsv()
    {
        // 1. Get CSV asset path from the current selection
        string csvAssetPath = AssetDatabase.GetAssetPath(Selection.activeObject);

        // 2. Convert Unity project-relative path to a full system path
        //    (File.ReadAllLines needs an absolute OS path, not "Assets/…")
        string systemPath = Path.GetFullPath(csvAssetPath);

        // 3. Read all lines
        string[] lines = File.ReadAllLines(systemPath);

        // 4. Defensive check — must have header row + at least 1 data row
        if (lines.Length < 2)
        {
            Debug.LogError("PSD Import: CSV has no layer rows.");
            return;
        }

        // 5. Parse data rows (row 0 = header, rows 1+ = data)
        //    Columns: filename,layer_name,layer_type,parent_group,x,y,width,height,canvas_width,canvas_height,...
        //    ParseCsvLine handles quoted fields (RFC 4180) so values with commas are parsed correctly.
        var layerRows = new List<string[]>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            string[] cols = ParseCsvLine(lines[i]);
            if (cols.Length < 12)
            {
                Debug.LogWarning("PSD Import: Skipping malformed row " + i + " (expected 12 columns, got " + cols.Length + "): " + lines[i]);
                continue;
            }
            layerRows.Add(cols);
        }

        if (layerRows.Count == 0)
        {
            Debug.LogError("PSD Import: CSV has no valid layer rows.");
            return;
        }

        // 6. Read canvas size from the first data row (cols 8 and 9)
        float canvasWidth  = float.Parse(layerRows[0][8], System.Globalization.CultureInfo.InvariantCulture);
        float canvasHeight = float.Parse(layerRows[0][9], System.Globalization.CultureInfo.InvariantCulture);

        int layerCount = layerRows.Count;

        // 8. Preview dialog — user must confirm before any scene changes
        if (s_SuppressDialogs)
        {
            Debug.Log("PSD Import (batch): canvas " + canvasWidth + " x " + canvasHeight
                      + ", " + layerCount + " layers.");
        }
        else
        {
            bool proceed = EditorUtility.DisplayDialog(
                "PSD Layer Import",
                "Canvas: " + canvasWidth + " x " + canvasHeight + "\nLayers: " + layerCount,
                "Import",
                "Cancel"
            );
            if (!proceed)
                return;
        }

        // 9. Find existing Canvas in scene
#if UNITY_2022_2_OR_NEWER
        Canvas canvas = Object.FindFirstObjectByType<Canvas>();
#else
        Canvas canvas = Object.FindObjectOfType<Canvas>();
#endif
        if (canvas == null)
        {
            Debug.LogError("PSD Import: No Canvas found in scene. Add a Canvas before importing.");
            return;
        }

        // 10. Resize Canvas to CSV canvas dimensions — CHỈ với canvas trần dựng riêng để import.
        //     Canvas của một screen thật (có CanvasScaler, rect do Canvas/Scaler quyết định lúc
        //     chạy) mà bị ép sizeDelta theo artboard (vd 1080x3780 của màn scroll) thì mọi con
        //     stretch của screen (bg, safe area…) bị kéo theo và giá trị đó lưu vào prefab.
        //     Toạ độ layer không phụ thuộc rect Canvas: chúng anchor tâm node bọc (bước 12).
        var canvasScaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (canvasScaler == null)
            canvas.GetComponent<RectTransform>().sizeDelta = new Vector2(canvasWidth, canvasHeight);

        // -------------------------------------------------------------------------
        // 11. Duplicate detection — check BEFORE any GameObject creation
        // -------------------------------------------------------------------------

        string csvFolder = Path.GetDirectoryName(csvAssetPath).Replace('\\', '/');
        string mappingSystemPath = Path.GetFullPath(Path.Combine(csvFolder, "layers_mapping.json"));
        // Read full entries (with prefabRoot/prefabAssetPath) for re-import resolution
        List<LayerMappingEntry> existingEntries = ReadMappingEntries(mappingSystemPath);
        // Build quick lookup: layerName → entry (for re-import resolution)
        Dictionary<string, LayerMappingEntry> existingEntryMap = null;
        if (existingEntries != null)
        {
            existingEntryMap = new Dictionary<string, LayerMappingEntry>();
            foreach (LayerMappingEntry e in existingEntries)
                if (!string.IsNullOrEmpty(e.layerName))
                    existingEntryMap[e.layerName] = e;
        }

        bool replaceAll = false;
        bool keepAll    = false;

        if (existingEntryMap == null)
        {
            // Collect the set of layer names that will be imported
            var layerNames = new HashSet<string>();
            for (int r = 0; r < layerRows.Count; r++)
                layerNames.Add(layerRows[r][1]);

            // CSV mới (có group_path): output lần trước nằm trọn trong node PsdRootName → chỉ coi
            // node đó là "trùng". Quét cả Canvas theo TÊN như CSV cũ thì object thật của screen
            // (bg, title, frame…) trùng tên layer PSD cũng bị tính — và "Replace All" XOÁ chúng.
            bool newFormatCsv = layerRows[0].Length > 15;
            Transform previousImportRoot = newFormatCsv ? canvas.transform.Find(PsdRootName) : null;

            // Walk existing canvas children recursively to find matching names
            int duplicateCount = 0;
            if (newFormatCsv)
            {
                if (previousImportRoot != null)
                    duplicateCount = previousImportRoot.childCount;
            }
            else
            {
                foreach (Transform child in canvas.transform)
                    duplicateCount += CountMatchingChildren(child, layerNames);
            }

            if (duplicateCount > 0)
            {
                int choice;
                if (s_SuppressDialogs)
                {
                    choice = s_BatchReplaceExisting ? 0 : 2;
                    Debug.Log("PSD Import (batch): " + duplicateCount + " duplicate GameObject(s) -> "
                              + (s_BatchReplaceExisting ? "Replace All" : "Keep All"));
                }
                else
                {
                    choice = EditorUtility.DisplayDialogComplex(
                        "Duplicate GameObjects Found",
                        duplicateCount + " GameObjects already exist under this Canvas.",
                        "Replace All",   // 0
                        "Cancel",        // 1
                        "Keep All"       // 2
                    );
                }
                if (choice == 1) return;  // Cancel — abort, nothing created
                replaceAll = (choice == 0);
                keepAll    = (choice == 2);
            }

            // If replacing, destroy existing duplicates before creating new ones
            if (replaceAll)
            {
                if (newFormatCsv)
                {
                    // Xoá trọn node psd cũ (import lại từ đầu), không đụng gì ngoài nó.
                    if (previousImportRoot != null)
                        Undo.DestroyObjectImmediate(previousImportRoot.gameObject);
                }
                else
                {
                    var toDestroy = new List<GameObject>();
                    foreach (Transform child in canvas.transform)
                        CollectMatchingChildren(child, layerNames, toDestroy);
                    foreach (var go in toDestroy)
                        Undo.DestroyObjectImmediate(go);
                }
            }
        }

        // -------------------------------------------------------------------------
        // 12. Build group GameObjects dictionary
        //     - No mapping (first import): create one empty GO per unique parent_group.
        //     - Mapping exists (re-import): resolve existing group GOs via stored entry.
        //       Never create new group GOs on re-import.
        // -------------------------------------------------------------------------

        // Key = group_path đầy đủ ("A/B/C", cột 15) khi CSV mới có cột đó; CSV cũ fallback về
        // tên group cha trực tiếp (cột 3). Dựng nested đúng cây PSD thay vì phẳng hoá mọi group
        // thành con trực tiếp của Canvas — phẳng hoá làm sai thứ tự render: layer nằm trực tiếp
        // trong group ngoài (vd khung popup) bị đẩy xuống dưới mọi sub-group tạo sau nó.
        var groupObjects = new Dictionary<string, GameObject>();

        // Gốc chứa toàn bộ output của lần import này. Lần đầu: node bọc tên PsdRootName (xem
        // GetOrCreateImportRoot) để mọi layer/group của PSD nằm gọn dưới MỘT node, kể cả layer
        // nằm trực tiếp trong artboard (group_path rỗng) — trước đây chúng rơi thẳng xuống Canvas,
        // lẫn với object thật của screen, và bước merge không có node nào để xoá trọn gói.
        Transform importRoot = canvas.transform;

        if (existingEntryMap == null)
        {
            // First import.
            // Group GO KHÔNG tạo trước ở đây nữa: tạo trước toàn bộ group rồi mới tạo layer (bước 13)
            // làm mọi layer lẻ cùng cấp bị xếp SAU (vẽ TRÊN) mọi sub-group — vd bg nằm đáy PSD lại
            // đè lên các group Gem/Cash/Chest. Bước 13 duyệt ngược từ đáy PSD và tạo group đúng lúc
            // gặp layer thấp nhất của nó, nên sibling index của group và layer lẻ xen kẽ đúng z-order.
            importRoot = GetOrCreateImportRoot(canvas, layerRows, canvasWidth, canvasHeight, groupObjects);
        }
        else
        {
            // Re-import — resolve existing group GOs from mapping (no creation).
            // Mapping vẫn key theo tên group lá (leaf) như trước để tương thích file mapping cũ.
            for (int r = layerRows.Count - 1; r >= 0; r--)
            {
                string groupKey = GetGroupKey(layerRows[r]);
                if (string.IsNullOrEmpty(groupKey) || groupObjects.ContainsKey(groupKey)) continue;

                LayerMappingEntry grpEntry;
                if (existingEntryMap.TryGetValue(GetLeafName(groupKey), out grpEntry))
                {
                    GameObject grpGo = ResolveGameObject(grpEntry);
                    if (grpGo != null)
                        groupObjects[groupKey] = grpGo;
                    // If not found (deleted) — leave out of dict; layers parented here will be skipped
                }
            }
        }

        // -------------------------------------------------------------------------
        // 12b. Configure sprite import settings for all image files before creating GOs
        // -------------------------------------------------------------------------

        var imageFilenames = new HashSet<string>();
        foreach (string[] cols in layerRows)
        {
            string fn = cols[0];
            string lt = cols[2];
            if (lt == "image" && !string.IsNullOrEmpty(fn))
                imageFilenames.Add(fn);
        }
        ConfigureSpriteImportSettings(csvFolder, imageFilenames);

        // -------------------------------------------------------------------------
        // 13. Layer GameObject creation loop (per-row Image / TextMeshProUGUI creation)
        // -------------------------------------------------------------------------

        int createdCount    = 0;
        int spriteMissCount = 0;
        // layerName → LayerMappingEntry (with full path info)
        var createdLayerEntries = new Dictionary<string, LayerMappingEntry>();

        // Iterate in REVERSE so that layers at the top of the PSD (index 0) are created last
        // and appear on top in Unity (last sibling renders on top in Canvas).
        for (int r = layerRows.Count - 1; r >= 0; r--)
        {
            string[] cols = layerRows[r];
            string filename    = cols[0];
            string layerName   = cols[1];
            string layerType   = cols[2];
            string parentGroup = cols[3];
            // x,y = top-left corner of the layer in PSD space (origin top-left, Y down)
            float  layerX      = float.Parse(cols[4], System.Globalization.CultureInfo.InvariantCulture);
            float  layerY      = float.Parse(cols[5], System.Globalization.CultureInfo.InvariantCulture);
            float  layerW      = float.Parse(cols[6], System.Globalization.CultureInfo.InvariantCulture);
            float  layerH      = float.Parse(cols[7], System.Globalization.CultureInfo.InvariantCulture);
            string fontSizeStr    = cols.Length > 10 ? cols[10].Trim() : "";
            string shadowColorStr = cols.Length > 11 ? cols[11].Trim() : "";
            // JSX ghi xuống dòng trong text thành chuỗi "\n" (2 ký tự) vì CSV đọc theo từng dòng → trả lại newline thật.
            string textContent    = cols.Length > 12 ? cols[12].Trim().Trim('"').Replace("\\n", "\n") : "";
            string textColorStr   = cols.Length > 13 ? cols[13].Trim() : "";
            string textAlignStr   = cols.Length > 14 ? cols[14].Trim() : "";
            string groupKey       = GetGroupKey(cols);

            // Resolve parent transform
            Transform parentTransform = importRoot;
            if (!string.IsNullOrEmpty(groupKey))
            {
                if (groupObjects.ContainsKey(groupKey))
                    parentTransform = groupObjects[groupKey].transform;
                else if (existingEntryMap == null)
                    // Lần đầu: tạo chuỗi group NGAY TẠI ĐÂY (đang duyệt từ đáy PSD lên) → group đứng
                    // đúng chỗ giữa các layer lẻ cùng cấp theo z-order PSD.
                    parentTransform = GetOrCreateGroupChain(importRoot, groupKey, groupObjects).transform;
                else
                    Debug.LogWarning("PSD Import: group '" + groupKey + "' for layer '" + layerName + "' not found — parenting to Canvas.");
            }

            // keepAll: skip if a child with this name already exists under the resolved parent
            if (keepAll && ChildExists(parentTransform, layerName))
                continue;

            // Resolve-or-create layer GameObject
            GameObject layerGo = null;
            bool isExistingObject = false;
            LayerMappingEntry resolvedEntry = null;

            if (existingEntryMap != null)
            {
                // Re-import mode: only update objects already in the mapping.
                // Never create new objects — skip anything not in the mapping.
                LayerMappingEntry entry;
                if (!existingEntryMap.TryGetValue(layerName, out entry))
                    continue; // New layer in CSV not yet mapped — skip

                layerGo = ResolveGameObject(entry);
                if (layerGo == null)
                {
                    // Object was deleted from scene — skip, do not recreate.
                    Debug.LogWarning("PSD Import: Mapped object '" + entry.scenePath + "' not found — skipping.");
                    continue;
                }
                isExistingObject = true;
                resolvedEntry = entry;
            }
            else
            {
                // First import — create new GameObject
                layerGo = new GameObject(layerName);
                Undo.RegisterCreatedObjectUndo(layerGo, "PSD Import");
                layerGo.transform.SetParent(parentTransform, false);
                createdCount++;
            }

            // Update-only visual block — for re-imports with mapping file present.
            // Updates sprite, text content, font size, and shadow color without touching RectTransform.
            if (isExistingObject)
            {
                // Image update
                if (layerType == "image")
                {
                    Image img = layerGo.GetComponent<Image>();
                    if (img != null)
                    {
                        string spritePath = csvFolder + "/" + filename;
                        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                        if (sprite != null)
                        {
                            img.sprite = sprite;
                            img.raycastTarget = false;
                            // Apply change back to prefab asset if this GO lives inside a nested prefab
                            ApplyComponentOverrideToPrefab(img, resolvedEntry);
                        }
                    }
                }
                // Text update
                if (layerType == "text")
                {
                    Text txt = layerGo.GetComponentInChildren<Text>();
                    if (txt != null)
                    {
                        bool textChanged = false;
                        if (!string.IsNullOrEmpty(textContent)) { txt.text = textContent; textChanged = true; }
                        float fs;
                        if (!string.IsNullOrEmpty(fontSizeStr) && float.TryParse(fontSizeStr,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out fs))
                        { txt.fontSize = Mathf.RoundToInt(fs); textChanged = true; }
                        if (!string.IsNullOrEmpty(textColorStr))
                        {
                            Color textCol;
                            string hexTextColor = textColorStr.StartsWith("#") ? textColorStr : "#" + textColorStr;
                            if (ColorUtility.TryParseHtmlString(hexTextColor, out textCol))
                            { txt.color = textCol; textChanged = true; }
                        }
                        if (!string.IsNullOrEmpty(textAlignStr))
                        { txt.alignment = ParseTextAnchor(textAlignStr); textChanged = true; }
                        if (textChanged)
                            ApplyComponentOverrideToPrefab(txt, resolvedEntry);
                    }
                }
                // Shadow update
                if (!string.IsNullOrEmpty(shadowColorStr))
                {
                    Color c;
                    string hex = shadowColorStr.StartsWith("#") ? shadowColorStr : "#" + shadowColorStr;
                    if (ColorUtility.TryParseHtmlString(hex, out c))
                    {
                        var shadow = layerGo.GetComponentInChildren<UIShadow>();
                        if (shadow != null)
                        {
                            shadow.effectColor = c;
                            ApplyComponentOverrideToPrefab(shadow, resolvedEntry);
                        }
                    }
                }
                // Record scene path and skip RectTransform setup — DO NOT touch position/size
                if (layerGo != null)
                {
                    ScenePathInfo info = GetScenePath(layerGo.transform);
                    createdLayerEntries[layerName] = new LayerMappingEntry
                    {
                        layerName      = layerName,
                        scenePath      = info.scenePath,
                        prefabRoot     = info.prefabRoot,
                        prefabAssetPath = info.prefabAssetPath
                    };
                }
                continue;
            }
            // else: fall through to full component + RectTransform create path (unchanged from Phase 2)

            // Add component by layer type
            if (layerType == "image")
            {
                Image img = layerGo.AddComponent<Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;

                // Sprite lookup
                string spritePath = csvFolder + "/" + filename;
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                if (sprite == null)
                {
                    Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(spritePath);
                    if (tex != null)
                        Debug.LogWarning("PSD Import: '" + filename + "' found but not imported as Sprite. Change Texture Type to 'Sprite (2D and UI)' in Inspector.");
                    else
                        Debug.LogWarning("PSD Import: Sprite not found: " + spritePath);
                    spriteMissCount++;
                }
                else
                {
                    img.sprite = sprite;
                }
            }
            else if (layerType == "text")
            {
                Text txt = layerGo.AddComponent<Text>();
                txt.font = GetBuiltinFont();
                txt.raycastTarget = false;
                txt.text = !string.IsNullOrEmpty(textContent) ? textContent : layerName;
                // Rect trong CSV là bounds ink của chữ trong PS (sát glyph). Font Unity rộng hơn
                // một chút là Wrap/Truncate mặc định sẽ bẻ dòng hoặc cắt mất chữ → cho overflow
                // và canh theo alignment của paragraph PS (point text canh giữa rect là đúng tâm).
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                txt.verticalOverflow   = VerticalWrapMode.Overflow;
                txt.alignment          = ParseTextAnchor(textAlignStr);
                // Set font size from PSD
                float fontSize;
                if (!string.IsNullOrEmpty(fontSizeStr) && float.TryParse(fontSizeStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fontSize))
                    txt.fontSize = Mathf.RoundToInt(fontSize);
                // Set text fill color from PSD
                if (!string.IsNullOrEmpty(textColorStr))
                {
                    Color textCol;
                    string hexTextColor = textColorStr.StartsWith("#") ? textColorStr : "#" + textColorStr;
                    if (ColorUtility.TryParseHtmlString(hexTextColor, out textCol))
                        txt.color = textCol;
                }
                // PSD stroke colour -> UIShadow. The GO is bare, so the component has to be
                // added here; without it the stroke column in the CSV would be dropped.
                if (!string.IsNullOrEmpty(shadowColorStr))
                {
                    Color shadowCol;
                    string hexColor = shadowColorStr.StartsWith("#") ? shadowColorStr : "#" + shadowColorStr;
                    if (ColorUtility.TryParseHtmlString(hexColor, out shadowCol))
                        layerGo.AddComponent<UIShadow>().effectColor = shadowCol;
                }
            }
            else
            {
                Debug.LogWarning("PSD Import: Unknown layer_type '" + layerType + "' for layer '" + layerName + "' — skipping component.");
            }

            // RectTransform setup — set anchors FIRST, then sizeDelta, then anchoredPosition
            // layerGo is never replaced now - every layer keeps the GO created above
            if (layerGo == null) continue;
            RectTransform rt = layerGo.GetComponent<RectTransform>();
            if (rt == null) rt = layerGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot     = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(layerW, layerH);
            // PSD origin: top-left, Y down. Unity Canvas origin: center, Y up.
            // anchoredPosition = center of layer relative to canvas center.
            float unityX = layerX + layerW / 2f - canvasWidth  / 2f;
            float unityY = -(layerY + layerH / 2f - canvasHeight / 2f);

            rt.anchoredPosition = new Vector2(unityX, unityY);
            Debug.Log("PSD Import [" + layerName + "] psd=(" + layerX + "," + layerY + " " + layerW + "x" + layerH + ") unity=(" + unityX + "," + unityY + ") canvas=" + canvasWidth + "x" + canvasHeight);

            // Record scene path for mapping file
            if (layerGo != null)
            {
                ScenePathInfo info = GetScenePath(layerGo.transform);
                createdLayerEntries[layerName] = new LayerMappingEntry
                {
                    layerName       = layerName,
                    scenePath       = info.scenePath,
                    prefabRoot      = info.prefabRoot,
                    prefabAssetPath = info.prefabAssetPath
                };
            }
        }

        // -------------------------------------------------------------------------
        // 14. Post-import — refresh AssetDatabase, log summary, select Canvas
        // -------------------------------------------------------------------------

        // Build combined mapping: group GOs + layer GOs (group key theo tên lá để khớp mapping cũ)
        var allMappedEntries = new Dictionary<string, LayerMappingEntry>();
        foreach (var kvp in groupObjects)
        {
            if (kvp.Value != null)
            {
                string leaf = GetLeafName(kvp.Key);
                ScenePathInfo info = GetScenePath(kvp.Value.transform);
                allMappedEntries[leaf] = new LayerMappingEntry
                {
                    layerName       = leaf,
                    scenePath       = info.scenePath,
                    prefabRoot      = info.prefabRoot,
                    prefabAssetPath = info.prefabAssetPath
                };
            }
        }
        foreach (var kvp in createdLayerEntries)
            allMappedEntries[kvp.Key] = kvp.Value;

        WriteMappingFile(mappingSystemPath, canvasWidth, canvasHeight, allMappedEntries);

        AssetDatabase.Refresh();
        Debug.Log("PSD Import complete: " + createdCount + " GameObjects created, " + spriteMissCount + " sprites missing.");
        Selection.activeGameObject = canvas.gameObject;
    }

    // -------------------------------------------------------------------------
    // MenuItem validate — enables item only when a .csv is selected
    // -------------------------------------------------------------------------

    [MenuItem(MenuPath, true)]
    static bool ValidateImportCsv()
    {
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        return !string.IsNullOrEmpty(path) &&
               Path.GetExtension(path).Equals(".csv", System.StringComparison.OrdinalIgnoreCase);
    }

    // -------------------------------------------------------------------------
    // Remap menu — scan Canvas by name, rebuild mapping with scene paths
    // -------------------------------------------------------------------------

    [MenuItem(RemapMenuPath)]
    static void RemapLayers()
    {
        string csvAssetPath = AssetDatabase.GetAssetPath(Selection.activeObject);
        string systemPath   = Path.GetFullPath(csvAssetPath);
        string[] lines = File.ReadAllLines(systemPath);

        if (lines.Length < 2)
        {
            Debug.LogError("PSD Remap: CSV has no layer rows.");
            return;
        }

        string csvFolder         = Path.GetDirectoryName(csvAssetPath).Replace('\\', '/');
        string mappingSystemPath = Path.GetFullPath(Path.Combine(csvFolder, "layers_mapping.json"));

        // Read canvas size from first data row
        string[] firstCols = ParseCsvLine(lines[1]);
        float canvasW = firstCols.Length > 8 ? float.Parse(firstCols[8], System.Globalization.CultureInfo.InvariantCulture) : 0;
        float canvasH = firstCols.Length > 9 ? float.Parse(firstCols[9], System.Globalization.CultureInfo.InvariantCulture) : 0;

        // Collect CSV layer names for adding new layers not yet in the mapping
        var csvLayerNames = new List<string>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            string[] cols = ParseCsvLine(lines[i]);
            if (cols.Length < 2) continue;
            string name = cols[1]; // ParseCsvLine already strips quotes
            if (!string.IsNullOrEmpty(name))
                csvLayerNames.Add(name);
        }

        // Read existing mapping entries
        List<LayerMappingEntry> existingEntries = ReadMappingEntries(mappingSystemPath);

        var newMapping = new Dictionary<string, LayerMappingEntry>();
        int kept    = 0;
        int removed = 0;
        int added   = 0;

        if (existingEntries != null)
        {
            // Verify each existing entry by resolving the GO.
            // - Found → keep, recompute all path fields (covers moves/renames already applied by watcher)
            // - Not found → the GO was deleted → remove from mapping.
            foreach (LayerMappingEntry entry in existingEntries)
            {
                GameObject go = ResolveGameObject(entry);
                if (go != null)
                {
                    ScenePathInfo info = GetScenePath(go.transform);
                    newMapping[entry.layerName] = new LayerMappingEntry
                    {
                        layerName       = entry.layerName,
                        scenePath       = info.scenePath,
                        prefabRoot      = info.prefabRoot,
                        prefabAssetPath = info.prefabAssetPath
                    };
                    kept++;
                }
                else
                {
                    Debug.LogWarning("PSD Remap: '" + entry.layerName + "' at '" + entry.scenePath + "' not found in scene — removing.");
                    removed++;
                }
            }
        }

        // Add new CSV layers that have no mapping entry yet (e.g. layers added to the PSD
        // after the first import). Search Canvas by original layer name.
#if UNITY_2022_2_OR_NEWER
        Canvas canvas = Object.FindFirstObjectByType<Canvas>();
#else
        Canvas canvas = Object.FindObjectOfType<Canvas>();
#endif
        if (canvas != null)
        {
            var goByName = new Dictionary<string, GameObject>();
            CollectAllChildren(canvas.transform, goByName);

            foreach (string layerName in csvLayerNames)
            {
                if (!newMapping.ContainsKey(layerName) && goByName.ContainsKey(layerName))
                {
                    ScenePathInfo info = GetScenePath(goByName[layerName].transform);
                    newMapping[layerName] = new LayerMappingEntry
                    {
                        layerName       = layerName,
                        scenePath       = info.scenePath,
                        prefabRoot      = info.prefabRoot,
                        prefabAssetPath = info.prefabAssetPath
                    };
                    added++;
                }
            }
        }

        WriteMappingFile(mappingSystemPath, canvasW, canvasH, newMapping);
        AssetDatabase.Refresh();

        Debug.Log("PSD Remap complete: " + kept + " kept, " + added + " added, " + removed + " removed. File: " + mappingSystemPath);
        EditorUtility.DisplayDialog("Remap Complete",
            kept    + " entries kept\n" +
            added   + " new layers added\n" +
            removed + " deleted objects removed",
            "OK");
    }

    [MenuItem(RemapMenuPath, true)]
    static bool ValidateRemapLayers()
    {
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        return !string.IsNullOrEmpty(path) &&
               Path.GetExtension(path).Equals(".csv", System.StringComparison.OrdinalIgnoreCase);
    }

    // -------------------------------------------------------------------------
    // Clean Up PSD Text Files — delete exported PSD image files for text layers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Reads the selected CSV, collects the filename of every row where layer_type == "text",
    /// then deletes those image files from the same folder as the CSV.
    ///
    /// Background: the JSX exporter writes a flat image file for every layer including text
    /// layers. After import those images are replaced by text prefab instances and are no
    /// longer needed. This menu item removes them so the project stays clean.
    /// </summary>
    [MenuItem(CleanupMenuPath)]
    static void CleanUpPsdTextFiles()
    {
        string csvAssetPath = AssetDatabase.GetAssetPath(Selection.activeObject);
        string systemPath   = Path.GetFullPath(csvAssetPath);
        string[] lines      = File.ReadAllLines(systemPath);

        if (lines.Length < 2)
        {
            Debug.LogError("PSD Cleanup: CSV has no layer rows.");
            return;
        }

        string csvFolder = Path.GetDirectoryName(csvAssetPath).Replace('\\', '/');

        // Collect filenames for text layers (col 0 = filename, col 2 = layer_type)
        var textFiles = new List<string>();
        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            string[] cols = ParseCsvLine(lines[i]);
            if (cols.Length < 3) continue;
            string filename  = cols[0]; // ParseCsvLine already strips quotes
            string layerType = cols[2];
            if (layerType == "text" && !string.IsNullOrEmpty(filename))
                textFiles.Add(filename);
        }

        if (textFiles.Count == 0)
        {
            EditorUtility.DisplayDialog("Clean Up PSD Text Files", "No text layer files found in CSV.", "OK");
            return;
        }

        // Confirm before deleting
        bool confirm = EditorUtility.DisplayDialog(
            "Clean Up PSD Text Files",
            "Delete " + textFiles.Count + " PSD text image file(s) from:\n" + csvFolder + "\n\nThis cannot be undone.",
            "Delete",
            "Cancel"
        );
        if (!confirm) return;

        int deleted = 0;
        int missing = 0;
        foreach (string filename in textFiles)
        {
            string assetPath = csvFolder + "/" + filename;
            // AssetDatabase.LoadMainAssetAtPath returns null when the asset does not exist
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
            {
                bool ok = AssetDatabase.DeleteAsset(assetPath);
                if (ok) deleted++;
                else    Debug.LogWarning("PSD Cleanup: Failed to delete '" + assetPath + "'");
            }
            else
            {
                missing++;
            }
        }

        AssetDatabase.Refresh();
        Debug.Log("PSD Cleanup: " + deleted + " text image file(s) deleted, " + missing + " already missing.");
        EditorUtility.DisplayDialog("Clean Up Complete",
            deleted + " file(s) deleted\n" + missing + " file(s) already missing",
            "OK");
    }

    [MenuItem(CleanupMenuPath, true)]
    static bool ValidateCleanUpPsdTextFiles()
    {
        string path = AssetDatabase.GetAssetPath(Selection.activeObject);
        return !string.IsNullOrEmpty(path) &&
               Path.GetExtension(path).Equals(".csv", System.StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Builtin legacy font for text layers. A bare AddComponent&lt;Text&gt; leaves font null
    /// and Unity then draws nothing at all, so every text layer needs one assigned.
    /// </summary>
    private static Font s_BuiltinFont;

    private static Font GetBuiltinFont()
    {
        if (s_BuiltinFont != null) return s_BuiltinFont;
        s_BuiltinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (s_BuiltinFont == null)
            s_BuiltinFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
        if (s_BuiltinFont == null)
            Debug.LogWarning("PSD Import: no builtin font found - text layers will render blank until a font is assigned.");
        return s_BuiltinFont;
    }

    // -------------------------------------------------------------------------
    // Group hierarchy helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Key nhóm cha của một dòng CSV: cột group_path (15, "A/B/C") nếu CSV mới có,
    /// không thì cột parent_group (3) của CSV cũ. Rỗng = layer nằm trực tiếp dưới Canvas.
    /// </summary>
    private static string GetGroupKey(string[] cols)
    {
        if (cols.Length > 15)
        {
            string path = cols[15].Trim().Trim('/');
            if (!string.IsNullOrEmpty(path)) return path;
            // CSV mới nhưng group_path rỗng: layer nằm ngay dưới artboard → thuộc Canvas.
            // (parent_group lúc này là tên artboard, không phải group.)
            return "";
        }
        return cols[3];
    }

    /// <summary>Tên group lá của một group key ("A/B/C" → "C").</summary>
    private static string GetLeafName(string groupKey)
    {
        int slash = groupKey.LastIndexOf('/');
        return slash >= 0 ? groupKey.Substring(slash + 1) : groupKey;
    }

    /// <summary>Tên node bọc toàn bộ output import (skill merge-psd-ui tìm node này để ghép rồi xoá).</summary>
    private const string PsdRootName = "psd";

    /// <summary>
    /// Node gốc cho lần import đầu. CSV mới (có group_path): mọi layer đi vào một node bọc tên
    /// <see cref="PsdRootName"/>, anchor TÂM canvas, size = artboard — con anchor tâm node này nên
    /// toạ độ (0,0) = tâm artboard, không phụ thuộc rect Canvas. Artboard cao hơn reference của
    /// CanvasScaler (màn scroll thiết kế full nội dung) thì dời node xuống để MÉP TRÊN artboard
    /// trùng mép trên màn — HUD/tiêu đề ở đầu thiết kế rơi đúng đầu màn, phần dưới tràn ra ngoài
    /// là phần cuộn. Nếu hoạ sĩ đã bọc sẵn mọi layer trong một group tên "psd" thì dùng luôn
    /// group đó (tránh psd/psd). CSV cũ (14 cột, parent_group = tên artboard): giữ hành vi cũ,
    /// group tên artboard nằm thẳng dưới Canvas.
    /// </summary>
    private static Transform GetOrCreateImportRoot(Canvas canvas, List<string[]> layerRows,
        float canvasWidth, float canvasHeight, Dictionary<string, GameObject> groupObjects)
    {
        bool newFormat = layerRows[0].Length > 15;
        if (!newFormat)
            return canvas.transform;

        bool allUnderPsdGroup = true;
        foreach (string[] cols in layerRows)
        {
            string key = GetGroupKey(cols);
            string top = string.IsNullOrEmpty(key) ? "" : key.Split('/')[0];
            if (top != PsdRootName) { allUnderPsdGroup = false; break; }
        }
        if (allUnderPsdGroup)
            return canvas.transform; // GetOrCreateGroupChain sẽ tạo "psd" như group thường

        var rootGo = new GameObject(PsdRootName);
        Undo.RegisterCreatedObjectUndo(rootGo, "PSD Import");
        rootGo.transform.SetParent(canvas.transform, false);
        var rootRt = rootGo.AddComponent<RectTransform>();
        rootRt.anchorMin = new Vector2(0.5f, 0.5f);
        rootRt.anchorMax = new Vector2(0.5f, 0.5f);
        rootRt.pivot     = new Vector2(0.5f, 0.5f);
        rootRt.sizeDelta = new Vector2(canvasWidth, canvasHeight);

        float offsetY = 0f;
        var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
        if (scaler != null && scaler.referenceResolution.y > 0f && canvasHeight > scaler.referenceResolution.y)
            offsetY = -(canvasHeight - scaler.referenceResolution.y) / 2f;
        rootRt.anchoredPosition = new Vector2(0f, offsetY);
        if (offsetY != 0f)
            Debug.Log("PSD Import: artboard " + canvasWidth + "x" + canvasHeight + " cao hơn reference "
                      + scaler.referenceResolution.y + " -> node '" + PsdRootName + "' dời y=" + offsetY
                      + " để mép trên artboard trùng mép trên màn.");

        // Ghi vào groupObjects để mapping có entry "psd" (re-import resolve được node gốc).
        groupObjects[PsdRootName] = rootGo;
        return rootGo.transform;
    }

    /// <summary>
    /// Tạo (hoặc lấy) chuỗi group GO lồng nhau cho <paramref name="groupKey"/> ("A/B/C" →
    /// Canvas/A/B/C), mỗi tầng là RectTransform stretch full parent. Cache theo path đầy đủ
    /// trong <paramref name="groupObjects"/>. Trả về GO của tầng cuối.
    /// </summary>
    private static GameObject GetOrCreateGroupChain(Transform root, string groupKey,
        Dictionary<string, GameObject> groupObjects)
    {
        GameObject existing;
        if (groupObjects.TryGetValue(groupKey, out existing))
            return existing;

        string[] segments = groupKey.Split('/');
        Transform parent = root;
        string path = "";
        GameObject current = null;
        for (int s = 0; s < segments.Length; s++)
        {
            string segment = segments[s];
            if (string.IsNullOrEmpty(segment)) continue;
            path = path.Length == 0 ? segment : path + "/" + segment;

            if (!groupObjects.TryGetValue(path, out current))
            {
                current = new GameObject(segment);
                Undo.RegisterCreatedObjectUndo(current, "PSD Import");
                current.transform.SetParent(parent, false);
                RectTransform grpRt = current.AddComponent<RectTransform>();
                grpRt.anchorMin = Vector2.zero;
                grpRt.anchorMax = Vector2.one;
                grpRt.offsetMin = Vector2.zero;
                grpRt.offsetMax = Vector2.zero;
                groupObjects[path] = current;
            }
            parent = current.transform;
        }
        return current;
    }

    /// <summary>
    /// Map alignment paragraph của Photoshop (left/center/right/justify*) sang TextAnchor
    /// hàng giữa. Rỗng hoặc lạ → MiddleCenter.
    /// </summary>
    private static TextAnchor ParseTextAnchor(string psAlign)
    {
        switch ((psAlign ?? "").Trim().ToLowerInvariant())
        {
            case "left":  return TextAnchor.MiddleLeft;
            case "right": return TextAnchor.MiddleRight;
            default:      return TextAnchor.MiddleCenter;
        }
    }

    /// <summary>
    /// Collects all GameObjects in the subtree of <paramref name="parent"/> into a name→GO dictionary.
    /// If multiple GOs share a name, the last one wins.
    /// </summary>
    private static void CollectAllChildren(Transform parent, Dictionary<string, GameObject> result)
    {
        foreach (Transform child in parent)
        {
            result[child.name] = child.gameObject;
            CollectAllChildren(child, result);
        }
    }

    // -------------------------------------------------------------------------
    // Sprite import settings configurator
    // -------------------------------------------------------------------------

    /// <summary>
    /// Ensures every image file referenced in the CSV is imported as a Sprite with
    /// Full Rect mesh, Remove PSD Matte enabled, and ASTC 6x6 for Android and iOS.
    /// Only re-imports files whose settings differ from the target values.
    /// </summary>
    // Import settings every PSD/PNG element must carry to be usable as UI sprite art.
    // Values mirror the art assets already shipped in this project - change them here,
    // not per asset, so a re-import can never drift from the project standard.
    private const int   SpritePixelsPerUnit   = 100;
    private const uint  SpriteExtrudeEdges    = 1;
    private const int   PlatformMaxSize       = 2048;
    private const int   PlatformCompressorQuality = 100;   // "Best"

    /// <summary>
    /// Forces the project-standard sprite import settings on every element file the CSV
    /// references, for the default platform plus the Android and iOS overrides.
    /// Files already matching are skipped so a re-import does not reimport the world.
    /// </summary>
    private static void ConfigureSpriteImportSettings(string csvFolder, IEnumerable<string> filenames)
    {
        foreach (string filename in filenames)
        {
            string assetPath = csvFolder + "/" + filename;
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                // Expected for layers whose art was de-duplicated to a shared library
                // asset living outside this folder - those keep their own settings.
                Debug.LogWarning("PSD Import: Cannot configure sprite settings - asset not found in AssetDatabase: " + assetPath);
                continue;
            }

            TextureImporterSettings texSettings = new TextureImporterSettings();
            importer.ReadTextureSettings(texSettings);

            // psdRemoveMatte has no public API - reach it through SerializedObject.
            SerializedObject so = new SerializedObject(importer);
            so.Update();
            SerializedProperty psdRemoveMatteProp = so.FindProperty("m_PSDRemoveMatte");
            bool currentPsdRemoveMatte = psdRemoveMatteProp != null && psdRemoveMatteProp.boolValue;

            TextureImporterPlatformSettings androidSettings = importer.GetPlatformTextureSettings(BuildTarget.Android.ToString());
            TextureImporterPlatformSettings iosSettings     = importer.GetPlatformTextureSettings(BuildTarget.iOS.ToString());

            bool defaultOk = importer.textureType         == TextureImporterType.Sprite
                          && importer.spriteImportMode    == SpriteImportMode.Single
                          && importer.spritePixelsPerUnit == SpritePixelsPerUnit
                          && texSettings.textureShape     == TextureImporterShape.Texture2D
                          && texSettings.spriteMeshType   == SpriteMeshType.Tight
                          && texSettings.spriteExtrude    == SpriteExtrudeEdges
                          && texSettings.spriteAlignment  == (int)SpriteAlignment.Center
                          && texSettings.spriteGenerateFallbackPhysicsShape
                          && importer.sRGBTexture
                          && importer.alphaSource         == TextureImporterAlphaSource.FromInput
                          && importer.alphaIsTransparency
                          && currentPsdRemoveMatte
                          && !importer.isReadable
                          && !importer.mipmapEnabled
                          && importer.wrapMode            == TextureWrapMode.Clamp
                          && importer.filterMode          == FilterMode.Bilinear
                          && importer.anisoLevel          == 1;

            bool platformOk = PlatformSettingsOk(androidSettings) && PlatformSettingsOk(iosSettings)
                           && androidSettings.androidETC2FallbackOverride == AndroidETC2FallbackOverride.UseBuildSettings;

            if (defaultOk && platformOk)
                continue;  // Already correct - skip the reimport.

            // Everything below goes through ONE TextureImporterSettings write.
            // Mixing the two APIs is a trap: TextureImporterSettings carries its own
            // copy of textureType, so calling SetTextureSettings with a struct read
            // before `importer.textureType = Sprite` silently reverts it to Default
            // and the asset never becomes a Sprite.
            texSettings.textureType         = TextureImporterType.Sprite;
            texSettings.spriteMode          = (int)SpriteImportMode.Single;
            texSettings.spritePixelsPerUnit = SpritePixelsPerUnit;
            texSettings.textureShape        = TextureImporterShape.Texture2D;
            texSettings.spriteMeshType      = SpriteMeshType.Tight;
            texSettings.spriteExtrude       = SpriteExtrudeEdges;
            texSettings.spriteAlignment     = (int)SpriteAlignment.Center;
            texSettings.spriteGenerateFallbackPhysicsShape = true;
            texSettings.sRGBTexture         = true;
            texSettings.alphaSource         = TextureImporterAlphaSource.FromInput;
            texSettings.alphaIsTransparency = true;
            texSettings.readable            = false;
            texSettings.mipmapEnabled       = false;
            texSettings.wrapMode            = TextureWrapMode.Clamp;
            texSettings.filterMode          = FilterMode.Bilinear;
            texSettings.aniso               = 1;
            importer.SetTextureSettings(texSettings);

            // m_PSDRemoveMatte qua SerializedObject: PHẢI Update() lại SAU SetTextureSettings. Snapshot
            // `so` ở trên được chụp trước khi đổi settings → ApplyModifiedProperties trên snapshot cũ
            // ghi lại textureType=Default/spriteMode=0 đè lên toàn bộ setting Sprite vừa set, asset
            // reimport xong vẫn là Texture thường và LoadAssetAtPath<Sprite> trả null (64/64 sprite
            // "missing" ở screen_shop 2026-09-11).
            if (psdRemoveMatteProp != null)
            {
                so.Update();
                psdRemoveMatteProp = so.FindProperty("m_PSDRemoveMatte");
                if (psdRemoveMatteProp != null)
                {
                    psdRemoveMatteProp.boolValue = true;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            androidSettings = importer.GetPlatformTextureSettings(BuildTarget.Android.ToString());
            ApplyPlatformSettings(androidSettings);
            androidSettings.androidETC2FallbackOverride = AndroidETC2FallbackOverride.UseBuildSettings;
            importer.SetPlatformTextureSettings(androidSettings);

            iosSettings = importer.GetPlatformTextureSettings(BuildTarget.iOS.ToString());
            ApplyPlatformSettings(iosSettings);
            importer.SetPlatformTextureSettings(iosSettings);

            importer.SaveAndReimport();
            Debug.Log("PSD Import: Configured sprite import settings for " + assetPath);
        }
    }

    /// <summary>ASTC 6x6 at 2048 max, Mitchell resize, best compressor quality.</summary>
    private static void ApplyPlatformSettings(TextureImporterPlatformSettings settings)
    {
        settings.overridden         = true;
        settings.maxTextureSize     = PlatformMaxSize;
        settings.format             = TextureImporterFormat.ASTC_6x6;
        settings.resizeAlgorithm    = TextureResizeAlgorithm.Mitchell;
        settings.compressionQuality = PlatformCompressorQuality;
    }

    private static bool PlatformSettingsOk(TextureImporterPlatformSettings settings)
    {
        return settings.overridden
            && settings.maxTextureSize     == PlatformMaxSize
            && settings.format             == TextureImporterFormat.ASTC_6x6
            && settings.resizeAlgorithm    == TextureResizeAlgorithm.Mitchell
            && settings.compressionQuality == PlatformCompressorQuality;
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Counts the number of GameObjects in the subtree rooted at <paramref name="t"/>
    /// whose names appear in <paramref name="names"/>.
    /// </summary>
    private static int CountMatchingChildren(Transform t, HashSet<string> names)
    {
        int count = names.Contains(t.name) ? 1 : 0;
        foreach (Transform child in t)
            count += CountMatchingChildren(child, names);
        return count;
    }

    /// <summary>
    /// Appends to <paramref name="result"/> every GameObject in the subtree rooted at
    /// <paramref name="t"/> whose name is present in <paramref name="names"/>.
    /// </summary>
    private static void CollectMatchingChildren(Transform t, HashSet<string> names, List<GameObject> result)
    {
        if (names.Contains(t.name))
            result.Add(t.gameObject);
        foreach (Transform child in t)
            CollectMatchingChildren(child, names, result);
    }

    /// <summary>
    /// Tokenizes a single CSV line, respecting RFC 4180 double-quoted fields.
    /// Quoted fields have their surrounding quotes stripped; the content is returned as-is
    /// (embedded commas inside quotes become part of the field value).
    /// </summary>
    private static string[] ParseCsvLine(string line)
    {
        var fields = new List<string>();
        int i = 0;
        while (i <= line.Length)
        {
            if (i == line.Length)
            {
                // Trailing empty field after a final comma
                fields.Add("");
                break;
            }
            if (line[i] == '"')
            {
                // Quoted field — read until closing quote
                int start = i + 1;
                int end = start;
                while (end < line.Length && line[end] != '"')
                    end++;
                fields.Add(line.Substring(start, end - start));
                i = end + 1; // skip closing quote
                // Skip optional comma separator
                if (i < line.Length && line[i] == ',')
                    i++;
            }
            else
            {
                // Unquoted field — read until comma
                int start = i;
                while (i < line.Length && line[i] != ',')
                    i++;
                fields.Add(line.Substring(start, i - start).Trim());
                if (i < line.Length)
                    i++; // skip comma
                else
                    break;
            }
        }
        return fields.ToArray();
    }

    /// <summary>
    /// Removes surrounding double-quote characters added by csvQuote() in the JSX script.
    /// e.g. "\"layer_name\"" → "layer_name"
    /// </summary>
    private static string StripQuotes(string s)
    {
        s = s.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[s.Length - 1] == '"')
            return s.Substring(1, s.Length - 2);
        return s;
    }

    /// <summary>
    /// Returns true if any immediate child of <paramref name="parent"/> has the given <paramref name="name"/>.
    /// </summary>
    private static bool ChildExists(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Result of GetScenePath — contains all three path fields needed by LayerMappingEntry.
    /// </summary>
    private struct ScenePathInfo
    {
        public string scenePath;
        public string prefabRoot;
        public string prefabAssetPath;
    }

    /// <summary>
    /// Computes scene path info for a Transform.
    ///
    /// If the GO (or any of its ancestors) is a prefab instance root, the innermost
    /// such root is used as the anchor:
    ///   - prefabRoot      = full scene path to that root GO
    ///   - scenePath       = path from below the root down to t (exclusive of root name)
    ///                       If t IS the root, scenePath = t.name
    ///   - prefabAssetPath = Unity project-relative path to the .prefab asset
    ///
    /// For plain scene GOs (no prefab ancestor):
    ///   - prefabRoot      = ""
    ///   - prefabAssetPath = ""
    ///   - scenePath       = full hierarchy path from scene root (legacy behavior)
    /// </summary>
    private static ScenePathInfo GetScenePath(Transform t)
    {
        // Walk up to find the innermost prefab instance root
        Transform innermostPrefabRoot = null;
        Transform cur = t;
        while (cur != null)
        {
            if (PrefabUtility.IsAnyPrefabInstanceRoot(cur.gameObject))
            {
                innermostPrefabRoot = cur;
                break; // stop at the first (innermost) root found walking upward
            }
            cur = cur.parent;
        }

        if (innermostPrefabRoot == null)
        {
            // Plain scene GO — build full path from root (legacy behavior)
            string fullPath = t.name;
            Transform c = t.parent;
            while (c != null)
            {
                fullPath = c.name + "/" + fullPath;
                c = c.parent;
            }
            return new ScenePathInfo { scenePath = fullPath, prefabRoot = "", prefabAssetPath = "" };
        }

        // Build full scene path to the prefab root
        string prefabRootPath = innermostPrefabRoot.name;
        Transform rc = innermostPrefabRoot.parent;
        while (rc != null)
        {
            prefabRootPath = rc.name + "/" + prefabRootPath;
            rc = rc.parent;
        }

        // Build relative path from below the prefab root to t
        // If t == innermostPrefabRoot, the relative path is just the root's own name
        string relPath;
        if (t == innermostPrefabRoot)
        {
            relPath = t.name;
        }
        else
        {
            relPath = t.name;
            Transform walker = t.parent;
            while (walker != null && walker != innermostPrefabRoot)
            {
                relPath = walker.name + "/" + relPath;
                walker = walker.parent;
            }
            // walker == innermostPrefabRoot at this point; relPath is the child path below the root
        }

        string assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(innermostPrefabRoot.gameObject);
        return new ScenePathInfo
        {
            scenePath       = relPath,
            prefabRoot      = prefabRootPath,
            prefabAssetPath = assetPath ?? ""
        };
    }

    /// <summary>
    /// Resolves a LayerMappingEntry to a live GameObject in the scene.
    ///
    /// If prefabRoot is non-empty (nested prefab entry):
    ///   1. Find the prefab root GO via GameObject.Find(prefabRoot)
    ///   2. Navigate to the child via Transform.Find(scenePath)
    ///
    /// If prefabRoot is empty (legacy / plain scene entry):
    ///   - Fall back to GameObject.Find(scenePath)
    ///
    /// Returns null and logs a warning if resolution fails.
    /// </summary>
    private static GameObject ResolveGameObject(LayerMappingEntry entry)
    {
        if (!string.IsNullOrEmpty(entry.prefabRoot))
        {
            // Two-step prefab resolution
            GameObject rootGo = GameObject.Find(entry.prefabRoot);
            if (rootGo == null)
            {
                Debug.LogWarning("[PSD Import] Prefab root not found: " + entry.prefabRoot);
                return null;
            }
            // If the entry IS the prefab root itself, scenePath == root name — return root directly
            if (entry.scenePath == rootGo.name)
                return rootGo;

            Transform child = rootGo.transform.Find(entry.scenePath);
            if (child == null)
            {
                Debug.LogWarning("[PSD Import] Child not found in prefab: " + entry.prefabRoot + "/" + entry.scenePath);
                return null;
            }
            return child.gameObject;
        }

        // Legacy: full scene path resolution (backward-compatible with old mapping files that have no prefabRoot)
        // JsonUtility deserializes missing fields as empty string, so old files work automatically.
        return GameObject.Find(entry.scenePath);
    }

    /// <summary>
    /// After updating a component on a GO that lives inside a nested prefab instance,
    /// records the property modification and applies it back to the prefab asset.
    ///
    /// Uses ApplyObjectOverride (per-component) rather than ApplyPrefabInstance (entire instance)
    /// to avoid accidentally promoting unrelated scene overrides (position, scale, etc.).
    ///
    /// Skipped when prefabRoot is empty (plain scene GO — no prefab to apply to).
    /// </summary>
    private static void ApplyComponentOverrideToPrefab(Component component, LayerMappingEntry entry)
    {
        if (entry == null || string.IsNullOrEmpty(entry.prefabRoot)) return;
        if (string.IsNullOrEmpty(entry.prefabAssetPath)) return;

        s_IsApplyingOverrides = true;
        try
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            PrefabUtility.ApplyObjectOverride(component, entry.prefabAssetPath, InteractionMode.AutomatedAction);
        }
        finally
        {
            s_IsApplyingOverrides = false;
        }
    }

    /// <summary>
    /// Serializes a dictionary of LayerMappingEntry objects to layers_mapping.json.
    /// Entries carry full path info: scenePath, prefabRoot, prefabAssetPath.
    /// </summary>
    private static void WriteMappingFile(string systemPath, float canvasW, float canvasH,
        Dictionary<string, LayerMappingEntry> entryMap)
    {
        var entries = new List<LayerMappingEntry>(entryMap.Values);
        var file = new LayerMappingFile
        {
            importDate   = System.DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            canvasWidth  = canvasW,
            canvasHeight = canvasH,
            layers       = entries
        };
        File.WriteAllText(systemPath, JsonUtility.ToJson(file, true));
    }

    /// <summary>
    /// Reads layers_mapping.json and returns the list of LayerMappingEntry objects,
    /// or null if the file does not exist.
    ///
    /// Backward-compatible: JsonUtility deserializes missing prefabRoot / prefabAssetPath
    /// fields as empty string, so old mapping files continue to work via the legacy
    /// GameObject.Find(scenePath) path in ResolveGameObject.
    /// </summary>
    private static List<LayerMappingEntry> ReadMappingEntries(string systemPath)
    {
        if (!File.Exists(systemPath))
            return null;
        string json = File.ReadAllText(systemPath);
        LayerMappingFile loaded = JsonUtility.FromJson<LayerMappingFile>(json);
        if (loaded == null || loaded.layers == null)
            return null;
        var result = new List<LayerMappingEntry>();
        foreach (LayerMappingEntry e in loaded.layers)
            if (!string.IsNullOrEmpty(e.layerName) && !string.IsNullOrEmpty(e.scenePath))
                result.Add(e);
        return result;
    }

}

/// <summary>
/// Serializable container written to layers_mapping.json alongside the CSV after every import.
/// </summary>
[System.Serializable]
public class LayerMappingFile
{
    public string importDate;
    public float  canvasWidth;
    public float  canvasHeight;
    public List<LayerMappingEntry> layers;
}

/// <summary>
/// One entry per created GameObject: records the layer name, scene path info,
/// and optional prefab anchor fields for nested-prefab resolution.
///
/// prefabRoot and prefabAssetPath are optional (empty = plain scene GO, legacy behavior).
/// Old mapping files without these fields are loaded with empty strings by JsonUtility —
/// backward-compatible with the existing GameObject.Find(scenePath) resolution path.
/// </summary>
[System.Serializable]
public class LayerMappingEntry
{
    public string layerName;
    public string scenePath;      // Full scene path (no prefab) OR relative path below prefab root
    public string prefabRoot;     // Full scene path to innermost prefab instance root (empty if not in prefab)
    public string prefabAssetPath; // Unity project-relative path to .prefab asset (empty if not in prefab)
}

/// <summary>
/// Listens for GameObject renames in the Hierarchy and automatically updates all
/// layers_mapping.json files in the project so that re-imports still resolve correctly.
///
/// Flow:
///   1. User selects a GameObject → cache its instance ID and name.
///   2. User renames it → EditorApplication.hierarchyChanged fires.
///   3. Watcher detects the old name differs from the new name.
///   4. Scans all layers_mapping.json files in Assets/ for matching layerName entries.
///   5. Updates their scenePath, prefabRoot, and prefabAssetPath to the new values and saves.
/// </summary>
[UnityEditor.InitializeOnLoad]
public static class PsdMappingWatcher
{
    private static int    _cachedId;
    private static string _cachedName;

    static PsdMappingWatcher()
    {
        UnityEditor.Selection.selectionChanged    += OnSelectionChanged;
        UnityEditor.EditorApplication.hierarchyChanged += OnHierarchyChanged;
    }

    private static void OnSelectionChanged()
    {
        GameObject go = UnityEditor.Selection.activeGameObject;
        if (go != null)
        {
            _cachedId   = go.GetInstanceID();
            _cachedName = go.name;
        }
        else
        {
            _cachedId   = 0;
            _cachedName = null;
        }
    }

    private static void OnHierarchyChanged()
    {
        if (_cachedId == 0 || string.IsNullOrEmpty(_cachedName)) return;

        // Look up the cached GO by instance ID
        Object obj = UnityEditor.EditorUtility.InstanceIDToObject(_cachedId);
        GameObject go = obj as GameObject;
        if (go == null) return;

        // No name change — nothing to do
        if (go.name == _cachedName) return;

        string oldName = _cachedName;

        // Update cache so further renames on the same object keep working
        _cachedName = go.name;

        UpdateAllMappingFiles(oldName, go.transform);
    }

    /// <summary>
    /// Finds every layers_mapping.json in the project and updates any entry whose
    /// layerName matches <paramref name="oldLayerName"/> with freshly computed path info
    /// (scenePath, prefabRoot, prefabAssetPath) from the current transform state.
    /// This correctly handles both the renamed GO itself and renaming the prefab root GO.
    /// </summary>
    private static void UpdateAllMappingFiles(string oldLayerName, Transform renamedTransform)
    {
        // Compute the new path info for the renamed GO
        ScenePathInfo newInfo = ComputeScenePath(renamedTransform);

        string[] guids = UnityEditor.AssetDatabase.FindAssets("layers_mapping");
        foreach (string guid in guids)
        {
            string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            if (!assetPath.EndsWith("layers_mapping.json",
                    System.StringComparison.OrdinalIgnoreCase)) continue;

            string systemPath = System.IO.Path.GetFullPath(assetPath);
            string json = System.IO.File.ReadAllText(systemPath);
            LayerMappingFile mapping = JsonUtility.FromJson<LayerMappingFile>(json);
            if (mapping == null || mapping.layers == null) continue;

            bool changed = false;
            foreach (LayerMappingEntry entry in mapping.layers)
            {
                if (entry.layerName == oldLayerName)
                {
                    entry.scenePath       = newInfo.scenePath;
                    entry.prefabRoot      = newInfo.prefabRoot;
                    entry.prefabAssetPath = newInfo.prefabAssetPath;
                    changed = true;
                }
            }

            if (changed)
            {
                System.IO.File.WriteAllText(systemPath, JsonUtility.ToJson(mapping, true));
                UnityEditor.AssetDatabase.ImportAsset(assetPath);
                Debug.Log("PSD Mapping: '" + oldLayerName + "' renamed → paths updated (scenePath='" + newInfo.scenePath + "', prefabRoot='" + newInfo.prefabRoot + "')");
            }
        }
    }

    /// <summary>
    /// Duplicates the GetScenePath logic from PsdLayerImporter as a static helper
    /// accessible to PsdMappingWatcher without requiring an instance.
    /// </summary>
    private struct ScenePathInfo
    {
        public string scenePath;
        public string prefabRoot;
        public string prefabAssetPath;
    }

    private static ScenePathInfo ComputeScenePath(Transform t)
    {
        // Find innermost prefab instance root
        Transform innermostPrefabRoot = null;
        Transform cur = t;
        while (cur != null)
        {
            if (PrefabUtility.IsAnyPrefabInstanceRoot(cur.gameObject))
            {
                innermostPrefabRoot = cur;
                break;
            }
            cur = cur.parent;
        }

        if (innermostPrefabRoot == null)
        {
            string fullPath = t.name;
            Transform c = t.parent;
            while (c != null)
            {
                fullPath = c.name + "/" + fullPath;
                c = c.parent;
            }
            return new ScenePathInfo { scenePath = fullPath, prefabRoot = "", prefabAssetPath = "" };
        }

        string prefabRootPath = innermostPrefabRoot.name;
        Transform rc = innermostPrefabRoot.parent;
        while (rc != null)
        {
            prefabRootPath = rc.name + "/" + prefabRootPath;
            rc = rc.parent;
        }

        string relPath;
        if (t == innermostPrefabRoot)
        {
            relPath = t.name;
        }
        else
        {
            relPath = t.name;
            Transform walker = t.parent;
            while (walker != null && walker != innermostPrefabRoot)
            {
                relPath = walker.name + "/" + relPath;
                walker = walker.parent;
            }
        }

        string assetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(innermostPrefabRoot.gameObject);
        return new ScenePathInfo
        {
            scenePath       = relPath,
            prefabRoot      = prefabRootPath,
            prefabAssetPath = assetPath ?? ""
        };
    }
}

/// <summary>
/// Listens for prefab asset saves (via AssetPostprocessor) and automatically
/// re-syncs any layers_mapping.json that references the saved prefab via prefabAssetPath.
///
/// This means developers do not need to press "Remap PSD Layers" after editing and
/// saving a prefab — the mapping is updated automatically.
///
/// Guard: skipped when PsdLayerImporter.s_IsApplyingOverrides is true to prevent
/// an infinite loop caused by ApplyObjectOverride triggering a re-import.
/// </summary>
public class PsdPrefabAssetPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths)
    {
        // Guard against re-entrant calls triggered by ApplyObjectOverride during import
        if (PsdLayerImporter.s_IsApplyingOverrides)
            return;

        // Collect prefab paths that were saved/re-imported
        var changedPrefabs = new List<string>();
        foreach (string path in importedAssets)
            if (path.EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase))
                changedPrefabs.Add(path);

        if (changedPrefabs.Count == 0)
            return;

        // Find all layers_mapping.json files in the project
        string[] guids = AssetDatabase.FindAssets("layers_mapping");
        foreach (string guid in guids)
        {
            string mappingAssetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (!mappingAssetPath.EndsWith("layers_mapping.json",
                    System.StringComparison.OrdinalIgnoreCase)) continue;

            string mappingSystemPath = Path.GetFullPath(mappingAssetPath);
            string json = File.ReadAllText(mappingSystemPath);
            LayerMappingFile mapping = JsonUtility.FromJson<LayerMappingFile>(json);
            if (mapping == null || mapping.layers == null) continue;

            bool changed = false;
            foreach (LayerMappingEntry entry in mapping.layers)
            {
                if (string.IsNullOrEmpty(entry.prefabAssetPath)) continue;

                // Check if this entry's prefab was among those saved
                bool prefabChanged = false;
                foreach (string prefabPath in changedPrefabs)
                {
                    if (string.Equals(entry.prefabAssetPath, prefabPath,
                            System.StringComparison.OrdinalIgnoreCase))
                    {
                        prefabChanged = true;
                        break;
                    }
                }
                if (!prefabChanged) continue;

                // Resolve the GO and recompute its path
                GameObject rootGo = GameObject.Find(entry.prefabRoot);
                if (rootGo == null) continue;

                Transform child = null;
                if (entry.scenePath == rootGo.name)
                {
                    child = rootGo.transform;
                }
                else
                {
                    Transform found = rootGo.transform.Find(entry.scenePath);
                    if (found != null)
                        child = found;
                }
                if (child == null) continue;

                // Recompute via PsdLayerImporter's GetScenePath by re-resolving from the live hierarchy
                // We call PsdMappingWatcher's internal helper indirectly through the GO's transform.
                // Since ScenePathInfo is private, we rebuild the path here inline.
                Transform innermostRoot = null;
                Transform cur = child;
                while (cur != null)
                {
                    if (PrefabUtility.IsAnyPrefabInstanceRoot(cur.gameObject))
                    {
                        innermostRoot = cur;
                        break;
                    }
                    cur = cur.parent;
                }

                if (innermostRoot == null) continue; // no longer in a prefab — skip

                string prefabRootPath = innermostRoot.name;
                Transform rc = innermostRoot.parent;
                while (rc != null)
                {
                    prefabRootPath = rc.name + "/" + prefabRootPath;
                    rc = rc.parent;
                }

                string relPath;
                if (child == innermostRoot)
                {
                    relPath = child.name;
                }
                else
                {
                    relPath = child.name;
                    Transform walker = child.parent;
                    while (walker != null && walker != innermostRoot)
                    {
                        relPath = walker.name + "/" + relPath;
                        walker = walker.parent;
                    }
                }

                string newAssetPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(innermostRoot.gameObject) ?? "";

                entry.scenePath       = relPath;
                entry.prefabRoot      = prefabRootPath;
                entry.prefabAssetPath = newAssetPath;
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(mappingSystemPath, JsonUtility.ToJson(mapping, true));
                AssetDatabase.ImportAsset(mappingAssetPath);
                Debug.Log("[PSD Mapping] Auto-synced mapping for prefab: " + string.Join(", ", changedPrefabs.ToArray()));
            }
        }
    }
}
