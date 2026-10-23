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
            var source = Resources.Load<InputActionAsset>(AssetName);
            if (source == null)
            {
                Debug.LogError($"[Friendslop] Resources/{AssetName}.inputactions is missing; no input will work");
                asset = ScriptableObject.CreateInstance<InputActionAsset>();
                return;
            }
            // A private copy: rebinding and the extra actions never touch the asset on disk
            asset = Object.Instantiate(source);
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

            // Added in code rather than in the action asset (keyboard + gamepad bindings), into
            // the copy, so they rebind and save like everything else
            var extra = asset.AddActionMap("Extra");
            meow = Extra(extra, "Meow", "<Keyboard>/t", "<Gamepad>/buttonNorth"); // T: right by WASD
            spectateNext = Extra(extra, "SpectateNext", "<Keyboard>/f", "<Gamepad>/rightShoulder");
            ghostDown = Extra(extra, "GhostDown", "<Keyboard>/c", "<Gamepad>/leftShoulder");

            // Keys the player rebound last time (Settings > Keybinds)
            string saved = PlayerPrefs.GetString(OverridesKey, "");
            if (!string.IsNullOrEmpty(saved))
            {
                try { asset.LoadBindingOverridesFromJson(saved); }
                catch (System.Exception e) { Debug.LogWarning($"[Friendslop] Ignoring saved keybinds: {e.Message}"); }
            }
            BuildRebindables();
            asset.Enable();
        }

        static InputAction meow, spectateNext, ghostDown;

        static InputAction Extra(InputActionMap map, string name, string keyboard, string gamepad)
        {
            var action = map.AddAction(name, InputActionType.Button);
            action.AddBinding(keyboard, groups: KeyboardGroup);
            action.AddBinding(gamepad, groups: GamepadGroup);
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
        public static bool MeowPressed => Pressed(meow);              // T / Y (Triangle); hold for a yowl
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

        // Menu input is ignored while a rebind waits for its key (and the frame after), so the key
        // you're binding (Esc, B, A...) doesn't also close or click a menu
        public static bool PausePressed => !MenusBlocked && Pressed(pause);     // Esc / Start
        public static bool SubmitPressed => !MenusBlocked && Pressed(submit);   // A / Cross
        public static bool CancelPressed => !MenusBlocked && Pressed(cancel);   // B / Circle
        public static Vector2 Navigate => MenusBlocked ? Vector2.zero : Read(navigate); // D-pad / left stick

        // ===================== Rebinding (Settings > Keybinds) =====================

        const string OverridesKey = "Friendslop.Keybinds";
        public const string KeyboardGroup = "Keyboard&Mouse", GamepadGroup = "Gamepad";

        // One row on the keybinds screen: an action and which of its bindings each column edits.
        // An index of -1 means that column can't be rebound and shows `fixedKey` / `fixedPad`.
        public class Rebindable
        {
            public string label;
            public InputAction action;
            public int keyIndex = -1, padIndex = -1;
            public string fixedKey, fixedPad;
        }

        static readonly System.Collections.Generic.List<Rebindable> rebindables = new();
        public static System.Collections.Generic.IReadOnlyList<Rebindable> Rebindables { get { Ensure(); return rebindables; } }

        static InputActionRebindingExtensions.RebindingOperation rebinding;
        static int rebindEndedFrame = -10;
        public static bool IsRebinding => rebinding != null;
        static bool MenusBlocked => rebinding != null || Time.frameCount - rebindEndedFrame <= 1;

        static void BuildRebindables()
        {
            rebindables.Clear();
            // Movement: the four WASD keys (the stick stays the stick)
            int wasd = -1;
            for (int b = 0; move != null && b < move.bindings.Count; b++)
                if (move.bindings[b].isComposite && move.bindings[b].name == "WASD") { wasd = b; break; }
            string[] parts = { "up", "down", "left", "right" };
            string[] names = { "Move forward", "Move back", "Move left", "Move right" };
            for (int i = 0; i < parts.Length && wasd >= 0; i++)
            {
                int index = -1;
                for (int b = wasd + 1; b < move.bindings.Count && move.bindings[b].isPartOfComposite; b++)
                    if (move.bindings[b].name == parts[i]) index = b;
                rebindables.Add(new Rebindable { label = names[i], action = move, keyIndex = index, fixedPad = "Left stick" });
            }
            Add("Jump / ghost up", jump);
            Add("Dig / swing / boo", dig);
            Add("Earthquake", earthquake, fixedPad: "Sabotage");
            Add("Blind Toss", blindToss, fixedPad: "Sabotage");
            Add("Ice Patch", icePatch, fixedPad: "Sabotage");
            Add("Sabotage (controller)", sabotage, fixedKey: "Each one's key");
            Add("Ghost Step", ghostStep);
            Add("Toggle view", toggleView);
            Add("Scoreboard", scoreboard);
            Add("Meow", meow);
            Add("Watch next cat", spectateNext);
            Add("Ghost down", ghostDown);
        }

        static void Add(string label, InputAction action, string fixedKey = null, string fixedPad = null)
        {
            if (action == null) return;
            rebindables.Add(new Rebindable
            {
                label = label, action = action,
                keyIndex = BindingIndex(action, KeyboardGroup), padIndex = BindingIndex(action, GamepadGroup),
                fixedKey = fixedKey, fixedPad = fixedPad,
            });
        }

        // The action's first plain (non-composite) binding in that control scheme, or -1
        static int BindingIndex(InputAction action, string group)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite || b.groups == null) continue;
                if (b.groups.Contains(group)) return i;
            }
            return -1;
        }

        // What a row's column shows: the bound key or button, in our short names
        public static string BindingLabel(Rebindable r, bool gamepad)
        {
            int index = gamepad ? r.padIndex : r.keyIndex;
            if (index < 0) return (gamepad ? r.fixedPad : r.fixedKey) ?? "-";
            string path = r.action.bindings[index].effectivePath;
            return gamepad ? PadName(path, PlayStation) : KeyName(path);
        }

        // Waits for the next key (keyboard / mouse column) or button (controller column), then
        // binds it. Taking a key another row already uses swaps the two. Esc / Start cancels.
        public static void StartRebind(Rebindable r, bool gamepad)
        {
            Ensure();
            int index = gamepad ? r.padIndex : r.keyIndex;
            if (index < 0 || rebinding != null) return;
            string oldPath = r.action.bindings[index].effectivePath;
            r.action.Disable();
            var op = r.action.PerformInteractiveRebinding(index).OnMatchWaitForAnother(0.1f);
            if (gamepad)
                op.WithControlsHavingToMatchPath("<Gamepad>").WithCancelingThrough("<Gamepad>/start")
                  .WithControlsExcluding("<Gamepad>/leftStick").WithControlsExcluding("<Gamepad>/rightStick");
            else
                op.WithControlsHavingToMatchPath("<Keyboard>").WithControlsHavingToMatchPath("<Mouse>").WithCancelingThrough("<Keyboard>/escape")
                  .WithControlsExcluding("<Mouse>/position").WithControlsExcluding("<Mouse>/delta").WithControlsExcluding("<Mouse>/scroll");
            op.OnComplete(o => EndRebind(r, index, gamepad, oldPath, done: true))
              .OnCancel(o => EndRebind(r, index, gamepad, oldPath, done: false));
            rebinding = op;
            op.Start();
        }

        static void EndRebind(Rebindable r, int index, bool gamepad, string oldPath, bool done)
        {
            rebinding?.Dispose();
            rebinding = null;
            rebindEndedFrame = Time.frameCount;
            r.action.Enable();
            if (!done) return;

            string newPath = r.action.bindings[index].effectivePath;
            foreach (var other in rebindables)
            {
                int oi = gamepad ? other.padIndex : other.keyIndex;
                if (oi < 0 || (other.action == r.action && oi == index)) continue;
                if (other.action.bindings[oi].effectivePath == newPath) other.action.ApplyBindingOverride(oi, oldPath);
            }
            SaveBindings();
        }

        public static void ResetBindings()
        {
            Ensure();
            asset.RemoveAllBindingOverrides();
            SaveBindings();
        }

        static void SaveBindings()
        {
            PlayerPrefs.SetString(OverridesKey, asset.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }

        // The prompt for an action: its current binding for whichever device is in use
        static string Shown(InputAction action, bool gamepad)
        {
            Ensure();
            if (action == null) return "?";
            int index = BindingIndex(action, gamepad ? GamepadGroup : KeyboardGroup);
            if (index < 0) return "?";
            string path = action.bindings[index].effectivePath;
            // Cached: the HUD asks for these every frame, and turning a binding path into a key name
            // (InputControlPath.ToHumanReadableString) allocated ~2 MB of garbage a frame. Keyed by
            // the path, so a rebind or a different controller simply looks up a new entry.
            bool ps = gamepad && PlayStation;
            if (shownCache.TryGetValue((path, gamepad, ps), out string name)) return name;
            name = gamepad ? PadName(path, ps) : KeyName(path);
            shownCache[(path, gamepad, ps)] = name;
            return name;
        }

        static readonly System.Collections.Generic.Dictionary<(string, bool, bool), string> shownCache = new();

        static string KeyName(string path)
        {
            switch (path)
            {
                case "<Mouse>/leftButton": return "LMB";
                case "<Mouse>/rightButton": return "RMB";
                case "<Mouse>/middleButton": return "MMB";
                case "<Mouse>/forwardButton": return "Mouse 5";
                case "<Mouse>/backButton": return "Mouse 4";
            }
            string text = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            return string.IsNullOrEmpty(text) ? "?" : text.Length == 1 ? text.ToUpperInvariant() : text;
        }

        static string PadName(string path, bool ps)
        {
            string control = path.StartsWith("<Gamepad>/") ? path.Substring("<Gamepad>/".Length) : path;
            return control switch
            {
                "buttonSouth" => ps ? "Cross" : "A",
                "buttonEast" => ps ? "Circle" : "B",
                "buttonWest" => ps ? "Square" : "X",
                "buttonNorth" => ps ? "Triangle" : "Y",
                "leftShoulder" => ps ? "L1" : "LB",
                "rightShoulder" => ps ? "R1" : "RB",
                "leftTrigger" => ps ? "L2" : "LT",
                "rightTrigger" => ps ? "R2" : "RT",
                "leftStickPress" => ps ? "L3" : "LS",
                "rightStickPress" => ps ? "R3" : "RS",
                "start" => ps ? "Options" : "Menu",
                "select" => ps ? "Share" : "View",
                "dpad/up" => "D-pad Up",
                "dpad/down" => "D-pad Down",
                "dpad/left" => "D-pad Left",
                "dpad/right" => "D-pad Right",
                _ => InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice),
            };
        }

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

        // What to show for an action, for whichever device is in use. Gameplay prompts read the
        // current bindings, so they follow whatever the player rebound; menu prompts are fixed.
        public static string PromptFor(Prompt prompt)
        {
            bool pad = UsingGamepad, ps = PlayStation;
            return prompt switch
            {
                Prompt.Jump => Shown(jump, pad),
                Prompt.Dig => Shown(dig, pad),
                Prompt.Sabotage => pad ? Shown(sabotage, true) : $"{Shown(earthquake, false)}/{Shown(blindToss, false)}/{Shown(icePatch, false)}",
                Prompt.Earthquake => Shown(pad ? sabotage : earthquake, pad),
                Prompt.BlindToss => Shown(pad ? sabotage : blindToss, pad),
                Prompt.IcePatch => Shown(pad ? sabotage : icePatch, pad),
                Prompt.GhostStep => Shown(ghostStep, pad),
                Prompt.ToggleView => Shown(toggleView, pad),
                Prompt.Scoreboard => Shown(scoreboard, pad),
                Prompt.Meow => Shown(meow, pad),
                Prompt.SpectateNext => Shown(spectateNext, pad),
                Prompt.GhostDown => Shown(ghostDown, pad),
                Prompt.Pause => pad ? (ps ? "Options" : "Menu") : "Esc",
                Prompt.Confirm => pad ? (ps ? "Cross" : "A") : "Click",
                Prompt.Back => pad ? (ps ? "Circle" : "B") : "Esc",
                Prompt.Navigate => pad ? "D-pad" : "Mouse",
                _ => "?",
            };
        }
    }
}
