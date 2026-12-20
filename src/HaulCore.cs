using System;

namespace DspNoEmptyLegs
{
    /// <summary>Mirror of the game's ELogisticStorage values.</summary>
    public enum HaulStorageLogic
    {
        None = 0,
        Supply = 1,
        Demand = 2
    }

    /// <summary>Mirror of the game's ERemoteRoutePriority values.</summary>
    public enum HaulRoutePriority
    {
        Ignore = 1,
        Prioritize = 2,
        Only = 3,
        Designated = 4
    }

    /// <summary>
    /// Engine-independent copy of the StationStore fields needed for cargo planning.
    /// Kept free of Unity/game types so the selection logic can be unit tested.
    /// </summary>
    public struct HaulSlot
    {
        public int ItemId;
        public int Count;
        public int Inc;
        public int LocalOrder;
        public int RemoteOrder;
        public int Max;
        public int LocalLogic;
        public int RemoteLogic;

        public int LocalSupplyCount { get { return Count + LocalOrder; } }
        public int LocalDemandCount { get { return Max - (Count + LocalOrder); } }
        public int RemoteSupplyCount { get { return Count + RemoteOrder; } }
        public int TotalSupplyCount { get { return Count + LocalOrder + RemoteOrder; } }
        public int RemoteDemandCount { get { return Max - (Count + RemoteOrder); } }
        public int TotalDemandCount { get { return Max - (Count + LocalOrder + RemoteOrder); } }
    }

    public struct HaulPair
    {
        public int SupplyId;
        public int SupplyIndex;
        public int DemandId;
        public int DemandIndex;

        public HaulPair(int supplyId, int supplyIndex, int demandId, int demandIndex)
        {
            SupplyId = supplyId;
            SupplyIndex = supplyIndex;
            DemandId = demandId;
            DemandIndex = demandIndex;
        }
    }

    public struct HaulPlan
    {
        public int GroupIndex;
        public int SupplyId;
        public int SupplyIndex;
        public int DemandId;
        public int DemandIndex;
        public int ItemId;
        public int Count;
    }

    /// <summary>Zero-allocation view over the game's remote pair array.</summary>
    public interface IHaulPairSource
    {
        HaulPair GetPair(int index);
    }

    public struct ArrayPairSource : IHaulPairSource
    {
        public HaulPair[] Pairs;

        public HaulPair GetPair(int index)
        {
            return Pairs[index];
        }
    }

    public static class HaulRules
    {
        public const int WarperItemId = 1210;

        // Vanilla priority buckets (index into remotePairOffsets):
        // 0 = plain pairs used by stations set to Ignore
        // 1 = station-to-station, 2 = planet route, 3 = star route, 4 = station group, 5 = fallback plain pairs
        private static readonly int[] PrioritizeGroups = { 1, 2, 3, 4, 5 };
        private static readonly int[] RouteOnlyGroups = { 1, 2, 3, 4 };
        private static readonly int[] IgnoreGroups = { 0 };
        private static readonly int[] LocalGroups = { 0 };
        private static readonly int[] NoGroups = new int[0];

        /// <summary>
        /// Allowed remote-pair buckets for a station, in the order vanilla considers them.
        /// The returned arrays are shared and must not be modified.
        /// </summary>
        public static int[] GetSearchGroups(HaulRoutePriority priority)
        {
            switch (priority)
            {
                case HaulRoutePriority.Prioritize:
                    return PrioritizeGroups;
                case HaulRoutePriority.Only:
                case HaulRoutePriority.Designated:
                    return RouteOnlyGroups;
                case HaulRoutePriority.Ignore:
                    return IgnoreGroups;
                default:
                    return NoGroups;
            }
        }

        /// <summary>Unreserved units that may leave a remote-supply slot.</summary>
        public static int GetSupplyAvailable(in HaulSlot slot)
        {
            if (slot.ItemId <= 0 || slot.ItemId == WarperItemId)
            {
                return 0;
            }
            if (slot.RemoteLogic != (int)HaulStorageLogic.Supply)
            {
                return 0;
            }

            int available = Math.Min(slot.Count, slot.RemoteSupplyCount);
            if (slot.TotalSupplyCount < available)
            {
                available = slot.TotalSupplyCount;
            }
            return available > 0 ? available : 0;
        }

