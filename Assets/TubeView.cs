using DG.Tweening;
using UnityEngine;
using UnityEngine.Rendering;

[System.Serializable]
public struct CapSkin
{
    public string id;
    public Sprite sprite;
}

public class TubeView : MonoBehaviour
{
    public TubeModel model;

    [SerializeField] private Transform segmentsRoot;
    [SerializeField] public Transform pourPoint_Right;
    [SerializeField] public Transform pourPoint_Left;
    [SerializeField] public Transform receivePoint;
    [SerializeField] private SpriteRenderer segmentPrefab;
    [SerializeField] private SpriteRenderer waterRect;
    [SerializeField] private Material pourStreamMaterial;
    [SerializeField, Min(0.01f)] private float streamRadius = 0.135f;

    [Header("Cap Animation")]
    [SerializeField] private Transform cap;
    [SerializeField] private Ease capEase = Ease.OutBack;
    [SerializeField] private float capMoveDuration = 0.5f;
    [SerializeField] private float capFadeInDelay = 0.2f;
    [SerializeField] private float capFadeInDuration = 0.1f;
    [SerializeField] private float soundCloseDelay = 0.1f;

    [Header("Cap Skins")]
    [SerializeField] private CapSkin[] capSkins;
    private SpriteRenderer capRenderer;

    [Range(0f, 0.5f)]
    [SerializeField] private float bottomBoost = 0.30f;

    // Same length as _Layers in TubeLiquid.shader. Levels currently use 6–10 units.
    private const int MaxLayers = 16;
    private static readonly int TankId = Shader.PropertyToID("_Tank");
    private static readonly int LayersId = Shader.PropertyToID("_Layers");
    private static readonly int LayerCountId = Shader.PropertyToID("_LayerCount");
    private static readonly int SloshId = Shader.PropertyToID("_Slosh");
    private static readonly int ImpactId = Shader.PropertyToID("_Impact");
    private static readonly int OutflowId = Shader.PropertyToID("_Outflow");
    private static readonly int JetId = Shader.PropertyToID("_Jet");
    private static readonly int EndsId = Shader.PropertyToID("_Ends");

    private readonly Vector4[] layers = new Vector4[MaxLayers];
    private readonly float[] layerHeights = new float[MaxLayers];
    private MaterialPropertyBlock liquidProperties;
    private MaterialPropertyBlock streamProperties;
    private SpriteRenderer liquid;
    private SpriteRenderer stream;
    private int layerCount;
    private float bottomY;
    private Vector2 surfaceWave;

    internal float FillHeight => HeightForUnits(model.filledAmount);

    [SerializeField] private SortingGroup sortingGroup;

    private int orderBoost = 2;
    private int orderDefault = 0;

    public void Init(TubeModel m)
    {
        model = m;
        bottomY = waterRect.transform.localPosition.y - waterRect.size.y * 0.5f;
        float height = pourPoint_Right.localPosition.y - bottomY;
        liquid = Instantiate(segmentPrefab, segmentsRoot);
        liquid.name = "Liquid";
        liquid.size = new Vector2(waterRect.size.x, height);
        liquid.transform.localPosition = new Vector3(waterRect.transform.localPosition.x, bottomY + height * 0.5f, 0f);
        liquidProperties = new MaterialPropertyBlock();
        Refresh();

        if (cap != null)
            capRenderer = cap.GetComponent<SpriteRenderer>();

        ApplyEquippedCap();

        if (ShopService.Ins != null)
            ShopService.Ins.OnCapChanged += OnCapChanged;
    }

    private void OnDestroy()
    {
        if (ShopService.Ins != null)
            ShopService.Ins.OnCapChanged -= OnCapChanged;
    }

    private void OnCapChanged(string capId)
    {
        ApplyEquippedCap();
    }

    private void ApplyEquippedCap()
    {
        if (capRenderer == null || capSkins == null) return;

        string equippedId = ShopService.Ins != null ? ShopService.Ins.EquippedCap : "";

        foreach (var skin in capSkins)
        {
            if (skin.id == equippedId)
            {
                capRenderer.sprite = skin.sprite;
                return;
            }
        }

        // Không tìm thấy → giữ sprite mặc định trên prefab
    }

