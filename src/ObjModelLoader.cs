#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace TruckStorage;

internal static class ObjModelLoader
{
    public static GameObject? LoadEmbeddedTray(Transform? truckAnchor = null, string name = "TruckStorageTray3D")
    {
        var asm = Assembly.GetExecutingAssembly();
        string? objText = ReadEmbedded(asm, "truck_storage_tray.obj");
        string? mtlText = ReadEmbedded(asm, "truck_storage_tray.mtl");
        if (string.IsNullOrEmpty(objText))
            return null;

        Material? nativeTruckMetal = FindNativeTruckMaterial(truckAnchor);
        var mats = !string.IsNullOrEmpty(mtlText) ? ParseMtl(mtlText, nativeTruckMetal) : new Dictionary<string, Material>();
        return ParseObj(name, objText, mats);
    }

    private static Material? FindNativeTruckMaterial(Transform? truckAnchor)
    {
        // Priority 1: Clone the exact rusty metal material from TruckHealer or ChargingStation
        var roots = new List<Transform>();
        if (TruckHealer.instance != null) roots.Add(TruckHealer.instance.transform);
        if (ChargingStation.instance != null) roots.Add(ChargingStation.instance.transform);
        if (truckAnchor != null) roots.Add(truckAnchor.root);

        Material? best = null;
        int bestScore = -1;

        foreach (var root in roots)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    string n = m.name.ToLowerInvariant();
                    if (n.Contains("emission") || n.Contains("laser") || n.Contains("screen") ||
                        n.Contains("glow") || n.Contains("glass") || n.Contains("ui") ||
                        n.Contains("text") || n.Contains("font") || n.Contains("light"))
                        continue;

                    Texture? tex = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                    if (tex == null) continue;

                    int score = 1;
                    if (root != truckAnchor?.root) score += 10; // TruckHealer / ChargingStation priority
                    if (m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null) score += 3;
                    if (n.Contains("rust") || n.Contains("metal") || n.Contains("grime") || n.Contains("worn")) score += 5;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = m;
                    }
                }
            }
            if (best != null && bestScore >= 11) break;
        }

        if (best != null)
            Plugin.Log.LogInfo($"Cloned native rusty material '{best.name}' (tex='{best.mainTexture?.name}')");
        return best;
    }

    private static string? ReadEmbedded(Assembly asm, string suffix)
    {
        foreach (var res in asm.GetManifestResourceNames())
        {
            if (res.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                using var s = asm.GetManifestResourceStream(res);
                if (s == null) return null;
                using var r = new StreamReader(s);
                return r.ReadToEnd();
            }
        }
        return null;
    }

    private static Texture2D CreateRustyTexture(Color baseColor, float rustAmount, float grimeAmount, int seed)
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };

        Color rustDark = new Color(0.26f, 0.12f, 0.06f, 1f);
        Color rustMid  = new Color(0.45f, 0.21f, 0.09f, 1f);
        Color grime    = new Color(0.07f, 0.08f, 0.07f, 1f);

        float ox = (seed * 37.1f) % 100f;
        float oy = (seed * 53.7f) % 100f;

        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float v = y / (float)size;

                // Multi-octave Perlin noise for patchy industrial rust & grime
                float n1 = Mathf.PerlinNoise(u * 4.5f + ox, v * 4.5f + oy);
                float n2 = Mathf.PerlinNoise(u * 11f + ox * 1.7f, v * 11f + oy * 1.3f);
                float n3 = Mathf.PerlinNoise(u * 24f + ox * 2.3f, v * 24f + oy * 2.1f);
                float noise = n1 * 0.55f + n2 * 0.30f + n3 * 0.15f;

                // Subtle vertical grime streaks (like R.E.P.O. walls/machinery)
                float streak = Mathf.PerlinNoise(u * 14f + ox, v * 2.5f + oy);

                Color c = baseColor;
                // Dark grime variation
                float gMask = Mathf.Clamp01((streak - 0.35f) * 1.6f) * grimeAmount;
                c = Color.Lerp(c, grime, gMask);

                // Rust blotches
                if (rustAmount > 0.01f)
                {
                    float rMask = Mathf.Clamp01((noise - (0.58f - rustAmount * 0.28f)) * 4.2f) * rustAmount;
                    Color rCol = Color.Lerp(rustDark, rustMid, n2);
                    c = Color.Lerp(c, rCol, rMask);
                }

                // Subtle grit/speckle
                float grit = (n3 - 0.5f) * 0.10f;
                c.r = Mathf.Clamp01(c.r + grit);
                c.g = Mathf.Clamp01(c.g + grit);
                c.b = Mathf.Clamp01(c.b + grit);
                c.a = 1f;

                pixels[y * size + x] = c;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Dictionary<string, Material> ParseMtl(string mtlText, Material? nativeTruckMetal)
    {
        var map = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        Shader shader = nativeTruckMetal != null ? nativeTruckMetal.shader
                     : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default"));

        Material? cur = null;
        string curName = "";
        Color curKd = Color.gray;
        bool isEmissive = false;
        int matIdx = 0;

        void FinalizeCurrent()
        {
            if (cur == null || isEmissive) return;
            float baseRust = 0.65f, baseGrime = 0.55f;
            if (curName.Contains("Rubber"))            { baseRust = 0.20f; baseGrime = 0.60f; }
            else if (curName.Contains("HazardYellow")) { baseRust = 0.45f; baseGrime = 0.50f; }
            else if (curName.Contains("HazardBlack"))  { baseRust = 0.35f; baseGrime = 0.55f; }
            else if (curName.Contains("ScreenBG"))     { baseRust = 0.15f; baseGrime = 0.45f; }
            else if (curName.Contains("Gunmetal"))     { baseRust = 0.75f; baseGrime = 0.60f; }
            else if (curName.Contains("Steel"))        { baseRust = 0.55f; baseGrime = 0.50f; }

            float rust = Mathf.Clamp01(baseRust * Plugin.RustIntensity.Value);
            float grime = Mathf.Clamp01(baseGrime * Plugin.GrimeIntensity.Value);

            var tex = CreateRustyTexture(curKd, rust, grime, ++matIdx);
            tex.filterMode = Plugin.PixelatedTexture.Value ? FilterMode.Point : FilterMode.Bilinear;
            if (cur.HasProperty("_MainTex")) cur.SetTexture("_MainTex", tex);
            if (cur.HasProperty("_Color")) cur.SetColor("_Color", Color.white);
            if (cur.HasProperty("_Glossiness")) cur.SetFloat("_Glossiness", Plugin.Glossiness.Value);
            if (cur.HasProperty("_Metallic")) cur.SetFloat("_Metallic", Plugin.Metallic.Value);
        }

        foreach (var raw in mtlText.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;

            switch (p[0].ToLowerInvariant())
            {
                case "newmtl":
                    FinalizeCurrent();
                    curName = p[1];
                    curKd = Color.gray;
                    isEmissive = false;
                    cur = new Material(shader) { name = curName };
                    map[curName] = cur;
                    break;
                case "kd":
                    if (cur != null && p.Length >= 4 && TryColor(p, out Color kd))
                    {
                        curKd = kd;
                        if (cur.HasProperty("_BaseColor")) cur.SetColor("_BaseColor", kd);
                        if (cur.HasProperty("_Color")) cur.SetColor("_Color", kd);
                    }
                    break;
                case "ke":
                    if (cur != null && p.Length >= 4 && TryColor(p, out Color ke) && (ke.r > 0.01f || ke.g > 0.01f || ke.b > 0.01f))
                    {
                        isEmissive = true;
                        cur.EnableKeyword("_EMISSION");
                        if (cur.HasProperty("_EmissionColor")) cur.SetColor("_EmissionColor", ke * 2.0f);
                    }
                    break;
                case "pm":
                    if (cur != null && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float met))
                    {
                        if (cur.HasProperty("_Metallic")) cur.SetFloat("_Metallic", met * 0.7f);
                    }
                    break;
                case "pr":
                    if (cur != null && float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float rough))
                    {
                        // Slightly rougher for worn/rusty industrial look
                        float smooth = Mathf.Clamp01((1f - rough) * 0.65f);
                        if (cur.HasProperty("_Smoothness")) cur.SetFloat("_Smoothness", smooth);
                        if (cur.HasProperty("_Glossiness")) cur.SetFloat("_Glossiness", smooth);
                    }
                    break;
            }
        }
        FinalizeCurrent();
        return map;
    }

    private static bool TryColor(string[] p, out Color c)
    {
        c = Color.white;
        if (float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) &&
            float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) &&
            float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float b))
        {
            c = new Color(r, g, b, 1f);
            return true;
        }
        return false;
    }

    private static GameObject ParseObj(string name, string objText, Dictionary<string, Material> matMap)
    {
        var rawV = new List<Vector3>();
        var rawUV = new List<Vector2>();
        var rawN = new List<Vector3>();
        var finalV = new List<Vector3>();
        var finalUV = new List<Vector2>();
        var finalN = new List<Vector3>();
        var submeshTris = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        var matOrder = new List<string>();

        string curMat = "default";
        foreach (var raw in objText.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 2) continue;

            if (p[0] == "v" && p.Length >= 4)
            {
                float x = float.Parse(p[1], CultureInfo.InvariantCulture);
                float y = float.Parse(p[2], CultureInfo.InvariantCulture);
                float z = float.Parse(p[3], CultureInfo.InvariantCulture);
                rawV.Add(new Vector3(-x, y, z));
            }
            else if (p[0] == "vt" && p.Length >= 3)
            {
                float u = float.Parse(p[1], CultureInfo.InvariantCulture);
                float v = float.Parse(p[2], CultureInfo.InvariantCulture);
                rawUV.Add(new Vector2(u, v));
            }
            else if (p[0] == "vn" && p.Length >= 4)
            {
                float x = float.Parse(p[1], CultureInfo.InvariantCulture);
                float y = float.Parse(p[2], CultureInfo.InvariantCulture);
                float z = float.Parse(p[3], CultureInfo.InvariantCulture);
                rawN.Add(new Vector3(-x, y, z));
            }
            else if (p[0] == "usemtl")
            {
                curMat = p[1];
                if (!submeshTris.ContainsKey(curMat))
                {
                    submeshTris[curMat] = new List<int>();
                    matOrder.Add(curMat);
                }
            }
            else if (p[0] == "f" && p.Length >= 4)
            {
                if (!submeshTris.ContainsKey(curMat))
                {
                    submeshTris[curMat] = new List<int>();
                    matOrder.Add(curMat);
                }
                var tris = submeshTris[curMat];
                int baseIdx = finalV.Count;
                int count = p.Length - 1;
                for (int i = 1; i <= count; i++)
                {
                    var seg = p[i].Split('/');
                    int vi = int.Parse(seg[0], CultureInfo.InvariantCulture) - 1;
                    finalV.Add(vi >= 0 && vi < rawV.Count ? rawV[vi] : Vector3.zero);
                    if (seg.Length >= 2 && int.TryParse(seg[1], out int uvi) && uvi - 1 >= 0 && uvi - 1 < rawUV.Count)
                        finalUV.Add(rawUV[uvi - 1]);
                    else
                        finalUV.Add(Vector2.zero);
                    if (seg.Length >= 3 && int.TryParse(seg[2], out int ni) && ni - 1 >= 0 && ni - 1 < rawN.Count)
                        finalN.Add(rawN[ni - 1]);
                    else
                        finalN.Add(Vector3.up);
                }
                for (int i = 1; i < count - 1; i++)
                {
                    tris.Add(baseIdx);
                    tris.Add(baseIdx + i + 1);
                    tris.Add(baseIdx + i);
                }
            }
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(finalV);
        mesh.SetUVs(0, finalUV);
        mesh.SetNormals(finalN);
        mesh.subMeshCount = matOrder.Count;

        var mats = new Material[matOrder.Count];
        Shader fallback = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        for (int i = 0; i < matOrder.Count; i++)
        {
            mesh.SetTriangles(submeshTris[matOrder[i]], i);
            mats[i] = matMap.TryGetValue(matOrder[i], out var m) ? m : new Material(fallback);
        }
        mesh.RecalculateBounds();

        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterials = mats;
        var owner = go.AddComponent<ObjResourceOwner>();
        owner.Mesh = mesh;
        owner.Materials = mats;
        return go;
    }
}

internal sealed class ObjResourceOwner : MonoBehaviour
{
    public Mesh? Mesh;
    public Material[]? Materials;

    private void OnDestroy()
    {
        if (Mesh != null) Destroy(Mesh);
        if (Materials != null)
        {
            foreach (var m in Materials)
            {
                if (m == null) continue;
                if (m.HasProperty("_MainTex") && m.mainTexture is Texture2D tex)
                    Destroy(tex);
                Destroy(m);
            }
        }
    }
}
