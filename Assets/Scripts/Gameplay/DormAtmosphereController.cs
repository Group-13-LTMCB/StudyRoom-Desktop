using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CozyFocus.Gameplay
{
    public enum DormMood
    {
        Morning = 0,
        Sunset = 1,
        NightRain = 2
    }

    /// <summary>
    /// Controls DormRoom 3D lighting, sky/window atmosphere, rain & dust particles,
    /// and interactive desk/fairy lamps with smooth transitions between Morning, Sunset, and NightRain.
    /// </summary>
    public class DormAtmosphereController : MonoBehaviour
    {
        [Header("Scene Lights")]
        [SerializeField] private Light sunLight;
        [SerializeField] private Light fillLight;
        [SerializeField] private Light windowSpotLight;
        [SerializeField] private Light deskLampLight;
        [SerializeField] private List<Light> fairyLights = new List<Light>();

        [Header("Visual Hooks")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Renderer windowGlassRenderer;
        [SerializeField] private List<Renderer> fairyBulbRenderers = new List<Renderer>();
        [SerializeField] private ParticleSystem rainParticles;
        [SerializeField] private ParticleSystem dustMotesParticles;

        [Header("Settings")]
        [SerializeField] private DormMood initialMood = DormMood.Morning;
        [SerializeField] private bool startLampOn = true;
        [SerializeField, Min(0.1f)] private float transitionSpeed = 3.2f;

        public DormMood CurrentMood { get; private set; }
        public bool IsLampOn { get; private set; } = true;
        public bool IsTransitioning => _isTransitioning;

        public event Action<DormMood> OnMoodChanged;
        public event Action<bool> OnLampChanged;

        private struct MoodPreset
        {
            public Quaternion SunRotation;
            public Color SunColor;
            public float SunIntensity;
            public Color FillColor;
            public float FillIntensity;
            public Color WindowSpotColor;
            public float WindowSpotIntensity;
            public Color AmbientSky;
            public Color AmbientEquator;
            public Color AmbientGround;
            public Color CameraBg;
            public Color WindowBase;
            public Color WindowEmission;
            public float DeskLampIntensity;
            public float DeskLampRange;
            public float FairyLightIntensity;
            public float FairyBulbEmission;
            public bool RainActive;
            public bool DustActive;
        }

        private Material _windowMatInstance;
        private Material _bulbMatInstance;

        private MoodPreset _currentTarget;
        private float _curSunIntensity;
        private float _curFillIntensity;
        private float _curWindowSpotIntensity;
        private float _curDeskLampIntensity;
        private float _curDeskLampRange;
        private float _curFairyIntensity;
        private float _curBulbEmission;
        private Color _curWindowBase;
        private Color _curWindowEmission;
        private bool _isTransitioning;
        private float _nextBulbShimmerTime;

        private static readonly int PropBaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int PropEmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly Color WarmBulbColor = new Color(1.0f, 0.85f, 0.54f);

        private void Awake()
        {
            if (targetCamera == null)
                targetCamera = Camera.main;

            // Point light soft shadows render 6 cubemap shadow passes/frame; sun & window spot already cast room shadows.
            if (deskLampLight != null && deskLampLight.type == LightType.Point && deskLampLight.shadows != LightShadows.None)
                deskLampLight.shadows = LightShadows.None;

            // Create runtime material instances so we never mutate shared asset files on disk.
            if (windowGlassRenderer != null && windowGlassRenderer.sharedMaterial != null)
            {
                _windowMatInstance = new Material(windowGlassRenderer.sharedMaterial);
                if (_windowMatInstance.HasProperty("_BaseMap"))
                {
                    Texture baseMap = _windowMatInstance.GetTexture("_BaseMap");
                    if (baseMap != null && _windowMatInstance.HasProperty("_EmissionMap"))
                        _windowMatInstance.SetTexture("_EmissionMap", baseMap);
                }
                windowGlassRenderer.material = _windowMatInstance;
            }

            Material bulbSourceMat = null;
            for (int i = 0; i < fairyBulbRenderers.Count; i++)
            {
                Renderer r = fairyBulbRenderers[i];
                if (r != null && r.sharedMaterial != null)
                {
                    bulbSourceMat = r.sharedMaterial;
                    break;
                }
            }

            if (bulbSourceMat != null)
            {
                _bulbMatInstance = new Material(bulbSourceMat);
                for (int i = 0; i < fairyBulbRenderers.Count; i++)
                {
                    if (fairyBulbRenderers[i] != null)
                        fairyBulbRenderers[i].sharedMaterial = _bulbMatInstance;
                }
            }
        }

        private void Start()
        {
            IsLampOn = startLampOn;
            CurrentMood = initialMood;
            ApplyMoodImmediate(initialMood);
            OnMoodChanged?.Invoke(CurrentMood);
            OnLampChanged?.Invoke(IsLampOn);
        }

        private void OnDestroy()
        {
            if (_windowMatInstance != null)
            {
                if (Application.isPlaying) Destroy(_windowMatInstance);
                else DestroyImmediate(_windowMatInstance);
                _windowMatInstance = null;
            }
            if (_bulbMatInstance != null)
            {
                if (Application.isPlaying) Destroy(_bulbMatInstance);
                else DestroyImmediate(_bulbMatInstance);
                _bulbMatInstance = null;
            }
        }

        private void Update()
        {
            if (!_isTransitioning)
            {
                if (Application.isPlaying && IsLampOn && _bulbMatInstance != null && _bulbMatInstance.HasProperty(PropEmissionColor))
                {
                    if (Time.unscaledTime >= _nextBulbShimmerTime)
                    {
                        _nextBulbShimmerTime = Time.unscaledTime + 0.10f;
                        float shimmer = 1f + Mathf.Sin(Time.unscaledTime * (Mathf.PI * 2f * 0.35f)) * 0.06f;
                        _bulbMatInstance.SetColor(PropEmissionColor, WarmBulbColor * (_curBulbEmission * shimmer));
                    }
                }
                return;
            }

            float t = 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime);

            if (sunLight != null)
            {
                sunLight.transform.rotation = Quaternion.Slerp(sunLight.transform.rotation, _currentTarget.SunRotation, t);
                sunLight.color = Color.Lerp(sunLight.color, _currentTarget.SunColor, t);
                _curSunIntensity = Mathf.Lerp(_curSunIntensity, _currentTarget.SunIntensity, t);
                sunLight.intensity = _curSunIntensity;
            }

            if (fillLight != null)
            {
                fillLight.color = Color.Lerp(fillLight.color, _currentTarget.FillColor, t);
                _curFillIntensity = Mathf.Lerp(_curFillIntensity, _currentTarget.FillIntensity, t);
                fillLight.intensity = _curFillIntensity;
            }

            if (windowSpotLight != null)
            {
                windowSpotLight.color = Color.Lerp(windowSpotLight.color, _currentTarget.WindowSpotColor, t);
                _curWindowSpotIntensity = Mathf.Lerp(_curWindowSpotIntensity, _currentTarget.WindowSpotIntensity, t);
                windowSpotLight.intensity = _curWindowSpotIntensity;
                windowSpotLight.enabled = _curWindowSpotIntensity > 0.01f;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, _currentTarget.AmbientSky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, _currentTarget.AmbientEquator, t);
            RenderSettings.ambientGroundColor = Color.Lerp(RenderSettings.ambientGroundColor, _currentTarget.AmbientGround, t);

            if (targetCamera != null)
            {
                targetCamera.backgroundColor = Color.Lerp(targetCamera.backgroundColor, _currentTarget.CameraBg, t);
            }

            if (_windowMatInstance != null)
            {
                _curWindowBase = Color.Lerp(_curWindowBase, _currentTarget.WindowBase, t);
                _curWindowEmission = Color.Lerp(_curWindowEmission, _currentTarget.WindowEmission, t);
                if (_windowMatInstance.HasProperty(PropBaseColor))
                    _windowMatInstance.SetColor(PropBaseColor, _curWindowBase);
                if (_windowMatInstance.HasProperty(PropEmissionColor))
                    _windowMatInstance.SetColor(PropEmissionColor, _curWindowEmission);
            }

            float targetLampInt = IsLampOn ? _currentTarget.DeskLampIntensity : 0f;
            float targetFairyInt = IsLampOn ? _currentTarget.FairyLightIntensity : 0f;
            float targetBulbEm = IsLampOn ? _currentTarget.FairyBulbEmission : 0.08f;

            _curDeskLampIntensity = Mathf.Lerp(_curDeskLampIntensity, targetLampInt, t);
            _curDeskLampRange = Mathf.Lerp(_curDeskLampRange, _currentTarget.DeskLampRange, t);
            _curFairyIntensity = Mathf.Lerp(_curFairyIntensity, targetFairyInt, t);
            _curBulbEmission = Mathf.Lerp(_curBulbEmission, targetBulbEm, t);

            if (deskLampLight != null)
            {
                deskLampLight.intensity = _curDeskLampIntensity;
                deskLampLight.range = _curDeskLampRange;
                deskLampLight.enabled = _curDeskLampIntensity > 0.01f;
            }

            for (int i = 0; i < fairyLights.Count; i++)
            {
                Light fl = fairyLights[i];
                if (fl == null) continue;
                fl.intensity = _curFairyIntensity;
                fl.enabled = _curFairyIntensity > 0.01f;
            }

            if (_bulbMatInstance != null && _bulbMatInstance.HasProperty(PropEmissionColor))
            {
                _bulbMatInstance.SetColor(PropEmissionColor, WarmBulbColor * _curBulbEmission);
            }

            if (HasConvergedToTarget(targetLampInt, targetFairyInt, targetBulbEm))
            {
                SnapCurrentValuesToTarget(targetLampInt, targetFairyInt, targetBulbEm);
                _isTransitioning = false;
            }
        }

        private bool HasConvergedToTarget(float targetLampInt, float targetFairyInt, float targetBulbEm)
        {
            if (Mathf.Abs(_curDeskLampIntensity - targetLampInt) > 0.002f) return false;
            if (Mathf.Abs(_curDeskLampRange - _currentTarget.DeskLampRange) > 0.002f) return false;
            if (Mathf.Abs(_curFairyIntensity - targetFairyInt) > 0.002f) return false;
            if (Mathf.Abs(_curBulbEmission - targetBulbEm) > 0.002f) return false;

            if (sunLight != null)
            {
                if (Mathf.Abs(_curSunIntensity - _currentTarget.SunIntensity) > 0.002f) return false;
                if (Quaternion.Angle(sunLight.transform.rotation, _currentTarget.SunRotation) > 0.1f) return false;
                if (!ColorsClose(sunLight.color, _currentTarget.SunColor)) return false;
            }

            if (fillLight != null)
            {
                if (Mathf.Abs(_curFillIntensity - _currentTarget.FillIntensity) > 0.002f) return false;
                if (!ColorsClose(fillLight.color, _currentTarget.FillColor)) return false;
            }

            if (windowSpotLight != null)
            {
                if (Mathf.Abs(_curWindowSpotIntensity - _currentTarget.WindowSpotIntensity) > 0.002f) return false;
                if (!ColorsClose(windowSpotLight.color, _currentTarget.WindowSpotColor)) return false;
            }

            if (!ColorsClose(RenderSettings.ambientSkyColor, _currentTarget.AmbientSky)) return false;
            if (!ColorsClose(RenderSettings.ambientEquatorColor, _currentTarget.AmbientEquator)) return false;
            if (!ColorsClose(RenderSettings.ambientGroundColor, _currentTarget.AmbientGround)) return false;

            if (targetCamera != null && !ColorsClose(targetCamera.backgroundColor, _currentTarget.CameraBg)) return false;

            if (_windowMatInstance != null)
            {
                if (!ColorsClose(_curWindowBase, _currentTarget.WindowBase)) return false;
                if (!ColorsClose(_curWindowEmission, _currentTarget.WindowEmission)) return false;
            }

            return true;
        }

        private void SnapCurrentValuesToTarget(float targetLampInt, float targetFairyInt, float targetBulbEm)
        {
            if (sunLight != null)
            {
                sunLight.transform.rotation = _currentTarget.SunRotation;
                sunLight.color = _currentTarget.SunColor;
                _curSunIntensity = _currentTarget.SunIntensity;
                sunLight.intensity = _curSunIntensity;
            }

            if (fillLight != null)
            {
                fillLight.color = _currentTarget.FillColor;
                _curFillIntensity = _currentTarget.FillIntensity;
                fillLight.intensity = _curFillIntensity;
            }

            if (windowSpotLight != null)
            {
                windowSpotLight.color = _currentTarget.WindowSpotColor;
                _curWindowSpotIntensity = _currentTarget.WindowSpotIntensity;
                windowSpotLight.intensity = _curWindowSpotIntensity;
                windowSpotLight.enabled = _curWindowSpotIntensity > 0.01f;
            }

            RenderSettings.ambientSkyColor = _currentTarget.AmbientSky;
            RenderSettings.ambientEquatorColor = _currentTarget.AmbientEquator;
            RenderSettings.ambientGroundColor = _currentTarget.AmbientGround;

            if (targetCamera != null)
                targetCamera.backgroundColor = _currentTarget.CameraBg;

            _curWindowBase = _currentTarget.WindowBase;
            _curWindowEmission = _currentTarget.WindowEmission;
            if (_windowMatInstance != null)
            {
                if (_windowMatInstance.HasProperty(PropBaseColor))
                    _windowMatInstance.SetColor(PropBaseColor, _curWindowBase);
                if (_windowMatInstance.HasProperty(PropEmissionColor))
                    _windowMatInstance.SetColor(PropEmissionColor, _curWindowEmission);
            }

            _curDeskLampIntensity = targetLampInt;
            _curDeskLampRange = _currentTarget.DeskLampRange;
            _curFairyIntensity = targetFairyInt;
            _curBulbEmission = targetBulbEm;

            if (deskLampLight != null)
            {
                deskLampLight.intensity = _curDeskLampIntensity;
                deskLampLight.range = _curDeskLampRange;
                deskLampLight.enabled = _curDeskLampIntensity > 0.01f;
            }

            for (int i = 0; i < fairyLights.Count; i++)
            {
                Light fl = fairyLights[i];
                if (fl == null) continue;
                fl.intensity = _curFairyIntensity;
                fl.enabled = _curFairyIntensity > 0.01f;
            }

            if (_bulbMatInstance != null && _bulbMatInstance.HasProperty(PropEmissionColor))
                _bulbMatInstance.SetColor(PropEmissionColor, WarmBulbColor * _curBulbEmission);
        }

        private static bool ColorsClose(Color a, Color b)
        {
            float dr = a.r - b.r;
            float dg = a.g - b.g;
            float db = a.b - b.b;
            float da = a.a - b.a;
            return (dr * dr + dg * dg + db * db + da * da) < 0.0001f;
        }

        public void SetMood(DormMood mood)
        {
            CurrentMood = mood;
            _currentTarget = GetPreset(mood);
            _isTransitioning = true;

            // Auto-turn on lamps when entering NightRain so the room immediately feels warm & cozy
            if (mood == DormMood.NightRain && !IsLampOn)
            {
                IsLampOn = true;
                OnLampChanged?.Invoke(IsLampOn);
            }

            ApplyParticles(_currentTarget.RainActive, _currentTarget.DustActive);
            OnMoodChanged?.Invoke(CurrentMood);
        }

        public void CycleMood()
        {
            int next = ((int)CurrentMood + 1) % 3;
            SetMood((DormMood)next);
        }

        public void ToggleLamp()
        {
            SetLampOn(!IsLampOn);
        }

        public void SetLampOn(bool on)
        {
            if (IsLampOn == on) return;
            IsLampOn = on;
            _isTransitioning = true;
            OnLampChanged?.Invoke(IsLampOn);
        }

        public static string GetMoodDisplayName(DormMood mood)
        {
            return mood switch
            {
                DormMood.Morning => "Sáng nắng",
                DormMood.Sunset => "Hoàng hôn",
                DormMood.NightRain => "Đêm mưa",
                _ => "Sáng nắng"
            };
        }

        private void ApplyMoodImmediate(DormMood mood)
        {
            _currentTarget = GetPreset(mood);
            _isTransitioning = false;

            if (sunLight != null)
            {
                sunLight.transform.rotation = _currentTarget.SunRotation;
                sunLight.color = _currentTarget.SunColor;
                _curSunIntensity = _currentTarget.SunIntensity;
                sunLight.intensity = _curSunIntensity;
            }

            if (fillLight != null)
            {
                fillLight.color = _currentTarget.FillColor;
                _curFillIntensity = _currentTarget.FillIntensity;
                fillLight.intensity = _curFillIntensity;
            }

            if (windowSpotLight != null)
            {
                windowSpotLight.color = _currentTarget.WindowSpotColor;
                _curWindowSpotIntensity = _currentTarget.WindowSpotIntensity;
                windowSpotLight.intensity = _curWindowSpotIntensity;
                windowSpotLight.enabled = _curWindowSpotIntensity > 0.01f;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = _currentTarget.AmbientSky;
            RenderSettings.ambientEquatorColor = _currentTarget.AmbientEquator;
            RenderSettings.ambientGroundColor = _currentTarget.AmbientGround;

            if (targetCamera != null)
                targetCamera.backgroundColor = _currentTarget.CameraBg;

            _curWindowBase = _currentTarget.WindowBase;
            _curWindowEmission = _currentTarget.WindowEmission;
            if (_windowMatInstance != null)
            {
                _windowMatInstance.EnableKeyword("_EMISSION");
                if (_windowMatInstance.HasProperty(PropBaseColor))
                    _windowMatInstance.SetColor(PropBaseColor, _curWindowBase);
                if (_windowMatInstance.HasProperty(PropEmissionColor))
                    _windowMatInstance.SetColor(PropEmissionColor, _curWindowEmission);
            }

            _curDeskLampIntensity = IsLampOn ? _currentTarget.DeskLampIntensity : 0f;
            _curDeskLampRange = _currentTarget.DeskLampRange;
            _curFairyIntensity = IsLampOn ? _currentTarget.FairyLightIntensity : 0f;
            _curBulbEmission = IsLampOn ? _currentTarget.FairyBulbEmission : 0.08f;

            if (deskLampLight != null)
            {
                deskLampLight.intensity = _curDeskLampIntensity;
                deskLampLight.range = _curDeskLampRange;
                deskLampLight.enabled = _curDeskLampIntensity > 0.01f;
            }

            for (int i = 0; i < fairyLights.Count; i++)
            {
                if (fairyLights[i] == null) continue;
                fairyLights[i].intensity = _curFairyIntensity;
                fairyLights[i].enabled = _curFairyIntensity > 0.01f;
            }

            if (_bulbMatInstance != null)
            {
                _bulbMatInstance.EnableKeyword("_EMISSION");
                if (_bulbMatInstance.HasProperty(PropEmissionColor))
                    _bulbMatInstance.SetColor(PropEmissionColor, WarmBulbColor * _curBulbEmission);
            }

            ApplyParticles(_currentTarget.RainActive, _currentTarget.DustActive);
        }

        private void ApplyParticles(bool rainActive, bool dustActive)
        {
            if (rainParticles != null)
            {
                if (rainActive)
                {
                    if (!rainParticles.isPlaying) rainParticles.Play();
                }
                else
                {
                    if (rainParticles.isPlaying) rainParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            if (dustMotesParticles != null)
            {
                if (dustActive)
                {
                    if (!dustMotesParticles.isPlaying) dustMotesParticles.Play();
                }
                else
                {
                    if (dustMotesParticles.isPlaying) dustMotesParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        private static MoodPreset GetPreset(DormMood mood)
        {
            switch (mood)
            {
                case DormMood.Sunset:
                    return new MoodPreset
                    {
                        SunRotation = Quaternion.Euler(24f, 166f, 0f),
                        SunColor = new Color(1.0f, 0.67f, 0.42f),
                        SunIntensity = 1.25f,
                        FillColor = new Color(0.92f, 0.72f, 0.60f),
                        FillIntensity = 0.28f,
                        WindowSpotColor = new Color(1.0f, 0.66f, 0.34f),
                        WindowSpotIntensity = 7.5f,
                        AmbientSky = new Color(0.90f, 0.72f, 0.58f),
                        AmbientEquator = new Color(0.74f, 0.56f, 0.46f),
                        AmbientGround = new Color(0.42f, 0.31f, 0.26f),
                        CameraBg = new Color(0.84f, 0.72f, 0.62f, 1f),
                        WindowBase = new Color(0.95f, 0.62f, 0.38f),
                        WindowEmission = new Color(1.0f, 0.58f, 0.30f) * 0.85f,
                        DeskLampIntensity = 1.75f,
                        DeskLampRange = 3.6f,
                        FairyLightIntensity = 1.15f,
                        FairyBulbEmission = 2.8f,
                        RainActive = false,
                        DustActive = true
                    };

                case DormMood.NightRain:
                    return new MoodPreset
                    {
                        SunRotation = Quaternion.Euler(52f, 132f, 0f),
                        SunColor = new Color(0.62f, 0.72f, 0.92f),
                        SunIntensity = 0.46f,
                        FillColor = new Color(0.95f, 0.80f, 0.62f),
                        FillIntensity = 0.48f,
                        WindowSpotColor = new Color(0.46f, 0.66f, 1.0f),
                        WindowSpotIntensity = 6.5f,
                        AmbientSky = new Color(0.46f, 0.44f, 0.48f),
                        AmbientEquator = new Color(0.40f, 0.34f, 0.30f),
                        AmbientGround = new Color(0.24f, 0.19f, 0.16f),
                        CameraBg = new Color(0.12f, 0.16f, 0.25f, 1f),
                        WindowBase = new Color(0.14f, 0.21f, 0.38f),
                        WindowEmission = new Color(0.18f, 0.29f, 0.54f) * 0.65f,
                        DeskLampIntensity = 2.35f,
                        DeskLampRange = 5.4f,
                        FairyLightIntensity = 1.95f,
                        FairyBulbEmission = 3.4f,
                        RainActive = true,
                        DustActive = false
                    };

                case DormMood.Morning:
                default:
                    return new MoodPreset
                    {
                        SunRotation = Quaternion.Euler(46f, 148f, 0f),
                        SunColor = new Color(1.0f, 0.94f, 0.84f),
                        SunIntensity = 1.35f,
                        FillColor = new Color(0.95f, 0.92f, 0.88f),
                        FillIntensity = 0.36f,
                        WindowSpotColor = new Color(1.0f, 0.95f, 0.80f),
                        WindowSpotIntensity = 6.5f,
                        AmbientSky = new Color(0.96f, 0.92f, 0.84f),
                        AmbientEquator = new Color(0.84f, 0.77f, 0.67f),
                        AmbientGround = new Color(0.56f, 0.46f, 0.36f),
                        CameraBg = new Color(0.93f, 0.89f, 0.82f, 1f),
                        WindowBase = new Color(0.68f, 0.84f, 0.98f),
                        WindowEmission = new Color(0.75f, 0.88f, 1.0f) * 0.75f,
                        DeskLampIntensity = 0.85f,
                        DeskLampRange = 2.8f,
                        FairyLightIntensity = 0.85f,
                        FairyBulbEmission = 2.2f,
                        RainActive = false,
                        DustActive = true
                    };
            }
        }
    }
}
