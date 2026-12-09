using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// HUD estilo bodycam (REC parpadeante, fecha/hora, batería simulada, marco de lente y viñeta).
/// Construye toda la interfaz por código: no hay que dibujar nada a mano.
///
/// VA EN: un GameObject vacío "BodycamHUD" que sea HIJO DEL XR ORIGIN (no de la cámara).
///        Al añadir este script, Unity agrega el Canvas automáticamente.
/// REQUIERE: TextMeshPro Essential Resources importados.
///
/// Comodidad VR: el HUD vive a 'distance' metros (profundidad estable), sigue la posición de la
/// cabeza de forma rígida y la rotación con un pequeño retraso (lazy follow). No toca la cámara.
/// </summary>
[RequireComponent(typeof(Canvas))]
public class BodycamHUD : MonoBehaviour
{
    [Header("Seguimiento de cabeza")]
    [Tooltip("Main Camera dentro del XR Origin. Si está vacío se usa Camera.main.")]
    public Transform head;
    [Range(1f, 3f)] public float distance = 1.5f;
    [Tooltip("Segundos de retraso al girar la cabeza. 0 = anclado rígido. Recomendado: 0.1 a 0.2.")]
    [Range(0f, 0.5f)] public float rotationLag = 0.15f;

    [Header("Contenido")]
    public string unitName = "CAM-07  UNIT A";
    [Range(0f, 100f)] public float startBatteryPercent = 87f;
    [Tooltip("Minutos que tardaría la batería en pasar de 100% a 0%.")]
    public float batteryMinutes = 90f;
    public Color hudColor = new Color(1f, 1f, 1f, 0.9f);
    public Color recColor = new Color(0.95f, 0.1f, 0.1f, 1f);

    [Header("Lente y viñeta")]
    public bool showFrameBrackets = true;
    [Range(0f, 0.6f)] public float vignetteMaxAlpha = 0.30f;
    [Tooltip("Radio (0-1) donde empieza a oscurecerse. Más bajo = viñeta más grande.")]
    [Range(0.1f, 0.9f)] public float vignetteInner = 0.35f;

