using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // Power-up orbs: one per floor on its own timer; the server spawns them and decides who grabbed one
    public partial class ArenaManager
    {
        private class OrbVisual
        {
            public GameObject root;
            public Renderer[] renderers; // cached: looked up once, not every frame
            public Light light;
            public Transform label; // floating name over the orb, turned to face the camera
            public float expiresAt;
            public float blinkPhase;
        }
        private readonly Dictionary<int, OrbVisual> orbVisuals = new();

        private void EnsureSpawnTimers()
        {
            if (nextSpawnAt != null && nextSpawnAt.Length == floorCount) return;
            nextSpawnAt = new float[floorCount];
            for (int i = 0; i < floorCount; i++) nextSpawnAt[i] = -1f;
        }

        private bool HasOrbOnFloor(int floor)
        {
            foreach (var orb in orbs)
                if (orb.floor == floor) return true;
            return false;
        }

        private void ScheduleNextPowerUp(int floor)
        {
            EnsureSpawnTimers();
            if (floor >= 0 && floor < nextSpawnAt.Length)
                nextSpawnAt[floor] = Time.time + Random.Range(orbSpawnDelayMinSeconds, orbSpawnDelayMaxSeconds);
        }

        // ===================== Power ups =====================

        private void SpawnPowerUp(int floor)
        {
            // Float above a random intact block on this floor
            if (floor >= 0 && floor < floorBlocks.Count && floorBlocks[floor].Count > 0)
            {
                var candidates = floorBlocks[floor];
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    var block = candidates[Random.Range(0, candidates.Count)];
                    if (block == null || block.IsBroken) continue;

                    var type = PowerUps.All[Random.Range(0, PowerUps.All.Length)];
                    Vector3 pos = block.transform.position + Vector3.up * (blockHeight / 2f + 0.8f);
                    orbs.Add(new PickupState
                    {
                        id = ++nextPickupId, type = (int)type, floor = floor, position = pos,
                        expiresAt = ServerNow + orbStaySeconds,
                    });
                    Debug.Log($"[Friendslop] Floor {floor + 1}: power up spawned: {PowerUps.Get(type).name}");
                    return;
                }
            }
            ScheduleNextPowerUp(floor); // floor too dug out right now; try again later
        }

        // Server: after a pause, push every orb's vanish time back by how long the pause lasted
        public void ShiftOrbExpiry(float seconds)
        {
            if (!IsServer || seconds <= 0f) return;
            for (int i = 0; i < orbs.Count; i++)
            {
                var orb = orbs[i];
                orb.expiresAt += seconds;
                orbs[i] = orb;
            }
        }

        private int IndexOfOrb(int pickupId)
        {
            for (int i = 0; i < orbs.Count; i++)
                if (orbs[i].id == pickupId) return i;
            return -1;
        }

        // Called by the owning client when it touches an orb; server validates and applies it
        [ServerRpc(RequireOwnership = false)]
        public void ClaimPickupServerRpc(int pickupId, ServerRpcParams rpcParams = default)
        {
            if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null)
                return;
            var grabber = client.PlayerObject.GetComponent<Player.ShovelController>();
            if (grabber != null) ServerClaimPickup(grabber, pickupId);
        }

        // Server: this cat touched an orb (people via the RPC above, bots directly on the host)
        public void ServerClaimPickup(Player.ShovelController grabber, int pickupId)
        {
            if (!IsServer || grabber == null) return;
            int index = IndexOfOrb(pickupId);
            if (index < 0) return; // someone else got it first, or it expired
            var orb = orbs[index];
            ulong sender = grabber.PlayerId;

            // The claimer must actually be near it (generous for latency)
            Vector3 body = grabber.transform.position + Vector3.up * 0.6f;
            if (Vector3.Distance(body, orb.position) > orbTouchRadius + 2f)
                return;

            orbs.RemoveAt(index);
            ScheduleNextPowerUp(orb.floor);

            var type = orb.Type;
            var info = PowerUps.Get(type);
            grabber.ApplyPowerUpOnServer(type, info.duration);
            PowerUpGrabbedClientRpc(sender, (int)type);
            OnSpecialOrbGrabbed(sender, type); // Swap, Hot Potato (ArenaManager.SpecialOrbs)
            Debug.Log($"[Friendslop] {(gameManager != null ? gameManager.NameOf(sender) : sender.ToString())} grabbed {info.name}");
        }

        // Everyone hears about every grab; each player works out whether it hits them
        [ClientRpc]
        private void PowerUpGrabbedClientRpc(ulong grabberId, int type)
        {
            var powerUp = (PowerUpType)type;
            foreach (var shovel in FindObjectsByType<Player.ShovelController>(FindObjectsSortMode.None))
                shovel.OnPowerUpGrabbed(grabberId, powerUp);
        }

        // Where the orbs are right now (BotBrain goes for them)
        public void GetOrbPositions(List<Vector3> into)
        {
            into.Clear();
            foreach (var orb in orbs) into.Add(orb.position);
        }

        // Owner-side: the id of an orb this body position is touching, or -1
        public int FindTouchedPickup(Vector3 bodyCenter)
        {
            foreach (var orb in orbs)
                if (Vector3.Distance(bodyCenter, orb.position) <= orbTouchRadius)
                    return orb.id;
            return -1;
        }

        private void RefreshPickupVisuals()
        {
            var alive = new HashSet<int>();
            foreach (var orb in orbs)
            {
                alive.Add(orb.id);
                if (orbVisuals.TryGetValue(orb.id, out var existing))
                {
                    existing.expiresAt = orb.expiresAt; // may have been pushed back by a pause
                }
                else
                {
                    var root = CreatePickupVisual(orb.position, orb.Type);
                    orbVisuals[orb.id] = new OrbVisual
                    {
                        root = root,
                        renderers = root.GetComponentsInChildren<Renderer>(),
                        light = root.GetComponent<Light>(),
                        label = root.transform.Find("Label"),
                        expiresAt = orb.expiresAt,
                    };
                    Audio.SoundFx.PlayAt(Audio.Sound.OrbSpawn, orb.position, 0.7f);
                }
            }

            var gone = new List<int>();
            foreach (var kvp in orbVisuals)
                if (!alive.Contains(kvp.Key)) gone.Add(kvp.Key);
            foreach (int id in gone)
            {
                var root = orbVisuals[id].root;
                if (root != null)
                {
                    Audio.SoundFx.PlayAt(Audio.Sound.OrbVanish, root.transform.position, 0.6f);
                    Destroy(root);
                }
                orbVisuals.Remove(id);
            }
        }

        private GameObject CreatePickupVisual(Vector3 position, PowerUpType type)
        {
            var info = PowerUps.Get(type);
            var template = Resources.Load<Material>("Materials/PickupGlass");
            var shellMat = MaterialFactory.FromTemplate(template);
            shellMat.color = new Color(info.color.r, info.color.g, info.color.b, 0.35f);
            shellMat.SetColor("_EmissionColor", info.color * 1.6f);

            var coreMat = new Material(shellMat);
            coreMat.color = new Color(info.color.r, info.color.g, info.color.b, 0.8f);
            coreMat.SetColor("_EmissionColor", info.color * 2.5f);

            var root = new GameObject($"PowerUp_{info.name}").transform;
            root.position = position;

            // Translucent glowing shell with a denser spinning core, both tinted by type
            var bob = new GameObject("Bob").transform;
            bob.SetParent(root, false);

            var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(shell.GetComponent<Collider>());
            shell.transform.SetParent(bob, false);
            shell.transform.localScale = Vector3.one * 0.85f;
            shell.GetComponent<Renderer>().sharedMaterial = shellMat;

            var core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(bob, false);
            core.transform.localScale = Vector3.one * 0.3f;
            core.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            core.GetComponent<Renderer>().sharedMaterial = coreMat;

            // A soft colored light so it reads from across the arena
            var light = root.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = info.color;
            light.range = 4.5f;
            light.intensity = 1.8f;

            // What it is, readable from across the floor: the name big, then what it does, with a
            // red "!" when it hits everyone else and a green "+" when it's for you
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root, false);
            labelGo.transform.localPosition = Vector3.up * 0.95f;
            var text = labelGo.AddComponent<TMPro.TextMeshPro>();
            var font = Resources.Load<TMPro.TMP_FontAsset>("Fonts & Materials/Bangers SDF");
            if (font != null) text.font = font;
            text.fontSize = 3.6f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            text.color = Color.Lerp(info.color, Color.white, 0.25f);
            text.fontMaterial = new Material(text.fontSharedMaterial);
            text.outlineWidth = 0.3f;
            text.outlineColor = new Color32(15, 12, 20, 255);
            string tag = info.hitsOthers ? "<color=#FF7A6A>! </color>" : "<color=#7CFF8A>+ </color>";
            text.text = $"{tag}{info.name.ToUpperInvariant()}\n<size=55%><color=#FFFFFF>{info.description}</color></size>";

            return root.gameObject;
        }

        private void AnimatePickups()
        {
            float now = ServerNow;
            foreach (var kvp in orbVisuals)
            {
                var v = kvp.Value;
                if (v.root == null) continue;
                var root = v.root.transform;

                // Last second before it vanishes: blink, faster and faster
                float remaining = v.expiresAt - now;
                bool visible = true;
                if (remaining < 1f)
                {
                    float urgency = 1f - Mathf.Clamp01(remaining);     // 0 -> 1 over the last second
                    v.blinkPhase += Time.deltaTime * Mathf.Lerp(4f, 16f, urgency);
                    visible = (v.blinkPhase % 1f) < 0.5f;
                }
                foreach (var r in v.renderers) if (r != null) r.enabled = visible;
                if (v.light != null) v.light.enabled = visible;

                root.Rotate(0f, 45f * Time.deltaTime, 0f, Space.World); // slow spin
                if (v.label != null && UnityEngine.Camera.main != null) // the name always faces you
                    v.label.rotation = Quaternion.LookRotation(v.label.position - UnityEngine.Camera.main.transform.position);
                if (root.childCount > 0)
                {
                    var bob = root.GetChild(0);
                    bob.localPosition = Vector3.up * Mathf.Sin(Time.time * 2.5f + kvp.Key) * 0.15f;
                    if (bob.childCount > 1) bob.GetChild(1).Rotate(60f * Time.deltaTime, 90f * Time.deltaTime, 0f, Space.Self);
                }
            }
        }
    }
}
