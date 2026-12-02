using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DuskPatrol
{
    public sealed class MeshPart
    {
        public Mesh Mesh;
        public int MaterialId;
    }

    public sealed class JetModel
    {
        public MeshPart[] BodyParts;
        public Mesh Flame;
        public Mesh Missile;
    }

    public static class JetFactory
    {
        private static readonly Color Grey = Rgb(0.74f, 0.78f, 0.84f);
        private static readonly Color Slate = Rgb(0.40f, 0.46f, 0.60f);
        private static readonly Color Pale = Rgb(0.84f, 0.86f, 0.90f);
        private static readonly Color Radome = Rgb(0.25f, 0.27f, 0.36f);
        private static readonly Color Dark = Rgb(0.13f, 0.11f, 0.18f);
        private static readonly Color Nozzle = Rgb(0.34f, 0.29f, 0.33f);
        private static readonly Color Red = Rgb(0.92f, 0.31f, 0.16f);
        private static readonly Color White = Rgb(0.95f, 0.93f, 0.88f);
        private static readonly Color Glass = Rgb(0.99f, 0.74f, 0.27f);
        private static readonly Color Glow = Rgb(1.0f, 0.60f, 0.24f);

        private struct Vertex
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Color Color;
            public int Material;
        }

        private sealed class Builder
        {
            private readonly List<Vertex> vertices = new List<Vertex>();

            public void Push(Vector3 position, Vector3 normal, Color color, int material)
            {
                vertices.Add(new Vertex { Position = position, Normal = normal, Color = color, Material = material });
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Func<Vector3, Vector3, Color> color, int material, Vector3 center)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1.0e-12f)
                    return;
                normal.Normalize();
                Vector3 centroid = (a + b + c) / 3.0f;
                if (Vector3.Dot(normal, centroid - center) < 0.0f)
                    normal = -normal;
                Color selected = color(normal, centroid);
                Push(a, normal, selected, material);
                Push(b, normal, selected, material);
                Push(c, normal, selected, material);
            }

            public void Loft(Vector3[][] rings, Func<Vector3, Vector3, Color>[] colors, int material = 0, bool caps = true)
            {
                if (rings.Length < 2)
                    return;
                int count = rings[0].Length;
                for (int section = 0; section + 1 < rings.Length; section++)
                {
                    Vector3[] a = rings[section];
                    Vector3[] b = rings[section + 1];
                    Vector3 center = Vector3.zero;
                    foreach (Vector3 point in a)
                        center += point;
                    foreach (Vector3 point in b)
                        center += point;
                    center /= 2 * count;
                    var color = colors[Mathf.Min(section, colors.Length - 1)];
                    for (int i = 0; i < count; i++)
                    {
                        int next = (i + 1) % count;
                        Triangle(a[i], a[next], b[next], color, material, center);
                        Triangle(a[i], b[next], b[i], color, material, center);
                    }
                    if (caps && (section == 0 || section + 2 == rings.Length))
                    {
                        Vector3[] ring = section == 0 ? a : b;
                        Vector3 capCenter = Vector3.zero;
                        foreach (Vector3 point in ring)
                            capCenter += point / count;
                        for (int i = 0; i < count; i++)
                        {
                            int next = (i + 1) % count;
                            Triangle(capCenter, ring[i], ring[next], color, material, center);
                        }
                    }
                }
            }

            public void Beam(Vector3 a, Vector3 b, float width, Func<Vector3, Vector3, Color> color)
            {
                Vector3 direction = b - a;
                Vector3 up = Mathf.Abs(direction.y) > Mathf.Abs(direction.x) + Mathf.Abs(direction.z)
                    ? Vector3.right
                    : Vector3.up;
                Vector3 side = Vector3.Cross(direction, up).normalized * width;
                Vector3 top = Vector3.Cross(direction, side).normalized * width;
                Vector3[] ringA = { a + side + top, a - side + top, a - side - top, a + side - top };
                Vector3[] ringB = { b + side + top, b - side + top, b - side - top, b + side - top };
                Loft(new[] { ringA, ringB }, new[] { color });
            }

            public MeshPart[] ToMeshParts(string name)
            {
                return vertices.GroupBy(v => v.Material).Select(group =>
                {
                    var mesh = new Mesh { name = name + " Material " + group.Key };
                    mesh.SetVertices(group.Select(v => v.Position).ToList());
                    mesh.SetNormals(group.Select(v => v.Normal).ToList());
                    mesh.SetColors(group.Select(v => v.Color).ToList());
                    mesh.SetTriangles(Enumerable.Range(0, group.Count()).ToArray(), 0);
                    mesh.RecalculateBounds();
                    return new MeshPart { Mesh = mesh, MaterialId = group.Key };
                }).ToArray();
            }
        }

        private static JetModel cached;

        public static JetModel BuildJet()
        {
            if (cached == null)
                cached = BuildJetInternal();
            return cached;
        }

        private static JetModel BuildJetInternal()
        {
            var builder = new Builder();
            Func<Vector3, Vector3, Color> camo = CamoColor;
            builder.Loft(new[]
            {
                Ellipse(10.4f, 0.05f, 0.05f, 0.0f),
                Ellipse(9.2f, 0.34f, 0.32f, 0.02f),
                Ellipse(7.6f, 0.62f, 0.58f, 0.08f),
                Ellipse(5.6f, 0.88f, 0.82f, 0.20f),
                Ellipse(3.2f, 1.02f, 0.95f, 0.30f),
                Ellipse(0.5f, 1.05f, 0.90f, 0.30f),
                Ellipse(-3.5f, 1.00f, 0.80f, 0.25f),
                Ellipse(-7.0f, 0.80f, 0.60f, 0.20f),
                Ellipse(-8.9f, 0.32f, 0.28f, 0.20f)
            }, new[] { Flat(Radome), Flat(Radome), camo, camo, camo, camo, camo, camo });

            foreach (int sign in new[] { 1, -1 })
            {
                float s = sign;
                builder.Loft(new[]
                {
                    Ellipse(2.66f, 0.50f, 0.56f, -0.20f, 8, s * 1.46f),
                    Ellipse(2.60f, 0.64f, 0.70f, -0.20f, 8, s * 1.46f),
                    Ellipse(1.50f, 0.80f, 0.82f, -0.18f, 8, s * 1.42f),
                    Ellipse(-2.00f, 0.90f, 0.86f, -0.14f, 8, s * 1.36f),
                    Ellipse(-6.50f, 0.86f, 0.82f, -0.12f, 8, s * 1.32f),
                    Ellipse(-8.40f, 0.80f, 0.78f, -0.12f, 8, s * 1.32f),
                    Ellipse(-9.50f, 0.60f, 0.60f, -0.12f, 8, s * 1.32f)
                }, new[] { Flat(Dark), camo, camo, camo, camo, Flat(Nozzle) });

                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8.0f * Mathf.PI * 2.0f;
                    float b = (i + 1) / 8.0f * Mathf.PI * 2.0f;
                    var center = new Vector3(s * 1.32f, -0.12f, -9.52f);
                    builder.Push(center, Vector3.back, Glow, 4);
                    builder.Push(center + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.0f) * 0.5f, Vector3.back, Glow, 4);
                    builder.Push(center + new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0.0f) * 0.5f, Vector3.back, Glow, 4);
                }

                builder.Loft(new[] { Foil(s * 0.8f, 5.2f, 4.5f, 0.10f, 0.26f), Foil(s * 1.75f, 0.5f, 2.5f, 0.08f, 0.14f) }, new[] { camo });
                builder.Loft(new[]
                {
                    Foil(s * 1.7f, 7.6f, -1.3f, 0.26f, 0.05f),
                    Foil(s * 4.2f, 4.4f, -2.5f, 0.16f, 0.00f),
                    Foil(s * 6.4f, 2.0f, -3.7f, 0.09f, -0.05f)
                }, new[] { camo, camo });
                builder.Loft(new[] { Foil(s * 1.9f, 3.0f, -7.4f, 0.14f, 0.0f), Foil(s * 4.3f, 1.2f, -8.5f, 0.07f, -0.02f) }, new[] { camo });
                builder.Loft(new[]
                {
                    Fin(0.55f, s * 1.35f, 3.6f, -6.30f, 0.14f),
                    Fin(2.80f, s * 2.12f, 2.0f, -7.37f, 0.09f),
                    Fin(3.50f, s * 2.35f, 1.5f, -7.70f, 0.07f)
                }, new[] { camo, Flat(Red) });
                builder.Beam(new Vector3(s * 3.9f, -0.42f, -0.6f), new Vector3(s * 3.9f, -0.05f, -1.0f), 0.09f, Flat(Slate));
                builder.Beam(new Vector3(s * 3.9f, -0.42f, -2.4f), new Vector3(s * 3.9f, -0.05f, -2.6f), 0.09f, Flat(Slate));
            }

            builder.Loft(new[]
            {
                Canopy(6.5f, 0.28f, 0.10f, 0.78f),
                Canopy(5.5f, 0.60f, 0.80f, 0.84f),
                Canopy(4.1f, 0.70f, 0.98f, 0.96f),
                Canopy(2.7f, 0.50f, 0.42f, 1.08f)
            }, new[] { Flat(Glass) }, 3);

            var flame = new Builder();
            for (int i = 0; i < 8; i++)
            {
                float a = i / 8.0f * Mathf.PI * 2.0f;
                float b = (i + 1) / 8.0f * Mathf.PI * 2.0f;
                flame.Push(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0.0f), Vector3.forward, Color.white, 2);
                flame.Push(new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0.0f), Vector3.forward, Color.white, 2);
                flame.Push(Vector3.back, Vector3.forward, Color.white, 2);
            }

            var missile = new Builder();
            missile.Loft(new[]
            {
                Ellipse(2.3f, 0.03f, 0.03f, 0.0f, 6),
                Ellipse(1.5f, 0.19f, 0.19f, 0.0f, 6),
                Ellipse(0.9f, 0.19f, 0.19f, 0.0f, 6),
                Ellipse(-1.3f, 0.19f, 0.19f, 0.0f, 6),
                Ellipse(-1.6f, 0.13f, 0.13f, 0.0f, 6)
            }, new[] { Flat(Red), Flat(Red), Flat(White), Flat(Dark) });
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? 0.5f : 0.0f;
                float y = i == 0 ? 0.0f : 0.5f;
                Vector3[] points = { new Vector3(x, y, -0.9f), new Vector3(x, y, -1.55f), new Vector3(-x, -y, -1.55f), new Vector3(-x, -y, -0.9f) };
                var ringA = points.Select(p => p + new Vector3(y != 0.0f ? 0.0f : 0.03f, x != 0.0f ? 0.03f : 0.0f, 0.0f)).ToArray();
                var ringB = points.Select(p => p - new Vector3(y != 0.0f ? 0.0f : 0.03f, x != 0.0f ? 0.03f : 0.0f, 0.0f)).ToArray();
                missile.Loft(new[] { ringA, ringB }, new[] { Flat(Slate) });
            }

            return new JetModel
            {
                BodyParts = builder.ToMeshParts("Fighter"),
                Flame = flame.ToMeshParts("Afterburner")[0].Mesh,
                Missile = missile.ToMeshParts("Missile")[0].Mesh
            };
        }

        private static Vector3[] Ellipse(float z, float radiusX, float radiusY, float centerY, int count = 10, float centerX = 0.0f)
        {
            var ring = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float angle = (i + 0.5f) / count * Mathf.PI * 2.0f;
                ring[i] = new Vector3(centerX + Mathf.Cos(angle) * radiusX, centerY + Mathf.Sin(angle) * radiusY, z);
            }
            return ring;
        }

        private static Vector3[] Foil(float x, float chord, float centerZ, float thickness, float y)
        {
            return new[]
            {
                new Vector3(x, y, centerZ + 0.5f * chord),
                new Vector3(x, y + thickness, centerZ + 0.2f * chord),
                new Vector3(x, y + 0.8f * thickness, centerZ - 0.25f * chord),
                new Vector3(x, y + 0.1f * thickness, centerZ - 0.5f * chord),
                new Vector3(x, y - 0.3f * thickness, centerZ - 0.25f * chord),
                new Vector3(x, y - 0.45f * thickness, centerZ + 0.2f * chord)
            };
        }

        private static Vector3[] Fin(float y, float centerX, float chord, float centerZ, float thickness)
        {
            return new[]
            {
                new Vector3(centerX, y, centerZ + 0.5f * chord),
                new Vector3(centerX + thickness, y, centerZ + 0.1f * chord),
                new Vector3(centerX + thickness * 0.6f, y, centerZ - 0.5f * chord),
                new Vector3(centerX - thickness * 0.6f, y, centerZ - 0.5f * chord),
                new Vector3(centerX - thickness, y, centerZ + 0.1f * chord)
            };
        }

        private static Vector3[] Canopy(float z, float width, float height, float baseY)
        {
            return new[]
            {
                new Vector3(-width, baseY - 0.10f, z),
                new Vector3(-width * 0.86f, baseY + 0.72f * height, z),
                new Vector3(-width * 0.36f, baseY + height, z),
                new Vector3(width * 0.36f, baseY + height, z),
                new Vector3(width * 0.86f, baseY + 0.72f * height, z),
                new Vector3(width, baseY - 0.10f, z)
            };
        }

        private static Func<Vector3, Vector3, Color> Flat(Color color)
        {
            return (normal, centroid) => color;
        }

        private static Color CamoColor(Vector3 normal, Vector3 centroid)
        {
            if (normal.y < -0.35f)
                return Pale;
            float value = Mathf.Sin(centroid.z * 0.62f + centroid.x * 0.95f) +
                          Mathf.Sin(centroid.z * 0.27f - centroid.x * 0.7f + 1.9f);
            return value > 0.42f ? Slate : Grey;
        }

        private static Color Rgb(float red, float green, float blue)
        {
            return new Color(red, green, blue, 1.0f);
        }
    }
}
