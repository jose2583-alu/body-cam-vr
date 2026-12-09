using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Ajustes de rendimiento para Meta Quest 2.
/// VA EN: un GameObject vacío llamado "_Bootstrap" (uno por escena).
/// </summary>
public class QuestPerformanceSetup : MonoBehaviour
{
    [Tooltip("Frecuencia objetivo del casco. Quest 2 soporta 72, 90 y 120 Hz; 72 es el objetivo de este prototipo.")]
    public float refreshRate = 72f;

    [Range(0f, 1f)]
    [Tooltip("Fixed Foveated Rendering: 0 = apagado, 1 = máximo. Requiere el feature de foveación activo en OpenXR.")]
    public float foveationLevel = 1f;

    [Tooltip("No dibuja los píxeles que las lentes no muestran (Occlusion Mesh).")]
    public bool useOcclusionMesh = true;

    IEnumerator Start()
    {
        Application.targetFrameRate = Mathf.RoundToInt(refreshRate);
        QualitySettings.vSyncCount = 0;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;

        var displays = new List<XRDisplaySubsystem>();
        for (int i = 0; i < 180; i++)
        {
            displays.Clear();
            SubsystemManager.GetSubsystems(displays);

            if (displays.Count > 0 && displays[0].running)
            {
                XRSettings.useOcclusionMesh = useOcclusionMesh;
                yield break;
            }
            yield return null;
        }

        Debug.LogWarning("[QuestPerformanceSetup] No se encontró un XRDisplaySubsystem activo (¿estás en el editor sin casco?).");
    }
}