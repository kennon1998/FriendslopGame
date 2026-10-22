using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // A boss bot's body and stats (the host picks one per lobby slot). The bot keeps its own
    // shovel's look; these numbers replace its movement and digging stats. New bosses are new
    // assets in Resources/BossTypes (SceneSetup makes the Gorilla and the Cheetah); any built-in
    // boss without an asset there uses the defaults from Defaults() below.
    [CreateAssetMenu(fileName = "NewBossType", menuName = "Friendslop/Boss Type")]
    public class BossType : ScriptableObject
    {
        public enum Body { Gorilla, Cheetah }

        [Header("Identity")]
        public string bossName = "Gorilla";
        [Tooltip("Blocky body built in code; also the fallback when the model below isn't set up")]
        public Body body = Body.Gorilla;
        // Natural mountain gorilla: near-black fur, a silver saddle on the back, dark leathery
        // skin on the face, chest, hands and feet, brown eyes
        public Color furColor = new Color(0.09f, 0.085f, 0.09f);
        public Color backColor = new Color(0.52f, 0.52f, 0.53f);
        public Color skinColor = new Color(0.2f, 0.17f, 0.16f);
        public Color eyeColor = new Color(0.32f, 0.19f, 0.08f);

        [Header("Model (optional)")]
        [Tooltip("Resources path of a rigged model prefab, e.g. BossModels/Gorilla for the Hugo gorilla (Friendslop > Setup Boss Models); empty = the blocky body")]
        public string modelResource = ""; // the blocky gorilla; set BossModels/Gorilla to use Hugo
        [Tooltip("Extra turn if the model faces the wrong way")]
        public float modelYaw = 0f;
        [Tooltip("Hue range (0..1) of the model's fur, recolored to Fur Color (the Hugo gorilla's zombie green)")]
        public Vector2 recolorFurHue = new Vector2(0.17f, 0.5f);
        [Tooltip("Hue range of the model's eyes, recolored to Eye Color (Hugo's yellow)")]
        public Vector2 recolorEyeHue = new Vector2(0.1f, 0.17f);
        [Tooltip("Materials (by name, any part) painted plain fur color: Hugo's cyborg bits and pants")]
        public string[] plainFurMaterials = { "Deco", "pants" };

        [Header("Body")]
        [Tooltip("A cat is 1.2m tall")]
        [Range(0.6f, 4f)] public float bodyHeight = 2.2f;
        [Tooltip("Keep under 0.5 (half a block) or it can straddle one-block holes")]
        [Range(0.2f, 0.49f)] public float bodyRadius = 0.45f;
        [Tooltip("Heavier is harder to knock around; jumps are an impulse, so raise jumpForce with it")]
        [Range(0.5f, 3f)] public float mass = 1.5f;

        [Header("Movement")]
        [Range(3f, 16f)] public float moveSpeed = 7.5f;
        [Tooltip("Jump speed is jumpForce / mass (The Classic cat: 5.5 / 1)")]
        [Range(5f, 20f)] public float jumpForce = 12f;
        [Tooltip("Extra jumps in the air (1 = double jump)")]
        [Range(0, 3)] public int airJumps = 2;
        [Tooltip("Run speed in the air, times moveSpeed: above 1 its jumps go further")]
        [Range(1f, 2f)] public float airSpeedMultiplier = 1.45f;

        [Header("Digging")]
        [Tooltip("Off: no shovel at all (the server refuses its digs); it wrecks the floor with its feet")]
        public bool canDig = true;
        [Tooltip("1 = one block, 2 = 3x3, 3 = 5x5 (the cap, Big Dig included)")]
        [Range(1, 3)] public int digRadius = 2;
        [Range(1f, 6f)] public float digRange = 4f;
        [Range(0.05f, 0.5f)] public float digCooldown = 0.3f;
        [Tooltip("Blocks it steps on crumble in this fraction of the normal time (1 = like a cat)")]
        [Range(0.1f, 1f)] public float stepCrumbleTime = 1f;
        [Tooltip("Meters around its feet that also start crumbling when it steps on a block (0 = just that block; 0.5 = clips every neighbor it passes)")]
        [Range(0f, 0.6f)] public float stepCrumbleReach = 0f;
        [Tooltip("Seconds a block it steps on waits before it starts crumbling, so it's gone before its own trail goes")]
        [Range(0f, 2f)] public float stepCrumbleDelay = 0f;
        [Tooltip("Seconds a fully cracked block shakes before it drops, a last moment to step off")]
        [Range(0f, 1f)] public float stepCrumbleHold = 0f;

        [Header("Stun (Gorilla slam, Cheetah pounce)")]
        [Tooltip("How long a cat it stuns can't move, jump or dig (0 = no stun)")]
        [Range(0f, 3f)] public float stunSeconds = 1.5f;
        [Range(2f, 20f)] public float stunCooldown = 10f;
        [Tooltip("How close (meters, flat) a cat has to be")]
        [Range(0.8f, 4f)] public float stunReach = 2.6f;
        [Tooltip("Blocks within this many meters of the stunned cat crack (a little earthquake); 0 = none")]
        [Range(0f, 2.5f)] public float stunCrackRadius = 1.2f;
        [Tooltip("How far those blocks crack (1 = gone)")]
        [Range(0f, 0.95f)] public float stunCrackProgress = 0.6f;

        [Header("Power-up after a stun")]
        [Tooltip("Seconds of extra speed, jump and one more air jump after landing a stun (0 = none)")]
        [Range(0f, 10f)] public float powerUpSeconds = 4f;
        [Range(1f, 2f)] public float powerUpSpeed = 1.3f;
        [Range(1f, 2f)] public float powerUpJump = 1.25f;

        // The built-in bosses' numbers (the field defaults above are the Gorilla)
        public static BossType Defaults(Body body)
        {
            var b = CreateInstance<BossType>();
            b.name = body.ToString();
            b.body = body;
            if (body == Body.Cheetah)
            {
                // Doesn't dig: outruns everyone and the floor crumbles behind it
                b.bossName = "Cheetah";
                b.modelResource = "";
                b.furColor = new Color(0.85f, 0.63f, 0.3f);   // tawny
                b.backColor = new Color(0.08f, 0.07f, 0.06f); // spots and tear marks
                b.skinColor = new Color(0.95f, 0.9f, 0.8f);   // pale belly and muzzle
                b.eyeColor = new Color(0.75f, 0.55f, 0.15f);  // amber
                b.plainFurMaterials = new string[0];
                b.bodyHeight = 1.1f;
                b.bodyRadius = 0.4f;
                b.mass = 1f;
                b.moveSpeed = 14f;
                b.jumpForce = 7f;
                b.airJumps = 0;
                b.airSpeedMultiplier = 1f;
                b.canDig = false;
                b.digRadius = 1;
                b.stepCrumbleTime = 0.25f;
                b.stepCrumbleReach = 0.4f; // slightly wide paws: near an edge it takes the next block too
                b.stepCrumbleDelay = 0.5f; // its trail waits a moment, so it doesn't fall into it
                b.stepCrumbleHold = 0.3f;  // and shakes briefly before dropping
                b.stunSeconds = 1.2f;   // pounce: running into a cat freezes it
                b.stunCooldown = 6f;
                b.stunReach = 1.2f;
                b.stunCrackRadius = 0f;
                b.powerUpSeconds = 0f;
            }
            return b;
        }

        // Every boss, in a fixed order so an index means the same boss on every machine: the
        // assets in Resources/BossTypes, plus built-in defaults for any body without one
        private static List<BossType> all;
        public static IReadOnlyList<BossType> All
        {
            get
            {
                if (all != null) return all;
                all = new List<BossType>(Resources.LoadAll<BossType>("BossTypes"));
                foreach (Body body in System.Enum.GetValues(typeof(Body)))
                    if (!all.Exists(b => b.name == body.ToString())) all.Add(Defaults(body));
                all.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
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
            copy.airSpeedMultiplier = airSpeedMultiplier;
            copy.digRadius = digRadius;
            copy.digRange = digRange;
            copy.digCooldown = digCooldown;
            return copy;
        }
    }
}
