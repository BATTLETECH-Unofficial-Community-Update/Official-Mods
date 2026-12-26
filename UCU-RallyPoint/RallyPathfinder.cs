using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.Designed;
using BattleTech.UI;
using HBS.Math;
using UnityEngine;

namespace UCU_RallyPoint
{
    internal enum PlannedActionKind
    {
        Move,
        Jump,
        Done
    }

    internal sealed class PlannedUnitOrder
    {
        public AbstractActor Actor;
        public PlannedActionKind Kind;
        public MoveType MoveType;
        public Vector3 Destination;
        public Vector3 LookTarget;
    }

    /// <summary>
    /// Computes terrain-aware multi-turn hex routes using each unit's live PathNodeGrid and paces the entire
    /// group at the slowest unit's speed while preserving starting formation offsets.
    /// </summary>
    internal static class RallyPathfinder
    {
        private const int MaxLongRangeExpansions = 3000;
        private const float ImpassableCost = 90000f;
        private const float HeuristicScale = 0.75f; // stays admissible when roads have < 1.0 terrain cost

        private sealed class HexSearchNode : IComparable<HexSearchNode>, IComparable
        {
            public readonly HexPoint3 Hex;
            public readonly float Cost;
            public readonly float EstimatedTotal;

            public HexSearchNode(HexPoint3 hex, float cost, float estimatedTotal)
            {
                Hex = hex;
                Cost = cost;
                EstimatedTotal = estimatedTotal;
            }

            public int CompareTo(HexSearchNode other)
            {
                if (other == null) return 1;
                int cmp = EstimatedTotal.CompareTo(other.EstimatedTotal);
                if (cmp != 0) return cmp;
                cmp = Hex.q.CompareTo(other.Hex.q);
                return cmp != 0 ? cmp : Hex.r.CompareTo(other.Hex.r);
            }

            public int CompareTo(object obj)
            {
                return obj is HexSearchNode other ? CompareTo(other) : 1;
            }
        }

        private sealed class UnitContext
        {
            public AbstractActor Actor;
            public MoveType GroundMoveType;
            public PathNodeGrid GroundGrid;
            public bool CanJump;
            public Vector3 FinalSlot;
            public List<Vector3> Route;
            public List<PathNode> GroundNodes;
            public List<PathNode> JumpNodes;
            public float RemainingRouteDist;
            public float MaxAdvance;
        }

        internal static bool HasEligibleUnit(CombatGameState combat, CombatHUD hud, HashSet<string> excludedGuids)
        {
            if (combat == null || hud == null || combat.LocalPlayerTeam == null) return false;
            List<AbstractActor> units = combat.LocalPlayerTeam.units;
            if (units == null) return false;

            for (int i = 0; i < units.Count; i++)
            {
                AbstractActor actor = units[i];
                if (actor == null) continue;
                if (excludedGuids != null && excludedGuids.Contains(actor.GUID)) continue;
                if (actor.IsAvailableThisPhase && IsEligibleUnit(actor, hud)) return true;
            }
            return false;
        }

        internal static List<AbstractActor> GetEligibleUnits(CombatGameState combat, CombatHUD hud, HashSet<string> excludedGuids = null)
        {
            var result = new List<AbstractActor>();
            if (combat == null || hud == null || combat.LocalPlayerTeam == null) return result;

            List<AbstractActor> unused = combat.LocalPlayerTeam.GetUnusedUnitsForCurrentPhase();
            if (unused == null) return result;

            for (int i = 0; i < unused.Count; i++)
            {
                AbstractActor actor = unused[i];
                if (actor == null) continue;
                if (excludedGuids != null && excludedGuids.Contains(actor.GUID)) continue;
                if (IsEligibleUnit(actor, hud))
                {
                    result.Add(actor);
                }
            }
            result.Sort((a, b) => string.CompareOrdinal(a.GUID, b.GUID));
            return result;
        }

