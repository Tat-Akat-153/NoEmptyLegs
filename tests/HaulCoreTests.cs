using System;
using System.Collections.Generic;

namespace DspNoEmptyLegs.Tests
{
    internal static class HaulCoreTests
    {
        private static int passed;
        private static int failed;

        private static int Main()
        {
            Run("Search groups match vanilla priority buckets", TestSearchGroups);
            Run("Inc share matches split_inc for all splits", TestIncShareExhaustive);
            Run("Supply availability respects all reservations", TestSupplyAvailability);
            Run("Demand availability respects all reservations", TestDemandAvailability);
            Run("Loadable count clamps to capacity, supply and demand", TestLoadableCount);
            Run("Outbound selects owner supply -> destination demand", TestOutboundBasic);
            Run("Return selects destination supply -> owner demand", TestReturnBasic);
            Run("Partial loads down to a single item are accepted", TestPartialLoad);
            Run("Warper item 1210 is never loaded as regular cargo", TestWarperExcluded);
            Run("Route priority order 1 -> 2 -> 3 -> 4 -> 5", TestPriorityOrder);
            Run("Empty higher-priority bucket falls through", TestFallThrough);
            Run("Ignore priority uses bucket 0 and nothing else", TestIgnorePriority);
            Run("Only / Designated never use fallback bucket 5", TestOnlyPriority);
            Run("Prioritize never uses Ignore-only bucket 0", TestPrioritizeSkipsBucket0);
            Run("Cursor rotation spreads picks across pairs", TestCursorRotation);
            Run("Mismatched items, logics and directions are rejected", TestRejectInvalidPairs);
            Run("Reservations prevent double-booking across ships", TestSequentialReservations);
            Run("Single loadable item is enough", TestSingleItemThreshold);
            Run("Local supply availability respects local and remote reservations", TestLocalSupplyAvailability);
            Run("Local demand availability respects local and remote reservations", TestLocalDemandAvailability);
            Run("Local outbound selects owner supply -> destination demand", TestLocalOutboundBasic);
            Run("Local return selects destination supply -> owner demand", TestLocalReturnBasic);
            Run("Local helpers require LocalLogic, remote-only slots are ignored", TestLocalLogicSeparation);
            Run("Local reservations prevent double-booking across drones", TestLocalSequentialReservations);
            Run("Local one-item load works and warper 1210 is excluded", TestLocalSingleItemAndWarper);
            Run("Local malformed inputs return false safely", TestLocalMalformedInputs);
            Run("Malformed inputs return false safely", TestMalformedInputs);

            Console.WriteLine();
            Console.WriteLine("Passed: " + passed + ", Failed: " + failed);
            return failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("[FAIL] " + name + ": " + ex.Message);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception(what + ": expected " + expected + ", got " + actual);
            }
        }

        private static HaulSlot Slot(
            int itemId,
            int count,
            int max,
            HaulStorageLogic remoteLogic,
            int inc = 0,
            int remoteOrder = 0,
            int localOrder = 0,
            HaulStorageLogic localLogic = HaulStorageLogic.None)
        {
            return new HaulSlot
            {
                ItemId = itemId,
                Count = count,
                Inc = inc,
                Max = max,
                RemoteLogic = (int)remoteLogic,
                LocalLogic = (int)localLogic,
                RemoteOrder = remoteOrder,
                LocalOrder = localOrder
            };
        }

        private sealed class PairSet
        {
            public HaulPair[] Pairs;
            public int[] Offsets;
            public ArrayPairSource Source;
        }

        private static PairSet MakePairs(params HaulPair[][] buckets)
        {
            var all = new List<HaulPair>();
            var offsets = new int[7];
            for (int g = 0; g < 6; g++)
            {
                offsets[g] = all.Count;
                if (g < buckets.Length && buckets[g] != null)
                {
                    all.AddRange(buckets[g]);
                }
            }
            offsets[6] = all.Count;
            var pairs = all.ToArray();
            return new PairSet { Pairs = pairs, Offsets = offsets, Source = new ArrayPairSource { Pairs = pairs } };
        }

        private static HaulPair P(int supplyId, int supplyIndex, int demandId, int demandIndex)
        {
            return new HaulPair(supplyId, supplyIndex, demandId, demandIndex);
        }

        private static int[] NewCursors()
        {
            return new int[7];
        }

