using UnityEngine;

namespace QAHarness
{
    // Planted bug: uses an object that does not exist, like a real script mistake.
    public class PlantedScriptError : MonoBehaviour
    {
        Transform missing;

        void Update()
        {
            Destroy(gameObject);
            missing.position = Vector3.zero;   // throws on purpose
        }
    }
}
