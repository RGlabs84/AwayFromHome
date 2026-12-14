using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using System;

namespace AwayFromHome
{
    [BepInPlugin(PluginGUID, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGUID = "wubarrk.AwayFromHome";
        public const string PluginName = "AwayFromHome";
        public const string PluginVersion = "1.0.19";

        private readonly Harmony _harmony = new Harmony(PluginGUID);

        private static readonly Type[] PatchTypes =
        {
            typeof(LifecyclePatch),
            typeof(ZoneAnchor),
            typeof(SectorSubscription),
            typeof(InputFocusPatch),
            typeof(KeeperStoneRegistrationPatch),
            typeof(KeeperStoneLifecyclePatch),
            typeof(TerrainCompGuard),
            typeof(SnapGuard),
            typeof(TraderRepair),
            typeof(AFHLocalizationPatches),
            typeof(SiteRegistry.RoutedRpcArrival),
        };

        public static Plugin Instance;
        public static ManualLogSource Log;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            Configuration.Init(Config);
            // Has to happen before ZNet.Awake wires up the ConfigSync RPCs, or the site index would not
            // be part of the login handshake.
            SiteRegistry.Init();
            KeeperUIManager.Init();

            // 9L: the words first, so the SetupLanguage postfix has them the first time Valheim builds its Localization.
            AFHLocalization.Setup();

            ApplyPatches();

            // afh_add is gone - a site IS a placed Keeper Stone now, so the hammer is the only way in.
            Log.LogInfo($"{PluginName} v{PluginVersion} loaded successfully. Ranches breed, smelters smelt, kilns burn, wherever you aren't standing - build a Keeper Stone with the hammer, or press {Configuration.menuKey.Value} for the admin panel.");
        }

        private void OnDestroy()
        {
            // Belt and braces: covers a plugin unload/reload without a world shutdown in between.
            KeeperManager.Stop();
        }

        private void ApplyPatches()
        {
            foreach (Type patchType in PatchTypes)
            {
                try
                {
                    _harmony.PatchAll(patchType);
                    Log.LogInfo($"AwayFromHome: patched {patchType.Name} successfully.");
                }
                catch (Exception ex)
                {
                    Log.LogError($"AwayFromHome: failed to patch {patchType.Name} - related feature(s) will be disabled. Reason: {ex}");
                }
            }
        }
    }
}
