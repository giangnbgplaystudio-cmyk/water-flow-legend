using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign
{
    /// <summary>
    /// Text form of a level (FLLevelData), stored like the Base framework stores levels: pretty-printed JsonUtility JSON in
    /// Assets/Resources/Levels/Level_{n}.txt, loaded with Resources.Load&lt;TextAsset&gt;(string.Format(StringHelper.PATH_CONFIG_LEVEL, n))
    /// (FLLevelTextLoader). Same fields as FLLevelData / FLSegmentData / FLPlacedPiece except that a placed piece names its
    /// FLPieceDefinition by its stable <see cref="FLPieceDefinition.id"/> instead of an asset reference.
    /// Leaf classes (FLHoseSettings, FLNodeOverride, FLConnectorRef) are the data classes themselves, so a field added there is
    /// written to the text automatically. A field added to FLLevelData / FLSegmentData / FLPlacedPiece must be added here and
    /// in FLLevelJsonConverter (the round-trip test FLLevelJsonRoundTripTests fails until it is).
    /// </summary>
    [Serializable]
    public class FLLevelJson
    {
        /// <summary>Format version written by this code. 1 = first text format (2026-12).</summary>
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string displayName = "";
        public int levelNumber = 1;               // = the file number n of Level_{n}.txt (the editor keeps both equal)
        public float nextSegmentDelay = 1.5f;
        public string levelObjectName = "Level_1";
        public bool isTemplate;
        public string designerNotes = "";
        public List<FLSegmentJson> segments = new List<FLSegmentJson>();
    }

    [Serializable]
    public class FLSegmentJson
    {
        public string name = "Segment_New";
        public FLLevelSegment.OrthoSizeMode orthoSizeMode = FLLevelSegment.OrthoSizeMode.Vertical;
        public float cameraOrthosize = 24f;
        public float menuCameraOrthosizeOffset = 5f;
        public LiquidType startLiquidType = LiquidType.None;
        public string[] segmentRootScripts = { "LevelSegment", "WaterFlowController" };
        public List<FLPlacedPieceJson> pieces = new List<FLPlacedPieceJson>();
        public List<string> pipeOrder = new List<string>();
        public List<string> hoseOrder = new List<string>();
        public List<FLConnectorRef> finalConnectors = new List<FLConnectorRef>();
        public List<string> cameraBounds = new List<string>();
        public string tutorialTextPiece = "";
    }

    [Serializable]
    public class FLPlacedPieceJson
    {
        public string uid;
        public string piece = "";                 // FLPieceDefinition.id ("Pipe_1x5_00", "CorrugatedHose_Small" ...)
        public string nodeName;
        public FLParentSlot parent = FLParentSlot.Root;
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public Vector3 scale = Vector3.one;
        public LiquidType liquidConverter;
        public bool hasHose;
        public FLHoseSettings hose = new FLHoseSettings();
        public List<FLNodeOverride> overrides = new List<FLNodeOverride>();
    }

    /// <summary>FLLevelData &lt;-&gt; FLLevelJson &lt;-&gt; text. Runtime-safe (no editor API). Exact: floats go through JsonUtility both
    /// ways, leaf objects are deep-copied with JsonUtility, nothing is rounded or re-derived.</summary>
    public static class FLLevelJsonConverter
    {
        // ------------------------------------------------------------------ text

        public static string ToText(FLLevelJson dto) => JsonUtility.ToJson(dto, true);
        public static string ToText(FLLevelData level) => ToText(FromLevel(level));

        /// <summary>Parses a level text. Throws FormatException with a readable reason (not JSON, no version field,
        /// newer format than this build understands).</summary>
        public static FLLevelJson Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new FormatException("empty level text");
            var dto = new FLLevelJson { version = 0 };
            try { JsonUtility.FromJsonOverwrite(text, dto); }
            catch (Exception e) { throw new FormatException("level text is not valid JSON: " + e.Message, e); }
            if (dto.version <= 0) throw new FormatException("level text has no \"version\" field (not a Flow Legends level file)");
            if (dto.version > FLLevelJson.CurrentVersion)
                throw new FormatException($"level text version {dto.version} is newer than this build understands ({FLLevelJson.CurrentVersion})");
            Upgrade(dto);
            dto.segments ??= new List<FLSegmentJson>();
            return dto;
        }

        public static bool TryParse(string text, out FLLevelJson dto, out string error)
        {
            try { dto = Parse(text); error = null; return true; }
            catch (Exception e) { dto = null; error = e.Message; return false; }
        }

        /// <summary>Hook for later format versions: migrate dto from dto.version to CurrentVersion in place.</summary>
        static void Upgrade(FLLevelJson dto)
        {
            // version 1 is the only format so far
            dto.version = FLLevelJson.CurrentVersion;
        }

        // ------------------------------------------------------------------ SO -> DTO

        public static FLLevelJson FromLevel(FLLevelData level)
        {
            if (!level) throw new ArgumentNullException(nameof(level));
            var dto = new FLLevelJson
            {
                version = FLLevelJson.CurrentVersion,
                displayName = level.displayName,
                levelNumber = level.levelNumber,
                nextSegmentDelay = level.nextSegmentDelay,
                levelObjectName = level.levelObjectName,
                isTemplate = level.isTemplate,
                designerNotes = level.designerNotes,
                segments = new List<FLSegmentJson>(),
            };
            if (level.segments != null)
                foreach (var s in level.segments) dto.segments.Add(FromSegment(s));
            return dto;
        }

        public static FLSegmentJson FromSegment(FLSegmentData s)
        {
            if (s == null) return new FLSegmentJson();
            var j = new FLSegmentJson
            {
                name = s.name,
                orthoSizeMode = s.orthoSizeMode,
                cameraOrthosize = s.cameraOrthosize,
                menuCameraOrthosizeOffset = s.menuCameraOrthosizeOffset,
                startLiquidType = s.startLiquidType,
                segmentRootScripts = s.segmentRootScripts != null ? (string[])s.segmentRootScripts.Clone() : Array.Empty<string>(),
                pieces = new List<FLPlacedPieceJson>(),
                pipeOrder = Strings(s.pipeOrder),
                hoseOrder = Strings(s.hoseOrder),
                finalConnectors = CloneList(s.finalConnectors),
                cameraBounds = Strings(s.cameraBounds),
                tutorialTextPiece = s.tutorialTextPiece,
            };
            if (s.pieces != null)
                foreach (var p in s.pieces) j.pieces.Add(FromPiece(p));
            return j;
        }

        public static FLPlacedPieceJson FromPiece(FLPlacedPiece p)
        {
            if (p == null) return new FLPlacedPieceJson();
            return new FLPlacedPieceJson
            {
                uid = p.uid,
                piece = p.piece ? p.piece.id : (p.missingPieceId ?? ""),
                nodeName = p.nodeName,
                parent = p.parent,
                position = p.position,
                rotation = p.rotation,
                scale = p.scale,
                liquidConverter = p.liquidConverter,
                hasHose = p.hasHose,
                hose = Clone(p.hose),
                overrides = CloneList(p.overrides),
            };
        }

        // ------------------------------------------------------------------ DTO -> SO

        /// <summary>New FLLevelData (ScriptableObject.CreateInstance) from the DTO. <paramref name="resolve"/> maps a piece id to its
        /// definition (editor: the piece library + every FLPieceDefinition asset; runtime: FLPieceLibrary.Get). Ids it cannot
        /// resolve are added to <paramref name="missing"/> and kept in FLPlacedPiece.missingPieceId.</summary>
        public static FLLevelData ToLevel(FLLevelJson dto, Func<string, FLPieceDefinition> resolve, List<string> missing = null)
        {
            var level = ScriptableObject.CreateInstance<FLLevelData>();
            Apply(dto, level, resolve, missing);
            return level;
        }

        /// <summary>Overwrites every level field of <paramref name="level"/> with the DTO (in place: same object, used by the
        /// editor to reload a file without breaking references to the working level).</summary>
        public static void Apply(FLLevelJson dto, FLLevelData level, Func<string, FLPieceDefinition> resolve, List<string> missing = null)
        {
            if (dto == null) throw new ArgumentNullException(nameof(dto));
            if (!level) throw new ArgumentNullException(nameof(level));
            level.displayName = dto.displayName;
            level.levelNumber = dto.levelNumber;
            level.nextSegmentDelay = dto.nextSegmentDelay;
            level.levelObjectName = dto.levelObjectName;
            level.isTemplate = dto.isTemplate;
            level.designerNotes = dto.designerNotes;
            level.segments = new List<FLSegmentData>();
            if (dto.segments != null)
                foreach (var s in dto.segments) level.segments.Add(ToSegment(s, resolve, missing));
        }

        public static FLSegmentData ToSegment(FLSegmentJson j, Func<string, FLPieceDefinition> resolve, List<string> missing = null)
        {
            j ??= new FLSegmentJson();
            var s = new FLSegmentData
            {
                name = j.name,
                orthoSizeMode = j.orthoSizeMode,
                cameraOrthosize = j.cameraOrthosize,
                menuCameraOrthosizeOffset = j.menuCameraOrthosizeOffset,
                startLiquidType = j.startLiquidType,
                segmentRootScripts = j.segmentRootScripts != null ? (string[])j.segmentRootScripts.Clone() : Array.Empty<string>(),
                pieces = new List<FLPlacedPiece>(),
                pipeOrder = Strings(j.pipeOrder),
                hoseOrder = Strings(j.hoseOrder),
                finalConnectors = CloneList(j.finalConnectors),
                cameraBounds = Strings(j.cameraBounds),
                tutorialTextPiece = j.tutorialTextPiece,
            };
            if (j.pieces != null)
                foreach (var pj in j.pieces) s.pieces.Add(ToPiece(pj, resolve, missing));
            return s;
        }

        public static FLPlacedPiece ToPiece(FLPlacedPieceJson j, Func<string, FLPieceDefinition> resolve, List<string> missing = null)
        {
            j ??= new FLPlacedPieceJson();
            string id = j.piece ?? "";
            var def = string.IsNullOrEmpty(id) || resolve == null ? null : resolve(id);
            if (!def && !string.IsNullOrEmpty(id) && missing != null && !missing.Contains(id)) missing.Add(id);
            return new FLPlacedPiece
            {
                uid = j.uid,
                piece = def,
                missingPieceId = def ? "" : id,
                nodeName = j.nodeName,
                parent = j.parent,
                position = j.position,
                rotation = j.rotation,
                scale = j.scale,
                liquidConverter = j.liquidConverter,
                hasHose = j.hasHose,
                hose = Clone(j.hose) ?? new FLHoseSettings(),
                overrides = CloneList(j.overrides),
            };
        }

        /// <summary>Deep copy of a level through the text form (Duplicate in the editor). Same resolve rules as ToLevel.</summary>
        public static FLLevelData CloneLevel(FLLevelData src, Func<string, FLPieceDefinition> resolve)
        {
            var copy = ToLevel(FromLevel(src), resolve);
            // pieces whose definition could not be resolved by id keep the source reference (same object, nothing lost)
            for (int s = 0; s < copy.segments.Count && s < src.segments.Count; s++)
                for (int i = 0; i < copy.segments[s].pieces.Count && i < src.segments[s].pieces.Count; i++)
                {
                    var c = copy.segments[s].pieces[i];
                    if (!c.piece && src.segments[s].pieces[i].piece) { c.piece = src.segments[s].pieces[i].piece; c.missingPieceId = ""; }
                }
            return copy;
        }

        // ------------------------------------------------------------------ helpers

        static List<string> Strings(List<string> l) => l != null ? new List<string>(l) : new List<string>();

        static T Clone<T>(T o) where T : class, new()
        {
            if (o == null) return null;
            var c = new T();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(o), c);
            return c;
        }

        static List<T> CloneList<T>(List<T> l) where T : class, new()
        {
            var r = new List<T>();
            if (l == null) return r;
            foreach (var o in l) r.Add(o == null ? null : Clone(o));
            return r;
        }
    }
}
