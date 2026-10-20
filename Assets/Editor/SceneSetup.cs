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
    [MenuItem("Friendslop/Setup Full Scene")]
    public static void SetupScene()
    {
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
            mainCam.gameObject.AddComponent<SpleefCamera>();
        }

        // ====== NETWORK MANAGER ======
        var networkManagerGO = new GameObject("NetworkManager");
        var networkManager = networkManagerGO.AddComponent<NetworkManager>();
        var transport = networkManagerGO.AddComponent<UnityTransport>();
        networkManager.NetworkConfig = new NetworkConfig();
        networkManager.NetworkConfig.NetworkTransport = transport;
        var networkSetup = networkManagerGO.AddComponent<NetworkSetup>();

        // ====== GAME MANAGER ======
        var gameManagerGO = new GameObject("GameManager");
        gameManagerGO.AddComponent<GameManager>();

        // ====== ARENA MANAGER ======
        var arenaGO = new GameObject("ArenaManager");
        var arenaManager = arenaGO.AddComponent<ArenaManager>();

        // ====== UPGRADE SYSTEM ======
        var upgradeGO = new GameObject("UpgradeSystem");
        upgradeGO.AddComponent<UpgradeSystem>();

        // ====== DEATH ZONE (backup, ArenaManager also creates one) ======
        var deathZone = GameObject.CreatePrimitive(PrimitiveType.Cube);
        deathZone.name = "DeathZone";
        deathZone.tag = "DeathZone";
        deathZone.transform.position = new Vector3(0, -10, 0);
        deathZone.transform.localScale = new Vector3(100, 1, 100);
        var dzCollider = deathZone.GetComponent<Collider>();
        dzCollider.isTrigger = true;
        var dzRenderer = deathZone.GetComponent<MeshRenderer>();
        dzRenderer.enabled = false;

        // ====== PLAYER PREFAB ======
        var playerPrefab = new GameObject("PlayerPrefab");
        var rb = playerPrefab.AddComponent<Rigidbody>();
        rb.mass = 5f;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        
        var capsule = playerPrefab.AddComponent<CapsuleCollider>();
        capsule.height = 2f;
        capsule.radius = 0.5f;
        capsule.center = new Vector3(0, 1, 0);

        var netObj = playerPrefab.AddComponent<NetworkObject>();
        playerPrefab.AddComponent<ShovelController>();
        playerPrefab.AddComponent<ShovelModelGenerator>();

        // Save player prefab
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
            AssetDatabase.CreateFolder("Assets", "Prefabs");
        
        string prefabPath = "Assets/Prefabs/PlayerPrefab.prefab";
        var savedPrefab = PrefabUtility.SaveAsPrefabAsset(playerPrefab, prefabPath);
        Object.DestroyImmediate(playerPrefab);

        // Assign prefab to NetworkManager
        networkManager.NetworkConfig.PlayerPrefab = savedPrefab;

        // Assign prefab to NetworkSetup
        networkSetup.playerPrefab = savedPrefab;

        // ====== BREAKABLE BLOCK PREFAB ======
        var blockPrefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blockPrefab.name = "BreakableBlock";
        blockPrefab.AddComponent<NetworkObject>();
        blockPrefab.AddComponent<BreakableBlock>();
        blockPrefab.AddComponent<BlockMining>();

        string blockPath = "Assets/Prefabs/BreakableBlock.prefab";
        var savedBlock = PrefabUtility.SaveAsPrefabAsset(blockPrefab, blockPath);
        Object.DestroyImmediate(blockPrefab);

        // ====== SHOVEL TYPE SCRIPTABLE OBJECTS ======
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder("Assets/Resources/ShovelTypes"))
            AssetDatabase.CreateFolder("Assets/Resources", "ShovelTypes");

        CreateShovelType("FlatSpade", "The Classic", "Balanced and reliable",
            new Color(0.2f, 0.6f, 1f), new Color(0.8f, 0.8f, 0.8f), new Color(0.3f, 0.2f, 0.1f),
            7f, 12f, 5f, 0.8f, 1.5f, 3f, 0.3f, true);

        CreateShovelType("RoundScoop", "Scoopy", "Digs wide but slow",
            new Color(1f, 0.4f, 0.2f), new Color(0.9f, 0.9f, 0.7f), new Color(0.4f, 0.25f, 0.1f),
            6f, 11f, 6f, 1.1f, 2f, 2.5f, 0.4f, true);

        CreateShovelType("PointyTrowel", "Stabby", "Fast and precise",
            new Color(0.8f, 0.2f, 0.3f), new Color(0.7f, 0.7f, 0.7f), new Color(0.15f, 0.15f, 0.15f),
            8.5f, 13f, 4f, 0.5f, 1f, 4f, 0.2f, false);

        CreateShovelType("SnowPlow", "Chunky", "Heavy hitter, big area",
            new Color(0.9f, 0.8f, 0.1f), new Color(0.6f, 0.6f, 0.7f), new Color(0.5f, 0.35f, 0.2f),
            5f, 10f, 8f, 1.3f, 2.5f, 2f, 0.5f, true);

        CreateShovelType("Spork", "Sporky", "Chaotic energy, unpredictable",
            new Color(0.6f, 0.2f, 0.8f), new Color(0.9f, 0.5f, 0.9f), new Color(0.3f, 0.3f, 0.3f),
            7.5f, 14f, 4.5f, 0.6f, 1.5f, 3.5f, 0.6f, true);

        // ====== UI CANVAS ======
        var canvasGO = new GameObject("UICanvas");
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();
        var lobbyUI = canvasGO.AddComponent<LobbyUI>();

        // Create UI panels
        CreateUIPanel(canvasGO.transform, "ConnectionPanel", lobbyUI);
        CreateUIPanel(canvasGO.transform, "LobbyPanel", lobbyUI);
        CreateUIPanel(canvasGO.transform, "HUDPanel", lobbyUI);
        CreateUIPanel(canvasGO.transform, "GameOverPanel", lobbyUI);

        // ====== UPGRADE SELECT UI ======
        var upgradeCanvas = new GameObject("UpgradeCanvas");
        var uCanvas = upgradeCanvas.AddComponent<Canvas>();
        uCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        uCanvas.sortingOrder = 10;
        upgradeCanvas.AddComponent<CanvasScaler>();
        upgradeCanvas.AddComponent<GraphicRaycaster>();
        upgradeCanvas.AddComponent<UpgradeSelectUI>();

        // ====== EVENT SYSTEM ======
        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<UnityEngine.EventSystems.EventSystem>();
        eventSystem.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();

        // ====== TAGS ======
        AddTag("DeathZone");

        // ====== SAVE SCENE ======
        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
            AssetDatabase.CreateFolder("Assets", "Scenes");
        
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/SpleefArena.unity");
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("=== FRIENDSLOP SPLEEF SCENE SETUP COMPLETE ===");
        Debug.Log("Player prefab saved to: " + prefabPath);
        Debug.Log("Block prefab saved to: " + blockPath);
        Debug.Log("5 Shovel types created in Resources/ShovelTypes/");
        Debug.Log("Scene saved to: Assets/Scenes/SpleefArena.unity");
        Debug.Log("");
        Debug.Log("NEXT: Press Play to test! Click Host to start a game.");
        
        EditorUtility.DisplayDialog("Friendslop Spleef", 
            "Scene setup complete!\n\n" +
            "Created:\n" +
            "- Player prefab with NetworkObject\n" +
            "- Breakable block prefab\n" +
            "- 5 shovel character types\n" +
            "- NetworkManager\n" +
            "- GameManager + ArenaManager\n" +
            "- UI Canvas with all panels\n" +
            "- Camera with SpleefCamera\n\n" +
            "Press Play, then click Host to test!", "Let's Go!");
    }

    static void CreateShovelType(string fileName, string displayName, string desc,
        Color primary, Color secondary, Color handle,
        float speed, float jump, float mass, float digCooldown, float digRadius, float digRange,
        float wobble, bool bounce)
    {
        var st = ScriptableObject.CreateInstance<ShovelType>();
        st.shovelName = displayName;
        st.description = desc;
        st.primaryColor = primary;
        st.secondaryColor = secondary;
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

    static void CreateUIPanel(Transform parent, string name, LobbyUI lobbyUI)
    {
        var panel = new GameObject(name);
        panel.transform.SetParent(parent, false);
        var rect = panel.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = Vector2.zero;

        var image = panel.AddComponent<Image>();
        image.color = new Color(0, 0, 0, 0.7f);

        // Create a label
        var label = new GameObject("Label");
        label.transform.SetParent(panel.transform, false);
        var textRect = label.AddComponent<RectTransform>();
        textRect.anchorMin = new Vector2(0.5f, 0.7f);
        textRect.anchorMax = new Vector2(0.5f, 0.7f);
        textRect.sizeDelta = new Vector2(400, 60);
        var text = label.AddComponent<TextMeshProUGUI>();
        text.text = name.Replace("Panel", "");
        text.fontSize = 36;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;

        // Create buttons based on panel type
        if (name == "ConnectionPanel")
        {
            CreateButton(panel.transform, "HostButton", "Host Game", new Vector2(0, -20));
            CreateButton(panel.transform, "JoinButton", "Join Game", new Vector2(0, -80));
            CreateButton(panel.transform, "ServerButton", "Dedicated Server", new Vector2(0, -140));
        }
        else if (name == "GameOverPanel")
        {
            CreateButton(panel.transform, "NextRoundButton", "Next Round", new Vector2(0, -20));
            CreateButton(panel.transform, "BackToLobbyButton", "Back to Lobby", new Vector2(0, -80));
        }

        // Assign to LobbyUI fields via SerializedObject
        var so = new SerializedObject(lobbyUI);
        string fieldName = char.ToLower(name[0]) + name.Substring(1);
        var prop = so.FindProperty(fieldName);
        if (prop != null)
        {
            prop.objectReferenceValue = panel;
            so.ApplyModifiedProperties();
        }
    }

    static void CreateButton(Transform parent, string name, string label, Vector2 pos)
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

        var textGO = new GameObject("Text");
        textGO.transform.SetParent(btnGO.transform, false);
        var textRect = textGO.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.sizeDelta = Vector2.zero;
        var tmp = textGO.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 24;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
    }

    static void AddTag(string tag)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var tagsProp = tagManager.FindProperty("tags");
        
        bool found = false;
        for (int i = 0; i < tagsProp.arraySize; i++)
        {
            if (tagsProp.GetArrayElementAtIndex(i).stringValue == tag)
            {
                found = true;
                break;
            }
        }
        
        if (!found)
        {
            tagsProp.InsertArrayElementAtIndex(tagsProp.arraySize);
            tagsProp.GetArrayElementAtIndex(tagsProp.arraySize - 1).stringValue = tag;
            tagManager.ApplyModifiedProperties();
        }
    }
}
