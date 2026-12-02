#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Photon.Pun;
using TMPro;
using UnityEngine;

namespace TruckStorage;

[BepInPlugin("com.moongetsu.truckstorage", "TruckStorage", "1.2.1")]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log = null!;
    internal static Plugin Instance = null!;
    internal static readonly List<SavedValuable> StoredValuables = new();
    private static bool _capturedThisLevel;

    // [General]
    internal static ConfigEntry<bool> EnableMod = null!;
    internal static ConfigEntry<bool> ShowStorageZone = null!;
    internal static ConfigEntry<bool> RequireStorageZone = null!;
    internal static ConfigEntry<bool> PersistAcrossSaves = null!;
    internal static ConfigEntry<bool> ClearOnGameOver = null!;
    internal static ConfigEntry<int> MaxStoredItems = null!;
    internal static ConfigEntry<bool> AllowOrbs = null!;
    internal static ConfigEntry<bool> AllowValuables = null!;
    internal static ConfigEntry<float> ValueRetentionMultiplier = null!;

    // [Protection]
    internal static ConfigEntry<bool> IndestructibleInTray = null!;
    internal static ConfigEntry<bool> IndestructibleInEntireTruck = null!;
    internal static ConfigEntry<bool> ZeroVelocityOnSpawn = null!;
    internal static ConfigEntry<float> SpawnHeightOffset = null!;
    internal static ConfigEntry<float> SpawnDelaySeconds = null!;

    // [Display]
    internal static ConfigEntry<bool> ShowValueDisplay = null!;
    internal static ConfigEntry<float> DisplayUpdateInterval = null!;
    internal static ConfigEntry<bool> DisplayShowItemCount = null!;
    internal static ConfigEntry<float> DisplayFontSizeMin = null!;
    internal static ConfigEntry<float> DisplayFontSizeMax = null!;
    internal static ConfigEntry<string> DisplayDollarColorHex = null!;

    // [Appearance]
    internal static ConfigEntry<float> RustIntensity = null!;
    internal static ConfigEntry<float> GrimeIntensity = null!;
    internal static ConfigEntry<float> Glossiness = null!;
    internal static ConfigEntry<float> Metallic = null!;
    internal static ConfigEntry<bool> PixelatedTexture = null!;
    internal static ConfigEntry<bool> EnableSolidRails = null!;

    // [Placement]
    internal static ConfigEntry<Vector3> ZoneLocalOffset = null!;
    internal static ConfigEntry<float> ZoneLocalRotationY = null!;
    internal static ConfigEntry<Vector3> ZoneVisualScale = null!;
    internal static ConfigEntry<Vector3> ZoneSize = null!;

    // [Hotkeys]
    internal static ConfigEntry<bool> EnablePlacementHotkeys = null!;
    internal static ConfigEntry<KeyCode> MoveTrayKey = null!;
    internal static ConfigEntry<KeyCode> RotateTrayKey = null!;
    internal static ConfigEntry<bool> EnableDevTestHotkeys = null!;
    internal static ConfigEntry<KeyCode> SpawnTestOrbKey = null!;
    internal static ConfigEntry<KeyCode> SkipLevelKey = null!;

    private static TextMeshPro? _valueDisplayText;
    private static bool _displayStyledFromExtraction;
    private static float _displayUpdateTimer;

    private static readonly FieldInfo? FldRoomVolumeCheck = AccessTools.Field(typeof(ValuableObject), "roomVolumeCheck");
    private static readonly FieldInfo? FldInTruck = AccessTools.Field(typeof(RoomVolumeCheck), "inTruck");
    private static readonly FieldInfo? FldDollarValueCurrent = AccessTools.Field(typeof(ValuableObject), "dollarValueCurrent");
    private static readonly FieldInfo? FldDollarValueOverride = AccessTools.Field(typeof(ValuableObject), "dollarValueOverride");
    private static readonly FieldInfo? FldSaveFileCurrent = AccessTools.Field(typeof(StatsManager), "saveFileCurrent");

    private void Awake()
    {
        Instance = this;
        Log = Logger;

        // [General]
        EnableMod = Config.Bind("General", "EnableMod", true,
            "Master switch for TruckStorage.");
        ShowStorageZone = Config.Bind("General", "ShowStorageZone", true,
            "Show the 3D storage tray inside the truck.");
        RequireStorageZone = Config.Bind("General", "RequireStorageZone", false,
            "If true, only valuables placed inside the 3D storage tray are saved. If false, anything inside the truck is saved.");
        PersistAcrossSaves = Config.Bind("General", "PersistAcrossSaves", true,
            "Save and load stored truck items to disk (truck_storage.json) per save slot.");
        ClearOnGameOver = Config.Bind("General", "ClearOnGameOver", true,
            "Clear stored truck items when entering the Arena / Game Over.");
        MaxStoredItems = Config.Bind("General", "MaxStoredItems", 0,
            new ConfigDescription("Maximum number of items saved per transition (0 = unlimited, keeps highest value first).",
                new AcceptableValueRange<int>(0, 100)));
        AllowOrbs = Config.Bind("General", "AllowOrbs", true,
            "Allow enemy orbs (Enemy Valuable) to be saved in the truck.");
        AllowValuables = Config.Bind("General", "AllowValuables", true,
            "Allow regular map valuables to be saved in the truck.");
        ValueRetentionMultiplier = Config.Bind("General", "ValueRetentionMultiplier", 1.0f,
            new ConfigDescription("Multiplier applied to saved item values on restore (1.0 = 100%, <1.0 = storage tax, >1.0 = bonus).",
                new AcceptableValueRange<float>(0.1f, 2.0f)));

        // [Protection]
        IndestructibleInTray = Config.Bind("Protection", "IndestructibleInTray", true,
            "Prevent valuables and orbs from breaking or losing value while inside the 3D storage tray.");
        IndestructibleInEntireTruck = Config.Bind("Protection", "IndestructibleInEntireTruck", false,
            "Prevent valuables and orbs from breaking anywhere inside the truck.");
        ZeroVelocityOnSpawn = Config.Bind("Protection", "ZeroVelocityOnSpawn", true,
            "Zero out linear and angular velocity when restoring items so they settle cleanly.");
        SpawnHeightOffset = Config.Bind("Protection", "SpawnHeightOffset", 0.05f,
            new ConfigDescription("Vertical height offset (meters) when restoring items onto the tray.",
                new AcceptableValueRange<float>(0f, 0.5f)));
        SpawnDelaySeconds = Config.Bind("Protection", "SpawnDelaySeconds", 0.6f,
            new ConfigDescription("Delay (seconds) after level generation before restoring stored items.",
                new AcceptableValueRange<float>(0.1f, 3.0f)));

        // [Display]
        ShowValueDisplay = Config.Bind("Display", "ShowValueDisplay", true,
            "Show the live Extraction-style $ readout on the tray display.");
        DisplayUpdateInterval = Config.Bind("Display", "DisplayUpdateInterval", 0.25f,
            new ConfigDescription("How often (seconds) the live $ display refreshes.",
                new AcceptableValueRange<float>(0.05f, 2.0f)));
        DisplayShowItemCount = Config.Bind("Display", "DisplayShowItemCount", false,
            "Also show the number of items in the tray on the display (e.g. $12,500 (5)).");
        DisplayFontSizeMin = Config.Bind("Display", "DisplayFontSizeMin", 0.6f,
            new ConfigDescription("Minimum auto-size font scale for the $ display.",
                new AcceptableValueRange<float>(0.2f, 2.0f)));
        DisplayFontSizeMax = Config.Bind("Display", "DisplayFontSizeMax", 1.6f,
            new ConfigDescription("Maximum auto-size font scale for the $ display.",
                new AcceptableValueRange<float>(0.4f, 3.0f)));
        DisplayDollarColorHex = Config.Bind("Display", "DisplayDollarColorHex", "#bd4300",
            "Hex color for the '$' symbol on the display (default #bd4300 matches ExtractionPoint).");

        // [Appearance]
        RustIntensity = Config.Bind("Appearance", "RustIntensity", 1.0f,
            new ConfigDescription("Rust intensity on the 3D tray (0 = clean metal, 1.5 = heavy rust).",
                new AcceptableValueRange<float>(0f, 1.5f)));
        GrimeIntensity = Config.Bind("Appearance", "GrimeIntensity", 1.0f,
            new ConfigDescription("Grime/dirt streak intensity on the 3D tray.",
                new AcceptableValueRange<float>(0f, 1.5f)));
        Glossiness = Config.Bind("Appearance", "Glossiness", 0.20f,
            new ConfigDescription("Surface glossiness (0 = fully matte, 1 = glossy).",
                new AcceptableValueRange<float>(0f, 1f)));
        Metallic = Config.Bind("Appearance", "Metallic", 0.30f,
            new ConfigDescription("Surface metallic strength.",
                new AcceptableValueRange<float>(0f, 1f)));
        PixelatedTexture = Config.Bind("Appearance", "PixelatedTexture", true,
            "Use crisp pixelated Point filtering to match R.E.P.O.'s art style.");
        EnableSolidRails = Config.Bind("Appearance", "EnableSolidRails", true,
            "Enable solid colliders on the 3 side guard rails so orbs cannot roll out.");

        // [Placement]
        ZoneLocalOffset = Config.Bind("Placement", "ZoneLocalOffset", new Vector3(-0.4367f, -1.5512f, -1.5808f),
            "Local offset of the 3D storage tray relative to TruckSafetySpawnPoint.");
        ZoneLocalRotationY = Config.Bind("Placement", "ZoneLocalRotationY", 0f,
            new ConfigDescription("Y rotation (degrees) of the 3D storage tray inside the truck.",
                new AcceptableValueRange<float>(0f, 360f)));
        ZoneVisualScale = Config.Bind("Placement", "ZoneVisualScale", Vector3.one,
            "Scale (width, height, depth) of the 3D storage tray.");
        ZoneSize = Config.Bind("Placement", "ZoneSize", new Vector3(1.75f, 1.4f, 1.05f),
            "Size (width, height, depth) of the 3D storage zone.");

        // [Hotkeys]
        EnablePlacementHotkeys = Config.Bind("Hotkeys", "EnablePlacementHotkeys", false,
            "Enable in-game hotkeys to move and rotate the 3D tray.");
        MoveTrayKey = Config.Bind("Hotkeys", "MoveTrayKey", KeyCode.F8,
            "Hotkey to move the 3D tray to your current position.");
        RotateTrayKey = Config.Bind("Hotkeys", "RotateTrayKey", KeyCode.F9,
            "Hotkey to rotate the 3D tray by 90 degrees.");
        EnableDevTestHotkeys = Config.Bind("Hotkeys", "EnableDevTestHotkeys", false,
            "Enable dev test hotkeys (spawn test orb / skip level).");
        SpawnTestOrbKey = Config.Bind("Hotkeys", "SpawnTestOrbKey", KeyCode.F6,
            "Hotkey to spawn a test orb on the tray.");
        SkipLevelKey = Config.Bind("Hotkeys", "SkipLevelKey", KeyCode.F7,
            "Hotkey to skip to the next shop/level.");

        // Live REPOConfig transform updates
        ZoneLocalOffset.SettingChanged += (_, _) => ApplyLiveTrayTransform();
        ZoneLocalRotationY.SettingChanged += (_, _) => ApplyLiveTrayTransform();
        ZoneVisualScale.SettingChanged += (_, _) => ApplyLiveTrayTransform();

        new Harmony("com.moongetsu.truckstorage").PatchAll();
        Log.LogInfo("TruckStorage 1.2.0 loaded.");
    }

    private static void ApplyLiveTrayTransform()
    {
        if (TruckSafetySpawnPoint.instance == null) return;
        var tray = TruckSafetySpawnPoint.instance.transform.Find("TruckStorageZoneVisual");
        if (tray == null) return;
        tray.localPosition = ZoneLocalOffset.Value;
        tray.localRotation = Quaternion.Euler(0f, ZoneLocalRotationY.Value, 0f);
        tray.localScale = ZoneVisualScale.Value;
    }

    internal static void ResetCaptureFlag() => _capturedThisLevel = false;

    private void Update()
    {
        if (!EnableMod.Value)
            return;

        if (EnableDevTestHotkeys.Value && SemiFunc.IsMasterClientOrSingleplayer() && Input.GetKeyDown(SkipLevelKey.Value) && RunManager.instance != null)
        {
            Log.LogInfo("[DevTest] Triggering ChangeLevel(true, false, Normal)...");
            RunManager.instance.ChangeLevel(true, false, RunManager.ChangeLevelType.Normal);
            return;
        }

        if (TruckSafetySpawnPoint.instance == null)
            return;
        var truck = TruckSafetySpawnPoint.instance.transform;
        var tray = truck.Find("TruckStorageZoneVisual");
        if (tray == null)
            return;

        // Live $ value display update
        if (ShowValueDisplay.Value && _valueDisplayText != null)
        {
            if (!_displayStyledFromExtraction)
                TryApplyExtractionStyle(_valueDisplayText);

            _displayUpdateTimer -= Time.deltaTime;
            if (_displayUpdateTimer <= 0f)
            {
                _displayUpdateTimer = DisplayUpdateInterval.Value;
                int total = 0;
                int count = 0;
                var all = FindObjectsByType<ValuableObject>(FindObjectsSortMode.None);
                foreach (var vo in all)
                {
                    if (vo == null || !vo.gameObject.activeInHierarchy) continue;
                    if (IsInsideStorageZone(truck.InverseTransformPoint(vo.transform.position)))
                    {
                        float v = FldDollarValueCurrent != null ? (float)FldDollarValueCurrent.GetValue(vo) : 0f;
                        total += Mathf.RoundToInt(v);
                        count++;
                    }
                }
                string hex = string.IsNullOrWhiteSpace(DisplayDollarColorHex.Value) ? "#bd4300" : DisplayDollarColorHex.Value.Trim();
                string formatted = $"<color={hex}>$</color>" + SemiFunc.DollarGetString(Mathf.Max(0, total));
                if (DisplayShowItemCount.Value)
                    formatted += $" ({count})";
                _valueDisplayText.fontSizeMin = Mathf.Min(DisplayFontSizeMin.Value, DisplayFontSizeMax.Value);
                _valueDisplayText.fontSizeMax = DisplayFontSizeMax.Value;
                _valueDisplayText.text = formatted;
            }
        }

        if (EnablePlacementHotkeys.Value)
        {
            if (Input.GetKeyDown(MoveTrayKey.Value) && PlayerAvatar.instance != null)
            {
                Vector3 lp = truck.InverseTransformPoint(PlayerAvatar.instance.transform.position);
                lp.y = GetTruckFloorLocalY(truck, lp.y);
                tray.localPosition = lp;
                ZoneLocalOffset.Value = lp;
                Config.Save();
                Log.LogInfo($"Moved TruckStorage tray to local={lp} (saved to config)");
            }
            else if (Input.GetKeyDown(RotateTrayKey.Value))
            {
                float rot = (ZoneLocalRotationY.Value + 90f) % 360f;
                tray.localRotation = Quaternion.Euler(0f, rot, 0f);
                ZoneLocalRotationY.Value = rot;
                Config.Save();
                Log.LogInfo($"Rotated TruckStorage tray to Y={rot} (saved to config)");
            }
        }

        if (EnableDevTestHotkeys.Value && SemiFunc.IsMasterClientOrSingleplayer() && Input.GetKeyDown(SpawnTestOrbKey.Value)
            && AssetManager.instance != null && AssetManager.instance.enemyValuableSmall != null)
        {
            Vector3 pos = tray.position + Vector3.up * 0.25f;
            if (SemiFunc.IsMultiplayer())
                PhotonNetwork.InstantiateRoomObject("Valuables/" + AssetManager.instance.enemyValuableSmall.name, pos, Quaternion.identity);
            else
                Instantiate(AssetManager.instance.enemyValuableSmall, pos, Quaternion.identity);
            Log.LogInfo($"[DevTest] Spawned test orb on tray at {pos}");
        }
    }

    [Serializable]
    internal class SavedValuable
    {
        public string PrefabName = "";
        public float PosX, PosY, PosZ;
        public float RotX, RotY, RotZ, RotW;
        public float DollarValue;

        public Vector3 LocalPos => new(PosX, PosY, PosZ);
        public Quaternion LocalRot => new(RotX, RotY, RotZ, RotW);
    }

    [Serializable]
    private class StorageSaveData
    {
        public List<SavedValuable> Items = new();
    }

    private static bool IsPlayableLevel()
    {
        return RunManager.instance != null
            && SemiFunc.RunIsLevel()
            && !SemiFunc.RunIsShop()
            && !SemiFunc.RunIsLobby()
            && !SemiFunc.RunIsArena();
    }

    internal static void CaptureTruckValuables()
    {
        if (!EnableMod.Value || _capturedThisLevel)
            return;
        if (!SemiFunc.IsMasterClientOrSingleplayer() || !IsPlayableLevel())
            return;
        if (TruckSafetySpawnPoint.instance == null)
            return;

        _capturedThisLevel = true;
        var truck = TruckSafetySpawnPoint.instance.transform;

        var candidates = new List<SavedValuable>();
        var allValuables = FindObjectsByType<ValuableObject>(FindObjectsSortMode.None);
        foreach (var vo in allValuables)
        {
            if (vo == null || vo.gameObject == null || !vo.gameObject.activeInHierarchy)
                continue;

            string cleanName = vo.gameObject.name.Replace("(Clone)", "").Trim();
            bool isOrb = cleanName.IndexOf("Enemy Valuable", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isOrb && !AllowOrbs.Value) continue;
            if (!isOrb && !AllowValuables.Value) continue;

            Vector3 localPos = truck.InverseTransformPoint(vo.transform.position);
            bool inZone = IsInsideStorageZone(localPos);

            bool shouldSave;
            if (RequireStorageZone.Value)
            {
                shouldSave = inZone;
            }
            else
            {
                bool inTruckRoom = SemiFunc.GetRoomVolumeAtPosition(vo.transform.position, out RoomVolume rv, out _)
                                   && rv != null && rv.Truck;
                var rvc = FldRoomVolumeCheck?.GetValue(vo) as RoomVolumeCheck;
                bool inTruckFlag = rvc != null && FldInTruck != null && (bool)FldInTruck.GetValue(rvc);
                bool inTruckBounds = Mathf.Abs(localPos.x) <= 3.5f
                                  && localPos.y >= -2.5f && localPos.y <= 3.5f
                                  && Mathf.Abs(localPos.z) <= 6.5f;
                shouldSave = inTruckRoom || inTruckFlag || inZone || inTruckBounds;
            }

            if (!shouldSave)
                continue;

            float val = FldDollarValueCurrent != null ? (float)FldDollarValueCurrent.GetValue(vo) : 0f;
            Quaternion localRot = Quaternion.Inverse(truck.rotation) * vo.transform.rotation;

            candidates.Add(new SavedValuable
            {
                PrefabName = cleanName,
                PosX = localPos.x, PosY = localPos.y, PosZ = localPos.z,
                RotX = localRot.x, RotY = localRot.y, RotZ = localRot.z, RotW = localRot.w,
                DollarValue = val
            });
        }

        if (MaxStoredItems.Value > 0 && candidates.Count > MaxStoredItems.Value)
        {
            candidates.Sort((a, b) => b.DollarValue.CompareTo(a.DollarValue));
            candidates.RemoveRange(MaxStoredItems.Value, candidates.Count - MaxStoredItems.Value);
        }

        StoredValuables.Clear();
        StoredValuables.AddRange(candidates);
        foreach (var item in StoredValuables)
            Log.LogInfo($"  + Captured {item.PrefabName} (${item.DollarValue:0})");

        Log.LogInfo($"Captured {StoredValuables.Count} valuables/orbs inside the truck.");
        SaveToDisk(GetCurrentSaveFileName());
    }

    internal static bool IsInsideStorageZone(Vector3 localPos)
    {
        Vector3 center = ZoneLocalOffset.Value;
        Vector3 half = ZoneSize.Value * 0.5f;
        return Mathf.Abs(localPos.x - center.x) <= half.x
            && localPos.y >= center.y - 0.3f && localPos.y <= center.y + ZoneSize.Value.y
            && Mathf.Abs(localPos.z - center.z) <= half.z;
    }

    internal static bool IsProtectedInTruck(Vector3 worldPos)
    {
        if (!EnableMod.Value || TruckSafetySpawnPoint.instance == null)
            return false;
        if (!IndestructibleInTray.Value && !IndestructibleInEntireTruck.Value)
            return false;

        var truck = TruckSafetySpawnPoint.instance.transform;
        Vector3 localPos = truck.InverseTransformPoint(worldPos);
        if (IndestructibleInTray.Value && IsInsideStorageZone(localPos))
            return true;
        if (IndestructibleInEntireTruck.Value)
        {
            bool inTruckRoom = SemiFunc.GetRoomVolumeAtPosition(worldPos, out RoomVolume rv, out _) && rv != null && rv.Truck;
            if (inTruckRoom) return true;
        }
        return false;
    }

    internal static void OnLevelReady()
    {
        if (!EnableMod.Value)
            return;

        if (ClearOnGameOver.Value && SemiFunc.RunIsArena())
        {
            StoredValuables.Clear();
            SaveToDisk(GetCurrentSaveFileName());
            return;
        }

        if (!IsPlayableLevel())
            return;
        _capturedThisLevel = false;

        if (ShowStorageZone.Value)
            CreateStorageZoneVisual();

        if (!SemiFunc.IsMasterClientOrSingleplayer() || StoredValuables.Count == 0)
            return;

        Instance.StartCoroutine(SpawnRoutine());
    }

    private static void CreateStorageZoneVisual()
    {
        if (TruckSafetySpawnPoint.instance == null)
            return;
        var truck = TruckSafetySpawnPoint.instance.transform;
        if (truck.Find("TruckStorageZoneVisual") != null)
            return;

        var tray = ObjModelLoader.LoadEmbeddedTray(truck, "TruckStorageZoneVisual");
        if (tray == null)
        {
            Log.LogWarning("Failed to load embedded 3D tray model.");
            return;
        }

        tray.transform.SetParent(truck, false);

        Vector3 localPos = ZoneLocalOffset.Value;
        localPos.y = GetTruckFloorLocalY(truck, localPos.y);
        tray.transform.localPosition = localPos;
        tray.transform.localRotation = Quaternion.Euler(0f, ZoneLocalRotationY.Value, 0f);
        tray.transform.localScale = ZoneVisualScale.Value;

        // Solid base plate collider
        AddBoxCollider(tray, new Vector3(0f, 0.033f, 0f), new Vector3(1.75f, 0.067f, 1.05f));
        if (EnableSolidRails.Value)
        {
            AddBoxCollider(tray, new Vector3(0f, 0.18f, -0.47f), new Vector3(1.75f, 0.28f, 0.10f));
            AddBoxCollider(tray, new Vector3(-0.82f, 0.18f, 0f), new Vector3(0.10f, 0.28f, 1.05f));
            AddBoxCollider(tray, new Vector3(0.82f, 0.18f, 0f), new Vector3(0.10f, 0.28f, 1.05f));
        }

        if (ShowValueDisplay.Value)
            CreateValueDisplay(tray);
    }

    private static void CreateValueDisplay(GameObject tray)
    {
        var textObj = new GameObject("ValueDisplayText");
        textObj.transform.SetParent(tray.transform, false);
        textObj.transform.localPosition = new Vector3(0f, 0.62f, -0.425f);
        textObj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        textObj.transform.localScale = Vector3.one;

        var tmp = textObj.AddComponent<TextMeshPro>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 1.45f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = Mathf.Min(DisplayFontSizeMin.Value, DisplayFontSizeMax.Value);
        tmp.fontSizeMax = DisplayFontSizeMax.Value;
        tmp.rectTransform.sizeDelta = new Vector2(0.60f, 0.18f);
        tmp.color = new Color(1f, 0.85f, 0.22f, 1f);
        string hex = string.IsNullOrWhiteSpace(DisplayDollarColorHex.Value) ? "#bd4300" : DisplayDollarColorHex.Value.Trim();
        tmp.text = $"<color={hex}>$</color>0";

        _displayStyledFromExtraction = false;
        TryApplyExtractionStyle(tmp);
        _valueDisplayText = tmp;
    }

    private static void TryApplyExtractionStyle(TextMeshPro target)
    {
        var ep = FindFirstObjectByType<ExtractionPoint>(FindObjectsInactive.Include);
        if (ep != null && ep.haulGoalScreen != null)
        {
            target.font = ep.haulGoalScreen.font;
            target.fontSharedMaterial = ep.haulGoalScreen.fontSharedMaterial;
            target.color = ep.haulGoalScreen.color;
            _displayStyledFromExtraction = true;
        }
    }

    private static void AddBoxCollider(GameObject parent, Vector3 center, Vector3 size)
    {
        var col = parent.AddComponent<BoxCollider>();
        col.center = center;
        col.size = size;
    }

    private static float GetTruckFloorLocalY(Transform truck, float fallbackY)
    {
        var hits = Physics.RaycastAll(truck.position + Vector3.up * 0.2f, Vector3.down, 4f);
        float bestDist = float.MaxValue;
        float bestY = fallbackY;
        foreach (var h in hits)
        {
            if (h.collider == null || h.collider.isTrigger) continue;
            string n = h.collider.gameObject.name;
            if (n.Contains("TruckStorageZoneVisual") || n.Contains("Player")) continue;
            if (h.distance < bestDist)
            {
                bestDist = h.distance;
                bestY = truck.InverseTransformPoint(h.point).y + 0.005f;
            }
        }
        return bestY;
    }

    private static IEnumerator SpawnRoutine()
    {
        yield return new WaitForSeconds(SpawnDelaySeconds.Value);

        if (TruckSafetySpawnPoint.instance == null)
        {
            Log.LogWarning("TruckSafetySpawnPoint not found on level load.");
            yield break;
        }
        var truck = TruckSafetySpawnPoint.instance.transform;

        int spawned = 0;
        foreach (var item in StoredValuables)
        {
            string? resPath = FindResourcePath(item.PrefabName);
            if (resPath == null)
            {
                Log.LogWarning($"Could not find resource path for '{item.PrefabName}'.");
                continue;
            }

            Vector3 worldPos = truck.TransformPoint(item.LocalPos) + Vector3.up * SpawnHeightOffset.Value;
            Quaternion worldRot = truck.rotation * item.LocalRot;

            GameObject? obj = null;
            if (SemiFunc.IsMultiplayer())
            {
                obj = PhotonNetwork.InstantiateRoomObject(resPath, worldPos, worldRot);
            }
            else
            {
                var prefab = Resources.Load<GameObject>(resPath);
                if (prefab != null)
                    obj = Instantiate(prefab, worldPos, worldRot);
            }

            if (obj != null)
            {
                var vo = obj.GetComponent<ValuableObject>();
                if (vo != null)
                {
                    int finalVal = Mathf.Max(1, Mathf.RoundToInt(item.DollarValue * ValueRetentionMultiplier.Value));
                    FldDollarValueOverride?.SetValue(vo, finalVal);
                }
                if (ZeroVelocityOnSpawn.Value)
                {
                    var rb = obj.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        rb.velocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                }
                spawned++;
            }
        }

        Log.LogInfo($"Restored {spawned}/{StoredValuables.Count} valuables/orbs into the truck.");
        StoredValuables.Clear();
        SaveToDisk(GetCurrentSaveFileName());
    }

    internal static string? GetCurrentSaveFileName()
    {
        if (StatsManager.instance == null || FldSaveFileCurrent == null)
            return null;
        return FldSaveFileCurrent.GetValue(StatsManager.instance) as string;
    }

    internal static void SaveToDisk(string? saveFileName)
    {
        if (!PersistAcrossSaves.Value || string.IsNullOrWhiteSpace(saveFileName))
            return;
        try
        {
            string dir = Path.Combine(Application.persistentDataPath, "saves", saveFileName);
            if (!Directory.Exists(dir))
                return;
            string path = Path.Combine(dir, "truck_storage.json");
            var data = new StorageSaveData { Items = new List<SavedValuable>(StoredValuables) };
            File.WriteAllText(path, JsonUtility.ToJson(data, true));
        }
        catch (Exception ex)
        {
            Log.LogError($"SaveToDisk error: {ex.Message}");
        }
    }

    internal static void LoadFromDisk(string? saveFileName)
    {
        StoredValuables.Clear();
        if (!PersistAcrossSaves.Value || string.IsNullOrWhiteSpace(saveFileName))
            return;
        try
        {
            string path = Path.Combine(Application.persistentDataPath, "saves", saveFileName, "truck_storage.json");
            if (!File.Exists(path))
                return;
            var data = JsonUtility.FromJson<StorageSaveData>(File.ReadAllText(path));
            if (data?.Items != null)
            {
                StoredValuables.AddRange(data.Items);
                Log.LogInfo($"Loaded {StoredValuables.Count} stored truck valuables from {saveFileName}.");
            }
        }
        catch (Exception ex)
        {
            Log.LogError($"LoadFromDisk error: {ex.Message}");
        }
    }

    private static readonly string[] SearchFolders =
    {
        "Valuables",
        "Valuables/01 Tiny",
        "Valuables/02 Small",
        "Valuables/03 Medium",
        "Valuables/04 Big",
        "Valuables/05 Wide",
        "Valuables/06 Tall",
        "Valuables/07 Very Tall"
    };

    private static string? FindResourcePath(string prefabName)
    {
        foreach (var folder in SearchFolders)
        {
            string candidate = $"{folder}/{prefabName}";
            if (Resources.Load<GameObject>(candidate) != null)
                return candidate;
        }
        return null;
    }
}

