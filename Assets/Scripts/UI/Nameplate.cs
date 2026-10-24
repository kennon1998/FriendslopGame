using TMPro;
using UnityEngine;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Floating name above another player's cat: their own fun font (picked by player number),
    // colored to match their coat, thick dark outline, gentle bob, always facing the camera.
    public class Nameplate : MonoBehaviour
    {
        // TMP example fonts that ship with the project (in Resources), in rotation order
        static readonly string[] FontPaths =
        {
            "Fonts & Materials/Bangers SDF",
            "Fonts & Materials/Electronic Highway Sign SDF",
            "Fonts & Materials/Anton SDF",
            "Fonts & Materials/Oswald Bold SDF",
            "Fonts & Materials/Roboto-Bold SDF",
            "Fonts & Materials/LiberationSans SDF",
        };

        public ulong clientId;
        public float heightAboveHead = 0.55f;
        public float bodyHeight = 1.2f;

        private TextMeshPro text;
        private GameManager gameManager;
        private float nextNameCheck;
        private string shownName;

        public static Nameplate Attach(Transform player, ulong clientId, float bodyHeight)
        {
            var go = new GameObject("Nameplate");
            go.transform.SetParent(player, false);
            var plate = go.AddComponent<Nameplate>();
            plate.clientId = clientId;
            plate.bodyHeight = bodyHeight;
            return plate;
        }

        private void Start()
        {
            text = gameObject.AddComponent<TextMeshPro>();
            var font = Resources.Load<TMP_FontAsset>(FontPaths[(int)(clientId % (ulong)FontPaths.Length)]);
            if (font != null) text.font = font;

            text.fontSize = 3.2f;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = PlayerColors.SwatchFor(clientId);

            // Outline + soft underlay so it reads over sky, blocks and walls
            text.fontMaterial = new Material(text.fontSharedMaterial);
            text.outlineWidth = 0.28f;
            text.outlineColor = new Color32(15, 12, 20, 255);
            if (text.fontMaterial.HasProperty(ShaderUtilities.ID_UnderlayColor))
            {
                text.fontMaterial.EnableKeyword(ShaderUtilities.Keyword_Underlay);
                text.fontMaterial.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.6f));
                text.fontMaterial.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.6f);
                text.fontMaterial.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.4f);
            }

            RefreshName();
        }

        private void RefreshName()
        {
            if (gameManager == null) gameManager = GameManager.Instance;
            string name = gameManager != null ? gameManager.NameOf(clientId) : $"Player {clientId}";
            bool alive = gameManager == null || gameManager.CurrentState != GameState.Playing || gameManager.IsPlayerAlive(clientId);
            if (name != shownName)
            {
                shownName = name;
                text.text = name;
                text.fontSize = 3.2f * Mathf.Clamp(14f / Mathf.Max(1, name.Length), 0.6f, 1f); // long Steam names a bit smaller
            }
            text.alpha = alive ? 1f : 0.4f;
        }

        private void LateUpdate()
        {
            if (text == null) return;
            if (Time.unscaledTime >= nextNameCheck)
            {
                nextNameCheck = Time.unscaledTime + 0.5f;
                RefreshName();
                text.color = PlayerColors.SwatchFor(clientId); // follows a color change in the lobby
            }

            var cam = UnityEngine.Camera.main;
            if (cam == null) return;

            // Above the head with a small bob, never tilted by the cat's wobble
            float bob = Mathf.Sin(Time.time * 2.2f + clientId) * 0.05f;
            transform.position = transform.parent.position + Vector3.up * (bodyHeight + heightAboveHead + bob);
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);

            // Grows a little with distance so far-away names stay readable
            float dist = Vector3.Distance(cam.transform.position, transform.position);
            transform.localScale = Vector3.one * Mathf.Clamp(dist / 9f, 0.8f, 2.2f) / Mathf.Max(0.01f, transform.parent.lossyScale.y);
        }
    }
}
