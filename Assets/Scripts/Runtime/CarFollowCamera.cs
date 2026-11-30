using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    /// <summary>
    /// Caméra de poursuite : se place derrière la voiture avec un léger amorti,
    /// et se rapproche quand un mur s'interpose.
    /// Clic droit maintenu + souris : tourner librement autour de la voiture (et regarder en hauteur)
    /// sans changer sa trajectoire ; molette : zoom. Au relâchement, la caméra revient derrière.
    /// </summary>
    public class CarFollowCamera : MonoBehaviour
    {
        public Transform target;
        public float distance = 6.5f;
        public float height = 2.4f;
        public float lookHeight = 1.1f;
        public float followSharpness = 12f;
        public float rotationSharpness = 5f;
        public float collisionRadius = 0.3f;
        [Tooltip("Calques que la caméra évite. La voiture est sur le calque Ignore Raycast.")]
        public LayerMask collisionMask = ~(1 << 2);

        [Header("Regard libre (clic droit)")]
        public float mouseSensitivity = 0.2f;
        public float minPitch = -35f, maxPitch = 80f;
        public float returnDelay = 0.8f, returnSharpness = 3f;

        float yaw, orbitYaw, orbitPitch, zoom = 1f, sinceRelease = 99f;
        public bool FreeLook { get; private set; }

        void Start()
        {
            if (target == null) return;
            yaw = target.eulerAngles.y;
            transform.position = DesiredPosition(out var look);
            transform.rotation = Quaternion.LookRotation(look - transform.position);
        }

        void LateUpdate()
        {
            if (target == null) return;

            float t = 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime);
            yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, t);

            // Regard libre : n'agit que sur la caméra, jamais sur la voiture
            var mouse = Mouse.current;
            FreeLook = mouse != null && mouse.rightButton.isPressed && Time.timeScale > 0f;
            if (FreeLook)
            {
                var delta = mouse.delta.ReadValue() * mouseSensitivity;
                orbitYaw += delta.x;
                float basePitch = BasePitch();
                orbitPitch = Mathf.Clamp(orbitPitch - delta.y, minPitch - basePitch, maxPitch - basePitch);
                sinceRelease = 0f;
            }
            else
            {
                sinceRelease += Time.unscaledDeltaTime;
                if (sinceRelease > returnDelay)
                {
                    float r = 1f - Mathf.Exp(-returnSharpness * Time.unscaledDeltaTime);
                    orbitYaw = Mathf.LerpAngle(orbitYaw, 0f, r);
                    orbitPitch = Mathf.Lerp(orbitPitch, 0f, r);
                }
            }
            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) zoom = Mathf.Clamp(zoom * (scroll > 0f ? 0.9f : 1.1f), 0.45f, 3f);
            }

            Vector3 desired = DesiredPosition(out var look);
            Vector3 dir = desired - look;
            float len = dir.magnitude;
            bool blocked = false;
            if (len > 0.01f && Physics.SphereCast(look, collisionRadius, dir / len, out var hit, len,
                    collisionMask, QueryTriggerInteraction.Ignore))
            {
                desired = look + dir / len * Mathf.Max(hit.distance, 0.8f);
                blocked = true;
            }

            bool orbiting = FreeLook || Mathf.Abs(orbitYaw) > 1f || Mathf.Abs(orbitPitch) > 1f;
            transform.position = blocked || orbiting
                ? desired
                : Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));
            transform.rotation = Quaternion.LookRotation(look - transform.position);
        }

        float BasePitch() => Mathf.Atan2(height - lookHeight, distance) * Mathf.Rad2Deg;

        Vector3 DesiredPosition(out Vector3 look)
        {
            look = target.position + Vector3.up * lookHeight;
            float dist = new Vector2(distance, height - lookHeight).magnitude * zoom;
            float pitch = BasePitch() + orbitPitch;
            return look + Quaternion.Euler(pitch, yaw + orbitYaw, 0f) * new Vector3(0f, 0f, -dist);
        }
    }
}
