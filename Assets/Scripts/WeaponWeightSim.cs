using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Simula peso e inercia del arma y un resorte de retroceso.
///
/// CÓMO FUNCIONA: la raíz del arma (con el XR Grab Interactable) sigue a la mano al instante, sin
/// latencia. Este script mueve solo la malla visual ("Model", hijo de la raíz) con retraso:
/// cuando la mano se mueve o gira, la malla "se queda atrás" y vuelve a su pose con un
/// suavizado exponencial. El Muzzle y la linterna son hijos de "Model", así que el disparo y la luz
/// salen por donde visualmente apunta el arma.
///
/// VA EN: "Rifle" (la raíz, la misma que tiene el XR Grab Interactable y el Rigidbody).
/// REQUIERE: que la escala de la raíz sea 1,1,1.
/// </summary>
[RequireComponent(typeof(XRGrabInteractable))]
public class WeaponWeightSim : MonoBehaviour
{
    [Header("Referencias")]
    [Tooltip("Hijo con la malla visual, el Muzzle, el fogonazo y la linterna.")]
    public Transform model;

    [Header("Peso / inercia (segundos de retraso: más alto = más pesado)")]
    [Range(0f, 0.3f)] public float positionLag = 0.05f;
    [Range(0f, 0.5f)] public float rotationLagOneHand = 0.14f;
    [Tooltip("Con dos manos el arma responde más rápido y estable.")]
    [Range(0.1f, 1f)] public float twoHandLagMultiplier = 0.45f;
    [Tooltip("Máximo desfase angular (grados) entre la mano y la malla.")]
    public float maxAngleLag = 25f;
    [Tooltip("Máximo desfase de posición (metros) entre la mano y la malla.")]
    public float maxPositionLag = 0.08f;

    [Header("Retroceso (resorte amortiguado)")]
    public float recoilStiffness = 90f;
    public float recoilDamping = 14f;
    [Tooltip("Multiplicador del retroceso cuando el arma está agarrada con dos manos.")]
    [Range(0.1f, 1f)] public float twoHandRecoilMultiplier = 0.6f;

    public bool IsHeld => _grab != null && _grab.isSelected;
    public bool IsTwoHanded => _grab != null && _grab.interactorsSelecting.Count >= 2;

    XRGrabInteractable _grab;
    Vector3 _restPos;
    Quaternion _restRot;

    // Pose local de la malla debida solo a la inercia
    Vector3 _lagPos;
    Quaternion _lagRot;

    // Pose de la raíz en la última actualización
    Vector3 _prevRootPos;
    Quaternion _prevRootRot;

    // Resorte de retroceso (posición local en metros, rotación en grados Euler)
    Vector3 _recoilPos, _recoilVel, _recoilRot, _recoilRotVel;

    int _lastFrame = -1;

    void Awake()
    {
        _grab = GetComponent<XRGrabInteractable>();

        if (model == null)
        {
            Debug.LogError("[WeaponWeightSim] Asigna el campo 'Model' (hijo con la malla visual).", this);
            enabled = false;
            return;
        }

        _restPos = model.localPosition;
        _restRot = model.localRotation;
        ResetState();
    }

    void OnEnable()
    {
        _grab.selectEntered.AddListener(OnGrab);
    }

    void OnDisable()
    {
        _grab.selectEntered.RemoveListener(OnGrab);
    }

    void Start()
    {
        // Después de que el XR Interaction Manager haya movido la raíz en onBeforeRender,
        // así la inercia se calcula con la pose final del frame y no hay temblor.
        Application.onBeforeRender += OnBeforeRender;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= OnBeforeRender;
    }

    void OnGrab(SelectEnterEventArgs args)
    {
        // Solo reinicia con la primera mano; la segunda mano no debe "teletransportar" la malla.
        if (_grab.interactorsSelecting.Count <= 1) ResetState();
    }

    void ResetState()
    {
        _lagPos = _restPos;
        _lagRot = _restRot;
        _prevRootPos = transform.position;
        _prevRootRot = transform.rotation;
        _recoilPos = _recoilVel = _recoilRot = _recoilRotVel = Vector3.zero;

        if (model != null)
        {
            model.localPosition = _restPos;
            model.localRotation = _restRot;
        }
    }

    /// <summary>
    /// Aplica un impulso de retroceso. Valores en "velocidad": con los ajustes por defecto del resorte
    /// el desplazamiento máximo es aprox. 0.047 x el valor (0.9 m/s da ~4 cm; 160 °/s da ~7.5°).
    /// Pitch hacia arriba = X negativo.
    /// </summary>
    public void AddRecoil(Vector3 kickVelocityLocal, Vector3 kickRotVelocityEuler)
    {
        float m = IsTwoHanded ? twoHandRecoilMultiplier : 1f;
        _recoilVel += kickVelocityLocal * m;
        _recoilRotVel += kickRotVelocityEuler * m;
    }

    void OnBeforeRender()
    {
        if (!isActiveAndEnabled || model == null) return;
        if (_lastFrame == Time.frameCount) return;   // una sola actualización por frame
        _lastFrame = Time.frameCount;

        float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.0001f, 0.05f);

        Vector3 rootPos = transform.position;
        Quaternion rootRot = transform.rotation;
        Quaternion invRoot = Quaternion.Inverse(rootRot);

        // 1) Inercia: la malla conserva su pose en el MUNDO mientras la raíz se mueve.
        Vector3 worldPrev = _prevRootPos + _prevRootRot * _lagPos;
        _lagPos = invRoot * (worldPrev - rootPos);
        _lagRot = Quaternion.Normalize(invRoot * _prevRootRot * _lagRot);
        _prevRootPos = rootPos;
        _prevRootRot = rootRot;

        // 2) Retorno exponencial hacia la pose de reposo: cuanto más lag, más pesada se siente.
        float hands = IsTwoHanded ? twoHandLagMultiplier : 1f;
        float kPos = Smooth(positionLag * hands, dt);
        float kRot = Smooth(rotationLagOneHand * hands, dt);
        _lagPos = Vector3.Lerp(_lagPos, _restPos, kPos);
        _lagRot = Quaternion.Slerp(_lagRot, _restRot, kRot);

        // 3) Límites para que la malla nunca se despegue de la mano.
        float ang = Quaternion.Angle(_lagRot, _restRot);
        if (ang > maxAngleLag)
            _lagRot = Quaternion.Slerp(_restRot, _lagRot, maxAngleLag / ang);

        Vector3 off = _lagPos - _restPos;
        if (off.sqrMagnitude > maxPositionLag * maxPositionLag)
            _lagPos = _restPos + off.normalized * maxPositionLag;

        // 4) Resorte amortiguado del retroceso (Euler semi-implícito).
        _recoilVel += (-recoilStiffness * _recoilPos - recoilDamping * _recoilVel) * dt;
        _recoilPos += _recoilVel * dt;
        _recoilRotVel += (-recoilStiffness * _recoilRot - recoilDamping * _recoilRotVel) * dt;
        _recoilRot += _recoilRotVel * dt;

        // 5) Pose final de la malla = inercia + retroceso.
        model.localPosition = _lagPos + _recoilPos;
        model.localRotation = _lagRot * Quaternion.Euler(_recoilRot);
    }

    static float Smooth(float lag, float dt)
    {
        return lag <= 0.0001f ? 1f : 1f - Mathf.Exp(-dt / lag);
    }
}
