using UnityEngine;
using Unity.Netcode;
using static Friendslop.Common.ProceduralPrimitives;

namespace Friendslop.Game
{
    // Ghost cats' boos: a knocked-out player cracks one block to 70% broken. SERVER-AUTHORITATIVE:
    // ShovelController.BooServerRpc checks the player really is a ghost, the cooldown and the aim
    // (the same way a dig is checked); this applies the crack on the server and shows it everywhere.
    // A boo only cracks, never breaks, so a ghost can't knock anyone out by itself.
    public partial class ArenaManager
    {
        public const float BooCrack = 0.7f;

        // Server
        public void ServerBoo(BreakableBlock block)
        {
            if (!IsServer || block == null || block.IsBroken) return;
            CrackBlock(block, BooCrack, 0.6f);
            BooClientRpc(block.NetworkObjectId);
        }

        [ClientRpc]
        private void BooClientRpc(ulong blockId)
        {
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(blockId, out var obj)) return;
            var block = obj.GetComponent<BreakableBlock>();
            if (block == null) return;
            if (!IsServer) CrackBlock(block, BooCrack, 0.6f); // the server already did
            Audio.SoundFx.PlayAt(Audio.Sound.Boo, block.RestPosition, 0.9f);
            Burst(block.RestPosition + Vector3.up * 0.6f, new Color(0.85f, 0.95f, 1f, 0.8f), new Color(0.6f, 0.75f, 1f, 0.5f), 25, 2f, 0.3f, -0.4f);
        }
    }
}