        // Reference port of StationComponent.split_inc used by the game.
        private static int ReferenceSplitInc(int count, int inc, int take)
        {
            if (count == 0)
            {
                return 0;
            }
            int per = inc / count;
            int remainder = inc - per * count;
            int left = count - take;
            remainder -= left;
            per = remainder > 0 ? per * take + remainder : per * take;
            return per;
        }

        private static void TestSearchGroups()
        {
            Equal("1,2,3,4,5", string.Join(",", HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize)), "Prioritize");
            Equal("1,2,3,4", string.Join(",", HaulRules.GetSearchGroups(HaulRoutePriority.Only)), "Only");
            Equal("1,2,3,4", string.Join(",", HaulRules.GetSearchGroups(HaulRoutePriority.Designated)), "Designated");
            Equal("0", string.Join(",", HaulRules.GetSearchGroups(HaulRoutePriority.Ignore)), "Ignore");
        }

        private static void TestIncShareExhaustive()
        {
            for (int count = 1; count <= 40; count++)
            {
                for (int inc = 0; inc <= 120; inc++)
                {
                    for (int take = 0; take <= count; take++)
                    {
                        int expected = ReferenceSplitInc(count, inc, take);
                        int actual = HaulRules.ComputeIncShare(count, inc, take);
                        Equal(expected, actual, "inc share c=" + count + " i=" + inc + " t=" + take);
                    }
                }
            }
            Equal(25, HaulRules.ComputeIncShare(10, 25, 10), "all items carry all inc");
            Check(HaulRules.ComputeIncShare(10, 25, 4) + HaulRules.ComputeIncShare(6, 25 - HaulRules.ComputeIncShare(10, 25, 4), 6) == 25,
                "split shares should add up to original inc");
        }

        private static void TestSupplyAvailability()
        {
            Equal(50, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Supply)), "plain");
            Equal(30, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Supply, remoteOrder: -20)), "remote reserved");
            Equal(40, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Supply, localOrder: -10)), "local reserved");
            Equal(25, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Supply, remoteOrder: -20, localOrder: -5)), "both reserved");
            Equal(0, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Supply, remoteOrder: -50)), "fully reserved");
            Equal(0, HaulRules.GetSupplyAvailable(Slot(1001, 0, 100, HaulStorageLogic.Supply)), "empty stock");
            Equal(0, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Demand)), "demand slot is not supply");
            Equal(0, HaulRules.GetSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None)), "none slot is not supply");
        }

        private static void TestDemandAvailability()
        {
            Equal(50, HaulRules.GetDemandAvailable(Slot(1001, 50, 100, HaulStorageLogic.Demand)), "plain");
            Equal(20, HaulRules.GetDemandAvailable(Slot(1001, 60, 100, HaulStorageLogic.Demand, remoteOrder: 20)), "incoming reserved");
            Equal(30, HaulRules.GetDemandAvailable(Slot(1001, 60, 100, HaulStorageLogic.Demand, localOrder: 10)), "local incoming");
            Equal(20, HaulRules.GetDemandAvailable(Slot(1001, 50, 100, HaulStorageLogic.Demand, remoteOrder: 20, localOrder: 10)), "both incoming");
            Equal(0, HaulRules.GetDemandAvailable(Slot(1001, 80, 100, HaulStorageLogic.Demand, remoteOrder: 20)), "already fully reserved");
            Equal(0, HaulRules.GetDemandAvailable(Slot(1001, 80, 100, HaulStorageLogic.Demand, remoteOrder: 50)), "over-reserved");
            Equal(0, HaulRules.GetDemandAvailable(Slot(1001, 100, 100, HaulStorageLogic.Demand)), "full");
            Equal(0, HaulRules.GetDemandAvailable(Slot(1001, 0, 100, HaulStorageLogic.Supply)), "supply slot is not demand");
        }

        private static void TestLoadableCount()
        {
            var supply = Slot(1001, 70, 100, HaulStorageLogic.Supply, remoteOrder: -10);
            var demand = Slot(1001, 80, 100, HaulStorageLogic.Demand, remoteOrder: 5);
            Equal(15, HaulRules.GetLoadableCount(supply, demand, 100), "demand-limited");
            Equal(15, HaulRules.GetLoadableCount(supply, demand, 15), "capacity-equal");
            Equal(12, HaulRules.GetLoadableCount(supply, demand, 12), "capacity-limited");

            var tightSupply = Slot(1001, 70, 100, HaulStorageLogic.Supply, remoteOrder: -65);
            Equal(5, HaulRules.GetLoadableCount(tightSupply, Slot(1001, 0, 100, HaulStorageLogic.Demand), 100), "supply-limited");

            Equal(0, HaulRules.GetLoadableCount(Slot(1001, 5, 100, HaulStorageLogic.Supply), Slot(1002, 0, 100, HaulStorageLogic.Demand), 100), "different items");
            Equal(0, HaulRules.GetLoadableCount(supply, demand, 0), "zero capacity");
        }

        private static void TestOutboundBasic()
        {
            var owner = new[]
            {
                Slot(1001, 60, 100, HaulStorageLogic.Supply, inc: 30),
                Slot(2002, 0, 100, HaulStorageLogic.Demand)
            };
            var dest = new[]
            {
                Slot(2002, 30, 100, HaulStorageLogic.Supply),
                Slot(1001, 80, 100, HaulStorageLogic.Demand)
            };
            var pairSet = MakePairs(null, null, null, null, null, new[] { P(1, 0, 2, 1), P(2, 0, 1, 1) });
            var cursors = NewCursors();
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);

            bool ok = HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan plan);
            Check(ok, "should select outbound cargo");
            Equal(5, plan.GroupIndex, "group");
            Equal(0, plan.SupplyIndex, "supply index");
            Equal(1, plan.DemandIndex, "demand index");
            Equal(1001, plan.ItemId, "item");
            Equal(20, plan.Count, "qty = min(100, 60, 20)");
            Equal(1, plan.SupplyId, "supply gid");
            Equal(2, plan.DemandId, "demand gid");
            Equal(1, cursors[5], "cursor advanced");
        }

        private static void TestReturnBasic()
        {
            var owner = new[]
            {
                Slot(1001, 60, 100, HaulStorageLogic.Supply),
                Slot(2002, 0, 100, HaulStorageLogic.Demand)
            };
            var dest = new[]
            {
                Slot(2002, 30, 100, HaulStorageLogic.Supply, remoteOrder: -5),
                Slot(1001, 80, 100, HaulStorageLogic.Demand)
            };
            var pairSet = MakePairs(null, null, null, null, null, new[] { P(1, 0, 2, 1), P(2, 0, 1, 1) });
            var cursors = NewCursors();
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);

            bool ok = HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, false, 100, cursors, out HaulPlan plan);
            Check(ok, "should select return cargo");
            Equal(5, plan.GroupIndex, "group");
            Equal(0, plan.SupplyIndex, "supply index refers to dest");
            Equal(1, plan.DemandIndex, "demand index refers to owner");
            Equal(2002, plan.ItemId, "item");
            Equal(25, plan.Count, "qty = min(100, 30-5, 100)");
            Equal(2, plan.SupplyId, "supply gid");
            Equal(1, plan.DemandId, "demand gid");
        }

        private static void TestPartialLoad()
        {
            var owner = new[] { Slot(1001, 1, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 99, 100, HaulStorageLogic.Demand) };
            var pairSet = MakePairs(null, new[] { P(1, 0, 2, 0) }, null, null, null, null);
            var cursors = NewCursors();
            bool ok = HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, true, 100, cursors, out HaulPlan plan);
            Check(ok, "1 item should be loaded");
            Equal(1, plan.Count, "qty");
        }

        private static void TestWarperExcluded()
        {
            var owner = new[]
            {
                Slot(HaulRules.WarperItemId, 100, 100, HaulStorageLogic.Supply),
                Slot(1001, 5, 100, HaulStorageLogic.Supply)
            };
            var dest = new[]
            {
                Slot(HaulRules.WarperItemId, 0, 100, HaulStorageLogic.Demand),
                Slot(1001, 0, 100, HaulStorageLogic.Demand)
            };
            var pairSet = MakePairs(null, new[] { P(1, 0, 2, 0), P(1, 1, 2, 1) }, null, null, null, null);
            bool ok = HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, true, 100, NewCursors(), out HaulPlan plan);
            Check(ok, "second pair should still be usable");
            Equal(1001, plan.ItemId, "warper pair must be skipped");
            Equal(5, plan.Count, "qty");

            var onlyWarper = MakePairs(null, new[] { P(1, 0, 2, 0) }, null, null, null, null);
            ok = HaulRules.TrySelectCargo(owner, dest, onlyWarper.Source, onlyWarper.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, true, 100, NewCursors(), out _);
            Check(!ok, "only warper cargo must not be loaded");
        }

        private static void TestPriorityOrder()
        {
            var owner = new[]
            {
                Slot(1001, 4, 100, HaulStorageLogic.Supply),
                Slot(1002, 9, 100, HaulStorageLogic.Supply),
                Slot(1003, 30, 100, HaulStorageLogic.Supply)
            };
            var dest = new[]
            {
                Slot(1001, 0, 100, HaulStorageLogic.Demand),
                Slot(1002, 0, 100, HaulStorageLogic.Demand),
                Slot(1003, 0, 100, HaulStorageLogic.Demand)
            };
            var pairSet = MakePairs(
                null,
                new[] { P(1, 0, 2, 0) },
                new[] { P(1, 1, 2, 1) },
                null,
                null,
                new[] { P(1, 2, 2, 2) });
            var owners = new[] { owner, owner, owner };
            var dests = new[] { dest, dest, dest };
            var cursors = NewCursors();
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);

            Check(HaulRules.TrySelectCargo(owners[0], dests[0], pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan p1), "pick 1");
            Equal(1, p1.GroupIndex, "highest bucket first");
            Equal(1001, p1.ItemId, "item bucket 1");
            Equal(4, p1.Count, "qty bucket 1");
            owner[0].Count = 0; // simulate the first ship taking bucket 1's stock

            Check(HaulRules.TrySelectCargo(owners[1], dests[1], pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan p2), "pick 2");
            Equal(2, p2.GroupIndex, "second bucket");
            Equal(1002, p2.ItemId, "item bucket 2");
            Equal(9, p2.Count, "qty bucket 2");
            owner[1].Count = 0; // simulate the second ship taking bucket 2's stock

            Check(HaulRules.TrySelectCargo(owners[2], dests[2], pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan p3), "pick 3");
            Equal(5, p3.GroupIndex, "fallback bucket");
            Equal(1003, p3.ItemId, "item bucket 5");
            Equal(30, p3.Count, "qty bucket 5");
        }

        private static void TestFallThrough()
        {
            var owner = new[]
            {
                Slot(1001, 10, 100, HaulStorageLogic.Supply, remoteOrder: -10),
                Slot(1002, 7, 100, HaulStorageLogic.Supply)
            };
            var dest = new[]
            {
                Slot(1001, 0, 100, HaulStorageLogic.Demand),
                Slot(1002, 0, 100, HaulStorageLogic.Demand)
            };
            var pairSet = MakePairs(null, new[] { P(1, 0, 2, 0) }, null, null, null, new[] { P(1, 1, 2, 1) });
            bool ok = HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, true, 100, NewCursors(), out HaulPlan plan);
            Check(ok, "should fall through to lower bucket");
            Equal(5, plan.GroupIndex, "fallback bucket");
            Equal(1002, plan.ItemId, "fallback item");
            Equal(7, plan.Count, "fallback qty");
        }

        private static void TestIgnorePriority()
        {
            var owner = new[] { Slot(1001, 10, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand) };
            var p = new[] { P(1, 0, 2, 0) };
            var pairSet = MakePairs(p, null, null, null, null, p);
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Ignore);

            Check(HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, NewCursors(), out HaulPlan plan1), "bucket 0 usable");
            Equal(0, plan1.GroupIndex, "picked bucket 0");

            var onlyFallback = MakePairs(null, null, null, null, null, p);
            Check(!HaulRules.TrySelectCargo(owner, dest, onlyFallback.Source, onlyFallback.Offsets, groups, 1, 2, true, 100, NewCursors(), out _),
                "Ignore must not use fallback bucket 5");
        }

        private static void TestOnlyPriority()
        {
            var owner = new[] { Slot(1001, 10, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand) };
            var p = new[] { P(1, 0, 2, 0) };
            var onlyFallback = MakePairs(null, null, null, null, null, p);
            foreach (var priority in new[] { HaulRoutePriority.Only, HaulRoutePriority.Designated })
            {
                var groups = HaulRules.GetSearchGroups(priority);
                Check(!HaulRules.TrySelectCargo(owner, dest, onlyFallback.Source, onlyFallback.Offsets, groups, 1, 2, true, 100, NewCursors(), out _),
                    priority + " must not use bucket 5");
                var route = MakePairs(null, p, null, null, null, null);
                Check(HaulRules.TrySelectCargo(owner, dest, route.Source, route.Offsets, groups, 1, 2, true, 100, NewCursors(), out HaulPlan plan),
                    priority + " should use bucket 1");
                Equal(1, plan.GroupIndex, "bucket 1");
                Equal(10, plan.Count, "qty");
            }
        }

        private static void TestPrioritizeSkipsBucket0()
        {
            var owner = new[] { Slot(1001, 10, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand) };
            var pairSet = MakePairs(new[] { P(1, 0, 2, 0) }, null, null, null, null, null);
            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, true, 100, NewCursors(), out _),
                "Prioritize must not use bucket 0");
        }

        private static void TestCursorRotation()
        {
            var owner = new[] { Slot(1001, 100, 100, HaulStorageLogic.Supply) };
            var dest = new[]
            {
                Slot(1001, 95, 100, HaulStorageLogic.Demand),
                Slot(1001, 90, 100, HaulStorageLogic.Demand)
            };
            // Two distinct demand slots, both for the same item and same route.
            var pairSet = MakePairs(null, null, null, null, null, new[] { P(1, 0, 2, 0), P(1, 0, 2, 1) });
            var cursors = NewCursors();
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);

            Check(HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan first), "first");
            Check(HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan second), "second");
            Equal(0, first.DemandIndex, "first pair");
            Equal(1, second.DemandIndex, "second pair after cursor rotation");
            Equal(0, cursors[5], "cursor wrapped to start");
        }

        private static void TestRejectInvalidPairs()
        {
            var owner = new[] { Slot(1001, 50, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand) };

            // Reversed direction (dest supplies -> owner demands) is not an outbound pair.
            var reversed = MakePairs(null, new[] { P(2, 0, 1, 0) }, null, null, null, null);
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);
            Check(!HaulRules.TrySelectCargo(owner, dest, reversed.Source, reversed.Offsets, groups, 1, 2, true, 100, NewCursors(), out _), "wrong direction");

            // Item id mismatch between slots.
            var wrongItemDest = new[] { Slot(2002, 0, 100, HaulStorageLogic.Demand) };
            var matching = MakePairs(null, new[] { P(1, 0, 2, 0) }, null, null, null, null);
            Check(!HaulRules.TrySelectCargo(owner, wrongItemDest, matching.Source, matching.Offsets, groups, 1, 2, true, 100, NewCursors(), out _), "item mismatch");

            // Slot logic mismatch.
            var wrongLogicOwner = new[] { Slot(1001, 50, 100, HaulStorageLogic.Demand) };
            Check(!HaulRules.TrySelectCargo(wrongLogicOwner, dest, matching.Source, matching.Offsets, groups, 1, 2, true, 100, NewCursors(), out _), "owner logic");

            // Out-of-range slot indices inside a pair are skipped instead of throwing.
            var outOfRange = MakePairs(new[] { P(1, 9, 2, 9) }, null, new[] { P(1, 0, 2, 0) }, null, null, null);
            Check(HaulRules.TrySelectCargo(owner, dest, outOfRange.Source, outOfRange.Offsets, groups, 1, 2, true, 100, NewCursors(), out HaulPlan plan), "valid pair after bad pair");
            Equal(2, plan.GroupIndex, "valid pair bucket");
        }

        private static void TestSequentialReservations()
        {
            // Mimic two ships loading one after another. First ship reserves destination demand and takes stock.
            var owner = new[] { Slot(1001, 100, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand) };
            var pairSet = MakePairs(null, null, null, null, null, new[] { P(1, 0, 2, 0) });
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);
            var cursors = NewCursors();

            // First ship, capacity 60.
            Check(HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 60, cursors, out HaulPlan p1), "ship 1");
            Equal(60, p1.Count, "ship 1 qty");

            // Apply reservations like ApplyOutbound does.
            int inc1 = HaulRules.ComputeIncShare(owner[0].Count, 0, p1.Count);
            owner[0].Count -= p1.Count;
            owner[0].Inc -= inc1;
            dest[0].RemoteOrder += p1.Count;

            // Second ship, capacity 100: only 40 left both in stock and demand.
            Check(HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out HaulPlan p2), "ship 2");
            Equal(40, p2.Count, "ship 2 qty limited by remaining stock/demand");

            // Third ship finds nothing.
            owner[0].Count -= p2.Count;
            dest[0].RemoteOrder += p2.Count;
            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, cursors, out _), "ship 3 empty");
        }

        private static void TestSingleItemThreshold()
        {
            // Vanilla return pickup requires a full ship load; the mod accepts any amount > 0.
            var owner = new[] { Slot(2002, 0, 100, HaulStorageLogic.Demand, remoteOrder: 97) };
            var dest = new[] { Slot(2002, 37, 100, HaulStorageLogic.Supply) };
            var pairSet = MakePairs(null, null, null, null, null, new[] { P(2, 0, 1, 0) });
            bool ok = HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, false, 100, NewCursors(), out HaulPlan plan);
            Check(ok, "partial return cargo should be selected");
            Equal(3, plan.Count, "qty clamped by remaining owner demand (max 100 - remoteOrder 97 = 3)");
        }

        private static void TestLocalSupplyAvailability()
        {
            Equal(50, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply)), "plain local");
            Equal(30, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None, localOrder: -20, localLogic: HaulStorageLogic.Supply)), "local reserved");
            Equal(40, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None, remoteOrder: -10, localLogic: HaulStorageLogic.Supply)), "remote reserved");
            Equal(20, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None, remoteOrder: -10, localOrder: -20, localLogic: HaulStorageLogic.Supply)), "both reserved");
            Equal(0, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None, localOrder: -50, localLogic: HaulStorageLogic.Supply)), "fully reserved");
            Equal(0, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.Supply, localLogic: HaulStorageLogic.None)), "remote-only supply is not local supply");
            Equal(0, HaulRules.GetLocalSupplyAvailable(Slot(1001, 50, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand)), "local demand is not local supply");
            Equal(0, HaulRules.GetLocalSupplyAvailable(Slot(HaulRules.WarperItemId, 50, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply)), "warper excluded");
        }

        private static void TestLocalDemandAvailability()
        {
            Equal(100, HaulRules.GetLocalDemandAvailable(Slot(1001, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand)), "plain local");
            Equal(80, HaulRules.GetLocalDemandAvailable(Slot(1001, 0, 100, HaulStorageLogic.None, localOrder: 20, localLogic: HaulStorageLogic.Demand)), "local incoming");
            Equal(70, HaulRules.GetLocalDemandAvailable(Slot(1001, 0, 100, HaulStorageLogic.None, remoteOrder: 30, localLogic: HaulStorageLogic.Demand)), "remote incoming");
            Equal(50, HaulRules.GetLocalDemandAvailable(Slot(1001, 0, 100, HaulStorageLogic.None, remoteOrder: 30, localOrder: 20, localLogic: HaulStorageLogic.Demand)), "both incoming");
            Equal(0, HaulRules.GetLocalDemandAvailable(Slot(1001, 100, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand)), "full");
            Equal(0, HaulRules.GetLocalDemandAvailable(Slot(1001, 0, 100, HaulStorageLogic.Demand, localLogic: HaulStorageLogic.None)), "remote-only demand is not local demand");
        }

        private static void TestLocalOutboundBasic()
        {
            var owner = new[]
            {
                Slot(1001, 50, 100, HaulStorageLogic.None, inc: 12, localOrder: -5, localLogic: HaulStorageLogic.Supply),
                Slot(2002, 0, 100, HaulStorageLogic.None, localOrder: 0, localLogic: HaulStorageLogic.Demand)
            };
            var dest = new[]
            {
                Slot(1001, 80, 100, HaulStorageLogic.None, localOrder: 5, localLogic: HaulStorageLogic.Demand),
                Slot(2002, 30, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply)
            };
            // owner local supply avail = min(50, 45, 45) = 45; dest local demand avail = min(15, 15) = 15
            var pairs = new[] { P(1, 0, 2, 0), P(2, 1, 1, 1) };
            var source = new ArrayPairSource { Pairs = pairs };
            var cursors = NewCursors();

            bool ok = HaulRules.TrySelectLocalCargo(owner, dest, source, pairs.Length, 1, 2, true, 50, cursors, out HaulPlan plan);
            Check(ok, "should select local outbound cargo");
            Equal(0, plan.GroupIndex, "flat local bucket");
            Equal(1, plan.SupplyId, "supply station id");
            Equal(0, plan.SupplyIndex, "supply index");
            Equal(2, plan.DemandId, "demand station id");
            Equal(0, plan.DemandIndex, "demand index");
            Equal(1001, plan.ItemId, "item");
            Equal(15, plan.Count, "qty clamped by destination remaining demand");
            Equal(1, cursors[0], "cursor advanced");

            // With no destination reservation left, capacity/count would allow 45.
            dest[0].LocalOrder = 0;
            dest[0].Count = 0;
            ok = HaulRules.TrySelectLocalCargo(owner, dest, source, pairs.Length, 1, 2, true, 100, cursors, out HaulPlan plan2);
            Check(ok, "second selection");
            Equal(45, plan2.Count, "qty clamped by owner local supply (50 - 5 reserved)");
        }

        private static void TestLocalReturnBasic()
        {
            var owner = new[]
            {
                Slot(1001, 50, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply),
                Slot(2002, 0, 100, HaulStorageLogic.None, localOrder: 10, localLogic: HaulStorageLogic.Demand)
            };
            var dest = new[]
            {
                Slot(1001, 80, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand),
                Slot(2002, 23, 100, HaulStorageLogic.None, localOrder: -5, localLogic: HaulStorageLogic.Supply)
            };
            // dest local supply avail = min(23, 18, 18) = 18; owner local demand = 100 - 10 = 90
            var pairs = new[] { P(1, 0, 2, 0), P(2, 1, 1, 1) };
            var source = new ArrayPairSource { Pairs = pairs };
            var cursors = NewCursors();

            bool ok = HaulRules.TrySelectLocalCargo(owner, dest, source, pairs.Length, 1, 2, false, 50, cursors, out HaulPlan plan);
            Check(ok, "should select local return cargo");
            Equal(0, plan.GroupIndex, "flat local bucket");
            Equal(2, plan.SupplyId, "supply station id (dest)");
            Equal(1, plan.SupplyIndex, "supply index in dest");
            Equal(1, plan.DemandId, "demand station id (owner)");
            Equal(1, plan.DemandIndex, "demand index in owner");
            Equal(2002, plan.ItemId, "item");
            Equal(18, plan.Count, "qty = min(50, 23-5, 90)");
        }

        private static void TestLocalLogicSeparation()
        {
            // Slots configured only for remote logistics must never be picked by local helpers.
            var owner = new[] { Slot(1001, 50, 100, HaulStorageLogic.Supply, localLogic: HaulStorageLogic.None) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand, localLogic: HaulStorageLogic.None) };
            var pairs = new[] { P(1, 0, 2, 0) };
            var source = new ArrayPairSource { Pairs = pairs };
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 1, 1, 2, true, 50, NewCursors(), out _),
                "remote-only slots must not produce local cargo");

            // And local-only slots are ignored by the remote helper.
            var localOwner = new[] { Slot(1001, 50, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply) };
            var localDest = new[] { Slot(1001, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand) };
            var remoteSet = MakePairs(null, new[] { P(1, 0, 2, 0) }, null, null, null, null);
            Check(!HaulRules.TrySelectCargo(localOwner, localDest, remoteSet.Source, remoteSet.Offsets,
                HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize), 1, 2, true, 50, NewCursors(), out _),
                "local-only slots must not produce remote cargo");
        }

        private static void TestLocalSequentialReservations()
        {
            var owner = new[]
            {
                Slot(1001, 30, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply),
                Slot(2002, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand)
            };
            var dest = new[]
            {
                Slot(1001, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand),
                Slot(2002, 10, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply)
            };
            var pairs = new[] { P(1, 0, 2, 0), P(2, 1, 1, 1) };
            var source = new ArrayPairSource { Pairs = pairs };
            var cursors = NewCursors();

            // Drone 1, capacity 20: carries 20 of item 1001 to dest.
            Check(HaulRules.TrySelectLocalCargo(owner, dest, source, 2, 1, 2, true, 20, cursors, out HaulPlan p1), "drone 1");
            Equal(20, p1.Count, "drone 1 qty");
            owner[0].Count -= p1.Count;
            dest[0].LocalOrder += p1.Count;

            // Drone 2, capacity 50: only 10 left in owner stock, 80 demand left.
            Check(HaulRules.TrySelectLocalCargo(owner, dest, source, 2, 1, 2, true, 50, cursors, out HaulPlan p2), "drone 2");
            Equal(10, p2.Count, "drone 2 qty");
            owner[0].Count -= p2.Count;
            dest[0].LocalOrder += p2.Count;

            // Drone 3 sees no stock.
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 2, 1, 2, true, 50, cursors, out _), "drone 3 empty");

            // Return direction: owner now has 40 reserved incoming on its demand slot; remote stock 10.
            owner[1].LocalOrder = 20; // incoming reservation from previous pushes
            Check(HaulRules.TrySelectLocalCargo(owner, dest, source, 2, 1, 2, false, 50, cursors, out HaulPlan pr), "return");
            Equal(10, pr.Count, "return qty from dest supply");
            Equal(2002, pr.ItemId, "return item");
        }

        private static void TestLocalSingleItemAndWarper()
        {
            var owner = new[]
            {
                Slot(HaulRules.WarperItemId, 100, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply),
                Slot(1001, 1, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply)
            };
            var dest = new[]
            {
                Slot(HaulRules.WarperItemId, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand),
                Slot(1001, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand)
            };
            var pairs = new[] { P(1, 0, 2, 0), P(1, 1, 2, 1) };
            var source = new ArrayPairSource { Pairs = pairs };
            Check(HaulRules.TrySelectLocalCargo(owner, dest, source, 2, 1, 2, true, 50, NewCursors(), out HaulPlan plan),
                "second local pair should be used");
            Equal(1001, plan.ItemId, "warper pair skipped");
            Equal(1, plan.Count, "one item is enough");

            var onlyWarper = new[] { P(1, 0, 2, 0) };
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, new ArrayPairSource { Pairs = onlyWarper }, 1, 1, 2, true, 50, NewCursors(), out _),
                "warper must not be loaded locally");
        }

        private static void TestLocalMalformedInputs()
        {
            var owner = new[] { Slot(1001, 10, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.None, localLogic: HaulStorageLogic.Demand) };
            var pairs = new[] { P(1, 0, 2, 0) };
            var source = new ArrayPairSource { Pairs = pairs };

            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 0, 1, 2, true, 50, NewCursors(), out _), "zero pair count");
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, -1, 1, 2, true, 50, NewCursors(), out _), "negative pair count");
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 1, 1, 1, true, 50, NewCursors(), out _), "same station id");
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 1, 1, 2, true, 0, NewCursors(), out _), "zero capacity");
            Check(!HaulRules.TrySelectLocalCargo(null, dest, source, 1, 1, 2, true, 50, NewCursors(), out _), "null owner");
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 1, 1, 2, true, 50, null, out _), "null cursors");
            Check(!HaulRules.TrySelectLocalCargo(owner, dest, source, 1, 1, 2, true, 50, new int[6], out _), "short cursors");
        }

        private static void TestMalformedInputs()
        {
            var owner = new[] { Slot(1001, 10, 100, HaulStorageLogic.Supply) };
            var dest = new[] { Slot(1001, 0, 100, HaulStorageLogic.Demand) };
            var pairSet = MakePairs(null, new[] { P(1, 0, 2, 0) }, null, null, null, null);
            var groups = HaulRules.GetSearchGroups(HaulRoutePriority.Prioritize);

            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 1, true, 100, NewCursors(), out _), "same gid");
            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 0, NewCursors(), out _), "zero capacity");
            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, new int[6], groups, 1, 2, true, 100, NewCursors(), out _), "short offsets");
            Check(!HaulRules.TrySelectCargo(null, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, NewCursors(), out _), "null owner slots");
            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, null, 1, 2, true, 100, NewCursors(), out _), "null groups");
            Check(!HaulRules.TrySelectCargo(owner, dest, pairSet.Source, pairSet.Offsets, groups, 1, 2, true, 100, null, out _), "null cursors");
            Equal(0, HaulRules.ComputeIncShare(0, 10, 1), "zero count inc");
            Equal(0, HaulRules.ComputeIncShare(5, 10, 0), "zero take inc");
        }
    }
}
