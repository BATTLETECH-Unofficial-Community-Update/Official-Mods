using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using BattleTech;
using HarmonyLib;

namespace AsyncBuildingLines
{
    internal static class RayCompatibility
    {
        static readonly HashSet<string> reported = new HashSet<string>();
        static readonly MethodInfo uncached = Find(typeof(LineOfSight), "GetLineOfFireUncached");
        static readonly MethodInfo heightTest = Find(typeof(LineOfSight), "bresenhamHeightTest");
        static readonly MethodInfo line = Find(typeof(BresenhamLineUtil), "BresenhamLine");
        static Func<bool> inGarrisonRay, inTurretRay;

        // BuildingMap substitutes these game operations, including the helpers called inside the terrain ray.
        static readonly MethodInfo[] methods = {
            uncached, heightTest, line,
            Find(typeof(LineOfSight), "HasLineOfFire"),
            Find(typeof(MapMetaData), "GetXIndex"),
            Find(typeof(MapMetaData), "GetZIndex"),
            Find(typeof(MapMetaData), "IsWithinBounds", typeof(Point)),
            Find(typeof(MapMetaData), "IsWithinBounds", typeof(int), typeof(int)),
            Find(typeof(MapMetaData), "getWorldPos"),
            Find(typeof(MapMetaData), "GetXLimit"),
            Find(typeof(MapMetaData), "GetZLimit"),
            Find(typeof(MapEncounterLayerDataCell), "get_HasBuilding"),
            Find(typeof(MapEncounterLayerDataCell), "HasSpecifiedBuilding"),
            Find(typeof(HBS.Util.StringUtil), "Compare", typeof(string), typeof(int), typeof(string), typeof(int), typeof(int))
        };

        static bool Reject(string reason)
        {
            if (reported.Add(reason)) BuildingWorker.Log("ray compatibility: " + reason);
            return false;
        }

        static MethodInfo Find(Type type, string name, params Type[] arguments)
        {
            var method = AccessTools.Method(type, name, arguments.Length == 0 ? null : arguments);
            if (method == null)
                Reject("missing " + type.FullName + "." + name + "(" + string.Join(",", arguments.Select(t => t.Name)) + ")");
            return method;
        }

        static bool From(Patch patch, string assembly, string type, string member)
        {
            var method = patch.PatchMethod;
            return method.Name == member && method.DeclaringType.FullName == type &&
                method.DeclaringType.Assembly.GetName().Name == assembly;
        }

        internal static bool IsStrategicPrefix(Patch patch) =>
            From(patch, "StrategicOperations", "StrategicOperations.Patches.BattleArmorPatches+LineOfSight_GetLineOfFireUncached", "Prefix");

        // Both mods set a static actor on entry to a special LOFCache lookup. Check the actual
        // context when consuming a ticket: an ordinary nested lookup may inherit that actor.
        internal static bool SpecialRayActive() => inGarrisonRay?.Invoke() == true || inTurretRay?.Invoke() == true;

        static bool BindContext(Patch patch, string type, string member, ref Func<bool> active)
        {
            if (active != null) return true;
            var field = patch.PatchMethod.DeclaringType.Assembly.GetType(type)?.GetField(member, BindingFlags.Public | BindingFlags.Static);
            if (field == null || !typeof(AbstractActor).IsAssignableFrom(field.FieldType))
                return Reject("missing or incompatible actor field " + type + "." + member);
            var actor = Expression.Convert(Expression.Field(null, field), typeof(object));
            active = Expression.Lambda<Func<bool>>(Expression.ReferenceNotEqual(actor, Expression.Constant(null))).Compile();
            return true;
        }

        static bool Known(MethodInfo original, Patch patch, string kind, string owner, bool strategic)
        {
            if (original == uncached)
            {
                if (patch.owner == owner && patch.PatchMethod.DeclaringType == typeof(BuildingWorker) &&
                    patch.PatchMethod.Name == "Use" && kind == "Prefix") return true;
                if (!strategic) return false;
                if (kind == "Prefix" && IsStrategicPrefix(patch)) return true;
                if (From(patch, "CustomUnits", "CustomUnits.LineOfSight_GetLineOfFireUncached", kind)) return true;
                return kind != "Finalizer" && From(patch, "MonsterMashup", "MonsterMashup.Patch.LineOfSight_GetLineOfFireUncached", kind);
            }
            if (original == heightTest && strategic && kind == "Postfix")
            {
                if (From(patch, "ConcreteJungle", "ConcreteJungle.Patches.LineOfSight_bresenhamHeightTest", kind))
                    return BindContext(patch, "ConcreteJungle.ModState", "CurrentTurretForLOF", ref inTurretRay);
                if (From(patch, "StrategicOperations", "StrategicOperations.Patches.GarrisonLOSPatches+LineOfSight_bresenhamHeightTest", kind))
                    return BindContext(patch, "StrategicOperations.Framework.ModState", "CurrentGarrisonSquadForLOF", ref inGarrisonRay);
            }
            // This prefix changes scratch storage only on FastPathing's own grid workers.
            return original == line && kind == "Prefix" && From(patch, "FastPathing", "FastPathing.BresenhamLineUtil_BresenhamLine", kind);
        }

        static bool CheckGroup(MethodInfo original, IEnumerable<Patch> patches, string kind, string owner, bool strategic)
        {
            foreach (var patch in patches)
            {
                if (kind != "Transpiler" && kind != "ILManipulator" && Known(original, patch, kind, owner, strategic)) continue;
                return Reject(original.DeclaringType.FullName + "." + original.Name + " " + kind + " owner=" + patch.owner +
                    " patch=" + patch.PatchMethod.DeclaringType.FullName + "." + patch.PatchMethod.Name);
            }
            return true;
        }

        internal static bool Check(string owner, bool strategic)
        {
            foreach (var method in methods)
            {
                if (method == null) return false;
                var info = Harmony.GetPatchInfo(method);
                if (method == uncached && strategic && (info == null || info.Prefixes.Count(IsStrategicPrefix) != 1))
                    return Reject("expected one StrategicOperations Prefix on " + method.DeclaringType.FullName + "." + method.Name);
                if (info == null) continue;
                if (!CheckGroup(method, info.Transpilers, "Transpiler", owner, strategic) ||
                    !CheckGroup(method, info.ILManipulators, "ILManipulator", owner, strategic) ||
                    !CheckGroup(method, info.Prefixes, "Prefix", owner, strategic) ||
                    !CheckGroup(method, info.Postfixes, "Postfix", owner, strategic) ||
                    !CheckGroup(method, info.Finalizers, "Finalizer", owner, strategic)) return false;
            }
            return true;
        }
    }
}
