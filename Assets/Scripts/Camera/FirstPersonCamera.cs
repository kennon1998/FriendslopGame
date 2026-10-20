using UnityEngine;
using Friendslop.Game;
using Friendslop.Player;

namespace Friendslop.Camera
{
    // Sits on the Main Camera. Close over-the-shoulder third person by default (V toggles
    // first person), owns cursor lock, draws the crosshair, and orbits the arena once you've fallen out.
    public class FirstPersonCamera : MonoBehaviour
    {
        [Header("View")]
        public bool firstPerson = false;
        public KeyCode toggleViewKey = KeyCode.V;
        [Tooltip("Third-person camera offset from the eyes: right, up, back")]
        public Vector3 thirdPersonOffset = new Vector3(0.45f, 0.35f, -2.2f);
        [Tooltip("Keeps the third-person camera from clipping into blocks")]
        public float collisionRadius = 0.2f;

        public bool IsFirstPerson => firstPerson;

        private bool bodyHiddenApplied;
        private ShovelController bodyOwner;

        [Header("Spectator")]
        [Tooltip("Below this height the local player is out and the camera orbits the arena")]
        public float spectateBelowY = -4f;
        public float spectatorHeight = 18f;
        public float spectatorRadius = 14f;
        public float spectatorRotateSpeed = 15f;

        private GameManager gameManager;
        private bool paused;

        public bool IsSpectating { get; private set; }

        private void LateUpdate()
        {
            UpdateCursor();

            var local = ShovelController.Local;
            IsSpectating = local == null || local.transform.position.y < spectateBelowY;

            if (IsSpectating)
            {
                DoSpectatorOrbit();
                return;
            }

            if (Input.GetKeyDown(toggleViewKey))
                firstPerson = !firstPerson;

            // Own body: hidden (shadow only) from inside, visible from behind
            if (local != bodyOwner || bodyHiddenApplied != firstPerson)
            {
                local.SetBodyVisible(!firstPerson);
                bodyOwner = local;
                bodyHiddenApplied = firstPerson;
            }

            var rotation = Quaternion.Euler(local.Pitch, local.Yaw, 0f);
            if (firstPerson)
            {
                transform.SetPositionAndRotation(local.EyePosition, rotation);
                return;
            }

            Vector3 pivot = local.EyePosition;
            Vector3 desired = pivot + rotation * thirdPersonOffset;
            Vector3 toCam = desired - pivot;
            float distance = toCam.magnitude;
            if (Physics.SphereCast(pivot, collisionRadius, toCam / distance, out RaycastHit hit, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                desired = pivot + toCam / distance * Mathf.Max(0.1f, hit.distance - 0.05f);
            }
            transform.SetPositionAndRotation(desired, rotation);
        }

        private void UpdateCursor()
        {
            if (gameManager == null)
                gameManager = FindFirstObjectByType<GameManager>();

            bool inRound = gameManager != null && gameManager.IsSpawned &&
                           (gameManager.CurrentState == GameState.Starting || gameManager.CurrentState == GameState.Playing);

            if (!inRound)
                paused = false;
            else if (Input.GetKeyDown(KeyCode.Escape))
                paused = true;
            else if (paused && Input.GetMouseButtonDown(0))
                paused = false;

            bool capture = inRound && !paused;
            Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !capture;
        }

        private void DoSpectatorOrbit()
        {
            float angle = Time.time * spectatorRotateSpeed * Mathf.Deg2Rad;
            transform.position = new Vector3(Mathf.Cos(angle) * spectatorRadius, spectatorHeight, Mathf.Sin(angle) * spectatorRadius);
            transform.LookAt(Vector3.zero);
        }

        private void OnGUI()
        {
            if (Cursor.lockState == CursorLockMode.Locked && !IsSpectating)
            {
                float cx = Screen.width / 2f;
                float cy = Screen.height / 2f;
                var tex = Texture2D.whiteTexture;

                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(cx - 3f, cy - 3f, 6f, 6f), tex);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), tex);
            }
            else if (paused)
            {
                var style = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter };
                GUI.color = Color.white;
                GUI.Label(new Rect(0, Screen.height * 0.75f, Screen.width, 40), "Paused - click to resume", style);
            }
        }
    }
}