        /// <summary>Unreserved space in a remote-demand slot.</summary>
        public static int GetDemandAvailable(in HaulSlot slot)
        {
            if (slot.ItemId <= 0 || slot.ItemId == WarperItemId)
            {
                return 0;
            }
            if (slot.RemoteLogic != (int)HaulStorageLogic.Demand)
            {
                return 0;
            }

            int available = Math.Min(slot.RemoteDemandCount, slot.TotalDemandCount);
            return available > 0 ? available : 0;
        }

        /// <summary>Maximum cargo that can move from one live supply slot to one live demand slot.</summary>
        public static int GetLoadableCount(in HaulSlot supplySlot, in HaulSlot demandSlot, int shipCarries)
        {
            if (shipCarries <= 0)
            {
                return 0;
            }
            if (supplySlot.ItemId <= 0 || supplySlot.ItemId != demandSlot.ItemId)
            {
                return 0;
            }

            int supply = GetSupplyAvailable(in supplySlot);
            if (supply <= 0)
            {
                return 0;
            }
            int demand = GetDemandAvailable(in demandSlot);
            if (demand <= 0)
            {
                return 0;
            }

            int count = shipCarries;
            if (supply < count)
            {
                count = supply;
            }
            if (demand < count)
            {
                count = demand;
            }
            return count;
        }

        /// <summary>Unreserved units that may leave a local-supply slot (planetary drones).</summary>
        public static int GetLocalSupplyAvailable(in HaulSlot slot)
        {
            if (slot.ItemId <= 0 || slot.ItemId == WarperItemId)
            {
                return 0;
            }
            if (slot.LocalLogic != (int)HaulStorageLogic.Supply)
            {
                return 0;
            }

            int available = Math.Min(slot.Count, slot.LocalSupplyCount);
            if (slot.TotalSupplyCount < available)
            {
                available = slot.TotalSupplyCount;
            }
            return available > 0 ? available : 0;
        }

        /// <summary>Unreserved space in a local-demand slot (planetary drones).</summary>
        public static int GetLocalDemandAvailable(in HaulSlot slot)
        {
            if (slot.ItemId <= 0 || slot.ItemId == WarperItemId)
            {
                return 0;
            }
            if (slot.LocalLogic != (int)HaulStorageLogic.Demand)
            {
                return 0;
            }

            int available = Math.Min(slot.LocalDemandCount, slot.TotalDemandCount);
            return available > 0 ? available : 0;
        }

        /// <summary>Maximum cargo that can move between two local slots using a planetary drone.</summary>
        public static int GetLocalLoadableCount(in HaulSlot supplySlot, in HaulSlot demandSlot, int droneCarries)
        {
            if (droneCarries <= 0)
            {
                return 0;
            }
            if (supplySlot.ItemId <= 0 || supplySlot.ItemId != demandSlot.ItemId)
            {
                return 0;
            }

            int supply = GetLocalSupplyAvailable(in supplySlot);
            if (supply <= 0)
            {
                return 0;
            }
            int demand = GetLocalDemandAvailable(in demandSlot);
            if (demand <= 0)
            {
                return 0;
            }

            int count = droneCarries;
            if (supply < count)
            {
                count = supply;
            }
            if (demand < count)
            {
                count = demand;
            }
            return count;
        }

        /// <summary>
        /// Exact equivalent of StationComponent.split_inc: returns the proliferation points
        /// belonging to the first <paramref name="take"/> items of a stack.
        /// </summary>
        public static int ComputeIncShare(int count, int inc, int take)
        {
            if (count <= 0 || take <= 0)
            {
                return 0;
            }
            if (take > count)
            {
                take = count;
            }

            int perItem = inc / count;
            int remainder = inc - perItem * count;
            int left = count - take;
            remainder -= left;
            perItem = remainder > 0 ? perItem * take + remainder : perItem * take;
            return perItem;
        }

        /// <summary>
        /// Picks a cargo flow for a ship already committed to travel between the two stations.
        /// When <paramref name="ownerIsSupply"/> is true the owner station supplies and the other
        /// station demands (outbound leg). Otherwise the other station supplies and the owner
        /// station demands (return leg). Higher priority buckets are tried first; partial loads
        /// of any size above zero are accepted.
        /// </summary>
        public static bool TrySelectCargo<T>(
            HaulSlot[] ownerSlots,
            HaulSlot[] otherSlots,
            T pairs,
            int[] pairOffsets,
            int[] groups,
            int ownerGid,
            int otherGid,
            bool ownerIsSupply,
            int shipCarries,
            int[] groupCursors,
            out HaulPlan plan)
            where T : struct, IHaulPairSource
        {
            return TrySelectCargoCore(
                ownerSlots,
                otherSlots,
                pairs,
                pairOffsets,
                groups,
                ownerGid,
                otherGid,
                ownerIsSupply,
                shipCarries,
                groupCursors,
                false,
                out plan);
        }

