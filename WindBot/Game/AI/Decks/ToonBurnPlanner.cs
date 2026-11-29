using System;
using System.Collections.Generic;
using System.Linq;

namespace WindBot.Game.AI.Decks
{
    // Deck-local, bounded prediction. Never changes Duel or ClientField.
    // Counts are observed at the decision boundary, not sampled hidden cards.
    public static class ToonBurnPlanner
    {
        public const int Table = 0, Book = 1, Blue = 2, World = 3, Box = 4,
            Rabbit = 5, Cat = 6, Eyes = 7, Cannon = 8, Ultimate = 9,
            Terra = 10, Bifrost = 11, One = 12, Magician = 13, Terror = 14, Count = 15;
        public const int H = 0, D = 1, G = 2, F = 3;
        public enum Kind { Table, Bookmark, Terraforming, Bifrost, OneForOne,
            WorldSearch, WorldPlace, RabbitPlace, BoxSummon, BoxRecycle,
            Recover, Fusion, EyesRecover, CatSummon, CannonSummon, CannonFinish }

        public sealed class State
        {
            public int[] Cards = new int[Count * 4];
            public int Life, OtherBodies, EnemyBodies, Extra, WorldSearches, SpareMonsterCost;
            public bool WorldUp, WorldReady, RabbitReady, BoxReady, BoxSummonUsed,
                UltimateReady, UltimateResetUsed, BoxResetUsed, BookmarkUsed, BifrostUsed,
                BifrostCost, EyesUsed, CatUsed, SearchAllowed, GraveAllowed, NormalAvailable;
            public int At(int zone, int card) { return Cards[zone * Count + card]; }
            public void Add(int zone, int card, int delta) { Cards[zone * Count + card] += delta; }
            public void Move(int from, int to, int card)
            { Add(from, card, -1); Add(to, card, 1); }
            public int Bodies
            {
                get
                {
                    // OtherBodies includes live Warlock and unrelated monsters.
                    return OtherBodies + At(F, Blue) + At(F, Box) + At(F, Rabbit) +
                        At(F, Cat) + At(F, Eyes) + At(F, Cannon) + At(F, Ultimate) + At(F, Magician);
                }
            }
            public State Copy()
            {
                State c = (State)MemberwiseClone();
                c.Cards = (int[])Cards.Clone();
                return c;
            }
            public string Key()
            {
                return string.Join(",", Cards) + "|" + Life + "," + OtherBodies + "," + EnemyBodies +
                    "," + Extra + "," + WorldSearches + "," + SpareMonsterCost + "|" +
                    string.Concat(new[] { WorldUp, WorldReady, RabbitReady, BoxReady, BoxSummonUsed,
                        UltimateReady, UltimateResetUsed, BoxResetUsed, BookmarkUsed, BifrostUsed,
                        BifrostCost, EyesUsed, CatUsed, SearchAllowed, GraveAllowed, NormalAvailable }
                        .Select(x => x ? "1" : "0"));
            }
        }
        public sealed class Step
        {
            public Kind Action;
            public int Target = -1, Tribute = -1;
            public int[] Materials, Zones;
            internal State Next;
            public override string ToString() { return Action + ":" + Target; }
        }
        public sealed class Result
        {
            public Step First;
            public bool Lethal;
            public int Nodes, Remaining, Steps;
            public string Line;
        }
        private static Step Move(State s, Kind k, int target, int from, int to, int damage)
        {
            State n = s.Copy();
            n.Move(from, to, target); n.Life -= damage;
            return new Step { Action = k, Target = target, Next = n };
        }
        private static IEnumerable<Step> Search(State s, Kind kind, int spell, int[] targets)
        {
            if (!s.SearchAllowed || s.At(H, spell) == 0) yield break;
            foreach (int id in targets)
            {
                if (s.At(D, id) == 0) continue;
                // The resolving Table cannot search itself, but another copy can.
                Step p = Move(s, kind, id, D, H, 1000);
                p.Next.Move(H, G, spell);
                if (kind == Kind.Bookmark) p.Next.BookmarkUsed = true;
                if (kind == Kind.Bifrost)
                { p.Next.BifrostUsed = true; p.Next.BifrostCost = false; p.Next.Extra--; }
                yield return p;
            }
        }
        private static readonly int[] TableTargets = { Table, Book, Blue, World, Magician, Cannon, Terror };
        private static readonly int[] BookTargets = { Box, Blue, Eyes, Cat, Rabbit, World, Cannon, Magician, Terror };
        private static readonly int[] WorldTargets = { Table, Book, Box, Blue, Eyes, Cat, Rabbit, Cannon, Magician, Terror };
        private static readonly int[] RecoveryTargets = { Table, Book, Eyes, World, Blue, Box, Cat, Rabbit, Cannon, Magician, Terror };
        private static IEnumerable<Step> Expand(State s, bool cannon)
        {
            if (s.Life <= 0) yield break;
            if (cannon && s.At(F, Cannon) > 0 && s.Life <= s.Bodies * 500)
            {
                State n = s.Copy(); n.Life = 0;
                yield return new Step { Action = Kind.CannonFinish, Next = n };
            }
            // Use the actual Normal Spells rather than a fixed six-spell quota.
            foreach (Step p in Search(s, Kind.Table, Table, TableTargets)) yield return p;
            if (!s.BookmarkUsed)
                foreach (Step p in Search(s, Kind.Bookmark, Book, BookTargets)) yield return p;
            foreach (Step p in Search(s, Kind.Terraforming, Terra, new[] { World })) yield return p;
            if (!s.BifrostUsed && s.BifrostCost && s.Extra > 0)
                foreach (Step p in Search(s, Kind.Bifrost, Bifrost, new[] { World })) yield return p;
            if (s.At(H, One) > 0 && s.SpareMonsterCost > 0 && s.Bodies < 5 && s.GraveAllowed)
                foreach (int z in new[] { D, H })
                    if (s.At(z, Cat) > 0)
                    {
                        Step p = Move(s, Kind.OneForOne, Cat, z, F, 1000);
                        p.Next.Move(H, G, One); p.Next.SpareMonsterCost--;
                        yield return p;
                    }
            if (s.WorldUp && s.WorldReady && s.WorldSearches < 3 && s.SearchAllowed)
                foreach (int id in WorldTargets)
                    if (s.At(D, id) > 0)
                    {
                        Step p = Move(s, Kind.WorldSearch, id, D, H, 0);
                        p.Next.WorldReady = false; p.Next.WorldSearches++;
                        yield return p;
                    }
            if (s.At(H, World) > 0 && (!s.WorldUp || !s.WorldReady && s.WorldSearches < 3))
            {
                Step p = Move(s, Kind.WorldPlace, World, H, F, 0);
                if (s.WorldUp) p.Next.Move(F, G, World);
                p.Next.WorldUp = p.Next.WorldReady = true;
                yield return p;
            }
            if (s.RabbitReady && s.At(F, Rabbit) > 0 && s.At(D, World) > 0 &&
                (!s.WorldUp || !s.WorldReady && s.WorldSearches < 3))
            {
                Step p = Move(s, Kind.RabbitPlace, World, D, F, 0);
                if (s.WorldUp) p.Next.Move(F, G, World);
                p.Next.RabbitReady = false; p.Next.WorldUp = p.Next.WorldReady = true;
                yield return p;
            }
            if (s.WorldUp && !s.BoxSummonUsed && s.At(H, Box) > 0 && s.Bodies < 5)
            {
                Step p = Move(s, Kind.BoxSummon, Box, H, F, 0);
                p.Next.BoxSummonUsed = p.Next.BoxReady = true;
                yield return p;
            }
            if (s.GraveAllowed && s.At(F, Ultimate) > 0 && s.UltimateReady)
                foreach (int id in RecoveryTargets)
                    if (s.At(G, id) > 0 && (id != Book || !s.BookmarkUsed))
                    {
                        Step p = Move(s, Kind.Recover, id, G, H, 0);
                        p.Next.UltimateReady = false;
                        // World returns Ultimate immediately after the effect resolves.
                        if (s.WorldUp && !s.UltimateResetUsed)
                        { p.Next.UltimateResetUsed = true; p.Next.UltimateReady = true; }
                        yield return p;
                    }
            if (s.GraveAllowed && s.At(F, Box) > 0 && s.BoxReady)
                foreach (int id in new[] { Table, World, Blue, Book, Eyes })
                    if (s.At(G, id) > 0 && (id != Book || !s.BookmarkUsed))
                    {
                        Step p = Move(s, Kind.BoxRecycle, id, G, D, 0);
                        p.Next.BoxReady = false;
                        if (s.WorldUp && !s.BoxResetUsed)
                        { p.Next.BoxResetUsed = true; p.Next.BoxReady = true; }
                        yield return p;
                    }
            if (s.GraveAllowed && !s.EyesUsed && s.At(H, Eyes) > 0 && s.Bodies < 5)
                foreach (int id in new[] { Cat, Cannon, Blue, Rabbit, Box, Magician })
                    if (s.At(G, id) > 0)
                    {
                        Step p = Move(s, Kind.EyesRecover, id, G, F, 0);
                        p.Next.Move(H, G, Eyes); p.Next.EyesUsed = true;
                        if (id == Box) p.Next.BoxReady = true;
                        if (id == Rabbit) p.Next.RabbitReady = true;
                        yield return p;
                    }
            if (!s.CatUsed && s.At(F, Cat) > 0)
                foreach (int id in new[] { Blue, Box, Rabbit, Cannon, Magician })
                    foreach (int z in new[] { H, D })
                        if (s.At(z, id) > 0 && (!cannon || id != Cannon || s.At(F, Cannon) == 0))
                        {
                            State n = s.Copy();
                            int tribute = Cat;
                            if (s.WorldUp && n.EnemyBodies > 0 && n.Bodies < 5)
                            { n.EnemyBodies--; tribute = -1; }
                            else n.Move(F, G, Cat);
                            n.Move(z, F, id); n.CatUsed = true;
                            if (id == Box) n.BoxReady = true;
                            if (id == Rabbit) n.RabbitReady = true;
                            yield return new Step { Action = Kind.CatSummon, Target = id, Tribute = tribute, Next = n };
                        }
            if (cannon && s.NormalAvailable && s.At(H, Cannon) > 0 && s.Bodies < 5)
            {
                Step p = Move(s, Kind.CannonSummon, Cannon, H, F, 0);
                p.Next.NormalAvailable = false; yield return p;
            }
            if (s.Extra <= 0) yield break;
            // Enumerate real three-material recipes, including Blue in hand/GY.
            // Rabbit, Cat and Box count as Toon only on field under Toon World.
            var pool = new List<int>();
            foreach (int z in new[] { H, G, F })
                foreach (int id in new[] { Blue, Ultimate, Rabbit, Box, Cat, Magician })
                {
                    if (z == G && !s.GraveAllowed) continue;
                    if ((id == Rabbit || id == Box || id == Cat) && (z != F || !s.WorldUp)) continue;
                    if (id == Ultimate && z != F) continue;
                    for (int i = 0; i < s.At(z, id); i++) pool.Add(z * Count + id);
                }
            var recipes = new HashSet<string>();
            for (int i = 0; i < pool.Count; i++)
                for (int j = i + 1; j < pool.Count; j++)
                    for (int k = j + 1; k < pool.Count; k++)
                    {
                        int[] m = { pool[i], pool[j], pool[k] };
                        if (!recipes.Add(string.Join(",", m))) continue;
                        if (!m.Any(x => x % Count == Blue)) continue;
                        if (s.Bodies >= 5 && !m.Any(x => x / Count == F)) continue;
                        State n = s.Copy(); n.Extra--;
                        foreach (int x in m)
                        {
                            int id = x % Count, z = x / Count;
                            n.Add(z, id, -1);
                            if (id == Ultimate) n.Extra++;
                            else n.Add(D, id, 1);
                        }
                        n.Add(F, Ultimate, 1); n.UltimateReady = true;
                        yield return new Step { Action = Kind.Fusion, Materials = m.Select(x => x % Count).ToArray(),
                            Zones = m.Select(x => x / Count).ToArray(), Next = n };
                    }
        }

