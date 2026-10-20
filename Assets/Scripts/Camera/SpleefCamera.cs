using UnityEngine;
using Unity.Netcode;

namespace Friendslop.Camera
{
    public class SpleefCamera : MonoBehaviour
    {
        [Header("Follow Settings")]
        public Vector3 offset = new Vector3(0f, 12f, -5f);
        public float followSpeed = 8f;
        public float lookAheadDistance = 2f;

        [Header("Spectator Settings")]
        public float spectatorHeight = 20f;
        public float spectatorRotateSpeed = 15f;

        private Transform target;
        private bool isSpectating = false;
        private Vector3 currentVelocity;

        private void LateUpdate()
        {
            if (target == null)
            {
                FindLocalPlayer();

                if (target == null && isSpectating)
                {
                    DoSpectatorOrbit();
                }
                return;
            }

            FollowTarget();
        }

        private void FindLocalPlayer()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsConnectedClient)
                return;

            var localPlayer = NetworkManager.Singleton.LocalClient?.PlayerObject;
            if (localPlayer != null && localPlayer.gameObject.activeSelf)
            {
                target = localPlayer.transform;
                isSpectating = false;
            }
            else
            {
                isSpectating = true;
            }
        }

        private void FollowTarget()
        {
            if (target == null) return;

            Rigidbody rb = target.GetComponent<Rigidbody>();
            Vector3 lookAhead = Vector3.zero;
            if (rb != null && rb.linearVelocity.magnitude > 0.5f)
            {
                lookAhead = rb.linearVelocity.normalized * lookAheadDistance;
            }

            Vector3 desiredPos = target.position + offset + lookAhead;

            transform.position = Vector3.SmoothDamp(
                transform.position,
                desiredPos,
                ref currentVelocity,
                1f / followSpeed
            );

            transform.LookAt(target.position + Vector3.up * 0.5f);
        }

        private void DoSpectatorOrbit()
        {
            float angle = Time.time * spectatorRotateSpeed;
            float radius = 10f;
            Vector3 pos = new Vector3(
                Mathf.Cos(angle * Mathf.Deg2Rad) * radius,
                spectatorHeight,
                Mathf.Sin(angle * Mathf.Deg2Rad) * radius
            );
            transform.position = pos;
            transform.LookAt(Vector3.zero);
        }

        public void EnterSpectatorMode()
        {
            target = null;
            isSpectating = true;
        }
    }
}
