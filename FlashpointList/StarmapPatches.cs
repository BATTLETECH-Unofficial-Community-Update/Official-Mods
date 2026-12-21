using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;

namespace FlashpointList
{
    /// <summary>Puts the list on the starmap and keeps it in step with the markers the starmap draws.</summary>
    internal static class StarmapPatches
    {
        private static ListPanel panel;

        // The system a row was clicked for, until the starmap has found its route.
        private static string focusedSystemId;

        private static bool hidePopup;

        private static ListPanel PanelOf(SGNavigationScreen screen) =>
            panel != null && panel.transform.IsChildOf(screen.transform) ? panel : null;

        private static void Focus(Flashpoint flashpoint)
        {
            focusedSystemId = flashpoint.CurSystem.ID;
            MapFocus.On(flashpoint.CurSystem);
        }

        // The game pools this screen, so one screen can be initialized for several careers.
        [HarmonyPatch(typeof(SGNavigationScreen), nameof(SGNavigationScreen.Init), typeof(SimGameState), typeof(SGRoomController_Navigation))]
        private static class Init
        {
            private static void Postfix(SGNavigationScreen __instance, SimGameState simGame, SGNavigationStoreDropdown ___StoreDropdown,
                SGSystemViewPopulator ___SystemViewPopulator)
            {
                try
                {
                    if (PanelOf(__instance) == null)
                    {
                        var skulls = AccessTools.FieldRefAccess<SGSystemViewPopulator, List<SGDifficultyIndicatorWidget>>("SystemDifficultyWidget");
                        panel = ListPanel.Create(___StoreDropdown, skulls(___SystemViewPopulator)[0], Focus);
                    }
                    panel.Init(simGame);
                }
                catch (Exception e)
                {
                    // Another mod's starmap may lack the parts the list copies. The starmap must still open.
                    Main.Log.LogError("No flashpoint list on this starmap.", e);
                    panel = null;
                }
            }
        }

        [HarmonyPatch(typeof(SGNavigationScreen), "RefreshSystemIndicators")]
        private static class Refresh
        {
            private static void Postfix(SGNavigationScreen __instance, SimGameState ___simState)
            {
                ListPanel shown = PanelOf(__instance);
                if (shown != null && ___simState != null && ___simState.Starmap != null) shown.Refresh();
            }
        }

        // A click on a star opens the flashpoint popup once the route is found. A click on a row asked to see the map, so that one time it stays shut.
        [HarmonyPatch(typeof(SGNavigationScreen), nameof(SGNavigationScreen.OnSystemRouted))]
        private static class Routed
        {
            private static void Prefix(StarSystem selectedSystem)
            {
                hidePopup = selectedSystem != null && selectedSystem.ID == focusedSystemId;
                focusedSystemId = null;
            }

            private static void Finalizer(SGNavigationScreen __instance, StarSystem selectedSystem)
            {
                hidePopup = false;
                ListPanel shown = PanelOf(__instance);
                if (shown != null) shown.MarkSelected(selectedSystem);
            }
        }

        [HarmonyPatch(typeof(SGNavigationScreen), nameof(SGNavigationScreen.ShowFlashpointPopup))]
        private static class Popup
        {
            private static bool Prefix() => !hidePopup;
        }

        private static void Close(SGNavigationScreen screen)
        {
            ListPanel shown = PanelOf(screen);
            if (shown != null) shown.Collapse();
        }

        // Left with the back button.
        [HarmonyPatch(typeof(SGNavigationScreen), nameof(SGNavigationScreen.ResetDropdowns))]
        private static class Exit
        {
            private static void Postfix(SGNavigationScreen __instance) => Close(__instance);
        }

        // Left in any way.
        [HarmonyPatch(typeof(SGNavigationScreen), nameof(SGNavigationScreen.LeaveRoomPopupCheck))]
        private static class LeaveRoom
        {
            private static void Postfix(SGNavigationScreen __instance) => Close(__instance);
        }
    }
}
