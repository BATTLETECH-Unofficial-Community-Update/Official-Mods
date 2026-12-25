using System;
using HarmonyLib;
using HBS.Logging;

namespace FlashpointList
{
    public static class Main
    {
        internal static readonly ILog Log = Logger.GetLogger("FlashpointList");

        public static void Init(string directory, string settings)
        {
            ModStrings.Init(directory);
            var harmony = new Harmony("btucu.flashpointlist");
            try
            {
                harmony.PatchAll(typeof(Main).Assembly);
            }
            catch (Exception e)
            {
                harmony.UnpatchSelf();
                Log.LogError("Not installed: the starmap isn't the one this version knows.", e);
            }
        }
    }
}