        internal static bool IsEligibleUnit(AbstractActor actor, CombatHUD hud)
        {
            if (actor == null || actor.IsDead || actor.IsFlaggedForDeath) return false;
            if (actor.Pathing == null || !actor.CanMove || actor.IsProne) return false;
            if (actor.HasActivatedThisRound || actor.HasBegunActivation || actor.HasMovedThisRound) return false;
            if (UcuCompat.IsOtherPlayersUnit(hud, actor)) return false;
            return actor.MaxSprintDistance > 0f || actor.MaxWalkDistance > 0f || CanUnitJump(actor);
        }

        internal static bool CanUnitJump(AbstractActor actor)
        {
            if (!Main.Settings.AllowJump) return false;
            if (!(actor is Mech mech)) return false;
            return mech.WorkingJumpjets > 0 && mech.JumpDistance > 0f && mech.JumpPathing != null;
        }

        internal static Dictionary<string, Vector3> CaptureFormationOffsets(CombatGameState combat, List<AbstractActor> units)
        {
            var offsets = new Dictionary<string, Vector3>(StringComparer.Ordinal);
            if (combat == null || combat.HexGrid == null || units == null || units.Count == 0) return offsets;

            Vector3 centroid = ComputeCentroid(units);
            float maxOffset = combat.HexGrid.HexWidth * 6f;

            for (int i = 0; i < units.Count; i++)
            {
                AbstractActor actor = units[i];
                Vector3 delta = actor.CurrentPosition - centroid;
                delta.y = 0f;
                if (delta.magnitude > maxOffset)
                {
                    delta = delta.normalized * maxOffset;
                }
                offsets[actor.GUID] = delta;
            }
            return offsets;
        }

        internal static float EstimateFormationRadius(CombatGameState combat, Dictionary<string, Vector3> offsets)
        {
            float hexWidth = combat != null && combat.HexGrid != null ? combat.HexGrid.HexWidth : 24f;
            float maxMag = hexWidth * 1.5f;
            if (offsets != null)
            {
                foreach (Vector3 offset in offsets.Values)
                {
                    float mag = FlatDistance(Vector3.zero, offset);
                    if (mag > maxMag) maxMag = mag;
                }
            }
            return Mathf.Clamp(maxMag + hexWidth * 0.5f, hexWidth * 1.5f, hexWidth * 7f);
        }

