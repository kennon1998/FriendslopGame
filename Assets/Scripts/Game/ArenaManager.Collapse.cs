using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // Floor collapse: on a fixed clock each floor dissolves from the top down, so a round can't
    // stall. Top floor at firstFloorCollapseSeconds, each next one floorCollapseStepSeconds later,
    // the bottom floor at lastFloorCollapseSeconds. Server-only clock; every peer sees the warning.
    public partial class ArenaManager
    {
        private float collapseClock;   // server: seconds of play this round (stops while paused)
        private int nextCollapseFloor; // server: the next floor due to go
        private readonly List<BreakableBlock> dissolving = new(); // server: blocks still to break
        private float dissolveRate;    // server: blocks per second while dissolving
        private float dissolveBudget;

        // Seconds into the round that a floor dissolves
        public float CollapseSecondsFor(int floor)
        {
            if (floor >= floorCount - 1) return lastFloorCollapseSeconds;
            return Mathf.Min(firstFloorCollapseSeconds + floor * floorCollapseStepSeconds, lastFloorCollapseSeconds);
        }

        private void ResetCollapse()
        {
            collapseClock = 0f;
            nextCollapseFloor = 0;
            dissolving.Clear();
            dissolveBudget = 0f;
        }

        // Server, every frame while digging is allowed
        private void UpdateCollapseServer()
        {
            float before = collapseClock;
            collapseClock += Time.deltaTime;

            if (nextCollapseFloor < floorCount)
            {
                float at = CollapseSecondsFor(nextCollapseFloor);
                float warnAt = at - collapseWarningSeconds;
                if (before < warnAt && collapseClock >= warnAt)
                    CollapseWarningClientRpc(nextCollapseFloor, collapseWarningSeconds);
                if (collapseClock >= at)
                {
                    StartDissolve(nextCollapseFloor);
                    nextCollapseFloor++;
                }
            }

            // Break the doomed blocks over a moment instead of all in one frame (less hitching,
            // and it reads as the floor crumbling away)
            if (dissolving.Count == 0) return;
            dissolveBudget += dissolveRate * Time.deltaTime;
            while (dissolveBudget >= 1f && dissolving.Count > 0)
            {
                dissolveBudget -= 1f;
                var block = dissolving[dissolving.Count - 1];
                dissolving.RemoveAt(dissolving.Count - 1);
                if (block != null && !block.IsBroken) block.BreakBlock();
            }
        }

        private void StartDissolve(int floor)
        {
            if (floor < 0 || floor >= floorBlocks.Count) return;
            int added = 0;
            foreach (var block in floorBlocks[floor])
            {
                if (block == null || block.IsBroken) continue;
                // Random spot in the queue so it crumbles all over at once, not row by row
                dissolving.Insert(Random.Range(0, dissolving.Count + 1), block);
                added++;
            }
            dissolveRate = Mathf.Max(1f, dissolving.Count / Mathf.Max(0.1f, dissolveSeconds));
            Debug.Log($"[Friendslop] Floor {floor + 1} collapses ({added} blocks) at {collapseClock:0}s");
        }

        // Every peer: the whole floor cracks and rattles for the warning time before it goes
        [ClientRpc]
        private void CollapseWarningClientRpc(int floor, float seconds)
        {
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
            {
                if (block.IsBroken || LayerOf(block.transform.position) != floor) continue;
                CrackBlock(block, 0.5f, seconds);
            }
        }
    }
}
