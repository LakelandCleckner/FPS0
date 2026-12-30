using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Copies pack guns into Kits with a separate mask spot for every loose piece, so the Zone Editor can click them one by one.
public static class GunModelConverter
{
    private const string PacksRoot = "Assets/Imports/Packs";
    private const string OutputRoot = "Assets/Imports/Kits/FPS0/Guns";
    private const int CellSize = 8;              // room around each spot for the Zone Editor's edge grow
    private const int MinTextureSize = 64;
    private const float WeldScale = 100000f;     // corners within 0.01 mm count as joined
    private const float BaseTint = 0.2042f;   // darkens the pack colors to match the current rifle; one value, so silver guns stay silver

    private class Gun
    {
        public readonly string name;
        public readonly string sourcePrefab;
        public readonly string packName;
        public readonly Dictionary<string, string> parts = new();   // pack object name -> part name

        // Part names in the pack's own order: the gun itself first, then the objects ending in _2, _3 and so on.
        public Gun(string name, string prefab, params string[] partNames)
        {
            this.name = name;
            sourcePrefab = $"{PacksRoot}/{prefab}.prefab";
            packName = Path.GetFileName(prefab);
            for (int i = 0; i < partNames.Length; i++)
                parts[i == 0 ? packName : $"{packName}_{i + 1}"] = partNames[i];
        }
    }

    private static readonly Gun[] Guns =
    {
        new Gun("M4", "LowPolyWeapons2/Prefabs/AssaultRifles/AssaultRifle_02_C1",
            "Body", "Magazine", "Trigger", "ChargingHandle", "FrontSight", "RearSight", "Stock"),
        new Gun("M16", "LowPolyWeapons/Prefabs/AssaultRifle/AssaultRifle5_01",
            "Body", "Magazine", "Trigger"),
        new Gun("Dragunov", "LowPolyWeapons/Prefabs/SniperRifle/SniperRifle2_01",
            "Body", "Magazine", "BoltHandle", "Trigger"),
        new Gun("P90", "LowPolyWeapons2/Prefabs/SMG/SMG_02_C1",
            "Body", "Trigger", "Magazine"),
        new Gun("MAC10", "LowPolyWeapons2/Prefabs/SMG/SMG_01_C1",
            "Body", "Magazine", "Trigger", "BoltHandle", "Stock"),
        new Gun("MP5", "LowPolyWeapons/Prefabs/SMG/SMG2_01",
            "Body", "Magazine", "Trigger", "ChargingHandle", "RearSight", "FrontSight"),
        new Gun("Mossberg590", "LowPolyWeapons/Prefabs/Shotguns/Shotgun3_01",
            "Body", "Pump", "Trigger"),
        new Gun("AA12", "LowPolyWeapons/Prefabs/Shotguns/Shotgun1_01",
            "Body", "Magazine", "ChargingHandle", "Trigger", "RearSight", "FrontSight"),
        new Gun("SPAS12", "LowPolyWeapons/Prefabs/Shotguns/Shotgun5_01",
            "Body", "Stock", "Pump", "BoltHandle", "Trigger"),
        new Gun("DoubleBarrel", "LowPolyWeapons2/Prefabs/Shotguns/Shotgun_03_C1",
            "Body", "Barrels", "Trigger"),
        new Gun("Remington870", "LowPolyWeapons2/Prefabs/Shotguns/Shotgun_04_C1",
            "Body", "Pump", "Trigger"),
        new Gun("Marlin", "LowPolyWeapons/Prefabs/SniperRifle/SniperRifle5_01",
            "Body", "Lever", "Trigger", "Hammer"),
        new Gun("M1014", "LowPolyWeapons/Prefabs/Shotguns/Shotgun2_01",
            "Body", "Handguard", "Trigger", "BoltHandle", "RearSight", "FrontSight"),
        new Gun("M1014Tactical", "LowPolyWeapons2/Prefabs/Shotguns/Shotgun_01_C1",
            "Body", "Handguard", "Trigger", "BoltHandle", "RearSight", "FrontSight", "Rail"),
        new Gun("Glock", "LowPolyWeapons2/Prefabs/Pistols/Pistol_01_C1",
            "Body", "Slide", "Trigger", "Magazine"),
        new Gun("M9", "LowPolyWeapons/Prefabs/Pistols/Pistol1_01",
            "Body", "Slide", "Trigger", "Hammer", "Magazine"),
        new Gun("USP", "LowPolyWeapons2/Prefabs/Pistols/Pistol_04_C1",
            "Body", "Slide", "Magazine", "Hammer", "Trigger"),
        new Gun("M1911", "LowPolyWeapons/Prefabs/Pistols/Pistol2_01",
            "Body", "Slide", "Trigger", "Hammer", "Magazine"),
        new Gun("DesertEagle", "LowPolyWeapons2/Prefabs/Pistols/Pistol_03_C1",
            "Body", "Slide", "Magazine", "Safety", "Hammer", "Trigger"),
        new Gun("TEC9", "LowPolyWeapons/Prefabs/Pistols/Pistol6_01",
            "Body", "BoltHandle", "Trigger", "Magazine"),
        new Gun("Python", "LowPolyWeapons2/Prefabs/Pistols/Pistol_02_C1",
            "Body", "CylinderArm", "Cylinder", "Hammer", "Trigger"),
        new Gun("SnubRevolver", "LowPolyWeapons2/Prefabs/Pistols/Pistol_05_C1",
            "Body", "CylinderArm", "Cylinder", "Hammer", "Trigger")
    };

