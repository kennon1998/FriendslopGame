using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // Where things are on the cat model, measured from its actual mesh once it's built and sized,
    // so the face, fur pattern and cosmetics land in the right place without hand-tuned offsets.
    // All positions are in the model root's space: feet at y = -1, facing +Z, on all fours.
    public class CatAnatomy
    {
        public Transform modelRoot;
        public Transform head, neck, upperBack, lowerBack, tailTip;
        public readonly List<Transform> paws = new();
        public readonly List<Transform> ears = new();

        public Vector3 headCenter;   // middle of the skull
        public float headRadius;
        public Vector3 headTop;      // top of the skull between the ears
        public Vector3 noseTip;      // the front-most point of the face
        public Vector3 shoulderTop;  // top of the back over the front legs
        public Vector3 hipTop;       // top of the back over the back legs
        public Vector3 tailEnd;

        // The baked mesh in model root space (for painting the fur)
        public Vector3[] vertices, normals;
        public Vector2[] uv;
        public int[] triangles;
        public Mesh sourceMesh;

        // height: the model's fitted height (ShovelModelGenerator.customModelHeight)
        public static CatAnatomy Measure(Transform modelRoot, Transform model, SkinnedMeshRenderer skin, float height)
        {
            if (skin == null || skin.sharedMesh == null) return null;
            var a = new CatAnatomy { modelRoot = modelRoot, sourceMesh = skin.sharedMesh };
            a.head = ShovelModelGenerator.FindBone(model, "head");
            a.neck = ShovelModelGenerator.FindBone(model, "neck");
            a.upperBack = ShovelModelGenerator.FindBone(model, "back.004");
            a.lowerBack = ShovelModelGenerator.FindBone(model, "back.001");
            a.tailTip = ShovelModelGenerator.FindBone(model, "tail.005") ?? ShovelModelGenerator.FindBone(model, "tail");
            foreach (var name in new[] { "hand.L", "hand.R", "foot.L", "foot.R" })
            {
                var b = ShovelModelGenerator.FindBone(model, name);
                if (b != null) a.paws.Add(b);
            }
            foreach (var name in new[] { "ear.L", "ear.R" })
            {
                var b = ShovelModelGenerator.FindBone(model, name);
                if (b != null) a.ears.Add(b);
            }
            if (a.head == null) return null;

            // Bake the current pose and bring it into model root space (the same way FitModel
            // measures the cat: unscaled bake, then the renderer's full transform)
            var baked = new Mesh();
            skin.BakeMesh(baked, false);
            var verts = baked.vertices;
            var norms = baked.normals;
            var toRoot = modelRoot.worldToLocalMatrix * skin.transform.localToWorldMatrix;
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] = toRoot.MultiplyPoint3x4(verts[i]);
                if (i < norms.Length) norms[i] = toRoot.MultiplyVector(norms[i]).normalized;
            }
            // Which scale BakeMesh applies varies by model export, so snap the result onto the
            // spot FitModel sized the cat to: centered, feet at y = -1, `height` tall
            if (verts.Length > 0)
            {
                var b = new Bounds(verts[0], Vector3.zero);
                foreach (var v in verts) b.Encapsulate(v);
                float k = b.size.y > 0.0001f ? height / b.size.y : 1f;
                for (int i = 0; i < verts.Length; i++)
                    verts[i] = new Vector3((verts[i].x - b.center.x) * k, -1f + (verts[i].y - b.min.y) * k, (verts[i].z - b.center.z) * k);
            }
            a.vertices = verts;
            a.normals = norms;
            a.uv = baked.uv;               // from the baked copy: the source mesh isn't readable in builds
            a.triangles = baked.triangles;
            Object.Destroy(baked);

            a.MeasureHead();
            a.shoulderTop = a.TopAbove(a.Local(a.upperBack ?? a.head), 0.07f);
            a.hipTop = a.TopAbove(a.Local(a.lowerBack ?? a.upperBack ?? a.head), 0.07f);
            a.tailEnd = a.tailTip != null ? a.Local(a.tailTip) : a.hipTop;
            return a;
        }

        public Vector3 Local(Transform t) => modelRoot.InverseTransformPoint(t.position);

        // The skull: the vertices nearest the head bone, minus the ears
        private void MeasureHead()
        {
            Vector3 bone = Local(head);
            // The head is the blob of vertices ahead of the neck: take everything within reach of
            // the head bone, then find its middle and size
            var near = new List<Vector3>();
            foreach (var v in vertices)
                if ((v - bone).sqrMagnitude < 0.6f * 0.6f && v.z > bone.z - 0.12f && v.y > bone.y - 0.06f) near.Add(v);
            if (near.Count == 0) { headCenter = bone; headRadius = 0.25f; headTop = bone; noseTip = bone; return; }

            var b = new Bounds(near[0], Vector3.zero);
            foreach (var v in near) b.Encapsulate(v);
            headCenter = b.center;
            headRadius = Mathf.Max(0.1f, Mathf.Min(b.extents.x, b.extents.z));

            // Top of the skull: the highest point in a narrow strip down the middle (the ears are off to the sides)
            headTop = headCenter;
            float bestY = float.MinValue, bestZ = float.MinValue;
            foreach (var v in near)
            {
                if (Mathf.Abs(v.x - headCenter.x) < headRadius * 0.25f && Mathf.Abs(v.z - headCenter.z) < headRadius * 0.5f && v.y > bestY)
                { bestY = v.y; headTop = v; }
                if (Mathf.Abs(v.x - headCenter.x) < headRadius * 0.3f && v.y < headCenter.y + headRadius * 0.3f && v.z > bestZ)
                { bestZ = v.z; noseTip = v; }
            }
        }

        // The highest mesh point within `radius` (sideways) of a spot
        public Vector3 TopAbove(Vector3 spot, float radius)
        {
            Vector3 best = spot;
            float bestY = float.MinValue;
            foreach (var v in vertices)
            {
                float dx = v.x - spot.x, dz = v.z - spot.z;
                if (dx * dx + dz * dz > radius * radius || v.y <= bestY) continue;
                bestY = v.y;
                best = v;
            }
            return best;
        }

        // Where our cartoon nose goes: up on the flat front of the face, part way from the snout
        // tip (the bottom of the face; the head curves back under it) toward the eyes, so the
        // mouth under it still sits on the face (CatFace, and CatFur's white muzzle)
        public float NoseHeight => Mathf.Lerp(noseTip.y, headCenter.y - headRadius * 0.17f, 0.65f);

        // The front surface of the face at this height and sideways offset (for the eyes and mouth)
        public Vector3 FaceSurface(float x, float y)
        {
            Vector3 best = new Vector3(x, y, noseTip.z);
            float bestZ = float.MinValue;
            const float r = 0.045f;
            foreach (var v in vertices)
            {
                if (Mathf.Abs(v.x - x) > r || Mathf.Abs(v.y - y) > r || v.z < headCenter.z) continue;
                if (v.z > bestZ) { bestZ = v.z; best = new Vector3(x, y, v.z); }
            }
            return best;
        }
    }
}
