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

        internal static string ModId { get; private set; } = DefaultModId;

        private static ModLog log;
        private static ConfigEntry<string> sortModeEntry;
        private static ConfigEntry<bool> preventWastedSlotsEntry;
        private static ConfigEntry<bool> guaranteedBypassLimitEntry;

        internal static string SortMode => sortModeEntry != null ? sortModeEntry.Value : DefaultSortMode;

        internal static bool PreventWastedSlots => preventWastedSlotsEntry == null || preventWastedSlotsEntry.Value;

        internal static bool GuaranteedBypassesLimit => guaranteedBypassLimitEntry != null && guaranteedBypassLimitEntry.Value;

        internal static void Initialize(string modId, ModLog modLog)
        {
            ModId = string.IsNullOrEmpty(modId) ? DefaultModId : modId;
            log = modLog;

            ModConfig config = ModHelper.GetConfig(ModId);
            const string section = "Showcase Priority / 展示柜招揽优化";

            sortModeEntry = config.Define(
                "sort_mode",
                DefaultSortMode,
                section,
                () => Loc("cfg_sort_mode_label", "Attraction Priority Order"),
                SortModeChoices,
                () => Loc("cfg_sort_mode_tooltip",
                    "Controls the roll order of Display Case signs, permits, and certificates (applies immediately and updates the Clientele UI):\n"
                    + "- 100% First (Recommended) [Default]: Moves all 100% entries (vanilla pity and modded certificates) to the top while keeping the relative order of everything else.\n"
                    + "- Highest Chance First: Sorts entries from highest chance to lowest (ties keep original order).\n"
                    + "- Daily Random Order: Deterministically shuffles the order once per day so lower-priority signs and modded certificates get fair turns.\n"
                    + "- Vanilla Order: Keeps the original order and only applies the options below."),
                requiresRestart: false);

            preventWastedSlotsEntry = config.Define(
                "prevent_wasted_slots",
                true,
                section,
                () => Loc("cfg_prevent_wasted_label", "Prevent Wasted Customer Slots"),
                () => Loc("cfg_prevent_wasted_tooltip",
                    "Recommended ON. In vanilla, a rolled display-case customer always consumes a random-customer slot even if AddClient blocks them or a duplicate client with the same ID is already queued (and later removed by ClientGenCheck). When enabled, blocked or duplicate rolls do not waste a slot and the queue continues to the next attraction."),
                requiresRestart: false);

            guaranteedBypassLimitEntry = config.Define(
                "guaranteed_bypass_limit",
                false,
                section,
                () => Loc("cfg_bypass_limit_label", "Let 100% Entries Bypass Slot Limit"),
                () => Loc("cfg_bypass_limit_tooltip",
                    "Default OFF (preserves vanilla slot balance). When ON, as long as random-customer slots >= 1, all 100% display-case attractions will visit even if they exceed the normal customer slot cap, without spawning extra filler customers."),
                requiresRestart: false);
        }

        internal static void ApplySort(List<(string, int, string)> prediction)
        {
            if (prediction == null || prediction.Count <= 1)
            {
                return;
            }

            int daySeed = StoreStation.Instance != null ? StoreStation.Instance.dayCounter : 0;
            uint storeSeed = ComputeStringHash32(PlayerStore.Instance != null ? PlayerStore.Instance.storeName : null);
            ApplySortCore(prediction, SortMode, daySeed, storeSeed);
        }

        internal static void ApplySortCore(List<(string, int, string)> prediction, string sortMode, int daySeed, uint storeSeed)
        {
            if (prediction == null || prediction.Count <= 1)
            {
                return;
            }

            switch (sortMode)
            {
                case ModeVanillaOrder:
                    return;

                case ModeHighestChanceFirst:
                    // Stable insertion sort descending by chance (Item2).
                    for (int i = 1; i < prediction.Count; i++)
                    {
                        var current = prediction[i];
                        int j = i - 1;
                        while (j >= 0 && prediction[j].Item2 < current.Item2)
                        {
                            prediction[j + 1] = prediction[j];
                            j--;
                        }
                        prediction[j + 1] = current;
                    }
                    return;

                case ModeDailyRandom:
                    SortDailyDeterministic(prediction, daySeed, storeSeed);
                    return;

                case ModeGuaranteedFirst:
                default:
                    // Stable partition: entries with chance >= 100 first, preserving relative order.
                    int insertPos = 0;
                    for (int i = 0; i < prediction.Count; i++)
                    {
                        if (prediction[i].Item2 >= 100)
                        {
                            if (i != insertPos)
                            {
                                var item = prediction[i];
                                for (int j = i; j > insertPos; j--)
                                {
                                    prediction[j] = prediction[j - 1];
                                }
                                prediction[insertPos] = item;
                            }
                            insertPos++;
                        }
                    }
                    return;
            }
        }

        private static void SortDailyDeterministic(List<(string, int, string)> prediction, int daySeed, uint storeSeed)
        {
            int count = prediction.Count;
            var keys = new ulong[count];
            var seenCounts = new Dictionary<string, int>(count, StringComparer.Ordinal);

            for (int i = 0; i < count; i++)
            {
                var entry = prediction[i];
                string pairKey = (entry.Item1 ?? string.Empty) + "|" + (entry.Item3 ?? string.Empty);
                seenCounts.TryGetValue(pairKey, out int occ);
                seenCounts[pairKey] = occ + 1;
                keys[i] = ComputeDailyKey(daySeed, storeSeed, entry.Item1, entry.Item3, occ);
            }

            // Stable insertion sort ascending by deterministic hash key.
            for (int i = 1; i < count; i++)
            {
                var currentItem = prediction[i];
                ulong currentKey = keys[i];
                int j = i - 1;
                while (j >= 0 && keys[j] > currentKey)
                {
                    prediction[j + 1] = prediction[j];
                    keys[j + 1] = keys[j];
                    j--;
                }
                prediction[j + 1] = currentItem;
                keys[j + 1] = currentKey;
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

        internal static void LogDebug(string message)
        {
            log?.Log(message);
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
