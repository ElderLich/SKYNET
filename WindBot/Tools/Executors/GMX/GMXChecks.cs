// Offline GameAI callbacks for the Standard AI_GMX list. Run with check_executor_scenarios.py --deck GMX.
using System;
using System.IO;
using System.Linq;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using WindBot.Game.AI.Decks;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;
using C = WindBot.Game.AI.Decks.GMXExecutor.CardId;
using L = YGOSharp.OCGWrapper.Enums.CardLocation;
using Cmd = WindBot.Game.MainPhaseAction.MainAction;

internal static class GMXChecks
{
    private static int failures;
    private static int checks;

    private static void Check(bool success, string message)
    {
        checks++;
        if (!success) failures++;
        Console.WriteLine((success ? "OK " : "FAIL ") + message);
    }

    private sealed class Fixture
    {
        internal readonly Duel Duel = new Duel { IsNewRule = true, IsNewRule2020 = true };
        internal readonly GameAI AI;
        internal ClientField Bot { get { return Duel.Fields[0]; } }
        private readonly Deck deck = Deck.Load("AI_GMX");

        internal Fixture(int turn = 1, int player = 0)
        {
            if (deck == null || deck.Cards.Count != 40 || deck.ExtraCards.Count != 15)
                throw new InvalidDataException("Expected stock AI_GMX and the Standard database.");
            Bot.Init(deck.Cards.Count, 0, 0);
            Bot.SetInitialDeck(deck.Cards);
            Duel.Fields[1].Init(40, 0, 1);
            Bot.LifePoints = Duel.Fields[1].LifePoints = 8000;
            foreach (var card in deck.ExtraCards)
                AddCard(Card(card.Id, L.Extra), L.Extra, Bot.ExtraDeck.Count);
            AI = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "GMX", Dialog = "default" }), Duel);
            AI.Executor = new GMXExecutor(AI, Duel) { Deck = "AI_GMX" };
            Turn(turn, player);
        }

        internal void Turn(int turn, int player)
        {
            Duel.Turn = turn;
            Duel.Player = player;
            Duel.Phase = DuelPhase.Main1;
            AI.OnNewTurn();
            AI.OnNewPhase();
        }

        // ClientCard.SetId loads identity only. Apply the observed runtime stats separately.
        internal ClientCard Card(int id, L zone = L.Deck, int controller = 0)
        {
            var card = new ClientCard(id, zone, 0, 0) { Controller = controller };
            // Deck selection offers may contain only an ID.
            if (zone != L.Deck) Observe(card);
            return card;
        }

        internal void Observe(ClientCard card, int race = 0, bool disabled = false, int? attack = null)
        {
            var data = card.Data;
            if (data == null) throw new InvalidDataException("Missing card " + card.RawId);
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer))
            {
                writer.Write((int)(Query.Type | Query.Level | Query.Attribute | Query.Race |
                    Query.Attack | Query.Defence | Query.Link | (disabled ? Query.Status : 0)));
                writer.Write(data.Type);
                writer.Write(data.IsExtraCard() && !data.HasType(CardType.Fusion) ? 0 : data.Level);
                writer.Write(data.Attribute);
                writer.Write(race == 0 ? data.Race : race);
                writer.Write(attack ?? data.Attack);
                writer.Write(data.Defense);
                if (disabled) writer.Write(1); // STATUS_DISABLED
                writer.Write(data.HasType(CardType.Link) ? data.Level : 0);
                writer.Write(data.LinkMarker);
                buffer.Position = 0;
                card.Update(new BinaryReader(buffer), Duel);
            }
        }

        internal void ChangeRace(ClientCard squad)
        {
            Observe(squad, (int)CardRace.Dinosaur);
        }

        internal void Disable(ClientCard card)
        {
            Observe(card, disabled: true);
        }

        private void AddCard(ClientCard card, L zone, int slot)
        {
            int position = (int)(zone == L.Hand || zone == L.Extra || zone == L.Deck
                ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack);
            Duel.AddCard(zone, card, card.Controller, slot, position, card.RawId);
        }

        internal ClientCard Extra(int id)
        {
            return Bot.ExtraDeck.First(c => c.IsCode(id));
        }

        internal ClientCard Add(int id, L zone = L.MonsterZone, int slot = 0)
        {
            var card = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(id));
            if (card != null)
                Duel.RemoveCard(L.Extra, card, 0, card.Sequence);
            else
            {
                var copy = deck.Cards.First(c => c.Id == id);
                deck.Cards.Remove(copy);
                Bot.SetInitialDeck(deck.Cards);
                Bot.Deck.RemoveAt(Bot.Deck.Count - 1);
                card = Card(id, zone);
            }
            AddCard(card, zone, slot);
            return card;
        }

        internal ClientCard Enemy(int slot, int id = 89631139, L zone = L.MonsterZone)
        {
            var card = Card(id, zone, 1); // Face-up Blue-Eyes White Dragon by default
            AddCard(card, zone, slot);
            return card;
        }

        internal void Move(ClientCard card, L to, int slot = 0)
        {
            var from = card.Location;
            int player = card.Controller;
            Duel.RemoveCard(from, card, player, card.Sequence);
            card.LastLocation = from;
            if (from == L.MonsterZone) Observe(card);
            if (to == L.Deck)
            {
                deck.Cards.Add(card.Data);
                Bot.SetInitialDeck(deck.Cards);
                card.SetId(0);
            }
            AddCard(card, to, slot);
            AI.OnMove(card, player, (int)from, player, (int)to);
        }

        internal int Desc(ClientCard card, int offset)
        {
            return AI.Executor.Util.GetStringId(card.Id, offset);
        }

        internal bool Activate(ClientCard card, int offset = 0)
        {
            if (Duel.Player == 1)
                return AI.OnSelectChain(new[] { card }, new[] { Desc(card, offset) }, new[] { false }) == 0;
            var menu = Duel.MainPhase = new MainPhase { CanEndPhase = true };
            menu.ActivableIndexes.Add(0);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(Desc(card, offset));
            return AI.OnSelectIdleCmd(menu).Action == Cmd.Activate;
        }

        internal void Link(ClientCard card, int offset = 0)
        {
            Duel.LastChainLocation = card.Location;
            AI.OnChaining(card, card.Controller);
            Duel.ChainTargetOnly.Clear();
            Duel.CurrentChain.Add(card);
            Duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, Desc(card, offset)));
            Duel.LastChainPlayer = card.Controller;
        }

        // Mirror the MSG_BECOME_TARGET packet that follows an activation.
        internal void Target(params ClientCard[] cards)
        {
            Duel.LastChainTargets.Clear();
            foreach (var card in cards)
            {
                Duel.LastChainTargets.Add(card);
                Duel.ChainTargets.Add(card);
                Duel.ChainTargetOnly.Add(card);
                Duel.CurrentChainInfo.Last().Targets.Add(card);
            }
        }

        internal void Resolve(ClientCard card, int offset = 0)
        {
            Link(card, offset);
            Duel.SolvingChainIndex = Duel.CurrentChain.Count;
        }

        internal void End()
        {
            AI.OnChainSolved(Duel.SolvingChainIndex);
            AI.OnChainEnd();
            Duel.CurrentChain.Clear();
            Duel.CurrentChainInfo.Clear();
            Duel.ChainTargets.Clear();
            Duel.LastChainTargets.Clear();
            Duel.ChainTargetOnly.Clear();
            Duel.NegatedChainIndexList.Clear();
            Duel.SolvingChainIndex = 0;
            Duel.LastChainPlayer = -1;
            Duel.LastChainLocation = 0;
        }

        internal void Ash(ClientCard card, int offset = 0, Action pay = null)
        {
            Link(card, offset);
            if (pay != null) pay();
            var ash = Card(C.AshBlossomJoyousSpring, L.Hand, 1);
            Link(ash);
            ash.LastLocation = L.Hand;
            AddCard(ash, L.Grave, 0);
            AI.OnMove(ash, 1, (int)L.Hand, 1, (int)L.Grave);
            Duel.SolvingChainIndex = 2;
            Duel.NegatedChainIndexList.Add(1);
            AI.OnChainSolved(2);
            Duel.SolvingChainIndex = 1;
            End();
        }

        internal void Droll(bool negated = false)
        {
            var bird = Enemy(0, 94145021, L.Hand);
            Link(bird);
            Move(bird, L.Grave);
            if (negated)
            {
                var called = Add(C.CalledByTheGrave, L.SpellZone);
                Link(called);
                Target(bird);
                Duel.SolvingChainIndex = 2;
                Move(bird, L.Removed);
                Duel.NegatedChainIndexList.Add(1);
                AI.OnChainSolved(2);
                Move(called, L.Grave);
            }
            Duel.SolvingChainIndex = 1;
            End();
        }

        internal ClientCard Pick(int hint, params ClientCard[] offered)
        {
            return AI.OnSelectCard(offered, 1, 1, hint, false).Single();
        }

        internal void Search(int expected, params int[] offered)
        {
            var cards = offered.Select(id => Card(id)).ToArray();
            var chosen = Pick(HintMsg.AddToHand, cards);
            Check(chosen == cards.Single(c => c.Id == expected), Duel.GetCurrentSolvingChainCard().Name +
                " searches " + NamedCard.Get(expected).Name + " (picked " + chosen.Name + ")");
            End();
        }

        internal void Normal(ClientCard card, int slot = 0)
        {
            Move(card, L.MonsterZone, slot);
            Duel.LastSummonPlayer = 0;
            Duel.SummoningCards.Add(card);
            AI.OnSummoning();
            Duel.LastSummonedCards.Add(card);
            Duel.SummoningCards.Clear();
        }
    }

    private static void Stock()
    {
        var deck = Deck.Load("AI_GMX");
        Check(!deck.Cards.Concat(deck.ExtraCards).Any(c => c.Name.StartsWith("Jurrac ") ||
            c.Id == 38179121 || c.Id == 98022050 || c.Id == 18940556),
            "Stock GMX excludes Jurrac, Double Evolution Pill, Archosaur and Tyranno");
        var f = new Fixture();
        var daneen = f.Add(C.Daneen, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SummonableCards.Add(daneen);
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.ToEndPhase && !f.AI.HaveSelectedCards(),
            "Keep a lone Daneen for Report instead of wasting the Normal Summon");
    }

    private static void SelandeOpening(bool reverse)
    {
        var f = new Fixture();
        var spare1 = f.Add(C.Daneen, L.Hand);
        var spare2 = f.Add(C.Daneen, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        f.Add(C.AshBlossomJoyousSpring, L.Hand);
        f.Add(C.InfiniteImpermanence, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (var candidate in reverse ? new[] { selande, spare2, spare1 } : new[] { spare1, spare2, selande })
        {
            candidate.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(candidate);
        }
        var normal = f.AI.OnSelectIdleCmd(menu);
        Check(normal.Action == Cmd.Summon && menu.SummonableCards[normal.Index] == selande, "Normal Selande ahead of spare Daneens");
        f.Normal(selande);
        Check(f.AI.OnSelectEffectYn(selande, f.Desc(selande, 0)), "Use the Normal Summon trigger");
        f.Resolve(selande);
        var returned = f.Card(C.Daneen);
        Check(f.Pick(HintMsg.SpSummon, f.Card(C.Squad), f.Card(C.Chairman), returned) == returned, "Recruit the remaining Daneen");
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.End();
        f.Resolve(daneen);
        f.Search(C.Squad, C.Partner, C.Chairman, C.Squad, C.Selande);

        var squad = f.Add(C.Squad, L.Hand);
        Check(f.Activate(squad), "Special Summon Squad after the search");
        f.Resolve(squad);
        f.Move(squad, L.MonsterZone, 2);
        f.End();
        Check(f.Activate(squad, 1) && f.Pick(HintMsg.Target, selande, squad) == squad, "Change Squad itself to Dinosaur");
        f.Resolve(squad, 1);
        f.Add(C.Misc, L.Grave);
        f.ChangeRace(squad);
        f.End();
        Check(f.Activate(daneen, 1), "Use Daneen to fuse after Squad changes race");
        f.Resolve(daneen, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Velox), f.Extra(C.Evolved)) == f.Extra(C.Evolved),
            "Prioritize Evolved Daneen to search Applied");
        // procedure.lua issues one forward pick at a time. A changed Squad needs a Daneen as its partner.
        var candidates = new[] { spare1, spare2, daneen, squad };
        var first = f.Pick(HintMsg.FusionMaterial, reverse ? candidates.Reverse().ToArray() : candidates);
        var next = candidates.Where(c => c != first && (first != squad || c.IsCode(C.Daneen))).ToArray();
        var second = f.Pick(HintMsg.FusionMaterial, next);
        Check(first == daneen && second == squad || first == squad && second == daneen,
            "Spend the field Daneen and changed Squad, keeping both hand copies (" + first.Location + ", " + second.Location + ")");
        f.Move(daneen, L.Grave);
        f.Move(squad, L.Grave);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 1);
        f.End();
        f.Resolve(evolved);
        f.Search(C.Applied, C.Report, C.Partner, C.Applied);
    }

    private static void Backrow()
    {
        var f = new Fixture();
        var selande = f.Add(C.Selande);
        f.Resolve(selande, 1);
        f.Search(C.Applied, C.Report, C.Applied);
        f.Add(C.Applied, L.Hand);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 1);
        f.Resolve(evolved);
        f.Search(C.Report, C.Applied, C.Partner, C.Report);

        f = new Fixture();
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Ash(applied);
        f.Move(applied, L.Grave);
        selande = f.Add(C.Selande);
        f.Resolve(selande, 1);
        f.Search(C.Report, C.Applied, C.Report);
        f.Turn(2, 1);
        f.Turn(3, 0);
        f.Resolve(selande, 1);
        f.Search(C.Applied, C.Report, C.Applied);
    }

    private static void AppliedOpening()
    {
        var f = new Fixture();
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        Check(f.AI.OnSelectYesNo(f.Desc(applied, 1)), "Accept the excavated Fusion");
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), f.Extra(C.Allos)) == f.Extra(C.Allos), "Open with ALLOS");
        var misc = f.Card(C.Misc);
        var selande = f.Card(C.Selande);
        var chairman = f.Card(C.Chairman);
        var first = f.Pick(HintMsg.FusionMaterial, chairman, selande, misc);
        var second = first == misc ? f.Pick(HintMsg.FusionMaterial, chairman, selande) : f.Pick(HintMsg.FusionMaterial, misc);
        Check(first == misc && second == selande || first == selande && second == misc, "Excavated Selande + Misc for route 04");
        Check(f.AI.OnSelectPlace(C.Allos, 1, Zones.MainMonsterZones) == Zones.z2, "Put ALLOS in reach of either Sheep arrow");
        f.Add(C.Allos, L.MonsterZone, 2);
        f.Add(C.Selande, L.Grave);
        misc = f.Add(C.Misc, L.Grave);
        f.End();
        f.Move(applied, L.Grave);
        Check(f.Activate(misc, 1) && f.AI.OnAnnounceNumber(new[] { 1 }) == 0, "Use Misc from grave for the level 1 starter");
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.End();
        f.Resolve(daneen);
        f.Search(C.Selande, C.Squad, C.Partner, C.Selande);

        f = new Fixture();
        applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        f.End();
        f.Move(applied, L.Grave);
        f.Add(C.Allos, L.MonsterZone, 2);
        f.Add(C.Selande, L.MonsterZone, 1);
        var evolved = f.Add(C.Evolved);
        f.Resolve(evolved);
        f.Search(C.Partner, C.Applied, C.Report, C.Partner);
    }

    private static void Raptor()
    {
        var f = new Fixture();
        var raptor = f.Add(C.Raptor, L.Hand);
        var spare = f.Add(C.Daneen, L.Hand);
        f.Normal(raptor);
        // CL2 can be newer than the resolving search.
        f.Link(raptor);
        f.Resolve(f.Card(23434538, L.Grave, 1)); // Maxx "C"
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        var misc = f.Card(C.Misc);
        Check(f.Pick(HintMsg.OperateCard, f.Card(C.Daneen), misc) == misc, "Raptor searches Misc");
        Check(f.AI.OnSelectOption(new[] { 1191, 1190 }) == 1, "Raptor selects add to hand even with reversed options");
        f.End();
        f.Add(C.Misc, L.Removed);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.Resolve(daneen);
        f.Search(C.Partner, C.Squad, C.Chairman, C.Partner, C.Selande);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(daneen, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Comprex), f.Extra(C.Evolved)) == f.Extra(C.Evolved),
            "Fuse Raptor and Daneen into Evolved");
        var first = f.Pick(HintMsg.FusionMaterial, spare, raptor, daneen);
        var second = first == raptor ? f.Pick(HintMsg.FusionMaterial, spare, daneen)
            : f.Pick(HintMsg.FusionMaterial, first == spare ? daneen : spare, raptor);
        Check(first == daneen && second == raptor || first == raptor && second == daneen,
            "Spend both field Dinosaurs before the spare hand copy");
        f.Move(raptor, L.Grave);
        f.Move(daneen, L.Grave);
        f.End();
        var evolved = f.Add(C.Evolved);
        f.Resolve(evolved);
        f.Search(C.Applied, C.Report, C.Applied);
        var applied = f.Add(C.Applied, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (var card in new[] { applied, partner })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, 0));
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        Check(play.Action == Cmd.Activate && menu.ActivableCards[play.Index] == partner, "Use Partner before Applied on the Raptor line");
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        f.End();
        f.Resolve(partner, 1);
        Check(f.Pick(HintMsg.SpSummon, spare, raptor, f.Bot.Banished.Single(), daneen) == daneen,
            "Revive the grave Daneen, saving Raptor for Sheep and the hand Daneen for Report");
        f.End();
        f.Move(daneen, L.MonsterZone, 2);
        var sheep = f.Extra(C.Sheep);
        menu.SpecialSummonableCards.Add(sheep);
        menu.ActivableCards.RemoveAt(1);
        menu.ActivableDescs.RemoveAt(1);
        menu.ActivableIndexes.RemoveAt(1);
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.SpSummon, "Make Sheep before Applied on the Raptor line");
        var pair = f.AI.OnSelectCard(new[] { partner, daneen, evolved }, 2, 2, HintMsg.LinkMaterial, false);
        Check(pair.Contains(daneen) && pair.Contains(evolved), "Keep Partner on field for Princess");
    }

    private static void Recovery()
    {
        var f = new Fixture();
        var selande = f.Add(C.Selande, L.Hand);
        var misc = f.Add(C.Misc, L.Hand);
        f.Normal(selande);
        f.Ash(selande);
        Check(f.Activate(misc), "Start Misc at the idle prompt after Ash has resolved against Selande");
        f.Link(misc);
        f.Move(misc, L.Grave);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        Check(f.Activate(misc, 1), "Accept the grave effect");
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.Resolve(daneen);
        f.Search(C.Squad, C.Selande, C.Squad, C.Partner);

        f = new Fixture();
        selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande);
        f.Ash(selande);
        var partner = f.Add(C.Partner, L.MonsterZone, 1);
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Resolve(partner, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Add(C.Selande, L.Hand), raptor) == raptor,
            "Recover via Partner into Oviraptor when Selande is stopped");
    }

    private static void InterruptedMisc()
    {
        var f = new Fixture();
        var misc = f.Add(C.Misc, L.Grave);
        var selande = f.Add(C.Selande, L.Hand);
        Check(f.Activate(misc, 1) && f.AI.OnAnnounceNumber(new[] { 1 }) == 0, "Announce level 1 before paying for Misc");
        f.Ash(misc, 1, () => f.Move(misc, L.Removed));
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SummonableCards.Add(selande);
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.Summon && f.Bot.Banished.Single() == misc &&
            !f.Bot.HasInGraveyard(C.Misc) && !f.AI.HaveSelectedCards(), "After Ash, keep Misc banished and use the free Normal Summon");
        f.Normal(selande);
        f.Resolve(selande);
        var daneen = f.Card(C.Daneen);
        Check(f.Pick(HintMsg.SpSummon, f.Card(C.Squad), daneen) == daneen, "A negated Misc did not put Daneen on field");
        f.End();

        f = new Fixture();
        selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande);
        f.Ash(selande);
        var dig = f.Add(C.Dig, L.Hand);
        Check(f.Activate(dig), "A stopped Normal Summon can recover through Fossil Dig");
        f.Move(dig, L.SpellZone);
        f.Resolve(dig);
        f.Search(C.Misc, C.Raptor, C.Daneen, C.Misc);
        f.Move(dig, L.Grave);
        f.Turn(2, 1);
        f.Turn(3, 0);
        f.Move(selande, L.Grave);
        f.Resolve(f.Add(C.Dig, L.SpellZone, 1));
        f.Search(C.Raptor, C.Misc, C.Raptor);
    }

    private static void SpentMisc()
    {
        var f = new Fixture();
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Normal(raptor);
        var misc = f.Add(C.Misc, L.Grave);
        var dig = f.Add(C.Dig, L.Hand);
        Check(f.Activate(misc, 1), "Start the grave effect after using the Normal Summon");
        // Native order: the link snapshots the grave, then banishing pays for it before Ash.
        f.Ash(misc, 1, () => f.Move(misc, L.Removed));
        Check(!f.Activate(dig) && !f.AI.HaveSelectedCards() && f.Bot.Banished.Single() == misc,
            "Do not search another Misc for the already-spent grave effect");
        f.Turn(2, 1);
        f.Turn(3, 0);
        Check(f.Activate(dig), "A new turn restores the Misc route through Dig");
    }

    private static void AppliedGuards()
    {
        // The second own turn of the Applied opening after Report, VELOX and Evolved.
        var f = new Fixture(3);
        f.Add(C.Selande);
        f.Add(C.Dolkka, L.MonsterZone, 1);
        f.Add(C.Allos, L.MonsterZone, 2);
        f.Add(C.Velox, L.MonsterZone, 3);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 4);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 6);
        var applied = f.Add(C.Applied, L.Hand);
        Check(!f.Activate(applied) && !f.AI.HaveSelectedCards(),
            "Skip Applied when all five Main Monster Zones and our Extra Monster Zone are full");
        f.Move(evolved, L.Grave);
        Check(f.Activate(applied), "Reconsider Applied when a Main Monster Zone opens");
        f.Add(C.Evolved, L.MonsterZone, 4);
        f.Move(wolf, L.Grave);
        Check(f.Activate(applied), "MR5 still permits an Extra Monster Zone with five occupied Main Monster Zones");

        f = new Fixture();
        applied = f.Add(C.Applied, L.Hand);
        var princess = f.Add(C.Princess, L.MonsterZone, 5);
        Check(!f.Activate(applied), "Princess prevents all three GMX Fusions under the FIRE restriction");
        f.Move(princess, L.Grave);
        Check(f.Activate(applied), "Reconsider Applied after Princess leaves the field");

        f = new Fixture();
        applied = f.Add(C.Applied, L.Hand);
        foreach (var fusion in f.Bot.ExtraDeck.Where(c => c.IsCode(C.Allos, C.Velox, C.Comprex)).ToList())
            f.Move(fusion, L.Removed);
        Check(!f.Activate(applied), "Evolved alone is outside Applied's GMX Fusion pool");
        foreach (var card in f.Bot.ExtraDeck.ToList()) f.Move(card, L.Removed);
        Check(!f.Activate(applied), "No futile excavation with an empty Extra Deck");
    }

    private static void Placement()
    {
        var f = new Fixture();
        f.Add(C.Sheep, L.MonsterZone, 5);
        f.Add(C.Allos, L.MonsterZone, 2);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        Check(f.AI.OnSelectPlace(C.Partner, 1, Zones.z0 | Zones.z1 | Zones.z4) == Zones.z0,
            "Place Partner at the other Sheep arrow beside ALLOS");
        f.End();
        f = new Fixture();
        f.Add(C.Wolf, L.MonsterZone, 5);
        f.Add(C.Allos, L.MonsterZone, 2);
        f.Add(C.Evolved, L.MonsterZone, 0);
        Check(f.AI.OnSelectPlace(C.Dolkka, 1, Zones.z1 | Zones.z4) == Zones.z4,
            "Dolkka leaves the only Wolf arrow for I:P");
        Check(f.AI.OnSelectPlace(C.Dolkka, 1, Zones.z1) == Zones.z1, "Accept the only offered zone");
    }

    private static void Allos(int secondId, L zone)
    {
        var f = new Fixture();
        var allos = f.Add(C.Allos);
        f.Add(C.Wolf, L.MonsterZone, 5);
        f.Add(C.Misc, L.MonsterZone, 2);
        var evolved = f.Add(C.Evolved, L.Grave);
        var other = f.Add(secondId, zone);
        var expected = secondId == C.Daneen ? evolved : other;
        Check(f.Activate(allos, 1) && f.Pick(HintMsg.SpSummon, evolved, other) == expected,
            "ALLOS revives " + expected.Name + " with " + other.Name + " in " + zone);
    }

    private static void Report(int deckId)
    {
        var f = new Fixture(2, 1);
        f.Enemy(0);
        var report = f.Add(C.Report, L.SpellZone);
        var allos = f.Add(C.Allos);
        var dino = f.Add(C.Raptor, L.Hand);
        var squad = f.Add(C.Squad, L.Hand);
        var fromDeck = f.Card(deckId);
        report.Position = (int)CardPosition.FaceDownDefence;
        Check(f.Activate(report), "Use set Report against a monster with " + fromDeck.Name + " in deck");
        report.Position = (int)CardPosition.FaceUpAttack;
        f.Resolve(report);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Velox)) == f.Extra(C.Velox),
            "Report chooses VELOX for opponent-turn interaction");
        var first = f.Pick(HintMsg.FusionMaterial, squad, allos, fromDeck, dino);
        var second = first == dino ? f.Pick(HintMsg.FusionMaterial, squad, allos, fromDeck)
            : f.Pick(HintMsg.FusionMaterial, allos, dino);
        Check(first == fromDeck && second == dino || first == dino && second == fromDeck,
            "Report spends " + fromDeck.Name + " from Deck and a spare Dinosaur, keeping ALLOS and the hand Squad");
    }

    private static void Velox()
    {
        var f = new Fixture(2, 1);
        var target = f.Enemy(0);
        var velox = f.Add(C.Velox);
        f.Bot.LifePoints = 2000;
        Check(!f.Activate(velox, 1) && !f.AI.HaveSelectedCards(), "Decline risky VELOX excavation at low LP");
        f.Bot.LifePoints = 8000;
        Check(f.Activate(velox, 1) && f.Pick(HintMsg.Destroy, target) == target, "Use VELOX against a live target");
        f.Resolve(velox, 1);
        Check(f.AI.OnSelectOption(new[] { 1190, 1152 }) == 1, "Special Summon the VELOX hit with space for triggers");
        f.End();
        f.Turn(3, 0);
        f.Turn(4, 1);
        f.Add(C.Evolved, L.MonsterZone, 1);
        f.Add(C.Selande, L.MonsterZone, 2);
        f.Add(C.Dolkka, L.MonsterZone, 3);
        f.Resolve(velox, 1);
        Check(f.AI.OnSelectOption(new[] { 1152, 1190 }) == 1, "Preserve the last free zone with VELOX");
    }

    private static void Comprex()
    {
        var f = new Fixture(2);
        f.Enemy(0);
        f.Enemy(1);
        var daneen = f.Add(C.Daneen);
        var raptor = f.Add(C.Raptor, L.Hand);
        var squad = f.Add(C.Squad, L.Hand);
        var allos = f.Add(C.Allos, L.MonsterZone, 1);
        f.Add(C.Applied, L.Hand);
        f.Resolve(daneen, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Evolved), f.Extra(C.Allos), f.Extra(C.Velox), f.Extra(C.Comprex))
            == f.Extra(C.Comprex), "Prepare COMPREX before a live excavation into two enemy monsters");

        var remaining = new[] { allos, squad, daneen, raptor }.ToList();
        for (int i = 0; i < 3; i++)
            remaining.Remove(f.Pick(HintMsg.FusionMaterial, remaining.ToArray()));
        Check(remaining.Single() == allos, "Use three separate materials and keep ALLOS");
        Check(f.AI.OnSelectCard(remaining, 0, 1, HintMsg.FusionMaterial, true).Count == 0,
            "Finish COMPREX instead of spending the protected fourth body");
        f.End();
        Check(!f.AI.HaveSelectedCards() && f.AI.Executor.OnSelectCard(remaining, 1, 1, HintMsg.FusionMaterial, false) == null,
            "Retire material choices at chain end");

        f = new Fixture(2);
        f.Enemy(0);
        f.Enemy(1);
        var comprex = f.Add(C.Comprex);
        Check(f.AI.OnSelectEffectYn(comprex, f.Desc(comprex, 1)), "Accept a one-sided COMPREX wipe");
        f = new Fixture(2);
        f.Enemy(0);
        f.Enemy(1);
        comprex = f.Add(C.Comprex);
        f.Add(C.Dolkka, L.MonsterZone, 1).RawOverlays.Add(C.Misc);
        Check(!f.AI.OnSelectEffectYn(comprex, f.Desc(comprex, 1)), "Protect a live Dolkka negate from COMPREX");

        f = new Fixture(2);
        f.Enemy(0);
        comprex = f.Add(C.Comprex);
        f.Add(C.Dolkka, L.MonsterZone, 1);
        f.Add(C.Wolf, L.MonsterZone, 5);
        Check(!f.AI.OnSelectEffectYn(comprex, f.Desc(comprex, 1)), "Decline a COMPREX wipe that loses Dolkka and Wolf");
    }

    private static void ComprexSetup()
    {
        var f = new Fixture(2);
        f.Enemy(0);
        f.Enemy(1);
        var raptor = f.Add(C.Raptor, L.Hand);
        var daneen = f.Add(C.Daneen, L.Hand);
        var squad = f.Add(C.Squad, L.Hand);
        var applied = f.Add(C.Applied, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (var card in new[] { raptor, squad, daneen })
        {
            card.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
        }
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(applied);
        menu.ActivableDescs.Add(f.Desc(applied, 0));
        var play = f.AI.OnSelectIdleCmd(menu);
        Check(play.Action == Cmd.Summon && menu.SummonableCards[play.Index] == daneen,
            "Normal Summon Daneen before Raptor or Applied to prepare a COMPREX wipe");
        f = new Fixture(2);
        f.Enemy(0);
        f.Enemy(1);
        f.Add(C.Comprex);
        applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        Check(!f.AI.OnSelectYesNo(f.Desc(applied, 1)), "Avoid summoning into an imminent COMPREX wipe");
        f.End();
        f = new Fixture(2);
        f.Add(C.Comprex);
        applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        Check(f.AI.OnSelectYesNo(f.Desc(applied, 1)), "Keep the optional Fusion without an opposing board to clear");
    }

    private static void SelandeDisable()
    {
        // aux.NegateAnyFilter excludes both Normal Monsters. The Lua still allows
        // activation because COMPREX would become the only eligible choice.
        var f = new Fixture(2);
        var selande = f.Add(C.Selande);
        f.Add(C.Comprex, L.MonsterZone, 1);
        f.Enemy(0, 69247929); // Gene-Warped Warwolf
        f.Enemy(1, 11091375); // Luster Dragon
        var applied = f.Add(C.Applied, L.Hand);
        Check(!f.Activate(selande, 2) && !f.AI.HaveSelectedCards(), "Decline Selande when only our COMPREX could be negated");
        var menu = f.Duel.MainPhase;
        menu.ActivableIndexes.Add(1);
        menu.ActivableCards.Add(applied);
        menu.ActivableDescs.Add(f.Desc(applied, 0));
        var play = f.AI.OnSelectIdleCmd(menu);
        Check(play.Action == Cmd.Activate && menu.ActivableCards[play.Index] == applied,
            "Go directly to Applied against two Normal Monsters");

        foreach (var zone in new[] { L.MonsterZone, L.SpellZone })
        {
            f = new Fixture(2);
            selande = f.Add(C.Selande);
            var boss = f.Add(C.Comprex, L.MonsterZone, 1);
            var enemy = f.Enemy(0, zone == L.MonsterZone ? C.Raptor : 57103969, zone); // Fire Formation - Tenki
            Check(f.Activate(selande, 2), "Use Selande against face-up " + enemy.Name);
            f.Resolve(selande, 2);
            f.Move(selande, L.Deck);
            Check(f.Pick(HintMsg.Disable, boss, enemy) == enemy,
                "After shuffling Selande back, disable " + enemy.Name + " and preserve COMPREX");
        }
    }

    private static void FollowUpBattle()
    {
        // Leave the largest attacker for one unknown defender. The other three
        // supply 1500 + 1900 + 400 if that defender is cleared.
        foreach (int lp in new[] { 3500, 3801 })
        {
            var f = new Fixture(4);
            f.Add(C.Comprex);
            f.Add(C.Selande, L.MonsterZone, 1);
            f.ChangeRace(f.Add(C.Squad, L.MonsterZone, 2));
            var daneen = f.Add(C.Daneen, L.MonsterZone, 3);
            f.Duel.AddCard(L.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
            f.Duel.Fields[1].LifePoints = lp;
            var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
            menu.ActivableIndexes.Add(0);
            menu.ActivableCards.Add(daneen);
            menu.ActivableDescs.Add(f.Desc(daneen, 1));
            var play = f.AI.OnSelectIdleCmd(menu);
            Check(play.Action == (lp == 3500 ? Cmd.ToBattlePhase : Cmd.Activate),
                "Compare preserving three attackers with Daneen Fusion at opposing LP " + lp + " (chose " + play.Action + ")");
        }

        var followUp = new Fixture(4);
        followUp.Bot.LifePoints = 4000;
        followUp.Add(C.Comprex);
        followUp.Add(C.Evolved, L.MonsterZone, 1);
        followUp.Add(C.Selande, L.MonsterZone, 2);
        followUp.Duel.AddCard(L.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        Check(!followUp.Activate(followUp.Add(C.Applied, L.Hand)), "Hold a risky excavation at 4000 LP into one unknown defender");

        var sweep = new Fixture(2);
        sweep.Add(C.Comprex);
        sweep.Enemy(0);
        sweep.Enemy(1);
        Check(sweep.Activate(sweep.Add(C.Applied, L.Hand)), "Excavate at 8000 LP for a live two-monster sweep");
    }

    private static void SparseExcavation()
    {
        foreach (int remaining in new[] { 2, 3 })
        {
            var f = new Fixture(4);
            f.Bot.LifePoints = 4550; // Eleven affordable flips in a 24-card Deck.
            f.Add(C.Wolf, L.MonsterZone, 5);
            f.Add(C.Evolved);
            var applied = f.Add(C.Applied, L.Hand);
            f.Add(C.Raptor, L.Hand);
            foreach (int id in new[] { C.Daneen, C.Daneen, C.Misc, C.Misc, C.Raptor, C.Selande, C.Chairman,
                C.Squad, C.Partner, C.Report, C.Dig, C.AshBlossomJoyousSpring, C.InfiniteImpermanence })
                f.Add(id, L.Grave);
            f.Add(remaining == 2 ? C.Daneen : C.CalledByTheGrave, L.Grave);
            int dinosaurs = f.Bot.GetCardCountInDeck(new[] { C.Daneen, C.Raptor, C.Misc });
            Check(f.Bot.Deck.Count == 24 && dinosaurs == remaining && f.Activate(applied) == (remaining == 3),
                "Applied at 4550 LP with " + remaining + " Dinosaurs in 24 cards should " +
                (remaining == 2 ? "wait" : "activate"));
        }
    }

    private static void ComprexProtection()
    {
        var f = new Fixture(2);
        f.Enemy(0);
        f.Enemy(1);
        var daneen = f.Add(C.Daneen);
        var raptor = f.Add(C.Raptor, L.Hand);
        var ordinary = f.Add(C.Squad, L.MonsterZone, 1);
        var changed = f.Add(C.Squad, L.MonsterZone, 2);
        f.ChangeRace(changed);
        f.Add(C.Applied, L.Hand);
        f.Resolve(daneen, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Comprex), f.Extra(C.Evolved)) == f.Extra(C.Comprex),
            "Plan COMPREX with a changed Squad");
        var remaining = new[] { ordinary, changed, daneen, raptor }.ToList();
        for (int i = 0; i < 3; i++)
            remaining.Remove(f.Pick(HintMsg.FusionMaterial, remaining.ToArray()));
        Check(remaining.Single() == ordinary, "Count a changed Squad as GMX and the third Dinosaur for COMPREX protection");
    }

    private const int SkullGuardian = 10774240;

    private static void PrincessAfterKnight()
    {
        // Turn two of interruption 08. Dolkka detached Misc before I:P linked
        // with Wolf. Guardian and Lo trigger before our two optional effects.
        var f = new Fixture(2, 1);
        var dolkka = f.Add(C.Dolkka);
        dolkka.RawOverlays.Add(C.Raptor);
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 5);
        var princess = f.Add(C.Princess, L.Grave);
        var guardian = f.Enemy(0, SkullGuardian);
        var lo = f.Enemy(0, 25801745, L.Grave);
        f.Link(guardian);
        f.Link(lo);
        Check(f.AI.OnSelectChain(new[] { princess, knight }, new[] { f.Desc(princess, 1), f.Desc(knight, 0) },
            new[] { false, false }) == 1, "Use S:P before Princess on the Guardian and Lo chain");
        Check(f.Pick(HintMsg.Remove, lo, dolkka, guardian) == guardian, "S:P banishes Guardian before Lo returns");
        f.Link(knight);
        f.Target(guardian);
        Check(!f.Activate(princess, 1), "Keep the last Dolkka negate when S:P already covers Guardian");

        f = new Fixture(2, 1);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 5);
        knight = f.Add(C.LittleKnight, L.MonsterZone, 1);
        princess = f.Add(C.Princess, L.Grave);
        guardian = f.Enemy(0, SkullGuardian);
        f.Add(C.Selande, L.Grave);
        f.Link(knight);
        f.Target(guardian);
        Check(!f.Activate(princess, 1), "Hold Princess even with spare Wolf if the only enemy is covered");
        f.Link(wolf);
        Check(!f.Activate(princess, 1), "Wolf's later trigger does not erase the earlier S:P target");
    }

    private static void PrincessTargets(bool reverse)
    {
        var f = new Fixture(2, 1);
        var dolkka = f.Add(C.Dolkka);
        dolkka.RawOverlays.Add(C.Raptor);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 5);
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 1);
        var princess = f.Add(C.Princess, L.Grave);
        var covered = f.Enemy(0, SkullGuardian);
        var free = f.Enemy(1, SkullGuardian);
        f.Link(knight);
        f.Target(covered);
        string order = reverse ? "reversed offers" : "original offers";
        Check(f.Activate(princess, 1), "Use Princess against a second Guardian with " + order);
        // c2772337.sptg2 chooses our FIRE then their monster at activation.
        var ally = f.Pick(HintMsg.Destroy, reverse ? new[] { wolf, dolkka } : new[] { dolkka, wolf });
        var foe = f.Pick(HintMsg.Destroy, reverse ? new[] { free, covered } : new[] { covered, free });
        Check(ally == wolf, "Princess preserves the loaded Dolkka with " + order);
        Check(foe == free, "Princess selects only the uncovered Guardian copy with " + order);
    }

    private static void PrincessGuards()
    {
        var f = new Fixture(2, 1);
        var princess = f.Add(C.Princess, L.Grave);
        var dolkka = f.Add(C.Dolkka);
        dolkka.RawOverlays.Add(C.Raptor);
        f.Enemy(0, SkullGuardian);
        Check(!f.Activate(princess, 1), "Save a loaded Dolkka as the only FIRE even against a fresh Guardian");
        dolkka.RawOverlays.Clear();
        Check(f.Activate(princess, 1), "Spend an empty Dolkka to interrupt a fresh Guardian");

        f = new Fixture(2, 1);
        princess = f.Add(C.Princess, L.Grave);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 5);
        var ascalon = f.Enemy(0, 48891960);
        f.Link(f.Enemy(0, 12496261, L.Grave), 1); // Luin equips itself to Ascalon.
        f.Target(ascalon);
        Check(f.Activate(princess, 1), "An opponent's equip target is still available to Princess");
        f.Pick(HintMsg.Destroy, wolf);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        Check(!f.AI.HaveSelectedCards() &&
            f.AI.Executor.OnSelectCard(new[] { ascalon }, 1, 1, HintMsg.Destroy, false) == null,
            "An unfinished Princess prompt cannot claim a later destruction selection");

        f = new Fixture(2, 1);
        princess = f.Add(C.Princess, L.Grave);
        f.Enemy(0, SkullGuardian);
        f.Add(C.Wolf, L.MonsterZone, 5);
        var ip = f.Add(C.Masquerena);
        Check(!f.Activate(princess, 1), "Keep I:P into S:P available before the Princess FIRE lock");
        f.Move(ip, L.Grave);
        f.Add(C.Report, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        f.Add(C.Raptor, L.Hand);
        Check(!f.Activate(princess, 1), "Keep set Report into VELOX available before the Princess FIRE lock");
    }

    // Case 10. Droll resolves after Daneen found Squad and before Squad mills.
    private static Fixture DrollBoard(bool negated = false, bool paid = false, int mill = C.Misc)
    {
        var f = new Fixture();
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande);
        if (paid)
        {
            f.Ash(selande);
            var first = f.Add(C.Misc, L.Grave);
            f.Link(first, 1);
            f.Move(first, L.Removed);
            f.Duel.SolvingChainIndex = 1;
            f.End();
        }
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.Resolve(daneen);
        var squad = f.Add(C.Squad, L.Hand);
        f.End();
        f.Droll(negated);
        f.Move(squad, L.MonsterZone, 2);
        f.Resolve(squad, 1);
        f.ChangeRace(squad);
        f.Add(mill, L.Grave);
        f.End();
        return f;
    }

    private static int DrollFusion(Fixture f, bool offerVelox = true)
    {
        f.Resolve(f.Bot.MonsterZone[1], 1);
        var evolved = f.Extra(C.Evolved);
        var allos = f.Extra(C.Allos);
        var offered = offerVelox ? new[] { evolved, allos, f.Extra(C.Velox) } : new[] { evolved, allos };
        return f.Pick(HintMsg.SpSummon, offered).Id;
    }

    private static void DrollControls()
    {
        Check(DrollFusion(DrollBoard(negated: true)) == C.Evolved, "Called by negates Droll and restores the Evolved search");
        var f = DrollBoard();
        f.Add(C.Applied, L.Hand);
        Check(DrollFusion(f) == C.Evolved, "Droll with drawn Applied still makes Evolved for Sheep");
        f = DrollBoard();
        f.Turn(2, 1);
        f.Turn(3, 0);
        f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        Check(DrollFusion(f) == C.Evolved, "Droll expires before the next own Main Phase 2");
        Check(DrollFusion(DrollBoard(mill: C.Raptor)) == C.Allos, "Use ALLOS to revive Daneen if Squad missed Misc");
        Check(DrollFusion(DrollBoard(paid: true)) == C.Allos, "A second milled Misc cannot repay the spent banish under Droll");
        Check(DrollFusion(DrollBoard(), false) == C.Allos, "Use offered ALLOS if VELOX is missing under Droll");
        f = DrollBoard();
        f.Add(C.Daneen, L.Hand);
        f.Add(C.Daneen, L.Hand);
        Check(DrollFusion(f) == C.Allos, "Do not count a Misc recruit with no Daneen in deck");
        f = DrollBoard();
        f.Bot.LifePoints = 2000;
        Check(DrollFusion(f) == C.Allos, "Avoid relying on VELOX at 2000 LP under Droll");
    }

    private static void DrollRecovery()
    {
        var f = DrollBoard();
        var selande = f.Bot.MonsterZone[0];
        var daneen = f.Bot.MonsterZone[1];
        var squad = f.Bot.MonsterZone[2];
        Check(DrollFusion(f) == C.Velox, "Resolved Droll without Applied makes VELOX with a live Misc");
        var materials = new[] { selande, squad, daneen };
        var first = f.Pick(HintMsg.FusionMaterial, materials);
        var second = f.Pick(HintMsg.FusionMaterial, materials.Where(c => c != first).ToArray());
        Check(first != selande && second != selande, "Keep Selande for I:P by fusing changed Squad and Daneen");
        f.Move(daneen, L.Grave);
        f.Move(squad, L.Grave);
        var velox = f.Add(C.Velox, L.MonsterZone, 2);
        f.End();
        var misc = f.Bot.Graveyard.Single(c => c.IsCode(C.Misc));
        Check(f.Activate(misc, 1), "Use the milled Misc to supply the second I:P material");
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var recruit = f.Add(C.Daneen, L.MonsterZone, 1);
        f.End();
        CheckDrollLink(f, recruit, selande, velox);

        f.Move(selande, L.Grave);
        f.Move(recruit, L.Grave);
        var ip = f.Add(C.Masquerena, L.MonsterZone, 5);
        f.Turn(2, 1);
        var guardian = f.Enemy(0, SkullGuardian);
        Check(f.AI.OnSelectChain(new[] { ip, velox }, new[] { f.Desc(ip, 0), f.Desc(velox, 1) },
            new[] { false, false }) == 1, "Use VELOX before I:P would consume the only other body");
        Check(f.Pick(HintMsg.Destroy, guardian) == guardian, "Use the VELOX interruption after Droll expires");
        f.Resolve(velox, 1);
        var spare = f.Add(C.Squad, L.MonsterZone, 1);
        f.Move(guardian, L.Grave);
        f.End();
        f.Enemy(0, SkullGuardian);
        f.Resolve(ip);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Sheep), f.Extra(C.LittleKnight)) == f.Extra(C.LittleKnight),
            "Use the excavated body with I:P to make S:P");
        f.End();
        var pair = f.AI.OnSelectCard(new[] { velox, spare, ip }, 2, 2, HintMsg.LinkMaterial, false);
        Check(pair.Contains(ip) && pair.Contains(spare), "Preserve VELOX when a spare material is offered to I:P");

        f = DrollBoard(mill: C.Raptor);
        selande = f.Bot.MonsterZone[0];
        daneen = f.Bot.MonsterZone[1];
        f.Move(daneen, L.Grave);
        f.Move(f.Bot.MonsterZone[2], L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        var raptor = f.Bot.Graveyard.Single(c => c.IsCode(C.Raptor));
        Check(f.Activate(allos, 1) && f.Pick(HintMsg.SpSummon, raptor, daneen) == daneen,
            "ALLOS revives Daneen under Droll when Squad missed Misc");
        f.Resolve(allos, 1);
        f.Move(daneen, L.MonsterZone, 1);
        f.End();
        CheckDrollLink(f, daneen, selande, allos);

        f = DrollBoard();
        f.Move(f.Extra(C.LittleKnight), L.Grave);
        f.Move(f.Bot.MonsterZone[1], L.Grave);
        f.Move(f.Bot.MonsterZone[2], L.Grave);
        f.Add(C.Velox, L.MonsterZone, 2);
        misc = f.Bot.Graveyard.Single(c => c.IsCode(C.Misc));
        Check(!f.Activate(misc, 1), "Keep Misc under Droll when I:P has no S:P payoff");
    }

    private static void CheckDrollLink(Fixture f, ClientCard daneen, ClientCard selande, ClientCard fusion)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.SpSummon, "Make I:P alongside " + fusion.Name);
        var pair = f.AI.OnSelectCard(new[] { fusion, daneen, selande }, 2, 2, HintMsg.LinkMaterial, false);
        Check(pair.Contains(daneen) && pair.Contains(selande), "I:P keeps " + fusion.Name + " for the opponent's turn");
    }

    private enum VeloxState { Ready, Absent, Spent, Disabled, LowLife }

    // Case 11. Lo triggers before Wolf, while Guardian is already face up.
    // Princess can split the two threats with an available VELOX.
    private static void PrincessWithVelox(VeloxState state)
    {
        var f = new Fixture(2, 1);
        var princess = f.Add(C.Princess, L.Grave);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 5);
        var dolkka = f.Add(C.Dolkka);
        f.Add(C.Selande, L.Grave);
        if (state == VeloxState.Absent)
        {
            dolkka.RawOverlays.Add(C.Misc);
            f.Disable(dolkka);
        }
        else
        {
            var velox = f.Add(C.Velox, L.MonsterZone, 1);
            if (state == VeloxState.Disabled) f.Disable(velox);
            if (state == VeloxState.LowLife) f.Bot.LifePoints = 2000;
            if (state == VeloxState.Spent)
            {
                var previous = f.Enemy(0);
                f.Resolve(velox, 1);
                f.Target(previous);
                f.Move(previous, L.Grave);
                f.End();
            }
        }
        var guardian = f.Enemy(0, SkullGuardian);
        var lo = f.Enemy(1, 25801745);
        f.Link(lo);
        f.Link(wolf);
        bool activate = f.Activate(princess, 1);
        var ally = f.Pick(HintMsg.Destroy, wolf, dolkka);
        bool split = state == VeloxState.Ready;
        var foe = f.Pick(HintMsg.Destroy, split ? new[] { guardian, lo } : new[] { lo, guardian });
        if (split || state == VeloxState.Absent)
            Check(ally == dolkka, "Princess spends " + (split ? "empty" : "disabled") + " Dolkka before Wolf");
        Check(activate && foe == (split ? lo : guardian),
            "Princess targets " + (split ? "Lo" : "Guardian") + " with VELOX " + state);
    }

    // Oviraptor route after Partner has used its hand effect and Applied
    // supplies FIRE material for Princess's on-field revival.
    private static int PrincessRevival(Fixture f, bool spare = true, int hit = C.Selande)
    {
        if (spare) f.Add(C.Misc, L.Hand);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone);
        f.End();
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        f.Add(hit, L.Grave);
        f.Add(hit == C.Selande ? C.Daneen : C.Misc, L.Grave);
        f.Add(C.Allos, L.MonsterZone, 2);
        f.Move(applied, L.Grave);
        f.End();
        f.Move(partner, L.Grave);
        f.Add(C.Evolved);
        f.Add(C.Raptor, L.MonsterZone, 3);
        var princess = f.Add(C.Princess, L.MonsterZone, 5);
        f.Resolve(princess);
        var fire = f.Bot.Graveyard.Where(c => c.IsMonster() && c.HasAttribute(CardAttribute.Fire))
            .OrderByDescending(c => c == partner).ToArray();
        var picked = f.Pick(HintMsg.SpSummon, fire);
        f.End();
        return picked.Id;
    }

    private static void PrincessReport()
    {
        var f = new Fixture();
        Check(PrincessRevival(f) == C.Selande, "Revive the excavated Selande to find Report with a spare hand Dinosaur");
        var selande = f.Bot.Graveyard.Single(c => c.IsCode(C.Selande));
        var partner = f.Bot.Graveyard.Single(c => c.IsCode(C.Partner));
        f.Move(selande, L.MonsterZone, 4);
        Check(f.AI.OnSelectEffectYn(selande, f.Desc(selande, 1)), "Use the Selande trigger after Princess revives it");
        f.Resolve(selande, 1);
        f.Search(C.Report, C.Applied, C.Report);
        f.Add(C.Report, L.Hand);
        f.Move(selande, L.Grave);
        f.Move(f.Bot.MonsterZone[5], L.Grave);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 5);
        f.Add(C.Misc, L.MonsterZone, 1);
        f.Resolve(wolf);
        Check(f.Pick(HintMsg.AddToHand, selande, partner) == partner, "Wolf can still recover Partner after Report");

        Check(PrincessRevival(new Fixture(), hit: C.Chairman) == C.Partner,
            "The Chairman and Misc excavation still revives Partner");
        Check(PrincessRevival(new Fixture(), spare: false) == C.Partner, "Hold the Partner line without a Dinosaur for Report");
        f = new Fixture();
        f.Add(C.Report, L.Hand);
        Check(PrincessRevival(f) == C.Partner, "Do not duplicate a drawn Report");
        f = new Fixture();
        f.Droll();
        Check(PrincessRevival(f) == C.Partner, "Droll prevents a Report search from Princess's revival");
        f = new Fixture();
        f.Ash(f.Add(C.Selande), 1);
        f.Move(f.Bot.MonsterZone[0], L.Grave);
        Check(PrincessRevival(f) == C.Partner, "Ash against Selande's search spends it for all copies");
        f = new Fixture();
        selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande);
        f.Resolve(selande);
        f.End();
        f.Move(selande, L.Grave);
        Check(PrincessRevival(f) == C.Selande, "The Normal Summon effect leaves Selande's search available");
        f = new Fixture();
        for (int i = 0; i < 3; i++) f.Add(C.Report, L.Grave);
        Check(PrincessRevival(f) == C.Partner, "No extra Report search with all copies in the Graveyard");
        f = new Fixture();
        f.Bot.LifePoints = 2000;
        Check(PrincessRevival(f) == C.Partner, "At 2000 LP Report cannot support the planned VELOX interruption");
    }

    private static void ChairmanRecovery()
    {
        // Case 12. VELOX excavates Chairman. The two Evolved triggers use
        // the same description, but only the Graveyard copy will return.
        var f = new Fixture(4, 1);
        var field = f.Add(C.Evolved);
        var pending = f.Add(C.Evolved, L.Grave);
        var report = f.Add(C.Report, L.Grave);
        var misc = f.Add(C.Misc, L.Grave);
        var squad = f.Add(C.Squad, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var velox = f.Add(C.Velox, L.MonsterZone, 1);
        f.Resolve(velox, 1);
        var chairman = f.Add(C.Chairman, L.MonsterZone, 2);
        f.End();
        f.Link(field, 1);
        f.Link(pending, 1);
        Check(f.Activate(chairman, 1), "Chairman can return two spent bodies without breaking Evolved's revival");
        var pair = f.AI.OnSelectCard(new[] { report, pending, misc, daneen, squad }, 2, 2, HintMsg.ToDeck, false);
        Check(pair.Contains(daneen) && pair.Contains(squad), "Chairman preserves pending Evolved, Report and Misc");
        f.Link(chairman, 1);
        f.Target(daneen, squad);
        f.Duel.SolvingChainIndex = 3;
        f.Move(daneen, L.Deck);
        f.Move(squad, L.Deck);
        var small = f.Enemy(0, C.Daneen);
        var large = f.Enemy(1);
        Check(f.AI.OnSelectYesNo(f.Desc(chairman, 2)) && f.Pick(HintMsg.Destroy, small, large) == large,
            "Chairman's optional destruction selects the larger face-up attacker");
        f.AI.OnChainSolved(3);
        f.Duel.SolvingChainIndex = 2;
        f.Move(pending, L.MonsterZone, 3);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        Check(!f.AI.HaveSelectedCards() &&
            f.AI.Executor.OnSelectCard(new[] { report, misc }, 2, 2, HintMsg.ToDeck, false) == null,
            "No Chairman selection carries over after resolution");
    }

    private static void ChairmanGuards()
    {
        var f = new Fixture(2, 1);
        var chairman = f.Add(C.Chairman);
        var pending = f.Add(C.Evolved, L.Grave);
        var spare = f.Add(C.Evolved, L.Grave);
        var report = f.Add(C.Report, L.Grave);
        var misc = f.Add(C.Misc, L.Grave);
        var squad = f.Add(C.Squad, L.Grave);
        f.Link(pending, 1);
        Check(f.Activate(chairman, 1), "A second Evolved copy is available for Chairman");
        var pair = f.AI.OnSelectCard(new[] { pending, report, misc, spare, squad }, 2, 2, HintMsg.ToDeck, false);
        Check(pair.Contains(spare) && pair.Contains(squad), "Only the Evolved instance on the chain is reserved");

        f = new Fixture(2, 1);
        chairman = f.Add(C.Chairman);
        pending = f.Add(C.Evolved, L.Grave);
        report = f.Add(C.Report, L.Grave);
        f.Add(C.AshBlossomJoyousSpring, L.Grave);
        f.Enemy(0, C.Squad, L.Grave);
        f.Link(pending, 1);
        Check(!f.Activate(chairman, 1), "Decline Chairman with one safe target, unrelated Ash and an opponent's Squad");
        misc = f.Add(C.Misc, L.Grave);
        Check(f.Activate(chairman, 1), "Report and Misc can still pay for Chairman if no spent pair is available");
        pair = f.AI.OnSelectCard(new[] { pending, misc, report }, 2, 2, HintMsg.ToDeck, false);
        Check(pair.Contains(misc) && pair.Contains(report), "Keep the pending revival even with exactly two alternatives");

        f = new Fixture();
        chairman = f.Add(C.Chairman, L.Hand);
        Check(f.Activate(chairman), "Chairman's hand search needs no Graveyard targets");
        f.Add(C.Applied, L.Hand);
        Check(!f.Activate(chairman), "Do not search a duplicate Applied with Chairman");
    }

    private static Fixture StoppedApplied()
    {
        var f = new Fixture();
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Ash(applied);
        f.Move(applied, L.Grave);
        var partner = f.Add(C.Partner, L.Hand);
        var daneen = f.Add(C.Daneen, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        f.End();
        f.Resolve(partner, 1);
        f.Move(daneen, L.MonsterZone, 2);
        f.End();
        return f;
    }

    private static void PartnerAfterAsh()
    {
        var f = StoppedApplied();
        var partner = f.Bot.MonsterZone[1];
        var daneen = f.Bot.MonsterZone[2];
        f.Resolve(daneen);
        f.Search(C.Selande, C.Squad, C.Chairman, C.Selande);
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande);
        f.Resolve(selande);
        var recruit = f.Card(C.Squad);
        Check(f.Pick(HintMsg.SpSummon, f.Card(C.Daneen), recruit) == recruit,
            "The remaining Normal Summon recruits Squad beside Partner and Daneen");
        var squad = f.Add(C.Squad, L.MonsterZone, 3);
        f.End();
        f.ChangeRace(squad);
        f.Resolve(daneen, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), f.Extra(C.Evolved)) == f.Extra(C.Evolved),
            "Seek Report via Evolved after Ash stopped Applied");
        f.Move(squad, L.Grave);
        f.Move(daneen, L.Grave);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 2);
        f.End();
        f.Resolve(evolved);
        f.Search(C.Report, C.Applied, C.Report);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.SpSummon, "Use Partner and Selande for I:P after the stopped Applied");
        var pair = f.AI.OnSelectCard(new[] { evolved, partner, selande }, 2, 2, HintMsg.LinkMaterial, false);
        Check(pair.Contains(partner) && pair.Contains(selande), "Keep Evolved for Report");

        f = StoppedApplied();
        f.Normal(f.Add(C.Chairman, L.Hand));
        f.Resolve(f.Bot.MonsterZone[2]);
        f.Search(C.Squad, C.Selande, C.Squad);
        f = StoppedApplied();
        f.Add(C.Raptor, L.Hand);
        f.Resolve(f.Bot.MonsterZone[2]);
        f.Search(C.Squad, C.Selande, C.Squad);
        f = StoppedApplied();
        for (int i = 0; i < 3; i++) f.Add(C.Squad, L.Grave);
        f.Resolve(f.Bot.MonsterZone[2]);
        f.Search(C.Chairman, C.Selande, C.Chairman, C.Partner);
    }

    private static void CalledProtectsSelande()
    {
        var f = new Fixture();
        var selande = f.Add(C.Selande, L.Hand);
        var called = f.Add(C.CalledByTheGrave, L.Hand);
        f.Add(C.Dig, L.Hand);
        f.Normal(selande);
        f.Link(selande);
        var ash = f.Enemy(0, C.AshBlossomJoyousSpring, L.Hand);
        f.Link(ash);
        f.Move(ash, L.Grave);
        Check(f.AI.OnSelectChain(new[] { called }, new[] { f.Desc(called, 0) }, new[] { false }) == 0 &&
            f.Pick(HintMsg.Remove, ash) == ash, "Called by protects the Normal Summoned Selande from Ash");
        f.Move(called, L.SpellZone);
        f.Resolve(called);
        f.Target(ash);
        f.Move(ash, L.Removed);
        f.Duel.NegatedChainIndexList.Add(2);
        f.AI.OnChainSolved(3);
        f.Duel.SolvingChainIndex = 2;
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        var recruit = f.Card(C.Daneen);
        Check(f.Pick(HintMsg.SpSummon, f.Card(C.Squad), recruit) == recruit, "Resolve Selande beneath Called by");
        f.End();
        f.Move(called, L.Grave);
        f.Resolve(f.Add(C.Daneen, L.MonsterZone, 1));
        f.Search(C.Squad, C.Selande, C.Squad, C.Partner);
    }

    private enum LinkWindow { Clear, TargetEvolved, TargetIp, SpareDinosaur, LowLife, OnlyIp, OwnLink }

    private static void ReportBeforeLink(LinkWindow window)
    {
        var f = new Fixture(2, 1);
        var evolved = f.Add(C.Evolved);
        var ip = f.Add(C.Masquerena, L.MonsterZone, 5);
        var report = f.Add(C.Report, L.SpellZone);
        report.Position = (int)CardPosition.FaceDownDefence;
        var guardian = f.Enemy(0, SkullGuardian);
        if (window == LinkWindow.LowLife) f.Bot.LifePoints = 2000;
        if (window == LinkWindow.SpareDinosaur) f.Add(C.Misc, L.Hand);
        if (window == LinkWindow.TargetEvolved || window == LinkWindow.TargetIp)
        {
            f.Link(f.Enemy(0, C.InfiniteImpermanence, L.SpellZone));
            f.Target(window == LinkWindow.TargetEvolved ? evolved : ip);
        }
        else
        {
            f.Link(guardian);
            if (window == LinkWindow.OwnLink)
            {
                var ash = f.Add(C.AshBlossomJoyousSpring, L.Hand);
                f.Link(ash);
                f.Move(ash, L.Grave);
                Check(!f.Activate(ip), "Do not chain I:P to our own Ash");
            }
        }
        if (window == LinkWindow.OnlyIp)
        {
            Check(f.Activate(ip), "Use I:P if the set Report was not offered");
            return;
        }
        int selected = f.AI.OnSelectChain(new[] { ip, report }, new[] { f.Desc(ip, 0), f.Desc(report, 0) },
            new[] { false, false });
        bool useReport = window == LinkWindow.Clear || window == LinkWindow.OwnLink;
        Check(selected == (useReport ? 1 : 0), "Report and I:P with a lone Evolved, window " + window);
        if (window != LinkWindow.Clear) return;
        report.Position = (int)CardPosition.FaceUpAttack;
        f.Resolve(report);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Velox)) == f.Extra(C.Velox),
            "Use the lone Dinosaur with a Deck GMX for VELOX before linking");
    }

    private enum LoWindow { Live, Report, EmptyDolkka, DisabledDolkka, NoPrayers, NoRitual, NotLinked, Negated, OtherCopy }

    private static void KnightAgainstLo(LoWindow window)
    {
        var f = new Fixture(2, 1);
        var dolkka = f.Add(C.Dolkka);
        if (window != LoWindow.EmptyDolkka) dolkka.RawOverlays.Add(C.Raptor);
        if (window == LoWindow.DisabledDolkka) f.Disable(dolkka);
        if (window == LoWindow.Report)
        {
            f.Add(C.Report, L.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.Misc, L.Hand);
        }
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 5);
        var princess = f.Add(C.Princess, L.Grave);
        var imperm = f.Add(C.InfiniteImpermanence, L.SpellZone);
        imperm.Position = (int)CardPosition.FaceDownDefence;
        var guardian = f.Enemy(0, window == LoWindow.NoRitual ? 89631139 : SkullGuardian);
        var lo = f.Enemy(0, 25801745, L.Grave);
        var other = f.Enemy(0, 25801745, L.Grave);
        var prayers = window == LoWindow.NoPrayers ? null : f.Enemy(0, 52472775, L.Grave);
        if (window != LoWindow.NoRitual) f.Link(guardian);
        if (window != LoWindow.NotLinked) f.Link(lo);
        if (window == LoWindow.Negated) f.Duel.NegatedChainIndexList.Add(2);
        var offered = window == LoWindow.OtherCopy ? new[] { other, guardian } : new[] { other, guardian, lo };
        var expected = window == LoWindow.Live ? lo : guardian;
        Check(f.Activate(knight) && f.Pick(HintMsg.Remove, offered) == expected,
            "S:P chooses " + expected.Name + " with Lo window " + window);
        if (window != LoWindow.Live) return;

        // Case 17. Banish the linked copy so the normal-summoned Lo can
        // draw Guardian into Dolkka. Prayers can then replace the Ritual.
        f.Link(knight);
        f.Target(lo);
        Check(!f.Activate(princess, 1), "Keep the loaded Dolkka after S:P targets Lo");
        f.Move(lo, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        var normal = f.Enemy(1, 25801745);
        f.Link(normal);
        Check(f.AI.OnSelectChain(new[] { dolkka, imperm }, new[] { f.Desc(dolkka, 0), f.Desc(imperm, 0) },
            new[] { false, false }) == 1 && f.Pick(HintMsg.Disable, guardian, normal) == normal,
            "Answer the new Lo with Imperm before spending Dolkka");
        imperm.Position = (int)CardPosition.FaceUpAttack;
        f.Link(imperm);
        f.Target(normal);
        f.Link(guardian, 1);
        Check(f.Activate(dolkka), "Spend the final Dolkka negate on Guardian's response to Imperm");
        f.Link(dolkka);
        dolkka.RawOverlays.Clear();
        f.Move(guardian, L.Grave);
        f.Move(imperm, L.Grave);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Link(prayers);
        f.Move(prayers, L.Removed);
        Check(f.Activate(knight, 1) && f.Pick(HintMsg.Remove, dolkka, knight) == knight &&
            f.Pick(HintMsg.Remove, normal) == normal, "S:P temporarily removes itself and the new Lo");
        f.Resolve(knight, 1);
        f.Target(knight, normal);
        f.Move(knight, L.Removed);
        f.Move(normal, L.Removed);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        var replacement = f.Enemy(0, SkullGuardian);
        f.End();
        Check(f.Activate(princess, 1) && f.Pick(HintMsg.Destroy, dolkka) == dolkka &&
            f.Pick(HintMsg.Destroy, replacement) == replacement,
            "Spend the now-empty Dolkka to clear the replacement Guardian");
    }

    private static Cmd BattleOrEffect(Fixture f, ClientCard source)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(source);
        menu.ActivableDescs.Add(f.Desc(source, 1));
        return f.AI.OnSelectIdleCmd(menu).Action;
    }

    private static Fixture AllosBoard()
    {
        // Case 23. Attack totals 3000 + 2300 + 1800 + 1500 = 8600.
        var f = new Fixture(3);
        f.Add(C.Allos);
        f.Add(C.Dolkka, L.MonsterZone, 2);
        f.Add(C.Wolf, L.MonsterZone, 5);
        f.Add(C.Selande, L.MonsterZone, 3);
        f.Add(C.Evolved, L.Grave);
        return f;
    }

    private static void AllosBattle()
    {
        var f = AllosBoard();
        Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == Cmd.ToBattlePhase,
            "Attack for game before ALLOS revives Evolved and gives up its attack");
        foreach (int shortfall in new[] { 0, 1 })
        {
            f = AllosBoard();
            f.Enemy(0, 3985011); // Lucky Trinket, a 600 ATK Normal Monster.
            f.Duel.Fields[1].LifePoints = 8000 + shortfall;
            Cmd expected = shortfall == 0 ? Cmd.ToBattlePhase : Cmd.Activate;
            Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == expected,
                "Deduct a visible Normal Monster's ATK at opposing LP " + (8000 + shortfall));
            f = AllosBoard();
            f.Duel.AddCard(L.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
            f.Duel.Fields[1].LifePoints = 5600 + shortfall;
            Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == expected,
                "Reserve all 3000 ALLOS attack for an unknown blocker at opposing LP " + (5600 + shortfall));
        }
        f = AllosBoard();
        f.Enemy(0, C.Daneen);
        Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == Cmd.Activate, "A live Effect Monster can disrupt the damage calculation");
        f = AllosBoard();
        f.Enemy(0, 3985011).Position = (int)CardPosition.FaceUpDefence;
        Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == Cmd.Activate, "Do not count battle damage through a defender");
        f = AllosBoard();
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 4);
        f.End();
        Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == Cmd.Activate, "Partner prevents Wolf and Dolkka from attacking directly");
        foreach (bool negated in new[] { true, false })
        {
            f = AllosBoard();
            var knight = f.Add(C.LittleKnight, L.MonsterZone, 1);
            var foe = f.Enemy(0, 3985011);
            f.Resolve(knight);
            f.Target(foe);
            if (negated) f.Duel.NegatedChainIndexList.Add(1);
            else f.Move(foe, L.Removed);
            f.End();
            Check(BattleOrEffect(f, f.Bot.MonsterZone[0]) == (negated ? Cmd.ToBattlePhase : Cmd.Activate),
                "Check direct attacks after S:P's banish was " + (negated ? "negated" : "resolved"));
        }
    }

    private static void AllosCost()
    {
        // c56311997.spcost places the attack restriction on the paying
        // instance before Imperm negates its effect. The other copy can attack.
        var f = new Fixture(3);
        var paid = f.Add(C.Allos);
        f.Add(C.Allos, L.MonsterZone, 1);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 2);
        f.Link(paid, 1);
        f.Target(f.Add(C.Evolved, L.Grave));
        f.Link(f.Enemy(0, C.InfiniteImpermanence, L.SpellZone));
        f.Target(paid);
        f.Duel.SolvingChainIndex = 2;
        f.Duel.NegatedChainIndexList.Add(1);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Duel.Fields[1].LifePoints = 3400;
        Check(BattleOrEffect(f, daneen) == Cmd.ToBattlePhase, "Count the second ALLOS and Daneen for 3400 damage");
        f.Duel.Fields[1].LifePoints = 3401;
        Check(BattleOrEffect(f, daneen) == Cmd.Activate, "Do not count the paid ALLOS even through Imperm");
        f.Turn(4, 1);
        f.Turn(5, 0);
        Check(BattleOrEffect(f, daneen) == Cmd.ToBattlePhase, "Both ALLOS can attack on the next turn");
    }

    private static void AllosDestruction()
    {
        foreach (int id in new[] { 69247929, 89631139, C.Daneen, 0 })
        {
            var f = new Fixture(3);
            var allos = f.Add(C.Allos);
            if (id == 0) f.Duel.AddCard(L.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
            else f.Enemy(0, id);
            f.Duel.Phase = DuelPhase.BattleStep;
            f.AI.OnNewPhase();
            f.Bot.BattlingMonster = allos;
            var opponent = f.Duel.Fields[1];
            opponent.BattlingMonster = opponent.MonsterZone[0];
            opponent.UnderAttack = true;
            f.AI.OnAttack();
            bool destroy = id != 69247929; // Gene-Warped Warwolf takes 1000 battle damage.
            Check(f.AI.OnSelectEffectYn(allos, f.Desc(allos, 2)) == destroy &&
                f.AI.OnSelectEffectYn(allos, -1) == destroy,
                "ALLOS battle destruction against " + (id == 0 ? "an unknown defender" : opponent.BattlingMonster.Name));
        }
    }

    private enum ImpermWindow { Ready, Short, NoBattle, Defense, TwoFoes, Dolkka, Partner, Blocked, OtherColumn, NoVelox }

    private static void ImpermBeforeBattle(ImpermWindow window)
    {
        // Case 10. Two Daneen boosts on VELOX and one on ALLOS.
        // Current damage is 3500 + 3400 + 1600 - 300 = 8200.
        var f = new Fixture(3);
        var allos = f.Add(C.Allos);
        f.Observe(allos, attack: 3400);
        if (window != ImpermWindow.NoVelox)
            f.Observe(f.Add(C.Velox, L.MonsterZone, 1), attack: 3500);
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 5);
        var trap = f.Add(C.InfiniteImpermanence, L.SpellZone, 2);
        trap.Position = (int)CardPosition.FaceDownDefence;
        var blocker = f.Enemy(0, window == ImpermWindow.Defense ? C.Daneen : 41999284); // Linkuriboh
        if (window == ImpermWindow.Defense) blocker.Position = (int)CardPosition.FaceUpDefence;
        if (window == ImpermWindow.TwoFoes) f.Enemy(1, C.Daneen);
        if (window == ImpermWindow.Dolkka) f.Add(C.Dolkka, L.MonsterZone, 2).RawOverlays.Add(C.Misc);
        if (window == ImpermWindow.Partner)
        {
            var partner = f.Add(C.Partner, L.Hand);
            f.Resolve(partner);
            f.Move(partner, L.MonsterZone, 2);
            f.End();
        }
        if (window == ImpermWindow.Blocked || window == ImpermWindow.OtherColumn)
        {
            int column = window == ImpermWindow.Blocked ? 2 : 1;
            var previous = f.Enemy(column, C.InfiniteImpermanence, L.SpellZone);
            f.Resolve(previous);
            f.Target(knight);
            f.Disable(knight);
            f.AI.OnHintZone(1, 0x100 << column);
            f.Move(previous, L.Grave);
            f.End();
        }
        f.Duel.Fields[1].LifePoints = window == ImpermWindow.Short ? 8201 :
            window == ImpermWindow.NoVelox ? 4000 : window == ImpermWindow.Ready ? 8200 : 7000;
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = window != ImpermWindow.NoBattle };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(trap);
        menu.ActivableDescs.Add(f.Desc(trap, 0));
        bool use = window == ImpermWindow.Ready || window == ImpermWindow.OtherColumn;
        Check((f.AI.OnSelectIdleCmd(menu).Action == Cmd.Activate) == use, "Imperm before Battle, window " + window);
        if (window != ImpermWindow.Ready) return;
        Check(f.AI.HaveSelectedCards() && f.Pick(HintMsg.Disable, blocker) == blocker,
            "Target Linkuriboh before it can Tribute itself on attack announcement");
        trap.Position = (int)CardPosition.FaceUpAttack;
        f.Resolve(trap);
        f.Target(blocker);
        f.Disable(blocker);
        f.Move(trap, L.Grave);
        f.End();
        f.Add(C.Evolved, L.Grave);
        Check(BattleOrEffect(f, allos) == Cmd.ToBattlePhase,
            "Attack over the disabled Linkuriboh before giving up ALLOS's attack");
    }

    private static Fixture CommitSheep(bool right = false, bool checkMaterials = false)
    {
        var f = new Fixture(3);
        f.Enemy(0, SkullGuardian);
        f.Enemy(1, 41999284);
        var selande = f.Add(C.Selande, L.MonsterZone, right ? 4 : 0);
        f.Add(C.Allos, L.MonsterZone, right ? 3 : 1);
        f.Add(C.Velox, L.MonsterZone, 2);
        var evolved = f.Add(C.Evolved, L.MonsterZone, right ? 1 : 3);
        f.Add(C.LittleKnight, L.MonsterZone, right ? 0 : 4);
        var applied = f.Add(C.Applied, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Sheep));
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(applied);
        menu.ActivableDescs.Add(f.Desc(applied, 0));
        var action = f.AI.OnSelectIdleCmd(menu);
        var pair = f.AI.OnSelectCard(f.Bot.GetFaceupMonsters().ToArray(), 2, 2, HintMsg.LinkMaterial, false);
        if (checkMaterials)
            Check(action.Action == Cmd.SpSummon && pair.Contains(selande) && pair.Contains(evolved),
                "Make Sheep before Applied with S:P in zone " + (right ? 0 : 4));
        f.Move(selande, L.Grave);
        f.Move(evolved, L.Grave);
        return f;
    }

    private static void SheepWithKnight(bool right)
    {
        // Case 21 and its mirror. S:P also offers the main zone beside it.
        // Keep that slot for Evolved after Applied uses the open diagonal.
        var f = CommitSheep(right, true);
        int extra = right ? 6 : 5;
        int diagonal = right ? 4 : 0;
        uint linked = (uint)(right ? Zones.z1 : Zones.z3);
        Check(f.AI.OnSelectPlace(right ? C.Sheep : 0, 1, linked | Zones.ExtraMonsterZones) == (1u << extra),
            "Choose the Extra Monster Zone pointing to the vacant zone " + diagonal);
        var sheep = f.Add(C.Sheep, L.MonsterZone, extra);
        f.Duel.SummoningCards.Add(sheep);
        f.AI.OnSpSummoning();
        f.AI.OnSpSummoned();
        f.Duel.SummoningCards.Clear();
        var applied = f.Bot.Hand.Single();
        f.Move(applied, L.SpellZone);
        f.Resolve(applied);
        Check(f.AI.OnSelectPlace(0, 1, linked | (1u << diagonal)) == (1u << diagonal),
            "Place the Applied Fusion under Sheep in zone " + diagonal);
        f.Add(C.Allos, L.MonsterZone, diagonal);
        f.End();
        var evolved = f.Bot.Graveyard.Single(c => c.IsCode(C.Evolved));
        Check(f.Bot.GetMonstersInMainZone().Count == 4 && f.AI.OnSelectEffectYn(evolved, f.Desc(evolved, 1)),
            "Keep a Main Monster Zone for Evolved with Sheep in zone " + extra);
    }

    private static void SheepMasks()
    {
        const uint both = Zones.z3 | Zones.ExtraMonsterZones;
        var f = CommitSheep();
        f.Enemy(6, C.LittleKnight);
        Check(f.AI.OnSelectPlace(0, 1, Zones.z3 | Zones.z6) == Zones.z6,
            "Keep the last Main Monster Zone even when the preferred Extra Monster Zone is occupied");
        f = CommitSheep();
        Check(f.AI.OnSelectPlace(0, 1, Zones.z3) == Zones.z3 && f.AI.OnSelectPlace(0, 1, both) == Zones.z3,
            "Honor the sole linked zone and consume the Sheep placement");
        f = CommitSheep();
        Check(f.AI.OnSelectPlace(C.Masquerena, 1, both) == Zones.z3 && f.AI.OnSelectPlace(0, 1, both) == Zones.z3,
            "A different named Link cannot inherit Sheep's zone");
        f = CommitSheep();
        f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        Check(f.AI.OnSelectPlace(0, 1, both) == Zones.z3, "Clear pending Sheep placement on phase change");
        f = CommitSheep();
        f.AI.OnSpSummoning();
        Check(f.AI.OnSelectPlace(0, 1, both) == Zones.z3, "A summon without a place prompt leaves no pending Sheep choice");
    }

    private enum CalledWindow
    {
        Discard, BeforeCost, Field, Grave, MovedAgain, OtherOwner, ChangedCode, Targeted,
        Negated, LaterLink, SameDeck, BlockedColumn, Dolkka, Droll
    }

    private static void CalledOnDiscard(CalledWindow window)
    {
        const int saffira = 51296484;
        var f = new Fixture(4, 1);
        var called = f.Add(C.CalledByTheGrave, L.SpellZone, 2);
        called.Position = (int)CardPosition.FaceDownDefence;
        if (window == CalledWindow.BlockedColumn)
        {
            var previous = f.Enemy(2, C.InfiniteImpermanence, L.SpellZone);
            f.Resolve(previous);
            f.Target(f.Add(C.Squad));
            f.AI.OnHintZone(1, 0x400);
            f.Move(previous, L.Grave);
            f.End();
        }

        // Case 18. The public link identifies Saffira in hand. Its discard
        // cost moves the same instance to the Graveyard before the response.
        var other = f.Enemy(0, saffira, L.Grave);
        int id = window == CalledWindow.Field ? 41999284 : window == CalledWindow.Droll ? 94145021 :
            window == CalledWindow.SameDeck ? C.Misc : saffira;
        var from = window == CalledWindow.Field ? L.MonsterZone : window == CalledWindow.Grave ? L.Grave : L.Hand;
        var active = f.Enemy(0, id, from);
        f.Link(active, from == L.Grave ? 1 : 0);
        if (window != CalledWindow.BeforeCost) f.Move(active, from == L.Grave ? L.Removed : L.Grave);
        if (window == CalledWindow.MovedAgain) f.Move(active, L.Removed);
        if (window == CalledWindow.Targeted) f.Target(active);
        if (window == CalledWindow.Negated) f.Duel.NegatedChainIndexList.Add(1);
        if (window == CalledWindow.ChangedCode) active.SetId(25801745);
        if (window == CalledWindow.LaterLink) f.Link(f.Add(C.AshBlossomJoyousSpring, L.Hand));
        if (window == CalledWindow.OtherOwner)
        {
            var packet = BitConverter.GetBytes((int)Query.Owner).Concat(BitConverter.GetBytes(f.Duel.GetLocalPlayer(0)));
            using (var reader = new BinaryReader(new MemoryStream(packet.ToArray())))
                active.Update(reader, f.Duel);
        }
        if (window == CalledWindow.Dolkka)
        {
            var dolkka = f.Add(C.Dolkka);
            dolkka.RawOverlays.Add(C.Raptor);
            Check(f.AI.OnSelectChain(new[] { called, dolkka }, new[] { f.Desc(called, 0), f.Desc(dolkka, 0) },
                new[] { false, false }) == 1, "Use an offered Dolkka negate before the new Called by response");
            return;
        }
        bool use = f.Activate(called);
        if (window == CalledWindow.Discard || window == CalledWindow.Droll)
        {
            Check(use && f.Pick(HintMsg.Remove, other, active) == active,
                "Called by chooses the activating " + active.Name + " after the hand cost");
            return;
        }
        Check(!use && !f.AI.HaveSelectedCards(), "Hold Called by and leave no target queued, window " + window);
    }

    private enum WolfWindow { Right, Left, Free, Duplicate, Main2, Main1, Blocked, NoDolkka, NoKnight, NoSelande }

    private static void PartnerUnderWolf(WolfWindow window)
    {
        // Stock Misc + Partner. I:P needs two non-Links. Use the actual
        // Partner and Selande that leave Wolf's downward arrow available.
        var f = new Fixture(window == WolfWindow.Main1 || window == WolfWindow.Main2 ? 3 : 1);
        if (window == WolfWindow.Main2)
        {
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
        }
        bool left = window == WolfWindow.Left;
        var wolf = f.Add(C.Wolf, L.MonsterZone, left ? 5 : 6);
        if (window != WolfWindow.NoDolkka)
        {
            var dolkka = f.Add(C.Dolkka);
            dolkka.RawOverlays.Add(C.Misc);
            dolkka.RawOverlays.Add(C.Misc);
        }
        f.Add(C.Allos, L.MonsterZone, window == WolfWindow.Blocked ? 3 : 2);
        if (window == WolfWindow.NoKnight) f.Add(C.LittleKnight, L.Grave);
        if (window == WolfWindow.Duplicate) f.Add(C.Partner, L.MonsterZone, 1);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, window == WolfWindow.Free || window == WolfWindow.Blocked ? 4 : 3);
        f.End();
        var selande = window == WolfWindow.NoSelande ? null :
            f.Add(C.Selande, L.MonsterZone, window == WolfWindow.Duplicate ? 4 : 1);
        if (left) f.Add(C.Report, L.Hand);
        else f.Add(C.Report, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        var action = f.AI.OnSelectIdleCmd(menu);
        if (window == WolfWindow.Main1 || window == WolfWindow.Blocked || window == WolfWindow.NoDolkka ||
            window == WolfWindow.NoKnight || window == WolfWindow.NoSelande)
        {
            Check(action.Action == Cmd.ToEndPhase && !f.AI.HaveSelectedCards(),
                "Preserve the Wolf board without a safe Partner link, window " + window);
            return;
        }
        var offers = f.Bot.GetFaceupMonsters().Where(c => !c.HasType(CardType.Link)).ToArray();
        var first = f.Pick(HintMsg.LinkMaterial, offers);
        var second = f.Pick(HintMsg.LinkMaterial, offers.Where(c => c != first).ToArray());
        Check(action.Action == Cmd.SpSummon && (first == partner && second == selande || first == selande && second == partner),
            "Use Partner and Selande for I:P while preserving Dolkka and ALLOS, window " + window);
        f.Move(partner, L.Grave);
        f.Move(selande, L.Grave);
        int arrow = wolf.GetLinkedZones() & Zones.MainMonsterZones;
        Check((f.AI.Executor.Util.GetBotAvailZonesFromExtraDeck(CardType.Link) & arrow) != 0 &&
            f.AI.OnSelectPlace(C.Masquerena, 1, (uint)arrow) == arrow, "I:P can occupy Wolf's arrow, window " + window);
    }

    private static void OviraptorUnderWolf(bool spareSelande)
    {
        var f = new Fixture();
        f.Add(C.Wolf, L.MonsterZone, 6);
        var dolkka = f.Add(C.Dolkka);
        dolkka.RawOverlays.Add(C.Raptor);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 3);
        var material = spareSelande ? f.Add(C.Selande, L.MonsterZone, 1) : allos;
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        var action = f.AI.OnSelectIdleCmd(menu);
        var pair = f.AI.OnSelectCard(f.Bot.GetMonstersInMainZone(), 2, 2, HintMsg.LinkMaterial, false);
        Check(action.Action == Cmd.SpSummon && pair.Contains(evolved) && pair.Contains(material),
            "Oviraptor still links Evolved with " + material.Name + " under Wolf");
    }

    private static Fixture StoppedPair(bool raptor = true, int turn = 1)
    {
        var f = new Fixture(turn);
        var partner = f.Add(C.Partner, L.Hand);
        var starter = f.Add(raptor ? C.Raptor : C.Misc, L.Hand);
        if (raptor)
        {
            f.Normal(starter);
            f.Ash(starter);
        }
        else
        {
            f.Link(starter);
            f.Move(starter, L.Grave);
            f.Duel.SolvingChainIndex = 1;
            f.End();
            f.Ash(starter, 1, () => f.Move(starter, L.Removed));
        }
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        f.End();
        if (!raptor)
        {
            f.Resolve(partner, 1);
            f.Move(starter, L.MonsterZone);
            f.End();
        }
        return f;
    }

    private static int ChooseExtra(Fixture f, params int[] ids)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (int id in ids)
        {
            var card = f.Extra(id);
            card.ActionIndex[(int)Cmd.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        return play.Action == Cmd.SpSummon ? menu.SpecialSummonableCards[play.Index].Id : 0;
    }

    private static void DirectKnight(bool raptor)
    {
        // Cases 37 and 38. I:P would have no partner for its Quick Effect.
        // S:P made with two Main Deck monsters has only its reactive banish.
        var f = StoppedPair(raptor);
        var starter = f.Bot.MonsterZone[0];
        var partner = f.Bot.MonsterZone[1];
        Check(ChooseExtra(f, C.Masquerena, C.Sheep, C.LittleKnight) == C.LittleKnight && f.AI.HaveSelectedCards(),
            "Link Partner and the stopped " + starter.Name + " directly into S:P");
        f.AI.CleanSelectMaterials();
        f.Move(starter, L.Grave);
        f.Move(partner, L.Grave);
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 5);
        if (!raptor) Check(!f.Activate(starter, 1), "Misc used for S:P cannot pay its banish twice this turn");
        f.Turn(2, 1);
        var guardian = f.Enemy(0, SkullGuardian);
        f.Link(guardian);
        f.Link(f.Enemy(0, 25801745, L.Grave));
        Check(f.Activate(knight, 1) && f.Pick(HintMsg.Remove, knight) == knight &&
            f.Pick(HintMsg.Remove, guardian) == guardian, "S:P can temporarily banish Guardian before Lo revives");
        f.Resolve(knight, 1);
        f.Target(knight, guardian);
        f.Move(knight, L.Removed);
        f.Move(guardian, L.Removed);
        f.End();
        f.Move(knight, L.MonsterZone, 4);
        f.Move(guardian, L.MonsterZone);
        f.Turn(3, 0);
        var drawn = f.Add(C.Misc, L.Hand);
        if (raptor)
            Check(f.Activate(drawn), "Restart through a drawn Misc beside the returning S:P");
        else
            Check(!f.Activate(drawn) && f.Activate(starter, 1), "Restart through the grave Misc before the drawn copy");
    }

    private static void DirectKnightGuards()
    {
        foreach (int id in new[] { C.Report, C.Applied, C.Daneen, C.Squad, C.Misc })
        {
            var f = StoppedPair();
            if (id == C.Report) f.Add(id, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            else f.Add(id, id == C.Misc ? L.Grave : L.Hand);
            Check(ChooseExtra(f, C.LittleKnight) == 0 && !f.AI.HaveSelectedCards(),
                "Do not spend the pair on S:P with live " + NamedCard.Get(id).Name);
        }
        var state = StoppedPair();
        state.Add(C.Misc, L.MonsterZone, 2);
        Check(ChooseExtra(state, C.LittleKnight, C.Dolkka) == C.Dolkka, "Take Dolkka when a second Level 4 Dinosaur is present");
        state = StoppedPair();
        state.Add(C.Selande, L.MonsterZone, 2);
        Check(ChooseExtra(state, C.LittleKnight, C.Masquerena) == C.Masquerena, "Prefer I:P with a third body for its Link");
        state = StoppedPair(turn: 3);
        Check(ChooseExtra(state, C.LittleKnight) == 0, "Avoid the direct S:P fallback before Battle");
        state.Duel.Phase = DuelPhase.Main2;
        state.AI.OnNewPhase();
        Check(ChooseExtra(state, C.LittleKnight) == C.LittleKnight, "Allow the spent pair to link after Battle");
        state = new Fixture();
        state.Add(C.Partner);
        state.Add(C.Misc, L.MonsterZone, 1);
        Check(ChooseExtra(state, C.LittleKnight) == 0, "Require a committed Partner and spent starter for the fallback");
        state = new Fixture(3);
        state.Add(C.LittleKnight, L.MonsterZone, 5);
        var misc = state.Add(C.Misc, L.Hand);
        var normal = state.Add(C.Chairman, L.Hand);
        state.Normal(normal);
        state.Move(normal, L.Grave);
        Check(!state.Activate(misc), "Lone S:P cannot start the Selande line after using the Normal Summon");
        state = new Fixture(3);
        state.Add(C.LittleKnight, L.MonsterZone, 5);
        state.Droll();
        Check(!state.Activate(state.Add(C.Misc, L.Hand)), "Lone S:P cannot restart via the Daneen search under Droll");
    }

    private enum RaptorWindow
    {
        Locked, NoDroll, Negated, NoKnight, NormalFree, MiscFree, LaterMain2, ExtraBody,
        Applied, SetReport, Partner, Selande, Dinosaur, Squad
    }

    private static void RaptorUnderDroll(RaptorWindow window)
    {
        // Case 22. Raptor searches Misc. Droll is chain link two over
        // Misc's hand effect, before the separate Graveyard banish.
        var f = new Fixture(window == RaptorWindow.LaterMain2 ? 3 : 1);
        if (window == RaptorWindow.LaterMain2)
        {
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
        }
        var raptor = f.Add(C.Raptor, L.Hand);
        if (window == RaptorWindow.NormalFree) f.Move(raptor, L.MonsterZone);
        else f.Normal(raptor);
        f.Resolve(raptor);
        var misc = f.Add(C.Misc, L.Hand);
        f.End();
        f.Link(misc);
        f.Move(misc, L.Grave);
        if (window != RaptorWindow.NoDroll)
        {
            var bird = f.Enemy(0, 94145021, L.Hand);
            f.Link(bird);
            f.Move(bird, L.Grave);
            if (window == RaptorWindow.Negated)
            {
                var called = f.Add(C.CalledByTheGrave, L.SpellZone);
                f.Resolve(called);
                f.Target(bird);
                f.Move(bird, L.Removed);
                f.Duel.NegatedChainIndexList.Add(2);
                f.AI.OnChainSolved(3);
                f.Move(called, L.Grave);
            }
            f.Duel.SolvingChainIndex = 2;
            f.AI.OnChainSolved(2);
        }
        f.Duel.SolvingChainIndex = 1;
        f.End();
        if (window != RaptorWindow.MiscFree)
        {
            f.Resolve(misc, 1);
            f.Move(misc, L.Removed);
            f.End();
        }
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        if (window == RaptorWindow.ExtraBody) f.Add(C.Squad, L.MonsterZone, 2);
        if (window == RaptorWindow.Applied) f.Add(C.Applied, L.Hand);
        if (window == RaptorWindow.SetReport) f.Add(C.Report, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (window == RaptorWindow.Partner) f.Add(C.Partner, L.Hand);
        if (window == RaptorWindow.Selande) f.Add(C.Selande, L.Hand);
        if (window == RaptorWindow.Dinosaur) f.Add(C.Misc, L.Hand);
        if (window == RaptorWindow.Locked)
            foreach (int id in new[] { C.InfiniteImpermanence, C.AshBlossomJoyousSpring, C.EffectVeiler, C.HarpiesFeatherDuster })
                f.Add(id, L.Hand);

        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(daneen);
        menu.ActivableDescs.Add(f.Desc(daneen, 1));
        if (window == RaptorWindow.Squad)
        {
            var squad = f.Add(C.Squad, L.Hand);
            menu.ActivableIndexes.Add(1);
            menu.ActivableCards.Add(squad);
            menu.ActivableDescs.Add(f.Desc(squad, 0));
        }
        foreach (int id in new[] { C.Sheep, C.Masquerena, C.LittleKnight })
        {
            if (window == RaptorWindow.NoKnight && id == C.LittleKnight) continue;
            var card = f.Extra(id);
            card.ActionIndex[(int)Cmd.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        if (window == RaptorWindow.Locked)
        {
            Check(play.Action == Cmd.SpSummon && menu.SpecialSummonableCards[play.Index].IsCode(C.LittleKnight) &&
                f.AI.HaveSelectedCards(), "Under Droll use Raptor and Daneen for S:P before the unsearchable Evolved");
            return;
        }
        Check(play.Action == Cmd.Activate && menu.ActivableCards[play.Index].IsCode(window == RaptorWindow.Squad ? C.Squad : C.Daneen),
            "Preserve the Raptor continuation instead of direct S:P, window " + window);
    }

    private enum EvolvedWindow
    {
        Live, DaneenInDeck, NoSelande, DisabledSelande, SelandeSearch, SetReport, NotOffered, NoVelox,
        Allos, Sheep, Velox, NoBattle, FirstTurn, Opponent, Main2, AlreadyAttacked,
        Defending, Empty, Hidden, SecondMonster, Equal, Stronger, Defender
    }

    private static void EvolvedBeforeBattle(EvolvedWindow window)
    {
        // Case 22, after both Knights respond to Squad. Our Knight and the
        // Ritual are temporarily banished. Squad sent the last Daneen to Grave.
        var f = new Fixture(window == EvolvedWindow.FirstTurn ? 1 : window == EvolvedWindow.Opponent ? 4 : 3,
            window == EvolvedWindow.Opponent ? 1 : 0);
        f.Bot.LifePoints = 6400;
        if (window == EvolvedWindow.Main2) f.Duel.Phase = DuelPhase.Main2;
        f.Duel.MainPhase = new MainPhase { CanBattlePhase = window != EvolvedWindow.NoBattle };
        f.Add(C.Raptor, L.Grave);
        f.Add(C.Misc, L.Removed);
        f.Add(C.LittleKnight, L.Removed);
        f.Add(C.Squad, L.Grave);
        f.Add(C.Daneen, L.Grave);
        f.Add(C.Daneen, L.Grave);
        if (window != EvolvedWindow.DaneenInDeck) f.Add(C.Daneen, L.Grave);
        var selande = window == EvolvedWindow.NoSelande ? null : f.Add(C.Selande);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 1);
        if (window == EvolvedWindow.DisabledSelande) f.Disable(selande);
        if (window == EvolvedWindow.AlreadyAttacked) evolved.Attacked = true;
        if (window == EvolvedWindow.Defending) evolved.Position = (int)CardPosition.FaceUpDefence;
        if (window == EvolvedWindow.SetReport) f.Add(C.Report, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (window == EvolvedWindow.Allos) f.Add(C.Allos, L.MonsterZone, 2);
        if (window == EvolvedWindow.Sheep) f.Add(C.Sheep, L.MonsterZone, 5);
        if (window == EvolvedWindow.Velox) f.Add(C.Velox, L.MonsterZone, 2);
        if (window == EvolvedWindow.NoVelox)
        {
            f.Add(C.Velox, L.Grave);
            f.Add(C.Velox, L.Grave);
        }
        if (window == EvolvedWindow.Hidden)
            f.Duel.AddCard(L.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        else if (window != EvolvedWindow.Empty)
        {
            var foe = f.Enemy(0, window == EvolvedWindow.Defender ? C.Raptor : C.LittleKnight);
            if (window == EvolvedWindow.Defender) foe.Position = (int)CardPosition.FaceUpDefence;
            if (window == EvolvedWindow.Equal) f.Observe(foe, attack: evolved.Attack);
            if (window == EvolvedWindow.Stronger) f.Observe(foe, attack: evolved.Attack + 1);
            if (window == EvolvedWindow.SecondMonster) f.Enemy(1, C.Daneen);
        }
        if (window == EvolvedWindow.SelandeSearch) f.Resolve(selande, 1);
        else f.Resolve(evolved);
        var offered = window == EvolvedWindow.NotOffered
            ? new[] { f.Card(C.Partner), f.Card(C.Applied) }
            : new[] { f.Card(C.Applied), f.Card(C.Report) };
        int expected = window == EvolvedWindow.Live ? C.Report : C.Applied;
        Check(f.Pick(HintMsg.AddToHand, offered).IsCode(expected),
            "Search " + NamedCard.Get(expected).Name + " before battle, window " + window);
        f.End();
    }

    private enum VeloxBattleWindow { Live, Exact, Short, Blocker, Partner, Knight }

    private static void BattleBeforeSheep(VeloxBattleWindow window)
    {
        // Case 42. A fresh turn clears the Knight restriction. The four
        // attackers already deal 2400 + 1600 + 2700 + 1500 direct damage.
        var f = new Fixture(5);
        f.Duel.Fields[1].LifePoints = window == VeloxBattleWindow.Exact ? 8200 :
            window == VeloxBattleWindow.Short ? 8201 : 7200;
        f.Add(C.Evolved);
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 1);
        f.Add(C.Velox, L.MonsterZone, 2);
        f.Add(C.Selande, L.MonsterZone, 3);
        var applied = f.Add(C.Applied, L.Hand);
        f.Add(C.Report, L.Hand);
        if (window == VeloxBattleWindow.Blocker) f.Enemy(0, 3985011);
        if (window == VeloxBattleWindow.Partner)
        {
            var partner = f.Add(C.Partner, L.Hand);
            f.Resolve(partner);
            f.Move(partner, L.MonsterZone, 4);
            f.End();
        }
        if (window == VeloxBattleWindow.Knight)
        {
            var foe = f.Enemy(0, 3985011);
            f.Resolve(knight);
            f.Target(foe);
            f.Move(foe, L.Removed);
            f.End();
        }
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Sheep));
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(applied);
        menu.ActivableDescs.Add(f.Desc(applied, 0));
        bool lethal = window == VeloxBattleWindow.Live || window == VeloxBattleWindow.Exact;
        Check(f.AI.OnSelectIdleCmd(menu).Action == (lethal ? Cmd.ToBattlePhase : Cmd.SpSummon),
            "Battle or Cross-Sheep with VELOX, window " + window);
    }

    private static bool ChainReport(Fixture f, ClientCard report, DuelPhase phase)
    {
        f.Duel.Phase = phase;
        f.AI.OnNewPhase();
        return f.AI.OnSelectChain(new[] { report }, new[] { f.Desc(report, 0) }, new[] { false }, 0) == 0;
    }

    private static void SecondSeatPair(int first, int second)
    {
        // Cases 8, 10 and 12. A lone opposing Drei enables Report's Deck
        // material. Spending our starter before Main Phase would strand the pair.
        var f = new Fixture(2);
        f.Enemy(0, 59281922);
        var a = f.Add(first, L.Hand);
        var b = f.Add(second, L.Hand);
        var report = f.Add(C.Report, L.Hand);
        f.Add(C.CalledByTheGrave, L.Hand);
        f.Add(C.EffectVeiler, L.Hand);
        f.Add(C.HarpiesFeatherDuster, L.Hand);
        foreach (var phase in new[] { DuelPhase.Draw, DuelPhase.Standby, DuelPhase.Main1, DuelPhase.Main2 })
            Check(!ChainReport(f, report, phase) && !f.AI.HaveSelectedCards(),
                "Keep " + a.Name + " and " + b.Name + " through " + phase + " with Report in hand");
        DusterBeforeStarter(first, second, true);
        DusterBeforeStarter(first, second, false);
    }

    private static void DusterBeforeStarter(int first, int second, bool negate)
    {
        var f = new Fixture(2);
        if (negate)
        {
            f.Enemy(0, 70095154);
            var infinity = f.Enemy(1, 10443957);
            infinity.RawOverlays.Add(58069384);
            infinity.RawOverlays.Add(46659709);
        }
        // The set card is unknown on both boards.
        f.Duel.AddCard(L.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        var a = f.Add(first, L.Hand);
        var b = f.Add(second, L.Hand);
        var duster = f.Add(C.HarpiesFeatherDuster, L.Hand);
        var report = f.Add(C.Report, L.Hand);
        f.Add(C.CalledByTheGrave, L.Hand);
        f.Add(C.EffectVeiler, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in new[] { a, b }.Where(c => c.Level <= 4))
        {
            card.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
        }
        foreach (var card in new[] { a, b, report, duster })
        {
            if (card.IsCode(C.Raptor) || card == report && !negate && !b.IsCode(C.Partner)) continue;
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, 0));
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        Check(action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == duster,
            "Lead with Duster before " + a.Name + " and " + b.Name + (negate ? " against Infinity" : " against a lone set"));
        if (!negate) return;
        f.Move(duster, L.SpellZone);
        f.Link(duster);
        f.Link(f.Duel.Fields[1].MonsterZone[1]);
        f.Duel.Fields[1].MonsterZone[1].RawOverlays.Remove(46659709);
        Check(f.AI.OnSelectChain(new[] { report }, new[] { f.Desc(report, 0) }, new[] { false }, 0) == -1,
            "Keep Report through Infinity's response to Duster alongside " + a.Name + " and " + b.Name);
    }

    private static void DusterGuards()
    {
        foreach (var scenario in new[] { "later", "occupied", "public", "no starter", "no Daneen", "Droll", "two sets", "Selande" })
        {
            var f = new Fixture(scenario == "later" ? 4 : 2);
            if (scenario == "Droll") f.Droll();
            var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
            var duster = f.Add(C.HarpiesFeatherDuster, L.Hand);
            menu.ActivableIndexes.Add(0);
            menu.ActivableCards.Add(duster);
            menu.ActivableDescs.Add(f.Desc(duster, 0));
            if (scenario == "public") f.Enemy(2, 82732705, L.SpellZone);
            else f.Duel.AddCard(L.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
            if (scenario == "two sets") f.Duel.AddCard(L.SpellZone, 0, 1, 3, (int)CardPosition.FaceDownDefence);
            if (scenario == "occupied") f.Add(C.Squad);
            if (scenario == "no Daneen" || scenario == "Droll")
            {
                var misc = f.Add(C.Misc, L.Hand);
                menu.ActivableIndexes.Add(1);
                menu.ActivableCards.Add(misc);
                menu.ActivableDescs.Add(f.Desc(misc, 0));
                if (scenario == "no Daneen")
                    for (int i = 0; i < 3; i++) f.Add(C.Daneen, L.Grave);
            }
            else if (scenario != "no starter" && scenario != "two sets")
                menu.SummonableCards.Add(f.Add(scenario == "Selande" ? C.Selande : C.Raptor, L.Hand));
            var action = f.AI.OnSelectIdleCmd(menu);
            bool lead = action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == duster;
            Check(lead == (scenario == "two sets" || scenario == "Selande"),
                "Check Duster before committing a starter, " + scenario);
        }
    }

    private static void ReportTiming()
    {
        var f = new Fixture(4);
        f.Enemy(0, 59281922);
        f.Add(C.Raptor, L.Hand);
        var report = f.Add(C.Report, L.SpellZone);
        report.Position = (int)CardPosition.FaceDownDefence;
        f.Duel.Phase = DuelPhase.Standby;
        f.AI.OnNewPhase();
        f.Link(f.Enemy(0, 5318639, L.SpellZone)); // Mystical Space Typhoon
        f.Target(report);
        Check(f.AI.OnSelectChain(new[] { report }, new[] { f.Desc(report, 0) }, new[] { false }, 0) == 0,
            "Chain a targeted Report before it is destroyed in Standby");

        f = new Fixture(3, 1);
        f.Enemy(0, 59281922);
        f.Add(C.Misc, L.Hand);
        report = f.Add(C.Report, L.SpellZone);
        report.Position = (int)CardPosition.FaceDownDefence;
        Check(ChainReport(f, report, DuelPhase.Draw), "Keep opponent-turn Report available for VELOX");

        f = new Fixture(3, 1);
        f.Add(C.Squad);
        f.Add(C.Daneen, L.Hand);
        report = f.Add(C.Report, L.SpellZone);
        report.Position = (int)CardPosition.FaceDownDefence;
        f.Link(f.Enemy(0, C.HarpiesFeatherDuster, L.SpellZone));
        Check(f.Activate(report), "Escape Duster with Report using our own materials even without an opposing monster");

        f = new Fixture(2);
        f.Enemy(0, 59281922);
        var raptor = f.Add(C.Raptor, L.Hand);
        report = f.Add(C.Report, L.Hand);
        f.Normal(raptor);
        f.Ash(raptor);
        Check(f.Activate(report), "Recover with Report once Ash stops the Normal Summoned Oviraptor");

        f = new Fixture(2);
        f.Enemy(0, 70095154);
        f.Enemy(1, 59281922);
        f.Add(C.Raptor, L.Hand);
        f.Add(C.Misc, L.Hand);
        f.Add(C.Applied, L.Hand);
        report = f.Add(C.Report, L.Hand);
        Check(!ChainReport(f, report, DuelPhase.Draw) && !ChainReport(f, report, DuelPhase.Main1),
            "Wait for the idle menu before committing Report to the COMPREX setup");
        Check(f.Activate(report), "Prepare COMPREX with Report in Main Phase before Applied");
        f.Move(report, L.SpellZone);
        f.Resolve(report);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Velox), f.Extra(C.Comprex)).IsCode(C.Comprex),
            "Keep the COMPREX setup against two visible monsters");
        f.End();
    }

    private enum MondoWindow
    {
        Draw, Report, Twin, OtherTarget, AlreadyTargeted, Negated, LeftGrave,
        NoTarget, NoTribute, WrongEffect, OtherMonster, LaterLink, NonRitual
    }

    private static void CalledAgainstMondo(MondoWindow window)
    {
        // Case 50. Mondo pays its tribute after the activation snapshot.
        // Its #1 target is the Ritual, distinct from the card that paid cost.
        var f = new Fixture(2);
        var called = f.Add(C.CalledByTheGrave, L.Hand);
        var other = f.Enemy(0, SkullGuardian, L.Grave);
        var target = f.Enemy(0, window == MondoWindow.NonRitual ? C.Raptor : SkullGuardian, L.Grave);
        var mondo = f.Enemy(1, window == MondoWindow.OtherMonster ? C.Raptor : 73898890);
        if (window == MondoWindow.AlreadyTargeted || window == MondoWindow.OtherTarget)
        {
            f.Link(f.Add(C.LittleKnight, L.MonsterZone, 5));
            f.Target(window == MondoWindow.OtherTarget ? other : target);
        }
        else
        {
            f.Duel.Phase = DuelPhase.Draw;
            f.AI.OnNewPhase();
            if (window == MondoWindow.Report)
            {
                f.Add(C.Raptor, L.Hand);
                f.Link(f.Add(C.Report, L.SpellZone));
            }
        }
        f.Link(mondo, window == MondoWindow.WrongEffect ? 0 : 1);
        if (window != MondoWindow.NoTribute) f.Move(mondo, L.Grave);
        if (window != MondoWindow.NoTarget) f.Target(target);
        if (window == MondoWindow.Negated) f.Duel.NegatedChainIndexList.Add(f.Duel.CurrentChain.Count);
        if (window == MondoWindow.LeftGrave) f.Move(target, L.Removed);
        if (window == MondoWindow.LaterLink) f.Link(f.Enemy(0, C.Report, L.SpellZone));
        bool play = f.AI.OnSelectChain(new[] { called }, new[] { f.Desc(called, 0) }, new[] { false }, 0) == 0;
        if (window == MondoWindow.Draw || window == MondoWindow.Report ||
            window == MondoWindow.Twin || window == MondoWindow.OtherTarget)
        {
            var cards = window == MondoWindow.Twin ? new[] { target, other, mondo } : new[] { other, mondo, target };
            Check(play && f.Pick(HintMsg.Remove, cards) == target,
                "Called by banishes Mondo's exact Ritual target, window " + window);
        }
        else
            Check(!play && !f.AI.HaveSelectedCards(), "Decline stale or unrelated Mondo target, window " + window);
    }

    private enum SecondAppliedWindow
    {
        Live, AfterBattle, Exact, OneLeft, HandReport, NoReport, NoVelox, NoAllos, NoEvolved,
        Monster, Backrow, Daneen, FirstMain, ReportUsed
    }

    private static void SecondApplied(SecondAppliedWindow window)
    {
        // Case 186. The original Applied hit Selande and Daneen. A second
        // Daneen came from Misc and the last was sent by Squad.
        var f = new Fixture(window == SecondAppliedWindow.FirstMain ? 2 : 4);
        f.Bot.LifePoints = 5600;
        f.Duel.Fields[1].LifePoints = 7700;
        if (window == SecondAppliedWindow.AfterBattle) f.Duel.Phase = DuelPhase.Main2;
        if (window == SecondAppliedWindow.ReportUsed)
        {
            var oldReport = f.Add(C.Report, L.Grave);
            f.Resolve(oldReport, 1);
            f.Move(oldReport, L.Removed);
            f.End();
        }
        f.Add(C.Raptor, L.Grave);
        f.Add(C.Misc, L.Removed);
        f.Add(C.Applied, L.Grave);
        var applied = f.Add(C.Applied, L.Hand);
        f.Add(C.CalledByTheGrave, L.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        f.Add(C.EffectVeiler, L.Hand);
        f.Add(C.Selande, L.Grave);
        f.Add(C.Squad, L.Grave);
        f.Add(C.Daneen, L.Grave);
        f.Add(C.Daneen, L.Grave);
        if (window != SecondAppliedWindow.Daneen) f.Add(C.Daneen, L.Grave);
        if (window == SecondAppliedWindow.HandReport) f.Add(C.Report, L.Hand);
        else if (window != SecondAppliedWindow.NoReport)
            f.Add(C.Report, L.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        f.Add(C.AshBlossomJoyousSpring, L.Hand);
        if (window != SecondAppliedWindow.NoEvolved) f.Add(C.Evolved, L.MonsterZone, 1);
        if (window != SecondAppliedWindow.NoAllos) f.Add(C.Allos, L.MonsterZone, 2);
        if (window == SecondAppliedWindow.Monster) f.Enemy(0);
        if (window == SecondAppliedWindow.Backrow)
            f.Duel.AddCard(L.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        if (window == SecondAppliedWindow.NoVelox)
        {
            f.Add(C.Velox, L.Grave);
            f.Add(C.Velox, L.Grave);
        }
        // Four Dinosaurs remain among 27 cards. The first could be the
        // 24th card, which costs exactly 9600 LP. No deck order is assumed.
        if (window == SecondAppliedWindow.Live)
            Check(f.Bot.Deck.Count == 27 && f.Bot.GetCardCountInDeck(new[] { C.Daneen, C.Raptor, C.Misc }) == 4,
                "Case 186 has four remaining Dinosaurs in 27 cards");
        if (window == SecondAppliedWindow.Exact) f.Bot.LifePoints = 9600;
        if (window == SecondAppliedWindow.OneLeft) f.Bot.LifePoints = 9601;
        bool hold = window == SecondAppliedWindow.Live || window == SecondAppliedWindow.AfterBattle ||
            window == SecondAppliedWindow.Exact;
        Check(f.Activate(applied) != hold, "Evaluate the second Applied with a Report interruption, window " + window);
    }

    private static void AppliedAfterInfinity()
    {
        // Case 184. Infinity negates the first activation. The core offers a
        // second Applied and the two opposing monsters still need answering.
        var f = new Fixture(2);
        f.Enemy(0, 70095154);
        var infinity = f.Enemy(1, 10443957);
        infinity.RawOverlays.Add(58069384);
        infinity.RawOverlays.Add(46659709);
        var first = f.Add(C.Applied, L.SpellZone);
        var second = f.Add(C.Applied, L.Hand);
        f.Add(C.Partner, L.Hand);
        var misc = f.Add(C.Misc, L.Hand);
        f.Link(first);
        f.Resolve(infinity);
        infinity.RawOverlays.Remove(58069384);
        f.Duel.NegatedChainIndexList.Add(1);
        f.Move(first, L.Grave);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Resolve(misc);
        f.Move(misc, L.Grave);
        f.End();
        Check(f.Activate(second), "Use the second offered Applied after Infinity negates the first activation");
    }

    private enum LastPairWindow
    {
        Jet, Infinity, Attack, Paid, Stronger, Hand, Set, NoReport, NoVelox, LowLife, Spare,
        EmptyDolkka, DisabledDolkka, TurnOne
    }

    private static void LastFusionPair(LastPairWindow window)
    {
        // Cases 32 and 26. Dolkka is a Dragon. Trading the two Fusions
        // for I:P would strand Report unless another Dinosaur is available.
        var f = new Fixture(window == LastPairWindow.TurnOne ? 1 : 2);
        bool beforeBattle = window == LastPairWindow.Jet || window == LastPairWindow.Infinity ||
            window == LastPairWindow.Attack || window == LastPairWindow.Paid || window == LastPairWindow.Stronger;
        if (!beforeBattle && window != LastPairWindow.TurnOne) f.Duel.Phase = DuelPhase.Main2;
        f.Add(C.Wolf, L.MonsterZone, 6);
        var dolkka = f.Add(C.Dolkka);
        if (window != LastPairWindow.EmptyDolkka)
        {
            dolkka.RawOverlays.Add(C.Squad);
            dolkka.RawOverlays.Add(C.Raptor);
        }
        if (window == LastPairWindow.DisabledDolkka) f.Disable(dolkka);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 3);
        if (window == LastPairWindow.Paid)
        {
            f.Resolve(allos, 1);
            f.Target(f.Add(C.Daneen, L.Grave));
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        if (beforeBattle)
        {
            var blocker = f.Enemy(0, window == LastPairWindow.Infinity ? 10443957 : 88552992);
            if (window == LastPairWindow.Stronger) f.Observe(blocker, attack: allos.Attack + 100);
        }
        if (window == LastPairWindow.Jet || window == LastPairWindow.Infinity || window == LastPairWindow.Hand)
            f.Add(C.Report, L.Hand);
        else if (!beforeBattle && window != LastPairWindow.NoReport)
            f.Add(C.Report, L.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        if (window == LastPairWindow.Spare) f.Add(C.Misc, L.Hand);
        if (window == LastPairWindow.LowLife) f.Bot.LifePoints = 2000;
        if (window == LastPairWindow.NoVelox)
        {
            f.Add(C.Velox, L.Grave);
            f.Add(C.Velox, L.Grave);
        }
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = beforeBattle };
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        var action = f.AI.OnSelectIdleCmd(menu);
        if (window == LastPairWindow.Jet || window == LastPairWindow.Infinity || window == LastPairWindow.Attack)
            Check(action.Action == Cmd.ToBattlePhase && !f.AI.HaveSelectedCards(),
                "Attack before spending ALLOS for I:P, window " + window);
        else if (window == LastPairWindow.Hand || window == LastPairWindow.Set)
            Check(action.Action == Cmd.ToEndPhase && !f.AI.HaveSelectedCards(),
                "Keep Report live alongside loaded Dolkka after battle, window " + window);
        else
        {
            var pair = f.AI.OnSelectCard(new[] { dolkka, allos, evolved }, 2, 2, HintMsg.LinkMaterial, false);
            Check(action.Action == Cmd.SpSummon && pair.Contains(allos) && pair.Contains(evolved),
                "Keep the I:P option without sacrificing Dolkka, window " + window);
        }
    }

    private static void ReportWithoutStarter(int alternative)
    {
        // Case 422. With no starter or board breaker, Report can draw
        // Infinity's negate before Chairman tries to excavate.
        var f = new Fixture(2);
        f.Enemy(0, 70095154);
        var infinity = f.Enemy(1, 10443957);
        infinity.RawOverlays.Add(58069384);
        infinity.RawOverlays.Add(46659709);
        f.Duel.AddCard(L.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        var report = f.Add(C.Report, L.Hand);
        f.Add(C.Daneen, L.Hand);
        f.Add(C.CalledByTheGrave, L.Hand);
        f.Add(C.Chairman, L.Hand);
        f.Add(C.Chairman, L.Hand);
        var draw = f.Add(alternative, L.Hand);
        Check(ChainReport(f, report, DuelPhase.Draw) == (alternative == C.EffectVeiler),
            "Choose whether to draw Infinity's negate with Report after drawing " + draw.Name);
    }

    private static void ChairmanLead(int missing)
    {
        var f = new Fixture(2);
        f.Enemy(0, 70095154);
        var infinity = f.Enemy(1, 10443957);
        infinity.RawOverlays.Add(58069384);
        infinity.RawOverlays.Add(46659709);
        f.Duel.AddCard(L.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        var chairman = f.Add(C.Chairman, L.Hand);
        var duster = f.Add(C.HarpiesFeatherDuster, L.Hand);
        f.Add(C.CalledByTheGrave, L.Hand);
        f.Add(C.EffectVeiler, L.Hand);
        if (missing != C.Report) f.Add(C.Report, L.Hand);
        if (missing != C.Daneen) f.Add(C.Daneen, L.Hand);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in new[] { chairman, duster })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, 0));
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        Check(action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == (missing == 0 ? duster : chairman),
            missing == 0 ? "Draw Infinity's negate before Chairman with Report and Daneen available" :
            "Preserve the Chairman lead without " + NamedCard.Get(missing).Name);
    }

    private static ClientCard FirstActivation(Fixture f, params ClientCard[] cards)
    {
        return FirstActivation(f, f.Duel.Turn > 1, cards);
    }

    private static ClientCard FirstActivation(Fixture f, bool canBattle, params ClientCard[] cards)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = canBattle };
        foreach (var card in cards)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.Location == L.Grave ? 1 : 0));
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        return action.Action == Cmd.Activate ? menu.ActivableCards[action.Index] : null;
    }

    private enum PaidMiscWindow
    {
        Natural, Chairman, Partner, Disabled, Droll, NoSheep, NoPartner, NoEvolved, LostRaptor, Locked, Spent, Sweep
    }

    private static void PaidMiscBeforeApplied(PaidMiscWindow window)
    {
        // The Graveyard effect and the spell appear together in the idle
        // menu. Reserving Applied lets Sheep and Evolved revive together.
        var f = new Fixture(window == PaidMiscWindow.Sweep ? 2 : 1);
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Normal(raptor);
        f.Resolve(raptor);
        var misc = f.Add(C.Misc, L.Hand);
        f.End();
        f.Resolve(misc);
        f.Move(misc, L.Grave);
        f.End();
        if (window == PaidMiscWindow.Disabled) f.Disable(raptor);
        if (window == PaidMiscWindow.Droll) f.Droll();
        if (window == PaidMiscWindow.NoSheep) f.Add(C.Sheep, L.Grave);
        if (window == PaidMiscWindow.NoPartner)
            for (int i = 0; i < 3; i++) f.Add(C.Partner, L.Grave);
        if (window == PaidMiscWindow.NoEvolved)
            for (int i = 0; i < 2; i++) f.Add(C.Evolved, L.Removed);
        if (window == PaidMiscWindow.LostRaptor) f.Move(raptor, L.Grave);
        var partner = window == PaidMiscWindow.Partner || window == PaidMiscWindow.Chairman
            ? f.Add(C.Partner, L.Hand) : null;
        if (window == PaidMiscWindow.Chairman)
        {
            var chairman = f.Add(C.Chairman, L.Hand);
            Check(FirstActivation(f, partner, misc, chairman) == chairman,
                "Let Chairman find Applied before committing the paid Misc");
            f.Resolve(chairman);
            f.Move(chairman, L.Deck);
            f.End();
        }
        var applied = f.Add(C.Applied, L.Hand);
        if (window == PaidMiscWindow.Sweep)
        {
            f.Enemy(0, 70095154);
            f.Enemy(1, 59281922);
            f.Add(C.Daneen, L.Hand);
            var report = f.Add(C.Report, L.Hand);
            Check(FirstActivation(f, misc, applied, report) == report,
                "Set up COMPREX with Report before either excavation or recruitment");
            return;
        }
        if (window == PaidMiscWindow.Spent)
            f.Ash(misc, 1, () => f.Move(misc, L.Removed));
        if (window == PaidMiscWindow.Locked)
            f.Enemy(2, 30459350, L.SpellZone); // Imperial Iron Wall
        if (window == PaidMiscWindow.Spent || window == PaidMiscWindow.Locked)
        {
            Check(FirstActivation(f, applied) == applied, "Use Applied without a legal Misc activation, window " + window);
            return;
        }
        var first = partner == null ? FirstActivation(f, applied, misc) : FirstActivation(f, partner, applied, misc);
        bool recruit = window == PaidMiscWindow.Natural || window == PaidMiscWindow.Disabled || partner != null;
        Check(first == (recruit ? misc : applied), "Sequence paid Misc and Applied, window " + window);
        if (!recruit) return;
        f.AI.OnAnnounceNumber(new[] { 1 });
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.End();
        f.Resolve(daneen);
        f.Search(partner == null ? C.Partner : C.Squad, C.Squad, C.Selande, C.Partner);
    }

    private enum LoneAllosWindow
    {
        First, NoChairman, TwoChairmen, LostAllos, Misc, HandMisc, Raptor, Selande, Normal,
        SearchUsed, FusionUsed, Droll, Full, NoSquad, NoEvolved, Stronger, Hidden
    }

    private static void LoneAllos(LoneAllosWindow window)
    {
        // Case 366 and 386 have an unused Normal Summon after Infinity
        // negates Applied and the second copy makes ALLOS. A single
        // successful Applied can also leave the same pair on turn one.
        bool opening = window == LoneAllosWindow.First;
        var f = new Fixture(opening ? 1 : 2);
        f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = !opening };
        if (window == LoneAllosWindow.Normal)
        {
            var old = f.Add(C.Raptor, L.Hand);
            f.Normal(old);
            f.Move(old, L.Grave);
        }
        if (window == LoneAllosWindow.SearchUsed || window == LoneAllosWindow.FusionUsed)
        {
            var spent = f.Add(C.Daneen);
            f.Link(spent, window == LoneAllosWindow.SearchUsed ? 0 : 1);
            var imperm = f.Enemy(0, C.InfiniteImpermanence, L.SpellZone);
            f.Resolve(imperm);
            f.Target(spent);
            f.Duel.NegatedChainIndexList.Add(1);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            f.End();
            f.Move(imperm, L.Grave);
            f.Move(spent, L.Grave);
        }
        if (!opening)
        {
            var infinity = f.Enemy(0, 10443957);
            infinity.RawOverlays.Add(58069384);
            infinity.RawOverlays.Add(46659709);
            var first = f.Add(C.Applied, L.SpellZone);
            f.Link(first);
            f.Resolve(infinity);
            infinity.RawOverlays.Remove(58069384);
            f.Observe(infinity, attack: window == LoneAllosWindow.Stronger ? 2500 : 2300);
            f.Duel.NegatedChainIndexList.Add(1);
            f.Move(first, L.Grave);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            f.End();
        }
        if (window == LoneAllosWindow.Hidden)
            f.Duel.AddCard(L.MonsterZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        if (window == LoneAllosWindow.Misc)
        {
            var misc = f.Add(C.Misc, L.Hand);
            f.Resolve(misc);
            f.Move(misc, L.Grave);
            f.End();
        }
        if (window == LoneAllosWindow.HandMisc) f.Add(C.Misc, L.Hand);
        if (window == LoneAllosWindow.Raptor) f.Add(C.Raptor, L.Hand);
        if (window == LoneAllosWindow.Selande) f.Add(C.Selande, L.Hand);
        if (window == LoneAllosWindow.NoSquad)
            for (int i = 0; i < 3; i++) f.Add(C.Squad, L.Grave);
        if (window == LoneAllosWindow.NoEvolved)
            for (int i = 0; i < 2; i++) f.Add(C.Evolved, L.Removed);
        if (window == LoneAllosWindow.Full) f.Add(C.Partner);
        if (window == LoneAllosWindow.Droll) f.Droll();
        if (opening || window == LoneAllosWindow.TwoChairmen) f.Add(C.Chairman, L.Hand);
        if (window == LoneAllosWindow.TwoChairmen) f.Add(C.Chairman, L.Hand);
        if (opening || window == LoneAllosWindow.NoChairman) f.Add(C.Applied, L.Hand);
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        var selande = f.Add(C.Selande, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        // #2 is an ATK boost. It consumes neither the search nor the Fusion.
        f.Link(daneen, 2);
        if (window == LoneAllosWindow.LostAllos)
        {
            f.Resolve(f.Enemy(0, 82428674, L.SpellZone)); // Cybernetic Overflow
            f.Move(allos, L.Grave);
            f.AI.OnChainSolved(2);
        }
        else f.Observe(allos, attack: 3400);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        if (window == LoneAllosWindow.LostAllos)
        {
            Check(!f.AI.HaveSelectedCards() && f.AI.Executor.OnSelectCard(new[] { selande, daneen },
                1, 1, HintMsg.SpSummon, false) == null, "No stale ALLOS target after Overflow removes it");
            return;
        }
        bool recover = opening || window == LoneAllosWindow.NoChairman || window == LoneAllosWindow.TwoChairmen;
        bool revive = f.Activate(allos, 1);
        Check(revive == recover, "Check the lone ALLOS revival, window " + window);
        if (!recover) return;
        Check(revive && f.Pick(HintMsg.SpSummon, selande, daneen) == daneen,
            "Revive Daneen over the excavated Selande, window " + window);
        f.Resolve(allos, 1);
        f.Target(daneen);
        f.Move(daneen, L.MonsterZone, 1);
        f.End();
        f.Resolve(daneen);
        f.Search(C.Selande, C.Squad, C.Partner, C.Selande);
        var recruit = f.Add(C.Selande, L.Hand);
        f.Normal(recruit);
        f.Resolve(recruit);
        Check(f.Pick(HintMsg.SpSummon, f.Card(C.Daneen), f.Card(C.Squad)).IsCode(C.Squad),
            "Normal Selande to bring out Squad beside the revived Daneen");
        f.End();
    }

    private enum StoppedSelandeWindow
    {
        Ash, Disabled, NormalFree, Empty, Droll, NoSquad, SquadInHand, NoSheep,
        FirstAsh, FirstImperm, NoBattle, Later, AfterDuster
    }

    private static void PaidMiscWithSelande(StoppedSelandeWindow window)
    {
        // The same five cards in cases 605 and 606 can instead use the
        // original Applied first line on turn one, with no battle available.
        bool firstTurn = window == StoppedSelandeWindow.FirstAsh || window == StoppedSelandeWindow.FirstImperm;
        var f = new Fixture(firstTurn ? 1 : window == StoppedSelandeWindow.Later ? 4 : 2);
        if (window == StoppedSelandeWindow.AfterDuster) f.Add(C.HarpiesFeatherDuster, L.Grave);
        if (window == StoppedSelandeWindow.NormalFree) f.Add(C.Selande);
        else if (window != StoppedSelandeWindow.Empty)
        {
            var selande = f.Add(C.Selande, L.Hand);
            f.Normal(selande);
            if (window == StoppedSelandeWindow.Disabled || window == StoppedSelandeWindow.FirstImperm)
            {
                f.Link(selande);
                var imperm = f.Enemy(0, C.InfiniteImpermanence, L.SpellZone);
                f.Resolve(imperm);
                f.Target(selande);
                f.Disable(selande);
                f.Duel.NegatedChainIndexList.Add(1);
                f.AI.OnChainSolved(2);
                f.Duel.SolvingChainIndex = 1;
                f.End();
                f.Move(imperm, L.Grave);
            }
            else f.Ash(selande);
        }
        var dig = f.Add(C.Dig, L.SpellZone);
        f.Resolve(dig);
        var misc = f.Add(C.Misc, L.Hand);
        f.End();
        f.Move(dig, L.Grave);
        if (window == StoppedSelandeWindow.Droll) f.Droll();
        f.Resolve(misc);
        f.Move(misc, L.Grave);
        f.End();
        if (window == StoppedSelandeWindow.NoSquad)
            for (int i = 0; i < 3; i++) f.Add(C.Squad, L.Grave);
        if (window == StoppedSelandeWindow.NoSheep) f.Add(C.Sheep, L.Removed);
        var first = f.Add(C.Applied, L.Hand);
        var second = f.Add(C.Applied, L.Hand);
        var chairman = window == StoppedSelandeWindow.AfterDuster ? null : f.Add(C.Chairman, L.Hand);
        if (window == StoppedSelandeWindow.SquadInHand)
        {
            var squad = f.Add(C.Squad, L.Hand);
            Check(FirstActivation(f, first, second, misc, squad) == squad, "Keep a directly offered Squad ahead of Misc");
            return;
        }
        bool recruit = window == StoppedSelandeWindow.Ash || window == StoppedSelandeWindow.Disabled ||
            window == StoppedSelandeWindow.AfterDuster;
        bool canBattle = !firstTurn && window != StoppedSelandeWindow.NoBattle;
        var play = chairman == null ? FirstActivation(f, canBattle, first, second, misc)
            : FirstActivation(f, canBattle, chairman, first, second, misc);
        Check(recruit ? play == misc : play == first || play == second,
            "Sequence paid Misc with two Applied after Selande, window " + window);
        if (!recruit) return;
        f.AI.OnAnnounceNumber(new[] { 1 });
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.End();
        f.Resolve(daneen);
        f.Search(C.Squad, C.Partner, C.Squad, C.Chairman);
    }

    private enum DoubleStop
    {
        Dig, Hand, Grave, NoStarter, DigStopped, MiscStopped, Droll, IronWall, NoDaneen, NoEvolved,
        FusionSpent, LiveDaneen, LiveSquad, Converted, NoKnight, Later, NormalFree, DisabledSelande,
        Applied, Report, Partner, Chairman
    }

    private static void StopWithImperm(Fixture f, ClientCard card, int effect)
    {
        f.Link(card, effect);
        if (card.IsCode(C.Squad)) f.Target(card);
        var imperm = f.Enemy(0, C.InfiniteImpermanence, L.SpellZone);
        f.Resolve(imperm);
        f.Target(card);
        f.Disable(card);
        f.Duel.NegatedChainIndexList.Add(1);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Move(imperm, L.Grave);
    }

    private static void DoubleInterruption(DoubleStop window)
    {
        // Two Impermanences stopped Daneen's search and Squad's race
        // change. Daneen's Fusion is separately limited once per turn.
        var f = new Fixture(window == DoubleStop.Later ? 3 : 1);
        var dig = f.Add(C.Dig, L.Hand);
        var spare = f.Add(C.Raptor, L.Hand);
        f.Add(C.Raigeki, L.Hand);
        var squad = f.Add(C.Squad, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        if (window == DoubleStop.NormalFree) f.Move(selande, L.MonsterZone, 2);
        else f.Normal(selande, 2);
        if (window != DoubleStop.NormalFree) f.Resolve(selande);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        if (window != DoubleStop.NormalFree) f.End();
        if (window == DoubleStop.DisabledSelande) f.Disable(selande);
        if (window == DoubleStop.LiveDaneen) f.Ash(daneen);
        else StopWithImperm(f, daneen, window == DoubleStop.FusionSpent ? 1 : 0);
        f.Resolve(squad);
        f.Move(squad, L.MonsterZone, 3);
        f.End();
        if (window == DoubleStop.Converted) f.ChangeRace(squad);
        else if (window != DoubleStop.LiveSquad) StopWithImperm(f, squad, 1);

        if (window == DoubleStop.Droll) f.Droll();
        if (window == DoubleStop.IronWall) f.Enemy(1, 30459350, L.SpellZone);
        if (window == DoubleStop.NoDaneen)
            for (int i = 0; i < 2; i++) f.Add(C.Daneen, L.Grave);
        if (window == DoubleStop.NoEvolved)
            for (int i = 0; i < 2; i++) f.Add(C.Evolved, L.Removed);
        if (window == DoubleStop.NoKnight) f.Add(C.LittleKnight, L.Removed);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (int id in new[] { C.LittleKnight, C.Masquerena, C.Princess, C.Sheep })
        {
            if (id == C.LittleKnight && window == DoubleStop.NoKnight) continue;
            var link = f.Extra(id);
            link.ActionIndex[(int)Cmd.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(link);
        }
        bool noDig = window == DoubleStop.NoStarter || window == DoubleStop.DigStopped ||
            window == DoubleStop.MiscStopped || window == DoubleStop.NoKnight;
        if (noDig)
        {
            if (window == DoubleStop.DigStopped)
            {
                f.Move(dig, L.SpellZone);
                f.Ash(dig);
            }
            f.Move(dig, L.Grave);
        }
        if (window == DoubleStop.MiscStopped)
        {
            var stopped = f.Add(C.Misc, L.Grave);
            f.Ash(stopped, 1, () => f.Move(stopped, L.Removed));
        }
        if (window == DoubleStop.Report)
            f.Add(C.Report, L.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        ClientCard alternative = null;
        if (window == DoubleStop.Hand) alternative = f.Add(C.Misc, L.Hand);
        if (window == DoubleStop.Grave) alternative = f.Add(C.Misc, L.Grave);
        if (window == DoubleStop.Applied) alternative = f.Add(C.Applied, L.Hand);
        if (window == DoubleStop.Chairman) alternative = f.Add(C.Chairman, L.Hand);
        if (window == DoubleStop.Partner) alternative = f.Add(C.Partner, L.Hand);
        if (window == DoubleStop.LiveDaneen) alternative = daneen;
        if (window == DoubleStop.LiveSquad) alternative = squad;
        foreach (var card in new[] { noDig ? null : dig, window == DoubleStop.FusionSpent ? null : daneen, alternative })
        {
            if (card == null || menu.ActivableCards.Contains(card)) continue;
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.Location == L.Hand ? 0 : 1));
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        if (window == DoubleStop.Dig || alternative != null)
        {
            Check(action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == (alternative ?? dig),
                "Choose the productive action after interruption, window " + window);
            if (window == DoubleStop.Dig) FreshDaneen(f, dig, daneen, spare);
            return;
        }
        if (window == DoubleStop.Later || window == DoubleStop.Report || window == DoubleStop.NoKnight ||
            window == DoubleStop.NormalFree || window == DoubleStop.DisabledSelande ||
            window == DoubleStop.Converted)
        {
            Check(action.Action == Cmd.ToEndPhase && !f.AI.HaveSelectedCards(),
                "Do not force a second Daneen or I:P, window " + window);
            return;
        }
        var pair = f.AI.OnSelectCard(new[] { selande, squad, daneen }, 2, 2, HintMsg.LinkMaterial, false);
        Check(action.Action == Cmd.SpSummon && menu.SpecialSummonableCards[action.Index].IsCode(C.Masquerena) &&
            pair.Contains(squad) && pair.Contains(daneen), "Keep Selande beside I:P, window " + window);
    }

    private static void FreshDaneen(Fixture f, ClientCard dig, ClientCard stopped, ClientCard spare)
    {
        f.Move(dig, L.SpellZone);
        f.Resolve(dig);
        f.Search(C.Misc, C.Daneen, C.Raptor, C.Misc);
        f.Move(dig, L.Grave);
        var misc = f.Add(C.Misc, L.Hand);
        Check(f.AI.OnSelectChain(new[] { misc }, new[] { f.Desc(misc, 0) }, new[] { false }, 0) == 0,
            "Discard the searched Misc after both field effects are negated");
        f.Resolve(misc);
        f.Move(misc, L.Grave);
        f.End();
        Check(f.Activate(misc, 1) && f.AI.OnAnnounceNumber(new[] { 1 }) == 0,
            "Banish one Misc to recruit a new Daneen");
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var fresh = f.Add(C.Daneen);
        f.End();
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (var card in new[] { stopped, fresh })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, 1));
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        Check(action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == fresh,
            "Only the fresh copy can resolve the unused Daneen Fusion");
        f.Resolve(fresh, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Evolved)).IsCode(C.Evolved),
            "Take Evolved after the second Daneen arrives");
        var first = f.Pick(HintMsg.FusionMaterial, spare, fresh, stopped);
        var second = f.Pick(HintMsg.FusionMaterial, spare, first == fresh ? stopped : fresh);
        Check(first == fresh && second == stopped || first == stopped && second == fresh,
            "Fuse both field Daneens and leave Oviraptor in hand");
        f.End();
    }

    private static void MiscResponse(int opponent, bool firstPaid)
    {
        var f = new Fixture();
        var raptor = f.Add(C.Raptor);
        var spare = f.Add(C.Misc, L.Hand);
        if (firstPaid)
        {
            var first = f.Add(C.Misc, L.Hand);
            f.Link(first);
            f.Move(first, L.Grave);
        }
        bool trap = opponent == C.InfiniteImpermanence;
        var response = f.Enemy(0, opponent, trap ? L.SpellZone : L.Hand);
        f.Link(response);
        if (!trap) f.Move(response, L.Grave);
        if (opponent != 94145021) f.Target(raptor);
        int answer = f.AI.OnSelectChain(new[] { spare }, new[] { f.Desc(spare, 0) }, new[] { false }, 0);
        bool skip = opponent == 94145021 && firstPaid;
        Check(answer == (skip ? -1 : 0), "Check a second Misc against " + response.Name +
            (firstPaid ? " after paying the first" : " with no pending protection"));
    }

    private enum DrollPayoff { Raptor, Spare, Daneen, NoVelox, LowLife, Negated }

    private static void AppliedUnderDroll(DrollPayoff window)
    {
        // Cases 608 and 610. Applied used the second Oviraptor. The first
        // one remains alongside ALLOS after Selande is revived.
        var f = new Fixture();
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Normal(raptor);
        f.Resolve(raptor);
        var misc = f.Add(C.Misc, L.Hand);
        f.End();
        var spare = window == DrollPayoff.Spare ? f.Add(C.Misc, L.Hand) : null;
        f.Link(misc);
        f.Move(misc, L.Grave);
        var bird = f.Enemy(0, 94145021, L.Hand);
        f.Link(bird);
        f.Move(bird, L.Grave);
        if (window == DrollPayoff.Negated)
        {
            var called = f.Add(C.CalledByTheGrave, L.SpellZone);
            f.Resolve(called);
            f.Target(bird);
            f.Move(bird, L.Removed);
            f.Duel.NegatedChainIndexList.Add(2);
            f.AI.OnChainSolved(3);
            f.Move(called, L.Grave);
        }
        f.Duel.SolvingChainIndex = 2;
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        var selande = f.Add(C.Selande, L.Grave);
        var other = f.Add(window == DrollPayoff.Daneen ? C.Daneen : C.Raptor, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        if (window == DrollPayoff.Daneen)
        {
            f.Resolve(other, 2);
            f.Observe(allos, attack: 3400);
            f.End();
        }
        Check(f.Activate(allos, 1) && f.Pick(HintMsg.SpSummon, other, selande) == selande,
            "Revive Selande after Applied sent " + other.Name + ", window " + window);
        f.Resolve(allos, 1);
        f.Target(selande);
        f.Move(selande, L.MonsterZone, 1);
        f.End();
        if (window == DrollPayoff.Daneen)
        {
            Check(!f.Activate(misc, 1), "Keep Misc in the Graveyard when Applied already sent Daneen under Droll");
            return;
        }
        Check(f.Activate(misc, 1), "Recruit Daneen when Applied sent the spare Oviraptor, window " + window);
        f.AI.OnAnnounceNumber(new[] { 1 });
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var daneen = f.Add(C.Daneen, L.MonsterZone, 3);
        f.End();
        if (window == DrollPayoff.LowLife) f.Bot.LifePoints = 2000;
        f.Resolve(daneen, 1);
        var extra = new[] { f.Extra(C.Evolved), f.Extra(C.Allos), f.Extra(C.Velox), f.Extra(C.Comprex) }
            .Where(c => window != DrollPayoff.NoVelox || !c.IsCode(C.Velox)).ToArray();
        var fusion = f.Pick(HintMsg.SpSummon, extra);
        int expected = window == DrollPayoff.Negated ? C.Evolved :
            window == DrollPayoff.NoVelox || window == DrollPayoff.LowLife ? C.Allos : C.Velox;
        Check(fusion.IsCode(expected), "Choose " + NamedCard.Get(expected).Name + " beside ALLOS, window " + window);
        if (window != DrollPayoff.Spare && window != DrollPayoff.Raptor) return;
        var materials = new[] { allos, spare, raptor, selande, daneen }.Where(c => c != null).ToArray();
        var first = f.Pick(HintMsg.FusionMaterial, materials);
        var next = materials.Where(c => c != first && (first == selande || c == selande || c == allos)).ToArray();
        var second = f.Pick(HintMsg.FusionMaterial, next);
        Check(first == selande && second == daneen || first == daneen && second == selande,
            "Keep ALLOS, Oviraptor and any spare Misc when fusing VELOX, window " + window);
    }

    private static void ResolveImperm(Fixture f, int column, int hint)
    {
        var imperm = f.Enemy(column, C.InfiniteImpermanence, L.SpellZone);
        f.Resolve(imperm);
        f.Target(f.Add(C.Squad, L.MonsterZone, column == 2 ? 0 : column));
        if (hint != 0) f.AI.OnHintZone(1, hint);
        f.End();
        f.Move(imperm, L.Grave);
    }

    private static void SpellColumns()
    {
        // Case 704. The zone hint uses the full field bitmap. The executor
        // receives the local five-bit mask and the card ID may be absent.
        const uint center = 1024;
        const uint left = 512;
        const uint right = 2048;
        const uint outer = 4096;
        var f = new Fixture(2);
        ResolveImperm(f, 2, 1024);
        Check(f.AI.OnSelectPlace(0, 1, center | left) == left,
            "The public Imperm hint 1024 blocks the default center spell column");
        Check(f.AI.OnSelectPlace(C.Applied, 1, center | right) == right,
            "Place Applied away from the resolved Imperm");
        Check(f.AI.OnSelectPlace(C.Report, 1, center) == center,
            "Do not invent an unoffered spell column when only the blocked one is legal");
        Check(f.AI.OnSelectPlace(0, 1, (center | left) << 16) == center << 16,
            "Leave opposing spell placement unchanged");
        Check(f.AI.OnSelectPlace(C.Allos, 1, Zones.z2 | Zones.z4) == Zones.z2,
            "A blocked spell column does not change monster placement");
        Check(f.AI.Executor.OnSelectPlace(0, 0, L.FieldZone, Zones.FieldZone) == 0,
            "Keep the Field Zone outside the five spell columns");
        ResolveImperm(f, 1, 512);
        Check(f.AI.OnSelectPlace(C.Dig, 1, right | outer) == outer,
            "Mirror opposing column 1 to our column 3");
        Check(f.AI.OnSelectPlace(0, 1, center | right | outer) == outer,
            "Avoid both active Imperm columns using only the supplied placements");
        Check(f.AI.OnSelectPlace(0, 1, left | right) == left,
            "Keep our own column 1 legal after the opposing column 1 hint");
        Check(f.AI.OnSelectPlace(0, 1, center | right) == center,
            "Keep the ordinary fallback if every offered spell column is blocked");
        f.Turn(3, 1);
        Check(f.AI.OnSelectPlace(0, 1, center | left) == center,
            "Clear both spell restrictions at the start of the next turn");
        f = new Fixture(2);
        ResolveImperm(f, 3, 2048);
        Check(f.AI.OnSelectPlace(0, 1, left | outer) == outer,
            "Mirror opposing column 3 to our column 1");
        f = new Fixture(2);
        ResolveImperm(f, 2, 0);
        Check(f.AI.OnSelectPlace(C.Applied, 1, center | left) == center,
            "An Imperm without a column hint does not reserve a spell zone");
    }

    private static void OverlayDolkka(Fixture f, ClientCard first, ClientCard second)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Dolkka));
        var action = f.AI.OnSelectIdleCmd(menu);
        bool selected = f.AI.HaveSelectedCards();
        var pair = f.AI.OnSelectCard(new[] { second, first }, 2, 2, HintMsg.XyzMaterial, false);
        Check(action.Action == Cmd.SpSummon && selected && pair.Contains(first) && pair.Contains(second),
            "Overlay " + first.Name + " and " + second.Name + " for the offered Dolkka");
    }

    private enum MiscNormalWindow
    {
        Live, LastSlot, Unchanged, FaceDown, NoAllos, NoExtra, Established, ReadyPair,
        NormalUsed, FirstMain, Later, Raptor
    }

    private static void MiscNormalForDolkka(MiscNormalWindow window)
    {
        // After battle the remaining Misc can still be Normal Summoned.
        // Its Level and race are unchanged after Called by resolves.
        var f = new Fixture(window == MiscNormalWindow.Later ? 4 : 2);
        f.Add(C.Report, L.Grave);
        f.Add(C.Raigeki, L.Grave);
        var other = f.Add(C.Misc, L.Hand);
        f.Link(other);
        f.Move(other, L.Grave);
        var called = f.Enemy(0, C.CalledByTheGrave, L.SpellZone);
        f.Resolve(called);
        f.Target(other);
        f.Move(other, L.Removed);
        f.Duel.NegatedChainIndexList.Add(1);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Move(called, L.Grave);
        f.Enemy(2, 69540484, L.SpellZone);
        var squad = f.Add(C.Squad, L.Hand);
        if (window == MiscNormalWindow.NormalUsed) f.Normal(squad);
        else f.Move(squad, L.MonsterZone);
        if (window != MiscNormalWindow.NoAllos) f.Add(C.Allos, L.MonsterZone, 2);
        var misc = f.Add(C.Misc, L.Hand);
        if (window != MiscNormalWindow.Unchanged)
        {
            f.Resolve(squad, 1);
            f.Target(squad);
            f.ChangeRace(squad);
            f.Add(C.Daneen, L.Grave);
            f.End();
        }
        if (window == MiscNormalWindow.FaceDown) squad.Position = (int)CardPosition.FaceDownDefence;
        if (window == MiscNormalWindow.Established) f.Add(C.Dolkka, L.MonsterZone, 3);
        if (window == MiscNormalWindow.ReadyPair) f.Add(C.Raptor, L.MonsterZone, 3);
        if (window == MiscNormalWindow.LastSlot)
        {
            f.Add(C.Partner, L.MonsterZone, 3);
            f.Add(C.Evolved, L.MonsterZone, 4);
        }
        if (window == MiscNormalWindow.NoExtra)
            for (int i = 0; i < 2; i++) f.Add(C.Dolkka, L.Removed);
        if (window != MiscNormalWindow.FirstMain) f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = window == MiscNormalWindow.FirstMain };
        if (window != MiscNormalWindow.NormalUsed)
        {
            menu.SummonableCards.Add(misc);
            menu.MonsterSetableCards.Add(misc);
        }
        if (window == MiscNormalWindow.Raptor)
        {
            var raptor = f.Add(C.Raptor, L.Hand);
            raptor.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(raptor);
        }
        if (window != MiscNormalWindow.FaceDown && window != MiscNormalWindow.NoAllos)
        {
            menu.SpecialSummonableCards.Add(f.Extra(C.LittleKnight));
            menu.SpecialSummonableCards.Add(f.Extra(C.Sheep));
        }
        if (window == MiscNormalWindow.ReadyPair)
        {
            var dolkka = f.Extra(C.Dolkka);
            dolkka.ActionIndex[(int)Cmd.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(dolkka);
        }
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(misc);
        menu.ActivableDescs.Add(f.Desc(misc, 0));
        var play = f.AI.OnSelectIdleCmd(menu);
        if (window == MiscNormalWindow.ReadyPair)
        {
            Check(play.Action == Cmd.SpSummon && menu.SpecialSummonableCards[play.Index].IsCode(C.Dolkka),
                "Make an already offered Dolkka without spending the Normal Summon");
            return;
        }
        if (window == MiscNormalWindow.Raptor)
        {
            Check(play.Action == Cmd.Summon && menu.SummonableCards[play.Index].IsCode(C.Raptor),
                "Keep a live Oviraptor search ahead of the spare Misc Normal Summon");
            return;
        }
        bool overlay = window == MiscNormalWindow.Live || window == MiscNormalWindow.LastSlot;
        Check((play.Action == Cmd.Summon && menu.SummonableCards[play.Index] == misc) == overlay,
            "Normal Misc beside a converted Squad after battle, window " + window);
        if (!overlay) return;
        f.Normal(misc, 1);
        OverlayDolkka(f, squad, misc);
    }

    private enum AllosRankWindow
    {
        Live, Reversed, HandReport, NoExtra, NoRaptor, NoEvolved, NoReport, Established,
        NotOffered, FirstMain, Later, Search
    }

    private static void ReviveForDolkka(AllosRankWindow window)
    {
        // Of five offered targets, only the face-up banished Misc is a
        // Level 4 Dinosaur. Squad has its printed race in the Graveyard.
        var f = new Fixture(window == AllosRankWindow.Later ? 4 : 2);
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Normal(raptor, 2);
        var allos = f.Add(C.Allos, L.MonsterZone, 3);
        var second = f.Add(C.Daneen, L.Grave);
        var partner = f.Add(C.Partner, L.Grave);
        f.Add(C.Applied, L.Grave);
        var misc = f.Add(C.Misc, L.Grave);
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var daneen = f.Add(C.Daneen);
        f.End();
        f.Resolve(daneen);
        f.Add(C.Partner, L.Hand);
        f.End();
        var squad = f.Add(C.Squad, L.MonsterZone, 4);
        f.ChangeRace(squad);
        f.Resolve(daneen, 1);
        f.Move(daneen, L.Grave);
        f.Move(squad, L.Grave);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 1);
        f.End();
        var selande = window == AllosRankWindow.Search ? f.Add(C.Selande, L.Grave) : null;
        if (window == AllosRankWindow.HandReport) f.Add(C.Report, L.Hand);
        else if (selande == null && window != AllosRankWindow.NoReport)
            f.Add(C.Report, L.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        if (window == AllosRankWindow.NoRaptor) f.Move(raptor, L.Hand);
        if (window == AllosRankWindow.NoEvolved) f.Move(evolved, L.Extra);
        if (window == AllosRankWindow.NotOffered) misc.Position = (int)CardPosition.FaceDownDefence;
        if (window == AllosRankWindow.Established) f.Add(C.Dolkka, L.MonsterZone, 4);
        if (window == AllosRankWindow.NoExtra)
            for (int i = 0; i < 2; i++) f.Add(C.Dolkka, L.Removed);
        f.Enemy(2, 73542331);
        f.Enemy(5, 71832012, L.SpellZone);
        if (window != AllosRankWindow.FirstMain) f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        bool activate = f.Activate(allos, 1);
        if (window == AllosRankWindow.FirstMain)
        {
            Check(!activate, "Keep the ALLOS attack before Main Phase 2");
            return;
        }
        var targets = new[] { squad, daneen, partner, second, misc, selande }
            .Where(c => c != null && (window != AllosRankWindow.NotOffered || c != misc)).ToArray();
        if (window == AllosRankWindow.Reversed) Array.Reverse(targets);
        var picked = f.Pick(HintMsg.SpSummon, targets);
        bool overlay = window == AllosRankWindow.Live || window == AllosRankWindow.Reversed ||
            window == AllosRankWindow.HandReport;
        Check(activate && (overlay ? picked == misc : selande != null ? picked == selande : picked.IsCode(C.Daneen)),
            "Choose a legal ALLOS revival without Wolf after battle, window " + window);
        if (!overlay) return;
        f.Resolve(allos, 1);
        f.Target(misc);
        f.Move(misc, L.MonsterZone, 0);
        f.End();
        OverlayDolkka(f, raptor, misc);
    }

    private enum PartnerSlot
    {
        Live, AfterBattle, BeforeNibiru, TwoSlots, NoActivation, Disabled, Attacked,
        NoReport, FaceDownMisc, NoDolkka, Empty, Weaker, Hidden, Later, NoBattle
    }

    private static void PreserveLastSlot(PartnerSlot window)
    {
        // Case 826. Evolved has finished searching. Only after Nibiru
        // actually resolves does its Token occupy the fourth main zone.
        var f = new Fixture(window == PartnerSlot.Later ? 4 : 2);
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Normal(raptor, 2);
        var allos = f.Add(C.Allos, L.MonsterZone, 3);
        f.Add(C.Evolved, L.MonsterZone, 1);
        var misc = f.Add(C.Misc, L.Removed);
        var selande = f.Add(C.Selande, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var partner = f.Add(C.Partner, L.Hand);
        if (window != PartnerSlot.BeforeNibiru && window != PartnerSlot.TwoSlots)
        {
            var token = f.Card(27204312, L.MonsterZone);
            f.Duel.AddCard(L.MonsterZone, token, 0, 0, (int)CardPosition.FaceUpDefence, token.RawId);
        }
        if (window == PartnerSlot.BeforeNibiru)
            f.Enemy(0, 73542331).Position = (int)CardPosition.FaceUpDefence;
        else if (window == PartnerSlot.Hidden)
            f.Duel.AddCard(L.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        else if (window != PartnerSlot.Empty)
            f.Enemy(0, window == PartnerSlot.Weaker ? C.Raptor : 27204311);

        bool main2 = window == PartnerSlot.AfterBattle || window == PartnerSlot.Attacked;
        if (main2)
        {
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
            f.Add(C.Report, L.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        }
        else if (window != PartnerSlot.NoReport) f.Add(C.Report, L.Hand);
        if (window == PartnerSlot.Disabled) f.Disable(allos);
        if (window == PartnerSlot.Attacked) allos.Attacked = true;
        if (window == PartnerSlot.FaceDownMisc) misc.Position = (int)CardPosition.FaceDownDefence;
        if (window == PartnerSlot.NoDolkka)
            for (int i = 0; i < 2; i++) f.Add(C.Dolkka, L.Removed);

        var menu = f.Duel.MainPhase = new MainPhase
        {
            CanEndPhase = true,
            CanBattlePhase = !main2 && window != PartnerSlot.NoBattle
        };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(partner);
        menu.ActivableDescs.Add(f.Desc(partner, 0));
        if (window != PartnerSlot.NoActivation && !allos.Attacked)
        {
            menu.ActivableIndexes.Add(1);
            menu.ActivableCards.Add(allos);
            menu.ActivableDescs.Add(f.Desc(allos, 1));
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        if (window == PartnerSlot.Live)
        {
            Check(play.Action == Cmd.ToBattlePhase && !f.AI.HaveSelectedCards(),
                "Keep Partner in hand and reserve the last main zone after Nibiru resolves");
            return;
        }
        var chosen = play.Action == Cmd.Activate ? menu.ActivableCards[play.Index] : null;
        if (window != PartnerSlot.AfterBattle)
        {
            Check(chosen == partner, "Allow Partner without a reason to save the last zone, window " + window);
            return;
        }
        Check(chosen == allos && f.Pick(HintMsg.SpSummon, selande, daneen, misc) == misc,
            "Use the last zone for banished Misc beside Oviraptor after battle");
        f.Resolve(allos, 1);
        f.Target(misc);
        f.Move(misc, L.MonsterZone, 4);
        f.End();
        OverlayDolkka(f, raptor, misc);
    }

    private enum EarlyRank
    {
        Live, Healthy, FirstSeat, NoNormal, Unconverted, NoOffer, OneEnemy, DisabledEnemy,
        NormalEnemy, NoMiscOffer, Locked, NoApplied, LowLife, Main2, Later
    }

    private static void DolkkaBeforeApplied(EarlyRank window)
    {
        // Case 902. Chixiao stopped Oviraptor, then Squad changed its own
        // race and sent Misc to the Graveyard. Both starters are still live.
        bool first = window == EarlyRank.FirstSeat;
        var f = new Fixture(first ? 1 : window == EarlyRank.Later ? 4 : 2);
        f.Bot.LifePoints = window == EarlyRank.LowLife ? 3200 : 6800;
        var raptor = f.Add(C.Raptor, L.Hand);
        if (window == EarlyRank.NoNormal) f.Move(raptor, L.MonsterZone, 2);
        else f.Normal(raptor, 2);
        if (!first && window != EarlyRank.Healthy) f.Disable(raptor);
        var squad = f.Add(C.Squad, L.MonsterZone, 1);
        if (window != EarlyRank.Unconverted) f.ChangeRace(squad);
        var misc = f.Add(C.Misc, L.Grave);
        ClientCard chengying = null, applied = null, partner = null, chairman = null, dig = null, other = null;
        if (first)
        {
            // First-seat control 186. The pair is healthy and a second
            // Misc is in the Graveyard. Recruit Daneen before committing it.
            f.Add(C.EffectVeiler, L.Hand);
            f.Add(C.CalledByTheGrave, L.Grave);
            dig = f.Add(C.Dig, L.Hand);
            other = f.Add(C.Misc, L.Grave);
        }
        else
        {
            chengying = f.Enemy(1, 96633955);
            chengying.Position = (int)CardPosition.FaceUpDefence;
            if (window != EarlyRank.OneEnemy)
            {
                var second = f.Enemy(2, window == EarlyRank.NormalEnemy ? 89631139 : 69248256);
                if (window == EarlyRank.DisabledEnemy) f.Disable(second);
            }
            if (window == EarlyRank.Locked) f.Enemy(2, 30459350, L.SpellZone);
            if (window != EarlyRank.NoApplied) applied = f.Add(C.Applied, L.Hand);
            partner = f.Add(C.Partner, L.Hand);
            if (applied != null) chairman = f.Add(C.Chairman, L.Hand);
            f.Add(C.AshBlossomJoyousSpring, L.Hand);
        }
        if (window == EarlyRank.Main2)
        {
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
        }
        var menu = f.Duel.MainPhase = new MainPhase
        {
            CanEndPhase = true,
            CanBattlePhase = !first && window != EarlyRank.Main2
        };
        menu.SpecialSummonableCards.Add(f.Extra(C.LittleKnight));
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        if (window != EarlyRank.NoOffer && window != EarlyRank.Unconverted)
            foreach (var rank in f.Bot.ExtraDeck.Where(c => c.IsCode(C.Dolkka)))
                menu.SpecialSummonableCards.Add(rank);
        menu.SpecialSummonableCards.Add(f.Extra(C.Sheep));
        for (int i = 0; i < menu.SpecialSummonableCards.Count; i++)
            menu.SpecialSummonableCards[i].ActionIndex[(int)Cmd.SpSummon] = i;
        bool offerMisc = window != EarlyRank.NoMiscOffer && window != EarlyRank.Locked;
        foreach (var card in new[] { dig, applied, partner, chairman, raptor, offerMisc ? misc : null, other })
        {
            if (card == null || card == raptor && window == EarlyRank.Unconverted) continue;
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.Location == L.Hand ? 0 : 1));
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        if (window != EarlyRank.Live)
        {
            var chosen = play.Action == Cmd.Activate ? menu.ActivableCards[play.Index] : null;
            bool recruit = first || window == EarlyRank.NoApplied || window == EarlyRank.LowLife;
            Check(recruit ? chosen == misc || first && chosen == other : chosen == applied,
                "Keep the available starter ahead of Dolkka, window " + window);
            return;
        }
        bool selected = play.Action == Cmd.SpSummon && menu.SpecialSummonableCards[play.Index].IsCode(C.Dolkka) &&
            f.AI.HaveSelectedCards();
        var pair = f.AI.OnSelectCard(new[] { squad, raptor }, 2, 2, HintMsg.XyzMaterial, false);
        Check(selected && pair.Contains(raptor) && pair.Contains(squad),
            "Overlay stopped Oviraptor and converted Squad before Applied under two active threats");

        // The later banish is public only after the opposing response.
        f.Duel.RemoveCard(L.MonsterZone, raptor, 0, raptor.Sequence);
        f.Duel.RemoveCard(L.MonsterZone, squad, 0, squad.Sequence);
        var dolkka = f.Add(C.Dolkka, L.MonsterZone, 2);
        dolkka.RawOverlays.Add(C.Raptor);
        dolkka.RawOverlays.Add(C.Squad);
        Check(FirstActivation(f, applied, misc, partner) == applied, "Resume Applied with Dolkka loaded");
        f.Move(applied, L.SpellZone);
        f.Resolve(applied);
        f.Add(C.Selande, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        f.Add(C.Allos, L.MonsterZone, 3);
        f.End();
        f.Move(applied, L.Grave);
        f.Link(daneen, 2);
        var called = f.Enemy(4, C.CalledByTheGrave, L.SpellZone);
        f.Resolve(called);
        f.Target(daneen);
        f.Move(daneen, L.Removed);
        f.Duel.NegatedChainIndexList.Add(1);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Move(called, L.Grave);
        f.Link(chengying);
        Check(f.AI.OnSelectChain(new[] { dolkka }, new[] { f.Desc(dolkka, 0) }, new[] { false }, 0) == 0,
            "Use the offered Dolkka negate against Chengying after Daneen is banished");
    }

    private enum WolfResponseWindow
    {
        Village, WithReport, LastMaterial, Meluseek, Friendly, NoDolkka, Spent, DisabledDolkka,
        DisabledSource, NegatedLink, LeftField, Grave, Spell, NewerSpell
    }

    private static void WolfBeforeDolkka(WolfResponseWindow window)
    {
        // Wolf points to the opposing zone 1 from zone 6. Its optional
        // recovery and Dolkka's Quick Effect arrive in separate prompts.
        var f = window == WolfResponseWindow.Friendly ? new Fixture() : new Fixture(2, 1);
        var wolf = f.Add(C.Wolf, L.MonsterZone, 6);
        f.Add(C.Allos, L.MonsterZone, 2);
        var dolkka = window == WolfResponseWindow.NoDolkka ? null : f.Add(C.Dolkka, L.MonsterZone, 1);
        if (dolkka != null && window != WolfResponseWindow.Spent)
        {
            dolkka.RawOverlays.Add(C.Misc);
            if (window != WolfResponseWindow.LastMaterial) dolkka.RawOverlays.Add(C.Misc);
        }
        if (window == WolfResponseWindow.DisabledDolkka) f.Disable(dolkka);
        var princess = f.Add(C.Princess, L.Grave);
        var recovery = f.Add(window == WolfResponseWindow.Meluseek ? C.Misc : C.Selande, L.Grave);
        ClientCard report = null;
        if (window == WolfResponseWindow.Village || window == WolfResponseWindow.WithReport)
        {
            report = f.Add(C.Report, L.SpellZone, 2);
            report.Position = (int)CardPosition.FaceDownDefence;
            if (window == WolfResponseWindow.Village) f.Enemy(5, 68462976, L.SpellZone);
        }
        if (window == WolfResponseWindow.Meluseek)
        {
            // Case 913. Meluseek has no on-summon activation.
            f.Enemy(1, 25533642);
        }
        else if (window == WolfResponseWindow.Friendly)
        {
            var selande = f.Add(C.Selande, L.Hand);
            f.Normal(selande, 3);
            f.Link(selande);
        }
        else if (window == WolfResponseWindow.Grave)
        {
            f.Enemy(1, C.Masquerena);
            f.Link(f.Enemy(0, 25533642, L.Grave), 1);
        }
        else if (window == WolfResponseWindow.Spell || window == WolfResponseWindow.NewerSpell)
        {
            var blizzard = f.Enemy(1, 22835145);
            if (window == WolfResponseWindow.NewerSpell)
            {
                f.Link(blizzard);
                f.Target(f.Enemy(0, 49003716, L.Grave));
            }
            f.Link(f.Enemy(0, 91351370, L.SpellZone)); // Black Whirlwind
        }
        else
        {
            var source = f.Enemy(1, window == WolfResponseWindow.LastMaterial ? C.Raptor : 53143898);
            f.Link(source);
            if (window == WolfResponseWindow.DisabledSource) f.Disable(source);
            if (window == WolfResponseWindow.NegatedLink) f.Duel.NegatedChainIndexList.Add(1);
            if (window == WolfResponseWindow.LeftField)
            {
                f.Move(source, L.Grave);
                f.Enemy(1, 53143898);
            }
        }
        int answer = f.AI.OnSelectChain(new[] { wolf }, new[] { f.Desc(wolf, 0) }, new[] { false }, 0);
        bool defer = window == WolfResponseWindow.Village || window == WolfResponseWindow.WithReport ||
            window == WolfResponseWindow.LastMaterial;
        Check(answer == (defer ? -1 : 0) && !f.AI.HaveSelectedCards(),
            "Keep Wolf recovery unless it blocks a live Dolkka response, window " + window);
        if (window == WolfResponseWindow.Meluseek)
        {
            f.Resolve(wolf);
            Check(f.Pick(HintMsg.AddToHand, princess, recovery) == recovery,
                "Recover Misc with Wolf after Meluseek enters the linked zone");
        }
        if (!defer) return;
        // Cases 911 and 915. The original opponent link is still last.
        // Secret Village prevents the Report offer in the first case.
        var options = window == WolfResponseWindow.WithReport ? new[] { report, dolkka } : new[] { dolkka };
        int response = f.AI.OnSelectChain(options, options.Select(c => f.Desc(c, 0)).ToArray(),
            new bool[options.Length], 0);
        Check(response >= 0 && options[response] == dolkka,
            "Take the fresh Dolkka offer before spending Report, window " + window);
    }

    private enum PartnerRevival
    {
        Cleared, Reverse, NoOffer, NoReport, HandDino, FieldDino, LowLife, Sheep796, Evolved816
    }

    private static void PartnerAfterClear(PartnerRevival window)
    {
        // Case 836. Squad sent an unused Oviraptor to the Graveyard.
        // After Nibiru, the revived Dinosaur can fuel Report even if
        // Oviraptor's search is negated.
        bool sheep = window == PartnerRevival.Sheep796;
        bool evolved = window == PartnerRevival.Evolved816;
        var f = new Fixture();
        f.Bot.LifePoints = window == PartnerRevival.LowLife ? 2000 : sheep ? 6800 : evolved ? 5200 : 4800;
        var normal = f.Add(evolved ? C.Raptor : C.Selande, L.Hand);
        f.Normal(normal, 2);
        if (!sheep) f.Disable(normal);
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        var misc = f.Add(C.Misc, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 4);
        f.End();
        f.Move(applied, L.Grave);
        f.Link(misc, 1);
        f.Move(misc, L.Removed);
        f.Duel.SolvingChainIndex = 1;
        var daneen = f.Add(C.Daneen);
        f.End();
        f.Resolve(daneen, 1);
        f.Move(daneen, L.Grave);
        var squad = f.Add(C.Squad, L.Grave);
        f.Add(C.Evolved, evolved ? L.MonsterZone : L.Grave, 3);
        f.End();
        if (!evolved) f.Move(normal, L.Grave);
        var selande = evolved ? f.Add(C.Selande, L.Grave) : normal;
        var raptor = sheep ? null : f.Add(C.Raptor, L.Grave);
        var chairman = sheep || evolved ? null : f.Add(C.Chairman, L.Grave);
        if (window != PartnerRevival.NoReport) f.Add(C.Report, L.Hand);
        if (sheep) f.Add(C.Sheep, L.MonsterZone, 6);
        else if (!evolved)
        {
            if (window != PartnerRevival.FieldDino) f.Move(allos, L.Grave);
            var token = f.Card(27204312, L.MonsterZone);
            f.Duel.AddCard(L.MonsterZone, token, 0, 2, (int)CardPosition.FaceUpDefence, token.RawId);
            f.Enemy(0, 27204311);
        }
        var spare = sheep || window == PartnerRevival.HandDino ? f.Add(C.Misc, L.Hand)
            : evolved ? f.Add(C.Daneen, L.Hand) : null;
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        if (evolved) Check(f.Pick(HintMsg.SpSummon, spare, partner) == partner,
            "Partner's separate hand effect still summons itself before Daneen");
        f.Move(partner, L.MonsterZone, 1);
        f.End();
        if (sheep) f.Link(f.Bot.MonsterZone[6]);
        f.Resolve(partner, 1);
        var offered = new[] { spare, selande, squad, daneen, chairman, raptor, misc }
            .Where(c => c != null && (window != PartnerRevival.NoOffer || c != raptor)).ToArray();
        if (window == PartnerRevival.Reverse) Array.Reverse(offered);
        var expected = window == PartnerRevival.Cleared || window == PartnerRevival.Reverse ? raptor
            : evolved ? daneen : selande;
        Check(f.Pick(HintMsg.SpSummon, offered) == expected,
            "Partner revives " + expected.Name + " with the available Report materials, window " + window);
    }

    private enum AfterMasquerena
    {
        Live, Reverse, NoLink, ActiveRaptor, NoSpare, NoReport, NoDeckMaterial,
        LowLife, FaceDown, Omitted, NoDolkka
    }

    private static void AllosAfterMasquerena(AfterMasquerena window)
    {
        // Case 816, prompt 75. Partner already revived Daneen for I:P.
        // The Graveyard Oviraptor is distinct from the disabled field copy.
        var f = new Fixture();
        f.Bot.LifePoints = window == AfterMasquerena.LowLife ? 2000 : 5200;
        var raptor = f.Add(C.Raptor, L.Hand);
        f.Normal(raptor, 2);
        if (window != AfterMasquerena.ActiveRaptor) f.Disable(raptor);
        var allos = f.Add(C.Allos, L.MonsterZone, 1);
        f.Add(C.Evolved, L.MonsterZone, 3);
        if (window != AfterMasquerena.NoLink) f.Add(C.Masquerena, L.MonsterZone, 6);
        if (window != AfterMasquerena.NoReport) f.Add(C.Report, L.Hand);
        if (window != AfterMasquerena.NoSpare) f.Add(C.Daneen, L.Hand);
        f.Add(C.AshBlossomJoyousSpring, L.Hand);
        var selande = f.Add(C.Selande, L.Grave);
        var other = f.Add(C.Raptor, L.Grave);
        var squad = f.Add(C.Squad, L.Grave);
        var partner = f.Add(C.Partner, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var misc = f.Add(C.Misc, L.Removed);
        if (window == AfterMasquerena.NoDeckMaterial)
        {
            f.Add(C.Chairman, L.Hand);
            foreach (int id in new[] { C.Selande, C.Squad, C.Partner, C.Chairman })
                for (int copies = f.Bot.GetCardCountInDeck(id); copies > 0; copies--) f.Add(id, L.Removed);
        }
        if (window == AfterMasquerena.NoDolkka)
            for (int i = 0; i < 2; i++) f.Add(C.Dolkka, L.Removed);
        if (window == AfterMasquerena.FaceDown) misc.Position = (int)CardPosition.FaceDownDefence;
        var offered = new[] { daneen, partner, squad, other, selande, misc }
            .Where(c => c.IsFaceup() && (c != misc || window != AfterMasquerena.Omitted)).ToArray();
        if (window == AfterMasquerena.Reverse) Array.Reverse(offered);
        bool overlay = window == AfterMasquerena.Live || window == AfterMasquerena.Reverse;
        bool activate = f.Activate(allos, 1);
        var target = f.Pick(HintMsg.SpSummon, offered);
        Check(activate && target == (overlay ? misc : selande), "ALLOS after I:P, window " + window);
        if (window != AfterMasquerena.Live) return;
        // Exercise the overlay independently, even when comparing a policy that chose Selande.
        f.Resolve(allos, 1);
        f.Target(misc);
        f.Move(misc, L.MonsterZone, 0);
        f.End();
        OverlayDolkka(f, raptor, misc);
    }

    private enum SecondAllos
    {
        Live, Reverse, Split, HandFirst, Exact, Short, AlreadyEnough, EvolvedEnough, OneOver, First, Later,
        Main2, NoBattle, Spent, NoSpare, Backrow, Blocker, NoOffer, OtherDinosaur, Defence, MissingPartner, NoConversion, PartnerUsed
    }

    private static void KeepSquadAttacking(SecondAllos window)
    {
        var f = new Fixture(window == SecondAllos.First ? 1 : window == SecondAllos.Later ? 4 : 2);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = window != SecondAllos.NoBattle };
        if (window == SecondAllos.Main2) f.Duel.Phase = DuelPhase.Main2;
        if (window == SecondAllos.Backrow) f.Enemy(1, C.InfiniteImpermanence, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (window == SecondAllos.Blocker) f.Enemy(2);
        f.Duel.Fields[1].LifePoints = window == SecondAllos.Exact ? 9400 : window == SecondAllos.Short ? 9401 :
            window == SecondAllos.AlreadyEnough ? 6800 : window == SecondAllos.EvolvedEnough ? 7700 :
            window == SecondAllos.OneOver ? 7701 : 8000;
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande, 2);
        f.Ash(selande);
        var squad = f.Add(C.Squad, L.MonsterZone, 1);
        if (window != SecondAllos.NoConversion) f.ChangeRace(squad);
        if (window == SecondAllos.Defence) squad.Position = (int)CardPosition.FaceUpDefence;
        var first = f.Add(C.Allos, L.MonsterZone, 3);
        if (window == SecondAllos.Spent)
        {
            f.Resolve(first, 1);
            f.End();
        }
        var daneen = f.Add(C.Daneen);
        var chairman = f.Add(C.Chairman, L.Hand);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(daneen);
        var spare = window == SecondAllos.NoSpare ? null : f.Add(C.Partner, L.Hand);
        f.End();
        if (window == SecondAllos.OtherDinosaur) f.Add(C.Raptor, L.Hand);
        if (window == SecondAllos.PartnerUsed)
        {
            f.Resolve(partner);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        var second = f.Extra(C.Allos);
        var evolved = f.Extra(C.Evolved);
        f.Resolve(daneen, 1);
        var extra = new[] { evolved, second, f.Extra(C.Velox), f.Extra(C.Comprex) }
            .Where(c => c != second || window != SecondAllos.NoOffer).ToArray();
        if (window == SecondAllos.Reverse) Array.Reverse(extra);
        bool finish = window == SecondAllos.Live || window == SecondAllos.Exact || window == SecondAllos.Reverse ||
            window == SecondAllos.OneOver || window == SecondAllos.Split || window == SecondAllos.HandFirst || window == SecondAllos.MissingPartner;
        var chosen = f.Pick(HintMsg.SpSummon, extra);
        Check(chosen == (finish ? second : evolved),
            "Use a second ALLOS only for sufficient direct damage, window " + window);
        if (!finish || chosen != second) return;
        var offers = new[] { squad, daneen, first, chairman, partner, spare, selande };
        if (window == SecondAllos.Reverse) Array.Reverse(offers);
        bool handFirst = window == SecondAllos.HandFirst;
        if (handFirst) offers = new[] { chairman, partner, spare, selande };
        else if (window == SecondAllos.Split || window == SecondAllos.MissingPartner)
            offers = new[] { squad, daneen, first };
        var firstPick = f.Pick(HintMsg.FusionMaterial, offers);
        Check(handFirst ? firstPick == partner || firstPick == spare : firstPick == daneen,
            "Keep Squad and ALLOS on the first material menu, window " + window);
        var remaining = handFirst ? new[] { squad, first, daneen } : window == SecondAllos.MissingPartner ?
            new[] { squad, chairman, selande } : new[] { squad, chairman, selande, partner, spare };
        if (window == SecondAllos.Reverse) Array.Reverse(remaining);
        var secondPick = f.Pick(HintMsg.FusionMaterial, remaining);
        Check(handFirst ? secondPick == daneen : window == SecondAllos.MissingPartner ? secondPick == chairman :
            secondPick == partner || secondPick == spare,
            "Use only the second material menu, window " + window);
        f.Move(firstPick, L.Grave);
        f.Move(secondPick, L.Grave);
        f.Move(second, L.MonsterZone, 0);
        f.End();
        Check(!f.AI.HaveSelectedCards() && f.AI.Executor.OnSelectCard(offers, 1, 1, HintMsg.FusionMaterial, false) == null,
            "Do not retain a material choice after the chain");
        if (window != SecondAllos.Live) return;
        var remainingPartner = f.Bot.Hand.First(c => c.IsCode(C.Partner));
        menu.ActivableIndexes.Add(1);
        menu.ActivableCards.Add(remainingPartner);
        menu.ActivableDescs.Add(f.Desc(remainingPartner, 0));
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(chairman);
        menu.ActivableDescs.Add(f.Desc(chairman, 0));
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.ToBattlePhase,
            "Take the winning attack before spending another starter, even without the boost");
    }

    private enum EmptyHandFusion
    {
        Live, Reverse, Equal, Stronger, Defense, Lethal, OneShort, LowLife, NoHit, NoVelox,
        NoDroll, Hand, Backrow, ExtraBody, TwoOpponents, NoBattle, Later, Evolved789
    }

    private static void DaneenAfterReincarnation(EmptyHandFusion window)
    {
        var f = new Fixture(window == EmptyHandFusion.Later ? 4 : 2);
        f.Duel.MainPhase = new MainPhase { CanBattlePhase = window != EmptyHandFusion.NoBattle };
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande, 2);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        if (window == EmptyHandFusion.Evolved789)
        {
            // Ring removed Selande, but the hand and Squad route survived.
            f.Move(selande, L.Grave);
            f.ChangeRace(f.Add(C.Squad));
            f.Add(C.Applied, L.Hand);
            f.Add(C.Partner, L.Hand);
            f.Add(C.Raptor, L.Hand);
            f.Resolve(daneen, 1);
            Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Velox), f.Extra(C.Evolved)) ==
                f.Extra(C.Evolved), "Keep Evolved for the Report search after Ring");
            return;
        }

        // Case 769. Reincarnation removes the hand after Droll resolves.
        f.Bot.LifePoints = window == EmptyHandFusion.LowLife ? 2000 : 7200;
        f.Add(C.InfiniteImpermanence, L.Grave);
        f.Enemy(5, 35371948, L.SpellZone);
        bool threshold = window == EmptyHandFusion.Lethal || window == EmptyHandFusion.OneShort;
        var blocker = f.Enemy(1, threshold ? 69247929 : 35199656);
        if (window == EmptyHandFusion.Equal) f.Observe(blocker, attack: 2700);
        if (window == EmptyHandFusion.Stronger) f.Observe(blocker, attack: 2800);
        if (window == EmptyHandFusion.Defense) blocker.Position = (int)CardPosition.FaceUpDefence;
        if (window == EmptyHandFusion.TwoOpponents) f.Enemy(0, 61283655);
        if (threshold)
        {
            f.Observe(blocker, attack: 1600);
            f.Duel.Fields[1].LifePoints = window == EmptyHandFusion.Lethal ? 1800 : 1801;
        }
        if (window != EmptyHandFusion.NoDroll)
        {
            var trap = f.Enemy(0, 21076084, L.SpellZone);
            f.Link(trap);
            var bird = f.Enemy(0, 94145021, L.Hand);
            f.Resolve(bird);
            f.Move(bird, L.Grave);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            foreach (int id in new[] { C.Selande, C.Squad, C.Partner, C.Chairman, C.Raptor })
                f.Move(f.Add(id, L.Hand), L.Removed);
            f.End();
            f.Move(trap, L.Grave);
        }
        if (window == EmptyHandFusion.Hand) f.Add(C.AshBlossomJoyousSpring, L.Hand);
        if (window == EmptyHandFusion.Backrow)
            f.Add(C.InfiniteImpermanence, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (window == EmptyHandFusion.ExtraBody) f.Add(C.Partner);
        if (window == EmptyHandFusion.NoHit)
            foreach (int id in new[] { C.Selande, C.Squad, C.Partner, C.Chairman, C.Daneen, C.Misc, C.Raptor })
                for (int n = f.Bot.GetCardCountInDeck(id); n > 0; n--) f.Add(id, L.Grave);
        f.Resolve(daneen, 1);
        var offered = f.Bot.ExtraDeck.Where(c => c.IsCode(C.Allos) ||
            window != EmptyHandFusion.NoVelox && c.IsCode(C.Velox)).OrderBy(c => c.IsCode(C.Velox)).ToArray();
        if (window == EmptyHandFusion.Reverse) Array.Reverse(offered);
        bool interrupt = window == EmptyHandFusion.Live || window == EmptyHandFusion.Reverse ||
            window == EmptyHandFusion.OneShort;
        Check(f.Pick(HintMsg.SpSummon, offered).IsCode(interrupt ? C.Velox : C.Allos),
            "Choose a Fusion for battle and the next turn after losing the hand, window " + window);
    }

    private static ClientCard StarterChoice(Fixture f, Cmd expected, params ClientCard[] effects)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = f.Duel.Turn > 1 };
        foreach (var card in f.Bot.Hand.Where(c => c.IsMonster() && c.Level <= 4))
        {
            card.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
        }
        foreach (var card in effects.Where(c => c != null))
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.Location == L.Hand ? 0 : 1));
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        if (play.Action != expected) return null;
        return expected == Cmd.Summon ? menu.SummonableCards[play.Index] : menu.ActivableCards[play.Index];
    }

    private enum SpareMisc
    {
        Recruit, Ash, Negated, Reset, Single, NoDaneen, Occupied, Set, Locked, NoRecruit, NoSheep,
        Selande, Partner, Applied, Later, Droll, NoPartner, NoChairman, NoSpare
    }

    private static void MiscBeforeNormal(SpareMisc window)
    {
        // Case 776. Keep the Normal Summon available through the Graveyard
        // effect. Only the response to that effect separates the two lines.
        var f = new Fixture(window == SpareMisc.Later ? 2 : 1);
        var paid = f.Add(C.Misc, L.Hand);
        var held = window == SpareMisc.NoDaneen ? null : f.Add(C.Daneen, L.Hand);
        var spare = window == SpareMisc.Single ? null : f.Add(C.Misc, L.Hand);
        var raptor = f.Add(C.Raptor, L.Hand);
        int fifth = window == SpareMisc.Selande ? C.Selande : window == SpareMisc.Partner ? C.Partner :
            window == SpareMisc.Applied ? C.Applied : C.HarpiesFeatherDuster;
        var starter = f.Add(fifth, L.Hand);
        if (window == SpareMisc.Single) f.Add(C.InfiniteImpermanence, L.Hand);
        if (window == SpareMisc.Occupied) f.Add(C.Squad);
        if (window == SpareMisc.Set)
            f.Add(C.InfiniteImpermanence, L.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (window == SpareMisc.Locked) f.Enemy(0, 30459350, L.SpellZone);
        if (window == SpareMisc.NoRecruit)
            for (int i = 0; i < 2; i++) f.Add(C.Daneen, L.Grave);
        if (window == SpareMisc.NoSheep) f.Add(C.Sheep, L.Grave);
        bool followUp = window == SpareMisc.Droll || window == SpareMisc.NoPartner ||
            window == SpareMisc.NoChairman || window == SpareMisc.NoSpare;
        if (!followUp && window != SpareMisc.Recruit && window != SpareMisc.Ash &&
            window != SpareMisc.Negated && window != SpareMisc.Reset)
        {
            var other = fifth == C.Applied || fifth == C.Partner ? starter : null;
            Check(StarterChoice(f, Cmd.Summon, paid, spare, other) == (fifth == C.Selande ? starter : raptor),
                "Keep the ordinary Normal Summon ahead of Misc, window " + window);
            return;
        }
        if (!followUp) Check(StarterChoice(f, Cmd.Activate, paid, spare) == paid, "Open on hand Misc, window " + window);
        f.Link(paid);
        f.Move(paid, L.Grave);
        f.Duel.SolvingChainIndex = 1;
        if (window == SpareMisc.Negated) f.Duel.NegatedChainIndexList.Add(1);
        f.End();
        if (window == SpareMisc.Negated)
        {
            Check(StarterChoice(f, Cmd.Summon, spare, paid) == raptor,
                "A negated hand Misc does not protect the saved Normal Summon");
            return;
        }
        if (!followUp)
            Check(StarterChoice(f, Cmd.Activate, paid) == paid && f.AI.OnAnnounceNumber(new[] { 1 }) == 0,
                "Recruit at Level 1 with the paid Misc while the field is empty, window " + window);
        if (window == SpareMisc.Recruit)
        {
            f.Link(paid, 1);
            f.Move(paid, L.Removed);
            f.Duel.SolvingChainIndex = 1;
            var daneen = f.Add(C.Daneen);
            f.End();
            f.Resolve(daneen);
            f.Search(C.Partner, C.Selande, C.Squad, C.Partner);
            var partner = f.Add(C.Partner, L.Hand);
            Check(StarterChoice(f, Cmd.Summon, daneen, partner) == raptor,
                "Normal Oviraptor before the recruited Daneen can spend a hand material");
            return;
        }
        f.Ash(paid, 1, () => f.Move(paid, L.Removed));
        if (window == SpareMisc.Reset)
        {
            f.Turn(2, 1);
            f.Turn(3, 0);
            Check(StarterChoice(f, Cmd.Summon, spare) == raptor, "Forget the stopped recruit on the next turn");
            return;
        }
        if (!followUp)
            Check(f.Bot.Banished.Contains(paid) && StarterChoice(f, Cmd.Summon) == held,
                "After Ash stops recruitment, Normal the held Daneen before Oviraptor");
        f.Normal(held);
        if (!followUp) Check(f.Activate(held, 1), "Use the Normal Summoned Daneen's Fusion effect");
        f.Resolve(held, 1);
        if (!followUp)
        {
            f.Pick(HintMsg.SpSummon, f.Extra(C.Evolved));
            var materials = new[] { spare, held, raptor };
            var first = f.Pick(HintMsg.FusionMaterial, materials);
            var second = f.Pick(HintMsg.FusionMaterial, materials.Where(c => c != first).ToArray());
            Check(first == held && second == raptor || first == raptor && second == held,
                "Keep the spare Misc by using Daneen and hand Oviraptor");
        }
        f.Move(held, L.Grave);
        f.Move(raptor, L.Grave);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 2);
        f.End();
        f.Link(evolved);
        f.Resolve(held, 2);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        if (window == SpareMisc.NoPartner)
        {
            f.Search(C.Applied, C.Report, C.Applied, C.Chairman);
            return;
        }
        if (window == SpareMisc.NoChairman || window == SpareMisc.NoSpare)
        {
            for (int i = 0; i < 3; i++) f.Add(C.Chairman, L.Removed);
            f.Search(C.Applied, C.Partner, C.Report, C.Applied);
            RecoveryLink(f, evolved, window == SpareMisc.NoSpare ? spare : null);
            return;
        }

        // The Normal Summoned Daneen used its Fusion and boost, but its
        // Special Summon search remains available when Partner revives it.
        f.Search(C.Partner, C.Applied, C.Report, C.Partner, C.Chairman);
        var recovered = f.Add(C.Partner, L.Hand);
        if (window == SpareMisc.Droll) f.Droll();
        Check(f.Activate(recovered), "Summon Partner beside Evolved, window " + window);
        f.Resolve(recovered);
        f.Move(recovered, L.MonsterZone, 1);
        f.End();
        f.Resolve(recovered, 1);
        Check(f.Pick(HintMsg.SpSummon, raptor, paid, spare, held) == held,
            "Revive the Normal Summoned Daneen, window " + window);
        f.Move(held, L.MonsterZone, 3);
        f.End();
        if (window == SpareMisc.Droll)
        {
            bool search = f.AI.OnSelectChain(new[] { held }, new[] { f.Desc(held, 0) }, new[] { false }, 0) == 0;
            var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
            menu.SpecialSummonableCards.Add(f.Extra(C.Sheep));
            Check(!search && f.AI.OnSelectIdleCmd(menu).Action == Cmd.ToEndPhase,
                "Droll after Partner was added prevents the Chairman search and leaves Sheep without Applied");
            return;
        }
        f.Resolve(held);
        f.Search(C.Chairman, C.Squad, C.Selande, C.Chairman, C.Partner);
        var chairman = f.Add(C.Chairman, L.Hand);
        Check(f.Activate(chairman), "Use Chairman to fetch Applied after reviving Daneen");
        f.Resolve(chairman);
        f.Search(C.Applied, C.Applied);
    }

    private static void RecoveryLink(Fixture f, ClientCard evolved, ClientCard discard)
    {
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        var selande = f.Add(C.Selande, L.Grave);
        f.Add(C.Daneen, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 1);
        f.End();
        f.Move(applied, L.Grave);
        f.Resolve(allos, 1);
        f.Target(selande);
        f.Move(selande, L.MonsterZone, 3);
        f.End();
        f.Resolve(selande, 1);
        f.Search(C.Report, C.Applied, C.Report);
        f.Add(C.Report, L.Hand);
        if (discard != null) f.Move(discard, L.Grave);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(f.Extra(C.Masquerena));
        var play = f.AI.OnSelectIdleCmd(menu);
        if (discard != null)
        {
            Check(play.Action == Cmd.ToEndPhase && !f.AI.HaveSelectedCards(),
                "Keep Evolved for Report without a spare Dinosaur in hand");
            return;
        }
        var pair = f.AI.OnSelectCard(new[] { allos, evolved, selande }, 2, 2, HintMsg.LinkMaterial, false);
        Check(play.Action == Cmd.SpSummon && pair.Contains(evolved) && pair.Contains(selande),
            "Make I:P with Evolved and Selande, leaving ALLOS and the spare Misc for Report");
    }

    private enum LateRaptor
    {
        Live, Reverse, SelandeLeft, Omitted, FaceDown, Spent, NoDaneen, NoMisc,
        Locked, Droll, Stronger, OneBlocker, Lethal
    }

    private static void AllosAfterReincarnation(LateRaptor window)
    {
        // Case 769, turn four. Reincarnation banished Selande alongside
        // Oviraptor. Applied sent Squad and the second Daneen.
        var f = new Fixture(4);
        f.Bot.LifePoints = 3300;
        f.Duel.Fields[1].LifePoints = window == LateRaptor.Lethal ? 3400 : 6500;
        f.Enemy(5, 35371948, L.SpellZone);
        f.Enemy(0, window == LateRaptor.Stronger ? 89631139 : 61283655);
        if (window != LateRaptor.OneBlocker) f.Observe(f.Enemy(1, 63845230), attack: 600);
        f.Add(C.AshBlossomJoyousSpring, L.Hand);
        f.Add(C.InfiniteImpermanence, L.Grave);
        var first = f.Add(C.Daneen, L.Grave);
        var selande = f.Add(C.Selande, L.Grave);
        if (window != LateRaptor.SelandeLeft) f.Add(C.Selande, L.Grave);
        foreach (int id in new[] { C.Selande, C.Squad, C.Partner, C.Chairman }) f.Add(id, L.Removed);
        f.Add(C.Velox, L.Removed).Position = (int)CardPosition.FaceDownDefence;
        var raptor = f.Add(C.Raptor, L.Removed);
        if (window == LateRaptor.FaceDown) raptor.Position = (int)CardPosition.FaceDownDefence;
        if (window == LateRaptor.Spent)
        {
            var other = f.Add(C.Raptor);
            f.Ash(other);
            f.Move(other, L.Grave);
        }
        if (window == LateRaptor.NoDaneen) f.Add(C.Daneen, L.Grave);
        if (window == LateRaptor.NoMisc)
            for (int i = 0; i < 3; i++) f.Add(C.Misc, L.Removed);
        if (window == LateRaptor.Locked) f.Enemy(2, 30459350, L.SpellZone);
        if (window == LateRaptor.Droll) f.Droll();

        var applied = f.Add(C.Applied, L.SpellZone, 2);
        f.Resolve(applied);
        var squad = f.Add(C.Squad, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        f.Resolve(daneen, 2);
        f.Observe(allos, attack: 3400);
        f.End();
        var action = BattleOrEffect(f, allos);
        if (window != LateRaptor.Live && window != LateRaptor.Reverse &&
            window != LateRaptor.SelandeLeft && window != LateRaptor.Omitted)
        {
            Check(action == Cmd.ToBattlePhase, "Preserve the ALLOS attack, window " + window);
            return;
        }
        var offered = new[] { selande, squad, daneen, first, raptor };
        if (window == LateRaptor.Reverse) Array.Reverse(offered);
        if (window == LateRaptor.Omitted) offered = offered.Where(c => c != raptor).ToArray();
        var target = action == Cmd.Activate ? f.Pick(HintMsg.SpSummon, offered) : null;
        Check(target != null && (window == LateRaptor.SelandeLeft ? target.IsCode(C.Daneen) :
            window == LateRaptor.Omitted ? target == selande : target == raptor),
            "ALLOS selects a legal recovery target, window " + window);
        if (window != LateRaptor.Live) return;

        f.Resolve(allos, 1);
        f.Target(raptor);
        f.Move(raptor, L.MonsterZone, 1);
        f.End();
        f.Resolve(raptor);
        var found = f.Card(C.Misc);
        Check(f.Bot.Deck.Count == 27 && !f.Bot.HasInDeck(C.Selande) && f.Bot.GetCardCountInDeck(C.Daneen) == 1 &&
            f.Pick(HintMsg.OperateCard, f.Card(C.Daneen), found) == found && f.AI.OnSelectOption(new[] { 1191, 1190 }) == 1,
            "Oviraptor adds Misc with one Daneen and no Selande left in the Deck");
        var misc = f.Add(C.Misc, L.Hand);
        f.End();
        bool protect = f.Activate(misc);
        f.Resolve(misc);
        f.Move(misc, L.Grave);
        f.End();
        Check(protect && f.Activate(misc, 1) && f.AI.OnAnnounceNumber(new[] { 1 }) == 0,
            "Use the searched Misc to recruit the remaining Daneen");
        f.Resolve(misc, 1);
        f.Move(misc, L.Removed);
        var recruit = f.Add(C.Daneen);
        f.End();
        f.Resolve(recruit);
        f.Search(C.Partner, C.Chairman, C.Squad, C.Partner);
    }

    private enum SpentAppliedSearch
    {
        Left, Right, Center, Outer, Chairman, GraveSelande, HandDaneen, ReportHeld, ReportMissing
    }

    private static void EvolvedAfterApplied(SpentAppliedSearch window)
    {
        // Case 120. The disabled Selande is still a Link material, but
        // Partner is stranded if Sheep cannot point to the existing ALLOS.
        var f = new Fixture();
        f.Bot.LifePoints = 6800;
        f.Add(C.Dig, L.Hand);
        f.Add(C.Dig, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande, window == SpentAppliedSearch.Center ? 0 : 2);
        StopWithImperm(f, selande, 0);
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        f.Add(C.Raptor, L.Grave);
        f.Add(C.Partner, L.Grave);
        int zone = window == SpentAppliedSearch.Right ? 3 : window == SpentAppliedSearch.Center ? 2 :
            window == SpentAppliedSearch.Outer ? 4 : 1;
        f.Add(C.Allos, L.MonsterZone, zone);
        f.End();
        f.Move(applied, L.Grave);
        f.Add(C.Misc, L.Removed);
        f.Add(window == SpentAppliedSearch.Chairman ? C.Chairman :
            window == SpentAppliedSearch.GraveSelande ? C.Selande : C.Raptor, L.Grave);
        f.Add(C.Squad, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var evolved = f.Add(C.Evolved, L.MonsterZone, zone == 3 ? 1 : 3);
        if (window == SpentAppliedSearch.HandDaneen) f.Add(C.Daneen, L.Hand);
        if (window == SpentAppliedSearch.ReportHeld) f.Add(C.Report, L.Hand);
        if (window == SpentAppliedSearch.ReportMissing)
            for (int i = 0; i < 3; i++) f.Add(C.Report, L.Grave);
        f.Link(evolved);
        f.Resolve(daneen, 2);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        var report = f.Card(C.Report);
        var partner = f.Card(C.Partner);
        var offered = new[] { report, f.Card(C.Applied), f.Card(C.Squad), partner }
            .Where(c => c != report || window != SpentAppliedSearch.ReportMissing).ToArray();
        if (window == SpentAppliedSearch.Right) Array.Reverse(offered);
        bool needReport = window == SpentAppliedSearch.Left || window == SpentAppliedSearch.Right;
        Check(f.Pick(HintMsg.AddToHand, offered) == (needReport ? report : partner),
            "Evolved searches with Applied spent and ALLOS in zone " + zone + ", window " + window);
    }

    private enum FailedConversion
    {
        Stopped, Reverse, Converted, Unused, NoAllos, Spare, NoEvolved, NoDaneen, Disabled, FusionSpent, Later
    }

    private static void SelandeAfterFailedConversion(FailedConversion window)
    {
        // Case 040. After Squad's race change failed, another Squad
        // cannot supply Evolved's second Dinosaur this turn.
        var f = new Fixture(window == FailedConversion.Later ? 3 : 1);
        f.Bot.LifePoints = 5200;
        f.Add(C.Report, L.Hand);
        f.Add(C.Partner, L.Hand);
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        f.Add(C.Daneen, L.Grave);
        f.Add(C.Selande, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        var squad = f.Add(C.Squad, L.Hand);
        f.Resolve(squad);
        f.Move(squad, L.MonsterZone, 1);
        f.End();
        if (window == FailedConversion.Converted)
        {
            f.Resolve(squad, 1);
            f.Target(squad);
            f.ChangeRace(squad);
            f.Add(C.Raptor, L.Grave);
            f.End();
        }
        else if (window == FailedConversion.Unused) f.Disable(squad);
        else StopWithImperm(f, squad, 1);
        var misc = f.Add(C.Misc, L.Grave);
        f.Resolve(misc, 1);
        f.Move(misc, L.Removed);
        var original = f.Add(C.Daneen, L.MonsterZone, 3);
        f.End();
        f.Resolve(original);
        var selande = f.Add(C.Selande, L.Hand);
        f.End();
        if (window == FailedConversion.Disabled) f.Disable(original);
        if (window == FailedConversion.FusionSpent)
        {
            f.Resolve(original, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        if (window == FailedConversion.NoAllos) f.Move(allos, L.Grave);
        if (window == FailedConversion.Spare) f.Add(C.Raptor, L.Hand);
        if (window == FailedConversion.NoDaneen) f.Add(C.Daneen, L.Grave);
        if (window == FailedConversion.NoEvolved)
            for (int i = 0; i < 2; i++) f.Add(C.Evolved, L.Removed);
        f.Normal(selande);
        f.Resolve(selande);
        var recruit = f.Card(C.Daneen);
        var alternative = f.Card(C.Squad);
        var offered = new[] { recruit, f.Card(C.Chairman), alternative }
            .Where(c => c != recruit || window != FailedConversion.NoDaneen).ToArray();
        if (window == FailedConversion.Reverse) Array.Reverse(offered);
        bool pair = window == FailedConversion.Stopped || window == FailedConversion.Reverse;
        Check(f.Pick(HintMsg.SpSummon, offered) == (pair ? recruit : alternative),
            "Choose Selande's recruit after Squad, window " + window);
        if (window != FailedConversion.Stopped) return;

        // Isolate the material decision from the prior recruitment decision.
        var fresh = f.Add(C.Daneen, L.MonsterZone, 4);
        f.End();
        bool activate = f.Activate(original, 1);
        f.Resolve(original, 1);
        var fusion = f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), f.Extra(C.Velox), f.Extra(C.Evolved));
        Check(activate && fusion.IsCode(C.Evolved), "Fuse into Evolved with a second Daneen available");
        var first = f.Pick(HintMsg.FusionMaterial, allos, original, fresh);
        var second = f.Pick(HintMsg.FusionMaterial, allos, first == original ? fresh : original);
        Check(first == original && second == fresh || first == fresh && second == original,
            "Use the two distinct field Daneens and preserve ALLOS");
    }

    private enum SpellNegate
    {
        Live, Reverse, NoMaterial, NoApplied, UsedApplied, NoComprex, LowLife, ProtectLink,
        Disabled, Omitted, Spent, Dig746, FreshCopy, Redirect, AttackGain, NextTurn,
        Resummoned, FaceDownReset, FaceUpChange, SetApplied, BlockedSet, BlockedHand,
        AntiSpell, DisabledComprex, SpentComprex, Later
    }

    private static void ChangePosition(Fixture f, ClientCard card, CardPosition position)
    {
        int previous = card.Position;
        card.Position = (int)position;
        f.AI.OnPosChange(card, previous, card.Position);
    }

    private static void SelandeBeforeApplied(SpellNegate window)
    {
        // Case 726. Zombie Vampire and Hope Harbinger have equal ATK.
        // Only the latter can prevent Applied from triggering COMPREX.
        var f = window == SpellNegate.NextTurn ? new Fixture(1, 1) : new Fixture(2);
        bool digLine = window == SpellNegate.Dig746;
        f.Bot.LifePoints = digLine ? 7200 : window == SpellNegate.LowLife ? 3200 : 8000;
        if (window == SpellNegate.BlockedHand || window == SpellNegate.BlockedSet)
            ResolveImperm(f, 2, 1024);
        var vampire = f.Enemy(1, 73082255);
        var hope = f.Enemy(2, 63767246);
        var squad = f.Enemy(3, C.Squad);
        f.Enemy(2, 16528181, L.SpellZone);
        vampire.RawOverlays.Add(11335209);
        // The spell negate has no detach cost.
        if (window != SpellNegate.NoMaterial)
        {
            hope.RawOverlays.Add(84941194);
            hope.RawOverlays.Add(74725513);
        }
        if (window == SpellNegate.Disabled) f.Disable(hope);
        if (window == SpellNegate.Redirect || window == SpellNegate.AttackGain)
        {
            // Isolate description routing. Neither of the other effects spends #0.
            f.Resolve(hope, window == SpellNegate.Redirect ? 1 : 2);
            f.End();
        }
        if (window == SpellNegate.Spent || digLine || window == SpellNegate.FreshCopy ||
            window == SpellNegate.NextTurn || window == SpellNegate.Resummoned ||
            window == SpellNegate.FaceDownReset || window == SpellNegate.FaceUpChange)
        {
            // Case 746. Negate Dig and attach it. The prior turn instead uses
            // a public opposing Foolish Burial. The negate allows either player's Spell.
            var spell = window == SpellNegate.NextTurn ? f.Enemy(4, 81439173, L.SpellZone) : f.Add(C.Dig, L.SpellZone, 2);
            f.Link(spell);
            f.Resolve(hope);
            f.Duel.NegatedChainIndexList.Add(1);
            f.Duel.RemoveCard(L.SpellZone, spell, spell.Controller, spell.Sequence);
            hope.RawOverlays.Add(spell.RawId);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            f.End();
            if (window == SpellNegate.NextTurn) f.Turn(2, 0);
            if (window == SpellNegate.Resummoned)
            {
                hope.RawOverlays.Clear();
                f.Move(hope, L.Grave);
                f.Move(hope, L.MonsterZone, 2);
            }
            if (window == SpellNegate.FaceDownReset)
            {
                ChangePosition(f, hope, CardPosition.FaceDownDefence);
                ChangePosition(f, hope, CardPosition.FaceUpAttack);
            }
            if (window == SpellNegate.FaceUpChange)
                ChangePosition(f, hope, CardPosition.FaceUpDefence);
        }
        if (window == SpellNegate.UsedApplied || digLine)
        {
            var spent = f.Add(C.Applied, L.SpellZone);
            f.Resolve(spent);
            f.End();
            f.Move(spent, L.Grave);
        }
        if (window == SpellNegate.SetApplied || window == SpellNegate.BlockedSet)
            f.Add(C.Applied, L.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        else if (window != SpellNegate.NoApplied && !digLine) f.Add(C.Applied, L.Hand);
        if (window == SpellNegate.BlockedHand)
        {
            // The only free spell zone is the negated center column.
            f.Add(C.Report, L.SpellZone, 0).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.InfiniteImpermanence, L.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.InfiniteImpermanence, L.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
            f.Add(C.CalledByTheGrave, L.SpellZone, 4).Position = (int)CardPosition.FaceDownDefence;
        }
        if (window == SpellNegate.AntiSpell) f.Enemy(3, 58921041, L.SpellZone);
        if (window == SpellNegate.Later) f.Turn(4, 0);
        f.Add(C.Report, L.Hand);
        var selande = f.Add(C.Selande, L.MonsterZone, digLine ? 1 : 2);
        if (digLine)
        {
            f.Add(C.Report, L.Hand);
            f.Add(C.Daneen, L.Hand);
            f.Add(C.Partner, L.Hand);
            f.Add(C.Allos, L.MonsterZone, 2);
            f.Add(C.Partner, L.MonsterZone, 3);
            f.Add(C.Misc, L.MonsterZone, 4);
            f.Add(C.Wolf, L.MonsterZone, 6);
        }
        else
        {
            f.Add(C.Chairman, L.Hand);
            f.Add(C.Selande, L.Hand);
            var fusion = f.Add(window == SpellNegate.NoComprex ? C.Allos : C.Comprex, L.MonsterZone, 1);
            if (fusion.IsCode(C.Comprex)) f.Observe(fusion, attack: 4100);
            if (window == SpellNegate.DisabledComprex) f.Disable(fusion);
            if (window == SpellNegate.SpentComprex)
            {
                f.Resolve(fusion);
                f.Duel.NegatedChainIndexList.Add(1);
                f.End();
            }
            if (window == SpellNegate.ProtectLink) f.Add(C.Masquerena, L.MonsterZone, 6);
        }
        var fresh = window == SpellNegate.FreshCopy ? f.Enemy(4, 63767246) : null;
        bool activate = f.Activate(selande, 2);
        f.Resolve(selande, 2);
        f.Move(selande, L.Deck);
        var offered = f.Bot.GetFaceupMonsters().Concat(new[] { vampire, hope, squad, fresh }.Where(c => c != null))
            .Concat(f.Duel.Fields[1].GetSpells())
            .Where(c => c != hope || window != SpellNegate.Omitted && window != SpellNegate.Disabled).ToArray();
        if (window == SpellNegate.Reverse)
        {
            Array.Reverse(offered);
            f.Observe(vampire, attack: 3200);
        }
        bool priority = window == SpellNegate.Live || window == SpellNegate.Reverse || window == SpellNegate.NoMaterial ||
            window == SpellNegate.Redirect || window == SpellNegate.AttackGain || window == SpellNegate.NextTurn ||
            window == SpellNegate.Resummoned || window == SpellNegate.FaceDownReset || window == SpellNegate.SetApplied;
        var expected = fresh ?? (priority ? hope : vampire);
        Check(activate && f.Pick(HintMsg.Disable, offered) == expected,
            "Select Selande's negate before Applied, window " + window);
    }

    private enum SquadSweep
    {
        Live, Reverse, NoSpellNegate, SquadStopped, DaneenStopped, SquadRemoved, NoConversionOffer, NoComprexOffer,
        NormalFree, SearchUnused, FusionSpent, ConversionSpent, NoSquad, NoSpare, NoComprex,
        Omitted, FaceDown, Applied, Report, Smaller, Single, Later
    }

    private static ClientCard SquadOrFusion(Fixture f, params ClientCard[] cards)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in cards)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.Location == L.Hand ? 0 : 1));
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        return action.Action == Cmd.Activate ? menu.ActivableCards[action.Index] : null;
    }

    private static void PartnerBeforeSquad(SquadSweep window)
    {
        // Case 763. After the Normal Summon, both Selande and the
        // search-spent Daneen have been banished. Only Daneen can still fuse.
        var f = new Fixture(window == SquadSweep.Later ? 4 : 2);
        f.Duel.Fields[1].LifePoints = 9200;
        var threat = f.Enemy(6, 64211118);
        f.Observe(threat, attack: window == SquadSweep.Smaller ? 7999 : 8000);
        if (window != SquadSweep.Single)
        {
            f.Enemy(0, 96676583);
            f.Enemy(1, 68059897);
            f.Enemy(2, 21848500);
            f.Enemy(3, 95454996);
            f.Enemy(4, 69272449);
        }
        if (window != SquadSweep.NoSpellNegate) f.Enemy(0, 92422871, L.Grave);
        f.Add(C.InfiniteImpermanence, L.Grave);
        f.Add(C.AshBlossomJoyousSpring, L.Removed);
        var selande = f.Add(C.Selande, L.Hand);
        if (window == SquadSweep.NormalFree) f.Move(selande, L.MonsterZone);
        else f.Normal(selande);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        if (window != SquadSweep.SearchUnused)
        {
            f.Resolve(daneen);
            f.End();
        }
        if (window == SquadSweep.FusionSpent)
        {
            f.Resolve(daneen, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        f.Move(daneen, L.Removed);
        f.Move(selande, L.Removed);
        // The native revival menu still shows the old field disable.
        if (window == SquadSweep.Live) f.Disable(daneen);
        if (window == SquadSweep.FaceDown) daneen.Position = (int)CardPosition.FaceDownDefence;
        if (window == SquadSweep.ConversionSpent)
        {
            var spent = f.Add(C.Squad);
            StopWithImperm(f, spent, 1);
            f.Move(spent, L.Grave);
        }
        if (window == SquadSweep.NoComprex) f.Move(f.Extra(C.Comprex), L.Removed);
        if (window == SquadSweep.Applied) f.Add(C.Applied, L.Hand);
        if (window == SquadSweep.Report) f.Add(C.Report, L.Hand);
        var raptor = window == SquadSweep.NoSpare ? null : f.Add(C.Raptor, L.Hand);
        var squad = window == SquadSweep.NoSquad ? null : f.Add(C.Squad, L.Hand);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        if (window == SquadSweep.Live)
            Check(f.Pick(HintMsg.SpSummon, squad, partner, raptor) == partner,
                "Keep Partner's hand effect separate from the banished revival");
        f.Move(partner, L.MonsterZone, 2);
        f.End();
        f.Resolve(partner, 1);
        var offered = new[] { raptor, squad, selande, daneen }.Where(c => c != null &&
            (c != daneen || window != SquadSweep.Omitted && window != SquadSweep.FaceDown)).ToArray();
        if (window == SquadSweep.Reverse) Array.Reverse(offered);
        bool sweep = window == SquadSweep.Live || window == SquadSweep.Reverse || window == SquadSweep.NoSpellNegate ||
            window == SquadSweep.SquadStopped || window == SquadSweep.DaneenStopped || window == SquadSweep.SquadRemoved ||
            window == SquadSweep.NoConversionOffer || window == SquadSweep.NoComprexOffer;
        Check(f.Pick(HintMsg.SpSummon, offered) == (sweep ? daneen : selande),
            "Revive the banished Daneen only with a live Squad sweep, window " + window);
        if (!sweep) return;

        // Isolate the follow-up from the revival assertion. A new field
        // observation supersedes the disabled status of the banished copy.
        f.Move(daneen, L.MonsterZone, 1);
        daneen.Position = (int)CardPosition.FaceUpDefence;
        using (var buffer = new MemoryStream())
        using (var writer = new BinaryWriter(buffer))
        {
            writer.Write((int)Query.Status);
            writer.Write(0);
            buffer.Position = 0;
            daneen.Update(new BinaryReader(buffer), f.Duel);
        }
        f.End();
        Check(SquadOrFusion(f, daneen, squad) == squad, "Summon Squad before fusing, window " + window);
        f.Resolve(squad);
        f.Move(squad, L.MonsterZone, 3);
        f.End();
        if (window == SquadSweep.SquadStopped) f.Disable(squad);
        if (window == SquadSweep.DaneenStopped) f.Disable(daneen);
        var actions = window == SquadSweep.NoConversionOffer ? new[] { daneen } : new[] { squad, daneen };
        if (window == SquadSweep.Reverse) Array.Reverse(actions);
        var action = SquadOrFusion(f, actions);
        if (window == SquadSweep.DaneenStopped)
        {
            Check(action == squad && f.Pick(HintMsg.Target, partner, squad) == squad,
                "Convert Squad normally when Daneen is stopped");
            return;
        }
        Check(action == daneen && !f.AI.HaveSelectedCards(), "Use the live Daneen ignition, window " + window);
        f.Resolve(daneen, 1);
        if (window == SquadSweep.SquadRemoved)
        {
            // After accepting Daneen, a higher link removes our excavation.
            f.Resolve(f.Duel.Fields[1].MonsterZone[2]);
            f.Move(squad, L.Removed);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
        }
        var boss = f.Extra(C.Comprex);
        var evolved = f.Extra(C.Evolved);
        var fusions = new[] { evolved, f.Extra(C.Allos), f.Extra(C.Velox), boss }
            .Where(c => c != boss || window != SquadSweep.NoComprexOffer).ToArray();
        if (window == SquadSweep.Reverse) Array.Reverse(fusions);
        bool fallback = window == SquadSweep.SquadStopped || window == SquadSweep.NoConversionOffer ||
            window == SquadSweep.NoComprexOffer || window == SquadSweep.SquadRemoved;
        var fusion = f.Pick(HintMsg.SpSummon, fusions);
        Check(fusion == (fallback ? evolved : boss), "Choose a Fusion for the remaining excavation, window " + window);
        if (fallback) return;
        var materials = new[] { squad, raptor, partner, daneen }.ToList();
        if (fusion == boss)
        {
            if (window == SquadSweep.Reverse) materials.Reverse();
            for (int i = 0; i < 3; i++)
                materials.Remove(f.Pick(HintMsg.FusionMaterial, materials.ToArray()));
        }
        Check(materials.Count == 1 && materials[0] == squad,
            "Use Partner and two Dinosaurs, preserving Squad, window " + window);

        // Independently exercise the conversion prompt on the expected board,
        // even if the earlier Fusion choice failed on a predecessor.
        f.Move(raptor, L.Grave);
        f.Move(partner, L.Grave);
        f.Move(daneen, L.Grave);
        f.Move(boss, L.MonsterZone, 1);
        f.End();
        Check(f.Activate(squad, 1) && f.Pick(HintMsg.Target, threat, squad) == squad,
            "Convert the saved Squad after summoning COMPREX, window " + window);
        f.Resolve(squad, 1);
        f.Target(squad);
        f.Add(C.Raptor, L.Grave);
        f.ChangeRace(squad);
        f.End();
        Check(f.AI.OnSelectEffectYn(boss, f.Desc(boss, 1)),
            "Accept COMPREX's wipe after the Squad excavation, window " + window);
    }

    private enum ClearFinish
    {
        Live, Reverse, SpentRaigeki, Exact, AshMisc, AshRaptor, Omitted, Removed, Interrupted,
        Three, Five, NoSearch, NoFusion, NoClear, NoReport, NoChairman, NoAllos, NoRaptor,
        NoMisc, RaptorSpent, Droll, Partner, Blocker, NoBattle, Later, AlreadyEnough, Short
    }

    private static void MiscAfterClear(ClearFinish window)
    {
        // Case 726 and its spent-negate control. Both Daneen effects were
        // used before Applied triggered COMPREX. The opposing spell remains.
        var f = new Fixture(window == ClearFinish.Later ? 4 : 2);
        f.Bot.LifePoints = 7200;
        f.Duel.Fields[1].LifePoints = window == ClearFinish.Exact ? 8900 :
            window == ClearFinish.Short ? 8901 : window == ClearFinish.AlreadyEnough ? 5900 : 8000;
        f.Enemy(2, 16528181, L.SpellZone);
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande);
        f.Add(C.InfiniteImpermanence, L.Grave);
        var partner = f.Add(C.Partner, window == ClearFinish.Partner ? L.Hand : L.Grave);
        if (window == ClearFinish.Partner)
        {
            f.Resolve(partner);
            f.End();
            f.Move(partner, L.Grave);
        }
        var paid = f.Add(C.Misc, L.Grave);
        var spentRaptor = f.Add(C.Raptor, L.Grave);
        var first = f.Add(C.Daneen, L.MonsterZone, 1);
        var second = f.Add(C.Daneen, L.Hand);
        if (window != ClearFinish.NoSearch)
        {
            f.Resolve(first);
            f.End();
        }
        if (window != ClearFinish.NoFusion)
        {
            f.Resolve(first, 1);
            f.End();
        }
        f.Move(second, L.Grave);
        f.Move(first, L.Grave);
        f.Add(C.Squad, L.Grave);
        var boss = f.Add(C.Comprex, L.MonsterZone, 1);
        f.Observe(boss, attack: 4100);
        f.Move(selande, L.Deck);
        var applied = f.Add(C.Applied, L.SpellZone, 2);
        f.Resolve(applied);
        f.End();
        f.Move(applied, L.Grave);
        if (window != ClearFinish.NoClear)
        {
            f.Resolve(boss, 1);
            f.Add(C.Squad, L.Grave);
            f.End();
        }
        if (window == ClearFinish.SpentRaigeki) f.Add(C.Raigeki, L.Grave);
        var report = window == ClearFinish.NoReport ? null : f.Add(C.Report, L.Hand);
        var spare = window == ClearFinish.SpentRaigeki ? null : f.Add(C.Selande, L.Hand);
        var chairman = window == ClearFinish.NoChairman ? null : f.Add(C.Chairman, L.Hand);
        if (window == ClearFinish.Three) f.Move(second, L.Removed);
        if (window == ClearFinish.Five) f.Add(C.Raptor, L.Grave);
        if (window == ClearFinish.Blocker) f.Enemy(0);
        if (window == ClearFinish.Droll) f.Droll();
        if (window == ClearFinish.NoAllos)
            for (int i = 0; i < 3; i++) f.Add(C.Allos, L.Removed);
        if (window == ClearFinish.NoRaptor || window == ClearFinish.NoMisc)
            for (int i = 0; i < 2; i++) f.Add(window == ClearFinish.NoRaptor ? C.Raptor : C.Misc, L.Removed);
        if (window == ClearFinish.RaptorSpent)
        {
            var old = f.Add(C.Raptor, L.MonsterZone, 2);
            f.Resolve(old);
            f.End();
            f.Move(old, L.Removed);
        }

        bool reverse = window == ClearFinish.Reverse;
        bool four = window == ClearFinish.Live || reverse || window == ClearFinish.SpentRaigeki ||
            window == ClearFinish.Exact || window == ClearFinish.AshMisc || window == ClearFinish.AshRaptor ||
            window == ClearFinish.Omitted || window == ClearFinish.Removed || window == ClearFinish.Interrupted;
        var menu = new[] { chairman, paid, report }.Where(c => c != null).ToArray();
        var levels = window == ClearFinish.Three ? new[] { 1 } : new[] { 1, 4 };
        if (reverse)
        {
            Array.Reverse(menu);
            Array.Reverse(levels);
        }
        var action = FirstActivation(f, window != ClearFinish.NoBattle, menu);
        Check(action == paid && !f.AI.HaveSelectedCards() && levels[f.AI.OnAnnounceNumber(levels)] == (four ? 4 : 1),
            "Announce the appropriate Misc level without queuing a cost, window " + window);
        if (!four) return;

        // HINTMSG_REMOVE asks for the other three before the chain exists.
        // Keep exercising that path even when a predecessor announced one.
        var others = new[] { second, first, spentRaptor };
        var cost = f.AI.OnSelectCard(others, 3, 3, HintMsg.Remove, false);
        Check(cost.Count == 3 && others.All(c => cost.Contains(c)) && !f.AI.HaveSelectedCards(),
            "Pay exactly the other three offered Dinosaurs, window " + window);
        Action banish = () =>
        {
            foreach (var card in others) f.Move(card, L.Removed);
            f.Move(paid, L.Removed);
        };
        if (window == ClearFinish.AshMisc)
        {
            f.Ash(paid, 1, banish);
            Check(f.Bot.Banished.Count == 4 && FirstActivation(f, report) == null && !f.AI.HaveSelectedCards(),
                "After Ash on Misc keep all four banished and do not trade COMPREX for Report");
            return;
        }
        f.Link(paid, 1);
        banish();
        Check(f.AI.OnSelectChain(new[] { report }, new[] { f.Desc(report, 0) }, new[] { false }, 0) == -1,
            "Wait for Misc to resolve before spending Report, window " + window);
        f.Duel.SolvingChainIndex = 1;
        var recruit = f.Card(C.Raptor);
        var alternative = f.Card(C.Misc);
        var recruits = window == ClearFinish.Omitted ? new[] { alternative } :
            reverse ? new[] { recruit, alternative } : new[] { alternative, recruit };
        Check(f.Pick(HintMsg.SpSummon, recruits) == (window == ClearFinish.Omitted ? alternative : recruit),
            "Recruit only an offered Level 4 with Misc, window " + window);
        if (window == ClearFinish.Omitted) return;

        var raptor = f.Add(C.Raptor, L.MonsterZone, 2);
        f.End();
        Check(f.AI.OnSelectEffectYn(raptor, f.Desc(raptor, 0)), "Use the recruited Oviraptor, window " + window);
        if (window == ClearFinish.AshRaptor)
        {
            f.Ash(raptor);
            Check(FirstActivation(f, chairman, report) == null && !f.AI.HaveSelectedCards(),
                "Hold Report when the Oviraptor search was stopped");
            return;
        }
        f.Resolve(raptor);
        var find = f.Card(C.Misc);
        int[] options = reverse ? new[] { 1191, 1190 } : new[] { 1190, 1191 };
        Check(f.Pick(HintMsg.OperateCard, f.Card(C.Daneen), find, f.Card(C.Raptor)) == find &&
            options[f.AI.OnSelectOption(options)] == 1190, "Add Misc to hand for Report, window " + window);
        var handMisc = f.Add(C.Misc, L.Hand);
        f.End();
        if (window == ClearFinish.Removed) f.Move(raptor, L.Removed);
        Check(f.AI.OnSelectChain(new[] { report }, new[] { f.Desc(report, 0) }, new[] { false }, 0) == -1,
            "Decline the free chain and require an idle Report offer, window " + window);
        var spells = reverse ? new[] { report, handMisc, chairman } : new[] { chairman, handMisc, report };
        var answer = FirstActivation(f, spells);
        if (window == ClearFinish.Removed)
        {
            Check(answer != report, "Keep Report if Oviraptor disappeared before the battle calculation");
            return;
        }
        Check(answer == report && !f.AI.HaveSelectedCards(), "Take the idle Report for lethal, window " + window);
        f.Move(report, L.SpellZone, 2);
        f.Resolve(report);
        if (window == ClearFinish.Interrupted)
        {
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(report, L.Grave);
            Check(f.Bot.Hand.Contains(handMisc) && f.Bot.Hand.Contains(chairman) && !f.AI.HaveSelectedCards(),
                "A negated Report cannot spend materials or leave a queued selection");
            return;
        }
        var allos = f.Extra(C.Allos);
        var fusion = f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), allos);
        Check(fusion == allos, "Choose ALLOS on the clear field, window " + window);
        var materials = new[] { raptor, boss, handMisc, chairman, spare }.Where(c => c != null).ToArray();
        if (reverse) Array.Reverse(materials);
        var a = f.Pick(HintMsg.FusionMaterial, materials);
        var b = f.Pick(HintMsg.FusionMaterial, materials.Where(c => c != a &&
            (a == boss || c == boss || (a == raptor || a == handMisc) != (c == raptor || c == handMisc))).ToArray());
        Check(a == chairman && b == handMisc || b == chairman && a == handMisc,
            "Use hand Chairman and Misc, preserving both field attackers, window " + window);
        f.Move(handMisc, L.Grave);
        f.Move(chairman, L.Grave);
        f.Move(allos, L.MonsterZone, 3);
        f.End();
        f.Move(report, L.Grave);
        Check(BattleOrEffect(f, allos) == Cmd.ToBattlePhase && boss.Attack + raptor.Attack + allos.Attack == 8900,
            "Keep ALLOS's attack for the 8900 damage board, window " + window);
    }

    private enum ReportSweep
    {
        Live, Reverse, TwoSquads, DaneenStopped, LostSpare, ReportOmitted, SmallerAtIdle, ReportStopped,
        BossOmitted, NoNormal, NoMisc, NoSpare, LastSquad, NoHit, NoReport, NoEvolved, NoBoss,
        Applied, ConversionSpent, SquadNegated, AntiSpell, Order, Hope, SquadOmitted, Smaller, Single, Later
    }

    private static void ReportBeforeSquad(ReportSweep window, int reserve = C.Daneen)
    {
        // Case 803. Oviraptor was negated, but remains a Dinosaur for
        // Daneen. A spare Dinosaur and a deck GMX can pay for COMPREX.
        var f = new Fixture(window == ReportSweep.Later ? 4 : 2);
        f.Duel.Fields[1].LifePoints = 5000;
        var threat = f.Enemy(6, 64211118);
        f.Observe(threat, attack: window == ReportSweep.Smaller ? 7999 : 8000);
        if (window != ReportSweep.Single)
        {
            f.Enemy(0, 32061192);
            f.Enemy(1, window == ReportSweep.Hope ? 63767246 : 20938824);
            f.Enemy(2, 39138610);
            f.Enemy(3, 68059897);
            f.Enemy(4, 95454996);
        }
        f.Enemy(5, 68337209, L.SpellZone);
        f.Add(C.AshBlossomJoyousSpring, L.Grave);
        f.Add(C.Dig, L.Grave);
        f.Add(C.Misc, L.Removed);
        f.Add(C.CalledByTheGrave, L.Removed);
        f.Add(C.Raigeki, L.Removed);
        var spare = window == ReportSweep.NoSpare ? null : f.Add(reserve, L.Hand);
        var raptor = f.Add(C.Raptor, L.Hand);
        if (window == ReportSweep.NoNormal) f.Move(raptor, L.MonsterZone, 2);
        else f.Normal(raptor, 2);
        f.Observe(raptor, disabled: true, attack: 500);
        var misc = f.Add(C.Misc, L.Grave);
        if (window != ReportSweep.NoMisc) f.Resolve(misc, 1);
        f.Move(misc, L.Removed);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 1);
        f.Observe(daneen, attack: 1200);
        if (window != ReportSweep.NoMisc) f.End();
        if (window == ReportSweep.TwoSquads || window == ReportSweep.LastSquad) f.Add(C.Squad, L.Grave);
        if (window == ReportSweep.LastSquad) f.Add(C.Squad, L.Grave);
        if (window == ReportSweep.NoHit)
        {
            f.Add(C.Daneen, L.Grave);
            f.Add(C.Misc, L.Grave);
            f.Add(C.Raptor, L.Grave);
            f.Add(C.Raptor, L.Grave);
        }
        if (window == ReportSweep.NoReport)
            for (int i = 0; i < 3; i++) f.Add(reserve == C.Report ? C.Applied : C.Report, L.Grave);
        if (window == ReportSweep.NoEvolved)
            for (int i = 0; i < 2; i++) f.Move(f.Extra(C.Evolved), L.Removed);
        if (window == ReportSweep.NoBoss) f.Move(f.Extra(C.Comprex), L.Removed);
        if (window == ReportSweep.Applied) f.Add(C.Applied, L.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        if (window == ReportSweep.AntiSpell) f.Enemy(3, 58921041, L.SpellZone);
        if (window == ReportSweep.Order) f.Enemy(3, 61740673, L.SpellZone);
        if (window == ReportSweep.ConversionSpent)
        {
            var spent = f.Add(C.Squad);
            StopWithImperm(f, spent, 1);
            f.Move(spent, L.Grave);
        }
        if (window == ReportSweep.SquadNegated)
        {
            var previous = f.Add(C.Squad, L.Grave);
            var called = f.Enemy(0, C.CalledByTheGrave, L.SpellZone);
            f.Resolve(called);
            f.Target(previous);
            f.Move(previous, L.Removed);
            f.End();
            f.Move(called, L.Grave);
        }

        bool reverse = window == ReportSweep.Reverse;
        bool sweep = window == ReportSweep.Live || reverse || window == ReportSweep.TwoSquads ||
            window == ReportSweep.DaneenStopped || window == ReportSweep.LostSpare ||
            window == ReportSweep.ReportOmitted || window == ReportSweep.SmallerAtIdle ||
            window == ReportSweep.ReportStopped || window == ReportSweep.BossOmitted;
        f.Resolve(daneen);
        var recruit = new[] { C.Selande, C.Chairman, C.Squad, C.Partner }
            .Where(id => id != C.Squad || window != ReportSweep.SquadOmitted).Select(id => f.Card(id)).ToArray();
        if (reverse) Array.Reverse(recruit);
        Check(f.Pick(HintMsg.AddToHand, recruit).IsCode(sweep ? C.Squad : C.Partner),
            "Daneen takes Squad over Partner only with a live Report sweep, reserve " + reserve + ", window " + window);
        if (!sweep) return;

        // Supply each expected board independently of the preceding result.
        var squad = f.Add(C.Squad, L.Hand);
        f.End();
        if (reserve == C.Report)
        {
            ConvertBeforeReport(f, window, spare, squad, daneen, raptor, threat);
            return;
        }
        if (window == ReportSweep.DaneenStopped) f.Disable(daneen);
        var first = reverse ? SquadOrFusion(f, squad, daneen) : SquadOrFusion(f, daneen, squad);
        Check(first == (window == ReportSweep.DaneenStopped ? squad : daneen) && !f.AI.HaveSelectedCards(),
            "Use live Daneen before summoning the hand Squad, window " + window);
        if (window == ReportSweep.DaneenStopped) return;
        f.Resolve(daneen, 1);
        var boss = f.Extra(C.Comprex);
        var evolved = f.Extra(C.Evolved);
        var extra = new[] { evolved, f.Extra(C.Allos), f.Extra(C.Velox), boss };
        if (reverse) Array.Reverse(extra);
        var fusion = f.Pick(HintMsg.SpSummon, extra);
        Check(fusion == evolved, "Use Daneen to make Evolved before COMPREX, window " + window);
        var bodies = new[] { spare, daneen, raptor }.ToList();
        if (reverse) bodies.Reverse();
        if (fusion == evolved)
            for (int i = 0; i < 2; i++) bodies.Remove(f.Pick(HintMsg.FusionMaterial, bodies.ToArray()));
        Check(bodies.Count == 1 && bodies[0] == spare,
            "Spend both field Dinosaurs and keep the hand Dinosaur, window " + window);
        f.Move(daneen, L.Grave);
        f.Move(raptor, L.Grave);
        f.Move(evolved, L.MonsterZone, 2);
        f.End();
        f.Link(evolved);
        f.Resolve(daneen, 2);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.Observe(evolved, attack: 1600);
        if (window == ReportSweep.LostSpare) f.Move(spare, L.Removed);
        var search = new[] { C.Report, C.Applied, C.Selande, C.Chairman, C.Squad, C.Partner }
            .Where(id => id != C.Report || window != ReportSweep.ReportOmitted).Select(id => f.Card(id)).ToArray();
        if (reverse) Array.Reverse(search);
        bool fallback = window == ReportSweep.LostSpare || window == ReportSweep.ReportOmitted;
        Check(f.Pick(HintMsg.AddToHand, search).IsCode(fallback ? C.Applied : C.Report),
            "Evolved searches Report while the second Fusion remains available, window " + window);
        if (fallback) return;

        var report = f.Add(C.Report, L.Hand);
        f.End();
        if (window == ReportSweep.SmallerAtIdle) f.Observe(threat, attack: 7999);
        var next = reverse ? SquadOrFusion(f, report, squad) : SquadOrFusion(f, squad, report);
        Check(next == (window == ReportSweep.SmallerAtIdle ? squad : report) && !f.AI.HaveSelectedCards(),
            "Recheck the threat before prioritizing Report over Squad, window " + window);
        if (window == ReportSweep.SmallerAtIdle) return;
        f.Move(report, L.SpellZone, 2);
        f.Resolve(report);
        if (window == ReportSweep.ReportStopped)
        {
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(report, L.Grave);
            Check(f.Activate(squad) && !f.AI.HaveSelectedCards(), "A negated Report leaves Squad available");
            return;
        }
        var choices = new[] { f.Extra(C.Evolved), f.Extra(C.Allos), f.Extra(C.Velox), boss }
            .Where(c => c != boss || window != ReportSweep.BossOmitted).ToArray();
        if (reverse) Array.Reverse(choices);
        fusion = f.Pick(HintMsg.SpSummon, choices);
        Check(fusion == (window == ReportSweep.BossOmitted ? f.Extra(C.Allos) : boss),
            "Choose COMPREX only if Report actually offers it, window " + window);
        if (window == ReportSweep.BossOmitted) return;

        var deckSquad = f.Card(C.Squad);
        var materials = new[] { f.Card(C.Selande), f.Card(C.Chairman), deckSquad, f.Card(C.Partner),
            squad, spare, evolved }.ToList();
        var required = new[] { spare, deckSquad, evolved }.ToList();
        if (reverse) materials.Reverse();
        if (fusion == boss)
        {
            for (int i = 0; i < 3; i++)
            {
                var picked = f.Pick(HintMsg.FusionMaterial, materials.ToArray());
                materials.Remove(picked);
                required.Remove(picked);
                // Once the deck slot is spent, only the missing Dinosaur role remains.
                if (picked.Location == L.Deck) materials.RemoveAll(c => c == squad || c.Location == L.Deck);
            }
        }
        Check(required.Count == 0,
            "Use a deck GMX, spare Dinosaur and Evolved without spending hand Squad, window " + window);
        f.Move(spare, L.Grave);
        f.Add(C.Squad, L.Grave);
        f.Move(evolved, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        f.End();
        f.Move(report, L.Grave);
        Check(f.Activate(squad), "Summon the saved Squad after COMPREX, window " + window);
        f.Resolve(squad);
        f.Move(squad, L.MonsterZone, 1);
        f.End();
        Check(f.Activate(squad, 1) && f.Pick(HintMsg.Target, threat, squad) == squad,
            "Convert Squad after Report resolves, window " + window);
        f.Resolve(squad, 1);
        f.Target(squad);
        f.Add(C.Daneen, L.Grave);
        f.ChangeRace(squad);
        f.End();
        var triggers = reverse ? new[] { boss, evolved } : new[] { evolved, boss };
        int index = f.AI.OnSelectChain(triggers, triggers.Select(c => f.Desc(c, 1)).ToArray(), new[] { false, false });
        Check(index == Array.IndexOf(triggers, evolved), "Chain Evolved first for a safe revival, window " + window);
        f.Link(evolved, 1);
        Check(f.AI.OnSelectChain(new[] { boss }, new[] { f.Desc(boss, 1) }, new[] { false }) == 0,
            "Resolve the COMPREX wipe before Evolved returns, window " + window);
    }

    private static void ConvertBeforeReport(Fixture f, ReportSweep window, ClientCard report, ClientCard squad,
        ClientCard daneen, ClientCard raptor, ClientCard threat)
    {
        // Case 803 with Report already drawn. Conversion supplies the
        // missing Dinosaur, so Applied must supply the later excavation.
        bool reverse = window == ReportSweep.Reverse;
        var menu = reverse ? new[] { squad, daneen, report } : new[] { report, daneen, squad };
        Check(SquadOrFusion(f, menu) == squad, "Summon Squad before spending drawn Report, window " + window);
        f.Resolve(squad);
        f.Move(squad, L.MonsterZone, 3);
        f.End();
        Check(SquadOrFusion(f, menu) == squad && f.Pick(HintMsg.Target, threat, squad) == squad,
            "Convert Squad before fusing with Daneen, window " + window);
        bool stopped = window == ReportSweep.LostSpare;
        if (stopped) StopWithImperm(f, squad, 1);
        else
        {
            f.Resolve(squad, 1);
            f.Target(squad);
            f.Add(C.Daneen, L.Grave);
            f.ChangeRace(squad);
            f.End();
        }
        Check(SquadOrFusion(f, report, daneen) == daneen, "Save drawn Report for the second Fusion, window " + window);
        f.Resolve(daneen, 1);
        var boss = f.Extra(C.Comprex);
        var evolved = f.Extra(C.Evolved);
        var fusion = f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), boss, evolved, f.Extra(C.Velox));
        Check(fusion == evolved, "Evolved searches the follow-up for drawn Report, window " + window);
        // Both valid pairs cost the same. Reverse their order to cover
        // either surviving Dinosaur without depending on an earlier pick.
        var pair = new[] { daneen, raptor, squad }.Where(c => c != squad || !stopped).ToList();
        if (reverse) pair.Reverse();
        if (fusion == evolved)
            for (int i = 0; i < 2; i++) pair.Remove(f.Pick(HintMsg.FusionMaterial, pair.ToArray()));
        var survivor = reverse ? raptor : squad;
        Check(stopped ? pair.Count == 0 : pair.Count == 1 && pair[0] == survivor,
            "Spend Daneen with an actual Dinosaur, window " + window);
        f.Move(daneen, L.Grave);
        f.Move(reverse ? squad : raptor, L.Grave);
        f.Move(evolved, L.MonsterZone, 1);
        f.End();
        f.Link(evolved);
        f.Resolve(daneen, 2);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        var offer = f.Card(C.Applied);
        Check(f.Pick(HintMsg.AddToHand, f.Card(C.Report), f.Card(C.Partner), offer) == offer,
            "Search Applied with Report already in hand, window " + window);
        var applied = f.Add(C.Applied, L.Hand);
        f.End();
        if (window == ReportSweep.SmallerAtIdle) f.Observe(threat, attack: 7999);
        bool fallback = stopped || window == ReportSweep.ReportOmitted || window == ReportSweep.SmallerAtIdle;
        var spells = window == ReportSweep.ReportOmitted ? new[] { applied } :
            reverse ? new[] { report, applied } : new[] { applied, report };
        Check(SquadOrFusion(f, spells) == (fallback ? applied : report) && !f.AI.HaveSelectedCards(),
            "Use drawn Report before Applied only with both Dinosaurs and a lethal attacker, window " + window);
        if (fallback) return;
        f.Move(report, L.SpellZone, 2);
        f.Resolve(report);
        var allos = f.Extra(C.Allos);
        var choices = new[] { allos, f.Extra(C.Velox), boss }
            .Where(c => c != boss || window != ReportSweep.BossOmitted).ToArray();
        if (reverse) Array.Reverse(choices);
        fusion = f.Pick(HintMsg.SpSummon, choices);
        Check(fusion == (window == ReportSweep.BossOmitted ? allos : boss),
            "Drawn Report chooses COMPREX when offered, window " + window);
        if (window == ReportSweep.BossOmitted) return;
        var deckSquad = f.Card(C.Squad);
        var materials = new[] { f.Card(C.Partner), deckSquad, survivor, evolved }.ToList();
        if (reverse) materials.Reverse();
        var required = new[] { deckSquad, survivor, evolved }.ToList();
        if (fusion == boss)
        {
            for (int i = 0; i < 3; i++)
            {
                var picked = f.Pick(HintMsg.FusionMaterial, materials.ToArray());
                materials.Remove(picked);
                required.Remove(picked);
                if (picked.Location == L.Deck) materials.RemoveAll(c => c.Location == L.Deck);
            }
        }
        Check(required.Count == 0, "Use deck Squad and the two field Dinosaurs, window " + window);
        f.Add(C.Squad, L.Grave);
        f.Move(survivor, L.Grave);
        f.Move(evolved, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        f.End();
        f.Move(report, L.Grave);
        Check(f.Activate(applied), "Keep Applied available after drawn Report summons COMPREX, window " + window);
    }

    private enum MaxxSquad
    {
        Live, Reordered, SetReport, NoNormalOffer, SpentNormal,
        Absent, Negated, Droll, NoPartner, NoChairman, NoHandEffect, NoReport,
        SecondSquad, Dig, Selande, Misc, Applied
    }

    private static MainPhase SquadMenu(Fixture f, MaxxSquad window, ClientCard squad, ClientCard raigeki, ClientCard report)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        if (window != MaxxSquad.NoNormalOffer && window != MaxxSquad.SpentNormal)
        {
            squad.ActionIndex[(int)Cmd.Summon] = 0;
            menu.SummonableCards.Add(squad);
            menu.MonsterSetableCards.Add(squad);
        }
        if (window == MaxxSquad.Selande)
        {
            var selande = f.Bot.Hand.Single(c => c.IsCode(C.Selande));
            selande.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(selande);
        }
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(squad);
        menu.ActivableDescs.Add(f.Desc(squad, 0));
        var links = new[] { C.LittleKnight, C.Masquerena, C.Sheep };
        if (window == MaxxSquad.Reordered) Array.Reverse(links);
        foreach (int id in links)
        {
            if (!f.Bot.HasInExtra(id)) continue;
            var link = f.Extra(id);
            link.ActionIndex[(int)Cmd.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(link);
        }
        foreach (var spell in new[] { raigeki, report }.Where(c => c.Location == L.Hand))
        {
            spell.ActionIndex[(int)Cmd.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(spell);
        }
        return menu;
    }

    private static void SquadUnderMaxxC(MaxxSquad window)
    {
        // Case 790. Maxx C resolves before Ash stops Chairman. Partner
        // recruits itself, then brings Chairman out of the hand in defence.
        var f = new Fixture();
        if (window != MaxxSquad.Absent)
        {
            var maxx = f.Enemy(0, 23434538, L.Hand);
            f.Resolve(maxx);
            f.Move(maxx, L.Grave);
            if (window == MaxxSquad.Negated) f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        var squad = window == MaxxSquad.Reordered ? f.Add(C.Squad, L.Hand) : null;
        var raigeki = f.Add(C.Raigeki, L.Hand);
        var report = f.Add(C.Report, L.Hand);
        if (squad == null) squad = f.Add(C.Squad, L.Hand);
        var partner = f.Add(C.Partner, L.Hand);
        var chairman = f.Add(C.Chairman, L.Hand);
        f.Ash(chairman);
        if (window == MaxxSquad.SpentNormal) f.Normal(chairman, 1);
        if (window != MaxxSquad.NoHandEffect) f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 2);
        partner.IsSpecialSummoned = true;
        if (window != MaxxSquad.NoHandEffect) f.End();
        if (window != MaxxSquad.SpentNormal)
        {
            f.Resolve(partner, 1);
            f.Move(chairman, L.MonsterZone, 1);
            chairman.IsSpecialSummoned = true;
            chairman.Position = (int)CardPosition.FaceUpDefence;
            f.End();
        }
        if (window == MaxxSquad.NoPartner || window == MaxxSquad.NoChairman)
        {
            var lost = window == MaxxSquad.NoPartner ? partner : chairman;
            int slot = lost.Sequence;
            f.Move(lost, L.Grave);
            f.Add(C.AshBlossomJoyousSpring, L.MonsterZone, slot);
        }
        if (window == MaxxSquad.Droll) f.Droll();
        if (window == MaxxSquad.NoReport) f.Move(report, L.Grave);
        if (window == MaxxSquad.SetReport)
        {
            f.Move(report, L.SpellZone, 2);
            report.Position = (int)CardPosition.FaceDownDefence;
        }
        if (window == MaxxSquad.SecondSquad) f.Add(C.Squad, L.Hand);
        if (window == MaxxSquad.Dig) f.Add(C.Dig, L.Hand);
        if (window == MaxxSquad.Selande) f.Add(C.Selande, L.Hand);
        if (window == MaxxSquad.Misc) f.Add(C.Misc, L.Grave);
        if (window == MaxxSquad.Applied) f.Add(C.Applied, L.Hand);

        var menu = SquadMenu(f, window, squad, raigeki, report);
        var action = f.AI.OnSelectIdleCmd(menu);
        bool normal = window == MaxxSquad.Live || window == MaxxSquad.Reordered || window == MaxxSquad.SetReport;
        bool summon = action.Action == Cmd.Summon && menu.SummonableCards[action.Index].IsCode(
            window == MaxxSquad.Selande ? C.Selande : C.Squad);
        bool special = action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == squad;
        Check((normal || window == MaxxSquad.Selande ? summon : special) && !f.AI.HaveSelectedCards(),
            "Choose the offered Normal Summon or Squad hand effect under Maxx C, window " + window);
    }

    private enum BlackoutWindow
    {
        Live, Reverse, Exact, NoOffer, NoChairman, NoSpare, NoReport, NoComprex, Droll,
        SkillDrain, Unspent, PriorTurn, Returned, Flipped, ChixiaoLive, Qixing, Chengying, TwoEnemies,
        Safe, WrongLink, NoFusionOffer, LostReport, Ash
    }

    private static MainPhase BlackoutMenu(Fixture f, ClientCard starter, params ClientCard[] cards)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        if (starter != null) menu.SummonableCards.Add(starter);
        foreach (var card in cards.Where(c => c != null))
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.Location == L.Hand ? 0 : 1));
        }
        return menu;
    }

    private static void PartnerAfterBlackout(BlackoutWindow window)
    {
        // #790. Baronne negated Raigeki. Applied summoned ALLOS, using
        // Daneen's ATK boost. Partner's second effect is still resolving.
        bool reverse = window == BlackoutWindow.Reverse;
        var f = new Fixture(3);
        f.Bot.LifePoints = window == BlackoutWindow.Exact ? 3000 : window == BlackoutWindow.Safe ? 3001 : 2700;
        var baronne = f.Enemy(0, window == BlackoutWindow.Qixing ? C.Qixing :
            window == BlackoutWindow.Chengying ? C.Chengying : 84815190);
        var chixiao = f.Enemy(3, C.Chixiao);
        if (window != BlackoutWindow.TwoEnemies) f.Enemy(1, 83755611);
        var monk = f.Enemy(6, 32519092);
        if (window == BlackoutWindow.SkillDrain) f.Enemy(0, 82732705, L.SpellZone);
        if (window == BlackoutWindow.Droll) f.Droll();
        if (window == BlackoutWindow.Unspent)
        {
            f.Resolve(baronne, 0);
            f.End();
        }
        else if (baronne.IsCode(84815190))
        {
            var spell = f.Add(C.Raigeki, L.SpellZone);
            f.Link(spell);
            f.Resolve(baronne, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.AI.OnChainSolved(2);
            f.Duel.SolvingChainIndex = 1;
            f.End();
            f.Move(spell, L.Grave);
        }
        if (window == BlackoutWindow.PriorTurn)
        {
            f.Turn(4, 1);
            f.Turn(5, 0);
        }
        if (window == BlackoutWindow.Returned)
        {
            f.Move(baronne, L.Grave);
            f.Move(baronne, L.MonsterZone);
        }
        if (window == BlackoutWindow.Flipped)
        {
            ChangePosition(f, baronne, CardPosition.FaceDownDefence);
            ChangePosition(f, baronne, CardPosition.FaceUpAttack);
        }
        if (window == BlackoutWindow.NoComprex) f.Add(C.Comprex, L.Removed);
        var report = window == BlackoutWindow.NoReport ? null : f.Add(C.Report, L.Grave);
        var chairman = window == BlackoutWindow.NoChairman ? null : f.Add(C.Chairman, L.Hand);
        var spare = window == BlackoutWindow.NoSpare ? null : f.Add(C.Daneen, L.Hand);
        var old = f.Add(C.Daneen, L.Grave);
        var previous = f.Add(C.Selande, L.Grave);
        var misc = f.Add(C.Misc, L.Removed);
        var raptor = f.Add(C.Raptor, L.Grave);
        var squads = Enumerable.Range(0, 3).Select(i => f.Add(C.Squad, L.Grave)).ToArray();
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        var daneen = f.Add(C.Daneen, L.Grave);
        var selande = f.Add(C.Selande, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        f.Resolve(daneen, 2);
        f.Observe(allos, attack: 3400);
        f.End();
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Link(partner, 1);
        if (window != BlackoutWindow.ChixiaoLive)
        {
            f.Link(chixiao, 1);
            f.Target(partner);
        }
        var blackout = f.Enemy(4, 14821890, L.SpellZone);
        f.Resolve(blackout);
        f.Duel.CurrentChainInfo[f.Duel.SolvingChainIndex - 1] = new ChainInfo(blackout, 1, 0);
        f.Target(monk, allos, partner);
        f.Move(partner, L.Grave);
        f.Move(allos, L.Grave);
        f.Move(monk, L.Grave);
        while (f.Duel.SolvingChainIndex > 1)
        {
            f.AI.OnChainSolved(f.Duel.SolvingChainIndex);
            f.Duel.SolvingChainIndex--;
        }
        var offers = new[] { chairman, spare, selande, daneen, raptor, old, previous, misc }.Concat(squads)
            .Where(c => c != null && (window != BlackoutWindow.NoOffer || c != daneen && c != old)).ToArray();
        if (reverse) Array.Reverse(offers);
        if (window == BlackoutWindow.WrongLink)
        {
            f.Duel.SolvingChainIndex = 2;
            Check(f.AI.Executor.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false) == null,
                "Leave Chixiao's link alone while Partner waits");
            return;
        }
        bool sweep = window == BlackoutWindow.Live || reverse || window == BlackoutWindow.Exact ||
            window == BlackoutWindow.NoFusionOffer || window == BlackoutWindow.LostReport || window == BlackoutWindow.Ash;
        var chosen = f.Pick(HintMsg.SpSummon, offers);
        Check((sweep ? chosen == daneen || chosen == old : chosen == selande || chosen == previous) && !f.AI.HaveSelectedCards(),
            "Revive only an offered Graveyard Daneen for the Blackout recovery, window " + window);
        if (!sweep) return;

        // Test the expected follow-up independently even on the predecessor.
        if (chosen == old) daneen = old;
        f.Move(daneen, L.MonsterZone, 2);
        daneen.IsSpecialSummoned = true;
        daneen.Position = (int)CardPosition.FaceUpDefence;
        f.End();
        f.Move(blackout, L.Grave);
        ClientCard starter = null;
        if (window == BlackoutWindow.Ash) f.Ash(daneen);
        else
        {
            f.Resolve(daneen);
            var offer = f.Card(C.Selande);
            Check(f.Pick(HintMsg.AddToHand, f.Card(C.Chairman), f.Card(C.Partner), offer) == offer,
                "Save the Normal Summon for Selande, window " + window);
            starter = f.Add(C.Selande, L.Hand);
            f.End();
        }
        var menu = reverse ? BlackoutMenu(f, starter, daneen, chairman, report) :
            BlackoutMenu(f, starter, report, chairman, daneen);
        var action = f.AI.OnSelectIdleCmd(menu);
        Check(action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == daneen && !f.AI.HaveSelectedCards(),
            "Fuse before spending Report or the Normal Summon, window " + window);
        f.Resolve(daneen, 1);
        if (window == BlackoutWindow.LostReport) f.Move(report, L.Removed);
        var boss = f.Extra(C.Comprex);
        var evolved = f.Extra(C.Evolved);
        var fusions = new[] { evolved, f.Extra(C.Allos), f.Extra(C.Velox), boss }
            .Where(c => window != BlackoutWindow.NoFusionOffer || c != boss).ToArray();
        if (reverse) Array.Reverse(fusions);
        bool fallback = window == BlackoutWindow.NoFusionOffer || window == BlackoutWindow.LostReport;
        var fusion = f.Pick(HintMsg.SpSummon, fusions);
        Check(fusion == (fallback ? evolved : boss), "Recheck the excavation and Fusion offers, window " + window);
        if (fallback) return;
        var materials = new[] { starter, chairman, spare, daneen }.Where(c => c != null).ToList();
        if (reverse) materials.Reverse();
        if (fusion == boss)
            for (int i = 0; i < 3; i++)
                materials.Remove(f.Pick(HintMsg.FusionMaterial, materials.ToArray()));
        Check(starter == null ? materials.Count == 0 : materials.Count == 1 && materials[0] == starter,
            "Spend Chairman and both Daneens, window " + window);
        foreach (var card in new[] { chairman, spare, daneen }) f.Move(card, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        f.End();
        menu = BlackoutMenu(f, starter, report);
        action = f.AI.OnSelectIdleCmd(menu);
        Check(action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == report &&
            !f.AI.HaveSelectedCards(), "Excavate before committing Selande, window " + window);
        f.Resolve(report, 1);
        f.Move(report, L.Removed);
        f.End();
        Check(f.AI.OnSelectEffectYn(boss, f.Desc(boss, 1)) && report.Location == L.Removed,
            "Clear the opposing monsters after paying for Report, window " + window);
    }

    private enum FullmetalWall
    {
        Live, Reverse, NoDaneen, NoBattle, SpentBoost, ResetBoost, PriorTurn, NoEquip,
        NoBoss, Tie, NoDeckDaneen, Ash, LostPartner, NoBossOffer
    }

    private static void BattleLastFullmetal(FullmetalWall window)
    {
        // #489, turn six. Report drew Fullmetal's negate while ALLOS
        // was in defense. Partner's revival offers two Graveyard Daneens.
        var f = new Fixture(6);
        bool reverse = window == FullmetalWall.Reverse;
        f.Bot.LifePoints = 600;
        var dragon = f.Enemy(1, C.Fullmetal);
        var max = f.Enemy(4, C.MaxMetalmorph, L.SpellZone);
        if (window != FullmetalWall.NoEquip) max.SetEquipTarget(dragon);
        f.Observe(dragon, attack: window == FullmetalWall.NoEquip ? 3400 : window == FullmetalWall.Tie ? 4100 : 3800);
        f.Add(C.AshBlossomJoyousSpring, L.Hand);
        f.Add(C.Report, L.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        var allos = f.Add(C.Allos, L.MonsterZone, 1);
        allos.Position = (int)CardPosition.FaceUpDefence;
        f.Add(C.Allos, L.Grave);
        f.Add(C.Allos, L.Grave);
        var partner = f.Add(C.Partner, L.Grave);
        var researcher = f.Add(C.Selande, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var other = f.Add(C.Daneen, L.Grave);
        var third = window == FullmetalWall.NoDeckDaneen ? f.Add(C.Daneen, L.Grave) : null;
        var chairman = f.Add(C.Chairman, L.Grave);
        var second = f.Add(C.Chairman, L.Grave);
        if (window == FullmetalWall.SpentBoost || window == FullmetalWall.ResetBoost)
        {
            f.Resolve(other, 2);
            f.End();
            if (window == FullmetalWall.ResetBoost)
            {
                f.Turn(7, 1);
                f.Turn(8, 0);
            }
        }
        var report = f.Add(C.Report, L.Grave);
        f.Link(report, 1);
        f.Move(report, L.Removed);
        f.Resolve(dragon, 1);
        f.Duel.NegatedChainIndexList.Add(1);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.End();
        if (window == FullmetalWall.PriorTurn)
        {
            f.Turn(7, 1);
            f.Turn(8, 0);
        }
        if (window == FullmetalWall.NoBoss) f.Add(C.Comprex, L.Removed);
        f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = window != FullmetalWall.NoBattle };
        f.Resolve(allos, 1);
        f.Target(partner);
        f.Move(partner, L.MonsterZone, 2);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Resolve(partner, 1);
        var offers = new[] { researcher, daneen, other, third, chairman, second }
            .Where(c => c != null && (window != FullmetalWall.NoDaneen || !c.IsCode(C.Daneen))).ToArray();
        if (reverse) Array.Reverse(offers);
        bool attack = window == FullmetalWall.Live || reverse || window == FullmetalWall.ResetBoost ||
            window == FullmetalWall.NoDeckDaneen || window == FullmetalWall.Ash ||
            window == FullmetalWall.LostPartner || window == FullmetalWall.NoBossOffer;
        var chosen = f.Pick(HintMsg.SpSummon, offers);
        Check((attack ? chosen == daneen || chosen == other || third != null && chosen == third : chosen == researcher) && !f.AI.HaveSelectedCards(),
            "Revive an offered Daneen only with a live boosted COMPREX attack, window " + window);
        if (!attack) return;

        // Exercise the remaining choices independently on the predecessor.
        if (chosen == other || third != null && chosen == third) daneen = chosen;
        f.Move(daneen, L.MonsterZone, 3);
        daneen.IsSpecialSummoned = true;
        daneen.Position = (int)CardPosition.FaceUpDefence;
        f.End();
        ClientCard starter = null;
        if (window == FullmetalWall.Ash) f.Ash(daneen);
        else
        {
            f.Resolve(daneen);
            var offer = f.Card(C.Selande);
            Check(f.Pick(HintMsg.AddToHand, f.Card(C.Partner), offer, f.Card(C.Squad), f.Card(C.Chairman)) == offer,
                "Find Selande for the remaining Normal Summon, window " + window);
            starter = f.Add(C.Selande, L.Hand);
            f.End();
        }
        var menu = BlackoutMenu(f, starter, daneen);
        var play = f.AI.OnSelectIdleCmd(menu);
        bool extend = starter != null && window != FullmetalWall.NoDeckDaneen;
        Check((extend ? play.Action == Cmd.Summon && menu.SummonableCards[play.Index] == starter :
            play.Action == Cmd.Activate && menu.ActivableCards[play.Index] == daneen) && !f.AI.HaveSelectedCards(),
            "Use the Normal Summon first only to recruit another Daneen, window " + window);
        ClientCard extra = null;
        if (extend)
        {
            f.Normal(starter);
            f.Resolve(starter);
            var offered = f.Card(C.Daneen);
            Check(f.Pick(HintMsg.SpSummon, f.Card(C.Squad), offered, f.Card(C.Chairman)) == offered,
                "Recruit the remaining Daneen to preserve ALLOS, window " + window);
            extra = f.Add(C.Daneen, L.MonsterZone, 4);
            extra.IsSpecialSummoned = true;
            f.End();
            f.Resolve(starter, 2);
            f.Move(starter, L.Deck);
            Check(f.Pick(HintMsg.Disable, dragon, max, allos) == max,
                "Disable the active equip before battle, window " + window);
            f.Disable(max);
            f.Observe(dragon, attack: 3400);
            f.End();
            menu = BlackoutMenu(f, null, daneen, extra);
            play = f.AI.OnSelectIdleCmd(menu);
            Check(play.Action == Cmd.Activate && menu.ActivableCards[play.Index].IsCode(C.Daneen),
                "Fuse after Selande disables the equip, window " + window);
        }
        f.Resolve(daneen, 1);
        if (window == FullmetalWall.LostPartner) f.Move(partner, L.Grave);
        var boss = f.Extra(C.Comprex);
        var fusions = f.Bot.ExtraDeck.Where(c => c.IsCode(C.Evolved, C.Velox) ||
            c == boss && window != FullmetalWall.NoBossOffer).ToArray();
        if (reverse) Array.Reverse(fusions);
        var fusion = f.Pick(HintMsg.SpSummon, fusions);
        bool fallback = window == FullmetalWall.NoBossOffer || window == FullmetalWall.LostPartner;
        Check(fallback ? fusion.IsCode(C.Evolved) : fusion == boss,
            "Recheck the offered Fusion and Partner at resolution, window " + window);
        if (fallback) return;
        var materials = new[] { extend ? extra : starter, allos, partner, daneen }.Where(c => c != null).ToList();
        if (reverse) materials.Reverse();
        if (fusion == boss)
            for (int i = 0; i < 3; i++)
                materials.Remove(f.Pick(HintMsg.FusionMaterial, materials.ToArray()));
        Check(materials.SequenceEqual(new[] { extend ? allos : starter }.Where(c => c != null)) &&
            !f.AI.HaveSelectedCards(), "Preserve ALLOS whenever both Daneens are available, window " + window);
        foreach (var card in new[] { extend ? extra : allos, partner, daneen }) f.Move(card, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        f.End();
        Check(f.AI.OnSelectEffectYn(daneen, f.Desc(daneen, 2)) && boss.Attack + 400 > dragon.Attack,
            "Take Daneen's 400 ATK boost to beat the equipped Fullmetal, window " + window);
    }

    private enum BurnCover
    {
        Live, Reverse, Exact, Above, NoRepos, NoGraveOffer, Droll, NoEquip, Disabled, SecondTarget,
        NoResponse, NoPartner, NoKnight, NoSelande, MissingPartnerOffer, MissingEquipOffer,
        SkillDrain, StillShielded, Returned, Reset
    }

    private static void DefendAfterStardust(BurnCover window)
    {
        // #489 after the Stardust trade. Move the only original ATK
        // burn target out of Attack Position before offering Report.
        var f = new Fixture(6);
        bool reverse = window == BurnCover.Reverse;
        f.Bot.LifePoints = window == BurnCover.Exact ? 3000 : window == BurnCover.Above ? 3001 : 600;
        var dragon = f.Enemy(1, C.Fullmetal);
        var max = f.Enemy(4, C.MaxMetalmorph, L.SpellZone);
        if (window != BurnCover.NoEquip) max.SetEquipTarget(dragon);
        f.Observe(dragon, disabled: window == BurnCover.Disabled,
            attack: window == BurnCover.NoEquip ? 3400 : 3800);
        if (window == BurnCover.Droll) f.Droll();
        var allos = f.Add(C.Allos, L.MonsterZone, 1);
        var spent = f.Add(C.Allos, L.Grave);
        var researcher = window == BurnCover.NoSelande ? null : f.Add(C.Selande, L.Grave);
        var partner = window == BurnCover.NoPartner ? null : f.Add(C.Partner, L.Grave);
        var set = f.Add(C.Report, L.SpellZone, 2);
        set.Position = (int)CardPosition.FaceDownDefence;
        var report = f.Add(C.Report, L.Grave);
        if (window == BurnCover.SecondTarget) f.Add(C.Raptor, L.MonsterZone, 3);
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        if (window != BurnCover.NoRepos) menu.ReposableCards.Add(allos);
        var offers = new[] { report, set, allos };
        if (reverse) Array.Reverse(offers);
        foreach (var card in offers)
        {
            if (window == BurnCover.NoGraveOffer && card == report) continue;
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card == set ? 0 : 1));
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        bool fallback = window == BurnCover.NoGraveOffer || window == BurnCover.Droll;
        // Without an excavation the inherited reposition logic already
        // defends against 3800. It must still decline the unavailable play.
        bool defend = window != BurnCover.NoRepos && window != BurnCover.NoEquip &&
            window != BurnCover.Disabled && window != BurnCover.SecondTarget && window != BurnCover.Above;
        Check((play.Action == Cmd.Repos && menu.ReposableCards[play.Index] == allos) == defend &&
            !f.AI.HaveSelectedCards(), "Cover the sole lethal burn target before Report, window " + window);
        if (!defend) return;
        allos.Position = (int)CardPosition.FaceUpDefence;
        menu.ReposableCards.Clear();
        play = f.AI.OnSelectIdleCmd(menu);
        if (fallback)
        {
            Check((play.Action != Cmd.Activate || menu.ActivableCards[play.Index] != report) &&
                !f.AI.HaveSelectedCards(), "No Graveyard excavation after the fallback, window " + window);
            return;
        }
        Check(play.Action == Cmd.Activate && menu.ActivableCards[play.Index] == report,
            "Offer the Graveyard effect with ALLOS in defense, window " + window);
        f.Link(report, 1);
        f.Move(report, L.Removed);
        if (window != BurnCover.NoResponse)
        {
            f.Resolve(dragon, 1);
            f.Duel.NegatedChainIndexList.Add(1);
        }
        f.End();
        if (window == BurnCover.Reset)
        {
            f.Turn(7, 1);
            f.Turn(8, 0);
        }
        if (window == BurnCover.NoKnight) f.Add(C.LittleKnight, L.Removed);
        if (window == BurnCover.SkillDrain) f.Enemy(3, 82732705, L.SpellZone);
        bool recover = window != BurnCover.NoResponse && window != BurnCover.NoPartner &&
            window != BurnCover.NoSelande && window != BurnCover.NoKnight &&
            window != BurnCover.Reset && window != BurnCover.SkillDrain;
        bool use = f.Activate(allos, 1);
        Check(use == recover && !f.AI.HaveSelectedCards(),
            "Use the defense position revival only with a live route, window " + window);
        if (!recover) return;
        if (window == BurnCover.MissingPartnerOffer)
        {
            Check(use && f.Pick(HintMsg.SpSummon, spent, researcher) == researcher,
                "Never return an absent Partner from the Graveyard");
            return;
        }
        var targets = new[] { spent, researcher, partner };
        if (reverse) Array.Reverse(targets);
        Check(use && f.Pick(HintMsg.SpSummon, targets) == partner, "Revive Partner ahead of Selande, window " + window);
        f.Resolve(allos, 1);
        f.Target(partner);
        f.Move(partner, L.MonsterZone, 2);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Resolve(partner, 1);
        var chairman = f.Add(C.Chairman, L.Grave);
        Check(f.Pick(HintMsg.SpSummon, reverse ? new[] { researcher, chairman } : new[] { chairman, researcher }) == researcher,
            "Use the offered Selande to strip Max, window " + window);
        f.Move(researcher, L.MonsterZone, 3);
        researcher.Position = (int)CardPosition.FaceUpDefence;
        f.End();
        f.Resolve(researcher, 2);
        f.Move(researcher, L.Deck);
        bool missing = window == BurnCover.MissingEquipOffer;
        var choices = missing ? new[] { dragon, allos } : new[] { dragon, allos, max };
        if (reverse) Array.Reverse(choices);
        Check(f.Pick(HintMsg.Disable, choices) == (missing ? dragon : max),
            "Disable only the offered equip, window " + window);
        f.End();
        bool stripped = !missing && window != BurnCover.StillShielded;
        if (stripped)
        {
            f.Disable(max);
            f.Observe(dragon, attack: 3400);
        }
        if (window == BurnCover.Returned) max.SetEquipTarget(null);
        bool link = stripped && window != BurnCover.Returned;
        var selected = ChooseExtra(f, C.Sheep, C.LittleKnight);
        Check(selected == (link ? C.LittleKnight : 0) && f.AI.HaveSelectedCards() == link,
            "Recheck Max before spending the Fusion for S:P, window " + window);
        if (!link) return;
        var materials = reverse ? new[] { allos, partner } : new[] { partner, allos };
        var first = selected == C.LittleKnight ? f.Pick(HintMsg.LinkMaterial, materials) : null;
        var second = first == null ? null : f.Pick(HintMsg.LinkMaterial, first == allos ? partner : allos);
        Check(first != second && (first == allos || second == allos), "Use ALLOS to unlock the Link trigger");
        f.AI.CleanSelectMaterials();
        f.Move(allos, L.Grave);
        f.Move(partner, L.Grave);
        var knight = f.Add(C.LittleKnight, L.MonsterZone, 6);
        Check(f.Activate(knight) && f.Pick(HintMsg.Remove, spent, dragon, chairman) == dragon,
            "Remove the exposed Fullmetal with S:P, window " + window);
    }

    private enum MetalCover
    {
        Live, Reverse, LastPoint, FirstPoint, TooLow, SafePartner, NoOffer, NoExtra, NoBoost,
        NoEquip, Unspent, NoBattleEffect, NoApplied, OtherTurn, NoRevival, Stopped
    }

    private static void CoverAfterFullmetal(MetalCover window)
    {
        // #489 L173. Both Reports were set on turn 2. Every attacker
        // has attacked, so neither existing ALLOS can pay for a revival.
        var f = new Fixture(4);
        var dragon = f.Enemy(1, C.Fullmetal);
        f.Enemy(0, 74892653);
        if (window != MetalCover.NoEquip)
        {
            f.Enemy(4, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
            f.Observe(dragon, attack: 3800);
        }
        var daneen = f.Add(C.Daneen);
        if (window != MetalCover.Unspent)
        {
            f.Link(daneen);
            f.Resolve(dragon, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        f.Move(daneen, L.Grave);
        var boosted = f.Add(C.Allos, L.MonsterZone, 2);
        if (window != MetalCover.NoBoost) f.Observe(boosted, attack: 3400);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        f.End();
        var applied = f.Add(C.Applied, L.SpellZone);
        if (window != MetalCover.NoApplied)
        {
            f.Resolve(applied);
            f.End();
        }
        f.Move(applied, L.Grave);
        var weak = f.Add(C.Allos, L.MonsterZone, 3);
        if (window == MetalCover.NoExtra) f.Add(C.Allos, L.Removed);
        var reports = new[] { f.Add(C.Report, L.SpellZone, 2), f.Add(C.Report, L.SpellZone, 1) };
        foreach (var card in reports) card.Position = (int)CardPosition.FaceDownDefence;
        f.Duel.Phase = DuelPhase.Damage;
        f.AI.OnNewPhase();
        if (window != MetalCover.NoBattleEffect)
        {
            var exposed = f.Enemy(2, C.Fullmetal);
            f.Resolve(boosted, 2);
            f.Move(exposed, L.Grave);
            f.End();
        }
        if (window == MetalCover.OtherTurn)
        {
            f.Turn(5, 1);
            f.Turn(6, 0);
        }
        f.Bot.LifePoints = window == MetalCover.FirstPoint ? 801 : window == MetalCover.TooLow ? 800 :
            window == MetalCover.LastPoint ? 1500 : window == MetalCover.SafePartner ? 1501 : 1000;
        boosted.Attacked = weak.Attacked = partner.Attacked = true;
        f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        bool reverse = window == MetalCover.Reverse;
        if (reverse) Array.Reverse(reports);
        var menu = FullmetalMenu(f, false, window == MetalCover.NoOffer ? new ClientCard[0] : reports);
        foreach (int id in new[] { C.LittleKnight, C.Masquerena, C.Princess, C.Sheep })
            menu.SpecialSummonableCards.Add(f.Extra(id));
        var action = f.AI.OnSelectIdleCmd(menu);
        bool cover = window == MetalCover.Live || reverse || window == MetalCover.FirstPoint ||
            window == MetalCover.LastPoint || window == MetalCover.Stopped || window == MetalCover.NoRevival;
        bool correct = cover ? action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == reports[0] :
            action.Action == Cmd.ToEndPhase;
        Check(correct && !f.AI.HaveSelectedCards(), "Use a set Report only to cover lethal damage, window " + window);
        if (!cover) return;

        var report = reports[0];
        report.Position = (int)CardPosition.FaceUpAttack;
        f.Resolve(report);
        if (window == MetalCover.Stopped)
        {
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(report, L.Grave);
            Check(f.Bot.GetMonsterCount() == 3 && !f.AI.HaveSelectedCards() && reports[1].IsFacedown(),
                "A stopped Report cannot spend materials or disturb its set duplicate");
            return;
        }
        var fresh = f.Extra(C.Allos);
        var fusions = new[] { f.Extra(C.Comprex), f.Extra(C.Velox), fresh };
        if (reverse) Array.Reverse(fusions);
        Check(f.Pick(HintMsg.SpSummon, fusions) == fresh, "Fuse into the remaining ALLOS, window " + window);
        var materials = new[] { f.Card(C.Squad), boosted, weak, partner };
        if (reverse) Array.Reverse(materials);
        var a = f.Pick(HintMsg.FusionMaterial, materials);
        var b = f.Pick(HintMsg.FusionMaterial, materials.Where(c => c != a &&
            (a == weak || a == boosted || c == weak || c == boosted)).ToArray());
        Check(a == weak && b == partner || b == weak && a == partner,
            "Keep the boosted ALLOS and spend the weaker copy with Partner, window " + window);
        f.Move(weak, L.Grave);
        f.Move(partner, L.Grave);
        f.Move(fresh, L.MonsterZone, 3);
        f.End();
        f.Move(report, L.Grave);
        if (window == MetalCover.NoRevival) f.Move(weak, L.Extra);
        var activate = f.Activate(fresh, 1);
        if (window == MetalCover.NoRevival)
        {
            Check(!activate && !f.AI.HaveSelectedCards(), "Avoid reviving a lethal liability when ALLOS left the Graveyard");
            return;
        }
        var targets = new[] { daneen, partner, weak };
        if (reverse) Array.Reverse(targets);
        Check(activate && f.Pick(HintMsg.SpSummon, targets) == weak,
            "Revive the spent ALLOS ahead of the smaller monsters, window " + window);
    }

    private enum FullmetalBurn
    {
        Live, Exact, LethalBattle, AboveBurn, NoEquip, Disabled, Spent, Reset,
        WarriorTie, WarriorAlone, WarriorSpent, WarriorDisabled
    }

    private enum ProtectedFusion
    {
        Live, Reverse, NoSet, MissingSquad, FailedConversion, NoFusion, LostRace,
        NoPartner, NoBattle, NoEquip, Reset, SpentBoost, NoBoss, Redirect, NoDruiswurm
    }

    private static void ShieldAgainstDruiswurm(ProtectedFusion window)
    {
        bool reverse = window == ProtectedFusion.Reverse;
        // #489, room 9922. T2 Ash stopped Applied and Spheres returned Partner.
        // T3 Chairman blocked Fullmetal, then two direct attacks left 2700 LP.
        var f = new Fixture(4);
        f.Bot.LifePoints = 2700;
        var partner = f.Add(window == ProtectedFusion.NoPartner ? C.Chairman : C.Partner, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        f.Add(C.Applied, L.Grave);
        f.Add(C.Chairman, L.Grave);
        var chairman = f.Add(C.Chairman, L.Grave);
        var left = f.Add(C.Report, L.SpellZone, 1);
        var right = f.Add(C.Report, L.SpellZone, 2);
        left.Position = right.Position = (int)CardPosition.FaceDownDefence;
        var darkness = f.Enemy(1, 88264978);
        var dragon = f.Enemy(2, C.Fullmetal);
        var magnamhut = f.Enemy(3, 33854624);
        if (window != ProtectedFusion.NoEquip)
            f.Enemy(1, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
        f.Observe(dragon, attack: 3800);
        darkness.IsSpecialSummoned = dragon.IsSpecialSummoned = magnamhut.IsSpecialSummoned = true;
        if (window != ProtectedFusion.NoSet)
            f.Duel.AddCard(L.SpellZone, 0, 1, 3, (int)CardPosition.FaceDownDefence);

        // T4 Maxx C resolved. During Selande's effect Druiswurm banished
        // Chairman and Harmonia destroyed Selande. Her recruit still resolved.
        f.Duel.Phase = DuelPhase.Draw;
        f.AI.OnNewPhase();
        var maxx = f.Enemy(0, 23434538, L.Hand);
        f.Resolve(maxx);
        f.Move(maxx, L.Grave);
        f.End();
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewPhase();
        f.Normal(selande, 2);
        f.Resolve(selande);
        f.Move(chairman, L.Removed);
        var druiswurm = f.Enemy(0, C.BystialDruiswurm);
        var harmonia = f.Enemy(4, 70088809);
        druiswurm.IsSpecialSummoned = harmonia.IsSpecialSummoned = true;
        f.Move(selande, L.Grave);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 2);
        daneen.IsSpecialSummoned = true;
        f.End();
        if (window == ProtectedFusion.SpentBoost)
        {
            f.Resolve(f.Add(C.Daneen, L.Grave), 2);
            f.End();
        }
        f.Link(daneen);
        f.Resolve(dragon, 1);
        f.Duel.NegatedChainIndexList.Add(1);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.Bot.LifePoints = 2300;
        f.End();

        if (window == ProtectedFusion.Reset)
        {
            f.Turn(5, 1);
            f.Turn(6, 0);
        }
        if (window == ProtectedFusion.NoBoss) f.Add(C.Comprex, L.Removed);
        if (window == ProtectedFusion.NoDruiswurm) f.Move(druiswurm, L.Removed);
        if (window == ProtectedFusion.Redirect) f.Enemy(0, 30241314, L.SpellZone); // Macro Cosmos

        Func<ClientCard[], ClientCard> activate = cards =>
        {
            var menu = f.Duel.MainPhase = new MainPhase
            {
                CanEndPhase = true, CanBattlePhase = window != ProtectedFusion.NoBattle
            };
            if (reverse) Array.Reverse(cards);
            foreach (var card in cards.Where(c => c != null))
            {
                menu.ActivableIndexes.Add(menu.ActivableCards.Count);
                menu.ActivableCards.Add(card);
                menu.ActivableDescs.Add(f.Desc(card, card.IsCode(C.Allos, C.Daneen, C.Squad) ? 1 : 0));
            }
            var play = f.AI.OnSelectIdleCmd(menu);
            return play.Action == Cmd.Activate ? menu.ActivableCards[play.Index] : null;
        };
        bool recover = window <= ProtectedFusion.LostRace;
        var chosen = activate(new[] { right, left, window == ProtectedFusion.NoPartner ? null : partner, daneen });
        Check((recover ? chosen == right || chosen == left : chosen == daneen) && !f.AI.HaveSelectedCards(),
            "Use set Report before Daneen only with a protected Fusion available, window " + window);
        if (!recover) return;

        // Test the follow-up independently even on the predecessor.
        var report = chosen == left ? left : right;
        f.Resolve(report);
        var allos = f.Extra(C.Allos);
        var offer = f.Card(C.Squad);
        var options = new[] { f.Card(C.Chairman), partner, offer, daneen, f.Card(C.Selande) };
        if (reverse) Array.Reverse(options);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), allos) == allos &&
            f.Pick(HintMsg.FusionMaterial, options) == offer &&
            f.Pick(HintMsg.FusionMaterial, daneen) == daneen, "ALLOS uses deck Squad and field Daneen");
        var squad = f.Add(C.Squad, L.Grave);
        f.Move(daneen, L.Grave);
        f.Move(allos, L.MonsterZone, 2);
        allos.IsSpecialSummoned = true;
        f.Move(report, L.Grave);
        f.End();
        Check(!f.AI.OnSelectEffectYn(daneen, f.Desc(daneen, 2)) && activate(new[] { allos, partner }) == partner,
            "Keep the boost and summon Partner before using ALLOS");
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Resolve(partner, 1);
        var revive = new[] { selande, chairman, squad, daneen }
            .Where(c => c != squad || window != ProtectedFusion.MissingSquad).ToArray();
        if (reverse) Array.Reverse(revive);
        Check(f.Pick(HintMsg.SpSummon, revive) == (window == ProtectedFusion.MissingSquad ? selande : squad),
            "Revive an offered Squad or fall back to Selande, window " + window);
        if (window == ProtectedFusion.MissingSquad) return;
        f.Move(squad, L.MonsterZone, 3);
        squad.Position = (int)CardPosition.FaceUpDefence;
        squad.IsSpecialSummoned = true;
        f.End();
        Check(activate(new[] { allos, squad }) == squad && f.Pick(HintMsg.Target, partner, squad) == squad,
            "Convert Squad before ALLOS pays its attack");
        f.Resolve(squad, 1);
        if (window == ProtectedFusion.FailedConversion)
        {
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            Check(activate(new[] { allos }) != allos, "Do not give up the ALLOS attack after a negated conversion");
            return;
        }
        f.ChangeRace(squad);
        var milled = f.Add(C.Daneen, L.Grave);
        f.End();
        Check(!f.AI.OnSelectEffectYn(milled, f.Desc(milled, 2)), "Keep the boost even if Squad mills a Daneen");
        bool pay = activate(new[] { allos }) == allos;
        f.Link(allos, 1);
        var target = pay ? f.Pick(HintMsg.SpSummon, selande, milled, daneen) : null;
        Check((target == milled || target == daneen) && !f.AI.HaveSelectedCards(),
            "Recover an offered Daneen using ALLOS, window " + window);
        if (target == milled) daneen = milled;
        f.Target(daneen);
        f.Duel.SolvingChainIndex = 1;
        f.Move(daneen, L.MonsterZone, 0);
        daneen.IsSpecialSummoned = true;
        f.End();
        Check(activate(new[] { daneen }) == daneen, "Use Daneen's unspent Fusion after the stopped search");
        f.Resolve(daneen, 1);
        var boss = f.Extra(C.Comprex);
        var fusions = new[] { f.Extra(C.Evolved), boss, f.Extra(C.Allos) }
            .Where(c => c != boss || window != ProtectedFusion.NoFusion).ToArray();
        if (reverse) Array.Reverse(fusions);
        var fusion = f.Pick(HintMsg.SpSummon, fusions);
        Check(fusion == (window == ProtectedFusion.NoFusion ? f.Extra(C.Evolved) : boss),
            "Use only offered Fusions after the revival, window " + window);
        if (window == ProtectedFusion.NoFusion) return;
        var materials = new[] { partner, daneen, allos, squad }.ToList();
        if (reverse) materials.Reverse();
        if (fusion == boss)
            for (int i = 0; i < 3; i++)
                materials.Remove(f.Pick(HintMsg.FusionMaterial, materials.ToArray()));
        bool third = materials.Count == 1 && materials[0] != partner;
        if (window == ProtectedFusion.LostRace) f.Observe(squad);
        var last = third ? f.AI.OnSelectCard(materials, 0, 1, HintMsg.FusionMaterial, true) : null;
        Check(third && last != null && (window == ProtectedFusion.LostRace ? last.Count == 0 :
            last.SequenceEqual(materials)), "Add the third Dinosaur only while the conversion is live, window " + window);
        if (window == ProtectedFusion.LostRace) return;
        foreach (var material in new[] { partner, allos, squad, daneen }) f.Move(material, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        boss.IsSpecialSummoned = true;
        f.End();
        Check(f.AI.OnSelectEffectYn(daneen, f.Desc(daneen, 2)), "Take the 400 boost on COMPREX");
        f.Resolve(daneen, 2);
        f.Observe(boss, attack: 4100);
        f.End();
        f.Duel.Phase = DuelPhase.BattleStart;
        f.AI.OnNewPhase();
        var battle = f.Duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(boss);
        var attack = f.AI.OnSelectBattleCmd(battle);
        var defenders = new[] { druiswurm, darkness, dragon, magnamhut, harmonia };
        if (reverse) Array.Reverse(defenders);
        var hit = f.AI.OnSelectCard(defenders, 1, 1, HintMsg.AttackTarget, true).SingleOrDefault();
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack &&
            hit == (window == ProtectedFusion.NoSet ? dragon : darkness),
            "Prefer a non-Machine against a possible Time Engine, window " + window);
    }

    private enum ReportBurn
    {
        Live, Reverse, Exact, Above, Defense, Disabled, Absent, Spent, Reset, Pending, NoEquip, Comprex
    }

    private static void WaitForFullmetal(ReportBurn window)
    {
        // The previous turn's negate stopped Daneen. A fresh Fullmetal can
        // now burn for 3000 before either set Report can use ALLOS.
        var f = new Fixture(5, 1);
        var boss = f.Add(window == ReportBurn.Comprex ? C.Comprex : C.Allos);
        f.Observe(boss, attack: boss.Data.Attack + 400);
        if (window == ReportBurn.Defense) boss.Position = (int)CardPosition.FaceUpDefence;
        var left = f.Add(C.Report, L.SpellZone, 1);
        var right = f.Add(C.Report, L.SpellZone, 2);
        left.Position = right.Position = (int)CardPosition.FaceDownDefence;
        f.Enemy(0, C.BystialDruiswurm);
        var dragon = f.Enemy(2, C.Fullmetal);
        if (window == ReportBurn.Absent) f.Move(dragon, L.Grave);
        else if (window != ReportBurn.NoEquip)
        {
            f.Enemy(1, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
            f.Observe(dragon, disabled: window == ReportBurn.Disabled, attack: 3800);
        }
        f.Bot.LifePoints = window == ReportBurn.Exact ? 3000 : window == ReportBurn.Above ? 3001 :
            window == ReportBurn.Comprex ? 3500 : 2500;
        if (window == ReportBurn.Spent || window == ReportBurn.Pending || window == ReportBurn.Reset)
        {
            var maxx = f.Enemy(0, 23434538, L.Hand);
            f.Link(maxx);
            f.Move(maxx, L.Grave);
            var ash = f.Add(C.AshBlossomJoyousSpring, L.Hand);
            f.Link(ash);
            f.Move(ash, L.Grave);
            if (window == ReportBurn.Pending) f.Link(dragon, 1);
            else
            {
                f.Resolve(dragon, 1);
                f.Duel.NegatedChainIndexList.Add(2);
                f.AI.OnChainSolved(3);
                f.Duel.SolvingChainIndex = 2;
                f.AI.OnChainSolved(2);
                f.Duel.SolvingChainIndex = 1;
                f.End();
                if (window == ReportBurn.Reset)
                {
                    f.Turn(6, 0);
                    f.Turn(7, 1);
                }
            }
        }
        f.Duel.Phase = DuelPhase.Draw;
        var offers = window == ReportBurn.Reverse ? new[] { left, right } : new[] { right, left };
        int use = f.AI.OnSelectChain(offers, offers.Select(c => f.Desc(c, 0)).ToArray(), new[] { false, false }, 0);
        bool wait = window == ReportBurn.Live || window == ReportBurn.Reverse || window == ReportBurn.Exact ||
            window == ReportBurn.Reset || window == ReportBurn.NoEquip || window == ReportBurn.Comprex;
        Check((wait ? use == -1 : use == 0) && !f.AI.HaveSelectedCards(),
            "Wait on Report only when a fresh Fullmetal can burn for lethal, window " + window);
    }

    private static void RefuseFullmetalBurn(FullmetalBurn window)
    {
        var f = new Fixture(5, 1);
        var dragon = f.Enemy(1, C.Fullmetal);
        bool tie = window == FullmetalBurn.WarriorTie || window == FullmetalBurn.WarriorAlone ||
            window == FullmetalBurn.WarriorSpent || window == FullmetalBurn.WarriorDisabled;
        if (window != FullmetalBurn.NoEquip)
        {
            f.Enemy(4, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
            f.Observe(dragon, disabled: window == FullmetalBurn.Disabled || window == FullmetalBurn.WarriorDisabled,
                attack: 3800);
        }
        if (window == FullmetalBurn.Spent || window == FullmetalBurn.Reset || window == FullmetalBurn.WarriorSpent)
        {
            var report = f.Add(C.Report, L.SpellZone);
            f.Link(report);
            f.Resolve(dragon, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(report, L.Grave);
            if (window == FullmetalBurn.Reset)
            {
                f.Turn(6, 0);
                f.Turn(7, 1);
            }
        }
        // Once the first ALLOS took 400 damage, Stardust Warrior could
        // tie the other copy while the same unused negate remained live.
        if (window == FullmetalBurn.WarriorAlone)
        {
            var max = f.Duel.Fields[1].SpellZone[4];
            max.SetEquipTarget(null);
            f.Move(max, L.Grave);
            f.Move(dragon, L.Grave);
        }
        var attacker = tie ? f.Enemy(0, 74892653) : dragon;
        var allos = f.Add(C.Allos);
        f.Bot.LifePoints = tie ? 600 : window == FullmetalBurn.LethalBattle ? 800 :
            window == FullmetalBurn.AboveBurn ? 3001 : window == FullmetalBurn.Exact ? 3000 : 1000;
        f.Duel.Phase = DuelPhase.BattleStep;
        f.AI.OnNewPhase();
        f.Bot.BattlingMonster = allos;
        f.Bot.UnderAttack = true;
        f.Duel.Fields[1].BattlingMonster = attacker;
        f.AI.OnAttack();
        bool refuse = window == FullmetalBurn.Live || window == FullmetalBurn.Exact || window == FullmetalBurn.Reset ||
            window == FullmetalBurn.NoEquip || window == FullmetalBurn.WarriorTie;
        Check(f.AI.OnSelectEffectYn(allos, f.Desc(allos, 2)) == !refuse &&
            f.AI.OnSelectEffectYn(allos, -1) == !refuse && !f.AI.HaveSelectedCards(),
            "Avoid a lethal Fullmetal response when battle damage is survivable, window " + window);
    }

    private enum HandReportWindow
    {
        Live, Reverse, FirstPoint, LastPoint, AlreadyEnough, OneShort, NoBattle, NoSummon,
        MissingReport, NoSecondAllos, Blocker, SpentAttack, Oath, DirectBlocked,
        LostMaterial, Negated, AlreadyLethalAtSummon, OneShortAtSummon, NoBattleAtSummon
    }

    private static void HandReportFinish(HandReportWindow window)
    {
        // Qixing branch of 790. Only the unknown set remains after Raigeki.
        bool reverse = window == HandReportWindow.Reverse;
        var f = new Fixture(3);
        f.Duel.AddCard(L.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        if (window == HandReportWindow.DirectBlocked)
        {
            var knight = f.Add(C.LittleKnight, L.MonsterZone, 5);
            var target = f.Enemy(0, C.Qixing, L.Grave);
            f.Resolve(knight);
            f.Target(target);
            f.Move(target, L.Removed);
            f.End();
            f.Move(knight, L.Grave);
        }
        var grave = f.Add(C.Report, L.Grave);
        var chairman = f.Add(C.Chairman, L.Hand);
        var daneen = f.Add(C.Daneen, L.Hand);
        f.Add(C.Allos, L.Grave);
        var applied = f.Add(C.Applied, L.SpellZone, 2);
        f.Resolve(applied);
        var boost = f.Add(C.Daneen, L.Grave);
        var selande = f.Add(C.Selande, L.Grave);
        var first = f.Add(C.Allos, L.MonsterZone, 2);
        first.IsSpecialSummoned = true;
        f.End();
        f.Move(applied, L.Grave);
        f.Resolve(boost, 2);
        f.Observe(first, attack: 3400);
        f.End();
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Resolve(partner, 1);
        f.Move(selande, L.MonsterZone, 3);
        selande.Position = (int)CardPosition.FaceUpDefence;
        selande.IsSpecialSummoned = true;
        f.End();
        f.Resolve(selande, 1);
        var hand = f.Add(C.Report, L.Hand);
        f.End();
        f.Bot.LifePoints = reverse ? 2400 : 1800;
        var enemy = f.Duel.Fields[1];
        if (window == HandReportWindow.FirstPoint) enemy.LifePoints = 7901;
        if (window == HandReportWindow.LastPoint) enemy.LifePoints = 8900;
        if (window == HandReportWindow.AlreadyEnough) enemy.LifePoints = 7900;
        if (window == HandReportWindow.OneShort) enemy.LifePoints = 8901;
        if (window == HandReportWindow.NoSecondAllos) f.Move(f.Extra(C.Allos), L.Removed);
        if (window == HandReportWindow.Blocker)
            f.Duel.AddCard(L.MonsterZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        if (window == HandReportWindow.SpentAttack) first.Attacked = true;
        if (window == HandReportWindow.Oath)
        {
            f.Resolve(first, 1);
            f.Target(boost);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }

        var menu = f.Duel.MainPhase = new MainPhase
        {
            CanEndPhase = true, CanBattlePhase = window != HandReportWindow.NoBattle
        };
        var normal = reverse ? new[] { chairman, daneen } : new[] { daneen, chairman };
        foreach (var card in normal)
        {
            if (window == HandReportWindow.NoSummon) continue;
            card.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
            card.ActionIndex[(int)Cmd.SetMonster] = menu.MonsterSetableCards.Count;
            menu.MonsterSetableCards.Add(card);
        }
        foreach (int id in new[] { C.LittleKnight, C.Wolf, C.Princess, C.Sheep })
            if (f.Bot.HasInExtra(id)) menu.SpecialSummonableCards.Add(f.Extra(id));
        menu.SpellSetableCards.Add(hand);
        var actions = new[] { grave, chairman, first, selande, hand };
        if (reverse) Array.Reverse(actions);
        foreach (var card in actions)
        {
            if (card == hand && window == HandReportWindow.MissingReport ||
                card == first && window == HandReportWindow.Oath) continue;
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card == grave || card == first ? 1 : card == selande ? 2 : 0));
        }
        if (window == HandReportWindow.Live)
            Check(f.AI.OnSelectChain(new[] { hand }, new[] { f.Desc(hand, 0) }, new[] { false }, 0) == -1,
                "Wait for the Normal Summon offer before using hand Report");
        var play = f.AI.OnSelectIdleCmd(menu);
        bool attempt = window == HandReportWindow.Live || reverse || window == HandReportWindow.FirstPoint ||
            window == HandReportWindow.LastPoint || window == HandReportWindow.LostMaterial ||
            window == HandReportWindow.Negated || window == HandReportWindow.AlreadyLethalAtSummon ||
            window == HandReportWindow.OneShortAtSummon || window == HandReportWindow.NoBattleAtSummon;
        Check(play.Action == Cmd.Activate && menu.ActivableCards[play.Index] == (attempt ? hand : grave) &&
            !f.AI.HaveSelectedCards(), "Choose the correct Report instance without queued materials, window " + window);
        if (!attempt) return;

        // Supply the same observed resolution independently of the idle assertion.
        f.Move(hand, L.SpellZone, 2);
        f.Resolve(hand);
        if (window == HandReportWindow.Negated)
        {
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(hand, L.Grave);
            menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
            chairman.ActionIndex[(int)Cmd.Summon] = 0;
            menu.SummonableCards.Add(chairman);
            Check(f.AI.OnSelectIdleCmd(menu).Action != Cmd.Summon && f.Bot.Hand.Contains(daneen) &&
                f.Bot.GetMonsters().Contains(selande) && !f.AI.HaveSelectedCards(),
                "A negated Report cannot make Chairman lethal");
            var other = f.Add(C.Report, L.SpellZone, 1);
            other.Position = (int)CardPosition.FaceDownDefence;
            f.Turn(4, 1);
            f.Enemy(1, C.Chixiao);
            other.Position = (int)CardPosition.FaceUpAttack;
            f.Resolve(other);
            var allos = f.Extra(C.Allos);
            var squad = f.Card(C.Squad);
            Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), allos) == allos &&
                f.Pick(HintMsg.FusionMaterial, selande, chairman, daneen, squad, first) == squad &&
                f.Pick(HintMsg.FusionMaterial, first, daneen) == daneen && !f.AI.HaveSelectedCards(),
                "A later Report can still use the offered deck Squad after a stopped finish");
            f.End();
            return;
        }

        bool lost = window == HandReportWindow.LostMaterial;
        if (lost) f.Move(selande, L.Removed);
        var second = f.Extra(C.Allos);
        var offers = new[] { f.Extra(C.Velox), second, f.Extra(C.Comprex), f.Extra(C.Evolved) };
        if (reverse) Array.Reverse(offers);
        Check(f.Pick(HintMsg.SpSummon, offers) == second, "Use a second GMX attacker, window " + window);
        var materials = new[] { chairman, partner, first, daneen, selande }.Where(c => c.Location != L.Removed).ToList();
        if (reverse) materials.Reverse();
        var a = f.Pick(HintMsg.FusionMaterial, materials.ToArray());
        var rest = materials.Where(c => c != a && (a == first || a == daneen ||
            c == first || c == daneen)).ToArray();
        var b = f.Pick(HintMsg.FusionMaterial, rest);
        if (lost)
        {
            Check(materials.Contains(a) && rest.Contains(b) && a != b && !f.AI.HaveSelectedCards(),
                "Replan using only the actual offers after the defending Selande leaves");
            f.End();
            return;
        }
        Check(a == selande && b == daneen || a == daneen && b == selande,
            "Keep Chairman, Partner and boosted ALLOS for battle, window " + window);
        f.Move(selande, L.Grave);
        f.Move(daneen, L.Grave);
        f.Move(second, L.MonsterZone, 3);
        second.IsSpecialSummoned = true;
        f.End();
        f.Move(hand, L.Grave);

        if (window == HandReportWindow.AlreadyLethalAtSummon) enemy.LifePoints = 7900;
        if (window == HandReportWindow.OneShortAtSummon) enemy.LifePoints = 8901;
        bool battle = window != HandReportWindow.NoBattleAtSummon;
        menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = battle };
        chairman.ActionIndex[(int)Cmd.Summon] = 0;
        menu.SummonableCards.Add(chairman);
        menu.MonsterSetableCards.Add(chairman);
        bool finish = battle && enemy.LifePoints > 7900 && enemy.LifePoints <= 8900;
        Check((f.AI.OnSelectIdleCmd(menu).Action == Cmd.Summon) == finish && !f.AI.HaveSelectedCards(),
            "Only normal Chairman when the observed attackers need its damage, window " + window);
        if (!finish) return;
        f.Normal(chairman);
        menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (var card in new[] { first, second })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, 1));
        }
        Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.ToBattlePhase && !f.AI.HaveSelectedCards() &&
            first.Attack + second.Attack + partner.Attack + chairman.Attack == 8900,
            "Keep both ALLOS attacks and enter battle, window " + window);
    }

    private enum EvolvedAttack
    {
        Live, Reverse, Narrow, Tied, Stronger, Dangerous, Hidden, Defence, Multiple, NoBlocker,
        NoPartner, NoChairman, ChairmanGone, MissingEvolved, MissingAllos, Spent, Revival, DirectLock, NewTurn
    }

    private static void AttackAfterChairman(EvolvedAttack window)
    {
        var f = new Fixture(2);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 1);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.Observe(evolved, attack: 2800);
        f.Observe(allos, attack: 3400);
        var partner = f.Add(C.Partner, L.Hand);
        if (window != EvolvedAttack.NoPartner)
        {
            f.Resolve(partner);
            f.Move(partner, L.MonsterZone, 3);
            f.End();
        }
        var chairman = f.Add(C.Chairman, L.MonsterZone, 0);
        chairman.Position = (int)CardPosition.FaceUpDefence;
        if (window != EvolvedAttack.NoChairman)
        {
            f.Resolve(chairman, 1);
            f.End();
        }
        if (window == EvolvedAttack.ChairmanGone) f.Move(chairman, L.Grave);
        if (window == EvolvedAttack.Revival)
        {
            f.Resolve(allos, 1);
            f.End();
        }
        if (window == EvolvedAttack.DirectLock)
        {
            f.Resolve(f.Add(C.LittleKnight, L.MonsterZone, 5));
            f.End();
        }
        if (window == EvolvedAttack.NewTurn) f.Turn(4, 0);
        if (window != EvolvedAttack.NoBlocker)
        {
            var blocker = f.Enemy(1, window == EvolvedAttack.Dangerous ? 78371393 :
                (window == EvolvedAttack.Hidden || window == EvolvedAttack.Defence ? 89631139 : 21848500));
            f.Observe(blocker, attack: window == EvolvedAttack.Tied ? 2800 :
                window == EvolvedAttack.Stronger ? 2801 : window == EvolvedAttack.Narrow ? 2799 : 2500);
            if (window == EvolvedAttack.Hidden)
            {
                blocker.Position = (int)CardPosition.FaceDownDefence;
                blocker.SetId(0);
            }
            if (window == EvolvedAttack.Defence) blocker.Position = (int)CardPosition.FaceUpDefence;
            if (window == EvolvedAttack.Multiple) f.Enemy(2);
        }
        f.Duel.Phase = DuelPhase.BattleStart;
        f.AI.OnNewPhase();
        if (window == EvolvedAttack.Spent) evolved.Attacked = true;
        var menu = f.Duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true };
        var order = new[] { allos, partner, evolved };
        if (window == EvolvedAttack.Reverse) Array.Reverse(order);
        foreach (var card in order)
        {
            if (card.Location != L.MonsterZone || card == evolved && window == EvolvedAttack.MissingEvolved ||
                card == allos && window == EvolvedAttack.MissingAllos) continue;
            card.ActionIndex[1] = menu.AttackableCards.Count;
            menu.AttackableCards.Add(card);
        }
        bool use = window == EvolvedAttack.Live || window == EvolvedAttack.Reverse || window == EvolvedAttack.Narrow;
        var chosen = f.AI.Executor.OnSelectAttacker(menu.AttackableCards, f.Duel.Fields[1].GetMonsters());
        Check(chosen == (use ? evolved : null), "Evolved first only against a lone safe blocker, window " + window);
        if (!use) return;
        var action = f.AI.OnSelectBattleCmd(menu);
        Check(action.Action == BattlePhaseAction.BattleAction.Attack &&
            menu.AttackableCards[action.Index] == evolved, "Use the offered Evolved attack index, window " + window);
    }

    private enum PartnerMaterial
    {
        Live, Reverse, OneDragon, Unspent, NoBattle, SkillDrain, SpentPartner, MissingSelande, Reset
    }

    private static void KeepPartnerForSelande(PartnerMaterial window)
    {
        var f = new Fixture(4);
        var dragon = f.Enemy(0, C.Fullmetal);
        f.Enemy(0, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
        f.Observe(dragon, attack: 3800);
        if (window != PartnerMaterial.OneDragon)
        {
            var other = f.Enemy(1, C.Fullmetal);
            f.Enemy(1, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(other);
            f.Observe(other, attack: 3800);
        }
        if (window == PartnerMaterial.SkillDrain) f.Enemy(2, 82732705, L.SpellZone);
        var partner = f.Add(C.Partner, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 2);
        if (window == PartnerMaterial.SpentPartner)
        {
            f.Resolve(partner);
            f.End();
        }
        if (window != PartnerMaterial.Unspent)
        {
            f.Link(daneen);
            f.Resolve(dragon, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        if (window == PartnerMaterial.Reset)
        {
            f.Turn(5, 1);
            f.Turn(6, 0);
        }
        f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = window != PartnerMaterial.NoBattle };
        f.Resolve(daneen, 1);
        var allos = f.Extra(C.Allos);
        var boss = f.Pick(HintMsg.SpSummon, allos);
        var first = f.Pick(HintMsg.FusionMaterial, daneen);
        var offered = window == PartnerMaterial.Reverse ? new[] { selande, partner } :
            window == PartnerMaterial.MissingSelande ? new[] { partner } : new[] { partner, selande };
        var second = f.Pick(HintMsg.FusionMaterial, offered);
        bool save = window == PartnerMaterial.Live || window == PartnerMaterial.Reverse;
        Check(boss == allos && first == daneen && second == (save ? selande : partner) && !f.AI.HaveSelectedCards(),
            "Use Selande for ALLOS before the Partner revival only with a live route, window " + window);
    }

    private enum DragonBattle
    {
        Live, Reverse, NoEquipOffer, Detached, AlreadyDisabled, Unspent, NoPartner, Oath,
        AllosDisabled, TooWeak, NoBattle, Baronne, SkillDrain, Reset, StillShielded,
        OtherEquip, LostEquip, SpentInBattle, LostTarget
    }

    private static void SelandeBeforeFullmetal(DragonBattle window)
    {
        // #489 after the set Chairman absorbed an attack. Fullmetal stopped
        // Daneen's search. Its Fusion and boost still put ALLOS at 3400.
        var f = new Fixture(4);
        var warrior = f.Enemy(0, 74892653);
        var dragon = f.Enemy(1, C.Fullmetal);
        var max = f.Enemy(1, C.MaxMetalmorph, L.SpellZone);
        max.SetEquipTarget(dragon);
        f.Observe(dragon, attack: 3800);
        if (window == DragonBattle.Baronne) f.Enemy(3, 84815190);
        if (window == DragonBattle.SkillDrain) f.Enemy(3, 82732705, L.SpellZone);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.Observe(allos, disabled: window == DragonBattle.AllosDisabled,
            attack: window == DragonBattle.TooWeak ? 3000 : 3400);
        var partner = f.Add(C.Partner, L.Hand);
        if (window != DragonBattle.Unspent)
        {
            var daneen = f.Add(C.Daneen);
            f.Link(daneen);
            f.Resolve(dragon, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(daneen, L.Grave);
        }
        if (window != DragonBattle.NoPartner) f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        if (window != DragonBattle.NoPartner) f.End();
        if (window == DragonBattle.Oath)
        {
            f.Resolve(allos, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        if (window == DragonBattle.Detached) max.SetEquipTarget(null);
        if (window == DragonBattle.AlreadyDisabled)
        {
            f.Disable(max);
            f.Observe(dragon, attack: 3400);
        }
        if (window == DragonBattle.Reset)
        {
            f.Turn(5, 1);
            f.Turn(6, 0);
        }
        bool reverse = window == DragonBattle.Reverse;
        var selande = f.Add(C.Selande, L.MonsterZone, 3);
        selande.Position = (int)CardPosition.FaceUpDefence;
        f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = window != DragonBattle.NoBattle };
        f.Resolve(selande, 2);
        f.Move(selande, L.Deck);
        var choices = new[] { partner, allos, warrior, dragon, max }
            .Where(c => c != max || window != DragonBattle.NoEquipOffer && window != DragonBattle.AlreadyDisabled)
            .ToArray();
        if (reverse) Array.Reverse(choices);
        bool strip = window == DragonBattle.Live || reverse || window == DragonBattle.StillShielded ||
            window == DragonBattle.OtherEquip || window == DragonBattle.LostEquip ||
            window == DragonBattle.SpentInBattle || window == DragonBattle.LostTarget;
        Check(f.Pick(HintMsg.Disable, choices) == (strip ? max : dragon) && !f.AI.HaveSelectedCards(),
            "Use the offered equip only when ALLOS can break through, window " + window);
        f.End();
        if (window == DragonBattle.NoBattle || window == DragonBattle.NoEquipOffer || window == DragonBattle.Baronne ||
            window == DragonBattle.Detached || window == DragonBattle.AlreadyDisabled) return;

        // Independently model the observed tie and a second, weaker defender.
        // Never offer the ALLOS that paid its attack for a revival.
        if (window != DragonBattle.StillShielded)
        {
            f.Disable(max);
            f.Observe(dragon, attack: 3400);
        }
        if (window == DragonBattle.LostEquip) max.SetEquipTarget(null);
        if (window == DragonBattle.OtherEquip)
        {
            f.Enemy(4, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
            // The displayed ATK alone cannot prove the other equip is disabled.
            f.Observe(dragon, attack: 3400);
        }
        f.Duel.Phase = DuelPhase.BattleStart;
        f.AI.OnNewPhase();
        if (window == DragonBattle.Oath)
        {
            allos.RealPower = allos.Attack;
            dragon.RealPower = dragon.Attack;
            f.AI.Executor.OnPreBattleBetween(allos, dragon);
            Check(allos.RealPower == dragon.RealPower, "Do not credit an ALLOS that paid its attack");
            return;
        }
        if (window == DragonBattle.SpentInBattle)
        {
            var other = f.Add(C.Allos, L.MonsterZone, 3);
            f.Resolve(other, 2);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        var battle = f.Duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in reverse ? new[] { allos, partner } : new[] { partner, allos })
        {
            attacker.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        var action = f.AI.OnSelectBattleCmd(battle);
        if (window == DragonBattle.TooWeak)
        {
            Check(action.Action == BattlePhaseAction.BattleAction.ToMainPhaseTwo, "No winning ALLOS attack at 3000");
            return;
        }
        var defenders = window == DragonBattle.LostTarget ? new[] { warrior } :
            reverse ? new[] { dragon, warrior } : new[] { warrior, dragon };
        var chosen = f.Pick(HintMsg.AttackTarget, defenders);
        bool attack = window == DragonBattle.Live || reverse;
        Check(action.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[action.Index] == allos &&
            chosen == (attack ? dragon : warrior) && allos.Attack == 3400,
            "Attack the exposed Fullmetal only on a safe tie, window " + window);
        if (!attack) return;
        f.Bot.BattlingMonster = allos;
        f.Duel.Fields[1].BattlingMonster = dragon;
        f.Duel.Phase = DuelPhase.Damage;
        Check(f.AI.OnSelectEffectYn(allos, f.Desc(allos, 2)), "Destroy the unprotected Fullmetal before damage");
    }

    private enum ChairmanSetWindow
    {
        Live, Reverse, OneReport, NoReport, NoOffer, NoEquip, Disabled, Spent, LostPartner,
        BanishedChairman, BanishedApplied, Raptor, Reset
    }

    private static void SetAfterDruiswurm(ChairmanSetWindow window)
    {
        // #489. Ash stops Applied. Seal returns Partner, but Partner
        // still summons the first Chairman, which Druiswurm then sends.
        var f = new Fixture(2);
        var seal = f.Enemy(6, C.HeavenlySpheres);
        var maxx = f.Enemy(0, 23434538, L.Hand);
        f.Resolve(maxx);
        f.Move(maxx, L.Grave);
        f.End();
        var report = f.Add(C.Report, L.Hand);
        var partner = f.Add(C.Partner, L.Hand);
        var applied = f.Add(C.Applied, L.SpellZone);
        var fallen = f.Add(C.Chairman, L.Hand);
        var spare = f.Add(C.Chairman, L.Hand);
        var sixth = f.Add(window == ChairmanSetWindow.OneReport ? C.EffectVeiler :
            window == ChairmanSetWindow.Raptor ? C.Raptor : C.Report, L.Hand);
        f.Ash(applied);
        f.Move(applied, L.Grave);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 2);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Link(partner, 1);
        f.Resolve(seal);
        f.Move(seal, L.Grave);
        f.Move(partner, L.Hand);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = 1;
        f.Move(fallen, L.MonsterZone, 2);
        fallen.IsSpecialSummoned = true;
        fallen.Position = (int)CardPosition.FaceUpDefence;
        f.End();
        var dragon = f.Enemy(2, C.Fullmetal);
        if (window != ChairmanSetWindow.NoEquip)
        {
            f.Enemy(3, C.MaxMetalmorph, L.SpellZone).SetEquipTarget(dragon);
            f.Observe(dragon, disabled: window == ChairmanSetWindow.Disabled, attack: 3800);
        }
        var bystial = f.Enemy(0, C.BystialDruiswurm, L.Grave);
        f.Resolve(bystial);
        f.Duel.CurrentChainInfo[0] = new ChainInfo(bystial, 1, 0);
        f.Target(fallen);
        f.Move(fallen, L.Grave);
        f.End();

        var reports = new[] { report, sixth }.Where(c => c.IsCode(C.Report)).ToList();
        if (window == ChairmanSetWindow.Reverse) reports.Reverse();
        int slot = 0;
        while (reports.Count > 0)
        {
            if (window == ChairmanSetWindow.Live || window == ChairmanSetWindow.Reverse)
            {
                var early = FullmetalMenu(f, true, spare);
                early.SummonableCards.Add(spare);
                early.MonsterSetableCards.Add(spare);
                foreach (var card in reports)
                {
                    card.ActionIndex[(int)Cmd.SetSpell] = early.SpellSetableCards.Count;
                    early.SpellSetableCards.Add(card);
                }
                var set = f.AI.OnSelectIdleCmd(early);
                Check(set.Action == Cmd.SetSpell && early.SpellSetableCards[set.Index] == reports[0] &&
                    !f.AI.HaveSelectedCards(), "Set Report before spare Chairman, window " + window);
            }
            f.Move(reports[0], window == ChairmanSetWindow.NoReport ? L.Removed : L.SpellZone, slot++);
            reports[0].Position = (int)CardPosition.FaceDownDefence;
            reports.RemoveAt(0);
        }
        if (window == ChairmanSetWindow.LostPartner) f.Move(partner, L.Grave);
        if (window == ChairmanSetWindow.BanishedChairman) f.Move(fallen, L.Removed);
        if (window == ChairmanSetWindow.BanishedApplied) f.Move(applied, L.Removed);
        if (window == ChairmanSetWindow.Spent)
        {
            f.Link(spare);
            f.Resolve(dragon, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        if (window == ChairmanSetWindow.Reset)
        {
            f.Turn(3, 1);
            f.Turn(4, 0);
        }
        var menu = FullmetalMenu(f, true, window == ChairmanSetWindow.Spent ? null : spare,
            window == ChairmanSetWindow.Reset ? partner : null);
        foreach (var card in new[] { sixth, spare }.Where(c => c.Location == L.Hand))
        {
            card.ActionIndex[(int)Cmd.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
            if (window == ChairmanSetWindow.NoOffer) continue;
            card.ActionIndex[(int)Cmd.SetMonster] = menu.MonsterSetableCards.Count;
            menu.MonsterSetableCards.Add(card);
        }
        var action = f.AI.OnSelectIdleCmd(menu);
        bool defend = window == ChairmanSetWindow.Live || window == ChairmanSetWindow.Reverse ||
            window == ChairmanSetWindow.OneReport;
        bool correct = defend ? action.Action == Cmd.SetMonster && menu.MonsterSetableCards[action.Index] == spare :
            window == ChairmanSetWindow.Raptor ? action.Action == Cmd.Summon && menu.SummonableCards[action.Index] == sixth :
            window == ChairmanSetWindow.Reset ? action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == spare :
            action.Action == Cmd.ToEndPhase;
        Check(correct && !f.AI.HaveSelectedCards(), "Set the offered spare after Druiswurm, window " + window);
    }

    private enum FullmetalWindow
    {
        Live, Reverse, NoSeal, NoChairman, NoEquip, NoStarter, NoSpell, NoPartner, NoOvi,
        NoBattle, Fresh, Reset, NoMill, NoConversion, NoGraveOffer, Misc, Wall, NoFourth,
        OtherMonster, DisabledEquip, Defense, Removed, Weaker, OnlyMisc, NoDeckAccess,
        Druiswurm, DruiswurmReverse, DefendingBystial, StrongerBystial, WrongBystial,
        MissingEquip, MissingSpare, BossReturned, BossReset, WrongOrigin
    }

    private static MainPhase FullmetalMenu(Fixture f, bool battle, params ClientCard[] cards)
    {
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = battle };
        foreach (var card in cards.Where(c => c != null))
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(f.Desc(card, card.IsCode(C.Daneen) ? 1 : 0));
        }
        return menu;
    }

    private static void FourDinosaurs(FullmetalWindow window)
    {
        var f = new Fixture(2);
        var seal = window == FullmetalWindow.NoSeal ? null : f.Enemy(6, 24361622);
        var first = f.Enemy(2, 80870883);
        var one = f.Enemy(0, 89812483, L.SpellZone);
        if (window != FullmetalWindow.NoEquip) one.SetEquipTarget(first);
        f.Observe(first, attack: window == FullmetalWindow.NoEquip ? 3400 : 3800);
        if (window == FullmetalWindow.Wall) f.Enemy(3, 30459350, L.SpellZone);
        if (window == FullmetalWindow.NoDeckAccess) f.Enemy(3, 47355498, L.SpellZone);
        var applied = window == FullmetalWindow.NoSpell ? null : f.Add(C.Applied, L.Hand);
        var hand = window == FullmetalWindow.NoOvi ? null : f.Add(C.Raptor, L.Hand);
        var chairman = window == FullmetalWindow.NoChairman ? null : f.Add(C.Chairman, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        var partner = window == FullmetalWindow.NoPartner ? null : f.Add(C.Partner, L.Hand);
        f.Add(C.InfiniteImpermanence, L.Hand);
        var menu = FullmetalMenu(f, window != FullmetalWindow.NoBattle, applied, chairman, partner);
        if (window != FullmetalWindow.NoStarter) menu.SummonableCards.Add(selande);
        if (hand != null) menu.SummonableCards.Add(hand);
        var action = f.AI.OnSelectIdleCmd(menu);
        bool trySearch = window != FullmetalWindow.NoSeal && window != FullmetalWindow.NoEquip &&
            window != FullmetalWindow.NoStarter && window != FullmetalWindow.NoChairman &&
            window != FullmetalWindow.NoOvi && window != FullmetalWindow.NoPartner &&
            window != FullmetalWindow.NoBattle && window != FullmetalWindow.NoSpell &&
            window != FullmetalWindow.NoDeckAccess;
        bool tookChairman = action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == chairman;
        Check(tookChairman == trySearch, "Search first only against Seal and Fullmetal, window " + window);
        if (!trySearch) return;
        if (window != FullmetalWindow.Fresh)
        {
            f.Link(chairman);
            f.Resolve(first, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
        }
        if (window == FullmetalWindow.Reset) f.Turn(2, 0);
        f.Normal(selande, 2);
        f.Move(seal, L.Grave);
        f.Move(selande, L.Hand);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 2);
        var second = f.Enemy(1, 80870883);
        var two = f.Enemy(1, 89812483, L.SpellZone);
        two.SetEquipTarget(second);
        f.Observe(second, attack: 3800);
        var squad = f.Add(C.Squad, L.MonsterZone, 1);
        f.Resolve(squad, 1);
        f.Target(squad);
        if (window != FullmetalWindow.NoConversion) f.ChangeRace(squad);
        if (window == FullmetalWindow.NoConversion) f.Duel.NegatedChainIndexList.Add(1);
        var mill = window == FullmetalWindow.NoMill ? null :
            f.Add(window == FullmetalWindow.Misc ? C.Misc : C.Raptor, L.Grave);
        f.End();
        menu = FullmetalMenu(f, true, applied, partner, daneen);
        action = f.AI.OnSelectIdleCmd(menu);
        bool extend = window != FullmetalWindow.Fresh && window != FullmetalWindow.Reset &&
            window != FullmetalWindow.NoConversion && window != FullmetalWindow.NoMill;
        Check((action.Action == Cmd.Activate && menu.ActivableCards[action.Index] == partner) == extend,
            "Extend with Partner only after conversion and a real mill, window " + window);
        if (!extend) return;
        f.Resolve(partner);
        Check(f.Pick(HintMsg.SpSummon, hand, partner, selande, chairman) == partner, "Summon Partner from hand");
        f.Move(partner, L.MonsterZone, 3);
        partner.IsSpecialSummoned = true;
        f.End();
        f.Resolve(partner, 1);
        var spentMisc = window == FullmetalWindow.Live ? f.Add(C.Misc, L.Grave) : null;
        var choices = new[] { spentMisc, hand, chairman, selande, mill }.Where(c => c != null &&
            (window != FullmetalWindow.NoGraveOffer || c != mill)).ToArray();
        if (window == FullmetalWindow.Reverse) Array.Reverse(choices);
        var revive = f.Pick(HintMsg.SpSummon, choices);
        Check(window == FullmetalWindow.NoGraveOffer ? revive == hand : revive == mill,
            "Revive the actual offered Grave Dinosaur, window " + window);
        if (window == FullmetalWindow.NoGraveOffer) return;
        f.Move(mill, L.MonsterZone, 0);
        mill.IsSpecialSummoned = true;
        mill.Position = (int)CardPosition.FaceUpDefence;
        f.End();
        var misc = window == FullmetalWindow.Misc ? null : f.Add(C.Misc, L.Hand);
        bool incoming = window >= FullmetalWindow.Druiswurm;
        if (incoming)
        {
            var banished = f.Enemy(0, 33854624, L.Grave);
            var bystial = f.Enemy(0, window == FullmetalWindow.WrongBystial ? 33854624 : 6637331,
                window == FullmetalWindow.WrongOrigin ? L.Grave : L.Hand);
            f.Move(banished, L.Removed);
            f.Move(bystial, L.MonsterZone);
            bystial.IsSpecialSummoned = true;
            if (window == FullmetalWindow.DefendingBystial) bystial.Position = (int)CardPosition.FaceUpDefence;
            if (window == FullmetalWindow.StrongerBystial) f.Observe(bystial, attack: 4100);
            if (window == FullmetalWindow.MissingEquip) two.SetEquipTarget(null);
        }
        var boss = f.Extra(C.Comprex);
        f.Resolve(daneen, 1);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Allos), boss, f.Extra(C.Evolved)) == boss,
            "Offer COMPREX before a live Applied");
        var materials = new[] { hand, chairman, partner, misc, mill, squad, daneen, selande }.Where(c => c != null).ToList();
        if (window == FullmetalWindow.Reverse) materials.Reverse();
        for (int i = 0; i < 3; i++)
            materials.Remove(f.Pick(HintMsg.FusionMaterial, materials.ToArray()));
        Check(!materials.Contains(mill) && !materials.Contains(squad) && !materials.Contains(daneen) &&
            materials.Contains(hand), "Keep hand Oviraptor for the optional prompt, window " + window);
        if (window == FullmetalWindow.OtherMonster) f.Enemy(0, 6637331);
        if (window == FullmetalWindow.DisabledEquip) f.Disable(two);
        if (window == FullmetalWindow.Defense) second.Position = (int)CardPosition.FaceUpDefence;
        if (window == FullmetalWindow.Removed) two.SetEquipTarget(null);
        if (window == FullmetalWindow.Weaker) f.Observe(second, attack: 4100);
        if (window == FullmetalWindow.OnlyMisc || window == FullmetalWindow.NoFourth) materials.Remove(hand);
        if (window == FullmetalWindow.OnlyMisc) materials.RemoveAll(c => c != misc);
        if (window == FullmetalWindow.MissingSpare) materials.Remove(hand);
        if (misc != null && window != FullmetalWindow.Reverse && window != FullmetalWindow.DruiswurmReverse)
        {
            materials.Remove(misc);
            materials.Insert(0, misc);
        }
        var selected = f.AI.OnSelectCard(materials, 0, 1, HintMsg.FusionMaterial, true);
        bool fourth = window == FullmetalWindow.Live || window == FullmetalWindow.Reverse ||
            window == FullmetalWindow.Wall || window == FullmetalWindow.Misc ||
            window == FullmetalWindow.Druiswurm || window == FullmetalWindow.DruiswurmReverse ||
            window == FullmetalWindow.BossReturned || window == FullmetalWindow.BossReset;
        Check(fourth ? selected.Count == 1 && selected[0] == hand : selected.Count == 0,
            "Spend only a fourth offered Oviraptor, window " + window);
        if (incoming && !fourth && window == FullmetalWindow.MissingSpare)
        {
            foreach (var card in new[] { mill, squad, daneen }) f.Move(card, L.Grave);
            f.Move(boss, L.MonsterZone, 2);
            f.End();
            Check(f.AI.OnSelectEffectYn(boss, f.Desc(boss, 1)),
                "Without a fourth material the usual COMPREX clear still applies");
        }
        if (!fourth) return;
        materials.Remove(hand);
        Check(f.AI.OnSelectCard(materials, 0, 1, HintMsg.FusionMaterial, true).Count == 0, "Never spend the fifth");
        foreach (var card in new[] { mill, squad, daneen, hand }) f.Move(card, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        boss.IsSpecialSummoned = true;
        f.End();
        f.Observe(boss, attack: 4100);
        if (window == FullmetalWindow.BossReturned || window == FullmetalWindow.BossReset)
        {
            if (window == FullmetalWindow.BossReturned)
            {
                f.Move(boss, L.Grave);
                f.Move(boss, L.MonsterZone, 2);
            }
            else f.Turn(4, 0);
            Check(f.AI.OnSelectEffectYn(boss, f.Desc(boss, 1)),
                "Retire the fourth material after a move or a turn change, window " + window);
            return;
        }
        f.Move(applied, L.SpellZone, 1);
        f.Resolve(applied);
        Check(f.AI.OnSelectYesNo(f.Desc(applied, 1)), "Accept Applied instead of wiping Partner");
        var allos = f.Extra(C.Allos);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), allos) == allos, "Add the ALLOS attacker");
        f.Move(allos, L.MonsterZone, 1);
        f.End();
        f.Move(applied, L.Grave);
        Check(!f.AI.OnSelectEffectYn(boss, f.Desc(boss, 1)), "Keep Partner and ALLOS against two shielded dragons");
        if (window == FullmetalWindow.Misc)
        {
            menu = FullmetalMenu(f, true, mill);
            menu.ActivableDescs[0] = f.Desc(mill, 1);
            Check(f.AI.OnSelectIdleCmd(menu).Action == Cmd.ToBattlePhase,
                "Preserve the three COMPREX attacks before grave Misc");
        }
    }

    private enum ChengyingWindow
    {
        Live, Reverse, NoReport, ChixiaoLive, OtherTurn, NotBanished, NotOvi,
        AttackPosition, NoKnight, Negated, NoChairman, MissingTarget, NoBattle, NotSet,
        AbsentLink, WrongBoss, SkillDrain, CouldWin, MissingActivation, IronWall, Dolkka
    }

    private static void ClearChengying(ChengyingWindow window)
    {
        var f = new Fixture(window == ChengyingWindow.OtherTurn ? 4 : 2);
        var chixiao = f.Enemy(1, 69248256);
        var boss = f.Enemy(3, window == ChengyingWindow.WrongBoss ? 84815190 : 96633955);
        f.Observe(boss, attack: 4600);
        if (window != ChengyingWindow.AttackPosition) boss.Position = (int)CardPosition.FaceUpDefence;
        var monk = f.Enemy(6, 32519092);
        var ovi = f.Add(C.Raptor, L.Hand);
        f.Normal(ovi, 2);
        if (window != ChengyingWindow.NotOvi) f.Link(ovi);
        if (window != ChengyingWindow.ChixiaoLive)
        {
            f.Resolve(chixiao, 1);
            f.Target(ovi);
        }
        else f.Duel.SolvingChainIndex = 1;
        f.End();
        f.Move(ovi, window == ChengyingWindow.NotBanished ? L.Grave : L.Removed);
        if (window == ChengyingWindow.SkillDrain) f.Enemy(0, 82732705, L.SpellZone);
        if (window == ChengyingWindow.IronWall) f.Enemy(0, 30459350, L.SpellZone);
        if (window == ChengyingWindow.Dolkka) f.Add(C.Dolkka, L.MonsterZone, 4).RawOverlays.Add(C.Squad);
        if (window == ChengyingWindow.Negated) f.Disable(boss);
        if (window == ChengyingWindow.NoKnight)
            foreach (var copy in f.Bot.ExtraDeck.Where(c => c.IsCode(C.LittleKnight)).ToList()) f.Move(copy, L.Removed);
        var report = window == ChengyingWindow.NoReport ? null : f.Add(C.Report, L.Hand);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 2);
        var squad = f.Add(C.Squad, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var misc = f.Add(C.Misc, L.Grave);
        var applied = f.Add(C.Applied, L.SpellZone, 2);
        f.Bot.LifePoints = 800;
        f.Resolve(applied);
        var fusion = f.Extra(C.Allos);
        Check(f.Pick(HintMsg.SpSummon, f.Extra(C.Velox), fusion) == fusion, "Use Applied for ALLOS");
        var selande = f.Card(C.Selande);
        var chairman = f.Card(C.Chairman);
        var dino = f.Card(C.Daneen);
        var materials = new[] { dino, selande, chairman, f.Card(C.Partner) }
            .Where(c => window != ChengyingWindow.NoChairman || c != chairman).ToArray();
        if (window == ChengyingWindow.Reverse) Array.Reverse(materials);
        bool prepare = window == ChengyingWindow.Live || window == ChengyingWindow.Reverse ||
            window == ChengyingWindow.MissingTarget || window == ChengyingWindow.NoBattle ||
            window == ChengyingWindow.NotSet || window == ChengyingWindow.AbsentLink ||
            window == ChengyingWindow.CouldWin || window == ChengyingWindow.MissingActivation;
        Check(f.Pick(HintMsg.FusionMaterial, materials) == (prepare ? chairman : selande),
            "Prepare Chairman only for a live Chengying line, window " + window);
        if (!prepare) return;
        Check(f.Pick(HintMsg.FusionMaterial, dino) == dino, "Take the offered deck Dinosaur");
        var sent = f.Add(C.Chairman, L.Grave);
        var other = f.Add(C.Daneen, L.Grave);
        f.Move(fusion, L.MonsterZone, 1);
        f.End();
        f.Move(applied, L.Grave);
        f.Bot.LifePoints = 2300;
        f.Observe(fusion, attack: 1400);
        f.Observe(evolved, attack: 1200);
        if (window != ChengyingWindow.NotSet)
        {
            f.Move(report, L.SpellZone, 2);
            report.Position = (int)CardPosition.FaceDownDefence;
        }
        if (window == ChengyingWindow.CouldWin) f.Duel.Fields[1].LifePoints = 1400;
        var menu = f.Duel.MainPhase = new MainPhase { CanEndPhase = true,
            CanBattlePhase = window != ChengyingWindow.NoBattle };
        if (window != ChengyingWindow.AbsentLink) menu.SpecialSummonableCards.Add(f.Extra(C.LittleKnight));
        if (window != ChengyingWindow.MissingActivation)
        {
            menu.ActivableIndexes.Add(0);
            menu.ActivableCards.Add(fusion);
            menu.ActivableDescs.Add(f.Desc(fusion, 1));
        }
        var play = f.AI.OnSelectIdleCmd(menu);
        bool revive = window == ChengyingWindow.Live || window == ChengyingWindow.Reverse ||
            window == ChengyingWindow.MissingTarget;
        Check((play.Action == Cmd.Activate) == revive, "Pay the attack for Chairman only after setting Report, window " + window);
        if (!revive) return;
        f.Link(fusion, 1);
        var choices = new[] { misc, daneen, sent, ovi, squad, other }
            .Where(c => window != ChengyingWindow.MissingTarget || c != sent).ToArray();
        if (window == ChengyingWindow.Reverse) Array.Reverse(choices);
        var chosen = f.Pick(HintMsg.SpSummon, choices);
        Check(window == ChengyingWindow.MissingTarget ? choices.Contains(chosen) : chosen == sent,
            "ALLOS selects only the offered Chairman while it is available, window " + window);
        if (window == ChengyingWindow.MissingTarget) return;
        f.Target(sent);
        f.Duel.SolvingChainIndex = 1;
        f.Move(sent, L.MonsterZone, 0);
        sent.IsSpecialSummoned = true;
        f.End();
        Check(f.AI.OnSelectEffectYn(sent, f.Desc(sent, 1)), "Activate the summoned Chairman");
        f.Link(sent, 1);
        var pair = f.AI.OnSelectCard(new[] { misc, squad, daneen, other, applied }, 2, 2, HintMsg.ToDeck, false);
        Check(pair.Count == 2 && pair.Distinct().Count() == 2 && !pair.Contains(misc), "Keep Misc for the follow-up");
        f.Target(pair.ToArray());
        f.Duel.SolvingChainIndex = 1;
        foreach (var card in pair) f.Move(card, L.Deck);
        Check(f.AI.OnSelectYesNo(f.Desc(sent, 2)) && f.Pick(HintMsg.Destroy, monk, chixiao) == chixiao,
            "Destroy Chixiao while Chengying is in Defense Position");
        f.Move(chixiao, L.Grave);
        f.End();
        var next = f.Duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
        var knight = f.Extra(C.LittleKnight);
        next.SpecialSummonableCards.Add(knight);
        Check(f.AI.OnSelectIdleCmd(next).Action == Cmd.SpSummon, "Use the fresh S:P offer");
        var first = f.Pick(HintMsg.LinkMaterial, fusion, evolved, sent);
        var second = f.Pick(HintMsg.LinkMaterial, new[] { fusion, evolved, sent }.Where(c => c != first).ToArray());
        Check(first == evolved && second == sent, "Keep ALLOS for Report");
        f.Move(sent, L.Grave);
        f.Move(evolved, L.Grave);
        f.Move(knight, L.MonsterZone, 6);
        Check(f.AI.OnSelectEffectYn(knight, f.Desc(knight, 0)), "Use the Fusion-enabled S:P trigger");
        f.Link(knight, 0);
        Check(f.Pick(HintMsg.Remove, monk, boss, chixiao) == boss, "Banish the surviving Chengying");
    }

    private enum SheepRemoval
    {
        Live, Reverse, Exact, LowLife, AboveRange, Baronne, Chengying, Stronger, Disabled,
        NotOffered, OneTarget, Used, NoReport, LiveRaptor, OtherTurn, ChainOnly, Negated, SkillDrain, Defence
    }

    private static void ChairmanBeforeQixing(SheepRemoval window)
    {
        var f = new Fixture(window == SheepRemoval.OtherTurn ? 4 : 2);
        f.Bot.LifePoints = window == SheepRemoval.AboveRange ? 2401 : window == SheepRemoval.LowLife ? 1200 : 2400;
        var chixiao = f.Enemy(1, 69248256);
        var boss = f.Enemy(3, window == SheepRemoval.Baronne ? 84815190 :
            window == SheepRemoval.Chengying ? 96633955 : 47710198);
        var monk = f.Enemy(6, 32519092);
        if (window == SheepRemoval.Defence) boss.Position = (int)CardPosition.FaceUpDefence;
        if (window == SheepRemoval.Disabled) f.Disable(boss);
        if (window == SheepRemoval.Stronger) f.Observe(chixiao, attack: 3300);
        if (window == SheepRemoval.SkillDrain) f.Enemy(1, 82732705, L.SpellZone);
        var ovi = f.Add(C.Raptor, L.Hand);
        f.Normal(ovi, 2);
        if (window != SheepRemoval.LiveRaptor)
        {
            f.Link(ovi);
            f.Resolve(chixiao, 1);
            f.Target(ovi);
            f.End();
        }
        f.Move(ovi, L.Grave);
        var daneen = f.Add(C.Daneen, L.Grave);
        var evolved = f.Add(C.Evolved, L.Grave);
        var partner = f.Add(C.Partner, L.Hand);
        f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 1);
        f.End();
        if (window == SheepRemoval.Used)
        {
            var used = f.Add(C.Chairman, L.MonsterZone, 2);
            f.Resolve(used, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(used, L.Deck);
        }
        var sheep = f.Add(C.Sheep, L.MonsterZone, 6);
        if (window != SheepRemoval.NoReport) f.Add(C.Report, L.Hand);
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        var chairman = f.Add(C.Chairman, L.Grave);
        var misc = f.Add(C.Misc, L.Grave);
        f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        if (window == SheepRemoval.OneTarget || window == SheepRemoval.Exact)
        {
            f.Move(misc, L.Deck);
            f.Move(applied, L.Removed);
            if (window == SheepRemoval.OneTarget) f.Move(daneen, L.Deck);
        }
        f.Link(sheep);
        f.Resolve(evolved, 1);
        f.Move(evolved, L.MonsterZone, 0);
        f.AI.OnChainSolved(2);
        f.Duel.SolvingChainIndex = window == SheepRemoval.ChainOnly ? 0 : 1;
        if (window == SheepRemoval.Negated) f.Duel.NegatedChainIndexList.Add(1);
        var menu = new[] { misc, chairman, daneen, ovi }.Where(c => c.Location == L.Grave &&
            (window != SheepRemoval.NotOffered || c != chairman)).ToArray();
        if (window == SheepRemoval.Reverse) Array.Reverse(menu);
        if (window == SheepRemoval.ChainOnly)
        {
            Check(f.AI.Executor.OnSelectCard(menu, 1, 1, HintMsg.SpSummon, false) == null,
                "No Chairman while forming the Sheep chain");
            return;
        }
        bool use = window == SheepRemoval.Live || window == SheepRemoval.Reverse ||
            window == SheepRemoval.Exact || window == SheepRemoval.LowLife;
        Check(f.Pick(HintMsg.SpSummon, menu) == (use ? chairman : ovi),
            "Use the offered Chairman over a spent Oviraptor for Qixing, window " + window);
        if (!use) return;
        f.Move(chairman, L.MonsterZone, 4);
        chairman.IsSpecialSummoned = true;
        f.End();
        Check(f.AI.OnSelectEffectYn(chairman, f.Desc(chairman, 1)), "Chairman can use its monster-effect trigger");
        var targets = new[] { misc, applied, daneen, ovi }.Where(c => c.Location == L.Grave).ToArray();
        var pair = f.AI.OnSelectCard(targets, 2, 2, HintMsg.ToDeck, false);
        Check(pair.Count == 2 && pair.Contains(ovi) && pair.Contains(daneen), "Recycle Oviraptor and Daneen");
        f.Resolve(chairman, 1);
        f.Target(ovi, daneen);
        f.Move(ovi, L.Deck);
        f.Move(daneen, L.Deck);
        Check(f.AI.OnSelectYesNo(f.Desc(chairman, 2)) && f.Pick(HintMsg.Destroy, monk, chixiao, boss) == boss,
            "Destroy Qixing on the actual destruction menu");
        f.End();
    }

    private enum ChairmanSearch
    {
        Live, Reverse, AlreadyHeld, AlreadySent, NoSpare, NotOffered, NoReport, NoFusion,
        WrongChain, WrongEffect, Main2, Nonlethal, SkillDrain, Valley, NotConverted, NoSelande, MatchBoost
    }

    private static void ChairmanInsteadOfThirdPartner(ChairmanSearch window)
    {
        var f = new Fixture(2);
        f.Bot.LifePoints = window == ChairmanSearch.MatchBoost ? 3100 : 7200;
        var threat = f.Enemy(6, 64211118);
        f.Observe(threat, attack: window == ChairmanSearch.Nonlethal ? 7199 : window == ChairmanSearch.MatchBoost ? 3400 : 8000);
        f.Enemy(2, 21848500);
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande, 2);
        f.Move(selande, L.Removed);
        var applied = f.Add(C.Applied, L.SpellZone);
        f.Resolve(applied);
        f.Add(window == ChairmanSearch.NoSelande ? C.Squad : C.Selande, L.Grave);
        var paid = f.Add(C.Misc, L.Grave);
        f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        var squad = f.Add(C.Squad, L.MonsterZone, 1);
        f.Resolve(squad, 1);
        f.Target(squad);
        f.Add(C.Misc, L.Grave);
        if (window != ChairmanSearch.NotConverted) f.ChangeRace(squad);
        f.End();
        f.Resolve(paid, 1);
        f.Move(paid, L.Removed);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 3);
        f.End();
        f.Add(C.Partner, L.Hand);
        f.Add(window == ChairmanSearch.NoSpare ? C.Selande : C.Partner, L.Hand);
        if (window == ChairmanSearch.AlreadyHeld) f.Add(C.Chairman, L.Hand);
        if (window == ChairmanSearch.AlreadySent) f.Add(C.Chairman, L.Grave);
        if (window == ChairmanSearch.NoReport) for (int i = 0; i < 3; i++) f.Add(C.Report, L.Grave);
        if (window == ChairmanSearch.NoFusion)
            foreach (var copy in f.Bot.ExtraDeck.Where(c => c.IsCode(C.Evolved)).ToList()) f.Move(copy, L.Removed);
        if (window == ChairmanSearch.Main2) f.Duel.Phase = DuelPhase.Main2;
        if (window == ChairmanSearch.SkillDrain) f.Enemy(1, 82732705, L.SpellZone);
        if (window == ChairmanSearch.Valley) f.Enemy(5, 47355498, L.SpellZone);
        if (window == ChairmanSearch.WrongChain) f.Link(daneen);
        else f.Resolve(daneen, window == ChairmanSearch.WrongEffect ? 1 : 0);
        var search = f.Card(C.Chairman);
        var partner = f.Card(C.Partner);
        var options = new[] { f.Card(C.Selande), search, f.Card(C.Squad), partner }
            .Where(c => (c != search || window != ChairmanSearch.NotOffered) &&
                (window != ChairmanSearch.NoSpare || !c.IsCode(C.Selande))).ToArray();
        if (window == ChairmanSearch.Reverse) Array.Reverse(options);
        if (window == ChairmanSearch.WrongChain)
        {
            Check(f.AI.Executor.OnSelectCard(options, 1, 1, HintMsg.AddToHand, false) == null,
                "No Chairman search while forming the chain");
            return;
        }
        bool seek = window == ChairmanSearch.Live || window == ChairmanSearch.Reverse;
        Check(f.Pick(HintMsg.AddToHand, options) == (seek ? search : partner),
            "Only fetch Chairman in place of a third Partner for live removal, window " + window);
        f.End();
    }

    private enum ChairmanRevival
    {
        Live, Reordered, Exact, ThreatLeaves, HandOnly, OneTarget, Spent, Called, SkillDrain, NoAttacker,
        Defence, Nonlethal, Matched, NoReport, ReportSpent, SearchUnused, FusionUnused, PartnerUnused, Main2, Later,
        Negated, Disabled, NotSolving, WrongEffect, PriorTurn, NoKnight, NegatedChairman, ReportGone, LostTarget,
        FromHand, HandReverse, NoSpare, HandMissing, ShortGrave, HandSpent, HandCalled, HandOnlyNoSelande, HandExact, HandValley
    }

    private static void ChairmanAfterPartner(ChairmanRevival window)
    {
        // Case 928. Selande was banished, Dig failed, and Applied made
        // ALLOS with Chairman. Partner can revive the spent Daneen or the
        // exact Chairman in the Graveyard while a second copy is in hand.
        var f = new Fixture(window == ChairmanRevival.Later ? 4 : 2);
        if (window == ChairmanRevival.PriorTurn)
        {
            f.Turn(1, 1);
            var prior = f.Add(C.Chairman);
            f.Resolve(prior, 1);
            f.End();
            f.Move(prior, L.Deck);
            f.Turn(2, 0);
        }
        f.Bot.LifePoints = 7200;
        f.Duel.Fields[1].LifePoints = 8700;
        var smaller = f.Enemy(2, 21848500);
        var threat = window == ChairmanRevival.Defence ? f.Enemy(1) : f.Enemy(6, 64211118);
        f.Observe(threat, attack: window == ChairmanRevival.Exact ? 7200 :
            window == ChairmanRevival.Nonlethal ? 7199 : 8000);
        if (window == ChairmanRevival.Defence) threat.Position = (int)CardPosition.FaceUpDefence;
        if (window == ChairmanRevival.NoAttacker)
        {
            f.Move(smaller, L.Grave);
            f.Move(threat, L.Grave);
        }
        var hand = f.Add(C.Chairman, L.Hand);
        var partner = f.Add(C.Partner, L.Hand);
        var selande = f.Add(C.Selande, L.Hand);
        f.Normal(selande, 2);
        f.Move(selande, L.Removed);
        f.Add(C.Dig, L.Grave);
        var applied = f.Add(C.Applied, L.SpellZone, 2);
        f.Resolve(applied);
        bool fromHand = window == ChairmanRevival.FromHand || window == ChairmanRevival.HandReverse ||
            window == ChairmanRevival.NoSpare || window == ChairmanRevival.HandMissing ||
            window == ChairmanRevival.ShortGrave || window == ChairmanRevival.HandSpent ||
            window == ChairmanRevival.HandCalled || window == ChairmanRevival.HandOnlyNoSelande ||
            window == ChairmanRevival.HandExact || window == ChairmanRevival.HandValley;
        var sent = f.Add(!fromHand ? C.Chairman : window == ChairmanRevival.HandOnlyNoSelande ? C.Squad : C.Selande, L.Grave);
        var chairman = fromHand ? hand : sent;
        var paid = f.Add(C.Misc, L.Grave);
        var allos = f.Add(C.Allos, L.MonsterZone, 2);
        f.End();
        f.Move(applied, L.Grave);
        var squad = f.Add(C.Squad, L.MonsterZone, 1);
        f.Resolve(squad, 1);
        f.Target(squad);
        var misc = f.Add(C.Misc, L.Grave);
        f.ChangeRace(squad);
        f.End();
        f.Resolve(paid, 1);
        f.Move(paid, L.Removed);
        var daneen = f.Add(C.Daneen, L.MonsterZone, 3);
        f.End();
        if (window != ChairmanRevival.SearchUnused)
        {
            f.Resolve(daneen);
            if (window != ChairmanRevival.NoSpare) f.Add(C.Partner, L.Hand);
            f.End();
        }
        if (window != ChairmanRevival.FusionUnused) f.Resolve(daneen, 1);
        f.Move(squad, L.Grave);
        f.Move(daneen, L.Grave);
        var evolved = f.Add(C.Evolved, L.MonsterZone, 1);
        if (window != ChairmanRevival.FusionUnused) f.End();
        f.Observe(allos, attack: window == ChairmanRevival.Matched ? 8000 : 3400);
        f.Observe(evolved, attack: 2800);
        if (window != ChairmanRevival.NoReport) f.Add(C.Report, L.Hand);
        if (window == ChairmanRevival.ReportSpent)
        {
            var report = f.Add(C.Report, L.SpellZone);
            f.Resolve(report);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(report, L.Grave);
        }
        if (window == ChairmanRevival.Exact || window == ChairmanRevival.OneTarget)
        {
            // Applied itself is a recyclable GMX card. Remove it as well
            // as Misc to leave just two bodies, or Daneen alone.
            f.Move(applied, L.Removed);
            f.Move(misc, L.Deck);
            if (window == ChairmanRevival.OneTarget) f.Move(squad, L.Deck);
        }
        if (window == ChairmanRevival.ShortGrave || window == ChairmanRevival.HandExact)
        {
            f.Move(misc, L.Deck);
            f.Move(squad, L.Deck);
            f.Move(applied, L.Removed);
            if (window == ChairmanRevival.ShortGrave) f.Move(sent, L.Removed);
        }
        if (window == ChairmanRevival.Spent || window == ChairmanRevival.HandSpent)
        {
            var previous = f.Add(C.Chairman, L.MonsterZone, 3);
            f.Resolve(previous, 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.End();
            f.Move(previous, L.Deck);
        }
        if (window == ChairmanRevival.Called || window == ChairmanRevival.HandCalled)
        {
            var previous = f.Add(C.Chairman, L.Grave);
            var called = f.Enemy(0, C.CalledByTheGrave, L.SpellZone);
            f.Resolve(called);
            f.Target(previous);
            f.Move(previous, L.Removed);
            f.End();
            f.Move(called, L.Grave);
        }
        if (window == ChairmanRevival.HandValley) f.Enemy(5, 47355498, L.SpellZone);
        if (window == ChairmanRevival.SkillDrain) f.Enemy(3, 82732705, L.SpellZone);
        if (window == ChairmanRevival.Main2) f.Duel.Phase = DuelPhase.Main2;
        if (window != ChairmanRevival.PartnerUnused) f.Resolve(partner);
        f.Move(partner, L.MonsterZone, 3);
        partner.IsSpecialSummoned = true;
        if (window != ChairmanRevival.PartnerUnused) f.End();
        if (window == ChairmanRevival.Disabled) f.Disable(partner);
        if (window == ChairmanRevival.NotSolving) f.Link(partner, 1);
        else f.Resolve(partner, window == ChairmanRevival.WrongEffect ? 0 : 1);
        if (window == ChairmanRevival.Negated) f.Duel.NegatedChainIndexList.Add(1);
        var choices = new[] { hand, daneen, squad, misc, sent, paid, selande }
            .Concat(f.Duel.Fields[0].Banished.Where(c => c.IsCode(C.Chairman)))
            .Where(c => c.Location != L.Deck && (c != chairman || window != ChairmanRevival.HandOnly) &&
                (c != hand || window != ChairmanRevival.HandMissing) &&
                (window != ChairmanRevival.HandValley || c.Location != L.Grave)).ToArray();
        if (window == ChairmanRevival.Reordered || window == ChairmanRevival.HandReverse) Array.Reverse(choices);
        bool revive = window == ChairmanRevival.Live || window == ChairmanRevival.Reordered ||
            window == ChairmanRevival.Exact || window == ChairmanRevival.ThreatLeaves ||
            window == ChairmanRevival.PriorTurn || window == ChairmanRevival.NoKnight ||
            window == ChairmanRevival.NegatedChairman || window == ChairmanRevival.ReportGone ||
            window == ChairmanRevival.LostTarget || window == ChairmanRevival.FromHand ||
            window == ChairmanRevival.HandReverse || window == ChairmanRevival.HandExact;
        if (window == ChairmanRevival.NotSolving)
        {
            Check(f.AI.Executor.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false) == null,
                "Partner does not own another selection while the chain is still forming");
            return;
        }
        Check(f.Pick(HintMsg.SpSummon, choices) == (revive ? chairman : window == ChairmanRevival.HandValley ? selande : daneen),
            "Partner chooses the offered Chairman over spent Daneen only for a live removal, window " + window);
        if (!revive) return;

        // Isolate the follow-up from the revival assertion on older executors.
        f.Move(chairman, L.MonsterZone, 0);
        chairman.IsSpecialSummoned = true;
        chairman.Position = (int)CardPosition.FaceUpDefence;
        f.End();
        Check(f.AI.OnSelectEffectYn(chairman, f.Desc(chairman, 1)),
            "Use the revived Chairman's on-summon effect, window " + window);
        var recycle = new[] { misc, applied, squad, daneen, sent }.Where(c => c.Location == L.Grave).ToArray();
        if (window == ChairmanRevival.Reordered || window == ChairmanRevival.HandReverse) Array.Reverse(recycle);
        var pair = f.AI.OnSelectCard(recycle, 2, 2, HintMsg.ToDeck, false);
        Check(pair.Count == 2 && pair.Distinct().Count() == 2 && pair.All(c => recycle.Contains(c)) &&
            (fromHand ? pair.All(c => c == squad || c == daneen || c == sent) : pair.Contains(squad) && pair.Contains(daneen)),
            "Recycle two spent monsters after Chairman enters the field, window " + window);
        f.Link(chairman, 1);
        f.Target(pair.ToArray());
        if (window == ChairmanRevival.ThreatLeaves) f.Move(threat, L.Grave);
        f.Duel.SolvingChainIndex = 1;
        if (window == ChairmanRevival.NegatedChairman)
            f.Duel.NegatedChainIndexList.Add(1);
        else if (window == ChairmanRevival.LostTarget)
        {
            f.Move(squad, L.Removed);
            f.Move(daneen, L.Removed);
        }
        else
        {
            foreach (var material in pair) f.Move(material, L.Deck);
            var attackers = new[] { smaller, threat }.Where(c => c.Location == L.MonsterZone).ToArray();
            if (window == ChairmanRevival.Reordered) Array.Reverse(attackers);
            Check(f.AI.OnSelectYesNo(f.Desc(chairman, 2)) &&
                f.Pick(HintMsg.Destroy, attackers) == (window == ChairmanRevival.ThreatLeaves ? smaller : threat),
                "Destroy the strongest attacker still offered at resolution, window " + window);
            if (threat.Location == L.MonsterZone) f.Move(threat, L.Grave);
        }
        f.End();
        var set = f.Bot.Hand.Single(c => c.IsCode(C.Report));
        f.Move(set, window == ChairmanRevival.ReportGone ? L.Grave : L.SpellZone);
        set.Position = (int)CardPosition.FaceDownDefence;
        Check(ChooseExtra(f, C.Masquerena) == 0, "Preserve the attackers in Main 1, window " + window);
        if (smaller.Location == L.MonsterZone) f.Move(smaller, L.Grave);
        f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewPhase();
        if (window == ChairmanRevival.NoKnight) f.Move(f.Extra(C.LittleKnight), L.Grave);
        int link = window == ChairmanRevival.NoKnight ? ChooseExtra(f, C.Masquerena) :
            ChooseExtra(f, C.LittleKnight, C.Masquerena);
        bool keep = window == ChairmanRevival.NoKnight || window == ChairmanRevival.ReportGone;
        Check(link == (keep ? 0 : C.Masquerena), "I:P after Chairman with both Fusions and Report, window " + window);
        if (keep) return;
        var available = new[] { allos, evolved, chairman, partner };
        if (window == ChairmanRevival.Reordered) Array.Reverse(available);
        var materials = f.AI.OnSelectCard(available, 2, 2, HintMsg.LinkMaterial, false);
        Check(link == C.Masquerena && materials.Count == 2 && materials.Contains(chairman) && materials.Contains(partner),
            "Keep ALLOS and Evolved when making I:P, window " + window);
    }

    public static int Main(string[] args)
    {
        Config.Load(new string[0]);
        NamedCardsManager.Init(args[0]);
        Stock();
        SelandeOpening(false);
        SelandeOpening(true);
        Backrow();
        AppliedOpening();
        Raptor();
        Recovery();
        InterruptedMisc();
        SpentMisc();
        AppliedGuards();
        Placement();
        Allos(C.Daneen, L.Grave);
        Allos(C.Misc, L.Removed);
        Allos(C.Raptor, L.Grave);
        Report(C.Squad);
        Report(C.Chairman);
        Velox();
        Comprex();
        ComprexSetup();
        ComprexProtection();
        SelandeDisable();
        FollowUpBattle();
        SparseExcavation();
        PrincessAfterKnight();
        PrincessTargets(false);
        PrincessTargets(true);
        PrincessGuards();
        DrollControls();
        DrollRecovery();
        foreach (VeloxState state in Enum.GetValues(typeof(VeloxState)))
            PrincessWithVelox(state);
        PrincessReport();
        ChairmanRecovery();
        ChairmanGuards();
        PartnerAfterAsh();
        CalledProtectsSelande();
        foreach (LinkWindow window in Enum.GetValues(typeof(LinkWindow)))
            ReportBeforeLink(window);
        foreach (LoWindow window in Enum.GetValues(typeof(LoWindow)))
            KnightAgainstLo(window);
        AllosBattle();
        AllosCost();
        AllosDestruction();
        foreach (ImpermWindow window in Enum.GetValues(typeof(ImpermWindow)))
            ImpermBeforeBattle(window);
        SheepWithKnight(false);
        SheepWithKnight(true);
        SheepMasks();
        foreach (CalledWindow window in Enum.GetValues(typeof(CalledWindow)))
            CalledOnDiscard(window);
        foreach (WolfWindow window in Enum.GetValues(typeof(WolfWindow)))
            PartnerUnderWolf(window);
        OviraptorUnderWolf(false);
        OviraptorUnderWolf(true);
        DirectKnight(true);
        DirectKnight(false);
        DirectKnightGuards();
        foreach (RaptorWindow window in Enum.GetValues(typeof(RaptorWindow)))
            RaptorUnderDroll(window);
        foreach (EvolvedWindow window in Enum.GetValues(typeof(EvolvedWindow)))
            EvolvedBeforeBattle(window);
        foreach (VeloxBattleWindow window in Enum.GetValues(typeof(VeloxBattleWindow)))
            BattleBeforeSheep(window);
        SecondSeatPair(C.Raptor, C.Partner);
        SecondSeatPair(C.Misc, C.Partner);
        SecondSeatPair(C.Raptor, C.Misc);
        DusterGuards();
        ReportTiming();
        foreach (MondoWindow window in Enum.GetValues(typeof(MondoWindow)))
            CalledAgainstMondo(window);
        foreach (SecondAppliedWindow window in Enum.GetValues(typeof(SecondAppliedWindow)))
            SecondApplied(window);
        AppliedAfterInfinity();
        foreach (LastPairWindow window in Enum.GetValues(typeof(LastPairWindow)))
            LastFusionPair(window);
        foreach (int id in new[] { C.EffectVeiler, C.Raptor, C.Selande, C.Misc, C.Dig, C.Applied,
            C.Partner, C.HarpiesFeatherDuster, C.Raigeki })
            ReportWithoutStarter(id);
        foreach (int missing in new[] { 0, C.Report, C.Daneen })
            ChairmanLead(missing);
        foreach (PaidMiscWindow window in Enum.GetValues(typeof(PaidMiscWindow)))
            PaidMiscBeforeApplied(window);
        foreach (LoneAllosWindow window in Enum.GetValues(typeof(LoneAllosWindow)))
            LoneAllos(window);
        foreach (StoppedSelandeWindow window in Enum.GetValues(typeof(StoppedSelandeWindow)))
            PaidMiscWithSelande(window);
        foreach (DoubleStop window in Enum.GetValues(typeof(DoubleStop)))
            DoubleInterruption(window);
        MiscResponse(94145021, true);
        MiscResponse(94145021, false);
        MiscResponse(C.InfiniteImpermanence, true);
        MiscResponse(C.EffectVeiler, true);
        foreach (DrollPayoff window in Enum.GetValues(typeof(DrollPayoff)))
            AppliedUnderDroll(window);
        SpellColumns();
        foreach (MiscNormalWindow window in Enum.GetValues(typeof(MiscNormalWindow)))
            MiscNormalForDolkka(window);
        foreach (AllosRankWindow window in Enum.GetValues(typeof(AllosRankWindow)))
            ReviveForDolkka(window);
        foreach (PartnerSlot window in Enum.GetValues(typeof(PartnerSlot)))
            PreserveLastSlot(window);
        foreach (EarlyRank window in Enum.GetValues(typeof(EarlyRank)))
            DolkkaBeforeApplied(window);
        foreach (WolfResponseWindow window in Enum.GetValues(typeof(WolfResponseWindow)))
            WolfBeforeDolkka(window);
        foreach (PartnerRevival window in Enum.GetValues(typeof(PartnerRevival)))
            PartnerAfterClear(window);
        foreach (AfterMasquerena window in Enum.GetValues(typeof(AfterMasquerena)))
            AllosAfterMasquerena(window);
        foreach (SecondAllos window in Enum.GetValues(typeof(SecondAllos)))
            KeepSquadAttacking(window);
        foreach (EmptyHandFusion window in Enum.GetValues(typeof(EmptyHandFusion)))
            DaneenAfterReincarnation(window);
        foreach (SpareMisc window in Enum.GetValues(typeof(SpareMisc)))
            MiscBeforeNormal(window);
        foreach (LateRaptor window in Enum.GetValues(typeof(LateRaptor)))
            AllosAfterReincarnation(window);
        foreach (SpentAppliedSearch window in Enum.GetValues(typeof(SpentAppliedSearch)))
            EvolvedAfterApplied(window);
        foreach (FailedConversion window in Enum.GetValues(typeof(FailedConversion)))
            SelandeAfterFailedConversion(window);
        foreach (SpellNegate window in Enum.GetValues(typeof(SpellNegate)))
            SelandeBeforeApplied(window);
        foreach (SquadSweep window in Enum.GetValues(typeof(SquadSweep)))
            PartnerBeforeSquad(window);
        foreach (ClearFinish window in Enum.GetValues(typeof(ClearFinish)))
            MiscAfterClear(window);
        foreach (ReportSweep window in Enum.GetValues(typeof(ReportSweep)))
            ReportBeforeSquad(window);
        foreach (ReportSweep window in new[] { ReportSweep.Live, ReportSweep.Reverse, ReportSweep.LostSpare,
            ReportSweep.ReportOmitted, ReportSweep.NoReport, ReportSweep.LastSquad, ReportSweep.SquadOmitted,
            ReportSweep.Hope, ReportSweep.SmallerAtIdle, ReportSweep.BossOmitted })
        {
            ReportBeforeSquad(window, C.Raptor);
            ReportBeforeSquad(window, C.Report);
        }
        ReportBeforeSquad(ReportSweep.NoHit, C.Report);
        foreach (MaxxSquad window in Enum.GetValues(typeof(MaxxSquad)))
            SquadUnderMaxxC(window);
        foreach (BlackoutWindow window in Enum.GetValues(typeof(BlackoutWindow)))
            PartnerAfterBlackout(window);
        foreach (FullmetalWall window in Enum.GetValues(typeof(FullmetalWall)))
            BattleLastFullmetal(window);
        foreach (BurnCover window in Enum.GetValues(typeof(BurnCover)))
            DefendAfterStardust(window);
        foreach (MetalCover window in Enum.GetValues(typeof(MetalCover)))
            CoverAfterFullmetal(window);
        foreach (ProtectedFusion window in Enum.GetValues(typeof(ProtectedFusion)))
            ShieldAgainstDruiswurm(window);
        foreach (ReportBurn window in Enum.GetValues(typeof(ReportBurn)))
            WaitForFullmetal(window);
        foreach (FullmetalBurn window in Enum.GetValues(typeof(FullmetalBurn)))
            RefuseFullmetalBurn(window);
        foreach (HandReportWindow window in Enum.GetValues(typeof(HandReportWindow)))
            HandReportFinish(window);
        foreach (EvolvedAttack window in Enum.GetValues(typeof(EvolvedAttack)))
            AttackAfterChairman(window);
        foreach (PartnerMaterial window in Enum.GetValues(typeof(PartnerMaterial)))
            KeepPartnerForSelande(window);
        foreach (DragonBattle window in Enum.GetValues(typeof(DragonBattle)))
            SelandeBeforeFullmetal(window);
        foreach (ChairmanSetWindow window in Enum.GetValues(typeof(ChairmanSetWindow)))
            SetAfterDruiswurm(window);
        foreach (FullmetalWindow window in Enum.GetValues(typeof(FullmetalWindow)))
            FourDinosaurs(window);
        foreach (ChengyingWindow window in Enum.GetValues(typeof(ChengyingWindow)))
            ClearChengying(window);
        foreach (SheepRemoval window in Enum.GetValues(typeof(SheepRemoval)))
            ChairmanBeforeQixing(window);
        foreach (ChairmanSearch window in Enum.GetValues(typeof(ChairmanSearch)))
            ChairmanInsteadOfThirdPartner(window);
        foreach (ChairmanRevival window in Enum.GetValues(typeof(ChairmanRevival)))
            ChairmanAfterPartner(window);
        Console.WriteLine("Passed " + (checks - failures) + " of " + checks + " GMX callback and stock checks.");
        return failures == 0 ? 0 : 1;
    }
}