        private static int TransitionPriority(State s, Step p, bool cannon)
        {
            if (p.Next.Life <= 0) return 1000000;
            int score = (s.Life - p.Next.Life) * 2;
            if (p.Action == Kind.CannonFinish) return 1000000;
            if (p.Action == Kind.Recover && p.Target == Table) score += 2100;
            if (p.Action == Kind.Recover && p.Target == Book) score += 1700;
            if (p.Target == Table && p.Action != Kind.BoxRecycle) score += 1500;
            if (p.Target == Book && !s.BookmarkUsed) score += 1000;
            int blues = s.At(H, Blue) + s.At(G, Blue) + s.At(F, Blue);
            if (p.Target == Blue && blues < 2) score += 1000;
            if (p.Target == Box && s.At(F, Box) + s.At(H, Box) == 0) score += 1050;
            if (p.Action == Kind.BoxSummon) score += 1200;
            if (p.Action == Kind.Fusion)
            {
                score += 900;
                if (s.At(G, Table) > 0 || !s.BookmarkUsed && s.At(G, Book) > 0) score += 1000;
                if (s.UltimateReady) score -= 1800;
                if (p.Materials.Contains(Cat)) score -= 200;
                if (p.Materials.Contains(Box)) score -= 150;
            }
            if (p.Action == Kind.BoxRecycle && p.Target == Table &&
                s.At(D, Table) == 0 && s.At(H, Table) == 0 && !s.UltimateReady) score += 1400;
            if (p.Action == Kind.Bifrost) score -= 500; // extra deck is real fuel
            if (cannon && p.Next.At(F, Cannon) > 0) score += 150;
            if (cannon && p.Next.Bodies * 500 >= p.Next.Life && p.Next.At(F, Cannon) > 0) score += 10000;
            return score;
        }