        internal static List<PlannedUnitOrder> PlanRound(
            CombatGameState combat,
            List<AbstractActor> eligibleUnits,
            Vector3 rallyPoint,
            Dictionary<string, Vector3> formationOffsets)
        {
            var orders = new List<PlannedUnitOrder>();
            if (combat == null || combat.HexGrid == null || combat.MapMetaData == null || eligibleUnits == null || eligibleUnits.Count == 0)
            {
                return orders;
            }

            float hexWidth = combat.HexGrid.HexWidth;
            Vector3 currentCentroid = ComputeCentroid(eligibleUnits);

            // Ensure every eligible unit has an offset entry (e.g., reinforcement spawned after rally was set).
            float maxOffset = hexWidth * 6f;
            for (int i = 0; i < eligibleUnits.Count; i++)
            {
                AbstractActor actor = eligibleUnits[i];
                if (!formationOffsets.ContainsKey(actor.GUID))
                {
                    Vector3 delta = actor.CurrentPosition - currentCentroid;
                    delta.y = 0f;
                    if (delta.magnitude > maxOffset) delta = delta.normalized * maxOffset;
                    formationOffsets[actor.GUID] = delta;
                }
            }

            // Reconstruct the formation's true center from (unitPos - unitOffset) so moving a subset of units
            // after manual orders never shifts the remaining units' formation slots.
            Vector3 formationCenter = Vector3.zero;
            for (int i = 0; i < eligibleUnits.Count; i++)
            {
                AbstractActor actor = eligibleUnits[i];
                formationCenter += actor.CurrentPosition - formationOffsets[actor.GUID];
            }
            formationCenter /= eligibleUnits.Count;
            if (combat.MapMetaData.IsWithinBounds(formationCenter))
            {
                formationCenter.y = combat.MapMetaData.GetLerpedHeightAt(formationCenter);
            }

            // Ensure rallyPoint itself is inside encounter bounds before building routes.
            Vector3 safeRallyPoint = ClampToBounds(combat, rallyPoint, currentCentroid);

            // Build per-unit pathing contexts and long-range routes to each unit's rally formation slot.
            var contexts = new List<UnitContext>(eligibleUnits.Count);
            float minPositiveAdvance = float.MaxValue;
            bool anyUnitNotAtGoal = false;

            for (int i = 0; i < eligibleUnits.Count; i++)
            {
                AbstractActor actor = eligibleUnits[i];
                MoveType groundMoveType = actor.CanSprint && actor.MaxSprintDistance > 0f
                    ? MoveType.Sprinting
                    : MoveType.Walking;

                PathNodeGrid groundGrid = actor.Pathing.getGrid(groundMoveType);
                bool canJump = CanUnitJump(actor);

                Vector3 desiredFinalSlot = ClampToBounds(combat, safeRallyPoint + formationOffsets[actor.GUID], safeRallyPoint);
                List<Vector3> route = FindLongRangeRoute(combat, groundGrid, actor.CurrentPosition, desiredFinalSlot, hexWidth * 1.5f);
                float remainingDist = ComputePolylineLength(route);

                List<PathNode> groundNodes = groundGrid != null ? groundGrid.GetSampledPathNodes() : new List<PathNode>();
                List<PathNode> jumpNodes = canJump && actor is Mech mech
                    ? mech.JumpPathing.GetSampledPathNodes()
                    : null;

                float maxAdvance = ComputeMaxAdvanceAlongRoute(combat, actor, route, groundNodes, jumpNodes);

                var ctx = new UnitContext
                {
                    Actor = actor,
                    GroundMoveType = groundMoveType,
                    GroundGrid = groundGrid,
                    CanJump = canJump,
                    FinalSlot = desiredFinalSlot,
                    Route = route,
                    GroundNodes = groundNodes,
                    JumpNodes = jumpNodes,
                    RemainingRouteDist = remainingDist,
                    MaxAdvance = maxAdvance
                };
                contexts.Add(ctx);

                if (remainingDist > hexWidth * 1.15f)
                {
                    anyUnitNotAtGoal = true;
                    if (maxAdvance > hexWidth * 0.4f && maxAdvance < minPositiveAdvance)
                    {
                        minPositiveAdvance = maxAdvance;
                    }
                }
            }

            // Group pace matches the slowest advancing unit so fast units never race out front.
            float groupPace = (anyUnitNotAtGoal && minPositiveAdvance < float.MaxValue)
                ? minPositiveAdvance
                : 0f;

            // Compute a shared group anchor advancing along the slowest unit's terrain route.
            UnitContext paceSetter = PickPaceSetter(contexts);
            Vector3 safeFormationCenter = ClampToBounds(combat, formationCenter, currentCentroid);
            List<Vector3> groupRoute = paceSetter != null
                ? FindLongRangeRoute(combat, paceSetter.GroundGrid, safeFormationCenter, safeRallyPoint, hexWidth * 1.5f)
                : new List<Vector3> { safeFormationCenter, safeRallyPoint };

            Vector3 stepCenter = groupPace > 0f
                ? SamplePointAlongPolyline(groupRoute, groupPace)
                : safeRallyPoint;

            Vector3 nextLookAnchor = SamplePointAlongPolyline(groupRoute, groupPace + hexWidth * 3f);

            // Seed reserved hexes with every living actor that is NOT part of this moving batch so nobody overlaps them.
            var movingSet = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < contexts.Count; i++) movingSet.Add(contexts[i].Actor.GUID);

