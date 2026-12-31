using UnityEngine;

namespace CozyFocus.Gameplay
{
    /// <summary>
    /// Applies a smooth procedural seated pose on Humanoid bones in LateUpdate
    /// whenever ClickToMoveController.IsSeated is true (for character packs that
    /// only ship Idle/Walk clips without a dedicated Sit animation).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class SeatedPoseController : MonoBehaviour
    {
        [SerializeField] private ClickToMoveController playerController;
        [SerializeField] private Animator targetAnimator;
        [SerializeField] private bool alwaysSeated;
        [SerializeField] private float blendSpeed = 10f;

        [Header("Procedural Sit Angles (Degrees)")]
        [SerializeField] private float thighForwardAngle = -84f;
        [SerializeField] private float kneeBendAngle = 82f;
        [SerializeField] private float upperArmForwardAngle = -48f;
        [SerializeField] private float upperArmInwardAngle = 12f;
        [SerializeField] private float forearmLiftAngle = -24f;
        [SerializeField] private float spineForwardLean = 8f;

        private float _sitWeight;
        private Transform _spine;
        private Transform _leftUpperLeg;
        private Transform _rightUpperLeg;
        private Transform _leftLowerLeg;
        private Transform _rightLowerLeg;
        private Transform _leftUpperArm;
        private Transform _rightUpperArm;
        private Transform _leftLowerArm;
        private Transform _rightLowerArm;
        private bool _bonesResolved;
        private bool _hasStudyingParam;
        private AnimatorCullingMode _savedCullingMode;
        private bool _overrodeCullingMode;
        private Renderer[] _cachedRenderers = System.Array.Empty<Renderer>();
        private static readonly int HashIsStudying = Animator.StringToHash("IsStudying");

        private void Awake()
        {
            if (playerController == null)
                playerController = GetComponent<ClickToMoveController>();
            if (targetAnimator == null)
                targetAnimator = GetComponentInChildren<Animator>(true);
            _cachedRenderers = GetComponentsInChildren<Renderer>(true);
        }

        private void OnEnable()
        {
            if (alwaysSeated)
                EnsureActiveCulling();
        }

        private void OnDisable()
        {
            RestoreCullingMode();
        }

        private bool IsVisibleForRemoteCulling()
        {
            if (!alwaysSeated || !Application.isPlaying || _cachedRenderers == null || _cachedRenderers.Length == 0)
                return true;

            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                Renderer r = _cachedRenderers[i];
                if (r != null && r.isVisible)
                    return true;
            }

            return false;
        }

        private bool EnsureActiveCulling()
        {
            if (targetAnimator == null)
                targetAnimator = GetComponentInChildren<Animator>(true);
            if (targetAnimator == null || !targetAnimator.isActiveAndEnabled || targetAnimator.runtimeAnimatorController == null)
                return false;

            if (!_overrodeCullingMode)
            {
                _savedCullingMode = targetAnimator.cullingMode;
                _overrodeCullingMode = true;
            }

            // Remote seated avatars only need transform updates when visible to the camera.
            AnimatorCullingMode desiredMode = (alwaysSeated && _cachedRenderers != null && _cachedRenderers.Length > 0)
                ? AnimatorCullingMode.CullUpdateTransforms
                : AnimatorCullingMode.AlwaysAnimate;

            if (targetAnimator.cullingMode != desiredMode)
            {
                targetAnimator.cullingMode = desiredMode;
                return false; // Wait until next frame so Animator evaluates transforms cleanly
            }

            return true;
        }

        private void RestoreCullingMode()
        {
            if (_overrodeCullingMode && targetAnimator != null)
            {
                targetAnimator.cullingMode = _savedCullingMode;
                _overrodeCullingMode = false;
            }
        }

        private void ResolveBones()
        {
            if (_bonesResolved) return;
            if (targetAnimator == null)
                targetAnimator = GetComponentInChildren<Animator>(true);
            if (targetAnimator == null || !targetAnimator.isHuman)
                return;

            _spine = targetAnimator.GetBoneTransform(HumanBodyBones.Spine);
            _leftUpperLeg = targetAnimator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            _rightUpperLeg = targetAnimator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            _leftLowerLeg = targetAnimator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
            _rightLowerLeg = targetAnimator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
            _leftUpperArm = targetAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _rightUpperArm = targetAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _leftLowerArm = targetAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _rightLowerArm = targetAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);

            _hasStudyingParam = false;
            if (targetAnimator.runtimeAnimatorController != null)
            {
                AnimatorControllerParameter[] parameters = targetAnimator.parameters;
                for (int i = 0; i < parameters.Length; i++)
                {
                    if (parameters[i].nameHash == HashIsStudying && parameters[i].type == AnimatorControllerParameterType.Bool)
                    {
                        _hasStudyingParam = true;
                        break;
                    }
                }
            }

            _bonesResolved = true;
        }

        private void LateUpdate()
        {
            bool seated = alwaysSeated || (playerController != null && playerController.IsSeated);
            float target = seated ? 1f : 0f;
            _sitWeight = alwaysSeated ? 1f : Mathf.MoveTowards(_sitWeight, target, Time.deltaTime * blendSpeed);
            if (_sitWeight <= 0.001f)
            {
                RestoreCullingMode();
                return;
            }

            if (!EnsureActiveCulling())
                return;

            if (alwaysSeated && !IsVisibleForRemoteCulling())
                return;

            ResolveBones();
            if (!_bonesResolved) return;

            float w = Mathf.SmoothStep(0f, 1f, _sitWeight);
            Vector3 rightAxis = transform.right;
            Vector3 upAxis = transform.up;

            float spineExtra = 0f;
            float armExtra = 0f;
            if (!alwaysSeated && _hasStudyingParam && targetAnimator != null && _sitWeight > 0.9f && targetAnimator.GetBool(HashIsStudying))
            {
                spineExtra = Mathf.Sin(Time.time * 2.2f) * 1.2f;
                armExtra = Mathf.Sin(Time.time * 3.1f) * 1.8f;
            }

            // Gentle forward study lean
            ApplyWorldAxisRotation(_spine, rightAxis, (spineForwardLean + spineExtra) * w);

            // Legs: bend thighs forward to rest on chair seat, drop calves naturally downward
            ApplyWorldAxisRotation(_leftUpperLeg, rightAxis, thighForwardAngle * w);
            ApplyWorldAxisRotation(_rightUpperLeg, rightAxis, thighForwardAngle * w);
            ApplyWorldAxisRotation(_leftLowerLeg, rightAxis, kneeBendAngle * w);
            ApplyWorldAxisRotation(_rightLowerLeg, rightAxis, kneeBendAngle * w);

            // Arms: reach slightly forward & inward toward the laptop on the desk
            ApplyWorldAxisRotation(_leftUpperArm, rightAxis, upperArmForwardAngle * w);
            ApplyWorldAxisRotation(_leftUpperArm, upAxis, upperArmInwardAngle * w);
            ApplyWorldAxisRotation(_rightUpperArm, rightAxis, upperArmForwardAngle * w);
            ApplyWorldAxisRotation(_rightUpperArm, upAxis, -upperArmInwardAngle * w);

            ApplyWorldAxisRotation(_leftLowerArm, rightAxis, (forearmLiftAngle + armExtra) * w);
            ApplyWorldAxisRotation(_rightLowerArm, rightAxis, (forearmLiftAngle - armExtra) * w);
        }

        private static void ApplyWorldAxisRotation(Transform bone, Vector3 worldAxis, float degrees)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.01f) return;
            bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }
    }
}
