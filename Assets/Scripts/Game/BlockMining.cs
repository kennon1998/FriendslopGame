using UnityEngine;
using Unity.Netcode;

namespace Friendslop.Game
{
    public class BlockMining : NetworkBehaviour
    {
        [Header("Mining Settings")]
        public float baseBreakTime = 0.8f;

        private NetworkVariable<float> miningProgress = new(0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private NetworkVariable<ulong> currentMinerId = new(ulong.MaxValue,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Renderer blockRenderer;
        private Color originalColor;
        private float progressDecayRate = 2f;

        public override void OnNetworkSpawn()
        {
            blockRenderer = GetComponent<Renderer>();
            if (blockRenderer != null)
            {
                originalColor = blockRenderer.material.color;
            }

            miningProgress.OnValueChanged += OnProgressChanged;
        }

        private void Update()
        {
            UpdateVisuals();
        }

        [ServerRpc(RequireOwnership = false)]
        public void MineBlockServerRpc(ulong minerId, float miningSpeedMultiplier, ServerRpcParams rpcParams = default)
        {
            if (currentMinerId.Value != minerId && currentMinerId.Value != ulong.MaxValue)
            {
                miningProgress.Value *= 0.5f;
            }

            currentMinerId.Value = minerId;

            float progressPerSecond = (1f / baseBreakTime) * miningSpeedMultiplier;
            miningProgress.Value += progressPerSecond * Time.deltaTime;

            if (miningProgress.Value >= 1f)
            {
                var breakable = GetComponent<BreakableBlock>();
                if (breakable != null)
                {
                    breakable.BreakBlock();
                }
                miningProgress.Value = 0f;
                currentMinerId.Value = ulong.MaxValue;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void StopMiningServerRpc(ulong minerId, ServerRpcParams rpcParams = default)
        {
            if (currentMinerId.Value == minerId)
            {
                currentMinerId.Value = ulong.MaxValue;
            }
        }

        public void DecayProgress()
        {
            if (!IsServer) return;
            if (currentMinerId.Value == ulong.MaxValue && miningProgress.Value > 0f)
            {
                miningProgress.Value = Mathf.Max(0f, miningProgress.Value - progressDecayRate * Time.deltaTime);
            }
        }

        private void OnProgressChanged(float prev, float curr)
        {
            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            if (blockRenderer == null) return;

            float progress = miningProgress.Value;

            if (progress <= 0f)
            {
                blockRenderer.material.color = originalColor;
                return;
            }

            float darkAmount = progress * 0.4f;
            Color damagedColor = Color.Lerp(originalColor, Color.black, darkAmount);

            if (currentMinerId.Value != ulong.MaxValue)
            {
                float flash = Mathf.Sin(Time.time * 15f) * 0.1f * progress;
                damagedColor += new Color(flash, flash, flash);
            }

            blockRenderer.material.color = damagedColor;

            if (progress > 0.5f)
            {
                float shake = (progress - 0.5f) * 0.02f;
                transform.localPosition += new Vector3(
                    Random.Range(-shake, shake),
                    0f,
                    Random.Range(-shake, shake)
                );
            }
        }

        public void ResetMining()
        {
            if (IsServer)
            {
                miningProgress.Value = 0f;
                currentMinerId.Value = ulong.MaxValue;
            }
        }
    }
}
