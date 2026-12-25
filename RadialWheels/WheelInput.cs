using System;
using BattleTech;
using BattleTech.UI;
using HBS;
using HBS.DebugConsole;
using InControl;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RadialWheels
{
    /// <summary>Opens a wheel while its key or controller trigger is held, and presses what is pointed at when it is let go.</summary>
    internal sealed class WheelInput : MonoBehaviour
    {
        private const float StickPoints = 0.5f;

        private CombatHUD hud;
        private Wheel wheel;
        private Func<bool> held; // what keeps the open wheel open
        private InputDevice pad; // the controller whose trigger opened the wheel, or null
        private bool failed;

        internal void Init(CombatHUD combatHud)
        {
            hud = combatHud;
            wheel?.Close();
            wheel = new Wheel(hud);
        }

        private void Update()
        {
            if (failed) return;
            try
            {
                Step();
            }
            catch (Exception e)
            {
                failed = true; // once, not every frame
                wheel.Close();
                GiveBackPad();
                Main.Log.LogError("The wheels are off for this battle.", e);
            }
        }

        private void Step()
        {
            if (!wheel.IsOpen)
            {
                // B closes a wheel when it goes down, and the game's own Back acts when it comes up.
                if (pad != null && !pad.Action2.IsPressed && !pad.Action2.WasReleased) GiveBackPad();
                // Many players turn every official mod on, so without a gamepad the wheels and their keys stay out of the way.
                if (UcuPointer.PadConnected && MayOpen()) TryOpen();
                return;
            }
            if (!MayOpen() || pad != null && pad.Action2.WasPressed)
            {
                wheel.Close();
                return;
            }
            if (pad != null)
            {
                // The stick springs back before the trigger is let go, so the last direction counts.
                Vector2 stick = Stick();
                if (stick.magnitude > StickPoints) wheel.PointTowards(stick);
            }
            else wheel.PointAt(Input.mousePosition);
            wheel.Refresh();
            if (!held()) wheel.Release();
        }

        private void TryOpen()
        {
            KeyCode actions = Main.Settings.ActionWheelKey, lance = Main.Settings.LanceWheelKey;
            if (Input.GetKeyDown(actions)) Open(WheelKind.Actions, () => Input.GetKey(actions), null);
            else if (Input.GetKeyDown(lance)) Open(WheelKind.Lance, () => Input.GetKey(lance), null);
            else if (Main.Settings.Controller)
            {
                // Every device, not InputManager.ActiveDevice: a flight stick whose throttle is off zero stays the active one for good.
                foreach (InputDevice device in InputManager.Devices)
                {
                    if (device.RightTrigger.WasPressed) Open(WheelKind.Actions, () => device.RightTrigger.IsPressed, device);
                    else if (device.LeftTrigger.WasPressed) Open(WheelKind.Lance, () => device.LeftTrigger.IsPressed, device);
                    else continue;
                    return;
                }
            }
        }

        private void Open(WheelKind kind, Func<bool> whileHeld, InputDevice device)
        {
            held = whileHeld;
            pad = device;
            if (pad != null) UcuPointer.PadTaken = true;
            wheel.Open(kind, pad != null ? new Vector2(Screen.width, Screen.height) / 2f : (Vector2)Input.mousePosition);
        }

        private Vector2 Stick()
        {
            Vector2 left = pad.LeftStick.Vector, right = pad.RightStick.Vector;
            return left.sqrMagnitude > right.sqrMagnitude ? left : right;
        }

        // The game's own conditions for a hotkey, and none of the places where a key is text.
        private bool MayOpen()
        {
            CombatSelectionHandler selection = hud.SelectionHandler;
            return hud.Combat?.TurnDirector != null && hud.Combat.TurnDirector.GameHasBegun
                && hud.MechWarriorTray.gameObject.activeInHierarchy
                && LazySingletonBehavior<UIManager>.Instance.ToggleUINode
                && !selection.CombatInputBlocked
                && BTInput.Instance.DynamicActions.Enabled // off while the player types in the chat
                && SceneSingletonBehavior<DebugConsole>.Instance.IsHidden
                && !Typing();
        }

        private static bool Typing()
        {
            GameObject focus = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
            return focus != null && (focus.GetComponent<TMPro.TMP_InputField>() != null
                || focus.GetComponent<BattleTech.UI.TMProWrapper.HBS_InputField>() != null
                || focus.GetComponent<UnityEngine.UI.InputField>() != null);
        }

        private void OnDisable()
        {
            wheel?.Close();
            GiveBackPad();
        }

        private void GiveBackPad()
        {
            if (pad != null) UcuPointer.PadTaken = false;
            pad = null;
        }
    }
}
