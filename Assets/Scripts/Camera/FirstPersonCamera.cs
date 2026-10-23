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
        public float spectatorHeight = 22f;
        public float spectatorRadius = 16f;
        public float spectatorRotateSpeed = 15f;

        private GameManager gameManager;
        private UnityEngine.Camera cam;

        public bool IsSpectating { get; private set; }

        // Deferred rendering: the arena's ~2000 blocks and ~50 lamps drew in forward rendering at
        // about 5 ms more per frame (perf test, 8.9 -> 3.8 ms). Deferred has no MSAA, so edges are
        // a touch sharper; see-through things (ghosts, particles) still draw the forward way.
        private void Awake()
        {
            cam = GetComponent<UnityEngine.Camera>();
            if (cam != null) cam.renderingPath = RenderingPath.DeferredShading;
        }

        private void LateUpdate()
        {
            UpdateCursor();

            if (cam == null) cam = GetComponent<UnityEngine.Camera>();

            // Between rounds the 3D shop room has the camera
            if (Friendslop.UI.ShopStage.Active)
            {
                IsSpectating = true; // no crosshair or effect badges in the shop
                SetBlur(false);
                Friendslop.UI.ShopStage.Current.ApplyCamera(transform, cam);
                return;
            }

            if (cam != null) cam.fieldOfView = GameSettings.FieldOfView;

            var local = ShovelController.Local;
            // With stacked floors, dropping to a lower floor isn't "out"; only falling past the bottom is
            float outY = ArenaManager.Instance != null ? ArenaManager.Instance.SpectateBelowY : spectateBelowY;
            IsSpectating = local == null || local.transform.position.y < outY;

            // Out of the round (ghost, or still falling): F / RB watches each living cat in turn
            if (UpdateFollowCam(local))
            {
                IsSpectating = true; // no crosshair or badges while watching someone
                SetBlur(false);
                return;
            }

            if (IsSpectating)
            {
                SetBlur(false);
                DoSpectatorOrbit();
                return;
            }

            if (Player.GameInput.ToggleViewPressed) // V / right stick click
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
            }
            else
            {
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

            // Screen Shake: jolts the camera, and since digs aim along the camera, the aim too
            if (local.HasEffect(PowerUpType.ScreenShake))
            {
                float t = Time.time * 25f;
                var jitter = new Vector3(Mathf.PerlinNoise(t, 0f) - 0.5f, Mathf.PerlinNoise(0f, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f);
                transform.position += transform.rotation * (jitter * 0.35f);
                transform.rotation *= Quaternion.Euler(jitter.x * 14f, jitter.y * 14f, jitter.z * 10f);
            }

            SetBlur(local.HasEffect(PowerUpType.BlurBomb));
            blindLeft = local.EffectTimeLeft(PowerUpType.Blinded);
        }

        // ----- Blur Bomb: shrink the rendered frame in steps, then grow it back in steps -----

        [Header("Blur Bomb")]
        [Tooltip("Screen size divided by this = smallest blur step (bigger = blurrier)")]
        public int blurShrink = 64;

        private bool blurActive;

        // Blind Toss: seconds of black screen left (0 = can see)
        private float blindLeft;
        private bool Blind => blindLeft > 0f && !IsSpectating;

        private void SetBlur(bool on) => blurActive = on;

        // Built-in render pipeline image effect on this camera
        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!blurActive)
            {
                Graphics.Blit(source, destination);
                return;
            }

            // Halve repeatedly with bilinear filtering down to a tiny frame...
            var current = source;
            int w = source.width, h = source.height;
            int minW = Mathf.Max(8, source.width / blurShrink);
            var temps = new System.Collections.Generic.List<RenderTexture>();
            while (w / 2 >= minW)
            {
                w /= 2; h = Mathf.Max(5, h / 2);
                var next = RenderTexture.GetTemporary(w, h, 0, source.format);
                next.filterMode = FilterMode.Bilinear;
                Graphics.Blit(current, next);
                temps.Add(next);
                current = next;
            }
            // ...then double back up step by step, so it reads as a thick smear instead of big pixels
            for (int i = temps.Count - 2; i >= 0; i--)
            {
                var up = RenderTexture.GetTemporary(temps[i].width, temps[i].height, 0, source.format);
                up.filterMode = FilterMode.Bilinear;
                Graphics.Blit(current, up);
                temps.Add(up);
                current = up;
            }
            Graphics.Blit(current, destination);
            foreach (var t in temps) RenderTexture.ReleaseTemporary(t);
        }

        // Pitch black, easing back in over the last half second
        private void DrawBlindness()
        {
            float alpha = Mathf.Clamp01(blindLeft / 0.5f);
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void UpdateCursor()
        {
            if (gameManager == null)
                gameManager = GameManager.Instance;

            bool inRound = gameManager != null && gameManager.IsSpawned &&
                           (gameManager.CurrentState == GameState.Starting || gameManager.CurrentState == GameState.Playing);

            // The pause menu (Esc) owns pausing; the mouse is only captured in a live round
            bool capture = inRound && !Friendslop.UI.PauseMenu.IsOpen && !gameManager.IsPaused;
            Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !capture;
        }

        // Circles inside the arena just under the roof, looking down through the floors
        private void DoSpectatorOrbit()
        {
            float angle = Time.time * spectatorRotateSpeed * Mathf.Deg2Rad;
            var arena = ArenaManager.Instance;
            float radius = arena != null ? arena.ArenaWidth * 0.35f : spectatorRadius;
            float height = arena != null ? arena.RoofY - 1.5f : spectatorHeight;
            transform.position = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
            transform.LookAt(arena != null ? new Vector3(0f, -arena.floorGap, 0f) : Vector3.zero);
        }

        private GUIStyle badgeIconStyle, badgeTextStyle, badgeTimeStyle, flashTitleStyle, flashSubStyle;

        // ----- Follow-cam (ghosts and spectators) -----

        // True while this machine's camera is watching another cat (the ghost holds still then)
        public static bool Following { get; private set; }

        private ulong followId = ulong.MaxValue; // whose cat we're watching; MaxValue = your own

        // Cycles: you -> each living cat -> back to you. Mouse / right stick orbit around them.
        private bool UpdateFollowCam(ShovelController local)
        {
            var gm = gameManager != null ? gameManager : GameManager.Instance;
            bool outOfRound = local != null && gm != null && gm.IsSpawned && (local.IsGhost || IsSpectating)
                              && (gm.CurrentState == GameState.Playing || gm.CurrentState == GameState.RoundOver);
            if (!outOfRound)
            {
                followId = ulong.MaxValue;
                Following = false;
                return false;
            }

            var alive = new System.Collections.Generic.List<ShovelController>();
            foreach (var s in ShovelController.All)
                if (s != null && s != local && gm.IsPlayerAlive(s.PlayerId)) alive.Add(s);
            alive.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));

            if (Player.GameInput.SpectateNextPressed && !Friendslop.UI.PauseMenu.IsOpen)
            {
                int at = alive.FindIndex(s => s.PlayerId == followId);
                followId = at + 1 < alive.Count ? alive[at + 1].PlayerId : ulong.MaxValue; // past the last: back to you
            }

            var target = alive.Find(s => s.PlayerId == followId);
            if (target == null) followId = ulong.MaxValue; // they fell: back to you
            Following = target != null;
            if (target == null) return false;

            // Over-the-shoulder on them, steered with your own look input
            var rotation = Quaternion.Euler(Mathf.Clamp(local.Pitch, -10f, 60f), local.Yaw, 0f);
            Vector3 pivot = target.EyePosition;
            Vector3 desired = pivot + rotation * new Vector3(0f, 0.6f, -4f);
            Vector3 toCam = desired - pivot;
            if (Physics.SphereCast(pivot, collisionRadius, toCam.normalized, out RaycastHit hit, toCam.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                desired = pivot + toCam.normalized * Mathf.Max(0.3f, hit.distance - 0.05f);
            transform.SetPositionAndRotation(desired, Quaternion.LookRotation(pivot - desired));
            return true;
        }

        private GUIStyle ghostHintStyle;

        // Top of the screen while out of the round: what you can do
        private void DrawOutOfRoundHint(ShovelController me)
        {
            if (me == null || !(me.IsGhost || Following)) return;
            float s = Screen.height / 1080f;
            ghostHintStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            ghostHintStyle.fontSize = Mathf.RoundToInt(24 * s);
            string boo = me.BooSecondsLeft > 0f ? $"Boo in {Mathf.CeilToInt(me.BooSecondsLeft)}s" : $"[{Player.GameInput.PromptFor(Prompt.Dig)}] BOO a block";
            string text = Following
                ? $"Watching <b>{FollowName()}</b>   [{Player.GameInput.PromptFor(Prompt.SpectateNext)}] next cat"
                : $"You're a ghost!   {boo}   [{Player.GameInput.PromptFor(Prompt.Jump)}/{Player.GameInput.PromptFor(Prompt.GhostDown)}] up/down   [{Player.GameInput.PromptFor(Prompt.SpectateNext)}] watch a cat";
            var r = new Rect(0f, 20f * s, Screen.width, 40f * s);
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(new Rect(Screen.width * 0.2f, r.y, Screen.width * 0.6f, r.height), Texture2D.whiteTexture);
            GUI.color = new Color(0.85f, 0.92f, 1f);
            GUI.Label(r, text, ghostHintStyle);
            GUI.color = Color.white;
        }

        private string FollowName()
        {
            var gm = GameManager.Instance;
            return gm != null ? gm.NameOf(followId) : "";
        }

        private void OnGUI()
        {
            var me = ShovelController.Local;
            DrawOutOfRoundHint(me);

            // Deep blue haze over the blurred world (drawn under the HUD badges), slowly pulsing
            if (blurActive)
            {
                float pulse = 0.42f + Mathf.Sin(Time.time * 3f) * 0.06f;
                GUI.color = new Color(0.15f, 0.35f, 1f, pulse);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }

            // Blind Toss: black over everything but your effect badges (so you know how long)
            if (Blind) DrawBlindness();

            if (me != null && !IsSpectating)
            {
                DrawEffectBadges(me);
                DrawGrabFlash(me);
            }

            if (Cursor.lockState == CursorLockMode.Locked && !IsSpectating && !Blind)
            {
                float cx = Screen.width / 2f;
                float cy = Screen.height / 2f;
                var tex = Texture2D.whiteTexture;

                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(cx - 3f, cy - 3f, 6f, 6f), tex);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(cx - 2f, cy - 2f, 4f, 4f), tex);
            }
        }

        private void EnsureStyles()
        {
            if (badgeIconStyle != null) return;
            badgeIconStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            badgeIconStyle.normal.textColor = Color.black;
            badgeTextStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            badgeTimeStyle = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            badgeTimeStyle.normal.textColor = Color.white;
            flashTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 44, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            flashSubStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter };
        }

        private void DrawBadge(Rect r, PowerUpInfo info, float alpha)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.6f * alpha);
            GUI.DrawTexture(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), Texture2D.whiteTexture);
            GUI.color = new Color(info.color.r, info.color.g, info.color.b, alpha);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(r, info.icon, badgeIconStyle);
        }

        // Left side: what's affecting you right now. Hits from others show as warnings.
        private void DrawEffectBadges(ShovelController me)
        {
            EnsureStyles();
            float y = Screen.height * 0.17f; // high enough to clear the controls panel (CoinHud) below
            foreach (var type in PowerUps.Effects)
            {
                float left = me.EffectTimeLeft(type);
                if (left <= 0f) continue;
                var info = PowerUps.Get(type);

                // Warnings flash for the first second so you notice what hit you
                float since = info.duration - left;
                float alpha = info.hitsOthers && since < 1f ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(since * 12f)) : 1f;

                // A card per effect: icon, name, big seconds left, and a bar that drains to empty.
                // Red frame and "!" when someone did it to you; the whole card blinks in its last 1.5s.
                float frac = Mathf.Clamp01(left / Mathf.Max(0.01f, info.duration));
                float ending = left < 1.5f ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(left * 10f)) : 1f;
                alpha *= ending;
                var card = new Rect(18f, y, 380f, 74f);
                GUI.color = info.hitsOthers ? new Color(0.85f, 0.15f, 0.12f, 0.9f * alpha) : new Color(0f, 0f, 0f, 0.6f * alpha);
                GUI.DrawTexture(new Rect(card.x - 3f, card.y - 3f, card.width + 6f, card.height + 6f), Texture2D.whiteTexture);
                GUI.color = new Color(0.06f, 0.06f, 0.09f, 0.85f * alpha);
                GUI.DrawTexture(card, Texture2D.whiteTexture);

                var icon = new Rect(card.x + 10f, card.y + 9f, 56f, 56f);
                DrawBadge(icon, info, alpha);

                GUI.color = info.hitsOthers ? new Color(1f, 0.6f, 0.5f, alpha) : new Color(info.color.r, info.color.g, info.color.b, alpha);
                GUI.Label(new Rect(icon.xMax + 12f, card.y + 6f, 220f, 34f), info.hitsOthers ? $"! {info.name}" : info.name, badgeTextStyle);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(card.xMax - 92f, card.y + 4f, 84f, 40f), $"{left:0.0}s", badgeTimeStyle);

                // The draining bar (colored like the power-up)
                var bar = new Rect(icon.xMax + 12f, card.y + 46f, card.xMax - icon.xMax - 24f, 14f);
                GUI.color = new Color(1f, 1f, 1f, 0.15f * alpha);
                GUI.DrawTexture(bar, Texture2D.whiteTexture);
                GUI.color = new Color(info.color.r, info.color.g, info.color.b, alpha);
                GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * frac, bar.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                y += 86f;
            }
        }

        // Center: a short pop when you grab one
        private void DrawGrabFlash(ShovelController me)
        {
            float since = Time.time - me.LastGrabbedTime;
            const float show = 1.8f;
            if (since < 0f || since > show) return;

            EnsureStyles();
            var info = PowerUps.Get(me.LastGrabbed);
            float pop = since < 0.15f ? Mathf.Lerp(1.4f, 1f, since / 0.15f) : 1f;
            float alpha = since > show - 0.4f ? (show - since) / 0.4f : 1f;

            float size = 96f * pop;
            var icon = new Rect((Screen.width - size) / 2f, Screen.height * 0.2f, size, size);
            var oldIconSize = badgeIconStyle.fontSize;
            badgeIconStyle.fontSize = Mathf.RoundToInt(44 * pop);
            DrawBadge(icon, info, alpha);
            badgeIconStyle.fontSize = oldIconSize;

            GUI.color = new Color(info.color.r, info.color.g, info.color.b, alpha);
            GUI.Label(new Rect(0, icon.yMax + 8f, Screen.width, 54f), info.name.ToUpperInvariant() + "!", flashTitleStyle);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(new Rect(0, icon.yMax + 60f, Screen.width, 32f), info.description, flashSubStyle);
            GUI.color = Color.white;
        }
    }
}
