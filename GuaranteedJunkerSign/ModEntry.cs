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
            UnifiedShowcaseState.Initialize(manifest.ID, log);
            var (baseChance, missBonus) = UnifiedShowcaseState.GetJunkerSettings();
            log.Log(
                $"Initialized v{manifest.ModVersion}: junkerMode='{UnifiedShowcaseState.CurrentJunkerMode}' "
                + $"(base={baseChance}%, pity=+{missBonus}%/day), sort='{UnifiedShowcaseState.SortMode}', "
                + $"preventWastedSlots={UnifiedShowcaseState.PreventWastedSlots}, "
                + $"guaranteedBypassLimit={UnifiedShowcaseState.GuaranteedBypassesLimit}.");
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
            if (!string.Equals(appliedModId, UnifiedShowcaseState.ModId, StringComparison.Ordinal))
            {
                return;
            }

            UnifiedShowcaseState.SanitizeCustomEntries();
            var (baseChance, missBonus) = UnifiedShowcaseState.GetJunkerSettings();
            log?.Log(
                $"Config applied: junkerMode='{UnifiedShowcaseState.CurrentJunkerMode}' "
                + $"(base={baseChance}%, pity=+{missBonus}%/day), sort='{UnifiedShowcaseState.SortMode}', "
                + $"preventWastedSlots={UnifiedShowcaseState.PreventWastedSlots}, "
                + $"guaranteedBypassLimit={UnifiedShowcaseState.GuaranteedBypassesLimit}.");

            if (ClienteleUIManager.Instance != null)
            {
                ClienteleUIManager.Instance.RefreshUI();
            }
        }
    }

    internal static class UnifiedShowcaseState
    {
        internal const string DefaultModId = "guaranteed_junker_sign";
        internal const string RuinedMachineSignId = "sign_ruined_machine";
        internal const string RuinedMachineClientId = "rm_scav";
        internal const string DaysMissedDataKey = "days_missed";

        // Junker Neon Sign chance modes (preserving v1.x keys/values for seamless upgrades).
        internal const string ModeGuaranteed = "100% (Guaranteed)";
        internal const string ModePity45Plus20 = "45% +20%/day (Pity)";
        internal const string ModeMild45Plus15 = "45% +15%/day (Mild)";
        internal const string ModeStrong75Plus25 = "75% +25%/day (Strong)";
        internal const string ModeCustom = "Custom";
        internal const string ModeVanilla = "Game Default (Vanilla)";

        internal const string DefaultJunkerMode = ModePity45Plus20;

        internal static readonly string[] JunkerModeChoices = new string[]
        {
            ModePity45Plus20,
            ModeGuaranteed,
            ModeMild45Plus15,
            ModeStrong75Plus25,
            ModeCustom,
            ModeVanilla
        };

        // Showcase within-tier sort strategies.
        internal const string ModeGuaranteedFirst = "100% First (Recommended)";
        internal const string ModeHighestChanceFirst = "Highest Chance First";
        internal const string ModeDailyRandom = "Daily Random Order";
        internal const string ModeVanillaOrder = "Vanilla Order";

        internal const string DefaultSortMode = ModeGuaranteedFirst;

        internal static readonly string[] SortModeChoices = new string[]
        {
            ModeGuaranteedFirst,
            ModeHighestChanceFirst,
            ModeDailyRandom,
            ModeVanillaOrder
        };

        // Unified 1..5 priority tiers.
        internal const string TierHighest = "1 - Highest (最高)";
        internal const string TierHigh = "2 - High (高)";
        internal const string TierNormal = "3 - Normal (默认)";
        internal const string TierLow = "4 - Low (低)";
        internal const string TierLowest = "5 - Lowest (最低)";

        internal const string DefaultTier = TierNormal;
        internal const string DefaultJunkerTier = TierHigh;

        internal static readonly string[] PriorityTierChoices = new string[]
        {
            TierHighest,
            TierHigh,
            TierNormal,
            TierLow,
            TierLowest
        };

        internal const string KeyGunPermits = "prio_gun_permits";
        internal const string KeyScavToken = "prio_scav_token";
        internal const string KeyBlackLamp = "prio_black_lamp";
        internal const string KeySignWater = "prio_sign_water";
        internal const string KeySignFood = "prio_sign_food";
        internal const string KeySignMaterial = "prio_sign_material";
        internal const string KeySignRuinedMachine = "prio_sign_ruined_machine";
        internal const string KeySignMedical = "prio_sign_medical";
        internal const string KeySignHousehold = "prio_sign_household";
        internal const string KeyAppraisalCert = "prio_appraisal_cert";
        internal const string KeySignFirearm = "prio_sign_firearm";
        internal const string KeySignFirearmHeavy = "prio_sign_firearm_heavy";
        internal const string KeyModded = "prio_modded";

        internal static string ModId { get; private set; } = DefaultModId;

        private static ModLog log;

        // Section 1: Junker Neon Sign chance config.
        private static ConfigEntry<string> modeEntry;
        private static ConfigEntry<int> customBaseChanceEntry;
        private static ConfigEntry<int> customMissBonusEntry;

        // Section 2: General Showcase Queue config.
        private static ConfigEntry<string> sortModeEntry;
        private static ConfigEntry<bool> preventWastedSlotsEntry;
        private static ConfigEntry<bool> guaranteedBypassLimitEntry;

        // Section 3: Per-item Custom Priority config.
        private static readonly Dictionary<string, ConfigEntry<string>> priorityEntries =
            new Dictionary<string, ConfigEntry<string>>(StringComparer.Ordinal);

        internal static string CurrentJunkerMode => modeEntry != null ? modeEntry.Value : DefaultJunkerMode;

        internal static bool IsVanillaJunkerMode => string.Equals(CurrentJunkerMode, ModeVanilla, StringComparison.Ordinal);

        internal static string SortMode => sortModeEntry != null ? sortModeEntry.Value : DefaultSortMode;

        internal static bool PreventWastedSlots => preventWastedSlotsEntry == null || preventWastedSlotsEntry.Value;

        internal static bool GuaranteedBypassesLimit => guaranteedBypassLimitEntry != null && guaranteedBypassLimitEntry.Value;

        internal static void Initialize(string modId, ModLog modLog)
        {
            ModId = string.IsNullOrEmpty(modId) ? DefaultModId : modId;
            log = modLog;

            ModConfig config = ModHelper.GetConfig(ModId);
            const string junkerSection = "Junker Neon Sign / 废料客霓虹灯牌概率";
            const string queueSection = "Showcase Queue / 展示柜招揽通用设置";
            const string prioritySection = "Custom Priority / 各项自定义优先度 (1 最高 ~ 5 最低)";

            // Section 1: Junker Sign probability presets & custom pity.
            modeEntry = config.Define(
                "mode",
                DefaultJunkerMode,
                junkerSection,
                () => Loc("cfg_mode_label", "Strength Preset"),
                JunkerModeChoices,
                () => Loc("cfg_mode_tooltip",
                    "Choose the Junker Neon Sign attraction probability mode (applies immediately):\n"
                    + "- 45% +20%/day (Pity) [Default]: Starts at 45%, gains +20% per missed day (45 -> 65 -> 85 -> 100%), resets to 45% on visit.\n"
                    + "- 100% (Guaranteed): Always 100% when normal customer slots remain.\n"
                    + "- 45% +15%/day (Mild): Starts at 45%, gains +15% per missed day (45 -> 60 -> 75 -> 90 -> 100%).\n"
                    + "- 75% +25%/day (Strong): Starts at 75%, guaranteed 100% the next day if missed.\n"
                    + "- Custom: Uses the Custom Base Chance and Custom Missed-Day Bonus fields below.\n"
                    + "- Game Default (Vanilla): Do not change the chance (vanilla pity: 45 -> 67 -> 90 -> 100%)."),
                requiresRestart: false);

            customBaseChanceEntry = config.Define(
                "custom_base_chance",
                45,
                junkerSection,
                () => Loc("cfg_custom_base_label", "Custom Base Chance (%)"),
                min: null,
                max: null,
                tooltip: () => Loc("cfg_custom_base_tooltip",
                    "Only used when Strength Preset is set to Custom. Integer from 0 to 100 (vanilla is 45)."),
                requiresRestart: false);

            customMissBonusEntry = config.Define(
                "custom_miss_bonus",
                20,
                junkerSection,
                () => Loc("cfg_custom_bonus_label", "Custom Missed-Day Bonus (%)"),
                min: null,
                max: null,
                tooltip: () => Loc("cfg_custom_bonus_tooltip",
                    "Only used when Strength Preset is set to Custom. Added per day the sign is in the Display Case without the merchant visiting, capped at 100%, and resets to base chance once they visit (0 disables pity)."),
                requiresRestart: false);

            // Section 2: Showcase Queue settings.
            sortModeEntry = config.Define(
                "sort_mode",
                DefaultSortMode,
                queueSection,
                () => Loc("cfg_sort_mode_label", "Within-Tier Sort Strategy"),
                SortModeChoices,
                () => Loc("cfg_sort_mode_tooltip",
                    "Controls how attractions within the same Custom Priority tier are ordered (applies immediately and updates the Clientele UI):\n"
                    + "- 100% First (Recommended) [Default]: Moves all 100% entries (vanilla pity and modded certificates) to the top of their tier while keeping the relative order of everything else.\n"
                    + "- Highest Chance First: Sorts entries from highest chance to lowest within each tier (ties keep original order).\n"
                    + "- Daily Random Order: Deterministically shuffles entries within each tier once per day so lower-priority signs and modded certificates get fair turns.\n"
                    + "- Vanilla Order: Keeps the original order within each tier."),
                requiresRestart: false);

            preventWastedSlotsEntry = config.Define(
                "prevent_wasted_slots",
                true,
                queueSection,
                () => Loc("cfg_prevent_wasted_label", "Prevent Wasted Customer Slots"),
                () => Loc("cfg_prevent_wasted_tooltip",
                    "Recommended ON. In vanilla, a rolled display-case customer always consumes a random-customer slot even if AddClient blocks them or a duplicate client with the same ID is already queued (and later removed by ClientGenCheck). When enabled, blocked or duplicate rolls do not waste a slot and the queue continues to the next attraction."),
                requiresRestart: false);

            guaranteedBypassLimitEntry = config.Define(
                "guaranteed_bypass_limit",
                false,
                queueSection,
                () => Loc("cfg_bypass_limit_label", "Let 100% Entries Bypass Slot Limit"),
                () => Loc("cfg_bypass_limit_tooltip",
                    "Default OFF (preserves vanilla slot balance). When ON, as long as random-customer slots >= 1, all 100% display-case attractions will visit even if they exceed the normal customer slot cap, without spawning extra filler customers."),
                requiresRestart: false);

            // Section 3: Unified 1..5 per-item priorities (Junker Neon Sign defaults to 2 - High).
            priorityEntries.Clear();
            DefinePriority(config, prioritySection, KeySignRuinedMachine, "cfg_prio_sign_ruined_machine", "Junker Neon Sign", DefaultJunkerTier);
            DefinePriority(config, prioritySection, KeySignFirearmHeavy, "cfg_prio_sign_firearm_heavy", "Heavy Firearm Sign (25%)", DefaultTier);
            DefinePriority(config, prioritySection, KeySignFirearm, "cfg_prio_sign_firearm", "Firearm Sign (40%)", DefaultTier);
            DefinePriority(config, prioritySection, KeyAppraisalCert, "cfg_prio_appraisal_cert", "Appraisal Certificate", DefaultTier);
            DefinePriority(config, prioritySection, KeyGunPermits, "cfg_prio_gun_permits", "Gun Permits (Tier 1-3)", DefaultTier);
            DefinePriority(config, prioritySection, KeyBlackLamp, "cfg_prio_black_lamp", "Black Lamp", DefaultTier);
            DefinePriority(config, prioritySection, KeyScavToken, "cfg_prio_scav_token", "Scavenger Token", DefaultTier);
            DefinePriority(config, prioritySection, KeySignMaterial, "cfg_prio_sign_material", "Material Sign (75%)", DefaultTier);
            DefinePriority(config, prioritySection, KeySignWater, "cfg_prio_sign_water", "Water Sign (75%)", DefaultTier);
            DefinePriority(config, prioritySection, KeySignFood, "cfg_prio_sign_food", "Food Sign (75%)", DefaultTier);
            DefinePriority(config, prioritySection, KeySignMedical, "cfg_prio_sign_medical", "Medical Sign (75%)", DefaultTier);
            DefinePriority(config, prioritySection, KeySignHousehold, "cfg_prio_sign_household", "Household Sign (75%)", DefaultTier);
            DefinePriority(config, prioritySection, KeyModded, "cfg_prio_modded", "Modded Signs & Certificates", DefaultTier);

            SanitizeCustomEntries();
        }

        private static void DefinePriority(ModConfig config, string section, string key, string locKey, string fallbackLabel, string defaultTier)
        {
            priorityEntries[key] = config.Define(
                key,
                defaultTier,
                section,
                () => Loc(locKey, fallbackLabel),
                PriorityTierChoices,
                () => Loc("cfg_prio_item_tooltip",
                    "Priority tier from 1 (Highest) to 5 (Lowest). Lower numbers always roll first; items in the same tier are ordered by the Within-Tier Sort Strategy above.\n"
                    + "Default: Junker Neon Sign is 2 - High, all others are 3 - Normal. Tip: raising a low-chance sign like Heavy Firearm Sign (25%) to 1 lets it roll first without wasting a slot when it misses."),
                requiresRestart: false);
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

        internal static (int baseChance, int missBonus) ResolveJunkerSettings(string mode, int customBase, int customBonus)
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

        internal static (int baseChance, int missBonus) GetJunkerSettings()
        {
            string mode = modeEntry != null ? modeEntry.Value : DefaultJunkerMode;
            int customBase = customBaseChanceEntry != null ? customBaseChanceEntry.Value : 45;
            int customBonus = customMissBonusEntry != null ? customMissBonusEntry.Value : 20;
            return ResolveJunkerSettings(mode, customBase, customBonus);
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

        internal static int GetEffectiveJunkerChance()
        {
            var (baseChance, missBonus) = GetJunkerSettings();
            int daysMissed = missBonus > 0 ? GetDaysMissed() : 0;
            return ComputeEffectiveChance(baseChance, missBonus, daysMissed);
        }

        internal static bool HasActiveJunkerPityBonus()
        {
            var (baseChance, missBonus) = GetJunkerSettings();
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
            var (_, missBonus) = GetJunkerSettings();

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
            log?.Log($"Junker merchant did not visit today; missed streak is now {nextMissed} (next chance: {GetEffectiveJunkerChance()}%).");
        }

        internal static string GetCategoryKey(string clientId, string itemId)
        {
            if (!string.IsNullOrEmpty(itemId))
            {
                switch (itemId)
                {
                    case "permit_gun_1":
                    case "permit_gun_2":
                    case "permit_gun_3":
                        return KeyGunPermits;
                    case "scav_token":
                        return KeyScavToken;
                    case "black_lamp":
                        return KeyBlackLamp;
                    case "sign_water":
                        return KeySignWater;
                    case "sign_food":
                        return KeySignFood;
                    case "sign_material":
                        return KeySignMaterial;
                    case "sign_ruined_machine":
                        return KeySignRuinedMachine;
                    case "sign_medical":
                        return KeySignMedical;
                    case "sign_household":
                        return KeySignHousehold;
                    case "cert1":
                    case "cert2":
                    case "cert3":
                    case "cert4":
                        return KeyAppraisalCert;
                    case "sign_firearm":
                        return KeySignFirearm;
                    case "sign_firearm_heavy":
                        return KeySignFirearmHeavy;
                }
            }

            if (!string.IsNullOrEmpty(clientId))
            {
                switch (clientId)
                {
                    case "ll_gun_buyer":
                    case "merc_gun_buyer":
                    case "ul_gun_buyer":
                        return KeyGunPermits;
                    case "rm_scav":
                        return KeySignRuinedMachine;
                    case "scavAppraisalRandom":
                        return KeyAppraisalCert;
                    case "ul_gun_seller":
                        return KeySignFirearmHeavy;
                }
            }

            return KeyModded;
        }

        internal static int ParseTierRank(string tierValue, int fallback = 3)
        {
            if (string.IsNullOrEmpty(tierValue))
            {
                return fallback;
            }
            switch (tierValue)
            {
                case TierHighest:
                    return 1;
                case TierHigh:
                    return 2;
                case TierNormal:
                    return 3;
                case TierLow:
                    return 4;
                case TierLowest:
                    return 5;
                default:
                    if (tierValue[0] >= '1' && tierValue[0] <= '5')
                    {
                        return tierValue[0] - '0';
                    }
                    return fallback;
            }
        }

        internal static int GetDefaultTierRank(string categoryKey)
        {
            return string.Equals(categoryKey, KeySignRuinedMachine, StringComparison.Ordinal) ? 2 : 3;
        }

        internal static int GetPriorityRank(string clientId, string itemId)
        {
            string key = GetCategoryKey(clientId, itemId);
            int fallback = GetDefaultTierRank(key);
            if (priorityEntries.TryGetValue(key, out ConfigEntry<string> entry) && entry != null)
            {
                return ParseTierRank(entry.Value, fallback);
            }
            return fallback;
        }

        internal static void ApplyToPrediction(List<(string, int, string)> prediction)
        {
            if (prediction == null || prediction.Count == 0)
            {
                return;
            }

            int? junkerChance = IsVanillaJunkerMode ? (int?)null : GetEffectiveJunkerChance();
            int daySeed = StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0;
            uint storeSeed = ComputeStringHash32(PlayerStore.Instance != null ? PlayerStore.Instance.storeName : null);
            ApplyToPredictionCore(prediction, junkerChance, SortMode, daySeed, storeSeed, GetPriorityRank);
        }

        internal static void ApplyToPredictionCore(
            List<(string, int, string)> prediction,
            int? junkerOverrideChance,
            string sortMode,
            int daySeed,
            uint storeSeed,
            Func<string, string, int> getPriorityRank = null)
        {
            if (prediction == null || prediction.Count == 0)
            {
                return;
            }

            // Step 1: Apply Junker Neon Sign chance override before sorting so sort modes see the final chance.
            if (junkerOverrideChance.HasValue)
            {
                int targetChance = ClampPercent(junkerOverrideChance.Value);
                for (int i = 0; i < prediction.Count; i++)
                {
                    var entry = prediction[i];
                    if (IsRuinedMachineEntry(entry) && entry.Item2 != targetChance)
                    {
                        prediction[i] = (entry.Item1, targetChance, entry.Item3);
                    }
                }
            }

            // Step 2: Sort by custom priority tier (1..5) and then within-tier sort strategy.
            int count = prediction.Count;
            if (count <= 1)
            {
                return;
            }

            int[] tiers = new int[count];
            bool hasCustomTiers = false;
            int firstTier = 3;

            for (int i = 0; i < count; i++)
            {
                int t = getPriorityRank != null
                    ? getPriorityRank(prediction[i].Item1, prediction[i].Item3)
                    : GetDefaultTierRank(GetCategoryKey(prediction[i].Item1, prediction[i].Item3));
                tiers[i] = t;
                if (i == 0)
                {
                    firstTier = t;
                }
                else if (t != firstTier)
                {
                    hasCustomTiers = true;
                }
            }

            if (string.Equals(sortMode, ModeVanillaOrder, StringComparison.Ordinal) && !hasCustomTiers)
            {
                return;
            }

            ulong[] dailyKeys = null;
            if (string.Equals(sortMode, ModeDailyRandom, StringComparison.Ordinal))
            {
                dailyKeys = new ulong[count];
                var seenCounts = new Dictionary<string, int>(count, StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    var entry = prediction[i];
                    string pairKey = (entry.Item1 ?? string.Empty) + "|" + (entry.Item3 ?? string.Empty);
                    seenCounts.TryGetValue(pairKey, out int occ);
                    seenCounts[pairKey] = occ + 1;
                    dailyKeys[i] = ComputeDailyKey(daySeed, storeSeed, entry.Item1, entry.Item3, occ);
                }
            }

            // Stable insertion sort: primary = tier ascending (1..5), secondary = sortMode, tie-breaker = original order.
            for (int i = 1; i < count; i++)
            {
                var currentItem = prediction[i];
                int currentTier = tiers[i];
                ulong currentDaily = dailyKeys != null ? dailyKeys[i] : 0UL;

                int j = i - 1;
                while (j >= 0 && ShouldComeBefore(
                    currentTier, currentItem.Item2, currentDaily,
                    tiers[j], prediction[j].Item2, dailyKeys != null ? dailyKeys[j] : 0UL,
                    sortMode))
                {
                    prediction[j + 1] = prediction[j];
                    tiers[j + 1] = tiers[j];
                    if (dailyKeys != null)
                    {
                        dailyKeys[j + 1] = dailyKeys[j];
                    }
                    j--;
                }

                prediction[j + 1] = currentItem;
                tiers[j + 1] = currentTier;
                if (dailyKeys != null)
                {
                    dailyKeys[j + 1] = currentDaily;
                }
            }
        }

        private static bool ShouldComeBefore(
            int aTier, int aChance, ulong aDaily,
            int bTier, int bChance, ulong bDaily,
            string sortMode)
        {
            if (aTier != bTier)
            {
                return aTier < bTier;
            }

            switch (sortMode)
            {
                case ModeVanillaOrder:
                    return false;
                case ModeHighestChanceFirst:
                    return aChance > bChance;
                case ModeDailyRandom:
                    return aDaily < bDaily;
                case ModeGuaranteedFirst:
                default:
                    bool aGuaranteed = aChance >= 100;
                    bool bGuaranteed = bChance >= 100;
                    return aGuaranteed && !bGuaranteed;
            }
        }

        internal static ulong ComputeDailyKey(int daySeed, uint storeSeed, string clientId, string itemId, int occurrence)
        {
            unchecked
            {
                const ulong fnvOffset = 14695981039346656037UL;
                const ulong fnvPrime = 1099511628211UL;

                ulong h = fnvOffset;
                h = (h ^ (ulong)(uint)daySeed) * fnvPrime;
                h = (h ^ (ulong)storeSeed) * fnvPrime;
                h = (h ^ (ulong)(uint)occurrence) * fnvPrime;

                if (clientId != null)
                {
                    for (int i = 0; i < clientId.Length; i++)
                    {
                        h = (h ^ clientId[i]) * fnvPrime;
                    }
                }
                h = (h ^ 0xFFUL) * fnvPrime;
                if (itemId != null)
                {
                    for (int i = 0; i < itemId.Length; i++)
                    {
                        h = (h ^ itemId[i]) * fnvPrime;
                    }
                }

                // SplitMix64 finalizer for strong day-to-day avalanche.
                h += 0x9E3779B97F4A7C15UL;
                h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
                h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
                return h ^ (h >> 31);
            }
        }

        internal static uint ComputeStringHash32(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0u;
            }

            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < text.Length; i++)
                {
                    h = (h ^ text[i]) * 16777619u;
                }
                return h;
            }
        }

        internal static int RunDisplayCaseRollCore(
            List<(string clientId, int chance, string itemId)> prediction,
            int normalCustomerCount,
            bool preventWastedSlots,
            bool guaranteedBypassLimit,
            Func<string, bool> isAlreadyQueued,
            Func<int, bool> rollFunc,
            Func<string, string, bool> tryCreateAndAdd,
            HashSet<string> spawnedIds)
        {
            if (prediction == null || prediction.Count == 0)
            {
                return 0;
            }

            int usedSlots = 0;
            for (int i = 0; i < prediction.Count; i++)
            {
                var entry = prediction[i];
                string clientId = entry.clientId;
                int chance = entry.chance;
                string attractedItemId = entry.itemId;

                bool isGuaranteedBypass = guaranteedBypassLimit && normalCustomerCount > 0 && chance >= 100;
                if (usedSlots >= normalCustomerCount && !isGuaranteedBypass)
                {
                    if (!guaranteedBypassLimit)
                    {
                        break;
                    }
                    continue;
                }

                // Avoid wasting a slot if the same client ID is already queued today
                // (would otherwise be removed by ClientGenCheck()).
                if (preventWastedSlots && isAlreadyQueued(clientId))
                {
                    spawnedIds.Add(clientId);
                    continue;
                }

                if (!rollFunc(chance))
                {
                    continue;
                }

                if (tryCreateAndAdd(clientId, attractedItemId))
                {
                    spawnedIds.Add(clientId);
                    usedSlots++;
                }
            }

            return usedSlots;
        }

        internal static bool HasClientInStack(StoreClientManager manager, string clientId)
        {
            if (manager == null || manager.clientStack == null || string.IsNullOrEmpty(clientId))
            {
                return false;
            }

            List<StoreClient> stack = manager.clientStack;
            for (int i = 0; i < stack.Count; i++)
            {
                StoreClient c = stack[i];
                if (c != null && string.Equals(c.identifier, clientId, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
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
    internal static class ShowcaseHelperUnifiedPatch
    {
        // Run after normal-priority mod additions (e.g. modded certificates) and Priority.Last overrides
        // so both the Junker Sign chance override and unified priority sorting apply to the full list.
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last - 100)]
        private static void Postfix(List<(string, int, string)> __result)
        {
            UnifiedShowcaseState.ApplyToPrediction(__result);
        }
    }

    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.OnGunBuyersRolled))]
    internal static class ShowcaseHelperJunkerRollTrackerPatch
    {
        [HarmonyPostfix]
        private static void Postfix(List<(string, int, string)> prediction, HashSet<string> spawnedIds)
        {
            if (UnifiedShowcaseState.IsVanillaJunkerMode)
            {
                return;
            }
            UnifiedShowcaseState.OnDisplayCaseRolled(prediction, spawnedIds);
        }
    }

    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetChanceSuffix))]
    internal static class ShowcaseHelperJunkerSuffixPatch
    {
        [HarmonyPostfix]
        private static void Postfix(string clientId, ref string __result)
        {
            if (!string.Equals(clientId, UnifiedShowcaseState.RuinedMachineClientId, StringComparison.Ordinal)
                || UnifiedShowcaseState.IsVanillaJunkerMode)
            {
                return;
            }

            // Override vanilla junker-sign pity marker so "*" reflects this mod's active pity state.
            __result = UnifiedShowcaseState.HasActiveJunkerPityBonus() ? "*" : string.Empty;
        }
    }

    [HarmonyPatch(typeof(StoreClientManager), nameof(StoreClientManager.HandleNormalClient))]
    internal static class StoreClientManagerHandleNormalClientPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(StoreClientManager __instance)
        {
            bool preventWasted = UnifiedShowcaseState.PreventWastedSlots;
            bool bypassLimit = UnifiedShowcaseState.GuaranteedBypassesLimit;

            if (!preventWasted && !bypassLimit)
            {
                return true;
            }

            __instance.UpdateTracker();
            int normalCustomerCount = __instance.GetNormalCustomerCount();
            List<(string, int, string)> displayCasePrediction = ShowcaseHelper.GetDisplayCasePrediction();
            ShowcaseHelper.ClearPendingSupplierPicks();
            HashSet<string> spawnedIds = new HashSet<string>();

            int usedSlots = UnifiedShowcaseState.RunDisplayCaseRollCore(
                displayCasePrediction,
                normalCustomerCount,
                preventWasted,
                bypassLimit,
                clientId => UnifiedShowcaseState.HasClientInStack(__instance, clientId),
                chance => RNG.Roll(chance),
                (clientId, attractedItemId) =>
                {
                    StoreClient storeClient = StoreClientListDict.CreateStoreClient(clientId);
                    if (storeClient == null)
                    {
                        return false;
                    }

                    if (preventWasted && UnifiedShowcaseState.HasClientInStack(__instance, storeClient.identifier))
                    {
                        spawnedIds.Add(clientId);
                        return false;
                    }

                    storeClient.attractedItemId = attractedItemId;
                    int countBefore = __instance.clientStack != null ? __instance.clientStack.Count : 0;
                    __instance.AddClient(storeClient);
                    if (!preventWasted)
                    {
                        return true;
                    }

                    int countAfter = __instance.clientStack != null ? __instance.clientStack.Count : 0;
                    return countAfter > countBefore;
                },
                spawnedIds);

            ShowcaseHelper.OnGunBuyersRolled(displayCasePrediction, spawnedIds);
            AppraisalRankHelper.OnCustomerRolled(displayCasePrediction, spawnedIds);
            ShowcaseHelper.OnRuinedMachineSignRolled(displayCasePrediction, spawnedIds);

            if ((!PlayerStore.Instance.skipIntro && StoreStation.Instance.dayCounter <= 13)
                || (PlayerStore.Instance.skipIntro && StoreStation.Instance.dayCounter == 1))
            {
                return false;
            }

            int remaining = normalCustomerCount - usedSlots;
            if (remaining < 0)
            {
                remaining = 0;
            }
            if (__instance.isTodayWantedQueued && remaining > 0)
            {
                remaining--;
            }
            for (int i = 0; i < remaining; i++)
            {
                StoreClient filler = __instance.PickClient();
                if (filler != null)
                {
                    __instance.AddClient(filler);
                }
            }

            return false;
        }
    }
}