[HarmonyPatch(typeof(GameDirector), nameof(GameDirector.OutroStart))]
internal static class GameDirectorOutroPatch
{
    static void Prefix()
    {
        try { Plugin.CaptureTruckValuables(); }
        catch (Exception ex) { Plugin.Log.LogError($"CaptureTruckValuables error: {ex}"); }
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.ChangeLevel))]
internal static class RunManagerChangeLevelPatch
{
    static void Prefix()
    {
        try { Plugin.CaptureTruckValuables(); }
        catch (Exception ex) { Plugin.Log.LogError($"ChangeLevel CaptureTruckValuables error: {ex}"); }
    }
}

[HarmonyPatch(typeof(SemiFunc), nameof(SemiFunc.OnLevelGenDone))]
internal static class LevelGenDonePatch
{
    static void Postfix()
    {
        try { Plugin.OnLevelReady(); }
        catch (Exception ex) { Plugin.Log.LogError($"OnLevelReady error: {ex}"); }
    }
}

[HarmonyPatch(typeof(StatsManager), nameof(StatsManager.SaveFileSave))]
internal static class SaveFileSavePatch
{
    static void Postfix()
    {
        try { Plugin.SaveToDisk(Plugin.GetCurrentSaveFileName()); }
        catch (Exception ex) { Plugin.Log.LogError($"SaveFileSavePatch error: {ex}"); }
    }
}

[HarmonyPatch(typeof(StatsManager), nameof(StatsManager.LoadGame))]
internal static class LoadGamePatch
{
    static void Postfix(string fileName)
    {
        try { Plugin.LoadFromDisk(fileName); }
        catch (Exception ex) { Plugin.Log.LogError($"LoadGamePatch error: {ex}"); }
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.LeaveToMainMenu))]
internal static class LeaveToMainMenuPatch
{
    static void Prefix()
    {
        Plugin.Instance?.StopAllCoroutines();
        Plugin.StoredValuables.Clear();
        Plugin.ResetCaptureFlag();
    }
}

[HarmonyPatch(typeof(PhysGrabObjectImpactDetector), "Break")]
internal static class TrayIndestructiblePatch
{
    static bool Prefix(PhysGrabObjectImpactDetector __instance)
    {
        if (__instance != null && Plugin.IsProtectedInTruck(__instance.transform.position))
            return false;
        return true;
    }
}
