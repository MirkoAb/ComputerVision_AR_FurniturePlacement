using ARInterior.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace ARInterior.AR
{
    /// <summary>
    /// Drives the AR camera rotation from the TrackedPoseDriver's rotation action and corrects a pose that arrives rolled
    /// by a multiple of 90° against the portrait screen. On some iOS / ARKit combinations the device rotation is reported
    /// in the sensor's native landscape orientation (diagnostics showed roll ≈ −90° with the phone upright), which drew
    /// horizontal planes vertically and made content slide when the phone turned. The correction is measured against the
    /// gravity sensor while the phone is held reasonably upright, stays 0° where the platform is already correct (ARCore),
    /// and the TrackedPoseDriver keeps driving the position.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public sealed class ARPoseOrientationCorrector : MonoBehaviour
    {
        [SerializeField] TrackedPoseDriver m_Driver;
        [Tooltip("Seconds a new correction must be measured consistently before it is applied.")]
        [SerializeField, Range(0.1f, 2f)] float m_StableTime = 0.4f;

        float m_Correction;
        float m_Candidate = float.NaN;
        float m_CandidateSince;
        bool m_HasMeasured;

        public float CorrectionDegrees => m_Correction;
        public bool HasMeasured => m_HasMeasured;
        public bool GravityAvailable => GravitySensor.current != null && GravitySensor.current.enabled;

        public void Configure(TrackedPoseDriver driver) => m_Driver = driver;

        void Awake()
        {
            if (m_Driver == null)
                m_Driver = GetComponent<TrackedPoseDriver>();
        }

        void OnEnable()
        {
            if (m_Driver != null)
                m_Driver.trackingType = TrackedPoseDriver.TrackingType.PositionOnly;
            if (GravitySensor.current != null && !GravitySensor.current.enabled)
                InputSystem.EnableDevice(GravitySensor.current);
            Application.onBeforeRender += OnBeforeRender;
        }

        void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
            if (m_Driver != null)
                m_Driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        }

        void Update()
        {
            if (TryReadRawRotation(out var raw))
                Calibrate(raw);
            Apply();
        }

        [BeforeRenderOrder(1000)]
        void OnBeforeRender() => Apply();

        bool TryReadRawRotation(out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var action = m_Driver != null ? m_Driver.rotationInput.action : null;
            if (action == null || action.activeControl == null && action.controls.Count == 0)
                return false;
            if (!action.enabled)
                action.Enable();
            rotation = action.ReadValue<Quaternion>();
            // An unbound or idle control reads as (0,0,0,0).
            return rotation.x != 0f || rotation.y != 0f || rotation.z != 0f || rotation.w != 0f;
        }

        void Calibrate(Quaternion rawLocal)
        {
            var gravitySensor = GravitySensor.current;
            if (gravitySensor == null || !gravitySensor.enabled)
                return;
            if (!OrientationMath.TryDeviceRollFromGravity(gravitySensor.gravity.ReadValue(), out var deviceRoll))
                return;

            var parent = transform.parent;
            var rawWorld = parent != null ? parent.rotation * rawLocal : rawLocal;
            if (!OrientationMath.TryComputeCorrection(OrientationMath.Roll(rawWorld), OrientationMath.Pitch(rawWorld),
                    deviceRoll, out var correction))
                return;

            if (Mathf.Approximately(correction, m_Correction))
            {
                m_Candidate = float.NaN;
                m_HasMeasured = true;
                return;
            }

            if (!Mathf.Approximately(correction, m_Candidate))
            {
                m_Candidate = correction;
                m_CandidateSince = Time.unscaledTime;
                return;
            }

            if (Time.unscaledTime - m_CandidateSince < m_StableTime)
                return;

            Debug.Log($"[ARInterior] Camera pose roll correction: {m_Correction}° -> {correction}° (camera roll measured against gravity)", this);
            m_Correction = correction;
            m_Candidate = float.NaN;
            m_HasMeasured = true;
        }

        void Apply()
        {
            if (!TryReadRawRotation(out var raw))
                return;
            transform.localRotation = raw * Quaternion.AngleAxis(m_Correction, Vector3.forward);
        }
    }
}
