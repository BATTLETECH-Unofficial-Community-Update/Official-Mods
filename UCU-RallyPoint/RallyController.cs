using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Coordinates rally point placement, pre-contact visibility, hotkey handling, asynchronous PathNodeGrid readiness,
    /// and dispatching formation movement/jump orders.
    /// </summary>
    public sealed class RallyController : MonoBehaviour
    {
        private static RallyController active;

        private CombatHUD hud;
        private CombatGameState combat;
        private RallyHudBar hudBar;
        private RallyMarker marker;

        private bool hasRallyPoint;
        private Vector3 rallyPoint;
        private readonly Dictionary<string, Vector3> formationOffsets = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        private float markerRadius = 48f;

        private bool isPicking;
        private bool isPreparingDispatch;
        private bool hasReachedMovableTurn;
        private readonly List<AbstractActor> pendingUnits = new List<AbstractActor>();
        private readonly HashSet<string> dispatchedThisRound = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> finalizedFallbackThisRound = new HashSet<string>(StringComparer.Ordinal);
        private int dispatchRound = -1;
        private float prepareStartedAt;
        private int cultureGeneration;
        private const float MaxPrepareSeconds = 12f;

        internal static bool IsPickingActive => active != null && active.isPicking && active.CanShowRallyControls();

        internal static bool TryConsumePickLeftClick(Vector3 worldPos)
        {
            if (!IsPickingActive) return false;
            active.CommitRallyPoint(worldPos);
            return true;
        }

        internal static bool TryConsumePickCancel()
        {
            if (!IsPickingActive) return false;
            active.CancelPicking();
            return true;
        }

        internal void Init(CombatHUD combatHud, CombatGameState combatState)
        {
            Cleanup();
            hud = combatHud;
            combat = combatState;
            active = this;

            marker = new RallyMarker(combat);
            hudBar = new RallyHudBar(hud, OnSetButtonClicked, OnAdvanceButtonClicked, OnClearButtonClicked);

            SubscribeMessages(true);
            ModStrings.CultureChanged += OnCultureChanged;
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        private void Cleanup()
        {
            if (active == this) active = null;
            ModStrings.CultureChanged -= OnCultureChanged;
            SubscribeMessages(false);
            RallyCameraGuard.Clear();
            RallyVoGuard.Clear();

            isPicking = false;
            isPreparingDispatch = false;
            hasReachedMovableTurn = false;
            pendingUnits.Clear();
            dispatchedThisRound.Clear();
            finalizedFallbackThisRound.Clear();
            dispatchRound = -1;
            hasRallyPoint = false;
            formationOffsets.Clear();

            marker?.Destroy();
            marker = null;
            hudBar?.Destroy();
            hudBar = null;
            combat = null;
            hud = null;
        }

        private void SubscribeMessages(bool subscribe)
        {
            if (combat == null || combat.MessageCenter == null) return;
            MessageCenter mc = combat.MessageCenter;
            mc.Subscribe(MessageCenterMessageType.OnFirstContact, OnContactOrInterleave, subscribe);
            mc.Subscribe(MessageCenterMessageType.OnInterleaveChanged, OnContactOrInterleave, subscribe);
            mc.Subscribe(MessageCenterMessageType.OnRoundBegin, OnRoundBegin, subscribe);
            mc.Subscribe(MessageCenterMessageType.OnMissionSucceeded, OnMissionEnded, subscribe);
            mc.Subscribe(MessageCenterMessageType.OnMissionFailed, OnMissionEnded, subscribe);
            mc.Subscribe(MessageCenterMessageType.OnMissionRetreat, OnMissionEnded, subscribe);
        }

        private void OnCultureChanged()
        {
            cultureGeneration++;
            RefreshHud();
        }

        private void OnContactOrInterleave(MessageCenterMessage _)
        {
            bool hadState = hasRallyPoint || isPicking || isPreparingDispatch;
            CancelAll(clearPoint: true);
            if (hadState)
            {
                PublishFloatie(ModStrings.Get("floatie.rallyContact", "CONTACT — RALLY CLEARED"));
            }
        }

        private void OnRoundBegin(MessageCenterMessage _)
        {
            RallyCameraGuard.Clear();
            isPreparingDispatch = false;
            pendingUnits.Clear();
            dispatchedThisRound.Clear();
            finalizedFallbackThisRound.Clear();
        }

        private void OnMissionEnded(MessageCenterMessage _)
        {
            CancelAll(clearPoint: true);
        }

        private void Update()
        {
            if (combat == null || hud == null || combat.TurnDirector == null) return;

            if (!isPreparingDispatch)
            {
                TryFinalizeStuckUnits();
            }

            bool allowed = CanShowRallyControls();
            if (!allowed)
            {
                if (isPicking) CancelPicking();
                if (isPreparingDispatch) CancelPreparing();
                if (hasRallyPoint && (combat.TurnDirector.IsInterleaved || combat.TurnDirector.IsInterleavePending || combat.TurnDirector.DoAnyUnitsHaveContactWithEnemy))
                {
                    CancelAll(clearPoint: true);
                }
                marker?.Hide();
                hudBar?.UpdateState(false, false, false, false, false, cultureGeneration);
                return;
            }

            if (isPicking)
            {
                HandlePickingUpdate();
            }
            else if (hasRallyPoint)
            {
                marker?.Show(rallyPoint, markerRadius, isPreview: false);
            }
            else
            {
                marker?.Hide();
            }

            if (isPreparingDispatch)
            {
                TickPrepareDispatch();
            }
            else
            {
                HandleHotkeys();
            }

            RefreshHud();
        }

        private void HandlePickingUpdate()
        {
            if (CameraControl.Instance != null)
            {
                Vector3 fallback = GetLocalAnchorPosition();
                Vector3 ground = RallyPathfinder.ClampToBounds(combat, CameraControl.Instance.ScreenToGroundPosition, fallback);
                marker?.Show(ground, markerRadius, isPreview: true);
            }
        }

        private void HandleHotkeys()
        {
            Settings cfg = Main.Settings;
            if (cfg.SetKey != KeyCode.None && Input.GetKeyDown(cfg.SetKey))
            {
                bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if ((!cfg.RequireAlt || altHeld) && !IsTextInputFocused())
                {
                    OnSetButtonClicked();
                    return;
                }
            }

            if (hasRallyPoint && !isPicking && cfg.MoveKey != KeyCode.None && Input.GetKeyDown(cfg.MoveKey))
            {
                bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if ((!cfg.RequireAlt || altHeld) && !IsTextInputFocused() && CanAdvanceNow())
                {
                    OnAdvanceButtonClicked();
                }
            }
        }

        private static bool IsTextInputFocused()
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;
            TMP_InputField tmp = selected.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            InputField legacy = selected.GetComponent<InputField>();
            return legacy != null && legacy.isFocused;
        }

        private void OnSetButtonClicked()
        {
            if (!CanShowRallyControls() || isPreparingDispatch) return;
            if (isPicking)
            {
                CancelPicking();
                return;
            }

            isPicking = true;
            List<AbstractActor> teamUnits = GetAllLocalControllableUnits();
            if (teamUnits.Count > 0)
            {
                Dictionary<string, Vector3> previewOffsets = RallyPathfinder.CaptureFormationOffsets(combat, teamUnits);
                markerRadius = RallyPathfinder.EstimateFormationRadius(combat, previewOffsets);
            }
            RefreshHud();
        }

        private void CommitRallyPoint(Vector3 worldPos)
        {
            isPicking = false;
            List<AbstractActor> teamUnits = GetAllLocalControllableUnits();
            Vector3 fallback = teamUnits.Count > 0 ? RallyPathfinder.ComputeCentroid(teamUnits) : Vector3.zero;
            rallyPoint = RallyPathfinder.ClampToBounds(combat, worldPos, fallback);
            hasRallyPoint = true;

            formationOffsets.Clear();
            foreach (KeyValuePair<string, Vector3> kv in RallyPathfinder.CaptureFormationOffsets(combat, teamUnits))
            {
                formationOffsets[kv.Key] = kv.Value;
            }
            markerRadius = RallyPathfinder.EstimateFormationRadius(combat, formationOffsets);
            marker?.Show(rallyPoint, markerRadius, isPreview: false);

            hud?.PlayAudioEvent(AudioEventList_ui.ui_mech_move_path_confirm);
            PublishFloatie(ModStrings.Get("floatie.rallySet", "RALLY POINT SET"));
            RefreshHud();
        }

        private void CancelPicking()
        {
            isPicking = false;
            if (!hasRallyPoint) marker?.Hide();
            RefreshHud();
        }

        private void OnClearButtonClicked()
        {
            if (isPreparingDispatch) return;
            CancelAll(clearPoint: true);
            PublishFloatie(ModStrings.Get("floatie.rallyCancelled", "RALLY POINT CANCELLED"));
            RefreshHud();
        }

        private void OnAdvanceButtonClicked()
        {
            if (!CanAdvanceNow()) return;

            List<AbstractActor> eligible = RallyPathfinder.GetEligibleUnits(combat, hud, dispatchedThisRound);
            if (eligible.Count == 0) return;

            pendingUnits.Clear();
            pendingUnits.AddRange(eligible);
            dispatchRound = combat.TurnDirector.CurrentRound;
            prepareStartedAt = Time.realtimeSinceStartup;
            isPreparingDispatch = true;

            for (int i = 0; i < pendingUnits.Count; i++)
            {
                AbstractActor actor = pendingUnits[i];
                if (actor.Pathing == null) continue;
                MoveType moveType = RallyPathfinder.PreferredGroundMoveType(actor);
                PathNodeGrid grid = EnsureGridInitialized(actor, moveType);
                if (grid != null && grid.OpenCount == 0 && grid.GetSampledPathNodes().Count == 0)
                {
                    actor.Pathing.ResetPathGrid(actor.CurrentPosition, actor.CurrentRotation.eulerAngles.y, actor, justStoodUp: false);
                    grid = actor.Pathing.getGrid(moveType);
                }
                if (grid != null && grid.OpenCount > 0)
                {
                    combat.PathingManager?.AddNewBlockingPath(actor.Pathing);
                }
            }

            TickPrepareDispatch();
            RefreshHud();
        }

        private PathNodeGrid EnsureGridInitialized(AbstractActor actor, MoveType moveType)
        {
            if (actor == null || actor.Pathing == null) return null;
            PathNodeGrid grid = actor.Pathing.getGrid(moveType);
            float hexWidth = combat != null && combat.HexGrid != null ? combat.HexGrid.HexWidth : 24f;
            float expectedMax = moveType == MoveType.Sprinting ? actor.MaxSprintDistance : actor.MaxWalkDistance;

            bool needsReset = grid == null
                || grid.StartNode == null
                || RallyPathfinder.FlatDistance(grid.WorldPosOrigin, actor.CurrentPosition) > hexWidth * 1.25f
                || (expectedMax > 0.1f && grid.MaxDistance <= 0.1f);

            if (needsReset)
            {
                actor.Pathing.ResetPathGrid(actor.CurrentPosition, actor.CurrentRotation.eulerAngles.y, actor, justStoodUp: false);
                grid = actor.Pathing.getGrid(moveType);
            }
            return grid;
        }

        private void TickPrepareDispatch()
        {
            if (!CanShowRallyControls() || !hasRallyPoint || combat.TurnDirector.CurrentRound != dispatchRound)
            {
                CancelPreparing();
                return;
            }
            if (combat.StackManager != null && combat.StackManager.IsAnyOrderActive)
            {
                CancelPreparing();
                return;
            }

            bool allReady = true;
            for (int i = pendingUnits.Count - 1; i >= 0; i--)
            {
                AbstractActor actor = pendingUnits[i];
                if (!RallyPathfinder.IsEligibleUnit(actor, hud) || dispatchedThisRound.Contains(actor.GUID))
                {
                    pendingUnits.RemoveAt(i);
                    continue;
                }

                MoveType moveType = RallyPathfinder.PreferredGroundMoveType(actor);
                PathNodeGrid grid = EnsureGridInitialized(actor, moveType);
                if (grid != null && grid.OpenCount > 0)
                {
                    grid.UpdateBuild(600);
                    if (grid.OpenCount > 0)
                    {
                        allReady = false;
                    }
                }
            }

            if (pendingUnits.Count == 0)
            {
                CancelPreparing();
                return;
            }

            bool timedOut = Time.realtimeSinceStartup - prepareStartedAt >= MaxPrepareSeconds;
            if (!allReady && !timedOut) return;

            isPreparingDispatch = false;
            var batch = new List<AbstractActor>(pendingUnits.Count);
            for (int i = 0; i < pendingUnits.Count; i++)
            {
                AbstractActor actor = pendingUnits[i];
                if (actor.Pathing != null) combat.PathingManager?.UnsetBlockingPath(actor.Pathing);
                PathNodeGrid grid = actor.Pathing.getGrid(RallyPathfinder.PreferredGroundMoveType(actor));
                bool gridReady = grid != null && grid.StartNode != null && grid.OpenCount == 0;
                if (gridReady || RallyPathfinder.CanUnitJump(actor))
                {
                    batch.Add(actor);
                }
                else
                {
                    Main.Log.LogWarning($"Rally Point: skipped {actor.DisplayName} (movement grid still building after {MaxPrepareSeconds:F0}s, open={grid?.OpenCount ?? -1}); left under manual control.");
                }
            }
            pendingUnits.Clear();

            ExecuteBatch(batch);
        }

        private void ExecuteBatch(List<AbstractActor> batch)
        {
            if (!CanShowRallyControls() || !hasRallyPoint || batch.Count == 0) return;
            if (combat.StackManager != null && combat.StackManager.IsAnyOrderActive) return;

            // Clear any active unit selection preview reticle before dispatching, without auto-selecting another unit
            // (so autoCenterOnSelection never pans the camera).
            if (hud.SelectionHandler != null && hud.SelectionHandler.SelectedActor != null)
            {
                hud.SelectionHandler.DeselectActor(hud.SelectionHandler.SelectedActor);
            }

            List<PlannedUnitOrder> orders = RallyPathfinder.PlanRound(combat, batch, rallyPoint, formationOffsets);
            int round = combat.TurnDirector.CurrentRound;

            // Pre-build every invocation BEFORE publishing any of them: publishing the first movement invocation
            // triggers ActorMovementSequence.OnAdded -> RecomputePathingMessage synchronously, which clears nearby
            // units' PathNodeGrids before subsequent UpdateAIPath calls could read them.
            var prepared = new List<(AbstractActor Actor, InvocationMessage Invocation, PlannedActionKind Kind)>(orders.Count);
            int skippedCount = 0;
            for (int i = 0; i < orders.Count; i++)
            {
                PlannedUnitOrder order = orders[i];
                if (!RallyPathfinder.IsEligibleUnit(order.Actor, hud) || dispatchedThisRound.Contains(order.Actor.GUID)) continue;
                InvocationMessage inv = BuildInvocation(order, round);
                if (inv != null)
                {
                    prepared.Add((order.Actor, inv, order.Kind));
                }
                else
                {
                    skippedCount++;
                }
            }

            bool issuedAny = false;
            int issuedMove = 0, issuedJump = 0, issuedDone = 0;
            for (int i = 0; i < prepared.Count; i++)
            {
                if (combat.TurnDirector.IsInterleaved || combat.TurnDirector.IsInterleavePending || combat.TurnDirector.DoAnyUnitsHaveContactWithEnemy)
                {
                    break;
                }

                var entry = prepared[i];
                if (!RallyPathfinder.IsEligibleUnit(entry.Actor, hud) || dispatchedThisRound.Contains(entry.Actor.GUID)) continue;

                dispatchedThisRound.Add(entry.Actor.GUID);
                RallyCameraGuard.Mark(entry.Actor, round);
                combat.MessageCenter.PublishMessage(entry.Invocation);
                issuedAny = true;
                if (entry.Kind == PlannedActionKind.Move) issuedMove++;
                else if (entry.Kind == PlannedActionKind.Jump) issuedJump++;
                else issuedDone++;
            }

            Main.Log.Log($"Rally Point round {round}: batch={batch.Count} move={issuedMove} jump={issuedJump} done={issuedDone} manual={skippedCount}");

            if (issuedAny)
            {
                hud?.PlayAudioEvent(AudioEventList_ui.ui_mech_move);
                hud?.SidePanel?.ForceHide();
            }
        }

        private InvocationMessage BuildInvocation(PlannedUnitOrder order, int round)
        {
            AbstractActor actor = order.Actor;
            if (order.Kind == PlannedActionKind.Jump && actor is Mech jumpMech)
            {
                Vector3 facing = order.LookTarget - order.Destination;
                facing.y = 0f;
                Quaternion rot = facing.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(facing.normalized, Vector3.up)
                    : actor.CurrentRotation;

                return new MechJumpInvocation(jumpMech, order.Destination, rot, abilityConsumesFiring: false);
            }

            if (order.Kind == PlannedActionKind.Move && actor.Pathing != null)
            {
                actor.Pathing.ClearMeleeTarget();
                actor.Pathing.UnlockPosition();
                PathNode endNode = actor.Pathing.UpdateAIPath(order.Destination, order.LookTarget, order.MoveType);
                if ((endNode == null || !actor.Pathing.HasPath) && order.MoveType == MoveType.Sprinting && actor.MaxWalkDistance > 0f)
                {
                    PathNodeGrid walkGrid = EnsureGridInitialized(actor, MoveType.Walking);
                    int guard = 40;
                    while (walkGrid != null && walkGrid.OpenCount > 0 && guard-- > 0)
                    {
                        walkGrid.UpdateBuild(500);
                    }
                    endNode = actor.Pathing.UpdateAIPath(order.Destination, order.LookTarget, MoveType.Walking);
                }

                if (endNode != null && actor.Pathing.HasPath)
                {
                    // Sprinting never auto-braces; setting abilityConsumesFiring closes activation even for
                    // CanShootAfterSprinting units. Walking keeps false to preserve pre-contact AutoBrace,
                    // with TryFinalizeStuckUnits recovering any mod that suppresses AutoBrace/ConsumesActivation.
                    bool consumesFiring = actor.Pathing.MoveType == MoveType.Sprinting;
                    return actor is Mech moveMech
                        ? (InvocationMessage)new MechMovementInvocation(moveMech, abilityConsumesFiring: consumesFiring)
                        : new AbstractActorMovementInvocation(actor, abilityConsumesFiring: consumesFiring);
                }

                Main.Log.LogWarning($"Rally Point: UpdateAIPath returned no path for {actor.DisplayName} (moveType={order.MoveType}); left under manual control.");
                return null;
            }

            if (order.AtRallyGoal)
            {
                return new ReserveActorInvocation(actor, ReserveActorAction.DONE, round);
            }

            Main.Log.LogWarning($"Rally Point: could not plan move for {actor.DisplayName} ({order.DiagnosticReason}); left under manual control.");
            return null;
        }

        private void TryFinalizeStuckUnits()
        {
            if (dispatchedThisRound.Count == 0 || combat.TurnDirector.CurrentRound != dispatchRound) return;
            if (combat.TurnDirector.IsInterleaved || combat.TurnDirector.IsMissionOver) return;
            if (combat.LocalPlayerTeam == null || !combat.LocalPlayerTeam.IsActive) return;
            if (combat.StackManager == null || combat.StackManager.TopSequence is InterruptSequence) return;

            List<AbstractActor> units = combat.LocalPlayerTeam.units;
            if (units == null) return;

            for (int i = 0; i < units.Count; i++)
            {
                if (combat.TurnDirector.IsInterleaved || combat.TurnDirector.IsMissionOver || !combat.LocalPlayerTeam.IsActive)
                {
                    break;
                }

                AbstractActor actor = units[i];
                if (actor == null || actor.IsDead || actor.IsFlaggedForDeath) continue;
                if (!dispatchedThisRound.Contains(actor.GUID) || finalizedFallbackThisRound.Contains(actor.GUID)) continue;
                if (UcuCompat.IsOtherPlayersUnit(hud, actor)) continue;

                if (actor.HasBegunActivation && !actor.HasActivatedThisRound && actor.MovingToPosition == null
                    && combat.StackManager.GetOrderSequencesForOwningActor(actor).Count == 0)
                {
                    finalizedFallbackThisRound.Add(actor.GUID);
                    RallyCameraGuard.Mark(actor, dispatchRound);
                    Main.Log.LogWarning($"Rally Point: finalizing {actor.DisplayName} with DONE fallback after rally move left activation open.");
                    combat.MessageCenter.PublishMessage(new ReserveActorInvocation(actor, ReserveActorAction.DONE, dispatchRound));
                }
            }
        }

        private void CancelPreparing()
        {
            isPreparingDispatch = false;
            pendingUnits.Clear();
        }

        private void CancelAll(bool clearPoint)
        {
            isPicking = false;
            CancelPreparing();
            RallyCameraGuard.Clear();
            if (clearPoint)
            {
                hasRallyPoint = false;
                formationOffsets.Clear();
                marker?.Hide();
            }
        }

        private bool CanShowRallyControls()
        {
            if (combat == null || hud == null || combat.TurnDirector == null || combat.LocalPlayerTeam == null) return false;
            if (combat.ActiveContract != null && combat.ActiveContract.ContractTypeValue != null && combat.ActiveContract.IsTutorial) return false;
            TurnDirector td = combat.TurnDirector;
            if (!td.GameHasBegun || td.IsMissionOver || td.CurrentRound < 1) return false;
            if (td.IsInterleaved || td.IsInterleavePending || td.DoAnyUnitsHaveContactWithEnemy) return false;
            if (!combat.LocalPlayerTeam.IsActive) return false;
            if (hud.SelectionHandler != null && hud.SelectionHandler.CombatInputBlocked) return false;
            if (IsInDeploymentOrCommandState()) return false;

            // Do not render the rally controls until the first turn where the player can actually move a unit
            // (suppresses pre-turn intros, dropship landings, and mod-added manual deploy stages).
            if (!hasReachedMovableTurn)
            {
                if (combat.StackManager != null && combat.StackManager.IsAnyOrderActive) return false;
                if (!RallyPathfinder.HasEligibleUnit(combat, hud, dispatchedThisRound)) return false;
                hasReachedMovableTurn = true;
            }
            return true;
        }

        private bool IsInDeploymentOrCommandState()
        {
            if (UcuCompat.IsInManualDeploySequence()) return true;
            SelectionState activeState = hud != null && hud.SelectionHandler != null ? hud.SelectionHandler.ActiveState : null;
            if (activeState == null) return false;

            switch (activeState.SelectionType)
            {
                case SelectionType.CommandBase:
                case SelectionType.CommandInstant:
                case SelectionType.CommandTargetSingleEnemy:
                case SelectionType.CommandTargetSingleAlly:
                case SelectionType.CommandTargetSinglePoint:
                case SelectionType.CommandTargetTwoPoints:
                case SelectionType.CommandSpawnTarget:
                case SelectionType.Popup:
                    return true;
            }

            return activeState.GetType().Name.IndexOf("Deploy", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool CanAdvanceNow()
        {
            if (!hasRallyPoint || isPicking || isPreparingDispatch || !CanShowRallyControls()) return false;
            if (combat.StackManager != null && combat.StackManager.IsAnyOrderActive) return false;
            return RallyPathfinder.HasEligibleUnit(combat, hud, dispatchedThisRound);
        }

        private List<AbstractActor> GetAllLocalControllableUnits()
        {
            var list = new List<AbstractActor>();
            if (combat == null || combat.LocalPlayerTeam == null) return list;
            List<AbstractActor> teamUnits = combat.LocalPlayerTeam.units;
            for (int i = 0; i < teamUnits.Count; i++)
            {
                AbstractActor actor = teamUnits[i];
                if (actor == null || actor.IsDead || actor.IsFlaggedForDeath || !actor.CanMove) continue;
                if (!string.IsNullOrEmpty(actor.MoveRestrictedRegionID) || actor.ForceMeleeMovesOnly) continue;
                if (RallyPathfinder.IsDeployDirectorActor(actor)) continue;
                if (UcuCompat.IsOtherPlayersUnit(hud, actor)) continue;
                if (UcuCompat.IsMovementLocked(actor) || !UcuCompat.IsMovementOnline(actor)) continue;
                if (combat.MapMetaData != null && !combat.MapMetaData.IsWithinBounds(actor.CurrentPosition)) continue;
                list.Add(actor);
            }
            return list;
        }

        private Vector3 GetLocalAnchorPosition()
        {
            AbstractActor anchor = GetFloatieAnchor();
            return anchor != null ? anchor.CurrentPosition : Vector3.zero;
        }

        private AbstractActor GetFloatieAnchor()
        {
            if (hud != null && hud.SelectedActor != null && !hud.SelectedActor.IsDead && !UcuCompat.IsOtherPlayersUnit(hud, hud.SelectedActor))
            {
                return hud.SelectedActor;
            }
            if (combat == null || combat.LocalPlayerTeam == null) return null;
            List<AbstractActor> units = combat.LocalPlayerTeam.units;
            for (int i = 0; i < units.Count; i++)
            {
                AbstractActor actor = units[i];
                if (actor != null && !actor.IsDead && !actor.IsFlaggedForDeath && !UcuCompat.IsOtherPlayersUnit(hud, actor))
                {
                    return actor;
                }
            }
            return null;
        }

        private void PublishFloatie(string text)
        {
            AbstractActor anchor = GetFloatieAnchor();
            if (anchor == null || combat == null) return;
            combat.MessageCenter.PublishMessage(new FloatieMessage(anchor.GUID, anchor.GUID, text, FloatieMessage.MessageNature.Neutral));
        }

        private void RefreshHud()
        {
            if (hudBar == null) return;
            bool visible = CanShowRallyControls();
            bool canAdvance = visible && CanAdvanceNow();
            hudBar.UpdateState(visible, isPicking, hasRallyPoint, canAdvance, isPreparingDispatch, cultureGeneration);
        }
    }
}
