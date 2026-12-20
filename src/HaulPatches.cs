using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace DspNoEmptyLegs
{
    /// <summary>
    /// Harmony hooks for the two moments where an interstellar logistics vessel would otherwise
    /// travel with an empty hold:
    /// 1. Dispatched empty from its owner station to fetch cargo (DetermineDispatch).
    /// 2. Unloaded at the remote station and docked empty before returning (InternalTickRemote).
    ///
    /// Both hooks only rewrite the ship into a regular vanilla cargo trip. No custom save data is
    /// used, so saves stay compatible with vanilla and with removing the mod later.
    /// Planetary logistics drones are intentionally untouched: vanilla drones already pick up
    /// partial return cargo after a loaded delivery, and 1.1.1 removed the experimental drone hooks.
    /// </summary>
    internal static class HaulPatches
    {
        private static readonly Dictionary<int, int[]> CursorsByOwner = new Dictionary<int, int[]>();
        private static readonly HashSet<string> LoggedErrors = new HashSet<string>();

        private struct StationPairSource : IHaulPairSource
        {
            public SupplyDemandPair[] Pairs;

            public HaulPair GetPair(int index)
            {
                SupplyDemandPair p = Pairs[index];
                return new HaulPair(p.supplyId, p.supplyIndex, p.demandId, p.demandIndex);
            }
        }

        internal static bool InstallOutboundPatch(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(typeof(StationComponent), nameof(StationComponent.DetermineDispatch));
            if (target == null)
            {
                Plugin.LogError("Cannot find StationComponent.DetermineDispatch.");
                return false;
            }

            MethodInfo postfix = AccessTools.Method(typeof(HaulPatches), nameof(DetermineDispatchPostfix));
            if (postfix == null)
            {
                Plugin.LogError("Cannot find HaulPatches.DetermineDispatchPostfix.");
                return false;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            return true;
        }

        internal static bool InstallReturnPatch(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(typeof(StationComponent), nameof(StationComponent.InternalTickRemote));
            if (target == null)
            {
                Plugin.LogError("Cannot find StationComponent.InternalTickRemote.");
                return false;
            }

            MethodInfo postfix = AccessTools.Method(typeof(HaulPatches), nameof(InternalTickRemotePostfix));
            if (postfix == null)
            {
                Plugin.LogError("Cannot find HaulPatches.InternalTickRemotePostfix.");
                return false;
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            return true;
        }

        /// <summary>Runs right after a station dispatches one ship. Fills an empty outbound ship before takeoff.</summary>
        private static void DetermineDispatchPostfix(
            StationComponent __instance,
            int shipCarries,
            StationComponent[] gStationPool,
            TrafficStatistics tstat)
        {
            try
            {
                DetermineDispatchCore(__instance, shipCarries, gStationPool, tstat);
            }
            catch (Exception ex)
            {
                // Never let an unexpected save state break the game's dispatch tick.
                LogErrorOnce("Outbound backfill threw an exception; skipped this tick.", ex);
            }
        }

        private static void DetermineDispatchCore(
            StationComponent owner,
            int shipCarries,
            StationComponent[] gStationPool,
            TrafficStatistics tstat)
        {
            if (!Plugin.OutboundEnabled || !Plugin.OutboundPatchHealthy)
            {
                return;
            }

            if (owner == null || shipCarries <= 0 || owner.workShipCount <= 0 ||
                owner.workShipDatas == null || owner.workShipOrders == null)
            {
                return;
            }

            int limit = Math.Min(owner.workShipCount, Math.Min(owner.workShipDatas.Length, owner.workShipOrders.Length));
            for (int j = 0; j < limit; j++)
            {
                // Only ships that have not lifted off yet (stage -2 is the pre-launch period).
                if (owner.workShipDatas[j].itemCount != 0 ||
                    owner.workShipDatas[j].direction <= 0 ||
                    owner.workShipDatas[j].stage != -2 ||
                    owner.workShipDatas[j].otherGId <= 0)
                {
                    continue;
                }

                if (!TryGetStation(gStationPool, owner.workShipDatas[j].otherGId, out StationComponent dest))
                {
                    continue;
                }
                if (dest.gid == owner.gid)
                {
                    continue;
                }

                TryBackfillOutbound(owner, j, dest, shipCarries, tstat);
            }
        }

        /// <summary>Runs after a station tick. Loads return cargo onto empty ships docked at a remote station.</summary>
        private static void InternalTickRemotePostfix(
            StationComponent __instance,
            PlanetFactory factory,
            int shipCarries,
            StationComponent[] gStationPool)
        {
            try
            {
                InternalTickRemoteCore(__instance, factory, shipCarries, gStationPool);
            }
            catch (Exception ex)
            {
                // Never let an unexpected save state break the station simulation tick.
                LogErrorOnce("Return backfill threw an exception; skipped this tick.", ex);
            }
        }

        private static void InternalTickRemoteCore(
            StationComponent owner,
            PlanetFactory factory,
            int shipCarries,
            StationComponent[] gStationPool)
        {
            if (!Plugin.ReturnEnabled || !Plugin.ReturnPatchHealthy)
            {
                return;
            }

            if (owner == null || shipCarries <= 0 || owner.workShipCount <= 0 ||
                owner.workShipDatas == null || owner.workShipOrders == null ||
                owner.storage == null || gStationPool == null)
            {
                return;
            }
            if (!HasUsableRemotePairs(owner))
            {
                return;
            }

            int limit = Math.Min(owner.workShipCount, Math.Min(owner.workShipDatas.Length, owner.workShipOrders.Length));
            TrafficStatistics traffic = null;
            bool trafficResolved = false;

            for (int j = 0; j < limit; j++)
            {
                // stage 2 + direction < 0 means docked at the remote station after unloading, before launch.
                if (owner.workShipDatas[j].itemCount != 0 ||
                    owner.workShipDatas[j].direction >= 0 ||
                    owner.workShipDatas[j].stage != 2 ||
                    owner.workShipDatas[j].otherGId <= 0)
                {
                    continue;
                }

                if (!TryGetStation(gStationPool, owner.workShipDatas[j].otherGId, out StationComponent dest))
                {
                    continue;
                }
                if (dest.gid == owner.gid)
                {
                    continue;
                }

                if (!trafficResolved)
                {
                    trafficResolved = true;
                    if (factory != null && factory.gameData != null && factory.gameData.statistics != null)
                    {
                        traffic = factory.gameData.statistics.traffic;
                    }
                }

                TryBackfillReturn(owner, j, dest, shipCarries, traffic);
            }
        }

        private static bool TryBackfillOutbound(
            StationComponent owner,
            int shipIndex,
            StationComponent dest,
            int shipCarries,
            TrafficStatistics tstat)
        {
            if (!CanUseRemotePairs(owner, out SupplyDemandPair[] pairs, out int[] offsets))
            {
                return false;
            }

            HaulSlot[] ownerSlots = SnapshotSlots(owner);
            HaulSlot[] destSlots = SnapshotSlots(dest);
            if (ownerSlots == null || destSlots == null)
            {
                return false;
            }

            int[] groups = HaulRules.GetSearchGroups((HaulRoutePriority)(int)owner.routePriority);
            var source = new StationPairSource { Pairs = pairs };
            if (!HaulRules.TrySelectCargo(
                    ownerSlots,
                    destSlots,
                    source,
                    offsets,
                    groups,
                    owner.gid,
                    dest.gid,
                    true,
                    shipCarries,
                    GetCursors(owner.gid),
                    out HaulPlan plan))
            {
                return false;
            }

            if (!ApplyOutbound(owner, shipIndex, dest, shipCarries, plan, tstat, out int itemId, out int count))
            {
                return false;
            }

            if (Plugin.VerboseLog)
            {
                Plugin.LogInfo("[顺路带货] 去程：站#" + owner.gid + " → 站#" + dest.gid +
                               "，物品#" + itemId + " ×" + count + "（船位 " + shipIndex + "）");
            }
            return true;
        }

        private static bool TryBackfillReturn(
            StationComponent owner,
            int shipIndex,
            StationComponent dest,
            int shipCarries,
            TrafficStatistics traffic)
        {
            if (!CanUseRemotePairs(owner, out SupplyDemandPair[] pairs, out int[] offsets))
            {
                return false;
            }

            HaulSlot[] ownerSlots = SnapshotSlots(owner);
            HaulSlot[] destSlots = SnapshotSlots(dest);
            if (ownerSlots == null || destSlots == null)
            {
                return false;
            }

            int[] groups = HaulRules.GetSearchGroups((HaulRoutePriority)(int)owner.routePriority);
            var source = new StationPairSource { Pairs = pairs };
            if (!HaulRules.TrySelectCargo(
                    ownerSlots,
                    destSlots,
                    source,
                    offsets,
                    groups,
                    owner.gid,
                    dest.gid,
                    false,
                    shipCarries,
                    GetCursors(owner.gid),
                    out HaulPlan plan))
            {
                return false;
            }

            if (!ApplyReturn(owner, shipIndex, dest, shipCarries, plan, traffic, out int itemId, out int count))
            {
                return false;
            }

            if (Plugin.VerboseLog)
            {
                Plugin.LogInfo("[顺路带货] 返程：站#" + dest.gid + " → 站#" + owner.gid +
                               "，物品#" + itemId + " ×" + count + "（船位 " + shipIndex + "）");
            }
            return true;
        }

        /// <summary>
        /// Rewrites an empty fetch trip (A -> B, empty hold) into a normal supply trip carrying
        /// owner-supplied / destination-demanded cargo. The original fetch reservations are released.
        /// </summary>
        private static bool ApplyOutbound(
            StationComponent owner,
            int shipIndex,
            StationComponent dest,
            int shipCarries,
            HaulPlan plan,
            TrafficStatistics tstat,
            out int loadedItem,
            out int loadedCount)
        {
            loadedItem = 0;
            loadedCount = 0;

            if (owner.storage == null || dest.storage == null ||
                owner.workShipDatas == null || owner.workShipOrders == null ||
                (uint)shipIndex >= (uint)owner.workShipDatas.Length ||
                (uint)shipIndex >= (uint)owner.workShipOrders.Length ||
                (uint)plan.SupplyIndex >= (uint)owner.storage.Length ||
                (uint)plan.DemandIndex >= (uint)dest.storage.Length)
            {
                return false;
            }

            lock (owner.storage)
            {
                lock (dest.storage)
                {
                    ref ShipData ship = ref owner.workShipDatas[shipIndex];
                    if (ship.itemCount != 0 || ship.direction <= 0 || ship.stage != -2 ||
                        ship.otherGId != dest.gid || ship.otherGId == owner.gid)
                    {
                        return false;
                    }

                    StationStore supplyCheck = owner.storage[plan.SupplyIndex];
                    StationStore demandCheck = dest.storage[plan.DemandIndex];
                    HaulSlot supplySlot = ToHaulSlot(supplyCheck);
                    HaulSlot demandSlot = ToHaulSlot(demandCheck);
                    int count = HaulRules.GetLoadableCount(in supplySlot, in demandSlot, shipCarries);
                    if (count <= 0)
                    {
                        return false;
                    }

                    int itemId = supplyCheck.itemId;
                    ref RemoteLogisticOrder order = ref owner.workShipOrders[shipIndex];

                    // Release what vanilla reserved for the original "go fetch" order:
                    // owner demand slot (+thisOrdered) and destination supply slot (-otherOrdered).
                    if (order.itemId > 0)
                    {
                        if ((uint)order.thisIndex < (uint)owner.storage.Length &&
                            owner.storage[order.thisIndex].itemId == order.itemId)
                        {
                            owner.storage[order.thisIndex].remoteOrder -= order.thisOrdered;
                        }
                        if (order.otherStationGId == dest.gid &&
                            (uint)order.otherIndex < (uint)dest.storage.Length &&
                            dest.storage[order.otherIndex].itemId == order.itemId)
                        {
                            dest.storage[order.otherIndex].remoteOrder -= order.otherOrdered;
                        }
                    }

                    ref StationStore supply = ref owner.storage[plan.SupplyIndex];
                    ref StationStore demand = ref dest.storage[plan.DemandIndex];

                    int incShare = HaulRules.ComputeIncShare(supply.count, supply.inc, count);
                    supply.count -= count;
                    supply.inc -= incShare;
                    demand.remoteOrder += count;

                    ship.itemId = itemId;
                    ship.itemCount = count;
                    ship.inc = incShare;

                    // Same bookkeeping shape as DispatchSupplyShip: supply side has nothing ordered
                    // on the owner; destination demand reserves the incoming amount via otherOrdered.
                    order.itemId = itemId;
                    order.thisIndex = plan.SupplyIndex;
                    order.thisOrdered = 0;
                    order.otherStationGId = dest.gid;
                    order.otherIndex = plan.DemandIndex;
                    order.otherOrdered = count;

                    loadedItem = itemId;
                    loadedCount = count;
                }
            }

            RegisterRemoteOutput(owner, dest, loadedItem, loadedCount, tstat);
            return true;
        }

        /// <summary>
        /// Loads return cargo onto a ship docked at the remote station with an empty hold.
        /// Shapes the ship/order exactly like vanilla's post-delivery pickup so the arrival at
        /// the owner station deposits the cargo and releases the demand reservation normally.
        /// </summary>
        private static bool ApplyReturn(
            StationComponent owner,
            int shipIndex,
            StationComponent dest,
            int shipCarries,
            HaulPlan plan,
            TrafficStatistics traffic,
            out int loadedItem,
            out int loadedCount)
        {
            loadedItem = 0;
            loadedCount = 0;

            if (owner.storage == null || dest.storage == null ||
                owner.workShipDatas == null || owner.workShipOrders == null ||
                (uint)shipIndex >= (uint)owner.workShipDatas.Length ||
                (uint)shipIndex >= (uint)owner.workShipOrders.Length ||
                (uint)plan.SupplyIndex >= (uint)dest.storage.Length ||
                (uint)plan.DemandIndex >= (uint)owner.storage.Length)
            {
                return false;
            }

            lock (owner.storage)
            {
                lock (dest.storage)
                {
                    ref ShipData ship = ref owner.workShipDatas[shipIndex];
                    if (ship.itemCount != 0 || ship.direction >= 0 || ship.stage != 2 ||
                        ship.otherGId != dest.gid || ship.otherGId == owner.gid)
                    {
                        return false;
                    }

                    StationStore supplyCheck = dest.storage[plan.SupplyIndex];
                    StationStore demandCheck = owner.storage[plan.DemandIndex];
                    HaulSlot supplySlot = ToHaulSlot(supplyCheck);
                    HaulSlot demandSlot = ToHaulSlot(demandCheck);
                    int count = HaulRules.GetLoadableCount(in supplySlot, in demandSlot, shipCarries);
                    if (count <= 0)
                    {
                        return false;
                    }

                    int itemId = supplyCheck.itemId;
                    ref RemoteLogisticOrder order = ref owner.workShipOrders[shipIndex];

                    // Normally already cleared by vanilla's arrival code; release defensively if not.
                    if (order.itemId > 0 && order.otherStationGId == dest.gid &&
                        (uint)order.otherIndex < (uint)dest.storage.Length &&
                        dest.storage[order.otherIndex].itemId == order.itemId)
                    {
                        dest.storage[order.otherIndex].remoteOrder -= order.otherOrdered;
                    }

                    ref StationStore supply = ref dest.storage[plan.SupplyIndex];
                    ref StationStore demand = ref owner.storage[plan.DemandIndex];

                    int incShare = HaulRules.ComputeIncShare(supply.count, supply.inc, count);
                    supply.count -= count;
                    supply.inc -= incShare;
                    demand.remoteOrder += count;

                    ship.itemId = itemId;
                    ship.itemCount = count;
                    ship.inc = incShare;

                    // Same bookkeeping shape as vanilla's pickup after unloading.
                    order.itemId = itemId;
                    order.thisIndex = plan.DemandIndex;
                    order.thisOrdered = count;
                    order.otherStationGId = dest.gid;
                    order.otherIndex = plan.SupplyIndex;
                    order.otherOrdered = 0;

                    loadedItem = itemId;
                    loadedCount = count;
                }
            }

            RegisterRemoteOutput(dest, owner, loadedItem, loadedCount, traffic);
            return true;
        }

        private static void LogErrorOnce(string context, Exception ex)
        {
            lock (LoggedErrors)
            {
                if (!LoggedErrors.Add(context))
                {
                    return;
                }
            }
            Plugin.LogError(context + " " + ex);
        }

        private static int[] GetCursors(int ownerGid)
        {
            if (!CursorsByOwner.TryGetValue(ownerGid, out int[] cursors))
            {
                cursors = new int[7];
                CursorsByOwner[ownerGid] = cursors;
            }
            return cursors;
        }

        private static bool TryGetStation(StationComponent[] pool, int gid, out StationComponent station)
        {
            station = null;
            if (pool == null || gid <= 0 || gid >= pool.Length)
            {
                return false;
            }
            station = pool[gid];
            return station != null && station.gid == gid;
        }

        private static bool CanUseRemotePairs(StationComponent owner, out SupplyDemandPair[] pairs, out int[] offsets)
        {
            pairs = owner.remotePairs;
            offsets = owner.remotePairOffsets;
            if (pairs == null || offsets == null || offsets.Length < 7)
            {
                return false;
            }
            int total = offsets[6];
            if (total <= 0 || total > pairs.Length)
            {
                return false;
            }
            for (int i = 0; i < 6; i++)
            {
                if (offsets[i] < 0 || offsets[i] > offsets[i + 1])
                {
                    return false;
                }
            }
            return true;
        }

        private static bool HasUsableRemotePairs(StationComponent owner)
        {
            return CanUseRemotePairs(owner, out _, out _);
        }

        private static HaulSlot[] SnapshotSlots(StationComponent station)
        {
            StationStore[] storage = station != null ? station.storage : null;
            if (storage == null)
            {
                return null;
            }
            lock (storage)
            {
                var result = new HaulSlot[storage.Length];
                for (int i = 0; i < storage.Length; i++)
                {
                    result[i] = ToHaulSlot(storage[i]);
                }
                return result;
            }
        }

        private static HaulSlot ToHaulSlot(StationStore s)
        {
            return new HaulSlot
            {
                ItemId = s.itemId,
                Count = s.count,
                Inc = s.inc,
                LocalOrder = s.localOrder,
                RemoteOrder = s.remoteOrder,
                Max = s.max,
                RemoteLogic = (int)s.remoteLogic
            };
        }

        private static void RegisterRemoteOutput(
            StationComponent from,
            StationComponent to,
            int itemId,
            int count,
            TrafficStatistics tstat)
        {
            if (tstat == null || itemId <= 0 || count <= 0)
            {
                return;
            }

            tstat.RegisterPlanetOutputStat(from.planetId, itemId, count);
            int fromAstro = from.planetId / 100;
            int toAstro = to.planetId / 100;
            if (fromAstro != toAstro)
            {
                tstat.RegisterStarOutputStat(fromAstro, itemId, count);
            }
            else
            {
                tstat.RegisterStarInternalStat(fromAstro, itemId, count);
            }
        }
    }
}
