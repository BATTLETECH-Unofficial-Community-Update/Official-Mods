using System;
using System.Reflection;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;

namespace UCU_RallyPoint
{
    /// <summary>
    /// Optional runtime bindings for UCU-only seams so the same source builds and runs on both UCU and retail 1.9.1.
    /// Delegates are bound once on first use (zero per-call reflection or boxing).
    /// </summary>
    internal static class UcuCompat
    {
        private static bool initialized;
        private static Func<CombatSelectionHandler, AbstractActor, bool> isOtherPlayersUnit;
        private static Func<AbstractActor, bool> isAttached;

        private static void EnsureInit()
        {
            if (initialized) return;
            initialized = true;

            MethodInfo otherUnitMethod = AccessTools.Method(typeof(CombatSelectionHandler), "IsOtherPlayersUnit", new[] { typeof(AbstractActor) });
            if (otherUnitMethod != null)
            {
                try
                {
                    isOtherPlayersUnit = (Func<CombatSelectionHandler, AbstractActor, bool>)Delegate.CreateDelegate(
                        typeof(Func<CombatSelectionHandler, AbstractActor, bool>), otherUnitMethod);
                }
                catch (ArgumentException e)
                {
                    Main.Log.LogWarning("Could not bind CombatSelectionHandler.IsOtherPlayersUnit.", e);
                }
            }

            Type attachmentType = AccessTools.TypeByName("BattleTech.UcuAttachment");
            MethodInfo attachedMethod = attachmentType != null
                ? AccessTools.Method(attachmentType, "IsAttached", new[] { typeof(AbstractActor) })
                : null;
            if (attachedMethod != null)
            {
                try
                {
                    isAttached = (Func<AbstractActor, bool>)Delegate.CreateDelegate(typeof(Func<AbstractActor, bool>), attachedMethod);
                }
                catch (ArgumentException e)
                {
                    Main.Log.LogWarning("Could not bind UcuAttachment.IsAttached.", e);
                }
            }
        }

        internal static bool IsOtherPlayersUnit(CombatHUD hud, AbstractActor actor)
        {
            EnsureInit();
            if (isOtherPlayersUnit == null || hud == null || hud.SelectionHandler == null || actor == null)
            {
                return false;
            }
            return isOtherPlayersUnit(hud.SelectionHandler, actor);
        }

        internal static bool IsAttached(AbstractActor actor)
        {
            EnsureInit();
            return isAttached != null && actor != null && isAttached(actor);
        }
    }
}
