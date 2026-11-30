using UnityEditor;
using UnityEngine;

namespace MapsGame.EditorTools
{
    /// <summary>Construit la voiture du joueur (carrosserie simple + 4 WheelCollider) et l'enregistre en prefab.</summary>
    public static class CarBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/Voiture.prefab";
        const int IgnoreRaycastLayer = 2;

        public static GameObject Build()
        {
            var paint = MaterialLibrary.Get("Voiture_Peinture", new Color(0.62f, 0.06f, 0.06f), 0.75f, 0.3f);
            var glass = MaterialLibrary.Get("Voiture_Vitres", new Color(0.08f, 0.1f, 0.12f), 0.95f);
            var tyre = MaterialLibrary.Get("Voiture_Pneu", new Color(0.06f, 0.06f, 0.06f), 0.1f);
            var rim = MaterialLibrary.Get("Voiture_Jante", new Color(0.7f, 0.7f, 0.72f), 0.8f, 0.9f);
            var lights = MaterialLibrary.Emissive("Voiture_Phares", new Color(1f, 0.95f, 0.8f), Color.black);
            var rear = MaterialLibrary.Emissive("Voiture_Feux", new Color(0.7f, 0.02f, 0.02f), Color.black);

            var root = new GameObject("Voiture");
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1250f;
            rb.linearDamping = 0.02f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.78f, 0f);
            col.size = new Vector3(1.8f, 0.9f, 4.2f);

            var bodyRoot = new GameObject("Carrosserie").transform;
            bodyRoot.SetParent(root.transform, false);
            Box(bodyRoot, "Caisse", new Vector3(0f, 0.62f, 0f), new Vector3(1.8f, 0.55f, 4.2f), paint);
            Box(bodyRoot, "Habitacle", new Vector3(0f, 1.12f, -0.25f), new Vector3(1.6f, 0.5f, 2.2f), glass);
            Box(bodyRoot, "Toit", new Vector3(0f, 1.38f, -0.3f), new Vector3(1.55f, 0.06f, 1.9f), paint);
            var phareG = Box(bodyRoot, "Phare G", new Vector3(-0.62f, 0.7f, 2.1f), new Vector3(0.36f, 0.14f, 0.04f), lights);
            var phareD = Box(bodyRoot, "Phare D", new Vector3(0.62f, 0.7f, 2.1f), new Vector3(0.36f, 0.14f, 0.04f), lights);
            var feuG = Box(bodyRoot, "Feu G", new Vector3(-0.65f, 0.72f, -2.1f), new Vector3(0.32f, 0.12f, 0.04f), rear);
            var feuD = Box(bodyRoot, "Feu D", new Vector3(0.65f, 0.72f, -2.1f), new Vector3(0.32f, 0.12f, 0.04f), rear);

            var ctrl = root.AddComponent<CarController>();
            ctrl.frontLamps = new Renderer[] { phareG, phareD };
            ctrl.rearLamps = new Renderer[] { feuG, feuD };
            ctrl.headlights = new[]
            {
                Headlight(root.transform, "Faisceau G", new Vector3(-0.62f, 0.72f, 2.2f)),
                Headlight(root.transform, "Faisceau D", new Vector3(0.62f, 0.72f, 2.2f)),
            };
            var wheelsRoot = new GameObject("Roues").transform;
            wheelsRoot.SetParent(root.transform, false);
            ctrl.frontLeft = Wheel(wheelsRoot, "AV G", new Vector3(-0.8f, 0.48f, 1.35f), tyre, rim, out ctrl.frontLeftVisual);
            ctrl.frontRight = Wheel(wheelsRoot, "AV D", new Vector3(0.8f, 0.48f, 1.35f), tyre, rim, out ctrl.frontRightVisual);
            ctrl.rearLeft = Wheel(wheelsRoot, "AR G", new Vector3(-0.8f, 0.48f, -1.35f), tyre, rim, out ctrl.rearLeftVisual);
            ctrl.rearRight = Wheel(wheelsRoot, "AR D", new Vector3(0.8f, 0.48f, -1.35f), tyre, rim, out ctrl.rearRightVisual);

            SetLayerRecursive(root, IgnoreRaycastLayer);

            if (!AssetDatabase.IsValidFolder("Assets/Prefabs")) AssetDatabase.CreateFolder("Assets", "Prefabs");
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.AutomatedAction);
            return root; // instance dans la scène, reliée au prefab
        }

        static Light Headlight(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = 60f;
            l.spotAngle = 62f;
            l.innerSpotAngle = 30f;
            l.intensity = 90f;
            l.color = new Color(1f, 0.95f, 0.85f);
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        static Renderer Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static WheelCollider Wheel(Transform parent, string name, Vector3 pos, Material tyre, Material rim, out Transform visual)
        {
            var go = new GameObject("Roue " + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var wc = go.AddComponent<WheelCollider>();
            wc.mass = 20f;
            wc.radius = 0.34f;
            wc.suspensionDistance = 0.22f;
            wc.forceAppPointDistance = 0.1f;
            var spring = wc.suspensionSpring;
            spring.spring = 35000f;
            spring.damper = 4200f;
            spring.targetPosition = 0.5f;
            wc.suspensionSpring = spring;
            var fwd = wc.forwardFriction;
            fwd.stiffness = 1.6f;
            fwd.asymptoteValue = 0.8f; // garde de l'adhérence même en patinant (côtes raides)
            wc.forwardFriction = fwd;
            var side = wc.sidewaysFriction;
            side.stiffness = 1.6f;
            wc.sidewaysFriction = side;

            // Visuel : pivot positionné par GetWorldPose, cylindre tourné pour avoir son axe sur X
            var pivot = new GameObject("Visuel " + name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = pos;
            var t = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            t.name = "Pneu";
            Object.DestroyImmediate(t.GetComponent<Collider>());
            t.transform.SetParent(pivot, false);
            t.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            t.transform.localScale = new Vector3(0.68f, 0.12f, 0.68f);
            t.GetComponent<MeshRenderer>().sharedMaterial = tyre;
            var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            r.name = "Jante";
            Object.DestroyImmediate(r.GetComponent<Collider>());
            r.transform.SetParent(pivot, false);
            r.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            r.transform.localScale = new Vector3(0.44f, 0.125f, 0.44f);
            r.GetComponent<MeshRenderer>().sharedMaterial = rim;

            visual = pivot;
            return wc;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
        }
    }
}
