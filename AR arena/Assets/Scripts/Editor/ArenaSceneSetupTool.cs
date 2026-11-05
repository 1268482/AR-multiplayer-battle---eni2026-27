using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEditor;
using TMPro;
using ARArena.Combat;
using ARArena.UI;
using ARArena.Networking;

namespace ARArena.Editor
{
    /// <summary>
    /// Editor utility that automatically creates and wires up a complete 3D Creature Battle Arena,
    /// including creatures, health bars, floating combat text, and interactive Attack Buttons (Melee & Ranged).
    /// </summary>
    public static class ArenaSceneSetupTool
    {
        private const string k_SettingsFolder = "Assets/Settings";
        private const string k_BiteAttackPath = "Assets/Settings/Attack_Bite.asset";
        private const string k_FireballAttackPath = "Assets/Settings/Attack_Fireball.asset";

        [MenuItem("Tools/AR Arena/Create Fresh Networked Scene", false, 1)]
        public static void CreateFreshNetworkedScene()
        {
            // Create a new empty scene
            var newScene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);

            // Call existing setup methods
            SetupBattleArenaDemoScene();
            SetupPhotonFusion2Networking();

            // Save the scene
            string scenePath = "Assets/Scenes/NetworkedBattleArena.unity";
            if (!Directory.Exists("Assets/Scenes"))
            {
                Directory.CreateDirectory("Assets/Scenes");
            }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(newScene, scenePath);

            // Delete SampleScene if it exists
            string sampleScenePath = "Assets/Scenes/SampleScene.unity";
            if (File.Exists(sampleScenePath))
            {
                AssetDatabase.DeleteAsset(sampleScenePath);
            }

            Debug.Log($"<color=#00ff88><b>[AR Arena]</b> Fresh Networked Scene created and saved to {scenePath}</color>");
        }

        [MenuItem("Tools/AR Arena/Setup Battle Arena Demo Scene", false, 10)]
        public static void SetupBattleArenaDemoScene()
        {
            // 1. Ensure sample AttackData assets exist
            EnsureAttackDataAssets();

            AttackData biteAttack = AssetDatabase.LoadAssetAtPath<AttackData>(k_BiteAttackPath);
            AttackData fireballAttack = AssetDatabase.LoadAssetAtPath<AttackData>(k_FireballAttackPath);

            // 2. Clear previous demo objects if they exist to avoid duplicate clutter
            GameObject existingArena = GameObject.Find("=== BATTLE ARENA DEMO ===");
            if (existingArena != null)
            {
                Undo.DestroyObjectImmediate(existingArena);
            }

            GameObject root = new GameObject("=== BATTLE ARENA DEMO ===");
            Undo.RegisterCreatedObjectUndo(root, "Create Battle Arena Demo");

            // 3. Create Arena Environment
            CreateArenaEnvironment(root.transform);

            // 4. Setup Camera & Lighting
            SetupCameraAndLighting(root.transform);

            // 5. Create Player Creature (grounded at -1.8m) with BOTH Primary (Bite) and Secondary (Fireball) attacks
            GameObject player = CreateCreature("Player_Creature", new Vector3(0, 0.12f, -1.8f), true, 
                new Color(0.2f, 0.65f, 1f), biteAttack, fireballAttack, root.transform);

            // 6. Create Enemy Target Dummy Creature (grounded at 1.8m, facing player, distance = 3.6m)
            GameObject enemy = CreateCreature("Enemy_Dummy", new Vector3(0, 0.12f, 1.8f), false, 
                new Color(0.95f, 0.28f, 0.28f), null, null, root.transform);
            enemy.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            // 7. Add Billboard overhead health bar to enemy
            CreateWorldOverheadHealthBar(enemy);

            // 8. Create Event System
            EnsureEventSystem(root.transform);

            // 9. Create UI Canvas & Dual Attack Buttons HUD
            CreateBattleCanvas(root.transform, player.GetComponent<CreatureCombatController>(), enemy.GetComponent<CreatureStats>());

            // Mark scene dirty
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

            Selection.activeGameObject = player;
            Debug.Log("<color=#00ff88><b>[AR Arena]</b> Battle Arena Demo Scene setup complete! Press PLAY in the Unity Editor to test attacks!</color>");
        }

        [MenuItem("Tools/AR Arena/Setup Photon Fusion 2 Networking", false, 10)]
        public static void SetupPhotonFusion2Networking()
        {
            GameObject existingManager = GameObject.Find("=== PHOTON FUSION NETWORK MANAGER ===");
            if (existingManager != null)
            {
                Undo.DestroyObjectImmediate(existingManager);
            }

            GameObject netGo = new GameObject("=== PHOTON FUSION NETWORK MANAGER ===");
            Undo.RegisterCreatedObjectUndo(netGo, "Setup Photon Fusion 2 Networking");

            var runnerHandler = netGo.AddComponent<ARArena.Networking.NetworkRunnerHandler>();
            var hudAdapter = netGo.AddComponent<ARArena.Networking.NetworkHUDAdapter>();

            // NetworkBattleManager is a NetworkBehaviour and must reside on a separate GameObject from NetworkRunner
            GameObject battleManagerGo = new GameObject("NetworkBattleManager");
            battleManagerGo.transform.SetParent(netGo.transform);
            battleManagerGo.AddComponent<Fusion.NetworkObject>();
            var battleManager = battleManagerGo.AddComponent<ARArena.Networking.NetworkBattleManager>();

            // Attach NetworkCreatureBridge to existing creatures
            CreatureStats[] creatures = Object.FindObjectsByType<CreatureStats>();
            foreach (var creature in creatures)
            {
                if (creature.GetComponent<Fusion.NetworkObject>() == null)
                {
                    creature.gameObject.AddComponent<Fusion.NetworkObject>();
                }
                if (creature.GetComponent<ARArena.Networking.NetworkCreatureBridge>() == null)
                {
                    creature.gameObject.AddComponent<ARArena.Networking.NetworkCreatureBridge>();
                }
            }

            // Ensure Canvas has the complete Lobby UI wired to hudAdapter
            Canvas canvas = Object.FindAnyObjectByType<Canvas>();
            if (canvas != null)
            {
                SetupNetworkLobbyUI(canvas.gameObject, hudAdapter, runnerHandler);
            }

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

            Selection.activeGameObject = netGo;
            Debug.Log("<color=#00ff88><b>[AR Arena]</b> Photon Fusion 2 Networking & Lobby UI setup complete!</color>");
        }

        [MenuItem("Tools/AR Arena/Setup Network Lobby UI", false, 11)]
        public static void SetupNetworkLobbyUIMenu()
        {
            Canvas canvas = Object.FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                GameObject canvasGo = new GameObject("BattleArena_Canvas");
                Undo.RegisterCreatedObjectUndo(canvasGo, "Create Battle Canvas");
                canvas = canvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 0.5f;

                canvasGo.AddComponent<GraphicRaycaster>();
                canvasGo.AddComponent<ArenaHUDController>();

                EnsureEventSystem(null);
                Debug.Log("[AR Arena] Auto-created BattleArena_Canvas and EventSystem.");
            }

            var hudAdapter = Object.FindAnyObjectByType<NetworkHUDAdapter>();
            var runnerHandler = Object.FindAnyObjectByType<NetworkRunnerHandler>();

