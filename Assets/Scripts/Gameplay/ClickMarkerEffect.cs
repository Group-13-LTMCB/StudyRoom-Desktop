using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Displays an animated cozy ring marker on the ground at the clicked walk destination.
    /// </summary>
    public class ClickMarkerEffect : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float duration = 0.85f;
        [SerializeField] private float startScale = 0.22f;
        [SerializeField] private float endScale = 0.52f;
        [SerializeField] private float yOffset = 0.03f;

        private float _timer;
        private bool _active;
        private Material _mat;
        private Color _baseColor = new Color(1f, 0.96f, 0.72f, 0.92f);

        private void Awake()
        {
            var r = GetComponentInChildren<Renderer>();
            if (r != null)
            {
                _mat = r.material;
                if (_mat.HasProperty("_BaseColor"))
                    _baseColor = _mat.GetColor("_BaseColor");
            }
            if (!_active)
                gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_mat != null)
            {
                if (Application.isPlaying) Destroy(_mat);
                else DestroyImmediate(_mat);
                _mat = null;
            }
        }

        public void ShowAt(Vector3 worldPos)
        {
            transform.position = worldPos + new Vector3(0f, yOffset, 0f);
            transform.localScale = new Vector3(startScale, 1f, startScale);
            _timer = 0f;
            _active = true;
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            _active = false;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!_active) return;

            if (duration <= 0f)
            {
                Hide();
                return;
            }

            _timer += Time.deltaTime;
            float t = Mathf.Clamp01(_timer / duration);
            float easeOut = 1f - (1f - t) * (1f - t);

            float s = Mathf.Lerp(startScale, endScale, easeOut);
            transform.localScale = new Vector3(s, 1f, s);

            if (_mat != null && _mat.HasProperty("_BaseColor"))
            {
                Color c = _baseColor;
                c.a = _baseColor.a * (1f - t);
                _mat.SetColor("_BaseColor", c);
            }

            if (t >= 1f)
                Hide();
        }
    }
}
