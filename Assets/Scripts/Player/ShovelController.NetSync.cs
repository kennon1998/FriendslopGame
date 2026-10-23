using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

namespace Friendslop.Player
{
    // Position sync (owner-authoritative). The owner sends a snapshot of where its cat is ~30
    // times a second, unreliable: a lost one is simply skipped. (The old reliable NetworkVariables
    // held up every update behind a lost packet, so cats froze and then jumped.) Everyone else
    // keeps a short buffer and shows the cat a little in the past, sliding between real snapshots.
    public partial class ShovelController
    {
        [Header("Remote Smoothing")]
        [Tooltip("Position snapshots the owner sends per second")]
        public float snapshotRate = 30f;
        [Tooltip("How far in the past (seconds) other cats are shown; room for a late or lost snapshot")]
        public float interpolationDelay = 0.1f;
        [Tooltip("When snapshots stop coming, keep moving along the last velocity for at most this long")]
        public float maxExtrapolation = 0.1f;

        private struct Snapshot
        {
            public double time; // the owner's clock
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 velocity;
        }

        private const int MaxSnapshots = 32;
        private const float SnapDistance = 3f; // a jump this big between snapshots is a teleport, not movement

        private readonly List<Snapshot> snapshots = new();
        private float nextSnapshotAt;
        // Receiver: our clock minus the owner's clock, as of the fastest snapshots lately
        private double clockOffset;
        private bool hasClockOffset;

        // Newest known position: the owner's real one, or the last snapshot heard. Server checks use
        // this, not the on-screen position, which runs interpolationDelay behind.
        public Vector3 LatestPosition => IsOwner || snapshots.Count == 0 ? transform.position : snapshots[snapshots.Count - 1].position;
        public Vector3 LatestEyePosition => LatestPosition + Vector3.up * eyeHeight;

        // Owner, every frame; `now` sends right away (teleports)
        private void SendSnapshot(bool now = false)
        {
            if (!now && Time.unscaledTime < nextSnapshotAt) return;
            nextSnapshotAt = Time.unscaledTime + 1f / Mathf.Max(1f, snapshotRate);
            SnapshotRpc(Time.unscaledTimeAsDouble, transform.position, transform.rotation, rb.linearVelocity);
        }

        // Routed through the server to everyone else. Netcode drops it unless the sender owns this cat.
        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        private void SnapshotRpc(double ownerTime, Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            if (IsOwner) return;

            // Track the clock offset: snap down to faster arrivals, creep up slowly if the route got slower
            double offset = Time.unscaledTimeAsDouble - ownerTime;
            if (!hasClockOffset || offset < clockOffset) { clockOffset = offset; hasClockOffset = true; }
            else clockOffset += (offset - clockOffset) * 0.01;

            // Unreliable messages can arrive out of order: keep the buffer sorted, ignore repeats
            int i = snapshots.Count;
            while (i > 0 && snapshots[i - 1].time >= ownerTime)
            {
                if (snapshots[i - 1].time == ownerTime) return;
                i--;
            }
            snapshots.Insert(i, new Snapshot { time = ownerTime, position = position, rotation = rotation, velocity = velocity });
            if (snapshots.Count > MaxSnapshots) snapshots.RemoveAt(0);
        }

        // Everyone but the owner, every frame
        private void ApplySnapshots()
        {
            if (snapshots.Count == 0) return; // nothing heard yet: stay where we spawned

            double renderTime = Time.unscaledTimeAsDouble - clockOffset - interpolationDelay;
            // Done with a snapshot once the next one is also in the past
            while (snapshots.Count >= 2 && snapshots[1].time <= renderTime) snapshots.RemoveAt(0);

            var a = snapshots[0];
            Vector3 position;
            Quaternion rotation;
            if (renderTime < a.time)
            {
                // Only snapshots from the future so far (just joined): wait at the oldest
                position = a.position;
                rotation = a.rotation;
            }
            else if (snapshots.Count >= 2)
            {
                var b = snapshots[1];
                float t = (float)((renderTime - a.time) / System.Math.Max(0.0001, b.time - a.time));
                bool teleport = (b.position - a.position).sqrMagnitude > SnapDistance * SnapDistance;
                position = teleport ? b.position : Vector3.Lerp(a.position, b.position, t);
                rotation = Quaternion.Slerp(a.rotation, b.rotation, t);
            }
            else
            {
                // Past the newest snapshot (late or lost): coast on its velocity briefly, then hold
                float ahead = Mathf.Min((float)(renderTime - a.time), maxExtrapolation);
                position = a.position + a.velocity * ahead;
                rotation = a.rotation;
            }
            transform.SetPositionAndRotation(position, rotation);
        }
    }
}
