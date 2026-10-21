using UnityEngine;
using Friendslop.Game;

namespace Friendslop.Player
{
    // Local player only: the keys / buttons for bought abilities. Only asks; UpgradeSystem.UseAbilityServerRpc
    // checks ownership, once-per-round and that the round is live.
    public class AbilityInput : MonoBehaviour
    {
        // Shown on the HUD and the shop cards: the key, or the gamepad button when one is in use
        public static string PromptFor(UpgradeType type) => type switch
        {
            UpgradeType.Earthquake => GameInput.PromptFor(Prompt.Earthquake),
            UpgradeType.BlindToss => GameInput.PromptFor(Prompt.BlindToss),
            UpgradeType.IcePatch => GameInput.PromptFor(Prompt.IcePatch),
            UpgradeType.GhostStep => GameInput.PromptFor(Prompt.GhostStep),
            _ => "",
        };

        // Keyboard: each sabotage has its own key. Gamepad: the left trigger fires whichever
        // sabotage you carry (you can only carry one).
        private static bool PressedThisFrame(UpgradeType type, UpgradeSystem upgrades, ulong me) => type switch
        {
            UpgradeType.GhostStep => GameInput.GhostStepPressed,
            UpgradeType.Earthquake => GameInput.EarthquakePressed || (GameInput.SabotagePressed && upgrades.GetSabotage(me)?.type == type),
            UpgradeType.BlindToss => GameInput.BlindTossPressed || (GameInput.SabotagePressed && upgrades.GetSabotage(me)?.type == type),
            UpgradeType.IcePatch => GameInput.IcePatchPressed || (GameInput.SabotagePressed && upgrades.GetSabotage(me)?.type == type),
            _ => false,
        };

        private static readonly UpgradeType[] Abilities =
            { UpgradeType.GhostStep, UpgradeType.Earthquake, UpgradeType.BlindToss, UpgradeType.IcePatch };

        private ShovelController shovel;
        private GameManager gameManager;

        private void Awake()
        {
            shovel = GetComponent<ShovelController>();
        }

        private void Update()
        {
            if (shovel == null || !shovel.IsOwner || !shovel.IsSpawned) return;
            if (Cursor.lockState != CursorLockMode.Locked) return; // menus open, or not in a round
            if (gameManager == null) gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.DiggingAllowed) return;

            var upgrades = UpgradeSystem.Instance;
            if (upgrades == null) return;
            ulong me = shovel.OwnerClientId;
            if (!gameManager.IsPlayerAlive(me)) return;
            if (shovel.IsStunned) return; // a sword hit: no abilities until it wears off

            foreach (var type in Abilities)
            {
                if (!PressedThisFrame(type, upgrades, me)) continue;
                if (upgrades.GetUpgradeLevel(me, type) <= 0) continue;
                if (upgrades.IsAbilityUsed(me, type))
                {
                    Audio.SoundFx.Play2D(Audio.Sound.ShopDenied, 0.4f);
                    continue;
                }
                upgrades.UseAbilityServerRpc((int)type);
            }
        }
    }
}
