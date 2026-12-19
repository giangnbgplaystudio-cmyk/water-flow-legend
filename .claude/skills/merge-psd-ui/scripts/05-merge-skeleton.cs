// unity_execute_code — SKELETON of the merge script (STEP 4). Run in ONE GO: LoadPrefabContents → edit → SaveAsPrefabAsset(out ok)
// → Unload. Each block below is a pattern used for real; delete the blocks you don't need, fill numbers from the STEP 1/3 mapping table.
// Coordinate convention: S = canvas reference system (screen centre (0,0), = anchoredPosition of the psd child).
// To place under parent P: C = S − (centre of P in S) — measure P's centre with 03-render-prefab.cs, do NOT guess.
// Naming: every new/renamed node is PascalCase, no underscores, role suffix (Btn/Txt/Group/Icon) — see SKILL.md.
if (Application.isPlaying) return "PLAYING - abort";
var PREFAB_PATH = "Assets/Resources/UI/Popups/<Name>Box.prefab";   // popup Base (BoxFactory path "UI/Popups/<Name>Box")
var root = UnityEditor.PrefabUtility.LoadPrefabContents(PREFAB_PATH);
var sb = new System.Text.StringBuilder(); bool ok = false;
try
{
    var center = new Vector2(0.5f, 0.5f);
    var psd = root.transform.Find("psd");
    Sprite S(string n) { return psd.Find(n).GetComponent<UnityEngine.UI.Image>().sprite; }
    // ---- helpers
    // Write a private/[SerializeField] field (including fields declared in a base class) — FindProperty null ⇒ wrong name or code not compiled yet.
    void SetProp(Component c, string prop, System.Action<UnityEditor.SerializedProperty> set)
    {
        var so = new UnityEditor.SerializedObject(c); var p = so.FindProperty(prop);
        if (p == null) { sb.Append($"!! prop {prop} not found on {c.GetType().Name}\n"); return; }
        set(p); so.ApplyModifiedPropertiesWithoutUndo();
    }
    // Get a component by type NAME — for internal classes / other assemblies (UILocalize, UIButtonSound, Box…).
    Component GetByName(Transform t, string typeName) { foreach (var c in t.GetComponents<Component>()) if (c != null && c.GetType().Name == typeName) return c; return null; }
    // Create a plain Image (NOT a nested prefab) — centre anchor, pos in the parent's system.
    RectTransform MakeImg(string name, Transform parent, Sprite spr, Vector2 pos, Vector2 size, int sibling)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = center; rt.pivot = center; rt.anchoredPosition = pos; rt.sizeDelta = size;
        var im = go.GetComponent<UnityEngine.UI.Image>(); im.sprite = spr; im.raycastTarget = false; im.type = UnityEngine.UI.Image.Type.Simple;
        if (sibling >= 0) go.transform.SetSiblingIndex(sibling);
        return rt;
    }
    // Shared Base templates (Assets/01_Base/Res/Templates): Text, Button (+ variants ButtonBlue/ButtonYellow), CurrencyBar.
    // Every Txt/Btn/currency bar is an INSTANCE (PrefabUtility.InstantiatePrefab) — NOT Object.Instantiate (loses the template link).
    const string TPL = "Assets/01_Base/Res/Templates/";
    GameObject Tpl(string name, Transform parent, string nodeName, Vector2 pos, Vector2 size)
    {
        var go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(TPL + name + ".prefab"), parent);
        go.name = nodeName;   // PascalCase + role suffix
        var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = rt.pivot = center; rt.anchoredPosition = pos; rt.sizeDelta = size;
        return go;
    }
    // Text = instance of the Text template; override only content/size/colour/outline. Single-line text keeps the template's Overflow on both axes.
    UnityEngine.UI.Text MakeText(string name, Transform parent, string content, int size, Color color, Color outline, Vector2 pos, Vector2 rect)
    {
        var t = Tpl("Text", parent, name, pos, rect).GetComponent<UnityEngine.UI.Text>();
        t.text = content; t.fontSize = size; t.color = color;
        var ol = t.GetComponent<UnityEngine.UI.Outline>(); if (outline.a == 0) ol.enabled = false; else ol.effectColor = outline;
        return t;
    }

    var container = root.transform.Find("<path to the BaseBox mainPanel, e.g. Content>") as RectTransform;

    // ---- A. Object with an Animator: do NOT move the root node (the clip writes anchoredPosition) — move a CHILD by the offset
    //      offset = psd centre (S) − anim rest centre (S). Flat art with the moving parts baked in ⇒ disable the old parts.
    var hero = container.Find("<Hero>") as RectTransform;
    var heroArt = hero.Find("<Art>") as RectTransform;
    heroArt.anchorMin = heroArt.anchorMax = center; heroArt.pivot = center; heroArt.anchoredPosition = new Vector2(/*dx*/0, /*dy*/0); heroArt.sizeDelta = new Vector2(/*w*/0, /*h*/0);
    var heroImg = heroArt.Find("<Body>").GetComponent<UnityEngine.UI.Image>(); heroImg.sprite = S("<psd_hero>"); heroImg.type = UnityEngine.UI.Image.Type.Simple; heroImg.preserveAspect = true;
    // hero.Find("<BakedPart>").gameObject.SetActive(false);

    // ---- B. New static decor (glow/sparkle) — plain Image, PascalCase name, sibling BEFORE the hero so it draws below
    // MakeImg("Glow", container, S("glow"), new Vector2(sx, sy + offsetY), new Vector2(w, h), 0);

    // ---- C. Title: keep the Txt node (Text template instance, UILocalize + Outline), swap the frame sprite + text style per psd
    // var title = container.Find("<TitleGroup>") as RectTransform; title.anchoredPosition = ...; title.sizeDelta = ...;
    // var tt = title.Find("<TitleTxt>").GetComponent<UnityEngine.UI.Text>(); tt.fontSize = 77; tt.resizeTextForBestFit = false; tt.color = ...; tt.horizontalOverflow = HorizontalWrapMode.Overflow;
    // var ol = tt.GetComponent<UnityEngine.UI.Outline>(); if (ol != null) ol.effectColor = navy;   // text outline = shadow_color in layers.csv
    // Old frame not in the psd ⇒ Image.enabled = false.

    // ---- D. Existing button (Button/ButtonBlue/ButtonYellow template instance): keep components, change only rect + sprite + text style + icon
    // var btn = container.Find("<ContinueBtn>") as RectTransform; btn.anchoredPosition = ...; btn.sizeDelta = new Vector2(455,173);
    // var th = btn.Find("<Label>").GetComponent<UnityEngine.UI.Text>(); th.fontSize = 72; th.resizeTextMaxSize = 72; th.horizontalOverflow = HorizontalWrapMode.Overflow;

    // ---- E. Runtime views (lists/rewards spawned from an INACTIVE child template or a prefab like RewardElement): edit the template, don't create instances
    // var cell = container.Find("<RewardGroup>/<Item>"); cell.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 144; ...
    // The parent's GridLayoutGroup cellSize / RectMask2D must be tall enough for the new icon, or it gets clipped.

    // ---- F. NEW Text/Button/currency bar = template INSTANCE (helpers Tpl/MakeText above). Editing the template updates every screen.
    // Text: var tx = MakeText("RewardTxt", holder, "+50", 62, Color.white, new Color(0.23f,0.16f,0.1f), new Vector2(40,2), new Vector2(200,100));
    //   Static text → add UILocalize (UILocalizeFirstUpper if the key value is UPPERCASE but you want "Continue"); text the Box fills at runtime → NO localize:
    //   var loc = tx.gameObject.AddComponent(System.Type.GetType("UILocalizeFirstUpper, Assembly-CSharp")); SetProp(loc, "key", p => p.stringValue = "s_continue");
    // Button: pick the template by face colour — "Button" (green) / "ButtonBlue" / "ButtonYellow":
    //   var nb = Tpl("ButtonBlue", container, "X2Btn", new Vector2(244.5f,-457.5f), new Vector2(435,193));
    //   var lb = nb.transform.Find("Label").GetComponent<UnityEngine.UI.Text>(); lb.text = "x2 Coins";
    //   Face differs from the template → nb.GetComponent<UnityEngine.UI.Image>().sprite = S("<psd_btn>") (+ type/color = white);
    //   extra icons (AdsIcon, CoinIcon) = plain Image as a CHILD of the button; icon-only button (close X) → Label.SetActive(false).
    //   wire onClick in the Box's OnAwake via [SerializeField] — no persistent listeners.
    // Currency bar: Tpl("CurrencyBar", container, "CurrencyBar", <PSD bg centre − (23.5,0.5)>, new Vector2(265,110));
    // Replace an existing PLAIN Text/Button node with an instance: copy rect + text/size/colour/outline (+ Shadow, UILocalize), move the children
    //   to the instance, DestroyImmediate the old node, then rewire the Box fields that pointed at it (block G) — scan for MISSING afterwards.

    // ---- G. Box (BaseBox subclass): point sprite refs at the new art; a ref with no matching art ⇒ null (say so in the report);
    //      a new block-F node the Box needs ⇒ add a [SerializeField] to <Name>Box.cs (compile first), then assign:
    // var ctrl = GetByName(root.transform, "<Name>Box");
    // SetProp(ctrl, "<field>", p => p.objectReferenceValue = <new component>);

    // ---- H. Delete the psd node, then save. Always use the out-ok overload and verify on disk afterwards.
    UnityEngine.Object.DestroyImmediate(psd.gameObject);
    UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, PREFAB_PATH, out ok);
    sb.Append("SAVE ok=").Append(ok).Append('\n');
}
finally { UnityEditor.PrefabUtility.UnloadPrefabContents(root); }
return sb.ToString();
