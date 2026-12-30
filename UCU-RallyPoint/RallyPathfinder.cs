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
        public bool AtRallyGoal;
        public string DiagnosticReason;
    }

    /// <summary>
    /// Computes terrain-aware, hazard-avoiding multi-turn hex routes using each unit's live PathNodeGrid and paces
    /// the group at the slowest unit's speed while preserving starting formation offsets.
    /// </summary>
    internal static class RallyPathfinder
    {
        private const int MaxLongRangeExpansions = 6000;
        private const int MaxFineRangeExpansions = 8000;
        private const float ImpassableCost = 90000f;
        private const float HeuristicScale = 0.75f; // stays admissible when roads have < 1.0 terrain cost
        private const int FineStepCells = 3; // 3 * 4m = 12m, matching HBS PathNodeGrid resolution

        private const float SevereHazardPenalty = 360f;
        private const float MajorHazardPenalty = 240f;
        private const float ModerateHazardPenalty = 100f;
        private const float MinorHazardPenalty = 25f;

        private struct RouteProjectionCandidate
        {
            public float DistSq;
            public float Progress;
            public Vector3 Point;
        }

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

        private sealed class FineSearchNode : IComparable<FineSearchNode>, IComparable
        {
            public readonly Point Cell;
            public readonly float Cost;
            public readonly float EstimatedTotal;

            public FineSearchNode(Point cell, float cost, float estimatedTotal)
            {
                Cell = cell;
                Cost = cost;
                EstimatedTotal = estimatedTotal;
            }

            public int CompareTo(FineSearchNode other)
            {
                if (other == null) return 1;
                int cmp = EstimatedTotal.CompareTo(other.EstimatedTotal);
                if (cmp != 0) return cmp;
                cmp = Cell.X.CompareTo(other.Cell.X);
                return cmp != 0 ? cmp : Cell.Z.CompareTo(other.Cell.Z);
            }

            public int CompareTo(object obj)
            {
                return obj is FineSearchNode other ? CompareTo(other) : 1;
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
            public bool FoundGoal;
            public List<PathNode> GroundNodes;
            public Dictionary<PathNode, float> PathHazards;
            public List<PathNode> JumpNodes;
            public float RemainingRouteDist;
            public float MaxAdvance;
        }

        internal static MoveType PreferredGroundMoveType(AbstractActor actor)
        {
            return actor != null && actor.CanSprint && actor.MaxSprintDistance > 0f
                ? MoveType.Sprinting
                : MoveType.Walking;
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

        internal static bool IsDeployDirectorActor(AbstractActor actor)
        {
            if (actor == null) return false;
            if (actor.UnitType == UnitType.UNDEFINED) return true;
            if (actor is Mech mech && mech.MechDef != null && mech.MechDef.Description != null)
            {
                string id = mech.MechDef.Description.Id;
                if (!string.IsNullOrEmpty(id) && id.IndexOf("deploy_director", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        internal static bool IsEligibleUnit(AbstractActor actor, CombatHUD hud)
        {
            if (actor == null || actor.IsDead || actor.IsFlaggedForDeath) return false;
            if (IsDeployDirectorActor(actor)) return false;
            if (actor.Pathing == null || !actor.CanMove || actor.IsProne) return false;
            if (!string.IsNullOrEmpty(actor.MoveRestrictedRegionID) || actor.ForceMeleeMovesOnly) return false;
            if (actor.HasActivatedThisRound || actor.HasBegunActivation || actor.HasMovedThisRound) return false;
            if (UcuCompat.IsOtherPlayersUnit(hud, actor)) return false;
            if (UcuCompat.IsMovementLocked(actor) || !UcuCompat.IsMovementOnline(actor)) return false;
            if (actor.Combat != null && actor.Combat.MapMetaData != null && !actor.Combat.MapMetaData.IsWithinBounds(actor.CurrentPosition))
            {
                return false;
            }
            return actor.MaxSprintDistance > 0f || actor.MaxWalkDistance > 0f || CanUnitJump(actor);
        }

        internal static bool CanUnitJump(AbstractActor actor)
        {
            if (!Main.Settings.AllowJump) return false;
            if (!(actor is Mech mech)) return false;
            return mech.WorkingJumpjets > 0 && mech.JumpDistance > 0f && mech.JumpPathing != null;
        }

        /// <summary>
        /// Samples valid jump landing hexes for mech with terrain height populated BEFORE checking 3D jump range.
        /// Works around HBS's JumpPathing.GetHexGridSampledPathNodes(), which measures 3D distance against HexGrid's
        /// y=0 points before calling GetLerpedHeightAt and returns zero nodes on maps whose terrain elevation exceeds
        /// JumpDistance (e.g. a 4-jumpjet Blackjack at 150m on maps at y=169-182m).
        /// </summary>
        internal static List<PathNode> SampleJumpNodes(CombatGameState combat, Mech mech)
        {
            if (combat == null || combat.Constants == null || combat.HexGrid == null || combat.MapMetaData == null
                || combat.EncounterLayerData == null || mech == null || mech.JumpPathing == null
                || mech.Pathing == null || mech.PathingCaps == null)
            {
                return null;
            }

            float jumpDist = mech.JumpDistance;
            float hexWidth = combat.HexGrid.HexWidth;
            if (jumpDist <= 0f || hexWidth <= 0.01f)
            {
                return null;
            }

            // Retail Jump UI evaluates landing spots with MoveType.Walking. Previous rally rounds leave MoveType at
            // Sprinting (and manual reverse leaves Backward), which would apply sprint/backward terrain costs or a 0m
            // MaxCost inside JumpPathing.IsValidLandingSpot. Prefer Walking when initialized, falling back to Sprinting.
            MoveType sampleMoveType = MoveType.Walking;
            PathNodeGrid selectedGrid = mech.Pathing.getGrid(MoveType.Walking);
            if (selectedGrid == null || selectedGrid.MaxDistance <= 0f)
            {
                PathNodeGrid sprintGrid = mech.Pathing.getGrid(MoveType.Sprinting);
                if (sprintGrid != null && sprintGrid.MaxDistance > 0f)
                {
                    sampleMoveType = MoveType.Sprinting;
                    selectedGrid = sprintGrid;
                }
            }

            if (selectedGrid == null || selectedGrid.Capabilities == null
                || selectedGrid.MaxDistance <= 0f || selectedGrid.OneXUnit <= 0f || selectedGrid.OneZUnit <= 0f)
            {
                return null;
            }

            MoveType savedMoveType = mech.Pathing.MoveType;
            mech.Pathing.MoveType = sampleMoveType;
            try
            {
                if (!combat.Constants.MoveConstants.ExperimentalFlag)
                {
                    return mech.JumpPathing.GetSampledPathNodes();
                }

                var list = new List<PathNode>();
                List<AbstractActor> allActors = combat.AllActors;
                allActors.Remove(mech);
                allActors.RemoveAll(a => a == null || a.IsDead);

                int radius = Mathf.CeilToInt(1.5f * jumpDist / hexWidth);
                List<Vector3> candidates = combat.HexGrid.GetGridPointsAroundPointWithinRadius(mech.CurrentPosition, radius);
                for (int i = 0; i < candidates.Count; i++)
                {
                    Vector3 pos = candidates[i];
                    if (FlatDistance(pos, mech.CurrentPosition) > jumpDist) continue;
                    if (!combat.MapMetaData.IsWithinBounds(pos)) continue;
                    if (!PathNode.IsLegalWorldPathLocationForActor(pos, mech)) continue;

                    pos.y = combat.MapMetaData.GetLerpedHeightAt(pos);
                    if (Vector3.Distance(pos, mech.CurrentPosition) > jumpDist) continue;

                    if (mech.JumpPathing.IsValidLandingSpot(pos, allActors))
                    {
                        list.Add(new PathNode(null, -1, -1, pos, 0, null, null, null));
                    }
                }
                return list;
            }
            finally
            {
                mech.Pathing.MoveType = savedMoveType;
            }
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

            // Prepare each unit's live PathNodeGrid first so we can snap safeRallyPoint using the most permissive
            // non-airborne ground climber in the batch (rejecting sheer cliffs without letting a wheeled vehicle
            // shift a mech lance or letting a VTOL snap a ground lance onto a cliff/lake).
            var contexts = new List<UnitContext>(eligibleUnits.Count);
            AbstractActor anchorActor = eligibleUnits[0];
            PathNodeGrid anchorGrid = null;
            float bestAnchorGrade = -1f;
            bool anchorIsGround = false;

            for (int i = 0; i < eligibleUnits.Count; i++)
            {
                AbstractActor actor = eligibleUnits[i];
                MoveType groundMoveType = PreferredGroundMoveType(actor);
                PathNodeGrid groundGrid = actor.Pathing.getGrid(groundMoveType);

                // If the sprint grid produced no reachable destinations (e.g., mod sprint restriction), try walking.
                List<PathNode> groundNodes = groundGrid != null ? groundGrid.GetSampledPathNodes() : new List<PathNode>();
                if (groundNodes.Count == 0 && groundMoveType == MoveType.Sprinting && actor.MaxWalkDistance > 0f)
                {
                    PathNodeGrid walkGrid = actor.Pathing.getGrid(MoveType.Walking);
                    if (walkGrid != null)
                    {
                        int walkGuard = 40;
                        while (walkGrid.OpenCount > 0 && walkGuard-- > 0) walkGrid.UpdateBuild(500);
                        List<PathNode> walkNodes = walkGrid.GetSampledPathNodes();
                        if (walkNodes.Count > 0)
                        {
                            groundMoveType = MoveType.Walking;
                            groundGrid = walkGrid;
                            groundNodes = walkNodes;
                        }
                    }
                }

                if (groundGrid != null && groundGrid.Capabilities != null)
                {
                    bool isGround = !UcuCompat.IsAirborne(actor);
                    float grade = groundGrid.Capabilities.MaxGrade;
                    if ((isGround && !anchorIsGround) || (isGround == anchorIsGround && grade > bestAnchorGrade))
                    {
                        anchorIsGround = isGround;
                        bestAnchorGrade = grade;
                        anchorActor = actor;
                        anchorGrid = groundGrid;
                    }
                }

                bool canJump = CanUnitJump(actor);
                Dictionary<PathNode, float> pathHazards = ComputeNodePathHazards(combat, actor, groundGrid, groundNodes);
                List<PathNode> jumpNodes = canJump && actor is Mech mech
                    ? SampleJumpNodes(combat, mech)
                    : null;

                contexts.Add(new UnitContext
                {
                    Actor = actor,
                    GroundMoveType = groundMoveType,
                    GroundGrid = groundGrid,
                    CanJump = canJump,
                    GroundNodes = groundNodes,
                    PathHazards = pathHazards,
                    JumpNodes = jumpNodes
                });
            }

            Vector3 safeRallyPoint = FindNearestPassableHex(combat, anchorActor, anchorGrid, rallyPoint, currentCentroid);

            // Build per-unit cell-verified, elevation- and hazard-aware long-range routes.
            var advancingRemaining = new List<float>(contexts.Count);
            float minUnpinchedAdvance = float.MaxValue;
            float minPositiveAdvance = float.MaxValue;
            bool anyUnitNotAtGoal = false;

            for (int i = 0; i < contexts.Count; i++)
            {
                UnitContext ctx = contexts[i];
                Vector3 desiredFinalSlot = FindNearestPassableHex(
                    combat, ctx.Actor, ctx.GroundGrid, safeRallyPoint + formationOffsets[ctx.Actor.GUID], safeRallyPoint);
                List<Vector3> route = FindLongRangeRoute(
                    combat, ctx.Actor, ctx.GroundGrid, ctx.Actor.CurrentPosition, desiredFinalSlot, hexWidth * 1.5f,
                    ctx.GroundNodes, ctx.PathHazards, out bool foundGoal);
                float remainingDist = ComputePolylineLength(route);

                float maxAdvance = ComputeMaxAdvanceAlongRoute(
                    combat, ctx.Actor, ctx.GroundGrid, route, ctx.GroundNodes, ctx.PathHazards, ctx.JumpNodes, hexWidth);

                ctx.FinalSlot = desiredFinalSlot;
                ctx.Route = route;
                ctx.FoundGoal = foundGoal;
                ctx.RemainingRouteDist = remainingDist;
                ctx.MaxAdvance = maxAdvance;

                if (remainingDist > hexWidth * 1.15f)
                {
                    anyUnitNotAtGoal = true;
                    advancingRemaining.Add(remainingDist);
                    if (maxAdvance >= hexWidth * 2f && maxAdvance < minUnpinchedAdvance)
                    {
                        minUnpinchedAdvance = maxAdvance;
                    }
                    if (maxAdvance >= hexWidth * 0.45f && maxAdvance < minPositiveAdvance)
                    {
                        minPositiveAdvance = maxAdvance;
                    }
                }
            }

            // Group pace matches the slowest un-pinched advancing unit so fast units never race out front, while
            // a single unit temporarily pinched under 2 hexes (e.g. tight bluff/rock) cannot freeze the rest of the team.
            float groupPace = 0f;
            if (anyUnitNotAtGoal)
            {
                if (minUnpinchedAdvance < float.MaxValue) groupPace = minUnpinchedAdvance;
                else if (minPositiveAdvance < float.MaxValue) groupPace = minPositiveAdvance;
            }

            // Use the median remaining distance among advancing units only for catch-up (never to stall other units
            // when a wheeled vehicle detours around hills or when two lances drop far apart).
            float medianRemaining = 0f;
            if (advancingRemaining.Count > 0)
            {
                advancingRemaining.Sort();
                medianRemaining = advancingRemaining[advancingRemaining.Count / 2];
            }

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
                bool atGoal = ctx.RemainingRouteDist <= hexWidth * 1.15f;

                // Pace every advancing unit at groupPace along its OWN passable route, allowing stragglers
                // (e.g., a rear lance or a unit that detoured around terrain) to catch up toward the median,
                // while never driving another unit's advance to 0 because of one unit's detour.
                float desiredAdvance;
                if (atGoal)
                {
                    desiredAdvance = 0f;
                }
                else
                {
                    float pace = groupPace > 0f ? groupPace : ctx.MaxAdvance;
                    float baseAdvance = Mathf.Min(pace, ctx.RemainingRouteDist);
                    float catchUp = ctx.FoundGoal ? Mathf.Max(0f, ctx.RemainingRouteDist - medianRemaining) : 0f;
                    desiredAdvance = ctx.MaxAdvance > 0f
                        ? Mathf.Clamp(baseAdvance + catchUp, Mathf.Min(baseAdvance, ctx.MaxAdvance), ctx.MaxAdvance)
                        : baseAdvance;
                }

                Vector3 turnTarget = desiredAdvance > 0f
                    ? SamplePointAlongPolyline(ctx.Route, desiredAdvance)
                    : ctx.FinalSlot;

                Vector3 lookTarget = ctx.RemainingRouteDist > hexWidth * 2f
                    ? SamplePointAlongPolyline(ctx.Route, Mathf.Min(ctx.RemainingRouteDist, desiredAdvance + hexWidth * 3f))
                    : safeRallyPoint;

                if (FlatDistance(turnTarget, lookTarget) < 1f)
                {
                    lookTarget = safeRallyPoint;
                }

                PlannedUnitOrder order = PickBestOrderForUnit(
                    combat, ctx, atGoal, desiredAdvance, turnTarget, lookTarget, groupPace, reservedHexes, hexWidth);
                orders.Add(order);

                HexPoint3 claimedHex = combat.HexGrid.GetClosestHexPoint3OnGrid(
                    order.Kind == PlannedActionKind.Done ? ctx.Actor.CurrentPosition : order.Destination);
                reservedHexes.Add(claimedHex);
            }

            return orders;
        }

        private static PlannedUnitOrder PickBestOrderForUnit(
            CombatGameState combat,
            UnitContext ctx,
            bool atGoal,
            float desiredAdvance,
            Vector3 turnTarget,
            Vector3 lookTarget,
            float groupPace,
            HashSet<HexPoint3> reservedHexes,
            float hexWidth)
        {
            AbstractActor actor = ctx.Actor;
            float maxProjDist = Mathf.Max(desiredAdvance, ctx.MaxAdvance) + hexWidth * 3f;
            float currentEndpointHazard = EvaluatePosHazard(combat, actor, actor.CurrentPosition, isEndpoint: true);
            float currentDistToTarget = FlatDistance(actor.CurrentPosition, turnTarget);
            HexPoint3 curHex = combat.HexGrid.GetClosestHexPoint3OnGrid(actor.CurrentPosition);
            bool mustVacate = reservedHexes.Contains(curHex);

            if (atGoal && currentEndpointHazard <= 0f && !mustVacate)
            {
                return new PlannedUnitOrder
                {
                    Actor = actor,
                    Kind = PlannedActionKind.Done,
                    MoveType = MoveType.None,
                    Destination = actor.CurrentPosition,
                    LookTarget = lookTarget,
                    AtRallyGoal = true,
                    DiagnosticReason = "at-rally-goal"
                };
            }

            float minMoveDist = hexWidth * 0.4f;
            float minProgressGain = hexWidth * 0.45f;

            PathNode bestGroundNode = null;
            float bestGroundScore = float.MaxValue;
            float bestGroundProgress = 0f;
            float bestGroundHazard = float.MaxValue;
            float bestGroundLateral = float.MaxValue;
            float maxSeenGroundProg = 0f;
            float maxSeenGroundDirect = float.MinValue;

            if (ctx.GroundNodes != null)
            {
                for (int i = 0; i < ctx.GroundNodes.Count; i++)
                {
                    PathNode node = ctx.GroundNodes[i];
                    if (node == null || !node.IsValidDestination) continue;
                    Vector3 pos = node.Position;
                    if (FlatDistance(pos, actor.CurrentPosition) < minMoveDist) continue;
                    if (!IsSafeDestination(combat, actor, ctx.GroundGrid, pos)) continue;
                    HexPoint3 hex = combat.HexGrid.GetClosestHexPoint3OnGrid(pos);
                    if (reservedHexes.Contains(hex)) continue;
                    if (!actor.IsAllowedToMoveToPosition(pos, null)) continue;

                    float directGain = currentDistToTarget - FlatDistance(pos, turnTarget);
                    float routeScore;
                    float projProgress;
                    float lateralDist;
                    if (TryProjectOntoRoute(combat, actor, ctx.GroundGrid, ctx.Route, pos, maxProjDist, hexWidth, isJump: false, out projProgress, out lateralDist))
                    {
                        routeScore = Mathf.Abs(desiredAdvance - projProgress) + lateralDist * 1.15f;
                    }
                    else
                    {
                        projProgress = 0f;
                        lateralDist = FlatDistance(pos, turnTarget);
                        routeScore = lateralDist + 500f;
                    }

                    if (projProgress > maxSeenGroundProg) maxSeenGroundProg = projProgress;
                    if (directGain > maxSeenGroundDirect) maxSeenGroundDirect = directGain;

                    float walkHazard = ctx.PathHazards != null && ctx.PathHazards.TryGetValue(node, out float h) ? h : 0f;
                    float endHazard = EvaluatePosHazard(combat, actor, pos, isEndpoint: true);
                    float totalHazard = walkHazard + endHazard;

                    // Only accept nodes that actually satisfy the movement acceptance criterion so a 0m stand-still
                    // node can never outscore a genuinely advancing node and stall the unit.
                    // Waive walkHazard only when escaping a real hazard (>= ModerateHazardPenalty) so a unit inside
                    // multi-cell fire/lava can exit, while a unit in benign 25f terrain never crosses a worse hazard.
                    bool escapesHazard = currentEndpointHazard > 0f
                        && endHazard + 10f < currentEndpointHazard
                        && (totalHazard + 10f < currentEndpointHazard || currentEndpointHazard >= ModerateHazardPenalty);
                    bool qualifies = (!atGoal && (projProgress >= minProgressGain || directGain >= minProgressGain))
                        || escapesHazard
                        || mustVacate;
                    if (!qualifies) continue;

                    float terrainPenalty = ComputeTerrainPenalty(ctx.GroundGrid, node.MapTerrainDataCell);
                    float score = routeScore + totalHazard + terrainPenalty * hexWidth * 0.2f;

                    if (score < bestGroundScore)
                    {
                        bestGroundScore = score;
                        bestGroundProgress = projProgress;
                        bestGroundHazard = totalHazard;
                        bestGroundLateral = lateralDist;
                        bestGroundNode = node;
                    }
                }
            }

            PathNode bestJumpNode = null;
            float bestJumpScore = float.MaxValue;
            float bestJumpHazard = float.MaxValue;
            bool bestJumpCrossesBarrier = false;

            if (ctx.CanJump && ctx.JumpNodes != null)
            {
                float currentDistToFinal = FlatDistance(actor.CurrentPosition, ctx.FinalSlot);
                for (int i = 0; i < ctx.JumpNodes.Count; i++)
                {
                    PathNode node = ctx.JumpNodes[i];
                    if (node == null) continue;
                    Vector3 pos = node.Position;
                    if (FlatDistance(pos, actor.CurrentPosition) < minMoveDist) continue;
                    if (!IsSafeDestination(combat, actor, ctx.GroundGrid, pos)) continue;
                    HexPoint3 hex = combat.HexGrid.GetClosestHexPoint3OnGrid(pos);
                    if (reservedHexes.Contains(hex)) continue;
                    if (!actor.IsAllowedToMoveToPosition(pos, null)) continue;

                    float endHazard = EvaluatePosHazard(combat, actor, pos, isEndpoint: true);
                    float directGain = currentDistToTarget - FlatDistance(pos, turnTarget);
                    float routeScore;
                    float projProgress;
                    bool crossesBarrier = false;

                    if (TryProjectOntoRoute(combat, actor, ctx.GroundGrid, ctx.Route, pos, maxProjDist, hexWidth, isJump: true, out projProgress, out float lateralDist))
                    {
                        routeScore = Mathf.Abs(desiredAdvance - projProgress) + lateralDist * 1.15f;
                    }
                    else if (!ctx.FoundGoal)
                    {
                        // No land route exists across an unbridged water/cliff barrier; allow jumpers to clear it.
                        float gainTowardFinal = currentDistToFinal - FlatDistance(pos, ctx.FinalSlot);
                        float targetGain = groupPace > 0f ? groupPace : hexWidth * 3f;
                        projProgress = Mathf.Max(0f, gainTowardFinal);
                        routeScore = Mathf.Abs(targetGain - projProgress);
                        crossesBarrier = gainTowardFinal > hexWidth;
                    }
                    else
                    {
                        projProgress = 0f;
                        routeScore = FlatDistance(pos, turnTarget) + 500f;
                    }

                    bool qualifies = (!atGoal && (projProgress >= minProgressGain || directGain >= minProgressGain))
                        || (currentEndpointHazard > 0f && endHazard + 10f < currentEndpointHazard)
                        || mustVacate;
                    if (!qualifies) continue;

                    float score = routeScore + endHazard;
                    if (score < bestJumpScore)
                    {
                        bestJumpScore = score;
                        bestJumpHazard = endHazard;
                        bestJumpCrossesBarrier = crossesBarrier;
                        bestJumpNode = node;
                    }
                }
            }

            // Prefer sprinting over jumping unless jumping meaningfully keeps the unit in formation or clears a hazard/barrier.
            bool useJump = false;
            if (bestJumpNode != null)
            {
                bool groundCleanAtSlot = bestGroundNode != null
                    && bestGroundHazard < ModerateHazardPenalty
                    && Mathf.Abs(desiredAdvance - bestGroundProgress) <= hexWidth * 1.25f
                    && bestGroundLateral <= hexWidth * 1.25f;

                if (bestGroundNode == null)
                {
                    useJump = true;
                }
                else if (bestJumpCrossesBarrier && bestJumpHazard <= bestGroundHazard)
                {
                    useJump = true;
                }
                else if (!groundCleanAtSlot && bestJumpScore + hexWidth * 0.75f < bestGroundScore)
                {
                    useJump = true;
                }
            }

            if (useJump)
            {
                return new PlannedUnitOrder
                {
                    Actor = actor,
                    Kind = PlannedActionKind.Jump,
                    MoveType = MoveType.Jumping,
                    Destination = bestJumpNode.Position,
                    LookTarget = lookTarget,
                    AtRallyGoal = atGoal
                };
            }

            if (bestGroundNode != null)
            {
                return new PlannedUnitOrder
                {
                    Actor = actor,
                    Kind = PlannedActionKind.Move,
                    MoveType = ctx.GroundMoveType,
                    Destination = bestGroundNode.Position,
                    LookTarget = lookTarget,
                    AtRallyGoal = atGoal
                };
            }

            int groundCount = ctx.GroundNodes != null ? ctx.GroundNodes.Count : 0;
            int jumpCount = ctx.JumpNodes != null ? ctx.JumpNodes.Count : 0;
            float diagDirect = maxSeenGroundDirect > float.MinValue ? maxSeenGroundDirect : 0f;
            string reason = atGoal
                ? "at-rally-goal"
                : $"no-improving-node(rem={ctx.RemainingRouteDist:F0}m,maxAdv={ctx.MaxAdvance:F0}m,desAdv={desiredAdvance:F0}m,gNodes={groundCount},jNodes={jumpCount},maxGProg={maxSeenGroundProg:F0}m,maxGDirect={diagDirect:F0}m)";

            return new PlannedUnitOrder
            {
                Actor = actor,
                Kind = PlannedActionKind.Done,
                MoveType = MoveType.None,
                Destination = actor.CurrentPosition,
                LookTarget = lookTarget,
                AtRallyGoal = atGoal,
                DiagnosticReason = reason
            };
        }

        private static float ComputeTerrainPenalty(PathNodeGrid grid, MapTerrainDataCell cell)
        {
            if (grid == null || cell == null) return 0f;
            float cost = grid.GetTerrainCost(cell);
            float normal = grid.Capabilities != null ? grid.Capabilities.MoveCostNormal : 1f;
            if (normal <= 0.01f) normal = 1f;
            float penalty = Mathf.Clamp((cost / normal) - 1f, -0.35f, 3f);
            if (grid.Capabilities != null && cell.cachedSteepness > grid.Capabilities.MaxSteepness)
            {
                penalty += 0.6f;
            }
            return penalty;
        }

        private static float ComputeMaxAdvanceAlongRoute(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            List<Vector3> route,
            List<PathNode> groundNodes,
            Dictionary<PathNode, float> pathHazards,
            List<PathNode> jumpNodes,
            float hexWidth)
        {
            if (route == null || route.Count < 2) return 0f;

            float totalLen = ComputePolylineLength(route);
            if (totalLen < 1f) return 0f;

            float groundReach = grid != null && grid.MaxDistance > 0f
                ? grid.MaxDistance
                : Mathf.Max(actor.MaxSprintDistance, actor.MaxWalkDistance);
            float maxReach = groundReach;
            if (jumpNodes != null && actor is Mech jumpMech && jumpMech.JumpDistance > maxReach)
            {
                maxReach = jumpMech.JumpDistance;
            }
            float maxSearchDist = Mathf.Max(maxReach * 1.3f, hexWidth * 4f) + hexWidth * 2f;
            float bestCleanProgress = 0f;
            float bestAnyProgress = 0f;

            if (groundNodes != null)
            {
                for (int i = 0; i < groundNodes.Count; i++)
                {
                    PathNode node = groundNodes[i];
                    if (node == null || !node.IsValidDestination) continue;
                    Vector3 pos = node.Position;
                    if (!IsSafeDestination(combat, actor, grid, pos) || !actor.IsAllowedToMoveToPosition(pos, null)) continue;
                    if (!TryProjectOntoRoute(combat, actor, grid, route, pos, maxSearchDist, hexWidth, isJump: false, out float progress, out float lateralDist)) continue;
                    if (lateralDist > hexWidth * 4f) continue;

                    if (progress > bestAnyProgress) bestAnyProgress = progress;

                    float walkHazard = pathHazards != null && pathHazards.TryGetValue(node, out float h) ? h : 0f;
                    float endHazard = EvaluatePosHazard(combat, actor, pos, isEndpoint: true);
                    if (walkHazard + endHazard < ModerateHazardPenalty && progress > bestCleanProgress)
                    {
                        bestCleanProgress = progress;
                    }
                }
            }

            if (jumpNodes != null)
            {
                for (int i = 0; i < jumpNodes.Count; i++)
                {
                    PathNode node = jumpNodes[i];
                    if (node == null) continue;
                    Vector3 pos = node.Position;
                    if (!IsSafeDestination(combat, actor, grid, pos) || !actor.IsAllowedToMoveToPosition(pos, null)) continue;
                    if (!TryProjectOntoRoute(combat, actor, grid, route, pos, maxSearchDist, hexWidth, isJump: true, out float progress, out float lateralDist)) continue;
                    if (lateralDist > hexWidth * 4f) continue;

                    if (progress > bestAnyProgress) bestAnyProgress = progress;

                    float endHazard = EvaluatePosHazard(combat, actor, pos, isEndpoint: true);
                    if (endHazard < ModerateHazardPenalty && progress > bestCleanProgress)
                    {
                        bestCleanProgress = progress;
                    }
                }
            }

            float bestProgress = bestCleanProgress >= hexWidth * 0.45f ? bestCleanProgress : bestAnyProgress;
            return Mathf.Min(bestProgress, totalLen);
        }

        /// <summary>
        /// Computes cumulative hazard exposure along each PathNode's actual parent chain in O(N) via memoization.
        /// StartNode itself is scored 0 so a unit starting inside a hazard can freely step out of it.
        /// </summary>
        private static Dictionary<PathNode, float> ComputeNodePathHazards(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            List<PathNode> nodes)
        {
            if (combat == null || combat.MapMetaData == null || grid == null || nodes == null || nodes.Count == 0)
            {
                return null;
            }

            var memo = new Dictionary<PathNode, float>(nodes.Count * 2);
            if (grid.StartNode != null) memo[grid.StartNode] = 0f;

            for (int i = 0; i < nodes.Count; i++)
            {
                PathNode n = nodes[i];
                if (n != null && !memo.ContainsKey(n))
                {
                    GetMemoizedPathHazard(combat, actor, grid.StartNode, n, memo);
                }
            }
            return memo;
        }

        private static float GetMemoizedPathHazard(
            CombatGameState combat,
            AbstractActor actor,
            PathNode startNode,
            PathNode node,
            Dictionary<PathNode, float> memo)
        {
            if (node == null || node == startNode || node.Parent == null) return 0f;
            if (memo.TryGetValue(node, out float cached)) return cached;

            var stack = new List<PathNode>(32);
            PathNode cur = node;
            float baseHazard = 0f;
            int guard = 256;
            while (cur != null && cur != startNode && cur.Parent != null && guard-- > 0)
            {
                if (memo.TryGetValue(cur, out float hit))
                {
                    baseHazard = hit;
                    break;
                }
                stack.Add(cur);
                cur = cur.Parent;
            }

            float acc = baseHazard;
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                PathNode step = stack[i];
                acc += ComputeSegmentHazard(combat, actor, step.Parent.Position, step.Position);
                memo[step] = acc;
            }
            return acc;
        }

        private static float ComputeSegmentHazard(CombatGameState combat, AbstractActor actor, Vector3 fromPos, Vector3 toPos)
        {
            MapMetaData meta = combat.MapMetaData;
            Point fromIdx = meta.GetIndex(fromPos);
            Point toIdx = meta.GetIndex(toPos);
            if (!meta.IsWithinBounds(toIdx)) return 0f;

            if (!meta.IsWithinBounds(fromIdx) || (fromIdx.X == toIdx.X && fromIdx.Z == toIdx.Z))
            {
                return EvaluateCellHazard(combat, actor, meta.GetCellAt(toIdx), toIdx, isEndpoint: false);
            }

            List<Point> line = BresenhamLineUtil.BresenhamLine(fromIdx, toIdx);
            float maxHazard = 0f;
            for (int k = 1; k < line.Count; k++)
            {
                Point p = line[k];
                if (!meta.IsWithinBounds(p)) continue;
                float h = EvaluateCellHazard(combat, actor, meta.GetCellAt(p), p, isEndpoint: false);
                if (h > maxHazard) maxHazard = h;
            }
            return maxHazard;
        }

        /// <summary>
        /// Dual-resolution A* using per-4m-cell elevation, steepness, terrain, cliff, and hazard checks.
        /// Runs fast 24m hex A* first; when blocked or forced onto a major detour/steep climb (e.g. narrow
        /// 12m mountain ramps or switchbacks), runs a 12m fine-grid A* matching HBS PathNodeGrid spacing.
        /// </summary>
        private static List<Vector3> FindLongRangeRoute(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            Vector3 startPos,
            Vector3 goalPos,
            float goalRadius,
            List<PathNode> groundNodes,
            Dictionary<PathNode, float> pathHazards,
            out bool foundGoal)
        {
            List<Vector3> coarse = RunHexAStar(combat, actor, grid, startPos, goalPos, goalRadius, out foundGoal, out float coarseCost, out float coarseBestScore);
            float flatDist = FlatDistance(startPos, goalPos);
            float coarseLen = ComputePolylineLength(coarse);

            bool needsFineSearch = flatDist > goalRadius * 1.5f
                && (!foundGoal || coarseLen > flatDist * 1.45f + goalRadius * 1.5f || coarseCost > flatDist * 1.75f + goalRadius * 1.5f);

            if (needsFineSearch)
            {
                List<Vector3> fine = RunFineAStar(
                    combat, actor, grid, startPos, goalPos, goalRadius, groundNodes, pathHazards, out bool fineFound, out float fineCost, out float fineBestScore);

                if (fineFound && !foundGoal)
                {
                    foundGoal = true;
                    return fine;
                }
                if (fineFound && foundGoal && fineCost < coarseCost * 0.95f)
                {
                    return fine;
                }
                if (!fineFound && !foundGoal && fineBestScore + 1f < coarseBestScore)
                {
                    return fine;
                }
            }

            return coarse;
        }

        private static List<Vector3> RunHexAStar(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            Vector3 startPos,
            Vector3 goalPos,
            float goalRadius,
            out bool foundGoal,
            out float totalCost,
            out float bestGoalScore)
        {
            foundGoal = false;
            totalCost = float.MaxValue;
            bestGoalScore = ElevationGoalScore(startPos, goalPos);
            if (grid == null)
            {
                totalCost = FlatDistance(startPos, goalPos);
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
            bestGoalScore = ElevationGoalScore(startPos, goalWorld);

            if (startHex.Equals(goalHex) || FlatDistance(startPos, goalWorld) <= goalRadius)
            {
                foundGoal = true;
                totalCost = FlatDistance(startPos, goalWorld);
                bestGoalScore = 0f;
                return new List<Vector3> { startPos, goalWorld };
            }

            var open = new HeapQueue<HexSearchNode>();
            var gScore = new Dictionary<HexPoint3, float>();
            var cameFrom = new Dictionary<HexPoint3, HexPoint3>();
            var closed = new HashSet<HexPoint3>();

            open.Push(new HexSearchNode(startHex, 0f, FlatDistance(startPos, goalWorld) * HeuristicScale));
            gScore[startHex] = 0f;

            HexPoint3 bestHex = startHex;
            int expansions = 0;

            while (!open.IsEmpty() && expansions < MaxLongRangeExpansions)
            {
                HexSearchNode current = open.PopMinimum();
                if (!closed.Add(current.Hex)) continue;
                expansions++;

                Vector3 curPos = HexToWorld(hexGrid, mapMetaData, current.Hex);
                float distToGoal = FlatDistance(curPos, goalWorld);
                float goalScore = ElevationGoalScore(curPos, goalWorld);
                if (goalScore < bestGoalScore)
                {
                    bestGoalScore = goalScore;
                    bestHex = current.Hex;
                }

                if (current.Hex.Equals(goalHex) || distToGoal <= goalRadius)
                {
                    bestHex = current.Hex;
                    bestGoalScore = goalScore;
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

                    if (grid.FindBlockerReciprocal(curPos, nextPos)) continue;
                    if (!EvaluateLineCells(combat, actor, grid, curPos, nextPos, out float stepCost, out float stepHazard))
                    {
                        continue;
                    }

                    if (stepCost < 0.01f) stepCost = 0.01f;
                    stepCost += stepHazard;

                    float tentativeG = current.Cost + stepCost;
                    if (gScore.TryGetValue(nextHex, out float existingG) && tentativeG >= existingG) continue;

                    gScore[nextHex] = tentativeG;
                    cameFrom[nextHex] = current.Hex;
                    float h = FlatDistance(nextPos, goalWorld) * HeuristicScale;
                    open.Push(new HexSearchNode(nextHex, tentativeG, tentativeG + h));
                }
            }

            if (gScore.TryGetValue(bestHex, out float bestG))
            {
                totalCost = bestG;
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

        private static readonly int[] FineDirX = { FineStepCells, -FineStepCells, 0, 0, FineStepCells, FineStepCells, -FineStepCells, -FineStepCells };
        private static readonly int[] FineDirZ = { 0, 0, FineStepCells, -FineStepCells, FineStepCells, -FineStepCells, FineStepCells, -FineStepCells };

        /// <summary>
        /// 12m (3 x 4m cell) 8-directional A* anchored at the unit's start cell, matching HBS PathNodeGrid spacing.
        /// Seeded with cliff-verified live reachable PathNodes whose full parent chain is preserved on trace-back so
        /// narrow mountain ramps, canyon switchbacks, and stepped ridges are routed accurately.
        /// </summary>
        private static List<Vector3> RunFineAStar(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            Vector3 startPos,
            Vector3 goalPos,
            float goalRadius,
            List<PathNode> seedNodes,
            Dictionary<PathNode, float> seedHazards,
            out bool foundGoal,
            out float totalCost,
            out float bestGoalScore)
        {
            foundGoal = false;
            totalCost = float.MaxValue;
            bestGoalScore = ElevationGoalScore(startPos, goalPos);
            if (grid == null || combat == null || combat.MapMetaData == null)
            {
                totalCost = FlatDistance(startPos, goalPos);
                return new List<Vector3> { startPos, goalPos };
            }

            MapMetaData meta = combat.MapMetaData;
            EncounterBoundaryChunkGameLogic boundary = combat.EncounterLayerData != null
                ? combat.EncounterLayerData.encounterBoundaryChunk
                : null;
            bool enforceBounds = boundary != null && boundary.IsInEncounterBounds(startPos);

            Point startCell = meta.GetIndex(startPos);
            Point goalCell = meta.GetIndex(goalPos);
            if (!meta.IsWithinBounds(startCell) || !meta.IsWithinBounds(goalCell))
            {
                return new List<Vector3> { startPos, goalPos };
            }

            // Anchor the 12m lattice on startCell itself so startGridCell is guaranteed in-bounds and on the unit's
            // exact elevation (never truncated to out-of-bounds 0 or shifted across a cliff edge).
            Point SnapToLattice(Point p)
            {
                int dx = Mathf.RoundToInt((p.X - startCell.X) / (float)FineStepCells) * FineStepCells;
                int dz = Mathf.RoundToInt((p.Z - startCell.Z) / (float)FineStepCells) * FineStepCells;
                return new Point(startCell.X + dx, startCell.Z + dz);
            }

            Vector3 goalWorld = meta.getWorldPos(goalCell);
            bestGoalScore = ElevationGoalScore(startPos, goalWorld);

            var open = new HeapQueue<FineSearchNode>();
            var gScore = new Dictionary<Point, float>();
            var cameFrom = new Dictionary<Point, Point>();
            var seededFromNode = new Dictionary<Point, PathNode>();
            var closed = new HashSet<Point>();

            open.Push(new FineSearchNode(startCell, 0f, FlatDistance(startPos, goalWorld) * HeuristicScale));
            gScore[startCell] = 0f;

            if (seedNodes != null)
            {
                bool isAirborne = UcuCompat.IsAirborne(actor);
                float maxGrade = GetBlockerMaxGrade(combat, grid);
                for (int i = 0; i < seedNodes.Count; i++)
                {
                    PathNode node = seedNodes[i];
                    if (node == null || !node.IsValidDestination) continue;
                    if (!IsSafeDestination(combat, actor, grid, node.Position)) continue;
                    Point raw = meta.GetIndex(node.Position);
                    if (!meta.IsWithinBounds(raw)) continue;
                    Point snapped = SnapToLattice(raw);
                    if (snapped.Equals(startCell) || !meta.IsWithinBounds(snapped)) continue;

                    Vector3 snappedPos = meta.getWorldPos(snapped);
                    if (!IsSafeDestination(combat, actor, grid, snappedPos)) continue;
                    if (enforceBounds && !boundary.IsInEncounterBounds(snappedPos)) continue;

                    // Verify snapping onto the 12m lattice never jumps across a cliff or impassable cell.
                    if (!raw.Equals(snapped) && !IsLinePassableForProjection(combat, grid, node.Position, snappedPos, fullCliffCheck: false, isAirborne: isAirborne, maxGrade: maxGrade))
                    {
                        continue;
                    }

                    float walkH = seedHazards != null && seedHazards.TryGetValue(node, out float wh) ? wh : 0f;
                    float snapDist = FlatDistance(node.Position, snappedPos);
                    float g = Mathf.Max(0.01f, node.CostToThisNode + snapDist) + walkH;
                    if (gScore.TryGetValue(snapped, out float existing) && g >= existing) continue;

                    gScore[snapped] = g;
                    cameFrom[snapped] = startCell;
                    seededFromNode[snapped] = node;
                    float est = FlatDistance(snappedPos, goalWorld) * HeuristicScale;
                    open.Push(new FineSearchNode(snapped, g, g + est));
                }
            }

            Point bestCell = startCell;
            int expansions = 0;

            while (!open.IsEmpty() && expansions < MaxFineRangeExpansions)
            {
                FineSearchNode current = open.PopMinimum();
                if (!closed.Add(current.Cell)) continue;
                expansions++;

                Vector3 curPos = meta.getWorldPos(current.Cell);
                float distToGoal = FlatDistance(curPos, goalWorld);
                float goalScore = ElevationGoalScore(curPos, goalWorld);
                if (goalScore < bestGoalScore)
                {
                    bestGoalScore = goalScore;
                    bestCell = current.Cell;
                }

                if (current.Cell.Equals(goalCell) || distToGoal <= goalRadius)
                {
                    bestCell = current.Cell;
                    bestGoalScore = goalScore;
                    foundGoal = true;
                    break;
                }

                for (int dir = 0; dir < 8; dir++)
                {
                    Point nextCell = new Point(current.Cell.X + FineDirX[dir], current.Cell.Z + FineDirZ[dir]);
                    if (closed.Contains(nextCell) || !meta.IsWithinBounds(nextCell)) continue;

                    Vector3 nextPos = meta.getWorldPos(nextCell);
                    if (enforceBounds && !boundary.IsInEncounterBounds(nextPos)) continue;

                    if (grid.FindBlockerReciprocal(curPos, nextPos)) continue;
                    if (!EvaluateLineCells(combat, actor, grid, curPos, nextPos, out float stepCost, out float stepHazard))
                    {
                        continue;
                    }

                    if (stepCost < 0.01f) stepCost = 0.01f;
                    stepCost += stepHazard;

                    float tentativeG = current.Cost + stepCost;
                    if (gScore.TryGetValue(nextCell, out float existingG) && tentativeG >= existingG) continue;

                    gScore[nextCell] = tentativeG;
                    cameFrom[nextCell] = current.Cell;
                    seededFromNode.Remove(nextCell);
                    float h = FlatDistance(nextPos, goalWorld) * HeuristicScale;
                    open.Push(new FineSearchNode(nextCell, tentativeG, tentativeG + h));
                }
            }

            if (gScore.TryGetValue(bestCell, out float bestG))
            {
                totalCost = bestG;
            }

            var path = new List<Vector3>();
            Point trace = bestCell;
            int guard = MaxFineRangeExpansions + 4;
            while (guard-- > 0)
            {
                path.Add(meta.getWorldPos(trace));
                if (seededFromNode.TryGetValue(trace, out PathNode seedNode) && seedNode != null)
                {
                    // Reconstruct the actual HBS PathNode parent chain back to StartNode instead of collapsing a detour to a chord.
                    PathNode pn = seedNode;
                    int chainGuard = 256;
                    while (pn != null && chainGuard-- > 0)
                    {
                        path.Add(pn.Position);
                        if (pn == grid.StartNode || pn.Parent == null) break;
                        pn = pn.Parent;
                    }
                    break;
                }
                if (trace.Equals(startCell) || !cameFrom.TryGetValue(trace, out Point prev)) break;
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

        private static float ElevationGoalScore(Vector3 pos, Vector3 goal)
        {
            return FlatDistance(pos, goal) + Mathf.Abs(pos.y - goal.y) * 0.5f;
        }

        /// <summary>
        /// Verifies every 4m MapMetaData cell along the straight segment from fromPos to toPos is passable for
        /// this unit, accumulates HBS per-cell elevation/steepness/terrain move cost weighted by axis projection
        /// (matching PathNodeGrid.WalkInDirection so diagonal and hex steps match Euclidean length), and returns
        /// the peak terrain hazard encountered along the step.
        /// </summary>
        private static bool EvaluateLineCells(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            Vector3 fromPos,
            Vector3 toPos,
            out float totalMoveCost,
            out float maxHazard)
        {
            totalMoveCost = 0f;
            maxHazard = 0f;

            MapMetaData meta = combat.MapMetaData;
            Point fromIdx = meta.GetIndex(fromPos);
            Point toIdx = meta.GetIndex(toPos);
            if (!meta.IsWithinBounds(fromIdx) || !meta.IsWithinBounds(toIdx)) return false;

            float dirX = toIdx.X - fromIdx.X;
            float dirZ = toIdx.Z - fromIdx.Z;
            float dirLen = Mathf.Sqrt(dirX * dirX + dirZ * dirZ);
            float weightX = dirLen > 0.0001f ? Mathf.Abs(dirX) / dirLen : 1f;
            float weightZ = dirLen > 0.0001f ? Mathf.Abs(dirZ) / dirLen : 1f;

            List<Point> line = BresenhamLineUtil.BresenhamLine(fromIdx, toIdx);
            int startK = line.Count > 1 ? 1 : 0;
            for (int k = startK; k < line.Count; k++)
            {
                Point p = line[k];
                if (!meta.IsWithinBounds(p)) return false;
                MapTerrainDataCell cell = meta.GetCellAt(p);
                if (cell == null || SplatMapInfo.IsImpassable(cell.terrainMask)) return false;

                float segCost;
                if (grid != null && k > 0)
                {
                    Point prev = line[k - 1];
                    float rawCost = grid.GetTerrainModifiedCost(prev, p);
                    if (rawCost >= ImpassableCost || float.IsNaN(rawCost) || float.IsInfinity(rawCost)) return false;
                    if (SplatMapInfo.IsDeepWater(cell.terrainMask) && meta.GetPriorityDesignMask(cell) == null) return false;
                    float axisWeight = p.X != prev.X ? weightX : weightZ;
                    segCost = rawCost * axisWeight;
                }
                else
                {
                    if (!IsCellPassableForUnit(combat, grid, cell, out float cellCost)) return false;
                    segCost = MapMetaDataExporter.cellSize * cellCost;
                }
                totalMoveCost += segCost;

                bool isEndpoint = p.Equals(toIdx);
                float h = EvaluateCellHazard(combat, actor, cell, p, isEndpoint: isEndpoint);
                if (h > maxHazard) maxHazard = h;

                // Stop at toIdx: BresenhamLineUtil.BresenhamLine can overshoot toIdx by 1 cell on diagonal lines.
                if (isEndpoint) break;
            }
            return true;
        }

        private static float GetBlockerMaxGrade(CombatGameState combat, PathNodeGrid grid)
        {
            if (grid == null || grid.Capabilities == null || combat == null || combat.Constants == null)
            {
                return float.MaxValue;
            }
            return grid.Capabilities.MaxGrade * combat.Constants.MoveConstants.PathBlockerGradeMultiplier;
        }

        private static readonly int[] ApproachDirX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] ApproachDirZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>
        /// Verifies at least one 12m neighbor has a passable, cliff-free path into pos (FindBlockerReciprocal +
        /// intermediate 4m cell passability), preventing rally points and formation slots from snapping onto
        /// unwalkable cliff faces or sheer rims. Honors UcuWaterSurface.IsAirborne via FindBlockerReciprocal.
        /// </summary>
        private static bool HasPassableGroundApproach(CombatGameState combat, PathNodeGrid grid, Vector3 pos)
        {
            if (grid == null || combat == null || combat.MapMetaData == null) return true;
            MapMetaData meta = combat.MapMetaData;
            float step = FineStepCells * MapMetaDataExporter.cellSize;

            for (int dir = 0; dir < 8; dir++)
            {
                Vector3 neighbor = new Vector3(pos.x + ApproachDirX[dir] * step, pos.y, pos.z + ApproachDirZ[dir] * step);
                if (!meta.IsWithinBounds(neighbor)) continue;
                Point nIdx = meta.GetIndex(neighbor);
                Point pIdx = meta.GetIndex(pos);
                if (!meta.IsWithinBounds(nIdx) || !meta.IsWithinBounds(pIdx)) continue;

                MapTerrainDataCell nCell = meta.GetCellAt(nIdx);
                if (!IsCellPassableForUnit(combat, grid, nCell, out _)) continue;
                neighbor.y = nCell.cachedHeight;

                if (grid.FindBlockerReciprocal(neighbor, pos)) continue;

                // Verify intermediate 4m cells between neighbor and pos are passable (not deep water/impassable).
                bool cellsClear = true;
                List<Point> line = BresenhamLineUtil.BresenhamLine(nIdx, pIdx);
                for (int k = 1; k < line.Count; k++)
                {
                    Point c = line[k];
                    if (!meta.IsWithinBounds(c) || !IsCellPassableForUnit(combat, grid, meta.GetCellAt(c), out _))
                    {
                        cellsClear = false;
                        break;
                    }
                    if (c.Equals(pIdx)) break;
                }
                if (cellsClear) return true;
            }
            return false;
        }

        private static bool IsLinePassableForProjection(
            CombatGameState combat,
            PathNodeGrid grid,
            Vector3 fromPos,
            Vector3 toPos,
            bool fullCliffCheck,
            bool isAirborne,
            float maxGrade)
        {
            if (grid == null || combat == null || combat.MapMetaData == null) return true;
            MapMetaData meta = combat.MapMetaData;
            Point fromIdx = meta.GetIndex(fromPos);
            Point toIdx = meta.GetIndex(toPos);
            if (!meta.IsWithinBounds(fromIdx) || !meta.IsWithinBounds(toIdx)) return false;
            if (fromIdx.X == toIdx.X && fromIdx.Z == toIdx.Z) return true;

            float fromY = meta.GetCellAt(fromIdx).cachedHeight;
            float toY = meta.GetCellAt(toIdx).cachedHeight;
            float horizDist = Mathf.Max(MapMetaDataExporter.cellSize, FlatDistance(fromPos, toPos));

            // Always block projecting directly across a sheer elevation cliff (even within 30m or < 8m where
            // FindBlockerBetween skips fbbLine.Count < 3), while airborne units ignore grade blockers.
            if (!isAirborne && maxGrade < float.MaxValue && PathNodeGrid.CheckForBlocker(fromY, toY, maxGrade, horizDist))
            {
                return false;
            }

            // Run FindBlockerReciprocal BEFORE fetching BresenhamLine (which reuses a shared static List<Point>).
            if (!isAirborne && fullCliffCheck && grid.FindBlockerReciprocal(fromPos, toPos)) return false;

            List<Point> line = BresenhamLineUtil.BresenhamLine(fromIdx, toIdx);
            float prevH = fromY;
            for (int k = 1; k < line.Count; k++)
            {
                Point p = line[k];
                if (!meta.IsWithinBounds(p)) return false;
                MapTerrainDataCell cell = meta.GetCellAt(p);
                if (cell == null) return false;
                if (!IsCellPassableForUnit(combat, grid, cell, out _)) return false;

                float curH = cell.cachedHeight;
                if (!isAirborne && maxGrade < float.MaxValue)
                {
                    if (PathNodeGrid.CheckForBlocker(prevH, curH, maxGrade, MapMetaDataExporter.cellSize))
                    {
                        return false;
                    }
                }
                prevH = curH;
                if (p.Equals(toIdx)) break;
            }
            return true;
        }

        private static bool IsCellPassableForUnit(CombatGameState combat, PathNodeGrid grid, MapTerrainDataCell cell, out float cost)
        {
            cost = 1f;
            if (cell == null) return false;
            if (SplatMapInfo.IsImpassable(cell.terrainMask)) return false;

            if (grid != null)
            {
                cost = grid.GetTerrainCost(cell);
                if (cost >= ImpassableCost || float.IsNaN(cost) || float.IsInfinity(cost)) return false;
            }
            else if (SplatMapInfo.IsDeepWater(cell.terrainMask) || SplatMapInfo.IsMapBoundary(cell.terrainMask))
            {
                return false;
            }

            if (SplatMapInfo.IsDeepWater(cell.terrainMask) && combat.MapMetaData.GetPriorityDesignMask(cell) == null)
            {
                return false;
            }
            return true;
        }

        internal static bool IsSafeDestination(CombatGameState combat, AbstractActor actor, PathNodeGrid grid, Vector3 pos)
        {
            if (combat == null || combat.MapMetaData == null) return false;
            if (!combat.MapMetaData.IsWithinBounds(pos)) return false;
            MapTerrainDataCell cell = combat.MapMetaData.GetCellAt(pos);
            if (cell == null) return false;
            if (SplatMapInfo.IsDropshipLandingZone(cell.terrainMask)
                || SplatMapInfo.IsDropPodLandingZone(cell.terrainMask)
                || SplatMapInfo.IsDangerousLocation(cell.terrainMask))
            {
                return false;
            }
            return IsCellPassableForUnit(combat, grid, cell, out _);
        }

        private static float EvaluatePosHazard(CombatGameState combat, AbstractActor actor, Vector3 pos, bool isEndpoint)
        {
            if (combat == null || combat.MapMetaData == null || !combat.MapMetaData.IsWithinBounds(pos)) return 0f;
            Point idx = combat.MapMetaData.GetIndex(pos);
            return EvaluateCellHazard(combat, actor, combat.MapMetaData.GetCellAt(idx), idx, isEndpoint);
        }

        private static float EvaluateCellHazard(
            CombatGameState combat,
            AbstractActor actor,
            MapTerrainDataCell cell,
            Point cellIdx,
            bool isEndpoint)
        {
            if (cell == null) return 0f;

            float penalty = 0f;
            if (SplatMapInfo.IsDropshipLandingZone(cell.terrainMask)
                || SplatMapInfo.IsDropPodLandingZone(cell.terrainMask)
                || SplatMapInfo.IsDangerousLocation(cell.terrainMask))
            {
                penalty += SevereHazardPenalty;
            }

            DesignMaskDef mask = combat.MapMetaData.GetPriorityDesignMask(cell);
            penalty += EvaluateDesignMaskHazard(mask, isEndpoint);

            if (UcuCompat.HasCellOverlays)
            {
                penalty += UcuCompat.EvaluateCellOverlaysHazard(combat, actor, cellIdx, isEndpoint, EvaluateDesignMaskHazard);
            }
            return penalty;
        }

        internal static float EvaluateDesignMaskHazard(DesignMaskDef mask, bool isEndpoint)
        {
            if (mask == null) return 0f;

            float penalty = 0f;
            if (mask.legStructureDamageMin > 0 || mask.legStructureDamageMax > 0)
            {
                penalty += SevereHazardPenalty;
            }
            if (mask.heatPerTurn > 0)
            {
                penalty += MajorHazardPenalty + Mathf.Min(mask.heatPerTurn * 6f, 200f);
            }
            if (mask.heatSinkMultiplier > 0f && mask.heatSinkMultiplier < 0.99f)
            {
                penalty += MajorHazardPenalty;
            }
            if (mask.allDamageTakenMultiplier > 1.01f)
            {
                penalty += isEndpoint ? ModerateHazardPenalty : ModerateHazardPenalty * 0.4f;
            }

            if (mask.stickyEffect != null && mask.stickyEffect.nature == EffectNature.Debuff)
            {
                string statName = mask.stickyEffect.statisticData != null ? mask.stickyEffect.statisticData.statName : null;
                if (!string.IsNullOrEmpty(statName) && (
                    statName.IndexOf("Heat", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    statName.IndexOf("Damage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    statName.IndexOf("Armor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    statName.IndexOf("Structure", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    if (penalty < MajorHazardPenalty) penalty = MajorHazardPenalty;
                }
                else if (isEndpoint)
                {
                    if (penalty < MinorHazardPenalty) penalty = MinorHazardPenalty;
                }
            }

            // Fallback for mod-added fire/lava/minefield masks that apply hazard damage in code while leaving stock fields at 0.
            if (penalty <= 0f && (IsHazardMaskName(mask.Id) || (mask.Description != null && IsHazardMaskName(mask.Description.Name))))
            {
                penalty = MajorHazardPenalty;
            }

            return penalty;
        }

        private static bool IsHazardMaskName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("fire", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("burn", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("lava", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("geothermal", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("radiation", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("acid", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("minefield", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("hazard", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Clamps desiredPos inside bounds, then spirals outward by hex rings if the snapped hex is impassable
        /// (e.g. deep water, cliff) or hazardous (e.g. burning forest, geothermal) to find the nearest clean passable hex.
        /// </summary>
        private static Vector3 FindNearestPassableHex(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            Vector3 desiredPos,
            Vector3 fallbackPos)
        {
            Vector3 clamped = ClampToBounds(combat, desiredPos, fallbackPos);
            if (combat == null || combat.HexGrid == null || combat.MapMetaData == null) return clamped;

            EncounterBoundaryChunkGameLogic boundary = combat.EncounterLayerData != null
                ? combat.EncounterLayerData.encounterBoundaryChunk
                : null;
            HexGrid hexGrid = combat.HexGrid;
            MapMetaData meta = combat.MapMetaData;
            HexPoint3 center = hexGrid.GetClosestHexPoint3OnGrid(clamped);

            Vector3 bestPos = clamped;
            float bestScore = float.MaxValue;
            bool foundPassable = false;

            const int MaxSearchRing = 8;
            for (int ring = 0; ring <= MaxSearchRing; ring++)
            {
                for (int dq = -ring; dq <= ring; dq++)
                {
                    int rMin = Mathf.Max(-ring, -dq - ring);
                    int rMax = Mathf.Min(ring, -dq + ring);
                    for (int dr = rMin; dr <= rMax; dr++)
                    {
                        if (ring > 0 && Mathf.Max(Mathf.Abs(dq), Mathf.Max(Mathf.Abs(dr), Mathf.Abs(dq + dr))) != ring)
                        {
                            continue;
                        }

                        HexPoint3 hex = new HexPoint3(center.q + dq, center.r + dr);
                        Vector3 pos = HexToWorld(hexGrid, meta, hex);
                        if (!meta.IsWithinBounds(pos)) continue;
                        if (boundary != null && !boundary.IsInEncounterBounds(pos)) continue;
                        if (!IsSafeDestination(combat, actor, grid, pos)) continue;
                        if (grid != null && !HasPassableGroundApproach(combat, grid, pos)) continue;

                        float hazard = EvaluatePosHazard(combat, actor, pos, isEndpoint: true);
                        float dist = FlatDistance(clamped, pos);
                        float steepPenalty = 0f;
                        if (grid != null && grid.Capabilities != null)
                        {
                            MapTerrainDataCell cell = meta.GetCellAt(pos);
                            if (cell != null && cell.cachedSteepness > grid.Capabilities.MaxSteepness)
                            {
                                steepPenalty = hexGrid.HexWidth * 0.5f;
                            }
                        }
                        float score = dist + hazard + steepPenalty;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestPos = pos;
                            foundPassable = true;
                        }
                    }
                }

                // Stop as soon as we have a clean, zero-hazard passable hex.
                if (foundPassable && bestScore < MajorHazardPenalty * 0.5f)
                {
                    break;
                }
            }

            return bestPos;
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

        /// <summary>
        /// Projects point onto the closest passable-line segment of route (within maxRouteDist from start)
        /// so a unit on a dead-end shoreline can never project across deep water or distant cliffs onto the far side,
        /// without falsely rejecting reachable PathNodes on hilly terrain right beside the route.
        /// </summary>
        private static bool TryProjectOntoRoute(
            CombatGameState combat,
            AbstractActor actor,
            PathNodeGrid grid,
            List<Vector3> route,
            Vector3 point,
            float maxRouteDist,
            float hexWidth,
            bool isJump,
            out float progress,
            out float lateralDist)
        {
            progress = 0f;
            lateralDist = float.MaxValue;
            if (route == null || route.Count < 2) return false;

            const int MaxCandidates = 6;
            RouteProjectionCandidate[] best = new RouteProjectionCandidate[MaxCandidates];
            int count = 0;
            float accumulated = 0f;

            for (int i = 1; i < route.Count; i++)
            {
                if (accumulated > maxRouteDist) break;

                Vector3 a = route[i - 1];
                Vector3 b = route[i];
                float dx = b.x - a.x;
                float dz = b.z - a.z;
                float segLenSq = dx * dx + dz * dz;
                if (segLenSq <= 0.0001f) continue;

                float segLen = Mathf.Sqrt(segLenSq);
                float t = Mathf.Clamp01(((point.x - a.x) * dx + (point.z - a.z) * dz) / segLenSq);
                Vector3 proj = Vector3.Lerp(a, b, t);
                float ex = point.x - proj.x;
                float ez = point.z - proj.z;
                float distSq = ex * ex + ez * ez;
                float segProgress = accumulated + segLen * t;

                if (count < MaxCandidates || distSq < best[count - 1].DistSq)
                {
                    int insert = count < MaxCandidates ? count++ : MaxCandidates - 1;
                    while (insert > 0 && distSq < best[insert - 1].DistSq)
                    {
                        best[insert] = best[insert - 1];
                        insert--;
                    }
                    best[insert] = new RouteProjectionCandidate
                    {
                        DistSq = distSq,
                        Progress = segProgress,
                        Point = proj
                    };
                }

                accumulated += segLen;
            }

            float cliffCheckDistSq = (hexWidth * 1.25f) * (hexWidth * 1.25f);
            float maxGrade = GetBlockerMaxGrade(combat, grid);
            bool isAirborne = UcuCompat.IsAirborne(actor);
            for (int i = 0; i < count; i++)
            {
                bool fullCliffCheck = !isJump && best[i].DistSq > cliffCheckDistSq;
                if (IsLinePassableForProjection(combat, grid, point, best[i].Point, fullCliffCheck, isAirborne, maxGrade))
                {
                    progress = best[i].Progress;
                    lateralDist = Mathf.Sqrt(best[i].DistSq);
                    return true;
                }
            }

            return false;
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

        internal static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
