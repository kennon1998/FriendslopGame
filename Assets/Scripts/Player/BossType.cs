using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // A boss bot's body and stats (the host picks one per lobby slot). The bot keeps its own
    // shovel's look; these numbers replace its movement and digging stats. New bosses are new
    // assets in Resources/BossTypes (SceneSetup makes the Gorilla); with none there, the
    // built-in Gorilla defaults below are used.
    [CreateAssetMenu(fileName = "NewBossType", menuName = "Friendslop/Boss Type")]
    public class BossType : ScriptableObject
    {
        [Header("Identity")]
        public string bossName = "Gorilla";
        // Natural mountain gorilla: near-black fur, a silver saddle on the back, dark leathery
        // skin on the face, chest, hands and feet, brown eyes
        public Color furColor = new Color(0.09f, 0.085f, 0.09f);
        public Color backColor = new Color(0.52f, 0.52f, 0.53f);
        public Color skinColor = new Color(0.2f, 0.17f, 0.16f);
        public Color eyeColor = new Color(0.32f, 0.19f, 0.08f);

        [Header("Body")]
        [Tooltip("A cat is 1.2m tall")]
        [Range(1f, 4f)] public float bodyHeight = 2.2f;
        [Tooltip("Keep under 0.5 (half a block) or it can straddle one-block holes")]
        [Range(0.2f, 0.49f)] public float bodyRadius = 0.45f;
        [Tooltip("Heavier is harder to knock around; jumps are an impulse, so raise jumpForce with it")]
        [Range(0.5f, 3f)] public float mass = 1.5f;

        [Header("Movement")]
        [Range(3f, 12f)] public float moveSpeed = 6.5f;
        [Tooltip("Jump speed is jumpForce / mass (The Classic cat: 5.5 / 1)")]
        [Range(5f, 20f)] public float jumpForce = 9.5f;
        [Tooltip("Extra jumps in the air (1 = double jump)")]
        [Range(0, 3)] public int airJumps = 1;

        [Header("Digging")]
        [Tooltip("1 = one block, 2 = 3x3, 3 = 5x5 (the cap, Big Dig included)")]
        [Range(1, 3)] public int digRadius = 3;
        [Range(1f, 6f)] public float digRange = 4f;
        [Range(0.05f, 0.5f)] public float digCooldown = 0.3f;

        // Every boss, in a fixed order so an index means the same boss on every machine
        private static List<BossType> all;
        public static IReadOnlyList<BossType> All
        {
            get
            {
                if (all != null) return all;
                all = new List<BossType>(Resources.LoadAll<BossType>("BossTypes"));
                all.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                if (all.Count == 0)
                {
                    var gorilla = CreateInstance<BossType>(); // defaults above
                    gorilla.name = "Gorilla";
                    all.Add(gorilla);
                }
                return all;
            }
        }

        public static BossType Get(int index) => index >= 0 && index < All.Count ? All[index] : null;

        // The bot's shovel with this boss's stats (a runtime copy; the asset is untouched)
        public ShovelType MakeShovel(ShovelType look)
        {
            var copy = look != null ? Instantiate(look) : CreateInstance<ShovelType>();
            copy.name = (look != null ? look.name : "Shovel") + "_" + name;
            copy.moveSpeed = moveSpeed;
            copy.jumpForce = jumpForce;
            copy.mass = mass;
            copy.airJumps = airJumps;
            copy.digRadius = digRadius;
            copy.digRange = digRange;
            copy.digCooldown = digCooldown;
            return copy;
        }
    }
}
