using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace FlowLegend
{
    /// <summary>
    /// Port of the original Character + CharacterAnimationController + CharacterEmotionsController.
    /// States/triggers/emotions/sounds RECOVERED from Data_PlumberStates (413727) / Data_GirlStates (413719),
    /// emotion texture tables from Plumber_/Girl_EmotionsSettings (413700) — see exported/unity/characters/*.json.
    /// </summary>
    public class FLCharacter : MonoBehaviour
    {
        public enum State { LevelStart, Idle, HosePickUp, HoseInHands, HoseConnected, SuccessfulFinish, UnsuccessfulFinish }

        [Serializable]
        public class StateData
        {
            public State state;
            public string animTrigger;            // single trigger ("" = keep current animation)
            public string[] animSequence;         // played one after another (isAnimationsSequence)
            public string[] animRandom;           // one picked at random (isRandomAnimations)
            public string emotion;
            public string[] emotionSequence;
            public string[] emotionRandom;
            public string[] sounds;               // random pick
            public string[] afterSounds;          // played after the first sound
        }

        [Serializable]
        public class Emotion
        {
            public string emotion;
            public Texture brows, mouth, pupil, eyelid, eyeball;
        }

        public Animator animator;
        public SkinnedMeshRenderer brows, mouth;
        public SkinnedMeshRenderer[] eyes;
        public StateData[] states;
        public Emotion[] emotions;
        public AudioSource voice;
        public AudioClip[] voiceClips;

        public State Current { get; private set; }
        StateData _data;
        int _seqIndex, _emoIndex;
        float _stateTime;
        readonly Dictionary<string, Emotion> _emo = new Dictionary<string, Emotion>();
        MaterialPropertyBlock _mpb;
        static readonly int MainTex = Shader.PropertyToID("_MainTex");
        static readonly int PupilTex = Shader.PropertyToID("_Pupil_tex");
        static readonly int EyelidTex = Shader.PropertyToID("_Eyelid_tex");
        static readonly int EyeballTex = Shader.PropertyToID("_Eyeball_tex");

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            if (emotions != null) foreach (var e in emotions) _emo[e.emotion] = e;
        }

        public void SetState(State s)
        {
            _data = null;
            if (states != null) foreach (var d in states) if (d.state == s) _data = d;
            Current = s;
            _seqIndex = 0; _emoIndex = 0; _stateTime = 0f;
            if (_data == null) return;

            if (Has(_data.animSequence)) Trigger(_data.animSequence[0]);
            else if (Has(_data.animRandom)) Trigger(_data.animRandom[Random.Range(0, _data.animRandom.Length)]);
            else Trigger(_data.animTrigger);

            if (Has(_data.emotionSequence) && !Has(_data.emotionRandom)) SetEmotion(_data.emotionSequence[0]);
            else if (Has(_data.emotionRandom)) SetEmotion(_data.emotionRandom[Random.Range(0, _data.emotionRandom.Length)]);
            else SetEmotion(_data.emotion);

            if (Has(_data.sounds)) PlayVoice(_data.sounds[Random.Range(0, _data.sounds.Length)], true);
        }

        void Update()
        {
            if (_data == null || !animator) return;
            _stateTime += Time.deltaTime;
            // The original returns every trigger state to idle through Exit; LevelStart / one-shot reactions fall back
            // to the Idle state once their clip has finished. ESTIMATED: advance when the active clip reaches its end.
            var info = animator.GetCurrentAnimatorStateInfo(0);
            bool clipDone = !animator.IsInTransition(0) && _stateTime > 0.3f && info.normalizedTime >= 1f;
            if (!clipDone) return;
            if (Has(_data.animSequence) && _seqIndex + 1 < _data.animSequence.Length)
            {
                _seqIndex++; _stateTime = 0f;
                Trigger(_data.animSequence[_seqIndex]);
                if (Has(_data.emotionSequence)) SetEmotion(_data.emotionSequence[Mathf.Min(_seqIndex, _data.emotionSequence.Length - 1)]);
            }
            else if (Current == State.LevelStart || Current == State.HoseConnected)
                SetState(State.Idle);
            else if (Current == State.Idle && Has(_data.animSequence))
                SetState(State.Idle); // loop the idle sequence
        }

        void Trigger(string t)
        {
            if (!animator || string.IsNullOrEmpty(t) || t == "None") return;
            foreach (var p in animator.parameters)
                if (p.name == t) { animator.SetTrigger(t); return; }
        }

        public void SetEmotion(string name)
        {
            if (string.IsNullOrEmpty(name) || name == "None" || !_emo.TryGetValue(name, out var e)) return;
            if (brows && e.brows) SetTex(brows, MainTex, e.brows);
            if (mouth && e.mouth) SetTex(mouth, MainTex, e.mouth);
            if (eyes != null)
                foreach (var r in eyes)
                {
                    if (!r) continue;
                    r.GetPropertyBlock(_mpb);
                    if (e.pupil) _mpb.SetTexture(PupilTex, e.pupil);
                    if (e.eyelid) _mpb.SetTexture(EyelidTex, e.eyelid);
                    if (e.eyeball) _mpb.SetTexture(EyeballTex, e.eyeball);
                    r.SetPropertyBlock(_mpb);
                }
        }

        void SetTex(Renderer r, int id, Texture t)
        {
            r.GetPropertyBlock(_mpb);
            _mpb.SetTexture(id, t);
            r.SetPropertyBlock(_mpb);
        }

        void PlayVoice(string clipName, bool withAfter)
        {
            if (!voice || voiceClips == null) return;
            foreach (var c in voiceClips)
                if (c && c.name == clipName)
                {
                    voice.PlayOneShot(c);
                    if (withAfter && Has(_data?.afterSounds))
                        StartCoroutine(After(c.length, _data.afterSounds[Random.Range(0, _data.afterSounds.Length)]));
                    return;
                }
        }

        System.Collections.IEnumerator After(float delay, string clip)
        {
            yield return new WaitForSeconds(delay);
            PlayVoice(clip, false);
        }

        static bool Has(string[] a) => a != null && a.Length > 0;
    }
}
