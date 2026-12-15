using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using IssaPlugin.Items;
using IssaPlugin.Network;
using IssaPlugin.Overlays;
using IssaPlugin.Patches;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class IssaPluginPlugin : BaseUnityPlugin
    {
        public static IssaPluginPlugin Instance { get; private set; }
        internal static ManualLogSource Log { get; private set; }

        private Harmony _harmony;
        private bool _itemNamesRegistered;

        private void Awake()
        {
            if (Instance != null)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            Log = base.Logger;
            Log.LogInfo($"IssaPlugin {PluginInfo.PLUGIN_VERSION} is now loading...");

            ModConfig.Initialize(Config);
            AssetLoader.Load();
            ItemHelper.LogGroundMask();

            _harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            _harmony.PatchAll(typeof(IssaPluginPlugin).Assembly);
            SessionConfig.Install(_harmony);
            Log.LogInfo("Harmony patches applied.");

            // Optional: adds search, per-item filtering, and collapsible sections to the
            // ModConfig settings UI. No-ops when ModConfig is not installed.
            Integrations.ModConfigUI.ModConfigIntegration.TryApply(_harmony);

            // Optional: hides the ItemSpawner mod's window when it is installed, so only
            // our spawner (grid + search + source filter) appears. Our window itself is
            // standalone and does not require that mod.
            Integrations.SpawnerUI.ItemSpawnerIntegration.TryApply(_harmony);

            // Must run after PatchAll: the profiler wraps our own patch methods, which
            // only exist as Harmony patches once PatchAll has processed the assembly.
            // Read once at startup rather than per call — the wrappers are installed
            // or not for the lifetime of the process.
            Network.ModCpuProfiler.CaptureMainThread();
            Network.ModCpuProfiler.Enabled = ModConfig.Global.ModCpuProfilingEnabled.Value;
            if (Network.ModCpuProfiler.Enabled)
                Network.ModCpuProfilerInstaller.Install(
                    _harmony,
                    typeof(IssaPluginPlugin).Assembly
                );

            CourseManager.MatchStateChanged += OnMatchStateChanged;

            // Any config change on the host must invalidate ItemConfigSyncer's
            // change-guard so the next sync tick pushes it to clients. This covers
            // changes the mod does not route through the in-game UI — most notably
            // BepInEx re-reading the config file after it is edited on disk.
            Config.SettingChanged += OnConfigSettingChanged;
            Config.ConfigReloaded += OnConfigReloaded;

            gameObject.AddComponent<SpawnWeightsSyncer>();
            gameObject.AddComponent<ItemConfigSyncer>();
            gameObject.AddComponent<NetworkTrafficDiagnostics>();
            gameObject.AddComponent<PerfDiagnostics>();
            gameObject.AddComponent<VoteManager>();
            gameObject.AddComponent<Integrations.SpawnerUI.SpawnerWindow>();
            gameObject.AddComponent<PlayerBoxOverlay>();
            gameObject.AddComponent<VoteOverlay>();
            gameObject.AddComponent<BomberOverlay>();
            gameObject.AddComponent<AC130Overlay>();
            gameObject.AddComponent<AC130DeployPrompt>();
            gameObject.AddComponent<FreezeOverlay>();
            gameObject.AddComponent<FreezePhysicsHandler>();
            gameObject.AddComponent<LowGravityOverlay>();
            gameObject.AddComponent<LowGravityHandler>();
            gameObject.AddComponent<WindStormOverlay>();
            gameObject.AddComponent<NightOverlay>();
            gameObject.AddComponent<SniperScopeOverlay>();
            gameObject.AddComponent<BearOverlay>();
            gameObject.AddComponent<BearHealthBarOverlay>();
            gameObject.AddComponent<GunCrosshairOverlay>();
            gameObject.AddComponent<MinigunAmmoOverlay>();
            gameObject.AddComponent<GolfCartLauncherModeOverlay>();
            gameObject.AddComponent<GrapplingHookOverlay>();
            gameObject.AddComponent<HitNotificationOverlay>();
            gameObject.AddComponent<ItemWarningOverlay>();
            gameObject.AddComponent<PositionSwapOverlay>();
            gameObject.AddComponent<PoisonOverlay>();
            gameObject.AddComponent<DroneSwarmOverlay>();
            gameObject.AddComponent<GravityGunOverlay>();
            gameObject.AddComponent<RocketTetherOverlay>();
            gameObject.AddComponent<UfoAbductionOverlay>();
            gameObject.AddComponent<JetpackOverlay>();
            gameObject.AddComponent<LamborghiniTurboOverlay>();
            gameObject.AddComponent<TeleporterOverlay>();
            gameObject.AddComponent<SpinachOverlay>();
            gameObject.AddComponent<FirstPlaceStarOverlay>();
            gameObject.AddComponent<GloveOverlay>();
            gameObject.AddComponent<GloveHoldIndicatorOverlay>();
            gameObject.AddComponent<EvilGloveOverlay>();
            gameObject.AddComponent<SpawnConfigUI>();
            gameObject.AddComponent<ShapeShifterManager>();
            gameObject.AddComponent<ShapeShifterOverlay>();
            gameObject.AddComponent<OrbBomberOverlay>();

            Log.LogInfo("IssaPlugin by Scusemua has loaded.");
        }

        private void OnDestroy()
        {
            CourseManager.MatchStateChanged -= OnMatchStateChanged;
            Config.SettingChanged -= OnConfigSettingChanged;
            Config.ConfigReloaded -= OnConfigReloaded;
            _harmony?.UnpatchSelf();
            AssetLoader.Unload();
            Log.LogInfo("IssaPlugin unloaded.");
        }

        /// A local config entry changed (in-game UI, another plugin, or BepInEx
        /// reloading the file). Invalidate the sync guard so the host re-broadcasts.
        /// Applying a host snapshot does not write entries, so it does not raise this.
        private void OnConfigSettingChanged(object sender, SettingChangedEventArgs e)
        {
            ItemConfigSyncer.ResetSyncState();

            // A GiveKey may have changed, which would make the cached hotkey list stale.
            ItemRegistry.InvalidateHotkeyItems();
        }

        /// The config file was re-read from disk (BepInEx file watcher). Every entry
        /// may have changed at once, so invalidate the sync guard.
        private void OnConfigReloaded(object sender, EventArgs e)
        {
            ItemConfigSyncer.ResetSyncState();
            ItemRegistry.InvalidateHotkeyItems();
        }

        private void Update()
        {
            if (!_itemNamesRegistered)
                _itemNamesRegistered = ItemRegistry.RegisterCustomItemNames();

            var keyboard = Keyboard.current;
            if (keyboard == null)
                return;

            // Scan every frame against pre-resolved KeyControl references.
            //
            // Do NOT gate this on Keyboard.anyKey.wasPressedThisFrame: anyKey only
            // reports a press on a 0->1 transition of the keyboard as a whole, so it
            // stays false when a key goes down while another key is already held, which
            // silently drops hotkeys pressed while moving. That gate was tried and
            // measured to have no FPS benefit, so there is nothing to trade for it.
            // Caching the controls removes the per-frame enum lookup without gating.
            var hotkeyControls = ItemRegistry.GetHotkeyControls(keyboard);
            for (int i = 0; i < hotkeyControls.Count; i++)
            {
                var (control, def) = hotkeyControls[i];
                if (control.wasPressedThisFrame)
                    ItemHelper.GiveItemToLocalPlayer(def.ItemType, def.MaxUses, def.DisplayName);
            }

            if (keyboard[Key.F10].wasPressedThisFrame)
                DebugDummies.ToggleDebugDummies();

            var testFireKey = ModConfig.Cannon.TestFireAtSelfKey.Value;
            if (testFireKey != Key.None && keyboard[testFireKey].wasPressedThisFrame)
                CannonNetworkBridge.ClientRequestTestFireAtSelf();

            // Keep the Javelin lock-on target fresh every frame while equipped.
            var localInventory = GameManager.LocalPlayerInventory;
            if (localInventory != null)
            {
                var equippedItem = localInventory.GetEffectivelyEquippedItem(true);
                if (equippedItem == ItemRegistry.JavelinItemType)
                {
                    var javelinBridge =
                        NetworkClient.localPlayer?.GetComponent<JavelinNetworkBridge>();
                    javelinBridge?.ClientUpdateLockOn();
                }
            }
        }

        private void OnMatchStateChanged(MatchState previousState, MatchState currentState)
        {
            Log.LogDebug($"[MatchState] {previousState} → {currentState}");

            // A Super Jumbo Burger form can outlast the vanilla giant-form duration, so
            // it must also be ended when the match itself ends — HoleOverview does not
            // fire after the final hole, which would otherwise leave the local player
            // giant through the results screen.
            if (currentState == MatchState.Ended)
            {
                SuperJumboBurgerBehaviour.ForceReset();
                // The final hole skips HoleOverview, so a rope would otherwise
                // keep simulating on the results screen.
                GrapplingHookNetworkBridge.EndMatch();
            }

            // When a new hole begins, force-end any item sessions that survived the
            // scene transition (player objects are DontDestroyOnLoad; OnStopServer
            // only fires on disconnect, not on hole-to-hole scene changes).
            if (currentState != MatchState.HoleOverview)
                return;

            // Bumped once per peer so an anchor still in flight from the
            // previous hole cannot attach on this one.
            GrapplingHookNetworkBridge.AdvanceGeneration();

            // ── Server-side cleanup ───────────────────────────────────────────
            if (NetworkServer.active)
            {
                foreach (var b in FindObjectsByType<NetworkBridgeBase>(FindObjectsSortMode.None))
                    b.ServerHoleCleanup();
            }

            // ── Client-side cleanup (local player only) ───────────────────────
            var local = NetworkClient.localPlayer;
            if (local != null)
            {
                foreach (var clientNetworkBridge in local.GetComponents<NetworkBridgeBase>())
                    clientNetworkBridge.ClientHoleCleanup();
            }

            // Cancel any in-progress Stealth Bomber targeting UI.
            StealthBomberItem.CancelTargeting();

            // Cancel any in-progress Teleporter targeting UI.
            TeleporterItem.CancelTargeting();

            // ── Shared lock-on detection state ───────────────────────────────
            GunshipLockOnDetectionPatch.ResetTargetingState();

            // Reset TerrainHeight ceiling-detection logging for the new hole.
            TerrainHeight.ResetSession();

            Log.LogInfo("[MatchState] Hole transition cleanup complete.");
        }
    }
}
