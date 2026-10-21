using System.Collections.Generic;
using UnityEngine;
using Friendslop.Game;

namespace Friendslop.Player
{
    // Local player only: notices touching a coin (or reaching one with Coin Magnet) and asks the
    // server for it. ArenaManager.ClaimCoinServerRpc decides; each coin is only asked for once a second.
    public class CoinCollector : MonoBehaviour
    {
        private ShovelController shovel;
        private GameManager gameManager;
        private readonly Dictionary<int, float> claimedAt = new();
        private readonly List<int> expired = new();

        private void Awake()
        {
            shovel = GetComponent<ShovelController>();
        }

        private void Update()
        {
            if (shovel == null || !shovel.IsOwner || !shovel.IsSpawned) return;
            if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
            if (gameManager == null || !gameManager.DiggingAllowed) return;
            var arena = ArenaManager.Instance;
            if (arena == null) return;

            // Forget claims the server never answered, so they can be retried
            expired.Clear();
            foreach (var kvp in claimedAt)
                if (Time.time - kvp.Value > 1f) expired.Add(kvp.Key);
            foreach (int id in expired) claimedAt.Remove(id);

            var upgrades = UpgradeSystem.Instance;
            float reach = upgrades != null
                ? upgrades.GetCoinPickupRadius(shovel.OwnerClientId, arena.coinTouchRadius)
                : arena.coinTouchRadius;
            Vector3 body = transform.position + Vector3.up * (shovel.bodyHeight / 2f);

            // A magnet can reach several at once; ask for a few per frame
            for (int i = 0; i < 4; i++)
            {
                int id = arena.FindCoinInReach(body, reach, claimedAt.Keys);
                if (id < 0) break;
                claimedAt[id] = Time.time;
                arena.ClaimCoinServerRpc(id);
            }
        }
    }
}
