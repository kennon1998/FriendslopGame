using UnityEngine;
using Unity.Netcode;

namespace Friendslop.Game
{
    public class BreakableBlock : NetworkBehaviour
    {
        [Header("Break Settings")]
        public float breakAnimDuration = 0.15f;
        public Color damageFlashColor = Color.white;

        private Renderer blockRenderer;
        private Collider blockCollider;
        private Color originalColor;
        private Vector3 restPosition;
        private Vector3 restScale;
        private Coroutine breakRoutine;

        private NetworkVariable<bool> netBroken = new(false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public bool IsBroken => netBroken.Value;

        public override void OnNetworkSpawn()
        {
            blockRenderer = GetComponent<Renderer>();
            blockCollider = GetComponent<Collider>();
            restPosition = transform.position;
            restScale = transform.localScale;

            if (blockRenderer != null)
            {
                var arena = FindFirstObjectByType<ArenaManager>();
                blockRenderer.material = new Material(Shader.Find("Standard"));
                if (arena != null)
                    blockRenderer.material.color = arena.GetBlockColor(restPosition);
                originalColor = blockRenderer.material.color;
            }

            netBroken.OnValueChanged += OnBrokenStateChanged;
            SetVisible(!netBroken.Value);
        }

        public override void OnNetworkDespawn()
        {
            netBroken.OnValueChanged -= OnBrokenStateChanged;
        }

        private void OnBrokenStateChanged(bool prev, bool current)
        {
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

        public void BreakBlock()
        {
            if (!IsServer || netBroken.Value) return;
            netBroken.Value = true;
            FindFirstObjectByType<ArenaManager>()?.OnBlockBroken();
        }

        private System.Collections.IEnumerator BreakAnimation()
        {
            if (blockRenderer != null)
                blockRenderer.material.color = damageFlashColor;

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
            transform.position = restPosition;
            transform.localScale = restScale;
            if (blockRenderer != null)
                blockRenderer.material.color = originalColor;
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