        /// <summary>
        /// Planetary-drone variant: localPairs is one flat list with no route-priority buckets.
        /// Pair ids are station.id values within the planet's local station pool.
        /// </summary>
        public static bool TrySelectLocalCargo<T>(
            HaulSlot[] ownerSlots,
            HaulSlot[] otherSlots,
            T pairs,
            int pairCount,
            int ownerId,
            int otherId,
            bool ownerIsSupply,
            int droneCarries,
            int[] groupCursors,
            out HaulPlan plan)
            where T : struct, IHaulPairSource
        {
            plan = default(HaulPlan);
            if (pairCount <= 0)
            {
                return false;
            }

            int[] offsets = { 0, pairCount, pairCount, pairCount, pairCount, pairCount, pairCount };
            return TrySelectCargoCore(
                ownerSlots,
                otherSlots,
                pairs,
                offsets,
                LocalGroups,
                ownerId,
                otherId,
                ownerIsSupply,
                droneCarries,
                groupCursors,
                true,
                out plan);
        }

        private static bool TrySelectCargoCore<T>(
            HaulSlot[] ownerSlots,
            HaulSlot[] otherSlots,
            T pairs,
            int[] pairOffsets,
            int[] groups,
            int ownerGid,
            int otherGid,
            bool ownerIsSupply,
            int capacity,
            int[] groupCursors,
            bool localPool,
            out HaulPlan plan)
            where T : struct, IHaulPairSource
        {
            plan = default(HaulPlan);
            if (ownerSlots == null || otherSlots == null || pairOffsets == null || pairOffsets.Length < 7 ||
                groups == null || groupCursors == null || groupCursors.Length < 7 || capacity <= 0 ||
                ownerGid <= 0 || otherGid <= 0 || ownerGid == otherGid)
            {
                return false;
            }

            for (int g = 0; g < groups.Length; g++)
            {
                int group = groups[g];
                if (group < 0 || group > 5)
                {
                    continue;
                }

                int start = pairOffsets[group];
                int end = pairOffsets[group + 1];
                if (start < 0 || end <= start)
                {
                    continue;
                }

                int total = end - start;
                int cursor = groupCursors[group] % total;
                if (cursor < 0)
                {
                    cursor += total;
                }

                for (int k = 0; k < total; k++)
                {
                    int slot = (cursor + k) % total;
                    HaulPair pair = pairs.GetPair(start + slot);

                    HaulSlot supplySlot;
                    HaulSlot demandSlot;
                    if (ownerIsSupply)
                    {
                        if (pair.SupplyId != ownerGid || pair.DemandId != otherGid)
                        {
                            continue;
                        }
                        if (!TryGetSlot(ownerSlots, pair.SupplyIndex, out supplySlot) ||
                            !TryGetSlot(otherSlots, pair.DemandIndex, out demandSlot))
                        {
                            continue;
                        }
                    }
                    else
                    {
                        if (pair.SupplyId != otherGid || pair.DemandId != ownerGid)
                        {
                            continue;
                        }
                        if (!TryGetSlot(otherSlots, pair.SupplyIndex, out supplySlot) ||
                            !TryGetSlot(ownerSlots, pair.DemandIndex, out demandSlot))
                        {
                            continue;
                        }
                    }

                    int count = localPool
                        ? GetLocalLoadableCount(in supplySlot, in demandSlot, capacity)
                        : GetLoadableCount(in supplySlot, in demandSlot, capacity);
                    if (count <= 0)
                    {
                        continue;
                    }

                    plan.GroupIndex = group;
                    plan.SupplyId = pair.SupplyId;
                    plan.SupplyIndex = pair.SupplyIndex;
                    plan.DemandId = pair.DemandId;
                    plan.DemandIndex = pair.DemandIndex;
                    plan.ItemId = supplySlot.ItemId;
                    plan.Count = count;

                    // Rotate the bucket so the next ship starts with the next pair.
                    groupCursors[group] = (slot + 1) % total;
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetSlot(HaulSlot[] slots, int index, out HaulSlot slot)
        {
            if ((uint)index < (uint)slots.Length)
            {
                slot = slots[index];
                return true;
            }
            slot = default(HaulSlot);
            return false;
        }
    }
}
