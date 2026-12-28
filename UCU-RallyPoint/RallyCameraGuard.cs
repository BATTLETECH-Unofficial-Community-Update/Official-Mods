using System.Collections.Generic;
using BattleTech;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Tracks units currently executing a rally-point order so cinematic single-unit camera cuts and confirmation
    /// pilot VO queues are suppressed only for those orders and never for manual moves or enemy turns.
    /// </summary>
    internal static class RallyCameraGuard
    {
        private static readonly HashSet<string> SuppressedActors = new HashSet<string>();
        private static int suppressedRound = -1;

        internal static void Mark(AbstractActor actor, int round)
        {
            if (actor == null || string.IsNullOrEmpty(actor.GUID)) return;
            if (suppressedRound != round)
            {
                SuppressedActors.Clear();
                suppressedRound = round;
            }
            SuppressedActors.Add(actor.GUID);
        }

        internal static bool ShouldSuppress(AbstractActor actor)
        {
            if (actor == null || SuppressedActors.Count == 0) return false;
            CombatGameState combat = actor.Combat;
            if (combat == null || combat.TurnDirector == null || combat.TurnDirector.IsInterleaved
                || combat.TurnDirector.CurrentRound != suppressedRound)
            {
                Clear();
                return false;
            }
            return SuppressedActors.Contains(actor.GUID);
        }

        internal static void Clear()
        {
            SuppressedActors.Clear();
            suppressedRound = -1;
        }
    }
}
