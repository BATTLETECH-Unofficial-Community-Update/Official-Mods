using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.Data;

namespace UCUSaveManager;

/// <summary>C-Bills, units and stored equipment at their list prices, less what is still owed on the DropShip.</summary>
internal static class NetWorth
{
    private const string Item = "Item.";
    private const string Damaged = ".DAMAGED";
    private const string StoredVehicle = "StoredVehicle.";
    private const string StoredInfantry = "StoredInfantry.";

    public static long Of(SimGameState sim)
    {
        long total = sim.Funds - (long)sim.ShipLoanPrincipal;
        total += Units(sim.ActiveMechs.Values) + Units(sim.ReadyingMechs.Values);
        total += Units(sim.ActiveVehicles.Values) + Units(sim.ReadyingVehicles.Values);
        total += Units(sim.ActiveInfantry.Values) + Units(sim.ReadyingInfantry.Values);

        // SimGameState.GetAllInventoryItemDefs would do for the equipment, but it uses up ids from the career's own counter.
        StatCollection stats = sim.CompanyStats;
        DataManager data = sim.DataManager;
        foreach (string stat in stats.Items)
        {
            if (stat.StartsWith(Item, StringComparison.Ordinal)) total += Count(stats, stat) * EquipmentPrice(data, stat.Substring(Item.Length));
            else if (stat.StartsWith(StoredVehicle, StringComparison.Ordinal))
                total += Count(stats, stat) * (data.VehicleDefs.TryGet(stat.Substring(StoredVehicle.Length), out VehicleDef vehicle) ? Cost(vehicle.Description) : 0);
            else if (stat.StartsWith(StoredInfantry, StringComparison.Ordinal))
                total += Count(stats, stat) * (data.InfantryDefs.TryGet(stat.Substring(StoredInfantry.Length), out InfantryDef infantry) ? Cost(infantry.Description) : 0);
        }
        return total;
    }

    private static long Units(IEnumerable<PilotableActorDef> units)
    {
        long total = 0;
        foreach (PilotableActorDef unit in units) total += unit?.Description?.Cost ?? 0;
        return total;
    }

    private static long Count(StatCollection stats, string stat) => Math.Max(0, stats.GetValue<int>(stat));

    /// <summary>The price of "WeaponDef.Weapon_Laser_MediumLaser_0-STOCK", or of the same with ".DAMAGED" after it.</summary>
    private static int EquipmentPrice(DataManager data, string item)
    {
        int split = item.IndexOf('.');
        if (split < 0) return 0;
        string id = item.Substring(split + 1);
        if (id.EndsWith(Damaged, StringComparison.Ordinal)) id = id.Substring(0, id.Length - Damaged.Length);
        switch (item.Substring(0, split))
        {
            case "MECHPART": return data.MechDefs.TryGet(id, out MechDef mech) ? mech.SimGameMechPartCost : 0;
            case "MechDef": return data.ChassisDefs.TryGet(id, out ChassisDef chassis) ? Cost(chassis.Description) : 0; // a stored 'Mech is kept as its chassis
            case "WeaponDef": return data.WeaponDefs.TryGet(id, out WeaponDef weapon) ? Cost(weapon.Description) : 0;
            case "AmmunitionBoxDef": return data.AmmoBoxDefs.TryGet(id, out AmmunitionBoxDef ammo) ? Cost(ammo.Description) : 0;
            case "HeatSinkDef": return data.HeatSinkDefs.TryGet(id, out HeatSinkDef heatSink) ? Cost(heatSink.Description) : 0;
            case "JumpJetDef": return data.JumpJetDefs.TryGet(id, out JumpJetDef jumpJet) ? Cost(jumpJet.Description) : 0;
            case "UpgradeDef": return data.UpgradeDefs.TryGet(id, out UpgradeDef upgrade) ? Cost(upgrade.Description) : 0;
            default: return 0;
        }
    }

    private static int Cost(DescriptionDef description) => description?.Cost ?? 0;
}
