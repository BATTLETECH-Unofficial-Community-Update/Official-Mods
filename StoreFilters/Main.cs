using System;
using HarmonyLib;
using HBS.Logging;

namespace StoreFilters
{
    public static class Main
    {
        internal static readonly ILog Log = Logger.GetLogger("StoreFilters");

        public static void Init(string directory, string settings)
        {
            ModStrings.Init(directory);
            var harmony = new Harmony("btucu.storefilters");
            try
            {
                harmony.PatchAll(typeof(Main).Assembly);
            }
            catch (Exception e)
            {
                harmony.UnpatchSelf();
                Log.LogError("Not installed: the store isn't the one this version knows.", e);
            }
        }
    }
}
