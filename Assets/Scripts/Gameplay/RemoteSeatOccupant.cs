#nullable enable
using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Hiển thị avatar ngồi sẵn của sinh viên khác tại một ghế Thư viện (pooled, không Instantiate/Destroy liên tục).
    /// Tái sử dụng <see cref="SeatedPoseController"/> (alwaysSeated = true), tự động đa dạng hóa màu trang phục/tóc/râu
    /// theo <c>userId</c> và hiển thị bảng tên kính mờ bo tròn đồng bộ HUD.
    /// </summary>
    public sealed class RemoteSeatOccupant : MonoBehaviour
    {
        [SerializeField] private Transform? avatarRoot;
        [SerializeField] private TextMesh? nameplateText;
        [SerializeField] private Transform? nameplatePivot;
        [SerializeField] private float appearDuration = 0.25f;

        public string CurrentUserId { get; private set; } = string.Empty;
        public string CurrentStudentName { get; private set; } = string.Empty;
        public bool IsShowing { get; private set; }

        private Vector3 _baseScale = Vector3.one;
        private float _animTimer;
        private bool _animatingIn;
        private Camera? _cachedMainCamera;
        private Vector3 _lastCameraPos = new Vector3(float.NaN, float.NaN, float.NaN);
        private bool _nameplateStyled;
        private Transform? _nameplateBgTransform;
        private MaterialPropertyBlock? _tintMpb;

        private static Texture2D? _sharedPillTexture;
        private static Material? _sharedPillMaterial;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static readonly Color[] ShirtPalette =
        {
            new Color(0.95f, 0.92f, 0.86f, 1f), // Warm cream
            new Color(0.55f, 0.72f, 0.58f, 1f), // Sage green
            new Color(0.84f, 0.48f, 0.42f, 1f), // Terracotta
            new Color(0.45f, 0.60f, 0.76f, 1f), // Denim blue
            new Color(0.88f, 0.74f, 0.44f, 1f), // Mustard
            new Color(0.68f, 0.58f, 0.74f, 1f), // Lavender
            new Color(0.58f, 0.49f, 0.42f, 1f)  // Warm cocoa
        };

        private static readonly Color[] PantsPalette =
        {
            new Color(0.32f, 0.36f, 0.42f, 1f), // Slate
            new Color(0.42f, 0.35f, 0.28f, 1f), // Espresso brown
            new Color(0.48f, 0.52f, 0.44f, 1f), // Olive
            new Color(0.28f, 0.32f, 0.38f, 1f)  // Navy
        };

        private static readonly Color[] HairPalette =
        {
            new Color(0.22f, 0.18f, 0.16f, 1f), // Soft black
            new Color(0.40f, 0.27f, 0.19f, 1f), // Chestnut
            new Color(0.58f, 0.42f, 0.26f, 1f), // Caramel
            new Color(0.62f, 0.32f, 0.22f, 1f)  // Auburn
        };

        private static readonly Color[] ShoePalette =
        {
            new Color(0.92f, 0.90f, 0.86f, 1f),
            new Color(0.36f, 0.28f, 0.24f, 1f),
            new Color(0.76f, 0.36f, 0.34f, 1f)
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (_sharedPillMaterial != null)
            {
                if (Application.isPlaying) Destroy(_sharedPillMaterial);
                else DestroyImmediate(_sharedPillMaterial);
                _sharedPillMaterial = null;
            }
            if (_sharedPillTexture != null)
            {
                if (Application.isPlaying) Destroy(_sharedPillTexture);
                else DestroyImmediate(_sharedPillTexture);
                _sharedPillTexture = null;
            }
        }

        private void Awake()
        {
            if (avatarRoot != null)
                _baseScale = avatarRoot.localScale;
            EnsureFrostedNameplateStyle();
        }

        public void ConfigureRuntimeParts(Transform avatar, Transform nameplateHolder, TextMesh label)
        {
            avatarRoot = avatar;
            nameplatePivot = nameplateHolder;
            nameplateText = label;
            _baseScale = avatar != null ? avatar.localScale : Vector3.one;
            _nameplateStyled = false;
            EnsureFrostedNameplateStyle();
        }

        public static int ComputeDeterministicStyleIndex(string? userId, int count)
        {
            if (count <= 0) return 0;
            string key = string.IsNullOrWhiteSpace(userId) ? "default" : userId.Trim();
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < key.Length; i++)
                {
                    hash ^= key[i];
                    hash *= 16777619u;
                }
                return (int)(hash % (uint)count);
            }
        }

        public static float ComputeNameplateWidth(string? studentName)
        {
            int len = string.IsNullOrWhiteSpace(studentName) ? 9 : studentName.Trim().Length;
            return Mathf.Clamp(0.46f + len * 0.056f, 0.68f, 1.52f);
        }

        public void Show(Vector3 sitPosition, float facingYaw, string userId, string studentName)
        {
            transform.position = sitPosition;
            transform.rotation = Quaternion.Euler(0f, facingYaw, 0f);

            CurrentUserId = userId ?? string.Empty;
            CurrentStudentName = string.IsNullOrWhiteSpace(studentName) ? "Sinh viên" : studentName.Trim();

            EnsureFrostedNameplateStyle();
            if (nameplateText != null)
                nameplateText.text = CurrentStudentName;
            if (_nameplateBgTransform != null)
                _nameplateBgTransform.localScale = new Vector3(ComputeNameplateWidth(CurrentStudentName), 0.24f, 1f);

            ApplyAvatarAppearanceVariation(CurrentUserId);

            if (!IsShowing)
            {
                IsShowing = true;
                gameObject.SetActive(true);
                _animTimer = 0f;
                _animatingIn = true;
                _lastCameraPos = new Vector3(float.NaN, float.NaN, float.NaN);
                if (avatarRoot != null)
                    avatarRoot.localScale = _baseScale * 0.88f;
            }
        }

        public void Hide()
        {
            IsShowing = false;
            _animatingIn = false;
            CurrentUserId = string.Empty;
            CurrentStudentName = string.Empty;
            gameObject.SetActive(false);
        }

        private void ApplyAvatarAppearanceVariation(string userId)
        {
            if (avatarRoot == null) return;

            _tintMpb ??= new MaterialPropertyBlock();
            Color shirt = ShirtPalette[ComputeDeterministicStyleIndex(userId + ":shirt", ShirtPalette.Length)];
            Color pants = PantsPalette[ComputeDeterministicStyleIndex(userId + ":pants", PantsPalette.Length)];
            Color hair = HairPalette[ComputeDeterministicStyleIndex(userId + ":hair", HairPalette.Length)];
            Color shoes = ShoePalette[ComputeDeterministicStyleIndex(userId + ":shoes", ShoePalette.Length)];
            bool showBeard = ComputeDeterministicStyleIndex(userId + ":beard", 4) == 0;

            Renderer[] renderers = avatarRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                string lower = r.gameObject.name.ToLowerInvariant();

                if (lower.StartsWith("beard", StringComparison.Ordinal))
                {
                    r.enabled = showBeard;
                    continue;
                }

                Color? tint = null;
                if (lower.StartsWith("shirt", StringComparison.Ordinal))
                    tint = shirt;
                else if (lower.StartsWith("shorts", StringComparison.Ordinal) || lower.StartsWith("pants", StringComparison.Ordinal))
                    tint = pants;
                else if (lower.StartsWith("hair", StringComparison.Ordinal) || lower.StartsWith("eyebrow", StringComparison.Ordinal))
                    tint = hair;
                else if (lower.StartsWith("shoes", StringComparison.Ordinal))
                    tint = shoes;

                if (tint.HasValue)
                {
                    r.GetPropertyBlock(_tintMpb);
                    _tintMpb.SetColor(BaseColorId, tint.Value);
                    _tintMpb.SetColor(ColorId, tint.Value);
                    r.SetPropertyBlock(_tintMpb);
                }
            }
        }

        private void EnsureFrostedNameplateStyle()
        {
            if (_nameplateStyled || nameplatePivot == null) return;
            _nameplateStyled = true;

            _nameplateBgTransform = nameplatePivot.Find("NameplateBg");
            if (_nameplateBgTransform != null)
            {
                Renderer bgRenderer = _nameplateBgTransform.GetComponent<Renderer>();
                if (bgRenderer != null)
                {
                    Material? pillMat = GetOrCreateSharedPillMaterial();
                    if (pillMat != null)
                        bgRenderer.sharedMaterial = pillMat;
                    bgRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    bgRenderer.receiveShadows = false;
                }
            }

            if (nameplateText != null)
            {
                nameplateText.color = new Color(1f, 0.976f, 0.949f, 0.98f);
                nameplateText.fontSize = 96;
                nameplateText.characterSize = 0.72f;
                nameplateText.transform.localScale = Vector3.one * 0.015f;
            }
        }

        private static Material? GetOrCreateSharedPillMaterial()
        {
            if (_sharedPillMaterial != null)
                return _sharedPillMaterial;

            Shader? shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            if (shader == null)
                return null;

            Texture2D tex = GetOrCreateSharedPillTexture();
            var mat = new Material(shader) { name = "Runtime_FrostedNameplatePill" };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, Color.white);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, Color.white);

            _sharedPillMaterial = mat;
            return mat;
        }

        private static Texture2D GetOrCreateSharedPillTexture()
        {
            if (_sharedPillTexture != null)
                return _sharedPillTexture;

            const int w = 128;
            const int h = 40;
            float radius = h * 0.5f - 1f;
            float borderThickness = 2f;

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "Runtime_FrostedNameplatePillTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color fill = new Color(0.173f, 0.118f, 0.086f, 0.88f);
            Color border = new Color(1f, 0.98f, 0.95f, 0.44f);
            Color clear = new Color(0f, 0f, 0f, 0f);

            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float px = x + 0.5f;
                    float py = y + 0.5f;
                    float cx = Mathf.Clamp(px, radius + 1f, w - radius - 1f);
                    float cy = h * 0.5f;
                    float dist = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));

                    if (dist <= radius - borderThickness)
                        pixels[y * w + x] = fill;
                    else if (dist <= radius)
                        pixels[y * w + x] = Color.Lerp(fill, border, 0.65f);
                    else if (dist <= radius + 1f)
                    {
                        float aa = Mathf.Clamp01(radius + 1f - dist);
                        Color c = border;
                        c.a *= aa;
                        pixels[y * w + x] = c;
                    }
                    else
                        pixels[y * w + x] = clear;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _sharedPillTexture = tex;
            return tex;
        }

        private void LateUpdate()
        {
            if (!IsShowing) return;

            if (_animatingIn && avatarRoot != null)
            {
                _animTimer += Time.deltaTime;
                float t = appearDuration > 0.001f ? Mathf.Clamp01(_animTimer / appearDuration) : 1f;
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                avatarRoot.localScale = Vector3.Lerp(_baseScale * 0.88f, _baseScale, eased);
                if (t >= 1f) _animatingIn = false;
            }

            if (nameplatePivot != null)
            {
                if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
                    _cachedMainCamera = Camera.main;

                if (_cachedMainCamera != null)
                {
                    Vector3 camPos = _cachedMainCamera.transform.position;
                    if (float.IsNaN(_lastCameraPos.x) || (camPos - _lastCameraPos).sqrMagnitude > 0.0004f)
                    {
                        _lastCameraPos = camPos;
                        Vector3 toCam = nameplatePivot.position - camPos;
                        toCam.y = 0f;
                        if (toCam.sqrMagnitude > 0.0001f)
                            nameplatePivot.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                    }
                }
            }
        }
    }
}