    private float HeightForUnits(int units)
    {
        if (units <= 0) return 0f;
        if (units >= model.capacity) return waterRect.size.y;

        float first = waterRect.size.y / model.capacity * (1f + bottomBoost);
        return first + (units - 1) * (waterRect.size.y - first) / (model.capacity - 1);
    }

    internal void Refresh()
    {
        HideStream();
        layerCount = model.segments.Count;
        int units = 0;
        for (int i = 0; i < layerCount; i++)
        {
            ColorSegment segment = model.segments[i];
            Color color = ColorPalette.GetColor(segment.colorId);
            layers[i] = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
            units += segment.Amount;
            layerHeights[i] = HeightForUnits(units);
        }
        DrawLiquid(FillHeight);
    }

    internal void OnLiftStep(float deltaY)
    {
        if (!liquid.enabled) return;

        // The edges follow the glass while the centre lags. Keep the residual phase on rapid taps.
        surfaceWave.x += deltaY * 0.075f;
        surfaceWave = Vector2.ClampMagnitude(surfaceWave, 0.10f);
    }

    private void LateUpdate()
    {
        if (surfaceWave.sqrMagnitude == 0f) return;

        // Rotate the displacement and its quadrature, with frame-rate independent damping.
        float dt = Time.deltaTime;
        float phase = dt * (2f * Mathf.PI * 2.6f);
        float cos = Mathf.Cos(phase);
        float sin = Mathf.Sin(phase);
        surfaceWave = new Vector2(surfaceWave.x * cos - surfaceWave.y * sin,
                                  surfaceWave.x * sin + surfaceWave.y * cos) * Mathf.Exp(-5.6f * dt);
        if (!liquid.enabled || surfaceWave.sqrMagnitude < 0.000001f)
            surfaceWave = Vector2.zero;

        liquidProperties.SetFloat(SloshId, surfaceWave.x);
        liquid.SetPropertyBlock(liquidProperties);
    }

    // Invert the area below a horizontal line in a tilted rectangle.
    // The filled region starts as a triangle, becomes a trapezoid, then mirrors at half volume.
    private static float SurfaceHeight(float fraction, float spanX, float spanY)
    {
        float wide = Mathf.Max(spanX, spanY);
        float narrow = Mathf.Min(spanX, spanY);
        float area = Mathf.Min(fraction, 1f - fraction) * wide;
        float level = area < 0.5f * narrow
            ? Mathf.Sqrt(2f * area * narrow)
            : area + 0.5f * narrow;
        float offset = level - 0.5f * (wide + narrow);
        return fraction <= 0.5f ? offset : -offset;
    }

    internal void DrawLiquid(float height, float impact = 0f, float outflow = 0f)
    {
        liquid.enabled = layerCount > 0 && height > 0.001f;
        if (!liquid.enabled) return;

        Vector2 size = liquid.size;
        Vector3 up = segmentsRoot.InverseTransformDirection(Vector3.up);
        float spanX = size.x * Mathf.Abs(up.x);
        float spanY = size.y * Mathf.Abs(up.y);
        // A fully drained colour must no longer tint the newly exposed surface.
        int visibleLayers = layerCount;
        if (visibleLayers > 1 && height <= layerHeights[visibleLayers - 2])
            visibleLayers--;

        for (int i = 0; i < visibleLayers; i++)
        {
            float h = i == visibleLayers - 1 ? height : layerHeights[i];
            layers[i].w = SurfaceHeight(h / size.y, spanX, spanY);
        }

        liquidProperties.SetVector(TankId, new Vector4(size.x, size.y, up.x, up.y));
        liquidProperties.SetVectorArray(LayersId, layers);
        liquidProperties.SetFloat(LayerCountId, visibleLayers);
        liquidProperties.SetFloat(ImpactId, impact);
        liquidProperties.SetFloat(OutflowId, outflow);
        liquid.SetPropertyBlock(liquidProperties);
    }

