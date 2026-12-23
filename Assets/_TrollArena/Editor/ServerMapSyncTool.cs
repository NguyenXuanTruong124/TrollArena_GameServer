using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TrollArena.Server.Gameplay;
using TrollArena.Server.Gift;
using TrollArena.Shared.Player;
using TrollArena.Shared.Room;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TrollArena.Server.Editor
{
    /// <summary>
    /// Synchronizes Bootstrap.unity and Fire_Map.prefab on TrollArena_GameServer with the approved
    /// Winter (MapId.Winter=1) and Fire (MapId.Arena=2) map spawns, 16+13 Gift anchors,
    /// hazards, safe respawn points, Fire statue platforms, and Fire SantaBase, then runs validation checks.
    /// </summary>
    public static class ServerMapSyncTool
    {
        private const string BootstrapScenePath = "Assets/_TrollArena/Scenes/Bootstrap/Bootstrap.unity";
        private const string FireMapPrefabPath = "Assets/_TrollArena/Prefabs/Fire_Map.prefab";
        private const string WinterMapPrefabPath = "Assets/_TrollArena/Prefabs/Winter_Map.prefab";
        private const string PlatformsPrefabPath = "Assets/_TrollArena/Prefabs/FirePlatformReview/FireJumpPlatforms.prefab";
        private const string NetworkPlayerPrefabPath = "Assets/_TrollArena/Prefabs/Network/NetworkPlayer.prefab";
        private const string ReportRelativePath = "Temp/server_map_sync_report.txt";

        // The visible lava plane is Y=0. Keep a small contact margin above it
        // for CharacterController skin width, below the lowest playable floor.
        private static readonly Vector3 FireLavaPosition = new Vector3(125f, -1.7f, 5f);
        private static readonly Vector3 FireLavaSize = new Vector3(260f, 4f, 260f);

        private static readonly Vector3 FireDepositOrigin = new Vector3(137.54f, 23.46f, 15.84f);
        private static readonly Vector3 FireDepositBoxSize = new Vector3(6.0f, 3.0f, 6.0f);
        private static readonly Vector3 FireDepositBoxCenter = new Vector3(0.0f, 1.5f, 0.0f);

        // Landing centers along the right edge of the plaza, from the floor to the statue (exact match to client Fire_Map_Final.prefab).
        private static readonly Vector3[] FireStatueStepTops =
        {
            new Vector3(124.61f, 19.15f, 17.33f),
            new Vector3(126.85f, 20.17f, 13.38f),
            new Vector3(129.91f, 21.12f, 10.01f),
            new Vector3(132.85f, 22.10f, 6.55f),
        };

        // Winter player spawns raised +1.0m above snow surface (absolute target coordinates, idempotent).
        private static readonly (string Name, Vector3 Pos)[] WinterPlayerSpawns =
        {
            ("Spawn_P1", new Vector3(-2.000f, 1.464f, -15.000f)),
            ("Spawn_P2", new Vector3( 2.000f, 1.464f, -15.000f)),
            ("Spawn_P3", new Vector3(-2.000f, 1.337f, -18.000f)),
            ("Spawn_P4", new Vector3( 2.000f, 1.336f, -18.000f)),
        };

        private static readonly (string Name, Vector3 Pos)[] FirePlayerSpawns =
        {
            ("PlayerSpawn_01", new Vector3( 95.000f, 14.765f,   5.000f)),
            ("PlayerSpawn_02", new Vector3( 99.000f, 14.365f,  33.000f)),
            ("PlayerSpawn_03", new Vector3(127.000f, 14.365f, -19.000f)),
            ("PlayerSpawn_04", new Vector3(151.000f, 14.765f, -27.000f)),
        };

        // Winter gift anchors raised +1.0m above snow/ice surface (absolute target coordinates, idempotent).
        private static readonly (string Name, Vector3 Pos)[] WinterCommonAnchors =
        {
            ("GS_LAKE_C_01",  new Vector3( 16.500f, 0.830f, 35.800f)),
            ("GS_LAKE_C_02",  new Vector3( 23.500f, 0.850f, 38.600f)),
            ("GS_SHORE_C_01", new Vector3( 42.000f, 1.350f, 56.000f)),
            ("GS_SHORE_C_02", new Vector3( 43.500f, 0.990f, 72.000f)),
            ("GS_WEST_C_01",  new Vector3(-22.300f, 1.500f, 32.300f)),
            ("GS_WEST_C_02",  new Vector3(-30.500f, 1.660f, 41.500f)),
            ("GS_WEST_C_03",  new Vector3(-16.500f, 1.510f, 43.500f)),
            ("GS_WEST_C_04",  new Vector3(-23.600f, 1.530f, 53.300f)),
            ("GS_WEST_C_05",  new Vector3(-29.500f, 1.390f, 60.000f)),
            ("GS_WEST_C_06",  new Vector3(-18.800f, 1.190f, 57.200f)),
        };

        private static readonly (string Name, Vector3 Pos)[] WinterValuableAnchors =
        {
            ("GS_ICE_V_01",   new Vector3( 11.200f, 0.940f, 61.400f)),
            ("GS_ICE_V_02",   new Vector3( 18.900f, 0.940f, 72.000f)),
            ("GS_LAKE_V_01",  new Vector3( 29.500f, 0.840f, 43.200f)),
            ("GS_WEST_V_01",  new Vector3(-43.000f, 1.640f, 48.000f)),
            ("GS_WEST_V_02",  new Vector3(-29.500f, 1.500f, 68.000f)),
        };

        private static readonly (string Name, Vector3 Pos) WinterSpecialAnchor =
            ("GS_LAKE_SPECIAL_01", new Vector3(18.860f, 0.910f, 65.000f));

        private static IEnumerable<(string Name, Vector3 Pos)> AllWinterGiftAnchors()
        {
            foreach (var item in WinterCommonAnchors) yield return item;
            foreach (var item in WinterValuableAnchors) yield return item;
            yield return WinterSpecialAnchor;
        }

        // Exact absolute target coordinates from client Fire_Map_Final.prefab @ 5da1f58114cad3f80bf4ea8c1c7043ea6bbf59d0 (+1m Y applied).
        private static readonly (string Name, Vector3 Pos)[] FireCommonAnchors =
        {
            ("GS_FIRE_ALT_C_01",      new Vector3( 84.000010f, 16.108084f,   5.999999f)),
            ("GS_FIRE_ALT_C_02",      new Vector3( 97.999985f, 13.065233f,  44.000000f)),
            ("GS_FIRE_CONFLICT_C_01", new Vector3(114.000015f, 15.415223f,   0.000011f)),
            ("GS_FIRE_CONFLICT_C_02", new Vector3(138.000020f, 15.415223f, -11.999986f)),
            ("GS_FIRE_SAFE_C_01",     new Vector3( 96.000000f, 15.815428f,   6.000018f)),
            ("GS_FIRE_SAFE_C_02",     new Vector3(108.000010f, 15.415225f,  30.000020f)),
            ("GS_FIRE_SAFE_C_03",     new Vector3(126.000015f, 15.415223f, -17.999983f)),
            ("GS_FIRE_SAFE_C_04",     new Vector3(150.000020f, 15.815424f, -29.999977f)),
        };

        private static readonly (string Name, Vector3 Pos)[] FireValuableAnchors =
        {
            ("GS_FIRE_ALT_V_01",      new Vector3(156.000020f, 15.815421f, -47.999985f)),
            ("GS_FIRE_CONFLICT_V_01", new Vector3(149.999970f, 18.633188f,   6.000003f)),
            ("GS_FIRE_RISK_V_01",     new Vector3(119.000000f, 18.633000f,  20.000000f)),
            ("GS_FIRE_RISK_V_02",     new Vector3(131.999970f, 18.633186f,  42.000008f)),
        };

        private static readonly (string Name, Vector3 Pos) FireSpecialAnchor =
            ("GS_FIRE_SPECIAL_01", new Vector3(130.812130f, 18.570744f, 11.542112f));

        private static IEnumerable<(string Name, Vector3 Pos)> AllFireGiftAnchors()
        {
            foreach (var item in FireCommonAnchors) yield return item;
            foreach (var item in FireValuableAnchors) yield return item;
            yield return FireSpecialAnchor;
        }

        [MenuItem("TrollArena/Server Map Sync/Sync Fire Colliders & Winter Spawns +1m & Validate")]
        public static void SyncFireAndWinterHotfix()
        {
            // 1. Sync Fire_Map.prefab (13 GS_FIRE_* + the solid statue platforms)
            SyncFireMapPrefab();

            // 2. Sync Winter_Map.prefab (4 Spawn_P1..P4 + 16 GS_* raised +1.0m absolute)
            SyncWinterMapPrefab();

            // 3. Open Bootstrap.unity and sync Fire + Winter anchors & spawns cleanly in-place
            var scene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            var mapCtrl = UnityEngine.Object.FindFirstObjectByType<ServerMapController>(FindObjectsInactive.Include);
            if (mapCtrl == null)
                throw new InvalidOperationException("ServerMapController not found in Bootstrap.unity.");

            var mapSo = new SerializedObject(mapCtrl);
            var winterMap = mapSo.FindProperty("winterMap").objectReferenceValue as GameObject;
            var fireMap = mapSo.FindProperty("arenaMap").objectReferenceValue as GameObject;
            var winterSpawns = mapSo.FindProperty("winterSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var fireSpawns = mapSo.FindProperty("arenaSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var winterGifts = mapSo.FindProperty("winterGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;
            var fireGifts = mapSo.FindProperty("arenaGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;

            if (winterMap == null || fireMap == null || winterSpawns == null || fireSpawns == null || winterGifts == null || fireGifts == null)
                throw new InvalidOperationException("One or more ServerMapController serialized references are null.");

            RevertWinterSpawnPrefabOverrides(winterMap);
            SyncWinterPlayerSpawns(winterSpawns);
            SyncGiftAnchorsInPlace(winterGifts, "Authoritative_Winter_GiftAnchors", WinterCommonAnchors, WinterValuableAnchors, WinterSpecialAnchor);

            RevertFireGiftSpawnPrefabOverrides(fireMap);
            SyncFireGiftAnchorsInPlace(fireGifts);
            EnsureFireSantaBase(fireMap);

            winterMap.SetActive(false);
            fireMap.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            bool allPassed = RunValidation(mapCtrl, winterMap, fireMap, winterSpawns, fireSpawns, winterGifts, fireGifts);

            winterMap.SetActive(false);
            fireMap.SetActive(false);
            EditorSceneManager.SaveScene(scene);

            if (!allPassed)
            {
                throw new Exception("ServerMapSyncTool Fire+Winter validation FAILED. See " + ReportRelativePath);
            }
        }

        [MenuItem("TrollArena/Server Map Sync/Sync Fire Map Only & Validate")]
        public static void SyncFireMapOnly()
        {
            // 1. Sync Fire_Map.prefab (13 GS_FIRE_* absolute positions + the statue platforms)
            SyncFireMapPrefab();

            // 2. Open Bootstrap.unity and sync ONLY Fire Map gift anchors, stale prefab overrides, and Fire_DepositZone
            //    leaving Winter map, PlayerSpawn, hazards, and safe respawn untouched.
            var scene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            var mapCtrl = UnityEngine.Object.FindFirstObjectByType<ServerMapController>(FindObjectsInactive.Include);
            if (mapCtrl == null)
                throw new InvalidOperationException("ServerMapController not found in Bootstrap.unity.");

            var mapSo = new SerializedObject(mapCtrl);
            var winterMap = mapSo.FindProperty("winterMap").objectReferenceValue as GameObject;
            var fireMap = mapSo.FindProperty("arenaMap").objectReferenceValue as GameObject;
            var winterSpawns = mapSo.FindProperty("winterSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var fireSpawns = mapSo.FindProperty("arenaSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var winterGifts = mapSo.FindProperty("winterGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;
            var fireGifts = mapSo.FindProperty("arenaGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;

            if (winterMap == null || fireMap == null || winterSpawns == null || fireSpawns == null || winterGifts == null || fireGifts == null)
                throw new InvalidOperationException("One or more ServerMapController serialized references are null.");

            RevertFireGiftSpawnPrefabOverrides(fireMap);
            SyncFireGiftAnchorsInPlace(fireGifts);
            EnsureFireSantaBase(fireMap);

            // Restore default server boot state (both maps inactive until ActivateMap)
            winterMap.SetActive(false);
            fireMap.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 3. Run full validation suite (including 4-jump statue simulation & Winter map switching)
            bool allPassed = RunValidation(mapCtrl, winterMap, fireMap, winterSpawns, fireSpawns, winterGifts, fireGifts);

            // Restore inactive state after validation
            winterMap.SetActive(false);
            fireMap.SetActive(false);
            EditorSceneManager.SaveScene(scene);

            if (!allPassed)
            {
                throw new Exception("ServerMapSyncTool Fire Map validation FAILED. See " + ReportRelativePath);
            }
        }

        [MenuItem("TrollArena/Server Map Sync/Apply 2Map Sync & Validate")]
        public static void ApplyAndValidate()
        {
            SyncFireMapPrefab();
            SyncWinterMapPrefab();

            var scene = EditorSceneManager.OpenScene(BootstrapScenePath, OpenSceneMode.Single);
            var mapCtrl = UnityEngine.Object.FindFirstObjectByType<ServerMapController>(FindObjectsInactive.Include);
            if (mapCtrl == null)
                throw new InvalidOperationException("ServerMapController not found in Bootstrap.unity.");

            var mapSo = new SerializedObject(mapCtrl);
            var winterMap = mapSo.FindProperty("winterMap").objectReferenceValue as GameObject;
            var fireMap = mapSo.FindProperty("arenaMap").objectReferenceValue as GameObject;
            var winterSpawns = mapSo.FindProperty("winterSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var fireSpawns = mapSo.FindProperty("arenaSpawnPoints").objectReferenceValue as MapSpawnPoints;
            var winterGifts = mapSo.FindProperty("winterGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;
            var fireGifts = mapSo.FindProperty("arenaGiftSpawnPoints").objectReferenceValue as MapGiftSpawnPoints;

            if (winterMap == null || fireMap == null || winterSpawns == null || fireSpawns == null || winterGifts == null || fireGifts == null)
                throw new InvalidOperationException("One or more ServerMapController serialized references are null.");

            // 1. Align Winter 4 player spawns (+1.0m Y above snow)
            RevertWinterSpawnPrefabOverrides(winterMap);
            SyncWinterPlayerSpawns(winterSpawns);

            // 2. Align Fire 4 player spawns (exact match to SPAWN_COORDINATES.csv, TeamA=P1/P2, TeamB=P3/P4)
            SyncFirePlayerSpawns(fireSpawns);

            // 3. Align Winter 16 Gift anchors (+1.0m Y above snow/ice)
            SyncGiftAnchorsInPlace(winterGifts, "Authoritative_Winter_GiftAnchors", WinterCommonAnchors, WinterValuableAnchors, WinterSpecialAnchor);

            // 4. Align Fire 13 Gift anchors & clear stale prefab overrides
            RevertFireGiftSpawnPrefabOverrides(fireMap);
            SyncFireGiftAnchorsInPlace(fireGifts);

            // 5. Ensure Winter hazard triggers (Lake_Fall_Reset_Trigger + World_OutOfBounds_Trigger) have FallRespawnZone -> Spawn_P1
            Transform winterSafeRespawn = winterSpawns.FfaSpawnPoints[0];
            EnsureWinterHazards(winterMap, winterSafeRespawn);

            // 6. Ensure Fire hazard triggers (Lava_Hazard_Trigger + World_OutOfBounds_Trigger) have FallRespawnZone -> PlayerSpawn_01
            Transform fireSafeRespawn = fireSpawns.FfaSpawnPoints[0];
            EnsureFireHazards(fireMap, fireSafeRespawn);

            // 7. Ensure Fire_DepositZone (SantaBase) exists and is registered in SantaBaseSystem
            EnsureFireSantaBase(fireMap);

            // Restore default server boot state (both maps inactive until ActivateMap)
            winterMap.SetActive(false);
            fireMap.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            // 8. Run full validation suite
            bool allPassed = RunValidation(mapCtrl, winterMap, fireMap, winterSpawns, fireSpawns, winterGifts, fireGifts);

            // Restore inactive state after validation
            winterMap.SetActive(false);
            fireMap.SetActive(false);
            EditorSceneManager.SaveScene(scene);

            if (!allPassed)
            {
                throw new Exception("ServerMapSyncTool validation FAILED. See " + ReportRelativePath);
            }
        }

        private static void SyncFireMapPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(FireMapPrefabPath);
            try
            {
                // 1. Set all 13 GS_FIRE_* transforms to exact absolute target positions (idempotent)
                var targetMap = AllFireGiftAnchors().ToDictionary(x => x.Name, x => x.Pos, StringComparer.Ordinal);
                var found = root.GetComponentsInChildren<Transform>(true)
                    .Where(t => targetMap.ContainsKey(t.name))
                    .ToDictionary(t => t.name, t => t, StringComparer.Ordinal);

                foreach (var kv in targetMap)
                {
                    if (!found.TryGetValue(kv.Key, out Transform spawn))
                        throw new InvalidOperationException($"Fire_Map.prefab missing required gift spawn: {kv.Key}");

                    spawn.localPosition = kv.Value;
                }

                // 2. Configure the jump platforms around the statue
                Transform gameplay = FindChildByName(root.transform, "_GAMEPLAY") ?? root.transform;
                Transform steps = gameplay.Find("Statue_JumpSteps");
                if (steps == null)
                {
                    var stepsGo = new GameObject("Statue_JumpSteps");
                    stepsGo.transform.SetParent(gameplay, false);
                    steps = stepsGo.transform;
                }
                steps.localPosition = Vector3.zero;
                steps.localRotation = Quaternion.identity;
                steps.localScale = Vector3.one;

                foreach (Transform child in steps.Cast<Transform>().ToArray())
                {
                    if (child.name == "StatueBasaltShelf" || child.name.StartsWith("Statue_JumpStep_", StringComparison.Ordinal))
                    {
                        UnityEngine.Object.DestroyImmediate(child.gameObject);
                    }
                }

                var platforms = AssetDatabase.LoadAssetAtPath<GameObject>(PlatformsPrefabPath);
                if (platforms == null)
                    throw new InvalidOperationException($"Missing statue platforms: {PlatformsPrefabPath}");
                Transform platformInstance = steps.Find(platforms.name);
                if (platformInstance == null)
                    platformInstance = ((GameObject)PrefabUtility.InstantiatePrefab(platforms, steps)).transform;

                // Landing positions are already authored in map coordinates. Existing instances
                // can retain overrides from the old shelf prefab, so normalize on every sync.
                platformInstance.localPosition = Vector3.zero;
                platformInstance.localRotation = Quaternion.identity;
                platformInstance.localScale = Vector3.one;
                PrefabUtility.RecordPrefabInstancePropertyModifications(platformInstance);

                EnsureFirePropCollisions(root);
                PrefabUtility.SaveAsPrefabAsset(root, FireMapPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
        }

        private static void SyncWinterMapPrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(WinterMapPrefabPath);
            try
            {
                // 1. Set 4 Winter player spawns (Spawn_P1..P4) to exact absolute world positions (+1.0m Y)
                var playerTargetMap = WinterPlayerSpawns.ToDictionary(x => x.Name, x => x.Pos, StringComparer.Ordinal);
                var playerFound = root.GetComponentsInChildren<Transform>(true)
                    .Where(t => playerTargetMap.ContainsKey(t.name))
                    .ToDictionary(t => t.name, t => t, StringComparer.Ordinal);

                foreach (var kv in playerTargetMap)
                {
                    if (!playerFound.TryGetValue(kv.Key, out Transform spawn))
                        throw new InvalidOperationException($"Winter_Map.prefab missing required player spawn: {kv.Key}");
                    spawn.position = kv.Value;
                }

                // 2. Set any matching Winter gift spawns (GS_*) inside Winter_Map.prefab to exact absolute world positions (+1.0m Y)
                Transform legacySpecial = root.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(t => t.name == "GS_CAVE_SPECIAL_01");
                if (legacySpecial != null && !root.GetComponentsInChildren<Transform>(true)
                    .Any(t => t.name == WinterSpecialAnchor.Name))
                    legacySpecial.name = WinterSpecialAnchor.Name;

                var giftTargetMap = AllWinterGiftAnchors().ToDictionary(x => x.Name, x => x.Pos, StringComparer.Ordinal);
                var giftFound = root.GetComponentsInChildren<Transform>(true)
                    .Where(t => giftTargetMap.ContainsKey(t.name))
                    .GroupBy(t => t.name, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

                foreach (var kv in giftTargetMap)
                {
                    if (giftFound.TryGetValue(kv.Key, out Transform spawn))
                        spawn.position = kv.Value;
                }

                PrefabUtility.SaveAsPrefabAsset(root, WinterMapPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
        }

        private static void RevertWinterSpawnPrefabOverrides(GameObject winterMapInstance)
        {
            var targetNames = new HashSet<string>(
                WinterPlayerSpawns.Select(x => x.Name).Concat(AllWinterGiftAnchors().Select(x => x.Name)),
                StringComparer.Ordinal);
            foreach (Transform tr in winterMapInstance.GetComponentsInChildren<Transform>(true))
            {
                if (!targetNames.Contains(tr.name)) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(tr))
                {
                    PrefabUtility.RevertObjectOverride(tr, InteractionMode.AutomatedAction);
                }
            }
        }

        private static void RevertFireGiftSpawnPrefabOverrides(GameObject fireMapInstance)
        {
            var targetNames = new HashSet<string>(AllFireGiftAnchors().Select(x => x.Name), StringComparer.Ordinal);
            Transform gameplay = FindChildByName(fireMapInstance.transform, "_GAMEPLAY");
            if (gameplay == null) return;

            foreach (Transform tr in gameplay.GetComponentsInChildren<Transform>(true))
            {
                if (!targetNames.Contains(tr.name)) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(tr))
                {
                    PrefabUtility.RevertObjectOverride(tr, InteractionMode.AutomatedAction);
                }
            }
        }

        private static void SyncFireGiftAnchorsInPlace(MapGiftSpawnPoints fireGifts)
        {
            SyncGiftAnchorsInPlace(fireGifts, "Authoritative_Fire_GiftAnchors", FireCommonAnchors, FireValuableAnchors, FireSpecialAnchor);
        }

        private static void SyncGiftAnchorsInPlace(
            MapGiftSpawnPoints target,
            string containerName,
            (string Name, Vector3 Pos)[] common,
            (string Name, Vector3 Pos)[] valuable,
            (string Name, Vector3 Pos) special)
        {
            Transform container = target.transform.Find(containerName);
            if (container == null)
            {
                WireGiftSpawnPoints(target, containerName, common, valuable, special);
                return;
            }

            Transform GetOrUpdate(string name, Vector3 worldPos)
            {
                Transform tr = container.Find(name);
                if (tr == null)
                {
                    tr = CreateAnchor(container, name, worldPos);
                }
                else
                {
                    tr.position = worldPos;
                    tr.localRotation = Quaternion.identity;
                    tr.localScale = Vector3.one;
                    EditorUtility.SetDirty(tr);
                }
                return tr;
            }

            Transform[] p1 = common.Select(a => GetOrUpdate(a.Name, a.Pos)).ToArray();
            Transform[] p2 = valuable.Select(a => GetOrUpdate(a.Name, a.Pos)).ToArray();
            Transform sp = GetOrUpdate(special.Name, special.Pos);

            var so = new SerializedObject(target);
            SetTransformArray(so.FindProperty("villageGiftAnchors"), p1);
            SetTransformArray(so.FindProperty("lakeGiftAnchors"), p2);
            so.FindProperty("caveSpecialGiftAnchor").objectReferenceValue = sp;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void SyncWinterPlayerSpawns(MapSpawnPoints winterSpawns)
        {
            var so = new SerializedObject(winterSpawns);
            so.FindProperty("mapId").intValue = (int)MapId.Winter;
            Transform[] ffa = winterSpawns.FfaSpawnPoints;
            if (ffa == null || ffa.Length < 4)
                throw new InvalidOperationException("Winter MapSpawnPoints has fewer than 4 FFA spawn points.");

            for (int i = 0; i < 4; i++)
            {
                if (ffa[i] == null)
                    throw new InvalidOperationException($"Winter FFA spawn point index {i} is null.");
                ffa[i].position = WinterPlayerSpawns[i].Pos;
                EditorUtility.SetDirty(ffa[i]);
            }

            SetTransformArray(so.FindProperty("ffaSpawnPoints"), new[] { ffa[0], ffa[1], ffa[2], ffa[3] });
            SetTransformArray(so.FindProperty("teamASpawnPoints"), new[] { ffa[0], ffa[2] });
            SetTransformArray(so.FindProperty("teamBSpawnPoints"), new[] { ffa[1], ffa[3] });
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(winterSpawns);
        }

        private static void SyncFirePlayerSpawns(MapSpawnPoints fireSpawns)
        {
            var so = new SerializedObject(fireSpawns);
            so.FindProperty("mapId").intValue = (int)MapId.Arena;
            Transform[] ffa = fireSpawns.FfaSpawnPoints;
            if (ffa == null || ffa.Length < 4)
                throw new InvalidOperationException("Fire MapSpawnPoints has fewer than 4 FFA spawn points.");

            Vector3 center = FireSpecialAnchor.Pos;
            for (int i = 0; i < 4; i++)
            {
                Transform t = ffa[i];
                if (t == null)
                    throw new InvalidOperationException($"Fire FFA spawn point index {i} is null.");
                t.gameObject.name = FirePlayerSpawns[i].Name;
                t.position = FirePlayerSpawns[i].Pos;
                Vector3 dir = center - t.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                    t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                EditorUtility.SetDirty(t);
            }

            SetTransformArray(so.FindProperty("ffaSpawnPoints"), new[] { ffa[0], ffa[1], ffa[2], ffa[3] });
            SetTransformArray(so.FindProperty("teamASpawnPoints"), new[] { ffa[0], ffa[1] });
            SetTransformArray(so.FindProperty("teamBSpawnPoints"), new[] { ffa[2], ffa[3] });
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fireSpawns);
        }

        private static void WireGiftSpawnPoints(
            MapGiftSpawnPoints target,
            string containerName,
            (string Name, Vector3 Pos)[] phase1,
            (string Name, Vector3 Pos)[] phase2,
            (string Name, Vector3 Pos) special)
        {
            Transform existing = target.transform.Find(containerName);
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var container = new GameObject(containerName).transform;
            container.SetParent(target.transform, false);

            Transform[] p1 = CreateAnchors(container, phase1);
            Transform[] p2 = CreateAnchors(container, phase2);
            Transform sp = CreateAnchor(container, special.Name, special.Pos);

            var so = new SerializedObject(target);
            SetTransformArray(so.FindProperty("villageGiftAnchors"), p1);
            SetTransformArray(so.FindProperty("lakeGiftAnchors"), p2);
            so.FindProperty("caveSpecialGiftAnchor").objectReferenceValue = sp;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void EnsureWinterHazards(GameObject winterMap, Transform safeRespawn)
        {
            // Find existing Lake_Fall_Reset_Trigger and World_OutOfBounds_Trigger inside Winter_Map
            Transform lake = FindChildByName(winterMap.transform, "Lake_Fall_Reset_Trigger");
            if (lake == null)
            {
                var go = new GameObject("Lake_Fall_Reset_Trigger");
                go.transform.SetParent(winterMap.transform, false);
                lake = go.transform;
            }
            lake.position = new Vector3(13.700f, -2.200f, 64.000f);
            var lakeBox = lake.GetComponent<BoxCollider>() ?? lake.gameObject.AddComponent<BoxCollider>();
            lakeBox.isTrigger = true;
            lakeBox.center = Vector3.zero;
            lakeBox.size = new Vector3(58.0f, 2.5f, 54.0f);
            WireFallRespawnZone(lake.gameObject, safeRespawn);

            Transform oob = FindChildByName(winterMap.transform, "World_OutOfBounds_Trigger");
            if (oob == null)
            {
                var go = new GameObject("World_OutOfBounds_Trigger");
                go.transform.SetParent(winterMap.transform, false);
                oob = go.transform;
                oob.position = Vector3.zero;
                var oobBox = go.AddComponent<BoxCollider>();
                oobBox.isTrigger = true;
                oobBox.size = new Vector3(600f, 20f, 600f);
            }
            else
            {
                var oobBox = oob.GetComponent<BoxCollider>();
                if (oobBox != null) oobBox.isTrigger = true;
            }
            WireFallRespawnZone(oob.gameObject, safeRespawn);
        }

        private static void EnsureFireHazards(GameObject fireMap, Transform safeRespawn)
        {
            Transform existing = fireMap.transform.Find("Server_Fire_Hazards");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);

            var root = new GameObject("Server_Fire_Hazards").transform;
            root.SetParent(fireMap.transform, false);

            var lava = new GameObject("Lava_Hazard_Trigger");
            lava.transform.SetParent(root, false);
            lava.transform.position = FireLavaPosition;
            var lavaBox = lava.AddComponent<BoxCollider>();
            lavaBox.isTrigger = true;
            lavaBox.center = Vector3.zero;
            lavaBox.size = FireLavaSize;
            WireFallRespawnZone(lava, safeRespawn);

            var oob = new GameObject("World_OutOfBounds_Trigger");
            oob.transform.SetParent(root, false);
            oob.transform.position = new Vector3(125.000f, -15.000f, 5.000f);
            var oobBox = oob.AddComponent<BoxCollider>();
            oobBox.isTrigger = true;
            oobBox.center = Vector3.zero;
            oobBox.size = new Vector3(900.0f, 20.0f, 900.0f);
            WireFallRespawnZone(oob, safeRespawn);
        }

        // Keep the walkable deck separate from the hollow space beneath it.
        // Called for both the prefab and scene so a later map sync preserves this fix.
        public static void EnsureFirePropCollisions(GameObject fireMap)
        {
            var lowerChest = fireMap.transform.Find("Demonstration/ChestBig_001");
            if (lowerChest != null)
                UnityEngine.Object.DestroyImmediate(lowerChest.gameObject);

            // This decoration also contains detached copies of the lid and inner gold.
            // Remove only those copies beside the deleted chest, preserving other treasure.
            var decoration = fireMap.transform.Find("Demonstration");
            var formerChestPosition = new Vector3(130.81213f, 17.570744f, 11.542112f);
            if (decoration != null)
            {
                foreach (var piece in decoration.Cast<Transform>().Where(t =>
                    (t.name == "Lid_002" || t.name == "GoldPile_002") &&
                    (t.position - formerChestPosition).sqrMagnitude < 4f).ToArray())
                    UnityEngine.Object.DestroyImmediate(piece.gameObject);
            }

            var pedestal = fireMap.GetComponentsInChildren<Transform>(true)
                .Single(t => t.name == "PedestalBig_001");
            var mesh = pedestal.GetComponent<MeshFilter>().sharedMesh;
            if (mesh == null) throw new InvalidOperationException("Missing statue pedestal mesh");
            var bounds = mesh.bounds;
            const float thickness = 0.5f;
            var scale = pedestal.lossyScale;
            var center = new Vector3(bounds.center.x,
                bounds.max.y - thickness / (2f * Mathf.Abs(scale.y)), bounds.center.z);
            var gameplay = FindChildByName(fireMap.transform, "_GAMEPLAY") ?? fireMap.transform;
            var floor = gameplay.Find("StatuePedestalCollider");
            if (floor == null)
            {
                floor = new GameObject("StatuePedestalCollider").transform;
                floor.SetParent(gameplay, false);
            }
            floor.gameObject.layer = LayerMask.NameToLayer("Ground");
            floor.localScale = Vector3.one;
            floor.SetPositionAndRotation(pedestal.TransformPoint(center), pedestal.rotation);
            var box = floor.GetComponent<BoxCollider>();
            if (box == null) box = floor.gameObject.AddComponent<BoxCollider>();
            box.enabled = true;
            box.isTrigger = false;
            box.center = Vector3.zero;
            box.size = new Vector3(bounds.size.x * Mathf.Abs(scale.x), thickness,
                bounds.size.z * Mathf.Abs(scale.z));
        }

        private static void EnsureFireSantaBase(GameObject fireMap)
        {
            EnsureFirePropCollisions(fireMap);
            Transform existing = fireMap.transform.Find("Fire_DepositZone");
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject("Fire_DepositZone");
                go.transform.SetParent(fireMap.transform, false);
            }

            go.SetActive(true);
            go.transform.position = FireDepositOrigin;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            EditorUtility.SetDirty(go.transform);

            var box = go.GetComponent<BoxCollider>() ?? go.AddComponent<BoxCollider>();
            box.enabled = true;
            box.isTrigger = true;
            box.center = FireDepositBoxCenter;
            box.size = FireDepositBoxSize;
            EditorUtility.SetDirty(box);

            var santaBase = go.GetComponent<SantaBase>() ?? go.AddComponent<SantaBase>();
            var bso = new SerializedObject(santaBase);
            bso.FindProperty("mapId").intValue = (int)MapId.Arena;
            bso.FindProperty("depositZone").objectReferenceValue = box;
            bso.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(santaBase);

            var sbs = UnityEngine.Object.FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);
            if (sbs != null)
            {
                var so = new SerializedObject(sbs);
                var list = so.FindProperty("santaBaseList");
                var keep = new List<SantaBase>();
                for (int i = 0; i < list.arraySize; i++)
                {
                    var b = list.GetArrayElementAtIndex(i).objectReferenceValue as SantaBase;
                    if (b != null && b != santaBase && !keep.Contains(b))
                        keep.Add(b);
                }
                keep.Add(santaBase);
                list.arraySize = keep.Count;
                for (int i = 0; i < keep.Count; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(sbs);
            }
        }

        private static void WireFallRespawnZone(GameObject target, Transform safeRespawn)
        {
            var zone = target.GetComponent<FallRespawnZone>() ?? target.AddComponent<FallRespawnZone>();
            var so = new SerializedObject(zone);
            so.FindProperty("respawnPoint").objectReferenceValue = safeRespawn;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(zone);
        }

        private static bool RunValidation(
            ServerMapController mapCtrl,
            GameObject winterMap,
            GameObject fireMap,
            MapSpawnPoints winterSpawns,
            MapSpawnPoints fireSpawns,
            MapGiftSpawnPoints winterGifts,
            MapGiftSpawnPoints fireGifts)
        {
            var sb = new StringBuilder();
            int passed = 0, failed = 0;

            void Check(string label, bool ok, string detail)
            {
                if (ok) passed++; else failed++;
                sb.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {label}: {detail}");
            }

            // 1. Missing script check on Bootstrap scene
            int missingScripts = 0;
            foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);
            }
            Check("Bootstrap.unity Missing Scripts", missingScripts == 0, $"MissingScripts={missingScripts}");

            // 2. MapId enum compatibility
            Check("MapId Compatibility", (int)MapId.Winter == 1 && (int)MapId.Arena == 2,
                $"Winter={(int)MapId.Winter}, Arena={(int)MapId.Arena}");

            // 3. Activate Winter & validate
            bool wAct = mapCtrl.ActivateMap(MapId.Winter);
            Check("ActivateMap(Winter=1)", wAct && winterMap.activeSelf && !fireMap.activeSelf,
                $"ActiveMapId={mapCtrl.ActiveMapId}, WinterActive={winterMap.activeSelf}, FireActive={fireMap.activeSelf}");

            int winterColliders = winterMap.GetComponentsInChildren<Collider>(true).Length;
            Check("Winter Collision Geometry", winterColliders > 50, $"Colliders={winterColliders}");

            int wPlayerOk = ValidatePoints("WinterPlayer", winterSpawns.FfaSpawnPoints, WinterPlayerSpawns, sb, checkGround: true, minClearance: 0.95f);
            Check("Winter Player Spawns (4/4, +1m above snow)", wPlayerOk == 4 && winterSpawns.TeamASpawnPoints.Length == 2 && winterSpawns.TeamBSpawnPoints.Length == 2,
                $"Matched={wPlayerOk}/4, TeamA={winterSpawns.TeamASpawnPoints.Length}, TeamB={winterSpawns.TeamBSpawnPoints.Length}");

            int wCommonOk = ValidatePoints("WinterCommon", winterGifts.VillageGiftAnchors, WinterCommonAnchors, sb, checkGround: true, minClearance: 0.80f);
            int wValOk = ValidatePoints("WinterValuable", winterGifts.LakeGiftAnchors, WinterValuableAnchors, sb, checkGround: true, minClearance: 0.80f);
            float wSpecErr = Vector3.Distance(winterGifts.CaveSpecialGiftAnchor.position, WinterSpecialAnchor.Pos);
            bool wSpecGround = TryGetGroundClearance(winterGifts.CaveSpecialGiftAnchor.position, out float wSpecClr) && wSpecClr >= 0.80f;
            Check("Winter Gift Anchors (16/16, +1m above snow)", wCommonOk == 10 && wValOk == 5 && wSpecErr < 0.002f && wSpecGround,
                $"Common={wCommonOk}/10, Valuable={wValOk}/5, Special={winterGifts.CaveSpecialGiftAnchor.name}@{winterGifts.CaveSpecialGiftAnchor.position:F3} (err={wSpecErr:F4}m, clr={wSpecClr:F3}m)");

            // Winter Hazards
            var wLake = FindChildByName(winterMap.transform, "Lake_Fall_Reset_Trigger");
            var wOob = FindChildByName(winterMap.transform, "World_OutOfBounds_Trigger");
            bool wHazOk = ValidateHazard(wLake, new Vector3(13.700f, -2.200f, 64.000f), WinterPlayerSpawns[0].Pos) &&
                          ValidateHazard(wOob, Vector3.zero, WinterPlayerSpawns[0].Pos);
            Check("Winter Hazards & SafeRespawn", wHazOk,
                $"LakeFound={wLake != null}, OOBFound={wOob != null}");

            // 4. Activate Fire & validate
            bool fAct = mapCtrl.ActivateMap(MapId.Arena);
            Check("ActivateMap(Arena/Fire=2)", fAct && fireMap.activeSelf && !winterMap.activeSelf,
                $"ActiveMapId={mapCtrl.ActiveMapId}, WinterActive={winterMap.activeSelf}, FireActive={fireMap.activeSelf}");

            int fireColliders = fireMap.GetComponentsInChildren<Collider>(true).Length;
            Check("Fire Collision Geometry", fireColliders > 20, $"Colliders={fireColliders}");

            int fPlayerOk = ValidatePoints("FirePlayer", fireSpawns.FfaSpawnPoints, FirePlayerSpawns, sb, checkGround: true);
            Check("Fire Player Spawns (4/4)", fPlayerOk == 4 && fireSpawns.TeamASpawnPoints.Length == 2 && fireSpawns.TeamBSpawnPoints.Length == 2,
                $"Matched={fPlayerOk}/4, TeamA={fireSpawns.TeamASpawnPoints.Length}, TeamB={fireSpawns.TeamBSpawnPoints.Length}");

            int fCommonOk = ValidatePoints("FireCommon", fireGifts.VillageGiftAnchors, FireCommonAnchors, sb, checkGround: true);
            int fValOk = ValidatePoints("FireValuable", fireGifts.LakeGiftAnchors, FireValuableAnchors, sb, checkGround: true);
            float fSpecErr = Vector3.Distance(fireGifts.CaveSpecialGiftAnchor.position, FireSpecialAnchor.Pos);
            bool fSpecGround = HasGroundBelow(fireGifts.CaveSpecialGiftAnchor.position);
            Check("Fire Gift Anchors (13/13)", fCommonOk == 8 && fValOk == 4 && fSpecErr < 0.002f && fSpecGround,
                $"Common={fCommonOk}/8, Valuable={fValOk}/4, Special={fireGifts.CaveSpecialGiftAnchor.name}@{fireGifts.CaveSpecialGiftAnchor.position:F3} (err={fSpecErr:F4}m, ground={fSpecGround})");

            // Fire Prefab GS_FIRE_* world positions (no stale scene overrides)
            int fPrefabSpawnsOk = ValidateFirePrefabSpawnsInScene(fireMap, sb);
            Check("Fire Prefab GS_FIRE_* World Coords (13/13)", fPrefabSpawnsOk == 13,
                $"Matched={fPrefabSpawnsOk}/13");

            // Fire statue platform and landing surfaces
            bool fStepsOk = ValidateFireStatueSteps(fireMap, sb);
            Check("Fire statue platform landings", fStepsOk,
                $"Validated={fStepsOk}");

            // Fire Hazards
            var fLava = FindChildByName(fireMap.transform, "Lava_Hazard_Trigger");
            var fOob = FindChildByName(fireMap.transform, "World_OutOfBounds_Trigger");
            bool fHazOk = ValidateHazard(fLava, FireLavaPosition, FirePlayerSpawns[0].Pos) &&
                          Vector3.Distance(fLava.GetComponent<BoxCollider>().size, FireLavaSize) < 0.01f &&
                          ValidateHazard(fOob, new Vector3(125.000f, -15.000f, 5.000f), FirePlayerSpawns[0].Pos);
            Check("Fire Hazards & SafeRespawn", fHazOk,
                $"LavaFound={fLava != null}, OOBFound={fOob != null}");

            // Fire SantaBase config & statue deposit check
            var sbs = UnityEngine.Object.FindFirstObjectByType<SantaBaseSystem>(FindObjectsInactive.Include);
            var fireDepositTr = fireMap.transform.Find("Fire_DepositZone");
            var fireDepositBox = fireDepositTr != null ? fireDepositTr.GetComponent<BoxCollider>() : null;
            var fireDepositBase = fireDepositTr != null ? fireDepositTr.GetComponent<SantaBase>() : null;
            bool fireDepCfgOk = fireDepositTr != null && fireDepositBox != null && fireDepositBase != null &&
                                Vector3.Distance(fireDepositTr.position, FireDepositOrigin) < 0.002f &&
                                fireDepositBox.isTrigger &&
                                Vector3.Distance(fireDepositBox.size, FireDepositBoxSize) < 0.002f &&
                                Vector3.Distance(fireDepositBox.center, FireDepositBoxCenter) < 0.002f &&
                                fireDepositBase.MapId == MapId.Arena;
            bool fireDepFind = sbs != null &&
                               sbs.TryFindBase(FireDepositOrigin + Vector3.up, out var foundFireBase) &&
                               foundFireBase == fireDepositBase;
            Check("Fire SantaBase Config & Deposit", fireDepCfgOk && fireDepFind,
                $"ConfigOk={fireDepCfgOk}, TryFindBase={fireDepFind}, Pos={(fireDepositTr != null ? fireDepositTr.position.ToString("F3") : "null")}");

            // Fire 4-jump ascent -> statue deposit -> descent simulation
            bool fJumpSimOk = ValidateFireStatueJumpAndDepositSimulation(fireMap, sbs, fireDepositBase, sb);
            Check("Fire 4-Jump Ascent, Deposit & Descent", fJumpSimOk,
                $"SimulationPassed={fJumpSimOk}");

            // Switch back to Winter & verify Winter spawns + SantaBase isolation
            mapCtrl.ActivateMap(MapId.Winter);
            bool winterSwitchOk = mapCtrl.ActiveMapId == MapId.Winter &&
                                  mapCtrl.ActiveSpawnPoints == winterSpawns &&
                                  mapCtrl.ActiveGiftSpawnPoints == winterGifts;
            bool winterDep = sbs != null && sbs.TryFindBase(new Vector3(13.67f, 20.81f, 128.30f), out var foundWinterBase) &&
                             foundWinterBase != null && foundWinterBase.MapId == MapId.Winter;
            bool fireRejectedInWinter = sbs != null && !sbs.TryFindBase(FireDepositOrigin + Vector3.up, out _);
            Check("Winter Switch & SantaBase Isolation", winterSwitchOk && winterDep && fireRejectedInWinter,
                $"SwitchOk={winterSwitchOk}, WinterDeposit={winterDep}, FireRejectedInWinter={fireRejectedInWinter}");

            sb.Insert(0, $"=== TROLL ARENA SERVER 2MAP SYNC VALIDATION ===\nSummary: {passed}/{passed + failed} PASSED (Failed={failed})\n\n");
            Directory.CreateDirectory(Path.GetDirectoryName(ReportRelativePath));
            File.WriteAllText(ReportRelativePath, sb.ToString());
            Debug.Log(sb.ToString());
            return failed == 0;
        }

        private static int ValidateFirePrefabSpawnsInScene(GameObject fireMap, StringBuilder sb)
        {
            Transform gameplay = FindChildByName(fireMap.transform, "_GAMEPLAY");
            if (gameplay == null)
            {
                sb.AppendLine("  [MISMATCH] Fire_Map missing _GAMEPLAY");
                return 0;
            }

            var targetMap = AllFireGiftAnchors().ToDictionary(x => x.Name, x => x.Pos, StringComparer.Ordinal);
            var sceneTransforms = gameplay.GetComponentsInChildren<Transform>(true)
                .Where(t => targetMap.ContainsKey(t.name))
                .ToDictionary(t => t.name, t => t, StringComparer.Ordinal);

            int ok = 0;
            foreach (var kv in targetMap)
            {
                if (!sceneTransforms.TryGetValue(kv.Key, out Transform tr))
                {
                    sb.AppendLine($"  [MISMATCH] Fire_Map._GAMEPLAY missing {kv.Key}");
                    continue;
                }
                float err = Vector3.Distance(tr.position, kv.Value);
                if (err < 0.002f)
                {
                    ok++;
                }
                else
                {
                    sb.AppendLine($"  [MISMATCH] Fire_Map._GAMEPLAY/{kv.Key}: world={tr.position:F4}, expected={kv.Value:F4}, err={err:F4}m");
                }
            }
            return ok;
        }

        private static bool ValidateFireStatueSteps(GameObject fireMap, StringBuilder sb)
        {
            Transform gameplay = FindChildByName(fireMap.transform, "_GAMEPLAY");
            Transform steps = gameplay != null ? gameplay.Find("Statue_JumpSteps") : null;
            if (steps == null)
            {
                sb.AppendLine("  [MISMATCH] Fire_Map._GAMEPLAY missing Statue_JumpSteps");
                return false;
            }

            Transform platforms = steps.Find("FireJumpPlatforms");
            if (platforms == null || platforms.childCount != 16)
                return false;

            if (platforms.localPosition.sqrMagnitude > 0.000001f ||
                Quaternion.Angle(platforms.localRotation, Quaternion.identity) > 0.01f ||
                (platforms.localScale - Vector3.one).sqrMagnitude > 0.000001f)
            {
                sb.AppendLine($"  [MISMATCH] FireJumpPlatforms must use identity local transform, " +
                    $"position={platforms.localPosition:F3}, scale={platforms.localScale:F3}");
                return false;
            }

            foreach (Transform platform in platforms)
            {
                var surface = platform.GetComponent<MeshCollider>();
                if (surface == null || !surface.enabled || surface.isTrigger || surface.sharedMesh == null)
                    return false;
                Vector3 landing = platform.position;
                var ray = new Ray(landing + Vector3.up, Vector3.down);
                if (!surface.Raycast(ray, out RaycastHit hit, 2f) ||
                    Mathf.Abs(hit.point.y - landing.y) > 0.25f || hit.normal.y < 0.85f)
                {
                    sb.AppendLine($"  [MISMATCH] Unusable platform landing at {landing:F2}");
                    return false;
                }
            }
            return true;
        }

        private static bool ValidateFireStatueJumpAndDepositSimulation(
            GameObject fireMap,
            SantaBaseSystem sbs,
            SantaBase expectedArenaBase,
            StringBuilder sb)
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkPlayerPrefabPath);
            if (playerPrefab == null)
            {
                sb.AppendLine($"  [FAIL] Missing NetworkPlayer prefab at {NetworkPlayerPrefabPath}");
                return false;
            }

            var probe = new GameObject("ServerStatueJumpProbe") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var controller = probe.AddComponent<CharacterController>();
                var movement = probe.AddComponent<PlayerMovementSimulation>();
                EditorUtility.CopySerialized(playerPrefab.GetComponent<CharacterController>(), controller);
                EditorUtility.CopySerialized(playerPrefab.GetComponent<PlayerMovementSimulation>(), movement);
                typeof(PlayerMovementSimulation).GetMethod("Awake",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(movement, null);

                probe.transform.position = new Vector3(122.69f, 20.00f, 15.96f);
                Physics.SyncTransforms();

                const float tick = MovementConstants.TickDeltaTime;
                for (int frame = 0; frame < 45; frame++)
                    movement.Simulate(Vector2.zero, tick);

                if (!movement.IsGrounded)
                {
                    sb.AppendLine("  [FAIL] Statue jump probe failed to ground on plaza.");
                    return false;
                }

                Vector3 FeetPosition() => probe.transform.position - Vector3.up * (controller.height / 2f);
                Vector3 plaza = FeetPosition();

                void MoveTo(Vector3 target, int frames, bool jump = false)
                {
                    for (int frame = 0; frame < frames; frame++)
                    {
                        Vector3 delta = target - probe.transform.position;
                        Vector2 direction = new Vector2(delta.x, delta.z) / (5f * tick);
                        movement.Simulate(Vector2.ClampMagnitude(direction, 1f), tick, 1f, jump && frame == 0);
                    }
                }

                var landings = FireStatueStepTops.Concat(new[] { new Vector3(136.15f, 23.35f, 8.89f) }).ToArray();
                for (int i = 0; i < landings.Length; i++)
                {
                    Vector3 landing = landings[i];
                    MoveTo(landing, 90, jump: true);
                    Vector3 feet = FeetPosition();
                    if (!movement.IsGrounded || Mathf.Abs(feet.y - landing.y) > 0.25f ||
                        Vector2.Distance(new Vector2(feet.x, feet.z), new Vector2(landing.x, landing.z)) > 0.45f)
                    {
                        sb.AppendLine($"  [FAIL] Jump {i + 1} missed {landing:F2}, feet={feet:F2}, grounded={movement.IsGrounded}");
                        return false;
                    }
                    sb.AppendLine($"  [OK] Jump {i + 1} landed at {feet:F2}");
                }

                Vector3[] walkPoints =
                {
                    new Vector3(138.85f, 23.35f, 8.20f),
                    new Vector3(135.3f, 23.35f, 13.9f),
                    FireDepositOrigin,
                };
                foreach (Vector3 waypoint in walkPoints)
                    MoveTo(waypoint, 140);

                var depositZone = fireMap.transform.Find("Fire_DepositZone");
                var depositBox = depositZone != null ? depositZone.GetComponent<BoxCollider>() : null;
                bool insideBounds = depositBox != null && depositBox.bounds.Contains(probe.transform.position);
                bool foundBase = sbs != null && sbs.TryFindBase(probe.transform.position, out var arenaBase) && arenaBase == expectedArenaBase;
                if (!movement.IsGrounded || !insideBounds || !foundBase)
                {
                    sb.AppendLine($"  [FAIL] Deposit walk check failed at {probe.transform.position:F2} (grounded={movement.IsGrounded}, inBounds={insideBounds}, foundBase={foundBase})");
                    return false;
                }
                sb.AppendLine($"  [OK] Reached Fire_DepositZone at {probe.transform.position:F2} (inBounds={insideBounds}, TryFindBase={foundBase})");

                foreach (Vector3 waypoint in walkPoints.Take(2).Reverse().Concat(landings.Reverse()).Append(plaza))
                    MoveTo(waypoint, 140);

                Vector3 returnFeet = FeetPosition();
                if (!movement.IsGrounded || Vector3.Distance(returnFeet, plaza) > 0.4f)
                {
                    sb.AppendLine($"  [FAIL] Could not descend to plaza: returnFeet={returnFeet:F2}, plaza={plaza:F2}");
                    return false;
                }
                sb.AppendLine($"  [OK] Descended back to plaza at {returnFeet:F2}");
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        private static int ValidatePoints(string group, Transform[] actual, (string Name, Vector3 Pos)[] expected, StringBuilder sb, bool checkGround, float minClearance = float.NegativeInfinity)
        {
            if (actual == null || actual.Length != expected.Length)
            {
                sb.AppendLine($"  [DETAIL] {group} length mismatch: actual={actual?.Length ?? 0}, expected={expected.Length}");
                return 0;
            }
            int okCount = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                if (actual[i] == null) continue;
                float err = Vector3.Distance(actual[i].position, expected[i].Pos);
                float clr = float.NaN;
                bool ground = !checkGround || (TryGetGroundClearance(actual[i].position, out clr) && clr >= minClearance);
                if (err < 0.002f && ground)
                {
                    okCount++;
                }
                else
                {
                    sb.AppendLine($"  [MISMATCH] {group}[{i}] {expected[i].Name}: actual={actual[i].position:F3}, expected={expected[i].Pos:F3}, err={err:F4}m, ground={ground}, clr={clr:F3}m (min={minClearance:F2}m)");
                }
            }
            return okCount;
        }

        private static bool TryGetGroundClearance(Vector3 pos, out float clearance)
        {
            if (Physics.Raycast(pos + Vector3.up * 2.0f, Vector3.down, out RaycastHit hit, 10.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                clearance = pos.y - hit.point.y;
                return true;
            }
            clearance = float.NaN;
            return false;
        }

        private static bool HasGroundBelow(Vector3 pos)
        {
            return TryGetGroundClearance(pos, out _);
        }

        private static bool ValidateHazard(Transform tr, Vector3 expectedPos, Vector3 expectedSafeRespawn)
        {
            if (tr == null) return false;
            if (Vector3.Distance(tr.position, expectedPos) > 0.01f) return false;
            var box = tr.GetComponent<BoxCollider>();
            if (box == null || !box.isTrigger) return false;
            var zone = tr.GetComponent<FallRespawnZone>();
            if (zone == null || zone.RespawnPoint == null) return false;
            return Vector3.Distance(zone.RespawnPoint.position, expectedSafeRespawn) < 0.01f;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == name) return tr;
            }
            return null;
        }

        private static Transform[] CreateAnchors(Transform parent, (string Name, Vector3 Pos)[] list)
        {
            var result = new Transform[list.Length];
            for (int i = 0; i < list.Length; i++)
                result[i] = CreateAnchor(parent, list[i].Name, list[i].Pos);
            return result;
        }

        private static Transform CreateAnchor(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go.transform;
        }

        private static void SetTransformArray(SerializedProperty prop, Transform[] values)
        {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
