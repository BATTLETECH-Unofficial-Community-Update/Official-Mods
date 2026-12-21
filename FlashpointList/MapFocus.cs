using BattleTech;
using HarmonyLib;
using UnityEngine;

namespace FlashpointList
{
    /// <summary>Selects a system as a click on its star does, and always pans to it.</summary>
    internal static class MapFocus
    {
        private static readonly AccessTools.FieldRef<StarmapRenderer, Vector3> PanTarget =
            AccessTools.FieldRefAccess<StarmapRenderer, Vector3>("cameraPanTarget");

        private static readonly AccessTools.FieldRef<StarmapRenderer, bool> NeedsPan =
            AccessTools.FieldRefAccess<StarmapRenderer, bool>("needsPan");

        private static readonly AccessTools.FieldRef<StarmapRenderer, StarmapSystemRenderer> Current =
            AccessTools.FieldRefAccess<StarmapRenderer, StarmapSystemRenderer>("currSystem");

        // How far below the star the camera aims, so that the star clears the panels at the bottom of the screen.
        private const float BelowStar = 10f;

        // The camera's reach on the game's own map, zoomed in and zoomed out, and that map's half size.
        private static readonly Vector2 ReachZoomedIn = new Vector2(150f, 99f);
        private static readonly Vector2 ReachZoomedOut = new Vector2(70f, 50f);
        private static readonly Vector2 HalfMap = new Vector2(100f, 56.25f);

        internal static void On(StarSystem system)
        {
            Starmap starmap = system.Sim.Starmap;
            StarmapRenderer map = starmap.Screen;
            StarmapSystemRenderer star = map.GetSystemRenderer(system.ID);

            // A target out of the camera's reach would be panned to forever. Mods draw larger maps (InnerSphereMap), and the reach grows with the map.
            Vector2 edge = StarmapRenderer.NormalizeToMapSpace(Vector2.one);
            Vector2 reach = Vector2.Lerp(ReachZoomedIn, ReachZoomedOut, map.ZoomLevel) * edge / HalfMap;
            Vector3 at = star.transform.position;
            PanTarget(map) = new Vector3(Mathf.Clamp(at.x, -reach.x, reach.x), Mathf.Clamp(at.y - BelowStar, -reach.y, reach.y),
                map.starmapCamera.transform.position.z);
            NeedsPan(map) = true;

            // Clicking the star that is already current does nothing, even when the game has since selected another system. In any other case the click
            // decides: a mod may refuse a hidden system or add the star to a route.
            bool alreadyCurrent = Current(map) == star;
            map.ForceClickSystem(star);
            if (alreadyCurrent && starmap.CurSelected != star.system) starmap.SetSelectedSystem(star.system);
        }
    }
}
