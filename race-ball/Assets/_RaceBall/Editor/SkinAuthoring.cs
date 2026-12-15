using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RaceBall.StageTwo.Editor
{
    internal static class SkinAuthoring
    {
        private const string Root = "Assets/_RaceBall/";
        private static Texture2D detailNormal, metallicMap, energyMap;
        private static readonly string[] FolderNames = { "Default", "NeonSkyway", "CyberCity", "VolcanicTech", "CosmicCircuit", "OnlineMultiplayer", "GlobalRanking", "RankingChampion", "TripleChampion" };

        public static GameObject[] Generate()
        {
            var prefabs = new GameObject[9];
            string playerPath = Root + "Prefabs/Player/PlayerBall.prefab";
            GameObject original = AssetDatabase.LoadAssetAtPath<GameObject>(playerPath);
            var defaultCopy = new GameObject("Default Visual");
            foreach (Transform child in original.transform)
                if (child.GetComponent<Renderer>() != null) Object.Instantiate(child.gameObject, defaultCopy.transform, false).name = child.name;
            prefabs[0] = Save(defaultCopy, 0);
            GenerateMicroMaps();

            Palette[] styles =
            {
                new("#273850", "#CFD9E0", "#F2F6FC", "#13CBFF", "#FF7E20", 5, 6, 1),
                new("#141326", "#262043", "#6432B7", "#03E7FF", "#AF49FF", 7, 8, 2),
                new("#240E09", "#362421", "#683728", "#FF5710", "#FFB42A", 7, 6, 3),
                new("#100C29", "#251F71", "#6D2EA0", "#F4AA26", "#AB42FF", 5, 5, 4),
                new("#162028", "#29333D", "#34475A", "#19FFF0", "#FC2941", 6, 6, 5),
                new("#152323", "#777F89", "#C1C9D1", "#13EE61", "#9AFFB3", 6, 7, 6),
                new("#613918", "#DA9427", "#FFF4DC", "#FFBB32", "#FFF0A0", 5, 6, 7),
                new("#20152F", "#2C2250", "#C0B4DC", "#FFD060", "#AD35FF", 8, 6, 8)
            };
            for (int index = 1; index < prefabs.Length; index++) prefabs[index] = Design(index, styles[index - 1]);
            return prefabs;
        }

        private static GameObject Design(int id, Palette p)
        {
            string name = FolderNames[id];
            Material[] materials =
            {
                CreateMaterial(name, "Chassis", p.Chassis, .63f, .42f),
                CreateMaterial(name, "Plating", p.Panel, id == 1 ? .26f : .74f, .5f),
                CreateMaterial(name, "Accent Plates", p.Trim, id is 1 or 7 ? .35f : .65f, .62f),
                CreateMaterial(name, "Energy Primary", p.Emission, .15f, .45f, 1.65f),
                CreateMaterial(name, "Energy Secondary", p.Emission2, .17f, .48f, 1.42f)
            };
            var shell = new Shell(5);
            shell.Patch(0, 0, 180, 0, 360, .476f, 36, 60, 0, 0);
            for (int row = 0; row < p.Rows; row++)
            {
                float step = 152f / p.Rows;
                float low = 14f + row * step + 1.3f;
                float high = low + step - 2.8f;
                float width = 360f / p.Columns;
                for (int sector = 0; sector < p.Columns; sector++)
                {
                    float from = sector * width + (row % 2) * width * .43f + 1.15f;
                    int style = (sector + row + id) % 4 == 0 ? 2 : 1;
                    shell.Patch(style, low, high, from, from + width - 2.5f, .498f, 6, 10, p.Bend, 2.2f);
                    if ((sector + row) % 2 == 0 && id != 4 && id != 5)
                    {
                        float seam = Mathf.Lerp(low, high, id is 1 or 6 ? .28f : .66f);
                        var trace = new List<Vector3>();
                        for (int i = 0; i <= 10; i++)
                        {
                            float t = i / 10f;
                            float zig = id == 3 ? Mathf.Sin(t * 4 * Mathf.PI) * 3.4f : Mathf.Clamp01(2.2f - 4.4f * t) * 4f;
                            trace.Add(Shell.At(seam + zig, from + Mathf.Lerp(6f, width - 9f, t)));
                        }
                        shell.Ribbon(id == 7 ? 4 : 3, trace, id == 3 ? .013f : .018f, .503f);
                    }

                    if (id is 2 or 3 or 6 && sector % 2 == 1 && row % 2 == 0)
                    {
                        for (int grille = 0; grille < 3; grille++)
                        {
                            float v = from + width * .38f + grille * 4.6f;
                            shell.Ribbon(4, new List<Vector3> { Shell.At(low + 3f, v), Shell.At(low + 9f, v + 3f) }, .012f, .501f);
                        }
                    }
                }
            }

            float widthBand = id is 4 or 8 ? .024f : .017f;
            switch (id)
            {
                case 1:
                    shell.Ring(3, 95, Quaternion.Euler(28, 0, -22), .020f, .509f);
                    shell.Ring(4, 55, Quaternion.Euler(28, 0, -22), .008f, .507f);
                    break;
                case 2:
                    shell.Ring(3, 92, Quaternion.Euler(-25, 0, 39), .016f, .507f, 4.8f, 8);
                    shell.Ring(4, 101, Quaternion.Euler(-25, 0, 39), .013f, .508f, 4.8f, 8);
                    break;
                case 3:
                    shell.Ring(3, 89, Quaternion.Euler(15, 0, 36), .020f, .507f, 7f, 11);
                    shell.Ring(4, 119, Quaternion.Euler(15, 0, 36), .014f, .505f, 5f, 9);
                    break;
                case 4:
                    shell.Ring(3, 76, Quaternion.Euler(25, 0, 31), widthBand, .512f);
                    shell.Ring(3, 108, Quaternion.Euler(-43, 0, -13), widthBand, .508f);
                    shell.Ring(4, 97, Quaternion.Euler(5, 0, 49), .009f, .504f);
                    for (int i = 0; i < 36; i++)
                        shell.Gem(4, Shell.At(23f + (i * 37.619f) % 138f, (i * 137.51f) % 360f), .0065f, .506f);
                    break;
                case 5:
                    shell.Ring(3, 85, Quaternion.Euler(27, 0, 36), .027f, .513f, 5f, 4);
                    shell.Ring(4, 95, Quaternion.Euler(-36, 0, -39), .026f, .511f, 5f, 4);
                    shell.Ring(3, 78, Quaternion.Euler(27, 0, 36), .009f, .506f, 5f, 4);
                    shell.Ring(4, 102, Quaternion.Euler(-36, 0, -39), .009f, .506f, 5f, 4);
                    break;
                case 6:
                    shell.Ring(3, 78, Quaternion.Euler(22, 0, -28), .023f, .505f, 5f, 6);
                    shell.Ring(3, 111, Quaternion.Euler(22, 0, -28), .015f, .505f, 5f, 6);
                    break;
                case 7:
                    shell.Ring(3, 67, Quaternion.Euler(20, 0, 16), .020f, .507f, 6f, 7);
                    shell.Ring(3, 114, Quaternion.Euler(20, 0, 16), .020f, .507f, 6f, 7);
                    for (int i = 0; i < 7; i++) shell.Gem(4, Shell.At(45, i * (360f / 7)), .023f, .511f);
                    break;
                case 8:
                    foreach (float lean in new[] { 71f, 89f, 107f })
                        shell.Ring(3, lean, Quaternion.Euler(16, 0, -34), widthBand, .513f, 3f, 4);
                    shell.Ring(4, 132, Quaternion.Euler(16, 0, -34), .021f, .508f, 6f, 7);
                    for (int i = 0; i < 12; i++) shell.Gem(i % 3 == 0 ? 3 : 2, Shell.At(i % 2 == 0 ? 46 : 139, 30 * i), .022f, .511f);
                    break;
            }

            foreach (Vector3 axis in new[] { Vector3.right, Vector3.left })
            {
                Quaternion rotation = Quaternion.FromToRotation(Vector3.up, axis);
                shell.Cap(0, 22f, rotation, .502f);
                shell.Ring(2, 20f, rotation, .048f, .509f);
                shell.Ring(id is 2 or 4 or 8 ? 4 : 3, 14f, rotation, .031f, .511f, 1.5f, 4);
                shell.Cap(id is 7 or 8 ? 4 : 1, 9f, rotation, .51f);
                shell.Gem(3, axis, .019f, .513f);
            }
            var root = new GameObject(name + " Visual", typeof(MeshFilter), typeof(MeshRenderer));
            string meshPath = Root + "Art/Models/Balls/" + name + ".asset";
            PhaseTwoSetup.Folder(Path.GetDirectoryName(meshPath));
            Mesh mesh = shell.Create(name);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, meshPath);
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            root.GetComponent<MeshRenderer>().sharedMaterials = materials;
            return Save(root, id);
        }

        private static void GenerateMicroMaps()
        {
            detailNormal = MakeMap("Alloy Micro Normal", (x, y) =>
            {
                float nx = Mathf.Sin(x * Mathf.PI * 48f + Mathf.Sin(y * Mathf.PI * 12f) * .21f) * .066f;
                float ny = Mathf.Sin(y * Mathf.PI * 30f) * .036f;
                return new Color(.5f + nx, .5f + ny, 1f, 1f);
            }, true, true);
            metallicMap = MakeMap("Brushed Metal Smoothness", (x, y) =>
            {
                float w = Mathf.Sin(2f * Mathf.PI * (x * 19f + Mathf.Sin(y * 2f * Mathf.PI * 5) * .04f));
                return new Color(.73f + w * .09f, 0, 0, .60f + w * .095f);
            }, true, false);
            energyMap = MakeMap("Conduit Energy", (x, y) =>
            {
                float light = .66f + .33f * (1f - Mathf.Abs(2f * y - 1f));
                return new Color(light, light, light, 1);
            }, false, false);
        }

        private static Texture2D MakeMap(string name, Func<float, float, Color> pixel, bool linear, bool normal)
        {
            string path = Root + "Art/Textures/Balls/" + name + ".png";
            PhaseTwoSetup.Folder(Path.GetDirectoryName(path));
            if (!File.Exists(path))
            {
                var texture = new Texture2D(128, 128, TextureFormat.RGBA32, false, linear);
                for (int y = 0; y < texture.height; y++)
                    for (int x = 0; x < texture.width; x++) texture.SetPixel(x, y, pixel(x / 128f, y / 128f));
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
            }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = !linear;
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 2;
            importer.maxTextureSize = 128;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreateMaterial(string skin, string name, Color color, float metal, float smooth, float emission = 0f)
        {
            string path = Root + "Art/Materials/Balls/" + skin + "/" + name + ".mat";
            PhaseTwoSetup.Folder(Path.GetDirectoryName(path));
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Smoothness", smooth);
            if (emission > 0)
            {
                material.SetTexture("_EmissionMap", energyMap);
                material.SetColor("_EmissionColor", color * emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                material.EnableKeyword("_EMISSION");
            }
            else
            {
                material.SetTexture("_BumpMap", detailNormal);
                material.SetFloat("_BumpScale", .22f);
                material.EnableKeyword("_NORMALMAP");
                if (metal >= .6f)
                {
                    material.SetTexture("_MetallicGlossMap", metallicMap);
                    material.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static GameObject Save(GameObject visual, int id)
        {
            string directory = Root + "Prefabs/BallSkins";
            PhaseTwoSetup.Folder(directory);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(visual, directory + "/" + FolderNames[id] + ".prefab");
            Object.DestroyImmediate(visual);
            return prefab;
        }

        private readonly struct Palette
        {
            public readonly Color Chassis, Panel, Trim, Emission, Emission2;
            public readonly int Rows, Columns;
            public readonly float Bend;
            public Palette(string chassis, string panel, string trim, string emission, string accent, int rows, int columns, float bend)
            {
                ColorUtility.TryParseHtmlString(chassis, out Chassis);
                ColorUtility.TryParseHtmlString(panel, out Panel);
                ColorUtility.TryParseHtmlString(trim, out Trim);
                ColorUtility.TryParseHtmlString(emission, out Emission);
                ColorUtility.TryParseHtmlString(accent, out Emission2);
                Rows = rows; Columns = columns; Bend = bend;
            }
        }

        private sealed class Shell
        {
            private readonly List<Vector3> positions = new(), normals = new();
            private readonly List<Vector2> uv = new();
            private readonly List<int>[] triangles;

            public Shell(int materials)
            {
                triangles = new List<int>[materials];
                for (int i = 0; i < materials; i++) triangles[i] = new List<int>();
            }

            public static Vector3 At(float latitude, float longitude)
            {
                float a = latitude * Mathf.Deg2Rad, b = longitude * Mathf.Deg2Rad;
                return new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
            }

            private void Add(Vector3 direction, float radius, Vector2 mapping)
            {
                positions.Add(direction * radius);
                normals.Add(direction.normalized);
                uv.Add(mapping);
            }

            public void Patch(int material, float low, float high, float from, float to, float radius, int rows, int cols, float bend, float chamfer)
            {
                int start = positions.Count;
                for (int y = 0; y <= rows; y++)
                {
                    float t = (float)y / rows;
                    float notch = Mathf.Max(0f, 1f - Mathf.Min(t, 1f - t) * 6f) * chamfer;
                    for (int x = 0; x <= cols; x++)
                    {
                        float u = (float)x / cols;
                        float angle = Mathf.Lerp(from + notch, to - notch, u) + Mathf.Sin(t * Mathf.PI * 2f) * bend;
                        Add(At(Mathf.Lerp(low, high, t), angle), radius, new Vector2(u, t));
                    }
                }
                QuadGrid(material, start, rows, cols);
            }

            public void Cap(int material, float radiusAngle, Quaternion tilt, float radius)
            {
                int start = positions.Count;
                const int rows = 6, cols = 48;
                for (int y = 0; y <= rows; y++)
                    for (int x = 0; x <= cols; x++)
                        Add(tilt * At(radiusAngle * y / rows, 360f * x / cols), radius, new Vector2(x / (float)cols, y / (float)rows));
                QuadGrid(material, start, rows, cols);
            }

            private void QuadGrid(int material, int start, int rows, int cols)
            {
                for (int y = 0; y < rows; y++)
                    for (int x = 0; x < cols; x++)
                    {
                        int a = start + y * (cols + 1) + x;
                        Quad(material, a, a + 1, a + cols + 2, a + cols + 1);
                    }
            }

            private void Quad(int material, int a, int b, int c, int d)
            {
                List<int> list = triangles[material];
                if (Vector3.Dot(Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]), normals[a]) >= 0)
                { list.Add(a); list.Add(b); list.Add(c); list.Add(a); list.Add(c); list.Add(d); }
                else
                { list.Add(a); list.Add(c); list.Add(b); list.Add(a); list.Add(d); list.Add(c); }
            }

            public void Ring(int material, float latitude, Quaternion tilt, float width, float radius, float wave = 0f, int repeats = 1)
            {
                var points = new List<Vector3>(121);
                for (int i = 0; i <= 120; i++)
                {
                    float t = i / 120f;
                    points.Add(tilt * At(latitude + Mathf.Sin(t * 2 * Mathf.PI * repeats) * wave, t * 360f));
                }
                Ribbon(material, points, width, radius);
            }

            public void Ribbon(int material, List<Vector3> path, float width, float radius)
            {
                int start = positions.Count;
                for (int i = 0; i < path.Count; i++)
                {
                    Vector3 tangent = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                    Vector3 side = Vector3.Cross(path[i], tangent).normalized * width / radius * .5f;
                    float t = i / (float)(path.Count - 1);
                    Add((path[i] - side).normalized, radius, new Vector2(t, 0));
                    Add((path[i] + side).normalized, radius, new Vector2(t, 1));
                    if (i > 0) Quad(material, start + i * 2 - 2, start + i * 2 - 1, start + i * 2 + 1, start + i * 2);
                }
            }

            public void Gem(int material, Vector3 direction, float width, float radius)
            {
                Vector3 n = direction.normalized;
                Vector3 a = Vector3.Cross(n, Mathf.Abs(n.y) < .94f ? Vector3.up : Vector3.right).normalized * width;
                Vector3 b = Vector3.Cross(n, a);
                int i = positions.Count;
                Add((n + a).normalized, radius, new Vector2(0, .5f));
                Add((n + b).normalized, radius, new Vector2(.5f, 1));
                Add((n - a).normalized, radius, new Vector2(1, .5f));
                Add((n - b).normalized, radius, new Vector2(.5f, 0));
                Quad(material, i, i + 1, i + 2, i + 3);
            }

            public Mesh Create(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.subMeshCount = triangles.Length;
                for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i, false);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
