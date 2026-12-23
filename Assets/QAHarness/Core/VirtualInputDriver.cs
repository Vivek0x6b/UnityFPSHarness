using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace QAHarness
{
    // Adds a virtual keyboard and mouse to the Input System and "presses" them.
    // The game cannot tell the difference from a real player, so no game code changes are needed.
    public class VirtualInputDriver : IDisposable
    {
        readonly Keyboard keyboard;
        readonly Mouse mouse;
        readonly List<Key> keys = new List<Key>();
        readonly List<InputDevice> disabledDevices = new List<InputDevice>();

        // True if Unity accepted the virtual key press. Used by the input self-test.
        public bool ForwardKeyIsDown => keyboard != null && keyboard.wKey.isPressed;

        // Some games hold Shift to sprint, others press it once to switch sprint on or off.
        readonly bool sprintIsToggle;
        readonly Key crouchKey;
        bool sprinting;
        bool sprintKeyDown;

        readonly bool oldRunInBackground;
        readonly InputSettings.BackgroundBehavior oldBackground;
#if UNITY_EDITOR
        readonly InputSettings.EditorInputBehaviorInPlayMode oldEditorBehavior;
#endif

        public VirtualInputDriver(bool sprintIsToggle, Key crouchKey)
        {
            this.crouchKey = crouchKey;
            this.sprintIsToggle = sprintIsToggle;

            // By default Unity drops input when the Game view is not focused. Turn that off during a session.
            oldRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
            oldBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            oldEditorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif

            // Turn off the real mouse and keyboard so the tester can't disturb the session.
            foreach (var device in InputSystem.devices)
                if (device.enabled && (device is Mouse || device is Keyboard)) disabledDevices.Add(device);
            foreach (var device in disabledDevices) InputSystem.DisableDevice(device);

            keyboard = InputSystem.AddDevice<Keyboard>("QAHarness Keyboard");
            mouse = InputSystem.AddDevice<Mouse>("QAHarness Mouse");
        }

        public void Apply(AgentAction a)
        {
            keys.Clear();
            if (a.Move.y > 0.3f) keys.Add(Key.W);
            if (a.Move.y < -0.3f) keys.Add(Key.S);
            if (a.Move.x > 0.3f) keys.Add(Key.D);
            if (a.Move.x < -0.3f) keys.Add(Key.A);
            if (a.Jump) keys.Add(Key.Space);
            if (a.Reload) keys.Add(Key.R);
            if (a.Crouch) keys.Add(crouchKey);
            if (WantsSprintKey(a.Sprint)) keys.Add(Key.LeftShift);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys.ToArray()));

            var mouseState = new MouseState { delta = a.Look };
            if (a.Fire) mouseState = mouseState.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, mouseState);
        }

        bool WantsSprintKey(bool sprint)
        {
            if (!sprintIsToggle) return sprint;
            if (sprintKeyDown) return sprintKeyDown = false;   // let go before the next press counts
            if (sprint == sprinting) return false;
            sprinting = sprint;
            return sprintKeyDown = true;
        }

        public void Release()
        {
            sprintKeyDown = false;
            if (keyboard != null && keyboard.added) InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (mouse != null && mouse.added) InputSystem.QueueStateEvent(mouse, new MouseState());
        }

        public void Dispose()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);

            foreach (var device in disabledDevices)
            {
                if (!device.added) continue;
                InputSystem.EnableDevice(device);
                device.MakeCurrent();
            }
            disabledDevices.Clear();

            Application.runInBackground = oldRunInBackground;
            InputSystem.settings.backgroundBehavior = oldBackground;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorBehavior;
#endif
        }
    }
}
