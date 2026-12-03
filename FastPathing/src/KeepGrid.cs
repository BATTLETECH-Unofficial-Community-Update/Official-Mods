using System;
using System.Collections.Generic;
using System.Reflection;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;
using UnityEngine;

namespace FastPathing
{
    /// <summary>
    /// CustomUnits rebuilds a unit's movement grids when a move is selected (SelectionState.OnAddToStack) or backed out of
    /// (SelectionStateMoveBase.BackOut) if Pathing.CurrentGrid.WorldPosOrigin != CurrentPosition, meaning "the unit moved
    /// since the grid was built". But with MoveConstants.ExperimentalFlag (true in vanilla and BTA) PathNodeGrid.ResetPathGrid
    /// stores the origin snapped to the nearest hex centre (HexGrid.GetClosestPointOnGrid keeps y, moves x/z), so for any
    /// unit not standing exactly on a hex centre the two never match, and every selection throws away a finished grid and
    /// rebuilds it as a blocking build: the "click a unit, switch away and back, it recalculates sprint again" delay.
    ///
    /// This runs before each of CustomUnits' two postfixes and compares like with like: the origin against the position
    /// snapped the same way, plus the grid's start angle against the unit's facing. If both match, the unit hasn't moved
    /// or turned since the grid was built, so the grid is kept and CustomUnits' postfix is skipped. Otherwise CustomUnits runs
    /// unchanged. Each decision is logged with the unsnapped distance.
    /// </summary>
    internal static class KeepGrid
    {
        internal static int Kept, Rebuilt, Verifying, Matched, Mismatched;

        private static readonly AccessTools.FieldRef<PathNodeGrid, PathNode[,]> f_nodes = AccessTools.FieldRefAccess<PathNodeGrid, PathNode[,]>("pathNodes");
        private static readonly AccessTools.FieldRef<PathNodeGrid, MoveType> f_moveType = AccessTools.FieldRefAccess<PathNodeGrid, MoveType>("moveType");
        private static readonly AccessTools.FieldRef<PathNodeGrid, AbstractActor> f_owner = AccessTools.FieldRefAccess<PathNodeGrid, AbstractActor>("owningActor");

        /// <summary>Grids waiting to be compared after a verifying rebuild: actor -> move type -> (nodes, fingerprint) of the old grid.</summary>
        private static readonly Dictionary<AbstractActor, Dictionary<MoveType, KeyValuePair<int, ulong>>> Pending =
            new Dictionary<AbstractActor, Dictionary<MoveType, KeyValuePair<int, ulong>>>();

        // Preserve the stored IEEE-754 bits, including differences smaller than a millimetre.
        private static unsafe uint FloatBits(float value) => *(uint*)&value;

        /// <summary>Exact fingerprint of a grid: every node's index, facing, position, cost, destination/collision flags and parent.</summary>
        internal static KeyValuePair<int, ulong> Fingerprint(PathNodeGrid g)
        {
            var nodes = f_nodes(g);
            ulong h = 14695981039346656037UL; int n = 0;
            if (nodes == null) return new KeyValuePair<int, ulong>(0, h);
            void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
            int w = nodes.GetLength(0), d = nodes.GetLength(1);
            for (int x = 0; x < w; x++)
                for (int z = 0; z < d; z++)
                {
                    var p = nodes[x, z];
                    if (p == null) continue;
                    n++;
                    Mix(x); Mix(z); Mix(p.Angle);
                    Mix(FloatBits(p.Position.x)); Mix(FloatBits(p.Position.y)); Mix(FloatBits(p.Position.z));
                    Mix(FloatBits(p.CostToThisNode));
                    Mix(p.DepthInPath); Mix(p.RecentTurnFactor);
                    Mix(p.IsOpen ? 1 : 0); Mix(p.IsClosed ? 1 : 0);
                    string occupant = p.OccupyingActor?.GUID;
                    Mix(occupant == null ? -1 : occupant.Length);
                    if (occupant != null) foreach (char c in occupant) Mix(c);
                    Mix(p.IsValidDestination ? 1 : 0); Mix(p.HasCollision ? 1 : 0);
                    Mix(p.Parent == null ? 0 : 1);
                    if (p.Parent != null) { Mix(p.Parent.Index.X); Mix(p.Parent.Index.Z); }
                }
            return new KeyValuePair<int, ulong>(n, h);
        }

        internal static void SnapshotForVerify(AbstractActor actor)
        {
            var t = Traverse.Create(actor.Pathing);
            var d = new Dictionary<MoveType, KeyValuePair<int, ulong>>();
            foreach (var prop in new[] { "WalkingGrid", "SprintingGrid", "BackwardGrid" })
            {
                var g = t.Property(prop).GetValue<PathNodeGrid>();
                if (g != null) d[f_moveType(g)] = Fingerprint(g);
            }
            lock (GridStats.Gate) Pending[actor] = d;
        }

