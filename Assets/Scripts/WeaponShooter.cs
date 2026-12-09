using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(XRGrabInteractable))]
public class WeaponShooter : MonoBehaviour
{
    [Header("Referencias")]
    public Transform muzzle;
    [Tooltip("WeaponWeightSim del mismo arma (para aplicar retroceso y detectar dos manos).")]
    public WeaponWeightSim weight;
    [Tooltip("Quad/malla del fogonazo (desactivado de inicio).")]
    public GameObject flash;
    public ParticleSystem muzzleSmoke;
    public AudioSource audioSource;
    public AudioClip fireClip;
    [Tooltip("Prefab del impacto (partículas o decal). Opcional.")]
    public GameObject impactPrefab;

    [Header("Disparo")]
    public bool fullAuto = true;
    public float roundsPerMinute = 600f;
    public float range = 100f;
    public LayerMask hitMask = ~0;
    [Tooltip("Dispersión (grados) con dos manos.")]
    [Range(0f, 5f)] public float spreadDegrees = 0.4f;
    [Tooltip("Multiplicador de dispersión con una sola mano.")]
    public float oneHandSpreadMultiplier = 2.5f;
    [Tooltip("Impulso aplicado a los Rigidbody que reciben un impacto.")]
    public float impactForce = 6f;

    [Header("Retroceso (impulsos de velocidad, ver WeaponWeightSim.AddRecoil)")]
    public float kickBack = 0.9f;
    public float kickPitch = 160f;
    public float kickYawRandom = 40f;
    public float kickRollRandom = 30f;

    [Header("Fogonazo")]
    public float flashDuration = 0.04f;
    public Vector2 flashScaleRange = new Vector2(0.8f, 1.3f);

    [Header("Impactos")]
    public int impactPoolSize = 24;

    [Header("Vibración del control")]
    [Range(0f, 1f)] public float hapticAmplitude = 0.6f;
    public float hapticDuration = 0.06f;

    XRGrabInteractable _grab;
    GameObject[] _pool;
    int _poolIndex;
    Vector3 _flashBaseScale = Vector3.one;
    float _nextFire, _flashEnd;
    bool _flashOn, _trigger;

    void Awake()
    {
        _grab = GetComponent<XRGrabInteractable>();
        if (muzzle == null) Debug.LogError("[WeaponShooter] Asigna el campo 'Muzzle'.", this);
    }

    void Start()
    {
        if (flash != null)
        {
            _flashBaseScale = flash.transform.localScale;
            flash.SetActive(false);
        }

        if (impactPrefab != null && impactPoolSize > 0)
        {
            var holder = new GameObject("ImpactPool").transform;
            _pool = new GameObject[impactPoolSize];
            for (int i = 0; i < _pool.Length; i++)
            {
                _pool[i] = Instantiate(impactPrefab, holder);
                _pool[i].SetActive(false);
            }
        }
    }

    void OnEnable()
    {
        _grab.activated.AddListener(OnActivated);
        _grab.deactivated.AddListener(OnDeactivated);
        _grab.selectExited.AddListener(OnSelectExited);
    }

    void OnDisable()
    {
        _grab.activated.RemoveListener(OnActivated);
        _grab.deactivated.RemoveListener(OnDeactivated);
        _grab.selectExited.RemoveListener(OnSelectExited);
    }

    void OnActivated(ActivateEventArgs args)
    {
        if (!IsPrimaryHand(args.interactorObject)) return;
        _trigger = true;
        TryFire();
    }

    void OnDeactivated(DeactivateEventArgs args)
    {
        if (!IsPrimaryHand(args.interactorObject)) return;
        _trigger = false;
    }

    void OnSelectExited(SelectExitEventArgs args)
    {
        if (!_grab.isSelected) _trigger = false;
    }

    bool IsPrimaryHand(IXRInteractor interactor)
    {
        return ReferenceEquals(interactor, _grab.firstInteractorSelecting);
    }

    void Update()
    {
        if (_flashOn && Time.time >= _flashEnd)
        {
            _flashOn = false;
            if (flash != null) flash.SetActive(false);
        }

        if (fullAuto && _trigger) TryFire();
    }

    void TryFire()
    {
        if (!_grab.isSelected || muzzle == null) return;
        if (Time.time < _nextFire) return;

        _nextFire = Time.time + 60f / Mathf.Max(1f, roundsPerMinute);
        Shoot();
    }

    void Shoot()
    {
        bool twoHanded = weight != null && weight.IsTwoHanded;
        float spread = spreadDegrees * (twoHanded ? 1f : oneHandSpreadMultiplier);

        Vector2 c = Random.insideUnitCircle * Mathf.Tan(spread * Mathf.Deg2Rad);
        Vector3 dir = (muzzle.forward + muzzle.right * c.x + muzzle.up * c.y).normalized;

        if (Physics.Raycast(muzzle.position, dir, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.rigidbody != null)
    hit.rigidbody.AddForceAtPosition(dir * impactForce, hit.point, ForceMode.Impulse);

            SpawnImpact(hit.point, hit.normal);
        }

        ShowFlash();
        PlaySound();
        Recoil();
        Haptics();
    }

    void SpawnImpact(Vector3 point, Vector3 normal)
    {
        if (_pool == null) return;

        var go = _pool[_poolIndex];
        _poolIndex = (_poolIndex + 1) % _pool.Length;

        go.SetActive(false);
        go.transform.SetPositionAndRotation(point + normal * 0.01f, Quaternion.LookRotation(normal));
        go.SetActive(true);
    }

    void ShowFlash()
    {
        if (flash != null)
        {
            flash.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            flash.transform.localScale = _flashBaseScale * Random.Range(flashScaleRange.x, flashScaleRange.y);
            flash.SetActive(true);
            _flashOn = true;
            _flashEnd = Time.time + flashDuration;
        }

        if (muzzleSmoke != null) muzzleSmoke.Play();
    }

    void PlaySound()
    {
        if (audioSource == null || fireClip == null) return;
        audioSource.pitch = Random.Range(0.96f, 1.04f);
        audioSource.PlayOneShot(fireClip);
    }

    void Recoil()
    {
        if (weight == null) return;

        weight.AddRecoil(
            new Vector3(0f, 0f, -kickBack),
            new Vector3(-kickPitch,
                        Random.Range(-kickYawRandom, kickYawRandom),
                        Random.Range(-kickRollRandom, kickRollRandom)));
    }

    void Haptics()
    {
        for (int i = 0; i < _grab.interactorsSelecting.Count; i++)
        {
            var interactor = _grab.interactorsSelecting[i];
            string n = interactor.transform.name.ToLowerInvariant();
            XRNode node = n.Contains("left") ? XRNode.LeftHand : XRNode.RightHand;

            var device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid && device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
                device.SendHapticImpulse(0, hapticAmplitude, hapticDuration);
        }
    }
}