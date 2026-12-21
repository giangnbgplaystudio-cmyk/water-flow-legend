using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowLegend.LevelDesign.EditorTools
{
    /// <summary>Pure data operations on a segment (no Undo: the caller records Undo on the level asset first).</summary>
    public static class FLLevelEdit
    {
        static string NewUid(FLSegmentData seg)
        {
            while (true)
            {
                var u = Guid.NewGuid().ToString("N").Substring(0, 12);
                if (seg == null || seg.Find(u) == null) return u;
            }
        }

        internal static FLHoseSettings CloneHose(FLHoseSettings h) => h == null ? new FLHoseSettings() : JsonUtility.FromJson<FLHoseSettings>(JsonUtility.ToJson(h));

        internal static FLPlacedPiece ClonePiece(FLPlacedPiece s)
        {
            var p = new FLPlacedPiece
            {
                uid = s.uid, piece = s.piece, nodeName = s.nodeName, parent = s.parent, position = s.position, rotation = s.rotation, scale = s.scale,
                liquidConverter = s.liquidConverter, hasHose = s.hasHose, hose = CloneHose(s.hose), overrides = new List<FLNodeOverride>()
            };
            if (s.overrides != null)
                foreach (var o in s.overrides)
                    if (o != null)
                        p.overrides.Add(new FLNodeOverride
                        {
                            localNode = o.localNode, setActive = o.setActive, active = o.active, setPose = o.setPose,
                            localPosition = o.localPosition, localRotation = o.localRotation, localScale = o.localScale, note = o.note
                        });
            return p;
        }

        /// <summary>uid, name, z, defaults, orders.</summary>
        public static FLPlacedPiece AddPiece(FLSegmentData seg, FLPieceDefinition def, Vector3 position, int rotationSteps)
        {
            if (seg == null || !def) return null;
            var p = new FLPlacedPiece
            {
                uid = NewUid(seg), piece = def, nodeName = UniqueNodeName(seg, def),
                parent = def.category == FLPieceCategory.Marker && def.id.StartsWith("CameraBounds") ? FLParentSlot.SegmentRoot : FLParentSlot.Root,
                position = new Vector3(position.x, position.y, def.defaultPosition.z),
                rotation = FLLevelGeometry.FromSteps(rotationSteps) * def.defaultRotation,
                scale = def.defaultScale == Vector3.zero ? Vector3.one : def.defaultScale,
                liquidConverter = def.defaultLiquid, hasHose = def.IsHose, hose = CloneHose(def.defaultHose)
            };
            seg.pieces.Add(p);
            SyncOrders(seg);
            return p;
        }

        public static FLPlacedPiece DuplicatePiece(FLSegmentData seg, string uid, Vector3 offset)
        {
            var src = seg?.Find(uid);
            if (src == null) return null;
            var p = ClonePiece(src);
            p.uid = NewUid(seg);
            p.nodeName = src.piece ? UniqueNodeName(seg, src.piece) : src.nodeName + " copy";
            p.position += offset;
            int at = seg.pieces.IndexOf(src);
            seg.pieces.Insert(at + 1, p);
            SyncOrders(seg);
            return p;
        }

        /// <summary>Also cleans orders, finals, bounds, tutorial.</summary>
        public static void RemovePiece(FLSegmentData seg, string uid)
        {
            if (seg == null) return;
            seg.pieces.RemoveAll(p => p == null || p.uid == uid);
            seg.pipeOrder.RemoveAll(u => u == uid);
            seg.hoseOrder.RemoveAll(u => u == uid);
            seg.finalConnectors.RemoveAll(f => f == null || f.pieceUid == uid);
            seg.cameraBounds.RemoveAll(u => u == uid);
            if (seg.tutorialTextPiece == uid) seg.tutorialTextPiece = "";
        }

        /// <summary>About z; on rotationNode.</summary>
        public static void RotatePiece(FLPlacedPiece p, int deltaSteps)
        {
            if (p == null) return;
            var q = FLLevelGeometry.FromSteps(deltaSteps) * p.rotation;
            int k = FLLevelGeometry.RotationSteps(q);
            p.rotation = k >= 0 && FLLevelGeometry.RotationSteps(p.rotation) >= 0 ? FLLevelGeometry.FromSteps(k) : q;   // keep clean steps clean
        }

        /// <summary>Replaces finals with that port's coupler (or joint) connector.</summary>
        public static void SetFinal(FLSegmentData seg, string pieceUid, int portIndex)
        {
            var p = seg?.Find(pieceUid);
            if (p == null || !p.piece || portIndex < 0 || portIndex >= p.piece.ports.Count) return;
            var port = p.piece.ports[portIndex];
            int node = port.couplerConnectorNode >= 0 ? port.couplerConnectorNode : port.jointConnectorNode;
            if (node < 0) return;
            seg.finalConnectors.Clear();
            seg.finalConnectors.Add(new FLConnectorRef { pieceUid = pieceUid, localNode = node });
        }

        public static void ClearOverrides(FLPlacedPiece p) { p?.overrides?.Clear(); }

        /// <summary>Add missing pipe/hose uids (piece order), drop dead ones.</summary>
        public static void SyncOrders(FLSegmentData seg)
        {
            if (seg == null) return;
            Sync(seg, seg.pipeOrder, p => p.piece && p.piece.HasPipe);
            Sync(seg, seg.hoseOrder, p => p.piece && p.piece.IsHose);
        }

        static void Sync(FLSegmentData seg, List<string> order, Func<FLPlacedPiece, bool> want)
        {
            var seen = new HashSet<string>();
            order.RemoveAll(u => { var p = seg.Find(u); return p == null || !want(p) || !seen.Add(u); });
            foreach (var p in seg.pieces) if (p != null && want(p) && !seen.Contains(p.uid)) { order.Add(p.uid); seen.Add(p.uid); }
        }

        public static string UniqueNodeName(FLSegmentData seg, FLPieceDefinition def)
        {
            if (!def) return "Piece";
            string b = string.IsNullOrEmpty(def.defaultName) ? def.id : def.defaultName;
            if (def.uniqueName || seg == null) return b;
            var used = new HashSet<string>();
            foreach (var p in seg.pieces) if (p != null) used.Add(p.nodeName);
            if (!used.Contains(b)) return b;
            for (int n = 1; ; n++) { var s = $"{b} ({n})"; if (!used.Contains(s)) return s; }
        }

        /// <summary>Deep copy, uids kept.</summary>
        public static FLSegmentData CloneSegment(FLSegmentData src)
        {
            if (src == null) return null;
            var s = new FLSegmentData
            {
                name = src.name, orthoSizeMode = src.orthoSizeMode, cameraOrthosize = src.cameraOrthosize, menuCameraOrthosizeOffset = src.menuCameraOrthosizeOffset,
                startLiquidType = src.startLiquidType, segmentRootScripts = src.segmentRootScripts != null ? (string[])src.segmentRootScripts.Clone() : null,
                pipeOrder = new List<string>(src.pipeOrder), hoseOrder = new List<string>(src.hoseOrder),
                cameraBounds = new List<string>(src.cameraBounds), tutorialTextPiece = src.tutorialTextPiece, pieces = new List<FLPlacedPiece>()
            };
            foreach (var p in src.pieces) if (p != null) s.pieces.Add(ClonePiece(p));
            s.finalConnectors = new List<FLConnectorRef>();
            foreach (var f in src.finalConnectors) if (f != null) s.finalConnectors.Add(new FLConnectorRef { pieceUid = f.pieceUid, localNode = f.localNode });
            return s;
        }

        public static void EnsureCameraBoundsMarkers(FLSegmentData seg, FLPieceLibrary lib)
        {
            if (seg == null || !lib) return;
            seg.cameraBounds.RemoveAll(u => seg.Find(u) == null);
            if (seg.cameraBounds.Count >= 2) return;
            float h = seg.cameraOrthosize > 0f ? seg.cameraOrthosize : 20f, w = h * (1242f / 2208f);
            var ids = new[] { "CameraBoundsMin", "CameraBoundsMax" };
            var pos = new[] { new Vector3(-w, -h, 0f), new Vector3(w, h, 0f) };
            for (int k = seg.cameraBounds.Count; k < 2; k++)
            {
                var def = lib.Get(ids[k]);
                if (!def) continue;
                var p = AddPiece(seg, def, pos[k], 0);
                p.parent = FLParentSlot.SegmentRoot;
                seg.cameraBounds.Add(p.uid);
            }
        }

        /// <summary>Puts the Shower_00 under the final outlet (+ the room under the shower); creates them if missing.</summary>
        public static void PlaceShowerUnder(FLSegmentData seg, string finalPieceUid, int portIndex, FLPieceLibrary lib)
        {
            var fp = seg?.Find(finalPieceUid);
            if (fp == null || !lib) return;
            var ports = FLLevelGeometry.WorldPorts(fp);
            if (portIndex < 0 || portIndex >= ports.Count) return;
            Vector2 outlet = ports[portIndex].position;
            FLPlacedPiece Find(FLPieceCategory c) { foreach (var p in seg.pieces) if (p?.piece && p.piece.category == c) return p; return null; }
            var shower = Find(FLPieceCategory.Shower);
            if (shower == null) { var d = lib.Get("Shower_00"); if (d) shower = AddPiece(seg, d, Vector3.zero, 0); }
            if (shower == null) return;
            Vector2 s = outlet + FLLevelGeometry.ShowerFromOutlet;
            shower.position = new Vector3(s.x, s.y, shower.position.z);
            var room = Find(FLPieceCategory.Room);
            if (room == null) { var d = lib.Get("Room_Bathroom_Thin"); if (d) room = AddPiece(seg, d, Vector3.zero, 0); }
            if (room == null) return;
            Vector2 r = s + FLLevelGeometry.RoomFromShower;
            Vector3 delta = new Vector3(r.x - room.position.x, r.y - room.position.y, 0f);
            room.position = new Vector3(r.x, r.y, room.position.z);
            // the girl stands in the room: she moves with it (otherwise she is left floating where the room was)
            foreach (var p in seg.pieces)
                if (p?.piece && (p.piece.id == "GirlTransform" || p.piece.id == "GirlSpawnPoint")) p.position += delta;
        }
    }
}