            var reservedHexes = new HashSet<HexPoint3>();
            List<AbstractActor> allActors = combat.AllActors;
            if (allActors != null)
            {
                for (int i = 0; i < allActors.Count; i++)
                {
                    AbstractActor other = allActors[i];
                    if (other == null || other.IsDead || other.IsFlaggedForDeath || movingSet.Contains(other.GUID)) continue;
                    if (UcuCompat.IsAttached(other)) continue;
                    reservedHexes.Add(combat.HexGrid.GetClosestHexPoint3OnGrid(other.CurrentIntendedPosition));
                }
            }

            // Assign destinations slowest-first (with GUID tie-breaker) so constrained units claim prime terrain first
            // and faster or jumping units flex around them cleanly.
            contexts.Sort((a, b) =>
            {
                int cmp = a.MaxAdvance.CompareTo(b.MaxAdvance);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Actor.GUID, b.Actor.GUID);
            });

            for (int i = 0; i < contexts.Count; i++)
            {
                UnitContext ctx = contexts[i];
                Vector3 formationSlotThisTurn = ClampToBounds(combat, stepCenter + formationOffsets[ctx.Actor.GUID], stepCenter);

                // If an obstacle forces this unit's own terrain route to detour around terrain, guide it along
                // its obstacle-aware route at the group's pace; otherwise hold the formation slot so stragglers
                // can catch up and fast units stay back in formation.
                Vector3 routeTarget = groupPace > 0f
                    ? SamplePointAlongPolyline(ctx.Route, groupPace)
                    : ctx.FinalSlot;

                bool detoured = ctx.RemainingRouteDist > FlatDistance(ctx.Actor.CurrentPosition, ctx.FinalSlot) * 1.25f;
                Vector3 turnTarget = ChooseTurnTarget(formationSlotThisTurn, routeTarget, ctx.FinalSlot, detoured, hexWidth);
                Vector3 lookTarget = FlatDistance(ctx.Actor.CurrentPosition, ctx.FinalSlot) > hexWidth * 2f
                    ? SamplePointAlongPolyline(ctx.Route, Mathf.Min(ctx.RemainingRouteDist, groupPace + hexWidth * 3f))
                    : nextLookAnchor;

                if (FlatDistance(turnTarget, lookTarget) < 1f)
                {
                    lookTarget = safeRallyPoint;
                }

                PlannedUnitOrder order = PickBestOrderForUnit(combat, ctx, turnTarget, lookTarget, reservedHexes, hexWidth);
                orders.Add(order);

                HexPoint3 claimedHex = combat.HexGrid.GetClosestHexPoint3OnGrid(
                    order.Kind == PlannedActionKind.Done ? ctx.Actor.CurrentPosition : order.Destination);
                reservedHexes.Add(claimedHex);
            }

