using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Game
{
    // Meshes the round maps need that a cube can't give: edge blocks cut along the circle (so round
    // layers look smooth, not stair-stepped), stone pillar boxes, ring walls and the Funnel's slopes.
    // Built at runtime on every peer from the same numbers, so nothing here is synced.
    public static class BlockShapes
    {
        const int CircleSegments = 128;

        // A block's footprint (the square cell, centered at `center`, `half` wide each way) cut to a
        // circle of `radius` around the origin, extruded `height` tall. Vertices are in the block's
        // local space, divided by its scale, so it drops into the block's MeshFilter as is.
        public static Mesh ClippedCell(Vector2 center, float half, float radius, float height, Vector3 scale)
        {
            var poly = new List<Vector2>
            {
                center + new Vector2(-half, -half), center + new Vector2(half, -half),
                center + new Vector2(half, half), center + new Vector2(-half, half),
            };
            // Sutherland-Hodgman: clip against each edge of a fine polygon approximating the circle
            for (int i = 0; i < CircleSegments && poly.Count > 2; i++)
            {
                float a0 = i * Mathf.PI * 2f / CircleSegments, a1 = (i + 1) * Mathf.PI * 2f / CircleSegments;
                var e0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius;
                var e1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius;
                poly = ClipAgainst(poly, e0, e1);
            }

            var outline = new List<Vector2>(poly.Count);
            foreach (var p in poly) outline.Add(new Vector2((p.x - center.x) / scale.x, (p.y - center.y) / scale.z));
            return Prism(outline, height / scale.y);
        }

        // Keep the part of `poly` on the inner side of the edge e0 -> e1 (counter-clockwise circle)
        static List<Vector2> ClipAgainst(List<Vector2> poly, Vector2 e0, Vector2 e1)
        {
            var output = new List<Vector2>();
            Vector2 edge = e1 - e0;
            float Side(Vector2 p) => edge.x * (p.y - e0.y) - edge.y * (p.x - e0.x); // > 0 = inside
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 cur = poly[i], prev = poly[(i + poly.Count - 1) % poly.Count];
                float sc = Side(cur), sp = Side(prev);
                if (sc >= 0f)
                {
                    if (sp < 0f) output.Add(Vector2.Lerp(prev, cur, sp / (sp - sc)));
                    output.Add(cur);
                }
                else if (sp >= 0f)
                {
                    output.Add(Vector2.Lerp(prev, cur, sp / (sp - sc)));
                }
            }
            return output;
        }

        // A convex outline (x, z) extruded from -height/2 to +height/2, with flat-shaded faces
        static Mesh Prism(List<Vector2> outline, float height)
        {
            var b = new Builder();
            float top = height / 2f, bottom = -height / 2f;
            int n = outline.Count;
            Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);
            Vector2 TopUv(Vector2 p) => new Vector2(p.x + 0.5f, p.y + 0.5f);

            for (int i = 1; i < n - 1; i++)
            {
                b.Tri(V(outline[0], top), V(outline[i], top), V(outline[i + 1], top), Vector3.up,
                    TopUv(outline[0]), TopUv(outline[i]), TopUv(outline[i + 1]));
                b.Tri(V(outline[0], bottom), V(outline[i], bottom), V(outline[i + 1], bottom), Vector3.down,
                    TopUv(outline[0]), TopUv(outline[i]), TopUv(outline[i + 1]));
            }
            float u = 0f;
            Vector2 middle = Vector2.zero;
            foreach (var p in outline) middle += p / n;
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = outline[i], p1 = outline[(i + 1) % n];
                float len = (p1 - p0).magnitude;
                if (len < 0.0001f) continue;
                Vector2 mid = (p0 + p1) / 2f - middle;
                var outward = new Vector3(p1.y - p0.y, 0f, -(p1.x - p0.x)).normalized;
                if (Vector3.Dot(outward, new Vector3(mid.x, 0f, mid.y)) < 0f) outward = -outward;
                b.Quad(V(p0, bottom), V(p1, bottom), V(p1, top), V(p0, top), outward,
                    new Vector2(u, 0f), new Vector2(u + len, 0f), new Vector2(u + len, 1f), new Vector2(u, 1f));
                u += len;
            }
            return b.ToMesh("ClippedBlock");
        }

        // A box `size` big centered on its origin, textured in meters (one texture tile per meter on
        // every face), so tall stone pillars don't stretch their texture
        public static Mesh MeterBox(Vector3 size)
        {
            var b = new Builder();
            Vector3 h = size / 2f;
            // +X / -X
            b.Quad(new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(h.x, h.y, -h.z), Vector3.right,
                new Vector2(0, 0), new Vector2(size.z, 0), new Vector2(size.z, size.y), new Vector2(0, size.y));
            b.Quad(new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, h.y, h.z), Vector3.left,
                new Vector2(0, 0), new Vector2(size.z, 0), new Vector2(size.z, size.y), new Vector2(0, size.y));
            // +Z / -Z
            b.Quad(new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z), Vector3.forward,
                new Vector2(0, 0), new Vector2(size.x, 0), new Vector2(size.x, size.y), new Vector2(0, size.y));
            b.Quad(new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z), Vector3.back,
                new Vector2(0, 0), new Vector2(size.x, 0), new Vector2(size.x, size.y), new Vector2(0, size.y));
            // +Y / -Y
            b.Quad(new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z), Vector3.up,
                new Vector2(0, 0), new Vector2(size.x, 0), new Vector2(size.x, size.z), new Vector2(0, size.z));
            b.Quad(new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z), Vector3.down,
                new Vector2(0, 0), new Vector2(size.x, 0), new Vector2(size.x, size.z), new Vector2(0, size.z));
            return b.ToMesh("MeterBox");
        }

        // The inside of a cylinder (faces point inward), from y0 to y1. U wraps once around, so a
        // 360 panorama fits; tileMeters > 0 tiles the texture by world size instead.
        public static Mesh RingWall(float radius, float y0, float y1, int segments, float tileMeters)
        {
            var b = new Builder();
            float circumference = 2f * Mathf.PI * radius, height = y1 - y0;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                var p0 = new Vector3(Mathf.Sin(a0) * radius, 0f, Mathf.Cos(a0) * radius);
                var p1 = new Vector3(Mathf.Sin(a1) * radius, 0f, Mathf.Cos(a1) * radius);
                var inward = -((p0 + p1) / 2f).normalized;
                float u0 = tileMeters > 0f ? circumference * i / segments / tileMeters : i / (float)segments;
                float u1 = tileMeters > 0f ? circumference * (i + 1) / segments / tileMeters : (i + 1) / (float)segments;
                float v1 = tileMeters > 0f ? height / tileMeters : 1f;
                b.Quad(p0 + Vector3.up * y0, p1 + Vector3.up * y0, p1 + Vector3.up * y1, p0 + Vector3.up * y1, inward,
                    new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, v1), new Vector2(u0, v1));
            }
            return b.ToMesh("RingWall");
        }

        // A sloped ring (a funnel section): radius rTop at yTop narrowing to rBottom at yBottom.
        // Double-sided, so it shows and collides from both sides.
        public static Mesh Slope(float rTop, float yTop, float rBottom, float yBottom, int segments, float tileMeters)
        {
            var b = new Builder();
            float slant = new Vector2(rTop - rBottom, yTop - yBottom).magnitude;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 Dir(float a) => new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var t0 = Dir(a0) * rTop + Vector3.up * yTop;
                var t1 = Dir(a1) * rTop + Vector3.up * yTop;
                var b0 = Dir(a0) * rBottom + Vector3.up * yBottom;
                var b1 = Dir(a1) * rBottom + Vector3.up * yBottom;
                // Faces up and inward (toward the middle), the side players land on
                var normal = Vector3.Cross(t1 - b0, b1 - b0).normalized;
                if (normal.y < 0f) normal = -normal;
                float u0 = 2f * Mathf.PI * rTop * i / segments / tileMeters, u1 = 2f * Mathf.PI * rTop * (i + 1) / segments / tileMeters;
                float v = slant / tileMeters;
                b.Quad(b0, b1, t1, t0, normal, new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, v), new Vector2(u0, v));
                b.Quad(b1, b0, t0, t1, -normal, new Vector2(u1, 0f), new Vector2(u0, 0f), new Vector2(u0, v), new Vector2(u1, v));
            }
            return b.ToMesh("FunnelSlope");
        }

        // Collects flat-shaded triangles, fixing each one's winding so it faces `normal`
        class Builder
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector3> normals = new();
            readonly List<Vector2> uvs = new();
            readonly List<int> triangles = new();

            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f)
                {
                    (b, c) = (c, b);
                    (ub, uc) = (uc, ub);
                }
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                normals.Add(normal); normals.Add(normal); normals.Add(normal);
                uvs.Add(ua); uvs.Add(ub); uvs.Add(uc);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                Tri(a, b, c, normal, ua, ub, uc);
                Tri(a, c, d, normal, ua, uc, ud);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                mesh.RecalculateTangents(); // block and wall materials use normal maps
                return mesh;
            }
        }
    }
}
