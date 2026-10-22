using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;

namespace Friendslop.Player
{
    public enum Prompt { Jump, Dig, Sabotage, GhostStep, Earthquake, BlindToss, IcePatch, ToggleView, Scoreboard, Pause, Confirm, Back, Navigate, Meow, SpectateNext, GhostDown }

    // Every gameplay and menu input, keyboard + mouse and gamepad, from the Input System action
    // asset Resources/FriendslopControls.inputactions. Also tracks which kind of device was used
    // last, so prompts can show "LT" or "Q". Local only: nothing here is networked.
    public static class GameInput
    {
        const string AssetName = "FriendslopControls";

        // Right stick turn speed at full tilt with the default look sensitivity
        public static float StickDegreesPerSecond = 170f;

        static InputActionAsset asset;
        static InputAction move, look, lookStick, jump, dig, sabotage, earthquake, blindToss, icePatch, ghostStep, toggleView, scoreboard;
        static InputAction pause, navigate, submit, cancel;
        static bool usingGamepad;
        static int deviceCheckFrame = -1;

        static void Ensure()
        {
            if (asset != null) return;
            asset = Resources.Load<InputActionAsset>(AssetName);
            if (asset == null)
            {
                Debug.LogError($"[Friendslop] Resources/{AssetName}.inputactions is missing; no input will work");
                asset = ScriptableObject.CreateInstance<InputActionAsset>();
                return;
            }
            move = asset.FindAction("Player/Move");
            look = asset.FindAction("Player/Look");
            lookStick = asset.FindAction("Player/LookStick");
            jump = asset.FindAction("Player/Jump");
            dig = asset.FindAction("Player/Dig");
            sabotage = asset.FindAction("Player/Sabotage");
            earthquake = asset.FindAction("Player/Earthquake");
            blindToss = asset.FindAction("Player/BlindToss");
            icePatch = asset.FindAction("Player/IcePatch");
            ghostStep = asset.FindAction("Player/GhostStep");
            toggleView = asset.FindAction("Player/ToggleView");
            scoreboard = asset.FindAction("Player/Scoreboard");
            pause = asset.FindAction("Menu/Pause");
            navigate = asset.FindAction("Menu/Navigate");
            submit = asset.FindAction("Menu/Submit");
            cancel = asset.FindAction("Menu/Cancel");
            asset.Enable();

            // Added in code rather than in the action asset (keyboard + gamepad bindings)
            meow = Extra("Meow", "<Keyboard>/m", "<Gamepad>/buttonNorth");
            spectateNext = Extra("SpectateNext", "<Keyboard>/f", "<Gamepad>/rightShoulder");
            ghostDown = Extra("GhostDown", "<Keyboard>/c", "<Gamepad>/leftShoulder");
        }

        static InputAction meow, spectateNext, ghostDown;

        static InputAction Extra(string name, string keyboard, string gamepad)
        {
            var action = new InputAction(name, InputActionType.Button);
            action.AddBinding(keyboard);
            action.AddBinding(gamepad);
            action.Enable();
            return action;
        }

        static Vector2 Read(InputAction a) { Ensure(); return a != null ? a.ReadValue<Vector2>() : Vector2.zero; }
        static bool Pressed(InputAction a) { Ensure(); return a != null && a.WasPressedThisFrame(); }
        static bool Held(InputAction a) { Ensure(); return a != null && a.IsPressed(); }

        // ===================== Gameplay =====================

        public static Vector2 Move => Vector2.ClampMagnitude(Read(move), 1f);
        public static bool JumpPressed => Pressed(jump);
        public static bool DigHeld => Held(dig);
        public static bool SabotagePressed => Pressed(sabotage);   // gamepad: whichever sabotage you carry
        public static bool EarthquakePressed => Pressed(earthquake);
        public static bool BlindTossPressed => Pressed(blindToss);
        public static bool IcePatchPressed => Pressed(icePatch);
        public static bool GhostStepPressed => Pressed(ghostStep);
        public static bool ToggleViewPressed => Pressed(toggleView);
        public static bool ScoreboardHeld => Held(scoreboard);
        public static bool MeowPressed => Pressed(meow);              // M / Y (Triangle); hold for a yowl
        public static bool MeowHeld => Held(meow);
        public static bool SpectateNextPressed => Pressed(spectateNext); // F / RB: watch the next cat
        public static bool GhostDownHeld => Held(ghostDown);           // C / LB: a ghost sinks
        public static bool JumpHeld => Held(jump);                     // a ghost rises

