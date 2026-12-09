using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;  // XRI 3.x. En XRI 2.x borra esta línea.

/// <summary>
/// Linterna táctica acoplada al arma. Se enciende/apaga con un botón del control mientras el arma está agarrada.
///
/// VA EN: "Rifle" (la raíz). El Spot Light ("FlashlightSpot") es hijo de "Model", unos 5 cm por delante del cañón.
///
/// Botón por defecto: botón primario (A / X) de cualquiera de las dos manos.
/// Para usar otro botón, asigna un Input Action Reference en 'Toggle Action'.
/// IMPORTANTE: pon "Cast Shadows = Off" en las mallas del arma, o el rifle proyectará su propia sombra.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class TacticalFlashlight : MonoBehaviour
{
    [Header("Referencias")]
    public Light spot;
    [Tooltip("Opcional: quad/malla emisiva en la lente que se enciende junto con la luz.")]
    public Renderer lensGlow;
    [Tooltip("Opcional. Si está vacío se usa el botón primario (A/X) de ambos controles.")]
    public InputActionReference toggleAction;

    [Header("Comportamiento")]
    public bool startOn = false;
    [Tooltip("Solo permite alternar la luz mientras el arma está agarrada.")]
    public bool onlyWhenHeld = true;
    public AudioSource audioSource;
    public AudioClip clickClip;

    [Header("Receta de la luz (se aplica al iniciar)")]
    public bool applyRecommendedSettings = true;
    public Color color = new Color(0.96f, 0.97f, 1f);
    public float intensity = 4f;
    public float range = 14f;
    public float spotAngle = 55f;
    public float innerSpotAngle = 25f;
    [Tooltip("Hard = sombras marcadas y más baratas. Pon None si pierdes frames.")]
    public LightShadows shadows = LightShadows.Hard;

    public bool IsOn { get; private set; }

    XRGrabInteractable _grab;
    InputAction _fallback;

    InputAction Action => toggleAction != null ? toggleAction.action : _fallback;

    void Awake()
    {
        _grab = GetComponent<XRGrabInteractable>();

        if (toggleAction == null)
        {
            _fallback = new InputAction("FlashlightToggle", InputActionType.Button);
            _fallback.AddBinding("<XRController>{RightHand}/{PrimaryButton}");
            _fallback.AddBinding("<XRController>{LeftHand}/{PrimaryButton}");
        }

        if (spot == null)
        {
            Debug.LogError("[TacticalFlashlight] Asigna el campo 'Spot' (Spot Light).", this);
            enabled = false;
            return;
        }

        if (applyRecommendedSettings) ApplyLightSettings();
        SetOn(startOn, false);
    }

    void OnEnable()
    {
        var a = Action;
        if (a == null) return;
        a.performed += OnTogglePerformed;
        a.Enable();
    }

    void OnDisable()
    {
        var a = Action;
        if (a == null) return;
        a.performed -= OnTogglePerformed;
        if (toggleAction == null) a.Disable();   // una referencia compartida no se desactiva desde aquí
    }

    void OnDestroy()
    {
        if (_fallback != null) _fallback.Dispose();
    }

    void OnTogglePerformed(InputAction.CallbackContext ctx)
    {
        if (onlyWhenHeld && !_grab.isSelected) return;
        Toggle();
    }

    public void Toggle()
    {
        SetOn(!IsOn, true);
    }

    public void SetOn(bool on, bool playSound)
    {
        IsOn = on;
        if (spot != null) spot.enabled = on;
        if (lensGlow != null) lensGlow.enabled = on;
        if (playSound && audioSource != null && clickClip != null) audioSource.PlayOneShot(clickClip);
    }

    void ApplyLightSettings()
    {
        spot.type = LightType.Spot;
        spot.color = color;
        spot.intensity = intensity;
        spot.range = range;
        spot.spotAngle = spotAngle;
        spot.innerSpotAngle = innerSpotAngle;
        spot.shadows = shadows;
        spot.shadowStrength = 1f;
        spot.shadowNearPlane = 0.1f;
        spot.renderMode = LightRenderMode.Auto;
        // El modo "Realtime" se elige en el Inspector (Light > Mode): esta luz se mueve con el arma y no se puede bakear.
    }
}
