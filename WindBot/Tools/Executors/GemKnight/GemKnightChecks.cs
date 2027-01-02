// Run with check_executor_scenarios.py --deck GemKnight.
using System;
using System.Linq;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using WindBot.Game.AI.Decks;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;
using C = WindBot.Game.AI.Decks.GemKnightExecutor.CardId;

internal static class GemKnightChecks
{
    private static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
        Console.WriteLine("OK " + message);
    }

    private static ClientCard Card(int id, CardLocation location, int controller)
    {
        return new ClientCard(id, location, 0, (int)CardPosition.FaceUpAttack) { Controller = controller };
    }

    private sealed class Fixture
    {
        internal readonly Duel Duel;
        internal readonly GameAI AI;
        internal ClientField Bot { get { return Duel.Fields[0]; } }
        internal ClientField Enemy { get { return Duel.Fields[1]; } }

        internal Fixture()
        {
            var deck = Deck.Load("AI_GemKnight");
            if (deck == null || deck.Cards.Count != 40 || deck.ExtraCards.Count != 15)
                throw new Exception("Run with the supplied GemKnight YDK");
            Duel = new Duel { Turn = 1, Player = 0, Phase = DuelPhase.Main1, IsNewRule = true, IsNewRule2020 = true };
            Bot.Init(deck.Cards.Count, 0, 0);
            Enemy.Init(40, 0, 1);
            Bot.LifePoints = Enemy.LifePoints = 8000;
            Bot.SetInitialDeck(deck.Cards);
            foreach (var card in deck.ExtraCards) Bot.ExtraDeck.Add(Card(card.Id, CardLocation.Extra, 0));
            AI = new GameAI(new GameClient(new WindBotInfo
            {
                Chat = false,
                Deck = "GemKnight",
                Dialog = "default"
            }), Duel);
            AI.Executor = new GemKnightExecutor(AI, Duel);
            AI.Executor.Deck = "AI_GemKnight";
            AI.OnNewTurn();
            AI.OnNewPhase();
        }

        internal ClientCard Add(int id, CardLocation zone, int slot = 0)
        {
            var extra = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(id));
            var card = extra ?? Card(id, zone, 0);
            if (extra != null)
                Bot.ExtraDeck.Remove(extra);
            else
            {
                if (!Bot.HasInDeck(id)) throw new Exception("Missing fixture card " + id);
                typeof(ClientField).GetMethod("TrackRemoveFromDeck", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(Bot, new object[] { id });
                Bot.Deck.RemoveAt(Bot.Deck.Count - 1);
            }
            card.Location = zone;
            card.Sequence = slot;
            card.Position = (int)(zone == CardLocation.Hand ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack);
            if (zone == CardLocation.Hand) Bot.Hand.Add(card);
            if (zone == CardLocation.Removed) Bot.Banished.Add(card);
            if (zone == CardLocation.Grave) Bot.Graveyard.Add(card);
            if (zone == CardLocation.MonsterZone) Bot.MonsterZone[slot] = card;
            if (zone == CardLocation.SpellZone) Bot.SpellZone[slot] = card;
            RefreshStats(card);
            return card;
        }

        internal static void RefreshStats(ClientCard card)
        {
            foreach (string key in new[] { "Type", "Level", "Attribute", "Race", "Attack", "Defense" })
            {
                object value = card.Data.GetType().GetProperty(key).GetValue(card.Data, null);
                typeof(ClientCard).GetProperty(key).SetValue(card, value, null);
            }
        }

        internal ClientCard Threat(int id = 89631139, int slot = 0)
        {
            var c = Card(id, CardLocation.MonsterZone, 1);
            c.Sequence = slot;
            foreach (string key in new[] { "Type", "Level", "Attribute", "Race", "Attack", "Defense" })
            {
                object value = c.Data.GetType().GetProperty(key).GetValue(c.Data, null);
                typeof(ClientCard).GetProperty(key).SetValue(c, value, null);
            }
            Enemy.MonsterZone[slot] = c;
            return c;
        }

        internal void GoSecond(int threat = 89631139)
        {
            Duel.Turn = 2;
            AI.OnNewTurn();
            AI.OnNewPhase();
            Threat(threat);
        }

        internal void OpponentMain()
        {
            Duel.Turn = 2;
            Duel.Player = 1;
            AI.OnNewTurn();
            AI.OnNewPhase();
        }

        internal void Pay(ClientCard card, CardLocation destination)
        {
            var from = card.Location;
            if (from == CardLocation.Hand) Bot.Hand.Remove(card);
            if (from == CardLocation.Grave) Bot.Graveyard.Remove(card);
            if (from == CardLocation.Removed) Bot.Banished.Remove(card);
            if (from == CardLocation.SpellZone) Bot.SpellZone[card.Sequence] = null;
            if (from == CardLocation.MonsterZone) Bot.MonsterZone[card.Sequence] = null;
            card.LastLocation = from;
            card.Location = destination;
            card.Position = (int)(destination == CardLocation.Hand ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack);
            if (destination == CardLocation.Hand) Bot.Hand.Add(card);
            if (destination == CardLocation.Grave) Bot.Graveyard.Add(card);
            if (destination == CardLocation.Removed) Bot.Banished.Add(card);
            if (destination == CardLocation.Deck)
            {
                typeof(ClientField).GetMethod("TrackAddToDeck", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(Bot, new object[] { card.Id });
                Bot.Deck.Add(Card(0, CardLocation.Deck, 0));
            }
            AI.OnMove(card, 0, (int)from, 0, (int)destination);
        }

        internal ClientCard Hand(int id) { return Add(id, CardLocation.Hand); }

        internal ClientCard Extra(int id) { return Bot.ExtraDeck.First(c => c.IsCode(id)); }

        internal static void Offer(MainPhase menu, ClientCard card, int desc)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(desc);
        }

        internal ClientCard Select(MainPhase menu, params int[] summons)
        {
            foreach (int id in summons)
            {
                var card = Extra(id);
                card.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(card);
            }
            menu.CanEndPhase = true;
            Duel.MainPhase = menu;
            var action = AI.OnSelectIdleCmd(menu);
            if (action.Action == MainPhaseAction.MainAction.Activate)
                return menu.ActivableCards[action.Index];
            if (action.Action == MainPhaseAction.MainAction.SpSummon)
                return menu.SpecialSummonableCards[action.Index];
            if (action.Action == MainPhaseAction.MainAction.Summon)
                return menu.SummonableCards[action.Index];
            return null;
        }

        internal void Link(ClientCard card, int desc, bool solving)
        {
            AI.OnChaining(card, card.Controller);
            Duel.CurrentChain.Add(card);
            Duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, desc));
            Duel.LastChainPlayer = card.Controller;
            Duel.LastChainLocation = card.Location;
            Duel.SolvingChainIndex = solving ? Duel.CurrentChain.Count : 0;
        }

        internal void End(bool negated, int index = 0)
        {
            if (index == 0) index = Duel.CurrentChain.Count;
            Duel.SolvingChainIndex = index;
            if (negated) Duel.NegatedChainIndexList.Add(index);
            AI.OnChainSolved(index);
            FinishChain();
        }

        internal void FinishChain()
        {
            AI.OnChainEnd();
            Duel.CurrentChain.Clear();
            Duel.CurrentChainInfo.Clear();
            Duel.NegatedChainIndexList.Clear();
            Duel.SolvingChainIndex = 0;
            Duel.LastChainPlayer = -1;
        }
    }

    private static MainPhase Activate(ClientCard card, int desc)
    {
        var menu = new MainPhase();
        Fixture.Offer(menu, card, desc);
        return menu;
    }

    private static void ArmadilloBeforePhantom()
    {
        foreach (string state in new[] { "stock", "reverse", "negated", "Duster", "Garnet", "no Moon",
            "disabled", "unknown", "low LP", "no Requiem", "one Dispersion", "lock" })
        {
            var f = new Fixture();
            UnknownHand(f);
            f.Hand(state == "Duster" ? C.HarpiesFeatherDuster : state == "Garnet" ? C.Garnet : C.InfiniteImpermanence);
            f.Hand(C.InfiniteImpermanence);
            f.Hand(C.AshBlossomJoyousSpring);
            f.Hand(C.CalledByTheGrave);
            f.Add(C.Fusion, CardLocation.Grave);
            f.Add(C.Armadillo, CardLocation.Grave);
            var quartz = f.Add(C.Quartz, CardLocation.Grave);
            f.Add(C.Dispersion, CardLocation.Grave);
            var hollow = f.Add(C.Hollow, CardLocation.Grave);
            if (state != "one Dispersion") f.Add(C.Dispersion, CardLocation.Grave);
            var phantom = SmithBody(f, C.Phantom, 6);
            SmithBody(f, C.Seraphinite, 1);
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
            var spare = f.Add(C.Nepyrim, CardLocation.MonsterZone, 3);
            var arm = f.Add(C.Armadillo, CardLocation.MonsterZone, 4);
            f.AI.OnSummoning();
            f.AI.OnSummoning();
            int desc = C.Phantom * 16 + 1;
            var menu = Activate(phantom, state == "unknown" ? -1 : desc);
            var moon = f.Extra(C.MoonOfTheClosedHeaven);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(phantom, 1, null);
            if (state == "low LP") f.Bot.LifePoints = 1000;
            if (state == "no Requiem") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
            if (state == "lock") f.Enemy.SpellZone[0] = Card(1149109, CardLocation.SpellZone, 1);
            if (state == "no Moon" || state == "Duster" || state == "Garnet")
            {
                Check(f.Select(menu, state == "no Moon" ? new int[0] : new[] { moon.Id }) == phantom,
                    "Keep Lady before Moon with " + state);
                continue;
            }
            if (state != "stock" && state != "reverse" && state != "negated")
            {
                f.Duel.MainPhase = menu;
                menu.SpecialSummonableCards.Add(moon);
                var executor = f.AI.Executor;
                executor.SetCard(ExecutorType.SpSummon, moon, -1, 0);
                var early = executor.Executors.First(e => e.Type == ExecutorType.SpSummon && e.CardId == moon.Id);
                Check(!early.Func() && !f.AI.HaveSelectedCards(), "Decline early Moon with " + state);
                continue;
            }
            var links = new[] { moon.Id, C.Masquerena, C.LittleKnight };
            if (state == "reverse") Array.Reverse(links);
            Check(f.Select(menu, links) == moon, "Link before recycling the only Hollowcore with " + state);
            var pool = f.Bot.GetFaceupMonsters().ToList();
            if (state == "reverse") pool.Reverse();
            var first = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
            pool.Remove(first);
            var second = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
            Check(first == arm && second == nep || first == nep && second == arm,
                "Use the linked Nepyrim and Armadillo while keeping the other Nepyrim");
            f.AI.CleanSelectMaterials();
            f.Pay(first, CardLocation.Grave);
            f.Pay(second, CardLocation.Grave);
            SmithBody(f, moon.Id, 2);
            Check(f.Select(Activate(phantom, desc), C.FiendsmithsRequiem) == phantom,
                "Resolve Phantom before committing Moon to Requiem");
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, desc, true);
            if (state == "negated")
            {
                f.End(true);
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Check(f.Bot.LifePoints == 7000 && f.Bot.Graveyard.Contains(nep) &&
                    f.Bot.Graveyard.Contains(hollow) && !f.AI.HaveSelectedCards(), "Keep the paid cost after negation and reset");
                continue;
            }
            var lady = f.Extra(C.Rose);
            Check(f.AI.OnSelectCard(new[] { f.Extra(C.Zirconia), lady }, 1, 1, HintMsg.SpSummon, false).Single() == lady,
                "Choose Lady with a spare Fairy");
            var pair = f.AI.OnSelectCard(new[] { hollow, quartz, nep }, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Contains(nep) && pair.Contains(quartz) && f.Bot.MonsterZone[3] == spare,
                "Recycle Nepyrim and Quartz while preserving Hollowcore");
            f.End(false);
        }
    }

    private static void PhantomCost()
    {
        foreach (int life in new[] { 1000, 1001 })
        {
            var f = new Fixture();
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
            f.Add(C.Hollow, CardLocation.Grave);
            f.Add(C.Nepyrim, CardLocation.Removed);
            f.Bot.LifePoints = life;
            var selected = f.Select(Activate(phantom, C.Phantom * 16 + 1));
            Check(life == 1000 ? selected == null : selected == phantom,
                "Phantom Quartz respects the 1000 LP cost at " + life);
            if (life == 1000) continue;
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, true);
            f.End(true);
            Check(f.Bot.LifePoints == 1 && f.Bot.Banished.Single().IsCode(C.Nepyrim) &&
                f.Bot.Graveyard.Single().IsCode(C.Hollow), "A failed Fusion does not refund LP or spend unselected materials");
        }
    }

    private static void DrollLock()
    {
        var f = new Fixture();
        var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
        var hollow = f.Add(C.Hollow, CardLocation.Grave);
        var nep = f.Add(C.Nepyrim, CardLocation.Grave);
        var droll = Card(94145021, CardLocation.Hand, 1);
        f.Link(droll, 94145021 * 16, true);
        f.End(false);
        Check(!f.AI.OnSelectEffectYn(phantom, C.Phantom * 16),
            "Do not search with Phantom after Droll resolves");
        Check(f.Select(Activate(phantom, C.Phantom * 16 + 1)) == phantom,
            "Droll still permits the Phantom Fusion");
        f.Link(phantom, C.Phantom * 16 + 1, true);
        var pair = f.AI.OnSelectCard(new[] { nep, hollow }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Count == 2 && pair.Contains(nep) && pair.Contains(hollow),
            "Return exactly the offered Graveyard Fusion materials");
        f.End(false);
        f.Duel.Turn += 2;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        Check(f.AI.OnSelectEffectYn(phantom, C.Phantom * 16), "A new turn clears the search lock");
    }

    private static void PaidHollow()
    {
        foreach (bool redirected in new[] { false, true })
        {
            var f = new Fixture();
            var hollow = f.Hand(C.Hollow);
            f.Hand(C.InfiniteImpermanence);
            Check(f.Select(Activate(hollow, C.Hollow * 16)) == hollow, "Take the offered Hollowcore special summon");
            var deckFusion = Card(C.Fusion, CardLocation.Deck, 0);
            var choices = new[] { Card(C.Garnet, CardLocation.Deck, 0), deckFusion };
            Check(f.AI.OnSelectCard(choices, 1, 1, HintMsg.ToGrave, false).Single() == deckFusion,
                "Send the searchable Fusion before Garnet");
            var destination = redirected ? CardLocation.Removed : CardLocation.Grave;
            var cost = f.Add(C.Fusion, CardLocation.Grave);
            f.AI.OnMove(cost, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
            f.Link(hollow, C.Hollow * 16, true);
            if (redirected) f.Pay(cost, CardLocation.Removed);
            f.End(true);
            var armadillo = f.Hand(C.Armadillo);
            var recovery = new MainPhase();
            recovery.SummonableCards.Add(armadillo);
            Check(f.Select(recovery) == armadillo, "Recompute after a negated Hollowcore and accept the offered normal");
            Check(f.Bot.Graveyard.Contains(cost) != redirected && f.Bot.Banished.Contains(cost) == redirected &&
                !f.Bot.GetMonsters().Any(), "Keep the observed payment in " + destination);
        }
    }

    private static void DispersionMode()
    {
        foreach (bool fusion in new[] { false, true })
        {
            var f = new Fixture();
            if (fusion) f.Add(C.Fusion, CardLocation.Grave);
            var spell = f.Hand(C.Dispersion);
            f.Hand(C.InfiniteImpermanence);
            Check(f.Select(Activate(spell, C.Dispersion * 16)) == spell,
                "Accept Dispersion when an opener or a deck Fusion is available");
            var options = new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 };
            Check(f.AI.OnSelectOption(options) == (fusion ? 0 : 1),
                fusion ? "Fuse with deck materials when Fusion is in the Graveyard" :
                "Search first when no Fusion materials are available");
            var only = new[] { options[1] };
            Check(f.AI.OnSelectOption(only) == 0, "Never invent an unoffered Dispersion mode");
        }
    }

    private static void BrilliantFirst()
    {
        var f = new Fixture();
        f.GoSecond();
        var quartz = f.Hand(C.Quartz);
        var brilliant = f.Hand(C.Brilliant);
        f.Hand(C.InfiniteImpermanence);
        var menu = Activate(quartz, 0);
        Fixture.Offer(menu, brilliant, 0);
        Check(f.Select(menu) == brilliant, "Use held Brilliant Fusion before imposing a Gem-only Extra Deck lock");
    }

    private static void HollowNegate()
    {
        var f = new Fixture();
        f.OpponentMain();
        var hollow = f.Add(C.Hollow, CardLocation.Grave);
        var keep = f.Add(C.Fusion, CardLocation.Grave);
        var a = f.Add(C.Garnet, CardLocation.Grave);
        var b = f.Add(C.Quartz, CardLocation.Grave);
        f.Add(C.Rose, CardLocation.MonsterZone, 2);
        var threat = Card(12580477, CardLocation.SpellZone, 1);
        f.Enemy.SpellZone[2] = threat;
        f.Link(threat, 0, false);
        Check(f.AI.OnSelectEffectYn(hollow, C.Hollow * 16 + 1), "Answer a live opposing board wipe with Hollowcore");
        var chosen = f.AI.OnSelectCard(new[] { keep, a, b }, 2, 2, HintMsg.Remove, false);
        Check(chosen.Count == 2 && chosen.Contains(a) && chosen.Contains(b),
            "Keep Fusion recoverable when two other Gem costs exist");
        foreach (var card in new[] { hollow, a, b }) f.Pay(card, CardLocation.Removed);
        f.Link(hollow, C.Hollow * 16 + 1, true);
        f.End(true);
        Check(f.Bot.Banished.Count == 3 && f.Bot.Graveyard.Single() == keep,
            "Negating the response does not return any of the three banished cards");
    }

    private static void SprindBounce()
    {
        var f = new Fixture();
        f.OpponentMain();
        var sprind = f.Add(C.Sprind, CardLocation.MonsterZone, 5);
        f.Hand(C.Crystal);
        var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 2);
        caesar.RawOverlays.Add(C.FiendsmithEngraver);
        caesar.RawOverlays.Add(C.FiendsmithsLacrima);
        var enemy = f.Threat();
        f.Duel.LastSummonPlayer = 1;
        f.Duel.LastSummonedCards.Add(enemy);
        f.AI.OnSpSummoned();
        Check(f.AI.OnSelectEffectYn(sprind, C.Sprind * 16 + 1),
            "Sprind can bounce a special summon when Crystal Rose has already left the deck");
        var cards = new[] { sprind, caesar, enemy };
        Check(f.AI.OnSelectCard(cards, 1, 1, HintMsg.ReturnToHand, false).Single() == enemy,
            "Return the opponent's summon without bouncing our negate");
    }

    private static void LittleKnight()
    {
        var f = new Fixture();
        f.OpponentMain();
        var little = f.Add(C.LittleKnight, CardLocation.MonsterZone, 5);
        var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 1);
        caesar.RawOverlays.Add(C.FiendsmithEngraver);
        var threat = f.Threat(84815190);
        f.Link(threat, 84815190 * 16, false);
        Check(f.AI.OnSelectEffectYn(little, C.LittleKnight * 16 + 1), "Respond to a live monster with Little Knight");
        var own = f.AI.OnSelectCard(new[] { caesar, little }, 1, 1, HintMsg.Remove, false);
        Check(own.Count == 1 && own.Single() == little, "Temporarily banish Little Knight before a loaded Caesar");
        var second = f.AI.OnSelectCard(new[] { caesar, threat }, 1, 1, HintMsg.Remove, false);
        Check(second.Count == 1 && second.Single() == threat, "Use the second prompt on the opposing threat");
    }

    private static void RoseStart()
    {
        var f = new Fixture();
        var crystal = f.Hand(C.Crystal);
        f.Hand(C.InfiniteImpermanence);
        var menu = new MainPhase();
        menu.SummonableCards.Add(crystal);
        Check(f.Select(menu) == crystal, "Normal summon Crystal Rose with an expendable spell or trap");
    }

    private static T Read<T>(Fixture f, string name)
    {
        var field = typeof(GemKnightExecutor).GetField(name,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null) throw new Exception("No executor state for " + name);
        return (T)field.GetValue(f.AI.Executor);
    }

    private static void QuartzResolution()
    {
        foreach (bool negated in new[] { true, false })
        {
            var f = new Fixture();
            f.GoSecond();
            var card = f.Hand(C.Quartz);
            f.Hand(C.InfiniteImpermanence);
            Check(f.Select(Activate(card, 0)) == card, "Use Quartz when the opponent controls a monster");
            f.Pay(card, CardLocation.Grave);
            f.Link(card, 0, true);
            Check(!Read<bool>(f, "_gemOnly"), "Paying for Quartz does not impose its resolution lock");
            f.End(negated);
            Check(Read<bool>(f, "_gemOnly") != negated && f.Bot.Graveyard.Contains(card),
                "Keep the paid discard and apply the Extra Deck lock only on resolution");
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            Check(!Read<bool>(f, "_gemOnly"), "Clear the Quartz lock on the following turn");
        }
    }

    private static void PhantomResolution()
    {
        var f = new Fixture();
        var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
        var hollow = f.Add(C.Hollow, CardLocation.Grave);
        var nep = f.Add(C.Nepyrim, CardLocation.Removed);
        Check(f.Select(Activate(phantom, C.Phantom * 16 + 1)) == phantom, "Use the Phantom ignition");
        f.Bot.LifePoints -= 1000;
        f.Link(phantom, C.Phantom * 16 + 1, true);
        var choices = new[] { f.Extra(C.Seraphinite), f.Extra(C.Rose) };
        Check(f.AI.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == choices[1],
            "Recycle a face-up banished Fairy and grave Gem into Lady Rose Diamond");
        var pair = f.AI.OnSelectCard(new[] { nep, hollow }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Count == 2 && pair.Contains(nep) && pair.Contains(hollow),
            "Use the banished and Graveyard cards without duplicating either one");
        f.Bot.Banished.Remove(nep);
        f.Bot.Graveyard.Remove(hollow);
        var rose = f.Add(C.Rose, CardLocation.MonsterZone, 2);
        rose.LastLocation = CardLocation.Extra;
        f.AI.OnMove(rose, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        f.Duel.LastSummonPlayer = 0;
        f.Duel.LastSummonedCards.Add(rose);
        f.AI.OnSpSummoned();
        f.End(false);
        var limited = Read<System.Collections.Generic.HashSet<ClientCard>>(f, "_noDirect");
        Check(limited.Count == 1 && limited.Contains(rose), "Only the Phantom Fusion loses direct attacks");
        f.Bot.BattlingMonster = rose;
        Check(!f.AI.OnSelectBattleReplay(), "A replay cannot bypass the Phantom direct attack restriction");
        f.Duel.Turn++;
        f.AI.OnNewTurn();
        Check(Read<System.Collections.Generic.HashSet<ClientCard>>(f, "_noDirect").Count == 0,
            "The Phantom direct attack restriction expires at turn end");
    }

    private static void TractWithLurrie()
    {
        var f = new Fixture();
        var lurrie = f.Hand(C.Lurrie);
        var tract = f.Hand(C.Tract);
        var trap = f.Hand(C.InfiniteImpermanence);
        Check(f.Select(Activate(tract, C.Tract * 16)) == tract,
            "Use Tract when Lurrie is already in hand");
        f.Link(tract, C.Tract * 16, true);
        var options = new[] { Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0),
            Card(C.FiendsmithEngraver, CardLocation.Deck, 0) };
        var chosen = f.AI.OnSelectCard(options, 1, 1, HintMsg.AddToHand, false);
        Check(chosen.Count == 1 && options.Contains(chosen.Single()), "Search an offered LIGHT Fiend");
        var added = f.Hand(chosen.Single().Id);
        var cost = f.AI.OnSelectCard(new[] { trap, added, lurrie }, 1, 1, HintMsg.Discard, false);
        Check(cost.Single() == lurrie, "Discard held Lurrie to preserve the new search and the trap");
    }

    private static void EngraverWithLurrie()
    {
        var f = new Fixture();
        f.Hand(C.Lurrie);
        var engraver = f.Hand(C.FiendsmithEngraver);
        Check(f.Select(Activate(engraver, C.FiendsmithEngraver * 16)) == engraver,
            "Keep the Engraver search live with Lurrie in hand");
    }

    // The fallback can also activate Tract when no search permit is
    // available. Check the planner's reservation separately from dispatch.
    private static bool ReservesCrimson(Fixture f, MainPhase menu)
    {
        var executor = typeof(GemKnightExecutor);
        var offers = executor.GetNestedType("Offers", System.Reflection.BindingFlags.NonPublic);
        var snapshot = Activator.CreateInstance(offers, new object[] { menu });
        return (bool)executor.GetMethod("PreserveTractNormal", System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static).Invoke(null, new[] { ObserveTable(f), snapshot });
    }

    private static void DrawnCrimsonTract()
    {
        CheckDrawnCrimson(false, new[] { "stock", "reversed", "held Ash", "held Maxx", "held Engraver", "fallback",
            "Ash", "no offer", "unknown effect", "zero", "wrong offset", "disabled", "both Engravers",
            "no Crimson", "no Crystal", "no Nepyrim", "no Requiem", "no Sequence", "no Sprind", "no Lacrima",
            "normal spent", "spent Requiem", "recycled", "Droll", "draw tax", "Iron Wall", "reset" });
    }

    private static void PairedCrimsonTract()
    {
        CheckDrawnCrimson(true, new[] { "stock", "reversed", "held Ash", "Ash", "fallback", "no offer",
            "unknown effect", "wrong offset", "disabled", "lost Crimson", "lost Lurrie", "lost Engraver",
            "normal spent", "no Requiem", "recycled", "Droll", "reset" });
    }

    private static void PairedCrimsonEngraver()
    {
        CheckDrawnCrimson(true, new[] { "stock", "reversed", "held Ash", "Ash", "fallback", "no offer",
            "unknown effect", "both Engravers", "lost Engraver", "lost Crimson", "lost Lurrie",
            "normal spent", "spent Requiem", "Droll", "reset" }, heldEngraver: true);
    }

    private static void CheckDrawnCrimson(bool paired, string[] states, bool heldEngraver = false)
    {
        foreach (string state in states)
        {
            var f = new Fixture();
            UnknownHand(f);
            var tract = f.Hand(C.Tract);
            var crimson = f.Hand(C.LacrimaTheCrimsonTears);
            var other = f.Hand(paired ? C.LacrimaTheCrimsonTears :
                state == "both Engravers" ? C.FiendsmithEngraver : C.InfiniteImpermanence);
            if (state == "lost Crimson") f.Pay(other, CardLocation.Removed);
            if (state == "lost Lurrie") f.Add(C.Lurrie, CardLocation.Removed);
            if (state == "lost Engraver") f.Add(C.FiendsmithEngraver, CardLocation.Removed);
            var spare = f.Hand(heldEngraver || state == "held Engraver" || state == "both Engravers" ?
                C.FiendsmithEngraver : state == "held Ash" ? C.AshBlossomJoyousSpring :
                state == "held Maxx" ? C.MaxxC : C.InfiniteImpermanence);
            f.Hand(heldEngraver && state == "both Engravers" ? C.FiendsmithEngraver :
                heldEngraver && state == "held Ash" ? C.AshBlossomJoyousSpring :
                state == "Ash" ? C.HarpiesFeatherDuster : C.CalledByTheGrave);
            if (state == "no Crimson") f.Add(C.LacrimaTheCrimsonTears, CardLocation.Grave);
            if (state == "no Crystal") f.Add(C.Crystal, CardLocation.Grave);
            if (state == "no Nepyrim")
                while (f.Bot.HasInDeck(C.Nepyrim)) f.Add(C.Nepyrim, CardLocation.Grave);
            if (state == "no Requiem") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
            if (state == "no Sequence") f.Add(C.FiendsmithsSequence, CardLocation.Removed);
            if (state == "no Sprind") f.Add(C.Sprind, CardLocation.Removed);
            if (state == "no Lacrima") f.Add(C.FiendsmithsLacrima, CardLocation.Removed);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(tract, 1, null);
            if (state == "normal spent")
            {
                f.Duel.LastSummonPlayer = 0;
                f.AI.OnSummoning();
            }
            if (state == "recycled") RecycleRequiem(f);
            if (state == "spent Requiem" || state == "reset")
            {
                var old = SmithBody(f, C.FiendsmithsRequiem, 6);
                f.Link(old, old.Id * 16, false);
                f.Pay(old, CardLocation.Grave);
                f.End(true);
                f.Pay(old, CardLocation.Extra);
                f.Bot.ExtraDeck.Add(old);
                if (state == "reset")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
            }
            if (state == "Droll" || state == "draw tax")
            {
                int id = state == "Droll" ? 94145021 : C.MaxxC;
                f.Link(Card(id, CardLocation.Hand, 1), id * 16, true);
                f.End(false);
            }
            if (state == "Iron Wall") f.Enemy.SpellZone[1] = Card(30459350, CardLocation.SpellZone, 1);

            int desc = C.Tract * 16;
            var menu = new MainPhase();
            var normals = f.Bot.Hand.Where(c => c.IsMonster() && c.Level <= 4).ToList();
            if (state == "reversed") normals.Reverse();
            foreach (var card in normals)
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.Count;
                menu.SummonableCards.Add(card);
            }
            if (state != "no offer")
                Fixture.Offer(menu, tract, state == "unknown effect" ? -1 : state == "zero" ? 0 :
                    state == "wrong offset" ? desc + 1 : desc);
            if (state == "held Maxx") Fixture.Offer(menu, spare, C.MaxxC * 16);
            bool open = state == "stock" || state == "reversed" || state == "held Ash" || state == "held Maxx" ||
                state == "held Engraver" || state == "fallback" || state == "Ash" || state == "reset";
            bool reserve = ReservesCrimson(f, menu);
            if (!open)
            {
                Check(!reserve && !f.AI.HaveSelectedCards(), "Do not reserve the Normal for an unsupported Tract in " + state);
                if (state == "no offer") Check(normals.Contains(f.Select(menu)), "Normal Crimson without the Tract offer");
                continue;
            }

            if (state == "fallback") StartColdTract(f, tract, menu);
            else
            {
                Check(f.Select(menu) == tract && reserve && !f.AI.HaveSelectedCards(),
                    (paired ? "Activate Tract before either Normal Crimson in " : "Activate Tract before Normal Crimson in ") + state);
                f.Pay(tract, CardLocation.SpellZone);
                f.Bot.SpellZone[tract.Sequence = 2] = tract;
                f.Link(tract, desc, false);
            }
            if (state == "Ash")
            {
                var ash = Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1);
                f.Link(ash, ash.Id * 16, true);
                ash.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(ash);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
                f.Pay(tract, CardLocation.Grave);
                var backup = new MainPhase();
                foreach (var card in normals) backup.SummonableCards.Add(card);
                Check(f.Bot.Hand.Count == 4 && f.Bot.HasInDeck(C.Lurrie) && !f.AI.HaveSelectedCards() &&
                    Slots(f, "Normals") == 1 && normals.Contains(f.Select(backup)),
                    "After Ash negates Tract, Normal Crimson without discarding");
                continue;
            }

            f.Duel.SolvingChainIndex = 1;
            var choices = new[] { C.Lurrie, C.LacrimaTheCrimsonTears, C.FiendsmithEngraver }
                .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
            if (state == "reversed") choices.Reverse();
            var pick = f.AI.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single();
            Check(pick == choices.Single(c => c.Id == C.Lurrie), "Add Lurrie with Crimson in hand");
            var lurrie = f.Hand(pick.Id);
            f.AI.OnMove(lurrie, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            var hand = f.Bot.Hand.ToList();
            if (state == "stock" || state == "fallback")
            {
                var ids = new[] { C.CalledByTheGrave, paired ? C.LacrimaTheCrimsonTears : C.InfiniteImpermanence,
                    C.Lurrie, C.LacrimaTheCrimsonTears, heldEngraver ? C.FiendsmithEngraver : C.InfiniteImpermanence };
                for (int i = 0; i < ids.Length; i++)
                {
                    hand[i].SetId(ids[i]);
                    Fixture.RefreshStats(hand[i]);
                }
                lurrie = hand[2];
                crimson = hand[3];
            }
            if (state == "reversed") hand.Reverse();
            Check(f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single() == lurrie &&
                !f.AI.HaveSelectedCards(), "Discard the offered Lurrie after the hand shuffle");
            f.Pay(lurrie, CardLocation.Grave);
            f.End(false);
            f.Pay(tract, CardLocation.Grave);
            f.Link(lurrie, C.Lurrie * 16, true);
            Revive(f, lurrie, 2, CardPosition.FaceUpAttack);
            f.End(false);
            var link = Activate(tract, desc + 1);
            foreach (var card in hand.Where(c => c.Id == C.LacrimaTheCrimsonTears ||
                heldEngraver && c.Id == C.FiendsmithEngraver))
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = link.SummonableCards.Count;
                link.SummonableCards.Add(card);
            }
            Check(f.Select(link, C.FiendsmithsRequiem) == f.Extra(C.FiendsmithsRequiem) &&
                f.AI.OnSelectCard(new[] { lurrie }, 1, 1, HintMsg.LinkMaterial, true).Single() == lurrie &&
                Slots(f, "Normals") == 1 && f.Bot.Hand.Contains(crimson),
                "Use Lurrie for Requiem with the Normal still available in " + state);
            f.AI.CleanSelectMaterials();
            if (!paired) continue;

            f.Pay(lurrie, CardLocation.Grave);
            var req = SmithBody(f, C.FiendsmithsRequiem, 6);
            Check(f.AI.OnSelectChain(new[] { req }, new[] { req.Id * 16 }, new[] { false }, 128) == 0,
                "Tribute Requiem with both Crimson in hand in " + state);
            f.Link(req, req.Id * 16, false);
            f.Pay(req, CardLocation.Grave);
            f.Duel.SolvingChainIndex = 1;
            var offers = choices.Where(c => c.Id == C.FiendsmithEngraver).Concat(link.SummonableCards).ToList();
            if (state == "reversed") offers.Reverse();
            var chosen = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
            Check(link.SummonableCards.Contains(chosen) && f.Bot.Hand.Contains(chosen) && chosen.Id == C.LacrimaTheCrimsonTears &&
                f.Bot.GetCardCountInDeck(C.FiendsmithEngraver) == (heldEngraver ? 1 : 2) && Slots(f, "Normals") == 1,
                (heldEngraver ? "Choose an offered Crimson over the hand and Deck Engravers in " :
                    "Choose one offered hand Crimson over both Deck Engravers in ") + state);
            f.Pay(chosen, CardLocation.MonsterZone);
            f.Bot.MonsterZone[chosen.Sequence = 2] = chosen;
            f.End(false);
            if (!heldEngraver) continue;
            Check(f.AI.OnSelectEffectYn(chosen, chosen.Id * 16), "Use Crimson with one Deck Engraver in " + state);
            f.Link(chosen, chosen.Id * 16, true);
            var smith = Card(C.FiendsmithEngraver, CardLocation.Deck, 0);
            Check(f.AI.OnSelectCard(new[] { smith }, 1, 1, HintMsg.ToGrave, false).Single() == smith &&
                f.Bot.Hand.Count(c => c.Id == smith.Id) == 1 && f.Bot.Hand.Count(c => c.Id == chosen.Id) == 1 &&
                Slots(f, "Normals") == 1, "Send the last Deck Engraver and keep both spare Fiendsmiths in " + state);
            f.End(false);
        }
    }

    private static void HeldLurrieCrimson()
    {
        CheckHeldLurrie(new[] { "stock", "reversed", "fallback", "Ash", "unknown effect", "spent Lurrie", "reset" });
    }

    private static void DrawnHeldTract()
    {
        CheckHeldLurrie(new[] { "one Engraver", "one reversed", "one fallback", "both Crimson",
            "both reversed", "both fallback", "both Engravers", "lost Crimson", "no Requiem", "spent Requiem", "unknown Tract" });
    }

    private static void CheckHeldLurrie(string[] states)
    {
        foreach (string state in states)
        {
            var f = new Fixture();
            UnknownHand(f);
            var tract = f.Hand(C.Tract);
            var crimson = f.Hand(C.LacrimaTheCrimsonTears);
            var lurrie = f.Hand(C.Lurrie);
            bool one = state == "one Engraver" || state == "one reversed" || state == "one fallback";
            bool both = state == "both Crimson" || state == "both reversed" || state == "both fallback";
            bool blocked = state == "both Engravers" || state == "lost Crimson" || state == "no Requiem" ||
                state == "spent Requiem" || state == "unknown Tract";
            f.Hand(one || blocked ? C.FiendsmithEngraver : both ? C.LacrimaTheCrimsonTears : C.InfiniteImpermanence);
            f.Hand(state == "both Engravers" ? C.FiendsmithEngraver :
                state == "Ash" ? C.HarpiesFeatherDuster : C.CalledByTheGrave);
            if (state == "lost Crimson") f.Add(C.LacrimaTheCrimsonTears, CardLocation.Removed);
            if (state == "no Requiem") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
            if (state == "spent Requiem") RecycleRequiem(f);
            if (state == "spent Lurrie" || state == "reset")
            {
                f.Pay(lurrie, CardLocation.Grave);
                f.Link(lurrie, C.Lurrie * 16, true);
                f.End(true);
                f.Pay(lurrie, CardLocation.Hand);
                if (state == "reset")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
            }

            bool reverse = state == "reversed" || state == "one reversed" || state == "both reversed";
            int desc = C.Tract * 16;
            var menu = Activate(tract, state == "unknown effect" || state == "unknown Tract" ? -1 : desc);
            var normals = f.Bot.Hand.Where(c => c.IsMonster() && c.Level <= 4).ToList();
            if (reverse) normals.Reverse();
            foreach (var card in normals)
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.Count;
                menu.SummonableCards.Add(card);
            }
            bool reserve = ReservesCrimson(f, menu);
            if (blocked || state == "unknown effect" || state == "spent Lurrie")
            {
                Check(!reserve && !f.AI.HaveSelectedCards(), "Keep the Crimson option with held Lurrie in " + state);
                continue;
            }

            if (state == "fallback" || state == "one fallback" || state == "both fallback") StartColdTract(f, tract, menu);
            else
            {
                Check(f.Select(menu) == tract && reserve && !f.AI.HaveSelectedCards(),
                    "Use Tract before either Normal with Lurrie and Crimson in " + state);
                f.Pay(tract, CardLocation.SpellZone);
                f.Bot.SpellZone[tract.Sequence = 2] = tract;
                f.Link(tract, desc, false);
            }
            if (state == "Ash")
            {
                f.Link(Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1), C.AshBlossomJoyousSpring * 16, true);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
                f.Pay(tract, CardLocation.Grave);
                Check(f.Bot.Hand.Contains(lurrie) && f.Bot.Hand.Contains(crimson) && Slots(f, "Normals") == 1 &&
                    f.Bot.GetCardCountInDeck(C.FiendsmithEngraver) == 2 && !f.AI.HaveSelectedCards(),
                    "A stopped Tract leaves both Normal options and both Deck Engravers");
                continue;
            }

            f.Duel.SolvingChainIndex = 1;
            var choices = new[] { C.LacrimaTheCrimsonTears, C.FiendsmithEngraver }
                .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
            if (reverse) choices.Reverse();
            var pick = f.AI.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single();
            int wanted = one ? C.LacrimaTheCrimsonTears : C.FiendsmithEngraver;
            Check(choices.Contains(pick) && pick.Id == wanted, one || both ?
                "Preserve the last Deck Engraver in " + state : "Take one Engraver and leave the Deck Crimson");
            var added = f.Hand(pick.Id);
            f.AI.OnMove(added, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            var ids = new[] { C.CalledByTheGrave, C.FiendsmithEngraver, C.LacrimaTheCrimsonTears,
                one || both ? C.LacrimaTheCrimsonTears : C.InfiniteImpermanence, C.Lurrie };
            var hand = f.Bot.Hand.ToList();
            for (int i = 0; i < ids.Length; i++)
            {
                hand[i].SetId(ids[i]);
                Fixture.RefreshStats(hand[i]);
            }
            lurrie = hand[4];
            crimson = hand[2];
            if (reverse) hand.Reverse();
            Check(f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single() == lurrie &&
                f.Bot.GetCardCountInDeck(C.FiendsmithEngraver) == 1 && f.Bot.GetCardCountInDeck(C.LacrimaTheCrimsonTears) == (one || both ? 0 : 1),
                one || both ? "Discard Lurrie with both Crimson in hand in " + state :
                    "Discard the shuffled Lurrie with Crimson and Engraver still available in Deck");
            f.Pay(lurrie, CardLocation.Grave);
            f.End(false);
            f.Pay(tract, CardLocation.Grave);
            f.Link(lurrie, C.Lurrie * 16, true);
            Revive(f, lurrie, 2, CardPosition.FaceUpAttack);
            f.End(false);
            var link = Activate(tract, desc + 1);
            var summons = f.Bot.Hand.Where(c => c.IsMonster()).ToList();
            if (reverse) summons.Reverse();
            foreach (var card in summons)
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = link.SummonableCards.Count;
                link.SummonableCards.Add(card);
            }
            Check(f.Select(link, C.FiendsmithsRequiem) == f.Extra(C.FiendsmithsRequiem) &&
                f.AI.OnSelectCard(new[] { lurrie }, 1, 1, HintMsg.LinkMaterial, true).Single() == lurrie &&
                f.Bot.Hand.Contains(crimson) && Slots(f, "Normals") == 1,
                "Preserve the Normal after linking held Lurrie into Requiem in " + state);
            f.AI.CleanSelectMaterials();
            if (!one && !both) continue;
            f.Pay(lurrie, CardLocation.Grave);
            var req = SmithBody(f, C.FiendsmithsRequiem, 6);
            Check(f.AI.OnSelectChain(new[] { req }, new[] { req.Id * 16 }, new[] { false }, 128) == 0,
                "Use the offered Requiem tribute in " + state);
            f.Link(req, req.Id * 16, false);
            f.Pay(req, CardLocation.Grave);
            f.Duel.SolvingChainIndex = 1;
            var offers = new[] { Card(C.FiendsmithEngraver, CardLocation.Deck, 0) }.Concat(summons).ToList();
            if (reverse) offers.Reverse();
            var chosen = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
            Check(offers.Contains(chosen) && f.Bot.Hand.Contains(chosen) && chosen.Id == C.LacrimaTheCrimsonTears,
                "Use one offered hand Crimson in " + state);
            f.Pay(chosen, CardLocation.MonsterZone);
            f.Bot.MonsterZone[chosen.Sequence = 2] = chosen;
            f.End(false);
            Check(f.AI.OnSelectEffectYn(chosen, chosen.Id * 16), "Use hand Crimson's send in " + state);
            f.Link(chosen, chosen.Id * 16, true);
            var smith = Card(C.FiendsmithEngraver, CardLocation.Deck, 0);
            Check(f.AI.OnSelectCard(new[] { smith }, 1, 1, HintMsg.ToGrave, false).Single() == smith &&
                f.Bot.GetCardCountInDeck(smith.Id) == 1 && Slots(f, "Normals") == 1,
                "Send the last offered Deck Engraver without using the Normal in " + state);
            f.End(false);
        }
    }


    private static void PairedCrimsonLurrie()
    {
        foreach (string state in new[] { "stock", "reversed", "Engraver first", "Lurrie first", "fallback", "Ash",
            "no offer", "unknown effect", "wrong offset", "no Lurrie offer", "lost Crimson", "lost Engraver",
            "no target", "spent normal", "spent Requiem", "Droll", "reset" })
        {
            var f = new Fixture();
            UnknownHand(f);
            var tract = f.Hand(C.Tract);
            const int crimsonId = C.LacrimaTheCrimsonTears, lurrieId = C.Lurrie, smithId = C.FiendsmithEngraver;
            var ids = state == "Engraver first" ? new[] { smithId, crimsonId, crimsonId, lurrieId } : state == "Lurrie first" ?
                new[] { lurrieId, crimsonId, crimsonId, smithId } : new[] { crimsonId, crimsonId, lurrieId, smithId };
            foreach (int id in ids) f.Hand(id);
            if (state == "lost Crimson") f.Pay(f.Bot.Hand.First(c => c.Id == crimsonId), CardLocation.Removed);
            if (state == "lost Engraver") f.Pay(f.Bot.Hand.Single(c => c.Id == smithId), CardLocation.Removed);
            if (state == "no target") f.Add(smithId, CardLocation.Removed);
            if (state == "spent normal" || state == "reset")
            {
                f.Duel.LastSummonPlayer = 0;
                f.AI.OnSummoning();
                if (state == "reset")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
            }
            if (state == "spent Requiem") RecycleRequiem(f);
            if (state == "Droll")
            {
                f.Link(Card(94145021, CardLocation.Hand, 1), -1, true);
                f.End(false);
            }
            bool reverse = state == "reversed";
            int desc = C.Tract * 16;
            var menu = new MainPhase();
            if (state != "no offer" && state != "no target" && state != "Droll")
                Fixture.Offer(menu, tract, state == "unknown effect" ? -1 : state == "wrong offset" ? desc + 1 : desc);
            var normals = f.Bot.Hand.Where(c => c.Id == crimsonId || c.Id == lurrieId && state != "no Lurrie offer").ToList();
            if (reverse) normals.Reverse();
            if (state != "spent normal")
            {
                foreach (var card in normals)
                {
                    card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.Count;
                    menu.SummonableCards.Add(card);
                }
            }
            bool reserve = ReservesCrimson(f, menu);
            bool open = state == "stock" || reverse || state == "Engraver first" || state == "Lurrie first" ||
                state == "fallback" || state == "Ash" || state == "reset";
            if (!open)
            {
                Check(!reserve && !f.AI.HaveSelectedCards(), "Keep the available Normal without a live Tract line in " + state);
                if (state == "no offer")
                    Check(f.Select(menu) == normals.Single(c => c.Id == lurrieId), "Normal Lurrie when Tract is absent");
                continue;
            }

            if (state == "fallback") StartColdTract(f, tract, menu);
            else
            {
                Check(f.Select(menu) == tract && reserve && !f.AI.HaveSelectedCards(),
                    "Activate Tract before Normal Lurrie with both Crimson and one Engraver in " + state);
                f.Pay(tract, CardLocation.SpellZone);
                f.Bot.SpellZone[tract.Sequence = 2] = tract;
                f.Link(tract, desc, false);
            }
            bool interrupted = state == "Ash";
            if (interrupted)
            {
                var ash = Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1);
                f.Link(ash, -1, true);
                ash.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(ash);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
            }
            else
            {
                f.Duel.SolvingChainIndex = 1;
                var target = Card(smithId, CardLocation.Deck, 0);
                Check(f.AI.OnSelectCard(new[] { target }, 1, 1, HintMsg.AddToHand, false).Single() == target,
                    "Take the only remaining LIGHT Fiend in " + state);
                var added = f.Hand(target.Id);
                f.AI.OnMove(added, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
                var hand = f.Bot.Hand.ToList();
                var shuffled = new[] { smithId, lurrieId, crimsonId, smithId, crimsonId };
                for (int i = 0; i < shuffled.Length; ++i)
                {
                    hand[i].SetId(shuffled[i]);
                    Fixture.RefreshStats(hand[i]);
                }
                if (reverse) hand.Reverse();
                var cost = f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single();
                Check(hand.Contains(cost) && cost.Id == smithId, "Discard one shuffled Engraver instead of Lurrie in " + state);
                f.Pay(cost, CardLocation.Grave);
                f.End(false);
            }
            f.Pay(tract, CardLocation.Grave);
            var lurrie = f.Bot.Hand.Single(c => c.Id == lurrieId);
            var next = Activate(tract, desc + 1);
            var offered = f.Bot.Hand.Where(c => c.Id == crimsonId || c.Id == lurrieId).ToList();
            if (reverse) offered.Reverse();
            foreach (var card in offered)
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = next.SummonableCards.Count;
                next.SummonableCards.Add(card);
            }
            Check(f.Bot.Hand.Count == 4 && f.Bot.HasInDeck(smithId) == interrupted &&
                f.Bot.HasInGraveyard(smithId) != interrupted && Slots(f, "Normals") == 1 && !f.AI.HaveSelectedCards() &&
                f.Select(next) == lurrie, "Normal Lurrie with the observed Engraver count in " + state);
            f.Pay(lurrie, CardLocation.MonsterZone);
            f.Bot.MonsterZone[lurrie.Sequence = 2] = lurrie;
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            Check(f.Select(Activate(tract, desc + 1), C.FiendsmithsRequiem) == f.Extra(C.FiendsmithsRequiem) &&
                f.AI.OnSelectCard(new[] { lurrie }, 1, 1, HintMsg.LinkMaterial, true).Single() == lurrie &&
                Slots(f, "Normals") == 0, "Link the Normal Summoned Lurrie into Requiem in " + state);
            f.AI.CleanSelectMaterials();
            f.Pay(lurrie, CardLocation.Grave);
            var req = SmithBody(f, C.FiendsmithsRequiem, 6);
            Check(f.AI.OnSelectChain(new[] { req }, new[] { req.Id * 16 }, new[] { false }, 128) == 0,
                "Use the offered Requiem after Normal Lurrie in " + state);
            f.Link(req, req.Id * 16, false);
            f.Pay(req, CardLocation.Grave);
            f.Duel.SolvingChainIndex = 1;
            var offers = f.Bot.Hand.ToList();
            if (interrupted) offers.Insert(0, Card(smithId, CardLocation.Deck, 0));
            if (reverse) offers.Reverse();
            var chosen = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
            Check(offers.Contains(chosen) && f.Bot.Hand.Contains(chosen) && chosen.Id == crimsonId,
                "Choose one held Crimson for Requiem after Normal Lurrie in " + state);
            f.End(false);
        }
    }

    private static void TractNormal()
    {
        foreach (string state in new[] { "stock", "reversed", "Engraver opener", "both drawn", "no link", "no offer",
            "no Sprind", "negated Lurrie", "negated Requiem", "negated send", "negated Engraver" })
        {
            var f = new Fixture();
            UnknownHand(f);
            bool both = state == "both drawn";
            bool opener = state == "Engraver opener";
            bool reverse = state == "reversed";
            var tract = f.Hand(C.Tract);
            var lurrie = f.Hand(C.Lurrie);
            f.Add(C.FiendsmithEngraver, opener ? CardLocation.Grave : CardLocation.Hand);
            f.Hand(both ? C.FiendsmithEngraver : opener ? C.AshBlossomJoyousSpring : C.EffectVeiler);
            if (opener) f.Hand(C.InfiniteImpermanence);
            f.Hand(C.CalledByTheGrave);

            // Tract resolves after either opening. With both Engravers drawn, pay one to keep Lurrie.
            Check(f.Select(Activate(tract, C.Tract * 16)) == tract, "Use Tract with a drawn Lurrie in " + state);
            f.Pay(tract, CardLocation.SpellZone);
            f.Bot.SpellZone[tract.Sequence = 2] = tract;
            f.Link(tract, C.Tract * 16, true);
            var search = new[] { C.LacrimaTheCrimsonTears, C.FiendsmithEngraver }
                .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
            if (reverse) search.Reverse();
            var chosen = f.AI.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single();
            Check(search.Contains(chosen) && chosen.Id == C.LacrimaTheCrimsonTears, "Add Crimson alongside Lurrie");
            var held = f.Hand(chosen.Id);
            f.AI.OnMove(held, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            var hand = f.Bot.Hand.ToList();
            if (reverse) hand.Reverse();
            var discard = f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single();
            Check(hand.Contains(discard) && (both ? discard.Id == C.FiendsmithEngraver : discard == lurrie),
                "Choose the Tract discard from the offered hand in " + state);
            f.Pay(discard, CardLocation.Grave);
            f.End(false);
            f.Pay(tract, CardLocation.Grave);
            if (both)
            {
                var summon = Activate(tract, C.Tract * 16 + 1);
                summon.SummonableCards.Add(held);
                summon.SummonableCards.Add(lurrie);
                lurrie.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
                Check(f.Select(summon) == lurrie, "With no Deck Engraver, keep the Lurrie Normal Summon");
                f.Pay(lurrie, CardLocation.MonsterZone);
                f.Bot.MonsterZone[lurrie.Sequence = 2] = lurrie;
                f.Duel.LastSummonPlayer = 0;
                f.AI.OnSummoning();
            }
            else
            {
                f.Link(lurrie, C.Lurrie * 16, true);
                if (state != "negated Lurrie") Revive(f, lurrie, 2, CardPosition.FaceUpAttack);
                f.End(state == "negated Lurrie");
            }

            if (state == "no link") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
            if (state == "no Sprind") f.Add(C.Sprind, CardLocation.Removed);
            bool link = state != "no link" && state != "no offer" && state != "negated Lurrie";
            var menu = Activate(tract, C.Tract * 16 + 1);
            if (!both)
            {
                var monsters = f.Bot.Hand.Where(c => c.IsMonster() && (c.Level < 5 || f.Bot.GetMonsterCount() > 0));
                foreach (var card in reverse ? monsters.Reverse() : monsters) menu.SummonableCards.Add(card);
                foreach (var card in menu.SummonableCards)
                    card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.IndexOf(card);
            }
            var action = f.Select(menu, link ? new[] { C.FiendsmithsRequiem } : new int[0]);
            bool use = link && state != "no Sprind";
            Check(action == (use ? f.Extra(C.FiendsmithsRequiem) : held),
                "Evaluate Requiem before Normal Crimson after Tract in " + state);
            if (!use)
            {
                Check(!f.AI.HaveSelectedCards(), "Declining Requiem leaves no material selection");
                continue;
            }
            Check(f.AI.OnSelectCard(new[] { lurrie }, 1, 1, HintMsg.LinkMaterial, true).Single() == lurrie,
                "Pay only the offered Lurrie for Requiem");
            f.AI.CleanSelectMaterials();
            f.Pay(lurrie, CardLocation.Grave);
            var req = SmithBody(f, C.FiendsmithsRequiem, 6);
            Check(f.AI.OnSelectChain(new[] { req }, new[] { req.Id * 16 }, new[] { false }, 128) == 0,
                "Use Requiem on summon after Tract");
            f.Link(req, req.Id * 16, false);
            f.Pay(req, CardLocation.Grave);
            if (state == "negated Requiem")
            {
                f.End(true);
                var recovery = Activate(tract, C.Tract * 16 + 1);
                recovery.SummonableCards.Add(held);
                held.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 0;
                Check(f.Bot.Graveyard.Contains(req) && f.Select(recovery) == held, "Use the saved Normal after the tribute is negated");
                continue;
            }
            f.Duel.SolvingChainIndex = 1;
            var target = Card(held.Id, CardLocation.Deck, 0);
            var offers = new[] { target, held }.ToList();
            if (!both) offers.Insert(1, Card(C.FiendsmithEngraver, CardLocation.Deck, 0));
            offers.AddRange(f.Bot.Hand.Where(c => c.Id == C.FiendsmithEngraver));
            if (reverse) offers.Reverse();
            var pick = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
            Check(offers.Contains(pick) && pick.Id == held.Id, "Summon an offered Crimson after Tract");
            if (pick == held) f.Pay(held, CardLocation.MonsterZone);
            var crimson = pick == held ? held : f.Add(held.Id, CardLocation.MonsterZone, 2);
            f.Bot.MonsterZone[crimson.Sequence = 2] = crimson;
            if (pick == target) f.AI.OnMove(crimson, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
            f.End(false);
            if (!both)
            {
                Check(f.AI.OnSelectEffectYn(crimson, crimson.Id * 16), "Use Crimson's send after Requiem");
                f.Link(crimson, crimson.Id * 16, true);
                if (state == "negated send")
                {
                    f.End(true);
                    Check(!f.Bot.HasInGraveyard(C.FiendsmithEngraver) && f.Bot.HasInDeck(C.FiendsmithEngraver), "Keep Engraver in Deck on negation");
                    continue;
                }
                var targetSmith = Card(C.FiendsmithEngraver, CardLocation.Deck, 0);
                Check(f.AI.OnSelectCard(new[] { targetSmith }, 1, 1, HintMsg.ToGrave, false).Single() == targetSmith,
                    "Send the remaining Deck Engraver");
                var sent = f.Add(C.FiendsmithEngraver, CardLocation.Grave);
                f.AI.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
                f.End(false);
            }
            var revive = Activate(tract, C.Tract * 16 + 1);
            Fixture.Offer(revive, req, req.Id * 16 + 1);
            foreach (var smith in f.Bot.Graveyard.Where(c => c.Id == C.FiendsmithEngraver))
                Fixture.Offer(revive, smith, C.FiendsmithEngraver * 16 + 2);
            var chosenSmith = f.Select(revive);
            Check(chosenSmith != null && chosenSmith.Id == C.FiendsmithEngraver && f.Bot.Graveyard.Contains(chosenSmith),
                "Take a live grave Engraver after Tract");
            f.Link(chosenSmith, C.FiendsmithEngraver * 16 + 2, false);
            var costs = f.Bot.Graveyard.Where(c => c == lurrie || c == req || c.Id == C.FiendsmithEngraver && c != chosenSmith).Reverse().ToArray();
            Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.ToDeck, false).Single() == lurrie && !f.AI.HaveSelectedCards(),
                "Return Lurrie and keep Requiem for Sequence");
            f.Pay(lurrie, CardLocation.Deck);
            if (state != "negated Engraver")
            {
                f.Duel.SolvingChainIndex = 1;
                Revive(f, chosenSmith, 1, CardPosition.FaceUpAttack);
            }
            f.End(state == "negated Engraver");
            Check(Slots(f, "Normals") == (both ? 0 : 1), "Account for the remaining Normal Summon after Tract in " + state);
            if (both)
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                Check(Slots(f, "Normals") == 1 && !f.AI.HaveSelectedCards(), "Restore the Normal Summon on a new turn");
            }
            if (state == "negated Engraver")
                Check(f.Bot.Graveyard.Contains(chosenSmith) && f.Bot.HasInDeck(C.Lurrie), "The Lurrie cost stays paid");
        }
    }

    private static ClientCard TractRevival(Fixture f, string state)
    {
        if (state != "no Tract") f.Add(C.Tract, CardLocation.Grave);
        // Engraver paid Lurrie earlier and was shuffled back by Sequence.
        if (state != "unspent")
        {
            var smith = f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            var lurrie = f.Add(C.Lurrie, CardLocation.Grave);
            f.Link(smith, smith.Id * 16 + 2, false);
            f.Pay(lurrie, CardLocation.Deck);
            f.Duel.SolvingChainIndex = 1;
            Revive(f, smith, 1, CardPosition.FaceUpAttack);
            f.End(false);
            f.Pay(smith, CardLocation.Grave);
            f.Pay(smith, CardLocation.Deck);
        }
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
        }
        if (state != "no Crimson") f.Add(C.LacrimaTheCrimsonTears, CardLocation.MonsterZone, 1);
        if (state != "no Sprind") SmithBody(f, C.Sprind, 6);
        f.Add(C.FiendsmithsLacrima, CardLocation.Removed);
        if (state != "no Crystal")
            f.Add(C.Crystal, CardLocation.MonsterZone, 3).Position = (int)CardPosition.FaceUpDefence;
        return f.Add(C.Nepyrim, CardLocation.Grave);
    }

    private static void TractKeepAsh()
    {
        foreach (string state in new[] { "stock", "reversed", "Veiler", "Duster", "no spare", "no Tract", "unspent",
            "no Crimson", "no Sprind", "no Crystal", "unknown effect", "Called", "other chain", "negated", "reset" })
        {
            var f = new Fixture();
            var ash = f.Hand(C.AshBlossomJoyousSpring);
            f.Hand(C.CalledByTheGrave);
            var cheaper = f.Hand(state == "Veiler" ? C.EffectVeiler : state == "Duster" ? C.HarpiesFeatherDuster : C.InfiniteImpermanence);
            var spare = f.Hand(C.FiendsmithEngraver);
            if (state == "no spare") f.Pay(spare, CardLocation.Removed);
            var nep = TractRevival(f, state);
            int desc = state == "unknown effect" ? -1 : C.Nepyrim * 16 + 2;
            Check(f.AI.OnSelectEffectYn(nep, desc), "Accept Nepyrim after the Crystal send in " + state);
            f.Link(nep, desc, true);
            if (state == "negated")
            {
                f.End(true);
                Check(f.Bot.Hand.Contains(ash) && f.Bot.Hand.Contains(spare) && !f.AI.HaveSelectedCards(),
                    "A negated Nepyrim sends no card");
                continue;
            }
            if (state == "Called" || state == "other chain")
            {
                var target = f.Add(state == "Called" ? ash.Id : C.MaxxC, CardLocation.Grave);
                f.Link(Card(C.CalledByTheGrave, CardLocation.SpellZone, 1), C.CalledByTheGrave * 16, true);
                f.Pay(target, CardLocation.Removed);
                f.AI.OnChainSolved(2);
                f.Duel.SolvingChainIndex = 1;
            }
            var options = f.Bot.Hand.ToList();
            if (state == "reversed") options.Reverse();
            var selected = f.AI.OnSelectCard(options, 1, 1, HintMsg.ToGrave, false).Single();
            var expected = state == "stock" || state == "reversed" || state == "other chain" ? spare :
                state == "Veiler" || state == "Duster" ? cheaper : ash;
            Check(selected == expected && !f.AI.HaveSelectedCards(),
                "Choose the hand card for Nepyrim after Tract in " + state);
            f.Pay(selected, CardLocation.Grave);
            Revive(f, nep, 2, CardPosition.FaceUpAttack);
            f.End(false, 1);
            if (selected == spare)
                Check(f.Bot.Hand.Contains(ash) && f.Bot.Graveyard.Contains(spare) &&
                    f.AI.OnSelectEffectYn(nep, C.Nepyrim * 16), "Keep Ash live and take Nepyrim's search");
        }
    }

    private static void TractKeepCalled()
    {
        foreach (string state in new[] { "stock", "reversed", "shuffled", "no Engraver", "no spare Crimson",
            "no spare", "no Called", "Veiler", "Duster", "Ash", "Ash without Engraver", "no Tract", "unspent",
            "no Crimson", "no Sprind", "no Crystal", "unknown effect", "negated", "reset" })
        {
            var f = new Fixture();
            var nep = TractRevival(f, state);
            // After Sequence returned Engraver, revived Crimson sent it back to the GY.
            f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            var first = f.Hand(state == "no Called" ? C.InfiniteImpermanence : C.CalledByTheGrave);
            if (state != "no spare" && state != "no spare Crimson") f.Hand(C.LacrimaTheCrimsonTears);
            if (state != "no spare" && state != "no Engraver" && state != "Ash without Engraver")
                f.Hand(C.FiendsmithEngraver);
            if (state == "no Engraver" || state == "no spare Crimson")
            {
                f.Hand(C.InfiniteImpermanence);
                f.Hand(C.InfiniteImpermanence);
            }
            if (state == "shuffled")
            {
                first.SetId(C.FiendsmithEngraver);
                f.Bot.Hand[1].SetId(C.CalledByTheGrave);
                f.Bot.Hand[2].SetId(C.LacrimaTheCrimsonTears);
                foreach (var card in f.Bot.Hand) Fixture.RefreshStats(card);
            }
            ClientCard priority = null;
            if (state == "Duster") priority = f.Hand(C.HarpiesFeatherDuster);
            if (state == "Veiler") priority = f.Hand(C.EffectVeiler);
            if (state == "Ash" || state == "Ash without Engraver") priority = f.Hand(C.AshBlossomJoyousSpring);

            int desc = state == "unknown effect" ? -1 : C.Nepyrim * 16 + 2;
            Check(f.AI.OnSelectEffectYn(nep, desc), "Accept Nepyrim with a spare Fiendsmith in " + state);
            f.Link(nep, desc, true);
            if (state == "negated")
            {
                f.End(true);
                Check(f.Bot.Hand.Count == 3 && f.Bot.Graveyard.Contains(nep) && !f.AI.HaveSelectedCards(),
                    "A negated revival sends neither Called nor a Fiendsmith");
                continue;
            }

            var options = f.Bot.Hand.ToList();
            if (state == "reversed") options.Reverse();
            var picked = f.AI.OnSelectCard(options, 1, 1, HintMsg.ToGrave, false).Single();
            bool crimson = state == "stock" || state == "reversed" || state == "shuffled" || state == "no Engraver";
            bool engraver = state == "no spare Crimson" || state == "Ash";
            var expected = crimson ? options.Single(c => c.Id == C.LacrimaTheCrimsonTears) :
                engraver ? options.Single(c => c.Id == C.FiendsmithEngraver) : priority ?? first;
            Check(picked == expected && !f.AI.HaveSelectedCards(), "Select the offered Nepyrim send in " + state);
            f.Pay(picked, CardLocation.Grave);
            Revive(f, nep, 2, CardPosition.FaceUpAttack);
            f.End(false);
            if (crimson || engraver)
                Check(f.Bot.Graveyard.Contains(picked) && f.Bot.HasInHand(C.CalledByTheGrave) &&
                    f.AI.OnSelectEffectYn(nep, C.Nepyrim * 16), "Keep Called and take Nepyrim's search in " + state);
        }
    }

    private static void LittleKnightMirror()
    {
        foreach (string state in new[] { "stock", "reversed", "six", "four", "no S:P offer", "disabled",
            "Raigeki", "negated", "reset" })
        {
            var f = new Fixture();
            f.OpponentMain();
            if (state == "four") f.Duel.Turn = 4;
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 0);
            var rose = f.Add(C.Rose, CardLocation.MonsterZone, 1);
            var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 3);
            caesar.RawOverlays.Add(C.FiendsmithEngraver);
            caesar.RawOverlays.Add(C.FiendsmithsLacrima);
            var little = f.Add(C.LittleKnight, CardLocation.MonsterZone, 6);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(little, 1, null);
            if (state == "six") f.Add(C.Nepyrim, CardLocation.MonsterZone, 4);
            var called = f.Add(C.CalledByTheGrave, CardLocation.SpellZone, 1);
            var imperm = f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 3);
            called.Position = imperm.Position = (int)CardPosition.FaceDownDefence;
            if (state != "four") f.Add(C.Brilliant, CardLocation.SpellZone, 2);
            var first = f.Add(C.Hollow, CardLocation.Grave);
            var costs = new[] { f.Add(C.Dispersion, CardLocation.Grave), f.Add(C.Dispersion, CardLocation.Grave) };
            var second = f.Add(C.Hollow, CardLocation.Grave);
            var threat = f.Enemy.SpellZone[2] = Card(state == "Raigeki" ? C.Raigeki : C.MindMirrorForce, CardLocation.SpellZone, 1);
            threat.Sequence = 2;
            if (state != "Raigeki")
            {
                var fusion = f.Hand(C.Fusion);
                f.Link(shadow, C.Shadow * 16, false);
                f.Pay(fusion, CardLocation.Grave);
            }
            f.Link(threat, threat.Id * 16, false);
            var offers = new[] { first, second }.ToList();
            if (state != "no S:P offer") offers.Add(little);
            if (state == "reversed") offers.Reverse();
            int choice = f.AI.OnSelectChain(offers, offers.Select(c => c.Id * 16 + 1).ToArray(), new bool[offers.Count], 0);
            bool negate = state == "four" || state == "Raigeki";
            bool skip = state == "no S:P offer" || state == "disabled";
            Check(choice == (negate ? offers.IndexOf(first) : skip ? -1 : offers.IndexOf(little)),
                "Choose a live response to the board wipe in " + state);
            if (negate)
            {
                Check(f.AI.OnSelectCard(costs, 2, 2, HintMsg.Remove, false).Distinct().Count() == 2,
                    "Use both offered costs for a live Hollowcore in " + state);
                continue;
            }
            if (skip)
            {
                Check(!f.AI.HaveSelectedCards(), "Do not spend Hollowcore on the protected Mirror");
                continue;
            }

            f.Link(little, C.LittleKnight * 16 + 1, false);
            var targets = f.Bot.GetFaceupMonsters().ToList();
            if (state == "reversed") targets.Reverse();
            foreach (var expected in new[] { rose, shadow })
            {
                var selected = f.AI.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single();
                Check(selected == expected && targets.Remove(selected), "Protect the offered " + expected.Name + " with S:P");
                f.Duel.CurrentChainInfo.Last().Targets.Add(selected);
                if (state == "reset") break;
            }
            if (state == "reset" || state == "negated")
            {
                if (state == "reset") f.FinishChain();
                else f.End(true);
                Check(!f.AI.HaveSelectedCards() && f.Bot.Graveyard.Contains(first) && f.Bot.Graveyard.Contains(second),
                    "Retire S:P targets and retain both Hollowcores after " + state);
                continue;
            }
            Check(!f.AI.HaveSelectedCards(), "Both S:P prompts consumed their selections");
            f.Duel.SolvingChainIndex = 3;
            f.Pay(rose, CardLocation.Removed);
            f.Pay(shadow, CardLocation.Removed);
            f.AI.OnChainSolved(3);
            f.Duel.SolvingChainIndex = 2;
            foreach (var card in f.Bot.GetFaceupMonsters().Where(c => c != little).ToArray()) f.Pay(card, CardLocation.Grave);
            f.Pay(f.Bot.SpellZone[2], CardLocation.Grave);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            Check(f.AI.OnSelectCard(new[] { threat, little, called, imperm }, 1, 1, HintMsg.Destroy, false).Single() == threat,
                "Preserve the surviving S:P and sets on Shadow's original link");
            f.End(false, 1);
        }
    }

    private static void QuartzRevival()
    {
        foreach (string state in new[] { "stock", "reversed", "shuffled", "Garnet", "no spare", "no offer",
            "negated revival", "negated Quartz", "lost send", "unknown effect", "reset" })
        {
            var f = new Fixture();
            var duster = f.Hand(state == "Garnet" ? C.Garnet : C.HarpiesFeatherDuster);
            f.Hand(C.AshBlossomJoyousSpring);
            f.Hand(C.CalledByTheGrave);
            f.Hand(C.InfiniteImpermanence);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            int spell = C.Dispersion * 16;
            var search = f.Add(C.Dispersion, CardLocation.SpellZone, 2);
            Check(f.AI.OnSelectOption(new[] { spell + 1, spell + 2 }) == 1, "Use Dispersion's search before the Fusion");
            f.Link(search, spell, true);
            f.End(false);
            f.Pay(search, CardLocation.Grave);
            f.Add(C.Armadillo, CardLocation.MonsterZone, 1);
            f.Add(C.Fusion, CardLocation.Grave);
            var old = f.Add(C.Nepyrim, CardLocation.Grave, 2);
            if (state == "no spare") f.Pay(old, CardLocation.Removed);
            var hollow = f.Add(C.Hollow, CardLocation.Grave, 3);
            SmithBody(f, C.Phantom, 6);
            var fusion = f.Add(C.Dispersion, CardLocation.SpellZone, 2);
            Check(f.AI.OnSelectOption(new[] { spell + 2, spell + 1 }) == 1, "Fuse with the second Dispersion");
            f.Link(fusion, spell, true);
            var fresh = f.Add(C.Nepyrim, CardLocation.Grave, 4);
            var quartz = f.Add(C.Quartz, CardLocation.Grave, 5);
            SmithBody(f, C.Seraphinite, 3);
            f.End(false);
            f.Pay(fusion, CardLocation.Grave);

            int desc = C.Nepyrim * 16 + 2;
            var triggers = new[] { quartz, fresh };
            if (state == "reversed") Array.Reverse(triggers);
            int index = f.AI.OnSelectChain(triggers, triggers.Select(c => c == fresh ? desc : 0).ToArray(), new bool[2], 8421504);
            Check(index == Array.IndexOf(triggers, fresh), "Start the revival before Quartz");
            f.Link(fresh, state == "unknown effect" ? -1 : desc, false);
            Check(f.AI.OnSelectChain(new[] { quartz }, new[] { 0 }, new bool[1], 0) == 0, "Add grave Quartz as chain link two");
            f.Link(quartz, 0, true);
            if (state == "negated revival") f.Duel.NegatedChainIndexList.Add(1);
            if (state == "negated Quartz") f.Duel.NegatedChainIndexList.Add(2);
            else
            {
                var pool = new[] { fresh, hollow }.ToList();
                if (state != "no spare" && state != "no offer") pool.Add(old);
                if (state == "reversed") pool.Reverse();
                var pick = f.AI.OnSelectCard(pool, 1, 1, HintMsg.AddToHand, false).Single();
                bool use = state == "stock" || state == "reversed" || state == "shuffled" || state == "lost send" || state == "reset";
                Check(pick == (use ? old : fresh) && !f.AI.HaveSelectedCards(), "Choose the correct Nepyrim for Quartz in " + state);
                f.Pay(pick, CardLocation.Hand);
            }
            f.AI.OnChainSolved(2);
            if (state == "negated revival")
            {
                f.End(true, 1);
                Check(f.Bot.Hand.Contains(fresh) && f.Bot.Hand.Contains(duster), "A negated revival sends no hand card");
                continue;
            }
            if (state == "reset")
            {
                f.FinishChain();
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.Link(fresh, desc, true);
            }
            f.Duel.SolvingChainIndex = 1;
            if (state == "shuffled")
            {
                duster.SetId(C.Nepyrim);
                old.SetId(C.HarpiesFeatherDuster);
            }
            var hand = f.Bot.Hand.ToList();
            if (state == "lost send") hand.Remove(old);
            if (state == "reversed") hand.Reverse();
            var sent = f.AI.OnSelectCard(hand, 1, 1, HintMsg.ToGrave, false).Single();
            Check(sent == (state == "stock" || state == "reversed" ? old : duster) && !f.AI.HaveSelectedCards(),
                "Pay the offered hand card for the original revival in " + state);
            f.Pay(sent, CardLocation.Grave);
            if (f.Bot.Graveyard.Contains(fresh)) Revive(f, fresh, 2, CardPosition.FaceUpAttack);
            f.End(false, 1);
            if (state == "stock" || state == "reversed" || state == "shuffled")
                Check(f.Bot.MonsterZone[2] == fresh && sent.Id == C.Nepyrim && f.Bot.HasInHand(C.HarpiesFeatherDuster),
                    "Revive the fusion material and retain Duster");
        }
    }

    private static object ObserveTable(Fixture f)
    {
        return typeof(GemKnightExecutor).GetMethod("ReadTable",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Invoke(f.AI.Executor, null);
    }

    private static int Slots(Fixture f, string name)
    {
        var table = ObserveTable(f);
        return (int)table.GetType().GetField(name).GetValue(table);
    }

    private static void ZoneAnnouncements()
    {
        const int shangri = 73542331;
        var f = new Fixture();
        var xyz = f.Threat(shangri);
        f.AI.OnHintZone(1, Zones.z2 << 16);
        f.Link(xyz, shangri * 16, true);
        f.End(true);
        Check(Slots(f, "Space") == 5, "A negated Shangri-Ira effect does not consume an announced zone");
        f.AI.OnHintZone(1, Zones.z2 << 16);
        f.Link(xyz, shangri * 16, true);
        f.End(false);
        Check(Slots(f, "Space") == 4 && Slots(f, "FreeSpells") == 5,
            "Track a public monster zone lock against the right player");
        f.AI.OnHintZone(1, 512 << 16);
        f.Link(xyz, shangri * 16, true);
        f.End(false);
        Check(Slots(f, "Space") == 4 && Slots(f, "FreeSpells") == 4,
            "Accumulate a spell zone lock without forgetting the first one");
        int old = xyz.Position;
        xyz.Position = (int)CardPosition.FaceDownDefence;
        f.AI.OnPosChange(xyz, old, xyz.Position);
        Check(Slots(f, "Space") == 5 && Slots(f, "FreeSpells") == 5,
            "Turning the lock source face-down releases both zones");
    }

    private static void SeraphiniteNormal()
    {
        var f = new Fixture();
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        var seraphinite = f.Add(C.Seraphinite, CardLocation.MonsterZone, 0);
        foreach (int disabled in new[] { 0, 1 })
        {
            typeof(ClientCard).GetProperty("Disabled").SetValue(seraphinite, disabled, null);
            var table = ObserveTable(f);
            bool canNormal = (bool)table.GetType().GetProperty("CanNormal").GetValue(table, null);
            Check(canNormal == (disabled == 0), "Spend a Seraphinite extra normal only while its effect applies");
        }
    }

    private static void LittleKnightReplay()
    {
        foreach (bool negated in new[] { false, true })
        {
            var f = new Fixture();
            var little = f.Add(C.LittleKnight, CardLocation.MonsterZone, 5);
            var rose = f.Add(C.Rose, CardLocation.MonsterZone, 1);
            f.Enemy.Graveyard.Add(Card(89631139, CardLocation.Grave, 1));
            f.Link(little, C.LittleKnight * 16, true);
            f.End(negated);
            f.Bot.BattlingMonster = rose;
            Check(f.AI.OnSelectBattleReplay() == negated,
                "S:P field-wide direct attack restriction depends on successful resolution");
        }
    }

    private static Fixture AfterAccusation(int opponent, bool noLight = false, bool banish = false)
    {
        // Turn four after Phantom returned Nepyrim and Lazuli, then Lady fell in battle.
        var f = new Fixture();
        f.Duel.Turn = 4;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Bot.LifePoints = 6700;
        f.Enemy.LifePoints = 6350;
        f.Threat(opponent);
        f.Enemy.Graveyard.Add(Card(72270339, CardLocation.Grave, 1)); // Diabellstar
        var trap = f.Enemy.SpellZone[0] = Card(0, CardLocation.SpellZone, 1);
        trap.Position = (int)CardPosition.FaceDownDefence;
        var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 6);
        typeof(ClientCard).GetProperty("LinkMarker").SetValue(phantom, phantom.Data.LinkMarker, null);
        f.Add(C.Rose, CardLocation.Grave);
        f.Add(C.InfiniteImpermanence, CardLocation.Grave);
        f.Add(C.InfiniteImpermanence, CardLocation.Grave);
        if (noLight)
        {
            f.Add(C.AshBlossomJoyousSpring, CardLocation.Grave); // Stopped Maxx "C".
            f.Hand(C.AshBlossomJoyousSpring);
        }
        else
        {
            f.Hand(C.EffectVeiler);
            f.Hand(C.EffectVeiler);
        }
        var held = f.Hand(C.Dispersion);
        var arm = f.Add(C.Armadillo, CardLocation.MonsterZone, 2);
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        f.Link(arm, C.Armadillo * 16, true);
        var hollow = f.Hand(C.Hollow);
        f.End(false);
        var fusion = f.Add(C.Fusion, CardLocation.Grave);
        f.AI.OnMove(fusion, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        f.Link(hollow, C.Hollow * 16, true);
        f.Pay(hollow, CardLocation.MonsterZone);
        hollow.Position = (int)CardPosition.FaceUpDefence;
        f.Bot.MonsterZone[hollow.Sequence = 1] = hollow;
        f.End(false);
        var before = Activate(held, C.Dispersion * 16);
        Fixture.Offer(before, fusion, C.Fusion * 16 + 1);
        before.CanBattlePhase = true;
        Check(f.Select(before, C.LittleKnight, C.Masquerena, C.MoonOfTheClosedHeaven) == held &&
            f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 0,
            "Prefer the live Dispersion Deck Fusion to S:P before the interruption");
        f.Pay(held, CardLocation.SpellZone);
        f.Bot.SpellZone[held.Sequence = 1] = held;
        f.Link(held, C.Dispersion * 16, false);
        trap.SetId(78114463);
        trap.Position = (int)CardPosition.FaceUpAttack;
        f.Enemy.LifePoints -= banish ? 3000 : 1500;
        f.Link(trap, trap.Id * 16, true);
        f.Pay(held, banish ? CardLocation.Removed : CardLocation.Grave);
        if (banish)
        {
            // Solemn's second option also banishes the other two copies from the Deck.
            f.Add(C.Dispersion, CardLocation.Removed);
            f.Add(C.Dispersion, CardLocation.Removed);
        }
        f.AI.OnChainSolved(2);
        f.End(true, 1);
        f.Enemy.SpellZone[0] = null;
        trap.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(trap);
        return f;
    }

    private static void LittleKnightGuards()
    {
        foreach (string state in new[] { "2500", "2900", "Chaos MAX", "Iron Wall", "Maxx C", "two monsters", "no offer" })
        {
            var f = AfterAccusation(state == "2500" ? 46986414 : state == "2900" ? 32626733 :
                state == "Chaos MAX" ? 55410871 : 38331244);
            if (state == "Iron Wall") f.Enemy.SpellZone[0] = Card(30459350, CardLocation.SpellZone, 1);
            if (state == "Maxx C")
            {
                f.Link(Card(C.MaxxC, CardLocation.Hand, 1), C.MaxxC * 16, true);
                f.End(false);
            }
            if (state == "two monsters") f.Threat(89631139, 2);
            var menu = new MainPhase { CanBattlePhase = true };
            if (state != "Iron Wall")
                Fixture.Offer(menu, f.Bot.Graveyard.Single(c => c.Id == C.Fusion), C.Fusion * 16 + 1);
            var links = new[] { C.Masquerena, C.MoonOfTheClosedHeaven, C.LittleKnight };
            if (state == "no offer")
            {
                f.Add(C.LittleKnight, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
                f.Add(C.MoonOfTheClosedHeaven, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            }
            Check(f.Select(menu, links.Where(id => f.Bot.HasInExtra(id)).ToArray()) == null &&
                !f.AI.HaveSelectedCards(), "Decline the S:P fallback with " + state);
        }
    }

    private static void LittleKnightAfterAccusation()
    {
        foreach (bool late in new[] { false, true })
        {
            var f = AfterAccusation(38331244); // Akasuna the Battle Ashtra, 3000 ATK
            // Moon is still offered, but its Fiendsmith continuation is missing.
            f.Add(C.FiendsmithsRequiem, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            if (late)
            {
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
            }
            var phantom = f.Bot.MonsterZone[6];
            var arm = f.Bot.MonsterZone[2];
            var hollow = f.Bot.MonsterZone[1];
            var lady = f.Bot.Graveyard.Single(c => c.Id == C.Rose);
            var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
            var menu = Activate(fusion, C.Fusion * 16 + 1);
            menu.CanBattlePhase = !late;
            var links = new[] { C.MoonOfTheClosedHeaven, C.Masquerena, C.LittleKnight };
            var bodies = new[] { hollow, arm, phantom }.ToList();
            if (late)
            {
                Array.Reverse(links);
                bodies.Reverse();
            }
            Check(f.Select(menu, links) == f.Extra(C.LittleKnight),
                "Link into S:P after Solemn Accusation stops Dispersion in " + f.Duel.Phase);
            var first = f.AI.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, false).Single();
            bodies.Remove(first);
            var second = f.AI.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, false).Single();
            Check(first != second && first != hollow && second != hollow,
                "Use Phantom to enable the banish and Armadillo to preserve Hollowcore");
            f.AI.CleanSelectMaterials();
            f.Pay(first, CardLocation.Grave);
            f.Pay(second, CardLocation.Grave);
            var little = f.Add(C.LittleKnight, CardLocation.MonsterZone, 6);
            f.Duel.LastSummonedCards.Clear();
            f.Duel.LastSummonedCards.Add(little);
            f.AI.OnSpSummoned();
            var wall = f.Enemy.MonsterZone[0];
            var targets = f.Enemy.Graveyard.Concat(f.Bot.Graveyard).Concat(new[] { hollow, little, wall }).ToList();
            Check(f.AI.OnSelectEffectYn(little, C.LittleKnight * 16) &&
                f.AI.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single() == wall,
                "Target Akasuna ahead of either Graveyard or our own monsters");
            f.Link(little, C.LittleKnight * 16, true);
            f.Duel.CurrentChainInfo.Last().Targets.Add(wall);
            f.Enemy.MonsterZone[0] = null;
            wall.Location = CardLocation.Removed;
            f.Enemy.Banished.Add(wall);
            f.AI.OnMove(wall, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Removed);
            f.End(false);
            if (late) continue;

            var recover = Activate(fusion, C.Fusion * 16 + 1);
            recover.CanBattlePhase = true;
            Check(f.Select(recover) == fusion &&
                f.AI.OnSelectCard(new[] { lady, phantom }, 1, 1, HintMsg.Remove, false).Single() == phantom,
                "Recover Fusion by banishing the spent Phantom");
            f.Pay(phantom, CardLocation.Removed);
            f.Link(fusion, C.Fusion * 16 + 1, true);
            f.Pay(fusion, CardLocation.Hand);
            f.End(false);
            var cast = Activate(fusion, C.Fusion * 16);
            cast.CanBattlePhase = true;
            Check(f.Select(cast) == fusion, "Fuse Hollowcore with a LIGHT from hand");
            f.Pay(fusion, CardLocation.SpellZone);
            f.Bot.SpellZone[fusion.Sequence = 1] = fusion;
            f.Link(fusion, C.Fusion * 16, true);
            var choices = f.Bot.ExtraDeck.Where(c => c.Id == C.Seraphinite).ToList();
            var sera = f.AI.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single();
            var pool = f.Bot.Hand.Concat(new[] { hollow }).ToList();
            var pair = f.AI.OnSelectCard(pool, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Contains(hollow) && pair.Count(c => c.Id == C.EffectVeiler && f.Bot.Hand.Contains(c)) == 1,
                "Use the field Hollowcore and only one of the two offered Veilers");
            foreach (var card in pair) f.Pay(card, CardLocation.Grave);
            f.Bot.ExtraDeck.Remove(sera);
            sera.Location = CardLocation.MonsterZone;
            f.Bot.MonsterZone[sera.Sequence = 2] = sera;
            f.AI.OnMove(sera, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
            f.Pay(fusion, CardLocation.Grave);
            f.End(false);
            f.Bot.BattlingMonster = sera;
            Check(!f.AI.OnSelectBattleReplay() && f.Bot.Hand.Single().Id == C.EffectVeiler,
                "S:P also prevents the newly summoned Seraphinite from attacking directly");
            f.Bot.BattlingMonster = null;
            f.Duel.Turn++;
            f.Duel.Player = 1;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var wipe = f.Enemy.SpellZone[0] = Card(12580477, CardLocation.SpellZone, 1);
            f.Link(wipe, 0, false);
            var dispersion = f.Bot.Graveyard.Single(c => c.Id == C.Dispersion);
            Check(f.AI.OnSelectEffectYn(hollow, C.Hollow * 16 + 1) &&
                !f.AI.OnSelectCard(new[] { fusion, lady, dispersion }, 2, 2, HintMsg.Remove, false).Contains(fusion),
                "Negate Raigeki with Hollowcore, Lady and Dispersion while retaining Fusion");
        }
    }

    private static ClientCard BlockerChoice(Fixture f, bool battle = true)
    {
        var menu = Activate(f.Bot.Graveyard.Single(c => c.Id == C.Fusion), C.Fusion * 16 + 1);
        menu.CanBattlePhase = battle;
        var links = new[] { C.LittleKnight, C.Masquerena, C.MoonOfTheClosedHeaven };
        return f.Select(menu, links.Where(id => f.Bot.HasInExtra(id)).ToArray());
    }

    private static void FiendsmithGuards()
    {
        foreach (string state in new[] { "7350", "7351", "3500 ATK", "no battle", "no Moon", "1000 LP", "held card", "set card" })
        {
            var f = AfterAccusation(state == "3500 ATK" ? 18940556 : 89631139);
            if (state == "7350" || state == "7351") f.Enemy.LifePoints = int.Parse(state);
            if (state == "1000 LP") f.Bot.LifePoints = 1000;
            if (state == "held card") f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
            if (state == "set card")
            {
                f.Enemy.SpellZone[0] = Card(0, CardLocation.SpellZone, 1);
                f.Enemy.SpellZone[0].Position = (int)CardPosition.FaceDownDefence;
            }
            if (state == "no Moon")
                f.Add(C.MoonOfTheClosedHeaven, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            int expected = state == "7350" ? C.MoonOfTheClosedHeaven : C.LittleKnight;
            Check(BlockerChoice(f, state != "no battle") == f.Extra(expected),
                "Choose " + f.Extra(expected).Name + " with " + state);
        }
    }

    private static ClientCard SmithBody(Fixture f, int id, int slot)
    {
        var c = f.Add(id, CardLocation.MonsterZone, slot);
        if (c.HasType(CardType.Link))
            typeof(ClientCard).GetProperty("LinkMarker").SetValue(c, c.Data.LinkMarker, null);
        else
            c.Position = (int)f.AI.OnSelectPosition(id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.AI.OnMove(c, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        f.Duel.LastSummonPlayer = 0;
        f.Duel.LastSummonedCards.Clear();
        f.Duel.LastSummonedCards.Add(c);
        f.AI.OnSpSummoned();
        return c;
    }

    private static void SmithMaterials(Fixture f, ClientCard a, ClientCard b)
    {
        var pool = f.Bot.GetFaceupMonsters().ToList();
        var first = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
        pool.Remove(first);
        var second = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
        Check(first == a && second == b || first == b && second == a, "Link " + a.Name + " with " + b.Name);
        f.AI.CleanSelectMaterials();
        f.Pay(first, CardLocation.Grave);
        f.Pay(second, CardLocation.Grave);
    }

    private static MainPhaseAction CaesarMenu(Fixture f)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (int id in new[] { C.LittleKnight, C.DDDWaveHighKingCaesar, C.Sprind, C.Masquerena })
        {
            var c = f.Extra(id);
            c.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(c);
        }
        return f.AI.OnSelectIdleCmd(menu);
    }

    private static void CrystalSpace()
    {
        foreach (string state in new[] { "stock", "mirrored", "no I:P", "no Sequence offer", "unknown effect",
            "no linked slot", "sealed", "no Engraver", "no Crimson", "no Requiem", "no Lacrima", "no Caesar",
            "disabled", "spent", "reset", "lost offer", "negated" })
        {
            bool mirror = state == "mirrored";
            var f = new Fixture();
            f.Bot.LifePoints = 7000;
            f.Hand(C.InfiniteImpermanence);
            f.Hand(C.Nepyrim);
            f.Hand(C.CalledByTheGrave);
            foreach (int id in new[] { C.AshBlossomJoyousSpring, C.Dispersion, C.Fusion, C.Hollow,
                C.Dispersion, C.Armadillo, C.Nepyrim, C.FiendsmithsRequiem, C.LacrimaTheCrimsonTears, C.FiendsmithEngraver })
                f.Add(id, CardLocation.Grave, f.Bot.Graveyard.Count);
            var fusion = f.Bot.Graveyard[2];
            var requiem = f.Bot.Graveyard[7];
            var crimson = f.Bot.Graveyard[8];
            var engraver = f.Bot.Graveyard[9];
            var crystal = f.Add(C.Crystal, CardLocation.MonsterZone, state == "no linked slot" ? 1 : 2);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            if (mirror) typeof(ClientCard).GetProperty("Alias").SetValue(crystal, C.Nepyrim, null);
            var phantom = SmithBody(f, C.Phantom, mirror ? 5 : 6);
            var lady = SmithBody(f, C.Rose, state == "no linked slot" ? 2 : mirror ? 3 : 1);
            var seraph = SmithBody(f, C.Seraphinite, mirror ? 1 : 3);
            f.AI.OnSummoning();
            var sequence = SmithBody(f, C.FiendsmithsSequence, mirror ? 0 : 4);
            var ip = f.Extra(C.Masquerena);
            int desc = sequence.Id * 16;
            if (state == "no Requiem") f.Pay(requiem, CardLocation.Removed);
            if (state == "no Crimson") f.Pay(crimson, CardLocation.Removed);
            if (state == "no Engraver") f.Pay(engraver, CardLocation.Removed);
            if (state == "no Lacrima") f.Add(C.FiendsmithsLacrima, CardLocation.Removed);
            if (state == "no Caesar") f.Add(C.DDDWaveHighKingCaesar, CardLocation.Removed);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(sequence, 1, null);
            if (state == "sealed")
            {
                var lockSource = f.Threat(73542331);
                f.AI.OnHintZone(1, Zones.z0 << 16);
                f.Link(lockSource, lockSource.Id * 16, true);
                f.End(false);
            }
            if (state == "spent" || state == "reset")
            {
                f.Link(sequence, desc, true);
                f.End(true);
                if (state == "reset")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
            }

            var menu = Activate(fusion, C.Fusion * 16 + 1);
            if (state != "no Sequence offer" && state != "no Lacrima" && state != "sealed")
                Fixture.Offer(menu, sequence, state == "unknown effect" ? -1 : desc);
            var links = new[] { C.Sprind, C.LittleKnight, C.Shadow, C.Masquerena, C.MoonOfTheClosedHeaven };
            if (mirror) Array.Reverse(links);
            if (state == "no I:P") links = links.Where(id => id != C.Masquerena).ToArray();
            var chosen = f.Select(menu, links);
            bool use = state == "stock" || mirror || state == "lost offer" || state == "negated" || state == "reset";
            Check((chosen == ip) == use && (chosen != null || !f.AI.HaveSelectedCards()),
                "Make room for both Fiends before Sequence in " + state);
            if (!use) continue;

            // Phantom points to 2 and Sequence. Only the first is freed by this pair.
            var bodies = new[] { lady, crystal, seraph }.ToList();
            if (mirror) bodies.Reverse();
            var first = f.AI.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, true).Single();
            bodies.Remove(first);
            var second = f.AI.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, true).Single();
            Check((first == crystal && second == seraph || first == seraph && second == crystal) &&
                (phantom.GetLinkedZones() & Zones.z2) != 0, "Spend Crystal Rose and Seraphinite, keeping Lady Rose");
            f.AI.CleanSelectMaterials();
            f.Pay(first, CardLocation.Grave);
            f.Pay(second, CardLocation.Grave);
            if (mirror) typeof(ClientCard).GetProperty("Alias").SetValue(crystal, 0, null);
            SmithBody(f, ip.Id, 2);
            Check(Slots(f, "Space") == 2 && !f.AI.HaveSelectedCards(), "I:P leaves two open main zones");
            var follow = Activate(fusion, C.Fusion * 16 + 1);
            if (state != "lost offer") Fixture.Offer(follow, sequence, desc);
            Fixture.Offer(follow, crystal, 0);
            var next = f.Select(follow, C.Sprind, C.LittleKnight, C.Shadow, C.MoonOfTheClosedHeaven);
            Check((next == sequence) == (state != "lost offer"), "Require a fresh Sequence offer after I:P in " + state);
            if (next != sequence) continue;
            f.Link(sequence, desc, true);
            if (state == "negated")
            {
                f.End(true);
                Check(f.Bot.Graveyard.Contains(engraver) && f.Bot.Graveyard.Contains(crimson) &&
                    f.Bot.Graveyard.Contains(requiem) && !f.AI.HaveSelectedCards(), "Negated Sequence returns no materials");
                continue;
            }

            var lacrima = f.Extra(C.FiendsmithsLacrima);
            Check(f.AI.OnSelectCard(new[] { lacrima }, 1, 1, HintMsg.SpSummon, false).Single() == lacrima,
                "Choose Lacrima with room for its target");
            var pool = new[] { engraver, crimson, requiem }.ToList();
            if (mirror) pool.Reverse();
            foreach (var card in new[] { requiem, crimson })
            {
                var chosenCard = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
                Check(chosenCard == card && pool.Remove(chosenCard), "Return " + card.Name + " and leave Engraver");
            }
            f.Pay(requiem, CardLocation.Extra);
            f.Bot.ExtraDeck.Add(requiem);
            f.Pay(crimson, CardLocation.Deck);
            SmithBody(f, lacrima.Id, mirror ? 1 : 3);
            f.End(false);
            Check(Slots(f, "Space") == 1 && f.AI.OnSelectEffectYn(lacrima, lacrima.Id * 16) &&
                f.AI.OnSelectCard(new[] { engraver }, 1, 1, HintMsg.Target, false).Single() == engraver,
                "Target the remaining Engraver with one main zone free");
            f.Link(lacrima, lacrima.Id * 16, true);
            var modes = new[] { 1190, 1152 };
            if (mirror) Array.Reverse(modes);
            Check(modes[f.AI.OnSelectOption(modes)] == 1152, "Special Summon Engraver instead of returning it to hand");
            Revive(f, engraver, mirror ? 4 : 0, CardPosition.FaceUpAttack);
            f.End(false);
            var overlay = Activate(fusion, C.Fusion * 16 + 1);
            Fixture.Offer(overlay, sequence, desc + 1);
            Check(f.Select(overlay, C.Shadow, C.DDDWaveHighKingCaesar) == f.Extra(C.DDDWaveHighKingCaesar),
                "Choose Caesar before using the two Links");
            var materials = f.AI.OnSelectCard(new[] { engraver, lacrima }, 2, 2, HintMsg.XyzMaterial, true);
            Check(materials.Contains(engraver) && materials.Contains(lacrima), "Overlay the two Level 6 Fiends");
            f.AI.CleanSelectMaterials();
        }
    }

    private static void BattleBeforeCaesar()
    {
        foreach (int life in new[] { 7351, 7350, 5551, 5550 })
        {
            var f = new Fixture();
            f.GoSecond(38331244);
            f.Enemy.LifePoints = life;
            var phantom = SmithBody(f, C.Phantom, 6);
            f.Link(phantom, C.Phantom * 16 + 1, true);
            f.Bot.LifePoints -= 1000;
            SmithBody(f, C.Zirconia, 1);
            f.End(false);
            SmithBody(f, C.FiendsmithsSequence, 2);
            SmithBody(f, C.FiendsmithsLacrima, 3);
            var engraver = f.Add(C.FiendsmithEngraver, CardLocation.MonsterZone, 4);
            if (life <= 5551) engraver.Position = (int)CardPosition.FaceUpDefence;
            typeof(ClientCard).GetProperty("Attack").SetValue(f.Enemy.MonsterZone[0], 2400, null);
            var choice = CaesarMenu(f);
            Check(life == 7350 || life == 5550 ? choice.Action == MainPhaseAction.MainAction.ToBattlePhase :
                choice.Action == MainPhaseAction.MainAction.SpSummon && choice.Index == 1,
                "Compare the damage before overlaying Lacrima and Engraver at " + life + " LP");
        }
    }

    private static Fixture MoonBeforePhantom(bool mudora, bool noLight, bool banish = false)
    {
        var f = AfterAccusation(38331244, noLight, banish);
        if (mudora) f.Enemy.Graveyard.Add(Card(99937011, CardLocation.Grave, 1));
        var phantom = f.Bot.MonsterZone[6];
        var arm = f.Bot.MonsterZone[2];
        var hollow = f.Bot.MonsterZone[1];
        var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
        Check(BlockerChoice(f) == f.Extra(C.MoonOfTheClosedHeaven), "Use Moon before S:P against the exposed Akasuna");
        SmithMaterials(f, arm, hollow);
        SmithBody(f, C.MoonOfTheClosedHeaven, 2);
        var menu = Activate(fusion, C.Fusion * 16 + 1);
        Fixture.Offer(menu, phantom, C.Phantom * 16 + 1);
        menu.CanBattlePhase = true;
        Check(f.Select(menu, C.FiendsmithsRequiem, C.FiendsmithsSequence, C.LittleKnight) == phantom,
            "Recycle Moon's materials before using Requiem");
        f.Bot.LifePoints -= 1000;
        f.Link(phantom, C.Phantom * 16 + 1, true);
        return f;
    }

    private static void MoonMaterials(Fixture f, bool protect, bool split)
    {
        var lady = f.Bot.Graveyard.Single(c => c.Id == C.Rose);
        var hollow = f.Bot.Graveyard.Single(c => c.Id == C.Hollow);
        var arm = f.Bot.Graveyard.Single(c => c.Id == C.Armadillo);
        var offered = f.Extra(C.Zirconia);
        Check(f.AI.OnSelectCard(new[] { offered }, 1, 1, HintMsg.SpSummon, false).Single() == offered,
            "Summon the offered Zirconia for battle");
        var knight = protect ? lady : hollow;
        if (split)
        {
            var first = f.AI.OnSelectCard(new[] { arm, hollow, lady }, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(first == knight, protect ? "Return Lady first to keep Hollowcore for Mudora" : "Keep Lady without a live negate");
            Check(f.AI.OnSelectCard(new[] { arm }, 1, 1, HintMsg.FusionMaterial, false).Single() == arm,
                "Use the remaining Rock after selecting the Knight");
        }
        else
        {
            var pair = f.AI.OnSelectCard(new[] { lady, hollow, arm }, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Contains(arm) && pair.Contains(knight), protect ?
                "Return Lady and Armadillo together to preserve the negate" : "Return the Rock and Knight without losing Lady");
        }
        f.Pay(arm, CardLocation.Deck);
        f.Pay(knight, protect ? CardLocation.Extra : CardLocation.Deck);
        if (protect) f.Bot.ExtraDeck.Add(lady);
        SmithBody(f, C.Zirconia, 1);
        f.End(false);
    }

    private static Fixture ReachSequence(bool mudora, bool protect = false, bool banish = false)
    {
        var f = MoonBeforePhantom(mudora, protect || banish, banish);
        MoonMaterials(f, protect, protect || banish);
        var moon = f.Bot.MonsterZone[2];
        var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
        var follow = Activate(fusion, C.Fusion * 16 + 1);
        follow.CanBattlePhase = true;
        Check(f.Select(follow, C.FiendsmithsSequence, C.LittleKnight, C.FiendsmithsRequiem) == f.Extra(C.FiendsmithsRequiem) &&
            f.AI.OnSelectCard(new[] { moon }, 1, 1, HintMsg.LinkMaterial, false).Single() == moon,
            "Convert the LIGHT Fiend into Requiem");
        f.AI.CleanSelectMaterials();
        f.Pay(moon, CardLocation.Grave);
        var requiem = SmithBody(f, C.FiendsmithsRequiem, 2);
        var call = Activate(requiem, requiem.Id * 16);
        call.CanBattlePhase = true;
        Check(f.Select(call) == requiem, "Use Requiem's summon effect");
        f.Pay(requiem, CardLocation.Grave);
        f.Link(requiem, requiem.Id * 16, true);
        var red = Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0);
        var smith = Card(C.FiendsmithEngraver, CardLocation.Deck, 0);
        Check(f.AI.OnSelectCard(new[] { smith, red }, 1, 1, HintMsg.SpSummon, false).Single() == red,
            "Summon Crimson from deck");
        var crimson = f.Add(red.Id, CardLocation.MonsterZone, 3);
        f.AI.OnMove(crimson, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        f.End(false);
        Check(f.AI.OnSelectEffectYn(crimson, crimson.Id * 16), "Use Crimson's summon trigger");
        f.Link(crimson, crimson.Id * 16, true);
        Check(f.AI.OnSelectCard(new[] { Card(C.Tract, CardLocation.Deck, 0), smith }, 1, 1, HintMsg.ToGrave, false)
            .Single() == smith, "Send Engraver from deck");
        var engraver = f.Add(smith.Id, CardLocation.Grave);
        f.AI.OnMove(engraver, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        f.End(false);
        var revive = Activate(engraver, engraver.Id * 16 + 2);
        Fixture.Offer(revive, requiem, requiem.Id * 16 + 1);
        revive.CanBattlePhase = true;
        Check(f.Select(revive, C.FiendsmithsSequence) == engraver &&
            f.AI.OnSelectCard(new[] { requiem, moon }, 1, 1, HintMsg.ToDeck, false).Single() == moon,
            "Return Moon to revive Engraver and preserve Requiem");
        f.Pay(moon, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(moon);
        f.Link(engraver, engraver.Id * 16 + 2, true);
        Revive(f, engraver, 4, CardPosition.FaceUpAttack);
        f.End(false);
        Check(f.Select(new MainPhase { CanBattlePhase = true }, C.Masquerena, C.FiendsmithsSequence, C.LittleKnight) ==
            f.Extra(C.FiendsmithsSequence), "Link into Sequence with the two LIGHT Fiends");
        SmithMaterials(f, crimson, engraver);
        var sequence = SmithBody(f, C.FiendsmithsSequence, 2);
        var summon = Activate(sequence, sequence.Id * 16);
        Fixture.Offer(summon, fusion, C.Fusion * 16 + 1);
        summon.CanBattlePhase = true;
        Check(f.Select(summon, C.Shadow, C.LittleKnight) == sequence, "Use Sequence's live Fusion before spending both Links");
        f.Link(sequence, sequence.Id * 16, !mudora);
        return f;
    }

    private static void FiendsmithAfterAccusation()
    {
        FinishSequence(ReachSequence(false), false);
    }

    private static void FinishSequence(Fixture f, bool boosted)
    {
        var zirconia = f.Bot.MonsterZone[1];
        var crimson = f.Bot.Graveyard.Single(c => c.Id == C.LacrimaTheCrimsonTears);
        var engraver = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithEngraver);
        var requiem = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsRequiem);
        var lacrima = f.Extra(C.FiendsmithsLacrima);
        Check(f.AI.OnSelectCard(new[] { lacrima }, 1, 1, HintMsg.SpSummon, false).Single() == lacrima,
            "Choose Fiendsmith's Lacrima");
        var pair = f.AI.OnSelectCard(new[] { engraver, crimson, requiem }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Contains(crimson) && pair.Contains(requiem), "Leave Engraver available for Lacrima");
        f.Pay(crimson, CardLocation.Deck);
        f.Pay(requiem, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(requiem);
        SmithBody(f, lacrima.Id, 3);
        var wall = f.Enemy.MonsterZone[0];
        typeof(ClientCard).GetProperty("Attack").SetValue(wall, wall.Attack - 600, null);
        f.End(false, 1);
        Check(f.AI.OnSelectEffectYn(lacrima, lacrima.Id * 16) &&
            f.AI.OnSelectCard(new[] { engraver }, 1, 1, HintMsg.Target, false).Single() == engraver,
            "Target Engraver with Lacrima");
        f.Link(lacrima, lacrima.Id * 16, true);
        Check(f.AI.OnSelectOption(new[] { 1190, 1152 }) == 1, "Special Summon Engraver instead of adding it to hand");
        Revive(f, engraver, 4, f.AI.OnSelectPosition(engraver.Id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence }));
        f.End(false);
        Check(CaesarMenu(f).Action == MainPhaseAction.MainAction.ToBattlePhase,
            "Keep the attack reduction and enter battle before Caesar");
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        var attackers = f.Bot.GetFaceupMonsters().Where(c => c.IsAttack()).ToList();
        Check(attackers.Count == 5 && attackers.Sum(c => c.Attack) - wall.Attack == (boosted ? 9350 : 7350) &&
            f.Bot.LifePoints == 5700 && f.Enemy.LifePoints == 4850, "Five attackers cover the remaining LP after the paid effects");
        while (f.Enemy.LifePoints > 0 && attackers.Count != 0)
        {
            battle.AttackableCards.Clear();
            foreach (var c in attackers)
            {
                c.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                battle.AttackableCards.Add(c);
            }
            var attack = f.AI.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack, "Continue through the offered battle actions");
            var attacker = attackers[attack.Index];
            int damage = attacker.Attack;
            if (f.Enemy.GetMonsterCount() != 0)
            {
                Check(attacker == zirconia && f.AI.OnSelectCard(new[] { wall }, 1, 1, HintMsg.AttackTarget, true).Single() == wall,
                    "Spend Zirconia's restricted attack on the 2400 ATK Akasuna");
                f.Enemy.MonsterZone[0] = null;
                wall.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(wall);
                damage -= wall.Attack;
            }
            attacker.Attacked = true;
            attackers.Remove(attacker);
            f.Enemy.LifePoints -= damage;
        }
        Check(f.Enemy.LifePoints <= 0, "Win on turn four without attacking directly with Zirconia");
    }

    private static void ChainMudora(Fixture f)
    {
        var mudora = f.Enemy.Graveyard.Single(c => c.Id == 99937011);
        f.Link(mudora, 0, false);
        f.Enemy.Graveyard.Remove(mudora);
        mudora.Location = CardLocation.Removed;
        f.Enemy.Banished.Add(mudora);
        f.AI.OnMove(mudora, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
        f.Duel.CurrentChainInfo.Last().Targets.Add(f.Bot.Graveyard.Single(c => c.Id == C.LacrimaTheCrimsonTears));
        f.Duel.CurrentChainInfo.Last().Targets.Add(f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsRequiem));
    }

    private static void ResolveMudora(Fixture f, int enemyLife = 4850)
    {
        f.Duel.SolvingChainIndex = 2;
        var crimson = f.Bot.Graveyard.Single(c => c.Id == C.LacrimaTheCrimsonTears);
        var requiem = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsRequiem);
        f.Pay(crimson, CardLocation.Deck);
        f.Pay(requiem, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(requiem);
        f.AI.OnChainSolved(2);
        // CL1 resolves without a Fusion prompt. Engraver alone cannot make Lacrima.
        f.End(false, 1);
        Check(f.Bot.HasInGraveyard(C.FiendsmithEngraver) && f.Bot.HasInExtra(C.FiendsmithsLacrima) &&
            f.Enemy.MonsterZone[0].Attack == 3000 && f.Bot.LifePoints == 5700 && f.Enemy.LifePoints == enemyLife,
            "Mudora returns Crimson and Requiem without refunding Phantom or weakening Akasuna");
    }

    private static Fixture InterruptedSequence(bool banish = false)
    {
        var f = ReachSequence(true, banish: banish);
        ChainMudora(f);
        ResolveMudora(f, banish ? 3350 : 4850);
        return f;
    }

    private static void ProtectSequence()
    {
        foreach (bool negated in new[] { false, true })
        {
            var f = ReachSequence(true, true);
            ChainMudora(f);
            var hollow = f.Bot.Graveyard.Single(c => c.Id == C.Hollow);
            var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
            var dispersion = f.Bot.Graveyard.Single(c => c.Id == C.Dispersion);
            var rock = f.Bot.MonsterZone[1];
            var phantom = f.Bot.MonsterZone[6];
            Check(f.Bot.Hand.Single().Id == C.AshBlossomJoyousSpring && f.Bot.HasInExtra(C.Rose) &&
                f.AI.OnSelectChain(new[] { hollow }, new[] { C.Hollow * 16 + 1 }, new[] { false }) == 0,
                "Chain Hollowcore to Mudora with the two Fiends still in the graveyard");
            f.Link(hollow, C.Hollow * 16 + 1, true);
            // With exactly two other Knights the script pays all three without a selection prompt.
            foreach (var card in new[] { hollow, fusion, dispersion }) f.Pay(card, CardLocation.Removed);
            if (negated) f.Duel.NegatedChainIndexList.Add(3);
            else
            {
                f.Duel.NegatedChainIndexList.Add(2);
                foreach (var card in new[] { phantom, rock })
                    typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Attack + 1000, null);
            }
            f.AI.OnChainSolved(3);
            if (!negated)
            {
                f.Duel.SolvingChainIndex = 2;
                f.AI.OnChainSolved(2);
                f.Duel.SolvingChainIndex = 1;
                FinishSequence(f, true);
                continue;
            }
            ResolveMudora(f);
            Check(f.Bot.Banished.Contains(hollow) && f.Bot.Banished.Contains(fusion) && f.Bot.Banished.Contains(dispersion) &&
                !f.AI.HaveSelectedCards(), "A negated Hollowcore leaves all three costs spent and no stale selection");
            f.Enemy.MonsterZone[0] = null;
            f.Bot.BattlingMonster = rock;
            Check(!f.AI.OnSelectBattleReplay(), "The interrupted Sequence does not free Zirconia to attack directly");
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            f.Bot.BattlingMonster = rock;
            Check(f.AI.OnSelectBattleReplay(), "Zirconia's direct attack becomes legal on the next turn");
        }
    }

    private static void ProtectSequenceGuards()
    {
        foreach (string state in new[] { "no Mudora", "one Veiler", "no fuel", "Iron Wall", "both materials" })
        {
            var f = MoonBeforePhantom(state != "no Mudora", true);
            if (state == "one Veiler") f.Hand(C.EffectVeiler);
            if (state == "no fuel") f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.Dispersion), CardLocation.Removed);
            if (state == "Iron Wall") f.Bot.SpellZone[0] = Card(30459350, CardLocation.SpellZone, 0);
            bool protect = state == "both materials";
            MoonMaterials(f, protect, !protect);
            Check(f.Bot.HasInGraveyard(C.Hollow) == protect && !f.AI.HaveSelectedCards(),
                "Recheck the actual payment and public threat before recycling Lady with " + state);
        }
    }

    private static void SequenceGuards()
    {
        foreach (string state in new[] { "5101 LP", "2800 ATK", "no recovery", "no recycle", "no battle", "no offer", "next turn" })
        {
            var f = InterruptedSequence();
            if (state == "5101 LP") f.Enemy.LifePoints = 5101;
            if (state == "2800 ATK") typeof(ClientCard).GetProperty("Attack").SetValue(f.Enemy.MonsterZone[0], 2800, null);
            var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
            if (state == "no recovery")
            {
                foreach (var veiler in f.Bot.Hand.ToArray()) f.Pay(veiler, CardLocation.Grave);
                f.Pay(fusion, CardLocation.Removed);
            }
            if (state == "no recycle")
            {
                f.Pay(f.Bot.Hand.First(), CardLocation.Grave);
                f.Pay(fusion, CardLocation.Hand);
                f.Bot.SpellZone[0] = Card(30459350, CardLocation.SpellZone, 0); // Imperial Iron Wall
            }
            if (state == "next turn")
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
            }
            var menu = state == "no recovery" ? new MainPhase() :
                Activate(fusion, C.Fusion * 16 + (fusion.Location == CardLocation.Grave ? 1 : 0));
            menu.CanBattlePhase = state != "no battle";
            var offers = state == "no offer" ? new[] { C.Sprind, C.LittleKnight } : new[] { C.Shadow, C.Sprind, C.LittleKnight };
            Check(f.Select(menu, offers) == null && !f.AI.HaveSelectedCards(),
                "Keep the Links and leave no queued materials after Sequence with " + state);
        }
    }

    private static void ShadowWithoutLight()
    {
        foreach (string state in new[] { "Ash", "empty", "negated", "weakened", "disabled", "reset",
            "Iron Wall", "second blocker", "5601 LP" })
        {
            var f = InterruptedSequence(true);
            var ash = f.Bot.Hand.Single(c => c.Id == C.AshBlossomJoyousSpring);
            var phantom = f.Bot.MonsterZone[6];
            var zirconia = f.Bot.MonsterZone[1];
            var sequence = f.Bot.MonsterZone[2];
            var wall = f.Enemy.MonsterZone[0];
            var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
            var lady = f.Bot.Graveyard.Single(c => c.Id == C.Rose);
            bool empty = state == "empty";
            if (empty)
            {
                // In the third Impermanence variation one spare trap remains set instead of Ash in hand.
                f.Pay(ash, CardLocation.Deck);
                f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
            }
            Check(f.Bot.Banished.Count(c => c.Id == C.Dispersion) == 3 && !f.Bot.HasInGraveyard(C.Hollow),
                "The 3000 LP Accusation removed all copies of Dispersion and left no Hollowcore negate");
            var menu = state == "Iron Wall" ? new MainPhase() : Activate(fusion, C.Fusion * 16 + 1);
            menu.CanBattlePhase = true;
            var offers = new[] { C.Sprind, C.LittleKnight, C.Shadow, C.MoonOfTheClosedHeaven };
            if (state == "Iron Wall" || state == "second blocker" || state == "5601 LP")
            {
                if (state == "Iron Wall") f.Bot.SpellZone[0] = Card(30459350, CardLocation.SpellZone, 0);
                if (state == "second blocker") f.Threat(46986414, 1);
                if (state == "5601 LP") f.Enemy.LifePoints = 5601;
                Check(f.Select(menu, offers) == null && !f.AI.HaveSelectedCards(),
                    "Keep both Links when the direct attack or follow-up is unavailable, " + state);
                continue;
            }
            if (empty) Array.Reverse(offers);
            Check(f.Select(menu, offers) == f.Extra(C.Shadow), "Clear the blocker without a LIGHT in hand, " + state);
            SmithMaterials(f, sequence, phantom);
            var shadow = SmithBody(f, C.Shadow, 6);
            var recover = Activate(fusion, C.Fusion * 16 + 1);
            if (!empty)
            {
                Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }) == -1,
                    "Hold Ash until Fusion can pay for destruction");
                Fixture.Offer(recover, shadow, C.Shadow * 16);
            }
            recover.CanBattlePhase = true;
            Check(f.Select(recover) == fusion &&
                f.AI.OnSelectCard(new[] { lady, phantom }, 1, 1, HintMsg.Remove, false).Single() == phantom,
                "Recover the offered Fusion with spent Phantom");
            f.Pay(phantom, CardLocation.Removed);
            f.Link(fusion, C.Fusion * 16 + 1, true);
            if (state != "negated") f.Pay(fusion, CardLocation.Hand);
            f.End(state == "negated");
            if (state == "reset")
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
            }
            if (state == "weakened") typeof(ClientCard).GetProperty("Attack").SetValue(shadow, 1500, null);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
            if (!empty && state != "Ash")
            {
                Check(!f.AI.OnSelectEffectYn(shadow, C.Shadow * 16) && f.Bot.Hand.Contains(ash) &&
                    f.Bot.Banished.Contains(phantom) && !f.AI.HaveSelectedCards(),
                    "Do not spend Ash or refund the recovery cost after " + state);
                continue;
            }
            var pop = Activate(shadow, C.Shadow * 16);
            pop.CanBattlePhase = true;
            Check(empty ? f.Select(pop) == shadow :
                f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }) == 0,
                "Use the recovered discard to remove Akasuna");
            f.Link(shadow, C.Shadow * 16, false);
            Check(f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.Discard, false).Single() == fusion,
                "Discard Fusion and preserve any remaining Ash");
            f.Pay(fusion, CardLocation.Grave);
            var options = new[] { C.Shadow * 16 + 3, C.Shadow * 16 + 2 };
            if (empty) Array.Reverse(options);
            Check(f.AI.OnSelectOption(options) == (empty ? 0 : 1), "Choose destruction even after the discard has left hand");
            f.Duel.SolvingChainIndex = 1;
            Check(f.AI.OnSelectCard(new[] { shadow, zirconia, wall }, 1, 1, HintMsg.Destroy, false).Single() == wall,
                "Destroy the 3000 ATK monster and keep both attackers");
            f.Enemy.MonsterZone[0] = null;
            wall.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(wall);
            f.AI.OnMove(wall, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
            f.End(false);
            var battleMenu = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
            battleMenu.CanBattlePhase = battleMenu.CanEndPhase = true;
            Check(f.AI.OnSelectIdleCmd(battleMenu).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Leave Lady in the graveyard and enter battle");
            f.Duel.Phase = DuelPhase.BattleStep;
            f.AI.OnNewPhase();
            f.Bot.BattlingMonster = zirconia;
            Check(!f.AI.OnSelectBattleReplay(), "Zirconia still cannot redirect to a direct attack");
            f.Bot.BattlingMonster = null;
            var battle = f.Duel.BattlePhase;
            battle.CanMainPhaseTwo = true;
            shadow.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 0;
            battle.AttackableCards.Add(shadow);
            var attack = f.AI.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0 &&
                f.Enemy.LifePoints - shadow.Attack == 550 && (empty ? f.Bot.Hand.Count == 0 &&
                f.Bot.SpellZone[3].IsFacedown() : f.Bot.Hand.Single() == ash),
                "Only A Bao attacks directly on turn four, leaving 550 LP");
        }
    }

    private static void SequenceFinish()
    {
        foreach (string state in new[] { "live", "reverse", "negated recovery", "one Veiler", "second recovery negated", "reset before discard" })
        {
            bool reverse = state == "reverse";
            bool recycle = state == "one Veiler" || state == "second recovery negated" || state == "reset before discard";
            var f = InterruptedSequence();
            if (recycle) f.Pay(f.Bot.Hand.First(), CardLocation.Grave);
            if (reverse) f.Enemy.LifePoints = 5100;
            var wall = f.Enemy.MonsterZone[0];
            var phantom = f.Bot.MonsterZone[6];
            var zirconia = f.Bot.MonsterZone[1];
            var sequence = f.Bot.MonsterZone[2];
            var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
            var lady = f.Bot.Graveyard.Single(c => c.Id == C.Rose);
            var menu = Activate(fusion, C.Fusion * 16 + 1);
            menu.CanBattlePhase = true;
            var offers = new[] { C.Sprind, C.LittleKnight, C.MoonOfTheClosedHeaven, C.Shadow };
            if (reverse) Array.Reverse(offers);
            Check(f.Select(menu, offers) == f.Extra(C.Shadow), "Use A Bao after Mudora stops Sequence, " + state);
            SmithMaterials(f, sequence, phantom);
            var shadow = SmithBody(f, C.Shadow, 6);
            Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }) == -1,
                "Keep Veiler until the restricted Zirconia can be replaced");
            var recover = Activate(fusion, C.Fusion * 16 + 1);
            Fixture.Offer(recover, shadow, C.Shadow * 16);
            recover.CanBattlePhase = true;
            Check(f.Select(recover) == fusion &&
                f.AI.OnSelectCard(new[] { lady, phantom }, 1, 1, HintMsg.Remove, false).Single() == phantom,
                "Banish the spent Phantom to recover Gem-Knight Fusion");
            f.Pay(phantom, CardLocation.Removed);
            f.Link(fusion, C.Fusion * 16 + 1, true);
            if (state == "negated recovery")
            {
                f.End(true);
                Check(f.Bot.Banished.Contains(phantom) && f.Bot.Graveyard.Contains(fusion) && f.Bot.Hand.Count == 2 && !f.AI.HaveSelectedCards() &&
                    !f.AI.OnSelectEffectYn(shadow, C.Shadow * 16), "A failed recovery leaves the cost paid and both Veilers intact");
                continue;
            }
            f.Pay(fusion, CardLocation.Hand);
            f.End(false);
            var cast = Activate(shadow, C.Shadow * 16);
            Fixture.Offer(cast, fusion, C.Fusion * 16);
            cast.CanBattlePhase = true;
            Check(f.Select(cast) == fusion, "Fuse before discarding for A Bao");
            f.Pay(fusion, CardLocation.SpellZone);
            f.Bot.SpellZone[fusion.Sequence = 1] = fusion;
            f.Link(fusion, C.Fusion * 16, true);
            var copies = f.Bot.ExtraDeck.Where(c => c.Id == C.Seraphinite).ToArray();
            if (reverse) Array.Reverse(copies);
            var sera = f.AI.OnSelectCard(copies, 1, 1, HintMsg.SpSummon, false).Single();
            Check(copies.Contains(sera), "Select one offered Seraphinite");
            var pool = f.Bot.Hand.Concat(new[] { zirconia }).ToList();
            var pair = new System.Collections.Generic.List<ClientCard>();
            if (reverse)
            {
                pool.Reverse();
                pair.Add(f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single());
                pool.Remove(pair.Single());
                pair.Add(f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single());
            }
            else pair.AddRange(f.AI.OnSelectCard(pool, 2, 2, HintMsg.FusionMaterial, false));
            Check(pair.Contains(zirconia) && pair.Count(c => c.Id == C.EffectVeiler && f.Bot.Hand.Contains(c)) == 1,
                "Replace Zirconia with an unrestricted attacker using one Veiler");
            foreach (var material in pair) f.Pay(material, CardLocation.Grave);
            f.Bot.ExtraDeck.Remove(sera);
            sera.Location = CardLocation.MonsterZone;
            f.Bot.MonsterZone[sera.Sequence = 1] = sera;
            Fixture.RefreshStats(sera);
            sera.Position = (int)f.AI.OnSelectPosition(sera.Id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
            f.AI.OnMove(sera, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
            f.Pay(fusion, CardLocation.Grave);
            f.End(false);
            if (recycle)
            {
                Check(f.Bot.Hand.Count == 0 && !f.AI.OnSelectEffectYn(shadow, C.Shadow * 16),
                    "Shadow cannot discard until Fusion returns to hand");
                var again = Activate(fusion, C.Fusion * 16 + 1);
                again.CanBattlePhase = true;
                if (state == "reset before discard")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                    Check(f.Select(again) == null && !f.AI.HaveSelectedCards(),
                        "A new turn retires the spent Sequence recovery");
                    continue;
                }
                Check(f.Select(again) == fusion &&
                    f.AI.OnSelectCard(new[] { lady, zirconia }, 1, 1, HintMsg.Remove, false).Single() == zirconia,
                    "Recover Fusion again with spent Zirconia and keep Lady in the graveyard");
                f.Pay(zirconia, CardLocation.Removed);
                f.Link(fusion, C.Fusion * 16 + 1, true);
                if (state == "second recovery negated")
                {
                    f.End(true);
                    Check(f.Bot.Banished.Contains(zirconia) && f.Bot.Hand.Count == 0 && !f.AI.HaveSelectedCards() &&
                        !f.AI.OnSelectEffectYn(shadow, C.Shadow * 16), "A negated second recovery cannot fund destruction");
                    continue;
                }
                f.Pay(fusion, CardLocation.Hand);
                f.End(false);
            }
            var pop = Activate(shadow, C.Shadow * 16);
            if (!recycle) Fixture.Offer(pop, fusion, C.Fusion * 16 + 1);
            pop.CanBattlePhase = true;
            Check(reverse ? f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }) == 0 :
                f.Select(pop) == shadow, "Use A Bao only after the two direct attacks are live");
            var discard = f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.Discard, false).Single();
            Check(discard == f.Bot.Hand.Single() && (recycle ? discard == fusion : discard.Id == C.EffectVeiler),
                "Discard the recovered Fusion when the last Veiler was used as material");
            f.Pay(discard, CardLocation.Grave);
            var options = new[] { C.Shadow * 16 + 2, C.Shadow * 16 + 3 };
            if (reverse) Array.Reverse(options);
            Check(f.AI.OnSelectOption(options) == (reverse ? 1 : 0), "Choose destruction instead of temporary banishment");
            f.Link(shadow, C.Shadow * 16, true);
            Check(f.AI.OnSelectCard(new[] { shadow, sera, wall }, 1, 1, HintMsg.Destroy, false).Single() == wall,
                "Clear the opposing blocker with A Bao");
            f.Enemy.MonsterZone[0] = null;
            wall.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(wall);
            f.AI.OnMove(wall, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
            f.End(false);
            var battleMenu = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
            battleMenu.CanBattlePhase = battleMenu.CanEndPhase = true;
            Check(f.AI.OnSelectIdleCmd(battleMenu).Action == MainPhaseAction.MainAction.ToBattlePhase && sera.IsAttack(),
                "Enter battle with A Bao and Seraphinite");
            f.Duel.Phase = DuelPhase.BattleStep;
            f.AI.OnNewPhase();
            var battle = f.Duel.BattlePhase;
            battle.CanMainPhaseTwo = true;
            battle.AttackableCards.Add(shadow);
            battle.AttackableCards.Add(sera);
            while (battle.AttackableCards.Count > 0)
            {
                for (int i = 0; i < battle.AttackableCards.Count; i++)
                    battle.AttackableCards[i].ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = i;
                var attack = f.AI.OnSelectBattleCmd(battle);
                Check(attack.Action == BattlePhaseAction.BattleAction.Attack, "Take the offered direct attack");
                var attacker = battle.AttackableCards[attack.Index];
                attacker.Attacked = true;
                f.Enemy.LifePoints -= attacker.Attack;
                battle.AttackableCards.Remove(attacker);
            }
            Check(shadow.Attacked && sera.Attacked && f.Enemy.LifePoints == (reverse ? 0 : -250),
                "Both attacks cover the remaining LP after the interrupted Sequence");
        }
    }

    private static void Disconnect()
    {
        var f = new Fixture();
        var spell = f.Hand(C.Dispersion);
        f.Hand(C.InfiniteImpermanence);
        Check(f.Select(Activate(spell, C.Dispersion * 16)) == spell, "Commit a live Dispersion offer");
        var type = typeof(GemKnightExecutor);
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        type.GetMethod("Disconnect", flags).Invoke(f.AI.Executor, new object[] { null });
        Check(Read<System.Threading.CancellationTokenSource>(f, "_lifetime").IsCancellationRequested &&
            Read<object>(f, "_chosen") == null && Read<object>(f, "_committed") == null,
            "Retire the search and all pending selections on disconnect");
    }

    private static void UnknownHand(Fixture f)
    {
        // Only the public count matters for exposure to interruptions.
        for (int i = 0; i < 5; i++)
            f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
    }

    private static void GarnetLink()
    {
        var f = new Fixture();
        UnknownHand(f);
        var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        f.Hand(C.AshBlossomJoyousSpring);
        f.Hand(C.InfiniteImpermanence);
        f.Hand(C.CalledByTheGrave);
        f.Hand(C.Garnet);
        var dispersion = f.Add(C.Dispersion, CardLocation.SpellZone);
        f.Link(dispersion, C.Dispersion * 16, true);
        f.AI.OnSelectCard(new[] { Card(C.Armadillo, CardLocation.Deck, 0) }, 1, 1, HintMsg.AddToHand, false);
        f.End(false);
        f.Pay(dispersion, CardLocation.Grave);
        f.Link(nep, C.Nepyrim * 16 + 1, true);
        var arm = f.Add(C.Armadillo, CardLocation.MonsterZone, 1);
        f.AI.OnSummoning();
        f.End(false);
        var hollow = f.Hand(C.Hollow);
        var menu = Activate(hollow, C.Hollow * 16);
        var selected = f.Select(menu, C.MoonOfTheClosedHeaven, C.LittleKnight, C.Masquerena, C.Phantom);
        Check(selected == hollow, "Summon Hollowcore before linking away Armadillo in the Nepyrim opening");
        f.Link(hollow, C.Hollow * 16, true);
        f.Bot.Hand.Remove(hollow);
        hollow.Location = CardLocation.MonsterZone;
        hollow.Sequence = 3;
        hollow.Position = (int)CardPosition.FaceUpAttack;
        f.Bot.MonsterZone[3] = hollow;
        f.AI.OnMove(hollow, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
        f.Add(C.Fusion, CardLocation.Grave);
        f.End(false);
        Check(f.Select(new MainPhase(), C.Phantom) == f.Extra(C.Phantom), "Link into Phantom with three available bodies");
        var pool = new[] { arm, nep, hollow }.ToList();
        var first = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
        pool.Remove(first);
        var second = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
        Check(first != arm && second != arm && first != second, "Preserve Armadillo through both Phantom material prompts");
    }

    private static void ArmadilloSearch(bool brilliant)
    {
        var f = new Fixture();
        UnknownHand(f);
        var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
        f.Hand(C.AshBlossomJoyousSpring);
        f.Hand(C.InfiniteImpermanence);
        f.Hand(C.CalledByTheGrave);
        if (brilliant)
        {
            f.Add(C.Brilliant, CardLocation.SpellZone, 1);
            f.Add(C.Seraphinite, CardLocation.MonsterZone, 0);
            f.Add(C.Hollow, CardLocation.Grave);
            f.Add(C.EffectVeiler, CardLocation.Grave);
        }
        else
        {
            f.Hand(C.Garnet);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
        }
        f.Link(nep, C.Nepyrim * 16, true);
        var dispersion = f.Hand(C.Dispersion);
        f.End(false);
        var menu = Activate(dispersion, C.Dispersion * 16);
        if (!brilliant) Fixture.Offer(menu, nep, C.Nepyrim * 16 + 1);
        Check(f.Select(menu) == dispersion, "Use Dispersion with the Nepyrim normal summon still available");
        f.Link(dispersion, C.Dispersion * 16, true);
        var arm = Card(C.Armadillo, CardLocation.Deck, 0);
        var cards = new[] { Card(C.Hollow, CardLocation.Deck, 0), Card(C.Quartz, CardLocation.Deck, 0), arm };
        Check(f.AI.OnSelectCard(cards, 1, 1, HintMsg.AddToHand, false).Single() == arm,
            "Find Armadillo before Hollowcore with " + (brilliant ? "Seraphinite" : "Garnet"));
    }

    private static void GarnetSearch() { ArmadilloSearch(false); }
    private static void BrilliantSearch() { ArmadilloSearch(true); }

    private static void DrawnEngravers()
    {
        var f = new Fixture();
        UnknownHand(f);
        var spell = f.Hand(C.Tract);
        var first = f.Hand(C.FiendsmithEngraver);
        var second = f.Hand(C.FiendsmithEngraver);
        f.Hand(C.AshBlossomJoyousSpring);
        var trap = f.Hand(C.InfiniteImpermanence);
        Check(f.Select(Activate(spell, C.Tract * 16)) == spell,
            "Use Tract when neither copy of Engraver remains in deck");
        f.Link(spell, C.Tract * 16, true);
        var lurrie = Card(C.Lurrie, CardLocation.Deck, 0);
        var search = new[] { Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0), lurrie };
        Check(f.AI.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single() == lurrie,
            "Find Lurrie to preserve a normal summon into Requiem");
        var added = f.Hand(C.Lurrie);
        var choice = f.AI.OnSelectCard(new[] { added, first, trap, second }, 1, 1, HintMsg.Discard, false);
        Check(choice.Count == 1 && (choice.Single() == first || choice.Single() == second),
            "Put an actual drawn Engraver in the Graveyard while keeping Lurrie");
    }

    private static void MasterDiamond()
    {
        var f = new Fixture();
        f.Duel.Turn = 3;
        f.Enemy.LifePoints = 3000;
        var spell = f.Hand(C.Fusion);
        f.Hand(C.Garnet);
        f.Hand(C.Quartz);
        f.Hand(C.Hollow);
        var menu = Activate(spell, C.Fusion * 16);
        menu.CanBattlePhase = true;
        Check(f.Select(menu) == spell,
            "Use Gem-Knight Fusion with three actual Knights for direct lethal");
        f.Link(spell, C.Fusion * 16, true);
        var master = f.Extra(C.Master);
        var options = new[] { f.Extra(C.Rose), master };
        Check(f.AI.OnSelectCard(options, 1, 1, HintMsg.SpSummon, false).Single() == master,
            "Choose Master Diamond when grave bonuses clear the lethal threshold");
    }

    private static void AshProtection()
    {
        var f = new Fixture();
        UnknownHand(f);
        var spell = f.Hand(C.Dispersion);
        var nep = f.Hand(C.Nepyrim);
        f.Hand(C.InfiniteImpermanence);
        f.Hand(C.EffectVeiler);
        f.Hand(C.Raigeki);
        var menu = Activate(spell, C.Dispersion * 16);
        menu.SummonableCards.Add(nep);
        Check(f.Select(menu) == nep, "Preserve the Dispersion search by leading with Nepyrim");
    }

    private static void WipeResponse(bool reverse, bool smallSearch)
    {
        // Public chain after the Gem-Knight board is established. The client
        // offers actual card references in a different order on each branch.
        var f = new Fixture();
        f.OpponentMain();
        f.Hand(C.AshBlossomJoyousSpring);
        f.Hand(C.EffectVeiler);
        f.Hand(C.Fusion);
        f.Add(C.Armadillo, CardLocation.Grave);
        f.Add(C.Dispersion, CardLocation.Grave);
        var hollow = f.Add(C.Hollow, CardLocation.Grave);
        f.Add(C.Dispersion, CardLocation.Grave);
        f.Add(C.Armadillo, CardLocation.Grave);
        f.Add(C.Seraphinite, CardLocation.Grave);
        f.Add(C.Nepyrim, CardLocation.Grave);
        f.Add(C.Fusion, CardLocation.Grave);
        f.Add(C.Rose, CardLocation.MonsterZone, 0);
        var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 1);
        caesar.RawOverlays.Add(C.FiendsmithEngraver);
        caesar.RawOverlays.Add(C.FiendsmithsLacrima);
        var ip = f.Add(C.Masquerena, CardLocation.MonsterZone, 2);
        f.Add(C.FiendsmithsSequence, CardLocation.MonsterZone, 3);
        var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
        f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        if (smallSearch)
        {
            var enemy = f.Threat(C.Armadillo);
            f.Link(enemy, C.Armadillo * 16, false);
        }
        else
        {
            var spell = Card(reverse ? C.Raigeki : 53129443, CardLocation.SpellZone, 1);
            spell.Sequence = 2;
            f.Enemy.SpellZone[2] = spell;
            f.Link(spell, 0, false);
        }
        var cards = reverse ? new[] { ip, shadow, hollow } : new[] { hollow, ip, shadow };
        var descs = cards.Select(c => c.Id * 16 + (c == hollow ? 1 : 0)).ToArray();
        int reply = f.AI.OnSelectChain(cards, descs, new[] { false, false, false });
        Check(reply >= 0 && reply < cards.Length && cards[reply] == (smallSearch ? ip : hollow),
            smallSearch ? "Keep the three Graveyard costs against a lone minor search" :
                reverse ? "Choose Hollowcore against Raigeki even when offered last" :
                "Negate Dark Hole before spending I:P or A Bao A Qu");
    }

    private static void DarkHoleResponse() { WipeResponse(false, false); }
    private static void RaigekiResponse() { WipeResponse(true, false); }
    private static void MinorSearchResponse() { WipeResponse(false, true); }

    private static void SpentBrilliant()
    {
        var f = new Fixture();
        f.OpponentMain();
        var hollow = f.Add(C.Hollow, CardLocation.Grave);
        f.Add(C.Quartz, CardLocation.Grave);
        f.Add(C.Nepyrim, CardLocation.Grave);
        f.Add(C.Rose, CardLocation.MonsterZone, 0);
        var ip = f.Add(C.Masquerena, CardLocation.MonsterZone, 1);
        f.Add(C.FiendsmithsSequence, CardLocation.MonsterZone, 2);
        f.Add(C.Brilliant, CardLocation.SpellZone, 2);
        var duster = Card(C.HarpiesFeatherDuster, CardLocation.SpellZone, 1);
        f.Enemy.SpellZone[0] = duster;
        f.Link(duster, 0, false);
        int reply = f.AI.OnSelectChain(new[] { ip, hollow },
            new[] { C.Masquerena * 16, C.Hollow * 16 + 1 }, new[] { false, false });
        Check(reply == -1, "Keep I:P and Hollowcore when Duster only threatens a spent Brilliant Fusion");
    }

    private static void HollowResponse(bool testPayment)
    {
        var f = new Fixture();
        f.OpponentMain();
        f.Hand(C.AshBlossomJoyousSpring);
        f.Hand(C.EffectVeiler);
        f.Hand(C.Fusion);
        f.Add(C.Armadillo, CardLocation.Grave);
        var a = f.Add(C.Dispersion, CardLocation.Grave);
        var hollow = f.Add(C.Hollow, CardLocation.Grave);
        var b = f.Add(C.Dispersion, CardLocation.Grave);
        f.Add(C.Armadillo, CardLocation.Grave);
        var seraphinite = f.Add(C.Seraphinite, CardLocation.Grave);
        var nep = f.Add(C.Nepyrim, CardLocation.Grave);
        var fusion = f.Add(C.Fusion, CardLocation.Grave);
        f.Add(C.Rose, CardLocation.MonsterZone, 0);
        f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 1);
        var ip = f.Add(C.Masquerena, CardLocation.MonsterZone, 2);
        f.Add(C.FiendsmithsSequence, CardLocation.MonsterZone, 3);
        var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
        var wipe = Card(53129443, CardLocation.SpellZone, 1);
        f.Enemy.SpellZone[2] = wipe;
        f.Link(wipe, 0, false);
        var cards = new[] { hollow, ip, shadow };
        var descs = new[] { C.Hollow * 16 + 1, C.Masquerena * 16, C.Shadow * 16 };
        Check(f.AI.OnSelectChain(cards, descs, new[] { false, false, false }) == 0,
            "Select Hollowcore from the actual three chain offers");
        f.Link(hollow, descs[0], false);
        var offered = new[] { fusion, nep, seraphinite, b, a };
        var paid = f.AI.OnSelectCard(offered, 2, 2, HintMsg.Remove, false);
        if (testPayment)
        {
            Check(paid.Count == 2 && paid.Contains(a) && paid.Contains(b),
                "Pay with two distinct spent Dispersions before recoverable Fusion or monsters");
            return;
        }
        foreach (var card in paid.ToArray()) f.Pay(card, CardLocation.Removed);
        f.Pay(hollow, CardLocation.Removed);
        int next = f.AI.OnSelectChain(new[] { ip, shadow }, new[] { descs[1], descs[2] }, new[] { false, false });
        Check(next == -1, "Do not chain I:P or A Bao to an already answered transient spell");
    }

    private static void HollowPayment() { HollowResponse(true); }
    private static void HoldAfterHollow() { HollowResponse(false); }

    private static void StartColdTract(Fixture f, ClientCard tract, MainPhase menu = null)
    {
        var pool = (System.Threading.SemaphoreSlim)typeof(GemKnightExecutor).GetField("Capacity",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
        int acquired = 0;
        try
        {
            while (acquired < 2 && pool.Wait(0)) acquired++;
            Check(acquired == 2 && pool.CurrentCount == 0, "Saturate the search capacity for one idle menu");
            Check(f.Select(menu ?? Activate(tract, C.Tract * 16)) == tract,
                "The fallback accepts the actual Tract offer without a search permit");
        }
        finally
        {
            if (acquired > 0) pool.Release(acquired);
        }
        Check(pool.CurrentCount == 2 && Read<object>(f, "_committed") == null,
            "Recover both permits without retaining a speculative commitment");
        f.Bot.Hand.Remove(tract);
        tract.Location = CardLocation.SpellZone;
        tract.Position = (int)CardPosition.FaceUpAttack;
        f.Bot.SpellZone[0] = tract;
        f.AI.OnMove(tract, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        f.Link(tract, C.Tract * 16, true);
    }

    private static void ColdTract()
    {
        var f = new Fixture();
        UnknownHand(f);
        var tract = f.Hand(C.Tract);
        var first = f.Hand(C.FiendsmithEngraver);
        var second = f.Hand(C.FiendsmithEngraver);
        var veil = f.Hand(C.EffectVeiler);
        var called = f.Hand(C.CalledByTheGrave);
        StartColdTract(f, tract);
        var target = Card(C.Lurrie, CardLocation.Deck, 0);
        var search = new[] { Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0), target,
            Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0) };
        Check(f.AI.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single() == target,
            "Find Lurrie through the fallback search");
        var lurrie = f.Hand(C.Lurrie);
        f.AI.OnMove(lurrie, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        var cost = f.AI.OnSelectCard(new[] { lurrie, first, second, veil, called }, 1, 1, HintMsg.Discard, false);
        Check(cost.Count == 1 && (cost.Single() == first || cost.Single() == second),
            "Preserve the Lurrie normal summon when both Engravers are drawn and planning timed out");
    }

    private static void ColdTractDiscard()
    {
        foreach (string state in new[] { "shuffled", "reversed", "Normal spent", "no link", "Requiem spent" })
        {
            var f = new Fixture();
            UnknownHand(f);
            if (state == "Normal spent")
            {
                f.Add(C.EffectVeiler, CardLocation.MonsterZone, 2);
                f.Duel.LastSummonPlayer = 0;
                f.AI.OnSummoning();
            }
            if (state == "no link") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
            if (state == "Requiem spent") RecycleRequiem(f);
            var tract = f.Hand(C.Tract);
            f.Hand(C.Lurrie);
            f.Hand(C.FiendsmithEngraver);
            f.Hand(C.FiendsmithEngraver);
            f.Hand(C.CalledByTheGrave);
            StartColdTract(f, tract);
            var search = new[] { Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0),
                Card(C.LacrimaTheCrimsonTears, CardLocation.Deck, 0) };
            var add = f.AI.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single();
            Check(search.Contains(add), "Select an offered Crimson with both Engravers drawn");
            var held = f.Hand(add.Id);
            f.AI.OnMove(held, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);

            // The hand shuffle reassigns identities to existing slots before the discard.
            var ids = new[] { C.LacrimaTheCrimsonTears, C.Lurrie, C.CalledByTheGrave,
                C.FiendsmithEngraver, C.FiendsmithEngraver };
            var hand = f.Bot.Hand.ToList();
            for (int i = 0; i < hand.Count; i++)
            {
                hand[i].SetId(ids[i]);
                Fixture.RefreshStats(hand[i]);
            }
            var lurrie = hand[1];
            if (state == "reversed") hand.Reverse();
            bool normal = state == "shuffled" || state == "reversed";
            var discard = f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single();
            Check(discard == (normal ? hand.First(c => c.Id == C.FiendsmithEngraver) : lurrie),
                "Preserve drawn Lurrie only for a live Normal into Requiem in " + state);
            f.Pay(discard, CardLocation.Grave);
            f.End(false);
            f.Pay(tract, CardLocation.Grave);
            if (!normal) continue;
            var menu = Activate(tract, C.Tract * 16 + 1);
            menu.SummonableCards.Add(hand.Single(c => c.Id == C.LacrimaTheCrimsonTears));
            menu.SummonableCards.Add(lurrie);
            lurrie.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
            Check(f.Select(menu) == lurrie, "Normal Summon the retained Lurrie in " + state);
        }
    }

    private static void ColdTractSearch()
    {
        foreach (string state in new[] { "stock", "reversed", "held Crimson", "two in Deck", "no link", "negated" })
        {
            var f = new Fixture();
            UnknownHand(f);
            if (state == "no link") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
            var tract = f.Hand(C.Tract);
            var lurrie = f.Hand(C.Lurrie);
            f.Hand(state == "two in Deck" ? C.InfiniteImpermanence : C.FiendsmithEngraver);
            f.Hand(state == "held Crimson" ? C.LacrimaTheCrimsonTears : C.EffectVeiler);
            f.Hand(C.CalledByTheGrave);
            StartColdTract(f, tract);
            if (state == "negated")
            {
                f.End(true);
                Check(!f.AI.HaveSelectedCards(), "A negated Tract leaves no fallback search or discard");
                continue;
            }

            var search = new[] { C.LacrimaTheCrimsonTears, C.FiendsmithEngraver }
                .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
            if (state == "reversed") search.Reverse();
            bool preserve = state == "stock" || state == "reversed" || state == "held Crimson";
            int target = preserve ? C.LacrimaTheCrimsonTears : C.FiendsmithEngraver;
            var add = f.AI.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single();
            Check(add == search.First(c => c.Id == target), "Leave the last Deck Engraver for Crimson in " + state);
            if (!preserve) continue;
            var held = f.Hand(add.Id);
            f.AI.OnMove(held, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            var hand = f.Bot.Hand.ToList();
            if (state == "reversed") hand.Reverse();
            Check(f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single() == lurrie &&
                f.Bot.GetCardCountInDeck(C.FiendsmithEngraver) == 1,
                "Discard Lurrie with Engraver still available to send in " + state);
        }
    }

    private static void ShadowDuster()
    {
        foreach (string state in new[] { "four sets", "reversed", "two sets without preferred returns",
            "no Duster", "mandatory", "one set", "Imperial Order", "Ash then reset" })
        {
            // Stock turn three. Only the occupied opposing zones are known.
            var f = new Fixture();
            f.Bot.LifePoints = 7000;
            f.Add(C.Rose, CardLocation.MonsterZone, 0);
            f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 1);
            f.Add(C.LittleKnight, CardLocation.MonsterZone, 3);
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
            f.Add(C.CalledByTheGrave, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { C.Armadillo, C.Dispersion, C.Dispersion, C.Nepyrim, C.Armadillo,
                C.Seraphinite, C.AshBlossomJoyousSpring, C.Masquerena, C.FiendsmithsSequence, C.Fusion })
                f.Add(id, CardLocation.Grave);
            bool fallback = state == "two sets without preferred returns";
            int sets = state == "one set" ? 1 : fallback ? 2 : 4;
            for (int i = 0; i < sets; ++i)
            {
                var set = f.Enemy.SpellZone[i] = Card(0, CardLocation.SpellZone, 1);
                set.Sequence = i;
                set.Position = (int)CardPosition.FaceDownDefence;
            }
            if (state != "mandatory")
            {
                f.Hand(state == "no Duster" ? C.Raigeki : C.HarpiesFeatherDuster);
                f.Hand(fallback ? C.EffectVeiler : C.Garnet);
            }
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Standby;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            int desc = C.Shadow * 16 + 1;
            Check(f.AI.OnSelectEffectYn(shadow, -1) && !f.AI.HaveSelectedCards(),
                "Start A Bao's redraw without queuing a return with " + state);
            f.Link(shadow, desc, false);
            if (state == "Ash then reset")
            {
                f.Link(Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1), 0, true);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
                Check(f.Bot.Hand.Count == 2 && !f.AI.HaveSelectedCards(),
                    "Ash stops the redraw before any return is selected");
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Check(f.AI.OnSelectEffectYn(shadow, desc), "Reconsider A Bao after a negated standby draw");
                f.Link(shadow, desc, false);
            }
            if (state == "Imperial Order")
            {
                var order = f.Enemy.SpellZone[0] = Card(61740673, CardLocation.SpellZone, 1);
                f.Link(order, 0, true);
                f.AI.OnChainSolved(2);
            }
            f.Duel.SolvingChainIndex = 1;

            // The five new hand cards have no updated attack values at the return prompt.
            foreach (int id in new[] { state == "mandatory" ? C.HarpiesFeatherDuster : C.Armadillo,
                C.Hollow, C.Hollow, fallback ? C.Raigeki : C.Fusion, C.Dispersion })
            {
                var drawn = f.Hand(id);
                typeof(ClientCard).GetProperty("Attack").SetValue(drawn, 0, null);
                f.AI.OnMove(drawn, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            }
            var offers = f.Bot.Hand.ToArray();
            if (state == "reversed") Array.Reverse(offers);
            var returned = f.AI.OnSelectCard(offers, 5, 5, HintMsg.ToDeck, false);
            Check(returned.Count == 5 && returned.Distinct().Count() == 5 && returned.All(c => offers.Contains(c)),
                "Return five distinct offered cards with " + state);
            bool keep = state != "mandatory" && state != "one set" && state != "Imperial Order" && state != "no Duster";
            if (!fallback && state != "mandatory")
                Check(returned[0].Id == C.Garnet && returned[1].Id == C.Fusion,
                    "Preserve the usual Garnet and Fusion returns with " + state);
            if (state == "four sets" || state == "no Duster")
                Check(returned.SequenceEqual((keep ? new[] { 1, 5, 2, 3, 4 } : new[] { 1, 5, 0, 2, 3 }).Select(i => offers[i])),
                    "Respect the stock return order and both Hollowcore copies with " + state);
            foreach (var card in returned.ToArray()) f.Pay(card, CardLocation.Deck);
            f.End(false, 1);
            Check(f.Bot.HasInHand(C.HarpiesFeatherDuster) == keep && !f.AI.HaveSelectedCards(),
                "Keep a usable Duster only with alternatives and multiple backrow cards with " + state);
            if (!keep) continue;
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            var duster = f.Bot.Hand.Single(c => c.Id == C.HarpiesFeatherDuster);
            var menu = Activate(duster, 0);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == duster, "Use retained Duster before battle with " + state);
        }
    }

    private static void ShadowFollow()
    {
        ShadowFollowUp(C.HarpiesFeatherDuster, C.Garnet, "stock", "reversed", "Armadillo", "cleared", "no offer",
            "no public Mirror", "blocker", "no Lacrima", "reset", "5500", "5501", "7400", "7401");
    }

    private static void ShadowPlain()
    {
        ShadowFollowUp(C.Dispersion, C.Armadillo, "stock", "reversed", "resolved", "Jar of Greed", "Call of the Haunted",
            "no public Mirror", "no Zirconia", "no spell offer", "no offer", "reset", "7200", "7201");
    }

    private static void ShadowGarnet()
    {
        ShadowFollowUp(C.Dispersion, C.Garnet, "stock", "reversed", "resolved", "Jar of Greed", "Call of the Haunted",
            "no public Mirror", "no Master", "one Knight", "two Knights", "compacted slots", "no spell offer", "no offer", "reset",
            "7400", "7401");
    }

    private static void ShadowFairies()
    {
        ShadowFollowUp(C.Dispersion, C.Quartz, "stock", "reversed", "resolved", "Jar of Greed", "Mind Crush",
            "no public Mirror", "no spell offer", "no offer", "reset", "7000", "7001");
        ShadowFollowUp(C.Dispersion, C.Nepyrim, "stock", "reversed", "resolved", "Jar of Greed", "both Fairies",
            "no public Mirror", "no spell offer", "no offer", "reset", "7050", "7051");
    }

    private static void ShadowRevive()
    {
        ShadowFollowUp(0, C.Hollow, "stock", "unknown effect", "stale menu", "reversed", "no public Mirror", "no normal", "no Shadow",
            "lost offer", "Imperm", "Crow", "Iron Wall", "reset", "7400", "7401", "8150", "8151");
    }

    private static void ShadowReviveQuartz()
    {
        ShadowFollowUp(0, C.Quartz, "stock", "reversed", "Garnet", "no public Mirror", "no Lacrima",
            "no normal", "lost offer", "reset", "7000", "7001", "8950", "8951");
    }

    private static void ShadowReviveArmadillo()
    {
        ShadowFollowUp(0, C.Armadillo, "stock", "reversed", "Garnet", "Quartz", "no public Mirror", "no Lacrima",
            "no normal", "no Shadow", "no search", "Ash", "lost offer", "reset", "7200", "7201", "9150", "9151");
    }

    private static void ShadowReviveNepyrim()
    {
        ShadowFollowUp(0, C.Lazuli, "stock", "reversed", "Veiler", "spare Armadillo", "Hollowcore",
            "no public Mirror", "no Lacrima", "no Nepyrim", "no normal", "no Shadow", "lost offer",
            "lost target", "Imperm", "Crow", "Iron Wall", "reset", "7400", "7401", "8950", "8951");
    }

    private static void ShadowNormalNepyrim()
    {
        ShadowFollowUp(0, C.Nepyrim, "stock", "spare", "reversed", "Quartz", "Garnet", "no public Mirror",
            "no Lacrima", "no normal", "no Shadow", "no search", "Ash", "lost offer", "reset",
            "7050", "7051", "9000", "9001");
    }

    private static void ShadowLazuliRedraw()
    {
        ShadowFollowUp(C.Lazuli, C.Armadillo, "stock", "reversed", "Garnet", "no public Mirror", "no Lacrima",
            "no Nepyrim", "no normal", "no Shadow", "no search", "Ash", "lost target", "Crow", "reset",
            "7200", "7201", "8750", "8751");
        ShadowFollowUp(C.Lazuli, C.Nepyrim, "stock", "reversed", "Quartz", "no public Mirror", "no Lacrima",
            "no Nepyrim", "no normal", "no Shadow", "no search", "Ash", "lost offer", "Imperm",
            "7050", "7051", "8600", "8601");
        ShadowFollowUp(C.Lazuli, C.Quartz, "stock", "reversed", "Armadillo", "no public Mirror", "no Lacrima",
            "no Nepyrim", "no normal", "no Shadow", "lost offer", "Iron Wall", "7000", "7001", "8550", "8551");
    }

    private static void ShadowCrimsonRedraw()
    {
        ShadowFollowUp(C.Lazuli, C.LacrimaTheCrimsonTears, "stock", "reversed", "Garnet", "Armadillo", "Quartz",
            "no public Mirror", "no Lacrima", "no Nepyrim", "no normal", "no Shadow", "no send", "Ash",
            "lost offer", "lost target", "Crow", "Imperm", "Iron Wall", "reset", "6700", "6701", "8250", "8251");
    }

    private static void ShadowLazuliNormal()
    {
        ShadowFollowUp(C.Lazuli, C.Hollow, "stock", "reversed", "no public Mirror", "no Lacrima", "no Nepyrim",
            "no normal", "no Shadow", "unknown effect", "lost offer", "Crow", "Imperm", "Iron Wall", "reset",
            "6100", "6101", "7450", "7451", "7600", "8050", "8051");
    }

    private static void ShadowEngraverRedraw()
    {
        ShadowFollowUp(C.Lazuli, C.FiendsmithEngraver, "stock", "duplicate Fusion", "reversed", "no public Mirror",
            "no Lacrima", "no Nepyrim", "no Sequence", "no Shadow", "unknown effect", "reset", "Crow", "Imperm",
            "Ash", "no Engraver offer", "wrong offset", "negated Engraver", "7050", "7051", "8850", "8851");
    }

    private static void NepyrimAfterImperm()
    {
        ShadowFollowUp(C.InfiniteImpermanence, C.Nepyrim, "stock", "plain", "reversed", "no marker", "unknown draw",
            "active Shadow", "no public Mirror", "no Master", "one Hollowcore", "no Fusion", "no Dispersion",
            "no safe column", "no normal", "no search", "Ash", "no spell offer", "returned to hand", "counter",
            "reset", "7050", "7051", "9900", "9901");
    }

    private static void ArmadilloAfterImperm()
    {
        ShadowFollowUp(C.InfiniteImpermanence, C.Armadillo, "stock", "plain", "reversed", "counter",
            "no marker", "active Shadow", "no public Mirror", "no Zirconia", "no normal", "no safe column",
            "no Deck Nepyrim", "no Fusion", "no recovery offer", "no fuel", "no search", "Ash", "no spell offer",
            "returned to hand", "negated recovery", "reset", "7200", "7201", "9900", "9901");
    }

    private static void SpentMaxxAfterImperm()
    {
        ShadowFollowUp(C.InfiniteImpermanence, C.Dispersion, C.MaxxC, "stock", "plain", "reversed", "Solemn",
            "no public Mirror", "no marker", "active Shadow", "no Lacrima", "no Armadillo", "no Deck Nepyrim",
            "lost Armadillo", "spent normal", "no Fusion", "no recovery offer", "no Zirconia", "no safe column",
            "unknown effect", "reset", "7201", "9900", "9901");
    }

    private static void MoonAfterSolemn()
    {
        ShadowFollowUp(C.InfiniteImpermanence, C.Dispersion, C.MaxxC, "Moon stock", "Moon reversed", "Moon 5500",
            "Moon 5501", "Moon 6900", "Moon 6901", "Moon no counter", "Moon hand", "Moon normal spent",
            "Moon reset", "Moon lost Moon offer", "Moon lost Requiem offer", "Moon negated tribute",
            "Moon negated send", "Moon no Engraver offer", "Moon negated Engraver");
        ShadowFollowUp(C.InfiniteImpermanence, C.HarpiesFeatherDuster, C.MaxxC, "Moon Duster");
    }

    private static void CounterMoon(Fixture f, ClientCard shadow, string state)
    {
        // The observed counter took 8000 down to 6500. Isolate other LP
        // thresholds at the next menu, after the last spell has left hand.
        int life;
        if (int.TryParse(state, out life)) f.Enemy.LifePoints = life;
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
        }
        if (state == "normal spent")
        {
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
        }
        var little = f.Bot.MonsterZone[3];
        typeof(ClientCard).GetProperty("LinkMarker").SetValue(little, little.Data.LinkMarker, null);
        if (state == "5500" || state == "6901" || state == "no counter" || state == "Duster" ||
            state == "hand" || state == "normal spent" || state == "reset")
        {
            var menu = SmithMenu(f);
            if (state == "hand") menu.SummonableCards.Add(f.Hand(C.EffectVeiler));
            Check(f.Select(menu, C.Sprind, C.MoonOfTheClosedHeaven) != f.Extra(C.MoonOfTheClosedHeaven) &&
                !f.AI.HaveSelectedCards(), "Keep S:P beside the disabled Shadow in " + state);
            return;
        }
        SmithMoon(f, shadow, little, null, state);
    }

    private static bool SearchAfterImperm(Fixture f, ClientCard shadow, ClientCard fusion, string state)
    {
        bool reverse = state == "reversed";
        bool plain = state == "plain" || state == "no safe column";
        var spell = f.Bot.Hand.Single();
        if (state == "no Armadillo") f.Add(C.Armadillo, CardLocation.Grave);
        if (state == "no Deck Nepyrim") f.Add(C.Nepyrim, CardLocation.Removed);
        if (state == "no Fusion") f.Pay(fusion, CardLocation.Removed);
        if (state == "spent normal")
        {
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
        }
        if (state == "no safe column")
        {
            f.Add(C.HarpiesFeatherDuster, CardLocation.SpellZone, 0).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.Raigeki, CardLocation.SpellZone, 4).Position = (int)CardPosition.FaceDownDefence;
        }
        int desc = spell.Id * 16;
        var menu = Activate(shadow, C.Shadow * 16);
        if (state != "no Fusion" && state != "no recovery offer") Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        Fixture.Offer(menu, spell, state == "unknown effect" ? -1 : desc);
        menu.CanBattlePhase = true;
        menu.SpellSetableCards.Add(spell);
        var links = new[] { C.Sprind, C.MoonOfTheClosedHeaven };
        if (reverse) Array.Reverse(links);
        bool moon = state.StartsWith("Moon ", StringComparison.Ordinal);
        bool search = state == "stock" || state == "plain" || reverse || state == "Solemn" || moon ||
            state == "lost Armadillo" || state == "7201" || state == "9900";
        var selected = f.Select(menu, links);
        // Beyond the four attackers' 9900 damage the general Fusion fallback is still available.
        if (state == "9901")
        {
            Check(selected == spell && f.AI.OnSelectOption(new[] { desc + 2, desc + 1 }) == 1 &&
                !f.AI.HaveSelectedCards(), "Use the normal Fusion mode outside the Zirconia finish");
            return false;
        }
        Check((selected == spell) == search && !f.AI.HaveSelectedCards(),
            "Evaluate the last Dispersion after Maxx C and Imperm in " + state);
        if (!search) return false;

        uint place = f.AI.OnSelectPlace(spell.Id, 1, 0x1900u);
        Check(place == (plain ? 0x100u : 0x800u), "Use the safe Dispersion column in " + state);
        f.Pay(spell, CardLocation.SpellZone);
        f.Bot.SpellZone[spell.Sequence = plain ? 0 : 3] = spell;
        var options = new[] { desc + 1, desc + 2 };
        if (reverse) Array.Reverse(options);
        Check(options[f.AI.OnSelectOption(options)] == desc + 2, "Search instead of fusing with the last Dispersion");
        f.Link(spell, desc, false);
        if (state == "Solemn" || moon)
        {
            var counter = f.Enemy.SpellZone[1];
            counter.SetId(78114463);
            counter.Position = (int)CardPosition.FaceUpAttack;
            f.Enemy.LifePoints -= 1500;
            f.Link(counter, counter.Id * 16, true);
            f.Duel.NegatedChainIndexList.Add(1);
            f.Pay(spell, CardLocation.Grave);
            f.AI.OnChainSolved(2);
            f.FinishChain();
            f.Enemy.SpellZone[counter.Sequence] = null;
            counter.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(counter);
            Check(f.Bot.Hand.Count == 0 && f.Bot.HasInDeck(C.Armadillo) && f.Bot.Graveyard.Contains(spell) &&
                !f.AI.HaveSelectedCards(), "A stopped Dispersion leaves no Normal Summon in hand");
            if (moon) CounterMoon(f, shadow, state.Substring(5));
            return false;
        }

        f.Duel.SolvingChainIndex = 1;
        if (state == "lost Armadillo") f.Add(C.Armadillo, CardLocation.Grave);
        var choices = new[] { C.Lazuli, C.Garnet, C.Nepyrim, C.Quartz, C.Armadillo, C.Hollow }
            .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0)))
            .Concat(f.Bot.Banished).ToList();
        if (reverse) choices.Reverse();
        var pick = f.AI.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single();
        int expected = state == "lost Armadillo" ? C.Nepyrim : C.Armadillo;
        Check(choices.Contains(pick) && pick.Id == expected && !f.AI.HaveSelectedCards(),
            "Use the offered search after Imperm in " + state);
        if (pick.Location == CardLocation.Removed) f.Pay(pick, CardLocation.Hand);
        else
        {
            var added = f.Hand(pick.Id);
            f.AI.OnMove(added, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        }
        f.End(false);
        f.Pay(spell, CardLocation.Grave);
        return pick.Id == C.Armadillo;
    }

    private static void Main2ImpermColumns()
    {
        foreach (int slot in new[] { 1, 3 })
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Standby;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.CalledByTheGrave, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
            f.Link(shadow, C.Shadow * 16 + 1, false);
            var trap = f.Enemy.SpellZone[slot] = Card(C.InfiniteImpermanence, CardLocation.SpellZone, 1);
            trap.Sequence = slot;
            f.Link(trap, 0, true);
            f.Duel.CurrentChainInfo.Last().Targets.Add(shadow);
            typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
            f.AI.OnHintZone(1, 0x100 << slot);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            f.Enemy.SpellZone[slot] = null;
            trap.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(trap);

            // No Normal Summon or Main Phase 1 Fusion plan preceded these placement prompts.
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
            foreach (int hint in new[] { 0, C.Dispersion, C.Fusion })
                Check(f.AI.OnSelectPlace(hint, 1, 0x1900u) == (slot == 1 ? 0x100u : 0x800u),
                    "Use a safe Main Phase 2 column after opposing Imperm in slot " + slot + " with hint " + hint);
            if (slot != 1) continue;
            Check(f.AI.OnSelectPlace(0, 1, 0x1800u) == 0x1000u, "Use the only safe offered edge");
            Check(f.AI.OnSelectPlace(0, 1, 0x800u) == 0x800u, "Honor the sole offered negated column");
            Check(f.AI.OnSelectPlace(0, 1, 0x9u) == 0x8u && f.AI.OnSelectPlace(0, 1, 0x19000000u) == 0x8000000u,
                "Preserve monster and opposing zone preferences");
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            Check(f.AI.OnSelectPlace(0, 1, 0x1900u) == 0x800u, "Restore the usual column on a new turn");
        }
    }

    private static void SmithAfterImperm()
    {
        ShadowFollowUp(C.InfiniteImpermanence, C.Dispersion, "stock", "plain", "reversed", "no marker", "active Shadow",
            "no public Mirror", "no Lacrima", "no Moon", "no Requiem", "no Deck Crimson", "no Deck Engraver",
            "no initial Moon", "Skill Drain", "spent Requiem", "previous Requiem",
            "no normal", "lost Moon offer", "lost Requiem offer", "negated tribute", "negated send",
            "no Engraver offer", "wrong offset", "negated Engraver", "reset", "6600", "6700", "6701", "8500", "8501");
        ShadowFollowUp(C.InfiniteImpermanence, C.Lazuli, "stock", "plain", "reversed", "no public Mirror", "6100");
    }

    private static void MoonPartners()
    {
        foreach (int partner in new[] { C.Lazuli, C.Lurrie, C.AshBlossomJoyousSpring })
            ShadowFollowUp(C.InfiniteImpermanence, C.Dispersion, partner, "stock", "reversed", "6701", "8501",
                "no public Mirror", "no initial Moon", "negated send");
    }

    private static void RecycleRequiem(Fixture f)
    {
        var card = SmithBody(f, C.FiendsmithsRequiem, 5);
        f.Pay(card, CardLocation.Grave);
        f.Pay(card, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(card);
    }

    private static MainPhase SmithMenu(Fixture f)
    {
        var menu = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in f.Bot.GetFaceupMonsters().Where(c => c.Id == C.Shadow && f.Bot.Hand.Count > 0))
            Fixture.Offer(menu, card, C.Shadow * 16);
        foreach (var card in f.Bot.Graveyard.Where(c => c.Id == C.Fusion ||
            f.Bot.HasInMonstersZone(C.LacrimaTheCrimsonTears) && c.IsCode(C.FiendsmithsRequiem, C.FiendsmithsSequence)))
            Fixture.Offer(menu, card, card.Id * 16 + 1);
        foreach (var spell in f.Bot.Hand.Where(c => c.Id == C.Dispersion))
        {
            menu.SpellSetableCards.Add(spell);
            Fixture.Offer(menu, spell, C.Dispersion * 16);
        }
        return menu;
    }

    private static void SmithImpermTurn(Fixture f, ClientCard shadow, string state)
    {
        bool reverse = state == "reversed";
        var little = f.Bot.MonsterZone[3];
        typeof(ClientCard).GetProperty("LinkMarker").SetValue(little, little.Data.LinkMarker, null);
        if (state == "Skill Drain")
        {
            var drain = f.Enemy.SpellZone[4] = Card(82732705, CardLocation.SpellZone, 1);
            drain.Sequence = 4;
        }
        if (state == "spent Requiem") RecycleRequiem(f);
        if (state == "no Moon") f.Add(C.MoonOfTheClosedHeaven, CardLocation.Removed);
        if (state == "no Requiem") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
        if (state == "no Deck Crimson")
            while (f.Bot.HasInDeck(C.LacrimaTheCrimsonTears)) f.Add(C.LacrimaTheCrimsonTears, CardLocation.Removed);
        if (state == "no Deck Engraver") f.Add(C.FiendsmithEngraver, CardLocation.Removed);
        var partner = f.Bot.Hand.First();
        var held = f.Bot.Hand.Single(c => c != partner);
        var before = SmithMenu(f);
        if (state != "no normal") before.SummonableCards.Add(partner);
        if (held.Id == C.Lazuli) before.SummonableCards.Insert(reverse ? 0 : 1, held);
        foreach (var card in before.SummonableCards)
            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = before.SummonableCards.IndexOf(card);
        bool use = state == "stock" || state == "plain" || reverse || state == "6701" || state == "8500" ||
            state == "previous Requiem" ||
            state == "lost Moon offer" || state == "lost Requiem offer" || state == "negated tribute" ||
            state == "negated send" || state == "no Engraver offer" || state == "wrong offset" || state == "negated Engraver";
        var links = new[] { C.Sprind, C.MoonOfTheClosedHeaven };
        var chosen = f.Select(before, state == "no Moon" || state == "no initial Moon" ? new[] { C.Sprind } : links);
        Check(chosen == (use ? partner : state == "6100" || state == "6600" ? held : null) && !f.AI.HaveSelectedCards(),
            "Evaluate " + partner.Name + " before battle after Imperm with " + held.Name + " in " + state);
        if (!use) return;

        f.Pay(partner, CardLocation.MonsterZone);
        f.Bot.MonsterZone[partner.Sequence = 2] = partner;
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 64) == -1 &&
            !f.AI.HaveSelectedCards(), "Keep the last card instead of paying disabled Shadow");
        SmithMoon(f, shadow, partner, held, state);
    }

    private static void SmithMoon(Fixture f, ClientCard shadow, ClientCard partner, ClientCard held, string state)
    {
        bool last = partner.Id == C.LittleKnight;
        bool reverse = state == "reversed";
        var links = new[] { C.Sprind, C.MoonOfTheClosedHeaven };
        if (reverse) Array.Reverse(links);
        if (state == "lost Moon offer")
        {
            Check(f.Select(SmithMenu(f), C.Sprind) == null && !f.AI.HaveSelectedCards(), "No substitute for a missing Moon offer");
            return;
        }
        var linkMenu = SmithMenu(f);
        var available = links;
        if (partner.Id == C.Lurrie)
        {
            Fixture.Offer(linkMenu, f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence), C.FiendsmithsSequence * 16 + 1);
            available = links.Concat(new[] { C.FiendsmithsRequiem }).ToArray();
        }
        Check(f.Select(linkMenu, available) == f.Extra(C.MoonOfTheClosedHeaven), "Link into Moon before battle");
        var bodies = f.Bot.GetFaceupMonsters().ToList();
        if (reverse) bodies.Reverse();
        foreach (var expected in new[] { partner, shadow })
        {
            var picked = f.AI.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, true).Single();
            Check(picked == expected && bodies.Remove(picked), "Spend only " + expected.Name + " for Moon");
        }
        f.AI.CleanSelectMaterials();
        f.Pay(partner, CardLocation.Grave);
        f.Pay(shadow, CardLocation.Grave);
        // Spending both Links leaves the Extra Monster Zone available.
        var moon = SmithBody(f, C.MoonOfTheClosedHeaven, last ? 6 : 2);
        if (state == "lost Requiem offer")
        {
            Check(f.Select(SmithMenu(f), C.Sprind) == null && !f.AI.HaveSelectedCards(), "Keep Moon if Requiem is unavailable");
            return;
        }
        links[reverse ? 0 : 1] = C.FiendsmithsRequiem;
        Check(f.Select(SmithMenu(f), links) == f.Extra(C.FiendsmithsRequiem) &&
            f.AI.OnSelectCard(new[] { moon }, 1, 1, HintMsg.LinkMaterial, true).Single() == moon,
            last ? "Convert Moon to Requiem with Rose and Caesar" :
                "Convert the offered Moon to Requiem and preserve the three attackers");
        f.AI.CleanSelectMaterials();
        f.Pay(moon, CardLocation.Grave);
        var requiem = SmithBody(f, C.FiendsmithsRequiem, last ? 6 : 2);
        int call = requiem.Id * 16;
        Check(f.AI.OnSelectChain(new[] { requiem }, new[] { call }, new[] { false }, 128) == 0,
            "Use the Requiem tribute on summon");
        f.Link(requiem, call, false);
        f.Pay(requiem, CardLocation.Grave);
        var caesar = f.Bot.MonsterZone[1];
        Check(f.AI.OnSelectChain(new[] { caesar }, new[] { caesar.Id * 16 }, new[] { false }, 0) == -1,
            "Leave both materials under Caesar during Requiem");
        if (state == "negated tribute")
        {
            f.End(true);
            Check(f.Bot.Graveyard.Contains(requiem) && !f.AI.HaveSelectedCards(), "Negated Requiem stays tributed");
            return;
        }
        f.Duel.SolvingChainIndex = 1;
        var choices = new[] { C.LacrimaTheCrimsonTears, C.LacrimaTheCrimsonTears, C.FiendsmithEngraver }
            .Select(id => Card(id, CardLocation.Deck, 0)).ToArray();
        if (reverse) Array.Reverse(choices);
        var pick = f.AI.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single();
        Check(choices.Contains(pick) && pick.Id == C.LacrimaTheCrimsonTears, "Summon Crimson instead of Engraver");
        var crimson = f.Add(pick.Id, CardLocation.MonsterZone, 2);
        crimson.Position = (int)f.AI.OnSelectPosition(pick.Id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.AI.OnMove(crimson, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        f.End(false);
        Check(crimson.IsAttack() && f.AI.OnSelectEffectYn(crimson, crimson.Id * 16), "Use Crimson's send in attack position");
        f.Link(crimson, crimson.Id * 16, false);
        if (state == "negated send")
        {
            f.End(true);
            Check(!f.Bot.HasInGraveyard(C.FiendsmithEngraver) && !f.AI.HaveSelectedCards(), "No Engraver after a negated send");
            return;
        }
        ResolveCrimsonSend(f, state);
        var engraver = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithEngraver);
        int summon = engraver.Id * 16 + 2;
        var menu = SmithMenu(f);
        if (state != "no Engraver offer") Fixture.Offer(menu, engraver, state == "wrong offset" ? -1 : summon);
        bool revive = state != "no Engraver offer" && state != "wrong offset";
        Check(f.Select(menu, last ? new int[0] : new[] { C.Sprind }) == (revive ? engraver : null) &&
            (revive || !f.AI.HaveSelectedCards()),
            "Evaluate the grave Engraver after Crimson in " + state);
        if (!revive) return;
        f.Link(engraver, summon, false);
        var costs = new[] { f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence), moon, requiem };
        if (partner.Id == C.Lurrie)
            costs = reverse ? new[] { costs[0], partner, moon, requiem } : new[] { requiem, moon, partner, costs[0] };
        else if (reverse) costs = new[] { moon, requiem, costs[0] };
        else if (last) costs = new[] { requiem, moon, costs[0] };
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.ToDeck, false).Single() == moon && !f.AI.HaveSelectedCards(),
            "Return Moon over Sequence and Requiem");
        f.Pay(moon, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(moon);
        if (state == "negated Engraver")
        {
            f.End(true);
            Check(f.Bot.Graveyard.Contains(engraver) && f.Bot.ExtraDeck.Contains(moon), "Negated Engraver leaves Moon paid");
            return;
        }
        f.Duel.SolvingChainIndex = 1;
        Revive(f, engraver, last ? 3 : 4, f.AI.OnSelectPosition(engraver.Id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence }));
        f.End(false);
        var battle = f.Duel.MainPhase = SmithMenu(f);
        if (last)
        {
            moon.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = 0;
            battle.SpecialSummonableCards.Add(moon);
            Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards() &&
                f.Bot.Hand.Count == 0 && caesar.OverlayCount == 2 && f.Bot.Graveyard.Contains(partner) &&
                f.Bot.GetFaceupMonsters().Where(c => c.IsAttack() && c != caesar).Sum(c => c.Attack) == 5700,
                "Count 5700 before Caesar without the spent S:P");
            return;
        }
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards() &&
            f.Bot.Hand.Single() == held && caesar.OverlayCount == 2 &&
            f.Bot.GetFaceupMonsters().Where(c => c.IsAttack() && c != caesar).Sum(c => c.Attack) == 7300,
            "Preserve the hand card and 7300 damage before Caesar");
    }

    private static void TwinNepyrim()
    {
        foreach (string state in new[] { "stock", "reversed", "one set", "empty hand", "no shield", "no second Nepyrim",
            "no public Mirror", "no sets", "no Lacrima", "no draw", "no Shadow revival", "no normal", "fifth card",
            "blocked", "no offer", "unknown effect", "negated", "reset", "5400", "5401", "7200", "7201" })
        {
            var f = new Fixture();
            int life;
            if (!int.TryParse(state, out life)) life = 6800;
            f.Bot.LifePoints = 7000;
            f.Enemy.LifePoints = life;
            f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
            if (state != "no public Mirror") f.Enemy.Graveyard.Add(Card(C.MindMirrorForce, CardLocation.Grave, 1));
            if (state != "no sets")
                for (int i = 0; i < 3; ++i)
                {
                    var set = f.Enemy.SpellZone[i] = Card(0, CardLocation.SpellZone, 1);
                    set.Sequence = i;
                    set.Position = (int)CardPosition.FaceDownDefence;
                }
            foreach (int id in new[] { C.Armadillo, C.Dispersion, C.Dispersion, C.Armadillo, C.Seraphinite,
                C.AshBlossomJoyousSpring, C.Masquerena }) f.Add(id, CardLocation.Grave);
            var sequence = f.Add(C.FiendsmithsSequence, CardLocation.Grave);
            var fusion = f.Add(C.Fusion, CardLocation.Grave);
            f.Add(C.Phantom, CardLocation.Removed);
            f.Add(C.Nepyrim, CardLocation.Removed);
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
            var first = f.Add(C.Nepyrim, CardLocation.Grave);
            var ash = f.Hand(C.AshBlossomJoyousSpring);

            // Replay the use markers that precede the post-Illusion menu.
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Standby;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            if (state != "no draw")
            {
                f.Link(shadow, C.Shadow * 16 + 1, true);
                f.End(false);
            }
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            if (state != "no Shadow revival") f.Link(shadow, C.Shadow * 16, true);
            f.Pay(shadow, CardLocation.Removed);
            f.Pay(first, CardLocation.MonsterZone);
            f.Bot.MonsterZone[first.Sequence = 2] = first;
            if (state != "no Shadow revival") f.End(false);
            var lacrima = f.Add(C.FiendsmithsLacrima, CardLocation.Grave);
            f.Link(first, C.Nepyrim * 16, false);
            f.Link(lacrima, C.FiendsmithsLacrima * 16 + 1, true);
            f.Pay(first, CardLocation.Hand);
            var engraver = f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            var imperm = f.Hand(C.InfiniteImpermanence);
            var called = f.Hand(C.CalledByTheGrave);
            f.AI.OnChainSolved(2);
            var spell = f.Hand(C.Dispersion);
            f.End(false, 1);
            f.Pay(first, CardLocation.MonsterZone);
            f.Bot.MonsterZone[first.Sequence = 2] = first;
            f.Duel.LastSummonPlayer = 0;
            if (state != "no normal") f.AI.OnSummoning();
            f.Pay(spell, CardLocation.SpellZone);
            f.Bot.SpellZone[spell.Sequence = 2] = spell;
            Check(f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 0,
                "Use Dispersion for Seraphinite after Illusion in " + state);
            f.Link(spell, C.Dispersion * 16, true);
            var hollow = f.Add(C.Hollow, CardLocation.Grave);
            var second = f.Add(C.Nepyrim, CardLocation.Grave);
            SmithBody(f, C.Seraphinite, 1);
            f.End(false);
            f.Pay(spell, CardLocation.Grave);
            f.Link(second, C.Nepyrim * 16 + 2, true);
            f.Pay(ash, CardLocation.Grave);
            f.Pay(second, CardLocation.MonsterZone);
            f.Bot.MonsterZone[second.Sequence = 3] = second;
            f.End(false);
            if (state == "no shield") f.Pay(hollow, CardLocation.Removed);
            if (state == "no second Nepyrim") f.Pay(second, CardLocation.Removed);
            if (state == "no Lacrima") f.Pay(lacrima, CardLocation.Removed);
            if (state == "fifth card") f.Add(C.Brilliant, CardLocation.SpellZone, 0);
            if (state == "blocked") f.Threat();
            if (state == "one set" || state == "empty hand")
            {
                f.Pay(imperm, CardLocation.SpellZone);
                f.Bot.SpellZone[imperm.Sequence = 2] = imperm;
                imperm.Position = (int)CardPosition.FaceDownDefence;
            }
            if (state == "empty hand")
            {
                f.Pay(called, CardLocation.SpellZone);
                f.Bot.SpellZone[called.Sequence = 1] = called;
                called.Position = (int)CardPosition.FaceDownDefence;
            }
            if (state == "reset")
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
            }
            int desc = C.FiendsmithEngraver * 16 + 2;
            bool reverse = state == "reversed";
            var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
            foreach (var card in f.Bot.Hand) menu.SpellSetableCards.Add(card);
            if (!reverse) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
            if (state != "no offer") Fixture.Offer(menu, engraver, state == "unknown effect" ? -1 : desc);
            if (reverse) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
            var action = f.Select(menu, C.MoonOfTheClosedHeaven, C.LittleKnight);
            bool use = state == "stock" || reverse || state == "one set" || state == "empty hand" ||
                state == "5401" || state == "7200" || state == "negated";
            Check((action == engraver) == use, "Evaluate Engraver beside both Nepyrims in " + state);
            if (!use) continue;

            f.Link(engraver, desc, false);
            var costs = new[] { lacrima, sequence };
            if (reverse) Array.Reverse(costs);
            Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.ToDeck, false).Single() == lacrima && !f.AI.HaveSelectedCards(),
                "Pay Lacrima over Sequence after Illusion");
            f.Pay(lacrima, CardLocation.Extra);
            f.Bot.ExtraDeck.Add(lacrima);
            if (state == "negated")
            {
                var counter = f.Enemy.SpellZone[0];
                counter.SetId(78114463);
                counter.Position = (int)CardPosition.FaceUpAttack;
                f.Enemy.LifePoints -= 1500;
                f.Link(counter, counter.Id * 16, true);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
                Check(f.Bot.Graveyard.Contains(engraver) && f.Bot.ExtraDeck.Contains(lacrima) &&
                    f.Bot.Graveyard.Contains(sequence), "Negating Engraver keeps Lacrima spent");
                continue;
            }
            f.Duel.SolvingChainIndex = 1;
            f.Pay(engraver, CardLocation.MonsterZone);
            f.Bot.MonsterZone[engraver.Sequence = 4] = engraver;
            engraver.Position = (int)f.AI.OnSelectPosition(engraver.Id,
                new[] { CardPosition.FaceUpDefence, CardPosition.FaceUpAttack });
            f.End(false);
            var battle = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
            foreach (var card in f.Bot.Hand) battle.SpellSetableCards.Add(card);
            battle.CanBattlePhase = battle.CanEndPhase = true;
            Check(f.Bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) == 7200 &&
                f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards(),
                "Battle with four attackers and keep Hollowcore for Mirror in " + state);
        }
    }

    private static void ShadowAfterAsh()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.InfiniteImpermanence, "stock", "reversed", "no set copy", "no public Mirror",
            "no Lacrima", "no Engraver", "no fuel", "no Nepyrim", "no Shadow", "unknown effect", "stale menu",
            "reserved spell", "cheaper normal", "Crow", "Imperm", "5500", "5501", "7050", "7051");
    }

    private static void ShadowNormalAfterAsh()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Garnet, "stock", "reversed", "no solved callback",
            "other link", "no marker", "unknown draw", "no public Mirror", "no normal", "no Lacrima", "reset",
            "5500", "5501", "7400", "7401");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Armadillo, "stock", "reversed", "7200", "7201");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Quartz, "stock", "reversed", "7000", "7001");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Nepyrim, "stock", "reversed", "7050", "7051");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.LacrimaTheCrimsonTears, "stock", "reversed", "6700", "6701");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Lazuli, "6100");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Hollow, "tribute");
    }

    private static void CrimsonAfterIllusion()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.DDDWaveHighKingCaesar, "stock", "reversed", "no marker",
            "other link", "reset", "no Nepyrim", "no public Mirror", "wrong Illusion", "unknown effect",
            "no Lacrima", "no set copy", "no Dispersion", "no Hollowcore", "occupied link", "Imperm", "Crow",
            "1200", "1201", "6650", "6651");
    }

    private static void CrimsonRedrawAfterIllusion()
    {
        ShadowFollowUp(C.Lazuli, C.DDDWaveHighKingCaesar, "stock", "reversed", "Crimson first", "no marker", "reset",
            "no Deck Crimson", "no Deck Engraver", "no Requiem", "no Seraphinite", "no Deck Nepyrim", "no Hollowcore",
            "no Dispersion", "wrong Illusion", "Imperm", "Crow", "1200", "1201", "8050", "8051");
    }

    private static void CrimsonAfterSolemn()
    {
        foreach (string state in new[] { "stock", "reversed", "resolved", "no Standby", "no Normal",
            "no Mirror", "no Lazuli", "no Nepyrim", "no Crimson", "no Seraphinite", "no Imperm",
            "no Fusion offer", "no Engraver offer", "unknown effect", "reset", "negated recovery",
            "3850", "3851", "5650", "5651" })
        {
            // Replay observed links before the bounce. Omit one notification at a time
            // to check the recovery independently of the earlier CL4 decision.
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Standby;
            f.Bot.LifePoints = 7000;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            if (state != "no Mirror") f.Enemy.Graveyard.Add(Card(C.MindMirrorForce, CardLocation.Grave, 1));
            for (int i = 1; i <= 3; ++i)
            {
                var set = f.Enemy.SpellZone[i] = Card(0, CardLocation.SpellZone, 1);
                set.Sequence = i;
                set.Position = (int)CardPosition.FaceDownDefence;
            }
            f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.CalledByTheGrave, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { C.Armadillo, C.Dispersion, C.Dispersion, C.Armadillo, C.Seraphinite,
                C.AshBlossomJoyousSpring, C.Masquerena, C.FiendsmithsSequence, C.Fusion })
                f.Add(id, CardLocation.Grave);
            f.Add(C.Phantom, CardLocation.Removed);
            f.Add(C.Nepyrim, CardLocation.Removed);
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
            f.Link(shadow, C.Shadow * 16 + 1, true);
            if (state == "no Standby") f.FinishChain();
            else f.End(false);
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 1);
            var engraver = f.Add(C.FiendsmithEngraver, CardLocation.Overlay);
            caesar.RawOverlays.Add(engraver.Id);
            var crimson = f.Add(C.LacrimaTheCrimsonTears, CardLocation.MonsterZone, 2);
            f.Duel.LastSummonPlayer = 0;
            if (state != "no Normal") f.AI.OnSummoning();
            f.Link(crimson, crimson.Id * 16, false);
            f.Link(Card(31321471, CardLocation.SpellZone, 1), 31321471 * 16, false);
            f.Link(caesar, caesar.Id * 16, false);
            var lacrima = f.Add(C.FiendsmithsLacrima, CardLocation.Grave);
            f.Link(shadow, C.Shadow * 16, true);
            f.Add(C.Lazuli, CardLocation.Grave);
            f.Pay(shadow, CardLocation.Removed);
            var fairy = f.Add(C.Nepyrim, CardLocation.MonsterZone, 4);
            f.AI.OnChainSolved(4);
            f.Duel.SolvingChainIndex = 3;
            f.Duel.NegatedChainIndexList.Add(2);
            f.AI.OnChainSolved(3);
            f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            f.End(false, 1);
            CrimsonAfterBounce(f, crimson, fairy, caesar, lacrima, engraver, state, true);
        }
    }

    private static void ShadowSpareAfterAsh()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Hollow, "stock", "reversed", "no marker", "other link",
            "no public Mirror", "no Lacrima", "no Nepyrim", "no Shadow", "stale menu", "Imperm", "Crow",
            "reset", "5500", "5501", "7450", "7451");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Fusion, "stock", "reversed", "no marker", "no copy",
            "no public Mirror", "no Nepyrim", "reset", "7050", "7051");
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.FiendsmithEngraver, "stock", "reversed", "no marker",
            "no public Mirror", "no Nepyrim", "reset", "7050", "7051");
    }

    private static void ShadowDispersionAfterAsh()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Dispersion, "stock", "reversed", "no marker", "other link",
            "no public Mirror", "no Lacrima", "no spell offer", "unknown effect", "no Fusion", "no Deck Nepyrim",
            "no Hollowcore", "no Seraphinite", "no space", "reset", "5500", "5501", "6600", "6601", "negated");
    }

    private static void NepyrimAfterIllusion()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Rose, "stock", "reversed", "no marker", "other link",
            "no public Mirror", "no Lacrima", "no Engraver offer", "wrong offset", "unused normal", "reset",
            "4250", "4251", "6050", "6051", "lost Lacrima", "lost Lady", "negated Engraver");
    }

    private static void SeraphiniteAfterIllusion()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.Seraphinite, "stock", "reversed", "no marker", "other link",
            "public Mirror", "no sets", "other Fiend", "lost Lacrima", "lost Fairy", "no extra normal",
            "wrong offset", "no Engraver offer", "negated Engraver", "reset", "3850", "3851", "5650", "5651");
    }

    private static void DispersionAfterIllusion()
    {
        ShadowFollowUp(C.AshBlossomJoyousSpring, C.EffectVeiler, "stock", "reversed", "no marker", "other link",
            "public Mirror", "no sets", "other Fiend", "lost Lacrima", "lost Fairy", "lost Hollowcore", "lost Fusion",
            "wrong offset", "no Engraver offer", "negated Engraver", "reset", "3850", "3851", "5650", "5651");
    }

    private static void QuartzAfterIllusion()
    {
        foreach (string state in new[] { "stock", "reversed", "Main2", "no Veiler", "no Quartz", "no Fusion target",
            "no offer", "two Nepyrim", "Garnet", "Phantom", "unknown effect", "spent Quartz", "spent normal",
            "unused normal", "Soul Drain", "negated", "reset" })
        {
            // Illusion returned the field after Quartz was Normal Summoned.
            // Lacrima recycled Sequence and left 5300 LP.
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Bot.LifePoints = 7000;
            f.Enemy.LifePoints = 5300;
            if (state == "Main2") f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            foreach (int id in new[] { C.MindMirrorForce, C.AshBlossomJoyousSpring, 78114463 })
                f.Enemy.Graveyard.Add(Card(id, CardLocation.Grave, 1));
            for (int i = 1; i <= 2; ++i)
            {
                var set = f.Enemy.SpellZone[i] = Card(0, CardLocation.SpellZone, 1);
                set.Sequence = i;
                set.Position = (int)CardPosition.FaceDownDefence;
            }
            foreach (int id in new[] { C.Armadillo, C.Dispersion, C.Dispersion, C.Nepyrim, C.Armadillo,
                C.Seraphinite, C.AshBlossomJoyousSpring, C.Masquerena, C.Fusion, C.CalledByTheGrave,
                C.FiendsmithsLacrima, C.FiendsmithEngraver })
                f.Add(id, CardLocation.Grave);
            var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
            var engraver = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithEngraver);
            var nepyrim = f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim);
            var seraphinite = f.Bot.Graveyard.Single(c => c.Id == C.Seraphinite);
            var phantom = f.Add(C.Phantom, state == "Phantom" ? CardLocation.Grave : CardLocation.Removed);
            f.Add(C.Nepyrim, CardLocation.Removed);
            var costs = new[] { seraphinite, nepyrim }.ToList();
            if (state == "no offer") costs.Remove(seraphinite);
            if (state == "two Nepyrim") costs.Add(f.Add(C.Nepyrim, CardLocation.Grave));
            if (state == "Garnet") costs.Add(f.Add(C.Garnet, CardLocation.Grave));
            if (state == "Phantom") costs.Add(phantom);
            if (state == "no Fusion target")
                f.Add(C.Seraphinite, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            if (state == "spent Quartz" || state == "reset")
            {
                var used = f.Add(C.Quartz, CardLocation.Grave);
                f.Link(used, 0, true);
                f.End(false);
                costs.Add(used);
                if (state == "reset")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
            }
            if (state == "Soul Drain") f.Enemy.SpellZone[3] = Card(C.SoulDrain, CardLocation.SpellZone, 1);
            var imperm = f.Hand(C.InfiniteImpermanence);
            var quartz = f.Add(state == "no Quartz" ? C.AshBlossomJoyousSpring : C.Quartz, CardLocation.MonsterZone, 2);
            f.Duel.LastSummonPlayer = 0;
            if (state != "unused normal") f.AI.OnSummoning();
            if (state == "spent normal") f.AI.OnSummoning();
            f.Pay(quartz, CardLocation.Hand);
            var veiler = f.Hand(state == "no Veiler" ? C.MaxxC : C.EffectVeiler);
            if (state == "reversed") costs.Reverse();
            int desc = state == "unknown effect" ? -1 : C.Fusion * 16 + 1;
            var menu = Activate(fusion, desc);
            Fixture.Offer(menu, engraver, C.FiendsmithEngraver * 16 + 2);
            menu.SpellSetableCards.Add(imperm);
            menu.CanBattlePhase = state != "Main2";
            Check(f.Select(menu) == fusion, "Recover Fusion after Illusion in " + state);
            if (state != "reversed") f.Link(fusion, desc, false);
            var paid = f.AI.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single();
            bool preserve = state == "stock" || state == "reversed" || state == "Main2" || state == "negated" || state == "reset";
            int expected = preserve ? C.Seraphinite : state == "Garnet" ? C.Garnet : state == "Phantom" ? C.Phantom : C.Nepyrim;
            Check(costs.Contains(paid) && paid.Id == expected && !f.AI.HaveSelectedCards(),
                "Preserve Nepyrim only for live Quartz recovery in " + state);
            if (!preserve) continue;
            f.Pay(paid, CardLocation.Removed);
            if (state == "reversed") f.Link(fusion, desc, false);
            if (state == "negated")
            {
                f.End(true);
                Check(f.Bot.Banished.Contains(paid) && f.Bot.Graveyard.Contains(nepyrim) &&
                    f.Bot.Graveyard.Contains(fusion) && !f.AI.HaveSelectedCards(), "A negated recovery leaves Seraphinite banished");
                continue;
            }
            f.Duel.SolvingChainIndex = 1;
            f.Pay(fusion, CardLocation.Hand);
            f.End(false);
            if (state != "stock" && state != "reversed") continue;
            var cast = Activate(engraver, C.FiendsmithEngraver * 16 + 2);
            Fixture.Offer(cast, fusion, C.Fusion * 16);
            cast.CanBattlePhase = true;
            Check(f.Select(cast) == fusion, "Cast the recovered Fusion before using Engraver in " + state);
            f.Pay(fusion, CardLocation.SpellZone);
            f.Bot.SpellZone[fusion.Sequence = 1] = fusion;
            f.Link(fusion, C.Fusion * 16, true);
            var body = f.Extra(C.Seraphinite);
            Check(f.AI.OnSelectCard(new[] { body }, 1, 1, HintMsg.SpSummon, false).Single() == body,
                "Use the remaining Seraphinite in the Extra Deck");
            var materials = new[] { quartz, veiler };
            if (state == "reversed") Array.Reverse(materials);
            Check(f.AI.OnSelectCard(materials, 1, 1, HintMsg.FusionMaterial, false).Single() == quartz &&
                f.AI.OnSelectCard(new[] { veiler }, 1, 1, HintMsg.FusionMaterial, false).Single() == veiler,
                "Use Quartz and Veiler in the two Fusion material prompts");
            f.Pay(quartz, CardLocation.Grave);
            f.Pay(veiler, CardLocation.Grave);
            SmithBody(f, C.Seraphinite, 2);
            f.End(false);
            f.Pay(fusion, CardLocation.Grave);
            Check(f.AI.OnSelectEffectYn(quartz, 0), "Use Quartz after Fusion Summoning Seraphinite");
            f.Link(quartz, 0, true);
            Check(f.AI.OnSelectCard(new[] { nepyrim }, 1, 1, HintMsg.AddToHand, false).Single() == nepyrim &&
                !f.AI.HaveSelectedCards(), "Return the preserved Nepyrim to hand");
            f.Pay(nepyrim, CardLocation.Hand);
            f.End(false);
            var extraNormal = Activate(engraver, C.FiendsmithEngraver * 16 + 2);
            Fixture.Offer(extraNormal, fusion, C.Fusion * 16 + 1);
            extraNormal.SummonableCards.Add(nepyrim);
            extraNormal.SpellSetableCards.Add(imperm);
            extraNormal.CanBattlePhase = true;
            Check(f.Select(extraNormal) == nepyrim && !f.AI.HaveSelectedCards(),
                "Use Seraphinite's extra Normal Summon before recovering Fusion again");
        }
    }

    private static void ShadowDusterFairies()
    {
        ShadowFollowUp(C.HarpiesFeatherDuster, C.Quartz, "stock", "reversed", "cleared",
            "no public Mirror", "no offer", "reset", "7000", "7001");
        ShadowFollowUp(C.HarpiesFeatherDuster, C.Nepyrim, "stock", "reversed", "cleared", "both Fairies",
            "no public Mirror", "no offer", "reset", "7050", "7051");
    }

    private static void ShadowFollowUp(int setupId, int route, params string[] states)
    {
        ShadowFollowUp(setupId, route, C.EffectVeiler, states);
    }

    private static void ShadowFollowUp(int setupId, int route, int partner, params string[] states)
    {
        bool plain = setupId != C.HarpiesFeatherDuster;
        bool afterAsh = setupId == C.AshBlossomJoyousSpring;
        bool afterImperm = setupId == C.InfiniteImpermanence;
        bool crimsonChain = afterAsh && route == C.DDDWaveHighKingCaesar;
        bool reviveFairy = afterAsh && route == C.EffectVeiler;
        bool clear = afterAsh && (route == C.Seraphinite || reviveFairy);
        bool returnedNepyrim = afterAsh && (route == C.Rose || clear);
        bool heldLazuli = setupId == C.Lazuli;
        bool crimsonDraw = heldLazuli && route == C.DDDWaveHighKingCaesar;
        bool revive = setupId == 0 || heldLazuli;
        bool armadillo = revive && route == C.Armadillo;
        bool dry = revive && route == C.Lazuli;
        bool master = setupId == C.Dispersion && route != C.Armadillo;
        bool fairy = route == C.Quartz || route == C.Nepyrim;
        bool dusterFairy = !plain && fairy;
        foreach (string state in states)
        {
            var f = new Fixture();
            int life;
            if (!int.TryParse(state, out life)) life = revive || afterImperm ? 8000 : 6500;
            if (state == "cheaper normal") life = 6100;
            f.Bot.LifePoints = 7000;
            f.Enemy.LifePoints = revive || afterImperm ? life : life + 1500;
            if (!clear && state != "no public Mirror") f.Enemy.Graveyard.Add(Card(C.MindMirrorForce, CardLocation.Grave, 1));
            else if (master || revive || dusterFairy || afterAsh || afterImperm) f.Enemy.Graveyard.Add(Card(78114463, CardLocation.Grave, 1));
            if (state == "Call of the Haunted") f.Enemy.Graveyard.Add(Card(89631139, CardLocation.Grave, 1));
            if (state == "Mind Crush") f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
            if (state == "no Zirconia") f.Add(C.Zirconia, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            if (state == "no Master") f.Add(C.Master, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            if (state == "blocker") f.Threat();
            // Isolate the CL4 thresholds after a successful 8000 LP redraw.
            if (crimsonDraw) f.Enemy.LifePoints = 8000;
            int sets = master && (state == "no public Mirror" || state == "resolved") ? 2 : 4;
            if (dusterFairy && (state == "no public Mirror" || state == "cleared")) sets = 2;
            if (revive && !crimsonDraw && (dry ? state == "reversed" || state == "no public Mirror" : state != "reversed")) sets = 2;
            for (int i = 0; i < sets; ++i)
            {
                var set = f.Enemy.SpellZone[i] = Card(0, CardLocation.SpellZone, 1);
                set.Sequence = i;
                set.Position = (int)CardPosition.FaceDownDefence;
            }
            if (afterAsh) f.Enemy.SpellZone[0] = null;
            if (state == "Iron Wall") f.Enemy.SpellZone[3] = Card(30459350, CardLocation.SpellZone, 1);
            if (state == "Crow") f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
            bool swap = afterImperm && route == C.Nepyrim;
            f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, swap ? 2 : 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.CalledByTheGrave, CardLocation.SpellZone, swap ? 1 : 2).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.Rose, CardLocation.MonsterZone, 0);
            var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 1);
            bool noEngraver = state == "no Engraver" || state == "no fuel";
            var engraver = f.Add(C.FiendsmithEngraver, noEngraver ? CardLocation.Removed : CardLocation.Overlay);
            var lacrima = f.Add(C.FiendsmithsLacrima, state == "no Lacrima" ? CardLocation.Removed : CardLocation.Overlay);
            if (!noEngraver) caesar.RawOverlays.Add(engraver.Id);
            if (state != "no Lacrima") caesar.RawOverlays.Add(lacrima.Id);
            f.Add(C.LittleKnight, CardLocation.MonsterZone, 3);
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
            foreach (int id in new[] { C.Armadillo, C.Dispersion, C.Dispersion, C.Nepyrim, C.Armadillo,
                C.Seraphinite, C.AshBlossomJoyousSpring, C.Masquerena, C.FiendsmithsSequence })
                f.Add(id, CardLocation.Grave);
            var fusion = f.Add(C.Fusion, CardLocation.Grave);
            if (state == "no Nepyrim")
            {
                f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim), CardLocation.Removed);
                // Sequence and I:P in this fixture have no proper summon history.
                if (afterAsh || heldLazuli && route == C.Hollow) f.Add(C.EffectVeiler, CardLocation.Grave);
            }
            if (plain || fairy)
            {
                f.Add(C.Phantom, CardLocation.Removed);
                f.Add(C.Nepyrim, CardLocation.Removed);
            }
            bool limited = state == "one Knight" || state == "two Knights" || state == "compacted slots";
            if (limited)
            {
                // Leave one or two Hollowcores. In the compacted pool Nepyrim is also offered.
                foreach (int id in new[] { C.Quartz, C.Quartz, C.Quartz, C.Hollow })
                    f.Add(id, CardLocation.Removed);
                if (state != "compacted slots") f.Add(C.Nepyrim, CardLocation.Removed);
                if (state == "one Knight") f.Add(C.Hollow, CardLocation.Removed);
            }
            if (state == "previous Requiem") RecycleRequiem(f);
            if (afterImperm && partner == C.MaxxC) f.Add(C.MaxxC, CardLocation.Grave);
            else f.Hand(plain ? partner : C.HarpiesFeatherDuster);
            if (afterImperm) f.Hand(route);
            else if (afterAsh)
                f.Hand(crimsonChain ? C.LacrimaTheCrimsonTears : reviveFairy ? C.Dispersion :
                    returnedNepyrim ? C.Nepyrim : state == "reserved spell" ? C.Dispersion :
                    state == "cheaper normal" ? C.Lazuli : route);
            else f.Hand(state == "duplicate Fusion" ? C.Fusion : heldLazuli ? C.Lazuli : fairy || armadillo ? C.InfiniteImpermanence :
                state == "Armadillo" ? C.EffectVeiler : C.Garnet);
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Standby;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            Check(f.AI.OnSelectEffectYn(shadow, -1), "Accept the A Bao draw with possible follow-up in " + state);
            f.Link(shadow, state == "unknown draw" ? -1 : C.Shadow * 16 + 1, !afterAsh && !afterImperm);
            if (afterImperm)
            {
                ShadowImpermTurn(f, shadow, fusion, state);
                if (state == "counter") ShadowFollowBattle(f, f.Bot.MonsterZone[2], caesar, lacrima, engraver);
                continue;
            }
            if (afterAsh)
            {
                ShadowAshChain(f, state);
                if (crimsonChain)
                {
                    ShadowCrimsonChain(f, shadow, caesar, lacrima, engraver, state);
                    continue;
                }
                if (returnedNepyrim)
                {
                    ShadowReturnedFairy(f, fusion, caesar, engraver, lacrima, state, clear);
                    continue;
                }
                bool normalRoute = route != C.InfiniteImpermanence && route != C.Hollow &&
                    route != C.Fusion && route != C.FiendsmithEngraver && route != C.Dispersion;
                ShadowStoppedDraw(f, shadow, fusion, state, normalRoute);
                if (state == "stock" || state == "7050" || state == "7450" || state == "6600" ||
                    state == "no Engraver" || state == "6100" || state == "negated")
                    ShadowFollowBattle(f, normalRoute || route == C.Dispersion ? f.Bot.MonsterZone[2] : null,
                        caesar, lacrima, noEngraver ? null : engraver);
                continue;
            }
            var draws = revive && (fairy || armadillo) ?
                new[] { C.InfiniteImpermanence, state == "Garnet" ? C.Garnet : state == "Quartz" ? C.Quartz :
                    C.AshBlossomJoyousSpring, C.Hollow, C.Hollow, route } :
                revive ? new[] { C.InfiniteImpermanence, C.InfiniteImpermanence, C.AshBlossomJoyousSpring, C.Hollow, C.Hollow } :
                fairy ? new[] { C.Hollow, state == "both Fairies" ? C.Quartz : C.Hollow, C.Fusion, C.Dispersion, route } :
                new[] { master ? C.InfiniteImpermanence : C.Armadillo,
                    limited ? C.EffectVeiler : C.Hollow, limited ? C.MaxxC : C.Hollow, C.Fusion, C.Dispersion };
            if (revive && route == C.Nepyrim && state != "spare" && state != "reversed")
                draws[2] = C.AshBlossomJoyousSpring;
            if (dry)
            {
                draws = new[] { C.Lazuli, C.InfiniteImpermanence, C.InfiniteImpermanence,
                    C.AshBlossomJoyousSpring, state == "Hollowcore" ? C.Hollow : C.AshBlossomJoyousSpring };
                if (state == "Veiler" || state == "spare Armadillo")
                    draws = new[] { C.InfiniteImpermanence, C.InfiniteImpermanence, C.AshBlossomJoyousSpring,
                        C.AshBlossomJoyousSpring, state == "Veiler" ? C.EffectVeiler : C.Armadillo };
            }
            if (heldLazuli)
            {
                int spare = state == "Garnet" ? C.Garnet : state == "Quartz" ? C.Quartz :
                    state == "Armadillo" ? C.Armadillo : C.AshBlossomJoyousSpring;
                draws = new[] { C.InfiniteImpermanence, C.InfiniteImpermanence, C.AshBlossomJoyousSpring,
                    spare, crimsonDraw ? C.LacrimaTheCrimsonTears : route };
            }
            foreach (int id in draws)
            {
                var drawn = f.Hand(id);
                typeof(ClientCard).GetProperty("Attack").SetValue(drawn, 0, null);
                f.AI.OnMove(drawn, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            }
            if (crimsonDraw)
            {
                var redraw = f.Bot.Hand.ToArray();
                var back = f.AI.OnSelectCard(redraw, 5, 5, HintMsg.ToDeck, false);
                Check(back.SequenceEqual(new[] { 0, 2, 3, 4, 5 }.Select(i => redraw[i])),
                    "Keep Lazuli and Crimson Tears before Illusion in " + state);
                foreach (var card in back) f.Pay(card, CardLocation.Deck);
                if (state == "no marker") f.FinishChain();
                else f.End(false);
                if (state == "reset")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                }
                f.Duel.Phase = DuelPhase.Main1;
                f.AI.OnNewPhase();
                f.Enemy.LifePoints = life;
                ShadowCrimsonChain(f, shadow, caesar, lacrima, engraver, state);
                continue;
            }
            if (heldLazuli && route == C.FiendsmithEngraver)
            {
                ShadowEngraverTurn(f, shadow, fusion, state);
                if (state == "stock" || state == "8850")
                    ShadowFollowBattle(f, f.Bot.MonsterZone[2], caesar, lacrima, engraver);
                continue;
            }
            if (revive)
            {
                ShadowReviveTurn(f, shadow, fusion, state);
                if (heldLazuli && route == C.Hollow && (state == "stock" || state == "8050") ||
                    route == C.LacrimaTheCrimsonTears && (state == "stock" || state == "8250") ||
                    heldLazuli && (state == "8750" || state == "8600" || state == "8550") ||
                    (route == C.Quartz || dry) && (state == "stock" || state == "8950") ||
                    armadillo && (state == "stock" || state == "9150") ||
                    route == C.Nepyrim && (state == "stock" || state == "9000"))
                    ShadowFollowBattle(f, f.Bot.MonsterZone[2], caesar, lacrima, engraver);
                continue;
            }
            int attacker = state == "Armadillo" ? C.Armadillo : route;
            var normal = f.Bot.Hand.Single(c => c.Id == attacker);
            var spell = f.Bot.Hand.Single(c => c.Id == setupId);
            var offers = f.Bot.Hand.ToArray();
            if (state == "reversed") Array.Reverse(offers);
            var returned = f.AI.OnSelectCard(offers, 5, 5, HintMsg.ToDeck, false);
            bool follow = state != "no public Mirror" && state != "blocker" && state != "no Lacrima" &&
                state != "no Zirconia" && state != "no Master" && state != "one Knight";
            // The ordinary return order already keeps Nepyrim when it is offered last.
            bool keepNormal = follow || route == C.Nepyrim;
            Check(returned.Count == 5 && returned.Distinct().Count() == 5 && returned.All(c => offers.Contains(c)) &&
                !returned.Contains(spell) && returned.Contains(normal) != keepNormal && !f.AI.HaveSelectedCards(),
                (dusterFairy ? "Evaluate " + normal.Name + " as the Duster follow-up in " :
                    fairy ? "Keep the correct Dispersion partner with " + normal.Name + " in " :
                    master ? "Keep Dispersion and reserve Garnet only for a live Master Diamond line in " :
                    plain ? "Keep Dispersion and reserve Armadillo only for a live Zirconia line in " :
                    "Reserve Duster and evaluate the second slot using the public board in ") + state);
            if ((master || dusterFairy) && state == "no public Mirror")
            {
                var order = dusterFairy ? (route == C.Nepyrim ? new[] { 4, 1, 2, 3, 5 } : new[] { 6, 4, 1, 2, 3 }) :
                    route == C.Nepyrim ? new[] { 4, 0, 1, 2, 3 } :
                    route == C.Quartz ? new[] { 6, 4, 0, 1, 2 } : new[] { 1, 5, 0, 2, 3 };
                Check(returned.SequenceEqual(order.Select(i => offers[i])),
                    "Preserve the ordinary five returns without a public Mirror for " + normal.Name);
            }
            foreach (var card in returned.ToArray()) f.Pay(card, CardLocation.Deck);
            f.End(false);
            if (!follow && !plain && !fairy) continue;

            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            int desc = plain ? C.Dispersion * 16 : 0;
            var before = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
            if (state != "reversed" && state != "no spell offer") Fixture.Offer(before, spell, desc);
            Fixture.Offer(before, shadow, C.Shadow * 16);
            Fixture.Offer(before, fusion, C.Fusion * 16 + 1);
            if (state == "reversed") Fixture.Offer(before, spell, desc);
            if (!follow && plain)
            {
                var held = keepNormal ? normal : f.Bot.Hand.Single(c => c.Id == (limited ? C.MaxxC : C.Hollow));
                Fixture.RefreshStats(held);
                if (held.Id == C.Hollow) Fixture.Offer(before, held, C.Hollow * 16);
                before.SummonableCards.Add(held);
                Check(f.AI.OnSelectIdleCmd(before).Action == MainPhaseAction.MainAction.ToBattlePhase &&
                    !f.AI.HaveSelectedCards(), "Take the open battle without spending Dispersion in " + state);
                continue;
            }
            var heldDispersion = f.Bot.Hand.FirstOrDefault(c => c.Id == C.Dispersion && c != spell);
            if (heldDispersion != null) Fixture.Offer(before, heldDispersion, C.Dispersion * 16);
            if (keepNormal)
            {
                Fixture.RefreshStats(normal);
                before.SummonableCards.Add(normal);
            }
            if (state == "no spell offer")
            {
                Check(f.AI.OnSelectIdleCmd(before).Action == MainPhaseAction.MainAction.ToBattlePhase &&
                    !f.AI.HaveSelectedCards(), "Hold " + normal.Name + " when Dispersion is unavailable before battle");
                continue;
            }
            Check(f.Select(before) == spell && !f.AI.HaveSelectedCards(),
                "Try " + spell.Name + " before committing the normal summon in " + state);
            f.Pay(spell, CardLocation.SpellZone);
            f.Bot.SpellZone[spell.Sequence = 3] = spell;
            if (plain)
            {
                var options = new[] { desc + 2, desc + 1 };
                if (state == "reversed") Array.Reverse(options);
                Check(options[f.AI.OnSelectOption(options)] == desc + 1 && !f.AI.HaveSelectedCards(),
                    "Choose the offered Fusion without preselecting materials in " + state);
            }
            f.Link(spell, desc, false);
            if (state == "resolved" || state == "two Knights" || state == "compacted slots" ||
                state == "Jar of Greed" || state == "Call of the Haunted" || state == "Mind Crush")
            {
                ShadowPlainFusion(f, spell, normal, state);
                continue;
            }
            if (state == "cleared")
            {
                Array.Clear(f.Enemy.SpellZone, 0, f.Enemy.SpellZone.Length);
                f.End(false);
                f.Pay(spell, CardLocation.Grave);
            }
            else
            {
                var trap = f.Enemy.SpellZone[1];
                trap.SetId(78114463);
                trap.Position = (int)CardPosition.FaceUpAttack;
                f.Enemy.LifePoints -= 1500;
                f.Link(trap, trap.Id * 16, true);
                bool skip = (plain || fairy) && state != "reversed";
                if (skip) f.Duel.NegatedChainIndexList.Add(1);
                f.Pay(spell, CardLocation.Grave);
                f.AI.OnChainSolved(2);
                // A negated activation can go straight from CL2 to chain end.
                if (skip) f.FinishChain();
                else f.End(true, 1);
                f.Enemy.SpellZone[1] = null;
                trap.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(trap);
            }
            if (state == "reset")
            {
                f.Duel.Turn += 2;
                if (!plain && !fairy) f.Pay(spell, CardLocation.Removed);
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
            }
            var after = f.Duel.MainPhase = Activate(shadow, C.Shadow * 16);
            Fixture.Offer(after, fusion, C.Fusion * 16 + 1);
            if (heldDispersion != null) Fixture.Offer(after, heldDispersion, C.Dispersion * 16);
            if (keepNormal && state != "no offer") after.SummonableCards.Add(normal);
            after.CanEndPhase = after.CanBattlePhase = true;
            var action = f.AI.OnSelectIdleCmd(after);
            bool summon = follow && state != "cleared" && state != "reset" && state != "no offer" &&
                life > 5500 && life <= 5500 + normal.Attack;
            Check(summon ? action.Action == MainPhaseAction.MainAction.Summon && after.SummonableCards[action.Index] == normal :
                action.Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Use the offered normal only when it closes the damage gap after " + spell.Name + " in " + state);
            if (state != "stock" && state != "Armadillo") continue;
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            f.Pay(normal, CardLocation.MonsterZone);
            f.Bot.MonsterZone[normal.Sequence = 2] = normal;
            var battle = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
            battle.CanEndPhase = battle.CanBattlePhase = true;
            Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Enter battle with the extra attacker in " + state);
            ShadowFollowBattle(f, normal, caesar, lacrima, engraver);
        }
    }

    private static void ShadowAshChain(Fixture f, string state)
    {
        // Ash stops the draw after Solemn negates Called by the Grave.
        var ash = Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1);
        f.Link(ash, -1, false);
        ash.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(ash);
        var called = f.Bot.SpellZone[2];
        var little = f.Bot.MonsterZone[3];
        Check(f.AI.OnSelectChain(new[] { called, little }, new[] { 0, C.LittleKnight * 16 + 1 },
            new[] { false, false }, 0) == 0, "Answer Ash with Called by the Grave in " + state);
        called.Position = (int)CardPosition.FaceUpAttack;
        f.Link(called, 0, false);
        Check(f.AI.OnSelectCard(new[] { ash }, 1, 1, HintMsg.Remove, false).Single() == ash,
            "Target the revealed Ash in " + state);
        var solemn = f.Enemy.SpellZone[1];
        solemn.SetId(78114463);
        solemn.Position = (int)CardPosition.FaceUpAttack;
        f.Enemy.LifePoints -= 1500;
        f.Link(solemn, solemn.Id * 16, true);
        f.AI.OnChainSolved(4);
        f.Pay(called, CardLocation.Grave);
        if (state != "no marker") f.Duel.NegatedChainIndexList.Add(3);
        f.Duel.SolvingChainIndex = 3;
        f.AI.OnChainSolved(3);
        f.Duel.SolvingChainIndex = 2;
        f.AI.OnChainSolved(2);
        // Only a marker on the actual draw link should enable the extra Normal Summon.
        if (state == "no solved callback")
        {
            f.Duel.NegatedChainIndexList.Add(1);
            f.FinishChain();
        }
        else f.End(state != "other link" && state != "no marker", 1);
        f.Enemy.SpellZone[1] = null;
        solemn.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(solemn);
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
        }
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewPhase();
    }

    private static void ShadowStoppedDraw(Fixture f, ClientCard shadow, ClientCard fusion, string state, bool normalRoute)
    {
        var veiler = f.Bot.Hand.Single(c => c.Id == C.EffectVeiler);
        var cost = f.Bot.Hand.Single(c => c != veiler);
        if (state == "no fuel") f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence), CardLocation.Removed);
        if (state == "no set copy") f.Pay(f.Bot.SpellZone[1], CardLocation.Grave);
        bool noFusion = state == "no copy" || state == "no Fusion";
        if (noFusion) f.Pay(fusion, CardLocation.Removed);
        if (state == "no Deck Nepyrim") f.Add(C.Nepyrim, CardLocation.Removed);
        if (state == "no Hollowcore")
            while (f.Bot.HasInDeck(C.Hollow)) f.Add(C.Hollow, CardLocation.Removed);
        if (state == "no Seraphinite") f.Add(C.Seraphinite, CardLocation.Removed);
        if (state == "no space") f.Add(C.AshBlossomJoyousSpring, CardLocation.MonsterZone, 2);
        // Isolate each Normal Summon ceiling from the separate revival route.
        if (normalRoute && f.Enemy.LifePoints == 5501 + cost.Attack)
            f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim), CardLocation.Removed);
        var menu = f.Duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
        int desc = C.Shadow * 16;
        bool heldDispersion = cost.Id == C.Dispersion;
        if (state == "reversed")
        {
            if (heldDispersion) Fixture.Offer(menu, cost, C.Dispersion * 16);
            Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        }
        if (state != "no Shadow") Fixture.Offer(menu, shadow, !heldDispersion && state == "unknown effect" ? -1 : desc);
        if (state != "reversed" && !noFusion) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        menu.SummonableCards.Add(veiler);
        if (cost.IsCode(C.InfiniteImpermanence, C.Fusion, C.Dispersion)) menu.SpellSetableCards.Add(cost);
        if (cost.IsCode(C.Fusion, C.FiendsmithEngraver) || heldDispersion && state != "reversed" && state != "no spell offer")
            Fixture.Offer(menu, cost, state == "unknown effect" ? -1 : cost.Id * 16);
        if (cost.IsMonster() && state != "no normal")
        {
            menu.SummonableCards.Insert(state == "reversed" ? 0 : 1, cost);
            foreach (var card in menu.SummonableCards)
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.IndexOf(card);
            if (cost.Id == C.Hollow) Fixture.Offer(menu, cost, C.Hollow * 16);
        }
        if (state == "stale menu")
        {
            Check(f.AI.OnSelectChain(new[] { shadow }, new[] { desc }, new[] { false }, 64) == -1 &&
                !f.AI.HaveSelectedCards(), "A stale idle menu cannot trigger the standalone revival");
            return;
        }
        var choice = f.AI.OnSelectIdleCmd(menu);
        if (heldDispersion && state != "reserved spell")
        {
            bool activate = state == "stock" || state == "reversed" || state == "5501" ||
                state == "6600" || state == "negated";
            bool offered = choice.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[choice.Index] == cost;
            Check(activate == offered && !f.AI.HaveSelectedCards(), "Evaluate Dispersion after Ash in " + state);
            if (activate) ShadowSeraphinite(f, cost, veiler, state);
            return;
        }
        if (state == "tribute")
        {
            Check(choice.Action != MainPhaseAction.MainAction.Summon && !f.AI.HaveSelectedCards(),
                "Do not tribute the board to Normal Summon Hollowcore");
            return;
        }
        if (normalRoute)
        {
            bool summon = state != "other link" && state != "no marker" && state != "unknown draw" &&
                state != "no public Mirror" && state != "no normal" && state != "no Lacrima" && state != "reset" &&
                f.Enemy.LifePoints > 5500 && f.Enemy.LifePoints <= 5500 + cost.Attack;
            Check((summon ? choice.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[choice.Index] == cost :
                choice.Action == MainPhaseAction.MainAction.ToBattlePhase) && !f.AI.HaveSelectedCards(),
                "Evaluate the offered " + cost.Name + " Normal Summon after Ash in " + state);
            if (!summon) return;
            f.Pay(cost, CardLocation.MonsterZone);
            f.Bot.MonsterZone[cost.Sequence = 2] = cost;
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            if (cost.IsCode(C.Nepyrim, C.Armadillo)) ShadowSummonSearch(f, cost, shadow, state);
            if (cost.Id == C.LacrimaTheCrimsonTears) ShadowCrimsonSend(f, cost, shadow, state);
            var battle = f.Duel.MainPhase = Activate(shadow, desc);
            Fixture.Offer(battle, fusion, C.Fusion * 16 + 1);
            var spell = f.Bot.Hand.FirstOrDefault(c => c.Id == C.Dispersion);
            if (spell != null) Fixture.Offer(battle, spell, C.Dispersion * 16);
            battle.CanBattlePhase = battle.CanEndPhase = true;
            Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase &&
                f.Bot.Hand.Contains(veiler) && !f.AI.HaveSelectedCards(),
                "Keep Veiler and enter battle after summoning " + cost.Name + " in " + state);
            return;
        }
        bool hollow = cost.Id == C.Hollow;
        bool use = state == "stock" || state == "reversed" || state == "no Engraver" || state == "no set copy" ||
            state == "Crow" || state == "Imperm" || state == "5501" || state == "7050" || state == "7450" ||
            hollow && state == "no Nepyrim";
        bool accepted = choice.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[choice.Index] == shadow;
        Check(accepted == use && !f.AI.HaveSelectedCards(),
            "Evaluate A Bao with Veiler and " + cost.Name + " after Ash in " + state);
        if (!use) return;
        var discard = state == "no set copy" || cost.Id == C.FiendsmithEngraver ? veiler : cost;
        var target = hollow ? cost : f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim);
        ShadowReviveResolution(f, shadow, discard, target, null, state, true);
    }

    private static void ShadowSeraphinite(Fixture f, ClientCard spell, ClientCard veiler, string state)
    {
        bool reverse = state == "reversed";
        int desc = C.Dispersion * 16;
        f.Pay(spell, CardLocation.SpellZone);
        f.Bot.SpellZone[spell.Sequence = 3] = spell;
        var options = new[] { desc + 1, desc + 2 };
        if (reverse) Array.Reverse(options);
        Check(options[f.AI.OnSelectOption(options)] == desc + 1 && !f.AI.HaveSelectedCards(),
            "Choose Fusion after the interrupted redraw in " + state);
        f.Link(spell, desc, false);
        var shadow = f.Bot.MonsterZone[4];
        if (state == "negated")
        {
            var counter = f.Enemy.SpellZone[3];
            counter.SetId(78114463);
            counter.Position = (int)CardPosition.FaceUpAttack;
            f.Enemy.LifePoints -= 1500;
            f.Link(counter, counter.Id * 16, true);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            f.Pay(spell, CardLocation.Grave);
            f.Enemy.SpellZone[3] = null;
            counter.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(counter);
            var after = f.Duel.MainPhase = Activate(shadow, C.Shadow * 16);
            Fixture.Offer(after, f.Bot.Graveyard.Single(c => c.Id == C.Fusion), C.Fusion * 16 + 1);
            after.SummonableCards.Add(veiler);
            after.CanBattlePhase = after.CanEndPhase = true;
            Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 8945664) == -1 &&
                f.AI.OnSelectIdleCmd(after).Action == MainPhaseAction.MainAction.ToBattlePhase && f.Bot.Hand.Single() == veiler &&
                f.Bot.HasInDeck(C.Nepyrim) && !f.AI.HaveSelectedCards(), "Attack after the second Solemn leaves 5000 LP");
            return;
        }
        Check(f.AI.OnSelectChain(new[] { f.Bot.MonsterZone[1], shadow },
            new[] { C.DDDWaveHighKingCaesar * 16, C.Shadow * 16 }, new[] { false, false }, 0) == -1,
            "Do not interrupt our own Dispersion");
        f.Duel.SolvingChainIndex = 1;
        var target = f.Extra(C.Seraphinite);
        var offers = new[] { target, f.Extra(C.Master) };
        if (reverse) Array.Reverse(offers);
        Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == target,
            "Pick Seraphinite over Master without using Lady");
        var lady = f.Bot.MonsterZone[0];
        var pool = new[] { C.Garnet, C.Nepyrim, C.Quartz, C.Hollow }
            .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
        pool.AddRange(new[] { veiler, lady });
        if (reverse) pool.Reverse();
        foreach (int id in new[] { C.Nepyrim, C.Hollow })
        {
            int slot = 0;
            foreach (var card in pool.Where(c => c.Location == CardLocation.Deck)) card.Sequence = slot++;
            var material = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(pool.Remove(material) && material.Id == id && material.Location == CardLocation.Deck &&
                !f.AI.HaveSelectedCards(), "Select the offered Deck material without spending Veiler or Lady in " + state);
        }
        f.Add(C.Nepyrim, CardLocation.Grave);
        f.Add(C.Hollow, CardLocation.Grave);
        var body = SmithBody(f, C.Seraphinite, 2);
        f.End(false);
        f.Pay(spell, CardLocation.Grave);
        Check(body == target && body.IsAttack() && f.Bot.MonsterZone[0] == lady && f.Bot.Hand.Single() == veiler &&
            f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 8421504) == -1,
            "Keep A Bao and the attack position Seraphinite");
        var battle = f.Duel.MainPhase = Activate(shadow, C.Shadow * 16);
        Fixture.Offer(battle, f.Bot.Graveyard.Single(c => c.Id == C.Fusion), C.Fusion * 16 + 1);
        battle.CanBattlePhase = battle.CanEndPhase = true;
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards(),
            "Enter battle with 6600 damage available before Caesar");
    }

    private static void ShadowReturnedFairy(Fixture f, ClientCard fusion, ClientCard caesar,
        ClientCard engraver, ClientCard lacrima, string state, bool clear)
    {
        bool reverse = state == "reversed";
        var nepyrim = f.Bot.Hand.SingleOrDefault(c => c.Id == C.Nepyrim);
        var veiler = f.Bot.Hand.Single(c => c.Id == C.EffectVeiler);
        var imperm = f.Bot.SpellZone[1];
        if (clear)
        {
            var before = f.Duel.MainPhase = Activate(f.Bot.MonsterZone[4], C.Shadow * 16);
            Fixture.Offer(before, fusion, C.Fusion * 16 + 1);
            before.SummonableCards.Add(veiler);
            if (nepyrim != null) before.SummonableCards.Add(nepyrim);
            else Fixture.Offer(before, f.Bot.Hand.Single(c => c.Id == C.Dispersion), C.Dispersion * 16);
            before.CanBattlePhase = before.CanEndPhase = true;
            Check(f.AI.OnSelectIdleCmd(before).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Without public Mirror keep the Normal Summon before Illusion");
        }
        else
        {
            f.Pay(nepyrim, CardLocation.MonsterZone);
            f.Bot.MonsterZone[nepyrim.Sequence = 2] = nepyrim;
            f.Duel.LastSummonPlayer = 0;
            if (state != "unused normal") f.AI.OnSummoning();
            ShadowSummonSearch(f, nepyrim, f.Bot.MonsterZone[4], state);
        }

        // Caesar detached Lacrima. Illusion returned our field and
        // Lacrima recycled Sequence for 1200, halved after Nepyrim's search.
        caesar.RawOverlays.Clear();
        if (state != "no Lacrima") f.Pay(lacrima, CardLocation.Grave);
        else f.Add(C.LacrimaTheCrimsonTears, CardLocation.Grave);
        var sequence = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence);
        if (state != "no Lacrima") f.Link(lacrima, C.FiendsmithsLacrima * 16 + 1, false);
        f.Pay(sequence, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(sequence);
        f.Pay(imperm, CardLocation.Hand);
        if (!clear) f.Pay(nepyrim, CardLocation.Hand);
        foreach (var card in f.Bot.GetFaceupMonsters().ToArray())
        {
            f.Pay(card, CardLocation.Extra);
            f.Bot.ExtraDeck.Add(card);
        }
        f.Pay(engraver, CardLocation.Grave);
        if (state != "no Lacrima") f.End(false);
        if (clear)
        {
            f.Enemy.LifePoints = 5300;
            if (nepyrim == null) ShadowSpellRecovery(f, fusion, engraver, veiler, imperm, state);
            else ShadowExtraNormal(f, fusion, engraver, nepyrim, veiler, imperm, state);
            ShadowRecoveryControls(f, state);
            ShadowRevivedEngraver(f, fusion, engraver, lacrima, imperm, state, true);
            return;
        }
        int life;
        f.Enemy.LifePoints = int.TryParse(state, out life) ? life : 5900;

        int desc = C.Dispersion * 16;
        var spell = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpellSetableCards.Add(imperm);
        menu.SpellSetableCards.Add(spell);
        if (!reverse) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        Fixture.Offer(menu, spell, desc);
        if (state != "no Engraver offer")
            Fixture.Offer(menu, engraver, state == "wrong offset" ? -1 : C.FiendsmithEngraver * 16 + 2);
        if (reverse) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        bool rose = state == "stock" || reverse || state == "4250" || state == "4251" || state == "6050" ||
            state == "lost Lacrima" || state == "lost Lady" || state == "negated Engraver";
        Check(f.Select(menu) == spell, "Use Dispersion with the returned Nepyrim in " + state);
        f.Pay(spell, CardLocation.SpellZone);
        f.Bot.SpellZone[spell.Sequence = 3] = spell;
        var options = new[] { desc + 1, desc + 2 };
        if (reverse) Array.Reverse(options);
        int mode = options[f.AI.OnSelectOption(options)];
        if (state == "unused normal")
        {
            Check(mode == desc + 2, "Keep the original search when the Normal Summon remains available");
            return;
        }
        Check(mode == desc + 1 && !f.AI.HaveSelectedCards(), "Use the offered Fusion mode in " + state);
        f.Link(spell, desc, true);
        var offers = new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite), f.Extra(C.Master) };
        if (reverse) Array.Reverse(offers);
        var target = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
        Check(offers.Contains(target) && (target.Id == C.Rose) == rose,
            "Evaluate Lady Rose after Illusion in " + state);
        if (!rose) return;
        var pool = new[] { C.Garnet, C.Quartz, C.Hollow }
            .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
        for (int i = 0; i < pool.Count; ++i) pool[i].Sequence = i;
        pool.AddRange(new[] { nepyrim, f.Extra(C.Seraphinite) });
        if (reverse) pool.Reverse();
        Check(f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single() == nepyrim,
            "Use the returned Fairy from hand");
        pool.Remove(nepyrim);
        var partner = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
        Check(pool.Contains(partner) && partner.Id == C.Hollow && partner.Location == CardLocation.Deck,
            "Use Deck Hollowcore over Quartz and Seraphinite");
        f.Add(C.Hollow, CardLocation.Grave);
        f.Pay(nepyrim, CardLocation.Grave);
        var lady = SmithBody(f, C.Rose, 2);
        f.End(false);
        f.Pay(spell, CardLocation.Grave);
        int revive = C.Nepyrim * 16 + 2;
        Check(lady == target && lady.IsAttack() && f.AI.OnSelectEffectYn(nepyrim, revive),
            "Use Nepyrim from the GY after making Lady Rose");
        f.Link(nepyrim, revive, true);
        var costs = new[] { veiler, imperm };
        if (reverse) Array.Reverse(costs);
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.ToGrave, false).Single() == veiler &&
            !f.AI.HaveSelectedCards(), "Send Veiler and keep the returned Impermanence");
        f.Pay(veiler, CardLocation.Grave);
        f.Pay(nepyrim, CardLocation.MonsterZone);
        f.Bot.MonsterZone[nepyrim.Sequence = 1] = nepyrim;
        nepyrim.Position = (int)f.AI.OnSelectPosition(C.Nepyrim, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.End(false);
        Check(nepyrim.IsAttack() && f.Bot.Hand.Single() == imperm, "Revive the returned Nepyrim in attack position");
        if (state == "lost Lady") f.Pay(lady, CardLocation.Removed);
        if (state == "lost Lacrima")
        {
            f.Pay(lacrima, CardLocation.Removed);
            f.Add(C.LacrimaTheCrimsonTears, CardLocation.Grave);
        }
        ShadowRevivedEngraver(f, fusion, engraver, lacrima, imperm, state);
    }

    private static void ShadowExtraNormal(Fixture f, ClientCard fusion, ClientCard engraver, ClientCard nepyrim,
        ClientCard veiler, ClientCard imperm, string state)
    {
        bool reverse = state == "reversed";
        int desc = C.FiendsmithEngraver * 16 + 2;
        for (int pass = 0; pass < 2; ++pass)
        {
            var menu = Activate(fusion, C.Fusion * 16 + 1);
            Fixture.Offer(menu, engraver, desc);
            menu.SpellSetableCards.Add(imperm);
            menu.CanBattlePhase = true;
            menu.SummonableCards.Add(nepyrim);
            menu.SummonableCards.Insert(pass == 0 ? 1 : 0, veiler);
            foreach (var card in menu.SummonableCards)
                card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.IndexOf(card);
            Check(f.Select(menu) == nepyrim, "Use Nepyrim for the offered Normal Summon after Illusion in " + state);
            f.Pay(nepyrim, CardLocation.MonsterZone);
            f.Bot.MonsterZone[nepyrim.Sequence = 2 - pass] = nepyrim;
            f.Duel.LastSummonPlayer = 0;
            if (pass == 0 || state != "no extra normal") f.AI.OnSummoning();
            if (pass != 0) break;
            ShadowSummonSearch(f, nepyrim, null, state);
            var spell = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
            var cast = Activate(fusion, C.Fusion * 16 + 1);
            Fixture.Offer(cast, engraver, desc);
            Fixture.Offer(cast, spell, C.Dispersion * 16);
            cast.CanBattlePhase = true;
            Check(f.Select(cast) == spell, "Use the searched Dispersion after the first Normal Summon");
            f.Pay(spell, CardLocation.SpellZone);
            f.Bot.SpellZone[spell.Sequence = 3] = spell;
            var options = new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 };
            Check(f.AI.OnSelectOption(options) == 0, "Keep the original Fusion mode without a public Mirror");
            f.Link(spell, C.Dispersion * 16, true);
            var bodies = new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite), f.Extra(C.Master) };
            Check(f.AI.OnSelectCard(bodies, 1, 1, HintMsg.SpSummon, false).Single() == bodies[1],
                "Use Seraphinite for the extra Normal Summon");
            var pool = new[] { C.Garnet, C.Quartz, C.Hollow }
                .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
            for (int i = 0; i < pool.Count; ++i) pool[i].Sequence = i;
            pool.AddRange(new[] { veiler, nepyrim, bodies[0] });
            Check(f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single() == nepyrim,
                "Use the on-field Nepyrim with Quartz");
            pool.Remove(nepyrim);
            var partner = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(pool.Contains(partner) && partner.Id == C.Quartz && partner.Location == CardLocation.Deck,
                "Send the offered Deck Quartz for its recovery");
            var quartz = f.Add(C.Quartz, CardLocation.Grave);
            f.Pay(nepyrim, CardLocation.Grave);
            SmithBody(f, C.Seraphinite, 2);
            f.End(false);
            f.Pay(spell, CardLocation.Grave);
            Check(f.AI.OnSelectEffectYn(quartz, 0), "Use Quartz after making Seraphinite");
            f.Link(quartz, 0, true);
            var cards = f.Bot.Graveyard.Where(c => c.IsCode(C.Nepyrim, C.Seraphinite)).Reverse().ToArray();
            if (reverse) Array.Reverse(cards);
            nepyrim = f.AI.OnSelectCard(cards, 1, 1, HintMsg.AddToHand, false).Single();
            Check(cards.Contains(nepyrim) && nepyrim.Id == C.Nepyrim, "Recover an offered Nepyrim over Seraphinite");
            f.Pay(nepyrim, CardLocation.Hand);
            f.End(false);
        }
    }

    private static void ShadowSpellRecovery(Fixture f, ClientCard fusion, ClientCard engraver, ClientCard veiler,
        ClientCard imperm, string state)
    {
        var spell = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
        var menu = Activate(fusion, C.Fusion * 16 + 1);
        Fixture.Offer(menu, spell, C.Dispersion * 16);
        Fixture.Offer(menu, engraver, C.FiendsmithEngraver * 16 + 2);
        menu.SummonableCards.Add(veiler);
        menu.SpellSetableCards.Add(spell);
        menu.SpellSetableCards.Add(imperm);
        menu.CanBattlePhase = true;
        Check(f.Select(menu) == spell, "Use Dispersion after Illusion without a Normal Summon");
        f.Pay(spell, CardLocation.SpellZone);
        f.Bot.SpellZone[spell.Sequence = 3] = spell;
        Check(f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 0,
            "Fuse with two Deck materials after Illusion");
        f.Link(spell, C.Dispersion * 16, true);
        var bodies = new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite) };
        Check(f.AI.OnSelectCard(bodies, 1, 1, HintMsg.SpSummon, false).Single() == bodies[1],
            "Keep Seraphinite when Veiler can pay for Nepyrim");
        var pool = new[] { C.Garnet, C.Nepyrim, C.Quartz, C.Hollow }
            .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
        pool.AddRange(new[] { veiler, bodies[0] });
        foreach (int id in new[] { C.Nepyrim, C.Hollow })
        {
            int slot = 0;
            foreach (var card in pool.Where(c => c.Location == CardLocation.Deck)) card.Sequence = slot++;
            var material = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(pool.Remove(material) && material.Id == id && material.Location == CardLocation.Deck,
                "Use Deck Nepyrim then Hollowcore after Illusion");
        }
        f.Add(C.Hollow, CardLocation.Grave);
        var nepyrim = f.Add(C.Nepyrim, CardLocation.Grave);
        SmithBody(f, C.Seraphinite, 2);
        f.End(false);
        f.Pay(spell, CardLocation.Grave);
        int revive = C.Nepyrim * 16 + 2;
        Check(f.AI.OnSelectEffectYn(nepyrim, revive), "Use the newly sent Nepyrim");
        f.Link(nepyrim, revive, true);
        Check(f.AI.OnSelectCard(new[] { veiler, imperm }, 1, 1, HintMsg.ToGrave, false).Single() == veiler,
            "Send Veiler to revive Nepyrim after Illusion");
        f.Pay(veiler, CardLocation.Grave);
        f.Pay(nepyrim, CardLocation.MonsterZone);
        f.Bot.MonsterZone[nepyrim.Sequence = 1] = nepyrim;
        nepyrim.Position = (int)f.AI.OnSelectPosition(C.Nepyrim, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.End(false);
        ShadowSummonSearch(f, nepyrim, null, state);
        if (state == "lost Fusion") f.Pay(f.Bot.Hand.Single(c => c.Id == C.Fusion), CardLocation.Removed);
        if (state == "lost Hollowcore") f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.Hollow), CardLocation.Removed);
    }

    private static void ShadowRecoveryControls(Fixture f, string state)
    {
        int life;
        if (int.TryParse(state, out life)) f.Enemy.LifePoints = life;
        if (state == "public Mirror") f.Enemy.Graveyard.Add(Card(C.MindMirrorForce, CardLocation.Grave, 1));
        if (state == "no sets") f.Enemy.SpellZone[2] = f.Enemy.SpellZone[3] = null;
        if (state == "lost Fairy") f.Pay(f.Bot.MonsterZone[1], CardLocation.Removed);
        if (state == "lost Lacrima") f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsLacrima), CardLocation.Removed);
        if (state == "lost Lacrima" || state == "other Fiend") f.Add(C.LacrimaTheCrimsonTears, CardLocation.Grave);
    }

    private static void ShadowRevivedEngraver(Fixture f, ClientCard fusion, ClientCard engraver, ClientCard lacrima,
        ClientCard imperm, string state, bool clear = false, ClientCard crimson = null)
    {
        bool reverse = state == "reversed";
        bool fusionFirst = crimson == null ? !reverse : reverse;
        int desc = C.FiendsmithEngraver * 16 + 2;
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpellSetableCards.Add(imperm);
        if (fusionFirst) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        if (state != "no Engraver offer") Fixture.Offer(menu, engraver, state == "wrong offset" ? -1 : desc);
        if (!fusionFirst) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        var heldFusion = f.Bot.Hand.FirstOrDefault(c => c.Id == C.Fusion);
        if (heldFusion != null)
        {
            menu.SpellSetableCards.Add(heldFusion);
            Fixture.Offer(menu, heldFusion, C.Fusion * 16);
        }
        var action = f.Bot.GetMonsterCount() < 2 ? f.Select(menu) : f.Select(menu, C.MoonOfTheClosedHeaven, C.LittleKnight);
        bool use = clear ? state == "stock" || reverse || state == "3851" || state == "5650" || state == "negated Engraver" :
            state != "4250" && state != "lost Lady" && state != "lost Lacrima";
        Check((action == engraver) == use, "Evaluate Engraver alongside Nepyrim in " + state);
        if (!use) return;
        if (reverse) f.Link(engraver, desc, false);
        var costs = crimson == null ? new[] { lacrima } :
            new[] { crimson, lacrima, f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence) };
        if (reverse) Array.Reverse(costs);
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.ToDeck, false).Single() == (crimson ?? lacrima),
            "Return the offered " + (crimson ?? lacrima).Name + " for Engraver");
        if (crimson == null)
        {
            f.Pay(lacrima, CardLocation.Extra);
            f.Bot.ExtraDeck.Add(lacrima);
        }
        else f.Pay(crimson, CardLocation.Deck);
        if (!reverse) f.Link(engraver, desc, false);
        if (state == "negated Engraver")
        {
            var counter = f.Enemy.SpellZone[3];
            counter.SetId(78114463);
            counter.Position = (int)CardPosition.FaceUpAttack;
            f.Enemy.LifePoints -= 1500;
            f.Link(counter, counter.Id * 16, true);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            Check(f.Bot.Graveyard.Contains(engraver) && f.Bot.ExtraDeck.Contains(lacrima) && !f.AI.HaveSelectedCards(),
                "Negated Engraver leaves the cost paid and no queued cards");
            return;
        }
        f.Duel.SolvingChainIndex = 1;
        f.Pay(engraver, CardLocation.MonsterZone);
        f.Bot.MonsterZone[engraver.Sequence = 3] = engraver;
        engraver.Position = (int)f.AI.OnSelectPosition(engraver.Id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.Duel.LastSummonPlayer = 0;
        f.Duel.LastSummonedCards.Clear();
        f.Duel.LastSummonedCards.Add(engraver);
        f.AI.OnSpSummoned();
        f.End(false);
        Check(engraver.IsAttack() && f.Bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) == (clear ? 5650 : 6050),
            "Revive Engraver in attack position beside Nepyrim and the Fusion");
        var battle = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
        battle.SpellSetableCards.Add(imperm);
        if (heldFusion != null)
        {
            battle.SpellSetableCards.Add(heldFusion);
            Fixture.Offer(battle, heldFusion, C.Fusion * 16);
        }
        if (crimson != null) Fixture.Offer(battle, f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence),
            C.FiendsmithsSequence * 16 + 1);
        foreach (int id in new[] { C.MoonOfTheClosedHeaven, C.FiendsmithsRequiem, C.FiendsmithsSequence, C.LittleKnight })
        {
            if (crimson != null && id == C.FiendsmithsSequence) continue;
            var link = f.Extra(id);
            link.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = battle.SpecialSummonableCards.Count;
            battle.SpecialSummonableCards.Add(link);
        }
        battle.CanBattlePhase = battle.CanEndPhase = true;
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards(),
            "Keep the three attackers instead of recovering Fusion");
        if (!clear) ShadowRoseBattle(f, reverse);
    }

    private static void ShadowRoseBattle(Fixture f, bool reverse)
    {
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        foreach (int id in new[] { C.Nepyrim, C.FiendsmithEngraver, C.Rose })
        {
            battle.AttackableCards.Clear();
            foreach (var card in f.Bot.GetFaceupMonsters().Where(c => !c.Attacked))
            {
                card.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                battle.AttackableCards.Add(card);
            }
            var action = f.AI.OnSelectBattleCmd(battle);
            Check(action.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[action.Index].Id == id,
                "Attack with Nepyrim, Engraver and then Lady Rose");
            var attacker = f.Bot.BattlingMonster = battle.AttackableCards[action.Index];
            if (id == C.Rose)
            {
                var trap = f.Enemy.SpellZone[2];
                trap.SetId(C.MindMirrorForce);
                trap.Position = (int)CardPosition.FaceUpAttack;
                f.Link(trap, trap.Id * 16, false);
                var hollow = f.Bot.Graveyard.Single(c => c.Id == C.Hollow);
                int negate = C.Hollow * 16 + 1;
                Check(f.AI.OnSelectChain(new[] { hollow }, new[] { negate }, new[] { false }, 0) == 0,
                    "Use Hollowcore when Mirror threatens Lady Rose");
                var fuel = f.Bot.Graveyard.Where(c => c.IsCode(C.Dispersion, C.Fusion, C.Seraphinite, C.Nepyrim)).ToList();
                if (!reverse) fuel.Reverse();
                var paid = f.AI.OnSelectCard(fuel, 2, 2, HintMsg.Remove, false);
                Check(paid.Distinct().Count() == 2 && paid.All(c => fuel.Contains(c) && c.Id == C.Dispersion),
                    "Banish two offered Dispersions while keeping Fusion");
                f.Pay(hollow, CardLocation.Removed);
                foreach (var cost in paid) f.Pay(cost, CardLocation.Removed);
                f.Link(hollow, negate, true);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
            }
            attacker.Attacked = true;
            f.Enemy.LifePoints -= attacker.Attack;
            f.Bot.BattlingMonster = null;
        }
        Check(f.Enemy.LifePoints <= 0 && !f.AI.HaveSelectedCards(), "The three attacks cover the remaining LP");
    }

    private static void ShadowCrimsonChain(Fixture f, ClientCard shadow, ClientCard caesar,
        ClientCard lacrima, ClientCard engraver, string state)
    {
        bool reverse = state == "reversed";
        int desc = C.Shadow * 16;
        var crimson = f.Bot.Hand.Single(c => c.Id == C.LacrimaTheCrimsonTears);
        var cost = f.Bot.Hand.Single(c => c != crimson);
        bool successful = cost.Id == C.Lazuli;
        var menu = f.Duel.MainPhase = Activate(shadow, desc);
        menu.CanBattlePhase = menu.CanEndPhase = true;
        menu.SummonableCards.Add(cost);
        menu.SummonableCards.Add(crimson);
        Fixture.RefreshStats(crimson);
        f.Pay(crimson, CardLocation.MonsterZone);
        f.Bot.MonsterZone[crimson.Sequence = 2] = crimson;
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        Check(f.AI.OnSelectEffectYn(crimson, crimson.Id * 16), "Use Crimson Tears before Illusion in " + state);
        f.Link(crimson, crimson.Id * 16, false);
        var illusion = f.Enemy.SpellZone[3];
        illusion.SetId(31321471); // Illusion of the Winter Raven Witch
        illusion.Position = (int)CardPosition.FaceUpAttack;
        f.Link(illusion, state == "wrong Illusion" ? -1 : illusion.Id * 16, false);
        int caesarDesc = caesar.Id * 16;
        Check(f.AI.OnSelectChain(new[] { caesar, shadow, f.Bot.MonsterZone[3] },
            new[] { caesarDesc, desc, C.LittleKnight * 16 + 1 }, new[] { false, false, false }, 0) == 0,
            "Answer Illusion with Caesar before considering A Bao in " + state);
        f.Link(caesar, caesarDesc, false);
        var detached = state == "no Lacrima" ? engraver : lacrima;
        caesar.RawOverlays.Remove(detached.Id);
        f.Pay(detached, CardLocation.Grave);
        if (state == "no set copy") f.Pay(f.Bot.SpellZone[1], CardLocation.Removed);
        if (state == "no Deck Crimson") f.Add(C.LacrimaTheCrimsonTears, CardLocation.Removed);
        if (state == "no Deck Engraver") f.Add(C.FiendsmithEngraver, CardLocation.Removed);
        if (state == "no Deck Nepyrim") f.Add(C.Nepyrim, CardLocation.Removed);
        if (state == "no Requiem") f.Add(C.FiendsmithsRequiem, CardLocation.Removed);
        if (state == "no Seraphinite") f.Add(C.Seraphinite, CardLocation.Removed);
        if (state == "no Dispersion") f.Add(C.Dispersion, CardLocation.Removed);
        if (state == "no Hollowcore")
            while (f.Bot.HasInDeck(C.Hollow)) f.Add(C.Hollow, CardLocation.Removed);
        if (state == "occupied link")
        {
            var trap = f.Enemy.SpellZone[2];
            trap.SetId(C.InfiniteImpermanence);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Link(trap, 0, false);
        }

        bool use = state == "stock" || reverse || state == "Imperm" || state == "Crow" ||
            state == "1201" || state == "6650" || state == "8050" || state == "Crimson first";
        int response = f.AI.OnSelectChain(new[] { shadow }, new[] { state == "unknown effect" ? -1 : desc },
            new[] { false }, 0);
        Check(response == (use ? 0 : -1) && !f.AI.HaveSelectedCards(),
            "Evaluate A Bao as CL4 after Caesar in " + state);
        if (!use) return;

        f.Link(shadow, desc, false);
        Check(f.AI.OnSelectCard(new[] { cost }, 1, 1, HintMsg.Discard, false).Single() == cost,
            "Pay " + cost.Name + " after detaching Lacrima");
        f.Pay(cost, CardLocation.Grave);
        var modes = new[] { desc + 2, desc + 3 };
        if (reverse) Array.Reverse(modes);
        Check(modes[f.AI.OnSelectOption(modes)] == desc + 3 && !f.AI.HaveSelectedCards(),
            "Choose temporary banishment on the fourth link");
        Check(f.AI.OnSelectChain(new[] { caesar }, new[] { caesarDesc }, new[] { false }, 0) == -1 &&
            !f.AI.HaveSelectedCards(), "Decline Caesar against our own fourth link");
        var fairy = f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim);
        if (state == "Imperm" || state == "Crow")
        {
            var enemy = state == "Crow" ? f.Enemy.Hand.Single() : f.Enemy.SpellZone[2];
            enemy.SetId(state == "Crow" ? 24508238 : C.InfiniteImpermanence);
            enemy.Position = (int)CardPosition.FaceUpAttack;
            f.Link(enemy, state == "Crow" ? enemy.Id * 16 : 0, true);
            if (state == "Crow")
            {
                f.Enemy.Hand.Remove(enemy);
                enemy.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(enemy);
                f.Pay(fairy, CardLocation.Removed);
            }
            else f.Duel.NegatedChainIndexList.Add(4);
            f.AI.OnChainSolved(5);
        }
        f.Duel.SolvingChainIndex = 4;
        if (state == "Imperm")
            Check(f.Bot.MonsterZone[4] == shadow && f.Bot.Graveyard.Contains(cost) && !f.AI.HaveSelectedCards(),
                "Negating the fourth link leaves the discard spent and A Bao on the field");
        else
        {
            f.Pay(shadow, CardLocation.Removed);
            var targets = f.Bot.Graveyard.Where(c => c.IsCode(C.Nepyrim, C.Masquerena,
                C.FiendsmithsSequence, C.FiendsmithsLacrima, C.EffectVeiler)).ToList();
            if (!reverse) targets.Reverse();
            var target = f.AI.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single();
            Check(targets.Contains(target) && (state == "Crow" ? target != fairy : target == fairy),
                "Use the current revival offers on CL4 in " + state);
            if (target == fairy)
                Check(f.AI.OnSelectPosition(target.Id, new[] { CardPosition.FaceUpAttack,
                    CardPosition.FaceUpDefence }) == CardPosition.FaceUpAttack, "Revive Nepyrim in attack position on CL4");
            f.Pay(target, CardLocation.MonsterZone);
            f.Bot.MonsterZone[target.Sequence = 4] = target;
        }
        f.AI.OnChainSolved(4);
        f.Duel.SolvingChainIndex = 3;
        f.Duel.NegatedChainIndexList.Add(2);
        f.AI.OnChainSolved(3);
        f.Enemy.SpellZone[3] = null;
        illusion.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(illusion);
        ResolveCrimsonSend(f, state);
        if (successful && (state == "stock" || reverse || state == "Crimson first"))
            CrimsonAfterBounce(f, crimson, fairy, caesar, lacrima, engraver, state);
    }

    private static void CrimsonAfterBounce(Fixture f, ClientCard crimson, ClientCard fairy, ClientCard caesar,
        ClientCard lacrima, ClientCard engraver, string state, bool solo = false)
    {
        // Lacrima returns the milled copy. Caesar releases the other Engraver on the bounce.
        f.Link(fairy, C.Nepyrim * 16, false);
        f.Link(lacrima, C.FiendsmithsLacrima * 16 + 1, true);
        f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithEngraver), CardLocation.Deck);
        var called = f.Bot.SpellZone[2];
        var imperm = f.Bot.SpellZone[1];
        foreach (var card in new[] { called, imperm, crimson, fairy }) f.Pay(card, CardLocation.Hand);
        caesar.RawOverlays.Clear();
        foreach (var card in f.Bot.GetFaceupMonsters().ToArray())
        {
            f.Pay(card, CardLocation.Extra);
            f.Bot.ExtraDeck.Add(card);
        }
        f.Pay(engraver, CardLocation.Grave);
        f.AI.OnChainSolved(2);
        f.Enemy.LifePoints -= 1200;
        var spell = f.Hand(C.Dispersion);
        f.End(false, 1);
        f.Pay(spell, CardLocation.SpellZone);
        f.Bot.SpellZone[spell.Sequence = 2] = spell;
        Check(f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 0,
            "Fuse for Seraphinite after Crimson Tears returns to hand");
        f.Link(spell, C.Dispersion * 16, !solo);
        if (solo)
        {
            CrimsonFusionRecovery(f, spell, fairy, crimson, imperm, called, engraver, lacrima, state);
            return;
        }
        var second = f.Add(C.Nepyrim, CardLocation.Grave);
        f.Add(C.Hollow, CardLocation.Grave);
        SmithBody(f, C.Seraphinite, 2);
        f.End(false);
        f.Pay(spell, CardLocation.Grave);
        f.Link(second, C.Nepyrim * 16 + 2, true);
        var offers = state == "Crimson first" ? new[] { crimson, imperm, called, fairy } :
            new[] { fairy, called, crimson, imperm };
        if (state == "reversed") Array.Reverse(offers);
        Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.ToGrave, false).Single() == fairy &&
            !f.AI.HaveSelectedCards(), "Send the returned Nepyrim and keep Crimson Tears in " + state);
    }

    private static void CrimsonFusionRecovery(Fixture f, ClientCard spell, ClientCard fairy, ClientCard crimson,
        ClientCard imperm, ClientCard called, ClientCard engraver, ClientCard lacrima, string state)
    {
        bool reverse = state == "reversed";
        if (state == "resolved")
        {
            f.End(false);
            f.Pay(spell, CardLocation.Grave);
        }
        else
        {
            var counter = f.Enemy.SpellZone[2];
            counter.SetId(78114463);
            counter.Position = (int)CardPosition.FaceUpAttack;
            f.Enemy.LifePoints -= 1500;
            f.Link(counter, counter.Id * 16, true);
            f.Pay(spell, CardLocation.Grave);
            f.Duel.NegatedChainIndexList.Add(1);
            f.AI.OnChainSolved(2);
            if (reverse) f.End(true, 1);
            else f.FinishChain();
            f.Enemy.SpellZone[2] = null;
            counter.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(counter);
        }
        var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
        var lazuli = f.Bot.Graveyard.Single(c => c.Id == C.Lazuli);
        if (state == "no Lazuli") f.Pay(lazuli, CardLocation.Removed);
        if (state == "no Nepyrim") f.Pay(fairy, CardLocation.Removed);
        if (state == "no Crimson") f.Pay(crimson, CardLocation.Removed);
        if (state == "no Imperm") f.Pay(imperm, CardLocation.Removed);
        if (state == "no Seraphinite") f.Add(C.Seraphinite, CardLocation.Removed);
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
        }
        int life;
        if (int.TryParse(state, out life)) f.Enemy.LifePoints = life;
        if (state == "resolved") f.Enemy.LifePoints = 5300;
        int recover = C.Fusion * 16 + 1;
        int revive = C.FiendsmithEngraver * 16 + 2;
        var menu = new MainPhase { CanBattlePhase = true };
        if (f.Bot.Hand.Contains(imperm)) menu.SpellSetableCards.Add(imperm);
        menu.SpellSetableCards.Add(called);
        if (reverse) Fixture.Offer(menu, engraver, revive);
        if (state != "no Fusion offer") Fixture.Offer(menu, fusion, state == "unknown effect" ? -1 : recover);
        if (!reverse && state != "no Engraver offer") Fixture.Offer(menu, engraver, revive);
        bool use = state == "stock" || reverse || state == "negated recovery" || state == "3850" ||
            state == "3851" || state == "5650";
        Check((f.Select(menu) == fusion) == use, "Evaluate Fusion after Dispersion in " + state);
        if (!use) return;

        var costs = new[] { lazuli, f.Bot.Graveyard.Single(c => c.Id == C.Seraphinite) };
        if (reverse) Array.Reverse(costs);
        f.Link(fusion, recover, false);
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single() == lazuli && !f.AI.HaveSelectedCards(),
            "Banish Lazuli instead of the spent Seraphinite");
        f.Pay(lazuli, CardLocation.Removed);
        if (state == "negated recovery")
        {
            f.End(true);
            Check(f.Bot.Banished.Contains(lazuli) && f.Bot.Graveyard.Contains(fusion) && !f.AI.HaveSelectedCards(),
                "The paid Lazuli stays banished when Fusion cannot return");
            return;
        }
        f.Duel.SolvingChainIndex = 1;
        f.Pay(fusion, CardLocation.Hand);
        f.End(false);
        var cast = Activate(engraver, revive);
        Fixture.Offer(cast, fusion, C.Fusion * 16);
        foreach (var card in new[] { imperm, called, fusion }) cast.SpellSetableCards.Add(card);
        cast.CanBattlePhase = true;
        Check(f.Select(cast) == fusion, "Cast the recovered Fusion before using Engraver");
        f.Pay(fusion, CardLocation.SpellZone);
        f.Bot.SpellZone[fusion.Sequence = 2] = fusion;
        f.Link(fusion, C.Fusion * 16, true);
        var body = f.Extra(C.Seraphinite);
        var materials = new[] { fairy, crimson };
        if (reverse) Array.Reverse(materials);
        Check(f.AI.OnSelectCard(new[] { body }, 1, 1, HintMsg.SpSummon, false).Single() == body &&
            f.AI.OnSelectCard(materials, 1, 1, HintMsg.FusionMaterial, false).Single() == fairy &&
            f.AI.OnSelectCard(new[] { crimson }, 1, 1, HintMsg.FusionMaterial, false).Single() == crimson,
            "Fuse hand Nepyrim and Crimson Tears into Seraphinite");
        f.Pay(fairy, CardLocation.Grave);
        f.Pay(crimson, CardLocation.Grave);
        SmithBody(f, C.Seraphinite, 2);
        f.End(false);
        f.Pay(fusion, CardLocation.Grave);
        int desc = C.Nepyrim * 16 + 2;
        Check(f.AI.OnSelectEffectYn(fairy, desc), "Use Nepyrim sent from hand by Fusion");
        f.Link(fairy, desc, true);
        var hand = new[] { imperm, called };
        if (reverse) Array.Reverse(hand);
        Check(f.AI.OnSelectCard(hand, 1, 1, HintMsg.ToGrave, false).Single() == imperm,
            "Send Imperm on resolution and keep Called");
        f.Pay(imperm, CardLocation.Grave);
        f.Pay(fairy, CardLocation.MonsterZone);
        f.Bot.MonsterZone[fairy.Sequence = 1] = fairy;
        fairy.Position = (int)f.AI.OnSelectPosition(C.Nepyrim, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.End(false);
        ShadowRevivedEngraver(f, fusion, engraver, lacrima, called, state, true, crimson);
    }

    private static void ShadowCrimsonSend(Fixture f, ClientCard crimson, ClientCard shadow, string state)
    {
        int send = crimson.Id * 16;
        Check(f.AI.OnSelectEffectYn(crimson, send), "Use Crimson Tears after the Normal Summon");
        f.Link(crimson, send, false);
        Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 0) == -1 &&
            !f.AI.HaveSelectedCards(), "Wait for the Crimson Tears send before paying for A Bao in " + state);
        if (state == "Ash")
        {
            f.Link(Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1), C.AshBlossomJoyousSpring * 16, true);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            Check(!f.Bot.HasInGraveyard(C.FiendsmithEngraver) && f.Bot.Hand.Single().Id == C.Lazuli,
                "A negated send leaves Lazuli available and Engraver in the Deck");
            return;
        }
        ResolveCrimsonSend(f, state);
    }

    private static void ResolveCrimsonSend(Fixture f, string state)
    {
        f.Duel.SolvingChainIndex = 1;
        var targets = new[] { Card(C.Tract, CardLocation.Deck, 0), Card(C.FiendsmithEngraver, CardLocation.Deck, 0) };
        if (state == "reversed") Array.Reverse(targets);
        var selected = f.AI.OnSelectCard(targets, 1, 1, HintMsg.ToGrave, false).Single();
        Check(targets.Contains(selected) && selected.Id == C.FiendsmithEngraver && !f.AI.HaveSelectedCards(),
            "Send the offered Engraver with Crimson Tears");
        var sent = f.Add(selected.Id, CardLocation.Grave);
        f.AI.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        f.End(false, 1);
    }

    private static void ShadowSummonSearch(Fixture f, ClientCard monster, ClientCard shadow, string state)
    {
        int search = monster.Id * 16;
        Check(f.AI.OnSelectEffectYn(monster, search), "Accept the optional " + monster.Name + " search in " + state);
        f.Link(monster, search, false);
        if (shadow != null)
            Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 0) == -1 &&
                !f.AI.HaveSelectedCards(), "Wait for the search before paying for A Bao in " + state);
        if (state == "Ash")
        {
            f.Link(Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1), C.AshBlossomJoyousSpring * 16, true);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            Check(f.Bot.Hand.Single().IsCode(C.Hollow, C.Lazuli, C.EffectVeiler) || f.Bot.Hand.Single().Id == C.AshBlossomJoyousSpring &&
                f.Bot.HasInGraveyard(C.FiendsmithEngraver), "A negated search leaves the retained card");
            return;
        }
        f.Duel.SolvingChainIndex = 1;
        bool armadillo = monster.Id == C.Armadillo;
        int expected = armadillo ? C.Nepyrim : f.Bot.HasInDeck(C.Dispersion) ? C.Dispersion : C.Fusion;
        var ids = armadillo ? new[] { C.Lazuli, C.Garnet, C.Nepyrim, C.Quartz, C.Hollow } :
            new[] { C.Dispersion, C.Fusion, C.Lazuli, C.Garnet, C.Quartz, C.Hollow };
        var choices = ids.SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id))
            .Select(i => Card(id, CardLocation.Deck, 0))).ToArray();
        for (int i = 0; i < choices.Length; ++i) choices[i].Sequence = i;
        if (state == "reversed") Array.Reverse(choices);
        var selected = f.AI.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single();
        Check(selected == choices.Single(c => c.Id == expected) && !f.AI.HaveSelectedCards(),
            "Search " + selected.Name + " with " + monster.Name + " in " + state);
        var added = f.Hand(selected.Id);
        f.AI.OnMove(added, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        f.End(false);
    }

    private static void ShadowReviveTurn(Fixture f, ClientCard shadow, ClientCard fusion, string state)
    {
        bool reverse = state == "reversed";
        var offers = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(offers);
        var normal = offers.FirstOrDefault(c => c.Id == C.Garnet) ?? offers.FirstOrDefault(c => c.Id == C.Armadillo) ??
            offers.FirstOrDefault(c => c.Id == C.Quartz) ?? offers.FirstOrDefault(c => c.Id == C.Nepyrim) ??
            offers.FirstOrDefault(c => c.Id == C.LacrimaTheCrimsonTears) ?? offers.Single(c => c.Id == C.Lazuli);
        bool lazuli = normal.Id == C.Lazuli;
        bool crimson = normal.Id == C.LacrimaTheCrimsonTears;
        bool quartz = normal.Id == C.Quartz;
        bool armadillo = normal.Id == C.Armadillo;
        bool nepyrim = normal.Id == C.Nepyrim;
        bool dry = !offers.Any(c => c.Id == C.Hollow);
        int costId = dry ? (offers.Any(c => c.Id == C.Lazuli) ? C.Lazuli : C.EffectVeiler) : C.Hollow;
        var returned = f.AI.OnSelectCard(offers, 5, 5, HintMsg.ToDeck, false);
        int threshold = lazuli ? 6100 : crimson ? 6700 : quartz ? 7000 : armadillo ? 7200 : nepyrim ? 7050 : 7400;
        int ceiling = dry ? threshold + 1550 : lazuli ? 8050 : quartz ? 8950 : armadillo ? 9150 : nepyrim ? 9000 : 8150;
        bool line = state != "no public Mirror" && state != "Iron Wall" && (lazuli || state != "no Nepyrim") &&
            state != "no Lacrima" && f.Enemy.LifePoints > threshold && f.Enemy.LifePoints <= ceiling;
        // The original return keeps these attackers and returns Lazuli.
        bool keep = armadillo || nepyrim || crimson || line;
        var kept = offers.Except(returned).ToArray();
        Check(returned.Count == 5 && returned.Distinct().Count() == 5 && returned.All(c => offers.Contains(c)) &&
            !f.AI.HaveSelectedCards() && kept.Length == 2 && kept.Contains(normal) == keep &&
            kept.Count(c => c.Id == costId) == (dry && !line ? 0 : keep || lazuli ? 1 : 2),
            "Check the " + normal.Name + " redraw with " + offers.First(c => c.Id == costId).Name + " in " + state);
        if (!line && (armadillo || nepyrim || dry || lazuli))
        {
            var order = !dry && !lazuli ? new[] { 0, 1, 2, 3, 4 } : quartz ? new[] { 6, 1, 0, 2, 3 } :
                armadillo || nepyrim || crimson || lazuli ? new[] { 1, 0, 2, 3, 4 } : new[] { 1, 2, 0, 3, 4 };
            Check(returned.SequenceEqual(order.Select(i => offers[i])), "Preserve the original five returns in " + state);
        }
        foreach (var card in returned.ToArray()) f.Pay(card, CardLocation.Deck);
        f.End(false);
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewPhase();
        int desc = C.Shadow * 16;
        var before = f.Duel.MainPhase = state == "Iron Wall" ? new MainPhase() : Activate(fusion, C.Fusion * 16 + 1);
        before.CanBattlePhase = before.CanEndPhase = true;
        if (!reverse && state != "no Shadow") Fixture.Offer(before, shadow, desc);
        // Lose the spare after the redraw. Lazuli alone cannot both attack and pay for Nepyrim.
        if (lazuli && state == "7600") f.Pay(f.Bot.Hand.Single(c => c.Id == C.Hollow), CardLocation.Removed);
        var hand = f.Bot.Hand.ToList();
        if (reverse) hand.Reverse();
        foreach (var card in hand)
        {
            Fixture.RefreshStats(card);
            if (card.Id == C.Hollow) Fixture.Offer(before, card, C.Hollow * 16);
            if (card == normal && state == "no normal") continue;
            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = before.SummonableCards.Count;
            before.SummonableCards.Add(card);
        }
        if (reverse) Fixture.Offer(before, shadow, desc);
        var choice = f.AI.OnSelectIdleCmd(before);
        if (lazuli && state == "7600")
        {
            Check(choice.Action == MainPhaseAction.MainAction.ToBattlePhase && hand.Single() == normal &&
                !f.AI.HaveSelectedCards(), "Do not count Lazuli twice at 7600 LP after losing Hollowcore");
            return;
        }
        if (dry && quartz && state == "7000")
        {
            Check(choice.Action == MainPhaseAction.MainAction.Activate && before.ActivableCards[choice.Index] == shadow &&
                hand.All(c => c.Id == C.AshBlossomJoyousSpring), "Use A Bao alone after the original two-Ash redraw");
            return;
        }
        if (!line || state == "no normal" || state == "no Shadow")
        {
            Check(choice.Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards(),
                "Keep the original battle when the revival line is unavailable in " + state);
            return;
        }
        Check(choice.Action == MainPhaseAction.MainAction.Summon && before.SummonableCards[choice.Index] == normal &&
            !f.AI.HaveSelectedCards(), "Normal Summon " + normal.Name + " before offering the discard in " + state);
        f.Pay(normal, CardLocation.MonsterZone);
        f.Bot.MonsterZone[normal.Sequence = 2] = normal;
        f.Duel.LastSummonPlayer = 0;
        f.Duel.SummoningCards.Add(normal);
        f.AI.OnSummoning();
        f.Duel.SummoningCards.Clear();
        f.Duel.LastSummonedCards.Add(normal);
        bool search = (armadillo || nepyrim) && state != "no search";
        if (search) ShadowSummonSearch(f, normal, shadow, state);
        bool send = crimson && state != "no send";
        if (send) ShadowCrimsonSend(f, normal, shadow, state);
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
        }
        var after = Activate(fusion, C.Fusion * 16 + 1);
        after.CanBattlePhase = after.CanEndPhase = true;
        if (state != "lost offer" && state != "stale menu") Fixture.Offer(after, shadow, desc);
        bool chain = state == "stock" || state == "unknown effect" || state == "stale menu" ||
            state == "Veiler" || state == "spare Armadillo" || state == "spare";
        if (!chain || state == "stale menu") f.Duel.MainPhase = after;
        var discard = f.Bot.Hand.Single(c => c.Id == costId);
        if (lazuli)
            Check(discard != normal && discard.Id == C.Hollow && f.Bot.MonsterZone[2] == normal,
                "Preserve the summoned Lazuli and pay a separate Hollowcore in " + state);
        var target = dry ? f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim) : discard;
        if (state == "lost target") f.Pay(target, CardLocation.Removed);
        if (state == "unknown effect")
        {
            Check(f.AI.OnSelectChain(new[] { shadow }, new[] { -1 }, new[] { false }, 64) == -1 &&
                f.Bot.Hand.Contains(discard) && !f.AI.HaveSelectedCards(),
                "Do not use the prior idle description for an unknown post-summon effect");
            return;
        }
        if (state == "lost offer" || state == "lost target" || state == "reset")
        {
            Check(f.AI.OnSelectIdleCmd(after).Action == MainPhaseAction.MainAction.ToBattlePhase &&
                f.Bot.Hand.Contains(discard) && !f.AI.HaveSelectedCards(), "Keep the discard after " + state);
            return;
        }
        // Stock offers A Bao after the search or at summon success. Also test a later idle offer.
        int timing = send ? 0x808000 : search ? 0x208000 : 64;
        bool accepted = chain ? f.AI.OnSelectChain(new[] { shadow }, new[] { desc }, new[] { false }, timing) == 0 :
            f.Select(after) == shadow;
        Check(accepted && !f.AI.HaveSelectedCards(), "Use the current A Bao offer after " + normal.Name + " in " + state);
        ShadowReviveResolution(f, shadow, discard, target, normal, state, chain);
    }

    private static void ShadowEngraverTurn(Fixture f, ClientCard shadow, ClientCard fusion, string state)
    {
        // Both actual seven-card offers kept Ash and Engraver. The client then shuffled those two.
        var offers = f.Bot.Hand.ToArray();
        var returned = f.AI.OnSelectCard(offers, 5, 5, HintMsg.ToDeck, false);
        Check(returned.SequenceEqual(new[] { 1, 0, 2, 3, 4 }.Select(i => offers[i])) && !f.AI.HaveSelectedCards(),
            "Keep the original redraw with Ash and Engraver in " + state);
        foreach (var card in returned.ToArray()) f.Pay(card, CardLocation.Deck);
        f.End(false);
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
        }
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewPhase();
        if (state == "no Sequence") f.Pay(f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence), CardLocation.Removed);
        if (state == "no Nepyrim") f.Add(C.LacrimaTheCrimsonTears, CardLocation.Grave);
        var engraver = f.Bot.Hand.Single(c => c.Id == C.FiendsmithEngraver);
        var ash = f.Bot.Hand.Single(c => c.Id == C.AshBlossomJoyousSpring);
        bool reverse = state == "reversed" || state == "duplicate Fusion";
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in reverse ? new[] { engraver, ash } : new[] { ash, engraver })
        {
            Fixture.RefreshStats(card);
            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
        }
        int desc = state == "unknown effect" ? -1 : C.Shadow * 16;
        if (!reverse && state != "no Shadow") Fixture.Offer(menu, shadow, desc);
        if (reverse) Fixture.Offer(menu, engraver, engraver.Id * 16);
        Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        if (reverse) Fixture.Offer(menu, shadow, desc);
        else Fixture.Offer(menu, engraver, engraver.Id * 16);
        bool use = state != "no Sequence" && state != "no Nepyrim" && state != "no public Mirror" &&
            state != "no Lacrima" && state != "no Shadow" && state != "unknown effect" && state != "reset" &&
            f.Enemy.LifePoints > 7050 && f.Enemy.LifePoints <= 8850;
        var choice = f.AI.OnSelectIdleCmd(menu);
        Check((use ? choice.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[choice.Index] == shadow :
            choice.Action == MainPhaseAction.MainAction.ToBattlePhase) && !f.AI.HaveSelectedCards(),
            "Evaluate A Bao with Ash and Engraver after the redraw in " + state);
        if (!use) return;
        ShadowReviveResolution(f, shadow, engraver, f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim), null, state, true);
    }

    private static void ShadowEngraverFinish(Fixture f, ClientCard engraver, ClientCard fusion, string state)
    {
        bool reverse = state == "reversed";
        int desc = engraver.Id * 16 + 2;
        var ash = f.Bot.Hand.Single(c => c.Id == C.AshBlossomJoyousSpring);
        var spell = f.Bot.Hand.SingleOrDefault(c => c.Id == C.Dispersion);
        Check((spell == null) == (state == "Ash"), "Retain Ash through the Nepyrim search in " + state);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        ash.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 0;
        menu.SummonableCards.Add(ash);
        if (!reverse) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        if (state != "no Engraver offer") Fixture.Offer(menu, engraver, state == "wrong offset" ? -1 : desc);
        if (spell != null) Fixture.Offer(menu, spell, C.Dispersion * 16);
        if (reverse) Fixture.Offer(menu, fusion, C.Fusion * 16 + 1);
        bool live = state != "wrong offset" && state != "no Engraver offer";
        Check((f.Select(menu) == engraver) == live, "Evaluate the offered grave Engraver after A Bao in " + state);
        if (!live) return;
        var sequence = f.Bot.Graveyard.Single(c => c.Id == C.FiendsmithsSequence);
        if (!reverse) f.Link(engraver, desc, false);
        Check(f.AI.OnSelectCard(new[] { sequence }, 1, 1, HintMsg.ToDeck, false).Single() == sequence &&
            !f.AI.HaveSelectedCards(), "Return the offered Sequence as the cost for Engraver");
        f.Pay(sequence, CardLocation.Extra);
        f.Bot.ExtraDeck.Add(sequence);
        if (reverse) f.Link(engraver, desc, false);
        if (state == "negated Engraver")
        {
            var counter = f.Enemy.SpellZone[1];
            counter.SetId(78114463);
            counter.Position = (int)CardPosition.FaceUpAttack;
            f.Enemy.LifePoints -= 1500;
            f.Link(counter, counter.Id * 16, true);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            Check(f.Bot.Graveyard.Contains(engraver) && f.Bot.ExtraDeck.Contains(sequence) && !f.AI.HaveSelectedCards(),
                "Negating Engraver leaves Sequence paid");
            return;
        }
        f.Duel.SolvingChainIndex = 1;
        f.Pay(engraver, CardLocation.MonsterZone);
        f.Bot.MonsterZone[engraver.Sequence = 2] = engraver;
        engraver.Position = (int)f.AI.OnSelectPosition(engraver.Id, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        f.End(false);
        var battle = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
        battle.SummonableCards.Add(ash);
        if (spell != null) Fixture.Offer(battle, spell, C.Dispersion * 16);
        battle.CanBattlePhase = battle.CanEndPhase = true;
        Check(engraver.IsAttack() && f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase &&
            f.Bot.Hand.Contains(ash) && !f.AI.HaveSelectedCards(), "Keep Ash and enter battle with Engraver in " + state);
    }

    private static void ShadowReviveResolution(Fixture f, ClientCard shadow, ClientCard discard, ClientCard target,
        ClientCard normal, string state, bool chain)
    {
        bool reverse = state == "reversed";
        bool dry = target.Id == C.Nepyrim;
        int desc = C.Shadow * 16;
        var fusion = f.Bot.Graveyard.Single(c => c.Id == C.Fusion);
        if (!reverse) f.Link(shadow, desc, false);
        var costs = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(costs);
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single() == discard,
            "Discard " + discard.Name + " in " + state);
        f.Pay(discard, CardLocation.Grave);
        if (normal != null && normal.IsCode(C.Nepyrim, C.Armadillo) && state != "no search" && state != "Ash")
            Check(f.Bot.Hand.Single().Id == (normal.Id == C.Nepyrim ? C.Dispersion : C.Nepyrim),
                "Retain the searched card after the discard in " + state);
        var modes = new[] { desc + 2, desc + 3 };
        if (reverse) Array.Reverse(modes);
        Check(modes[f.AI.OnSelectOption(modes)] == desc + 3 && !f.AI.HaveSelectedCards(),
            "Choose temporary banishment and revival after payment in " + state);
        if (reverse) f.Link(shadow, desc, false);
        if (chain)
        {
            var caesar = f.Bot.MonsterZone[1];
            Check(f.AI.OnSelectChain(new[] { caesar }, new[] { C.DDDWaveHighKingCaesar * 16 }, new[] { false }, 0) == -1 &&
                !f.AI.HaveSelectedCards(), "Decline Caesar against our own revival without losing the paid target");
        }
        if (state == "Imperm")
        {
            var trap = f.Enemy.SpellZone.First(c => c != null && c.IsFacedown());
            trap.SetId(C.InfiniteImpermanence);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Link(trap, 0, true);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            Check(f.Bot.Graveyard.Contains(discard) && f.Bot.Hand.Count == costs.Length - 1 && f.Bot.MonsterZone[4] == shadow &&
                !f.AI.HaveSelectedCards(), "Negating A Bao leaves the discard spent and Shadow on the field");
            return;
        }
        if (state == "Crow")
        {
            var crow = f.Enemy.Hand.Single();
            crow.SetId(24508238);
            f.Link(crow, crow.Id * 16, true);
            f.Enemy.Hand.Remove(crow);
            crow.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(crow);
            f.Pay(target, CardLocation.Removed);
            f.AI.OnChainSolved(2);
        }
        f.Duel.SolvingChainIndex = 1;
        f.Pay(shadow, CardLocation.Removed);
        var targets = f.Bot.Graveyard.Where(c => c.IsCode(C.Nepyrim, C.Masquerena, C.FiendsmithsSequence,
            C.Hollow, C.EffectVeiler, C.FiendsmithEngraver)).ToList();
        if (!reverse) targets.Reverse();
        var revived = f.AI.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single();
        if (state == "Crow")
        {
            Check(targets.Contains(revived) && f.Bot.Banished.Contains(target) && !f.AI.HaveSelectedCards(),
                "After Crow use a remaining offered DARK or LIGHT monster");
            return;
        }
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (reverse) Array.Reverse(positions);
        Check(revived == target && f.AI.OnSelectPosition(revived.Id, positions) == CardPosition.FaceUpAttack,
            "Revive " + target.Name + " in attack position in " + state);
        f.Pay(revived, CardLocation.MonsterZone);
        f.Bot.MonsterZone[revived.Sequence = 4] = revived;
        f.End(false);
        if (dry && (normal == null || normal.Id != C.Nepyrim || state == "no search"))
            ShadowSummonSearch(f, revived, null, state == "Ash" && discard.Id != C.FiendsmithEngraver ? "resolved" : state);
        if (discard.Id == C.FiendsmithEngraver)
        {
            ShadowEngraverFinish(f, discard, fusion, state);
            return;
        }
        if (dry && normal != null && normal.Id == C.Nepyrim)
            Check(normal != revived && f.Bot.MonsterZone[2] == normal && f.Bot.MonsterZone[4] == revived,
                "Keep both Nepyrims in distinct monster zones");
        var battle = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
        var spell = f.Bot.Hand.FirstOrDefault(c => c.Id == C.Dispersion);
        if (spell != null) Fixture.Offer(battle, spell, C.Dispersion * 16);
        if (normal == null)
        {
            if (f.Bot.HasInHand(C.EffectVeiler))
                battle.SummonableCards.Add(f.Bot.Hand.Single(c => c.Id == C.EffectVeiler));
            if (f.Bot.HasInHand(C.FiendsmithEngraver))
            {
                var engraver = f.Bot.Hand.Single(c => c.Id == C.FiendsmithEngraver);
                battle.SummonableCards.Add(engraver);
                Fixture.Offer(battle, engraver, C.FiendsmithEngraver * 16);
            }
            if (discard.Id == C.Fusion) Fixture.Offer(battle, discard, C.Fusion * 16 + 1);
        }
        battle.CanBattlePhase = battle.CanEndPhase = true;
        int damage = (dry ? 5850 : 6250) + (normal == null ? 0 : normal.Attack);
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase &&
            f.Bot.GetFaceupMonsters().Where(c => c.IsAttack() && c.Attack < 2800).Sum(c => c.Attack) == damage,
            "Enter battle with " + damage + " damage before Caesar attacks in " + state);
    }

    private static void ShadowImpermTurn(Fixture f, ClientCard shadow, ClientCard fusion, string state)
    {
        bool reverse = state == "reversed";
        bool plain = state == "plain" || state == "no safe column";
        if (plain) f.Enemy.SpellZone[0] = null;
        var trap = f.Enemy.SpellZone[plain ? 1 : 3];
        trap.SetId(C.InfiniteImpermanence);
        trap.Position = (int)CardPosition.FaceUpAttack;
        f.Link(trap, 0, false);
        f.Duel.CurrentChainInfo.Last().Targets.Add(shadow);
        Check(f.AI.OnSelectChain(new[] { f.Bot.MonsterZone[3] }, new[] { C.LittleKnight * 16 + 1 },
            new[] { false }, 0) == -1, "Keep S:P when Imperm targets A Bao in " + state);
        f.Duel.SolvingChainIndex = 2;
        if (state != "active Shadow") typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
        f.AI.OnHintZone(1, 0x100 << trap.Sequence);
        f.AI.OnChainSolved(2);
        f.End(state != "no marker", 1);
        f.Enemy.SpellZone[trap.Sequence] = null;
        trap.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(trap);
        if (state == "reset")
        {
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
        }
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewPhase();
        if (state == "Moon no counter" || state == "Moon Duster")
        {
            var last = f.Bot.Hand.Single();
            if (last.Id == C.HarpiesFeatherDuster)
            {
                f.Pay(last, CardLocation.SpellZone);
                f.Bot.SpellZone[last.Sequence = 3] = last;
                f.Link(last, 0, true);
                f.End(true);
            }
            f.Pay(last, CardLocation.Grave);
            f.Enemy.LifePoints = 6500;
            CounterMoon(f, shadow, state.Substring(5));
            return;
        }
        if (f.Bot.Hand.Count == 1 && f.Bot.HasInHand(C.Dispersion))
        {
            if (!SearchAfterImperm(f, shadow, fusion, state)) return;
        }
        else if (f.Bot.Hand.Any(c => c.IsCode(C.Dispersion, C.Lazuli)))
        {
            SmithImpermTurn(f, shadow, state);
            return;
        }
        if (state == "one Hollowcore")
            while (f.Bot.GetCardCountInDeck(C.Hollow) > 1) f.Add(C.Hollow, CardLocation.Removed);
        if (state == "no Dispersion") f.Add(C.Dispersion, CardLocation.Removed);
        if (state == "no Fusion") f.Pay(fusion, CardLocation.Removed);
        if (state == "no safe column")
        {
            f.Add(C.HarpiesFeatherDuster, CardLocation.SpellZone, 0).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.Raigeki, CardLocation.SpellZone, 4).Position = (int)CardPosition.FaceDownDefence;
        }
        var normal = f.Bot.Hand.Single(c => c.Id != C.EffectVeiler);
        bool arm = normal.Id == C.Armadillo;
        if (state == "no Deck Nepyrim") f.Add(C.Nepyrim, CardLocation.Removed);
        if (state == "no fuel")
            foreach (var card in f.Bot.Graveyard.Where(c => c.IsCode(C.Nepyrim, C.Seraphinite)).ToArray())
                f.Pay(card, CardLocation.Removed);
        var veiler = f.Bot.Hand.SingleOrDefault(c => c.Id == C.EffectVeiler);
        var before = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        if (state != "active Shadow") Fixture.Offer(before, shadow, C.Shadow * 16);
        if (state != "no Fusion" && state != "no recovery offer" && state != "no fuel")
            Fixture.Offer(before, fusion, C.Fusion * 16 + 1);
        if (veiler != null) before.SummonableCards.Add(veiler);
        if (state != "no normal") before.SummonableCards.Insert(reverse ? 0 : before.SummonableCards.Count, normal);
        foreach (var card in before.SummonableCards)
            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = before.SummonableCards.IndexOf(card);
        bool summon = state == "stock" || plain && state != "no safe column" || reverse || state == "no search" ||
            state == "Ash" || state == "no spell offer" || state == "returned to hand" || state == "counter" ||
            state == "7050" || state == "7051" || state == "9900" || state == "9901" ||
            state == "7200" || state == "7201" || state == "negated recovery";
        var choice = f.AI.OnSelectIdleCmd(before);
        Check((summon ? choice.Action == MainPhaseAction.MainAction.Summon && before.SummonableCards[choice.Index] == normal :
            choice.Action == MainPhaseAction.MainAction.ToBattlePhase) && !f.AI.HaveSelectedCards(),
            "Evaluate " + normal.Name + " before battle after Imperm in " + state);
        if (!summon) return;
        f.Pay(normal, CardLocation.MonsterZone);
        f.Bot.MonsterZone[normal.Sequence = 2] = normal;
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        if (state != "no search") ShadowSummonSearch(f, normal, veiler == null ? null : shadow, state);
        if (state == "returned to hand") f.Pay(normal, CardLocation.Hand);
        if (arm && !RecoverForArmadillo(f, shadow, fusion, state)) return;
        var spell = f.Bot.Hand.SingleOrDefault(c => c.Id == (arm ? C.Fusion : C.Dispersion));
        var after = f.Duel.MainPhase = Activate(shadow, C.Shadow * 16);
        if (!arm) Fixture.Offer(after, fusion, C.Fusion * 16 + 1);
        else after.SpellSetableCards.Add(spell);
        int desc = (arm ? C.Fusion : C.Dispersion) * 16;
        if (spell != null && state != "no spell offer") Fixture.Offer(after, spell, desc);
        after.CanBattlePhase = after.CanEndPhase = true;
        // Above 9900 the regular summon fallback can still use Nepyrim.
        // Its search must not commit Dispersion to the unsupported Master line.
        bool activate = spell != null && state != "no spell offer" && state != "returned to hand" &&
            state != "7050" && state != "9901";
        var action = f.AI.OnSelectIdleCmd(after);
        Check((activate ? action.Action == MainPhaseAction.MainAction.Activate && after.ActivableCards[action.Index] == spell :
            action.Action == MainPhaseAction.MainAction.ToBattlePhase) && !f.AI.HaveSelectedCards(),
            "Use the offered Fusion Spell with field " + normal.Name + " only when needed in " + state);
        if (!activate) return;

        uint place = f.AI.OnSelectPlace(plain ? 0 : spell.Id, 1, 0x1900u);
        if (arm) Check(place == (plain ? 0x100u : 0x800u), "Use Fusion in the safe open slot in " + state);
        Check((place == 0x100u || place == 0x800u || place == 0x1000u) && place != (0x100u << (4 - trap.Sequence)),
            "Place the spell outside the column negated by Imperm in " + state);
        f.Pay(spell, CardLocation.SpellZone);
        f.Bot.SpellZone[spell.Sequence = place == 0x100u ? 0 : place == 0x800u ? 3 : 4] = spell;
        if (!arm)
        {
            var modes = new[] { desc + 2, desc + 1 };
            if (reverse) Array.Reverse(modes);
            Check(modes[f.AI.OnSelectOption(modes)] == desc + 1, "Choose the offered Dispersion Fusion mode");
        }
        f.Link(spell, desc, false);
        if (state != "counter")
        {
            if (arm) ArmadilloFusion(f, spell, normal, reverse);
            else ShadowPlainFusion(f, spell, normal, state);
            return;
        }
        var counter = f.Enemy.SpellZone[arm ? 1 : 0];
        counter.SetId(78114463);
        counter.Position = (int)CardPosition.FaceUpAttack;
        f.Enemy.LifePoints -= 1500;
        f.Link(counter, counter.Id * 16, true);
        f.Duel.NegatedChainIndexList.Add(1);
        f.Pay(spell, CardLocation.Grave);
        f.AI.OnChainSolved(2);
        f.FinishChain();
        f.Enemy.SpellZone[counter.Sequence] = null;
        counter.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(counter);
        var battle = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
        Fixture.Offer(battle, shadow, C.Shadow * 16);
        battle.CanBattlePhase = battle.CanEndPhase = true;
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase &&
            f.Bot.MonsterZone[2] == normal && !f.AI.HaveSelectedCards(),
            "After Solemn keep the Normal Summon for the 6500 LP finish");
    }

    private static bool RecoverForArmadillo(Fixture f, ClientCard shadow, ClientCard fusion, string state)
    {
        int desc = C.Fusion * 16 + 1;
        var menu = Activate(shadow, C.Shadow * 16);
        Fixture.Offer(menu, fusion, desc);
        menu.CanBattlePhase = true;
        bool use = f.Bot.HasInHand(C.Nepyrim) && state != "returned to hand" && state != "7200" && state != "9901";
        Check((f.Select(menu) == fusion) == use, "Recover Fusion only with Nepyrim and a field Armadillo in " + state);
        if (!use) return false;
        var seraph = f.Bot.Graveyard.Single(c => c.Id == C.Seraphinite);
        var costs = new[] { seraph, f.Bot.Graveyard.Single(c => c.Id == C.Nepyrim) };
        if (state == "reversed") Array.Reverse(costs);
        f.Link(fusion, desc, false);
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single() == seraph && !f.AI.HaveSelectedCards(),
            "Banish the spent Seraphinite over Nepyrim");
        f.Pay(seraph, CardLocation.Removed);
        if (state == "negated recovery")
        {
            f.End(true);
            Check(f.Bot.Graveyard.Contains(fusion) && f.Bot.Banished.Contains(seraph), "Recovery cost stays paid");
            return false;
        }
        f.Duel.SolvingChainIndex = 1;
        f.Pay(fusion, CardLocation.Hand);
        f.End(false);
        return true;
    }

    private static void ArmadilloFusion(Fixture f, ClientCard fusion, ClientCard arm, bool reverse)
    {
        f.Duel.SolvingChainIndex = 1;
        var zirconia = f.Extra(C.Zirconia);
        var targets = new[] { f.Extra(C.Seraphinite), zirconia };
        var nepyrim = f.Bot.Hand.Single(c => c.Id == C.Nepyrim);
        var pool = new[] { nepyrim, f.Bot.MonsterZone[0], arm }.ToList();
        if (reverse)
        {
            Array.Reverse(targets);
            pool.Reverse();
        }
        Check(f.AI.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == zirconia,
            "Choose Zirconia over Seraphinite");
        foreach (var card in new[] { arm, nepyrim })
        {
            Check(f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single() == card && pool.Remove(card),
                "Use field Armadillo then hand Nepyrim without losing Lady Rose");
            f.Pay(card, CardLocation.Grave);
        }
        SmithBody(f, C.Zirconia, 2);
        f.End(false);
        f.Pay(fusion, CardLocation.Grave);
        var battle = f.Duel.MainPhase = Activate(f.Bot.MonsterZone[4], C.Shadow * 16);
        Fixture.Offer(battle, fusion, C.Fusion * 16 + 1);
        battle.CanBattlePhase = battle.CanEndPhase = true;
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase &&
            f.Bot.GetFaceupMonsters().Where(c => c.IsAttack() && c != zirconia).Sum(c => c.Attack) == 9900 &&
            !f.AI.HaveSelectedCards(), "Use the other four attackers below Zirconia");
    }

    private static void ShadowPlainFusion(Fixture f, ClientCard spell, ClientCard normal, string state)
    {
        bool master = normal.Id != C.Armadillo;
        bool blocked = state == "Call of the Haunted";
        bool discard = state == "Mind Crush";
        if (state == "Jar of Greed" || blocked || discard)
        {
            var trap = f.Enemy.SpellZone[0];
            trap.SetId(discard ? 15800838 : blocked ? 97077563 : 83968380);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Link(trap, 0, true);
            if (blocked)
            {
                var dragon = f.Enemy.Graveyard.Single(c => c.Id == 89631139);
                f.Enemy.Graveyard.Remove(dragon);
                dragon.Location = CardLocation.MonsterZone;
                Fixture.RefreshStats(dragon);
                f.Enemy.MonsterZone[0] = dragon;
            }
            else if (discard) f.Pay(normal, CardLocation.Grave);
            else f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
            f.AI.OnChainSolved(2);
        }
        f.Duel.SolvingChainIndex = 1;
        var offers = new[] { f.Extra(C.Seraphinite), f.Extra(C.Master) }.ToList();
        if (!master) offers.Insert(1, f.Extra(C.Zirconia));
        if (state == "two Knights") offers.Remove(f.Extra(C.Seraphinite));
        if (state != "resolved" && state != "reversed" && state != "plain") offers.Reverse();
        var target = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
        Check(target == f.Extra(blocked || discard ? C.Seraphinite : master ? C.Master : C.Zirconia) && !f.AI.HaveSelectedCards(),
            "Recheck the board on Dispersion's resolving link in " + state);
        if (blocked) return;

        // Lady and the spare Seraphinite compete with the intended materials.
        var pool = new[] { C.Garnet, C.Nepyrim, C.Quartz, C.Hollow }
            .SelectMany(id => Enumerable.Range(0, f.Bot.GetCardCountInDeck(id)).Select(i => Card(id, CardLocation.Deck, 0))).ToList();
        for (int i = 0; i < pool.Count; ++i) pool[i].Sequence = i;
        if (discard)
        {
            // Mind Crush discarded Quartz. Master would now require Lady.
            pool.Add(f.Bot.MonsterZone[0]);
            var light = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
            pool.Remove(light);
            var partner = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(f.Bot.Graveyard.Contains(normal) && light.Id == C.Nepyrim && light.Location == CardLocation.Deck &&
                partner.Location == CardLocation.Deck && !f.AI.HaveSelectedCards(),
                "Use two offered Deck materials for Seraphinite after losing the hand material");
            return;
        }
        if (state == "plain") pool.AddRange(new[] { f.Bot.MonsterZone[0], normal, f.Extra(C.Seraphinite) });
        else pool.AddRange(new[] { normal, f.Bot.MonsterZone[0], f.Extra(C.Seraphinite) });
        if (state == "Jar of Greed" || state == "reversed") pool.Reverse();
        Check(f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single() == normal,
            "Use the offered " + normal.Name + " from " + normal.Location + " in " + state);
        pool.Remove(normal);
        var knights = new ClientCard[master ? 2 : 1];
        for (int i = 0; i < knights.Length; ++i)
        {
            var knight = knights[i] = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(pool.Contains(knight) && knight.Location == CardLocation.Deck && knight.Id == C.Hollow &&
                !f.AI.HaveSelectedCards(), "Send a remaining offered Hollowcore without losing Lady or Seraphinite in " + state);
            // The core compacts the remaining identical copies into the same Deck slots.
            // The first slot object now represents a different legal Hollowcore.
            if (master && i == 0 && state != "Jar of Greed" && state != "reversed")
                pool.Remove(pool.Last(c => c.Location == CardLocation.Deck));
            else pool.Remove(knight);
        }
        f.Pay(normal, CardLocation.Grave);
        foreach (var knight in knights) f.Add(knight.Id, CardLocation.Grave);
        var body = SmithBody(f, target.Id, 2);
        f.End(false, 1);
        f.Pay(spell, CardLocation.Grave);
        var battle = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        if (master) Fixture.Offer(battle, body, C.Master * 16);
        Check(f.AI.OnSelectIdleCmd(battle).Action == MainPhaseAction.MainAction.ToBattlePhase &&
            f.Bot.GetFaceupMonsters().Where(c => c.IsAttack() && c.Attack < body.Attack).Sum(c => c.Attack) == 9900,
            "Both 2800 attackers can strike before the highest ATK monster in " + state);
    }

    private static void ShadowFollowBattle(Fixture f, ClientCard normal, ClientCard caesar,
        ClientCard lacrima, ClientCard engraver)
    {
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        var extra = f.Bot.MonsterZone[4];
        bool revived = extra.IsCode(C.Hollow, C.Nepyrim);
        int expected = f.Enemy.LifePoints - 4300 - (normal == null ? 0 : normal.Attack) - (revived ? extra.Attack : 0);
        int safe = 2 + (normal == null ? 0 : 1) + (revived ? 1 : 0);
        for (int i = 0; i <= safe; ++i)
        {
            battle.AttackableCards.Clear();
            foreach (var card in f.Bot.GetFaceupMonsters().Where(c => !c.Attacked))
            {
                card.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                battle.AttackableCards.Add(card);
            }
            var action = f.AI.OnSelectBattleCmd(battle);
            Check(action.Action == BattlePhaseAction.BattleAction.Attack, "Continue to the next direct attack");
            var attacker = battle.AttackableCards[action.Index];
            Check((attacker.Attack == 2800) == (i == safe), "Attack below the maximum ATK before exposing the board");
            if (i == safe) break;
            attacker.Attacked = true;
            f.Enemy.LifePoints -= attacker.Attack;
            if (normal != null && normal.Id == C.Seraphinite && f.Enemy.LifePoints <= 0)
            {
                Check(normal.Attacked && f.Enemy.LifePoints == expected && !caesar.Attacked && !extra.Attacked,
                    "Finish before either 2800 attacker exposes the board to Mirror");
                return;
            }
        }
        Check((normal == null || normal.Attacked) && f.Enemy.LifePoints == expected,
            "Leave " + (expected) + " LP before Mind Mirror Force can stop an attack");
        var mirror = f.Enemy.SpellZone[revived && normal != null ? 1 : 2];
        mirror.SetId(66247039);
        mirror.Position = (int)CardPosition.FaceUpAttack;
        f.Link(mirror, mirror.Id * 16, true);
        foreach (var body in f.Bot.GetFaceupMonsters().Where(c => c.Id != C.LittleKnight).ToArray())
            f.Pay(body, CardLocation.Grave);
        caesar.RawOverlays.Clear();
        f.Pay(lacrima, CardLocation.Grave);
        if (engraver != null) f.Pay(engraver, CardLocation.Grave);
        f.End(false);
        f.Enemy.SpellZone[mirror.Sequence] = null;
        mirror.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(mirror);
        int burn = C.FiendsmithsLacrima * 16 + 1;
        Check(f.AI.OnSelectEffectYn(lacrima, burn), "Use Lacrima after Caesar loses both materials");
        f.Link(lacrima, burn, false);
        var sequence = f.Bot.Graveyard.SingleOrDefault(c => c.Id == C.FiendsmithsSequence);
        var fuels = f.Bot.Graveyard.Where(c => c.Id == C.FiendsmithEngraver || c == sequence).Reverse().ToArray();
        var fuel = f.AI.OnSelectCard(fuels, 1, 1, HintMsg.ToDeck, false).Single();
        Check(fuels.Contains(fuel), "Recycle an offered LIGHT Fiend as Lacrima's cost");
        f.Pay(fuel, fuel == sequence ? CardLocation.Extra : CardLocation.Deck);
        if (fuel == sequence) f.Bot.ExtraDeck.Add(sequence);
        f.End(false);
        Check(f.Enemy.LifePoints <= 1200 && !f.AI.HaveSelectedCards(), "The resolved 1200 damage covers the remaining LP");
    }

    // Standby after the Tract line. Either spare Fiendsmith could have
    // paid for Nepyrim. All opposing sets still have unknown identities.
    private static Fixture TractRedrawBoard(string state)
    {
        var f = new Fixture();
        bool reverse = state == "reversed";
        f.Hand(reverse ? C.FiendsmithEngraver : C.LacrimaTheCrimsonTears);
        f.Hand(C.Nepyrim);
        f.Hand(C.Garnet);
        foreach (int id in new[] { C.Tract, C.FiendsmithEngraver, reverse ? C.LacrimaTheCrimsonTears : C.FiendsmithEngraver,
            C.Dispersion, C.Hollow, C.Quartz, C.Dispersion, C.LacrimaTheCrimsonTears, C.Hollow, C.Armadillo, C.Crystal, C.Fusion })
            f.Add(id, CardLocation.Grave, f.Bot.Graveyard.Count);
        foreach (int id in new[] { C.FiendsmithsLacrima, C.Phantom, C.Nepyrim }) f.Add(id, CardLocation.Removed);
        f.Add(C.Shadow, CardLocation.MonsterZone, 1);
        f.Add(C.Masquerena, CardLocation.MonsterZone, 2);
        var lady = f.Add(C.Rose, CardLocation.MonsterZone, 4);
        f.Add(C.Sprind, CardLocation.MonsterZone, 6);
        if (state == "defence") lady.Position = (int)CardPosition.FaceUpDefence;
        if (state == "fifth monster") f.Add(C.Lazuli, CardLocation.MonsterZone, 0);
        if (state == "face-up spell") f.Add(C.Brilliant, CardLocation.SpellZone, 0);
        if (state == "Called" || state == "own set")
            f.Add(state == "Called" ? C.CalledByTheGrave : C.InfiniteImpermanence, CardLocation.SpellZone, 2)
                .Position = (int)CardPosition.FaceDownDefence;
        if (state == "blocker") f.Threat();
        if (state == "no set") f.Enemy.SpellZone[5] = Card(C.DeepForest, CardLocation.SpellZone, 1);
        else
        {
            f.Enemy.Graveyard.Add(Card(C.DeepForest, CardLocation.Grave, 1));
            int sets = state == "one set" ? 1 : 4;
            for (int i = 0; i < sets; ++i)
            {
                var set = f.Enemy.SpellZone[i] = Card(0, CardLocation.SpellZone, 1);
                set.Sequence = i;
                set.Position = (int)CardPosition.FaceDownDefence;
            }
        }
        f.Enemy.LifePoints = state == "7700" ? 7700 : state == "7701" ? 7701 : 6800;
        f.Duel.Turn = 3;
        f.Duel.Phase = DuelPhase.Standby;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        return f;
    }

    private static void TractRedrawHollow()
    {
        foreach (string state in new[] { "stock", "reversed", "7700", "7701", "one set", "no set", "Called",
            "own set", "blocker", "defence", "fifth monster", "face-up spell", "unknown effect", "Ogre", "reset" })
        {
            var f = TractRedrawBoard(state);
            var shadow = f.Bot.MonsterZone[1];
            Check(f.AI.OnSelectEffectYn(shadow, -1), "Accept the offered Shadow redraw in " + state);
            f.Link(shadow, state == "unknown effect" ? -1 : C.Shadow * 16 + 1, false);
            var response = Card(state == "Ogre" ? 59438930 : C.AshBlossomJoyousSpring, CardLocation.Hand, 1);
            f.Link(response, -1, false);
            response.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(response);
            var offers = f.Bot.Graveyard.Where(c => c.Id == C.Hollow).ToList();
            if (state == "reversed") offers.Reverse();
            if (state == "Called") offers.Insert(1, f.Bot.SpellZone[2]);
            int negate = C.Hollow * 16 + 1;
            var descs = offers.Select(c => c.Id == C.Hollow ? negate : 0).ToArray();
            int choice = f.AI.OnSelectChain(offers, descs, new bool[offers.Count], 0);
            if (state == "Called")
            {
                Check(choice == 1 && f.AI.OnSelectCard(new[] { response }, 1, 1, HintMsg.Remove, false).Single() == response &&
                    !f.AI.HaveSelectedCards(), "Use the offered Called by the Grave on the revealed Ash before Hollowcore");
                continue;
            }

            bool save = state == "stock" || state == "reversed" || state == "7700" || state == "one set" ||
                state == "own set" || state == "reset";
            if (!save)
            {
                Check(choice >= 0 && choice < offers.Count && Read<int>(f, "_pending") == C.Hollow,
                    "Use the offered Hollowcore on the redraw response in " + state);
                continue;
            }

            Check(choice == -1 && Read<int>(f, "_pending") == 0 && !f.AI.HaveSelectedCards(),
                "Save both Hollowcores and their costs when Ash stops the redraw in " + state);
            f.Duel.SolvingChainIndex = 2;
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            Check(f.Bot.Hand.Count == 3 && offers.All(f.Bot.Graveyard.Contains) &&
                f.Bot.Graveyard.Count(c => c.Id == C.Dispersion) == 2 && !f.AI.HaveSelectedCards(),
                "No redraw or payment after Ash resolves in " + state);
            if (state == "reset")
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Threat();
                f.Link(shadow, C.Shadow * 16 + 1, false);
                f.Link(Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1), -1, false);
                Check(f.AI.OnSelectChain(offers, descs, new bool[offers.Count], 0) >= 0,
                    "Reconsider Hollowcore on the next turn with a blocker");
                continue;
            }
            if (state == "stock" || state == "reversed") TractRedrawBattle(f, state == "reversed");
        }
    }

    private static void TractRedrawImperm()
    {
        foreach (string state in new[] { "stock", "reversed", "other column", "covered left", "covered right",
            "wrong target", "no target", "extra target", "other link", "unknown effect", "missing trap",
            "last set", "blocker", "7700", "7701", "reset" })
        {
            var f = TractRedrawBoard(state);
            var shadow = f.Bot.MonsterZone[1];
            int slot = state == "reversed" || state == "covered right" || state == "reset" ? 1 : 3;
            if (state == "other column" || state == "covered left" || state == "covered right")
                f.Add(C.CalledByTheGrave, CardLocation.SpellZone, state == "other column" ? slot : 4 - slot)
                    .Position = (int)CardPosition.FaceDownDefence;
            if (state == "last set")
            {
                for (int i = 0; i < 3; i++) f.Enemy.SpellZone[i] = null;
            }
            else
            {
                var fifth = f.Enemy.SpellZone[4] = Card(0, CardLocation.SpellZone, 1);
                fifth.Sequence = 4;
                fifth.Position = (int)CardPosition.FaceDownDefence;
            }
            f.Link(shadow, shadow.Id * 16 + 1, false);
            var trap = f.Enemy.SpellZone[slot];
            trap.SetId(C.InfiniteImpermanence);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Link(trap, state == "unknown effect" ? -1 : 0, false);
            var reply = f.Duel.CurrentChainInfo[1];
            if (state != "no target")
            {
                var target = state == "wrong target" ? f.Bot.MonsterZone[2] : shadow;
                f.Duel.ChainTargets.Add(target);
                f.Duel.CurrentChainInfo[state == "other link" ? 0 : 1].Targets.Add(target);
                if (state == "extra target") reply.Targets.Add(f.Bot.MonsterZone[4]);
            }
            if (state == "missing trap") f.Enemy.SpellZone[slot] = null;
            var offers = f.Bot.Graveyard.Where(c => c.Id == C.Hollow).ToList();
            if (state == "reversed") offers.Reverse();
            int negate = C.Hollow * 16 + 1;
            int choice = f.AI.OnSelectChain(offers, new[] { negate, negate }, new[] { false, false }, 0);
            bool save = state == "stock" || state == "reversed" || state == "7700" || state == "other column" || state == "reset";
            if (!save)
            {
                Check(choice >= 0 && choice < offers.Count && Read<int>(f, "_pending") == C.Hollow,
                    "Retain the Hollowcore response to Impermanence in " + state);
                continue;
            }

            Check(choice == -1 && Read<int>(f, "_pending") == 0 && !f.AI.HaveSelectedCards(),
                "Preserve Hollowcore when Impermanence only stops Shadow's redraw in " + state);
            f.Duel.SolvingChainIndex = 2;
            typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
            f.AI.OnHintZone(1, 0x100 << slot);
            f.AI.OnChainSolved(2);
            f.End(true, 1);
            f.Duel.ChainTargets.Clear(); // End of this chain, as in GameBehavior.
            f.Enemy.SpellZone[slot] = null;
            trap.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(trap);
            Check(shadow.IsDisabled() && shadow.Attack == 2800 && f.Bot.Hand.Count == 3 &&
                offers.All(f.Bot.Graveyard.Contains) && !f.AI.HaveSelectedCards(),
                "Keep Shadow's attack and both Hollowcores after Impermanence in " + state);
            if (state == "stock" || state == "reversed")
            {
                Check(f.AI.OnSelectPlace(C.Fusion, 1, 0xa00u) == (slot == 1 ? 0x200u : 0x800u),
                    "Respect the mirrored Impermanence column after declining Hollowcore");
                TractRedrawBattle(f, state == "reversed");
            }
            if (state == "reset")
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Check(f.AI.OnSelectPlace(0, 1, 0x1800u) == 0x800u, "Clear the mirrored column on a new turn");
            }
        }
    }

    private static void TractRedrawBattle(Fixture f, bool reverse)
    {
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewPhase();
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in f.Bot.Hand)
        {
            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
        }
        foreach (var card in f.Bot.Graveyard.Where(c => c.Id == C.FiendsmithEngraver))
            Fixture.Offer(menu, card, card.Id * 16 + 2);
        var shadow = f.Bot.MonsterZone[1];
        Fixture.Offer(menu, shadow, shadow.Id * 16);
        Fixture.Offer(menu, f.Bot.Graveyard.Single(c => c.Id == C.Fusion), C.Fusion * 16 + 1);
        Check(f.AI.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !f.AI.HaveSelectedCards(),
            "Keep the four direct attacks after the denied redraw");
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        foreach (var card in f.Bot.GetFaceupMonsters().Where(c => c != shadow))
        {
            card.Attacked = true;
            f.Enemy.LifePoints -= card.Attack;
        }
        f.Bot.BattlingMonster = shadow;
        var trap = f.Enemy.SpellZone[2];
        trap.SetId(C.MindMirrorForce);
        trap.Position = (int)CardPosition.FaceUpAttack;
        f.Link(trap, trap.Id * 16, false);
        var offers = f.Bot.Graveyard.Where(c => c.Id == C.Hollow).ToList();
        if (reverse) offers.Reverse();
        int negate = C.Hollow * 16 + 1;
        int choice = f.AI.OnSelectChain(offers, new[] { negate, negate }, new[] { false, false }, 0);
        Check(f.Enemy.LifePoints == 1900 && choice >= 0 && choice < offers.Count,
            "Use a saved Hollowcore when Mirror is revealed on Shadow's attack");
        var hollow = offers[choice];
        f.Link(hollow, negate, false);
        var fuel = f.Bot.Graveyard.Where(c => c != hollow && c.IsCode(C.Hollow, C.Dispersion, C.Quartz, C.Fusion)).ToList();
        if (!reverse) fuel.Reverse();
        var paid = f.AI.OnSelectCard(fuel, 2, 2, HintMsg.Remove, false);
        Check(paid.Distinct().Count() == 2 && paid.All(c => fuel.Contains(c) && c.Id == C.Dispersion) &&
            !f.AI.HaveSelectedCards(), "Pay both offered Dispersions after saving Hollowcore for battle");
    }

    private static void ShadowStandby()
    {
        foreach (string state in new[] { "550 LP", "5700 LP", "5701 LP", "blocker", "set card", "empty hand", "defence" })
        {
            // Turn six after A Bao cleared Akasuna. Only the opponent's hand count is public.
            var f = new Fixture();
            f.Bot.LifePoints = 5700;
            f.Enemy.LifePoints = state == "5700 LP" ? 5700 : state == "5701 LP" ? 5701 : state == "defence" ? 2801 : 550;
            if (state != "empty hand") f.Enemy.Hand.Add(Card(0, CardLocation.Hand, 1));
            if (state == "blocker") f.Threat(46986414);
            if (state == "set card")
            {
                var set = f.Enemy.SpellZone[0] = Card(0, CardLocation.SpellZone, 1);
                set.Position = (int)CardPosition.FaceDownDefence;
            }
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 6);
            var rock = f.Add(C.Zirconia, CardLocation.MonsterZone, 1);
            if (state == "defence") rock.Position = (int)CardPosition.FaceUpDefence;
            f.Add(C.FiendsmithsSequence, CardLocation.Grave);
            f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            f.Add(C.Rose, CardLocation.Grave);
            f.Add(C.AshBlossomJoyousSpring, CardLocation.Grave);
            var fusion = f.Add(C.Fusion, CardLocation.Grave);
            f.Hand(C.AshBlossomJoyousSpring);
            var garnet = f.Hand(C.Garnet);
            f.Duel.Turn = 6;
            f.Duel.Phase = DuelPhase.Standby;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            bool draw = state != "550 LP" && state != "5700 LP";
            Check(f.AI.OnSelectEffectYn(shadow, -1) == draw && !f.AI.HaveSelectedCards(),
                "Handle the generic phase trigger for A Bao with " + state);
            Check(f.AI.OnSelectEffectYn(shadow, C.Shadow * 16 + 1) == draw && !f.AI.HaveSelectedCards(),
                "Choose the optional A Bao standby draw only when useful with " + state);
            if (state == "5700 LP")
            {
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Threat(46986414);
                Check(f.AI.OnSelectEffectYn(shadow, C.Shadow * 16 + 1),
                    "Reconsider the draw on the next turn when a blocker is present");
            }
            if (state != "550 LP") continue;
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            var menu = f.Duel.MainPhase = Activate(fusion, C.Fusion * 16 + 1);
            Fixture.Offer(menu, shadow, C.Shadow * 16);
            menu.SummonableCards.Add(garnet);
            menu.CanBattlePhase = menu.CanEndPhase = true;
            Check(f.AI.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Pass over Fusion recovery and Garnet to enter battle at 550 LP");
            f.Duel.Phase = DuelPhase.BattleStep;
            f.AI.OnNewPhase();
            var battle = f.Duel.BattlePhase;
            battle.CanMainPhaseTwo = true;
            foreach (var attacker in new[] { rock, shadow })
            {
                attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                battle.AttackableCards.Add(attacker);
            }
            var attack = f.AI.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack &&
                battle.AttackableCards[attack.Index].Attack >= f.Enemy.LifePoints,
                "Take a winning direct attack without starting a standby chain");
        }
    }

    private static void ShadowChoice(int life, bool quick, int restriction, int slot, bool full, bool expected)
    {
        var f = new Fixture();
        f.Duel.Turn = 3;
        f.Enemy.LifePoints = life;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, slot);
        var cost = f.Hand(C.Fusion);
        var rose = f.Add(C.Crystal, CardLocation.Grave);
        if (full)
        {
            int[] fillers = { C.Armadillo, C.Garnet, C.Nepyrim, C.Hollow, C.Quartz };
            for (int i = 0; i < fillers.Length; i++)
            {
                if (slot == i) continue;
                var body = f.Add(fillers[i], CardLocation.MonsterZone, i);
                body.Position = (int)CardPosition.FaceUpDefence;
            }
        }
        if (restriction == 34267821)
        {
            var lancea = Card(restriction, CardLocation.Hand, 1);
            f.Link(lancea, restriction * 16 + 1, true);
            f.End(false);
        }
        if (restriction == 30459350 || restriction == 47355498)
        {
            var active = Card(restriction, CardLocation.SpellZone, 1);
            active.Sequence = restriction == 47355498 ? 5 : 0;
            f.Enemy.SpellZone[active.Sequence] = active;
        }
        bool chosen;
        if (quick)
            chosen = f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 0) == 0;
        else
        {
            var menu = Activate(shadow, C.Shadow * 16);
            menu.CanEndPhase = true;
            menu.CanBattlePhase = true;
            f.Duel.MainPhase = menu;
            var reply = f.AI.OnSelectIdleCmd(menu);
            chosen = reply.Action == MainPhaseAction.MainAction.Activate;
        }
        Check(chosen == expected, "A Bao revival decision at " + life + " LP with restriction " + restriction +
            ", slot " + slot + (full ? ", all main zones occupied" : ", open main zone") +
            (quick ? ", free-chain prompt" : ", idle prompt"));
        if (!chosen) return;
        f.Link(shadow, C.Shadow * 16, false);
        var paid = f.AI.OnSelectCard(new[] { cost }, 1, 1, HintMsg.Discard, false);
        Check(paid.Single() == cost, "A Bao pays the exact Fusion offered");
        f.Pay(cost, CardLocation.Grave);
        var options = new[] { C.Shadow * 16 + 2, C.Shadow * 16 + 3 };
        Check(f.AI.OnSelectOption(options) == 1, "Pick the offered temporary banish and revival mode");
        f.Duel.SolvingChainIndex = 1;
        f.Pay(shadow, CardLocation.Removed);
        var pick = f.AI.OnSelectCard(new[] { rose }, 1, 1, HintMsg.SpSummon, false);
        Check(pick.Single() == rose, "Revive the actual Crystal Rose after A Bao leaves");
    }

    private static void ShadowIdleLethal() { ShadowChoice(2100, false, 0, 5, false, false); }
    private static void ShadowQuickLethal() { ShadowChoice(2100, true, 0, 5, false, false); }
    private static void ShadowLive() { ShadowChoice(8000, false, 0, 5, false, true); }
    private static void ShadowQuickLive() { ShadowChoice(8000, true, 0, 5, false, true); }
    private static void ShadowMainSlot() { ShadowChoice(8000, false, 0, 2, true, true); }
    private static void ShadowFull() { ShadowChoice(8000, false, 0, 5, true, false); }

    private static void ShadowLock(int id)
    {
        foreach (bool quick in new[] { false, true })
            foreach (int life in new[] { 8000, 2100 })
                ShadowChoice(life, quick, id, 5, false, false);
    }

    private static void ShadowLancea() { ShadowLock(34267821); }
    private static void ShadowIronWall() { ShadowLock(30459350); }
    private static void ShadowNecrovalley() { ShadowLock(47355498); }

    private static void ForestReload()
    {
        foreach (string state in new[] { "live", "Ash held", "no Lady", "disabled", "Iron Wall", "negated", "reset" })
        {
            var f = new Fixture();
            f.Duel.Turn = 4;
            f.Bot.LifePoints = 5700;
            f.Enemy.LifePoints = 3350;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            f.Add(C.InfiniteImpermanence, CardLocation.Grave);
            f.Add(C.AshBlossomJoyousSpring, CardLocation.Grave, 1);
            var lady = f.Add(state == "no Lady" ? C.Master : C.Rose, CardLocation.Grave, 2);
            f.Add(C.InfiniteImpermanence, CardLocation.Grave, 3);
            f.Add(C.FiendsmithEngraver, CardLocation.Grave, 4);
            for (int i = 0; i < 3; i++) f.Add(C.Dispersion, CardLocation.Removed, i);
            var trap = f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 1);
            trap.Position = (int)CardPosition.FaceDownDefence;
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 6);
            f.Link(phantom, C.Phantom * 16 + 1, true);
            var rock = SmithBody(f, C.Zirconia, 1);
            f.End(false);
            var sequence = SmithBody(f, C.FiendsmithsSequence, 2);
            f.Link(sequence, C.FiendsmithsSequence * 16, true);
            f.End(false);
            f.Pay(sequence, CardLocation.Grave);
            f.Pay(phantom, CardLocation.Grave);
            var shadow = SmithBody(f, C.Shadow, 6);
            var fusion = f.Add(C.Fusion, CardLocation.Grave);
            f.Link(fusion, C.Fusion * 16 + 1, false);
            f.Pay(phantom, CardLocation.Removed);
            f.Pay(fusion, CardLocation.Hand);
            f.End(false);
            f.Link(shadow, C.Shadow * 16, false);
            f.Pay(fusion, CardLocation.Grave);
            f.End(false);
            // A Bao spent Fusion to clear Akasuna, then attacked for 2800.
            shadow.Attacked = true;
            f.Enemy.LifePoints -= shadow.Attack;
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
            if (state == "Ash held") f.Hand(C.AshBlossomJoyousSpring);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
            if (state == "Iron Wall") f.Bot.SpellZone[0] = Card(30459350, CardLocation.SpellZone, 0);
            if (state == "reset")
            {
                f.Duel.Turn += 2;
                f.Duel.Phase = DuelPhase.Main1;
                shadow.Attacked = false;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
            }
            var menu = Activate(fusion, C.Fusion * 16 + 1);
            menu.CanBattlePhase = state == "reset";
            if (state != "live" && state != "negated")
            {
                Check(f.Select(menu) == null && f.Bot.Graveyard.Contains(lady) && !f.AI.HaveSelectedCards(),
                    "Keep the graveyard payment instead of recovering Fusion after battle, " + state);
                continue;
            }
            Check(f.Enemy.LifePoints == 550 && f.Select(menu) == fusion,
                "Recover Fusion in Main Phase 2 to fund A Bao on the opponent's turn");
            f.Link(fusion, C.Fusion * 16 + 1, false);
            Check(f.AI.OnSelectCard(new[] { lady }, 1, 1, HintMsg.Remove, false).Single() == lady,
                "Banish the offered Lady to pay for the second recovery");
            f.Pay(lady, CardLocation.Removed);
            if (state == "live") f.Pay(fusion, CardLocation.Hand);
            f.End(state == "negated");
            f.Duel.Turn++;
            f.Duel.Player = 1;
            f.Duel.Phase = DuelPhase.Main1;
            shadow.Attacked = false;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var forest = Card(19954877, CardLocation.SpellZone, 1);
            Fixture.RefreshStats(forest);
            f.Enemy.SpellZone[forest.Sequence = 5] = forest;
            f.Link(forest, 0, false);
            if (state == "negated")
            {
                Check(f.Bot.Banished.Contains(lady) && f.Bot.Graveyard.Contains(fusion) && f.Bot.Hand.Count == 0 &&
                    !f.AI.OnSelectEffectYn(shadow, C.Shadow * 16) && !f.AI.HaveSelectedCards(),
                    "A negated recovery leaves Lady banished and no discard for A Bao");
                continue;
            }
            Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 0) == 0,
                "A Bao is available again when Deep Forest activates on turn five");
            f.Link(shadow, C.Shadow * 16, false);
            Check(f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.Discard, false).Single() == fusion,
                "Discard the recovered Fusion for A Bao");
            f.Pay(fusion, CardLocation.Grave);
            Check(f.AI.OnSelectOption(new[] { C.Shadow * 16 + 3, C.Shadow * 16 + 2 }) == 1,
                "Select destruction with Fusion already spent");
            f.Duel.SolvingChainIndex = 2;
            Check(f.AI.OnSelectCard(new[] { trap, rock, shadow, forest }, 1, 1, HintMsg.Destroy, false).Single() == forest &&
                f.Bot.SpellZone[1] == trap && trap.IsFacedown(), "Destroy Deep Forest and keep Impermanence set");
        }
    }

    private static void ForestShadow()
    {
        const int forest = 19954877, terraforming = 73628505;
        foreach (string state in new[] { "live", "reverse", "negated", "disabled", "no offer", "ordinary search" })
        {
            var f = new Fixture();
            f.Duel.Turn = 5;
            f.Duel.Player = 1;
            f.Bot.LifePoints = 5700;
            f.Enemy.LifePoints = 550;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 6);
            var rock = f.Add(C.Zirconia, CardLocation.MonsterZone, 1);
            f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            f.Add(C.FiendsmithsSequence, CardLocation.Grave);
            f.Add(C.AshBlossomJoyousSpring, CardLocation.Grave);
            var ash = f.Hand(C.AshBlossomJoyousSpring);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
            bool ordinary = state == "ordinary search";
            var spell = Card(ordinary ? terraforming : forest, CardLocation.SpellZone, 1);
            Fixture.RefreshStats(spell);
            f.Enemy.SpellZone[spell.Sequence = ordinary ? 2 : 5] = spell;
            f.Link(spell, 0, false);
            bool reverse = state == "reverse";
            var offers = state == "no offer" ? new[] { ash } : new[] { ash, shadow };
            if (reverse) Array.Reverse(offers);
            var descs = offers.Select(c => c == ash ? 0 : C.Shadow * 16).ToArray();
            int reply = f.AI.OnSelectChain(offers, descs, new bool[offers.Length], 0);
            if (ordinary || state == "disabled" || state == "no offer")
            {
                Check(reply >= 0 && offers[reply] == ash && !f.AI.HaveSelectedCards(),
                    "Keep Ash as the search response with " + state);
                continue;
            }
            Check(reply >= 0 && offers[reply] == shadow,
                "Chain A Bao ahead of Ash to stop both Deep Forest effects, " + state);
            f.Link(shadow, C.Shadow * 16, false);
            Check(f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.Discard, false).Single() == ash,
                "Discard the last Ash for A Bao after chain link two is announced");
            f.Pay(ash, CardLocation.Grave);
            var options = new[] { C.Shadow * 16 + 2, C.Shadow * 16 + 3 };
            if (reverse) Array.Reverse(options);
            Check(f.AI.OnSelectOption(options) == (reverse ? 1 : 0), "Choose destruction with the hand now empty");
            f.Duel.SolvingChainIndex = 2;
            bool negated = state == "negated";
            if (negated) f.Duel.NegatedChainIndexList.Add(2);
            else
            {
                var targets = new[] { rock, shadow, spell };
                if (reverse) Array.Reverse(targets);
                Check(f.AI.OnSelectCard(targets, 1, 1, HintMsg.Destroy, false).Single() == spell,
                    "Destroy the resolving Field Spell and preserve both attackers");
                f.Enemy.SpellZone[5] = null;
                spell.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(spell);
                f.AI.OnMove(spell, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
            }
            f.AI.OnChainSolved(2);
            f.End(false, 1);
            Check(f.Bot.Hand.Count == 0 && f.Bot.Graveyard.Contains(ash) && !f.AI.HaveSelectedCards(),
                "Keep the discard spent and clear the destruction prompt, " + state);
            if (negated)
            {
                Check(f.Enemy.SpellZone[5] == spell, "A negated A Bao leaves the Field Spell in play");
                continue;
            }
            f.Duel.Turn++;
            f.Duel.Player = 0;
            f.Duel.Phase = DuelPhase.Standby;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            Check(f.AI.OnSelectEffectYn(shadow, -1) && !f.AI.HaveSelectedCards(),
                "Allow the next standby redraw against an empty opposing hand after destroying Deep Forest");
        }
    }

    private static void ForestTract()
    {
        foreach (string state in new[] { "stock", "reversed", "Requiem", "Ash", "no Fusion", "other field",
            "no offer", "Sequence", "negated" })
        {
            var f = new Fixture();
            f.OpponentMain();
            f.Enemy.LifePoints = 6800;
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 0);
            var ip = f.Add(C.Masquerena, CardLocation.MonsterZone, 1);
            var crystal = f.Add(C.Crystal, CardLocation.MonsterZone, 3);
            f.Add(C.Rose, CardLocation.MonsterZone, 4);
            f.Add(C.Sprind, CardLocation.MonsterZone, 6);
            f.Add(C.CalledByTheGrave, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.Tract, CardLocation.Grave);
            var first = f.Add(C.Hollow, CardLocation.Grave);
            var second = f.Add(C.Hollow, CardLocation.Grave);
            var offers = new[] { first, ip, second }.ToList();
            if (state != "no offer") offers.Add(shadow);
            if (state == "Sequence") f.Add(C.FiendsmithsSequence, CardLocation.Grave);
            if (state == "Requiem") offers.Add(f.Add(C.FiendsmithsRequiem, CardLocation.MonsterZone, 2));
            if (state == "Ash") offers.Insert(0, f.Hand(C.AshBlossomJoyousSpring));
            else
            {
                if (state != "Requiem") f.Hand(C.FiendsmithEngraver);
                f.Hand(C.LacrimaTheCrimsonTears);
            }
            var fusion = state == "no Fusion" ? null : f.Hand(C.Fusion);
            var spell = Card(state == "other field" ? 47679935 : C.DeepForest, CardLocation.SpellZone, 1);
            Fixture.RefreshStats(spell);
            f.Enemy.SpellZone[spell.Sequence = 5] = spell;
            f.Link(spell, 0, false);
            if (state == "reversed") offers.Reverse();
            var descs = offers.Select(c => c.Id == C.AshBlossomJoyousSpring ? 0 : c.Id * 16 + (c.Id == C.Hollow ? 1 : 0)).ToArray();
            int reply = f.AI.OnSelectChain(offers.ToArray(), descs, new bool[offers.Count], 0);
            bool destroy = state == "stock" || state == "reversed" || state == "Requiem" || state == "negated";
            Check(reply >= 0 && offers[reply] == (destroy ? shadow : state == "Ash" ? offers[0] : ip),
                "Choose the response before the Field Spell searches in " + state);
            if (!destroy) continue;
            Check(f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.Discard, false).Single() == fusion,
                "Pay Gem-Knight Fusion before Shadow enters the chain");
            f.Pay(fusion, CardLocation.Grave);
            f.Link(shadow, C.Shadow * 16, false);
            var next = offers.Where(c => c == ip || c.Id == C.FiendsmithsRequiem).ToArray();
            int follow = f.AI.OnSelectChain(next, next.Select(c => c.Id * 16).ToArray(), new bool[next.Length], 0);
            Check(follow >= 0 && next[follow] == ip, "Keep I:P as the follow-up to Shadow against Deep Forest");
            if (state == "Requiem") continue;
            f.Link(ip, C.Masquerena * 16, true);
            var links = new[] { f.Extra(C.LittleKnight), f.Extra(C.MoonOfTheClosedHeaven) };
            Check(f.AI.OnSelectCard(links, 1, 1, HintMsg.SpSummon, false).Single() == links[0] &&
                f.AI.OnSelectCard(f.Bot.GetFaceupMonsters().ToList(), 1, 1, HintMsg.LinkMaterial, true).Single() == crystal &&
                f.AI.OnSelectCard(new[] { ip }, 1, 1, HintMsg.LinkMaterial, true).Single() == ip,
                "Link Crystal Rose and I:P into S:P with four face-up monsters remaining");
            f.AI.CleanSelectMaterials();
            f.Pay(crystal, CardLocation.Grave);
            f.Pay(ip, CardLocation.Grave);
            f.Add(C.LittleKnight, CardLocation.MonsterZone, 1);
            f.AI.OnChainSolved(3);
            f.Duel.SolvingChainIndex = 2;
            if (state == "negated") f.Duel.NegatedChainIndexList.Add(2);
            else
            {
                var targets = f.Bot.GetFaceupMonsters().Concat(f.Bot.GetSpells()).Concat(new[] { spell }).ToList();
                Check(f.AI.OnSelectCard(targets, 1, 1, HintMsg.Destroy, false).Single() == spell,
                    "Destroy Deep Forest after resolving I:P");
            }
            f.AI.OnChainSolved(2);
            f.End(false, 1);
            Check(f.Bot.Graveyard.Contains(fusion) && !f.AI.HaveSelectedCards(), "Clear Shadow after " + state);
        }
    }

    private static void ForestCrystal()
    {
        foreach (string state in new[] { "stock", "reversed", "Ash", "no Fusion", "no Crystal", "no Sequence",
            "no I:P offer", "no S:P", "no Shadow offer", "unknown Shadow", "unknown field", "negated", "reset" })
        {
            var f = new Fixture();
            f.Bot.LifePoints = 7000;
            var sequence = f.Add(C.FiendsmithsSequence, state == "no Sequence" ? CardLocation.Removed : CardLocation.MonsterZone, 0);
            f.Add(C.Rose, CardLocation.MonsterZone, 1);
            var ip = f.Add(C.Masquerena, CardLocation.MonsterZone, 2);
            var caesar = f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 3);
            caesar.RawOverlays.Add(f.Add(C.FiendsmithEngraver, CardLocation.Overlay).Id);
            caesar.RawOverlays.Add(f.Add(C.FiendsmithsLacrima, CardLocation.Overlay).Id);
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 4);
            f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.CalledByTheGrave, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { C.AshBlossomJoyousSpring, C.Dispersion, C.Hollow, C.Dispersion, C.Armadillo,
                C.Crystal, C.Seraphinite })
                f.Add(id, id == C.Crystal && state == "no Crystal" ? CardLocation.Removed : CardLocation.Grave);
            f.Add(C.Phantom, CardLocation.Removed);
            f.Add(C.Nepyrim, CardLocation.Removed);
            var nep = f.Hand(C.Nepyrim);
            var fusion = state == "no Fusion" ? null : f.Hand(C.Fusion);
            if (state == "no S:P") f.Add(C.LittleKnight, CardLocation.Removed);
            f.OpponentMain();
            var forest = f.Enemy.SpellZone[5] = Card(C.DeepForest, CardLocation.SpellZone, 1);
            forest.Sequence = 5;
            Fixture.RefreshStats(forest);
            var offers = new[] { f.Bot.Graveyard.Single(c => c.Id == C.Hollow), ip, shadow }.ToList();
            if (state == "no I:P offer") offers.Remove(ip);
            if (state == "no Shadow offer") offers.Remove(shadow);
            if (state == "Ash") offers.Add(f.Hand(C.AshBlossomJoyousSpring));
            if (state == "reset")
            {
                f.Link(forest, 0, false);
                f.AI.Executor.OnSelectChain(offers);
                f.End(true);
                Check(Read<ChainInfo>(f, "_forestLink") == null, "Forget the offered I:P after the previous chain");
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
            }
            f.Link(forest, state == "unknown field" ? -1 : 0, false);
            if (state == "no Sequence" || state == "no I:P offer" || state == "no S:P")
            {
                // The ordinary Shadow handler may still accept destruction
                // without the Link follow-up. Check only its priority here.
                var executor = f.AI.Executor;
                executor.OnSelectChain(offers);
                executor.SetCard(ExecutorType.Activate, shadow, shadow.Id * 16, 0);
                var early = executor.Executors.First(e => e.Type == ExecutorType.Activate && e.CardId == C.Shadow);
                Check(!early.Func() && !f.AI.HaveSelectedCards(), "Require a live I:P partner for early Shadow in " + state);
                continue;
            }

            bool reverse = state == "reversed";
            if (reverse) offers.Reverse();
            var descs = offers.Select(c => c == shadow && state == "unknown Shadow" ? -1 :
                c.Id == C.AshBlossomJoyousSpring ? 0 : c.Id * 16 + (c.Id == C.Hollow ? 1 : 0)).ToArray();
            int reply = f.AI.OnSelectChain(offers, descs, new bool[offers.Count], 0);
            bool stop = state == "stock" || reverse || state == "negated" || state == "reset";
            var expected = stop ? shadow : state == "Ash" ? f.Bot.Hand.Single(c => c.Id == C.AshBlossomJoyousSpring) : ip;
            Check(reply >= 0 && offers[reply] == expected, "Respond to Deep Forest with Sequence on the field in " + state);
            if (!stop) continue;

            f.Link(shadow, shadow.Id * 16, false);
            var hand = f.Bot.Hand.ToList();
            if (reverse) hand.Reverse();
            Check(f.AI.OnSelectCard(hand, 1, 1, HintMsg.Discard, false).Single() == fusion,
                "Pay Fusion and retain the returned Nepyrim");
            f.Pay(fusion, CardLocation.Grave);
            var options = new[] { C.Shadow * 16 + 2, C.Shadow * 16 + 3 };
            if (reverse) Array.Reverse(options);
            Check(options[f.AI.OnSelectOption(options)] == C.Shadow * 16 + 2 &&
                f.AI.OnSelectChain(new[] { ip }, new[] { ip.Id * 16 }, new[] { false }, 0) == 0,
                "Choose destruction and use the fresh I:P offer on link three");
            f.Link(ip, ip.Id * 16, false);
            Check(f.AI.OnSelectChain(new[] { caesar }, new[] { caesar.Id * 16 }, new[] { false }, 0) == -1,
                "Leave both materials under Caesar during the I:P summon");
            f.Duel.SolvingChainIndex = 3;
            var little = f.Extra(C.LittleKnight);
            var links = new[] { f.Extra(C.MoonOfTheClosedHeaven), little, f.Extra(C.Sprind) };
            var bodies = f.Bot.GetFaceupMonsters().ToList();
            if (reverse) bodies.Reverse();
            Check(f.AI.OnSelectCard(links, 1, 1, HintMsg.SpSummon, false).Single() == little &&
                f.AI.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, true).Single() == sequence &&
                f.AI.OnSelectCard(new[] { ip }, 1, 1, HintMsg.LinkMaterial, true).Single() == ip,
                "Link the offered Sequence and I:P into S:P");
            f.AI.CleanSelectMaterials();
            f.Pay(sequence, CardLocation.Grave);
            f.Pay(ip, CardLocation.Grave);
            SmithBody(f, little.Id, 6);
            f.AI.OnChainSolved(3);
            f.Duel.SolvingChainIndex = 2;
            if (state == "negated") f.Duel.NegatedChainIndexList.Add(2);
            else
            {
                var targets = f.Bot.GetFaceupMonsters().Concat(f.Bot.GetSpells()).Concat(new[] { forest }).ToList();
                if (reverse) targets.Reverse();
                Check(f.AI.OnSelectCard(targets, 1, 1, HintMsg.Destroy, false).Single() == forest,
                    "Destroy Deep Forest on link two after S:P arrives");
                f.Enemy.SpellZone[5] = null;
                forest.Location = CardLocation.Grave;
                f.Enemy.Graveyard.Add(forest);
                f.AI.OnMove(forest, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
            }
            f.AI.OnChainSolved(2);
            f.End(false, 1);
            Check(f.Bot.Graveyard.Contains(fusion) && f.Bot.Hand.Single() == nep && caesar.OverlayCount == 2 &&
                (f.Enemy.SpellZone[5] == forest) == (state == "negated") &&
                Read<ChainInfo>(f, "_forestLink") == null && !f.AI.HaveSelectedCards(),
                "Keep Fusion spent and clear the Deep Forest response in " + state);
        }
    }

    private static void ShadowEscape()
    {
        foreach (string state in new[] { "Ash", "Fusion", "set trap", "no revival", "Iron Wall", "Necrovalley",
            "disabled", "Hollowcore", "negated" })
        {
            var f = new Fixture();
            f.Duel.Turn = 5;
            f.Duel.Player = 1;
            f.Bot.LifePoints = 5700;
            f.Enemy.LifePoints = 550;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 6);
            var rock = f.Add(C.Zirconia, CardLocation.MonsterZone, 1);
            var zone = state == "no revival" ? CardLocation.Removed : CardLocation.Grave;
            var engraver = f.Add(C.FiendsmithEngraver, zone);
            var sequence = f.Add(C.FiendsmithsSequence, zone);
            f.Add(C.Rose, CardLocation.Grave);
            f.Add(C.InfiniteImpermanence, CardLocation.Grave);
            f.Add(C.InfiniteImpermanence, CardLocation.Grave);
            bool reserve = state == "Fusion";
            if (!reserve) f.Add(C.Fusion, CardLocation.Grave);
            if (state == "set trap")
                f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            else f.Hand(reserve ? C.Fusion : C.AshBlossomJoyousSpring);
            if (state == "Iron Wall") f.Bot.SpellZone[0] = Card(30459350, CardLocation.SpellZone, 0);
            if (state == "Necrovalley") f.Enemy.SpellZone[5] = Card(C.Necrovalley, CardLocation.SpellZone, 1);
            if (state == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(shadow, 1, null);
            var wipe = Card(reserve ? 53129443 : C.Raigeki, CardLocation.SpellZone, 1);
            f.Enemy.SpellZone[wipe.Sequence = 2] = wipe;
            f.Link(wipe, 0, false);
            if (state == "Hollowcore")
            {
                var hollow = f.Add(C.Hollow, CardLocation.Grave);
                Check(f.AI.OnSelectChain(new[] { shadow, hollow }, new[] { C.Shadow * 16, C.Hollow * 16 + 1 },
                    new[] { false, false }) == 1, "Prefer Hollowcore's negate to saving only A Bao");
                continue;
            }
            if (state == "set trap")
            {
                Check(!f.AI.OnSelectEffectYn(shadow, C.Shadow * 16) && f.Bot.SpellZone[1].IsFacedown(),
                    "A set Impermanence cannot pay A Bao's discard");
                continue;
            }
            int reply = f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }, 0);
            if (state == "no revival" || state == "Iron Wall" || state == "Necrovalley" || state == "disabled")
            {
                Check(reply == -1 && !f.AI.HaveSelectedCards(), "Decline the escape with " + state);
                continue;
            }
            Check(reply == 0, "Escape the opposing board wipe with A Bao, " + state);
            // The host announces Shadow as chain link two before its discard and mode prompts.
            f.Link(shadow, C.Shadow * 16, false);
            var cost = f.Bot.Hand.Single();
            Check(f.AI.OnSelectCard(new[] { cost }, 1, 1, HintMsg.Discard, false).Single() == cost,
                "Pay with the held " + cost.Name);
            f.Pay(cost, CardLocation.Grave);
            var options = new[] { C.Shadow * 16 + 2, C.Shadow * 16 + 3 };
            if (reserve) Array.Reverse(options);
            Check(f.AI.OnSelectOption(options) == (reserve ? 0 : 1),
                "Choose temporary banishment after paying the last hand card");
            f.Duel.SolvingChainIndex = 2;
            bool negated = state == "negated";
            ClientCard revived = null;
            if (negated) f.Duel.NegatedChainIndexList.Add(2);
            else
            {
                f.Pay(shadow, CardLocation.Removed);
                var pool = reserve ? new[] { engraver, sequence } : new[] { sequence, engraver };
                revived = f.AI.OnSelectCard(pool, 1, 1, HintMsg.SpSummon, false).Single();
                Check(pool.Contains(revived), "Revive an offered LIGHT Fiend after A Bao leaves the field");
                Revive(f, revived, 2, CardPosition.FaceUpAttack);
            }
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            f.Pay(rock, CardLocation.Grave);
            f.Pay(negated ? shadow : revived, CardLocation.Grave);
            f.End(false, 1);
            f.Enemy.SpellZone[2] = null;
            wipe.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(wipe);
            Check(f.Bot.Graveyard.Contains(cost) && f.Bot.Hand.Count == 0 && !f.AI.HaveSelectedCards(),
                "The discard remains spent after resolution, " + state);
            if (negated)
            {
                Check(f.Bot.Graveyard.Contains(shadow) && !f.Bot.Banished.Contains(shadow),
                    "A negated escape leaves A Bao on the field for Raigeki");
                continue;
            }
            Check(f.Bot.Banished.Contains(shadow) && f.Bot.Graveyard.Contains(revived) && f.Bot.GetMonsterCount() == 0,
                "The wipe clears Zirconia and the revived Fiend while A Bao is absent");
            f.Duel.Phase = DuelPhase.End;
            f.AI.OnNewPhase();
            f.Pay(shadow, CardLocation.MonsterZone);
            f.Bot.MonsterZone[shadow.Sequence = 2] = shadow;
            f.Duel.Turn++;
            f.Duel.Player = 0;
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var menu = f.Duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
            menu.SpellSetableCards.Add(f.Hand(C.InfiniteImpermanence));
            Check(f.AI.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Enter battle on turn six after A Bao returns, even drawing only a trap");
            f.Duel.Phase = DuelPhase.BattleStep;
            f.AI.OnNewPhase();
            var battle = f.Duel.BattlePhase;
            battle.CanMainPhaseTwo = true;
            shadow.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 0;
            battle.AttackableCards.Add(shadow);
            var attack = f.AI.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0 &&
                shadow.Attack >= f.Enemy.LifePoints, "Take A Bao's winning attack at 550 LP");
        }
    }

    private static void ShadowDestroy()
    {
        var f = new Fixture();
        f.OpponentMain();
        var shadow = f.Add(C.Shadow, CardLocation.MonsterZone, 5);
        var cost = f.Hand(C.Fusion);
        var monster = f.Threat(84815190);
        f.Link(monster, 84815190 * 16, false);
        Check(f.AI.OnSelectChain(new[] { shadow }, new[] { C.Shadow * 16 }, new[] { false }) == 0,
            "Keep A Bao's live opposing-turn destruction response");
        f.Link(shadow, C.Shadow * 16, false);
        Check(f.AI.OnSelectCard(new[] { cost }, 1, 1, HintMsg.Discard, false).Single() == cost,
            "Pay the offered discard for destruction");
        f.Pay(cost, CardLocation.Grave);
        Check(f.AI.OnSelectOption(new[] { C.Shadow * 16 + 3, C.Shadow * 16 + 2 }) == 1,
            "Use the destruction index even in a reversed option list");
        f.Duel.SolvingChainIndex = 2;
        Check(f.AI.OnSelectCard(new[] { shadow, monster }, 1, 1, HintMsg.Destroy, false).Single() == monster,
            "Destroy the opposing live target");
    }

    private static void EmergencySet()
    {
        foreach (int life in new[] { 4600, 8000 })
        {
            var f = new Fixture();
            f.Duel.Turn = 10;
            f.Bot.LifePoints = life;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
            foreach (int id in new[] { C.EffectVeiler, C.Lazuli })
            {
                var card = f.Hand(id);
                card.ActionIndex[(int)MainPhaseAction.MainAction.SetMonster] = menu.MonsterSetableCards.Count;
                menu.MonsterSetableCards.Add(card);
                menu.SummonableCards.Add(card);
            }
            f.Threat(7894706, 2);
            f.Add(7394770, CardLocation.SpellZone, 2);
            f.Enemy.SpellZone[5] = Card(65861210, CardLocation.SpellZone, 1);
            var action = f.AI.OnSelectIdleCmd(menu);
            Check((action.Action == MainPhaseAction.MainAction.SetMonster) == (life == 4600),
                "Use the spare body only against visible lethal, LP " + life);
        }
    }

    private static void LazuliAfterSearch()
    {
        foreach (string state in new[] { "Ash", "Droll", "disabled", "lock", "disabled lock", "missing", "no LP" })
        {
            var f = new Fixture();
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
            var lazuli = f.Hand(C.Lazuli);
            f.Hand(C.EffectVeiler);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            if (state == "Droll" || state == "no LP")
            {
                f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
                f.End(false);
            }
            else
            {
                f.Link(nep, C.Nepyrim * 16, true);
                f.End(true);
            }
            if (state == "lock" || state == "disabled lock")
            {
                var blocker = f.Threat(C.FossilDyna);
                typeof(ClientCard).GetProperty("Disabled").SetValue(blocker, state == "disabled lock" ? 1 : 0, null);
            }
            if (state == "disabled")
                typeof(ClientCard).GetProperty("Disabled").SetValue(nep, 1, null);
            if (state == "missing")
                f.Bot.ExtraDeck.Remove(f.Extra(C.Phantom));
            if (state == "no LP")
                f.Bot.LifePoints = 1000;
            var selected = f.Select(Activate(nep, C.Nepyrim * 16 + 1));
            bool extend = state == "Ash" || state == "Droll";
            Check(extend ? selected == nep : selected == null, "Lazuli extension after " + state);
            if (!extend)
                continue;
            f.Link(nep, C.Nepyrim * 16 + 1, true);
            Check(f.AI.OnSelectCard(new[] { lazuli }, 1, 1, HintMsg.Summon, false).Single() == lazuli,
                "Use the offered Lazuli for the additional Normal Summon");
            f.Bot.Hand.Remove(lazuli);
            lazuli.Location = CardLocation.MonsterZone;
            lazuli.Sequence = 3;
            lazuli.Position = (int)CardPosition.FaceUpAttack;
            f.Bot.MonsterZone[3] = lazuli;
            f.AI.OnMove(lazuli, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
            f.AI.OnSummoning();
            f.End(false);
            Check(f.Select(new MainPhase(), C.Phantom) == f.Extra(C.Phantom),
                "Link Nepyrim and Lazuli after the interrupted search");
            var pair = f.AI.OnSelectCard(new[] { lazuli, nep }, 2, 2, HintMsg.LinkMaterial, false);
            Check(pair.Count == 2 && pair.Contains(lazuli) && pair.Contains(nep), "Use both offered material identities");
            f.AI.CleanSelectMaterials();
            f.Pay(nep, CardLocation.Grave);
            f.Pay(lazuli, CardLocation.Grave);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
            Check(f.Select(Activate(phantom, C.Phantom * 16 + 1)) == phantom,
                "Pay Phantom when the recycle pair remains");
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, true);
            var rose = f.Extra(C.Rose);
            var got = f.AI.OnSelectCard(new[] { f.Extra(C.Zirconia), rose }, 1, 1, HintMsg.SpSummon, false).Single();
            Check(got == rose,
                "Use the legal Fairy plus Knight for Lady Rose " + got.Id);
            var recycled = f.AI.OnSelectCard(new[] { nep, lazuli }, 2, 2, HintMsg.FusionMaterial, false);
            Check(recycled.Count == 2 && recycled.Contains(nep) && recycled.Contains(lazuli),
                "Recycle Nepyrim and Lazuli without counting a Lazuli trigger");
        }
    }

    private static void StrandedPhantom()
    {
        foreach (string state in new[] { "Impermanence", "healthy", "tax", "tax then Droll", "battle", "no Lady", "no Quartz", "unspent", "Fusion negated", "Lazuli" })
        {
            var f = new Fixture();
            var sequence = f.Add(C.FiendsmithsSequence, CardLocation.MonsterZone, 2);
            var crystal = f.Add(C.Crystal, CardLocation.MonsterZone, 3);
            var sprind = f.Add(C.Sprind, CardLocation.MonsterZone, 4);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 6);
            f.Add(C.Hollow, CardLocation.Grave);
            f.Add(C.Hollow, CardLocation.Grave);
            f.Add(C.Dispersion, CardLocation.Grave);
            var fusion = f.Hand(C.Fusion);
            var nep = f.Hand(C.Nepyrim);
            var quartz = state == "no Quartz" ? null : f.Hand(state == "Lazuli" ? C.Lazuli : C.Quartz);
            f.Hand(C.EffectVeiler);
            if (state != "healthy")
                typeof(ClientCard).GetProperty("Disabled").SetValue(phantom, 1, null);
            if (state != "unspent")
            {
                f.Link(sequence, C.FiendsmithsSequence * 16, true);
                f.End(false);
            }
            if (state == "tax" || state == "tax then Droll")
            {
                f.Link(Card(C.MaxxC, CardLocation.Hand, 1), C.MaxxC * 16, true);
                f.End(false);
                if (state == "tax then Droll")
                {
                    f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
                    f.End(false);
                }
            }
            if (state == "no Lady") f.Bot.ExtraDeck.Remove(f.Extra(C.Rose));
            if (state == "battle") f.Duel.Turn = 3;
            var menu = Activate(fusion, C.Fusion * 16);
            menu.CanBattlePhase = state == "battle";
            var choice = f.Select(menu, C.Shadow);
            bool recover = state == "Impermanence" || state == "Fusion negated" || state == "Lazuli" || state == "tax then Droll";
            Check(recover ? choice == fusion : choice == null, "Use only the stranded Phantom recovery after " + state);
            if (!recover) continue;
            f.Link(fusion, C.Fusion * 16, true);
            if (state == "Fusion negated")
            {
                f.End(true);
                Check(f.Select(new MainPhase(), C.Shadow) == null, "Reassess after the Fusion failed");
                continue;
            }
            var rose = f.Extra(C.Rose);
            Check(f.AI.OnSelectCard(new[] { f.Extra(C.Seraphinite), rose }, 1, 1, HintMsg.SpSummon, false).Single() == rose,
                "Restore the Fusion for Hollowcore");
            var materials = f.AI.OnSelectCard(new[] { quartz, nep }, 2, 2, HintMsg.FusionMaterial, false);
            Check(materials.Contains(nep) && materials.Contains(quartz), "Use the two held Knights");
            f.Pay(quartz, CardLocation.Grave);
            f.Pay(nep, CardLocation.Grave);
            f.Pay(fusion, CardLocation.Grave);
            f.Add(C.Rose, CardLocation.MonsterZone, 1);
            f.End(false);
            Check(f.Select(new MainPhase(), C.Shadow) == f.Extra(C.Shadow), "Finish with Shadow after Lady resolves");
            var offered = new[] { sequence, crystal, phantom, rose }.ToList();
            var first = f.AI.OnSelectCard(offered, 1, 1, HintMsg.LinkMaterial, false).Single();
            offered.Remove(first);
            var second = f.AI.OnSelectCard(offered, 1, 1, HintMsg.LinkMaterial, false).Single();
            Check(first != second && new[] { first, second }.Contains(sequence) && new[] { first, second }.Contains(phantom) &&
                f.Bot.MonsterZone[4] == sprind, "Use the Fiend and the disabled Phantom while preserving Sprind and Lady");
        }
    }

    private static void TwoNepyrim()
    {
        foreach (bool reversed in new[] { false, true })
        {
            var f = new Fixture();
            var first = f.Add(C.Nepyrim, CardLocation.MonsterZone, 0);
            typeof(ClientCard).GetProperty("Disabled").SetValue(first, 1, null);
            var second = f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
            var seraphinite = f.Add(C.Seraphinite, CardLocation.MonsterZone, 3);
            f.Add(C.Hollow, CardLocation.Grave);
            f.Hand(C.InfiniteImpermanence);
            Check(f.Select(new MainPhase(), C.Masquerena, C.Phantom) == f.Extra(C.Phantom),
                "Phantom remains possible after Impermanence on one Nepyrim");
            var pool = new[] { first, seraphinite, second }.ToList();
            if (reversed)
                pool.Reverse();
            var one = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
            pool.Remove(one);
            var two = f.AI.OnSelectCard(pool, 1, 1, HintMsg.LinkMaterial, false).Single();
            Check(one != two && one.Id == C.Nepyrim && two.Id == C.Nepyrim,
                "Keep Seraphinite by paying two distinct Nepyrim cards");
        }
    }

    private static Fixture Crisis(int lp = 1900)
    {
        var f = new Fixture();
        f.Duel.Turn = 11;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Bot.LifePoints = lp;
        f.Threat(7894706, 2);
        return f;
    }

    private static void CrystalPayment(bool linked, bool subset)
    {
        var f = Crisis();
        var rose = f.Add(C.Rose, CardLocation.Grave);
        var sera = f.Add(C.Seraphinite, CardLocation.Grave);
        var zir = f.Add(C.Zirconia, CardLocation.Grave);
        var crystal = f.Add(C.Crystal, CardLocation.Grave);
        f.Add(C.FiendsmithsLacrima, CardLocation.Removed);
        var hand = f.Hand(C.Fusion);
        var gy = f.Add(C.Fusion, CardLocation.Grave);
        var trap = f.Add(C.InfiniteImpermanence, CardLocation.SpellZone, 1);
        trap.Position = (int)CardPosition.FaceDownDefence;
        f.Add(C.Brilliant, CardLocation.SpellZone, 2);
        f.Enemy.SpellZone[5] = Card(65861210, CardLocation.SpellZone, 1);
        var menu = Activate(crystal, 0);
        menu.CanBattlePhase = true;
        menu.CanEndPhase = true;
        menu.SpellSetableCards.Add(hand);
        Fixture.Offer(menu, gy, 0);
        Fixture.Offer(menu, trap, 0);
        f.Duel.MainPhase = menu;
        var action = f.AI.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[action.Index] == crystal,
            "Crystal under lethal after exhausted engine");
        if (linked) f.Link(crystal, 0, false);
        var offer = subset ? new[] { rose, sera } : new[] { rose, sera, zir };
        var chosen = f.AI.OnSelectCard(offer, 1, 1, HintMsg.Remove, false).Single();
        Check(chosen == (subset ? sera : zir), "cost drawn only from offered fuel, linked=" + linked + " subset=" + subset);
        f.Pay(chosen, CardLocation.Removed);
        if (!linked) f.Link(crystal, 0, true);
        f.End(true);
        Check(f.Select(Activate(crystal, 0)) == null, "negated revival cost paid, no second use");
    }

    private static void TestCrystal()
    {
        foreach (bool linked in new[] { false, true })
        {
            var f = new Fixture();
            var crystal = f.Add(C.Crystal, CardLocation.Grave);
            var lady = f.Add(C.Rose, CardLocation.Grave);
            var lacrima = f.Add(C.FiendsmithsLacrima, CardLocation.Grave);
            Check(f.Select(Activate(crystal, 0)) == crystal, "Ordinary Crystal revival with Lacrima available");
            if (linked) f.Link(crystal, 0, false);
            var chosen = f.AI.OnSelectCard(new[] { lady, lacrima }, 1, 1, HintMsg.Remove, false).Single();
            Check(chosen == lacrima, "Preserve Lady on the ordinary Crystal revival, linked=" + linked);
        }
        foreach (bool linked in new[] { false, true })
            foreach (bool subset in new[] { false, true }) CrystalPayment(linked, subset);
        foreach (var fuel in new[] { C.Rose, C.Master, C.Seraphinite, C.Zirconia, C.FiendsmithsLacrima, C.Phantom, C.Fusion })
        {
            foreach (int lp in new[] { 5000, 5001 })
            {
                var f = Crisis(lp);
                var rose = f.Add(C.Crystal, CardLocation.Grave);
                f.Add(fuel, CardLocation.Grave);
                var chosen = f.Select(Activate(rose, 0));
                bool expect = fuel == C.FiendsmithsLacrima ||
                    lp == 5000 && fuel != C.Phantom && fuel != C.Fusion && fuel != C.Rose;
                Check((chosen == rose) == expect, "GY fuel " + fuel + " at LP " + lp);
            }
        }
        foreach (int id in new[] { 47355498, 73599290, 5851097, 30459350, 34267821, 42009836, 47084486,
            59509952, 65403020, 88240808, 97940434, 30241314 })
        foreach (bool disabled in new[] { false, true })
        {
            var f = Crisis();
            var crystal = f.Add(C.Crystal, CardLocation.Grave);
            f.Add(C.Zirconia, CardLocation.Grave);
            if (id == 34267821)
            {
                f.Link(Card(id, CardLocation.Hand, 1), id * 16 + 1, true);
                f.End(disabled);
            }
            else
            {
                bool continuous = new[] { 47355498, 73599290, 5851097, 30459350, 30241314 }.Contains(id);
                var card = continuous ? Card(id, CardLocation.SpellZone, 1) : f.Threat(id, 3);
                if (continuous) f.Enemy.SpellZone[card.Sequence = id == 47355498 ? 5 : 1] = card;
                typeof(ClientCard).GetProperty("Disabled").SetValue(card, disabled ? 1 : 0, null);
            }
            bool expect = (disabled || id == 30241314);
            Check((f.Select(Activate(crystal, 0)) == crystal) == expect,
                "active and disabled restriction " + id + " disabled=" + disabled);
        }
        foreach (string test in new[] { "wrong-desc", "monster", "def", "hidden", "blocked", "not-offered",
            "used-field", "queue", "other-chain", "engine", "disabled", "set", "main2", "no-cost" })
        {
            var f = Crisis();
            var crystal = f.Add(C.Crystal, CardLocation.Grave);
            if (test != "no-cost") f.Add(C.Seraphinite, CardLocation.Grave);
            var menu = test == "not-offered" ? new MainPhase() : Activate(crystal, test == "wrong-desc" ? C.Crystal * 16 + 1 : 0);
            menu.CanEndPhase = true;
            if (test == "monster") f.Add(C.Lazuli, CardLocation.MonsterZone, 1).Position = (int)CardPosition.FaceDownDefence;
            if (test == "def") f.Enemy.MonsterZone[2].Position = (int)CardPosition.FaceUpDefence;
            if (test == "hidden") f.Enemy.MonsterZone[2].Position = (int)CardPosition.FaceDownDefence;
            if (test == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(crystal, 1, null);
            if (test == "main2") f.Duel.Phase = DuelPhase.Main2;
            if (test == "used-field")
            {
                crystal.Location = CardLocation.MonsterZone;
                f.Link(crystal, 0, true);
                f.End(false);
                crystal.Location = CardLocation.Grave;
            }
            if (test == "other-chain") f.Link(Card(14558127, CardLocation.Hand, 1), 0, false);
            if (test == "engine") Fixture.Offer(menu, f.Hand(C.Raigeki), 0);
            if (test == "blocked")
            {
                var shangri = f.Threat(73542331, 1);
                f.AI.Executor.OnHintZone(1, 31 << 16);
                f.Link(shangri, 0, true);
                f.End(false);
            }
            if (test == "set")
            {
                foreach (int id in new[] { C.EffectVeiler, C.Lazuli })
                {
                    var c = f.Hand(id);
                    c.ActionIndex[(int)MainPhaseAction.MainAction.SetMonster] = menu.MonsterSetableCards.Count;
                    menu.MonsterSetableCards.Add(c);
                    menu.SummonableCards.Add(c);
                }
            }
            f.Duel.MainPhase = menu;
            var gate = (System.Threading.SemaphoreSlim)typeof(GemKnightExecutor).GetField("Capacity",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
            if (test == "queue")
            {
                gate.Wait();
                gate.Wait();
            }
            MainPhaseAction action;
            try
            {
                action = f.AI.OnSelectIdleCmd(menu);
            }
            finally
            {
                if (test == "queue") gate.Release(2);
            }
            if (test == "set")
                Check(action.Action == MainPhaseAction.MainAction.SetMonster && menu.MonsterSetableCards[action.Index].Id == C.Lazuli,
                    "Lazuli set before Veiler and recovery");
            else if (test == "engine")
                Check(action.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[action.Index].Id == C.Raigeki,
                    "Board clear before revival");
            else
                Check((action.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[action.Index] == crystal)
                    == ((test == "queue" || test == "used-field" || test == "main2")), "gate " + test);
        }
    }

    private static void PreservePhantomPair()
    {
        foreach (int partner in new[] { C.Nepyrim, C.Lazuli })
        foreach (string state in new[] { "board", "Maxx C", "Fuwalos", "Droll", "short", "Dispersion", "Lady" })
        {
            var f = new Fixture();
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            f.Add(partner, CardLocation.MonsterZone, 2);
            if (state == "board") f.Threat(15291624);
            else
            {
                int id = state == "Maxx C" ? C.MaxxC : state == "Fuwalos" ? 42141493 : 94145021;
                f.Link(Card(id, CardLocation.Hand, 1), id * 16, true);
                f.End(false);
            }
            if (state == "Dispersion")
            {
                f.Hand(C.Dispersion);
                f.Add(C.Fusion, CardLocation.Grave);
            }
            if (state == "Lady") f.Add(C.Rose, CardLocation.MonsterZone, 3);
            f.Bot.LifePoints = state == "short" ? 1000 : 1001;
            var choice = f.Select(new MainPhase(), C.Phantom);
            Check((choice == f.Extra(C.Phantom)) == (state == "Droll"), "Recheck Phantom recovery under " + state);
            if (choice == null) continue;
            var second = f.Bot.MonsterZone[2];
            var pair = f.AI.OnSelectCard(new[] { nep, second }, 2, 2, HintMsg.LinkMaterial, false);
            Check(pair.Count == 2 && pair.Contains(nep) && pair.Contains(second), "Link with both offered cards");
            f.AI.CleanSelectMaterials();
            f.Pay(nep, CardLocation.Grave);
            f.Pay(second, CardLocation.Grave);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
            Check(f.Select(Activate(phantom, C.Phantom * 16 + 1)) == phantom, "Recycle through Droll above 1000 LP");
            f.Link(phantom, C.Phantom * 16 + 1, true);
            var first = f.AI.OnSelectCard(new[] { second, nep }, 1, 1, HintMsg.FusionMaterial, false).Single();
            var other = first == nep ? second : nep;
            Check(f.AI.OnSelectCard(new[] { other }, 1, 1, HintMsg.FusionMaterial, false).Single() == other,
                "Pay from the fresh second offer even with two matching names");
        }
    }

    private static void DrollBattleNormal()
    {
        // Route 02 after the first Normal Summon. Droll follows the
        // Dispersion search, before there is a Fusion in the Graveyard.
        foreach (int partner in new[] { C.Lazuli, C.Nepyrim })
        foreach (int life in new[] { 1000, 8000 })
        {
            var f = new Fixture();
            f.GoSecond(46986414); // Dark Magician, 2500 ATK
            f.Bot.LifePoints = life;
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            var spare = f.Hand(partner);
            foreach (int id in new[] { C.AshBlossomJoyousSpring, C.EffectVeiler, C.InfiniteImpermanence, C.InfiniteImpermanence })
                f.Hand(id);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            Check(f.AI.OnSelectEffectYn(nep, C.Nepyrim * 16), "Start the Nepyrim search before Droll");
            f.Link(nep, C.Nepyrim * 16, true);
            var dispersion = Card(C.Dispersion, CardLocation.Deck, 0);
            var search = new[] { Card(C.Hollow, CardLocation.Deck, 0), dispersion };
            Check(f.AI.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single() == dispersion,
                "Open with Dispersion before the search lock");
            var held = f.Hand(C.Dispersion);
            f.End(false);
            f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
            f.End(false);

            var menu = Activate(held, C.Dispersion * 16);
            Fixture.Offer(menu, nep, C.Nepyrim * 16 + 1);
            menu.CanBattlePhase = true;
            var selected = f.Select(menu);
            if (life == 1000)
            {
                Check(selected == held && !f.AI.HaveSelectedCards(),
                    "Keep the hand and field Fusion available when Phantom would cost all remaining LP");
                continue;
            }
            Check(selected == nep, "Use Nepyrim's extra Normal Summon into Dark Magician under Droll with " + spare.Name);
            f.Link(nep, C.Nepyrim * 16 + 1, true);
            Check(f.AI.OnSelectCard(new[] { spare }, 1, 1, HintMsg.Summon, false).Single() == spare,
                "Normal Summon the offered partner from hand");
            f.Bot.Hand.Remove(spare);
            spare.Location = CardLocation.MonsterZone;
            spare.Sequence = 2;
            spare.Position = (int)CardPosition.FaceUpAttack;
            f.Bot.MonsterZone[2] = spare;
            f.AI.OnMove(spare, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
            f.AI.OnSummoning();
            f.End(false);
            var follow = Activate(held, C.Dispersion * 16);
            follow.CanBattlePhase = true;
            Check(f.Select(follow, C.Masquerena, C.Phantom) == f.Extra(C.Phantom),
                "Follow the extra Normal Summon with Phantom despite held Dispersion");
        }
    }

    private static void DrollAfterDrawEffect()
    {
        foreach (string state in new[] { "Ash", "negated Droll", "Necrovalley", "Maxx C", "Fuwalos" })
        {
            var f = new Fixture();
            bool fuwalos = state == "Fuwalos";
            if (!fuwalos) f.GoSecond(46986414); // Fuwalos requires an empty opposing field.
            if (state == "Necrovalley")
            {
                var valley = Card(C.Necrovalley, CardLocation.SpellZone, 1);
                f.Enemy.SpellZone[valley.Sequence = 5] = valley;
            }
            int tax = fuwalos ? 42141493 : C.MaxxC;
            f.Link(Card(tax, CardLocation.Hand, 1), tax * 16, true);
            f.End(false);
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            var lazuli = f.Hand(C.Lazuli);
            f.Hand(C.AshBlossomJoyousSpring);
            f.Hand(C.EffectVeiler);
            f.Hand(C.InfiniteImpermanence);
            if (!fuwalos) f.Hand(C.InfiniteImpermanence);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            f.Link(nep, C.Nepyrim * 16, false);
            var menu = new MainPhase { CanBattlePhase = !fuwalos };
            if (state == "Ash")
            {
                f.Link(Card(C.AshBlossomJoyousSpring, CardLocation.Hand, 1), 0, true);
                f.AI.OnChainSolved(2);
                f.End(true, 1);
            }
            else
            {
                Fixture.Offer(menu, f.Hand(C.Dispersion), C.Dispersion * 16);
                f.End(false);
                f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
                f.End(state == "negated Droll");
            }
            Fixture.Offer(menu, nep, C.Nepyrim * 16 + 1);
            bool extend = state == "Maxx C" || fuwalos;
            Check((f.Select(menu) == nep) == extend, "Reassess the extra Normal Summon after " + state);
            if (!extend) continue;
            f.Link(nep, C.Nepyrim * 16 + 1, true);
            Check(f.AI.OnSelectCard(new[] { lazuli }, 1, 1, HintMsg.Summon, false).Single() == lazuli,
                "Use the offered Lazuli while both players cannot draw");
            f.Bot.Hand.Remove(lazuli);
            lazuli.Location = CardLocation.MonsterZone;
            lazuli.Position = (int)CardPosition.FaceUpAttack;
            f.Bot.MonsterZone[lazuli.Sequence = 2] = lazuli;
            f.AI.OnMove(lazuli, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
            f.AI.OnSummoning();
            f.End(false);
            var follow = Activate(f.Bot.Hand.Single(c => c.Id == C.Dispersion), C.Dispersion * 16);
            follow.CanBattlePhase = !fuwalos;
            Check(f.Select(follow, C.Phantom) == f.Extra(C.Phantom),
                "Droll prevents the opposing draw on the Phantom Link under " + state);
        }
    }

    private static void DrawEffectReset()
    {
        var f = new Fixture();
        f.GoSecond(46986414);
        f.Add(C.DDDWaveHighKingCaesar, CardLocation.MonsterZone, 2);
        f.Add(C.Fusion, CardLocation.Grave);
        foreach (bool locked in new[] { true, false })
        {
            f.Link(Card(C.MaxxC, CardLocation.Hand, 1), C.MaxxC * 16, true);
            f.End(false);
            var spell = f.Hand(C.Dispersion);
            if (locked)
            {
                f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
                f.End(false);
            }
            var menu = Activate(spell, C.Dispersion * 16);
            menu.CanBattlePhase = true;
            Check((f.Select(menu) == spell) == locked,
                "With Caesar established, only stop for a live opposing draw effect, locked=" + locked);
            if (!locked) continue;
            f.Pay(spell, CardLocation.SpellZone);
            f.Bot.SpellZone[spell.Sequence = 1] = spell;
            f.Link(spell, C.Dispersion * 16, true);
            f.End(true);
            f.Pay(spell, CardLocation.Grave);
            f.Duel.Turn += 2;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
        }
    }

    private static void DrollBattlePair()
    {
        foreach (int partner in new[] { C.Nepyrim, C.Lazuli })
        foreach (string state in new[] { "3000 ATK", "1000 LP", "no battle", "Maxx C", "Necrovalley", "live", "reverse" })
        {
            var f = new Fixture();
            f.GoSecond(state == "3000 ATK" ? 89631139 : 46986414);
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            var other = f.Add(partner, CardLocation.MonsterZone, 2);
            int interruption = state == "Maxx C" ? C.MaxxC : 94145021;
            f.Link(Card(interruption, CardLocation.Hand, 1), interruption * 16, true);
            f.End(false);
            if (state == "1000 LP") f.Bot.LifePoints = 1000;
            if (state == "Necrovalley")
            {
                var valley = Card(C.Necrovalley, CardLocation.SpellZone, 1);
                f.Enemy.SpellZone[valley.Sequence = 5] = valley;
            }
            bool reverse = state == "reverse";
            bool recover = state == "live" || reverse;
            var menu = new MainPhase { CanBattlePhase = state != "no battle" };
            var offered = reverse ? new[] { C.Phantom, C.Masquerena } : new[] { C.Masquerena, C.Phantom };
            var action = f.Select(menu, offered);
            Check(recover ? action == f.Extra(C.Phantom) : action == null && !f.AI.HaveSelectedCards(),
                "Recheck the turn-two Phantom pair with " + other.Name + " under " + state);
            if (!recover) continue;

            var bodies = reverse ? new[] { other, nep } : new[] { nep, other };
            var link = f.AI.OnSelectCard(bodies, 2, 2, HintMsg.LinkMaterial, false);
            Check(link.Count == 2 && link.Contains(nep) && link.Contains(other), "Link the two distinct offered Gems");
            f.AI.CleanSelectMaterials();
            foreach (var card in link) f.Pay(card, CardLocation.Grave);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
            var recycle = Activate(phantom, C.Phantom * 16 + 1);
            recycle.CanBattlePhase = true;
            Check(f.Select(recycle) == phantom, "Use Phantom's Fusion effect through Droll");
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, true);
            var choices = new[] { f.Extra(C.Seraphinite), f.Extra(C.Rose) }.ToList();
            if (partner == C.Lazuli) choices.Add(f.Extra(C.Zirconia));
            if (reverse) choices.Reverse();
            Check(f.AI.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == f.Extra(C.Rose),
                "Lady Rose can beat the 2500 ATK blocker");
            var materials = f.AI.OnSelectCard(bodies, 2, 2, HintMsg.FusionMaterial, false);
            Check(materials.Count == 2 && materials.Contains(nep) && materials.Contains(other) && f.Bot.LifePoints == 7000,
                "Pay 1000 LP and recycle both Link materials");
            foreach (var card in materials) f.Pay(card, CardLocation.Deck);
            PhantomBattle(f, phantom, C.Rose);
        }
    }

    private static void PhantomBattle(Fixture f, ClientCard phantom, int targetId, int slot = 2, int bonus = 0)
    {
        var fusion = f.Add(targetId, CardLocation.MonsterZone, slot);
        f.AI.OnMove(fusion, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        if (bonus > 0) typeof(ClientCard).GetProperty("Attack").SetValue(fusion, fusion.Attack + bonus, null);
        f.End(false, f.Duel.SolvingChainIndex);
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        battle.AttackableCards.Add(phantom);
        battle.AttackableCards.Add(fusion);
        fusion.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
        var attack = f.AI.OnSelectBattleCmd(battle);
        var target = f.Enemy.MonsterZone[0];
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 1 &&
            f.AI.OnSelectCard(new[] { target }, 1, 1, HintMsg.AttackTarget, true).Single() == target,
            "Use " + fusion.Name + " against " + target.Name + " and save Phantom for the open lane");
    }

    private static void ArmadilloThroughDroll()
    {
        // Route 01 has a Rock even without Lazuli. Hollowcore is the Knight.
        var f = new Fixture();
        f.GoSecond(65957473); // Metal Armored Bug, 2800 ATK
        var arm = f.Add(C.Armadillo, CardLocation.MonsterZone, 1);
        foreach (int id in new[] { C.AshBlossomJoyousSpring, C.EffectVeiler, C.MaxxC, C.InfiniteImpermanence, C.InfiniteImpermanence })
            f.Hand(id);
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        Check(f.AI.OnSelectEffectYn(arm, C.Armadillo * 16), "Use the Armadillo opener");
        f.Link(arm, C.Armadillo * 16, true);
        var choices = new[] { Card(C.Nepyrim, CardLocation.Deck, 0), Card(C.Hollow, CardLocation.Deck, 0) };
        Check(f.AI.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single() == choices[1],
            "Find Hollowcore before Droll");
        var hollow = f.Hand(C.Hollow);
        f.End(false);
        f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
        f.End(false);
        var summon = Activate(hollow, C.Hollow * 16);
        summon.CanBattlePhase = true;
        Check(f.Select(summon) == hollow, "Hollowcore is live after Droll");
        var costs = new[] { Card(C.Garnet, CardLocation.Deck, 0), Card(C.Fusion, CardLocation.Deck, 0) };
        Check(f.AI.OnSelectCard(costs, 1, 1, HintMsg.ToGrave, false).Single() == costs[1], "Pay with Gem-Knight Fusion");
        var fusion = f.Add(C.Fusion, CardLocation.Grave);
        f.AI.OnMove(fusion, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        f.Link(hollow, C.Hollow * 16, true);
        f.Bot.Hand.Remove(hollow);
        hollow.Location = CardLocation.MonsterZone;
        hollow.Position = (int)CardPosition.FaceUpDefence;
        f.Bot.MonsterZone[hollow.Sequence = 2] = hollow;
        f.AI.OnMove(hollow, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
        f.End(false);
        Check(f.Select(new MainPhase { CanBattlePhase = true }, C.Phantom) == f.Extra(C.Phantom),
            "Use Armadillo and Hollowcore for Phantom under Droll");
        var link = f.AI.OnSelectCard(new[] { arm, hollow }, 2, 2, HintMsg.LinkMaterial, false);
        Check(link.Count == 2 && link.Contains(arm) && link.Contains(hollow), "Link the offered Rock and Knight");
        f.AI.CleanSelectMaterials();
        foreach (var card in link) f.Pay(card, CardLocation.Grave);
        var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
        var menu = Activate(fusion, C.Fusion * 16 + 1);
        Fixture.Offer(menu, phantom, C.Phantom * 16 + 1);
        menu.CanBattlePhase = true;
        Check(f.Select(menu) == phantom, "Recycle through Phantom before recovering Fusion");
        f.Bot.LifePoints -= 1000;
        f.Link(phantom, C.Phantom * 16 + 1, true);
        var zirconia = f.Extra(C.Zirconia);
        Check(f.AI.OnSelectCard(new[] { zirconia }, 1, 1, HintMsg.SpSummon, false).Single() == zirconia,
            "Only Zirconia is legal from Armadillo and Hollowcore");
        var pair = f.AI.OnSelectCard(new[] { hollow, arm }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Count == 2 && pair.Contains(hollow) && pair.Contains(arm), "Recycle both link materials");
        foreach (var card in pair) f.Pay(card, CardLocation.Deck);
        Check(f.Bot.Graveyard.Single() == fusion, "Keep the original Hollowcore payment in the Graveyard");
        PhantomBattle(f, phantom, C.Zirconia);
    }

    private static void ZirconiaNormal()
    {
        // Route 02 with both partners drawn. Only Lazuli supplies the Rock.
        foreach (bool reverse in new[] { false, true })
        {
            var f = new Fixture();
            f.GoSecond(65957473);
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            var second = f.Hand(C.Nepyrim);
            var lazuli = f.Hand(C.Lazuli);
            f.Hand(C.AshBlossomJoyousSpring);
            f.Hand(C.InfiniteImpermanence);
            f.Hand(C.EffectVeiler);
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            f.Link(nep, C.Nepyrim * 16, true);
            var dispersion = f.Hand(C.Dispersion);
            f.End(false);
            f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
            f.End(false);
            var menu = Activate(dispersion, C.Dispersion * 16);
            Fixture.Offer(menu, nep, C.Nepyrim * 16 + 1);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == nep, "Take the additional Normal Summon when one partner can clear 2800 ATK");
            f.Link(nep, C.Nepyrim * 16 + 1, true);
            var options = reverse ? new[] { lazuli, second } : new[] { second, lazuli };
            Check(f.AI.OnSelectCard(options, 1, 1, HintMsg.Summon, false).Single() == lazuli,
                "Choose Lazuli over the second Nepyrim for Zirconia, reversed=" + reverse);
        }
    }

    private static void ZirconiaLink()
    {
        foreach (string state in new[] { "duplicate", "missing", "2900", "2700", "2800", "2850" })
        {
            var f = new Fixture();
            f.GoSecond(state == "2900" ? 32626733 : state == "2700" ? 42129512 : state == "2850" ? 39111158 : 65957473);
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            var spare = f.Add(state == "duplicate" ? C.Nepyrim : C.Lazuli, CardLocation.MonsterZone, 2);
            if (state == "missing") f.Bot.ExtraDeck.Remove(f.Extra(C.Zirconia));
            f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
            f.End(false);
            var chosen = f.Select(new MainPhase { CanBattlePhase = true }, C.Phantom);
            bool extend = state == "2700" || state == "2800" || state == "2850";
            Check(extend ? chosen == f.Extra(C.Phantom) : chosen == null && !f.AI.HaveSelectedCards(),
                "Link only for a winning Zirconia battle, " + state);
            if (!extend) continue;
            var link = f.AI.OnSelectCard(new[] { spare, nep }, 2, 2, HintMsg.LinkMaterial, false);
            Check(link.Count == 2 && link.Contains(nep) && link.Contains(spare), "Use Lazuli and Nepyrim for Phantom");
        }
    }

    private static void ZirconiaFusion()
    {
        foreach (string state in new[] { "Mudora", "Crow", "live", "reverse" })
        {
            var f = new Fixture();
            f.GoSecond(65957473);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
            var nep = f.Add(C.Nepyrim, CardLocation.Grave);
            var lazuli = f.Add(C.Lazuli, CardLocation.Grave);
            bool shuffled = state == "Mudora";
            var pair = shuffled ? new[] { f.Add(C.Quartz, CardLocation.Grave), f.Add(C.Hollow, CardLocation.Grave) }
                : new[] { lazuli, nep };
            var menu = Activate(phantom, C.Phantom * 16 + 1);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == phantom, "Activate Phantom against 2800 ATK, " + state);
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, true);
            if (shuffled || state == "Crow")
            {
                // CL2 can change the pool. Crow leaves Lazuli face-up and usable.
                if (shuffled)
                {
                    f.Link(Card(99937011, CardLocation.Grave, 1), 0, true);
                    f.Pay(nep, CardLocation.Deck);
                    f.Pay(lazuli, CardLocation.Deck);
                }
                else
                {
                    f.Link(Card(24508238, CardLocation.Hand, 1), 24508238 * 16, true);
                    f.Pay(lazuli, CardLocation.Removed);
                }
                f.AI.OnChainSolved(2);
                f.Duel.SolvingChainIndex = 1;
            }
            var choices = shuffled ? new[] { f.Extra(C.Rose) } :
                new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite), f.Extra(C.Zirconia) };
            if (state == "reverse") Array.Reverse(choices);
            var target = f.Extra(shuffled ? C.Rose : C.Zirconia);
            Check(f.AI.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == target,
                "Use the current Phantom choices against 2800 ATK, " + state);
            var materials = f.AI.OnSelectCard(pair, 2, 2, HintMsg.FusionMaterial, false);
            Check(materials.Count == 2 && materials.Contains(pair[0]) && materials.Contains(pair[1]) &&
                f.Bot.LifePoints == 7000, "Return the two live materials after " + state);
        }
    }

    private static void MasterAfterRemoval()
    {
        // CL2 Mudora shuffles the only Rock away. Master needs three
        // Knights, and only Gems still in the Graveyard grant its ATK.
        foreach (string state in new[] { "2500", "tie", "missing", "Crow", "live", "reverse", "bonus", "split" })
        {
            bool bonus = state == "bonus" || state == "split";
            bool crow = state == "Crow";
            var f = new Fixture();
            f.GoSecond(state == "2500" ? 46986414 : state == "tie" || bonus ? 32626733 : 65957473);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
            var lazuli = f.Add(C.Lazuli, CardLocation.Grave);
            var nep = f.Add(C.Nepyrim, CardLocation.Grave);
            var quartz = f.Add(C.Quartz, CardLocation.Grave);
            var hollow = f.Add(C.Hollow, bonus ? CardLocation.Removed : CardLocation.Grave);
            var pool = new[] { nep, quartz, hollow }.ToList();
            if (bonus) pool.Insert(0, f.Add(C.Garnet, CardLocation.Grave));
            if (state == "missing") f.Add(C.Master, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            var menu = Activate(phantom, C.Phantom * 16 + 1);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == phantom, "Start the Phantom Fusion before material disruption, " + state);
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, false);
            var response = crow ? Card(24508238, CardLocation.Hand, 1) : Card(99937011, CardLocation.Grave, 1);
            f.Link(response, crow ? 24508238 * 16 : 0, true);
            response.LastLocation = response.Location;
            response.Location = crow ? CardLocation.Grave : CardLocation.Removed;
            if (crow) f.Enemy.Graveyard.Add(response);
            else f.Enemy.Banished.Add(response);
            f.AI.OnMove(response, 1, (int)response.LastLocation, 1, (int)response.Location);
            f.Pay(lazuli, crow ? CardLocation.Removed : CardLocation.Deck);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            var choices = new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite) }.ToList();
            if (state != "missing") choices.Add(f.Extra(C.Master));
            if (crow) choices.Add(f.Extra(C.Zirconia));
            if (state == "reverse" || state == "split") choices.Reverse();
            var expected = crow ? C.Zirconia :
                state == "2500" || state == "tie" || state == "missing" ? C.Rose : C.Master;
            var target = f.AI.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single();
            Check(target == f.Extra(expected) && f.Bot.LifePoints == 7000,
                "Choose the live Fusion after the paid effect loses its Rock or Crow banishes it, " + state);
            if (expected != C.Master) continue;

            var picked = new ClientCard[3];
            if (state == "reverse" || state == "split")
            {
                for (int i = 0; i < picked.Length; ++i)
                {
                    pool.Reverse();
                    picked[i] = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
                    Check(pool.Remove(picked[i]), "Select a remaining Knight from split offer " + (i + 1));
                }
            }
            else
                picked = f.AI.OnSelectCard(pool, 3, 3, HintMsg.FusionMaterial, false).ToArray();
            Check(picked.Length == 3 && picked.Distinct().Count() == 3 && picked.Contains(hollow) &&
                !picked.Contains(lazuli) && !f.AI.HaveSelectedCards(), "Recycle three distinct Knights, using banished fuel first");
            foreach (var card in picked) f.Pay(card, CardLocation.Deck);
            Check(f.Bot.Graveyard.Count == (bonus ? 1 : 0) && !f.Bot.Banished.Contains(hollow),
                "Count Master's ATK only after shuffling back the materials");
            PhantomBattle(f, phantom, C.Master, 2, f.Bot.Graveyard.Count * 100);
        }
    }

    private static void MasterWithSeraphinite()
    {
        // A drawn Brilliant Fusion has no Quartz lock. Hollowcore is
        // already banished, so it cannot negate Mudora from the GY.
        foreach (string state in new[] { "live", "in progress", "GY Engraver", "2500", "2900", "no battle",
            "no Requiem", "no Moon", "no Sequence", "no Lacrima", "no Crimson", "no Engraver" })
        {
            var f = new Fixture();
            f.GoSecond(state == "2500" ? 46986414 : state == "2900" ? 32626733 : 65957473);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 6);
            typeof(ClientCard).GetProperty("LinkMarker").SetValue(phantom, phantom.Data.LinkMarker, null);
            var lazuli = f.Add(C.Lazuli, CardLocation.Grave);
            var nep = f.Add(C.Nepyrim, CardLocation.Grave);
            var quartz = f.Add(C.Quartz, CardLocation.Grave);
            var hollow = f.Add(C.Hollow, CardLocation.Removed);
            f.Add(C.Brilliant, CardLocation.SpellZone, 2);
            var sera = f.Add(C.Seraphinite, CardLocation.MonsterZone, 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(sera, 0, null);
            typeof(ClientCard).GetProperty("Defense").SetValue(sera, 0, null);
            f.Add(C.Nepyrim, CardLocation.MonsterZone, 0);
            if (state == "in progress")
            {
                f.Add(C.FiendsmithsRequiem, CardLocation.Grave);
                f.Add(C.LacrimaTheCrimsonTears, CardLocation.MonsterZone, 4);
                f.Add(C.FiendsmithEngraver, CardLocation.Grave);
            }
            else if (state == "GY Engraver")
            {
                f.Add(C.FiendsmithEngraver, CardLocation.Grave);
                f.Add(C.FiendsmithEngraver, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            }
            else if (state != "live")
            {
                int lost = state == "no Moon" ? C.MoonOfTheClosedHeaven : state == "no Sequence" ? C.FiendsmithsSequence :
                    state == "no Lacrima" ? C.FiendsmithsLacrima : state == "no Crimson" ? C.LacrimaTheCrimsonTears :
                    state == "no Engraver" ? C.FiendsmithEngraver : C.FiendsmithsRequiem;
                int copies = lost == C.LacrimaTheCrimsonTears || lost == C.FiendsmithEngraver ? 2 : 1;
                for (int i = 0; i < copies; i++)
                    f.Add(lost, CardLocation.Removed).Position = (int)CardPosition.FaceDownDefence;
            }

            var menu = f.Duel.MainPhase = Activate(phantom, C.Phantom * 16 + 1);
            menu.CanBattlePhase = state != "no battle";
            if (state == "no Requiem")
                Check(f.Select(menu, C.Masquerena, C.MoonOfTheClosedHeaven, C.LittleKnight, C.Sprind) == phantom,
                    "Pay for Phantom while the Rock and Knight are still available");
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, false);
            var mudora = Card(99937011, CardLocation.Grave, 1);
            f.Link(mudora, 0, true);
            f.Duel.CurrentChainInfo.Last().Targets.Add(lazuli);
            mudora.Location = CardLocation.Removed;
            f.Enemy.Banished.Add(mudora);
            f.AI.OnMove(mudora, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
            f.Pay(lazuli, CardLocation.Deck);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            var offers = new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite), f.Extra(C.Master) };
            if (state == "no Moon" || state == "live") Array.Reverse(offers);
            bool upgrade = state.StartsWith("no ") && state != "no battle";
            var choice = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
            Check(choice == f.Extra(upgrade ? C.Master : C.Rose) && f.Bot.LifePoints == 7000,
                "After Mudora removes the Rock, reassess Seraphinite's Fiendsmith route with " + state);
            if (!upgrade) continue;

            var materials = new[] { quartz, hollow, nep };
            var pool = materials.ToList();
            while (pool.Count > 0)
            {
                pool.Reverse();
                var picked = f.AI.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single();
                Check(pool.Remove(picked), "Recycle an offered Knight after losing the Rock, " + state);
            }
            foreach (var card in materials) f.Pay(card, CardLocation.Deck);
            PhantomBattle(f, phantom, C.Master, 3);
            f.Enemy.MonsterZone[0] = null;
            f.Bot.BattlingMonster = choice;
            Check(!f.AI.OnSelectBattleReplay(), "The recycled Master cannot attack directly this turn");
            f.Duel.Turn += 2;
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            f.Bot.BattlingMonster = choice;
            Check(f.AI.OnSelectBattleReplay(), "Master's attack restriction expires on the next turn");
        }
    }

    private static Fixture AfterMudoraMaster(bool bare)
    {
        // Agido milled two Knights and three other cards before turn two.
        var f = new Fixture();
        f.GoSecond(65957473);
        var mudora = f.Threat(99937011, 1);
        var quartz = f.Add(C.Quartz, CardLocation.Grave);
        var third = f.Add(bare ? C.Hollow : C.Garnet, CardLocation.Grave);
        foreach (int id in new[] { C.Tract, C.HarpiesFeatherDuster, C.CalledByTheGrave })
            f.Add(bare ? C.AshBlossomJoyousSpring : id, CardLocation.Grave);
        var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
        var lazuli = f.Hand(C.Lazuli);
        f.Hand(C.InfiniteImpermanence);
        f.Hand(C.InfiniteImpermanence);
        f.Hand(bare ? C.InfiniteImpermanence : C.EffectVeiler);
        f.Hand(bare ? C.HarpiesFeatherDuster : C.EffectVeiler);
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        f.Link(nep, C.Nepyrim * 16, true);
        var held = f.Hand(C.Dispersion);
        f.End(false);
        f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
        f.End(false);
        f.Link(nep, C.Nepyrim * 16 + 1, true);
        f.Pay(lazuli, CardLocation.MonsterZone);
        f.Bot.MonsterZone[lazuli.Sequence = 1] = lazuli;
        f.AI.OnSummoning();
        f.End(false);
        f.Pay(nep, CardLocation.Grave);
        f.Pay(lazuli, CardLocation.Grave);
        var phantom = SmithBody(f, C.Phantom, 6);
        var menu = Activate(held, C.Dispersion * 16);
        Fixture.Offer(menu, phantom, C.Phantom * 16 + 1);
        menu.CanBattlePhase = true;
        Check(f.Select(menu) == phantom, "Use Phantom before spending the held Dispersion");
        f.Bot.LifePoints -= 1000;
        f.Link(phantom, C.Phantom * 16 + 1, false);
        f.Link(mudora, 0, true);
        f.Duel.CurrentChainInfo.Last().Targets.Add(lazuli);
        f.Enemy.MonsterZone[1] = null;
        mudora.Location = CardLocation.Removed;
        f.Enemy.Banished.Add(mudora);
        f.AI.OnMove(mudora, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Removed);
        f.Pay(lazuli, CardLocation.Deck);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        var offers = new[] { f.Extra(C.Rose), f.Extra(C.Seraphinite), f.Extra(C.Master) };
        Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == f.Extra(C.Master),
            "Choose Master after Mudora shuffles Lazuli");
        var pair = f.AI.OnSelectCard(new[] { third, quartz, nep }, 3, 3, HintMsg.FusionMaterial, false);
        Check(pair.Distinct().Count() == 3 && pair.Contains(third), "Use both milled Knights and Nepyrim");
        foreach (var card in pair) f.Pay(card, CardLocation.Deck);
        SmithBody(f, C.Master, 2);
        f.End(false, 1);
        return f;
    }

    private static void HoldMaster(bool bare)
    {
        var f = AfterMudoraMaster(bare);
        var held = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
        var master = f.Bot.MonsterZone[2];
        var phantom = f.Bot.MonsterZone[6];
        var menu = Activate(held, C.Dispersion * 16);
        menu.CanBattlePhase = true;
        Check(f.Select(menu, C.Sprind, C.LittleKnight, C.MoonOfTheClosedHeaven) == null && !f.AI.HaveSelectedCards(),
            "Preserve Master and Phantom before battle " + (bare ? "without a LIGHT" : "with two Veilers"));
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        battle.AttackableCards.Add(phantom);
        battle.AttackableCards.Add(master);
        master.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
        var wall = f.Enemy.MonsterZone[0];
        var attack = f.AI.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 1 &&
            f.AI.OnSelectCard(new[] { wall }, 1, 1, HintMsg.AttackTarget, true).Single() == wall,
            "Spend Master's restricted attack on Metal Armored Bug");
        f.Enemy.LifePoints -= master.Attack - wall.Attack;
        f.Enemy.MonsterZone[0] = null;
        wall.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(wall);
        f.Bot.BattlingMonster = master;
        Check(!f.AI.OnSelectBattleReplay(), "Master cannot redirect its attack to the opponent");
        f.Bot.BattlingMonster = null;
        master.Attacked = true;
        battle.AttackableCards.Remove(master);
        attack = f.AI.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0,
            "Attack directly with Phantom after clearing the blocker");
        phantom.Attacked = true;
        f.Enemy.LifePoints -= phantom.Attack;
        f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        Check(f.Select(Activate(held, C.Dispersion * 16)) == null &&
            f.Enemy.LifePoints == 6450 && f.Bot.LifePoints == 7000, "Keep Dispersion through Main Phase 2 at 7000 to 6450");
        f.Duel.Turn += 2;
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        Check(f.Select(Activate(held, C.Dispersion * 16)) == held &&
            f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 1,
            "Use the saved search when Droll expires");
    }

    private static void HoldMasterWithVeilers() { HoldMaster(false); }
    private static void HoldMasterWithoutLight() { HoldMaster(true); }

    private static void MasterDispersionFinish()
    {
        foreach (int life in new[] { 3750, 3400, 2900, 3751, 2901 })
        {
            bool bare = life <= 2901;
            var f = AfterMudoraMaster(bare);
            f.Enemy.MonsterZone[0] = null;
            f.Enemy.LifePoints = life;
            var held = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
            var master = f.Bot.MonsterZone[2];
            var phantom = f.Bot.MonsterZone[6];
            var menu = Activate(held, C.Dispersion * 16);
            menu.CanBattlePhase = true;
            var choice = f.Select(menu);
            bool lethal = life <= (bare ? 2900 : 3750);
            Check(lethal ? choice == held : choice == null, "Reassess the open lane after Master at " + life + " LP");
            if (!lethal) continue;
            f.Pay(held, CardLocation.SpellZone);
            f.Bot.SpellZone[held.Sequence = 1] = held;
            f.Link(held, C.Dispersion * 16, true);
            var offers = new[] { f.Extra(C.Zirconia) }.ToList();
            if (!bare) offers.Add(f.Extra(C.Seraphinite));
            Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == offers.Last(),
                "Make the Fusion that can deliver the remaining damage");
            if (life == 3750)
            {
                var knights = new[] { phantom, master };
                var lights = f.Bot.Hand.Where(c => c.Id == C.EffectVeiler).ToList();
                Check(f.AI.OnSelectCard(knights, 1, 1, HintMsg.FusionMaterial, false).Single() == master &&
                    lights.Contains(f.AI.OnSelectCard(lights, 1, 1, HintMsg.FusionMaterial, false).Single()),
                    "Keep Phantom for its 1450 direct attack with split material prompts");
                continue;
            }
            var pool = f.Bot.Hand.Where(c => c.Id == C.EffectVeiler).Concat(new[] { phantom, master }).ToList();
            var pair = f.AI.OnSelectCard(pool, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Contains(master) && (bare ? pair.Contains(phantom) : pair.Count(c => c.Id == C.EffectVeiler) == 1),
                "Spend Master with exactly one compatible partner");
        }
    }

    private static Fixture AfterPhantom(int fusion)
    {
        // Route 02 after Droll. Lycoris dealt 200 on the draw and 200 on
        // the search. Phantom recycled both Gems, leaving no deck Fusion.
        var f = new Fixture();
        f.GoSecond(35199656);
        foreach (int id in new[] { C.AshBlossomJoyousSpring, C.EffectVeiler, C.InfiniteImpermanence,
            C.InfiniteImpermanence, C.Dispersion }) f.Hand(id);
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
        f.End(false);
        var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 5);
        f.Bot.LifePoints = 6600;
        f.Link(phantom, C.Phantom * 16 + 1, true);
        var body = f.Add(fusion, CardLocation.MonsterZone, 2);
        f.AI.OnMove(body, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        f.End(false);
        return f;
    }

    private static void HoldDispersion(DuelPhase phase)
    {
        foreach (int fusion in new[] { C.Rose, C.Zirconia })
        {
            var f = AfterPhantom(fusion);
            var held = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
            if (phase == DuelPhase.Main2)
            {
                f.Enemy.MonsterZone[0] = null;
                f.Bot.MonsterZone[2].Attacked = f.Bot.MonsterZone[5].Attacked = true;
                f.Enemy.LifePoints -= f.Bot.MonsterZone[2].Attack - 1600 + 1450;
                f.Duel.Phase = phase;
                f.AI.OnNewPhase();
            }
            var menu = Activate(held, C.Dispersion * 16);
            menu.CanBattlePhase = phase == DuelPhase.Main1;
            Check(f.Select(menu) == null && !f.AI.HaveSelectedCards(),
                "Keep " + f.Bot.MonsterZone[2].Name + " and Veiler instead of trading down under Droll in " + phase);
            f.Duel.Turn += 2;
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            Check(f.Select(Activate(held, C.Dispersion * 16)) == held &&
                f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 1,
                "Search with the saved Dispersion after the turn reset");
        }
    }

    private static void HoldBeforeBattle() { HoldDispersion(DuelPhase.Main1); }
    private static void HoldAfterBattle() { HoldDispersion(DuelPhase.Main2); }

    private static void LiveDispersion()
    {
        foreach (bool deckFusion in new[] { false, true })
        {
            var f = AfterPhantom(C.Rose);
            var held = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
            var resource = deckFusion ? f.Add(C.Fusion, CardLocation.Grave) : f.Add(C.Armadillo, CardLocation.Removed);
            var menu = Activate(held, C.Dispersion * 16);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == held, "Use Dispersion under Droll with " + resource.Name + " in " + resource.Location);
            if (!deckFusion)
                Check(f.AI.OnSelectOption(new[] { C.Dispersion * 16 + 1, C.Dispersion * 16 + 2 }) == 1,
                    "Droll allows retrieving a face-up banished Gem");
            f.Pay(held, CardLocation.SpellZone);
            f.Bot.SpellZone[held.Sequence = 1] = held;
            f.Link(held, C.Dispersion * 16, true);
            if (!deckFusion)
            {
                Check(f.AI.OnSelectCard(new[] { resource }, 1, 1, HintMsg.AddToHand, false).Single() == resource,
                    "Take the offered banished Armadillo");
                continue;
            }
            var offers = new[] { f.Extra(C.Zirconia), f.Extra(C.Master), f.Extra(C.Seraphinite) };
            Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == offers[2],
                "Add Seraphinite when deck materials preserve the existing board");
            var pool = new[] { f.Bot.MonsterZone[2], f.Bot.MonsterZone[5], Card(C.Quartz, CardLocation.Deck, 0),
                Card(C.Nepyrim, CardLocation.Deck, 0), Card(C.Hollow, CardLocation.Deck, 0) };
            var pair = f.AI.OnSelectCard(pool, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Count == 2 && pair.Contains(pool[3]) && pair.All(c => c.Location == CardLocation.Deck),
                "Use two non-Rock Knights from the deck without losing Lady or Phantom");
        }
    }

    private static void DispersionFinish()
    {
        foreach (string state in new[] { "lethal", "reverse", "2800 ATK" })
        {
            var f = AfterPhantom(C.Rose);
            var held = f.Bot.Hand.Single(c => c.Id == C.Dispersion);
            var veiler = f.Bot.Hand.Single(c => c.Id == C.EffectVeiler);
            var lady = f.Bot.MonsterZone[2];
            var phantom = f.Bot.MonsterZone[5];
            bool wall = state == "2800 ATK";
            if (wall) f.Threat(65957473);
            else
            {
                f.Enemy.MonsterZone[0] = null;
                f.Enemy.LifePoints = 3400;
            }
            var menu = Activate(held, C.Dispersion * 16);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == held, "Spend Dispersion when the battle improves, " + state);
            f.Pay(held, CardLocation.SpellZone);
            f.Bot.SpellZone[held.Sequence = 1] = held;
            f.Link(held, C.Dispersion * 16, true);
            var offers = new[] { f.Extra(C.Seraphinite), f.Extra(C.Zirconia) };
            Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == offers[wall ? 1 : 0],
                "Choose a Fusion that can make the required attack, " + state);
            var knights = state == "reverse" ? new[] { lady, phantom } : new[] { phantom, lady };
            if (wall)
            {
                var pair = f.AI.OnSelectCard(knights, 2, 2, HintMsg.FusionMaterial, false);
                Check(pair.Count == 2 && pair.Contains(phantom) && pair.Contains(lady), "Use Phantom as Zirconia's Rock");
            }
            else
            {
                Check(f.AI.OnSelectCard(knights, 1, 1, HintMsg.FusionMaterial, false).Single() == lady &&
                    f.AI.OnSelectCard(new[] { veiler }, 1, 1, HintMsg.FusionMaterial, false).Single() == veiler,
                    "Keep Phantom for 1450 plus Seraphinite's 2300 direct damage");
            }
        }
    }

    private static void Revive(Fixture f, ClientCard card, int slot, CardPosition position)
    {
        f.Bot.Graveyard.Remove(card);
        card.Location = CardLocation.MonsterZone;
        card.LastLocation = CardLocation.Grave;
        card.Position = (int)position;
        f.Bot.MonsterZone[card.Sequence = slot] = card;
        f.AI.OnMove(card, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        f.Duel.LastSummonPlayer = 0;
        f.Duel.LastSummonedCards.Clear();
        f.Duel.LastSummonedCards.Add(card);
        f.AI.OnSpSummoned();
    }

    private static void SprindThroughDroll()
    {
        // Tract opener after Droll chained to Lurrie. Lacrima has returned
        // Sequence to the Extra Deck for 1200, so that Link competes again.
        foreach (bool reverse in new[] { false, true })
        {
            var f = new Fixture();
            f.GoSecond(reverse ? 65957473 : 35199656);
            f.Bot.LifePoints = reverse ? 8000 : 7600;
            f.Enemy.LifePoints = 6800;
            f.Add(C.Tract, CardLocation.Grave);
            var duster = f.Hand(C.HarpiesFeatherDuster);
            foreach (int id in new[] { C.AshBlossomJoyousSpring, C.EffectVeiler, C.InfiniteImpermanence, C.InfiniteImpermanence })
                f.Hand(id);
            f.Link(Card(C.Lurrie, CardLocation.Grave, 0), 0, false);
            f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
            f.AI.OnChainSolved(2);
            f.End(false, 1);
            var crimson = f.Add(C.LacrimaTheCrimsonTears, CardLocation.MonsterZone, 4);
            var sprind = f.Add(C.Sprind, CardLocation.MonsterZone, 6);
            typeof(ClientCard).GetProperty("LinkMarker").SetValue(sprind, sprind.Data.LinkMarker, null);
            var fuel = f.Add(C.FiendsmithsLacrima, CardLocation.Grave);
            f.Link(sprind, C.Sprind * 16, true);
            var mills = new[] { Card(C.MaxxC, CardLocation.Deck, 0), Card(C.Crystal, CardLocation.Deck, 0) };
            Check(f.AI.OnSelectCard(mills, 1, 1, HintMsg.ToGrave, false).Single() == mills[1],
                "Send Crystal Rose with Sprind under Droll");
            var crystal = f.Add(C.Crystal, CardLocation.Grave);
            f.End(false);
            var revival = Activate(crystal, 0);
            revival.CanBattlePhase = true;
            Check(f.Select(revival) == crystal &&
                f.AI.OnSelectCard(new[] { fuel }, 1, 1, HintMsg.Remove, false).Single() == fuel,
                "Banish Fiendsmith's Lacrima to revive Crystal Rose");
            f.Pay(fuel, CardLocation.Removed);
            f.Link(crystal, 0, true);
            Revive(f, crystal, 3, CardPosition.FaceUpDefence);
            f.End(false);
            var copy = Activate(crystal, 0);
            copy.CanBattlePhase = true;
            Check(f.Select(copy) == crystal, "Use the field effect after the paid revival");
            f.Link(crystal, 0, true);
            var options = new[] { Card(C.Hollow, CardLocation.Deck, 0), Card(C.Nepyrim, CardLocation.Deck, 0) };
            Check(f.AI.OnSelectCard(options, 1, 1, HintMsg.ToGrave, false).Single() == options[1],
                "Copy Nepyrim from the deck");
            var nep = f.Add(C.Nepyrim, CardLocation.Grave);
            f.AI.OnMove(nep, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
            if (reverse) typeof(ClientCard).GetProperty("Alias").SetValue(crystal, C.Nepyrim, null);
            f.End(false);
            Check(f.AI.OnSelectEffectYn(nep, C.Nepyrim * 16 + 2), "Use the milled Nepyrim's revival");
            f.Link(nep, C.Nepyrim * 16 + 2, true);
            Check(f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.ToGrave, false).Single() == duster,
                "Send Duster at resolution and keep the hand traps");
            f.Pay(duster, CardLocation.Grave);
            Check(f.AI.OnSelectPlace(C.Nepyrim, 1, 7u) == 4u, "Use the zone Sprind points to for Nepyrim");
            Revive(f, nep, 2, CardPosition.FaceUpAttack);
            f.End(false);
            var offers = new[] { C.FiendsmithsSequence, C.Masquerena, C.Phantom };
            if (reverse) Array.Reverse(offers);
            Check(f.Select(new MainPhase { CanBattlePhase = true }, offers) == f.Extra(C.Phantom),
                "Use the copied Crystal Rose and Nepyrim before another Sequence, reversed=" + reverse);
            var bodies = reverse ? new[] { nep, crystal } : new[] { crystal, nep };
            var pair = f.AI.OnSelectCard(bodies, 2, 2, HintMsg.LinkMaterial, false);
            Check(pair.Count == 2 && pair.Contains(crystal) && pair.Contains(nep), "Use the two actual Gem instances");
            f.AI.CleanSelectMaterials();
            foreach (var card in pair) f.Pay(card, CardLocation.Grave);
            typeof(ClientCard).GetProperty("Alias").SetValue(crystal, 0, null);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 2);
            var recycle = Activate(phantom, C.Phantom * 16 + 1);
            recycle.CanBattlePhase = true;
            Check(f.Select(recycle) == phantom, "Use Phantom in the linked zone");
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, true);
            var targets = new[] { f.Extra(C.Seraphinite), f.Extra(C.Zirconia) };
            if (reverse) Array.Reverse(targets);
            Check(f.AI.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == f.Extra(C.Zirconia),
                "Crystal Rose is a Rock again in the Graveyard, not a second Knight for Lady");
            var materials = f.AI.OnSelectCard(bodies, 2, 2, HintMsg.FusionMaterial, false);
            Check(materials.Count == 2 && materials.Contains(nep) && materials.Contains(crystal) &&
                f.Bot.MonsterZone[4] == crimson && f.Bot.MonsterZone[6] == sprind && f.Bot.Banished.Single() == fuel,
                "Recycle the Rock and Knight without losing either other attacker or refunding Lacrima");
            foreach (var card in materials) f.Pay(card, CardLocation.Deck);
            PhantomBattle(f, phantom, C.Zirconia, 1);
        }
    }

    private static void CrystalPairGuards()
    {
        foreach (string state in new[] { "1000 LP", "3000 ATK", "missing", "Seraphinite", "failed copy", "live" })
        {
            var f = new Fixture();
            f.GoSecond(state == "3000 ATK" ? 89631139 : state == "Seraphinite" ? 35199656 : 65957473);
            f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
            f.End(false);
            var crystal = f.Add(C.Crystal, CardLocation.MonsterZone, 0);
            var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
            if (state == "1000 LP") f.Bot.LifePoints = 1000;
            if (state == "missing" || state == "Seraphinite") f.Bot.ExtraDeck.Remove(f.Extra(C.Zirconia));
            if (state == "failed copy")
            {
                f.Link(crystal, 0, true);
                f.End(true);
                var lazuli = f.Add(C.Lazuli, CardLocation.MonsterZone, 2);
                Check(f.Select(new MainPhase { CanBattlePhase = true }, C.Phantom) == f.Extra(C.Phantom),
                    "A negated copy still leaves the real Gem pair");
                var pair = f.AI.OnSelectCard(new[] { nep, lazuli }, 2, 2, HintMsg.LinkMaterial, false);
                Check(pair.Contains(nep) && pair.Contains(lazuli), "Only the offered Gems can pay after the copy failed");
                continue;
            }
            typeof(ClientCard).GetProperty("Alias").SetValue(crystal, C.Nepyrim, null);
            bool extend = state == "Seraphinite" || state == "live";
            var selected = f.Select(new MainPhase { CanBattlePhase = true }, C.Phantom);
            Check(extend ? selected == f.Extra(C.Phantom) : selected == null && !f.AI.HaveSelectedCards(),
                "Check the Crystal line without Sprind before committing the pair, " + state);
        }
    }

    private static void QuartzAfterAsh()
    {
        // Route 02 after Ash stopped Nepyrim. Phantom searched Dispersion
        // for Quartz. Brilliant supplied the second Nepyrim and Hollowcore.
        foreach (string state in new[] { "2500 ATK", "unlocked", "Knight first", "Rock first", "together" })
        {
            var f = new Fixture();
            f.GoSecond(state == "2500 ATK" ? 46986414 : 44001993); // Magician of Dark Chaos - Black Chaos
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            f.Add(C.InfiniteImpermanence, CardLocation.Grave);
            f.Hand(C.InfiniteImpermanence);
            f.Hand(C.AshBlossomJoyousSpring);
            f.Add(C.AshBlossomJoyousSpring, CardLocation.Grave);
            var nep = f.Add(C.Nepyrim, CardLocation.Grave);
            var lazuli = f.Add(C.Lazuli, CardLocation.Grave);
            var phantom = f.Add(C.Phantom, CardLocation.MonsterZone, 6);
            var dispersion = f.Add(C.Dispersion, CardLocation.Grave);
            ClientCard quartz;
            if (state == "unlocked")
                quartz = f.Add(C.Quartz, CardLocation.Grave); // Held Brilliant, no Quartz activation.
            else
            {
                quartz = f.Hand(C.Quartz);
                f.Link(quartz, 0, true);
                f.Pay(quartz, CardLocation.Grave);
                f.End(false);
            }
            f.Add(C.Brilliant, CardLocation.SpellZone, 2);
            var hollow = f.Add(C.Hollow, CardLocation.Grave);
            var sera = f.Add(C.Seraphinite, CardLocation.MonsterZone, 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(sera, 0, null);
            typeof(ClientCard).GetProperty("Defense").SetValue(sera, 0, null);
            f.Add(C.Nepyrim, CardLocation.MonsterZone, 2);
            var menu = Activate(phantom, C.Phantom * 16 + 1);
            menu.CanBattlePhase = true;
            Check(f.Select(menu) == phantom, "Use Phantom after Brilliant Fusion, " + state);
            f.Bot.LifePoints -= 1000;
            f.Link(phantom, C.Phantom * 16 + 1, true);
            var offers = new[] { f.Extra(C.Rose), f.Extra(C.Master), f.Extra(C.Seraphinite), f.Extra(C.Zirconia) };
            if (state == "Rock first") Array.Reverse(offers);
            bool keepLady = state == "2500 ATK" || state == "unlocked";
            var choice = f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
            Check(choice == f.Extra(keepLady ? C.Rose : C.Zirconia),
                "Choose the battle Fusion with Seraphinite already on the field, " + state);
            if (keepLady) continue;

            var knights = new[] { hollow, quartz, nep };
            if (state == "together")
            {
                var pair = f.AI.OnSelectCard(new[] { quartz, hollow, lazuli, nep }, 2, 2, HintMsg.FusionMaterial, false);
                Check(pair.Count == 2 && pair.Contains(lazuli) && pair.Contains(nep),
                    "Use Lazuli and the Graveyard Nepyrim, keeping Hollowcore and Quartz");
            }
            else
            {
                bool rockFirst = state == "Rock first";
                if (rockFirst) Array.Reverse(knights);
                var rock = new[] { lazuli };
                var first = f.AI.OnSelectCard(rockFirst ? rock : knights, 1, 1, HintMsg.FusionMaterial, false).Single();
                var second = f.AI.OnSelectCard(rockFirst ? knights : rock, 1, 1, HintMsg.FusionMaterial, false).Single();
                Check(first == (rockFirst ? lazuli : nep) && second == (rockFirst ? nep : lazuli),
                    "Choose the two Link materials from split offers, " + state);
            }
            f.Pay(nep, CardLocation.Deck);
            f.Pay(lazuli, CardLocation.Deck);
            PhantomBattle(f, phantom, C.Zirconia, 3);
            f.Enemy.MonsterZone[0] = null;
            f.Duel.Turn++;
            f.Duel.Player = 1;
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var trunade = Card(2729965, CardLocation.SpellZone, 1);
            f.Enemy.SpellZone[0] = trunade;
            f.Link(trunade, 0, false);
            Check(f.Bot.Graveyard.Contains(quartz) && f.Bot.Graveyard.Contains(dispersion) &&
                f.Bot.Graveyard.Contains(hollow) && f.AI.OnSelectEffectYn(hollow, C.Hollow * 16 + 1),
                "Keep Hollowcore and both other Gem-Knight costs to answer Hey, Space Trunade!");
        }
    }

    private static void LowLifeDispersion(int opponent, int target, string state, bool bounced = false,
        bool shuffled = false, int partnerId = C.Lazuli)
    {
        var f = new Fixture();
        f.GoSecond(opponent);
        f.Bot.LifePoints = 1000;
        var nep = f.Add(C.Nepyrim, CardLocation.MonsterZone, 1);
        var spare = f.Hand(state == "duplicate" ? C.Nepyrim : partnerId);
        bool nativeHand = shuffled || partnerId == C.Garnet;
        var light = f.Hand(state == "extra normal" ? C.Crystal : C.EffectVeiler);
        f.Hand(nativeHand ? C.EffectVeiler : C.AshBlossomJoyousSpring);
        var slot = f.Hand(C.InfiniteImpermanence);
        f.Hand(C.InfiniteImpermanence);
        if (nativeHand)
        {
            f.Enemy.LifePoints = 1000;
            f.Enemy.SpellZone[0] = Card(0, CardLocation.SpellZone, 1);
            f.Enemy.SpellZone[0].Position = (int)CardPosition.FaceDownDefence;
        }
        f.Duel.LastSummonPlayer = 0;
        f.AI.OnSummoning();
        f.Link(nep, C.Nepyrim * 16, true);
        var held = f.Hand(C.Dispersion);
        f.End(false);
        f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
        f.End(false);
        var menu = Activate(nep, C.Nepyrim * 16 + 1);
        Fixture.Offer(menu, held, C.Dispersion * 16);
        menu.CanBattlePhase = true;
        Check(f.Select(menu) == held, "At 1000 LP fuse from hand and field under Droll, " + state);
        f.Pay(held, CardLocation.SpellZone);
        f.Bot.SpellZone[held.Sequence = 1] = held;
        f.Link(held, C.Dispersion * 16, true);
        bool removed = state == "lost material";
        if (bounced)
        {
            // Compulsory returns the monster from the field, so Droll
            // permits the move and both Fusion materials remain in hand.
            var trap = f.Enemy.SpellZone[0] ?? Card(0, CardLocation.SpellZone, 1);
            trap.SetId(94192409);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Enemy.SpellZone[0] = trap;
            f.Link(trap, 0, true);
            f.Duel.CurrentChainInfo.Last().Targets.Add(nep);
            f.Pay(nep, CardLocation.Hand);
            if (shuffled)
            {
                // GameBehavior.OnShuffleHand assigns the new codes to the
                // existing slots. LastLocation stays with the old slot.
                nep.SetId(slot.RawId);
                if (state == "reverse")
                {
                    slot.SetId(spare.RawId);
                    spare.SetId(C.Nepyrim);
                    nep = spare;
                    spare = slot;
                }
                else
                {
                    slot.SetId(C.Nepyrim);
                    nep = slot;
                }
                Check(f.Bot.Hand.Single(c => c.LastLocation == CardLocation.MonsterZone).Id == C.InfiniteImpermanence &&
                    nep.LastLocation != CardLocation.MonsterZone, "The returning slot now holds Impermanence");
            }
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            Check(f.Bot.GetMonsterCount() == 0 && f.Bot.Hand.Contains(nep) && f.Bot.Hand.Contains(spare),
                "Compulsory leaves both offered Gem-Knights in hand");
        }
        else if (removed || state == "lost spell")
        {
            // Raigeki Break can remove a material or the resolving Normal
            // Spell. Only the former changes the legal Fusion choices.
            f.Link(Card(4178474, CardLocation.SpellZone, 1), 0, true);
            f.Pay(removed ? nep : held, CardLocation.Grave);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
        }
        var source = f.Duel.GetCurrentSolvingChainInfo();
        Check(source.IsActivateCode(C.Dispersion) && source.ActivateLocation == CardLocation.SpellZone,
            "Resolve the original Dispersion link from the Spell Zone");
        var offers = new[] { f.Extra(C.Seraphinite) }.ToList();
        if (!removed)
        {
            offers.Add(f.Extra(C.Rose));
            if (spare.Id == C.Lazuli) offers.Add(f.Extra(C.Zirconia));
        }
        if (state == "reverse") offers.Reverse();
        Check(f.AI.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == f.Extra(target),
            "Choose " + f.Extra(target).Name + " against " + f.Enemy.MonsterZone[0].Name + ", " + state);
        if (state == "extra normal" || state == "small" || state == "too high") return;
        var options = bounced || state == "duplicate" ? new[] { spare, nep } :
            new[] { removed ? light : target == C.Rose ? spare : nep };
        if (bounced && state == "reverse") Array.Reverse(options);
        var first = f.AI.OnSelectCard(options, 1, 1, HintMsg.FusionMaterial, false).Single();
        var partner = removed ? light : nep;
        var other = first == spare ? partner : spare;
        var second = f.AI.OnSelectCard(new[] { other }, 1, 1, HintMsg.FusionMaterial, false).Single();
        Check(first != second && new[] { first, second }.Contains(partner) && new[] { first, second }.Contains(spare) &&
            f.Bot.LifePoints == 1000 && !f.AI.HaveSelectedCards(),
            "Use the two remaining offered instances with no LP payment or stale selection");
        if (!bounced && partnerId != C.Garnet) return;
        f.Pay(first, CardLocation.Grave);
        f.Pay(second, CardLocation.Grave);
        var fusion = f.Add(target, CardLocation.MonsterZone, 1);
        f.AI.OnMove(fusion, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        f.Pay(held, CardLocation.Grave);
        f.End(false, 1);
        if (!bounced)
        {
            // Nepyrim left the field, so the GY revival is not offered.
            Check(nep.LastLocation == CardLocation.MonsterZone && spare.LastLocation == CardLocation.Hand &&
                f.Bot.Hand.Count(c => c.Id == C.EffectVeiler) == 2, "Fuse the field Fairy with the held Garnet");
            f.Duel.Phase = DuelPhase.BattleStep;
            f.AI.OnNewPhase();
            var step = f.Duel.BattlePhase;
            step.CanMainPhaseTwo = true;
            step.AttackableCards.Add(fusion);
            var blocker = f.Enemy.MonsterZone[0];
            Check(f.AI.OnSelectBattleCmd(step).Action == BattlePhaseAction.BattleAction.Attack &&
                f.AI.OnSelectCard(new[] { blocker }, 1, 1, HintMsg.AttackTarget, true).Single() == blocker &&
                fusion.Attack - blocker.Attack == 200, "Lady clears 2500 ATK without a revival");
            return;
        }
        if (shuffled)
        {
            Check(Read<ChainInfo>(f, "_returnedNepyrim") == null, "Discard the return record at chain end");
            var trap = f.Enemy.SpellZone[0];
            f.Enemy.SpellZone[0] = null;
            trap.Location = CardLocation.Grave;
            f.Enemy.Graveyard.Add(trap);
            Fixture.RefreshStats(nep);
            Fixture.RefreshStats(spare);
        }
        Check(nep.LastLocation == CardLocation.Hand && f.AI.OnSelectEffectYn(nep, C.Nepyrim * 16 + 2),
            "The returned Nepyrim can revive after Dispersion sends it from hand");
        f.Link(nep, C.Nepyrim * 16 + 2, true);
        var sent = f.AI.OnSelectCard(f.Bot.Hand.ToList(), 1, 1, HintMsg.ToGrave, false).Single();
        Check(shuffled ? sent.Id == C.EffectVeiler && f.Bot.Hand.Contains(sent) : sent == light,
            "Send the offered Veiler for Nepyrim at resolution");
        f.Pay(sent, CardLocation.Grave);
        Revive(f, nep, 2, CardPosition.FaceUpAttack);
        f.End(false);
        Check(f.Bot.MonsterZone[1] == fusion && f.Bot.MonsterZone[2] == nep &&
            f.Bot.Graveyard.Contains(spare) && f.Bot.LifePoints == 1000,
            "Keep both attackers, the other material in the Graveyard and all remaining LP");
        if (!shuffled) return;
        if (target == C.Zirconia)
            Check(ZirconiaIdle(f, state == "reverse").Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Enter battle with Zirconia and the revived Nepyrim after the hand shuffle");
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        battle.AttackableCards.Add(nep);
        battle.AttackableCards.Add(fusion);
        fusion.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
        var wall = f.Enemy.MonsterZone[0];
        var attack = f.AI.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 1 && fusion.Attack > wall.Attack &&
            f.AI.OnSelectCard(new[] { wall }, 1, 1, HintMsg.AttackTarget, true).Single() == wall,
            "Clear the blocker with the Fusion after Compulsory");
        f.Enemy.LifePoints -= fusion.Attack - wall.Attack;
        f.Enemy.MonsterZone[0] = null;
        wall.Location = CardLocation.Grave;
        f.Enemy.Graveyard.Add(wall);
        battle.AttackableCards.Remove(fusion);
        fusion.Attacked = true;
        attack = f.AI.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0 && nep.Attack >= f.Enemy.LifePoints,
            "Finish with the revived Nepyrim using its current hand identity");
    }

    private static MainPhaseAction ZirconiaIdle(Fixture f, bool reverse)
    {
        // Zirconia is a non-Effect Fusion. It can pay for I:P or Phantom,
        // but the pair does not qualify for Moon or S:P.
        var offers = new[] { C.Masquerena, C.Phantom };
        if (reverse) Array.Reverse(offers);
        while (true)
        {
            var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = f.Duel.Phase == DuelPhase.Main1 };
            foreach (int id in offers)
            {
                var link = f.Extra(id);
                link.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(link);
            }
            foreach (var trap in f.Bot.Hand.Where(c => c.Id == C.InfiniteImpermanence))
            {
                trap.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = menu.SpellSetableCards.Count;
                menu.SpellSetableCards.Add(trap);
            }
            var action = f.AI.OnSelectIdleCmd(menu);
            if (action.Action != MainPhaseAction.MainAction.SetSpell) return action;
            var set = menu.SpellSetableCards[action.Index];
            f.Pay(set, CardLocation.SpellZone);
            f.Bot.SpellZone[set.Sequence = f.Bot.GetSpellCount()] = set;
            set.Position = (int)CardPosition.FaceDownDefence;
        }
    }

    private static void ZirconiaAfterRevival()
    {
        foreach (string state in new[] { "search", "1001", "999", "1650", "1651", "Main2" })
        {
            var f = new Fixture();
            f.GoSecond(65957473);
            f.Bot.LifePoints = state == "999" ? 999 : state == "1001" ? 1001 : 1000;
            f.Enemy.LifePoints = state == "1650" ? 1650 : state == "1651" || state == "Main2" ? 1651 : 8000;
            f.Duel.LastSummonPlayer = 0;
            f.AI.OnSummoning();
            f.Hand(C.InfiniteImpermanence);
            f.Hand(C.InfiniteImpermanence);
            f.Hand(C.EffectVeiler);
            var cost = f.Hand(C.EffectVeiler);
            if (state != "search")
            {
                f.Link(Card(94145021, CardLocation.Hand, 1), 94145021 * 16, true);
                f.End(false);
            }
            f.Add(C.Dispersion, CardLocation.Grave);
            f.Add(C.Lazuli, CardLocation.Grave);
            var zirconia = f.Add(C.Zirconia, CardLocation.MonsterZone, 1);
            var nep = f.Add(C.Nepyrim, CardLocation.Grave);
            nep.LastLocation = CardLocation.Hand;
            f.Link(nep, C.Nepyrim * 16 + 2, true);
            f.Pay(cost, CardLocation.Grave);
            Revive(f, nep, 2, CardPosition.FaceUpAttack);
            f.End(false);
            if (state == "Main2")
            {
                f.Enemy.LifePoints -= zirconia.Attack - f.Enemy.MonsterZone[0].Attack + nep.Attack;
                f.Enemy.MonsterZone[0] = null;
                zirconia.Attacked = nep.Attacked = true;
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
            }
            var action = ZirconiaIdle(f, state == "1651" || state == "1001");
            if (state == "search" || state == "1001")
            {
                Check(action.Action == MainPhaseAction.MainAction.SpSummon &&
                    f.Duel.MainPhase.SpecialSummonableCards[action.Index].Id == C.Phantom,
                    "Keep the live Phantom route with " + state);
                var pair = f.AI.OnSelectCard(new[] { nep, zirconia }, 2, 2, HintMsg.LinkMaterial, false);
                f.AI.CleanSelectMaterials();
                foreach (var card in pair) f.Pay(card, CardLocation.Grave);
                var phantom = SmithBody(f, C.Phantom, 6);
                Check(state == "search" ? f.AI.OnSelectEffectYn(phantom, C.Phantom * 16) :
                    f.Select(Activate(phantom, C.Phantom * 16 + 1)) == phantom,
                    "Phantom still has a useful effect with " + state);
                continue;
            }
            Check(action.Action == (state == "Main2" ? MainPhaseAction.MainAction.ToEndPhase :
                MainPhaseAction.MainAction.ToBattlePhase) && f.Bot.MonsterZone[1] == zirconia && f.Bot.MonsterZone[2] == nep,
                "Keep both bodies when Phantom cannot search or pay, " + state);
        }
    }

    private static void ShuffledNepyrimLady()
    {
        LowLifeDispersion(46986414, C.Seraphinite, "extra normal", true, true);
        LowLifeDispersion(69247929, C.Seraphinite, "small", true, true);
        foreach (string state in new[] { "live", "reverse", "duplicate" })
            LowLifeDispersion(46986414, C.Rose, state, true, true);
    }

    private static void ShuffledNepyrimZirconia()
    {
        foreach (string state in new[] { "live", "reverse" })
            LowLifeDispersion(65957473, C.Zirconia, state, true, true);
    }

    private static void GarnetDispersion(bool bounced)
    {
        // Garnet is a Pyro. Nepyrim supplies the Fairy for Lady, but
        // neither monster supplies the Rock needed for Zirconia.
        LowLifeDispersion(69247929, C.Seraphinite, "small", bounced, bounced, C.Garnet);
        LowLifeDispersion(65957473, C.Seraphinite, "too high", bounced, bounced, C.Garnet);
        LowLifeDispersion(32626733, C.Seraphinite, "too high", bounced, bounced, C.Garnet);
        LowLifeDispersion(46986414, C.Rose, "live", bounced, bounced, C.Garnet);
        LowLifeDispersion(70781052, C.Rose, "reverse", bounced, bounced, C.Garnet);
    }

    private static void GarnetWithFieldNepyrim() { GarnetDispersion(false); }
    private static void GarnetAfterCompulsory() { GarnetDispersion(true); }

    private static void ReturnedNepyrimLady()
    {
        foreach (string state in new[] { "live", "reverse", "duplicate" })
            LowLifeDispersion(46986414, C.Rose, state, true);
    }

    private static void ReturnedNepyrimZirconia()
    {
        foreach (string state in new[] { "live", "reverse" })
            LowLifeDispersion(65957473, C.Zirconia, state, true);
    }

    private static void LowLifeLady()
    {
        foreach (string state in new[] { "live", "reverse", "duplicate", "lost spell" })
            LowLifeDispersion(46986414, C.Rose, state);
    }

    private static void LowLifeZirconia()
    {
        foreach (string state in new[] { "live", "reverse", "lost spell" })
            LowLifeDispersion(65957473, C.Zirconia, state);
    }

    private static void LowLifeSeraphinite()
    {
        LowLifeDispersion(69247929, C.Seraphinite, "small");
        LowLifeDispersion(46986414, C.Seraphinite, "extra normal");
        LowLifeDispersion(65957473, C.Seraphinite, "lost material");
        LowLifeDispersion(46986414, C.Seraphinite, "extra normal", true);
        LowLifeDispersion(69247929, C.Seraphinite, "small", true);
    }

    public static void Main(string[] args)
    {
        Config.Load(new string[0]);
        NamedCardsManager.Init(args[0]);
        EmergencySet();
        int failures = 0;
        foreach (var test in new Action[]
        {
            LazuliAfterSearch, TwoNepyrim, PreservePhantomPair, DrollBattleNormal, DrollBattlePair,
            ArmadilloThroughDroll, ZirconiaNormal, ZirconiaLink, ZirconiaFusion, MasterAfterRemoval, MasterWithSeraphinite,
            StrandedPhantom, TestCrystal,
            HoldBeforeBattle, HoldAfterBattle, LiveDispersion, DispersionFinish,
            HoldMasterWithVeilers, HoldMasterWithoutLight, MasterDispersionFinish,
            SprindThroughDroll, CrystalPairGuards, QuartzAfterAsh,
            LowLifeLady, LowLifeZirconia, LowLifeSeraphinite, DrollAfterDrawEffect, DrawEffectReset,
            ReturnedNepyrimLady, ReturnedNepyrimZirconia, ShuffledNepyrimLady, ShuffledNepyrimZirconia, ZirconiaAfterRevival,
            GarnetWithFieldNepyrim, GarnetAfterCompulsory,
            ArmadilloBeforePhantom, PhantomCost, DrollLock, PaidHollow, DispersionMode, BrilliantFirst, HollowNegate,
            SprindBounce, LittleKnight, RoseStart, QuartzResolution, PhantomResolution,
            TractWithLurrie, EngraverWithLurrie, DrawnCrimsonTract, PairedCrimsonTract, PairedCrimsonEngraver,
            HeldLurrieCrimson, DrawnHeldTract, PairedCrimsonLurrie, TractNormal, TractKeepAsh, TractKeepCalled,
            LittleKnightMirror, QuartzRevival, ZoneAnnouncements, SeraphiniteNormal,
            LittleKnightReplay, LittleKnightGuards, LittleKnightAfterAccusation,
            FiendsmithGuards, CrystalSpace, BattleBeforeCaesar, FiendsmithAfterAccusation, SequenceGuards, SequenceFinish,
            ProtectSequence, ProtectSequenceGuards, ShadowWithoutLight,
            Disconnect, GarnetLink, GarnetSearch, BrilliantSearch,
            DrawnEngravers, MasterDiamond, AshProtection, DarkHoleResponse, RaigekiResponse,
            MinorSearchResponse, SpentBrilliant, HollowPayment, HoldAfterHollow, ColdTract, ColdTractDiscard, ColdTractSearch,
            TractRedrawHollow, TractRedrawImperm, ShadowStandby, ShadowDuster, ShadowFollow, ShadowPlain, ShadowGarnet, ShadowFairies, ShadowRevive, ShadowDusterFairies, ShadowReviveQuartz,
            ShadowReviveArmadillo, ShadowReviveNepyrim, ShadowNormalNepyrim, ShadowLazuliRedraw, ShadowCrimsonRedraw, ShadowLazuliNormal,
            ShadowEngraverRedraw, NepyrimAfterImperm, ArmadilloAfterImperm, SpentMaxxAfterImperm, MoonAfterSolemn, Main2ImpermColumns,
            SmithAfterImperm, MoonPartners, TwinNepyrim, ShadowAfterAsh, ShadowNormalAfterAsh, CrimsonAfterIllusion, CrimsonRedrawAfterIllusion,
            CrimsonAfterSolemn,
            QuartzAfterIllusion, ShadowSpareAfterAsh, ShadowDispersionAfterAsh, NepyrimAfterIllusion, SeraphiniteAfterIllusion, DispersionAfterIllusion,
            ShadowIdleLethal, ShadowQuickLethal, ShadowLive, ShadowQuickLive, ShadowMainSlot,
            ShadowFull, ShadowLancea, ShadowIronWall, ShadowNecrovalley, ForestShadow, ForestTract, ForestCrystal, ForestReload, ShadowEscape, ShadowDestroy
        })
        {
            try { test(); }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + test.Method.Name + " " + ex);
                failures++;
            }
        }
        if (failures != 0) throw new Exception("Failed groups: " + failures);
    }
}
