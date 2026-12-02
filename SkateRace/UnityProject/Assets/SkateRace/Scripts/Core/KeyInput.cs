using UnityEngine;
#if SKATE_INPUTSYS && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SkateRace
{
    /// <summary>
    /// Keyboard helper used only for desk testing (editor / PC). Works whether the project uses
    /// the old Input Manager or the new Input System.
    /// </summary>
    public static class KeyInput
    {
        public static bool Held(KeyCode k)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(k);
#elif SKATE_INPUTSYS && ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return false;
            var key = Map(k); return key != Key.None && kb[key].isPressed;
#else
            return false;
#endif
        }

        public static bool Down(KeyCode k)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(k);
#elif SKATE_INPUTSYS && ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return false;
            var key = Map(k); return key != Key.None && kb[key].wasPressedThisFrame;
#else
            return false;
#endif
        }

#if SKATE_INPUTSYS && ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        static Key Map(KeyCode k)
        {
            if (k >= KeyCode.A && k <= KeyCode.Z) return Key.A + (k - KeyCode.A);
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) return k == KeyCode.Alpha0 ? Key.Digit0 : Key.Digit1 + (k - KeyCode.Alpha1);
            switch (k)
            {
                case KeyCode.Space: return Key.Space;
                case KeyCode.Escape: return Key.Escape;
                case KeyCode.Tab: return Key.Tab;
                case KeyCode.Return: return Key.Enter;
                case KeyCode.LeftShift: return Key.LeftShift;
                case KeyCode.UpArrow: return Key.UpArrow;
                case KeyCode.DownArrow: return Key.DownArrow;
                case KeyCode.LeftArrow: return Key.LeftArrow;
                case KeyCode.RightArrow: return Key.RightArrow;
                default: return Key.None;
            }
        }
#endif
    }
}
