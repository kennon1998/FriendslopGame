using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;

namespace Friendslop.Game
{
    public class BreakableBlock : NetworkBehaviour
    {
        [Header("Break Settings")]
        public float breakAnimDuration = 0.15f;
        [Tooltip("Tint multiplier for the hit flash (works on textured blocks too)")]
        public float flashBrightness = 1.8f;

        [Header("Debris")]
        public int debrisCount = 6;
        public float debrisLifetime = 0.8f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private Renderer blockRenderer;
        private Collider blockCollider;
        private MaterialPropertyBlock props;
        private Color originalColor = Color.white;
        private Vector3 restPosition;
        private Vector3 restScale;
        private Coroutine breakRoutine;

        private NetworkVariable<bool> netBroken = new(false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public bool IsBroken => netBroken.Value;
        public Vector3 RestPosition => restPosition;
        public Vector3 RestScale => restScale;

        public override void OnNetworkSpawn()
        {
            blockRenderer = GetComponent<Renderer>();
            blockCollider = GetComponent<Collider>();
            props = new MaterialPropertyBlock();
            restPosition = transform.position;
            restScale = transform.localScale;

            ApplyAppearance();
            if (ArenaManager.Instance != null) ArenaManager.Instance.ApplyBlockShape(this);

            netBroken.OnValueChanged += OnBrokenStateChanged;
            SetVisible(!netBroken.Value);
        }

        // ----- Shape (round maps cut their edge blocks to the curve) -----

        private Mesh cubeMesh;
        private Collider boxCollider;
        private MeshCollider shapedCollider;

        // null = plain cube. Every peer works out the same mesh from the block's position (ArenaManager).
        public void SetShape(Mesh mesh)
        {
            var filter = GetComponent<MeshFilter>();
            if (filter == null) return;
            if (cubeMesh == null) { cubeMesh = filter.sharedMesh; boxCollider = blockCollider; }

            filter.sharedMesh = mesh != null ? mesh : cubeMesh;
            if (mesh != null)
            {
                if (shapedCollider == null) shapedCollider = gameObject.AddComponent<MeshCollider>();
                shapedCollider.convex = true;
                shapedCollider.sharedMesh = mesh;
                blockCollider = shapedCollider;
                if (boxCollider != null) boxCollider.enabled = false;
            }
            else
            {
                if (shapedCollider != null) shapedCollider.enabled = false;
                blockCollider = boxCollider;
            }
            if (blockCollider != null) blockCollider.enabled = !netBroken.Value && breakRoutine == null;
        }

        public override void OnNetworkDespawn()
        {
            netBroken.OnValueChanged -= OnBrokenStateChanged;
        }

        // Shared material per texture (so blocks batch) plus a per-block tint via property block.
        // Called on spawn and whenever ArenaManager's level changes.
        public void ApplyAppearance()
        {
            if (blockRenderer == null) return;

            var arena = ArenaManager.Instance;
            var mat = arena != null ? arena.GetBlockMaterial(restPosition) : null;
            if (mat == null)
            {
                mat = MaterialFactory.Standard(Color.white);
            }
            blockRenderer.sharedMaterial = mat;

            originalColor = arena != null ? arena.GetBlockColor(restPosition) : Color.white;
            SetTint(blockRenderer, RestTint);
        }

        // Plain white = use the shared material untouched. Clearing the property block lets
        // GPU instancing batch the block; only highlighted/crumbling/flat-colored ones get a tint.
        private void SetTint(Renderer target, Color color)
        {
            if (color == Color.white)
            {
                target.SetPropertyBlock(null);
                return;
            }
            props.SetColor(ColorId, color);
            target.SetPropertyBlock(props);
        }

        [Tooltip("Tint multiplier on the block under the local player's crosshair")]
        public float highlightBrightness = 1.45f;
        private bool highlighted;

        private Color RestTint => highlighted ? originalColor * highlightBrightness : originalColor;

        // Local-only: the owner's ShovelController marks the block it would dig
        public void SetHighlighted(bool on)
        {
            highlighted = on;
            RefreshTint();
        }

        [Header("Decay (standing on it)")]
        public Color decayColor = new Color(0.32f, 0.2f, 0.12f);

        private float decayAmount;

        // 0 = fresh, 1 = about to break. Set every frame by ArenaManager while someone stands on it.
        public void SetDecay(float amount)
        {
            amount = Mathf.Clamp01(amount);
            if (Mathf.Approximately(amount, decayAmount) && amount == 0f) return;
            decayAmount = amount;
            if (breakRoutine != null || netBroken.Value) return;

            // Crumbles: shrinks a touch and shakes harder as it gets close
            float shake = amount > 0.4f ? (amount - 0.4f) * 0.06f : 0f;
            transform.position = restPosition + new Vector3(Random.Range(-shake, shake), 0f, Random.Range(-shake, shake));
            transform.localScale = restScale * (1f - 0.05f * amount);
            RefreshTint();
        }

        private void RefreshTint()
        {
            if (blockRenderer == null || breakRoutine != null || netBroken.Value) return;

            Color tint = RestTint;
            if (decayAmount > 0f)
            {
                // Darkens toward cracked dirt, flickering in the last stretch as a warning
                tint = Color.Lerp(tint, decayColor, decayAmount * 0.85f);
                if (decayAmount > 0.7f && Mathf.Sin(Time.time * 40f) > 0f)
                    tint = Color.Lerp(tint, new Color(1f, 0.5f, 0.3f), 0.35f);
            }
            SetTint(blockRenderer, tint);
        }

        // ----- Client-side prediction for your own digs -----

        [Tooltip("If the server hasn't confirmed a predicted break by then, the block comes back")]
        public float predictionTimeout = 0.7f;
        private bool predicted;
        private Coroutine predictionRoutine;

        // Break it on this screen immediately (no wait for the round trip to the host)
        public void PredictBreak()
        {
            if (IsServer || netBroken.Value || predicted || breakRoutine != null) return;
            predicted = true;
            if (blockCollider != null) blockCollider.enabled = false;
            breakRoutine = StartCoroutine(BreakAnimation());
            predictionRoutine = StartCoroutine(PredictionTimeout());
        }

        private System.Collections.IEnumerator PredictionTimeout()
        {
            yield return new WaitForSecondsRealtime(predictionTimeout);
            predictionRoutine = null;
            if (predicted && !netBroken.Value)
            {
                // The host said no (out of reach, round not live...): put it back
                predicted = false;
                Restore();
            }
        }

        private void OnBrokenStateChanged(bool prev, bool current)
        {
            if (current && !prev && predicted)
            {
                // Server confirmed what we already showed
                predicted = false;
                if (predictionRoutine != null) { StopCoroutine(predictionRoutine); predictionRoutine = null; }
                return;
            }
            if (current && !prev)
            {
                // Collider goes immediately so players start falling right away
                if (blockCollider != null) blockCollider.enabled = false;
                breakRoutine = StartCoroutine(BreakAnimation());
            }
            else if (!current && prev)
            {
                Restore();
            }
        }

        public const ulong NoMiner = ulong.MaxValue;

        // minerId: the player whose dig broke it (earns mining coins); NoMiner for decay and the like
        public void BreakBlock(ulong minerId = NoMiner)
        {
            if (!IsServer || netBroken.Value) return;
            netBroken.Value = true;
            if (ArenaManager.Instance != null) ArenaManager.Instance.OnBlockBroken(this, minerId);
        }

        // Hellfire lava crack: flashes red faster and faster, with an orange glow, until it erupts
        // (local and cosmetic; the server breaks it)
        private Coroutine warnRoutine;
        private Light warnGlow;

        public void Warn(float seconds)
        {
            if (netBroken.Value || breakRoutine != null) return;
            if (warnRoutine != null) StopCoroutine(warnRoutine);
            if (warnGlow != null) Destroy(warnGlow.gameObject);
            warnRoutine = StartCoroutine(WarnRoutine(seconds));
        }

        private System.Collections.IEnumerator WarnRoutine(float seconds)
        {
            var glow = warnGlow = new GameObject("LavaGlow").AddComponent<Light>();
            glow.transform.position = restPosition + Vector3.up * 0.9f;
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.4f, 0.1f);
            glow.range = 3f;
            glow.shadows = LightShadows.None;
            float t = 0f;
            while (t < seconds && !netBroken.Value && breakRoutine == null)
            {
                t += Time.deltaTime;
                float rate = Mathf.Lerp(3f, 14f, t / seconds);
                bool on = (t * rate) % 1f < 0.5f;
                if (blockRenderer != null) SetTint(blockRenderer, on ? new Color(1.9f, 0.3f, 0.12f) : RestTint);
                glow.intensity = Mathf.Lerp(0.5f, 3f, t / seconds) * (on ? 1f : 0.5f);
                yield return null;
            }
            Destroy(glow.gameObject);
            warnGlow = null;
            if (!netBroken.Value && breakRoutine == null) RefreshTint();
            warnRoutine = null;
        }

