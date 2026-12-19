# Flow Legends: VFX, audio and hose feel (recovered values)

Sources: `extract/unity_data/assets/bin/Data/data.unity3d` (UnityPy raw MonoBehaviour bytes, field layout taken from `extract/il2cpp_dump/dump.cs`), `exported/prefabs/segment_p_{1,2,3}_mbdata.json`, `extract_ripped/ExportedProject/Assets`, `extract/il2cpp_dump/stringliteral.json`.
Tags: **RECOVERED** means the value was read from the shipped data. **ESTIMATED** means it is inferred, because method bodies are not disassembled.

## 1. Hose feel

### HoseTweenSettings (resources.assets pid 413657, referenced by Data_Hose)
The ripped `MonoBehaviour/HoseTweenSettings.asset` has no fields, so the values were decoded from the raw bytes (988 B, 0 bytes left over). Copy-paste form: `FLHoseTweenSettings` in `Assets/02_Gameplay/Deploy/View/FLVfxAudio.cs`.

| field | value |
|---|---|
| movementDuration | **0.5** |
| movementCurve | 4 keys: (0,0) (0.26,1) (0.74,-1) (1,0), a one-cycle sine wobble |
| movementDistance | **0.015** |
| dangleDuration | **7.0** |
| dangleCurve | 18 keys, damped oscillation around 1.0: 0→1.47→0.35→1.20→0.40→1.14→…→1.00 at t=9.77 |
| dangleTargetValue | **0.55** |
| dangleInertiaReduceCoeff | **11.0** |
| dangleCurveVertical | 6 keys: (0,0) (0.232,1.002) (0.407,-0.804) (0.600,0.466) (0.784,-0.188) (1,0) |
| verticalDangleTargetValue | **0.3** |
| hitTargetValue | **0.4** |
| hitAnimationCurve | (0,0, tan 2.264) → (1,1, tan 0.223), a fast ease-out |
| hitTweenDuration | **0.18** |

HoseTweener constants (dump.cs): `HalfAngle = 5`, **`ConnectionDuration = 0.25`**, which is the snap-to-coupler tween time.
HoseMovementHandler: `FingerFollowCoeff = 0.22` (const). Serialized **`returnTime = 0.6`** and `boundAngle = 0` on every hose in P_1..P_3. returnTime is the return-to-rest tween time. Its ease is not serialized (ESTIMATED: OutCubic, already in code).
FollowingNode: `AutoRotationSpeed = 0.96`, `BoundAngle = 10` (consts). `MinDistance` is 0.1 on the main hose and 0.05 on one hose in P_1. `MaxDistance` is 0.3.
HoseConnector: `timeForDisconnect` comes from Data_Hose.timerForDisconnect = 0.7.

### Data_Hose (resources.assets 413743, raw)
`hoseTweenSettings` → 413657 · `movementType = 3 (WorldOffset)` · `baseFingerOffset = 2.7` · `offsetBeforeConnect = 2.5` · `connectorDefaultHeight = 0.35` · `isAutoRotateEnabled = true` · **`autoRotateRadius = 5.0`** · `timerForDisconnect = 0.7` · `atlassForConnected` → tex 901 · **`hoseMovementOffset = (0, 2.5)`**.
autoRotateRadius and hoseMovementOffset are not in FLConstants yet.

### ElasticRopeController / CorrugatedHose (segment_p_*_mbdata.json)
| | main `CorrugatedHose` | `CorrugatedHose_Small*` |
|---|---|---|
| meshSegmentsCount | 210 | **130** |
| NodesCount | 8 | 8 |
| Mass | 0 | 0 |
| StepLength | 0.001 | **0.0001** |
| InertiaCoeff | 0.9 | 0.9 |
| largeRadius / smallRadius | 0.7 / 0.5 | **0.65 / 0.45** |
| realToAverageLerpCoeff | 0.7 | **1.0** |
| blowLerpCoeff | 0.95 | **1.0** |
| maxStartDirectionOffset | 2.5 | **3.5** |
| SplinePrecission | 30 | **20** |
| isGasHose | false | false |

FLCorrugatedHose defaults are the main-hose values. Make sure the builder writes the small-hose values per hose.
CorrugatedHose (min/maxDragDistance, per hose): P_1 main 2/6, P_1 small(1) 2/8, P_2 main 5/10, P_2 small 2/10 and 3/10, P_2 small(1) 4/9, P_3 small 3/9, small(1) 3/5, small(3) 3/6. Every hose has `minOffsetFromStart = 1.2`, `isLengthDynamic = true` and `dynamicLengthMultiplier = 0.45`.
No gravity, stiffness or segment-spring fields exist in the dump. The rope is a node-chain spline (NodesCount, StepLength, InertiaCoeff, Mass) and not a physics rope.