            return orders;
        }

        private static UnitContext PickPaceSetter(List<UnitContext> contexts)
        {
            UnitContext best = null;
            for (int i = 0; i < contexts.Count; i++)
            {
                UnitContext c = contexts[i];
                if (c.GroundGrid == null) continue;
                if (best == null || (c.MaxAdvance > 0f && (best.MaxAdvance <= 0f || c.MaxAdvance < best.MaxAdvance)))
                {
                    best = c;
                }
            }
            return best;
        }

        private static Vector3 ChooseTurnTarget(Vector3 formationSlot, Vector3 routeTarget, Vector3 finalSlot, bool detoured, float hexWidth)
        {
            if (FlatDistance(formationSlot, finalSlot) <= hexWidth * 1.25f)
            {
                return finalSlot;
            }
            if (detoured && FlatDistance(formationSlot, routeTarget) > hexWidth * 3f)
            {
                return routeTarget;
            }
            return formationSlot;
        }

        private static PlannedUnitOrder PickBestOrderForUnit(
            CombatGameState combat,
            UnitContext ctx,
            Vector3 turnTarget,
            Vector3 lookTarget,
            HashSet<HexPoint3> reservedHexes,
            float hexWidth)
        {
            AbstractActor actor = ctx.Actor;
            float currentDistToTarget = FlatDistance(actor.CurrentPosition, turnTarget);

            PathNode bestGroundNode = null;
            float bestGroundScore = float.MaxValue;
            float bestGroundDist = float.MaxValue;

            if (ctx.GroundNodes != null)
            {
                for (int i = 0; i < ctx.GroundNodes.Count; i++)
                {
                    PathNode node = ctx.GroundNodes[i];
                    if (node == null || !node.IsValidDestination) continue;
                    Vector3 pos = node.Position;
                    if (!IsSafeDestination(combat, pos)) continue;
                    HexPoint3 hex = combat.HexGrid.GetClosestHexPoint3OnGrid(pos);
                    if (reservedHexes.Contains(hex)) continue;
                    if (!actor.IsAllowedToMoveToPosition(pos, null)) continue;

                    float distToTarget = FlatDistance(pos, turnTarget);
                    float terrainPenalty = ComputeTerrainPenalty(ctx.GroundGrid, node.MapTerrainDataCell);
                    float score = distToTarget + terrainPenalty * hexWidth * 0.2f;
                    if (score < bestGroundScore)
                    {
                        bestGroundScore = score;
                        bestGroundDist = distToTarget;
                        bestGroundNode = node;
                    }
                }
            }

            PathNode bestJumpNode = null;
            float bestJumpDist = float.MaxValue;
            if (ctx.CanJump && ctx.JumpNodes != null)
            {
                for (int i = 0; i < ctx.JumpNodes.Count; i++)
                {
                    PathNode node = ctx.JumpNodes[i];
                    if (node == null) continue;
                    Vector3 pos = node.Position;
                    if (!IsSafeDestination(combat, pos)) continue;
                    HexPoint3 hex = combat.HexGrid.GetClosestHexPoint3OnGrid(pos);
                    if (reservedHexes.Contains(hex)) continue;
                    if (!actor.IsAllowedToMoveToPosition(pos, null)) continue;

                    float distToTarget = FlatDistance(pos, turnTarget);
                    if (distToTarget < bestJumpDist)
                    {
                        bestJumpDist = distToTarget;
                        bestJumpNode = node;
                    }
                }
            }

            // Prefer sprinting over jumping unless jumping meaningfully keeps the unit in formation
            // (e.g., clearing cliffs, water, or rough terrain that ground sprint cannot match).
            bool useJump = false;
            if (bestJumpNode != null)
            {
                bool groundReachedSlot = bestGroundNode != null && bestGroundDist <= hexWidth * 1.25f;
                if (bestGroundNode == null)
                {
                    useJump = bestJumpDist + hexWidth * 0.5f < currentDistToTarget;
                }
                else if (!groundReachedSlot && bestJumpDist + hexWidth * 0.75f < bestGroundDist)
                {
                    useJump = true;
                }
            }

            if (useJump)
            {
                if (bestJumpDist + hexWidth * 0.45f < currentDistToTarget)
                {
                    return new PlannedUnitOrder
                    {
                        Actor = actor,
                        Kind = PlannedActionKind.Jump,
                        MoveType = MoveType.Jumping,
                        Destination = bestJumpNode.Position,
                        LookTarget = lookTarget
                    };
                }
            }
            else if (bestGroundNode != null)
            {
                bool movedMeaningfully = FlatDistance(bestGroundNode.Position, actor.CurrentPosition) >= hexWidth * 0.5f;
                bool improvesSlot = bestGroundDist + hexWidth * 0.4f < currentDistToTarget;
                HexPoint3 curHex = combat.HexGrid.GetClosestHexPoint3OnGrid(actor.CurrentPosition);
                if (movedMeaningfully && (improvesSlot || reservedHexes.Contains(curHex)))
                {
                    return new PlannedUnitOrder
                    {
                        Actor = actor,
                        Kind = PlannedActionKind.Move,
                        MoveType = ctx.GroundMoveType,
                        Destination = bestGroundNode.Position,
                        LookTarget = lookTarget
                    };
                }
            }

            return new PlannedUnitOrder
            {
                Actor = actor,
                Kind = PlannedActionKind.Done,
                MoveType = MoveType.None,
                Destination = actor.CurrentPosition,
                LookTarget = lookTarget
            };
        }

        private static float ComputeTerrainPenalty(PathNodeGrid grid, MapTerrainDataCell cell)
        {
            if (grid == null || cell == null) return 0f;
            float cost = grid.GetTerrainCost(cell);
            float normal = grid.Capabilities != null ? grid.Capabilities.MoveCostNormal : 1f;
            if (normal <= 0.01f) normal = 1f;
            return Mathf.Clamp((cost / normal) - 1f, -0.35f, 3f);
        }

        private static float ComputeMaxAdvanceAlongRoute(
            CombatGameState combat,
            AbstractActor actor,
            List<Vector3> route,
            List<PathNode> groundNodes,
            List<PathNode> jumpNodes)
        {
            if (route == null || route.Count < 2) return 0f;

            float bestProgress = 0f;
            float totalLen = ComputePolylineLength(route);
            if (totalLen < 1f) return 0f;

            if (groundNodes != null)
            {
                for (int i = 0; i < groundNodes.Count; i++)
                {
                    PathNode node = groundNodes[i];
                    if (node == null || !node.IsValidDestination) continue;
                    if (!IsSafeDestination(combat, node.Position) || !actor.IsAllowedToMoveToPosition(node.Position, null)) continue;
                    float progress = ProjectProgressAlongPolyline(route, node.Position);
                    if (progress > bestProgress) bestProgress = progress;
                }
            }

            if (jumpNodes != null)
            {
                for (int i = 0; i < jumpNodes.Count; i++)
                {
                    PathNode node = jumpNodes[i];
                    if (node == null) continue;
                    if (!IsSafeDestination(combat, node.Position) || !actor.IsAllowedToMoveToPosition(node.Position, null)) continue;
                    float progress = ProjectProgressAlongPolyline(route, node.Position);
                    if (progress > bestProgress) bestProgress = progress;
                }
            }

            return Mathf.Min(bestProgress, totalLen);
        }

        /// <summary>
        /// Hex-grid A* using the unit's live PathNodeGrid terrain-cost and blocker evaluation (no BehaviorTree dependency).
        /// </summary>
        private static List<Vector3> FindLongRangeRoute(
            CombatGameState combat,
            PathNodeGrid grid,
            Vector3 startPos,
            Vector3 goalPos,
            float goalRadius)
        {
            if (grid == null)
            {
                return new List<Vector3> { startPos, goalPos };
            }

            HexGrid hexGrid = combat.HexGrid;
            MapMetaData mapMetaData = combat.MapMetaData;
            EncounterBoundaryChunkGameLogic boundary = combat.EncounterLayerData != null
                ? combat.EncounterLayerData.encounterBoundaryChunk
                : null;
            bool enforceBounds = boundary != null && boundary.IsInEncounterBounds(startPos);

            HexPoint3 startHex = hexGrid.GetClosestHexPoint3OnGrid(startPos);
            HexPoint3 goalHex = hexGrid.GetClosestHexPoint3OnGrid(goalPos);
            Vector3 goalWorld = HexToWorld(hexGrid, mapMetaData, goalHex);

            if (startHex.Equals(goalHex) || FlatDistance(startPos, goalWorld) <= goalRadius)
            {
                return new List<Vector3> { startPos, goalWorld };
            }

            var open = new HeapQueue<HexSearchNode>();
            var gScore = new Dictionary<HexPoint3, float>();
            var cameFrom = new Dictionary<HexPoint3, HexPoint3>();
            var closed = new HashSet<HexPoint3>();

            open.Push(new HexSearchNode(startHex, 0f, FlatDistance(startPos, goalWorld) * HeuristicScale));
            gScore[startHex] = 0f;

            HexPoint3 bestHex = startHex;
            float bestDistToGoal = FlatDistance(startPos, goalWorld);
            bool foundGoal = false;
            int expansions = 0;

            while (!open.IsEmpty() && expansions < MaxLongRangeExpansions)
            {
                HexSearchNode current = open.PopMinimum();
                if (!closed.Add(current.Hex)) continue;
                expansions++;

                Vector3 curPos = HexToWorld(hexGrid, mapMetaData, current.Hex);
                float distToGoal = FlatDistance(curPos, goalWorld);
                if (distToGoal < bestDistToGoal)
                {
                    bestDistToGoal = distToGoal;
                    bestHex = current.Hex;
                }

                if (current.Hex.Equals(goalHex) || distToGoal <= goalRadius)
                {
                    bestHex = current.Hex;
                    foundGoal = true;
                    break;
                }

                for (int dir = 0; dir < 6; dir++)
                {
                    HexPoint3 nextHex = current.Hex.Step(dir);
                    if (closed.Contains(nextHex)) continue;

                    Vector3 nextPos = HexToWorld(hexGrid, mapMetaData, nextHex);
                    if (!mapMetaData.IsWithinBounds(nextPos)) continue;
                    if (enforceBounds && !boundary.IsInEncounterBounds(nextPos)) continue;

                    // GetTerrainModifiedCost already invokes FindBlockerReciprocal and returns 99999.9f on blockers.
                    float stepCost = grid.GetTerrainModifiedCost(curPos, nextPos);
                    if (stepCost >= ImpassableCost || float.IsNaN(stepCost) || float.IsInfinity(stepCost)) continue;
                    if (stepCost < 0.01f) stepCost = 0.01f;

                    float tentativeG = current.Cost + stepCost;
                    if (gScore.TryGetValue(nextHex, out float existingG) && tentativeG >= existingG) continue;

                    gScore[nextHex] = tentativeG;
                    cameFrom[nextHex] = current.Hex;
                    float h = FlatDistance(nextPos, goalWorld) * HeuristicScale;
                    open.Push(new HexSearchNode(nextHex, tentativeG, tentativeG + h));
                }
            }

            var path = new List<Vector3>();
            HexPoint3 trace = bestHex;
            int guard = MaxLongRangeExpansions + 4;
            while (guard-- > 0)
            {
                path.Add(HexToWorld(hexGrid, mapMetaData, trace));
                if (trace.Equals(startHex) || !cameFrom.TryGetValue(trace, out HexPoint3 prev)) break;
                trace = prev;
            }
            path.Reverse();

            if (path.Count == 0)
            {
                path.Add(startPos);
            }
            else
            {
                path[0] = startPos;
            }

            if (foundGoal && FlatDistance(path[path.Count - 1], goalPos) > 1f)
            {
                path.Add(goalPos);
            }
            else if (path.Count == 1)
            {
                path.Add(goalPos);
            }

            return path;
        }

        internal static bool IsSafeDestination(CombatGameState combat, Vector3 pos)
        {
            if (combat == null || combat.MapMetaData == null) return false;
            if (!combat.MapMetaData.IsWithinBounds(pos)) return false;
            MapTerrainDataCell cell = combat.MapMetaData.GetCellAt(pos);
            if (cell == null) return false;
            return !SplatMapInfo.IsDropshipLandingZone(cell.terrainMask)
                && !SplatMapInfo.IsDropPodLandingZone(cell.terrainMask)
                && !SplatMapInfo.IsDangerousLocation(cell.terrainMask)
                && !SplatMapInfo.IsImpassable(cell.terrainMask);
        }

        /// <summary>
        /// Projects worldPos inside both MapMetaData and EncounterBoundaryChunk bounds (pulling back toward
        /// inBoundsFallback if outside), then snaps to the nearest in-bounds hex.
        /// </summary>
        internal static Vector3 ClampToBounds(CombatGameState combat, Vector3 worldPos, Vector3 inBoundsFallback)
        {
            if (combat == null || combat.MapMetaData == null) return worldPos;
            MapMetaData meta = combat.MapMetaData;
            EncounterBoundaryChunkGameLogic boundary = combat.EncounterLayerData != null
                ? combat.EncounterLayerData.encounterBoundaryChunk
                : null;

            bool IsInside(Vector3 p) => meta.IsWithinBounds(p) && (boundary == null || boundary.IsInEncounterBounds(p));

            Vector3 candidate = worldPos;
            if (!IsInside(candidate) && IsInside(inBoundsFallback))
            {
                float lo = 0f;
                float hi = 1f;
                for (int i = 0; i < 12; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 probe = Vector3.Lerp(inBoundsFallback, worldPos, mid);
                    if (IsInside(probe)) lo = mid;
                    else hi = mid;
                }
                candidate = Vector3.Lerp(inBoundsFallback, worldPos, lo);
            }

            if (combat.HexGrid != null)
            {
                Vector3 snapped = combat.HexGrid.GetClosestPointOnGrid(candidate);
                if (IsInside(snapped)) candidate = snapped;
            }

            if (meta.IsWithinBounds(candidate))
            {
                candidate.y = meta.GetLerpedHeightAt(candidate);
            }
            return candidate;
        }

        private static Vector3 HexToWorld(HexGrid hexGrid, MapMetaData mapMetaData, HexPoint3 hex)
        {
            Vector3 pos = hexGrid.HexAxialToCartesian(new Vector2(hex.q, hex.r));
            if (mapMetaData.IsWithinBounds(pos))
            {
                pos.y = mapMetaData.GetLerpedHeightAt(pos);
            }
            return pos;
        }

        internal static Vector3 ComputeCentroid(List<AbstractActor> units)
        {
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < units.Count; i++) sum += units[i].CurrentPosition;
            return units.Count > 0 ? sum / units.Count : Vector3.zero;
        }

        private static float ComputePolylineLength(List<Vector3> poly)
        {
            if (poly == null || poly.Count < 2) return 0f;
            float total = 0f;
            for (int i = 1; i < poly.Count; i++) total += FlatDistance(poly[i - 1], poly[i]);
            return total;
        }

        private static Vector3 SamplePointAlongPolyline(List<Vector3> poly, float distance)
        {
            if (poly == null || poly.Count == 0) return Vector3.zero;
            if (poly.Count == 1 || distance <= 0f) return poly[0];

            float remaining = distance;
            for (int i = 1; i < poly.Count; i++)
            {
                float seg = FlatDistance(poly[i - 1], poly[i]);
                if (seg <= 0.001f) continue;
                if (remaining <= seg)
                {
                    return Vector3.Lerp(poly[i - 1], poly[i], remaining / seg);
                }
                remaining -= seg;
            }
            return poly[poly.Count - 1];
        }

        private static float ProjectProgressAlongPolyline(List<Vector3> poly, Vector3 point)
        {
            if (poly == null || poly.Count < 2) return 0f;

            float bestDistSq = float.MaxValue;
            float bestProgress = 0f;
            float accumulated = 0f;

            for (int i = 1; i < poly.Count; i++)
            {
                Vector3 a = poly[i - 1];
                Vector3 b = poly[i];
                float dx = b.x - a.x;
                float dz = b.z - a.z;
                float segLenSq = dx * dx + dz * dz;
                if (segLenSq <= 0.0001f) continue;

                float t = Mathf.Clamp01(((point.x - a.x) * dx + (point.z - a.z) * dz) / segLenSq);
                float px = a.x + dx * t;
                float pz = a.z + dz * t;
                float ex = point.x - px;
                float ez = point.z - pz;
                float distSq = ex * ex + ez * ez;
                float segLen = Mathf.Sqrt(segLenSq);

                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestProgress = accumulated + segLen * t;
                }
                accumulated += segLen;
            }
            return bestProgress;
        }

        internal static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
