using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Drop-in replacement for the legacy UnityEngine.Input calls used by this project,
/// backed by the new Input System (Project Settings > Player > Active Input Handling = Input System Package).
/// Keeps the existing KeyCode fields in the inspector working.
/// </summary>
public static class GameInput
{
    // Legacy "Mouse X"/"Mouse Y" axes scale raw pixel delta by 0.1.
    const float MouseAxisScale = 0.1f;

    static readonly Dictionary<KeyCode, Key> keyCache = new Dictionary<KeyCode, Key>();

    static KeyControl GetKeyControl(KeyCode keyCode)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || keyCode == KeyCode.None) return null;

        if (!keyCache.TryGetValue(keyCode, out Key key))
        {
            key = ConvertKeyCode(keyCode);
            keyCache[keyCode] = key;
        }
        return key == Key.None ? null : kb[key];
    }

    static Key ConvertKeyCode(KeyCode keyCode)
    {
        // Input System order is Digit1..Digit9, then Digit0 (not Digit0 first).
        if (keyCode == KeyCode.Alpha0) return Key.Digit0;
        if (keyCode >= KeyCode.Alpha1 && keyCode <= KeyCode.Alpha9)
            return Key.Digit1 + (keyCode - KeyCode.Alpha1);
        if (keyCode >= KeyCode.Keypad0 && keyCode <= KeyCode.Keypad9)
            return Key.Numpad0 + (keyCode - KeyCode.Keypad0);

        switch (keyCode)
        {
            case KeyCode.Return: return Key.Enter;
            case KeyCode.KeypadEnter: return Key.NumpadEnter;
            case KeyCode.LeftControl: return Key.LeftCtrl;
            case KeyCode.RightControl: return Key.RightCtrl;
            case KeyCode.LeftAlt: return Key.LeftAlt;
            case KeyCode.RightAlt: return Key.RightAlt;
            case KeyCode.LeftCommand: return Key.LeftMeta;
            case KeyCode.RightCommand: return Key.RightMeta;
            case KeyCode.BackQuote: return Key.Backquote;
        }

        if (Enum.TryParse(keyCode.ToString(), out Key parsed)) return parsed;

        Debug.LogWarning($"GameInput: no Input System key for KeyCode.{keyCode}");
        return Key.None;
    }

    static ButtonControl GetMouseButtonControl(int button)
    {
        Mouse m = Mouse.current;
        if (m == null) return null;
        switch (button)
        {
            case 0: return m.leftButton;
            case 1: return m.rightButton;
            case 2: return m.middleButton;
            case 3: return m.backButton;
            case 4: return m.forwardButton;
            default: return null;
        }
    }

    static bool IsMouseKeyCode(KeyCode k) => k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6;

    public static bool GetKey(KeyCode k)
    {
        if (IsMouseKeyCode(k)) return GetMouseButton(k - KeyCode.Mouse0);
        KeyControl c = GetKeyControl(k);
        return c != null && c.isPressed;
    }

    public static bool GetKeyDown(KeyCode k)
    {
        if (IsMouseKeyCode(k)) return GetMouseButtonDown(k - KeyCode.Mouse0);
        KeyControl c = GetKeyControl(k);
        return c != null && c.wasPressedThisFrame;
    }

    public static bool GetKeyUp(KeyCode k)
    {
        if (IsMouseKeyCode(k)) return GetMouseButtonUp(k - KeyCode.Mouse0);
        KeyControl c = GetKeyControl(k);
        return c != null && c.wasReleasedThisFrame;
    }

    public static bool GetMouseButton(int button)
    {
        ButtonControl c = GetMouseButtonControl(button);
        return c != null && c.isPressed;
    }

    public static bool GetMouseButtonDown(int button)
    {
        ButtonControl c = GetMouseButtonControl(button);
        return c != null && c.wasPressedThisFrame;
    }

    public static bool GetMouseButtonUp(int button)
    {
        ButtonControl c = GetMouseButtonControl(button);
        return c != null && c.wasReleasedThisFrame;
    }

    public static float GetAxisRaw(string axisName)
    {
        Keyboard kb = Keyboard.current;
        Gamepad gp = Gamepad.current;
        float value = 0f;

        switch (axisName)
        {
            case "Horizontal":
                if (kb != null)
                {
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) value += 1f;
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) value -= 1f;
                }
                if (value == 0f && gp != null) value = gp.leftStick.x.ReadValue();
                return value;

            case "Vertical":
                if (kb != null)
                {
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) value += 1f;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) value -= 1f;
                }
                if (value == 0f && gp != null) value = gp.leftStick.y.ReadValue();
                return value;

            case "Mouse X":
                if (Mouse.current != null) value = Mouse.current.delta.x.ReadValue() * MouseAxisScale;
                if (gp != null) value += gp.rightStick.x.ReadValue() * Time.deltaTime * 100f * MouseAxisScale;
                return value;

            case "Mouse Y":
                if (Mouse.current != null) value = Mouse.current.delta.y.ReadValue() * MouseAxisScale;
                if (gp != null) value += gp.rightStick.y.ReadValue() * Time.deltaTime * 100f * MouseAxisScale;
                return value;

            case "Mouse ScrollWheel":
                return Mouse.current != null ? Mouse.current.scroll.y.ReadValue() / 120f : 0f;
        }

        Debug.LogWarning($"GameInput: unknown axis '{axisName}'");
        return 0f;
    }

    public static float GetAxis(string axisName) => GetAxisRaw(axisName);
}
