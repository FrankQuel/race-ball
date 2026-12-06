using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RaceBall.StageThree.Editor
{
    internal sealed class CircuitMesh
    {
        private readonly List<Vector3> positions = new();
        private readonly List<Vector2> texcoords = new();
        private readonly List<int>[] indices;
        private readonly Vector3 origin;

        public CircuitMesh(Vector3 origin, int materials)
        {
            this.origin = origin;
            indices = Enumerable.Range(0, materials).Select(_ => new List<int>()).ToArray();
        }

        public void Quad(int layer, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float width = 1, float length = 1)
        {
            int first = positions.Count;
            positions.Add(a - origin); positions.Add(b - origin);
            positions.Add(c - origin); positions.Add(d - origin);
            texcoords.Add(Vector2.zero); texcoords.Add(new Vector2(0, length));
            texcoords.Add(new Vector2(width, length)); texcoords.Add(new Vector2(width, 0));
            var mesh = indices[layer];
            mesh.Add(first); mesh.Add(first + 1); mesh.Add(first + 2);
            mesh.Add(first); mesh.Add(first + 2); mesh.Add(first + 3);
        }

        public void Box(int layer, Vector3 at, Vector3 size, Quaternion direction)
        {
            var half = size * .5f;
            Vector3 P(float x, float y, float z) => at + direction * Vector3.Scale(half, new Vector3(x, y, z));
            Prism(layer, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1),
                P(-1, -1, -1), P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1));
        }

        public void Prism(int layer, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e, Vector3 f, Vector3 g, Vector3 h)
        {
            Quad(layer, a, b, c, d);
            Quad(layer, h, g, f, e);
            Quad(layer, e, f, b, a);
            Quad(layer, d, c, g, h);
            Quad(layer, e, a, d, h);
            Quad(layer, b, f, g, c);
        }

        public void Beam(int layer, Vector3 from, Vector3 to, float width, float depth)
        {
            Vector3 delta = to - from;
            Vector3 up = Mathf.Abs(Vector3.Dot(delta.normalized, Vector3.up)) > .93f ? Vector3.forward : Vector3.up;
            Box(layer, (from + to) * .5f, new Vector3(width, depth, delta.magnitude), Quaternion.LookRotation(delta, up));
        }

        public void Revolve(int layer, Vector3 at, Quaternion rotation, int sides, params Vector2[] profile)
        {
            Vector3 Point(Vector2 section, int n)
            {
                float angle = Mathf.PI * 2 * n / sides;
                return at + rotation * new Vector3(Mathf.Cos(angle) * section.x, section.y, Mathf.Sin(angle) * section.x);
            }
            for (int section = 0; section < profile.Length - 1; section++)
            {
                var lower = profile[section];
                var upper = profile[section + 1];
                for (int n = 0; n < sides; n++)
                    Quad(layer, Point(lower, n), Point(upper, n), Point(upper, n + 1), Point(lower, n + 1));
            }
        }

        public void Arc(int layer, Vector3 at, Quaternion rotation, float radius, float width, float depth,
            int divisions, float from = 0, float to = 360)
        {
            Vector3 Point(float angle, float r)
            {
                float theta = angle * Mathf.Deg2Rad;
                return at + rotation * new Vector3(Mathf.Cos(theta) * r, Mathf.Sin(theta) * r, 0);
            }
            for (int n = 0; n < divisions; n++)
            {
                float a = Mathf.Lerp(from, to, (float)n / divisions);
                float b = Mathf.Lerp(from, to, (float)(n + 1) / divisions);
                Vector3 front = rotation * Vector3.forward * (depth * .5f);
                Vector3 i0 = Point(a, radius - width * .5f), i1 = Point(b, radius - width * .5f);
                Vector3 o0 = Point(a, radius + width * .5f), o1 = Point(b, radius + width * .5f);
                Prism(layer, i0 + front, o0 + front, o1 + front, i1 + front,
                    i0 - front, o0 - front, o1 - front, i1 - front);
            }
        }

        public GameObject Save(string name, Transform parent, string asset, Material[] materials)
        {
            if (positions.Count == 0) throw new InvalidOperationException($"Empty circuit mesh {name}.");
            var mesh = new Mesh { name = name, indexFormat = positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(positions);
            mesh.SetUVs(0, texcoords);
            mesh.subMeshCount = indices.Length;
            for (int i = 0; i < indices.Length; i++) mesh.SetTriangles(indices[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            if (AssetDatabase.LoadMainAssetAtPath(asset) == null) AssetDatabase.CreateAsset(mesh, asset);
            else AssetDatabase.AddObjectToAsset(mesh, asset);
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(parent);
            item.transform.SetPositionAndRotation(origin, Quaternion.identity);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            item.GetComponent<MeshRenderer>().sharedMaterials = materials;
            return item;
        }
    }
}
