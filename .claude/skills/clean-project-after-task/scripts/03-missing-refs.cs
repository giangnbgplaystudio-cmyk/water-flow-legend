// unity_execute_code (Edit mode) — after deleting, scan the prefabs/scenes the task touched for damage:
// missing scripts, and null object references on renderers/animators/images that a deletion could have caused.
// Fill ASSETS with the prefab/scene paths to check (prefabs are loaded, scenes are opened additively and closed).
var ASSETS = new[]{ "Assets/<Path>/<thing>.prefab" };

if (Application.isPlaying) return "run in Edit mode";
var sb = new System.Text.StringBuilder(); int problems = 0;
void Scan(GameObject root, string label) {
    foreach (var t in root.GetComponentsInChildren<Transform>(true)) {
        var go = t.gameObject; int missing = UnityEditor.GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
        if (missing > 0) { problems++; sb.Append($"  MISSING SCRIPT x{missing}: {label}/{UnityEditor.AnimationUtility.CalculateTransformPath(t, root.transform)}\n"); }
        var sr = go.GetComponent<SpriteRenderer>(); if (sr != null && sr.sprite == null) { problems++; sb.Append($"  null sprite: {label}/{UnityEditor.AnimationUtility.CalculateTransformPath(t, root.transform)}\n"); }
        if (sr != null && sr.sharedMaterial == null) { problems++; sb.Append($"  null material: {label}/{UnityEditor.AnimationUtility.CalculateTransformPath(t, root.transform)}\n"); }
        var an = go.GetComponent<Animator>(); if (an != null && an.runtimeAnimatorController == null) { problems++; sb.Append($"  null controller: {label}/{UnityEditor.AnimationUtility.CalculateTransformPath(t, root.transform)}\n"); }
        var img = go.GetComponent<UnityEngine.UI.Image>(); if (img != null && img.sprite == null && img.enabled && img.color.a > 0.01f) { sb.Append($"  note: Image without sprite (white quad) {label}/{UnityEditor.AnimationUtility.CalculateTransformPath(t, root.transform)}\n"); }
    }
    // animator controllers: every state has a motion, every clip binding resolves on this prefab
    foreach (var an in root.GetComponentsInChildren<Animator>(true)) {
        var ac = an.runtimeAnimatorController as UnityEditor.Animations.AnimatorController; if (ac == null) continue;
        foreach (var layer in ac.layers) foreach (var st in layer.stateMachine.states) {
            if (st.state.motion == null) { problems++; sb.Append($"  state without clip: {ac.name}/{layer.name}/{st.state.name}\n"); continue; }
            var clip = st.state.motion as AnimationClip; if (clip == null) continue;
            int bad = 0; foreach (var b in UnityEditor.AnimationUtility.GetCurveBindings(clip)) if (UnityEditor.AnimationUtility.GetAnimatedObject(an.gameObject, b) == null) bad++;
            if (bad > 0) { problems++; sb.Append($"  {bad} unresolved bindings: {ac.name}/{layer.name}/{st.state.name} ({clip.name})\n"); }
        }
    }
}
foreach (var path in ASSETS) {
    sb.Append("## ").Append(path).Append('\n');
    if (path.EndsWith(".unity")) {
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Additive);
        foreach (var go in scene.GetRootGameObjects()) Scan(go, go.name);
        UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene, true);
    } else {
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path); if (prefab == null) { problems++; sb.Append("  NOT FOUND\n"); continue; }
        Scan(prefab, prefab.name);
    }
}
sb.Insert(0, $"problems={problems}\n");
return sb.ToString();
