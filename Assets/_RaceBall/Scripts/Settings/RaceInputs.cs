using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RaceBall.StageTwo
{
    public static class RaceInputs
    {
        public enum Command { Forward, Back, Left, Right, Jump, Restart, Pause }
        public static readonly string[] Labels = { "MOVE FORWARD", "MOVE BACKWARD", "MOVE LEFT", "MOVE RIGHT", "JUMP", "RESTART RACE", "PAUSE" };
        private static readonly string[] Primary = { "w", "s", "a", "d", "space", "r", "escape" };
        private static readonly string[] Secondary = { "upArrow", "downArrow", "leftArrow", "rightArrow", "", "", "" };
        private static InputAction[] actions;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            if (actions != null) foreach (var action in actions) action.Dispose();
            actions = null;
        }

        private static void Initialize()
        {
            if (actions != null) return;
            actions = new InputAction[Primary.Length];
            for (int i = 0; i < actions.Length; i++)
            {
                var action = new InputAction(Labels[i], InputActionType.Button, Path(Primary[i]));
                if (Secondary[i].Length != 0) action.AddBinding(Path(Secondary[i]));
                if (i == (int)Command.Pause) action.AddBinding("<Keyboard>/escape");
                actions[i] = action;
            }
            Apply(RaceSave.Data.settings.keys);
        }

        private static string Path(string key) => "<Keyboard>/" + key;
        public static bool Held(Command command) { Initialize(); return actions[(int)command].IsPressed(); }
        public static bool Pressed(Command command) { Initialize(); return actions[(int)command].WasPressedThisFrame(); }
        public static string Key(string[] keys, int index) => string.IsNullOrEmpty(keys[index]) ? Path(Primary[index]) : keys[index];
        public static string Display(string[] keys, int index) => InputControlPath.ToHumanReadableString(Key(keys, index), InputControlPath.HumanReadableStringOptions.OmitDevice);

        public static void Apply(string[] keys)
        {
            if (actions == null) { Initialize(); return; }
            for (int i = 0; i < actions.Length; i++)
            {
                actions[i].Disable();
                actions[i].ApplyBindingOverride(0, Key(keys, i));
                actions[i].Enable();
            }
        }

        public static InputActionRebindingExtensions.RebindingOperation Rebind(int index, string[] keys, Action<string> completed)
        {
            // Capture a proposed binding on a short-lived action. Live controls only change on APPLY.
            var proposed = new InputAction(Labels[index], InputActionType.Button, Key(keys, index));
            return proposed.PerformInteractiveRebinding(0)
                .WithControlsHavingToMatchPath("<Keyboard>")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnCancel(operation => End(operation, null))
                .OnComplete(operation => End(operation, proposed.bindings[0].effectivePath))
                .Start();

            void End(InputActionRebindingExtensions.RebindingOperation operation, string newPath)
            {
                operation.Dispose();
                proposed.Dispose();
                completed(newPath);
            }
        }

        public static bool Conflicts(int index, string path, string[] draft)
        {
            if (string.Equals(path, "<Keyboard>/escape", StringComparison.OrdinalIgnoreCase))
                return index != (int)Command.Pause;
            for (int i = 0; i < Primary.Length; i++)
            {
                if (i == index) continue;
                if (string.Equals(Key(draft, i), path, StringComparison.OrdinalIgnoreCase)
                    || (Secondary[i].Length > 0 && string.Equals(Path(Secondary[i]), path, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            return false;
        }
    }
}
