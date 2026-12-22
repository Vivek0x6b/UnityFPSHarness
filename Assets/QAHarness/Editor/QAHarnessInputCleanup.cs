using System.Linq;
using UnityEditor;
using UnityEngine.InputSystem;

namespace QAHarness.EditorTools
{
    // During a session the real mouse and keyboard are off. If scripts reload in the middle of a run,
    // the session can't turn them back on by itself, so this does it when Play mode is over.
    [InitializeOnLoad]
    public static class QAHarnessInputCleanup
    {
        static QAHarnessInputCleanup()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.delayCall += Restore;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode) Restore();
        }

        static void Restore()
        {
            if (EditorApplication.isPlaying) return;
            foreach (var device in InputSystem.devices.ToArray())
            {
                if (device.name.StartsWith("QAHarness")) InputSystem.RemoveDevice(device);
                else if (!device.enabled && (device is Mouse || device is Keyboard)) InputSystem.EnableDevice(device);
            }
        }
    }
}