        /// <summary>Called when a grid build finishes: compares with the snapshot if this was a verifying rebuild.</summary>
        internal static void BuildFinished(PathNodeGrid g)
        {
            if (Pending.Count == 0) return;
            var owner = f_owner(g);
            if (owner == null || !Pending.TryGetValue(owner, out var d)) return;
            var mt = f_moveType(g);
            if (!d.TryGetValue(mt, out var before)) return;
            d.Remove(mt);
            if (d.Count == 0) Pending.Remove(owner);
            var after = Fingerprint(g);
            if (after.Value == before.Value) { Matched++; Log.Info($"verify {owner.DisplayName} {mt}: MATCH ({after.Key:N0} nodes): the kept grid would have been identical"); }
            else { Mismatched++; Log.Info($"verify {owner.DisplayName} {mt}: MISMATCH (kept {before.Key:N0} nodes, rebuilt {after.Key:N0}): keeping this grid would have been wrong"); }
        }

        internal static void ResetBattle() { lock (GridStats.Gate) Pending.Clear(); Kept = Rebuilt = Verifying = Matched = Mismatched = 0; }

        /// <summary>CustomUnits' postfix methods, found by assembly name (no type scan during Init).</summary>
        internal static IEnumerable<MethodBase> CuPostfixes()
        {
            Assembly cu = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n; try { n = a.GetName().Name; } catch { continue; }
                if (n == "CustomUnits") { cu = a; break; }
            }
            if (cu == null) yield break;
            foreach (var t in new[] { "CustomUnits.SelectionStateMoveBase_OnAddToStack", "CustomUnits.SelectionStateMoveBase_BackOut" })
            {
                var m = cu.GetType(t)?.GetMethod("Postfix", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null) yield return m;
                else Log.Info($"KeepGridOnReselect: {t}.Postfix not found; CustomUnits changed, that check is left alone");
            }
        }

        /// <summary>True when the selected unit's grids are still valid for where it stands and faces.</summary>
        internal static bool StillValid(AbstractActor actor, out float offset)
        {
            offset = -1f;
            var grid = actor?.Pathing?.CurrentGrid;
            var combat = actor?.Combat;
            if (grid == null || combat == null) return false;
            Vector3 pos = actor.CurrentPosition;
            Vector3 snapped = combat.Constants.MoveConstants.ExperimentalFlag ? combat.HexGrid.GetClosestPointOnGrid(pos) : pos;
            offset = Vector3.Distance(grid.WorldPosOrigin, pos);
            if (grid.WorldPosOrigin != snapped) return false;                            // Unity's ==: within 1e-5
            float facing = actor.CurrentRotation.eulerAngles.y;
            return Mathf.Abs(Mathf.DeltaAngle(grid.StartAngle, facing)) < 0.01f;
        }
    }

    [HarmonyPatch]
    internal static class CustomUnits_SelectionPostfixes
    {
        public static bool Prepare() => Core.Settings.KeepGridOnReselect && System.Linq.Enumerable.Any(KeepGrid.CuPostfixes());
        public static IEnumerable<MethodBase> TargetMethods() => KeepGrid.CuPostfixes();

        // __0 is CustomUnits' own parameter (the SelectionState / SelectionStateMoveBase it was given).
        public static bool Prefix(object __0, MethodBase __originalMethod)
        {
            try
            {
                var actor = (__0 as SelectionState)?.SelectedActor;
                if (actor == null || (__0 is SelectionState s && !(s is SelectionStateMoveBase))) return true; // not a move state: CustomUnits decides
                string what = __originalMethod.DeclaringType?.Name ?? "?";
                if (KeepGrid.StillValid(actor, out float off))
                {
                    if (KeepGrid.Verifying < Core.Settings.VerifyKeeps && actor.Pathing.ArePathGridsComplete)
                    {
                        KeepGrid.Verifying++;
                        KeepGrid.SnapshotForVerify(actor);
                        Log.Info($"{what}: would keep {actor.DisplayName}'s grids ({off:0.0000} m off-centre); verifying: CustomUnits rebuilds, then the grids are compared");
                        return true;
                    }
                    KeepGrid.Kept++;
                    if (Core.Settings.LogBlockedBuilds)
                        Log.Info($"{what}: kept {actor.DisplayName}'s grids (unit hasn't moved; origin is {off:0.00} m from its unsnapped position)");
                    return false; // skip CustomUnits' rebuild
                }
                KeepGrid.Rebuilt++;
                if (Core.Settings.LogBlockedBuilds)
                    Log.Info($"{what}: {actor.DisplayName} moved or turned since its grids were built ({off:0.00} m); CustomUnits rebuilds them");
                return true;
            }
            catch (Exception e) { Log.Error("keep-grid check failed; leaving it to CustomUnits", e); return true; }
        }
    }
}
