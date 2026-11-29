using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MapsGame.EditorTools
{
    /// <summary>Accumule des triangles par matériau puis produit un Mesh à sous-maillages.</summary>
    public class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Material> order = new List<Material>();
        readonly Dictionary<Material, List<int>> subs = new Dictionary<Material, List<int>>();

        public bool IsEmpty => verts.Count == 0;
        public int VertexCount => verts.Count;

        public List<int> Tris(Material m)
        {
            if (!subs.TryGetValue(m, out var list))
            {
                subs[m] = list = new List<int>();
                order.Add(m);
            }
            return list;
        }

        public int Add(Vector3 p, Vector3 n, Vector2 uv)
        {
            verts.Add(p); normals.Add(n); uvs.Add(uv);
            return verts.Count - 1;
        }

        public void Tri(Material m, int a, int b, int c)
        {
            var t = Tris(m);
            t.Add(a); t.Add(b); t.Add(c);
        }

        /// <summary>Copie un mesh transformé (arbres, mobilier...).</summary>
        public void Append(Mesh src, Matrix4x4 m, Material mat)
        {
            var sv = src.vertices; var sn = src.normals; var su = src.uv; var st = src.triangles;
            int baseIndex = verts.Count;
            var nm = m.inverse.transpose;
            for (int i = 0; i < sv.Length; i++)
            {
                verts.Add(m.MultiplyPoint3x4(sv[i]));
                normals.Add(nm.MultiplyVector(sn[i]).normalized);
                uvs.Add(su.Length > i ? su[i] : Vector2.zero);
            }
            var t = Tris(mat);
            foreach (var i in st) t.Add(baseIndex + i);
        }

        public Mesh Build(string name, out Material[] materials)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.subMeshCount = order.Count;
            for (int i = 0; i < order.Count; i++) mesh.SetTriangles(subs[order[i]], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            materials = order.ToArray();
            return mesh;
        }
    }

    /// <summary>Matériaux URP créés une seule fois dans Assets/Materials (modifiables ensuite à la main).</summary>
    public static class MaterialLibrary
    {
        public const string Folder = "Assets/Materials";
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        public static Material Get(string name, Color color, float smoothness = 0.2f, float metallic = 0f)
        {
            if (cache.TryGetValue(name, out var m) && m != null) return m;
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Materials");
            string path = $"{Folder}/{name}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                m = new Material(shader) { name = name };
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", smoothness);
                m.SetFloat("_Metallic", metallic);
                m.enableInstancing = true;
                AssetDatabase.CreateAsset(m, path);
            }
            cache[name] = m;
            return m;
        }

        public static void ClearCache() => cache.Clear();

        /// <summary>Applique (ou réapplique) des textures procédurales à un matériau URP Lit.</summary>
        public static Material Textured(string name, TextureFactory.Set set, float smoothness, float normalScale = 1f)
        {
            var m = Get(name, Color.white, smoothness);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", set.Albedo);
            m.SetTexture("_MainTex", set.Albedo);
            m.SetFloat("_Smoothness", smoothness);
            // La brillance vient du canal alpha de l'albedo (vitres, pavés mouillés…)
            m.SetFloat("_SmoothnessTextureChannel", 1f);
            m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            if (set.Normal != null)
            {
                m.SetTexture("_BumpMap", set.Normal);
                m.SetFloat("_BumpScale", normalScale);
                m.EnableKeyword("_NORMALMAP");
            }
            if (set.Emission != null)
            {
                m.SetTexture("_EmissionMap", set.Emission);
                m.SetColor("_EmissionColor", Color.black); // allumé la nuit par DayNightCycle
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Matériau émissif simple (lampes, balises).</summary>
        public static Material Emissive(string name, Color color, Color emission)
        {
            var m = Get(name, color, 0.5f);
            m.SetColor("_BaseColor", color);
            m.SetColor("_EmissionColor", emission);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Matériau transparent non éclairé (balises de mission).</summary>
        public static Material TransparentUnlit(string name, Color color)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Materials");
            string path = $"{Folder}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            cache[name] = m;
            return m;
        }
    }

    public static class GeneratedAssets
    {
        public static string Folder = "Assets/Generated/VieuxLille";

        /// <summary>Vide (ou crée) le dossier des maillages générés de la ville.</summary>
        public static void Reset(CityDefinition city)
        {
            Folder = city.GeneratedFolder;
            if (AssetDatabase.IsValidFolder(Folder)) AssetDatabase.DeleteAsset(Folder);
            if (!AssetDatabase.IsValidFolder("Assets/Generated")) AssetDatabase.CreateFolder("Assets", "Generated");
            AssetDatabase.CreateFolder("Assets/Generated", city.Id);
        }

        public static Mesh Save(Mesh mesh)
        {
            AssetDatabase.CreateAsset(mesh, $"{Folder}/{mesh.name}.asset");
            return mesh;
        }

        public static string DataPath(CityDefinition city, string file) => Path.Combine(Application.dataPath, "MapData", city.Id, file);
    }
}
