// unity_execute_code — list every curve of the AnimationClips: which child path, which property, value range.
// Used in STEP 3 when the real object has an Animator: which node the animation writes (do NOT move it — move a CHILD),
// the rest position of the idle clip to compute the offset, and which parts can be disabled when the new art bakes them.
var CLIPS = new[] {
    "Assets/<...>/<idle>.anim",
    "Assets/<...>/<init>.anim",
};
var sb = new System.Text.StringBuilder();
foreach (var p in CLIPS)
{
    var clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimationClip>(p);
    if (clip == null) { sb.Append("NOT FOUND ").Append(p).Append('\n'); continue; }
    sb.Append($"== {clip.name} len={clip.length} loop={clip.isLooping}\n");
    foreach (var b in UnityEditor.AnimationUtility.GetCurveBindings(clip))
    {
        var c = UnityEditor.AnimationUtility.GetEditorCurve(clip, b);
        float mn = float.MaxValue, mx = float.MinValue;
        foreach (var k in c.keys) { mn = Mathf.Min(mn, k.value); mx = Mathf.Max(mx, k.value); }
        sb.Append($"  '{b.path}' {b.type.Name}.{b.propertyName} keys={c.length} [{mn:0.##}..{mx:0.##}]\n");
    }
    foreach (var b in UnityEditor.AnimationUtility.GetObjectReferenceCurveBindings(clip))
        sb.Append($"  REF '{b.path}' {b.type.Name}.{b.propertyName}\n");
}
// Read the controller: default state + which clip
// var ctrl = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>("Assets/<...>.controller");
return sb.ToString();
