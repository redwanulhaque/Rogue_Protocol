using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RogueProtocol.Core
{
    public enum ControlAction { Left, Right, Jump, Crouch, Block, Attack, Special }

    /// <summary>
    /// The fighting controls: a keyboard layout (a preset or the player's own keys, saved in PlayerPrefs)
    /// plus a gamepad, which always works alongside it. Fighters ask <see cref="Held"/> / <see cref="Pressed"/>
    /// instead of reading keys directly. Space is always an extra Jump unless the player gives it another action.
    /// Gamepad: left stick / d-pad move and crouch, South (A / Cross) jump, West (X / Square) attack,
    /// North (Y / Triangle) special, either shoulder or left trigger block.
    /// </summary>
    public static class ControlBindings
    {
        public static readonly ControlAction[] Actions =
            (ControlAction[])Enum.GetValues(typeof(ControlAction));

        public static readonly string[] PresetNames = { "WASD + J K L", "ARROWS + Z X C", "CUSTOM" };
        public const int CustomPreset = 2;

        private const string PresetKey = "controls.preset";
        private const string CustomKeyPrefix = "controls.custom.";

        // Per preset: primary key for each action (in ControlAction order) and an optional second key.
        private static readonly Key[][] PresetPrimary =
        {
            new[] { Key.A, Key.D, Key.W, Key.S, Key.J, Key.K, Key.L },
            new[] { Key.LeftArrow, Key.RightArrow, Key.UpArrow, Key.DownArrow, Key.Z, Key.X, Key.C },
        };
        private static readonly Key[][] PresetSecondary =
        {
            // The original layout also took the arrow keys for movement.
            new[] { Key.LeftArrow, Key.RightArrow, Key.UpArrow, Key.DownArrow, Key.None, Key.None, Key.None },
            new[] { Key.None, Key.None, Key.None, Key.None, Key.None, Key.None, Key.None },
        };

        private static int _preset;
        private static readonly Key[] Custom = new Key[7];

        /// <summary>Raised when the layout or a key changes (on-screen key hints redraw).</summary>
        public static event Action Changed;

        public static int Preset
        {
            get => _preset;
            set
            {
                _preset = Mathf.Clamp(value, 0, PresetNames.Length - 1);
                PlayerPrefs.SetInt(PresetKey, _preset);
                Changed?.Invoke();
            }
        }

        public static string PresetName => PresetNames[_preset];

        /// <summary>The main key for an action in the current layout.</summary>
        public static Key KeyFor(ControlAction action) =>
            _preset == CustomPreset ? Custom[(int)action] : PresetPrimary[_preset][(int)action];

        private static Key SecondKeyFor(ControlAction action) =>
            _preset == CustomPreset ? Key.None : PresetSecondary[_preset][(int)action];

        /// <summary>
        /// Give an action a new key. Switches to the Custom layout (starting from the current keys);
        /// an action that already had that key takes this action's old key instead, so nothing is left unbound.
        /// </summary>
        public static void Rebind(ControlAction action, Key key)
        {
            if (key == Key.None) return;
            if (_preset != CustomPreset)
            {
                foreach (var a in Actions) Custom[(int)a] = KeyFor(a);
                _preset = CustomPreset;
                PlayerPrefs.SetInt(PresetKey, _preset);
            }
            var old = Custom[(int)action];
            foreach (var a in Actions)
                if (a != action && Custom[(int)a] == key) Custom[(int)a] = old;
            Custom[(int)action] = key;
            SaveCustom();
            Changed?.Invoke();
        }

        /// <summary>Back to the default layout (also resets the Custom keys to it).</summary>
        public static void ResetToDefault()
        {
            for (int i = 0; i < Custom.Length; i++) Custom[i] = PresetPrimary[0][i];
            SaveCustom();
            Preset = 0;
        }

        // ---------------------------------------------------------------- queries

        public static bool Held(ControlAction action)
        {
            if (GamePause.IsPaused) return false;
            var kb = Keyboard.current;
            if (kb != null && (KeyHeld(kb, KeyFor(action)) || KeyHeld(kb, SecondKeyFor(action)) ||
                               (action == ControlAction.Jump && SpaceJumps && kb.spaceKey.isPressed)))
                return true;
            var pad = Gamepad.current;
            return pad != null && PadHeld(pad, action);
        }

        public static bool Pressed(ControlAction action)
        {
            if (GamePause.IsPaused) return false;
            var kb = Keyboard.current;
            if (kb != null && (KeyPressed(kb, KeyFor(action)) || KeyPressed(kb, SecondKeyFor(action)) ||
                               (action == ControlAction.Jump && SpaceJumps && kb.spaceKey.wasPressedThisFrame)))
                return true;
            var pad = Gamepad.current;
            return pad != null && PadPressed(pad, action);
        }

        /// <summary>Holding "up" for up-attacks: the Jump key(s), not Space; on a gamepad, d-pad or stick up.</summary>
        public static bool UpHeld()
        {
            if (GamePause.IsPaused) return false;
            var kb = Keyboard.current;
            if (kb != null && (KeyHeld(kb, KeyFor(ControlAction.Jump)) || KeyHeld(kb, SecondKeyFor(ControlAction.Jump))))
                return true;
            var pad = Gamepad.current;
            return pad != null && (pad.dpad.up.isPressed || pad.leftStick.ReadValue().y > 0.5f);
        }

        /// <summary>Any gamepad button this frame (to skip intros and the like).</summary>
        public static bool AnyPadButtonPressed()
        {
            var pad = Gamepad.current;
            if (pad == null) return false;
            return pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame ||
                   pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
                   pad.startButton.wasPressedThisFrame;
        }

        private static bool SpaceJumps
        {
            get
            {
                if (_preset != CustomPreset) return true;
                foreach (var k in Custom) if (k == Key.Space) return false;
                return true;
            }
        }

        private static bool KeyHeld(Keyboard kb, Key key) => key != Key.None && kb[key].isPressed;
        private static bool KeyPressed(Keyboard kb, Key key) => key != Key.None && kb[key].wasPressedThisFrame;

        private static bool PadHeld(Gamepad pad, ControlAction action)
        {
            var stick = pad.leftStick.ReadValue();
            switch (action)
            {
                case ControlAction.Left: return pad.dpad.left.isPressed || stick.x < -0.5f;
                case ControlAction.Right: return pad.dpad.right.isPressed || stick.x > 0.5f;
                case ControlAction.Jump: return pad.buttonSouth.isPressed;
                case ControlAction.Crouch: return pad.dpad.down.isPressed || stick.y < -0.6f;
                case ControlAction.Block:
                    return pad.leftShoulder.isPressed || pad.rightShoulder.isPressed || pad.leftTrigger.isPressed;
                case ControlAction.Attack: return pad.buttonWest.isPressed;
                case ControlAction.Special: return pad.buttonNorth.isPressed;
            }
            return false;
        }

        private static bool PadPressed(Gamepad pad, ControlAction action)
        {
            switch (action)
            {
                case ControlAction.Jump: return pad.buttonSouth.wasPressedThisFrame;
                case ControlAction.Block:
                    return pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame ||
                           pad.leftTrigger.wasPressedThisFrame;
                case ControlAction.Attack: return pad.buttonWest.wasPressedThisFrame;
                case ControlAction.Special: return pad.buttonNorth.wasPressedThisFrame;
                case ControlAction.Left: return pad.dpad.left.wasPressedThisFrame;
                case ControlAction.Right: return pad.dpad.right.wasPressedThisFrame;
                case ControlAction.Crouch: return pad.dpad.down.wasPressedThisFrame;
            }
            return false;
        }

        // ---------------------------------------------------------------- names

        public static string ActionName(ControlAction action)
        {
            switch (action)
            {
                case ControlAction.Left: return "MOVE LEFT";
                case ControlAction.Right: return "MOVE RIGHT";
                case ControlAction.Jump: return "JUMP / UP";
                case ControlAction.Crouch: return "CROUCH";
                case ControlAction.Block: return "BLOCK";
                case ControlAction.Attack: return "ATTACK";
                default: return "SPECIAL";
            }
        }

        /// <summary>Short label for a key, for menus and keycaps ("A", "SPACE", "LEFT", ...).</summary>
        public static string KeyName(Key key)
        {
            switch (key)
            {
                case Key.None: return "-";
                case Key.LeftArrow: return "LEFT";
                case Key.RightArrow: return "RIGHT";
                case Key.UpArrow: return "UP";
                case Key.DownArrow: return "DOWN";
                case Key.Space: return "SPACE";
                case Key.LeftShift: return "L.SHIFT";
                case Key.RightShift: return "R.SHIFT";
                case Key.LeftCtrl: return "L.CTRL";
                case Key.RightCtrl: return "R.CTRL";
                case Key.LeftAlt: return "L.ALT";
                case Key.RightAlt: return "R.ALT";
                case Key.Enter: return "ENTER";
            }
            if (key >= Key.Digit1 && key <= Key.Digit0) return key == Key.Digit0 ? "0" : ((int)(key - Key.Digit1) + 1).ToString();
            var kb = Keyboard.current;
            string name = kb != null ? kb[key].displayName : key.ToString();
            return string.IsNullOrEmpty(name) ? key.ToString().ToUpperInvariant() : name.ToUpperInvariant();
        }

        /// <summary>Keys that can't be bound: they run the menus and the pause.</summary>
        public static bool IsReserved(Key key) => key == Key.Escape || key == Key.Backspace || key == Key.P; // P: pause

        // ---------------------------------------------------------------- storage

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            _preset = Mathf.Clamp(PlayerPrefs.GetInt(PresetKey, 0), 0, PresetNames.Length - 1);
            for (int i = 0; i < Custom.Length; i++)
            {
                int saved = PlayerPrefs.GetInt(CustomKeyPrefix + Actions[i], (int)PresetPrimary[0][i]);
                Custom[i] = Enum.IsDefined(typeof(Key), saved) ? (Key)saved : PresetPrimary[0][i];
            }
        }

        private static void SaveCustom()
        {
            for (int i = 0; i < Custom.Length; i++) PlayerPrefs.SetInt(CustomKeyPrefix + Actions[i], (int)Custom[i]);
        }
    }
}