### Hose particles (HoseParticleSystem on `VFX_Bubbles_Hose` / `_Reverse`, three per hose)
| sprite | rate | scale | opacity | spawnRadius | trail |
|---|---|---|---|---|---|
| bubble (3416) | 10 | 0.25 | 0.4 | 0.5 | no |
| scene1_balloon_POP_core (2872) | 10 | 0.055 | 0.37 | 0.5 | no |
| scene1_balloon_POP_core | 10 | 0.07 | 0.3 | 0.45 | yes, mat empty_alpha_blended, 5 segments × 0.06 (HoseTrailParticle consts) |
The `_Reverse` copy has `reverse = true`. These bubbles travel along the hose spline. They are custom code, not Shuriken, so nothing was copied for them. The sprites are in `Res/VFX/FlowLegend/Sprites`.

## 2. Flow speed
- **`Data_Pipes.waterSpeed = 10.0`** (resources.assets 413753, raw). `WaterFlowController._waterSpeed` is non-serialized and is filled from this value. `FLConstants.WaterSpeed = 10` already matches.
- Applying it as `fill += dt * 10 / worldLength` is ESTIMATED. `_drainSpeed`, `_drainSpeedModifier` and `_finalConnectorCheckDelay` are runtime-only, with no recoverable value.
- PipeWaveSettings (shader wave anim): 413670 (used by P_1) speed **300**, frequency **16**. The other 5 assets are speed 390, frequency 7.
- HoseFlowViewHandler `WaveGap = 0.06` (const).
- Data_Pipes.keyPipeLiquidEffectColor = (1, 0.541, 1, 1). Data_Liquids water base = (0, 0.8865, 1, 1), light = (0.5747, 0.9906, 0.9725), variance 0.1.

## 3. VFX copied to `Assets/02_Gameplay/Res/VFX/FlowLegend/`
Prefabs (`Prefabs/`, original GUID and .meta) and their original runtime path:
| prefab | runtime use |
|---|---|
| VFX_Shower_Water | `"VFX/InGame/VFX_" + "Shower_" + liquid`, played when the final ShowerConnector gets water |
| VFX_Hose_Water / VFX_Pipe_Water | water spilling from an open hose or pipe end |
| VFX_Final_Bubbles | literal `Final_Bubbles` |
| VFX_PipeConnect_Water | `VFX/InGame/ConnectEffects/VFX_PipeConnect_Water`, connect burst |
| VFX_Connector_Preview_Connection | ring on the nearest target while dragging |
| VFX_ConnectorStar | HoseConnectorTweener.VFXStarEffect (blink) |
| VFX_Valve_Connection | valve |
| VFX_UI_Confetti_00 / _01, VFX_UI_Fiesta | `VFX/Ui/VFX_*`, win confetti. They are UI-space (root scale 100–200, UIParticle) and FLVfxAudio rescales them |
| VFX_Liquid_Particle | particle body of LiquidSource (Rigidbody2D, CircleCollider2D r=0.08, Liquid physicsMaterial2D, layer 4) |
| VFX_Bubbles_Water, VFX_Bubbles_Tank_Left, VFX_Bubbles_Tank_Right | **extracted** from Segment_P_1 (new GUIDs). Root localPosition was zeroed. Originals: Bubbles_Water (0.006, 2.05, -2.75), Tank_L/R (0,0,0) under their pipe |

Changes compared with the verbatim rip:
- Stripped MonoBehaviours whose scripts we do not have: LiquidSource (Shower, Hose, Pipe), FoamController (Final_Bubbles), LiquidParticle (Liquid_Particle), and missing-script UIParticle components (Confetti_01 ×3, Fiesta).
- Hose_Water and Pipe_Water had 6 sub-emitter refs into `GameObject/VFX_Test_Scene.prefab` (GlowImpact, Fizz), which is a 166k-line test scene. These refs are nulled. Asset refs to a non-child system never emit at runtime, so behaviour does not change.

LiquidSource values (raw, `VFX_Liquid` child), re-emitted by FLVfxAudio:
| source | rate | speed | angleVar | life | startScale→end | spawnRadius | addGravity |
|---|---|---|---|---|---|---|---|
| Shower_Water | 60 | 8 | 15 | **1.5** | 2.5→1.0 | 0.1 | 0 |
| Hose_Water | 60 | 8 | 15 | 0.9 | **2.0**→1.0 | 0.1 | 0 |
| Pipe_Water | 60 | 8 | 15 | 0.9 | 2.5→1.0 | 0.1 | 0 |
The original renders these particles through CameraLiquidRender (a metaball RT). That pass is not reproduced (ESTIMATED look).

