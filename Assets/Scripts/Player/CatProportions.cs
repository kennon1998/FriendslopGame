using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // Our cat's build: a bigger head and ears, big paws and a fluffier tail than the source model,
    // by scaling bones (uniform scales only, so the animations still fit). Re-applied after
    // animation every frame in case a clip keys bone scale.
    public class CatProportions : MonoBehaviour
    {
        // Bone name (contains) -> scale. A bone's scale also scales everything under it, so the
        // ears end up 1.22 x 1.15 and each paw shrinks a little with its leg.
        public static readonly (string bone, float scale)[] Build =
        {
            ("DEF_head", 1.22f),
            ("DEF_ear.L", 1.15f), ("DEF_ear.R", 1.15f),
            ("DEF_hand.L", 1.25f), ("DEF_hand.R", 1.25f),
            ("DEF_foot.L", 1.25f), ("DEF_foot.R", 1.25f),
            ("DEF_tail.001", 1.12f),
        };

        private readonly List<(Transform bone, Vector3 scale)> applied = new();

        public static void Apply(Transform model)
        {
            var p = model.gameObject.GetComponent<CatProportions>() ?? model.gameObject.AddComponent<CatProportions>();
            p.applied.Clear();
            foreach (var (name, s) in Build)
            {
                var bone = ShovelModelGenerator.FindBone(model, name);
                if (bone == null) continue;
                var scale = bone.localScale * s;
                p.applied.Add((bone, scale));
                bone.localScale = scale;
            }
        }

        private void LateUpdate()
        {
            foreach (var (bone, scale) in applied)
                if (bone != null) bone.localScale = scale;
        }
    }
}
