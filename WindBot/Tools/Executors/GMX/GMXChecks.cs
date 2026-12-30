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

        private void Observe(ClientCard card, int race = 0)
        {
            var data = card.Data;
            if (data == null) throw new InvalidDataException("Missing card " + card.RawId);
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer))
            {
                writer.Write((int)(Query.Type | Query.Level | Query.Attribute | Query.Race |
                    Query.Attack | Query.Defence | Query.Link));
                writer.Write(data.Type);
                writer.Write(data.IsExtraCard() && !data.HasType(CardType.Fusion) ? 0 : data.Level);
                writer.Write(data.Attribute);
                writer.Write(race == 0 ? data.Race : race);
                writer.Write(data.Attack);
                writer.Write(data.Defense);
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
            Duel.RemoveCard(from, card, 0, card.Sequence);
            card.LastLocation = from;
            if (from == L.MonsterZone) Observe(card);
            if (to == L.Deck)
            {
                deck.Cards.Add(card.Data);
                Bot.SetInitialDeck(deck.Cards);
                card.SetId(0);
            }
            AddCard(card, to, slot);
            AI.OnMove(card, 0, (int)from, 0, (int)to);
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
            Duel.CurrentChain.Add(card);
            Duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, Desc(card, offset)));
            Duel.LastChainPlayer = card.Controller;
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

        internal void Normal(ClientCard card)
        {
            Move(card, L.MonsterZone);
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
        Console.WriteLine("Passed " + (checks - failures) + " of " + checks + " GMX callback and stock checks.");
        return failures == 0 ? 0 : 1;
    }
}
