using UnityEngine;
using Friendslop.Common;
using Friendslop.Game;

namespace Friendslop.Player
{
    // Puts a cat's cosmetics on its model (ShovelModelGenerator calls this after building the cat,
    // in the arena and on the lobby / store previews). Hats and capes are built from primitives in
    // model units (the body is 2 units tall) and hang on the rig's bones, so they follow the walk.
    // Where they go comes from CatAnatomy (the measured mesh). Finishes change the fur instead: see
    // FurTint / FinishMetallic, used while the cat is colored.
    public static class CosmeticModels
    {
        public static void Dress(CatAnatomy a, Cosmetics.Look look)
        {
            if (a == null) return;
            var root = a.modelRoot;

            // Hat offset: from the top of the skull, between the ears
            var hat = look.Hat;
            if (hat != null && a.head != null)
                BuildHat(Holder(root, a.head, root.TransformPoint(a.headTop + hat.offset), root.rotation, hat.scale, "Hat"), hat);

            // Cape offset: from the top of the back over the shoulders. The cat is on all fours, so
            // the cape lies along its back toward the tail and lifts as it runs (CapeSway).
            var cape = look.Cape;
            var bone = a.upperBack ?? a.neck ?? a.head;
            if (cape != null && bone != null)
            {
                Vector3 along = a.shoulderTop - a.hipTop; // back to front, following the slope of the back
                if (along.sqrMagnitude < 0.0001f) along = Vector3.forward;
                var facing = root.rotation * Quaternion.LookRotation(along.normalized, Vector3.up);
                var holder = Holder(root, bone, root.TransformPoint(a.shoulderTop + cape.offset), facing, cape.scale, "Cape");
                BuildCape(holder, cape, along.magnitude, a.headRadius);
            }
        }

        // The fur color while a finish is worn (else the player's own color)
        public static Color FurTint(CosmeticItem finish, Color playerTint) => finish != null ? finish.color : playerTint;
        public static float FinishMetallic(CosmeticItem finish) => finish != null ? 0.85f : 0f;
        public static float FinishGloss(CosmeticItem finish) => finish != null ? 0.65f : 0f;
        // Multiplies the whole texture, so the white patches pick up a little of the finish too
        public static Color FinishWash(CosmeticItem finish) => finish != null ? Color.Lerp(Color.white, finish.color, 0.35f) : Color.white;

        // A holder on the bone at `position`, sized in model units whatever the bone's scale
        private static Transform Holder(Transform modelRoot, Transform bone, Vector3 position, Quaternion rotation, float scale, string name)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(bone, false);
            holder.SetPositionAndRotation(position, rotation);
            float boneScale = Mathf.Max(0.0001f, bone.lossyScale.x);
            holder.localScale = Vector3.one * scale * modelRoot.lossyScale.x / boneScale;
            return holder;
        }

        private static void BuildHat(Transform holder, CosmeticItem item)
        {
            switch (item.id)
            {
                case "crown": BuildCrown(holder, item.color); break;
                default: Debug.LogWarning($"[Friendslop] No model for hat \"{item.id}\""); break;
            }
        }

        // A gold band with five points, a red gem on the front
        private static void BuildCrown(Transform holder, Color gold)
        {
            var look = ProceduralPrimitives.Look.Metal;
            ProceduralPrimitives.Part(holder, PrimitiveType.Cylinder, gold, look,
                Vector3.zero, Vector3.zero, new Vector3(0.28f, 0.035f, 0.28f), shadows: true);
            for (int i = 0; i < 5; i++)
            {
                float a = i * 72f;
                var dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                ProceduralPrimitives.Part(holder, PrimitiveType.Cube, gold, look,
                    dir * 0.12f + Vector3.up * 0.07f, new Vector3(0f, a, 45f), new Vector3(0.06f, 0.06f, 0.025f), shadows: true);
                ProceduralPrimitives.Part(holder, PrimitiveType.Sphere, gold, look,
                    dir * 0.12f + Vector3.up * 0.12f, Vector3.zero, Vector3.one * 0.03f);
            }
            ProceduralPrimitives.Part(holder, PrimitiveType.Sphere, new Color(0.85f, 0.08f, 0.12f), ProceduralPrimitives.Look.Glass,
                Vector3.forward * 0.142f, Vector3.zero, new Vector3(0.045f, 0.045f, 0.02f));
        }

        // Tied at the shoulders, lying along the back (the holder faces the head), draping a little
        // over each side; CapeSway lifts the back end as the cat runs
        private static void BuildCape(Transform holder, CosmeticItem item, float backLength, float headRadius)
        {
            var pivot = new GameObject("CapePivot").transform;
            pivot.SetParent(holder, false);
            float length = backLength * 1.05f, width = headRadius * 1.3f;
            ProceduralPrimitives.Part(pivot, PrimitiveType.Cube, item.color, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, 0f, -length / 2f), Vector3.zero, new Vector3(width, 0.015f, length), shadows: true);
            for (int side = -1; side <= 1; side += 2)
                ProceduralPrimitives.Part(pivot, PrimitiveType.Cube, item.color * 0.9f, ProceduralPrimitives.Look.Plain,
                    new Vector3(side * (width / 2f + 0.02f), -0.04f, -length * 0.5f), new Vector3(0f, 0f, side * -78f),
                    new Vector3(0.09f, 0.012f, length * 0.8f), shadows: true);
            // A darker collar at the neck
            ProceduralPrimitives.Part(pivot, PrimitiveType.Cube, item.color * 0.6f, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, 0.01f, 0f), Vector3.zero, new Vector3(width * 1.08f, 0.035f, 0.05f));
            pivot.gameObject.AddComponent<CapeSway>();
        }
    }
}
