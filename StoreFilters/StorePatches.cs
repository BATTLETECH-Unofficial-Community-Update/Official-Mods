using System;
using BattleTech;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using HarmonyLib;
using UnityEngine;

namespace StoreFilters
{
    // Mod packs change what the store sells, its prices and the Buy button. Nothing here touches the methods for those: AddShopInventory, AddShopItemToWidget,
    // UpdateMoneySpot, ReceiveButtonPress and the purchase itself.
    internal static class StorePatches
    {
        [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.InitData))]
        private static class AddControls
        {
            private static void Postfix(SG_Shop_Screen __instance, MechLabInventoryWidget_ListView ___inventoryWidget)
            {
                try
                {
                    StoreControls.AddTo(__instance, ___inventoryWidget);
                }
                catch (Exception e)
                {
                    Main.Log.LogError("The store's controls are left out: a part of the store that they copy isn't there.", e);
                }
            }
        }

        [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.OnCompleted))]
        private static class ClearOnClose
        {
            private static void Postfix(MechLabInventoryWidget_ListView ___inventoryWidget)
            {
                if (___inventoryWidget.TryGetComponent(out StoreControls controls)) controls.Clear();
            }
        }

        // The Mech Lab's list is the same class. It has no StoreControls, so nothing changes there.
        [HarmonyPatch(typeof(MechLabInventoryWidget_ListView), nameof(MechLabInventoryWidget_ListView.ApplyFiltering))]
        private static class AddFilter
        {
            private static void Prefix(MechLabInventoryWidget_ListView __instance, FilterPipelineBuilder<InventoryDataObject_BASE> ___inventoryFilterBuilder,
                MechLabInventoryWidget_ListView.InventoryCategoryDisplayed ___currentInventoryCategory)
            {
                if (__instance.TryGetComponent(out StoreControls controls)) ___inventoryFilterBuilder.ReplaceOrAddFilter(controls.Filter(___currentInventoryCategory));
            }
        }

        // After CustomComponents, which puts its own order around the game's here.
        [HarmonyPatch(typeof(MechLabInventoryWidget_ListView), nameof(MechLabInventoryWidget_ListView.ApplySorting))]
        private static class ApplySort
        {
            private static void Postfix(MechLabInventoryWidget_ListView __instance)
            {
                if (__instance.TryGetComponent(out StoreControls controls)) controls.Sort();
            }
        }

        // Every tab but ALL puts the icon row back to its "All" icon. Without this the last icon stays lit over a list that it no longer filters.
        [HarmonyPatch(typeof(MechLabInventoryWidget_ListView), nameof(MechLabInventoryWidget_ListView.SetFiltersAll))]
        private static class ResetIconsOnAll
        {
            private static void Postfix(MechLabInventoryWidget_ListView __instance, HBSRadioSet ___filterRadioSet)
            {
                if (__instance.TryGetComponent(out StoreControls _)) ___filterRadioSet.Reset();
            }
        }

        // Another shop, or back from selling. The game does nothing here if that shop is already shown.
        [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.ChangeToBuy))]
        private static class KeepPickOnBuy
        {
            private static void Prefix(MechLabInventoryWidget_ListView ___inventoryWidget, bool ___isInBuyingState, bool force, out StoreControls.Pick? __state)
            {
                __state = force || !___isInBuyingState ? PickedIn(___inventoryWidget) : null;
            }

            private static void Postfix(MechLabInventoryWidget_ListView ___inventoryWidget, StoreControls.Pick? __state)
            {
                Restore(___inventoryWidget, __state);
            }
        }

        [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.ChangeToSell))]
        private static class KeepPickOnSell
        {
            private static void Prefix(MechLabInventoryWidget_ListView ___inventoryWidget, bool ___isInBuyingState, out StoreControls.Pick? __state)
            {
                __state = ___isInBuyingState ? PickedIn(___inventoryWidget) : null;
            }

            private static void Postfix(MechLabInventoryWidget_ListView ___inventoryWidget, StoreControls.Pick? __state)
            {
                Restore(___inventoryWidget, __state);
            }
        }

        private static StoreControls.Pick? PickedIn(MechLabInventoryWidget_ListView widget)
        {
            return widget.TryGetComponent(out StoreControls controls) ? controls.Picked() : (StoreControls.Pick?)null;
        }

        private static void Restore(MechLabInventoryWidget_ListView widget, StoreControls.Pick? pick)
        {
            if (pick != null) widget.GetComponent<StoreControls>().Restore(pick.Value);
        }

        [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.HandleEnterKeypress))]
        private static class EnterInControls
        {
            private static bool Prefix(MechLabInventoryWidget_ListView ___inventoryWidget, ref bool __result)
            {
                if (!___inventoryWidget.TryGetComponent(out StoreControls controls) || !controls.OwnsKeys) return true;
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(SG_Shop_Screen), nameof(SG_Shop_Screen.HandleEscapeKeypress))]
        private static class EscapeInControls
        {
            private static bool Prefix(MechLabInventoryWidget_ListView ___inventoryWidget, ref bool __result)
            {
                if (!___inventoryWidget.TryGetComponent(out StoreControls controls) || !controls.OwnsKeys) return true;
                controls.CloseDropdown();
                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(SG_Shop_ItemSelectedPanel), nameof(SG_Shop_ItemSelectedPanel.FillInWeaponDetail))]
        private static class OwnedWeapons
        {
            private static void Postfix(InventoryDataObject_BASE theController, GameObject ___WeaponSelectedObject, GameObject ___MechPartCountDisplayObject,
                LocalizableText ___MechPartCountText, SimGameState ___simState)
            {
                OwnedCount.Show(___WeaponSelectedObject, ___MechPartCountDisplayObject, ___MechPartCountText, ___simState, theController.weaponDef);
            }
        }

        [HarmonyPatch(typeof(SG_Shop_ItemSelectedPanel), nameof(SG_Shop_ItemSelectedPanel.FillInGearDetail))]
        private static class OwnedGear
        {
            private static void Postfix(InventoryDataObject_BASE theController, GameObject ___GearSelectedObject, GameObject ___MechPartCountDisplayObject,
                LocalizableText ___MechPartCountText, SimGameState ___simState)
            {
                OwnedCount.Show(___GearSelectedObject, ___MechPartCountDisplayObject, ___MechPartCountText, ___simState, theController.componentDef);
            }
        }
    }
}
