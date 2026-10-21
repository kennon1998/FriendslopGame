using UnityEngine;

namespace Friendslop.Player
{
    // Links to the downloaded low-poly tool models (WeaponsAndPropsAssetPack_NAS), so they can be
    // loaded at runtime and are included in builds. Filled in by Editor/ToolAssetsSetup; when it's
    // missing the procedural shovel is used.
    public class ToolAssets : ScriptableObject
    {
        [Tooltip("The carried / first-person shovel; its blade end is tinted by tool tier")]
        public GameObject shovel;
        [Tooltip("Shown instead of the shovel while the Bat power-up is active")]
        public GameObject bat;
        [Tooltip("The pack's color palette: its models are colored by where their UVs land on it")]
        public Texture2D palette;

        [Header("Shop pictures (UpgradeModels)")]
        public GameObject pickaxe; // Dig Speed
        public GameObject hammer;  // Earthquake
        public GameObject bag;     // Blind Toss: a sack of dirt

        [Header("Weapons (shop, one round)")]
        public GameObject golfClub;
        public GameObject sword;

        public bool HasShovel => shovel != null && palette != null;
        public bool HasBat => bat != null && palette != null;
    }
}