        // Degrees to turn this frame. Mouse matches the old Input Manager feel ("Mouse X" was the
        // pixel delta * 0.1); the right stick turns at a steady rate, eased near the center for aim.
        // settingMultiplier is the look sensitivity from the settings screen (1 = default).
        public static Vector2 LookDegrees(float mouseSensitivity, float settingMultiplier)
        {
            Vector2 mouse = Read(look) * 0.1f;
            Vector2 stick = Read(lookStick);
            stick = stick.normalized * (stick.magnitude * stick.magnitude);
            return mouse * (mouseSensitivity * settingMultiplier) + stick * (StickDegreesPerSecond * settingMultiplier * Time.deltaTime);
        }

        // ===================== Menus =====================

        public static bool PausePressed => Pressed(pause);     // Esc / Start
        public static bool SubmitPressed => Pressed(submit);   // A / Cross
        public static bool CancelPressed => Pressed(cancel);   // B / Circle
        public static Vector2 Navigate => Read(navigate);      // D-pad / left stick

        // ===================== Device in use =====================

        // True after the gamepad was touched, false again once the mouse or keyboard is used
        public static bool UsingGamepad
        {
            get
            {
                if (deviceCheckFrame != Time.frameCount)
                {
                    deviceCheckFrame = Time.frameCount;
                    var pad = Gamepad.current;
                    if (pad == null) usingGamepad = false;
                    else if (GamepadTouched(pad)) usingGamepad = true;
                    else if (KeyboardOrMouseTouched()) usingGamepad = false;
                }
                return usingGamepad;
            }
        }

        static bool GamepadTouched(Gamepad pad)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.2f || pad.rightStick.ReadValue().sqrMagnitude > 0.2f) return true;
            foreach (var control in pad.allControls)
                if (control is ButtonControl b && b.wasPressedThisFrame) return true;
            return false;
        }

        static bool KeyboardOrMouseTouched()
        {
            var mouse = Mouse.current;
            if (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 9f || mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
            return Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
        }

        static bool PlayStation => Gamepad.current is DualShockGamepad; // DualSense counts too

        // What to show for an action, for whichever device is in use
        public static string PromptFor(Prompt prompt)
        {
            if (!UsingGamepad)
            {
                return prompt switch
                {
                    Prompt.Jump => "Space",
                    Prompt.Dig => "LMB",
                    Prompt.Sabotage => "Q/E/R",
                    Prompt.GhostStep => "G",
                    Prompt.Earthquake => "Q",
                    Prompt.BlindToss => "E",
                    Prompt.IcePatch => "R",
                    Prompt.ToggleView => "V",
                    Prompt.Scoreboard => "Tab",
                    Prompt.Pause => "Esc",
                    Prompt.Confirm => "Click",
                    Prompt.Back => "Esc",
                    Prompt.Navigate => "Mouse",
                    Prompt.Meow => "M",
                    Prompt.SpectateNext => "F",
                    Prompt.GhostDown => "C",
                    _ => "?",
                };
            }
            bool ps = PlayStation;
            return prompt switch
            {
                Prompt.Jump or Prompt.Confirm => ps ? "Cross" : "A",
                Prompt.Back => ps ? "Circle" : "B",
                Prompt.Dig => ps ? "R2" : "RT",
                Prompt.Sabotage or Prompt.Earthquake or Prompt.BlindToss or Prompt.IcePatch => ps ? "L2" : "LT",
                Prompt.GhostStep => ps ? "L1" : "LB",
                Prompt.ToggleView => ps ? "R3" : "RS",
                Prompt.Scoreboard => ps ? "Share" : "View",
                Prompt.Pause => ps ? "Options" : "Menu",
                Prompt.Navigate => "D-pad",
                Prompt.Meow => ps ? "Triangle" : "Y",
                Prompt.SpectateNext => ps ? "R1" : "RB",
                Prompt.GhostDown => ps ? "L1" : "LB",
                _ => "?",
            };
        }
    }
}