            if (hudAdapter == null || runnerHandler == null)
            {
                SetupPhotonFusion2Networking();
                hudAdapter = Object.FindAnyObjectByType<NetworkHUDAdapter>();
                runnerHandler = Object.FindAnyObjectByType<NetworkRunnerHandler>();
            }
            else
            {
                SetupNetworkLobbyUI(canvas.gameObject, hudAdapter, runnerHandler);
            }

            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());
            Debug.Log("<color=#00ff88><b>[AR Arena]</b> Network Lobby UI generated and wired successfully!</color>");
        }

        [MenuItem("Tools/AR Arena/Create Attack Button UI (In Current Canvas)", false, 11)]
        public static void CreateAttackButtonInCanvas()
        {
            Canvas canvas = Object.FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                GameObject canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                Undo.RegisterCreatedObjectUndo(canvasGo, "Create Canvas");
            }

            GameObject attackBtnGo = CreateAttackButtonGameObject(canvas.transform, 0, "BITE", new Vector2(-65f, 65f), new Vector2(135f, 135f));
            Selection.activeGameObject = attackBtnGo;
            Undo.RegisterCreatedObjectUndo(attackBtnGo, "Create Attack Button UI");
            Debug.Log("[AR Arena] Created Attack Button UI in Canvas. Assign your CreatureCombatController reference in the Inspector.");
        }

        [MenuItem("Tools/AR Arena/Fix Arena Physics (In Current Scene)", false, 12)]
        public static void FixArenaPhysicsInCurrentScene()
        {
            EnsureAttackDataAssets();
            AttackData biteAttack = AssetDatabase.LoadAssetAtPath<AttackData>(k_BiteAttackPath);
            AttackData fireballAttack = AssetDatabase.LoadAssetAtPath<AttackData>(k_FireballAttackPath);

            // 1. Fix Arena Floor
            GameObject floor = GameObject.Find("Arena_Floor");
            if (floor != null)
            {
                Collider[] cols = floor.GetComponents<Collider>();
                foreach (var c in cols)
                {
                    if (!(c is MeshCollider))
                    {
                        Undo.DestroyObjectImmediate(c);
                    }
                }
                if (floor.GetComponent<MeshCollider>() == null)
                {
                    MeshCollider mc = Undo.AddComponent<MeshCollider>(floor);
                    MeshFilter mf = floor.GetComponent<MeshFilter>();
                    if (mf != null) mc.sharedMesh = mf.sharedMesh;
                }
                Debug.Log("<color=#00ff88>[AR Arena] Fixed Arena_Floor: replaced non-uniform CapsuleCollider with flat MeshCollider.</color>");
            }

            // 2. Fix Creatures and Bring Them Within Strike Distance
            CreatureStats[] allCreatures = Object.FindObjectsByType<CreatureStats>();
            foreach (var creature in allCreatures)
            {
                Rigidbody rb = creature.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.linearDamping = 3f;
                    rb.angularDamping = 5f;
                    rb.constraints = RigidbodyConstraints.FreezeRotation;
                    rb.interpolation = RigidbodyInterpolation.Interpolate;
                }

                // Move Player to -1.8 and Enemy to +1.8 (distance = 3.6m within melee & ranged reach)
                if (creature.IsPlayer)
                {
                    creature.transform.position = new Vector3(0, 0.12f, -1.8f);
                    creature.transform.rotation = Quaternion.identity;

                    // Ensure secondary attack is bound
                    CreatureCombatController combat = creature.GetComponent<CreatureCombatController>();
                    if (combat != null)
                    {
                        if (combat.PrimaryAttack == null) combat.SetPrimaryAttack(biteAttack);
                        if (combat.SecondaryAttack == null) combat.SetSecondaryAttack(fireballAttack);
                    }
                }
                else
                {
                    creature.transform.position = new Vector3(0, 0.12f, 1.8f);
                    creature.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                }
            }

            // 3. Fix EventSystem
            EventSystem es = Object.FindAnyObjectByType<EventSystem>();
            if (es != null)
            {
                EnsureInputModuleOnEventSystem(es.gameObject);
            }

            // 4. Ensure Canvas has both Attack Buttons
            Canvas canvas = Object.FindAnyObjectByType<Canvas>();
            if (canvas != null)
            {
                CreatureCombatController playerCombat = null;
                foreach (var c in allCreatures)
                {
                    if (c.IsPlayer) playerCombat = c.GetComponent<CreatureCombatController>();
                }

                AttackButtonUI[] existingButtons = canvas.GetComponentsInChildren<AttackButtonUI>(true);
                if (existingButtons.Length == 1 && playerCombat != null)
                {
                    // Add secondary fireball button
                    GameObject secBtn = CreateAttackButtonGameObject(canvas.transform, 1, "FIREBALL", new Vector2(-215f, 65f), new Vector2(110f, 110f));
                    AttackButtonUI secUI = secBtn.GetComponent<AttackButtonUI>();
                    secUI.BindCreature(playerCombat, 1);

                    ArenaHUDController hud = canvas.GetComponent<ArenaHUDController>();
                    if (hud != null)
                    {
                        SerializedObject soHud = new SerializedObject(hud);
                        soHud.FindProperty("m_SecondaryAttackButton").objectReferenceValue = secUI;
                        soHud.ApplyModifiedProperties();
                    }
                }
            }

            Debug.Log($"<color=#00ff88>[AR Arena] Successfully fixed physics, grounded creatures within 3.6m range, and verified attack buttons.</color>");
        }

        private static void EnsureAttackDataAssets()
        {
            if (!Directory.Exists(k_SettingsFolder))
            {
                Directory.CreateDirectory(k_SettingsFolder);
            }

            if (!File.Exists(k_BiteAttackPath))
            {
                AttackData bite = ScriptableObject.CreateInstance<AttackData>();
                SerializedObject so = new SerializedObject(bite);
                so.FindProperty("m_AttackName").stringValue = "Bite & Claw";
                so.FindProperty("m_Description").stringValue = "A swift physical melee strike that strikes opponents in front.";
                so.FindProperty("m_AttackType").enumValueIndex = (int)AttackType.Melee;
                so.FindProperty("m_BaseDamage").floatValue = 25f;
                so.FindProperty("m_CriticalChance").floatValue = 0.2f;
                so.FindProperty("m_CriticalMultiplier").floatValue = 1.8f;
                so.FindProperty("m_CooldownTime").floatValue = 1.2f;
                so.FindProperty("m_StaminaCost").floatValue = 15f;
                so.FindProperty("m_Range").floatValue = 5.0f;
                so.FindProperty("m_WindupDelay").floatValue = 0.12f;
                so.FindProperty("m_AllowCharging").boolValue = true;
                so.FindProperty("m_MaxChargeTime").floatValue = 1.2f;
                so.FindProperty("m_MaxChargeDamageMultiplier").floatValue = 2.2f;
                so.ApplyModifiedPropertiesWithoutUndo();

                AssetDatabase.CreateAsset(bite, k_BiteAttackPath);
            }

            if (!File.Exists(k_FireballAttackPath))
            {
                AttackData fireball = ScriptableObject.CreateInstance<AttackData>();
                SerializedObject so = new SerializedObject(fireball);
                so.FindProperty("m_AttackName").stringValue = "Flame Burst";
                so.FindProperty("m_Description").stringValue = "Hurls a homing fireball projectile towards the enemy across the arena.";
                so.FindProperty("m_AttackType").enumValueIndex = (int)AttackType.RangedProjectile;
                so.FindProperty("m_BaseDamage").floatValue = 35f;
                so.FindProperty("m_CriticalChance").floatValue = 0.25f;
                so.FindProperty("m_CriticalMultiplier").floatValue = 2.0f;
                so.FindProperty("m_CooldownTime").floatValue = 2.2f;
                so.FindProperty("m_StaminaCost").floatValue = 25f;
                so.FindProperty("m_Range").floatValue = 22.0f;
                so.FindProperty("m_WindupDelay").floatValue = 0.15f;
                so.FindProperty("m_AllowCharging").boolValue = true;
                so.FindProperty("m_MaxChargeTime").floatValue = 1.5f;
                so.FindProperty("m_MaxChargeDamageMultiplier").floatValue = 2.5f;
                so.FindProperty("m_ProjectileSpeed").floatValue = 14f;
                so.ApplyModifiedPropertiesWithoutUndo();

                AssetDatabase.CreateAsset(fireball, k_FireballAttackPath);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void CreateArenaEnvironment(Transform parent)
        {
            GameObject arenaGo = new GameObject("Arena_Platform");
            arenaGo.transform.SetParent(parent, false);

            // Circular arena ground (Cylinder)
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "Arena_Floor";
            floor.transform.SetParent(arenaGo.transform, false);
            floor.transform.localPosition = new Vector3(0, -0.1f, 0f);
            floor.transform.localScale = new Vector3(22f, 0.2f, 22f);

            // Replace primitive CapsuleCollider with MeshCollider
            Collider defaultFloorCol = floor.GetComponent<Collider>();
            if (defaultFloorCol != null)
            {
                Object.DestroyImmediate(defaultFloorCol);
            }
            MeshCollider floorMeshCol = floor.AddComponent<MeshCollider>();
            MeshFilter floorMf = floor.GetComponent<MeshFilter>();
            if (floorMf != null) floorMeshCol.sharedMesh = floorMf.sharedMesh;

            Renderer floorRend = floor.GetComponent<Renderer>();
            floorRend.sharedMaterial = GetOrCreateMaterial("Mat_ArenaFloor", new Color(0.18f, 0.2f, 0.24f));

            // Inner Ring Accent
            GameObject innerRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            innerRing.name = "Arena_InnerRing";
            innerRing.transform.SetParent(arenaGo.transform, false);
            innerRing.transform.localPosition = new Vector3(0, 0.01f, 0f);
            innerRing.transform.localScale = new Vector3(14f, 0.05f, 14f);
            Object.DestroyImmediate(innerRing.GetComponent<Collider>());
            Renderer ringRend = innerRing.GetComponent<Renderer>();
            ringRend.sharedMaterial = GetOrCreateMaterial("Mat_ArenaRing", new Color(0.24f, 0.28f, 0.35f));

            // Boundary Pillars
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI * 2f / 8f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * 10.5f, 1f, Mathf.Sin(angle) * 10.5f);
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = $"Pillar_{i + 1}";
                pillar.transform.SetParent(arenaGo.transform, false);
                pillar.transform.position = pos;
                pillar.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
                Object.DestroyImmediate(pillar.GetComponent<Collider>());
                pillar.AddComponent<CapsuleCollider>();
                pillar.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Mat_ArenaPillar", new Color(0.35f, 0.38f, 0.45f));
            }
        }

        private static void SetupCameraAndLighting(Transform parent)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                GameObject camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
                cam = camGo.GetComponent<Camera>();
                camGo.tag = "MainCamera";
                camGo.transform.SetParent(parent, false);
            }
            cam.transform.position = new Vector3(0, 5.5f, -6.5f);
            cam.transform.rotation = Quaternion.Euler(32f, 0f, 0f);
            cam.fieldOfView = 55f;

            // Directional Light
            Light dirLight = Object.FindAnyObjectByType<Light>();
            if (dirLight == null)
            {
                GameObject lightGo = new GameObject("Directional Light", typeof(Light));
                dirLight = lightGo.GetComponent<Light>();
                dirLight.type = LightType.Directional;
                lightGo.transform.SetParent(parent, false);
            }
            dirLight.transform.rotation = Quaternion.Euler(45f, -30f, 0f);
            dirLight.intensity = 1.2f;
            dirLight.color = new Color(1f, 0.98f, 0.92f);
        }

        private static GameObject CreateCreature(string name, Vector3 position, bool isPlayer, Color bodyColor, 
            AttackData primaryAttack, AttackData secondaryAttack, Transform parent)
        {
            GameObject creature = new GameObject(name);
            creature.transform.SetParent(parent, false);
            creature.transform.position = position;

            // Visual body representation
            GameObject modelRoot = new GameObject("VisualModel");
            modelRoot.transform.SetParent(creature.transform, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(modelRoot.transform, false);
            body.transform.localPosition = new Vector3(0, 0.8f, 0);
            body.transform.localScale = new Vector3(1.1f, 0.8f, 1.1f);
            Object.DestroyImmediate(body.GetComponent<Collider>());
            Material bodyMat = GetOrCreateMaterial($"Mat_{name}", bodyColor);
            body.GetComponent<Renderer>().sharedMaterial = bodyMat;

            // Head / Face
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(modelRoot.transform, false);
            head.transform.localPosition = new Vector3(0, 1.4f, 0.35f);
            head.transform.localScale = new Vector3(0.75f, 0.75f, 0.75f);
            Object.DestroyImmediate(head.GetComponent<Collider>());
            head.GetComponent<Renderer>().sharedMaterial = bodyMat;

            // Eyes (marking front facing)
            GameObject leftEye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            leftEye.name = "LeftEye";
            leftEye.transform.SetParent(head.transform, false);
            leftEye.transform.localPosition = new Vector3(-0.25f, 0.1f, 0.4f);
            leftEye.transform.localScale = Vector3.one * 0.22f;
            Object.DestroyImmediate(leftEye.GetComponent<Collider>());
            leftEye.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Mat_Eye", Color.white);

            GameObject rightEye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rightEye.name = "RightEye";
            rightEye.transform.SetParent(head.transform, false);
            rightEye.transform.localPosition = new Vector3(0.25f, 0.1f, 0.4f);
            rightEye.transform.localScale = Vector3.one * 0.22f;
            Object.DestroyImmediate(rightEye.GetComponent<Collider>());
            rightEye.GetComponent<Renderer>().sharedMaterial = GetOrCreateMaterial("Mat_Eye", Color.white);

            // Fire point in front of mouth
            GameObject firePoint = new GameObject("FirePoint");
            firePoint.transform.SetParent(creature.transform, false);
            firePoint.transform.localPosition = new Vector3(0, 1.3f, 0.9f);

            // Collider & Rigidbody
            CapsuleCollider col = creature.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.9f, 0);
            col.radius = 0.55f;
            col.height = 1.8f;

            Rigidbody rb = creature.AddComponent<Rigidbody>();
            rb.mass = 50f;
            rb.linearDamping = 3f;
            rb.angularDamping = 5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            // CreatureStats
            CreatureStats stats = creature.AddComponent<CreatureStats>();
            SerializedObject soStats = new SerializedObject(stats);
            soStats.FindProperty("m_CreatureName").stringValue = isPlayer ? "Ignis (Player)" : "Roxodon (Dummy)";
            soStats.FindProperty("m_IsPlayer").boolValue = isPlayer;
            soStats.FindProperty("m_MaxHealth").floatValue = isPlayer ? 150f : 200f;
            soStats.FindProperty("m_CurrentHealth").floatValue = isPlayer ? 150f : 200f;
            soStats.FindProperty("m_MaxStamina").floatValue = 100f;
            soStats.FindProperty("m_CurrentStamina").floatValue = 100f;
            soStats.FindProperty("m_StaminaRegenRate").floatValue = 16f;
            soStats.FindProperty("m_HeadTargetPoint").objectReferenceValue = head.transform;
            soStats.ApplyModifiedPropertiesWithoutUndo();

            // CreatureCombatController (for Player)
            if (isPlayer)
            {
                CreatureCombatController combat = creature.AddComponent<CreatureCombatController>();
                SerializedObject soCombat = new SerializedObject(combat);
                soCombat.FindProperty("m_PrimaryAttack").objectReferenceValue = primaryAttack;
                soCombat.FindProperty("m_SecondaryAttack").objectReferenceValue = secondaryAttack;
                soCombat.FindProperty("m_FirePoint").objectReferenceValue = firePoint.transform;
                soCombat.FindProperty("m_ModelRoot").objectReferenceValue = modelRoot.transform;
                soCombat.ApplyModifiedPropertiesWithoutUndo();
            }

            return creature;
        }

        private static void CreateWorldOverheadHealthBar(GameObject creature)
        {
            GameObject canvasGo = new GameObject("Overhead_HealthBar_Canvas");
            canvasGo.transform.SetParent(creature.transform, false);
            canvasGo.transform.localPosition = new Vector3(0, 2.3f, 0);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            RectTransform rect = canvasGo.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(2f, 0.4f);
            rect.localScale = Vector3.one * 0.012f;

            // Health Bar Background
            GameObject bgGo = new GameObject("BG", typeof(Image));
            bgGo.transform.SetParent(canvasGo.transform, false);
            RectTransform bgRect = bgGo.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.8f);

            // Health Fill
            GameObject fillGo = new GameObject("Fill", typeof(Image));
            fillGo.transform.SetParent(canvasGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.sizeDelta = new Vector2(-4, -4);
            Image fillImg = fillGo.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.color = new Color(0.9f, 0.2f, 0.2f);

            // HealthBar Component
            CreatureHealthBarUI healthBar = canvasGo.AddComponent<CreatureHealthBarUI>();
            SerializedObject so = new SerializedObject(healthBar);
            so.FindProperty("m_TargetCreature").objectReferenceValue = creature.GetComponent<CreatureStats>();
            so.FindProperty("m_HealthFillImage").objectReferenceValue = fillImg;
            so.FindProperty("m_IsWorldSpaceBillboard").boolValue = true;
            so.FindProperty("m_WorldOffset").vector3Value = new Vector3(0, 2.3f, 0);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureEventSystem(Transform parent)
        {
            EventSystem es = Object.FindAnyObjectByType<EventSystem>();
            if (es == null)
            {
                GameObject esGo = new GameObject("EventSystem", typeof(EventSystem));
                esGo.transform.SetParent(parent, false);
                es = esGo.GetComponent<EventSystem>();
            }

            EnsureInputModuleOnEventSystem(es.gameObject);
        }

        private static void EnsureInputModuleOnEventSystem(GameObject esGo)
        {
#if ENABLE_INPUT_SYSTEM
            var legacy = esGo.GetComponent<StandaloneInputModule>();
            if (legacy != null) Object.DestroyImmediate(legacy);

            var inputModule = esGo.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (inputModule == null)
            {
                inputModule = esGo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            }
            inputModule.AssignDefaultActions();
#else
            if (esGo.GetComponent<StandaloneInputModule>() == null)
            {
                esGo.AddComponent<StandaloneInputModule>();
            }
#endif
        }

        private static void CreateBattleCanvas(Transform parent, CreatureCombatController playerCombat, CreatureStats enemyStats)
        {
            GameObject canvasGo = new GameObject("BattleArena_Canvas");
            canvasGo.transform.SetParent(parent, false);

            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            ArenaHUDController hudController = canvasGo.AddComponent<ArenaHUDController>();

            // --- 1. Player Status Panel (Top Left) ---
            GameObject playerHud = CreatePlayerHudPanel(canvasGo.transform, playerCombat != null ? playerCombat.Stats : null);

            // --- 2. Target Enemy Status Panel (Top Right) ---
            GameObject targetHud = CreateTargetEnemyHudPanel(canvasGo.transform, enemyStats);

            // --- 3. Attack Buttons (Bottom Right) ---
            // Primary Attack: Bite & Claw (Melee, Spacebar)
            GameObject primaryBtnGo = CreateAttackButtonGameObject(canvasGo.transform, 0, "BITE", 
                new Vector2(-65f, 65f), new Vector2(135f, 135f));
            AttackButtonUI primaryBtn = primaryBtnGo.GetComponent<AttackButtonUI>();

            // Secondary Attack: Flame Burst (Ranged Fireball, F Key)
            GameObject secondaryBtnGo = CreateAttackButtonGameObject(canvasGo.transform, 1, "FIREBALL", 
                new Vector2(-215f, 65f), new Vector2(110f, 110f));
            AttackButtonUI secondaryBtn = secondaryBtnGo.GetComponent<AttackButtonUI>();

            // --- 4. Controls Instruction Overlay (Bottom Left) ---
            CreateInstructionsOverlay(canvasGo.transform);

            // Wire ArenaHUDController
            SerializedObject soHud = new SerializedObject(hudController);
            soHud.FindProperty("m_PlayerCombat").objectReferenceValue = playerCombat;
            soHud.FindProperty("m_PlayerHealthBar").objectReferenceValue = playerHud.GetComponent<CreatureHealthBarUI>();
            soHud.FindProperty("m_AttackButton").objectReferenceValue = primaryBtn;
            soHud.FindProperty("m_SecondaryAttackButton").objectReferenceValue = secondaryBtn;
            soHud.FindProperty("m_TargetPanel").objectReferenceValue = targetHud;
            soHud.FindProperty("m_TargetHealthBar").objectReferenceValue = targetHud.GetComponent<CreatureHealthBarUI>();
            soHud.FindProperty("m_TargetNameText").objectReferenceValue = targetHud.GetComponentInChildren<TMP_Text>();
            soHud.ApplyModifiedPropertiesWithoutUndo();

            if (playerCombat != null)
            {
                if (primaryBtn != null) primaryBtn.BindCreature(playerCombat, 0);
                if (secondaryBtn != null) secondaryBtn.BindCreature(playerCombat, 1);
            }
        }

        private static GameObject CreatePlayerHudPanel(Transform canvas, CreatureStats playerStats)
        {
            GameObject panel = new GameObject("Player_Status_Panel");
            panel.transform.SetParent(canvas, false);

            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(40f, -40f);
            rect.sizeDelta = new Vector2(340f, 110f);

            // Panel Background
            Image bg = panel.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.1f, 0.14f, 0.85f);

            // Creature Name
            GameObject nameGo = new GameObject("Text_CreatureName", typeof(TextMeshProUGUI));
            nameGo.transform.SetParent(panel.transform, false);
            RectTransform nameRect = nameGo.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0, 1);
            nameRect.anchorMax = new Vector2(1, 1);
            nameRect.pivot = new Vector2(0, 1);
            nameRect.anchoredPosition = new Vector2(15, -12);
            nameRect.sizeDelta = new Vector2(-30, 26);
            TextMeshProUGUI nameText = nameGo.GetComponent<TextMeshProUGUI>();
            nameText.text = "IGNIS (PLAYER CREATURE)";
            nameText.fontSize = 18;
            nameText.fontStyle = FontStyles.Bold;
            nameText.color = new Color(0.95f, 0.95f, 1f);

            // Health Bar BG
            GameObject hpBg = new GameObject("HealthBar_BG", typeof(Image));
            hpBg.transform.SetParent(panel.transform, false);
            RectTransform hpBgRect = hpBg.GetComponent<RectTransform>();
            hpBgRect.anchoredPosition = new Vector2(0, -48);
            hpBgRect.sizeDelta = new Vector2(310, 22);
            hpBg.GetComponent<Image>().color = new Color(0.2f, 0.2f, 0.2f, 0.9f);

            // Health Fill
            GameObject hpFill = new GameObject("HealthBar_Fill", typeof(Image));
            hpFill.transform.SetParent(hpBg.transform, false);
            RectTransform hpFillRect = hpFill.GetComponent<RectTransform>();
            hpFillRect.anchorMin = Vector2.zero;
            hpFillRect.anchorMax = Vector2.one;
            hpFillRect.sizeDelta = Vector2.zero;
            Image hpFillImg = hpFill.GetComponent<Image>();
            hpFillImg.type = Image.Type.Filled;
            hpFillImg.fillMethod = Image.FillMethod.Horizontal;
            hpFillImg.color = new Color(0.2f, 0.85f, 0.35f);

            // Health Number Text
            GameObject hpTextGo = new GameObject("Text_HP", typeof(TextMeshProUGUI));
            hpTextGo.transform.SetParent(hpBg.transform, false);
            RectTransform hpTextRect = hpTextGo.GetComponent<RectTransform>();
            hpTextRect.anchorMin = Vector2.zero;
            hpTextRect.anchorMax = Vector2.one;
            hpTextRect.sizeDelta = Vector2.zero;
            TextMeshProUGUI hpText = hpTextGo.GetComponent<TextMeshProUGUI>();
            hpText.alignment = TextAlignmentOptions.Center;
            hpText.fontSize = 14;
            hpText.fontStyle = FontStyles.Bold;
            hpText.text = "150 / 150";

            // Stamina Bar BG
            GameObject staBg = new GameObject("StaminaBar_BG", typeof(Image));
            staBg.transform.SetParent(panel.transform, false);
            RectTransform staBgRect = staBg.GetComponent<RectTransform>();
            staBgRect.anchoredPosition = new Vector2(0, -78);
            staBgRect.sizeDelta = new Vector2(310, 16);
            staBg.GetComponent<Image>().color = new Color(0.2f, 0.2f, 0.2f, 0.9f);

            // Stamina Fill
            GameObject staFill = new GameObject("StaminaBar_Fill", typeof(Image));
            staFill.transform.SetParent(staBg.transform, false);
            RectTransform staFillRect = staFill.GetComponent<RectTransform>();
            staFillRect.anchorMin = Vector2.zero;
            staFillRect.anchorMax = Vector2.one;
            staFillRect.sizeDelta = Vector2.zero;
            Image staFillImg = staFill.GetComponent<Image>();
            staFillImg.type = Image.Type.Filled;
            staFillImg.fillMethod = Image.FillMethod.Horizontal;
            staFillImg.color = new Color(0.1f, 0.75f, 1f);

            // Wire CreatureHealthBarUI
            CreatureHealthBarUI healthBar = panel.AddComponent<CreatureHealthBarUI>();
            SerializedObject so = new SerializedObject(healthBar);
            so.FindProperty("m_TargetCreature").objectReferenceValue = playerStats;
            so.FindProperty("m_NameText").objectReferenceValue = nameText;
            so.FindProperty("m_HealthFillImage").objectReferenceValue = hpFillImg;
            so.FindProperty("m_HealthText").objectReferenceValue = hpText;
            so.FindProperty("m_StaminaFillImage").objectReferenceValue = staFillImg;
            so.ApplyModifiedPropertiesWithoutUndo();

            return panel;
        }

        private static GameObject CreateTargetEnemyHudPanel(Transform canvas, CreatureStats enemyStats)
        {
            GameObject panel = new GameObject("Target_Enemy_Panel");
            panel.transform.SetParent(canvas, false);

            RectTransform rect = panel.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-40f, -40f);
            rect.sizeDelta = new Vector2(300f, 80f);

            // Background
            Image bg = panel.AddComponent<Image>();
            bg.color = new Color(0.15f, 0.08f, 0.08f, 0.85f);

            // Enemy Name
            GameObject nameGo = new GameObject("Text_EnemyName", typeof(TextMeshProUGUI));
            nameGo.transform.SetParent(panel.transform, false);
            RectTransform nameRect = nameGo.GetComponent<RectTransform>();
            nameRect.anchorMin = new Vector2(0, 1);
            nameRect.anchorMax = new Vector2(1, 1);
            nameRect.pivot = new Vector2(0, 1);
            nameRect.anchoredPosition = new Vector2(15, -12);
            nameRect.sizeDelta = new Vector2(-30, 24);
            TextMeshProUGUI nameText = nameGo.GetComponent<TextMeshProUGUI>();
            nameText.text = "ROXODON (TARGET)";
            nameText.fontSize = 17;
            nameText.fontStyle = FontStyles.Bold;
            nameText.color = new Color(1f, 0.4f, 0.4f);

            // Health Bar BG
            GameObject hpBg = new GameObject("HealthBar_BG", typeof(Image));
            hpBg.transform.SetParent(panel.transform, false);
            RectTransform hpBgRect = hpBg.GetComponent<RectTransform>();
            hpBgRect.anchoredPosition = new Vector2(0, -48);
            hpBgRect.sizeDelta = new Vector2(270, 20);
            hpBg.GetComponent<Image>().color = new Color(0.2f, 0.2f, 0.2f, 0.9f);

            // Health Fill
            GameObject hpFill = new GameObject("HealthBar_Fill", typeof(Image));
            hpFill.transform.SetParent(hpBg.transform, false);
            RectTransform hpFillRect = hpFill.GetComponent<RectTransform>();
            hpFillRect.anchorMin = Vector2.zero;
            hpFillRect.anchorMax = Vector2.one;
            hpFillRect.sizeDelta = Vector2.zero;
            Image hpFillImg = hpFill.GetComponent<Image>();
            hpFillImg.type = Image.Type.Filled;
            hpFillImg.fillMethod = Image.FillMethod.Horizontal;
            hpFillImg.color = new Color(1f, 0.25f, 0.25f);

            // Health Number Text
            GameObject hpTextGo = new GameObject("Text_HP", typeof(TextMeshProUGUI));
            hpTextGo.transform.SetParent(hpBg.transform, false);
            RectTransform hpTextRect = hpTextGo.GetComponent<RectTransform>();
            hpTextRect.anchorMin = Vector2.zero;
            hpTextRect.anchorMax = Vector2.one;
            hpTextRect.sizeDelta = Vector2.zero;
            TextMeshProUGUI hpText = hpTextGo.GetComponent<TextMeshProUGUI>();
            hpText.alignment = TextAlignmentOptions.Center;
            hpText.fontSize = 13;
            hpText.fontStyle = FontStyles.Bold;
            hpText.text = "200 / 200";

            CreatureHealthBarUI healthBar = panel.AddComponent<CreatureHealthBarUI>();
            SerializedObject so = new SerializedObject(healthBar);
            so.FindProperty("m_TargetCreature").objectReferenceValue = enemyStats;
            so.FindProperty("m_NameText").objectReferenceValue = nameText;
            so.FindProperty("m_HealthFillImage").objectReferenceValue = hpFillImg;
            so.FindProperty("m_HealthText").objectReferenceValue = hpText;
            so.ApplyModifiedPropertiesWithoutUndo();

            return panel;
        }

        private static GameObject CreateAttackButtonGameObject(Transform canvas, int slot, string labelName, Vector2 anchoredPos, Vector2 size)
        {
            string btnName = slot == 0 ? "Attack_Button_Primary" : "Attack_Button_Secondary";

            // Root Button GameObject (with Image directly attached for guaranteed raycasting)
            GameObject btnGo = new GameObject(btnName, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            btnGo.transform.SetParent(canvas, false);

            RectTransform rootRect = btnGo.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(1f, 0f);
            rootRect.anchorMax = new Vector2(1f, 0f);
            rootRect.pivot = new Vector2(1f, 0f);
            rootRect.anchoredPosition = anchoredPos;
            rootRect.sizeDelta = size;

            // Button Core Background
            Image bgImg = btnGo.GetComponent<Image>();
            bgImg.color = slot == 0 ? new Color(0.14f, 0.16f, 0.24f, 0.95f) : new Color(0.24f, 0.12f, 0.12f, 0.95f);
            bgImg.raycastTarget = true;

            // Outer Border Ring
            GameObject borderRing = new GameObject("Outer_Border", typeof(Image));
            borderRing.transform.SetParent(btnGo.transform, false);
            RectTransform borderRect = borderRing.GetComponent<RectTransform>();
            borderRect.anchorMin = Vector2.zero;
            borderRect.anchorMax = Vector2.one;
            borderRect.sizeDelta = new Vector2(14f, 14f);
            Image borderImg = borderRing.GetComponent<Image>();
            borderImg.color = slot == 0 ? new Color(0.9f, 0.7f, 0.2f, 0.55f) : new Color(1f, 0.35f, 0.15f, 0.55f);
            borderImg.raycastTarget = false;

            // Attack Icon / Label
            GameObject labelGo = new GameObject("Attack_Label", typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(btnGo.transform, false);
            RectTransform labelRect = labelGo.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.sizeDelta = Vector2.zero;
            TextMeshProUGUI label = labelGo.GetComponent<TextMeshProUGUI>();
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = slot == 0 ? 22f : 18f;
            label.fontStyle = FontStyles.Bold;
            label.text = labelName;
            label.color = new Color(1f, 0.92f, 0.75f);
            label.raycastTarget = false;

            // Radial Cooldown Overlay (semi-transparent dark fill)
            GameObject cooldownGo = new GameObject("Cooldown_Radial_Overlay", typeof(Image));
            cooldownGo.transform.SetParent(btnGo.transform, false);
            RectTransform cdRect = cooldownGo.GetComponent<RectTransform>();
            cdRect.anchorMin = Vector2.zero;
            cdRect.anchorMax = Vector2.one;
            cdRect.sizeDelta = Vector2.zero;
            Image cdImg = cooldownGo.GetComponent<Image>();
            cdImg.color = new Color(0.05f, 0.05f, 0.08f, 0.78f);
            cdImg.type = Image.Type.Filled;
            cdImg.fillMethod = Image.FillMethod.Radial360;
            cdImg.fillOrigin = (int)Image.Origin360.Top;
            cdImg.fillClockwise = false;
            cdImg.fillAmount = 0f;
            cdImg.raycastTarget = false;
            cooldownGo.SetActive(false);

            // Cooldown Countdown Text
            GameObject cdTextGo = new GameObject("Cooldown_Countdown_Text", typeof(TextMeshProUGUI));
            cdTextGo.transform.SetParent(btnGo.transform, false);
            RectTransform cdTextRect = cdTextGo.GetComponent<RectTransform>();
            cdTextRect.anchorMin = Vector2.zero;
            cdTextRect.anchorMax = Vector2.one;
            cdTextRect.sizeDelta = Vector2.zero;
            TextMeshProUGUI cdText = cdTextGo.GetComponent<TextMeshProUGUI>();
            cdText.alignment = TextAlignmentOptions.Center;
            cdText.fontSize = slot == 0 ? 30f : 24f;
            cdText.fontStyle = FontStyles.Bold;
            cdText.color = Color.white;
            cdText.raycastTarget = false;
            cdTextGo.SetActive(false);

            // Charge Progress Ring Overlay
            GameObject chargeGo = new GameObject("Charge_Progress_Ring", typeof(Image));
            chargeGo.transform.SetParent(btnGo.transform, false);
            RectTransform chargeRect = chargeGo.GetComponent<RectTransform>();
            chargeRect.anchorMin = Vector2.zero;
            chargeRect.anchorMax = Vector2.one;
            chargeRect.sizeDelta = new Vector2(8f, 8f);
            Image chargeImg = chargeGo.GetComponent<Image>();
            chargeImg.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            chargeImg.type = Image.Type.Filled;
            chargeImg.fillMethod = Image.FillMethod.Radial360;
            chargeImg.fillOrigin = (int)Image.Origin360.Top;
            chargeImg.fillAmount = 0f;
            chargeImg.raycastTarget = false;
            chargeGo.SetActive(false);

            // AttackButtonUI component
            AttackButtonUI attackBtnUI = btnGo.AddComponent<AttackButtonUI>();
            SerializedObject so = new SerializedObject(attackBtnUI);
            so.FindProperty("m_AttackSlot").intValue = slot;
            so.FindProperty("m_IconImage").objectReferenceValue = bgImg;
            so.FindProperty("m_ButtonLabelText").objectReferenceValue = label;
            so.FindProperty("m_CooldownRadialImage").objectReferenceValue = cdImg;
            so.FindProperty("m_CooldownText").objectReferenceValue = cdText;
            so.FindProperty("m_ChargeProgressImage").objectReferenceValue = chargeImg;
            so.FindProperty("m_CanvasGroup").objectReferenceValue = btnGo.GetComponent<CanvasGroup>();
            so.FindProperty("m_PunchTransform").objectReferenceValue = rootRect;
#if ENABLE_INPUT_SYSTEM
            so.FindProperty("m_ShortcutKey").intValue = (slot == 0) 
                ? (int)UnityEngine.InputSystem.Key.Space 
                : (int)UnityEngine.InputSystem.Key.F;
#else
            so.FindProperty("m_ShortcutKey").intValue = (slot == 0) ? (int)KeyCode.Space : (int)KeyCode.F;
#endif
            so.FindProperty("m_EnableKeyboardShortcut").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            return btnGo;
        }

        private static void CreateInstructionsOverlay(Transform canvas)
        {
            GameObject instGo = new GameObject("Battle_Instructions_Overlay", typeof(TextMeshProUGUI));
            instGo.transform.SetParent(canvas, false);
            RectTransform rect = instGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(40f, 40f);
            rect.sizeDelta = new Vector2(500f, 130f);

            TextMeshProUGUI text = instGo.GetComponent<TextMeshProUGUI>();
            text.fontSize = 16f;
            text.color = new Color(1f, 1f, 1f, 0.9f);
            text.lineSpacing = 14f;
            text.text = "<b><color=#FFCC00>COMBAT CONTROLS</color></b>\n" +
                        "• <b>Left Click / Tap:</b> Click either Attack Button to Strike!\n" +
                        "• <b>Hold & Release:</b> Charge Power Attack (2.2× Damage)\n" +
                        "• <b>[Spacebar]:</b> Bite & Claw (Melee)\n" +
                        "• <b>[F Key]:</b> Flame Burst (Homing Fireball Projectile)";
        }

        public static void SetupNetworkLobbyUI(GameObject canvasGo, NetworkHUDAdapter hudAdapter, NetworkRunnerHandler runnerHandler)
        {
            Transform canvas = canvasGo.transform;

            // 1. Group existing Battle HUD items under Battle_HUD_Group
            Transform existingHudGroup = canvas.Find("Battle_HUD_Group");
            GameObject hudGroupGo;
            if (existingHudGroup == null)
            {
                hudGroupGo = new GameObject("Battle_HUD_Group", typeof(RectTransform));
                hudGroupGo.transform.SetParent(canvas, false);
                RectTransform r = hudGroupGo.GetComponent<RectTransform>();
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.sizeDelta = Vector2.zero;

                string[] hudNames = { "Player_Status_Panel", "Target_Enemy_Panel", "AttackButton_0_BITE", "AttackButton_1_FIREBALL", "Battle_Instructions_Overlay" };
                foreach (var name in hudNames)
                {
                    Transform item = canvas.Find(name);
                    if (item != null) item.SetParent(hudGroupGo.transform, false);
                }
            }
            else
            {
                hudGroupGo = existingHudGroup.gameObject;
            }

            // 2. Create Top Center Match Status Bar inside Battle_HUD_Group
            Transform existingStatusBar = hudGroupGo.transform.Find("Match_Status_Bar");
            if (existingStatusBar != null) Undo.DestroyObjectImmediate(existingStatusBar.gameObject);

            GameObject statusBarGo = new GameObject("Match_Status_Bar", typeof(RectTransform), typeof(Image));
            statusBarGo.transform.SetParent(hudGroupGo.transform, false);
            RectTransform statusRect = statusBarGo.GetComponent<RectTransform>();
            statusRect.anchorMin = new Vector2(0.5f, 1f);
            statusRect.anchorMax = new Vector2(0.5f, 1f);
            statusRect.pivot = new Vector2(0.5f, 1f);
            statusRect.anchoredPosition = new Vector2(0f, -20f);
            statusRect.sizeDelta = new Vector2(400f, 75f);
            statusBarGo.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.12f, 0.88f);

            // Turn Indicator Text
            GameObject turnTextGo = new GameObject("Text_TurnIndicator", typeof(TextMeshProUGUI));
            turnTextGo.transform.SetParent(statusBarGo.transform, false);
            RectTransform turnRect = turnTextGo.GetComponent<RectTransform>();
            turnRect.anchorMin = new Vector2(0, 0.45f);
            turnRect.anchorMax = new Vector2(1, 1);
            turnRect.sizeDelta = Vector2.zero;
            TextMeshProUGUI turnText = turnTextGo.GetComponent<TextMeshProUGUI>();
            turnText.alignment = TextAlignmentOptions.Center;
            turnText.fontSize = 20;
            turnText.fontStyle = FontStyles.Bold;
            turnText.text = "<color=#00FF88>YOUR TURN</color>";

            // Round Number & Timer Text
            GameObject timerTextGo = new GameObject("Text_RoundTimer", typeof(TextMeshProUGUI));
            timerTextGo.transform.SetParent(statusBarGo.transform, false);
            RectTransform timerRect = timerTextGo.GetComponent<RectTransform>();
            timerRect.anchorMin = new Vector2(0, 0);
            timerRect.anchorMax = new Vector2(1, 0.48f);
            timerRect.sizeDelta = Vector2.zero;
            TextMeshProUGUI timerText = timerTextGo.GetComponent<TextMeshProUGUI>();
            timerText.alignment = TextAlignmentOptions.Center;
            timerText.fontSize = 18;
            timerText.fontStyle = FontStyles.Bold;
            timerText.text = "ROUND 1 • <color=#FFCC00>30.0s</color>";

            // 3. Clear any existing Lobby / Waiting / GameOver panels to ensure clean rebuild
            string[] panelsToClean = { "Lobby_Panel", "Waiting_Panel", "GameOver_Panel" };
            foreach (var p in panelsToClean)
            {
                Transform oldPanel = canvas.Find(p);
                if (oldPanel != null) Undo.DestroyObjectImmediate(oldPanel.gameObject);
            }

            // 4. Create Main Lobby Panel
            GameObject lobbyGo = new GameObject("Lobby_Panel", typeof(RectTransform), typeof(Image));
            lobbyGo.transform.SetParent(canvas, false);
            RectTransform lobbyRect = lobbyGo.GetComponent<RectTransform>();
            lobbyRect.anchorMin = new Vector2(0.5f, 0.5f);
            lobbyRect.anchorMax = new Vector2(0.5f, 0.5f);
            lobbyRect.pivot = new Vector2(0.5f, 0.5f);
            lobbyRect.sizeDelta = new Vector2(500f, 430f);
            lobbyGo.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.16f, 0.96f);

            // Lobby Header
            CreateTextElement(lobbyGo.transform, "Text_Title", "AR ARENA", 32, FontStyles.Bold, new Color(0f, 0.9f, 1f), new Vector2(0, 160), new Vector2(460, 45));
            CreateTextElement(lobbyGo.transform, "Text_Subtitle", "MULTIPLAYER BATTLE LOBBY", 14, FontStyles.Normal, new Color(0.65f, 0.75f, 0.85f), new Vector2(0, 125), new Vector2(460, 25));

            // Room Code Input Field
            TMP_InputField roomInput = CreateInputField(lobbyGo.transform, "Input_RoomCode", "ENTER ROOM CODE (OPTIONAL)...", new Vector2(0, 55), new Vector2(380, 48));

            // Buttons
            Button hostBtn = CreateUIButton(lobbyGo.transform, "Btn_Host", "CREATE ROOM / HOST", new Color(0f, 0.65f, 0.42f), new Vector2(0, -15), new Vector2(380, 48));
            Button joinBtn = CreateUIButton(lobbyGo.transform, "Btn_Join", "JOIN WITH CODE", new Color(0.15f, 0.4f, 0.9f), new Vector2(0, -75), new Vector2(380, 48));
            Button quickBtn = CreateUIButton(lobbyGo.transform, "Btn_QuickPlay", "QUICK MATCH (AUTO)", new Color(0.35f, 0.38f, 0.45f), new Vector2(0, -135), new Vector2(380, 44));

            // Status Text
            TextMeshProUGUI statusText = CreateTextElement(lobbyGo.transform, "Text_Status", "Ready to connect to Photon Cloud.", 14, FontStyles.Normal, new Color(0.7f, 0.8f, 0.9f), new Vector2(0, -185), new Vector2(460, 30));

            // 5. Create Waiting Panel
            GameObject waitingGo = new GameObject("Waiting_Panel", typeof(RectTransform), typeof(Image));
            waitingGo.transform.SetParent(canvas, false);
            RectTransform waitRect = waitingGo.GetComponent<RectTransform>();
            waitRect.anchorMin = new Vector2(0.5f, 0.5f);
            waitRect.anchorMax = new Vector2(0.5f, 0.5f);
            waitRect.pivot = new Vector2(0.5f, 0.5f);
            waitRect.sizeDelta = new Vector2(460f, 280f);
            waitingGo.GetComponent<Image>().color = new Color(0.08f, 0.11f, 0.16f, 0.96f);

            CreateTextElement(waitingGo.transform, "Text_WaitTitle", "ROOM LOBBY", 26, FontStyles.Bold, new Color(0f, 0.9f, 1f), new Vector2(0, 95), new Vector2(420, 40));
            TextMeshProUGUI waitCodeText = CreateTextElement(waitingGo.transform, "Text_RoomCode", "ROOM CODE: <color=#FFCC00><b>ARENA-1</b></color>", 22, FontStyles.Bold, Color.white, new Vector2(0, 40), new Vector2(420, 35));
            TextMeshProUGUI waitStatusText = CreateTextElement(waitingGo.transform, "Text_WaitStatus", "Waiting for Player 2 to join match...", 16, FontStyles.Normal, new Color(0.8f, 0.85f, 0.9f), new Vector2(0, -5), new Vector2(420, 30));
            Button cancelBtn = CreateUIButton(waitingGo.transform, "Btn_Cancel", "CANCEL MATCH", new Color(0.85f, 0.2f, 0.2f), new Vector2(0, -75), new Vector2(240, 44));

            // 6. Create Game Over Panel
            GameObject gameOverGo = new GameObject("GameOver_Panel", typeof(RectTransform), typeof(Image));
            gameOverGo.transform.SetParent(canvas, false);
            RectTransform overRect = gameOverGo.GetComponent<RectTransform>();
            overRect.anchorMin = new Vector2(0.5f, 0.5f);
            overRect.anchorMax = new Vector2(0.5f, 0.5f);
            overRect.pivot = new Vector2(0.5f, 0.5f);
            overRect.sizeDelta = new Vector2(480f, 290f);
            gameOverGo.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.12f, 0.98f);

            TextMeshProUGUI overTitle = CreateTextElement(gameOverGo.transform, "Text_OverTitle", "VICTORY!", 36, FontStyles.Bold, new Color(0f, 1f, 0.5f), new Vector2(0, 85), new Vector2(440, 45));
            TextMeshProUGUI overSubtitle = CreateTextElement(gameOverGo.transform, "Text_OverSubtitle", "Congratulations! You defeated your opponent.", 16, FontStyles.Normal, new Color(0.85f, 0.9f, 0.95f), new Vector2(0, 25), new Vector2(440, 35));
            Button returnBtn = CreateUIButton(gameOverGo.transform, "Btn_ReturnLobby", "RETURN TO LOBBY", new Color(0.15f, 0.4f, 0.9f), new Vector2(0, -75), new Vector2(260, 48));

            // 7. Initial Active States
            hudGroupGo.SetActive(false);
            lobbyGo.SetActive(true);
            waitingGo.SetActive(false);
            gameOverGo.SetActive(false);

            // 8. Wire SerializedObject references on NetworkHUDAdapter
            if (hudAdapter != null)
            {
                SerializedObject so = new SerializedObject(hudAdapter);
                so.FindProperty("m_RunnerHandler").objectReferenceValue = runnerHandler;
                so.FindProperty("m_LobbyPanel").objectReferenceValue = lobbyGo;
                so.FindProperty("m_RoomCodeInput").objectReferenceValue = roomInput;
                so.FindProperty("m_HostButton").objectReferenceValue = hostBtn;
                so.FindProperty("m_JoinButton").objectReferenceValue = joinBtn;
                so.FindProperty("m_QuickPlayButton").objectReferenceValue = quickBtn;
                so.FindProperty("m_StatusText").objectReferenceValue = statusText;

                so.FindProperty("m_WaitingPanel").objectReferenceValue = waitingGo;
                so.FindProperty("m_WaitingRoomCodeText").objectReferenceValue = waitCodeText;
                so.FindProperty("m_WaitingStatusText").objectReferenceValue = waitStatusText;
                so.FindProperty("m_CancelWaitingButton").objectReferenceValue = cancelBtn;

                so.FindProperty("m_BattleHUDGroup").objectReferenceValue = hudGroupGo;
                so.FindProperty("m_TurnIndicatorText").objectReferenceValue = turnText;
                so.FindProperty("m_RoundTimerText").objectReferenceValue = timerText;
                so.FindProperty("m_RoundNumberText").objectReferenceValue = timerText;

                so.FindProperty("m_GameOverPanel").objectReferenceValue = gameOverGo;
                so.FindProperty("m_GameOverTitleText").objectReferenceValue = overTitle;
                so.FindProperty("m_GameOverSubtitleText").objectReferenceValue = overSubtitle;
                so.FindProperty("m_ReturnToLobbyButton").objectReferenceValue = returnBtn;

                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static TextMeshProUGUI CreateTextElement(Transform parent, string name, string text, float fontSize, FontStyles style, Color color, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            RectTransform r = go.GetComponent<RectTransform>();
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            return tmp;
        }

        private static Button CreateUIButton(Transform parent, string name, string label, Color bgColor, Vector2 pos, Vector2 size)
        {
            GameObject btnGo = new GameObject(name, typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            RectTransform r = btnGo.GetComponent<RectTransform>();
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            btnGo.GetComponent<Image>().color = bgColor;

            Button btn = btnGo.GetComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.highlightedColor = bgColor * 1.15f;
            cb.pressedColor = bgColor * 0.85f;
            btn.colors = cb;

            GameObject textGo = new GameObject("Text", typeof(TextMeshProUGUI));
            textGo.transform.SetParent(btnGo.transform, false);
            RectTransform tr = textGo.GetComponent<RectTransform>();
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.sizeDelta = Vector2.zero;

            TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.fontSize = 16f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;

            return btn;
        }

        private static TMP_InputField CreateInputField(Transform parent, string name, string placeholderText, Vector2 pos, Vector2 size)
        {
            GameObject inputGo = new GameObject(name, typeof(Image), typeof(TMP_InputField));
            inputGo.transform.SetParent(parent, false);
            RectTransform r = inputGo.GetComponent<RectTransform>();
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            inputGo.GetComponent<Image>().color = new Color(0.04f, 0.06f, 0.09f, 0.9f);

            TMP_InputField inputField = inputGo.GetComponent<TMP_InputField>();

            // Text
            GameObject textGo = new GameObject("Text", typeof(TextMeshProUGUI));
            textGo.transform.SetParent(inputGo.transform, false);
            RectTransform tr = textGo.GetComponent<RectTransform>();
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.sizeDelta = new Vector2(-20, -10);
            TextMeshProUGUI textComp = textGo.GetComponent<TextMeshProUGUI>();
            textComp.fontSize = 18f;
            textComp.color = new Color(0f, 0.95f, 1f);
            textComp.alignment = TextAlignmentOptions.Center;

            // Placeholder
            GameObject phGo = new GameObject("Placeholder", typeof(TextMeshProUGUI));
            phGo.transform.SetParent(inputGo.transform, false);
            RectTransform phr = phGo.GetComponent<RectTransform>();
            phr.anchorMin = Vector2.zero;
            phr.anchorMax = Vector2.one;
            phr.sizeDelta = new Vector2(-20, -10);
            TextMeshProUGUI phComp = phGo.GetComponent<TextMeshProUGUI>();
            phComp.text = placeholderText;
            phComp.fontSize = 15f;
            phComp.fontStyle = FontStyles.Italic;
            phComp.color = new Color(0.5f, 0.55f, 0.65f, 0.8f);
            phComp.alignment = TextAlignmentOptions.Center;

            inputField.textComponent = textComp;
            inputField.placeholder = phComp;

            return inputField;
        }

        private static Material GetOrCreateMaterial(string matName, Color color)
        {
            string matPath = $"Assets/Settings/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Shader uLitShader = Shader.Find("Universal Render Pipeline/Lit");
                if (uLitShader == null) uLitShader = Shader.Find("Standard");

                mat = new Material(uLitShader);
                mat.color = color;
                if (mat.HasProperty("_BaseColor"))
                {
                    mat.SetColor("_BaseColor", color);
                }
                AssetDatabase.CreateAsset(mat, matPath);
            }
            return mat;
        }
    }
}
