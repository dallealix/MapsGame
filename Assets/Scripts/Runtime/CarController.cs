using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    /// <summary>
    /// Voiture à propulsion basée sur des WheelCollider.
    /// Les touches sont lues par position physique : sur un clavier AZERTY,
    /// Z/Q/S/D correspondent à W/A/S/D en QWERTY. Les flèches marchent aussi.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        [Header("Roues")]
        public WheelCollider frontLeft;
        public WheelCollider frontRight;
        public WheelCollider rearLeft;
        public WheelCollider rearRight;
        public Transform frontLeftVisual;
        public Transform frontRightVisual;
        public Transform rearLeftVisual;
        public Transform rearRightVisual;

        [Header("Moteur et freins")]
        public float motorTorque = 1000f;      // par roue arrière, en N·m
        [Tooltip("Transmission intégrale : part du couple envoyée aussi aux roues avant (rues très raides de San Francisco, Montmartre).")]
        [Range(0f, 1f)] public float frontTorqueShare = 0.7f;
        public float brakeTorque = 3500f;      // par roue
        public float handbrakeTorque = 8000f;  // roues arrière
        public float maxSpeedKmh = 140f;
        public float maxReverseKmh = 30f;
        public float rollingResistance = 60f;  // freinage léger sans accélérer
        [Tooltip("Antipatinage : réduit le couple quand la roue patine au-delà de ce glissement.")]
        public float tractionSlipLimit = 0.35f;

        [Header("Direction")]
        public float maxSteerAngle = 34f;
        public float steerAngleAtSpeed = 9f;   // angle max à 120 km/h
        public float steerSpeed = 3.5f;        // vitesse de rotation du volant

        [Header("Stabilité")]
        public Vector3 centerOfMass = new Vector3(0f, 0.4f, 0.05f);
        public float antiRollStiffness = 6000f;
        public float downforce = 40f;

        [Header("Éclairage")]
        public Light[] headlights;
        public Renderer[] frontLamps;
        public Renderer[] rearLamps;
        public Color headlightGlow = new Color(1f, 0.92f, 0.75f) * 4f;
        public Color tailGlow = new Color(1f, 0.05f, 0.02f) * 1.5f;
        public Color brakeGlow = new Color(1f, 0.05f, 0.02f) * 6f;

        Rigidbody body;
        bool lightsOn, autoLights, manualOverride;
        int lampState = -1;
        MaterialPropertyBlock mpb;
        float steerInput;
        float throttleInput;
        float brakeInput;
        bool handbrake;
        Vector3 spawnPosition;
        Quaternion spawnRotation;
        WheelFrictionCurve rearSidewaysBase;

        public bool IsGrounded => (frontLeft != null && frontLeft.isGrounded) || (rearLeft != null && rearLeft.isGrounded) || (rearRight != null && rearRight.isGrounded);
        public float SpeedKmh => body != null ? body.linearVelocity.magnitude * 3.6f : 0f;
        public float ForwardSpeed => body != null ? Vector3.Dot(body.linearVelocity, transform.forward) : 0f;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.centerOfMass = centerOfMass;
            frontLeft.ConfigureVehicleSubsteps(5f, 12, 15);
            rearSidewaysBase = rearLeft.sidewaysFriction;
            EnableEmission(frontLamps);
            EnableEmission(rearLamps);
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
        }

        /// <summary>Pilotage par script (tests automatiques, IA, replays) à la place du clavier.</summary>
        [System.NonSerialized] public bool externalInput;

        /// <summary>Rend la main au clavier.</summary>
        public void ReleaseInput()
        {
            externalInput = false;
            throttleInput = brakeInput = steerInput = 0f;
            handbrake = false;
        }

        public void SetInput(float throttle, float brake, float steer, bool handbrakeOn)
        {
            externalInput = true;
            throttleInput = Mathf.Clamp01(throttle);
            brakeInput = Mathf.Clamp01(brake);
            steerInput = Mathf.Clamp(steer, -1f, 1f);
            handbrake = handbrakeOn;
        }

        void Update()
        {
            UpdateWheelVisual(frontLeft, frontLeftVisual);
            UpdateWheelVisual(frontRight, frontRightVisual);
            UpdateWheelVisual(rearLeft, rearLeftVisual);
            UpdateWheelVisual(rearRight, rearRightVisual);

            var kb = Keyboard.current;
            if (kb == null || externalInput) return;

            float steerTarget = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) steerTarget -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) steerTarget += 1f;
            float rate = Mathf.Approximately(steerTarget, 0f) ? steerSpeed * 1.5f : steerSpeed;
            steerInput = Mathf.MoveTowards(steerInput, steerTarget, rate * Time.deltaTime);

            throttleInput = (kb.wKey.isPressed || kb.upArrowKey.isPressed) ? 1f : 0f;
            brakeInput = (kb.sKey.isPressed || kb.downArrowKey.isPressed) ? 1f : 0f;
            handbrake = kb.spaceKey.isPressed;

            if (kb.rKey.wasPressedThisFrame) ResetCar();
            if (kb.backspaceKey.wasPressedThisFrame) Respawn();
            if (kb.lKey.wasPressedThisFrame) { manualOverride = true; lightsOn = !lightsOn; }
        }

        void LateUpdate() => UpdateLamps();

        /// <summary>Allumage automatique des phares (appelé par le cycle jour/nuit). La touche L reprend la main.</summary>
        public void SetAutoLights(bool on)
        {
            if (on != autoLights) manualOverride = false; // un changement jour/nuit rend la main à l'automatique
            autoLights = on;
            if (!manualOverride) lightsOn = on;
        }

        void UpdateLamps()
        {
            bool braking = brakeInput > 0f && ForwardSpeed > 0.5f || handbrake;
            int state = (lightsOn ? 1 : 0) | (braking ? 2 : 0);
            if (state == lampState) return;
            lampState = state;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            if (headlights != null) foreach (var l in headlights) if (l != null) l.enabled = lightsOn;
            SetGlow(frontLamps, lightsOn ? headlightGlow : Color.black);
            SetGlow(rearLamps, braking ? brakeGlow : lightsOn ? tailGlow : Color.black);
        }

        static void EnableEmission(Renderer[] renderers)
        {
            if (renderers == null) return;
            foreach (var r in renderers)
                if (r != null) r.material.EnableKeyword("_EMISSION"); // instance propre à la voiture
        }

        void SetGlow(Renderer[] renderers, Color c)
        {
            if (renderers == null) return;
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_EmissionColor", c);
                r.SetPropertyBlock(mpb);
            }
        }

        void FixedUpdate()
        {
            float speedKmh = SpeedKmh;
            float fwd = ForwardSpeed;

            // Direction : l'angle diminue avec la vitesse
            float steerMax = Mathf.Lerp(maxSteerAngle, steerAngleAtSpeed, Mathf.Clamp01(speedKmh / 120f));
            float steer = steerInput * steerMax;
            frontLeft.steerAngle = steer;
            frontRight.steerAngle = steer;

            float motor = 0f;
            float brake = 0f;

            if (throttleInput > 0f)
            {
                if (fwd < -0.5f) brake = brakeTorque;                           // on recule : freiner d'abord
                else motor = motorTorque * throttleInput * Mathf.Clamp01(1f - speedKmh / maxSpeedKmh);
            }
            if (brakeInput > 0f)
            {
                if (fwd > 0.5f) brake = brakeTorque * brakeInput;                // on avance : freiner
                else if (throttleInput <= 0f)
                    motor = -motorTorque * 0.6f * brakeInput * Mathf.Clamp01(1f - speedKmh / maxReverseKmh);
            }
            if (throttleInput <= 0f && brakeInput <= 0f) brake = rollingResistance;

            rearLeft.motorTorque = TractionControl(rearLeft, motor);
            rearRight.motorTorque = TractionControl(rearRight, motor);
            frontLeft.motorTorque = TractionControl(frontLeft, motor * frontTorqueShare);
            frontRight.motorTorque = TractionControl(frontRight, motor * frontTorqueShare);
            frontLeft.brakeTorque = brake;
            frontRight.brakeTorque = brake;

            float rearBrake = handbrake ? handbrakeTorque : brake;
            rearLeft.brakeTorque = rearBrake;
            rearRight.brakeTorque = rearBrake;
            if (handbrake) { rearLeft.motorTorque = 0f; rearRight.motorTorque = 0f; }

            // Le frein à main réduit l'adhérence latérale arrière (glisse)
            var side = rearSidewaysBase;
            if (handbrake) side.stiffness = rearSidewaysBase.stiffness * 0.55f;
            rearLeft.sidewaysFriction = side;
            rearRight.sidewaysFriction = side;

            ApplyAntiRoll(frontLeft, frontRight);
            ApplyAntiRoll(rearLeft, rearRight);

            body.AddForce(-transform.up * downforce * body.linearVelocity.magnitude);
        }

        float TractionControl(WheelCollider wheel, float torque)
        {
            if (torque == 0f || !wheel.GetGroundHit(out var hit)) return torque;
            float slip = Mathf.Abs(hit.forwardSlip);
            if (slip <= tractionSlipLimit) return torque;
            return torque * Mathf.Clamp01(1f - (slip - tractionSlipLimit) * 2.5f);
        }

        void ApplyAntiRoll(WheelCollider left, WheelCollider right)
        {
            float travelL = 1f, travelR = 1f;
            bool groundedL = left.GetGroundHit(out var hitL);
            bool groundedR = right.GetGroundHit(out var hitR);
            if (groundedL)
                travelL = (-left.transform.InverseTransformPoint(hitL.point).y - left.radius) / left.suspensionDistance;
            if (groundedR)
                travelR = (-right.transform.InverseTransformPoint(hitR.point).y - right.radius) / right.suspensionDistance;

            float force = (travelL - travelR) * antiRollStiffness;
            if (groundedL) body.AddForceAtPosition(left.transform.up * -force, left.transform.position);
            if (groundedR) body.AddForceAtPosition(right.transform.up * force, right.transform.position);
        }

        static void UpdateWheelVisual(WheelCollider col, Transform visual)
        {
            if (col == null || visual == null) return;
            col.GetWorldPose(out var pos, out var rot);
            visual.SetPositionAndRotation(pos, rot);
        }

        /// <summary>Remet la voiture sur ses roues à l'endroit où elle se trouve.</summary>
        public void ResetCar()
        {
            var yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Teleport(transform.position + Vector3.up * 1.5f, yaw);
        }

        /// <summary>Renvoie la voiture au point de départ.</summary>
        public void Respawn() => Teleport(spawnPosition, spawnRotation);

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = position;
            body.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
