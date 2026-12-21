using System;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>
    /// Cross-slice requests of the Level Editor UI, so slices never call into each other's files. The requester calls the
    /// method; the owner of the target subscribes to the event (and unsubscribes in OnDisable). Owner: S0 (frozen).
    ///   FlashPaletteItem   : checklist "Chỉ cho tôi" (S4), context menu (S5a)  -> palette (S2) scrolls + flashes + starts placing
    ///   ScrollChecklistTo  : Scene error pin click (S5b)                         -> checklist (S4) expands + scrolls to the row
    ///   ShowLegend         : "? > Chú thích màu" (S1), empty-space menu (S5a)    -> legend overlay (S5a) opens
    ///   ShowShortcuts      : status bar "?" (S5a), "? > Phím tắt" (S1)          -> window (S1) shows the shortcut sheet
    ///   ShowInspector      : selection from Scene / checklist                     -> window (S1) switches 1-column mode to Thuộc tính
    ///   ReplayOnboarding   : "? > Hướng dẫn nhanh" (S1)                          -> onboarding (S1)
    /// </summary>
    public static class FLEditorHooks
    {
        public static event Action<string> PaletteFlashRequested;
        public static event Action<FLValidationMessage> ChecklistScrollRequested;
        public static event Action LegendRequested, ShortcutsRequested, InspectorRequested, OnboardingRequested;

        /// <summary>Spec name: FLLevelEditorWindow.FlashPaletteItem(pieceId). Returns false when no palette listens (window closed).</summary>
        public static bool FlashPaletteItem(string pieceId)
        {
            if (PaletteFlashRequested == null || string.IsNullOrEmpty(pieceId)) return false;
            PaletteFlashRequested(pieceId);
            return true;
        }

        public static void ScrollChecklistTo(FLValidationMessage m) => ChecklistScrollRequested?.Invoke(m);
        public static void ShowLegend() => LegendRequested?.Invoke();
        public static void ShowShortcuts() => ShortcutsRequested?.Invoke();
        public static void ShowInspector() => InspectorRequested?.Invoke();
        public static void ReplayOnboarding() => OnboardingRequested?.Invoke();

        // ------------------------------------------------------------------ shared settings (integration)
        const string PrefShowTechnical = "FL_LE_ShowTechnical";
        // keys the slices used before integration (S1 window, S3 inspector): read once so a GD's choice survives the merge
        static readonly string[] OldTechnicalKeys = { "FL_LE_ShowTech", "FL_LE_ShowTechData" };

        /// <summary>Raised when <see cref="ShowTechnical"/> changes (repaint the window and the Scene).</summary>
        public static event Action ShowTechnicalChanged;

        /// <summary>"? > Nâng cao > Hiện dữ liệu kỹ thuật": THE one setting for every panel (window, inspector, checklist):
        /// uid, tên kỹ thuật, toạ độ đầu ống, I091 rows, vùng với tới table, timings. EditorPrefs (survives restarts).</summary>
        public static bool ShowTechnical
        {
            get
            {
                if (!UnityEditor.EditorPrefs.HasKey(PrefShowTechnical))
                {
                    bool old = false;
                    foreach (var k in OldTechnicalKeys) old |= UnityEditor.EditorPrefs.GetBool(k, false);
                    UnityEditor.EditorPrefs.SetBool(PrefShowTechnical, old);
                }
                return UnityEditor.EditorPrefs.GetBool(PrefShowTechnical, false);
            }
            set
            {
                if (value == ShowTechnical) return;
                UnityEditor.EditorPrefs.SetBool(PrefShowTechnical, value);
                ShowTechnicalChanged?.Invoke();
                UnityEditor.SceneView.RepaintAll();
            }
        }
    }
}
