using UnityEngine;

namespace CozyFocus.UI
{
    /// <summary>
    /// Rotates the GameObject so it always faces the active camera.
    /// Works in both edit mode and play mode.
    /// </summary>
    [ExecuteAlways]
    public class BillboardUI : MonoBehaviour
    {
        [SerializeField] private bool matchCameraRotation = true;

        private Transform cachedCamTransform;

        private void Start()
        {
            CacheCamera();
        }

        private void LateUpdate()
        {
            if (cachedCamTransform == null)
            {
                CacheCamera();
                if (cachedCamTransform == null) return;
            }

            if (matchCameraRotation)
            {
                transform.rotation = cachedCamTransform.rotation;
            }
            else
            {
                Vector3 dir = transform.position - cachedCamTransform.position;
                if (dir.sqrMagnitude > 0.001f)
                {
                    transform.rotation = Quaternion.LookRotation(dir);
                }
            }
        }

        private void CacheCamera()
        {
            if (Camera.main != null)
            {
                cachedCamTransform = Camera.main.transform;
            }
#if UNITY_EDITOR
            else if (!Application.isPlaying && UnityEditor.SceneView.lastActiveSceneView != null)
            {
                var sceneCam = UnityEditor.SceneView.lastActiveSceneView.camera;
                if (sceneCam != null)
                {
                    cachedCamTransform = sceneCam.transform;
                }
            }
#endif
        }
    }
}
