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
        private Color originalColor;
        private bool isBroken = false;

        private NetworkVariable<bool> netBroken = new(false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public override void OnNetworkSpawn()
        {
            blockRenderer = GetComponent<Renderer>();
            if (blockRenderer != null)
            {
                originalColor = blockRenderer.material.color;
            }

            netBroken.OnValueChanged += OnBrokenStateChanged;

            if (netBroken.Value)
            {
                gameObject.SetActive(false);
            }
        }

        private void OnBrokenStateChanged(bool prev, bool current)
        {
            if (current && !prev)
            {
                StartCoroutine(BreakAnimation());
            }
        }

        public void BreakBlock()
        {
            if (isBroken || !IsServer) return;
            isBroken = true;
            netBroken.Value = true;
        }

        private System.Collections.IEnumerator BreakAnimation()
        {
            if (blockRenderer != null)
            {
                blockRenderer.material.color = damageFlashColor;
            }

            Vector3 startScale = transform.localScale;
            Vector3 startPos = transform.position;
            float elapsed = 0f;

            while (elapsed < breakAnimDuration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / breakAnimDuration;

                transform.localScale = Vector3.Lerp(startScale, Vector3.zero, t);
                transform.position = startPos + Vector3.down * (t * 0.3f);

                yield return null;
            }

            gameObject.SetActive(false);

            if (IsServer)
            {
                FindFirstObjectByType<ArenaManager>()?.OnBlockBroken();
            }
        }

        public void ResetBlock()
        {
            isBroken = false;
            if (IsServer) netBroken.Value = false;
            transform.localScale = Vector3.one;
            gameObject.SetActive(true);
            if (blockRenderer != null)
            {
                blockRenderer.material.color = originalColor;
            }
        }
    }
}
