using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace DspNoEmptyLegs
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "local.dsp.noempty.legs";
        public const string PluginName = "No Empty Legs";
        public const string PluginVersion = "1.1.1";

        private ConfigEntry<bool> configEnabled;
        private ConfigEntry<bool> configOutbound;
        private ConfigEntry<bool> configReturn;
        private ConfigEntry<bool> configVerbose;

        internal static bool OutboundEnabled { get; private set; }
        internal static bool ReturnEnabled { get; private set; }
        internal static bool VerboseLog { get; private set; }
        internal static bool OutboundPatchHealthy { get; private set; }
        internal static bool ReturnPatchHealthy { get; private set; }

        private static ManualLogSource logSource;
        private Harmony harmony;

        private void Awake()
        {
            logSource = Logger;

            configEnabled = Config.Bind(
                "General",
                "Enabled",
                true,
                "总开关。关闭后完全恢复原版运输逻辑。/ Master switch. When false, vanilla logistics behavior is left untouched.");
            configOutbound = Config.Bind(
                "General",
                "OutboundBackfill",
                true,
                "星际运输船去程顺路带货：运输船空船出发去取货前，先装上本站可供、目的站所需的货物。/ Load cargo on an otherwise empty outbound leg of interstellar vessels.");
            configReturn = Config.Bind(
                "General",
                "ReturnBackfill",
                true,
                "星际运输船返程顺路带货：运输船在目的站卸货后，把目的站可供、本站所需的货物带回，不要求装满。/ Load cargo on an otherwise empty return leg of interstellar vessels; partial loads are allowed.");
            configVerbose = Config.Bind(
                "Diagnostics",
                "VerboseLog",
                false,
                "在日志中记录每次顺路装货（站编号、物品编号、数量），排查问题时开启。/ Log every backfill decision for troubleshooting.");

            configEnabled.SettingChanged += OnConfigChanged;
            configOutbound.SettingChanged += OnConfigChanged;
            configReturn.SettingChanged += OnConfigChanged;
            configVerbose.SettingChanged += OnConfigChanged;
            RefreshConfig();

            harmony = new Harmony(PluginGuid);

            try
            {
                OutboundPatchHealthy = HaulPatches.InstallOutboundPatch(harmony);
            }
            catch (Exception ex)
            {
                OutboundPatchHealthy = false;
                LogError("Outbound backfill patch failed; vanilla empty outbound behavior remains. " + ex);
            }

            try
            {
                ReturnPatchHealthy = HaulPatches.InstallReturnPatch(harmony);
            }
            catch (Exception ex)
            {
                ReturnPatchHealthy = false;
                LogError("Return backfill patch failed; vanilla empty return behavior remains. " + ex);
            }

            LogInfo(
                PluginName + " " + PluginVersion + " loaded. " +
                "Outbound=" + (OutboundPatchHealthy ? (OutboundEnabled ? "on" : "patched, disabled by config") : "UNAVAILABLE") + ", " +
                "Return=" + (ReturnPatchHealthy ? (ReturnEnabled ? "on" : "patched, disabled by config") : "UNAVAILABLE") + ", " +
                "VerboseLog=" + (VerboseLog ? "on" : "off") + ". " +
                "Planetary drones are left to vanilla logistics (no drone hooks installed).");
        }

        private void OnConfigChanged(object sender, EventArgs e)
        {
            RefreshConfig();
            LogInfo("Config reloaded: Outbound=" + (OutboundEnabled ? "on" : "off") +
                    ", Return=" + (ReturnEnabled ? "on" : "off") +
                    ", VerboseLog=" + (VerboseLog ? "on" : "off") + ".");
        }

        private void RefreshConfig()
        {
            bool master = configEnabled != null && configEnabled.Value;
            OutboundEnabled = master && configOutbound != null && configOutbound.Value;
            ReturnEnabled = master && configReturn != null && configReturn.Value;
            VerboseLog = configVerbose != null && configVerbose.Value;
        }

        internal static void LogInfo(string message)
        {
            if (logSource != null)
            {
                logSource.LogInfo(message);
            }
        }

        internal static void LogWarning(string message)
        {
            if (logSource != null)
            {
                logSource.LogWarning(message);
            }
        }

        internal static void LogError(string message)
        {
            if (logSource != null)
            {
                logSource.LogError(message);
            }
        }
    }
}