    // The pack's shared color texture, read straight from its file.
    private class Palette
    {
        public Color32[] pixels;
        public int width;
        public int height;

        public Color32 At(Vector2 uv)
        {
            int x = Mathf.Min(width - 1, (int)(Mathf.Repeat(uv.x, 1f) * width));
            int y = Mathf.Min(height - 1, (int)(Mathf.Repeat(uv.y, 1f) * height));
            return pixels[y * width + x];
        }
    }

    // One mesh with every triangle tagged by its loose piece.
    private class SplitMesh
    {
        public MeshFilter filter;
        public Mesh source;
        public string partName;
        public int[] triPiece;   // triangle -> piece number across the whole gun
    }

    [MenuItem("FPS0/Art/Convert Gun Models", true)]
    private static bool CanConvert() => !EditorApplication.isPlayingOrWillChangePlaymode;

    [MenuItem("FPS0/Art/Convert Gun Models", priority = 601)]
    private static void ConvertAll()
    {
        string last = null;
        foreach (var gun in Guns)
        {
            string path = Convert(gun);
            if (path != null) last = path;
        }
        AssetDatabase.SaveAssets();
        if (last != null) AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(last));
    }

    // Returns the converted prefab's path, or null when the gun was skipped.
    private static string Convert(Gun gun)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(gun.sourcePrefab) == null)
            return Fail(gun, $"no prefab at {gun.sourcePrefab}. Is the weapon pack imported?");

        // Loaded on its own, so the open scene is never touched.
        var root = PrefabUtility.LoadPrefabContents(gun.sourcePrefab);
        try
        {
            Untangle(gun, root);
            root.name = gun.name;
            return ConvertInstance(gun, root);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Cuts the links to the pack's model files and puts the gun's own mesh on a child, so every gun has the same layout.
    private static void Untangle(Gun gun, GameObject root)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject))
                PrefabUtility.UnpackPrefabInstance(t.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        if (!root.TryGetComponent(out MeshFilter filter)) return;
        var renderer = root.GetComponent<MeshRenderer>();
        var body = new GameObject(gun.packName);
        body.transform.SetParent(root.transform, false);
        body.transform.SetAsFirstSibling();
        body.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        body.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
        Object.DestroyImmediate(renderer);
        Object.DestroyImmediate(filter);
    }

    private static string ConvertInstance(Gun gun, GameObject root)
    {
        var filters = root.GetComponentsInChildren<MeshFilter>(true);
        Material packMaterial = null;
        foreach (var f in filters)
        {
            var r = f.GetComponent<MeshRenderer>();
            if (r == null || f.sharedMesh == null) return Fail(gun, $"'{f.name}' has no mesh or renderer.");
            foreach (var m in r.sharedMaterials)
            {
                if (packMaterial == null) packMaterial = m;
                if (m == null || m != packMaterial) return Fail(gun, $"'{f.name}' has a missing or second material, which isn't supported yet.");
            }
        }
        if (packMaterial == null) return Fail(gun, "the prefab has no meshes.");

        var palette = LoadPalette(packMaterial);
        if (palette == null) return Fail(gun, $"could not read the color texture of '{packMaterial.name}'.");

        var shader = Shader.Find(Combat.Zones.ZoneShaderSO.WeaponShaderName);
        if (shader == null) return Fail(gun, $"shader {Combat.Zones.ZoneShaderSO.WeaponShaderName} not found.");

        var colors = new List<Color32>();
        var splits = new List<SplitMesh>();
        var usedNames = new HashSet<string>();
        foreach (var f in filters)
        {
            if (!gun.parts.TryGetValue(f.name, out string part))
            {
                part = f.name;
                Debug.LogWarning($"[GunModelConverter] {gun.name}: '{f.name}' has no part name in the list, so it keeps its pack name.");
            }
            if (!usedNames.Add(part)) return Fail(gun, $"two parts are named '{part}'.");
            if (Quaternion.Angle(f.transform.rotation, root.transform.rotation) > 0.01f)
                return Fail(gun, $"'{f.name}' is turned on the gun, which isn't supported yet.");
            splits.Add(Split(f, part, palette, colors));
        }

        string folder = $"{OutputRoot}/{gun.name}";
        HitboxHullCutter.EnsureFolder(folder);

        int columns = MinTextureSize / CellSize;
        while (columns * columns < colors.Count) columns *= 2;
        var texture = SaveTexture($"{folder}/{gun.name}_Albedo.png", colors, columns);
        var material = SaveMaterial($"{folder}/M_{gun.name}.mat", shader, texture);

        foreach (var s in splits)
        {
            s.filter.sharedMesh = SaveMesh($"{folder}/{gun.name}_{s.partName}.asset", Rebuild(s, columns, root.transform.worldToLocalMatrix * s.filter.transform.localToWorldMatrix));
            var r = s.filter.GetComponent<MeshRenderer>();
            var mats = new Material[s.source.subMeshCount];
            for (int i = 0; i < mats.Length; i++) mats[i] = material;
            r.sharedMaterials = mats;
            s.filter.name = s.partName;
        }
        foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        string prefabPath = $"{folder}/{gun.name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool saved);
        if (!saved) return Fail(gun, $"could not save {prefabPath}.");
        foreach (string d in AssetDatabase.GetDependencies(prefabPath))
            if (d.StartsWith(PacksRoot + "/")) return Fail(gun, $"it still uses {d}, which is not in Kits.");

        Debug.Log($"[GunModelConverter] {gun.name}: {splits.Count} parts, {colors.Count} clickable pieces, saved in {folder}.");
        return prefabPath;
    }

    private static string Fail(Gun gun, string reason)
    {
        Debug.LogError($"[GunModelConverter] {gun.name} was not converted: {reason}");
        return null;
    }

    // Triangles that share a corner position and a color form one piece.
    private static SplitMesh Split(MeshFilter filter, string part, Palette palette, List<Color32> colors)
    {
        var mesh = filter.sharedMesh;
        var verts = mesh.vertices;
        var uv = mesh.uv;
        var tris = mesh.triangles;
        int count = tris.Length / 3;

        var parent = new int[count];
        var triColor = new Color32[count];
        var firstAt = new Dictionary<(Vector3Int, int), int>();
        for (int t = 0; t < count; t++)
        {
            int a = tris[t * 3], b = tris[t * 3 + 1], c = tris[t * 3 + 2];
            parent[t] = t;
            var color = uv.Length > 0 ? palette.At((uv[a] + uv[b] + uv[c]) / 3f) : new Color32(255, 255, 255, 255);
            triColor[t] = color;
            int colorKey = (color.r << 16) | (color.g << 8) | color.b;
            for (int k = 0; k < 3; k++)
            {
                var key = (Vector3Int.RoundToInt(verts[tris[t * 3 + k]] * WeldScale), colorKey);
                if (firstAt.TryGetValue(key, out int other)) parent[Find(parent, t)] = Find(parent, other);
                else firstAt[key] = t;
            }
        }

        var split = new SplitMesh { filter = filter, source = mesh, partName = part, triPiece = new int[count] };
        var pieceOf = new Dictionary<int, int>();
        for (int t = 0; t < count; t++)
        {
            int top = Find(parent, t);
            if (!pieceOf.TryGetValue(top, out int piece))
            {
                pieceOf[top] = piece = colors.Count;
                colors.Add(triColor[t]);
            }
            split.triPiece[t] = piece;
        }
        return split;
    }

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }
        return x;
    }

    // Same shape, but each piece's corners all point at the middle of its own cell.
    // The second set holds each corner's place on the whole gun, so a pattern can run across parts and stay on them when they move.
    private static Mesh Rebuild(SplitMesh split, int columns, Matrix4x4 toGun)
    {
        var src = split.source;
        var srcVerts = src.vertices;
        var srcNormals = src.normals;
        var srcTangents = src.tangents;
        bool hasNormals = srcNormals.Length == srcVerts.Length;
        bool hasTangents = srcTangents.Length == srcVerts.Length;

        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var uvs = new List<Vector2>();
        var places = new List<Vector3>();
        var remap = new Dictionary<(int, int), int>();
        var subs = new List<int[]>();
        int tri = 0;
        for (int s = 0; s < src.subMeshCount; s++)
        {
            var tris = src.GetTriangles(s);
            for (int i = 0; i < tris.Length; i++)
            {
                int piece = split.triPiece[tri + i / 3];
                int v = tris[i];
                if (!remap.TryGetValue((v, piece), out int n))
                {
                    remap[(v, piece)] = n = verts.Count;
                    verts.Add(srcVerts[v]);
                    if (hasNormals) normals.Add(srcNormals[v]);
                    if (hasTangents) tangents.Add(srcTangents[v]);
                    uvs.Add(CellCenter(piece, columns));
                    places.Add(toGun.MultiplyPoint3x4(srcVerts[v]));
                }
                tris[i] = n;
            }
            tri += tris.Length / 3;
            subs.Add(tris);
        }

        var mesh = new Mesh();
        if (verts.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        if (hasNormals) mesh.SetNormals(normals);
        if (hasTangents) mesh.SetTangents(tangents);
        mesh.SetUVs(0, uvs);
        mesh.SetUVs(1, places);
        mesh.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Vector2 CellCenter(int piece, int columns)
    {
        float size = columns * CellSize;
        float x = piece % columns * CellSize + CellSize / 2 + 0.5f;
        float y = piece / columns * CellSize + CellSize / 2 + 0.5f;
        return new Vector2(x / size, y / size);
    }

    private static Palette LoadPalette(Material m)
    {
        string path = m.mainTexture != null ? AssetDatabase.GetAssetPath(m.mainTexture) : null;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        var palette = tex.LoadImage(File.ReadAllBytes(path))
            ? new Palette { pixels = tex.GetPixels32(), width = tex.width, height = tex.height }
            : null;
        Object.DestroyImmediate(tex);
        return palette;
    }

    // One flat colored cell per piece.
    private static Texture2D SaveTexture(string path, List<Color32> colors, int columns)
    {
        int size = columns * CellSize;
        var pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            int piece = i / size / CellSize * columns + i % size / CellSize;
            var c = piece < colors.Count ? colors[piece] : new Color32(0, 0, 0, 255);
            pixels[i] = new Color32(c.r, c.g, c.b, 255);
        }

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // An existing material keeps its zone mask and surface settings.
    private static Material SaveMaterial(string path, Shader shader, Texture2D texture)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        float g = Mathf.LinearToGammaSpace(BaseTint);
        m.SetTexture("_BaseMap", texture);
        m.SetColor("_BaseColor", new Color(g, g, g, 1f));
        EditorUtility.SetDirty(m);
        return m;
    }

    // Overwrites in place so references survive converting again.
    private static Mesh SaveMesh(string path, Mesh mesh)
    {
        mesh.name = Path.GetFileNameWithoutExtension(path);
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        existing.Clear();
        EditorUtility.CopySerialized(mesh, existing);
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(mesh);
        return existing;
    }
}
