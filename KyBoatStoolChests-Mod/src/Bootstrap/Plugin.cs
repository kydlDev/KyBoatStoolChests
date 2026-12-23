// Plugin.cs - the BepInEx entry point of KyBoatStoolChests (log, config, texts, features, Harmony).

using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using KyBoatStoolChests.Bootstrap;
using KyBoatStoolChests.Configuration;
using KyBoatStoolChests.Integrations.Valheim;
using KyBoatStoolChests.Ui;
using KydlCore.Common;
using KydlCore.Integrations.Harmony;
using UnityEngine;

// the assembly carries the mod version (Sonar S3904); a test keeps ModVersion = manifest.json
[assembly: AssemblyVersion(Plugin.ModVersion)]

namespace KyBoatStoolChests.Bootstrap;

/// <summary>
///     KyBoatStoolChests: TBD - ask the user and update this line. Entry point. Order in Awake matters: log first, then
///     the config (player settings), then text, then everything that uses them.
/// </summary>
[BepInPlugin(ModGuid, ModName, ModVersion)]
// HARD dependency on KydlCore (T-070): BepInEx loads KydlCore first and refuses to load this mod without it (or with an
// older one). The version here = the KydlCore version in manifest.json (a test checks it). Raise both together when the
// mod needs a newer KydlCore.
[BepInDependency("com.kydldev.KydlCore", "1.3.0")]
// optional: loaded first when present, so the stool chest crafting setting can be offered (D-033)
[BepInDependency("Azumatt.AzuCraftyBoxes", BepInDependency.DependencyFlags.SoftDependency)]
// Network compatibility (exact version on every player) comes from KydlCore's ServerSync, see ModSync.cs.
public sealed class Plugin : BaseUnityPlugin
{
    // ModGuid never changes after the first release. ModVersion = manifest.json version_number = newest CHANGELOG
    // heading (tests check it).
    internal const string ModGuid = "com.kydldev.KyBoatStoolChests";
    internal const string ModName = "KyBoatStoolChests";
    internal const string ModVersion = "1.0.0";
    internal const string BundleName = "kyboatstoolchests";

    private ModInstaller _installer;

    internal static Plugin Instance { get; private set; }

    /// This mod's AssetBundle (null while the mod has none yet: Unity has not built one).
    internal static AssetBundle Bundle { get; private set; }

    private void Awake()
    {
        Instance = this;
        ModLog.Init(Logger, ModName, () => ModSettings.DebugLog != null && ModSettings.DebugLog.Value);
        // the pure code logs through ModLog (PROJECT_RULES 8)
        RuleLog.Connect(ModLog.Verbose, () => ModSettings.DebugLog != null && ModSettings.DebugLog.Value);
        ModLog.Info(ModName + " " + ModVersion + " loaded (dll built " +
                    File.GetLastWriteTime(typeof(Plugin).Assembly.Location).ToString("yyyy-MM-dd HH:mm:ss") +
                    ")");

        // the UI kit, its log, the input lock and the F6 hub belong to KydlCore: this mod sets no log sink / owner /
        // lock and has no menu key
        ModSettings.Bind(Config);
        // section names, setting names, descriptions and drop-down values go into the translation table, so the F6 page
        // shows them in the player's language (the .cfg file stays English)
        KyConfigText.Register(Config);
        // KydlCore ServerSync: the version check and (with KyNetwork.Share(ModSync.Sync, entry)) server-synced settings
        ModSync.Start();
        // Ui. = KyBoatStoolChests.Ui (the Unity project's views and texts, linked into the mod)
        Loc.Register(UiText.En);

        Bundle = KyBundles.Load(BundleName);
        // Harmony patches live in src/Integrations/Harmony; each one asks the FeatureRegistry whether its feature runs
        KyPatches.ApplyAll(new Harmony(ModGuid), "parts of the mod do not work");
        _installer = new ModInstaller(Config);
        bool installed =
            _installer.Install(); // features + the mod's KY hub page (F6), started per their Enable switches
        Config.SettingChanged += OnSettingChanged;
        ModLog.Verbose("Plugin: Awake finished, installer " + (installed ? "ok" : "had failures"));
    }

    private void OnDestroy()
    {
        Config.SettingChanged -= OnSettingChanged;
        if (_installer != null)
        {
            _installer.Uninstall();
            _installer = null;
        }

        ModLog.Verbose($"Plugin: destroyed, installer gone={_installer == null}");
    }

    private void OnSettingChanged(object sender, SettingChangedEventArgs e)
    {
        ModLog.Verbose("Plugin: config [" + e.ChangedSetting.Definition.Section + "] " +
                       e.ChangedSetting.Definition.Key + " changed");
        StoolResize.OnSettingChanged(e.ChangedSetting);
    }
}
