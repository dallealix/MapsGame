using UnityEngine;

namespace MapsGame
{
    /// <summary>
    /// Caméra de poursuite : se place derrière la voiture avec un léger amorti,
    /// et se rapproche quand un mur s'interpose.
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

        float yaw;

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

            transform.position = blocked
                ? desired
                : Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followSharpness * Time.deltaTime));
            transform.rotation = Quaternion.LookRotation(look - transform.position);
        }

        Vector3 DesiredPosition(out Vector3 look)
        {
            look = target.position + Vector3.up * lookHeight;
            return look + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, height - lookHeight, -distance);
        }
    }
}
