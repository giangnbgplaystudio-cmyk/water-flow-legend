// unity_execute_code — STEP 6: open the real popup in Play mode through Base UI (BoxFactory), then dump the runtime state.
// Tool sequence: unity_play_mode play (from LoadingScene_Main) → poll until READY_SCENE is the active scene and
// BoxController exists → run this script → wait ~2s (open anim) → run the DUMP PART at the end → unity_screenshot_game →
// unity_play_mode stop. Do NOT call Assets/Refresh during Play. Do NOT modify the dev's save data.
//
// The Box is found by reflection on its type NAME (scans every assembly), so no using/asmdef needed. Open it the way Base does:
// static Setup() (→ BoxFactory.Get<T>(PATH_RESOURCE)) then Show(...). Show with parameters (e.g. SpongeWinBox.Show(level,
// coin, chestFrom, chestTo, chestMax)) → fill SHOW_ARGS in order; null = call BaseBox's parameterless Show().
var BOX_TYPE    = "<Name>Box";                 // class name, with namespace if needed, e.g. "SpongeWinBox" / "SettingBox"
var SHOW_ARGS   = (object[])null;              // vd new object[]{ 5, 120, 0, 1, 3 } cho SpongeWinBox
var READY_SCENE = "GamePlay";                  // scene that must be active before opening (gameplay popups need GamePlayController)

var sb = new System.Text.StringBuilder();
var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
sb.Append("scene=").Append(active).Append(" playing=").Append(Application.isPlaying).Append('\n');
if (!Application.isPlaying) return sb.Append("NOT PLAYING").ToString();
if (!string.IsNullOrEmpty(READY_SCENE) && active != READY_SCENE) return sb.Append("NOT READY — poll again later (do not Show over the loading screen)").ToString();

System.Type box = null;
foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
{
    box = a.GetType(BOX_TYPE);
    if (box == null) foreach (var t in a.GetTypes()) if (t.Name == BOX_TYPE) { box = t; break; }
    if (box != null) break;
}
if (box == null) return sb.Append("box type not found: ").Append(BOX_TYPE).ToString();

var setup = box.GetMethod("Setup", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, System.Type.EmptyTypes, null);
if (setup == null) return sb.Append("no static Setup() on ").Append(BOX_TYPE).ToString();
var inst = setup.Invoke(null, null);
if (inst == null) return sb.Append("Setup() returned null — prefab missing under Resources/UI/Popups?").ToString();

var n = SHOW_ARGS == null ? 0 : SHOW_ARGS.Length;
System.Reflection.MethodInfo show = null;
foreach (var m in box.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
    if (m.Name == "Show" && m.GetParameters().Length == n) { show = m; break; }
if (show == null) return sb.Append("no Show with ").Append(n).Append(" params on ").Append(BOX_TYPE).ToString();
show.Invoke(inst, SHOW_ARGS);
sb.Append("Show invoked: ").Append(BOX_TYPE).Append(".Setup().Show(").Append(n).Append(" args)\n");
return sb.ToString();

// ---- DUMP PART — run as a SECOND script after ~2s (wait for the open anim). The BoxFactory instance is named "<Name>Box(Clone)":
// GameObject scr = null; foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>()) if (go.name.StartsWith("<Name>Box") && go.scene.IsValid() && go.activeInHierarchy) { scr = go; break; }
// if (scr == null) return "box instance not found";
// var an = scr.transform.Find("<.../Hero>")?.GetComponent<Animator>(); if (an) { var st = an.GetCurrentAnimatorStateInfo(0); /* st.IsName("<Idle>") */ }
// var corners = new Vector3[4]; var rootRt = scr.transform as RectTransform;
// foreach (var r in scr.GetComponentsInChildren<RectTransform>(true)) { r.GetWorldCorners(corners); /* print centre/size in canvas units: convert to S via rootRt */ }
// Missing key: Localization.Get returns the key ITSELF (e.g. "s_reward") + LogWarning "Localization key not found" →
// foreach (var tx in scr.GetComponentsInChildren<UnityEngine.UI.Text>(true)) if (tx.text.StartsWith("s_") || tx.text.StartsWith("btn_")) sb.Append("MISSING KEY: ").Append(tx.text).Append('\n');
