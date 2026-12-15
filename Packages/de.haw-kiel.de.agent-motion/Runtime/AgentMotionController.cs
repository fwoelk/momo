using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace AgentMotion
{
    public enum MotionMode
    {
        Fixed,
        RelativeToUser,
        Intelligent
    }

    [Serializable]
    public struct PlanarSettings
    {
        [Tooltip("Critically damped smoothing duration in seconds.")]
        public float smoothTime;

        [Tooltip("Deadband threshold in meters for sub-millimeter noise rejection.")]
        public float deadband;

        [Tooltip("Teleportation snap threshold in meters.")]
        public float teleportThreshold;

        [Tooltip("Whether the agent also matches user horizontal yaw rotation.")]
        public bool followUserYaw;

        public static PlanarSettings Default => new PlanarSettings
        {
            smoothTime = 0.30f,
            deadband = 0.002f,
            teleportThreshold = 1.50f,
            followUserYaw = false
        };
    }

    [Serializable]
    public struct IntelligentSettings
    {
        [Tooltip("Desired social follow distance from the user in meters.")]
        public float socialDistance;

        [Tooltip("Horizontal angle in degrees off user forward gaze (positive is rightward).")]
        public float gazeOffsetAngle;

        [Tooltip("Distance threshold to begin reaction debounce timer.")]
        public float hysteresisDistance;

        [Tooltip("Yaw angle threshold to begin reaction debounce timer.")]
        public float hysteresisAngle;

        [Tooltip("Debounce duration required before resteeering begins.")]
        public float hysteresisDuration;

        [Tooltip("Emergency distance that bypasses the reaction delay.")]
        public float emergencyLeashDistance;

        [Tooltip("Maximum steering velocity in meters per second.")]
        public float maxSpeed;

        [Tooltip("Maximum steering acceleration in m/s^2.")]
        public float maxAcceleration;

        [Tooltip("Radius at which deceleration begins.")]
        public float slowingRadius;

        [Tooltip("Radius at which velocity halts.")]
        public float stopRadius;

        [Tooltip("Maximum angular rotation speed toward user in degrees/sec.")]
        public float maxAngularSpeed;

        public static IntelligentSettings Default => new IntelligentSettings
        {
            socialDistance = 1.30f,
            gazeOffsetAngle = 25.0f,
            hysteresisDistance = 0.50f,
            hysteresisAngle = 45.0f,
            hysteresisDuration = 1.50f,
            emergencyLeashDistance = 2.00f,
            maxSpeed = 1.30f,
            maxAcceleration = 2.00f,
            slowingRadius = 0.80f,
            stopRadius = 0.03f,
            maxAngularSpeed = 90.0f
        };
    }

    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(XRGrabInteractable))]
    [RequireComponent(typeof(Rigidbody))]
    public class AgentMotionController : MonoBehaviour
    {
        [SerializeField] private MotionMode _currentMode = MotionMode.Fixed;
        [SerializeField] private Transform _userCamera;
        [SerializeField] private PlanarSettings _planarSettings = PlanarSettings.Default;
        [SerializeField] private IntelligentSettings _intelligentSettings = IntelligentSettings.Default;

        private Rigidbody _rigidbody;
        private XRGrabInteractable _grabInteractable;
        private bool _isGrabbed;
        private bool _isSubscribed;

        private Vector3 _worldAnchorPosition;
        private Quaternion _worldAnchorRotation;

        private Vector3 _planarOffset;
        private float _lockedElevation;
        private Quaternion _relativeRotation;
        private Vector3 _dampVelocity;
        private Vector3 _filteredTarget;

        private Vector3 _intelligentVelocity;
        private Vector3 _lastAnchorUserPos;
        private Vector3 _lastAnchorUserForward = Vector3.forward;
        private Vector3 _activeDestination;
        private float _hysteresisTimer;

        public MotionMode CurrentMode => _currentMode;
        public bool IsGrabbed => _isGrabbed;
        public Vector3 TargetAnchor => ComputeTargetAnchor();
        public Vector3 ActiveDestination => _activeDestination;
        public Vector3 Velocity => _intelligentVelocity;
        public float HysteresisTimer => _hysteresisTimer;

        public Transform UserCamera
        {
            get => _userCamera;
            set
            {
                _userCamera = value;
                RecalibrateAnchor();
            }
        }

        public PlanarSettings PlanarSettings
        {
            get => _planarSettings;
            set
            {
                _planarSettings = value;
                RecalibrateAnchor();
            }
        }

        public IntelligentSettings IntelligentSettings
        {
            get => _intelligentSettings;
            set => _intelligentSettings = value;
        }

        public event Action<MotionMode> OnModeChanged;
        public event Action OnGrabbed;
        public event Action OnReleased;

        public void Awake()
        {
            EnsureComponents();
            _worldAnchorPosition = transform.position;
            _worldAnchorRotation = transform.rotation;
            _lockedElevation = transform.position.y;
            _filteredTarget = transform.position;
            _dampVelocity = Vector3.zero;
            _activeDestination = transform.position;
            _lastAnchorUserPos = transform.position;
        }

        public void Start()
        {
            if (_userCamera == null && Camera.main != null)
            {
                _userCamera = Camera.main.transform;
                RecalibrateAnchor();
            }

            if (_currentMode == MotionMode.Intelligent && _userCamera != null)
            {
                RecalibrateAnchor();
            }
        }

        public void OnEnable()
        {
            EnsureComponents();
            if (_grabInteractable != null && !_isSubscribed)
            {
                _grabInteractable.firstSelectEntered.AddListener(OnFirstSelectEntered);
                _grabInteractable.lastSelectExited.AddListener(OnLastSelectExited);
                _isSubscribed = true;
            }
        }

        public void OnDisable()
        {
            if (_grabInteractable != null && _isSubscribed)
            {
                _grabInteractable.firstSelectEntered.RemoveListener(OnFirstSelectEntered);
                _grabInteractable.lastSelectExited.RemoveListener(OnLastSelectExited);
                _isSubscribed = false;
            }
        }

        private void EnsureComponents()
        {
            if (_rigidbody == null)
            {
                _rigidbody = GetComponent<Rigidbody>();
            }

            if (_grabInteractable == null)
            {
                _grabInteractable = GetComponent<XRGrabInteractable>();
            }

            if (_grabInteractable != null)
            {
                _grabInteractable.trackRotation = false;
                _grabInteractable.matchAttachRotation = false;

                if (_grabInteractable.attachTransform == null)
                {
                    var handle = transform.Find("Handle");
                    if (handle != null)
                    {
                        _grabInteractable.attachTransform = handle;
                    }
                }
            }
        }

        private void OnFirstSelectEntered(SelectEnterEventArgs args)
        {
            _isGrabbed = true;
            OnGrabbed?.Invoke();
        }

        private void OnLastSelectExited(SelectExitEventArgs args)
        {
            _isGrabbed = false;

            if (_rigidbody != null)
            {
                _rigidbody.linearVelocity = Vector3.zero;
                _rigidbody.angularVelocity = Vector3.zero;
            }

            // Ensure the agent faces the user upon release before caching the anchor
            if (_userCamera == null && Camera.main != null)
            {
                _userCamera = Camera.main.transform;
            }
            if (_userCamera != null)
            {
                AlignTowardUser(0f, instant: true);
            }

            RecalibrateAnchor();
            OnReleased?.Invoke();
        }

        public void SetMode(MotionMode mode)
        {
            bool modeChanged = (_currentMode != mode);
            _currentMode = mode;
            RecalibrateAnchor();

            if (modeChanged)
            {
                OnModeChanged?.Invoke(mode);
            }
        }

        public static Quaternion ExtractPlanarYaw(Quaternion rotation)
        {
            float sqrNorm = rotation.y * rotation.y + rotation.w * rotation.w;
            if (sqrNorm < 0.000001f)
            {
                return Quaternion.identity;
            }

            float invNorm = 1.0f / Mathf.Sqrt(sqrNorm);
            return new Quaternion(0f, rotation.y * invNorm, 0f, rotation.w * invNorm);
        }

        public Vector3 CalculatePlanarTarget()
        {
            if (_userCamera == null) return transform.position;

            Vector3 userPos = _userCamera.position;
            Vector3 offset;
            if (_planarSettings.followUserYaw)
            {
                Quaternion userYaw = ExtractPlanarYaw(_userCamera.rotation);
                offset = userYaw * _planarOffset;
            }
            else
            {
                offset = _planarOffset;
            }

            return new Vector3(userPos.x + offset.x, _lockedElevation, userPos.z + offset.z);
        }

        public void SnapToTarget()
        {
            if (_currentMode == MotionMode.Fixed)
            {
                transform.position = _worldAnchorPosition;
                transform.rotation = _worldAnchorRotation;
            }
            else if (_currentMode == MotionMode.RelativeToUser)
            {
                if (_userCamera != null)
                {
                    Vector3 rawTarget = CalculatePlanarTarget();
                    transform.position = rawTarget;
                    _filteredTarget = rawTarget;
                    _dampVelocity = Vector3.zero;

                    ApplyPlanarYawRotation();
                }
            }
            else if (_currentMode == MotionMode.Intelligent)
            {
                if (_userCamera != null)
                {
                    Vector3 targetPos = ComputeTargetAnchor();
                    transform.position = targetPos;
                    _activeDestination = targetPos;
                    _intelligentVelocity = Vector3.zero;
                    _lastAnchorUserPos = _userCamera.position;
                    _lastAnchorUserForward = GetUserPlanarForward();
                    _hysteresisTimer = 0f;

                    Vector3 toUser = _userCamera.position - transform.position;
                    if (toUser.sqrMagnitude > 1e-6f)
                    {
                        Quaternion lookRot = Quaternion.LookRotation(toUser.normalized, Vector3.up);
                        transform.rotation = SanitizeFacingRotation(lookRot);
                    }
                }
            }
        }

        private void RecalibrateAnchor()
        {
            switch (_currentMode)
            {
                case MotionMode.Fixed:
                    _worldAnchorPosition = transform.position;
                    _worldAnchorRotation = transform.rotation;
                    break;

                case MotionMode.RelativeToUser:
                    if (_userCamera != null)
                    {
                        Vector3 agentPos = transform.position;
                        Vector3 userPos = _userCamera.position;
                        _lockedElevation = agentPos.y;

                        Vector3 delta = new Vector3(agentPos.x - userPos.x, 0f, agentPos.z - userPos.z);
                        Quaternion userYaw = ExtractPlanarYaw(_userCamera.rotation);

                        if (_planarSettings.followUserYaw)
                        {
                            _planarOffset = Quaternion.Inverse(userYaw) * delta;
                            _relativeRotation = Quaternion.Inverse(userYaw) * transform.rotation;
                        }
                        else
                        {
                            _planarOffset = delta;
                            _worldAnchorRotation = transform.rotation;
                        }

                        _filteredTarget = agentPos;
                        _dampVelocity = Vector3.zero;
                    }
                    break;

                case MotionMode.Intelligent:
                    _intelligentVelocity = Vector3.zero;
                    _hysteresisTimer = 0f;
                    if (_userCamera != null)
                    {
                        _lastAnchorUserPos = _userCamera.position;
                        _lastAnchorUserForward = GetUserPlanarForward();
                        _activeDestination = ComputeTargetAnchor();
                    }
                    else
                    {
                        _activeDestination = transform.position;
                    }
                    break;
            }
        }

        public Vector3 ComputeTargetAnchor()
        {
            if (_userCamera == null) return transform.position;

            Vector3 userPos = _userCamera.position;
            Vector3 planarForward = GetUserPlanarForward();
            Quaternion rotation = Quaternion.AngleAxis(_intelligentSettings.gazeOffsetAngle, Vector3.up);
            Vector3 offset = rotation * planarForward * _intelligentSettings.socialDistance;
            return new Vector3(userPos.x + offset.x, userPos.y, userPos.z + offset.z);
        }

        private Vector3 GetUserPlanarForward()
        {
            if (_userCamera == null) return Vector3.forward;
            Vector3 forward = _userCamera.forward;
            Vector3 planar = new Vector3(forward.x, 0f, forward.z);
            if (planar.sqrMagnitude < 1e-6f)
            {
                return Vector3.forward;
            }
            return planar.normalized;
        }

        public void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                dt = Application.isPlaying ? 0f : 1f / 60f;
            }

            UpdateMotion(dt);
        }

        public void UpdateMotion(float deltaTime)
        {
            if (_userCamera == null && Camera.main != null)
            {
                _userCamera = Camera.main.transform;
            }

            if (_isGrabbed)
            {
                // While being moved manually with the handle, continuously face user camera so chat window remains visible and readable
                if (_userCamera != null)
                {
                    AlignTowardUser(deltaTime, instant: true);
                }
                return;
            }

            switch (_currentMode)
            {
                case MotionMode.Fixed:
                    transform.position = _worldAnchorPosition;
                    transform.rotation = _worldAnchorRotation;
                    break;

                case MotionMode.RelativeToUser:
                    if (_userCamera == null) break;

                    Vector3 rawTarget = CalculatePlanarTarget();
                    float distanceToCurrent = Vector3.Distance(rawTarget, transform.position);

                    if (distanceToCurrent > _planarSettings.teleportThreshold)
                    {
                        transform.position = rawTarget;
                        _dampVelocity = Vector3.zero;
                        _filteredTarget = rawTarget;
                    }
                    else
                    {
                        float distanceToFiltered = Vector3.Distance(rawTarget, _filteredTarget);
                        if (distanceToFiltered > _planarSettings.deadband)
                        {
                            _filteredTarget = rawTarget;
                        }

                        if (Vector3.Distance(_filteredTarget, transform.position) <= _planarSettings.deadband && _dampVelocity.sqrMagnitude < 0.0001f)
                        {
                            _dampVelocity = Vector3.zero;
                        }
                        else
                        {
                            transform.position = Vector3.SmoothDamp(
                                current: transform.position,
                                target: _filteredTarget,
                                currentVelocity: ref _dampVelocity,
                                smoothTime: _planarSettings.smoothTime,
                                maxSpeed: Mathf.Infinity,
                                deltaTime: deltaTime
                            );
                        }
                    }

                    ApplyPlanarYawRotation();
                    break;

                case MotionMode.Intelligent:
                    UpdateIntelligentMode(deltaTime);
                    break;
            }
        }

        private void UpdateIntelligentMode(float deltaTime)
        {
            if (_userCamera == null || deltaTime <= 0f) return;

            Vector3 userPos = _userCamera.position;
            Vector3 userPlanarPos = new Vector3(userPos.x, 0f, userPos.z);
            Vector3 lastAnchorPlanarPos = new Vector3(_lastAnchorUserPos.x, 0f, _lastAnchorUserPos.z);
            float displacement = Vector3.Distance(userPlanarPos, lastAnchorPlanarPos);

            Vector3 currentPlanarForward = GetUserPlanarForward();
            float yawDeviation = Vector3.Angle(currentPlanarForward, _lastAnchorUserForward);

            float distToAgent = Vector3.Distance(userPos, transform.position);

            bool thresholdExceeded = (displacement >= _intelligentSettings.hysteresisDistance) ||
                                     (yawDeviation >= _intelligentSettings.hysteresisAngle);

            bool triggerUpdate = false;

            if (distToAgent > _intelligentSettings.emergencyLeashDistance)
            {
                triggerUpdate = true;
            }
            else if (thresholdExceeded)
            {
                _hysteresisTimer += deltaTime;
                if (_hysteresisTimer >= _intelligentSettings.hysteresisDuration)
                {
                    triggerUpdate = true;
                }
            }
            else
            {
                _hysteresisTimer = 0f;
            }

            if (triggerUpdate)
            {
                _activeDestination = ComputeTargetAnchor();
                _lastAnchorUserPos = userPos;
                _lastAnchorUserForward = currentPlanarForward;
                _hysteresisTimer = 0f;
            }

            // Reynolds 3D arrival steering
            Vector3 toDest = _activeDestination - transform.position;
            float r = toDest.magnitude;

            if (r <= _intelligentSettings.stopRadius)
            {
                _intelligentVelocity = Vector3.zero;
            }
            else
            {
                float decelerationDistance = Mathf.Max(0.001f, _intelligentSettings.slowingRadius - _intelligentSettings.stopRadius);
                float s = Mathf.Clamp01((r - _intelligentSettings.stopRadius) / decelerationDistance);
                float vDesired = _intelligentSettings.maxSpeed * (3f * s * s - 2f * s * s * s);
                Vector3 desiredVelocity = (toDest / r) * vDesired;

                Vector3 steerForce = desiredVelocity - _intelligentVelocity;
                float maxStep = _intelligentSettings.maxAcceleration * deltaTime;
                Vector3 clippedSteerForce = Vector3.ClampMagnitude(steerForce, maxStep);

                _intelligentVelocity += clippedSteerForce;
                _intelligentVelocity = Vector3.ClampMagnitude(_intelligentVelocity, _intelligentSettings.maxSpeed);

                transform.position += _intelligentVelocity * deltaTime;
            }

            // Facing & roll lock
            AlignTowardUser(deltaTime, instant: false);
        }

        private void AlignTowardUser(float deltaTime, bool instant = false)
        {
            if (_userCamera == null) return;

            Vector3 lookDir = _userCamera.position - transform.position;
            if (lookDir.sqrMagnitude > 1e-6f)
            {
                Quaternion targetLookRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                Quaternion targetSanitizedRot = SanitizeFacingRotation(targetLookRot);

                if (instant)
                {
                    transform.rotation = targetSanitizedRot;
                }
                else
                {
                    Quaternion newRot = Quaternion.RotateTowards(transform.rotation, targetSanitizedRot, _intelligentSettings.maxAngularSpeed * deltaTime);
                    transform.rotation = SanitizeFacingRotation(newRot);
                }
            }
        }

        private void ApplyPlanarYawRotation()
        {
            if (_planarSettings.followUserYaw && _userCamera != null)
            {
                Quaternion userYaw = ExtractPlanarYaw(_userCamera.rotation);
                transform.rotation = userYaw * _relativeRotation;
            }
            else
            {
                transform.rotation = _worldAnchorRotation;
            }
        }

        private static float NormalizePitch(float pitch)
        {
            return pitch > 180f ? pitch - 360f : pitch;
        }

        private static Quaternion SanitizeFacingRotation(Quaternion lookRotation)
        {
            Vector3 euler = lookRotation.eulerAngles;
            float pitch = Mathf.Clamp(NormalizePitch(euler.x), -25f, 25f);
            return Quaternion.Euler(pitch, euler.y, 0f);
        }
    }
}
