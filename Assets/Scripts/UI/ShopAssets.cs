using UnityEngine;

namespace Friendslop.UI
{
    // Which downloaded art the 3D shop uses. Generated and kept up to date by
    // Assets/Editor/ShopAssetsSetup.cs (menu: Friendslop > Rebuild Shop Assets) at
    // Resources/ShopAssets, so builds include the referenced prefabs. If it's missing or empty,
    // the shop falls back to the 2D pixel-art screen.
    public class ShopAssets : ScriptableObject
    {
        public const string ResourceName = "ShopAssets";

        [Header("Shopkeeper (RSG Dogs Pack)")]
        public GameObject dog;
        [Tooltip("The pack only ships HDRP materials; the shop rebuilds Built-in ones from these")]
        public Texture2D dogAlbedo;
        public Texture2D dogNormal;
        public RuntimeAnimatorController dogAnimator;
        [Tooltip("Animator state names in the dog's controller")]
        public string dogIdleState = "1 type_Idle Breathing";
        public string dogHappyState = "1 type_Idle_Playing";
        [Tooltip("Extra turn if the dog doesn't face the counter")]
        public float dogYawOffset = 0f;
        // (Renamed when doubled from dogHeight = 2.1 so the value saved in the asset can't stick)
        [Tooltip("How tall Barkley stands (meters); the counter is about 1m. The room grows to fit him.")]
        public float dogHeightMeters = 4.2f;
        [Tooltip("Gap from the middle of the counter to his nose (meters)")]
        public float dogDistanceBehindCounter = 0.55f;

        [Header("Cafe props (Mnostva FREE Interiors 2)")]
        public GameObject counterLeft;   // Cafe_Cabinet_1
        public GameObject counterRight;  // Cafe_Cabinet_2
        public GameObject register;
        public GameObject coffeeMachine;
        public GameObject table;
        public GameObject chair;
        public GameObject floorShelf;
        public GameObject wallShelf;
        public GameObject menuBoard;
        public GameObject wallSign;
        public GameObject plant;
        public GameObject carpet;
        public GameObject cookieStand;
        public GameObject cupStand;
        [Tooltip("Cups, bags and bottles scattered on the furniture")]
        public GameObject[] clutter;
        [Tooltip("The cafe models face +Z; the shop camera looks along +Z, so they're turned around")]
        public float propYaw = 180f;

        public bool HasShop => dog != null && counterLeft != null;

        public static ShopAssets Load() => Resources.Load<ShopAssets>(ResourceName);
    }
}
