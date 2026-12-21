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

        // ================================================================== UX redesign backend (B3-B6), frozen in S0
        // Owner after S0: S6. Signatures are frozen (CONTRACT.md); bodies may be improved. All are pure data ops:
        // the caller wraps them in FLLevelEditSession.Mutate (one Undo step).

        /// <summary>B3. Ports of the piece that are not joined to anything (FLLevelGeometry.PreviewLinks) and that carry a
        /// connector node (so SetFinal accepts them). These are the candidate "đầu ra" of an ống đích. Empty if none.</summary>
        public static List<int> FindOutletPorts(FLSegmentData seg, string uid)
        {
            var res = new List<int>();
            var p = seg?.Find(uid);
            if (p == null || !p.piece || p.piece.ports == null) return res;
            var linked = new HashSet<int>();
            foreach (var l in FLLevelGeometry.PreviewLinks(seg))
            {
                if (l.aUid == uid) linked.Add(l.aPort);
                if (l.bUid == uid) linked.Add(l.bPort);
            }
            for (int k = 0; k < p.piece.ports.Count; k++)
            {
                var d = p.piece.ports[k];
                if (linked.Contains(k) || d.isHoseFixed || d.isHoseFree) continue;
                if (d.couplerConnectorNode < 0 && d.jointConnectorNode < 0) continue;
                res.Add(k);
            }
            return res;
        }

        /// <summary>B3. SetFinal on the only outlet (FindOutletPorts) and, if <paramref name="placeShower"/>, PlaceShowerUnder it.
        /// Returns the chosen port, or -1 when there is no outlet or several (the caller then asks with a worded menu and calls
        /// SetFinal + PlaceShowerUnder itself).</summary>
        public static int SetFinalAuto(FLSegmentData seg, string uid, FLPieceLibrary lib, bool placeShower)
        {
            var p = seg?.Find(uid);
            if (p == null || !p.piece || p.piece.IsHose || !p.piece.HasPipe) return -1;   // E012: ống đích must be a rigid pipe
            var outs = FindOutletPorts(seg, uid);
            if (outs.Count != 1) return -1;
            int port = outs[0];
            SetFinal(seg, uid, port);
            if (placeShower) PlaceShowerUnder(seg, uid, port, lib);
            return port;
        }

        /// <summary>B4. "Bắt dính lại": end-to-end snap of the piece at its current position (no grid). True if it moved
        /// (position and, for hoses, rotation applied).</summary>
        public static bool ResnapPiece(FLSegmentData seg, string uid)
        {
            var p = seg?.Find(uid);
            if (p == null || !p.piece) return false;
            var pos = FLLevelGeometry.Snap(seg, p, p.position, 0f, new List<string> { uid }, out var info);
            if (!info.snapped) return false;
            bool moved = (pos - p.position).sqrMagnitude > 1e-10f;
            p.position = pos;
            if (p.piece.IsHose && info.rotationSteps >= 0 && info.rotationSteps != FLLevelGeometry.RotationSteps(p.rotation))
            {
                p.rotation = FLLevelGeometry.FromSteps(info.rotationSteps);
                moved = true;
            }
            return moved;
        }

        /// <summary>B5. New uids for empty / duplicate uids (first occurrence keeps its uid, so orders and refs that point at it
        /// stay valid), then SyncOrders. Returns the number of pieces that got a new uid.</summary>
        public static int RepairUids(FLSegmentData seg)
        {
            if (seg == null) return 0;
            int n = 0;
            var seen = new HashSet<string>();
            foreach (var p in seg.pieces)
            {
                if (p == null) continue;
                if (!string.IsNullOrEmpty(p.uid) && seen.Add(p.uid)) continue;
                string u;
                do u = Guid.NewGuid().ToString("N").Substring(0, 12); while (seen.Contains(u) || seg.Find(u) != null);
                p.uid = u;
                seen.Add(u);
                n++;
            }
            seg.pieces.RemoveAll(p => p == null);
            SyncOrders(seg);
            return n;
        }

        /// <summary>B6. Creates (or moves) the GirlTransform piece to the room + FLLevelGeometry.GirlFromRoom. False without a room
        /// or without the piece definition.</summary>
        public static bool PlaceGirlInRoom(FLSegmentData seg, FLPieceLibrary lib)
        {
            if (seg == null) return false;
            FLPlacedPiece room = null, girl = null;
            foreach (var p in seg.pieces)
            {
                if (!p?.piece) continue;
                if (room == null && p.piece.category == FLPieceCategory.Room) room = p;
                if (girl == null && p.piece.id == "GirlTransform") girl = p;
            }
            if (room == null) return false;
            if (girl == null)
            {
                var d = lib ? lib.Get("GirlTransform") : null;
                if (!d) return false;
                girl = AddPiece(seg, d, Vector3.zero, 0);
                if (girl == null) return false;
            }
            Vector2 g = (Vector2)room.position + FLLevelGeometry.GirlFromRoom;
            girl.position = new Vector3(g.x, g.y, girl.position.z);
            return true;
        }

        // ================================================================== fix-action backends (S6, additive)
        // One pure data op per FLFixActions id of the catalog, so every "Sửa giúp" button is one Mutate:
        //   delete_broken -> RemovePiece / DeleteBrokenPieces      repair_uids -> RepairUids       sync_orders -> SyncOrders
        //   make_bounds   -> EnsureCameraBoundsMarkers             clear_tutorial -> ClearTutorialText
        //   resnap        -> ResnapPiece / ResnapJoint             rename_auto -> RenameSegmentAuto (level op, MutateLevel)
        //   place_shower  -> PlaceShowerAuto (FinalOutlet + PlaceShowerUnder)                  place_girl -> PlaceGirlInRoom
        //   pick_final    -> SetFinalAuto (one outlet) else the tool's pick mode;  E003 dead refs -> CleanDeadRefs

        /// <summary>Removes every piece whose definition is missing (E001). Returns how many were removed.</summary>
        public static int DeleteBrokenPieces(FLSegmentData seg)
        {
            if (seg == null) return 0;
            var dead = new List<string>();
            foreach (var p in seg.pieces) if (p != null && !p.piece) dead.Add(p.uid);
            foreach (var u in dead) RemovePiece(seg, u);
            return dead.Count;
        }

        /// <summary>"Bỏ chữ hướng dẫn" (E003 ref_tutorial). True if there was one.</summary>
        public static bool ClearTutorialText(FLSegmentData seg)
        {
            if (seg == null || string.IsNullOrEmpty(seg.tutorialTextPiece)) return false;
            seg.tutorialTextPiece = "";
            return true;
        }

        /// <summary>Drops references to pieces that no longer exist (ống đích, khung màn hình points, chữ hướng dẫn) and
        /// resyncs the pipe / hose orders. Returns the number of references removed. E003 then becomes E011 / E090 with a
        /// direct fix button.</summary>
        public static int CleanDeadRefs(FLSegmentData seg)
        {
            if (seg == null) return 0;
            int n = seg.finalConnectors.RemoveAll(f => f == null || seg.Find(f.pieceUid) == null);
            n += seg.cameraBounds.RemoveAll(u => seg.Find(u) == null);
            if (!string.IsNullOrEmpty(seg.tutorialTextPiece) && seg.Find(seg.tutorialTextPiece) == null) { seg.tutorialTextPiece = ""; n++; }
            SyncOrders(seg);
            return n;
        }

        /// <summary>Piece + port of the ống đích's đầu ra: the port that owns the final connector node, else the only free end.</summary>
        public static bool FinalOutlet(FLSegmentData seg, out string uid, out int port)
        {
            uid = null; port = -1;
            if (seg == null || seg.finalConnectors.Count == 0 || seg.finalConnectors[0] == null) return false;
            var f = seg.finalConnectors[0];
            var p = seg.Find(f.pieceUid);
            if (p == null || !p.piece || p.piece.ports == null) return false;
            uid = p.uid;
            for (int k = 0; k < p.piece.ports.Count; k++)
                if (p.piece.ports[k].couplerConnectorNode == f.localNode || p.piece.ports[k].jointConnectorNode == f.localNode) { port = k; return true; }
            var outs = FindOutletPorts(seg, uid);
            if (outs.Count == 1) { port = outs[0]; return true; }
            return false;
        }

        /// <summary>"Đặt giúp" of W080 shower / room and I081: PlaceShowerUnder at the ống đích's đầu ra. False without an
        /// ống đích (or with an ambiguous đầu ra).</summary>
        public static bool PlaceShowerAuto(FLSegmentData seg, FLPieceLibrary lib)
        {
            if (!lib || !FinalOutlet(seg, out string uid, out int port)) return false;
            PlaceShowerUnder(seg, uid, port, lib);
            return true;
        }

        /// <summary>"Bắt dính lại" of a joint message (W052 / W054, W021 with the pipe as other): snaps one piece of the pair
        /// onto the other one (only that partner is a snap target). The piece with fewer other joints moves, so a chain is
        /// not torn apart; if it cannot, the other one. Without a partner: ResnapPiece. True if something moved.</summary>
        public static bool ResnapJoint(FLSegmentData seg, string uid, string otherUid)
        {
            if (seg == null) return false;
            if (string.IsNullOrEmpty(otherUid) || seg.Find(otherUid) == null) return ResnapPiece(seg, uid);
            if (seg.Find(uid) == null) return ResnapPiece(seg, otherUid);
            var links = FLLevelGeometry.PreviewLinks(seg);
            int LinksOf(string u, string except)
            {
                int c = 0;
                foreach (var l in links)
                    if ((l.aUid == u && l.bUid != except) || (l.bUid == u && l.aUid != except)) c++;
                return c;
            }
            var a = seg.Find(uid); var b = seg.Find(otherUid);
            // a hose always moves (it hangs on the pipe end); otherwise the freer piece
            bool aMoves = a.piece && a.piece.IsHose || !(b.piece && b.piece.IsHose) && LinksOf(uid, otherUid) <= LinksOf(otherUid, uid);
            return aMoves ? SnapOnto(seg, uid, otherUid) || SnapOnto(seg, otherUid, uid)
                          : SnapOnto(seg, otherUid, uid) || SnapOnto(seg, uid, otherUid);
        }

        /// <summary>Snap of piece <paramref name="uid"/> with <paramref name="targetUid"/> as the only target (grid off).</summary>
        static bool SnapOnto(FLSegmentData seg, string uid, string targetUid)
        {
            var p = seg.Find(uid);
            if (p == null || !p.piece) return false;
            var ignore = new HashSet<string>();
            foreach (var o in seg.pieces) if (o != null && o.uid != targetUid) ignore.Add(o.uid);
            var pos = FLLevelGeometry.Snap(seg, p, p.position, 0f, ignore, out var info);
            if (!info.snapped || info.targetUid != targetUid) return false;
            bool moved = (pos - p.position).sqrMagnitude > 1e-10f;
            p.position = pos;
            if (p.piece.IsHose && info.rotationSteps >= 0 && info.rotationSteps != FLLevelGeometry.RotationSteps(p.rotation))
            {
                p.rotation = FLLevelGeometry.FromSteps(info.rotationSteps);
                moved = true;
            }
            return moved;
        }

        /// <summary>"Đổi tên tự động" (W070): gives tầng <paramref name="index"/> a name no other tầng uses. Level op: wrap in
        /// MutateLevel. Returns the new name (null if nothing to do).</summary>
        public static string RenameSegmentAuto(FLLevelData level, int index)
        {
            if (!level || index < 0 || index >= level.segments.Count || level.segments[index] == null) return null;
            var seg = level.segments[index];
            var used = new HashSet<string>();
            for (int i = 0; i < level.segments.Count; i++) if (i != index && level.segments[i] != null) used.Add(level.segments[i].name ?? "");
            string b = string.IsNullOrEmpty(seg.name) ? FLGlossary.Tang + " " + (index + 1) : seg.name;   // shown in the fix toast
            if (!used.Contains(b)) return null;
            for (int n = 2; ; n++) { string s = b + "_" + n; if (!used.Contains(s)) { seg.name = s; return s; } }
        }
    }
}