        // Earthquake: a short hard rattle in place (local and cosmetic)
        private Coroutine shakeRoutine;

        public void Shake(float seconds)
        {
            if (netBroken.Value || breakRoutine != null) return;
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            shakeRoutine = StartCoroutine(ShakeRoutine(seconds));
        }

        private System.Collections.IEnumerator ShakeRoutine(float seconds)
        {
            float t = 0f;
            while (t < seconds && !netBroken.Value && breakRoutine == null)
            {
                t += Time.deltaTime;
                float amount = 0.07f * (1f - t / seconds);
                transform.position = restPosition + new Vector3(Random.Range(-amount, amount), Random.Range(-amount, amount) * 0.5f, Random.Range(-amount, amount));
                yield return null;
            }
            if (!netBroken.Value && breakRoutine == null) transform.position = restPosition;
            shakeRoutine = null;
        }

        private static float lastBreakAt = -100f; // every peer: for the rising-pitch break chain
        private static int chainCount;

        private System.Collections.IEnumerator BreakAnimation()
        {
            SpawnDebris();
            // Breaks in quick succession climb in pitch, so a fast dig chain sounds like a combo
            chainCount = Time.time - lastBreakAt < 0.35f ? Mathf.Min(chainCount + 1, 10) : 0;
            lastBreakAt = Time.time;
            Audio.SoundFx.PlayAt(Audio.Sound.BlockBreak, restPosition, 0.8f, 0.9f + chainCount * 0.05f + Random.Range(-0.05f, 0.08f));
            // A puff of dust where it was
            Friendslop.Common.ProceduralPrimitives.Burst(restPosition + Vector3.up * 0.4f, new Color(0.62f, 0.52f, 0.4f, 0.8f),
                new Color(0.45f, 0.38f, 0.3f, 0.6f), 14, 1.6f, 0.35f, -0.15f);

            if (blockRenderer != null)
                SetTint(blockRenderer, originalColor * flashBrightness);

            float elapsed = 0f;
            while (elapsed < breakAnimDuration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / breakAnimDuration;
                transform.localScale = Vector3.Lerp(restScale, Vector3.zero, t);
                transform.position = restPosition + Vector3.down * (t * 0.3f);
                yield return null;
            }

            SetVisible(false);
            breakRoutine = null;
        }

