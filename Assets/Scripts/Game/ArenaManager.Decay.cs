using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // Block decay: stepped-on blocks crack and break, plus floor queries that depend on it
    public partial class ArenaManager
    {
        // ===================== Block decay =====================
        // Step on a block and it's doomed: its timer starts and keeps running after you leave,
        // then it breaks like a mined block (TNT-run style). Only the block directly underneath
        // is affected. Every peer runs this for the cracking visuals; only the server breaks blocks.

        private readonly Dictionary<BreakableBlock, float> decay = new();
        // Block Decay Immunity: the stepper's multiplier on that block's break time
        private readonly Dictionary<BreakableBlock, float> decayTimeScale = new();
        // Earthquake: head start a block gets once someone steps on it (shown as cracks right away)
        private readonly Dictionary<BreakableBlock, float> precracked = new();
        // A boss's trail (Cheetah): when its timer may start, and how long it shakes at the end
        private readonly Dictionary<BreakableBlock, float> decayWaitUntil = new();
        private readonly Dictionary<BreakableBlock, float> decayHold = new();
        private readonly Dictionary<BreakableBlock, float> breakAt = new();
        private readonly List<BreakableBlock> finished = new();
        private readonly List<BreakableBlock> decayKeys = new();

        public float DecaySecondsFor(Vector3 blockPosition)
        {
            if (floorCount <= 1) return topFloorDecayTime;
            float t = Mathf.Clamp01(LayerOf(blockPosition) / (float)(floorCount - 1));
            return Mathf.Lerp(topFloorDecayTime, bottomFloorDecaySeconds, t);
        }

        private bool wasPlaying;

        private void UpdateBlockDecay(bool playing)
        {
            // Round over: forget every timer on every peer (blocks are restored for the next round)
            if (wasPlaying && !playing) ClearDecay();
            wasPlaying = playing;

            // The server starts timers from each player's own step reports (ReportStepServerRpc),
            // which match what that player actually saw. Clients guess from positions, only to
            // show the cracking; their guesses never break anything.
            if (playing && !IsServer)
            {
                var upgrades = UpgradeSystem.Instance;
                foreach (var player in Player.ShovelController.All)
                {
                    if (upgrades != null && upgrades.IsGhosting(player.PlayerId)) continue;
                    var block = BlockUnder(player.transform.position);
                    if (block != null && !block.IsBroken) StartDecay(block, player.PlayerId);
                }
            }

            if (!playing) return; // timers pause during the countdown and between rounds

            finished.Clear();
            decayKeys.Clear();
            decayKeys.AddRange(decay.Keys); // reused list: no garbage every frame
            foreach (var block in decayKeys)
            {
                if (block == null || block.IsBroken) { finished.Add(block); continue; }
                if (decayWaitUntil.TryGetValue(block, out float waitUntil) && Time.time < waitUntil) continue; // not started yet

                float seconds = DecaySecondsFor(block.transform.position) * (decayTimeScale.TryGetValue(block, out float scale) ? scale : 1f);
                float progress = decay[block] + Time.deltaTime / Mathf.Max(0.05f, seconds);
                if (progress >= 1f)
                {
                    // Held blocks shake for a moment at full crack before they drop
                    if (decayHold.TryGetValue(block, out float hold) && hold > 0f)
                    {
                        if (!breakAt.ContainsKey(block))
                        {
                            breakAt[block] = Time.time + hold;
                            block.Shake(hold);
                        }
                        if (Time.time < breakAt[block])
                        {
                            decay[block] = 1f;
                            block.SetDecay(1f);
                            continue;
                        }
                    }
                    if (IsServer)
                    {
                        block.SetDecay(0f);
                        block.BreakBlock();
                        finished.Add(block);
                        continue;
                    }
                    progress = 1f; // clients hold at "about to break" until the server breaks it
                }
                decay[block] = progress;
                block.SetDecay(progress);
            }
            foreach (var block in finished)
            {
                decay.Remove(block);
                decayTimeScale.Remove(block);
                decayWaitUntil.Remove(block);
                decayHold.Remove(block);
                breakAt.Remove(block);
            }
        }

        // First touch starts the timer; standing on it again doesn't restart or speed it up
        private void StartDecay(BreakableBlock block, ulong stepperId)
        {
            if (decay.ContainsKey(block)) return;
            decay[block] = precracked.TryGetValue(block, out float head) ? head : 0f;
            precracked.Remove(block);
            var upgrades = UpgradeSystem.Instance;
            decayTimeScale[block] = upgrades != null ? upgrades.GetDecayTimeMultiplier(stepperId) : 1f;
            // A boss's feet can wreck the floor faster (the Cheetah's crumble in a quarter of the time)
            var boss = Player.ShovelController.ById(stepperId)?.Boss;
            if (boss != null)
            {
                decayTimeScale[block] *= boss.stepCrumbleTime;
                if (boss.stepCrumbleDelay > 0f) decayWaitUntil[block] = Time.time + boss.stepCrumbleDelay;
                if (boss.stepCrumbleHold > 0f) decayHold[block] = boss.stepCrumbleHold;
            }
        }

        // Server: start the block under a player as if they had just stepped on it (Ghost Step ending)
        public void StartDecayUnderPlayer(ulong clientId)
        {
            if (!IsServer || gameManager == null || !gameManager.DiggingAllowed) return;
            var player = Player.ShovelController.ById(clientId);
            if (player == null) return;
            var block = BlockUnder(player.transform.position);
            if (block != null && !block.IsBroken) StartDecay(block, clientId);
        }

        // Earthquake (every peer runs it; only the server's timers break blocks): every intact block
        // on a floor cracks to at least `progress`. Untouched blocks keep that head start until stepped on.
        public void ApplyEarthquake(int layer, float progress, float shakeSeconds)
        {
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
            {
                if (block.IsBroken || LayerOf(block.transform.position) != layer) continue;
                CrackBlock(block, progress, shakeSeconds);
            }
        }

        // Server: crack the blocks within `radius` (flat meters) of a spot on its floor, like a little
        // earthquake (the Gorilla's stun slam). The server's decay counts; everyone sees the cracks.
        // Blocks within `spareReach` (flat meters, x or z) of `spare` are left alone: the slammer's
        // own footing, so a slam at close range doesn't crack the floor out from under the boss.
        public void ServerCrackAround(Vector3 feet, float radius, float progress, Vector3 spare = default, float spareReach = 0f)
        {
            if (!IsServer || radius <= 0f) return;
            CrackAround(feet, radius, progress, spare, spareReach);
            CrackAroundClientRpc(feet, radius, progress, spare, spareReach);
        }

        [ClientRpc]
        private void CrackAroundClientRpc(Vector3 feet, float radius, float progress, Vector3 spare, float spareReach)
        {
            if (!IsServer) CrackAround(feet, radius, progress, spare, spareReach);
        }

        private void CrackAround(Vector3 feet, float radius, float progress, Vector3 spare, float spareReach)
        {
            Vector3 under = feet - Vector3.up * (blockHeight * 0.5f);
            var half = new Vector3(radius, blockHeight * 0.25f, radius);
            foreach (var col in Physics.OverlapBox(under, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var block = col.GetComponent<BreakableBlock>();
                if (block == null) continue;
                Vector3 p = block.transform.position;
                if (spareReach > 0f && Mathf.Abs(p.x - spare.x) < spareReach && Mathf.Abs(p.z - spare.z) < spareReach) continue;
                CrackBlock(block, Mathf.Clamp01(progress), 0.6f);
            }
        }

        // Every peer: push one block's crumble at least to `progress` (0..1) and shake it.
        // The server's copy is the one that counts (Earthquake, ghost boos).
        public void CrackBlock(BreakableBlock block, float progress, float shakeSeconds)
        {
            if (block == null || block.IsBroken) return;
            float shown;
            if (decay.TryGetValue(block, out float running))
            {
                shown = Mathf.Max(running, progress);
                decay[block] = shown;
            }
            else
            {
                shown = Mathf.Max(precracked.TryGetValue(block, out float head) ? head : 0f, progress);
                precracked[block] = shown;
            }
            block.SetDecay(shown);
            block.Shake(shakeSeconds);
        }

        public int LayerAt(Vector3 position) => Mathf.Clamp(LayerOf(position), 0, Mathf.Max(0, floorCount - 1));

        // Center of the block cell a position is over, at that floor's block height
        public Vector3 CellCenter(Vector3 position)
        {
            float startX = -(ArenaWidth * blockSize) / 2f;
            float startZ = -(ArenaDepth * blockSize) / 2f;
            int x = Mathf.Clamp(Mathf.FloorToInt((position.x - startX) / blockSize), 0, ArenaWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt((position.z - startZ) / blockSize), 0, ArenaDepth - 1);
            return new Vector3(startX + x * blockSize + blockSize / 2f, -LayerAt(position) * floorGap, startZ + z * blockSize + blockSize / 2f);
        }

        // A player's own machine reports the block it just stepped onto; the timer starts now
        [ServerRpc(RequireOwnership = false)]
        public void ReportStepServerRpc(ulong blockObjectId, ServerRpcParams rpcParams = default)
        {
            if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
            var shovel = client.PlayerObject.GetComponent<Player.ShovelController>();
            if (shovel != null) ServerStep(shovel, blockObjectId);
        }

        // Server: this cat stepped onto a block (people via the RPC above, bots directly on the host)
        public void ServerStep(Player.ShovelController stepper, ulong blockObjectId)
        {
            if (!IsServer || stepper == null) return;
            if (gameManager == null || gameManager.CurrentState != GameState.Playing || gameManager.IsPaused) return;
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(blockObjectId, out var obj)) return;
            var block = obj.GetComponent<BreakableBlock>();
            if (block == null || block.IsBroken || decay.ContainsKey(block)) return;

            // Sanity check: the reporter has to be roughly on top of it
            ulong sender = stepper.PlayerId;
            Vector3 delta = stepper.transform.position - block.transform.position;
            if (new Vector2(delta.x, delta.z).magnitude > 2.5f || Mathf.Abs(delta.y) > 2.5f) return;

            // Ghost Step: nothing you walk on starts crumbling
            var upgrades = UpgradeSystem.Instance;
            if (upgrades != null && upgrades.IsGhosting(sender)) return;

            StartDecay(block, sender);

            // A boss with wide paws (Cheetah) also starts the blocks its feet overlap, from the
            // server's copy of where it is (not from the report)
            var boss = stepper.Boss;
            if (boss != null && boss.stepCrumbleReach > 0f)
            {
                Vector3 under = stepper.transform.position - Vector3.up * (blockHeight * 0.5f);
                var half = new Vector3(boss.stepCrumbleReach, blockHeight * 0.25f, boss.stepCrumbleReach);
                foreach (var col in Physics.OverlapBox(under, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    var near = col.GetComponent<BreakableBlock>();
                    if (near != null && !near.IsBroken && !decay.ContainsKey(near)) StartDecay(near, sender);
                }
            }
        }

        private void ClearDecay()
        {
            foreach (var block in decay.Keys)
                if (block != null) block.SetDecay(0f);
            foreach (var block in precracked.Keys)
                if (block != null) block.SetDecay(0f);
            decay.Clear();
            decayTimeScale.Clear();
            precracked.Clear();
            decayWaitUntil.Clear();
            decayHold.Clear();
            breakAt.Clear();
        }

        // Server: a random intact, not-crumbling block on the top floor that has intact neighbors
        // on all four sides, to drop a cat back onto (Extra Life). Falls back to any intact top
        // block; false if the whole top floor is gone.
        public bool TryTopFloorRespawn(out Vector3 position)
        {
            position = Vector3.zero;
            if (!IsServer) return false;
            var good = new List<BreakableBlock>();
            var any = new List<BreakableBlock>();
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
            {
                if (block.IsBroken || LayerOf(block.transform.position) != 0 || decay.ContainsKey(block)) continue;
                any.Add(block);
                Vector3 c = block.transform.position;
                bool surrounded = true;
                foreach (var step in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    var next = BlockUnder(c + step * blockSize + Vector3.up * (blockHeight * 0.5f));
                    if (next == null || next.IsBroken || decay.ContainsKey(next)) { surrounded = false; break; }
                }
                if (surrounded) good.Add(block);
            }
            var pool = good.Count > 0 ? good : any;
            if (pool.Count == 0) return false;
            position = pool[Random.Range(0, pool.Count)].transform.position + Vector3.up * (blockHeight * 0.5f + 0.6f);
            return true;
        }

        // Server: the block at this spot is well on its way to crumbling (bots steer around it)
        public bool IsCrumbling(Vector3 feet, float atLeast = 0.4f)
        {
            if (!IsServer) return false;
            var block = BlockUnder(feet);
            return block != null && decay.TryGetValue(block, out float progress) && progress >= atLeast;
        }

        // Straight down from the feet: only the block directly underneath, never its neighbors
        public static BreakableBlock BlockUnder(Vector3 feet)
        {
            if (Physics.Raycast(feet + Vector3.up * 0.1f, Vector3.down, out RaycastHit hit, 0.35f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.collider.GetComponent<BreakableBlock>();
            return null;
        }
    }
}
