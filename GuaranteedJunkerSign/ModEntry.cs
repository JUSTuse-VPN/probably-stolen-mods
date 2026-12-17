using System;
using System.Collections.Generic;
using HarmonyLib;

namespace GuaranteedJunkerSign
{
    public class ModEntry : IMod
    {
        private ModLog log;

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            JunkerSignState.Initialize(manifest.ID, log);
            var (baseChance, missBonus) = JunkerSignState.GetCurrentSettings();
            log.Log($"Initialized v{manifest.ModVersion}: mode='{JunkerSignState.CurrentMode}', base={baseChance}%, pity=+{missBonus}%/missed day.");
        }

        public void OnEnable()
        {
            ModHook.OnModConfigApplied += OnModConfigApplied;
            log?.Log("Enabled.");
        }

        public void OnDisable()
        {
            ModHook.OnModConfigApplied -= OnModConfigApplied;
            log?.Log("Disabled.");
        }

        private void OnModConfigApplied(string appliedModId)
        {
            if (!string.Equals(appliedModId, JunkerSignState.ModId, StringComparison.Ordinal))
            {
                return;
            }

            JunkerSignState.SanitizeCustomEntries();
            var (baseChance, missBonus) = JunkerSignState.GetCurrentSettings();
            log?.Log($"Config applied: mode='{JunkerSignState.CurrentMode}', base={baseChance}%, pity=+{missBonus}%/missed day.");
            if (ClienteleUIManager.Instance != null)
            {
                ClienteleUIManager.Instance.RefreshUI();
            }
        }
    }

    internal static class JunkerSignState
    {
        internal const string DefaultModId = "guaranteed_junker_sign";
        internal const string RuinedMachineSignId = "sign_ruined_machine";
        internal const string RuinedMachineClientId = "rm_scav";
        internal const string DaysMissedDataKey = "days_missed";

        internal const string ModeGuaranteed = "100% (Guaranteed)";
        internal const string ModePity45Plus20 = "45% +20%/day (Pity)";
        internal const string ModeMild45Plus15 = "45% +15%/day (Mild)";
        internal const string ModeStrong75Plus25 = "75% +25%/day (Strong)";
        internal const string ModeCustom = "Custom";
        internal const string ModeVanilla = "Game Default (Vanilla)";

        internal const string DefaultMode = ModePity45Plus20;

        internal static readonly string[] ModeChoices = new string[]
        {
            ModePity45Plus20,
            ModeGuaranteed,
            ModeMild45Plus15,
            ModeStrong75Plus25,
            ModeCustom,
            ModeVanilla
        };

        internal static string ModId { get; private set; } = DefaultModId;

        private static ModLog log;
        private static ConfigEntry<string> modeEntry;
        private static ConfigEntry<int> customBaseChanceEntry;
        private static ConfigEntry<int> customMissBonusEntry;
        private static ConfigEntry<bool> prioritySlotEntry;

        internal static string CurrentMode => modeEntry != null ? modeEntry.Value : DefaultMode;

        internal static bool IsVanillaMode => string.Equals(CurrentMode, ModeVanilla, StringComparison.Ordinal);

        internal static bool PrioritySlot => prioritySlotEntry == null || prioritySlotEntry.Value;

        internal static void Initialize(string modId, ModLog modLog)
        {
            ModId = string.IsNullOrEmpty(modId) ? DefaultModId : modId;
            log = modLog;

            ModConfig config = ModHelper.GetConfig(ModId);
            const string section = "Junker Neon Sign / 废料客霓虹灯牌";

            modeEntry = config.Define(
                "mode",
                DefaultMode,
                section,
                () => Loc("cfg_mode_label", "Strength Preset"),
                ModeChoices,
                () => Loc("cfg_mode_tooltip",
                    "Choose the Junker Neon Sign attraction probability mode (takes effect immediately):\n"
                    + "- 45% +20%/day (Pity) [Default]: Starts at 45%, gains +20% per missed day (45 -> 65 -> 85 -> 100%), resets to 45% on visit.\n"
                    + "- 100% (Guaranteed): Always 100% when normal customer slots remain.\n"
                    + "- 45% +15%/day (Mild): Starts at 45%, gains +15% per missed day (45 -> 60 -> 75 -> 90 -> 100%).\n"
                    + "- 75% +25%/day (Strong): Starts at 75%, guaranteed 100% the next day if missed.\n"
                    + "- Custom: Uses the Custom Base Chance and Custom Missed-Day Bonus fields below.\n"
                    + "- Game Default (Vanilla): Do not change the chance (game 1.0.1.5: 45 -> 67 -> 90 -> 100%)."),
                requiresRestart: false);

            prioritySlotEntry = config.Define(
                "priority_slot",
                true,
                section,
                () => Loc("cfg_priority_label", "Roll Junker Sign First"),
                () => Loc("cfg_priority_tooltip",
                    "Roll the Junker Neon Sign before every other Display Case attraction (gun permits, scav tokens, black lamps, other signs), "
                    + "so they cannot use up all random-customer slots first. Recommended ON. "
                    + "The merchant still needs at least 1 random-customer slot, and clients are generated when the shutter opens."),
                requiresRestart: false);

            customBaseChanceEntry = config.Define(
                "custom_base_chance",
                45,
                section,
                () => Loc("cfg_custom_base_label", "Custom Base Chance (%)"),
                min: null,
                max: null,
                tooltip: () => Loc("cfg_custom_base_tooltip",
                    "Only used when Strength Preset is set to Custom. Integer from 0 to 100 (vanilla is 45)."),
                requiresRestart: false);

            customMissBonusEntry = config.Define(
                "custom_miss_bonus",
                20,
                section,
                () => Loc("cfg_custom_bonus_label", "Custom Missed-Day Bonus (%)"),
                min: null,
                max: null,
                tooltip: () => Loc("cfg_custom_bonus_tooltip",
                    "Only used when Strength Preset is set to Custom. Added per day the sign is in the Display Case without the merchant visiting, capped at 100%, and resets to base chance once they visit (0 disables pity)."),
                requiresRestart: false);

            SanitizeCustomEntries();
        }

        internal static void SanitizeCustomEntries()
        {
            if (customBaseChanceEntry != null)
            {
                int clamped = ClampPercent(customBaseChanceEntry.Value);
                if (clamped != customBaseChanceEntry.Value)
                {
                    customBaseChanceEntry.Set(clamped);
                }
            }

            if (customMissBonusEntry != null)
            {
                int clamped = ClampPercent(customMissBonusEntry.Value);
                if (clamped != customMissBonusEntry.Value)
                {
                    customMissBonusEntry.Set(clamped);
                }
            }
        }

        internal static (int baseChance, int missBonus) ResolveSettings(string mode, int customBase, int customBonus)
        {
            switch (mode)
            {
                case ModeGuaranteed:
                    return (100, 0);
                case ModeMild45Plus15:
                    return (45, 15);
                case ModeStrong75Plus25:
                    return (75, 25);
                case ModeCustom:
                    return (ClampPercent(customBase), ClampPercent(customBonus));
                case ModePity45Plus20:
                default:
                    return (45, 20);
            }
        }

        internal static (int baseChance, int missBonus) GetCurrentSettings()
        {
            string mode = modeEntry != null ? modeEntry.Value : DefaultMode;
            int customBase = customBaseChanceEntry != null ? customBaseChanceEntry.Value : 45;
            int customBonus = customMissBonusEntry != null ? customMissBonusEntry.Value : 20;
            return ResolveSettings(mode, customBase, customBonus);
        }

        internal static int ComputeEffectiveChance(int baseChance, int missBonus, int daysMissed)
        {
            int clampedBase = ClampPercent(baseChance);
            int clampedBonus = ClampPercent(missBonus);
            int clampedDays = daysMissed > 0 ? daysMissed : 0;

            long total = (long)clampedBase + (long)clampedDays * (long)clampedBonus;
            if (total < 0L)
            {
                return 0;
            }
            if (total > 100L)
            {
                return 100;
            }
            return (int)total;
        }

        internal static int GetDaysMissed()
        {
            int stored = ModHelper.GetModDataInt(ModId, DaysMissedDataKey, 0);
            return stored > 0 ? stored : 0;
        }

        internal static void SetDaysMissed(int days)
        {
            int clamped = days < 0 ? 0 : (days > 100 ? 100 : days);
            ModHelper.SetModDataInt(ModId, DaysMissedDataKey, clamped);
        }

        internal static int GetEffectiveChance()
        {
            var (baseChance, missBonus) = GetCurrentSettings();
            int daysMissed = missBonus > 0 ? GetDaysMissed() : 0;
            return ComputeEffectiveChance(baseChance, missBonus, daysMissed);
        }

        internal static bool HasActivePityBonus()
        {
            var (baseChance, missBonus) = GetCurrentSettings();
            if (missBonus <= 0)
            {
                return false;
            }
            int daysMissed = GetDaysMissed();
            return daysMissed > 0 && ComputeEffectiveChance(baseChance, missBonus, daysMissed) > ClampPercent(baseChance);
        }

        internal static bool IsRuinedMachineEntry((string clientId, int chance, string itemId) entry)
        {
            return string.Equals(entry.itemId, RuinedMachineSignId, StringComparison.Ordinal)
                || string.Equals(entry.clientId, RuinedMachineClientId, StringComparison.Ordinal);
        }

        internal static void ApplyToPrediction(List<(string, int, string)> prediction)
        {
            int? overrideChance = IsVanillaMode ? (int?)null : GetEffectiveChance();
            ApplyToPredictionCore(prediction, overrideChance, PrioritySlot);
        }

        internal static void ApplyToPredictionCore(List<(string, int, string)> prediction, int? overrideChance, bool prioritySlot)
        {
            if (prediction == null || prediction.Count == 0)
            {
                return;
            }

            int index = -1;
            for (int i = 0; i < prediction.Count; i++)
            {
                if (IsRuinedMachineEntry(prediction[i]))
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
            {
                return;
            }

            var entry = prediction[index];
            if (overrideChance.HasValue)
            {
                entry = (entry.Item1, ClampPercent(overrideChance.Value), entry.Item3);
                prediction[index] = entry;
            }

            // HandleNormalClient rolls entries in list order and stops once the random-customer
            // slots are full, so earlier entries (gun permits with their own pity, scav tokens,
            // black lamps, water/food/material signs) can starve the junker merchant entirely.
            if (prioritySlot && index > 0)
            {
                prediction.RemoveAt(index);
                prediction.Insert(0, entry);
            }
        }

        internal static void OnDisplayCaseRolled(List<(string, int, string)> prediction, HashSet<string> spawnedIds)
        {
            if (prediction == null)
            {
                return;
            }

            bool signInShowcase = false;
            for (int i = 0; i < prediction.Count; i++)
            {
                if (IsRuinedMachineEntry(prediction[i]))
                {
                    signInShowcase = true;
                    break;
                }
            }

            if (!signInShowcase)
            {
                return;
            }

            bool spawnedToday = spawnedIds != null && spawnedIds.Contains(RuinedMachineClientId);
            var (_, missBonus) = GetCurrentSettings();

            if (spawnedToday || missBonus <= 0)
            {
                if (GetDaysMissed() != 0)
                {
                    SetDaysMissed(0);
                }
                return;
            }

            int nextMissed = GetDaysMissed() + 1;
            SetDaysMissed(nextMissed);
            log?.Log($"Junker merchant did not visit today; missed streak is now {nextMissed} (next chance: {GetEffectiveChance()}%).");
        }

        private static int ClampPercent(int value)
        {
            if (value < 0)
            {
                return 0;
            }
            if (value > 100)
            {
                return 100;
            }
            return value;
        }

        private static string Loc(string key, string fallback)
        {
            string value = ModHelper.GetLocalized(ModId, key);
            return string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal)
                ? fallback
                : value;
        }
    }

    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetDisplayCasePrediction))]
    internal static class ShowcaseHelperJunkerSignPatch
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(List<(string, int, string)> __result)
        {
            JunkerSignState.ApplyToPrediction(__result);
        }
    }

    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.OnGunBuyersRolled))]
    internal static class ShowcaseHelperJunkerRollTrackerPatch
    {
        [HarmonyPostfix]
        private static void Postfix(List<(string, int, string)> prediction, HashSet<string> spawnedIds)
        {
            if (JunkerSignState.IsVanillaMode)
            {
                return;
            }
            JunkerSignState.OnDisplayCaseRolled(prediction, spawnedIds);
        }
    }

    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetChanceSuffix))]
    internal static class ShowcaseHelperJunkerSuffixPatch
    {
        [HarmonyPostfix]
        private static void Postfix(string clientId, ref string __result)
        {
            if (!string.Equals(clientId, JunkerSignState.RuinedMachineClientId, StringComparison.Ordinal)
                || JunkerSignState.IsVanillaMode)
            {
                return;
            }

            // Game 1.0.1.5 added its own junker-sign pity ("*" when its counter > 0).
            // This mod replaces the chance, so the marker must reflect this mod's state instead.
            __result = JunkerSignState.HasActivePityBonus() ? "*" : string.Empty;
        }
    }
}