        // Cosmetic chunks of the same texture, local to each peer.
        // No colliders, so they never block digs or players.
        private void SpawnDebris()
        {
            for (int i = 0; i < debrisCount; i++)
            {
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyImmediate(chunk.GetComponent<Collider>());
                chunk.transform.position = restPosition + new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0f, 0.2f), Random.Range(-0.3f, 0.3f));
                chunk.transform.rotation = Random.rotation;
                chunk.transform.localScale = Vector3.one * Random.Range(0.1f, 0.2f);

                var r = chunk.GetComponent<Renderer>();
                if (blockRenderer != null) r.sharedMaterial = blockRenderer.sharedMaterial;
                SetTint(r, originalColor * Random.Range(0.75f, 1f));

                var body = chunk.AddComponent<Rigidbody>();
                body.linearVelocity = new Vector3(Random.Range(-2f, 2f), Random.Range(2f, 4.5f), Random.Range(-2f, 2f));
                body.angularVelocity = Random.insideUnitSphere * 10f;

                Destroy(chunk, debrisLifetime);
            }
        }

        public void ResetBlock()
        {
            if (IsServer) netBroken.Value = false;
            Restore();
        }

        private void Restore()
        {
            if (breakRoutine != null)
            {
                StopCoroutine(breakRoutine);
                breakRoutine = null;
            }
            if (shakeRoutine != null)
            {
                StopCoroutine(shakeRoutine);
                shakeRoutine = null;
            }
            if (warnRoutine != null)
            {
                StopCoroutine(warnRoutine);
                if (warnGlow != null) Destroy(warnGlow.gameObject);
                warnGlow = null;
                warnRoutine = null;
            }
            decayAmount = 0f;
            predicted = false;
            if (predictionRoutine != null) { StopCoroutine(predictionRoutine); predictionRoutine = null; }
            transform.position = restPosition;
            transform.localScale = restScale;
            if (blockRenderer != null)
                SetTint(blockRenderer, RestTint);
            SetVisible(true);
        }

        // Hide instead of SetActive(false) so the NetworkObject keeps receiving state updates
        private void SetVisible(bool visible)
        {
            if (blockRenderer != null) blockRenderer.enabled = visible;
            if (blockCollider != null) blockCollider.enabled = visible;
        }
    }
}
