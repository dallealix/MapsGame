using UnityEngine;
using UnityEngine.InputSystem;

namespace MapsGame
{
    /// <summary>
    /// Sortir de la voiture / y remonter avec F. À pied, la caméra suit le piéton ;
    /// la minicarte et les missions suivent le joueur, où qu'il soit.
    /// </summary>
    public class PlayerFocus : MonoBehaviour
    {
        public CarController car;
        public CarFollowCamera followCamera;
        public float enterDistance = 3.5f;
        public float maxExitSpeedKmh = 8f;

        static PlayerFocus instance;
        Walker walker;
        float camDistance, camHeight, camLook;

        public static bool OnFoot { get; private set; }
        public static bool CanEnterCar { get; private set; }

        /// <summary>Transform du joueur : la voiture, ou le piéton quand on marche.</summary>
        public static Transform Current(CarController fallback)
        {
            if (instance != null && OnFoot && instance.walker != null) return instance.walker.transform;
            return fallback != null ? fallback.transform : null;
        }

        void Awake()
        {
            instance = this;
            OnFoot = false;
            CanEnterCar = false;
        }

        void Start()
        {
            if (followCamera != null)
            {
                camDistance = followCamera.distance;
                camHeight = followCamera.height;
                camLook = followCamera.lookHeight;
            }
        }

        void Update()
        {
            CanEnterCar = OnFoot && walker != null && car != null &&
                          Vector3.Distance(walker.transform.position, car.transform.position) < enterDistance;
            var kb = Keyboard.current;
            if (kb == null || !kb.fKey.wasPressedThisFrame || Time.timeScale == 0f) return;
            if (!OnFoot) GetOut();
            else if (CanEnterCar) GetIn();
        }

        public void GetOut()
        {
            if (car == null || OnFoot || car.SpeedKmh > maxExitSpeedKmh) return;
            if (walker == null) walker = CreateWalker();
            // Côté conducteur (gauche), au sol
            var side = car.transform.position - car.transform.right * 1.7f;
            var ground = side;
            if (Physics.Raycast(side + Vector3.up * 3f, Vector3.down, out var hit, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                ground = hit.point;
            walker.gameObject.SetActive(true);
            walker.Place(ground + Vector3.up * 0.05f, car.transform.eulerAngles.y);
            car.SetInput(0f, 0f, 0f, true); // voiture garée, frein à main
            OnFoot = true;
            if (followCamera != null)
            {
                followCamera.target = walker.transform;
                followCamera.distance = 3.8f;
                followCamera.height = 2.1f;
                followCamera.lookHeight = 1.5f;
            }
        }

        public void GetIn()
        {
            if (!OnFoot) return;
            if (walker != null) walker.gameObject.SetActive(false);
            car.ReleaseInput();
            OnFoot = false;
            CanEnterCar = false;
            if (followCamera != null)
            {
                followCamera.target = car.transform;
                followCamera.distance = camDistance;
                followCamera.height = camHeight;
                followCamera.lookHeight = camLook;
            }
        }

        /// <summary>Remet le joueur dans la voiture (début de mission par exemple).</summary>
        public static void ForceInCar()
        {
            if (instance != null && OnFoot) instance.GetIn();
        }

        Walker CreateWalker()
        {
            var root = new GameObject("Piéton");
            root.layer = 2; // ignoré par la caméra
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 55f;
            var w = root.AddComponent<Walker>();

            var visual = new GameObject("Silhouette").transform;
            visual.SetParent(root.transform, false);
            w.visual = visual;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Material Mat(Color c) { var m = new Material(shader); m.SetColor("_BaseColor", c); return m; }
            var jacket = Mat(new Color(0.15f, 0.27f, 0.55f));
            var jeans = Mat(new Color(0.12f, 0.14f, 0.2f));
            var skin = Mat(new Color(0.85f, 0.66f, 0.52f));
            void Part(PrimitiveType type, Vector3 pos, Vector3 scale, Material m)
            {
                var g = GameObject.CreatePrimitive(type);
                Destroy(g.GetComponent<Collider>());
                g.layer = 2;
                g.transform.SetParent(visual, false);
                g.transform.localPosition = pos;
                g.transform.localScale = scale;
                g.GetComponent<MeshRenderer>().sharedMaterial = m;
            }
            Part(PrimitiveType.Capsule, new Vector3(-0.11f, 0.45f, 0f), new Vector3(0.18f, 0.45f, 0.18f), jeans);
            Part(PrimitiveType.Capsule, new Vector3(0.11f, 0.45f, 0f), new Vector3(0.18f, 0.45f, 0.18f), jeans);
            Part(PrimitiveType.Capsule, new Vector3(0f, 1.2f, 0f), new Vector3(0.46f, 0.36f, 0.3f), jacket);
            Part(PrimitiveType.Capsule, new Vector3(-0.3f, 1.15f, 0f), new Vector3(0.13f, 0.32f, 0.13f), jacket);
            Part(PrimitiveType.Capsule, new Vector3(0.3f, 1.15f, 0f), new Vector3(0.13f, 0.32f, 0.13f), jacket);
            Part(PrimitiveType.Sphere, new Vector3(0f, 1.67f, 0f), new Vector3(0.26f, 0.29f, 0.26f), skin);
            root.SetActive(false);
            return w;
        }
    }
}
