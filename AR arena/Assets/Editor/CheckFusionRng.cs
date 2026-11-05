using UnityEditor;
using UnityEngine;
using Fusion;

namespace ARArena.Editor
{
    // Diagnostic menu item to check the Fusion RNG API at runtime.
    // Uses reflection to avoid compile-time breakage across Fusion versions.
    public static class CheckFusionRng
    {
        [MenuItem("Tools/Check Fusion RNG API")]
        public static void Verify()
        {
#if UNITY_EDITOR
            var runner = Object.FindAnyObjectByType<NetworkRunner>();
            if (runner == null)
            {
                Debug.LogWarning("[CheckFusionRng] No NetworkRunner in scene – enter Play Mode first.");
                return;
            }

            // Attempt to find Simulation via reflection (property name varies by Fusion version)
            var runnerType = runner.GetType();
            var simProp = runnerType.GetProperty("Simulation");
            if (simProp == null)
            {
                Debug.LogWarning("[CheckFusionRng] NetworkRunner.Simulation property not found in this Fusion version. " +
                                 "RNG is managed via [Networked] NetworkRNG field directly.");
                return;
            }

            var simulation = simProp.GetValue(runner);
            if (simulation == null)
            {
                Debug.LogWarning("[CheckFusionRng] Simulation is null – runner may not be running.");
                return;
            }

            var rngProp = simulation.GetType().GetProperty("Random") 
                       ?? simulation.GetType().GetProperty("RNG");
            if (rngProp != null)
            {
                Debug.Log($"[CheckFusionRng] RNG API found: Simulation.{rngProp.Name} (type={rngProp.PropertyType})");
            }
            else
            {
                Debug.LogWarning("[CheckFusionRng] No RNG property found on Simulation. Use [Networked] NetworkRNG instead.");
            }
#endif
        }
    }
}
