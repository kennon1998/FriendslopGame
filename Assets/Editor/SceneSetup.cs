using UnityEngine;
using UnityEditor;
using UnityEngine.UI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor.SceneManagement;
using TMPro;
using Friendslop.Camera;
using Friendslop.Game;
using Friendslop.Network;
using Friendslop.Player;
using Friendslop.UI;

public class SceneSetup : EditorWindow
{
    const string ScenePath = "Assets/Scenes/SpleefArena.unity";

    [MenuItem("Friendslop/Setup Full Scene")]
    public static void SetupScene()
    {
        // Tags must exist before anything is assigned to them
        AddTag("DeathZone");

        // Create new scene
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // ====== LIGHTING ======
        var light = GameObject.Find("Directional Light");
        if (light != null)
        {
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var l = light.GetComponent<Light>();
            l.intensity = 1.2f;
            l.color = new Color(1f, 0.95f, 0.85f);
        }

        // Set camera background
        var mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.2f, 0.6f, 0.9f); // sky blue
            mainCam.transform.position = new Vector3(0, 15, -12);
            mainCam.transform.rotation = Quaternion.Euler(45, 0, 0);
            mainCam.nearClipPlane = 0.05f; // view model sits close to the lens
            mainCam.fieldOfView = 75f;
            mainCam.gameObject.AddComponent<FirstPersonCamera>();
            mainCam.gameObject.AddComponent<ShovelViewModel>();
        }

        // ====== NETWORK MANAGER ======
        var networkManagerGO = new GameObject("NetworkManager");
        var networkManager = networkManagerGO.AddComponent<NetworkManager>();
        var transport = networkManagerGO.AddComponent<UnityTransport>();
        networkManager.NetworkConfig = new NetworkConfig();
        networkManager.NetworkConfig.NetworkTransport = transport;
        var networkSetup = networkManagerGO.AddComponent<NetworkSetup>();

        // ====== GAME SYSTEMS (NetworkBehaviours need a NetworkObject to spawn) ======
        var gameManagerGO = new GameObject("GameManager");
        gameManagerGO.AddComponent<NetworkObject>();
        var gameManager = gameManagerGO.AddComponent<GameManager>();

        var arenaGO = new GameObject("ArenaManager");
        arenaGO.AddComponent<NetworkObject>();
        var arenaManager = arenaGO.AddComponent<ArenaManager>();

        var upgradeGO = new GameObject("UpgradeSystem");
        upgradeGO.AddComponent<NetworkObject>();
        upgradeGO.AddComponent<UpgradeSystem>();

        // ====== DEATH ZONE ======
        var deathZone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        deathZone.name = "DeathZone";
        deathZone.tag = "DeathZone";
        deathZone.transform.position = new Vector3(0, -10, 0);
        deathZone.transform.localScale = new Vector3(100, 1, 100);
        deathZone.GetComponent<Collider>().isTrigger = true;
        deathZone.GetComponent<MeshRenderer>().enabled = false;

        // ====== PLAYER PREFAB ======
        var playerPrefab = new GameObject("PlayerPrefab");
        var rb = playerPrefab.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        var capsule = playerPrefab.AddComponent<CapsuleCollider>();
        // ShovelController re-applies its bodyRadius/bodyHeight at spawn
        capsule.height = 1.8f;
        capsule.radius = 0.3f;
        capsule.center = new Vector3(0, 0.9f, 0);

        playerPrefab.AddComponent<NetworkObject>();
        playerPrefab.AddComponent<ShovelController>();
        playerPrefab.AddComponent<ShovelModelGenerator>();

        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");

        string prefabPath = "Assets/Prefabs/PlayerPrefab.prefab";
        var savedPrefab = PrefabUtility.SaveAsPrefabAsset(playerPrefab, prefabPath);
        Object.DestroyImmediate(playerPrefab);

        // ====== BREAKABLE BLOCK PREFAB ======
        var blockPrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blockPrefab.name = "BreakableBlock";
        blockPrefab.transform.localScale = new Vector3(0.98f, 1f, 0.98f); // ArenaManager also sets size at spawn
        blockPrefab.AddComponent<NetworkObject>();
        blockPrefab.AddComponent<BreakableBlock>();

        string blockPath = "Assets/Prefabs/BreakableBlock.prefab";
        var savedBlock = PrefabUtility.SaveAsPrefabAsset(blockPrefab, blockPath);
        Object.DestroyImmediate(blockPrefab);

        // SaveAsPrefabAsset doesn't always store Netcode's prefab ID; make sure it's saved
        NetworkPrefabIdFixer.Fix(logWhenNothingToDo: false);

        // NetworkManager.PlayerPrefab stays empty on purpose: NetworkSetup spawns players at
        // spawn points itself and registers both prefabs at runtime.
        networkSetup.playerPrefab = savedPrefab;
        networkSetup.blockPrefab = savedBlock;

        arenaManager.blockPrefab = savedBlock;
        arenaManager.deathZone = deathZone.transform;
        gameManager.arenaManager = arenaManager;
        gameManager.networkSetup = networkSetup;

        // ====== SHOVEL TYPE SCRIPTABLE OBJECTS ======
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder("Assets/Resources/ShovelTypes"))
            AssetDatabase.CreateFolder("Assets/Resources", "ShovelTypes");

        // Values stay inside ShovelType's [Range] limits. Jump is an impulse, so heavier shovels jump lower.
        CreateShovelType("FlatSpade", "The Classic", "Balanced and reliable", ShovelModelGenerator.ShovelShape.FlatSpade,
            new Color(0.2f, 0.6f, 1f), new Color(0.3f, 0.2f, 0.1f),
            7f, 5.5f, 1f, 0.2f, 1, 3f, 0.3f, 0.5f);

        CreateShovelType("RoundScoop", "Scoopy", "Digs wide but slow", ShovelModelGenerator.ShovelShape.RoundScoop,
            new Color(1f, 0.4f, 0.2f), new Color(0.4f, 0.25f, 0.1f),
            6f, 6f, 1.2f, 0.3f, 2, 2.5f, 0.4f, 0.5f);

        CreateShovelType("PointyTrowel", "Stabby", "Fast and precise", ShovelModelGenerator.ShovelShape.PointyTrowel,
            new Color(0.8f, 0.2f, 0.3f), new Color(0.15f, 0.15f, 0.15f),
            8.5f, 5f, 0.8f, 0.1f, 1, 4f, 0.2f, 0f);

        CreateShovelType("SnowPlow", "Chunky", "Heavy hitter, big area", ShovelModelGenerator.ShovelShape.SnowPlow,
            new Color(0.9f, 0.8f, 0.1f), new Color(0.5f, 0.35f, 0.2f),
            5f, 7f, 1.6f, 0.4f, 3, 2f, 0.5f, 0.5f);

        CreateShovelType("Spork", "Sporky", "Chaotic energy, unpredictable", ShovelModelGenerator.ShovelShape.Spork,
            new Color(0.6f, 0.2f, 0.8f), new Color(0.3f, 0.3f, 0.3f),
            7.5f, 5.5f, 0.9f, 0.15f, 1, 3.5f, 0.6f, 1.2f);

        // ====== BOSS TYPES (lobby slot arrows) ======
        // Created only if missing, so tuning done in the inspector survives a re-run.
        // Stats are BossType.Defaults (Gorilla, Cheetah); edit the assets to tune.
        if (!AssetDatabase.IsValidFolder("Assets/Resources/BossTypes"))
            AssetDatabase.CreateFolder("Assets/Resources", "BossTypes");
        foreach (BossType.Body body in System.Enum.GetValues(typeof(BossType.Body)))
        {
            string bossPath = $"Assets/Resources/BossTypes/{body}.asset";
            if (AssetDatabase.LoadAssetAtPath<BossType>(bossPath) == null)
                AssetDatabase.CreateAsset(BossType.Defaults(body), bossPath);
        }
        if (BossModelSetup.PackImported) BossModelSetup.SetupBossModels(); // the Hugo gorilla

        // ====== UI CANVAS ======
        var canvasGO = new GameObject("UICanvas");
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        canvasGO.AddComponent<GraphicRaycaster>();
        var lobbyUI = canvasGO.AddComponent<LobbyUI>();
        lobbyUI.networkSetup = networkSetup;

        var overlay = new Color(0f, 0f, 0f, 0.7f);
        var center = new Vector2(0.5f, 0.5f);

        // Connection
        var connection = CreatePanel(canvasGO.transform, "ConnectionPanel", overlay);
        CreateText(connection.transform, "Title", "FRIENDSLOP SPLEEF", 64, center, new Vector2(0, 220));
        lobbyUI.addressInput = CreateInput(connection.transform, "AddressInput", "127.0.0.1", new Vector2(0, 100));
        lobbyUI.portInput = CreateInput(connection.transform, "PortInput", "7777", new Vector2(0, 40));
        lobbyUI.hostButton = CreateButton(connection.transform, "HostButton", "Host Game", new Vector2(0, -40));
        lobbyUI.joinButton = CreateButton(connection.transform, "JoinButton", "Join Game", new Vector2(0, -100));
        lobbyUI.connectionPanel = connection;

        // Lobby
        var lobby = CreatePanel(canvasGO.transform, "LobbyPanel", overlay);
        CreateText(lobby.transform, "Title", "LOBBY", 56, center, new Vector2(0, 180));
        lobbyUI.playerCountText = CreateText(lobby.transform, "PlayerCount", "Players: 1", 36, center, new Vector2(0, 80));
        lobbyUI.startGameButton = CreateButton(lobby.transform, "StartGameButton", "Start Game", new Vector2(0, -40));
        lobbyUI.lobbyPanel = lobby;

        // HUD: transparent so the arena stays visible
        var hud = CreatePanel(canvasGO.transform, "HUDPanel", Color.clear);
        lobbyUI.roundText = CreateText(hud.transform, "RoundText", "Round 1", 36, new Vector2(0f, 1f), new Vector2(160, -50));
        lobbyUI.scoreText = CreateText(hud.transform, "ScoreText", "Score: 0", 36, new Vector2(1f, 1f), new Vector2(-160, -50));
        lobbyUI.countdownText = CreateText(hud.transform, "CountdownText", "3", 140, center, new Vector2(0, 120));
        lobbyUI.eliminatedText = CreateText(hud.transform, "EliminatedText", "YOU FELL!", 90, center, Vector2.zero);
        lobbyUI.eliminatedText.color = new Color(1f, 0.35f, 0.3f);
        lobbyUI.eliminatedText.gameObject.SetActive(false);
        lobbyUI.hudPanel = hud;

        // Game over
        var gameOver = CreatePanel(canvasGO.transform, "GameOverPanel", overlay);
        lobbyUI.winnerText = CreateText(gameOver.transform, "WinnerText", "GAME OVER", 64, center, new Vector2(0, 120));
        lobbyUI.playAgainButton = CreateButton(gameOver.transform, "PlayAgainButton", "Play Again", new Vector2(0, -40));
        lobbyUI.gameOverPanel = gameOver;

        // The between-rounds shop (ShopUI) and coin HUD (CoinHud) create themselves at runtime;
        // UpgradeSystem above holds the coins, offers and upgrades.

        // ====== EVENT SYSTEM ======
        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<UnityEngine.EventSystems.EventSystem>();
        eventSystem.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();

        // ====== SAVE SCENE + BUILD SETTINGS ======
        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
            AssetDatabase.CreateFolder("Assets", "Scenes");

        EditorSceneManager.SaveScene(scene, ScenePath);

        // NGO only syncs in-scene NetworkObjects for scenes that are in Build Settings.
        // The main menu stays first (index 0) so the built game opens on it.
        MainMenuSetup.ApplyBuildSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("=== FRIENDSLOP SPLEEF SCENE SETUP COMPLETE ===");
        Debug.Log("Player prefab saved to: " + prefabPath);
        Debug.Log("Block prefab saved to: " + blockPath);
        Debug.Log("5 Shovel types created in Resources/ShovelTypes/");
        Debug.Log("Scene saved to: " + ScenePath + " (added to Build Settings)");
        Debug.Log("NEXT: Press Play, click Host, then Start Game.");

        EditorUtility.DisplayDialog("Friendslop Spleef",
            "Scene setup complete!\n\n" +
            "Created:\n" +
            "- Player + breakable block prefabs\n" +
            "- 5 shovel character types\n" +
            "- NetworkManager, GameManager, ArenaManager, UpgradeSystem\n" +
            "- Lobby / HUD / Game Over UI, fully wired\n" +
            "- Camera with SpleefCamera\n\n" +
            "Press Play, click Host, then Start Game!", "Let's Go!");
    }

    static void CreateShovelType(string fileName, string displayName, string desc,
        ShovelModelGenerator.ShovelShape shape, Color primary, Color handle,
        float speed, float jump, float mass, float digCooldown, int digRadius, float digRange,
        float wobble, float bounce)
    {
        var st = ScriptableObject.CreateInstance<ShovelType>();
        st.shovelName = displayName;
        st.description = desc;
        st.shape = shape;
        st.primaryColor = primary;
        st.handleColor = handle;
        st.moveSpeed = speed;
        st.jumpForce = jump;
        st.mass = mass;
        st.digCooldown = digCooldown;
        st.digRadius = digRadius;
        st.digRange = digRange;
        st.wobbleFactor = wobble;
        st.bounceOnLand = bounce;

        AssetDatabase.CreateAsset(st, "Assets/Resources/ShovelTypes/" + fileName + ".asset");
    }

    static GameObject CreatePanel(Transform parent, string name, Color background)
    {
        var panel = new GameObject(name);
        panel.transform.SetParent(parent, false);
        var rect = panel.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;

        var image = panel.AddComponent<Image>();
        image.color = background;
        image.raycastTarget = background.a > 0f;
        return panel;
    }

    static TextMeshProUGUI CreateText(Transform parent, string name, string content, float size, Vector2 anchor, Vector2 pos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rect = go.AddComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(800, size * 1.4f);

        var text = go.AddComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    static Button CreateButton(Transform parent, string name, string label, Vector2 pos)
    {
        var btnGO = new GameObject(name);
        btnGO.transform.SetParent(parent, false);
        var rect = btnGO.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(300, 50);

        var image = btnGO.AddComponent<Image>();
        image.color = new Color(0.2f, 0.7f, 0.3f);

        var button = btnGO.AddComponent<Button>();

        var tmp = CreateText(btnGO.transform, "Text", label, 24, new Vector2(0.5f, 0.5f), Vector2.zero);
        var textRect = tmp.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.sizeDelta = Vector2.zero;
        return button;
    }

    static TMP_InputField CreateInput(Transform parent, string name, string placeholder, Vector2 pos)
    {
        var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        go.name = name;
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(300, 44);

        var input = go.GetComponent<TMP_InputField>();
        if (input.placeholder is TMP_Text ph)
            ph.text = placeholder;
        return input;
    }

    static void AddTag(string tag)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tagsProp = tagManager.FindProperty("tags");

        for (int i = 0; i < tagsProp.arraySize; i++)
        {
            if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag)
                return;
        }

        tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
        tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tag;
        tagManager.ApplyModifiedProperties();
    }
}
