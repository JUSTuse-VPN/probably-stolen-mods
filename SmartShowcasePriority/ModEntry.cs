using System;
using System.Collections.Generic;
using HarmonyLib;

namespace SmartShowcasePriority
{
    public class ModEntry : IMod
    {
        private ModLog log;

        public void Init(ModManifest manifest)
        {
            log = new ModLog(manifest);
            ShowcasePriorityState.Initialize(manifest.ID, log);
            log.Log(
                $"Initialized v{manifest.ModVersion}: sort='{ShowcasePriorityState.SortMode}', "
                + $"preventWastedSlots={ShowcasePriorityState.PreventWastedSlots}, "
                + $"guaranteedBypassLimit={ShowcasePriorityState.GuaranteedBypassesLimit}.");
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
            if (!string.Equals(appliedModId, ShowcasePriorityState.ModId, StringComparison.Ordinal))
            {
                return;
            }

            log?.Log(
                $"Config applied: sort='{ShowcasePriorityState.SortMode}', "
                + $"preventWastedSlots={ShowcasePriorityState.PreventWastedSlots}, "
                + $"guaranteedBypassLimit={ShowcasePriorityState.GuaranteedBypassesLimit}.");

            if (ClienteleUIManager.Instance != null)
            {
                ClienteleUIManager.Instance.RefreshUI();
            }
        }
    }

    internal static class ShowcasePriorityState
    {
        internal const string DefaultModId = "smart_showcase_priority";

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

        internal const string TierHighest = "1 - Highest (最高)";
        internal const string TierHigh = "2 - High (高)";
        internal const string TierNormal = "3 - Normal (默认)";
        internal const string TierLow = "4 - Low (低)";
        internal const string TierLowest = "5 - Lowest (最低)";

        internal const string DefaultTier = TierNormal;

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
        private static ConfigEntry<string> sortModeEntry;
        private static ConfigEntry<bool> preventWastedSlotsEntry;
        private static ConfigEntry<bool> guaranteedBypassLimitEntry;
        private static readonly Dictionary<string, ConfigEntry<string>> priorityEntries =
            new Dictionary<string, ConfigEntry<string>>(StringComparer.Ordinal);

        internal static string SortMode => sortModeEntry != null ? sortModeEntry.Value : DefaultSortMode;

        internal static bool PreventWastedSlots => preventWastedSlotsEntry == null || preventWastedSlotsEntry.Value;

        internal static bool GuaranteedBypassesLimit => guaranteedBypassLimitEntry != null && guaranteedBypassLimitEntry.Value;

        internal static void Initialize(string modId, ModLog modLog)
        {
            ModId = string.IsNullOrEmpty(modId) ? DefaultModId : modId;
            log = modLog;

            ModConfig config = ModHelper.GetConfig(ModId);
            const string generalSection = "Showcase Priority / 展示柜招揽优化";
            const string prioritySection = "Custom Priority / 各项自定义优先度 (1 最高 ~ 5 最低)";

            sortModeEntry = config.Define(
                "sort_mode",
                DefaultSortMode,
                generalSection,
                () => Loc("cfg_sort_mode_label", "Attraction Priority Order"),
                SortModeChoices,
                () => Loc("cfg_sort_mode_tooltip",
                    "Controls how attractions within the same Custom Priority tier are ordered (applies immediately and updates the Clientele UI):\n"
                    + "- 100% First (Recommended) [Default]: Moves all 100% entries (vanilla pity and modded certificates) to the top while keeping the relative order of everything else.\n"
                    + "- Highest Chance First: Sorts entries from highest chance to lowest (ties keep original order).\n"
                    + "- Daily Random Order: Deterministically shuffles the order once per day so lower-priority signs and modded certificates get fair turns.\n"
                    + "- Vanilla Order: Keeps the original order within the same priority tier."),
                requiresRestart: false);

            preventWastedSlotsEntry = config.Define(
                "prevent_wasted_slots",
                true,
                generalSection,
                () => Loc("cfg_prevent_wasted_label", "Prevent Wasted Customer Slots"),
                () => Loc("cfg_prevent_wasted_tooltip",
                    "Recommended ON. In vanilla, a rolled display-case customer always consumes a random-customer slot even if AddClient blocks them or a duplicate client with the same ID is already queued (and later removed by ClientGenCheck). When enabled, blocked or duplicate rolls do not waste a slot and the queue continues to the next attraction."),
                requiresRestart: false);

            guaranteedBypassLimitEntry = config.Define(
                "guaranteed_bypass_limit",
                false,
                generalSection,
                () => Loc("cfg_bypass_limit_label", "Let 100% Entries Bypass Slot Limit"),
                () => Loc("cfg_bypass_limit_tooltip",
                    "Default OFF (preserves vanilla slot balance). When ON, as long as random-customer slots >= 1, all 100% display-case attractions will visit even if they exceed the normal customer slot cap, without spawning extra filler customers."),
                requiresRestart: false);

            priorityEntries.Clear();
            DefinePriority(config, prioritySection, KeySignFirearmHeavy, "cfg_prio_sign_firearm_heavy", "Heavy Firearm Sign (25%)");
            DefinePriority(config, prioritySection, KeySignFirearm, "cfg_prio_sign_firearm", "Firearm Sign (40%)");
            DefinePriority(config, prioritySection, KeySignRuinedMachine, "cfg_prio_sign_ruined_machine", "Junker Neon Sign");
            DefinePriority(config, prioritySection, KeyAppraisalCert, "cfg_prio_appraisal_cert", "Appraisal Certificate");
            DefinePriority(config, prioritySection, KeyGunPermits, "cfg_prio_gun_permits", "Gun Permits (Tier 1-3)");
            DefinePriority(config, prioritySection, KeyBlackLamp, "cfg_prio_black_lamp", "Black Lamp");
            DefinePriority(config, prioritySection, KeyScavToken, "cfg_prio_scav_token", "Scavenger Token");
            DefinePriority(config, prioritySection, KeySignMaterial, "cfg_prio_sign_material", "Material Sign (75%)");
            DefinePriority(config, prioritySection, KeySignWater, "cfg_prio_sign_water", "Water Sign (75%)");
            DefinePriority(config, prioritySection, KeySignFood, "cfg_prio_sign_food", "Food Sign (75%)");
            DefinePriority(config, prioritySection, KeySignMedical, "cfg_prio_sign_medical", "Medical Sign (75%)");
            DefinePriority(config, prioritySection, KeySignHousehold, "cfg_prio_sign_household", "Household Sign (75%)");
            DefinePriority(config, prioritySection, KeyModded, "cfg_prio_modded", "Modded Signs & Certificates");
        }

