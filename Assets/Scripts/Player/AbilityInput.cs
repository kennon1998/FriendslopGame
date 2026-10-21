using UnityEngine;
using Friendslop.Game;

namespace Friendslop.Player
{
    // Local player only: the keys for bought abilities. Only asks; UpgradeSystem.UseAbilityServerRpc
    // checks ownership, once-per-round and that the round is live.
    public class AbilityInput : MonoBehaviour
    {
        public static KeyCode KeyFor(UpgradeType type) => type switch
        {
            UpgradeType.Earthquake => KeyCode.Q,
            UpgradeType.BlindToss => KeyCode.E,
            UpgradeType.IcePatch => KeyCode.R,
            UpgradeType.GhostStep => KeyCode.G,
            _ => KeyCode.None,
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
            if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
            if (gameManager == null || !gameManager.DiggingAllowed) return;

            var upgrades = UpgradeSystem.Instance;
            if (upgrades == null) return;
            ulong me = shovel.OwnerClientId;
            if (!gameManager.IsPlayerAlive(me)) return;

            foreach (var type in Abilities)
            {
                if (!Input.GetKeyDown(KeyFor(type))) continue;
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
