using System;
using System.Collections.Generic;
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

        public VirtualInputDriver()
        {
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
            if (a.Sprint) keys.Add(Key.LeftShift);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys.ToArray()));

            var mouseState = new MouseState { delta = a.Look };
            if (a.Fire) mouseState = mouseState.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, mouseState);
        }

        public void Release()
        {
            if (keyboard != null && keyboard.added) InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            if (mouse != null && mouse.added) InputSystem.QueueStateEvent(mouse, new MouseState());
        }

        public void Dispose()
        {
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        }
    }
}
