using UnityEngine;

namespace Friendslop.Player
{
    [CreateAssetMenu(fileName = "NewShovelType", menuName = "Friendslop/Shovel Type")]
    public class ShovelType : ScriptableObject
    {
        [Header("Identity")]
        public string shovelName = "Basic Shovel";
        public string description = "Just a regular shovel.";
        public Color primaryColor = Color.gray;
        public Color handleColor = new Color(0.55f, 0.27f, 0.07f);
        public ShovelModelGenerator.ShovelShape shape = ShovelModelGenerator.ShovelShape.FlatSpade;

        [Header("Movement Stats")]
        [Range(3f, 12f)] public float moveSpeed = 6f;
        [Range(5f, 20f)] public float jumpForce = 10f;
        [Range(0.5f, 2f)] public float mass = 1f;
        [Tooltip("Extra jumps in the air (1 = double jump). Cats have none; bosses do.")]
        [Range(0, 3)] public int airJumps = 0;
        [Tooltip("Run speed in the air, times moveSpeed: above 1 jumps go further (cats 1; the Gorilla leaps)")]
        [Range(1f, 2f)] public float airSpeedMultiplier = 1f;

        [Header("Digging Stats")]
        [Range(0.05f, 0.5f)] public float digCooldown = 0.2f;
        [Range(1, 3)] public int digRadius = 1;
        [Range(1f, 5f)] public float digRange = 2.5f;

        [Header("Physics Fun")]
        [Range(0f, 1f)] public float wobbleFactor = 0.3f;
        [Range(0f, 2f)] public float bounceOnLand = 0.5f;
    }
}