        // Bounded DFS; keep the best reachable remaining LP if no lethal is
        // found. Pure burn is attempted first, then mixed lethal. Both are
        // predictions: actual engine offers and LP are authoritative.
        private sealed class Searcher
        {
            public int Nodes, Budget;
            public Result Best;
            public readonly Dictionary<string, int> Seen = new Dictionary<string, int>();
            public bool Visit(State state, bool cannon, Func<Step, bool> offered,
                List<Step> path, int depth)
            {
                if (++Nodes > Budget) return false;
                if (path.Count > 0 && (Best == null || state.Life < Best.Remaining ||
                    state.Life == Best.Remaining && path.Count < Best.Steps))
                    Best = new Result { First = path[0], Remaining = Math.Max(0, state.Life),
                        Steps = path.Count, Lethal = state.Life <= 0,
                        Line = string.Join(" > ", path.Select(x => x.ToString())) };
                if (state.Life <= 0) return true;
                if (depth == 0) return false;
                string key = state.Key(); int old;
                if (Seen.TryGetValue(key, out old) && old >= depth) return false;
                Seen[key] = depth;
                foreach (Step p in Expand(state, cannon)
                    .OrderByDescending(p => TransitionPriority(state, p, cannon)))
                {
                    if (path.Count == 0 && offered != null && !offered(p)) continue;
                    path.Add(p);
                    bool success = Visit(p.Next, cannon, offered, path, depth - 1);
                    path.RemoveAt(path.Count - 1);
                    if (success) return true;
                    if (Nodes >= Budget) break;
                }
                return false;
            }
        }
        public static Result Plan(State state, Func<Step, bool> offered, int budget = 7000)
        {
            var pure = new Searcher { Budget = Math.Max(1, budget / 3) };
            pure.Visit(state, false, offered, new List<Step>(), 26);
            if (pure.Best != null && pure.Best.Lethal)
            { pure.Best.Nodes = pure.Nodes; return pure.Best; }
            var mixed = new Searcher { Budget = Math.Max(1, budget - pure.Nodes) };
            mixed.Visit(state, true, offered, new List<Step>(), 26);
            Result best = mixed.Best != null && (pure.Best == null || mixed.Best.Remaining <= pure.Best.Remaining)
                ? mixed.Best : pure.Best;
            if (best != null) best.Nodes = pure.Nodes + mixed.Nodes;
            return best;
        }
    }
}