        private static void DefinePriority(ModConfig config, string section, string key, string locKey, string fallbackLabel)
        {
            priorityEntries[key] = config.Define(
                key,
                DefaultTier,
                section,
                () => Loc(locKey, fallbackLabel),
                PriorityTierChoices,
                () => Loc("cfg_prio_item_tooltip",
                    "Priority tier from 1 (Highest) to 5 (Lowest). Lower numbers always roll first; items in the same tier are ordered by the Attraction Priority Order setting above. "
                    + "Tip: raising a low-chance sign like Heavy Firearm Sign (25%) to 1 lets it roll first without wasting a slot when it misses."),
                requiresRestart: false);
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

        internal static int ParseTierRank(string tierValue)
        {
            if (string.IsNullOrEmpty(tierValue))
            {
                return 3;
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
                    return 3;
            }
        }

        internal static int GetPriorityRank(string clientId, string itemId)
        {
            string key = GetCategoryKey(clientId, itemId);
            if (priorityEntries.TryGetValue(key, out ConfigEntry<string> entry) && entry != null)
            {
                return ParseTierRank(entry.Value);
            }
            return 3;
        }

        internal static void ApplySort(List<(string, int, string)> prediction)
        {
            if (prediction == null || prediction.Count <= 1)
            {
                return;
            }

            int daySeed = StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0;
            uint storeSeed = ComputeStringHash32(PlayerStore.Instance != null ? PlayerStore.Instance.storeName : null);
            ApplySortCore(prediction, SortMode, daySeed, storeSeed, GetPriorityRank);
        }

        internal static void ApplySortCore(
            List<(string, int, string)> prediction,
            string sortMode,
            int daySeed,
            uint storeSeed,
            Func<string, string, int> getPriorityRank = null)
        {
            if (prediction == null || prediction.Count <= 1)
            {
                return;
            }

            int count = prediction.Count;
            int[] tiers = new int[count];
            bool hasCustomTiers = false;
            int firstTier = 3;

            for (int i = 0; i < count; i++)
            {
                int t = getPriorityRank != null ? getPriorityRank(prediction[i].Item1, prediction[i].Item3) : 3;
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

            // Precompute daily keys once if needed.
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

            // Stable insertion sort:
            // Primary key: Custom Priority tier ascending (1 = Highest .. 5 = Lowest).
            // Secondary key (within same tier): selected SortMode.
            // Tie-breaker: original order (guaranteed by strict > check).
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

                // If the same client ID is already queued today (e.g. from an earlier event/lamp
                // or another tier of a modded certificate sharing the same client ID), adding a
                // duplicate would later be removed by ClientGenCheck() while wasting a slot.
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

        private static string Loc(string key, string fallback)
        {
            string value = ModHelper.GetLocalized(ModId, key);
            return string.IsNullOrEmpty(value) || string.Equals(value, key, StringComparison.Ordinal)
                ? fallback
                : value;
        }
    }

    [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.GetDisplayCasePrediction))]
    internal static class ShowcaseHelperPredictionSortPatch
    {
        // Run after normal-priority mod additions and after Priority.Last (0) chance overrides
        // such as GuaranteedJunkerSign, so all final chances and modded certificates are included.
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last - 100)]
        private static void Postfix(List<(string, int, string)> __result)
        {
            ShowcasePriorityState.ApplySort(__result);
        }
    }

    [HarmonyPatch(typeof(StoreClientManager), nameof(StoreClientManager.HandleNormalClient))]
    internal static class StoreClientManagerHandleNormalClientPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(StoreClientManager __instance)
        {
            bool preventWasted = ShowcasePriorityState.PreventWastedSlots;
            bool bypassLimit = ShowcasePriorityState.GuaranteedBypassesLimit;

            if (!preventWasted && !bypassLimit)
            {
                return true;
            }

            __instance.UpdateTracker();
            int normalCustomerCount = __instance.GetNormalCustomerCount();
            List<(string, int, string)> displayCasePrediction = ShowcaseHelper.GetDisplayCasePrediction();
            ShowcaseHelper.ClearPendingSupplierPicks();
            HashSet<string> spawnedIds = new HashSet<string>();

            int usedSlots = ShowcasePriorityState.RunDisplayCaseRollCore(
                displayCasePrediction,
                normalCustomerCount,
                preventWasted,
                bypassLimit,
                clientId => ShowcasePriorityState.HasClientInStack(__instance, clientId),
                chance => RNG.Roll(chance),
                (clientId, attractedItemId) =>
                {
                    StoreClient storeClient = StoreClientListDict.CreateStoreClient(clientId);
                    if (storeClient == null)
                    {
                        return false;
                    }

                    if (preventWasted && ShowcasePriorityState.HasClientInStack(__instance, storeClient.identifier))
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
