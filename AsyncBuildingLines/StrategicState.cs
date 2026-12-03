using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace AsyncBuildingLines
{
    // These dictionaries can be replaced between combats. Read the current fields on the game thread.
    internal sealed class StrategicState
    {
        readonly Func<IDictionary> garrisons, mounts, swarms, airlifts;
        readonly Func<object,string> buildingId;

        internal StrategicState(Assembly assembly)
        {
            var state = assembly.GetType("StrategicOperations.Framework.ModState", true);
            garrisons = DictionaryReader(state, "PositionLockGarrison");
            mounts = DictionaryReader(state, "PositionLockMount");
            swarms = DictionaryReader(state, "PositionLockSwarm");
            airlifts = DictionaryReader(state, "AirliftTrackers");
            var record = state.GetField("PositionLockGarrison").FieldType.GetGenericArguments()[1];
            var item = Expression.Parameter(typeof(object));
            buildingId = Expression.Lambda<Func<object,string>>(
                Expression.Field(Expression.Convert(item, record), "BuildingGUID"), item).Compile();
        }
        static Func<IDictionary> DictionaryReader(Type type, string name)
        {
            var field = type.GetField(name, BindingFlags.Static | BindingFlags.Public)
                ?? throw new MissingFieldException(type.FullName,name);
            return Expression.Lambda<Func<IDictionary>>(Expression.Convert(Expression.Field(null,field),typeof(IDictionary))).Compile();
        }
        internal bool IsAttached(string id) => garrisons().Contains(id) || mounts().Contains(id)
            || swarms().Contains(id) || airlifts().Contains(id);
        internal void AddGarrisons(HashSet<string> buildings)
        {
            foreach (var item in garrisons().Values) buildings.Add(buildingId(item));
        }
    }
}