    internal float PourAngle(float height, Transform lip, float contact)
    {
        // Place the free surface just inside the lip. As the tube empties,
        // the wet part of the opening narrows and the tube approaches horizontal.
        Vector2 size = liquid.size;
        float fraction = height / size.y;
        float lipInset = size.x * 0.5f - Mathf.Abs(lip.localPosition.x) + streamRadius * 0.5f;
        float wetWidth = contact * Mathf.Clamp(lipInset, 0f, fraction * size.x * 0.75f);
        float dryWidth = size.x - wetWidth;
        float dryArea = (size.y - height) * size.x;
        return Mathf.Rad2Deg * (dryArea < dryWidth * size.y * 0.5f
            ? Mathf.Atan2(2f * dryArea, dryWidth * dryWidth)
            : Mathf.Atan2(size.y, 2f * (fraction * size.x - wetWidth)));
    }

    internal void ShowStream(Vector3 lip, Color color, float height, float head, float tail, float impact)
    {
        if (stream == null)
        {
            stream = Instantiate(segmentPrefab, segmentsRoot);
            stream.name = "PourStream";
            stream.sharedMaterial = pourStreamMaterial;
            stream.maskInteraction = SpriteMaskInteraction.None;
            stream.sortingOrder = liquid.sortingOrder + 1;
            streamProperties = new MaterialPropertyBlock();
        }

        Vector3 start = segmentsRoot.InverseTransformPoint(lip);
        // Submerge the tip through the ripple, but keep it above the rounded glass base.
        float endY = bottomY + Mathf.Max(1.5f * streamRadius, height - streamRadius);
        float drop = Mathf.Max(0.01f, start.y - endY);
        float toRim = Mathf.Max(0.01f, start.y - pourPoint_Right.localPosition.y);
        stream.enabled = true;
        stream.color = color;
        stream.size = new Vector2(Mathf.Abs(start.x) + 6f * streamRadius, drop + 4f * streamRadius);
        stream.transform.localPosition = new Vector3(start.x * 0.5f, start.y - drop * 0.5f, 0f);
        streamProperties.SetVector(JetId, new Vector4(start.x, drop, toRim, streamRadius));
        streamProperties.SetVector(EndsId, new Vector4(head, tail, impact, 0f));
        stream.SetPropertyBlock(streamProperties);
    }

    internal void HideStream()
    {
        if (stream != null) stream.enabled = false;
    }

    public void AnimateCap()
    {
        if (cap == null) return;
        cap.gameObject.SetActive(true);
        Vector3 originalLocalPos = cap.localPosition;
        cap.localPosition = originalLocalPos + new Vector3(0f, 7f, 0f);

        var capRender = cap.GetComponent<SpriteRenderer>();
        if (capRender != null)
        {
            Color c = capRender.color;
            c.a = 0f;
            capRender.color = c;

            capRender.DOFade(1f, capFadeInDuration).SetDelay(capFadeInDelay).SetEase(Ease.InQuad);
        }
        DOVirtual.DelayedCall(capMoveDuration * soundCloseDelay, () =>
        {
            AudioManager.Ins.PlaySFX(SfxCue.BottleClose);
        });
        cap.DOLocalMove(originalLocalPos, capMoveDuration)
           .SetEase(capEase);
    }

    public float GetCapAnimationDuration()
    {
        return Mathf.Max(capMoveDuration, capFadeInDelay + capFadeInDuration);
    }

    public void BoostSortingForPour()
    {
        if (sortingGroup == null) return;
        sortingGroup.sortingOrder = orderBoost;
    }

    public void RestoreSortingAfterPour()
    {
        if (sortingGroup == null) return;
        sortingGroup.sortingOrder = orderDefault;
    }
    public Transform GetPourPointForTarget(Transform receivePoint)
    {
        if (receivePoint.position.x >= transform.position.x) return pourPoint_Right;
        return pourPoint_Left;
    }

}
