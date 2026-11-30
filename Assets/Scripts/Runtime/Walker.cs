using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    /// <summary>
    /// Piéton à la troisième personne : Z/S (W/S) avancer/reculer, Q/D (A/D) tourner,
    /// Maj courir, Espace sauter, clic droit + souris pour tourner la tête.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Walker : MonoBehaviour
    {
        public float walkSpeed = 1.9f;
        public float runSpeed = 5.5f;
        public float turnSpeed = 140f;
        public float jumpSpeed = 4.6f;
        public float gravity = -18f;
        public float mouseSensitivity = 0.15f;
        public Transform visual;

        CharacterController cc;
        float yaw, verticalSpeed, bobPhase;

        public float Speed { get; private set; }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            yaw = transform.eulerAngles.y;
        }

        public void Place(Vector3 position, float yawDeg)
        {
            cc = cc != null ? cc : GetComponent<CharacterController>();
            cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDeg, 0f));
            yaw = yawDeg;
            verticalSpeed = 0f;
            cc.enabled = true;
        }

        void Update()
        {
            var kb = Keyboard.current;
            float forward = 0f, turn = 0f;
            bool run = false, jump = false;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) forward += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) forward -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) turn += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) turn -= 1f;
                run = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed) yaw += mouse.delta.ReadValue().x * mouseSensitivity;

            yaw += turn * turnSpeed * Time.deltaTime;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            float speed = (run ? runSpeed : walkSpeed) * forward * (forward < 0f ? 0.6f : 1f);
            if (cc.isGrounded)
            {
                verticalSpeed = -2f;
                if (jump) verticalSpeed = jumpSpeed;
            }
            else verticalSpeed += gravity * Time.deltaTime;

            var move = transform.forward * speed + Vector3.up * verticalSpeed;
            cc.Move(move * Time.deltaTime);
            Speed = Mathf.Abs(speed);

            // Petit balancement de marche
            if (visual != null)
            {
                bobPhase += Speed * Time.deltaTime * 4f;
                float bob = Speed > 0.1f && cc.isGrounded ? Mathf.Abs(Mathf.Sin(bobPhase)) * 0.06f : 0f;
                visual.localPosition = new Vector3(0f, bob, 0f);
                visual.localRotation = Quaternion.Euler(0f, 0f, Speed > 0.1f ? Mathf.Sin(bobPhase) * 3f : 0f);
            }

            // Sécurité : retombé sous la ville
            if (transform.position.y < -500f) Place(transform.position + Vector3.up * 520f, yaw);
        }
    }
}