    // Canvas de 1000x560 unidades a 0.0016 m/unidad = 1.6 x 0.9 m (~55° de campo a 1.5 m).
    const float CanvasW = 1000f, CanvasH = 560f, WorldScale = 0.0016f, Margin = 70f;
    static readonly Vector2 TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f);
    static readonly Vector2 BL = new Vector2(0f, 0f), BR = new Vector2(1f, 0f);
    static readonly Vector2 Mid = new Vector2(0.5f, 0.5f);

    TMP_Text _timeLabel, _batteryLabel;
    Image _recDot, _batteryFill;
    Material _overlayMat;
    Quaternion _smoothRot = Quaternion.identity;
    int _lastSecond = -1, _lastBatteryPct = -1, _lastFrame = -1;
    float _startTime;
    bool _blinkOn = true;

    // ------------------------------------------------------------------ ciclo de vida

    void Awake()
    {
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        var rt = (RectTransform)transform;
        rt.sizeDelta = new Vector2(CanvasW, CanvasH);
        rt.localScale = Vector3.one * WorldScale;

        if (head == null && Camera.main != null) head = Camera.main.transform;
        BuildHud();
    }

    void Start()
    {
        if (head == null && Camera.main != null) head = Camera.main.transform;
        _startTime = Time.time;
        _smoothRot = head != null ? head.rotation : transform.rotation;

        // Nos suscribimos DESPUÉS de que el TrackedPoseDriver de la cámara haya registrado el suyo,
        // así el HUD usa la pose de cabeza más reciente y no "nada" respecto al mundo.
        Application.onBeforeRender += Follow;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= Follow;
        if (_overlayMat != null) Destroy(_overlayMat);
    }

    void Update()
    {
        // REC: parpadeo a 1 Hz (medio segundo encendido, medio apagado)
        bool blink = ((int)(Time.unscaledTime * 2f) & 1) == 0;
        if (blink != _blinkOn)
        {
            _blinkOn = blink;
            _recDot.enabled = blink;
        }

        // Fecha y hora: solo se reescribe el texto cuando cambia el segundo
        DateTime now = DateTime.Now;
        if (now.Second != _lastSecond)
        {
            _lastSecond = now.Second;
            _timeLabel.text = now.ToString("yyyy-MM-dd  HH:mm:ss", CultureInfo.InvariantCulture);
        }

        // Batería simulada
        float minutes = (Time.time - _startTime) / 60f;
        float pct = Mathf.Max(0f, startBatteryPercent - minutes * (100f / Mathf.Max(1f, batteryMinutes)));
        int ipct = Mathf.CeilToInt(pct);
        if (ipct != _lastBatteryPct)
        {
            _lastBatteryPct = ipct;
            _batteryLabel.text = ipct + "%";
            _batteryFill.rectTransform.anchorMax = new Vector2(pct / 100f, 1f);

            Color c = ipct <= 15 ? recColor : hudColor;
            _batteryFill.color = c;
            _batteryLabel.color = c;
        }
        if (ipct <= 15) _batteryLabel.enabled = blink;   // batería baja: parpadea
    }

    void Follow()
    {
        if (head == null || _lastFrame == Time.frameCount) return;
        _lastFrame = Time.frameCount;

        float k = rotationLag <= 0.001f ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime / rotationLag);
        _smoothRot = Quaternion.Slerp(_smoothRot, head.rotation, k);

        transform.SetPositionAndRotation(head.position + _smoothRot * Vector3.forward * distance, _smoothRot);
    }

    // ------------------------------------------------------------------ construcción del HUD

    void BuildHud()
    {
        // Material de UI que ignora la profundidad: el HUD no se corta cuando te pegas a un muro.
        _overlayMat = new Material(Canvas.GetDefaultCanvasMaterial());
        _overlayMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);

        var root = (RectTransform)transform;

        // 1) Viñeta (primero = queda detrás de todo). Es más grande que el campo visual del Quest 2
        //    para que sus bordes nunca se vean.
        var vig = MakeImage("Vignette", root, Color.white);
        vig.sprite = MakeVignetteSprite();
        Place(vig.rectTransform, Mid, Vector2.zero, new Vector2(2800f, 2100f));

        // 2) Marco de lente (esquinas)
        if (showFrameBrackets) BuildBrackets(root);

        // 3) REC (arriba-izquierda)
        _recDot = MakeImage("RecDot", root, recColor);
        _recDot.sprite = MakeCircleSprite(64);
        Place(_recDot.rectTransform, TL, new Vector2(Margin, -Margin - 7f), new Vector2(28f, 28f));

        var rec = MakeText("RecLabel", root, "REC", 40f, TextAlignmentOptions.MidlineLeft, recColor);
        Place(rec.rectTransform, TL, new Vector2(Margin + 42f, -Margin), new Vector2(200f, 42f));

        // 4) Batería (arriba-derecha)
        var batBack = MakeImage("BatteryBody", root, new Color(1f, 1f, 1f, 0.9f));
        Place(batBack.rectTransform, TR, new Vector2(-Margin - 8f, -Margin - 4f), new Vector2(88f, 36f));

        var batInner = MakeImage("BatteryInner", batBack.rectTransform, new Color(0f, 0f, 0f, 0.65f));
        Place(batInner.rectTransform, Mid, Vector2.zero, new Vector2(80f, 28f));

        _batteryFill = MakeImage("BatteryFill", batInner.rectTransform, hudColor);
        var fr = _batteryFill.rectTransform;
        fr.anchorMin = Vector2.zero;
        fr.anchorMax = Vector2.one;
        fr.offsetMin = fr.offsetMax = Vector2.zero;

        var nub = MakeImage("BatteryNub", root, new Color(1f, 1f, 1f, 0.9f));
        Place(nub.rectTransform, TR, new Vector2(-Margin, -Margin - 14f), new Vector2(8f, 16f));

        _batteryLabel = MakeText("BatteryLabel", root, "--%", 36f, TextAlignmentOptions.MidlineRight, hudColor);
        Place(_batteryLabel.rectTransform, TR, new Vector2(-Margin - 110f, -Margin), new Vector2(160f, 42f));

        // 5) Fecha y hora (abajo-izquierda)
        _timeLabel = MakeText("TimeLabel", root, "", 34f, TextAlignmentOptions.MidlineLeft, hudColor);
        Place(_timeLabel.rectTransform, BL, new Vector2(Margin, Margin), new Vector2(600f, 42f));

        // 6) Identificador de unidad (abajo-derecha)
        var unit = MakeText("UnitLabel", root, unitName, 30f, TextAlignmentOptions.MidlineRight,
                            new Color(hudColor.r, hudColor.g, hudColor.b, 0.75f));
        Place(unit.rectTransform, BR, new Vector2(-Margin, Margin), new Vector2(420f, 42f));
    }

    void BuildBrackets(RectTransform root)
    {
        const float inset = 30f, len = 64f, thick = 4f;
        Color c = new Color(hudColor.r, hudColor.g, hudColor.b, 0.55f);
        Vector2[] corners = { TL, TR, BL, BR };

        foreach (var a in corners)
        {
            var pos = new Vector2(a.x < 0.5f ? inset : -inset, a.y > 0.5f ? -inset : inset);
            Place(MakeImage("BracketH", root, c).rectTransform, a, pos, new Vector2(len, thick));
            Place(MakeImage("BracketV", root, c).rectTransform, a, pos, new Vector2(thick, len));
        }
    }

    // ------------------------------------------------------------------ helpers

    static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    Image MakeImage(string objName, RectTransform parent, Color color)
    {
        var go = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.GetComponent<RectTransform>().SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        img.material = _overlayMat;
        return img;
    }

    TMP_Text MakeText(string objName, RectTransform parent, string text, float size,
                      TextAlignmentOptions align, Color color)
    {
        var go = new GameObject(objName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.GetComponent<RectTransform>().SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.overflowMode = TextOverflowModes.Overflow;
        // Si aún ves el texto cortado por muros, cambia el shader de la fuente a "Distance Field Overlay".
        t.fontMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        return t;
    }

    static Sprite MakeCircleSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var px = new Color32[size * size];
        float r = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                float a = Mathf.Clamp01((1f - d) * r);   // borde suave de ~1 px
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), Mid, 100f);
    }

    Sprite MakeVignetteSprite()
    {
        const int w = 128, h = 96;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        var px = new Color32[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f) / w * 2f - 1f;
                float ny = (y + 0.5f) / h * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny) / 1.4142f;     // 0 centro, 1 esquinas
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(vignetteInner, 1f, r)) * vignetteMaxAlpha;
                px[y * w + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, w, h), Mid, 100f);
    }
}
