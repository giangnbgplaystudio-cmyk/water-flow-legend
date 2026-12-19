using System;
using System.Collections;
using UnityEngine;

namespace FlowLegend
{
    /// <summary>
    /// One Data_Levels entry: an ordered list of LevelSegments played one after another
    /// (Level1 / Bathroom_1 = Segment_P_1, Segment_P_2, Segment_P_3 — RECOVERED from Data_Levels).
    /// Only the current segment is active.
    /// </summary>
    public class FLLevel : MonoBehaviour
    {
        public int levelNumber = 1;
        public FLLevelSegment[] segments;
        [Tooltip("ESTIMATED: delay between segment completion and the next segment (reference video: PERFECT card ~1.5 s)")]
        public float nextSegmentDelay = 1.5f;

        public int CurrentIndex { get; private set; }
        public FLLevelSegment Current => segments != null && CurrentIndex < segments.Length ? segments[CurrentIndex] : null;
        public event Action<int> SegmentStarted;     // index
        public event Action<int> SegmentCompleted;   // index
        public event Action LevelCompleted;

        void Start()
        {
            for (int i = 0; i < segments.Length; i++) segments[i].gameObject.SetActive(false);
            StartSegment(0);
        }

        void StartSegment(int i)
        {
            CurrentIndex = i;
            var s = segments[i];
            s.gameObject.SetActive(true);
            s.Completed += OnSegmentCompleted;
            s.FitCamera();
            SegmentStarted?.Invoke(i);
        }

        /// <summary>false when a HUD shows the segment result card and calls Continue() from its CONTINUE button.</summary>
        [System.NonSerialized] public bool autoAdvance = true;

        void OnSegmentCompleted()
        {
            Current.Completed -= OnSegmentCompleted;
            StartCoroutine(AfterComplete());
        }

        IEnumerator AfterComplete()
        {
            yield return new WaitForSeconds(nextSegmentDelay);   // let the water reach the target before the card
            SegmentCompleted?.Invoke(CurrentIndex);
            if (autoAdvance) Continue();
        }

        public void Continue()
        {
            if (CurrentIndex + 1 < segments.Length)
            {
                Current.gameObject.SetActive(false);
                StartSegment(CurrentIndex + 1);
            }
            else LevelCompleted?.Invoke();
        }
    }
}
