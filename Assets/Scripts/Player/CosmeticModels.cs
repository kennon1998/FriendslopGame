using UnityEngine;
using Friendslop.Common;
using Friendslop.Game;

namespace Friendslop.Player
{
    // Puts a cat's cosmetics on its model (ShovelModelGenerator calls this after building the cat,
    // in the arena and on the lobby / store previews). Hats and capes are built from primitives in
    // model units (the body is 2 units tall) and hang on the rig's bones, so they follow the walk.
    // Finishes change the fur instead: see FurTint / FinishMetallic, used while the cat is colored.
    public static class CosmeticModels
    {
        // modelTopY: the top of the model (ear tips) in modelRoot space
        public static void Dress(Transform modelRoot, Transform model, Cosmetics.Look look, float modelTopY)
        {
            var hat = look.Hat;
            var head = hat != null ? ShovelModelGenerator.FindBone(model, "head") : null;
            if (head != null)
            {
                // Hat offset: from the top of the head, straight above the head bone
                Vector3 headLocal = modelRoot.InverseTransformPoint(head.position);
                var top = modelRoot.TransformPoint(new Vector3(headLocal.x, modelTopY, headLocal.z) + hat.offset);
                BuildHat(Holder(modelRoot, head, top, hat.scale, "Hat"), hat);
            }

            var cape = look.Cape;
            var back = cape != null ? ShovelModelGenerator.FindBone(model, "back.004") ?? ShovelModelGenerator.FindBone(model, "back") : null;
            if (back != null)
            {
                // Cape offset: from the upper spine bone (between the shoulders)
                var at = back.position + modelRoot.TransformVector(cape.offset);
                BuildCape(Holder(modelRoot, back, at, cape.scale, "Cape"), cape);
            }
        }

        // The fur color while a finish is worn (else the player's own color)
        public static Color FurTint(CosmeticItem finish, Color playerTint) => finish != null ? finish.color : playerTint;
        public static float FinishMetallic(CosmeticItem finish) => finish != null ? 0.85f : 0f;
        public static float FinishGloss(CosmeticItem finish) => finish != null ? 0.65f : 0f;
        // Multiplies the whole texture, so the white patches pick up a little of the finish too
        public static Color FinishWash(CosmeticItem finish) => finish != null ? Color.Lerp(Color.white, finish.color, 0.35f) : Color.white;

        // An upright holder on the bone at `position`, sized in model units whatever the bone's scale
        private static Transform Holder(Transform modelRoot, Transform bone, Vector3 position, float scale, string name)
        {
            var holder = new GameObject(name).transform;
            holder.SetParent(bone, false);
            holder.SetPositionAndRotation(position, modelRoot.rotation);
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

        // Hinged at the shoulders; CapeSway swings it back as the cat moves
        private static void BuildCape(Transform holder, CosmeticItem item)
        {
            var pivot = new GameObject("CapePivot").transform;
            pivot.SetParent(holder, false);
            ProceduralPrimitives.Part(pivot, PrimitiveType.Cube, item.color, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, -0.3f, 0f), Vector3.zero, new Vector3(0.4f, 0.6f, 0.015f), shadows: true);
            // A darker collar along the top edge
            ProceduralPrimitives.Part(pivot, PrimitiveType.Cube, item.color * 0.6f, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, -0.01f, 0.005f), Vector3.zero, new Vector3(0.43f, 0.04f, 0.03f));
            pivot.gameObject.AddComponent<CapeSway>();
        }
    }
}