All 47 dependencies were copied with their .meta files (Materials 13, Textures 17, Sprites 11, Meshes 4, 1 physicsMaterial2D, 1 shader). None of the referenced GUIDs were already in Assets/, and none are missing.

### Material → shader
The shaders are built-in. They ship in Unity 6 Built-in RP, so they need no port. The ripped .mat files reference them via `unity_builtin_extra`.
| shader (original name) | materials |
|---|---|
| Mobile/Particles/Alpha Blended (builtin 10721) | empty_alpha_blended, Weapon_MUZZLEFLASH_2_Add, VFX_Bubble_new, VFX_AlphaBlended, VFX_ChestStar_00, FxConfetti_color, FxConfetti_ribbon, Level_Common_Water_empty_alpha_blended |
| Mobile/Particles/Additive (builtin 10720) | empty_additive, VFX_Star_3_add, VFX_Particle_0_add, VFX_Trail_shine_0_add_0 |
| **Custom/LiquidParticle** (original, pid 2322) | LiquidParticle.mat. Ported 1:1 from the GLES3 blob into `Res/VFX/FlowLegend/Shaders/Custom_LiquidParticle.shader` (GUID kept). Blend One OneMinusSrcAlpha is ESTIMATED |
No copied material uses a `Playgendary/*` shader. `water_spheres.mat` (Playgendary/Playgendary_Unlit_Tex_Translation, not ported) was reachable only through VFX_Test_Scene, so it was not copied.

## 4. Audio
Full table: `Docs/FlowLegendReference/event_audio_map.csv`. It covers 38 gameplay events plus all 222 SoundManager keys. The SoundManager MB (sharedassets0 #604) holds an Odin `Dictionary<string, SoundConfig>`. Clip, volume, pitch and loop come from each SoundConfig's raw bytes.
| event | clip | vol | loop |
|---|---|---|---|
| drag hose (key `hose`) | gofra_loop | 1 | yes |
| grab voice | male_voice_small_reaction_gofra_take_02..08 | 1 | no |
| hose to hose hit | gofra_collision | 1 | no |
| connect (key `pop`, ESTIMATED mapping) | Pop | 1 | no |
| water flowing | Water | **0.7** | yes |
| pipe filled | tube_full_up_01..05 | **0.7** | no |
| shower | Shower | **0.6** | no |
| valve | red_valve | 0.6 | no |
| win | confetti_drop, popup_confetti_result, popup_perfect, music_win_result (loop) | 1 | |
| fail | lose (+ lose_background_ambience) | 1 | no |
| button | **Click01** (UiSoundSettings DefaultButton, taptic 4). Custom key click_ui | 1 | no |
Note: the builder currently uses `popmp_connect_good/bad` (pump connect sounds) for hose connect and fail. The original keys for those are `popmp_*` from the pump levels.

Copied into `Res/Audio/FlowLegend` (from `exported/audio`, `__pid` suffix removed): Shower, popup_perfect, lose, click_ui, Click01, confetti_drop, popup_confetti_result, tube_full_up_01..05, male_voice_small_reaction_gofra_take_02..08, music_win_result, win/lose_background_ambience, Star_left, Music_1, gofra_loop_full_02..05.

## 5. Hook points (FLVfxAudio, add one to the scene and assign fields)
- `FLLevelSegment.HandleInput` on press with `_drag` set: `PlayGrab()`. While pressed: `UpdateHoseDrag(pointer.position.ReadValue())`. On release with no target: `PlayHoseReturn()`. Or call `Bind(segment)` once and clear the segment's own clips.
- `FLLevelSegment.Connect`: `PlayHoseConnect(h.movableConnector.position)`. Snap tween 0.25 s (ConnectionDuration).
- `FLLevelSegment.UpdateFlow`:
  - First time any non-source pipe is reached: `StartWaterLoop()`.
  - When a pipe's fill reaches 1: `PlayPipeFilled()`.
  - When the final connector pipe fills: `PlayShower(finalConnector.position)`.
  - When a reached hose has `freeEnd.linked == null`: `StartHoseLeak(h.movableConnector)` / `StopLeak(...)`.
- `FLLevelSegment.Complete`: `PlaySegmentComplete(index)` + `PlayConfetti()`.
- `FLLevel` LevelCompleted / FLHud room window: `PlayLevelWin()`. Buttons: `PlayButtonClick()`.
- `FLCorrugatedHose.SnapTo`: tween over `FLHoseTweenSettings.ConnectionDuration`. `ReturnToRest` uses `returnTime 0.6`. Hit or bounce uses `HitAnimationCurve` × `HitTargetValue 0.4` over 0.18 s. Idle sway uses `DangleCurve` (7 s, target 0.55, inertia reduce 11) + `DangleCurveVertical` (target 0.3). Water push uses `MovementCurve` (0.5 s, distance 0.015).
