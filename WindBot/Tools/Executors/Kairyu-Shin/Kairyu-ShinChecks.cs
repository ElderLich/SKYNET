// Compile with csc /langversion:6 /reference:WindBot.exe Kairyu-ShinChecks.cs in an isolated
// WindBot output directory. Run Kairyu-ShinChecks.exe <standard/cards.cdb> <AI_Kairyu-Shin.ydk>.
// These are synthetic client offers and callbacks. They do not execute Lua.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using WindBot.Game.AI.Decks;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

internal sealed class KairyuShinChecks
{
    private const int Ocean = 295517, Stealth = 19089195, SeaII = 58203736, Reef = 95602345;
    private const int Dragon = 23931679, Jelly = 95824983, Giga = 43793530, Whale = 96546575;
    private const int Penguin = 12975671, Sonar = 22819092, Tachyon = 7477101, Kraken = 69436288;
    private const int Ark = 48739166, DarkArk = 12744567, Brionac = 50321796;
    private const int Kragen = 67557908, Spawn = 94942656, Shark = 31320433, WhiteAuraWhale = 5614808;
    private const int Grampulse = 85252081, Lancer = 1269512, Anemone = 79130389, Spider = 37279508;
    private const int Fortress = 20145685, Gungnir = 65749035, Codaedalus = 95627840;
    private const int Veiler = 97268402, Droll = 94145021, Ash = 14558127, MaxxC = 23434538;
    private const int Imperm = 10045474;
    private const int Shifter = 91800273, FossilDyna = 42009836, SkillDrain = 82732705, Cyclone = 8267140;
    private const int IronWall = 30459350, Lancea = 34267821, Steelcage = 58775978;
    private const int GaiaPower = 56594520, Sogen = 86318356, Umiiruka = 82999629;
    private static readonly List<int> MainDeck = new List<int>();
    private static readonly List<int> Extra = new List<int>();
    private static int _passed;
    private readonly Duel _duel = new Duel { Turn = 1, Phase = DuelPhase.Main1, IsNewRule = true, IsNewRule2020 = true };
    private readonly GameAI _ai;
    private ClientField Bot { get { return _duel.Fields[0]; } }

    private KairyuShinChecks()
    {
        Bot.Init(MainDeck.Count, 0, 0);
        Bot.SetInitialDeck(MainDeck.Select(NamedCard.Get));
        _duel.Fields[1].Init(40, 0, 1);
        foreach (int id in Extra)
            Bot.ExtraDeck.Add(Card(id, CardLocation.Extra));
        _ai = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "Kairyu-Shin", Dialog = "default" }), _duel);
        _ai.Executor = new KairyuShinExecutor(_ai, _duel);
        _ai.OnNewTurn();
        _ai.OnNewPhase();
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
        _passed++;
    }

    private static ClientCard Card(int id, CardLocation location = CardLocation.Deck, int player = 0)
    {
        var card = new ClientCard(id, location, 0, (int)CardPosition.FaceUpAttack) { Controller = player };
        typeof(ClientCard).GetProperty("Owner").SetValue(card, player);
        foreach (string field in new[] { "Type", "Level", "Attribute", "Attack", "Defense" })
            typeof(ClientCard).GetProperty(field).SetValue(card, typeof(NamedCard).GetProperty(field).GetValue(card.Data));
        return card;
    }

    private ClientCard Place(int id, CardLocation location, int slot = 0)
    {
        int printing = MainDeck.First(raw => new ClientCard(raw, CardLocation.Deck, 0).Id == id);
        ClientCard card = Card(printing, location);
        card.Sequence = slot;
        if (location == CardLocation.Hand) Bot.Hand.Add(card);
        if (location == CardLocation.MonsterZone) Bot.MonsterZone[slot] = card;
        if (location == CardLocation.SpellZone) Bot.SpellZone[slot] = card;
        if (location == CardLocation.Grave) Bot.Graveyard.Add(card);
        typeof(ClientField).GetMethod("TrackRemoveFromDeck", BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(Bot, new object[] { card.RawId });
        Bot.Deck.RemoveAt(Bot.Deck.Count - 1);
        return card;
    }

    private void Chain(ClientCard card, int desc = 0)
    {
        _ai.OnChaining(card, card.Controller);
        _duel.CurrentChain.Add(card);
        _duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, desc));
        _duel.LastChainPlayer = card.Controller;
    }

    private void End(bool negated = false)
    {
        _duel.SolvingChainIndex = 1;
        if (negated) _duel.NegatedChainIndexList.Add(1);
        _ai.OnChainSolved(1);
        FinishChain();
    }

    private void FinishChain()
    {
        _ai.OnChainEnd();
        _duel.CurrentChain.Clear();
        _duel.CurrentChainInfo.Clear();
        _duel.NegatedChainIndexList.Clear();
        _duel.LastChainPlayer = -1;
        _duel.SolvingChainIndex = 0;
    }

    private ClientCard Pick(int hint, params ClientCard[] cards)
    {
        return _ai.OnSelectCard(cards, 1, 1, hint, false).Single();
    }

    private MainPhase Menu()
    {
        return _duel.MainPhase = new MainPhase { CanEndPhase = true };
    }

    private static void Offer(MainPhase menu, ClientCard card, int index, int description = 0)
    {
        menu.ActivableCards.Add(card);
        menu.ActivableDescs.Add(description);
        menu.ActivableIndexes.Add(index);
    }

    private void Move(ClientCard card, CardLocation destination, int slot = 0)
    {
        CardLocation from = card.Location;
        if (from == CardLocation.Hand) Bot.Hand.Remove(card);
        if (from == CardLocation.SpellZone) Bot.SpellZone[card.Sequence] = null;
        if (from == CardLocation.MonsterZone) Bot.MonsterZone[card.Sequence] = null;
        card.Location = destination;
        card.Sequence = slot;
        if (destination == CardLocation.Grave) Bot.Graveyard.Add(card);
        if (destination == CardLocation.SpellZone) Bot.SpellZone[slot] = card;
        if (destination == CardLocation.MonsterZone) Bot.MonsterZone[slot] = card;
        _ai.OnMove(card, 0, (int)from, 0, (int)destination);
    }

    private void NegateFirstLink(ClientCard answer)
    {
        Chain(answer);
        _duel.SolvingChainIndex = 2;
        _duel.NegatedChainIndexList.Add(1);
        _ai.OnChainSolved(2);
        End();
    }

    private void InterruptedPenguin()
    {
        var ocean = Place(Ocean, CardLocation.Hand);
        var penguin = Place(Penguin, CardLocation.Hand);
        var sonar = Place(Sonar, CardLocation.Hand);
        var giga = Place(Giga, CardLocation.Hand);
        var ash = Place(Ash, CardLocation.Hand);
        MainPhase menu = Menu();
        penguin.ActionIndex[1] = 4;
        menu.SpecialSummonableCards.Add(penguin);
        Offer(menu, sonar, 8);
        Offer(menu, ocean, 3);
        MainPhaseAction action = _ai.OnSelectIdleCmd(menu);
        if (action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3)
        {
            Move(ocean, CardLocation.SpellZone, 5);
            Chain(ocean);
            End();
            menu = Menu();
            menu.SpecialSummonableCards.Add(penguin);
            Offer(menu, sonar, 8);
            action = _ai.OnSelectIdleCmd(menu);
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 4,
            "drawn Giga favors Penguin before Sonar");
        Move(penguin, CardLocation.MonsterZone);
        penguin.Position = (int)CardPosition.FaceUpDefence;
        _duel.SummoningCards.Add(penguin);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        menu = Menu();
        Offer(menu, sonar, 1);
        if (ocean.Location == CardLocation.Hand) Offer(menu, ocean, 3);
        Offer(menu, penguin, 5, Penguin * 16 + 1);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 5,
            "choose the Penguin ignition offer over the backup spell");
        Chain(penguin, Penguin * 16 + 1);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == giga, "pay Giga and preserve Sonar through interruption");
        Move(giga, CardLocation.Grave);
        var brionac = Bot.ExtraDeck.Single(c => c.Id == Brionac);
        Check(Pick(HintMsg.Confirm, brionac) == brionac, "reveal the offered Brionac");
        NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
        menu = Menu();
        Offer(menu, sonar, 2);
        if (ocean.Location == CardLocation.Hand) Offer(menu, ocean, 6);
        action = _ai.OnSelectIdleCmd(menu);
        if (action.Action == MainPhaseAction.MainAction.Activate && action.Index == 6)
        {
            Move(ocean, CardLocation.SpellZone, 5);
            Chain(ocean);
            End();
            menu = Menu();
            Offer(menu, sonar, 2);
            action = _ai.OnSelectIdleCmd(menu);
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2 && !_ai.HaveSelectedCards(),
            "Ash retires the expected Penguin search and admits the spare Sonar offer");
        Move(sonar, CardLocation.SpellZone);
        Chain(sonar);
        _duel.SolvingChainIndex = 1;
        var target = Card(Dragon);
        Check(Pick(HintMsg.AddToHand, Card(Jelly), target, Card(Kraken)) == target,
            "Sonar replaces the negated Dragon search instead of assuming it succeeded");
        var dragon = Place(Dragon, CardLocation.Hand);
        End();
        Move(sonar, CardLocation.Grave);
        Check(ocean.Location == CardLocation.SpellZone, "the reduced Normal Summon has an active Ocean");
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        dragon.ActionIndex[0] = 3;
        menu = Menu();
        menu.SummonableCards.Add(dragon);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3 && Bot.Graveyard.Contains(giga),
            "use the reduced Normal Summon with the original cost still paid");
    }

    private void PenguinWhale(int life, bool reverse, bool interrupted = false, bool clear = false)
    {
        _duel.Turn = clear ? 4 : 2;
        Bot.LifePoints = _duel.Fields[1].LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        if (!clear) Opponent(69247929, 0);
        Place(Ocean, CardLocation.SpellZone, 5);
        var penguin = Place(Penguin, CardLocation.Hand);
        for (int i = 1; i <= 3; ++i) Place(Ash, CardLocation.Hand, i);
        Place(clear ? 81275309 : Imperm, CardLocation.Hand, 4);
        bool lethal = life > 2300 && life <= 2750;
        string label = " at " + life + " LP, reversed " + reverse + ", interrupted " + interrupted + ", open " + clear;
        var menu = Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(penguin);
        menu.SpecialSummonableCards.Add(penguin);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.SpSummon,
            "special summon Penguin and preserve the Normal Summon" + label);
        Move(penguin, CardLocation.MonsterZone);
        penguin.IsSpecialSummoned = true;
        penguin.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Type").SetValue(penguin, penguin.Type | (int)CardType.Tuner);
        _duel.SummoningCards.Add(penguin);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, penguin, 0, Penguin * 16 + 1);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
            "start Penguin's WATER search without preselecting a reveal" + label);
        Chain(penguin, Penguin * 16 + 1);
        var costs = Bot.Hand.ToArray();
        var reveals = Bot.ExtraDeck.Where(c => c.IsCode(Brionac, WhiteAuraWhale)).ToArray();
        if (reverse)
        {
            Array.Reverse(costs);
            Array.Reverse(reveals);
        }
        var paid = Pick(HintMsg.Discard, costs);
        Check(paid.Id == Ash, "discard a duplicate Ash before revealing a Synchro" + label);
        Move(paid, CardLocation.Grave);
        Check(Pick(HintMsg.Confirm, reveals).Id == (lethal ? WhiteAuraWhale : Brionac),
            (lethal ? "reveal White Aura Whale for a winning direct attack" : "keep Brionac for the Kairyu-Shin lock") + label);
        if (interrupted)
        {
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
            Check(Bot.Graveyard.Contains(paid) && Bot.HasInDeck(Whale) && !Bot.HasInHand(Whale)
                && penguin.IsFaceup() && !_ai.HaveSelectedCards(), "Ash stops the add and set but leaves the discard spent" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        // Only the Level 7 Fish or the three Level 5 Sea Serpents match the chosen reveal.
        var offers = lethal ? new[] { Card(Whale) } : new[] { Card(Dragon), Card(Dragon), Card(Dragon) };
        if (reverse) Array.Reverse(offers);
        var added = Pick(HintMsg.AddToHand, offers);
        Check(offers.Contains(added) && added.Id == (lethal ? Whale : Dragon) && !_ai.HaveSelectedCards(),
            "add an offered WATER of the revealed Type and printed Level minus one" + label);
        var summon = Place(added.Id, CardLocation.Hand);
        typeof(ClientCard).GetProperty("Level").SetValue(summon, summon.Data.Level - 1);
        if (_ai.OnSelectYesNo(Penguin * 16 + 2))
        {
            penguin.Position = (int)CardPosition.FaceDownDefence;
            typeof(ClientCard).GetProperty("Type").SetValue(penguin, penguin.Data.Type);
            _ai.OnPosChange(penguin, (int)CardPosition.FaceUpDefence, penguin.Position);
        }
        End();
        menu = Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(summon);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Summon,
            "normal summon " + summon.Name + " under Ocean" + label);
        if (!lethal) return;
        penguin.OpParam1 = 1;
        Check(_ai.OnSelectTribute(new[] { penguin }, 1, 1, HintMsg.Release, false).Single() == penguin,
            "tribute Penguin for the Level 6 Mega Fortress Whale" + label);
        Move(penguin, CardLocation.Grave);
        Move(summon, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(summon, summon.Data.Attack + 200);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(summon);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, summon, 0, Whale * 16);
        if (clear)
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "attack the open field without activating Whale" + label);
        else
        {
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate,
                "activate Whale's direct attack effect in Main Phase 1" + label);
            Chain(summon, Whale * 16);
            End();
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        summon.CanDirectAttack = true;
        battle.AttackableCards.Add(summon);
        Check(summon.Attack == 2750 && summon.Attack >= life
            && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack(), "take the winning direct attack with Whale" + label);
    }

    private void PenguinSonar(int life, bool reverse = false, bool drawnGiga = false)
    {
        _duel.Turn = 2;
        Bot.LifePoints = life + 1000;
        _duel.Fields[1].LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        _duel.Fields[1].SpellZone[0] = Card(15259703, CardLocation.SpellZone, 1); // Toon World
        Opponent(69247929, 0);
        var ocean = Place(Ocean, CardLocation.Hand);
        var sonar = Place(Sonar, CardLocation.Hand, 1);
        Place(Ash, CardLocation.Hand, 2);
        Place(Ash, CardLocation.Hand, 3);
        Place(drawnGiga ? Giga : Ash, CardLocation.Hand, 4);
        var penguin = Place(Penguin, CardLocation.MonsterZone, 2);
        penguin.IsSpecialSummoned = true;
        penguin.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Type").SetValue(penguin, penguin.Type | (int)CardType.Tuner);
        _duel.SummoningCards.Add(penguin);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        string label = " at " + life + " LP, reversed " + reverse + ", Giga drawn " + drawnGiga;
        bool lethal = life == 7000 && !drawnGiga;
        ClientCard mega = null, jelly = null, giga = null;
        // After Ocean, either search can go first. Jellyfish can also be summoned between them.
        for (int step = 0; step < 4; ++step)
        {
            var menu = Menu();
            menu.CanBattlePhase = true;
            var effects = new List<ClientCard>();
            if (ocean.Location == CardLocation.Hand) effects.Add(ocean);
            if (sonar.Location == CardLocation.Hand) effects.Add(sonar);
            if (mega == null) effects.Add(penguin);
            if (reverse) effects.Reverse();
            foreach (var card in effects)
                Offer(menu, card, menu.ActivableCards.Count, card == penguin ? Penguin * 16 + 1 : 0);
            if (jelly == null || jelly.Location == CardLocation.Hand)
                foreach (var card in Bot.Hand.Where(c => c.IsCode(Ash, Jelly, Giga, Whale)))
                {
                    card.ActionIndex[0] = menu.SummonableCards.Count;
                    menu.SummonableCards.Add(card);
                }
            var action = _ai.OnSelectIdleCmd(menu);
            var chosen = action.Action == MainPhaseAction.MainAction.Activate ? effects[action.Index] : null;
            if (step == 0 && lethal)
                Check(chosen == ocean, "activate Ocean before spending Penguin or Sonar for 7000 direct" + label);
            if (chosen == ocean)
            {
                Move(ocean, CardLocation.SpellZone, 5);
                Chain(ocean);
                End();
                foreach (var body in Bot.Hand.Where(c => c.HasAttribute(CardAttribute.Water)))
                    typeof(ClientCard).GetProperty("Level").SetValue(body, body.Data.Level - 1);
                continue;
            }
            if (chosen == sonar)
            {
                Move(sonar, CardLocation.SpellZone);
                Chain(sonar);
                _duel.SolvingChainIndex = 1;
                var offers = new[] { Jelly, Dragon, Whale, Kraken, Giga }.SelectMany(id =>
                    Enumerable.Range(0, Bot.GetCardCountInDeck(id)).Select(i => Card(id))).ToArray();
                if (reverse) Array.Reverse(offers);
                var add = Pick(HintMsg.AddToHand, offers);
                Check(lethal && add.Id == Jelly && _ai.OnSelectYesNo(Sonar * 16),
                    "use Sonar for Jellyfish and accept the free Giga" + label);
                jelly = Place(Jelly, CardLocation.Hand);
                typeof(ClientCard).GetProperty("Level").SetValue(jelly, 3);
                Check(Pick(HintMsg.SpSummon, Card(Giga)).Id == Giga, "take the offered Giga from the Deck" + label);
                giga = Place(Giga, CardLocation.MonsterZone);
                giga.IsSpecialSummoned = true;
                typeof(ClientCard).GetProperty("Level").SetValue(giga, 4);
                typeof(ClientCard).GetProperty("Attack").SetValue(giga, 2650);
                End();
                Move(sonar, CardLocation.Grave);
            }
            else if (chosen == penguin)
            {
                Chain(penguin, Penguin * 16 + 1);
                var cost = Pick(HintMsg.Discard, Bot.Hand.ToArray());
                if (lethal) Check(cost.Id == Ash, "preserve Sonar and Jellyfish at Penguin's discard" + label);
                Move(cost, CardLocation.Grave);
                var reveals = Bot.ExtraDeck.Where(c => c.IsCode(Brionac, WhiteAuraWhale)).ToArray();
                if (reverse) Array.Reverse(reveals);
                Check(Pick(HintMsg.Confirm, reveals).Id == (lethal ? WhiteAuraWhale : Brionac),
                    (lethal ? "reveal White Aura for the full direct attack" : "retain the Brionac lock route") + label);
                if (!lethal) return;
                _duel.SolvingChainIndex = 1;
                Check(Pick(HintMsg.AddToHand, Card(Whale)).Id == Whale, "search Mega Fortress Whale" + label);
                mega = Place(Whale, CardLocation.Hand);
                typeof(ClientCard).GetProperty("Level").SetValue(mega, 6);
                if (_ai.OnSelectYesNo(Penguin * 16 + 2)) penguin.Position = (int)CardPosition.FaceDownDefence;
                End();
            }
            else
            {
                Check(jelly != null && action.Action == MainPhaseAction.MainAction.Summon
                    && menu.SummonableCards[action.Index] == jelly, "reserve the Normal Summon for Jellyfish" + label);
                Move(jelly, CardLocation.MonsterZone, 1);
                typeof(ClientCard).GetProperty("Attack").SetValue(jelly, 1600);
                _duel.LastSummonPlayer = 0;
                _duel.SummoningCards.Add(jelly);
                _ai.OnSummoning();
                _duel.SummoningCards.Clear();
            }
        }
        Check(giga != null && mega != null && jelly != null && jelly.Location == CardLocation.MonsterZone
            && giga.Attack + jelly.Attack + mega.Data.Attack + 200 == life && Bot.HasInDeck(Ocean),
            "retain a spare Ocean to deploy Mega alongside 2650 Giga and 1600 Jellyfish" + label);
        var follow = Menu();
        follow.CanBattlePhase = true;
        Offer(follow, jelly, 0, Jelly * 16);
        Check(_ai.OnSelectIdleCmd(follow).Action == MainPhaseAction.MainAction.Activate,
            "activate Jellyfish to complete 7000 direct" + label);
        Chain(jelly, Jelly * 16);
        Check(Pick(HintMsg.ToGrave, ocean, Card(Ocean), Card(Ocean)).Location == CardLocation.Deck,
            "preserve the field Ocean for Whale" + label);
        Place(Ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, mega) == mega && !_ai.HaveSelectedCards(), "deploy Mega from hand" + label);
    }

    private void SonarBattle(int life, int effect, int expected, bool reverse = false, bool negated = false, bool main2 = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        if (main2) _duel.Phase = DuelPhase.Main2;
        _ai.OnNewPhase();
        Opponent(69247929, 0);
        bool continuous = effect == 72302403 || effect == Steelcage || effect == 53239672 || effect == 85742772
            || effect == 95220856 || effect == 34646691;
        if (continuous)
        {
            var restriction = Card(effect, CardLocation.SpellZone, 1);
            if (negated) typeof(ClientCard).GetProperty("Disabled").SetValue(restriction, 1);
            enemy.SpellZone[0] = restriction;
        }
        var ocean = Place(Ocean, CardLocation.Hand);
        var sonar = Place(Sonar, CardLocation.Hand, 1);
        for (int i = 2; i < 5; ++i) Place(Ash, CardLocation.Hand, i);
        Place(24224830, CardLocation.Hand, 5);
        var menu = Menu();
        menu.CanBattlePhase = !main2;
        Offer(menu, sonar, 5);
        Offer(menu, ocean, 3);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " at " + life + " LP, " + _duel.Phase + ", reversed " + reverse;
        if (effect != 0) label += " under " + NamedCard.Get(effect).Name + ", negated " + negated;
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3, "activate Ocean before Sonar" + label);
        Move(ocean, CardLocation.SpellZone, 5);
        Chain(ocean);
        if (effect != 0 && !continuous)
        {
            // Re-evaluate the finish when the opponent stops attacks in response to Ocean.
            Chain(Card(effect, CardLocation.SpellZone, 1));
            _duel.SolvingChainIndex = 2;
            if (negated) _duel.NegatedChainIndexList.Add(2);
            _ai.OnChainSolved(2);
        }
        End();
        menu = Menu();
        menu.CanBattlePhase = !main2;
        Offer(menu, sonar, 2);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2, "commit Sonar" + label);
        Move(sonar, CardLocation.SpellZone);
        Chain(sonar);
        _duel.SolvingChainIndex = 1;
        var offers = new[] { Jelly, Dragon, Whale, Kraken, Giga }.SelectMany(id =>
            Enumerable.Range(0, Bot.GetCardCountInDeck(id)).Select(i => Card(id))).ToArray();
        if (reverse) Array.Reverse(offers);
        Check(Pick(HintMsg.AddToHand, offers).Id == expected,
            (expected == Dragon ? "search Kairyu-Shin without a Mega finish" : "search Mega for direct lethal") + label);
        Place(expected, CardLocation.Hand);
        Check(_ai.OnSelectYesNo(Sonar * 16) && Pick(HintMsg.SpSummon, Card(Giga)).Id == Giga && !_ai.HaveSelectedCards(),
            "accept Giga from the Deck after Sonar" + label);
    }

    private void PenguinMaterials(bool liveLock, int partner = Whale)
    {
        // The hand summon procedure grants Tuner status independently of Penguin's search.
        var penguin = Place(Penguin, CardLocation.MonsterZone);
        penguin.IsSpecialSummoned = true;
        penguin.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Type").SetValue(penguin, penguin.Type | (int)CardType.Tuner);
        var body = Place(partner, CardLocation.Hand);
        var jelly = Place(Jelly, CardLocation.Hand);
        if (!liveLock)
        {
            Place(Ash, CardLocation.Hand);
            Place(Ash, CardLocation.Hand);
            var cost = Place(Ash, CardLocation.Hand);
            Chain(penguin, Penguin * 16 + 1);
            Move(cost, CardLocation.Grave);
            var reveals = Bot.ExtraDeck.Where(c => c.Id == Brionac || (partner != Whale && c.Id == WhiteAuraWhale));
            Pick(HintMsg.Confirm, reveals.ToArray());
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
        }
        Move(jelly, CardLocation.MonsterZone, 1);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(jelly);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        Chain(jelly, Jelly * 16);
        Place(Ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        Move(body, CardLocation.MonsterZone, 2);
        body.IsSpecialSummoned = true;
        End();
    }

    private void MakePenguinSynchro(ClientCard synchro)
    {
        var penguin = Bot.MonsterZone[0];
        var body = Bot.MonsterZone[2];
        Check(Pick(HintMsg.SynchroMaterial, penguin) == penguin, "use the face-up Penguin Tuner after Ash");
        penguin.OpParam1 = penguin.Level;
        body.OpParam1 = body.Level;
        Check(_ai.OnSelectSum(new[] { body }, new[] { penguin }, synchro.Data.Level, 1, 1, HintMsg.SynchroMaterial, true)
            .Single() == body, "complete " + synchro.Name + " with " + body.Name + " and keep Jellyfish for battle");
        _ai.CleanSelectMaterials();
        Move(penguin, CardLocation.Grave);
        Move(body, CardLocation.Grave);
        FieldExtra(synchro.Id);
        _duel.SummoningCards.Add(synchro);
        _ai.OnSpSummoning();
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
    }

    private void SendOpponentToGrave(ClientCard card)
    {
        var enemy = _duel.Fields[1];
        enemy.MonsterZone[card.Sequence] = null;
        card.Location = CardLocation.Grave;
        enemy.Graveyard.Add(card);
        _ai.OnMove(card, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
    }

    private void PenguinSynchro(bool liveLock, bool destroyed = false, int warwolfLife = 0)
    {
        _duel.Turn = liveLock ? 4 : 2;
        Bot.LifePoints = _duel.Fields[1].LifePoints = warwolfLife == 0 ? 4200 : warwolfLife;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var enemy = _duel.Fields[1];
        var blocker = Opponent(warwolfLife == 0 ? 89631139 : 69247929, 0);
        blocker.IsSpecialSummoned = warwolfLife == 0;
        PenguinMaterials(liveLock);
        var penguin = Bot.MonsterZone[0];
        var jelly = Bot.MonsterZone[1];
        var mega = Bot.MonsterZone[2];
        var menu = Menu();
        menu.CanBattlePhase = true;
        var white = Bot.ExtraDeck.Single(c => c.Id == WhiteAuraWhale);
        menu.SpecialSummonableCards.Add(white);
        if (liveLock)
        {
            // Sea Stealth II leaves Levels unchanged. Both 1+5 and 1+7 are legal,
            // but Mega and Dragon can already deal 4550 directly.
            Place(SeaII, CardLocation.SpellZone);
            Place(Dragon, CardLocation.MonsterZone, 3);
            menu.SpecialSummonableCards.Add(Bot.ExtraDeck.Single(c => c.Id == Brionac));
            Offer(menu, mega, 0, Whale * 16);
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
                "preserve the live lock and Mega's direct attacks over either offered WATER Synchro");
            return;
        }
        var action = _ai.OnSelectIdleCmd(menu);
        // Mega beats Warwolf for 550, then Jellyfish deals 1400. Clearing it instead permits 2800 + 1400.
        if (warwolfLife == 1950 || warwolfLife == 4201)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "preserve Mega when White Aura adds no lethal attack against Warwolf at " + warwolfLife + " LP");
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon, warwolfLife == 4200
            ? "clear a lone Warwolf with White Aura Whale for 4200 direct after Ash"
            : "Synchro Summon White Aura Whale after Ash stops Penguin against Blue-Eyes");
        MakePenguinSynchro(white);
        Check(_ai.OnSelectEffectYn(white, destroyed ? WhiteAuraWhale * 16 : -1) && !_ai.HaveSelectedCards(),
            "accept White Aura Whale's non-targeting destruction without selecting a victim");
        Chain(white, WhiteAuraWhale * 16);
        _duel.SolvingChainIndex = 1;
        SendOpponentToGrave(blocker);
        End();
        if (destroyed)
        {
            ThreatenBackrow(4178474, white, 0);
            _duel.SolvingChainIndex = 1;
            Move(white, CardLocation.Grave);
            End();
            Check(_ai.OnSelectEffectYn(white, -1), "accept White Aura Whale's graveyard recovery after Raigeki Break");
            Chain(white, WhiteAuraWhale * 16 + 1);
            Check(Pick(HintMsg.Remove, mega, penguin) == penguin && !_ai.HaveSelectedCards(),
                "banish the spent Penguin instead of Mega to revive White Aura Whale");
            return;
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(jelly);
        battle.AttackableCards.Add(white);
        jelly.CanDirectAttack = white.CanDirectAttack = true;
        white.ActionIndex[1] = 1;
        var attack = _ai.OnSelectBattleCmd(battle);
        var first = battle.AttackableCards[attack.Index];
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && _ai.OnSelectBattleDirectAttack(),
            "make the first direct attack on the cleared field");
        enemy.LifePoints -= first.Attack;
        first.Attacked = true;
        battle.AttackableCards.Remove(first);
        var last = battle.AttackableCards.Single();
        last.ActionIndex[1] = 0;
        Check(last.Attack == enemy.LifePoints && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack(), "finish 4200 with one direct attack each from White Aura Whale and Jellyfish");
    }

    private void WhiteAuraDouble(int life, bool wipe, int second = 32274490, int obstacle = 0, bool reverse = false,
        bool defense = false, int first = 32274490, bool summon = true)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var original = Opponent(first, 0);
        var other = Opponent(second, 1, defense);
        other.IsSpecialSummoned = defense || second == 89631139;
        int resistance = original.Attack + (defense ? other.Defense : other.Attack);
        PenguinMaterials(false);
        if (obstacle == 12607053)
        {
            Chain(Card(obstacle, CardLocation.SpellZone, 1));
            End();
        }
        else if (obstacle != 0)
            enemy.SpellZone[0] = Card(obstacle, CardLocation.SpellZone, 1);
        string label = " against " + original.Name + " and " + other.Name + (defense ? " in Defense" : "")
            + " at " + life + " LP, reversed " + reverse;
        if (obstacle != 0) label += " with " + NamedCard.Get(obstacle).Name;
        var white = Bot.ExtraDeck.Single(c => c.Id == WhiteAuraWhale);
        var jelly = Bot.MonsterZone[1];
        var menu = Menu();
        menu.CanBattlePhase = true;
        menu.SpecialSummonableCards.Add(white);
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "keep Mega without a two-hit finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon,
            "summon White Aura Whale after Ash" + label);
        MakePenguinSynchro(white);
        bool accept = reverse ? _ai.OnSelectEffectYn(white, -1) :
            _ai.OnSelectChain(new[] { white }, new[] { WhiteAuraWhale * 16 }, new[] { false }) == 0;
        Check(accept == wipe && !_ai.HaveSelectedCards(),
            (wipe ? "keep the destruction effect" : "leave both monsters for White Aura") + label);
        if (wipe) return;
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in reverse ? new[] { white, jelly } : new[] { jelly, white })
        {
            attacker.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        for (int strike = 1; strike <= 2; ++strike)
        {
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == white,
                "attack with White Aura on strike " + strike + label);
            var targets = enemy.GetFaceupMonsters().ToArray();
            if (reverse) Array.Reverse(targets);
            var target = Pick(HintMsg.AttackTarget, targets);
            int power = target.IsDefense() ? target.Defense : target.Attack;
            Check(targets.Contains(target) && white.Attack > power,
                "attack the offered " + target.Name + label);
            Bot.BattlingMonster = white;
            enemy.BattlingMonster = target;
            _ai.OnAttack();
            enemy.LifePoints -= white.Attack - power;
            SendOpponentToGrave(target);
            Bot.BattlingMonster = enemy.BattlingMonster = null;
            _duel.Phase = DuelPhase.BattleStep;
            if (strike == 1 && obstacle == 30606547)
            {
                // The Dark Door permits another attack by the same field instance.
                battle.AttackableCards.Remove(jelly);
                white.ActionIndex[1] = 0;
            }
        }
        Check(enemy.GetMonsterCount() == 0 && enemy.LifePoints == life - 2 * white.Attack + resistance,
            "apply only the two monster hits" + label);
        if (enemy.LifePoints <= 0) return;
        battle.AttackableCards.Remove(white);
        white.Attacked = true;
        jelly.CanDirectAttack = true;
        jelly.ActionIndex[1] = 0;
        Check(battle.AttackableCards.Single() == jelly && jelly.Attack >= enemy.LifePoints
            && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack(), "finish with Jellyfish's direct hit" + label);
    }

    private enum PierceBoard { Giga, Pair, Mixed, Set }

    private void WhiteAuraPierce(int life, bool summon, PierceBoard board = PierceBoard.Giga, int obstacle = 0,
        bool reverse = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        if (board == PierceBoard.Set)
            enemy.MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        else
            Opponent(Giga, 0, true).IsSpecialSummoned = true; // Ancient Rules in Defense Position
        if (board == PierceBoard.Pair) Opponent(Giga, 1, true).IsSpecialSummoned = true;
        if (board == PierceBoard.Mixed) Opponent(69247929, 1);
        PenguinMaterials(false);
        if (obstacle == 12607053)
        {
            Chain(Card(obstacle, CardLocation.SpellZone, 1));
            End();
        }
        else if (obstacle != 0)
            enemy.SpellZone[0] = Card(obstacle, CardLocation.SpellZone, 1);
        var menu = Menu();
        menu.CanBattlePhase = true;
        var white = Bot.ExtraDeck.Single(c => c.Id == WhiteAuraWhale);
        menu.SpecialSummonableCards.Add(white);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " at " + life + " LP, " + board + ", reversed " + reverse;
        if (obstacle != 0) label += " under " + NamedCard.Get(obstacle).Name;
        if (!summon)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "retain Mega without a new piercing finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 0,
            "Synchro Summon White Aura Whale for piercing damage" + label);
        MakePenguinSynchro(white);
        if (board == PierceBoard.Mixed)
        {
            Check(_ai.OnSelectEffectYn(white, WhiteAuraWhale * 16) && !_ai.HaveSelectedCards(),
                "clear only the attack-position Warwolf" + label);
            Chain(white, WhiteAuraWhale * 16);
            _duel.SolvingChainIndex = 1;
            SendOpponentToGrave(enemy.MonsterZone[1]);
            End();
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var jelly = Bot.MonsterZone[1];
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(reverse ? white : jelly);
        battle.AttackableCards.Add(reverse ? jelly : white);
        white.ActionIndex[1] = reverse ? 0 : 1;
        jelly.ActionIndex[1] = reverse ? 1 : 0;
        for (int strike = 1; strike <= (board == PierceBoard.Pair ? 2 : 1); ++strike)
        {
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == white.ActionIndex[1],
                "pierce with White Aura on attack " + strike + label);
            var targets = enemy.GetFaceupMonsters().ToArray();
            if (reverse) Array.Reverse(targets);
            var target = Pick(HintMsg.AttackTarget, targets);
            Check(target.IsDefense() && white.Attack - target.Defense == 1300, "pierce an offered Giga" + label);
            enemy.LifePoints -= white.Attack - target.Defense;
            SendOpponentToGrave(target);
        }
        // The extra attack is only against monsters. The direct offer belongs to Jellyfish.
        battle.AttackableCards.Remove(white);
        white.Attacked = true;
        jelly.CanDirectAttack = true;
        jelly.ActionIndex[1] = 0;
        Check(enemy.GetMonsterCount() == 0 && enemy.LifePoints > 0 && enemy.LifePoints <= jelly.Attack
            && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
            "finish directly with the retained Jellyfish" + label);
    }

    private enum GungnirBoard { Bog, ShortHand, NoOffer, Imperm, ThreeTargets, SharkOath, Gravity, Stumbling }

    private void GungnirFinish(int life, int count, GungnirBoard board = GungnirBoard.Bog, bool reverse = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var wolf = Opponent(69247929, 0);
        int stop = board == GungnirBoard.Gravity ? 85742772 : board == GungnirBoard.Stumbling ? 34646691 : 95220856;
        var restriction = enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        if (board == GungnirBoard.ThreeTargets)
            enemy.SpellZone[1] = Card(72302403, CardLocation.SpellZone, 1);
        if (board == GungnirBoard.Imperm)
            enemy.SpellZone[1] = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        PenguinMaterials(false, 81275309);
        SpecialSummoned(Bot.MonsterZone[2]);
        if (board == GungnirBoard.Stumbling)
            Bot.MonsterZone[1].Position = Bot.MonsterZone[2].Position = (int)CardPosition.FaceUpDefence;
        if (board == GungnirBoard.ShortHand) Move(Bot.Hand.Last(), CardLocation.Grave);
        if (board == GungnirBoard.ThreeTargets) Place(Imperm, CardLocation.Hand, 2);
        if (board == GungnirBoard.SharkOath)
        {
            var shark = Card(Shark, CardLocation.MonsterZone);
            Chain(shark, Shark * 16 + 1);
            _duel.CurrentChainInfo[0].Targets.Add(shark);
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
        }
        var gungnir = Bot.ExtraDeck.Single(c => c.Id == Gungnir);
        var menu = Menu();
        menu.CanBattlePhase = true;
        gungnir.ActionIndex[1] = 3;
        if (board != GungnirBoard.NoOffer) menu.SpecialSummonableCards.Add(gungnir);
        string label = " with Raiho after Ash at " + life + " LP, " + board + ", reversed " + reverse;
        var action = _ai.OnSelectIdleCmd(menu);
        if (count == 0)
        {
            Check(action.Action != MainPhaseAction.MainAction.SpSummon && !_ai.HaveSelectedCards(),
                "hold the materials without an offered Gungnir finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 3,
            "Synchro Summon Gungnir" + label);
        MakePenguinSynchro(gungnir);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, gungnir, 4, Gungnir * 16);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 4 && !_ai.HaveSelectedCards(),
            "use Gungnir to clear the attack path" + label);
        Chain(gungnir, Gungnir * 16);
        var costs = Bot.Hand.ToList();
        if (reverse) costs.Reverse();
        var first = Pick(HintMsg.Discard, costs.ToArray());
        var paid = new List<ClientCard> { first };
        if (costs.Count > 1)
            paid.AddRange(_ai.OnSelectCard(costs.Except(paid).ToList(), 0, 1, HintMsg.Discard, true));
        Check(paid.Count == count && paid.Distinct().Count() == count && paid.All(costs.Contains),
            "pay only the required number of distinct discards" + label);
        foreach (var card in paid) Move(card, CardLocation.Grave);
        var offers = new List<ClientCard> { wolf, restriction };
        if (board == GungnirBoard.Imperm) offers.Insert(0, enemy.SpellZone[1]);
        if (reverse) offers.Reverse();
        var targets = _ai.OnSelectCard(offers, count, count, HintMsg.Destroy, false);
        Check(targets.Count == count && targets.Contains(restriction) && targets.Contains(wolf) == (count == 2)
            && !_ai.HaveSelectedCards(), "target the restriction and only a necessary Warwolf" + label);
        foreach (var target in targets) _duel.CurrentChainInfo[0].Targets.Add(target);
        if (board == GungnirBoard.Imperm)
        {
            ThreatenBackrow(Imperm, gungnir, 1);
            _duel.SolvingChainIndex = 2;
            _duel.NegatedChainIndexList.Add(1);
            _ai.OnChainSolved(2);
            End();
            Check(paid.All(Bot.Graveyard.Contains) && enemy.MonsterZone[0] == wolf && enemy.SpellZone[0] == restriction
                && !_ai.HaveSelectedCards(), "leave both costs spent and both targets in place after Impermanence" + label);
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            menu = Menu();
            menu.CanBattlePhase = true;
            Place(Imperm, CardLocation.Hand);
            Offer(menu, gungnir, 4, Gungnir * 16);
            Check(_ai.OnSelectIdleCmd(menu).Action != MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
                "retire the stopped two-target plan before the next turn" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        if (targets.Contains(wolf)) SendOpponentToGrave(wolf);
        enemy.SpellZone[0] = null;
        restriction.Location = CardLocation.Grave;
        enemy.Graveyard.Add(restriction);
        _ai.OnMove(restriction, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        End();
        FinishAttacks(gungnir, Bot.MonsterZone[1], label);
    }

    private void BrionacFinish(int life, bool summon, int blocker = 69247929, bool swords = false,
        bool reverse = false, bool negate = false, bool shortHand = false, bool leaveMonster = false,
        bool twoLocks = false, int barrier = 0, bool returnBarrier = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var targets = new List<ClientCard>();
        if (blocker != 0)
        {
            var monster = Opponent(blocker, 0);
            monster.IsSpecialSummoned = blocker == 89631139;
            targets.Add(monster);
        }
        if (swords)
            targets.Add(enemy.SpellZone[0] = Card(72302403, CardLocation.SpellZone, 1));
        if (twoLocks)
        {
            var second = Card(72302403, CardLocation.SpellZone, 1);
            second.Sequence = 2;
            targets.Add(enemy.SpellZone[2] = second);
        }
        if (barrier != 0)
        {
            enemy.SpellZone[3] = Card(barrier, CardLocation.SpellZone, 1);
            enemy.SpellZone[3].Sequence = 3;
        }
        if (negate)
            enemy.SpellZone[1] = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        PenguinMaterials(false, Giga);
        if (barrier == 95220856) SpecialSummoned(Bot.MonsterZone[2]);
        // Stumbling and Level Limit already changed the two attackers' positions.
        bool defense = barrier == 34646691 || barrier == 3136426;
        if (defense) Bot.MonsterZone[1].Position = Bot.MonsterZone[2].Position = (int)CardPosition.FaceUpDefence;
        if (shortHand) Move(Bot.Hand.Last(), CardLocation.Grave);
        var brionac = Bot.ExtraDeck.Single(c => c.Id == Brionac);
        var menu = Menu();
        menu.CanBattlePhase = true;
        if (barrier == 30606547 || barrier == 85742772 || barrier == 95220856)
        {
            var link = Bot.ExtraDeck.Single(c => c.Id == Anemone);
            link.ActionIndex[1] = 0;
            menu.SpecialSummonableCards.Add(link);
        }
        brionac.ActionIndex[1] = menu.SpecialSummonableCards.Count;
        menu.SpecialSummonableCards.Add(brionac);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " against " + string.Join(" and ", targets.Select(c => c.Name))
            + (barrier != 0 ? " with " + enemy.SpellZone[3].Name : "") + " at " + life
            + " LP, reversed " + reverse + ", costs " + Bot.Hand.Count;
        if (!summon)
        {
            Check(action.Action == (defense ? MainPhaseAction.MainAction.ToEndPhase : MainPhaseAction.MainAction.ToBattlePhase)
                && !_ai.HaveSelectedCards(), "retain Giga without a new Brionac finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index] == brionac,
            "Synchro Summon Brionac after Ash" + label);
        MakePenguinSynchro(brionac);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, brionac, 3, Brionac * 16);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3 && !_ai.HaveSelectedCards(),
            "activate Brionac to clear the attack path" + label);
        Chain(brionac, Brionac * 16);
        // SelectSubGroup asks for one discard at a time. Both cards remain in hand until confirmation.
        var costs = Bot.Hand.ToList();
        if (reverse) costs.Reverse();
        var paid = new List<ClientCard> { Pick(HintMsg.Discard, costs.ToArray()) };
        var offered = targets.ToList();
        if (leaveMonster) targets.RemoveAll(c => c.IsMonster());
        if (barrier != 0) offered.Add(enemy.SpellZone[3]);
        if (returnBarrier) targets.Add(enemy.SpellZone[3]);
        if (negate) offered.Insert(0, enemy.SpellZone[1]);
        if (reverse) offered.Reverse();
        if (offered.Count > 1 && costs.Count > 1)
            paid.AddRange(_ai.OnSelectCard(costs.Except(paid).ToList(), 0, 1, HintMsg.Discard, true));
        Check(paid.Distinct().Count() == targets.Count && paid.All(Bot.Hand.Contains),
            "discard once for each necessary bounce" + label);
        foreach (var cost in paid) Move(cost, CardLocation.Grave);
        var chosen = _ai.OnSelectCard(offered, paid.Count, paid.Count, HintMsg.ReturnToHand, false);
        Check(chosen.Count == targets.Count && targets.All(chosen.Contains) && !_ai.HaveSelectedCards(),
            "return the visible blockers without spending a card on unknown backrow" + label);
        foreach (var card in chosen) _duel.CurrentChainInfo[0].Targets.Add(card);
        if (negate)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            Check(paid.All(Bot.Graveyard.Contains) && !_ai.HaveSelectedCards(),
                "keep the Brionac cost spent after Impermanence" + label);
            return;
        }
        if (!leaveMonster && barrier != 30606547 && !returnBarrier) return;
        _duel.SolvingChainIndex = 1;
        foreach (var target in chosen)
        {
            var from = target.Location;
            if (from == CardLocation.MonsterZone) enemy.MonsterZone[target.Sequence] = null;
            else enemy.SpellZone[target.Sequence] = null;
            target.Location = CardLocation.Hand;
            enemy.Hand.Add(target);
            _ai.OnMove(target, 1, (int)from, 1, (int)CardLocation.Hand);
        }
        End();
        if (!leaveMonster && returnBarrier && life > brionac.Attack)
        {
            FinishAttacks(brionac, Bot.MonsterZone[1], label);
            return;
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        var jelly = Bot.MonsterZone[1];
        var wolf = enemy.MonsterZone[0];
        foreach (var body in reverse ? new[] { brionac, jelly } : new[] { jelly, brionac })
        {
            body.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(body);
        }
        if (!leaveMonster) brionac.CanDirectAttack = jelly.CanDirectAttack = true;
        var attack = _ai.OnSelectBattleCmd(battle);
        if (!leaveMonster)
        {
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == brionac
                && brionac.Attack >= life && _ai.OnSelectBattleDirectAttack(),
                "finish in one direct attack after the bounce" + label);
            return;
        }
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == brionac
            && Pick(HintMsg.AttackTarget, wolf) == wolf, "attack the remaining monster after clearing the restriction" + label);
        Bot.BattlingMonster = brionac;
        enemy.BattlingMonster = wolf;
        _ai.OnAttack();
        enemy.LifePoints -= brionac.Attack - wolf.Attack;
        SendOpponentToGrave(wolf);
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        brionac.Attacked = true;
        battle.AttackableCards.Remove(brionac);
        _duel.Phase = DuelPhase.BattleStep;
        jelly.ActionIndex[1] = 0;
        jelly.CanDirectAttack = true;
        Check(enemy.LifePoints > 0 && enemy.LifePoints <= jelly.Attack
            && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
            "finish with Jellyfish while preserving unneeded discards" + label);
    }

    private void PreserveBackupSearch()
    {
        Place(Ocean, CardLocation.SpellZone, 5);
        var penguin = Place(Penguin, CardLocation.MonsterZone);
        var tachyon = Place(Tachyon, CardLocation.Hand);
        var giga = Place(Giga, CardLocation.Hand);
        var imperm = Place(Imperm, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(penguin, Penguin * 16 + 1), "Penguin can pay Giga with a backup search in hand");
        Chain(penguin, Penguin * 16 + 1);
        Check(Pick(HintMsg.Discard, tachyon, giga, imperm) == giga,
            "discard Giga even with Seventh Tachyon listed first");
        Move(giga, CardLocation.Grave);
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.Single(c => c.Id == Brionac)).Id == Brionac,
            "reveal Brionac after paying Giga");
        NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
        MainPhase menu = Menu();
        Offer(menu, tachyon, 5);
        MainPhaseAction action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 5 && Bot.Graveyard.Contains(giga),
            "use the retained Tachyon after Ash with the discard still paid");
        Move(tachyon, CardLocation.SpellZone);
        Chain(tachyon);
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.Where(c => c.IsCode(Ark, DarkArk)).ToArray()).Id == DarkArk,
            "choose the Rank 5 reveal after Penguin fails");
        _duel.SolvingChainIndex = 1;
        var dragon = Place(Dragon, CardLocation.Hand);
        Check(Pick(HintMsg.ToDeck, dragon, imperm) == imperm,
            "top-deck an available card without returning the only Dragon");
        End();
    }

    private void TachyonWhale(int life, bool haveJelly, bool reverse = false, int stop = 0)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Opponent(69247929, 0);
        if (stop == Whale) Place(Whale, CardLocation.Grave);
        if (stop == 53239672) enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        var first = Place(haveJelly ? Tachyon : Ocean, CardLocation.Hand);
        var sonar = Place(Sonar, CardLocation.Hand, 1);
        Place(haveJelly ? Jelly : Tachyon, CardLocation.Hand, 2);
        var giga = Place(Giga, CardLocation.Hand, 3);
        Place(Ash, CardLocation.Hand, 4);
        Place(Ash, CardLocation.Hand, 5);
        bool direct = life == 7000 && (stop == 0 || stop == Ash);
        string label = " with " + first.Name + " at " + life + " LP, reversed " + reverse;
        if (stop != 0) label += " with " + NamedCard.Get(stop).Name;
        // Allow independent starters in either order. The reveal must match the
        // missing card, and the same Giga must return before Sonar can find it.
        for (int step = 0; step < 6; ++step)
        {
            var menu = Menu();
            menu.CanBattlePhase = true;
            var hand = Bot.Hand.ToArray();
            if (reverse) Array.Reverse(hand);
            var jelly = Bot.MonsterZone[0];
            bool ocean = Bot.SpellZone[5] != null;
            foreach (var card in hand)
            {
                if (card.IsCode(Tachyon, Sonar, Ocean, 43797906))
                    Offer(menu, card, menu.ActivableCards.Count, card.Id == 43797906 ? 43797906 * 16 : 0);
                if (jelly == null && (card.IsCode(Jelly, 43797906) || (card.Id == Giga && ocean)))
                {
                    card.ActionIndex[0] = menu.SummonableCards.Count;
                    menu.SummonableCards.Add(card);
                }
            }
            if (jelly != null && hand.Any(c => c.HasAttribute(CardAttribute.Water)))
                Offer(menu, jelly, menu.ActivableCards.Count, Jelly * 16);
            var choice = _ai.OnSelectIdleCmd(menu);
            if (choice.Action == MainPhaseAction.MainAction.Summon)
            {
                var normal = menu.SummonableCards[choice.Index];
                Check(normal.Id == Jelly, "reserve the Normal Summon for Jellyfish" + label);
                Move(normal, CardLocation.MonsterZone);
                _duel.LastSummonPlayer = 0;
                _duel.SummoningCards.Add(normal);
                _ai.OnSummoning();
                _duel.SummoningCards.Clear();
            }
            else
            {
                Check(choice.Action == MainPhaseAction.MainAction.Activate, "continue the Tachyon and Sonar line" + label);
                var source = menu.ActivableCards[choice.Index];
                if (source.IsCode(Tachyon, Sonar, Ocean)) Move(source, CardLocation.SpellZone, source.Id == Ocean ? 5 : 0);
                Chain(source, menu.ActivableDescs[choice.Index]);
                if (source.Id == Tachyon)
                {
                    var reveal = Bot.ExtraDeck.Where(c => c.IsCode(Ark, DarkArk)).ToArray();
                    if (reverse) Array.Reverse(reveal);
                    Check(Pick(HintMsg.Confirm, reveal).Id == (direct ? Ark : DarkArk),
                        (direct ? "reveal 101 to complete the direct line" : "retain C101 for Dragon") + label);
                    if (stop == Ash)
                    {
                        NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
                        Move(source, CardLocation.Grave);
                        Check(Bot.Hand.Contains(giga) && Bot.Hand.Contains(sonar) && !Bot.HasInDeck(Giga)
                            && !_ai.HaveSelectedCards(), "Ash prevents both the search and the return to Deck" + label);
                        return;
                    }
                    _duel.SolvingChainIndex = 1;
                    var ids = direct ? new[] { Jelly, Kraken, 43797906 } : new[] { Dragon };
                    var candidates = ids.SelectMany(id => Enumerable.Range(0, Bot.GetCardCountInDeck(id))
                        .Select(i => Card(id))).ToArray();
                    if (reverse) Array.Reverse(candidates);
                    var added = Pick(HintMsg.AddToHand, candidates);
                    Check(added.Id == (direct ? haveJelly ? 43797906 : Jelly : Dragon),
                        "add the matching monster from the offered Rank" + label);
                    if (!direct) return;
                    Place(added.Id, CardLocation.Hand, Bot.Hand.Count);
                    var returns = Bot.Hand.ToArray();
                    if (reverse) Array.Reverse(returns);
                    Check(Pick(HintMsg.ToDeck, returns) == giga && !_ai.HaveSelectedCards(),
                        "put the drawn Giga back for Sonar" + label);
                    Move(giga, CardLocation.Deck);
                    typeof(ClientField).GetMethod("TrackAddToDeck", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(Bot, new object[] { giga.RawId });
                    Bot.Deck.Add(new ClientCard(0, CardLocation.Deck, Bot.Deck.Count));
                }
                else if (source.Id == 43797906)
                {
                    Move(source, CardLocation.Grave);
                    _duel.SolvingChainIndex = 1;
                    // Warrior searches the first available Ocean without a selection prompt.
                    Place(Ocean, CardLocation.Hand, Bot.Hand.Count);
                }
                else if (source.Id == Sonar)
                {
                    Check(ocean && Bot.GetCardCountInDeck(Giga) == 1, "resolve Sonar with Ocean and Giga available" + label);
                    _duel.SolvingChainIndex = 1;
                    var offers = new[] { Jelly, Kraken, Giga, Dragon, Whale }.SelectMany(id =>
                        Enumerable.Range(0, Bot.GetCardCountInDeck(id)).Select(i => Card(id))).ToArray();
                    if (reverse) Array.Reverse(offers);
                    Check(Pick(HintMsg.AddToHand, offers).Id == Whale, "add Mega Fortress Whale" + label);
                    Place(Whale, CardLocation.Hand, Bot.Hand.Count);
                    Check(_ai.OnSelectYesNo(Sonar * 16) && Pick(HintMsg.SpSummon, Card(Giga)).Id == Giga,
                        "take the Giga returned by Tachyon" + label);
                    var normal = Place(Giga, CardLocation.MonsterZone, 1);
                    normal.IsSpecialSummoned = true;
                    SpecialSummoned(normal);
                }
                else if (source.Id == Jelly)
                {
                    Check(Bot.HasInHand(Whale) && ocean && Bot.HasInMonstersZone(Giga),
                        "save Jellyfish for the searched Mega" + label);
                    var payments = Enumerable.Range(0, Bot.GetCardCountInDeck(Ocean)).Select(i => Card(Ocean)).ToList();
                    payments.Insert(0, Bot.SpellZone[5]);
                    Check(Pick(HintMsg.ToGrave, payments.ToArray()).Location == CardLocation.Deck,
                        "keep the active Ocean" + label);
                    Place(Ocean, CardLocation.Grave);
                    _duel.SolvingChainIndex = 1;
                    var mega = Bot.Hand.Single(c => c.Id == Whale);
                    Check(Pick(HintMsg.SpSummon, mega) == mega, "deploy the offered Mega" + label);
                    Move(mega, CardLocation.MonsterZone, 2);
                    mega.IsSpecialSummoned = true;
                    SpecialSummoned(mega);
                }
                End();
                if (source.IsCode(Tachyon, Sonar)) Move(source, CardLocation.Grave);
            }
            if (Bot.SpellZone[5] != null)
            {
                foreach (var card in Bot.Hand.Concat(Bot.GetFaceupMonsters()).Where(c => c.HasAttribute(CardAttribute.Water)))
                {
                    typeof(ClientCard).GetProperty("Level").SetValue(card, card.Data.Level - 1);
                    if (card.Location == CardLocation.MonsterZone)
                        typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Data.Attack + 200);
                }
            }
            if (Bot.MonsterZone[2] != null) break;
        }
        var grant = Menu();
        grant.CanBattlePhase = true;
        var whale = Bot.MonsterZone[2];
        Check(whale != null && Bot.GetFaceupMonsters().Sum(c => c.Attack) == life && Bot.GetCardCountInDeck(Giga) == 0,
            "reach 7000 without another draw" + label);
        Offer(grant, whale, 1, Whale * 16);
        Check(_ai.OnSelectIdleCmd(grant).Action == MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
            "grant direct attacks for the 7000 finish" + label);
    }

    private void InterruptedTachyon()
    {
        var ocean = Place(Ocean, CardLocation.Hand);
        var penguin = Place(Penguin, CardLocation.Hand, 1);
        var tachyon = Place(Tachyon, CardLocation.Hand, 2);
        var giga = Place(Giga, CardLocation.Hand, 3);
        var imperm = Place(Imperm, CardLocation.Hand, 4);
        var menu = Menu();
        menu.SummonableCards.Add(penguin);
        menu.SpecialSummonableCards.Add(penguin);
        Offer(menu, ocean, 0);
        Offer(menu, tachyon, 1);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
            "establish Ocean before choosing between Tachyon and Penguin");
        Move(ocean, CardLocation.SpellZone, 5);
        Chain(ocean);
        End();
        typeof(ClientCard).GetProperty("Level").SetValue(penguin, 1);
        typeof(ClientCard).GetProperty("Level").SetValue(giga, 4);
        giga.ActionIndex[0] = 1;
        menu = Menu();
        menu.SummonableCards.Add(penguin);
        menu.SummonableCards.Add(giga);
        menu.SpecialSummonableCards.Add(penguin);
        Offer(menu, tachyon, 0);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
            "use Seventh Tachyon before committing Penguin");
        Move(tachyon, CardLocation.SpellZone);
        Chain(tachyon);
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.Where(c => c.IsCode(Ark, DarkArk)).ToArray()).Id == DarkArk,
            "reveal C101 for Dragon before Ash");
        NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
        Move(tachyon, CardLocation.Grave);
        menu = Menu();
        menu.SummonableCards.Add(penguin);
        menu.SummonableCards.Add(giga);
        menu.SpecialSummonableCards.Add(penguin);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 0
            && Bot.Hand.SequenceEqual(new[] { penguin, giga, imperm }) && !_ai.HaveSelectedCards(),
            "Ash skips Tachyon's add and top-deck, leaving Penguin and its discard available");
        Move(penguin, CardLocation.MonsterZone, 2);
        penguin.Position = (int)CardPosition.FaceUpDefence;
        _duel.SummoningCards.Add(penguin);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        menu = Menu();
        menu.SummonableCards.Add(giga);
        Offer(menu, penguin, 0, Penguin * 16 + 1);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
            "recover through Penguin instead of Normal Summoning Giga");
        Chain(penguin, Penguin * 16 + 1);
        Check(Pick(HintMsg.Discard, giga, imperm) == giga, "pay Giga only for Penguin after Tachyon fails");
        Move(giga, CardLocation.Grave);
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.Single(c => c.Id == Brionac)).Id == Brionac,
            "reveal Brionac after the discard");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Dragon), Card(Dragon), Card(Dragon)).Id == Dragon,
            "obtain Dragon through the resolving Penguin");
        var dragon = Place(Dragon, CardLocation.Hand);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        Check(_ai.OnSelectYesNo(Penguin * 16 + 2), "turn Penguin face down after the successful search");
        penguin.Position = (int)CardPosition.FaceDownDefence;
        End();
        menu = Menu();
        menu.SummonableCards.Add(dragon);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && Bot.Graveyard.Contains(giga)
            && Bot.Hand.Contains(imperm), "Normal Summon reduced Dragon with Impermanence retained");
    }

    private void SearchLock(bool negated)
    {
        Place(Ocean, CardLocation.SpellZone, 5);
        var dragon = Place(Dragon, CardLocation.Hand);
        var sonar = Place(Sonar, CardLocation.Hand);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        Chain(Card(Droll, CardLocation.Grave, 1));
        End(negated);
        var menu = Menu();
        Offer(menu, sonar, 7);
        dragon.ActionIndex[0] = 2;
        menu.SummonableCards.Add(dragon);
        var action = _ai.OnSelectIdleCmd(menu);
        if (negated)
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 7,
                "negated Droll keeps the Sonar line above a direct Normal Summon");
        else
            Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 2,
                "resolved Droll favors the direct Normal Summon over Sonar");
    }

    private void ResourceLimits()
    {
        var penguin = Place(Penguin, CardLocation.MonsterZone);
        Place(Ash, CardLocation.Hand);
        for (int i = 0; i < 3; ++i) Place(Dragon, CardLocation.Grave);
        Check(!_ai.OnSelectEffectYn(penguin, Penguin * 16 + 1) && !_ai.HaveSelectedCards(),
            "decline a Penguin discard after all three Dragon targets are exhausted");
    }

    private void ChooseSupport(bool backrow, bool valley = false)
    {
        // Isolate the planner's first-turn recovery bonus in a synthetic loaded position.
        if (valley) OpposingField(Valley.Active);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var dragon = Place(Dragon, CardLocation.Hand);
        Place(Ash, CardLocation.Hand);
        Place(Ash, CardLocation.Hand);
        Place(backrow ? Imperm : Ash, CardLocation.Hand);
        var menu = Menu();
        Offer(menu, jelly, 9, Jelly * 16);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 9,
            "use the offered Jellyfish ignition effect");
        Chain(jelly, Jelly * 16);
        var cost = Card(Ocean);
        Check(Pick(HintMsg.ToGrave, cost) == cost, "choose the offered deck Ocean");
        Place(Ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, dragon) == dragon, "summon the real hand Dragon");
        Move(dragon, CardLocation.MonsterZone, 1);
        End();
        menu = Menu();
        Offer(menu, dragon, 1);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1, "obtain support after the paid summon");
        Chain(dragon);
        _duel.SolvingChainIndex = 1;
        var ocean = Card(Ocean);
        var attack = Card(Stealth);
        bool delay = backrow && !valley;
        Check(Pick(HintMsg.AddToHand, attack, Card(Reef), ocean, Card(SeaII)) == (delay ? attack : ocean),
            delay ? "delay recovery through Attack with Impermanence available" : "seek immediate Ocean without live recovery and cover");
        End();
    }

    private void JellyfishOpening()
    {
        ClientCard dragon = Place(Dragon, CardLocation.Hand);
        ClientCard jelly = Place(Jelly, CardLocation.Hand);
        ClientCard ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var main = _duel.MainPhase;
        jelly.ActionIndex[0] = 3;
        main.SummonableCards.Add(dragon);
        main.SummonableCards.Add(jelly);
        MainPhaseAction action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3, "Jellyfish leads over reduced Dragon");
        Bot.Hand.Remove(jelly);
        Bot.MonsterZone[0] = jelly;
        jelly.Location = CardLocation.MonsterZone;
        Check(_ai.OnSelectEffectYn(jelly, Jelly * 16), "accept Jellyfish hand summon");
        Chain(jelly, Jelly * 16);
        ClientCard cost = Card(Ocean);
        Check(Pick(HintMsg.ToGrave, ocean, cost) == cost, "send a deck Ocean and preserve the active field");
        Chain(Card(MaxxC, CardLocation.Grave, 1));
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Whale, CardLocation.Hand), dragon) == dragon, "resolving link outranks newest link");
        End();
    }

    private enum LastUmi
    {
        NormalAvailable, DrollResolved, NoSeaII, FullBackrow, SearchSpent,
        SearchSeaII, HeldSeaIIUnderDroll, ImpermAfterCost
    }

    private void ReplaceLastUmi(int field, LastUmi scenario)
    {
        _duel.Turn = 9;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var umi = Place(field, CardLocation.SpellZone, field == Ocean ? 5 : 0);
        while (Bot.HasInDeck(Ocean)) Place(Ocean, CardLocation.Grave);
        if (scenario == LastUmi.NoSeaII)
            while (Bot.HasInDeck(SeaII)) Place(SeaII, CardLocation.Grave);
        if (scenario == LastUmi.FullBackrow)
            for (int i = 0; i < 5; ++i)
                Place(i < 3 ? Imperm : 24224830, CardLocation.SpellZone, i).Position = (int)CardPosition.FaceDownDefence;
        if (scenario == LastUmi.SearchSpent)
        {
            var previous = Place(Dragon, CardLocation.MonsterZone, 1);
            Chain(previous);
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
            Move(previous, CardLocation.Grave);
        }
        bool held = scenario == LastUmi.HeldSeaIIUnderDroll;
        var replacement = held ? Place(SeaII, CardLocation.Hand) : null;
        if (held || scenario == LastUmi.DrollResolved)
        {
            Chain(Card(Droll, CardLocation.Grave, 1));
            End();
        }
        var dragon = Place(Dragon, CardLocation.Hand);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        if (field == Ocean)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
            typeof(ClientCard).GetProperty("Level").SetValue(jelly, 3);
            typeof(ClientCard).GetProperty("Attack").SetValue(jelly, jelly.Data.Attack + 200);
        }
        var menu = Menu();
        if (scenario == LastUmi.NormalAvailable)
        {
            dragon.ActionIndex[0] = 3;
            menu.SummonableCards.Add(dragon);
        }
        else
        {
            _duel.LastSummonPlayer = 0;
            _duel.SummoningCards.Add(jelly);
            _ai.OnSummoning();
            _duel.SummoningCards.Clear();
        }
        Offer(menu, jelly, 5, Jelly * 16);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " with " + umi.Name + " and " + scenario;
        if (scenario == LastUmi.NormalAvailable)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3 && !_ai.HaveSelectedCards(),
                "keep the field for a reduced Normal Summon" + label);
            return;
        }
        if (!held && scenario != LastUmi.SearchSeaII && scenario != LastUmi.ImpermAfterCost)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToEndPhase && !_ai.HaveSelectedCards(),
                "hold the sole Umi without a live replacement" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 5,
            "use Jellyfish after the Normal Summon" + label);
        Chain(jelly, Jelly * 16);
        Check(Pick(HintMsg.ToGrave, umi) == umi, "send the offered face-up Umi as cost" + label);
        Move(umi, CardLocation.Grave);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 5);
        typeof(ClientCard).GetProperty("Level").SetValue(jelly, 4);
        typeof(ClientCard).GetProperty("Attack").SetValue(jelly, jelly.Data.Attack);
        if (scenario == LastUmi.ImpermAfterCost)
        {
            var imperm = Card(Imperm, CardLocation.SpellZone, 1);
            _duel.Fields[1].SpellZone[0] = imperm;
            Chain(imperm);
            _duel.CurrentChainInfo[1].Targets.Add(jelly);
            _duel.ChainTargets.Add(jelly);
            _duel.SolvingChainIndex = 2;
            _duel.NegatedChainIndexList.Add(1);
            typeof(ClientCard).GetProperty("Disabled").SetValue(jelly, 1);
            _ai.OnChainSolved(2);
            End();
            _duel.ChainTargets.Clear();
            Check(Bot.Graveyard.Contains(umi) && Bot.Hand.Contains(dragon) && !Bot.HasInHand(SeaII)
                && !_ai.HaveSelectedCards(), "Imperm leaves the paid Umi in the graveyard and Dragon in hand");
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, dragon) == dragon, "deploy the hand Dragon" + label);
        Move(dragon, CardLocation.MonsterZone, 1);
        _duel.SummoningCards.Add(dragon);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        End();
        if (!held)
        {
            menu = Menu();
            Offer(menu, dragon, 7);
            action = _ai.OnSelectIdleCmd(menu);
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 7,
                "activate the new Dragon's search" + label);
            Chain(dragon);
            _duel.SolvingChainIndex = 1;
            var sea = Card(SeaII);
            Check(Pick(HintMsg.AddToHand, Card(Stealth), Card(Reef), sea) == sea,
                "replace Umi immediately instead of taking delayed protection" + label);
            replacement = Place(SeaII, CardLocation.Hand);
            End();
        }
        menu = Menu();
        Offer(menu, replacement, 9);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 9
            && Bot.Graveyard.Contains(umi) && !_ai.HaveSelectedCards(), "activate the replacement Sea Stealth II" + label);
    }

    private void NoJellyfishLine(int lockCard)
    {
        Place(Ocean, CardLocation.SpellZone, 5);
        var dragon = Place(Dragon, CardLocation.Hand);
        var jelly = Place(Jelly, CardLocation.Hand);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        typeof(ClientCard).GetProperty("Level").SetValue(jelly, 3);
        if (lockCard == Shifter)
        {
            Chain(Card(Shifter, CardLocation.Grave, 1));
            End();
        }
        else if (lockCard == FossilDyna)
            _duel.Fields[1].MonsterZone[0] = Card(FossilDyna, CardLocation.MonsterZone, 1);
        else
            _duel.Fields[1].SpellZone[0] = Card(SkillDrain, CardLocation.SpellZone, 1);
        var menu = Menu();
        jelly.ActionIndex[0] = 4;
        dragon.ActionIndex[0] = 7;
        menu.SummonableCards.Add(jelly);
        menu.SummonableCards.Add(dragon);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 7 && !_ai.HaveSelectedCards(),
            "prefer reduced Dragon over blocked Jellyfish line under " + NamedCard.Get(lockCard).Name);
    }

    private void BreakDyna()
    {
        _duel.Turn = 3;
        Bot.LifePoints = 500;
        _duel.Fields[1].LifePoints = 8000;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var dyna = Card(FossilDyna, CardLocation.MonsterZone, 1);
        _duel.Fields[1].MonsterZone[0] = dyna;
        var penguin = Place(Penguin, CardLocation.Hand);
        var kraken = Place(Kraken, CardLocation.Hand);
        var ash = Place(Ash, CardLocation.Hand);
        penguin.ActionIndex[0] = 0;
        kraken.ActionIndex[0] = 1;
        ash.ActionIndex[0] = 2;
        var menu = Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(penguin);
        menu.SummonableCards.Add(kraken);
        menu.SummonableCards.Add(ash);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 1 && !_ai.HaveSelectedCards(),
            "Normal Summon Kraken over Penguin when Fossil Dyna blocks Special Summons at 500 LP");
        Move(kraken, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(kraken, kraken.Data.Attack + 200);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var attack = _ai.Executor.OnSelectAttackTarget(kraken, new[] { dyna });
        Check(kraken.Attack > dyna.Attack && attack != null && attack.Action == BattlePhaseAction.BattleAction.Attack,
            "attack the offered Fossil Dyna with the Ocean-boosted Kraken");
    }

    private void ReefRemoval()
    {
        _duel.Player = 1;
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var reef = Place(Reef, CardLocation.SpellZone);
        reef.Position = (int)CardPosition.FaceDownDefence;
        Chain(Card(Cyclone, CardLocation.SpellZone, 1));
        _duel.CurrentChainInfo[0].Targets.Add(ocean);
        _duel.ChainTargets.Add(ocean);
        Check(_ai.OnSelectEffectYn(reef, 0), "spend the targeted Ocean on Reef before Cosmic Cyclone can banish it");
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, ocean) == ocean, "use the offered targeted field as payment");
        Move(ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 2;
        var dragon = Card(Dragon);
        var jelly = Card(Jelly);
        var group = _ai.OnSelectCard(new[] { Card(Giga), jelly, dragon }, 1, 2, HintMsg.SpSummon, false);
        Check(group.SequenceEqual(new[] { dragon, jelly }), "Reef takes the two missing names after removal");
    }

    private enum Valley { Active, Disabled, Set }

    private void OpposingField(Valley state)
    {
        var field = state == Valley.Set
            ? new ClientCard(0, CardLocation.SpellZone, 5, (int)CardPosition.FaceDownDefence) { Controller = 1 }
            : Card(47355498, CardLocation.SpellZone, 1);
        field.Sequence = 5;
        if (state == Valley.Disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(field, 1);
        _duel.Fields[1].SpellZone[5] = field;
    }

    private void ReefRecovery(Valley state, int field, int hand = 0, bool both = false)
    {
        _duel.Turn = 4;
        _duel.Player = 1;
        _duel.Phase = DuelPhase.Draw;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        OpposingField(state);
        var umi = Place(field, CardLocation.SpellZone, field == Ocean ? 5 : 2);
        var ocean = both ? Place(Ocean, CardLocation.SpellZone, 5) : null;
        var held = hand == 0 ? null : Place(hand, CardLocation.Hand);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var reef = Place(Reef, CardLocation.SpellZone, 1);
        trap.Position = reef.Position = (int)CardPosition.FaceDownDefence;
        string label = " with opposing field " + state + ", Umi " + umi.Name + ", hand " + hand + ", both " + both;
        Check(_ai.OnSelectChain(new[] { reef, trap }, new[] { 0, 0 }, new[] { false, false }) == 1,
            "activate Stealth before Reef" + label);
        trap.Position = (int)CardPosition.FaceUpAttack;
        Chain(trap);
        int choice = _ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false });
        if (state == Valley.Active && !both && hand != Ocean)
        {
            Check(choice == -1 && !_ai.HaveSelectedCards(), "keep the last Umi under Necrovalley" + label);
            return;
        }
        Check(choice == 0, "chain Reef with a surviving or restorable Umi" + label);
        reef.Position = (int)CardPosition.FaceUpAttack;
        Chain(reef);
        var offers = both ? new[] { ocean, umi } : new[] { umi };
        Check(Pick(HintMsg.ToGrave, offers) == umi, "pay the offered Umi and preserve any active Ocean" + label);
        Move(umi, CardLocation.Grave);
        _duel.SolvingChainIndex = 2;
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        if (!both)
        {
            var live = state == Valley.Active ? held : umi;
            Check(_ai.OnSelectYesNo(Stealth * 16) && Pick(HintMsg.ToField, live) == live,
                "restore only from an available zone" + label);
        }
        End();
    }

    private void StealthRecovery(Valley state, int grave, bool full = false, bool handOcean = false)
    {
        _duel.Turn = 5;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        OpposingField(state);
        var trap = Place(Stealth, CardLocation.SpellZone);
        trap.Position = (int)CardPosition.FaceDownDefence;
        if (full)
            for (int i = 1; i < 5; ++i)
                Place(i < 4 ? Imperm : 24224830, CardLocation.SpellZone, i).Position = (int)CardPosition.FaceDownDefence;
        Place(grave, CardLocation.Grave);
        if (handOcean) Place(Ocean, CardLocation.Hand);
        bool live = handOcean || (state != Valley.Active && (grave == Ocean || !full));
        Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }) == (live ? 0 : -1)
            && !_ai.HaveSelectedCards(), "check Stealth recovery with opposing field " + state
            + ", grave " + grave + ", full backrow " + full + ", hand Ocean " + handOcean);
    }

    private void SeaIIBlocker(int id, int life, bool expected, bool covered = false,
        bool valley = false, bool graveKraken = false, bool effectPrompt = false)
    {
        _duel.Turn = 4;
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        if (valley) OpposingField(Valley.Active);
        Opponent(89631139, 0);
        var sea = Place(SeaII, CardLocation.SpellZone);
        if (covered) Place(43797906, CardLocation.MonsterZone, 1).Position = (int)CardPosition.FaceUpDefence;
        var hand = id == 0 ? null : Place(id, CardLocation.Hand);
        var kraken = graveKraken ? Place(Kraken, CardLocation.Grave) : null;
        bool accept = effectPrompt ? _ai.OnSelectEffectYn(sea, SeaII * 16)
            : _ai.OnSelectChain(new[] { sea }, new[] { SeaII * 16 }, new[] { false }, 8) == 0;
        string label = " at " + life + " LP vs 3000 ATK, hand " + id + ", covered " + covered
            + ", grave Kraken " + graveKraken + ", Valley " + valley;
        Check(accept == expected && !_ai.HaveSelectedCards(), "evaluate the Sea Stealth II blocker" + label);
        if (!expected) return;
        Chain(sea, SeaII * 16);
        _duel.SolvingChainIndex = 1;
        // The script checks Necrovalley when selecting at resolution, after the trigger offer.
        var offered = graveKraken && !valley ? new[] { hand, kraken } : new[] { hand };
        var blocker = Pick(HintMsg.SpSummon, offered);
        Check(blocker == (graveKraken && !valley ? kraken : hand), "choose the live blocker" + label);
        if (blocker.Location == CardLocation.Grave) Bot.Graveyard.Remove(blocker);
        Move(blocker, CardLocation.MonsterZone);
        blocker.Position = (int)CardPosition.FaceUpDefence;
        End();
        Check(Bot.MonsterZone[0] == blocker && !Bot.Hand.Contains(blocker) && !_ai.HaveSelectedCards(),
            "finish the revival without a queued second summon" + label);
    }

    private enum GigaRevival { Normal, Clear, Stealth, NoHandEffect, Belle, NoGiga, Door, BlueEyes, Avian, NextTurn }

    private enum KrakenSearch { None, Ocean, Stealth, Ash, NoActivation, Typhoon }

    private MainPhase KrakenMenu(ClientCard dragon, ClientCard kraken, bool handEffect)
    {
        var menu = Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(kraken);
        menu.ReposableCards.Add(dragon);
        if (handEffect) Offer(menu, kraken, 4, Kraken * 16);
        return menu;
    }

    private void HoldKraken(int life, bool hold, GigaRevival test = GigaRevival.Normal, bool reverse = false,
        KrakenSearch search = KrakenSearch.None)
    {
        _duel.Turn = 3;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = 4400;
        enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var blocker = test == GigaRevival.Clear ? null
            : Opponent(test == GigaRevival.BlueEyes ? 89631139 : test == GigaRevival.Avian ? 21844576 : 69247929, 0);
        if (test == GigaRevival.BlueEyes) blocker.IsSpecialSummoned = true;
        if (test == GigaRevival.Door) enemy.SpellZone[0] = Card(30606547, CardLocation.SpellZone, 1);
        var dragon = Place(Dragon, CardLocation.MonsterZone, 2);
        var sea = Place(SeaII, CardLocation.SpellZone);
        var giga = test == GigaRevival.NoGiga ? null : Place(Giga, CardLocation.Grave);
        Place(Sonar, CardLocation.Grave);
        if (test == GigaRevival.Stealth)
            Place(Stealth, CardLocation.SpellZone, 1);
        else
        {
            Bot.Banished.Add(Place(Stealth, CardLocation.Removed));
            if (search == KrakenSearch.None)
                Place(Stealth, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        }
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        var kraken = Place(Kraken, CardLocation.Hand, 3);
        kraken.ActionIndex[0] = 3;
        string label = " with Sea Stealth II at " + life + " LP, " + test + ", reversed " + reverse + ", search " + search;
        bool handEffect = blocker != null && test != GigaRevival.NoHandEffect;
        if (search != KrakenSearch.None)
        {
            var start = KrakenMenu(dragon, kraken, handEffect);
            Offer(start, dragon, 5);
            var use = _ai.OnSelectIdleCmd(start);
            Check(use.Action == MainPhaseAction.MainAction.Activate && use.Index == 5,
                "take Dragon's search before committing Kraken" + label);
            Chain(dragon);
            if (search == KrakenSearch.Ash)
                NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
            else
            {
                _duel.SolvingChainIndex = 1;
                var offers = new[] { Ocean, SeaII, Reef, Stealth }.SelectMany(id =>
                    Enumerable.Range(0, Bot.GetCardCountInDeck(id)).Select(i => Card(id))).ToArray();
                if (reverse) Array.Reverse(offers);
                var added = Pick(HintMsg.AddToHand, offers);
                int expected = search == KrakenSearch.Stealth ? Stealth : Ocean;
                Check(offers.Contains(added) && added.Id == expected && !_ai.HaveSelectedCards(),
                    "search " + NamedCard.Get(expected).Name + " for Kraken's attack window" + label);
                var support = Place(added.Id, CardLocation.Hand, 4);
                End();
                if (search == KrakenSearch.Stealth) return;
                if (search != KrakenSearch.NoActivation)
                {
                    var deploy = KrakenMenu(dragon, kraken, handEffect);
                    Offer(deploy, support, 2);
                    use = _ai.OnSelectIdleCmd(deploy);
                    Check(use.Action == MainPhaseAction.MainAction.Activate && use.Index == 2,
                        "activate the searched Ocean before the Normal Summon" + label);
                    Move(support, CardLocation.SpellZone, 5);
                    Chain(support);
                    if (search == KrakenSearch.Typhoon)
                    {
                        ThreatenBackrow(5318639, support, 0);
                        _duel.SolvingChainIndex = 2;
                        Move(support, CardLocation.Grave);
                        _ai.OnChainSolved(2);
                    }
                    else
                        typeof(ClientCard).GetProperty("Attack").SetValue(dragon, 2200);
                    End();
                    if (search == KrakenSearch.Typhoon)
                    {
                        var typhoon = enemy.SpellZone[0];
                        enemy.SpellZone[0] = null;
                        typhoon.Location = CardLocation.Grave;
                        enemy.Graveyard.Add(typhoon);
                        _ai.OnMove(typhoon, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
                        _duel.ChainTargets.Clear();
                    }
                }
            }
        }
        if (test == GigaRevival.NextTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        var menu = KrakenMenu(dragon, kraken, handEffect);
        var action = _ai.OnSelectIdleCmd(menu);
        if (!hold)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3 && !_ai.HaveSelectedCards(),
                "take the offered Normal Summon of Kraken" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "hold Kraken in hand for the temporary Giga" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        Check(_ai.OnSelectEffectYn(sea, SeaII * 16), "accept the Battle Start revival" + label);
        Chain(sea, SeaII * 16);
        if (test == GigaRevival.Belle)
        {
            NegateFirstLink(Card(73642296, CardLocation.Grave, 1));
            Check(!KrakenChain(kraken) && Bot.Graveyard.Contains(giga) && !_ai.HaveSelectedCards(),
                "hold Dragon when Ghost Belle stops the revival" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, reverse ? new[] { giga, kraken } : new[] { kraken, giga }) == giga,
            "revive Giga from the graveyard instead of Kraken from hand" + label);
        Bot.Graveyard.Remove(giga);
        Move(giga, CardLocation.MonsterZone);
        giga.IsSpecialSummoned = true;
        giga.Position = (int)CardPosition.FaceUpDefence;
        SpecialSummoned(giga);
        End();
        Check(KrakenChain(kraken), "use Kraken after Giga has appeared" + label);
        Chain(kraken, Kraken * 16);
        Check(Pick(HintMsg.ReturnToHand, reverse ? new[] { dragon, giga } : new[] { giga, dragon }) == giga,
            "return the temporary Giga instead of Dragon" + label);
        _duel.CurrentChainInfo[0].Targets.Add(giga);
        Check(Pick(HintMsg.Destroy, blocker) == blocker && !_ai.HaveSelectedCards(), "target " + blocker.Name + label);
        _duel.CurrentChainInfo[0].Targets.Add(blocker);
        _duel.SolvingChainIndex = 1;
        Move(kraken, CardLocation.MonsterZone, 1);
        kraken.IsSpecialSummoned = true;
        SpecialSummoned(kraken);
        if (search == KrakenSearch.Ocean) typeof(ClientCard).GetProperty("Attack").SetValue(kraken, 1600);
        Move(giga, CardLocation.Hand);
        Bot.Hand.Add(giga);
        SendOpponentToGrave(blocker);
        End();
        FinishAttacks(dragon, kraken, label, search == KrakenSearch.Typhoon ? life - 3400 : 0);
    }

    private void KrakenRevival()
    {
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStart;
        var sea = Place(SeaII, CardLocation.SpellZone);
        var trap = Place(Stealth, CardLocation.SpellZone, 1);
        var kraken = Place(Kraken, CardLocation.Grave);
        var attacker = Card(89631139, CardLocation.MonsterZone, 1);
        _duel.Fields[1].MonsterZone[0] = attacker;
        Check(_ai.OnSelectEffectYn(sea, SeaII * 16), "accept battle-start revival with Kraken in the graveyard");
        Chain(sea, SeaII * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, kraken) == kraken, "accept the offered Kraken");
        Bot.Graveyard.Remove(kraken);
        Move(kraken, CardLocation.MonsterZone);
        kraken.Position = (int)CardPosition.FaceUpDefence;
        End();
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "keep the lone revived Kraken until the attack");
        _duel.Fields[1].BattlingMonster = attacker;
        Bot.BattlingMonster = kraken;
        Bot.UnderAttack = true;
        Check(_ai.OnSelectEffectYn(kraken, Kraken * 16 + 1), "return the revived Kraken to negate an attack");
    }

    private void ReplayAndLethal()
    {
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.BattleStart;
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 1);
        Place(Ocean, CardLocation.SpellZone, 5);
        var enemy = _duel.Fields[1];
        var wall = Card(89631139, CardLocation.MonsterZone, 1);
        enemy.MonsterZone[0] = wall;
        Bot.BattlingMonster = dragon;
        Check(!_ai.OnSelectBattleReplay(), "decline a losing replay against the new defender");
        Place(Stealth, CardLocation.SpellZone);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        Check(_ai.OnSelectBattleReplay(), "replay when Stealth destroys the defender using printed Level");
        enemy.MonsterZone[0] = null;
        enemy.LifePoints = dragon.Attack;
        dragon.CanDirectAttack = jelly.CanDirectAttack = true;
        dragon.ActionIndex[1] = 5;
        jelly.ActionIndex[1] = 2;
        var battle = _ai.Executor.OnBattle(new[] { jelly, dragon }, new ClientCard[0]);
        Check(battle != null && battle.Action == BattlePhaseAction.BattleAction.Attack && battle.Index == 5,
            "take an offered lethal attack before the weaker attacker");
        Bot.MonsterZone[0] = null;
        Check(!_ai.OnSelectBattleReplay(), "cancel a stale replay after removal of the attacker");
    }

    private void LegalColumns()
    {
        _duel.Fields[1].SpellZone[3] = new ClientCard(0, CardLocation.SpellZone, 3, (int)CardPosition.FaceDownDefence)
        {
            Controller = 1
        };
        Check(_ai.Executor.OnSelectPlace(Sonar, 0, CardLocation.SpellZone, 2 | 16) == 16,
            "use an offered column away from an unknown set backrow");
        Check(_ai.Executor.OnSelectPlace(Sonar, 0, CardLocation.SpellZone, 2) == 2,
            "honor the only remaining column");
    }

    private void EscapeDrain(int obstacle)
    {
        var enemy = _duel.Fields[1];
        enemy.SpellZone[0] = Card(SkillDrain, CardLocation.SpellZone, 1);
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        var giga = Place(Giga, CardLocation.MonsterZone, 1);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 2);
        typeof(ClientCard).GetProperty("Disabled").SetValue(dragon, 1);
        typeof(ClientCard).GetProperty("Disabled").SetValue(jelly, 1);
        var trap = Place(Stealth, CardLocation.SpellZone);
        if (obstacle == Stealth) trap.Position = (int)CardPosition.FaceDownDefence;
        if (obstacle != Ocean) Place(Ocean, CardLocation.SpellZone, 5);
        if (obstacle == IronWall) enemy.SpellZone[1] = Card(IronWall, CardLocation.SpellZone, 1);
        if (obstacle == Lancea)
        {
            Chain(Card(Lancea, CardLocation.Grave, 1), Lancea * 16 + 1);
            End();
        }
        if (obstacle == Giga)
        {
            Chain(trap, Stealth * 16 + 1);
            Move(giga, CardLocation.Removed);
            Bot.Banished.Add(giga);
            End();
        }
        var menu = Menu();
        Offer(menu, dragon, 5);
        var action = _ai.OnSelectIdleCmd(menu);
        if (obstacle != 0)
        {
            string reason = obstacle == Ocean ? "no Umi" : obstacle == Stealth ? "Attack is set" :
                obstacle == Giga ? "Attack has already banished a monster" : NamedCard.Get(obstacle).Name;
            Check(action.Action == MainPhaseAction.MainAction.ToEndPhase && !_ai.HaveSelectedCards(),
                "decline a disabled Dragon search with " + reason);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 5,
            "attempt the disabled Dragon search with an available Stealth escape");
        Chain(dragon);
        int index = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false });
        Check(index == 0, "chain the offered Stealth banish to Dragon");
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, giga, jelly, dragon) == dragon, "banish the exact disabled searcher as cost");
        Move(dragon, CardLocation.Removed);
        Bot.Banished.Add(dragon);
        _duel.SolvingChainIndex = 2;
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        var reef = Card(Reef);
        Check(Pick(HintMsg.AddToHand, Card(Ocean), reef) == reef,
            "the first link still selects a legal support card after Dragon leaves the field");
        End();
    }

    private void PreserveNormalUnderMaxx()
    {
        Place(Ocean, CardLocation.SpellZone, 5);
        var dragon = Place(Dragon, CardLocation.Hand);
        var jelly = Place(Jelly, CardLocation.Hand);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        typeof(ClientCard).GetProperty("Level").SetValue(jelly, 3);
        Chain(Card(MaxxC, CardLocation.Grave, 1));
        End();
        var menu = Menu();
        dragon.ActionIndex[0] = 2;
        menu.SummonableCards.Add(jelly);
        menu.SummonableCards.Add(dragon);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 2,
            "establish the lock by Normal Summon without feeding a resolved Maxx C");
    }

    private void Interruption()
    {
        ClientCard dragon = Place(Dragon, CardLocation.Hand);
        ClientCard jelly = Place(Jelly, CardLocation.MonsterZone);
        Place(Ocean, CardLocation.SpellZone, 5);
        Place(Ocean, CardLocation.Grave);
        Place(Ocean, CardLocation.Grave);
        Check(!_ai.OnSelectEffectYn(jelly, Jelly * 16), "do not pay the last Umi for Jellyfish");
        typeof(ClientCard).GetProperty("Disabled").SetValue(jelly, 1);
        Place(SeaII, CardLocation.SpellZone);
        Check(!_ai.OnSelectEffectYn(jelly, Jelly * 16) && !_ai.HaveSelectedCards(), "disabled Jellyfish leaves no queued cost");
        _duel.MainPhase.SummonableCards.Add(dragon);
        Check(_ai.OnSelectIdleCmd(_duel.MainPhase).Action == MainPhaseAction.MainAction.Summon, "available normal summon recovers after interruption");
        Chain(Card(Dragon, CardLocation.MonsterZone));
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Reef), Card(SeaII), Card(Stealth)).Id == Stealth, "prioritize protection");
    }

    private void Searches()
    {
        Place(Ocean, CardLocation.SpellZone, 5);
        ClientCard penguin = Place(Penguin, CardLocation.Hand);
        ClientCard cost = Place(Giga, CardLocation.Hand);
        _duel.MainPhase.SpecialSummonableCards.Add(penguin);
        Check(_ai.OnSelectIdleCmd(_duel.MainPhase).Action == MainPhaseAction.MainAction.SpSummon, "Penguin finds missing Dragon under Ocean");
        Bot.Hand.Remove(penguin);
        Bot.MonsterZone[0] = penguin;
        penguin.Location = CardLocation.MonsterZone;
        Check(_ai.OnSelectEffectYn(penguin, Penguin * 16 + 1), "Penguin search accepted with a discard");
        Chain(penguin, Penguin * 16 + 1);
        Check(Pick(HintMsg.Discard, Card(Stealth, CardLocation.Hand), cost) == cost, "discard the Normal Monster before protection");
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.Single(c => c.Id == Brionac)).Id == Brionac, "reveal Brionac");
        Bot.Hand.Remove(cost);
        cost.Location = CardLocation.Grave;
        Bot.Graveyard.Add(cost);
        Chain(Card(Ash, CardLocation.Grave, 1));
        End(true);
        ClientCard tachyon = Place(Tachyon, CardLocation.Hand);
        ClientCard spare = Place(Kraken, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(tachyon, 0), "Tachyon remains available after Ash");
        Chain(tachyon);
        Check(Pick(HintMsg.Confirm, Card(Ark, CardLocation.Extra), Card(DarkArk, CardLocation.Extra)).Id == DarkArk, "rank five after failed Penguin");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Giga), Card(Dragon)).Id == Dragon, "choose Dragon over Normal Monster");
        ClientCard dragon = Place(Dragon, CardLocation.Hand);
        Check(Pick(HintMsg.ToDeck, dragon, spare) == spare, "retain freshly searched Dragon");
        End();
        Chain(Card(Sonar, CardLocation.SpellZone));
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Dragon), Card(Jelly)).Id == Jelly, "Sonar finds the missing partner");
        Check(_ai.OnSelectYesNo(Sonar * 16), "accept Sonar's offered free body");
        End();
        Chain(Card(Droll, CardLocation.Grave, 1));
        End();
        ClientCard sonar = Place(Sonar, CardLocation.Hand);
        Check(!_ai.OnSelectEffectYn(sonar, 0), "resolved Droll stops extra search");
        _duel.Turn++;
        _ai.OnNewTurn();
        Check(_ai.OnSelectEffectYn(sonar, 0), "search restriction resets next turn");
    }

    private void StealthReef()
    {
        _duel.Player = 1;
        ClientCard dragon = Place(Dragon, CardLocation.MonsterZone);
        ClientCard jelly = Place(Jelly, CardLocation.MonsterZone, 1);
        ClientCard ocean = Place(Ocean, CardLocation.SpellZone, 5);
        ClientCard trap = Place(Stealth, CardLocation.SpellZone);
        ClientCard reef = Place(Reef, CardLocation.SpellZone, 1);
        trap.Position = reef.Position = (int)CardPosition.FaceDownDefence;
        Check(!_ai.OnSelectEffectYn(reef, 0) && !_ai.HaveSelectedCards(), "do not lose the lone Umi to an unpaired Reef");
        Check(_ai.OnSelectEffectYn(trap, 0), "flip Sea Stealth Attack first");
        trap.Position = (int)CardPosition.FaceUpAttack;
        Chain(trap);
        Check(_ai.OnSelectEffectYn(reef, 0), "chain Reef to the trap activation");
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, ocean) == ocean, "Reef pays with the field spell");
        Bot.SpellZone[5] = null;
        ocean.Location = CardLocation.Grave;
        Bot.Graveyard.Add(ocean);
        _duel.SolvingChainIndex = 2;
        ClientCard whale = Card(Whale), kraken = Card(Kraken);
        var picks = _ai.OnSelectCard(new[] { Card(Giga), Card(Dragon), kraken, whale, whale }, 1, 2, HintMsg.SpSummon, false);
        Check(picks.SequenceEqual(new[] { whale, kraken }), "Reef extends established board with distinct names");
        Check(_ai.OnSelectCard(new[] { Card(Giga), kraken }, 0, 1, HintMsg.SpSummon, true).Single() == kraken,
            "finishable subgroup still takes second reinforcement");
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectYesNo(Stealth * 16) && Pick(HintMsg.ToField, Card(Ocean, CardLocation.Hand), ocean) == ocean,
            "restore Ocean from GY using original resolving link");
        End();
        ocean.Location = CardLocation.SpellZone;
        Bot.Graveyard.Remove(ocean);
        Bot.SpellZone[5] = ocean;
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "no blind banish");
        Chain(Card(Veiler, CardLocation.Grave, 1));
        _duel.CurrentChainInfo[0].Targets.Add(dragon);
        Check(_ai.OnSelectEffectYn(jelly, Jelly * 16 + 1), "Jellyfish responds to opposing disruption");
        Check(_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "Stealth can evade a target");
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, jelly, dragon) == dragon, "evade with threatened Dragon");
        Check(!_ai.OnSelectEffectYn(reef, 0), "banish effect cannot restore a paid field spell");
    }

    private void Battle()
    {
        var sea = Place(SeaII, CardLocation.SpellZone);
        var trap = Place(Stealth, CardLocation.SpellZone, 1);
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        var whale = Place(Whale, CardLocation.MonsterZone, 1);
        _duel.Phase = DuelPhase.BattleStart;
        Chain(sea, SeaII * 16);
        _duel.SolvingChainIndex = 1;
        _ai.OnMove(whale, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        End();
        _duel.Phase = DuelPhase.Battle;
        Check(_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "preserve a temporary revival before destruction");
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, dragon, whale) == whale, "banish the temporary monster");
        End();
        _duel.Turn++;
        _ai.OnNewTurn();
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "temporary revival state resets");
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        ClientCard enemy = Card(89631139, CardLocation.MonsterZone, 1);
        Check(_ai.Executor.OnSelectAttackTarget(dragon, new[] { enemy }) != null, "Stealth checks printed level against larger attacker");
        dragon.CanDirectAttack = true;
        Check(_ai.Executor.OnSelectAttackTarget(dragon, new[] { enemy }) != null && _ai.OnSelectBattleDirectAttack(),
            "Whale prioritizes an offered direct attack");
        Chain(Card(Whale, CardLocation.Grave), Whale * 16 + 2);
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectOption(new[] { 1190, 1152 }) == 1 && _ai.OnSelectOption(new[] { 1152, 1190 }) == 0,
            "Whale chooses the offered special summon index");
    }

    private void WhaleBarrier(int life, StealthState barrier = StealthState.Active)
    {
        KragenLockBoard(life, 69247929, 0, turn: 8);
        var enemy = _duel.Fields[1];
        var wolf = enemy.MonsterZone[0];
        var whale = Place(Whale, CardLocation.MonsterZone, 2);
        typeof(ClientCard).GetProperty("Attack").SetValue(whale, 2750);
        typeof(ClientCard).GetProperty("Level").SetValue(whale, 6);
        var stealth = Place(Stealth, CardLocation.SpellZone);
        if (barrier == StealthState.Set)
            enemy.SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        else if (barrier != StealthState.Removed)
        {
            enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
            if (barrier == StealthState.Disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(enemy.SpellZone[0], 1);
        }
        var menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, whale, 3, Whale * 16);
        string label = " against Warwolf at " + life + " LP, Spirit Barrier " + barrier;
        var action = _ai.OnSelectIdleCmd(menu);
        if (barrier != StealthState.Active)
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3,
                "allow Whale's direct attack grant" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "decline Whale's direct attack grant" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in Bot.GetFaceupMonsters().OrderBy(c => life == 3201 ? c.Attack : -c.Attack))
        {
            attacker.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && Pick(HintMsg.AttackTarget, wolf) == wolf,
            "attack the blocker to end damage prevention" + label);
        var lead = battle.AttackableCards[attack.Index];
        Bot.BattlingMonster = lead;
        enemy.BattlingMonster = wolf;
        _ai.OnAttack();
        _duel.Phase = DuelPhase.Damage;
        Chain(stealth, Stealth * 16 + 2);
        _duel.SolvingChainIndex = 1;
        SendOpponentToGrave(wolf);
        End();
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        battle.AttackableCards.Remove(lead);
        _duel.Phase = DuelPhase.Battle;
        foreach (var attacker in battle.AttackableCards)
        {
            attacker.ActionIndex[1] = battle.AttackableCards.IndexOf(attacker);
            attacker.CanDirectAttack = true;
        }
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack(), "attack directly once Warwolf is gone" + label);
    }

    private enum BarrierBoard { Warwolf, Skull, LateSkull, Door }

    private void WhaleAttackOrder(int life, StealthState state = StealthState.Active, bool reverse = false,
        BarrierBoard board = BarrierBoard.Warwolf, bool jellyFirst = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.Grave);
        Place(Ocean, CardLocation.SpellZone, 5);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 2);
        var whale = Place(Whale, CardLocation.MonsterZone, 1);
        whale.IsSpecialSummoned = true;
        var blocker = Opponent(board == BarrierBoard.Warwolf ? 69247929 : 32274490, 0);
        bool late = board == BarrierBoard.Warwolf || board == BarrierBoard.LateSkull;
        if (board == BarrierBoard.Door) enemy.SpellZone[1] = Card(30606547, CardLocation.SpellZone, 1);
        enemy.SpellZone[0] = late ? new ClientCard(0, CardLocation.SpellZone, 0, (int)CardPosition.FaceDownDefence)
            { Controller = 1 } : Card(53239672, CardLocation.SpellZone, 1);
        string label = " at " + life + " LP, " + board + ", Spirit Barrier " + state + ", reversed " + reverse;
        var menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, whale, 0, Whale * 16);
        if (late)
        {
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate,
                "use Whale before the face-down card is known" + label);
            Chain(whale, Whale * 16);
            if (state != StealthState.Set)
            {
                enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
                Chain(enemy.SpellZone[0]);
                _duel.SolvingChainIndex = 2;
                if (state == StealthState.Disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(enemy.SpellZone[0], 1);
                _ai.OnChainSolved(2);
            }
            End();
        }
        else
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "skip the direct attack grant into a visible Barrier" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in reverse ? new[] { whale, jelly } : new[] { jelly, whale })
        {
            typeof(ClientCard).GetProperty("Attack").SetValue(attacker, attacker.Data.Attack + 200);
            attacker.CanDirectAttack = late;
            attacker.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        var attack = _ai.OnSelectBattleCmd(battle);
        var lead = jellyFirst ? jelly : whale;
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == lead,
            "lead with " + lead.Name + label);
        if (state != StealthState.Active)
        {
            Check(_ai.OnSelectBattleDirectAttack(), "retain the direct attack when damage is available" + label);
            return;
        }
        Check((!late || !_ai.OnSelectBattleDirectAttack()) && Pick(HintMsg.AttackTarget, blocker) == blocker
            && lead.Attack > blocker.Attack, "clear the blocker without direct damage" + label);
        if (board == BarrierBoard.Door) return;
        SendOpponentToGrave(blocker);
        lead.Attacked = true;
        battle.AttackableCards.Remove(lead);
        var last = battle.AttackableCards.Single();
        last.ActionIndex[1] = 0;
        last.CanDirectAttack = true;
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack() && last.Attack == (jellyFirst ? 2750 : 1600),
            "take the remaining direct hit once Spirit Barrier stops applying" + label);
    }

    private void WhaleBarrierRecovery()
    {
        _duel.Player = 1;
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        _duel.Fields[1].SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
        var wolf = Opponent(69247929, 0);
        var whale = Place(Whale, CardLocation.MonsterZone);
        Check(_ai.OnSelectChain(new[] { whale }, new[] { Whale * 16 + 1 }, new[] { false }, 8) == 0,
            "still use Whale's destruction on the opponent's turn under Spirit Barrier");
        Chain(whale, Whale * 16 + 1);
        Check(Pick(HintMsg.Destroy, wolf) == wolf, "target the opposing monster under Spirit Barrier");
        NegateFirstLink(Card(49010598, CardLocation.SpellZone, 1)); // Divine Wrath
        Move(whale, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(whale, Whale * 16 + 2), "recover after Whale is destroyed under Spirit Barrier");
        Chain(whale, Whale * 16 + 2);
        _duel.SolvingChainIndex = 1;
        var raiho = Card(81275309);
        Check(Pick(HintMsg.SpSummon, raiho) == raiho && _ai.OnSelectOption(new[] { 1190, 1152 }) == 1,
            "summon the offered Raiho from the Deck");
    }

    private void BattleEscape()
    {
        _duel.Player = 1;
        // The native client retains BattleStart through the attack announcement.
        _duel.Phase = DuelPhase.BattleStart;
        Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var enemy = _duel.Fields[1];
        enemy.MonsterZone[0] = enemy.BattlingMonster = Card(69247929, CardLocation.MonsterZone, 1);
        Bot.BattlingMonster = jelly;
        Bot.UnderAttack = true;
        Bot.LifePoints = enemy.BattlingMonster.Attack;
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "do not offer lethal direct-attack replay");
        var dragon = Place(Dragon, CardLocation.MonsterZone, 1);
        var other = Place(Giga, CardLocation.MonsterZone, 2);
        Bot.BattlingMonster = dragon;
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "leave printed Level 5 Dragon to destroy attacker");
        Bot.BattlingMonster = jelly;
        Check(_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "protect an attacked Jellyfish with Dragon behind it");
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, other, dragon, jelly) == jelly, "banish attacked defender before spare bodies");
    }

    private void BattleStartRevival()
    {
        var sea = Place(SeaII, CardLocation.SpellZone);
        var trap = Place(Stealth, CardLocation.SpellZone, 1);
        var normal = Place(Giga, CardLocation.MonsterZone);
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStart;
        _duel.Fields[1].MonsterZone[0] = Card(69247929, CardLocation.MonsterZone, 1);
        Chain(sea, SeaII * 16);
        _duel.SolvingChainIndex = 1;
        _ai.OnMove(normal, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        End();
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "keep the only blocker during opponent BattleStart");
        var dragon = Place(Dragon, CardLocation.MonsterZone, 1);
        Check(_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "save Sea Stealth II revival at BattleStart with Dragon present");
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, dragon, normal) == normal, "choose the temporary Giga");
        _ai.OnMove(normal, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Removed);
        End();
        Check(!_ai.OnSelectEffectYn(trap, Stealth * 16 + 1), "spent revival state clears on movement");
    }

    private void SetReef()
    {
        Place(SeaII, CardLocation.SpellZone);
        Place(Stealth, CardLocation.SpellZone, 1);
        Place(10045474, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        Place(24224830, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        var main = _duel.MainPhase;
        main.CanEndPhase = true;
        main.SpellSetableCards.Add(Place(Reef, CardLocation.Hand));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SetSpell,
            "set Dark Reef in fifth zone alongside Sea Stealth II");
    }

    private void NumberAfterRemoval()
    {
        var enemy = Card(89631139, CardLocation.MonsterZone, 1);
        enemy.IsSpecialSummoned = true;
        _duel.Fields[1].MonsterZone[0] = enemy;
        var keeper = Place(Dragon, CardLocation.MonsterZone);
        var spare1 = Place(Dragon, CardLocation.MonsterZone, 1);
        var normal = Place(Giga, CardLocation.MonsterZone, 2);
        var main = _duel.MainPhase;
        main.CanEndPhase = true;
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.Single(c => c.Id == DarkArk));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.ToEndPhase && !_ai.HaveSelectedCards(),
            "decline Rank 5 when all three bodies include the last useful Dragon");
        var spare2 = Place(Dragon, CardLocation.MonsterZone, 3);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon, "Rank 5 with three surplus bodies");
        var materials = _ai.OnSelectCard(new[] { keeper, spare1, normal, spare2 }, 3, 3, HintMsg.XyzMaterial, false);
        Check(materials.Count == 3 && !materials.Contains(keeper), "retain a Dragon when choosing materials");
    }

    private void RankFourOffer(int expected, bool reverse, string label, ClientCard first = null, ClientCard second = null,
        bool battle = false, bool offerKragen = true)
    {
        var menu = Menu();
        menu.CanBattlePhase = battle;
        var offers = Bot.ExtraDeck.Where(c => c.IsCode(Ark, Kragen, Spawn)).ToList();
        if (!offerKragen) offers.RemoveAll(c => c.Id == Kragen);
        if (reverse) offers.Reverse();
        foreach (var card in offers)
        {
            card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        var action = _ai.OnSelectIdleCmd(menu);
        if (expected == 0)
        {
            bool attack = battle && Bot.HasAttackingMonster();
            Check(action.Action == (attack ? MainPhaseAction.MainAction.ToBattlePhase : MainPhaseAction.MainAction.ToEndPhase)
                && !_ai.HaveSelectedCards(), label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && offers[action.Index].Id == expected, label);
        var materials = Bot.GetFaceupMonsters().Where(c => c.Level == 4).ToList();
        if (reverse) materials.Reverse();
        var pair = _ai.OnSelectCard(materials, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(first) && pair.Contains(second), "use the intended WATER pair, " + label);
        _ai.CleanSelectMaterials(); // GameBehavior clears the material queue at summon start.
        Check(!_ai.HaveSelectedCards(), "no extra queued selection, " + label);
    }

    private void KragenOpening(bool reverse, bool special, bool drain = false)
    {
        _duel.Turn = 2;
        var first = Place(Jelly, CardLocation.MonsterZone);
        var second = Place(Jelly, CardLocation.MonsterZone, 1);
        second.IsSpecialSummoned = true;
        Place(Ocean, CardLocation.Grave);
        Opponent(special ? 89631139 : 69247929, 0).IsSpecialSummoned = special;
        if (drain)
        {
            _duel.Fields[1].SpellZone[0] = Card(SkillDrain, CardLocation.SpellZone, 1);
            RankFourOffer(0, reverse, "keep both Jellyfish when Skill Drain would negate Kragen");
            return;
        }
        RankFourOffer(special ? Ark : Kragen, reverse,
            (special ? "keep ARK for a Special Summoned Blue-Eyes" : "summon Stealth Kragen against a Normal Summoned Warwolf")
            + ", reversed " + reverse, first, second);
    }

    private void KragenOrArk(int life, int expected, bool reverse = false, bool offerKragen = true, bool swords = false,
        int blocker = 89631139, bool shrunk = false, int restriction = 0, bool disabled = false, bool door = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        // Ancient Rules summons Blue-Eyes or Aitsu. Skull Servant is Normal Summoned.
        var victim = Opponent(blocker, 0);
        victim.IsSpecialSummoned = blocker != 32274490;
        if (shrunk)
        {
            Chain(Card(55713623, CardLocation.SpellZone, 1));
            _duel.CurrentChainInfo[0].Targets.Add(victim);
            typeof(ClientCard).GetProperty("Attack").SetValue(victim, victim.Data.Attack / 2);
            End();
        }
        if (swords) enemy.SpellZone[0] = Card(72302403, CardLocation.SpellZone, 1);
        if (restriction != 0)
        {
            enemy.SpellZone[0] = Card(restriction, CardLocation.SpellZone, 1);
            if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(enemy.SpellZone[0], 1);
        }
        if (door) enemy.SpellZone[1] = Card(30606547, CardLocation.SpellZone, 1);
        var first = Place(Jelly, CardLocation.MonsterZone);
        var second = Place(Jelly, CardLocation.MonsterZone, 1);
        second.IsSpecialSummoned = true;
        if (restriction == 34646691 && !disabled)
            first.Position = second.Position = victim.Position = (int)CardPosition.FaceUpDefence;
        Place(Ocean, CardLocation.Grave);
        string label = (expected == 0 ? "keep both Jellyfish for lethal combat" : expected == Kragen ? "choose Kragen" : "keep ARK")
            + " against " + victim.Name + " at " + life + " LP, reversed " + reverse
            + ", Kragen offered " + offerKragen + ", Swords " + swords + (shrunk ? ", Shrink" : "");
        if (restriction != 0) label += ", " + enemy.SpellZone[0].Name + (disabled ? " disabled" : "");
        if (door) label += ", The Dark Door";
        RankFourOffer(expected, reverse, label, first, second, battle: true, offerKragen: offerKragen);
        if (expected != 0) return;
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(first);
        battle.AttackableCards.Add(second);
        second.ActionIndex[1] = 1;
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && Pick(HintMsg.AttackTarget, victim) == victim,
            "attack the lone blocker with one Jellyfish, " + label);
        var attacker = battle.AttackableCards[attack.Index];
        if (restriction != 53239672 || disabled) enemy.LifePoints -= attacker.Attack - victim.Attack;
        if (door)
        {
            Check(enemy.LifePoints <= 0, "finish with the one permitted attacker, " + label);
            return;
        }
        SendOpponentToGrave(victim);
        attacker.Attacked = true;
        battle.AttackableCards.Remove(attacker);
        var last = battle.AttackableCards.Single();
        last.ActionIndex[1] = 0;
        last.CanDirectAttack = true;
        Check(last.Attack >= enemy.LifePoints && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack(), "finish with the other Jellyfish, " + label);
    }

    private void KragenLock(bool ocean)
    {
        Place(ocean ? Ocean : SeaII, CardLocation.SpellZone, ocean ? 5 : 0);
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        Opponent(69247929, 0);
        if (ocean)
        {
            var giga = Place(Giga, CardLocation.MonsterZone, 1);
            var warrior = Place(43797906, CardLocation.MonsterZone, 2);
            foreach (var body in new[] { dragon, giga, warrior })
                typeof(ClientCard).GetProperty("Level").SetValue(body, body.Data.Level - 1);
            RankFourOffer(0, false, "refuse to spend the only Dragon alongside Giga after Ocean lowers both to Level 4");
            return;
        }
        Place(Jelly, CardLocation.MonsterZone, 1);
        var spare = Place(43797906, CardLocation.MonsterZone, 2);
        var kraken = Place(Kraken, CardLocation.MonsterZone, 3);
        RankFourOffer(0, false, "do not turn every monster WATER through a live lock even with two spare bodies");
        Move(dragon, CardLocation.Grave);
        RankFourOffer(Kragen, true, "preserve a live Jellyfish under Sea Stealth II after losing the lock", spare, kraken);
    }

    private void JellyfishKragen(int life, int choice, bool reverse = false, int stop = 0, bool offer = true,
        bool blueEyes = false, LancerBoard board = LancerBoard.Clear)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var victim = Opponent(blueEyes ? 89631139 : 69247929, 2);
        victim.IsSpecialSummoned = blueEyes;
        if (stop != 0) enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        if (board == LancerBoard.NoFortress) Bot.ExtraDeck.Remove(Bot.ExtraDeck.SingleOrDefault(c => c.Id == Fortress));
        if (!blueEyes) Place(SeaII, CardLocation.SpellZone);
        var first = Place(Jelly, CardLocation.MonsterZone, 2);
        var second = Place(Jelly, CardLocation.Hand);
        Place(Jelly, CardLocation.Hand, 1);
        Place(Ash, CardLocation.Hand, 2);
        Place(Ash, CardLocation.Hand, 3);
        if (blueEyes) Place(Ash, CardLocation.Hand, 4);
        Chain(first, Jelly * 16);
        Place(Ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        Move(second, CardLocation.MonsterZone, 1);
        second.IsSpecialSummoned = true;
        End();
        string label = " against " + victim.Name + " at " + life + " LP, stop " + stop + ", offered " + offer
            + ", " + board + ", reversed " + reverse;
        int rank = choice == Fortress ? Kragen : choice;
        RankFourOffer(rank, reverse, (rank == 0 ? "retain live Jellyfish" : "choose " + NamedCard.Get(rank).Name)
            + label, first, second, battle: true, offerKragen: offer);
        if (rank != Kragen) return;
        var source = KragenAgainstNormal(first, second, victim, board, label, reverse);
        if (enemy.LifePoints <= 0) return;
        FortressAfterKragen(source, choice == Fortress, board, life, label);
    }

    private void KragenLockBoard(int life, int blocker, int field, int turn = 2)
    {
        _duel.Turn = turn;
        _duel.Player = 0;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        Place(Sonar, CardLocation.Grave);
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        var giga = Place(Giga, CardLocation.MonsterZone, 1);
        giga.IsSpecialSummoned = true;
        var victim = Opponent(blocker, 0);
        if (field != 0)
        {
            enemy.SpellZone[5] = Card(field, CardLocation.SpellZone, 1);
            enemy.SpellZone[5].Sequence = 5;
            // Warwolf is currently EARTH and Beast-Warrior. Only the latter survives Kragen.
            if (victim.IsCode(69247929) && (field == GaiaPower || field == Sogen))
                typeof(ClientCard).GetProperty("Attack").SetValue(victim, field == GaiaPower ? 2500 : 2200);
        }
        // Gagagigo already has Ocean's boost. Warwolf gains it only after Kragen enters play.
        foreach (var body in new[] { dragon, giga, victim }.Where(c => c.HasAttribute(CardAttribute.Water)))
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, body.Data.Level - 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + (field == Umiiruka ? 700 : 200));
        }
    }

    private bool KrakenChain(ClientCard kraken, int timing = 0)
    {
        return _ai.OnSelectChain(new[] { kraken }, new[] { Kraken * 16 }, new[] { false }, timing) == 0;
    }

    private enum KrakenRoute { Clear, Spirit, Door, NoWhale, NoOcean, LastOcean, Reset, NegateJelly, NegateWhale, Target }

    private void KeepGiga(int life, bool hold, KrakenRoute route = KrakenRoute.Clear)
    {
        var menu = SharkMenu(life);
        Bot.LifePoints = life;
        var enemy = _duel.Fields[1];
        var wolf = Opponent(69247929, 0);
        if (route == KrakenRoute.Spirit || route == KrakenRoute.Door)
            enemy.SpellZone[0] = Card(route == KrakenRoute.Spirit ? 53239672 : 30606547, CardLocation.SpellZone, 1);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(jelly);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        var kraken = Place(Kraken, CardLocation.Hand);
        Place(Ash, CardLocation.Hand, 1);
        Place(Ash, CardLocation.Hand, 2);
        var sonar = Place(Sonar, CardLocation.SpellZone);
        Chain(sonar);
        _duel.SolvingChainIndex = 1;
        var mega = Place(route == KrakenRoute.NoWhale ? Dragon : Whale, CardLocation.Hand, 3);
        var giga = Place(Giga, CardLocation.MonsterZone, 1);
        giga.IsSpecialSummoned = true;
        SpecialSummoned(giga);
        End();
        Move(sonar, CardLocation.Grave);
        foreach (var card in new[] { jelly, giga, mega, kraken })
        {
            typeof(ClientCard).GetProperty("Level").SetValue(card, card.Data.Level - 1);
            if (card.Location == CardLocation.MonsterZone)
                typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Data.Attack + 200);
        }
        if (route == KrakenRoute.NoOcean)
            while (Bot.HasInDeck(Ocean)) Place(Ocean, CardLocation.Grave);
        if (route == KrakenRoute.LastOcean) Place(Ocean, CardLocation.Grave);
        string label = " after Sonar at " + life + " LP, " + route;
        // The core offers only Kraken on this post-resolution chain prompt.
        Check(KrakenChain(kraken, 8421504) == !hold && !_ai.HaveSelectedCards(),
            (hold ? "keep Giga for Mega's direct attacks" : "allow Doom Kraken's removal") + label);
        if (!hold)
        {
            Chain(kraken, Kraken * 16);
            Check(Pick(HintMsg.ReturnToHand, jelly, giga) == giga && Pick(HintMsg.Destroy, wolf) == wolf,
                "return the offered Giga to destroy Warwolf" + label);
            return;
        }
        if (route == KrakenRoute.Target)
        {
            ThreatenBackrow(94192409, giga, 0);
            Check(KrakenChain(kraken), "respond when Giga becomes a target" + label);
            return;
        }
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, kraken, 1, Kraken * 16);
        Offer(menu, jelly, 2, Jelly * 16);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2, "deploy Mega with Jellyfish" + label);
        Chain(jelly, Jelly * 16);
        var payment = Enumerable.Range(0, Bot.GetCardCountInDeck(Ocean)).Select(i => Card(Ocean)).ToList();
        payment.Insert(0, Bot.SpellZone[5]);
        Check(Pick(HintMsg.ToGrave, payment.ToArray()).Location == CardLocation.Deck,
            "pay a spare Deck Ocean" + label);
        Place(Ocean, CardLocation.Grave);
        Check(!KrakenChain(kraken), "keep the original attackers while Jellyfish is pending" + label);
        if (route == KrakenRoute.NegateJelly)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            Check(KrakenChain(kraken) && Bot.Graveyard.Any(c => c.Id == Ocean),
                "release Kraken after Jellyfish is stopped with the cost spent" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, kraken, mega) == mega, "summon Mega instead of Kraken" + label);
        Move(mega, CardLocation.MonsterZone, 2);
        mega.IsSpecialSummoned = true;
        typeof(ClientCard).GetProperty("Attack").SetValue(mega, 2750);
        SpecialSummoned(mega);
        End();
        Check(!KrakenChain(kraken), "keep all three attackers before the grant" + label);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, mega, 1, Whale * 16);
        Offer(menu, kraken, 2, Kraken * 16);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1, "grant direct attacks" + label);
        Chain(mega, Whale * 16);
        Check(!KrakenChain(kraken), "hold through the pending grant" + label);
        if (route == KrakenRoute.NegateWhale)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            typeof(ClientCard).GetProperty("Disabled").SetValue(mega, 1);
            Check(KrakenChain(kraken) && !_ai.HaveSelectedCards(), "release Kraken after Mega is negated" + label);
            return;
        }
        End();
        Check(!KrakenChain(kraken), "keep Giga after the direct grant resolves" + label);
        if (route == KrakenRoute.Reset)
        {
            Move(mega, CardLocation.Grave);
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            menu = Menu();
            menu.CanBattlePhase = true;
            Check(KrakenChain(kraken), "clear the grant when Whale is gone on the next turn" + label);
            return;
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var body in new[] { jelly, giga, mega })
        {
            body.ActionIndex[1] = battle.AttackableCards.Count;
            body.CanDirectAttack = true;
            battle.AttackableCards.Add(body);
        }
        foreach (var body in new[] { mega, giga, jelly })
        {
            if (!giga.Attacked) Check(!KrakenChain(kraken), "preserve Giga through battle" + label);
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == body
                && _ai.OnSelectBattleDirectAttack(), "attack directly with " + body.Name + label);
            enemy.LifePoints -= body.Attack;
            body.Attacked = true;
            battle.AttackableCards.Remove(body);
            _duel.Phase = DuelPhase.BattleStep;
        }
        Check(enemy.LifePoints <= 0 && enemy.MonsterZone[0] == wolf && Bot.Hand.Contains(kraken),
            "take all 7000 without spending Kraken" + label);
    }

    private void KrakenAfterGrant(int life, int response, int expected, bool reverse = false, bool unused = false,
        bool omitted = false, bool defense = false)
    {
        SharkMenu(life);
        Bot.LifePoints = life;
        var enemy = _duel.Fields[1];
        var wolf = Opponent(69247929, 0);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var giga = Place(Giga, CardLocation.MonsterZone, 1);
        var kraken = Place(Kraken, CardLocation.Hand);
        var mega = Place(Whale, CardLocation.Hand, 1);
        if (!unused)
        {
            Chain(jelly, Jelly * 16);
            Place(Ocean, CardLocation.Grave);
            _duel.SolvingChainIndex = 1;
        }
        Move(mega, CardLocation.MonsterZone, 2);
        mega.IsSpecialSummoned = true;
        SpecialSummoned(mega);
        if (!unused) End();
        foreach (var card in Bot.GetFaceupMonsters())
        {
            typeof(ClientCard).GetProperty("Level").SetValue(card, card.Data.Level - 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Data.Attack + 200);
        }
        if (defense) giga.Position = (int)CardPosition.FaceUpDefence;
        string label = " after " + NamedCard.Get(response).Name + " on Mega at " + life + " LP, reversed " + reverse
            + (unused ? ", unused Jellyfish" : omitted ? ", Jellyfish absent from offer" : defense ? ", Giga in defense" : "");
        // Start at the pending grant. Kraken's own target prompt is on the third link.
        Chain(mega, Whale * 16);
        if (response == 53239672)
        {
            enemy.SpellZone[0] = Card(response, CardLocation.SpellZone, 1);
            Chain(enemy.SpellZone[0]);
        }
        else
            ThreatenBackrow(response, mega, 0);
        Check(KrakenChain(kraken), "chain Doom Kraken to the interruption" + label);
        Chain(kraken, Kraken * 16);
        var offers = omitted ? new[] { giga, mega } : new[] { giga, jelly, mega };
        if (reverse) Array.Reverse(offers);
        var payment = Pick(HintMsg.ReturnToHand, offers);
        Check(offers.Contains(payment) && payment.Id == expected, "return " + NamedCard.Get(expected).Name + label);
        _duel.CurrentChainInfo[2].Targets.Add(payment);
        Check(Pick(HintMsg.Destroy, wolf) == wolf && !_ai.HaveSelectedCards(), "target Warwolf for removal" + label);
        _duel.CurrentChainInfo[2].Targets.Add(wolf);
        if (expected != Jelly) return;
        _duel.SolvingChainIndex = 3;
        Move(kraken, CardLocation.MonsterZone, 3);
        kraken.IsSpecialSummoned = true;
        typeof(ClientCard).GetProperty("Attack").SetValue(kraken, 1600);
        SpecialSummoned(kraken);
        Move(jelly, CardLocation.Hand);
        Bot.Hand.Add(jelly);
        SendOpponentToGrave(wolf);
        _ai.OnChainSolved(3);
        _duel.SolvingChainIndex = 2;
        if (response == Imperm)
        {
            typeof(ClientCard).GetProperty("Disabled").SetValue(mega, 1);
            _duel.NegatedChainIndexList.Add(1);
        }
        _ai.OnChainSolved(2);
        End();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in new[] { kraken, mega, giga })
        {
            attacker.CanDirectAttack = true;
            battle.AttackableCards.Add(attacker);
        }
        while (battle.AttackableCards.Count != 0)
        {
            foreach (var body in battle.AttackableCards) body.ActionIndex[1] = battle.AttackableCards.IndexOf(body);
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && _ai.OnSelectBattleDirectAttack(),
                "take the available direct attack after Warwolf leaves" + label);
            var attacker = battle.AttackableCards[attack.Index];
            enemy.LifePoints -= attacker.Attack;
            attacker.Attacked = true;
            battle.AttackableCards.Remove(attacker);
            _duel.Phase = DuelPhase.BattleStep;
        }
        Check(life - enemy.LifePoints == 7000 && enemy.LifePoints <= 0 && Bot.Hand.Contains(jelly),
            "keep 7000 direct damage with the spent Jellyfish back in hand" + label);
    }

    private enum KrakenWindow { Main, Swords, Gravity, Door, Opponent, NoDragon, Hidden, Bounce }

    private void KrakenLockFinish(int life, bool returnDragon, KrakenWindow window = KrakenWindow.Main, bool reverse = false)
    {
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var kraken = Place(Kraken, CardLocation.Hand);
        if (window == KrakenWindow.Hidden)
            enemy.MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        if (window == KrakenWindow.Swords || window == KrakenWindow.Gravity || window == KrakenWindow.Door)
            enemy.SpellZone[0] = Card(window == KrakenWindow.Swords ? 72302403 : window == KrakenWindow.Gravity
                ? 85742772 : 30606547, CardLocation.SpellZone, 1);
        var victim = enemy.MonsterZone[0];
        string label = " with Doom Kraken at " + life + " LP, " + window + ", reversed " + reverse;
        if (window == KrakenWindow.Opponent)
        {
            _duel.Player = 1;
            _duel.Turn++;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            Check(_ai.OnSelectChain(new[] { kraken }, new[] { Kraken * 16 }, new[] { false }) == 0,
                "accept the defensive hand effect" + label);
        }
        else
        {
            var menu = Menu();
            menu.CanBattlePhase = true;
            Offer(menu, kraken, 2, Kraken * 16);
            var action = _ai.OnSelectIdleCmd(menu);
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2,
                "accept the hand effect before battle" + label);
        }
        Chain(kraken, Kraken * 16);
        var offers = window == KrakenWindow.NoDragon ? new[] { giga } : reverse ? new[] { dragon, giga } : new[] { giga, dragon };
        var chosen = Pick(HintMsg.ReturnToHand, offers);
        Check(chosen == (returnDragon ? dragon : giga), "return " + (returnDragon ? dragon.Name : giga.Name) + label);
        _duel.CurrentChainInfo[0].Targets.Add(chosen);
        Check(Pick(HintMsg.Destroy, victim) == victim && !_ai.HaveSelectedCards(), "target the opposing monster" + label);
        _duel.CurrentChainInfo[0].Targets.Add(victim);
        if (!returnDragon && life != 3800) return;
        if (window == KrakenWindow.Bounce)
        {
            Chain(Card(94192409, CardLocation.SpellZone, 1));
            _duel.CurrentChainInfo[1].Targets.Add(chosen);
            _duel.SolvingChainIndex = 2;
            Move(chosen, CardLocation.Hand);
            Bot.Hand.Add(chosen);
            _ai.OnChainSolved(2);
        }
        _duel.SolvingChainIndex = 1;
        Move(kraken, CardLocation.MonsterZone, 2);
        typeof(ClientCard).GetProperty("Attack").SetValue(kraken, 1600);
        if (window == KrakenWindow.Bounce)
        {
            End();
            Check(enemy.MonsterZone[0] == victim && !_ai.HaveSelectedCards(),
                "lost return target leaves the blocker and no stale choice" + label);
            return;
        }
        Move(chosen, CardLocation.Hand);
        Bot.Hand.Add(chosen);
        SendOpponentToGrave(victim);
        End();
        FinishAttacks(kraken, returnDragon ? giga : dragon, label);
    }

    private void KragenLockFinish(int life, bool trade, bool reverse = false, int blocker = 69247929, bool interrupted = false,
        int field = 0)
    {
        KragenLockBoard(life, blocker, field);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        string label = " against " + enemy.MonsterZone[0].Name + " at " + life + " LP, reversed " + reverse;
        if (field != 0) label += " under " + enemy.SpellZone[5].Name;
        if (interrupted)
        {
            var menu = Menu();
            menu.CanBattlePhase = true;
            menu.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Spawn));
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "decline a Spawn without a Kragen offer" + label);
            enemy.MonsterZone[1] = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
            RankFourOffer(0, reverse, "keep the lock while a set monster would still block Kragen" + label, battle: true);
            enemy.MonsterZone[1] = null;
            enemy.SpellZone[0] = Card(72302403, CardLocation.SpellZone, 1);
            RankFourOffer(0, reverse, "keep the lock under Swords of Revealing Light" + label, battle: true);
            enemy.SpellZone[0] = null;
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
            RankFourOffer(0, reverse, "keep the lock after Threatening Roar resolves" + label, battle: true);
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            label += " after Roar expires";
        }
        RankFourOffer(trade ? Kragen : 0, reverse,
            (trade ? "trade Kairyu-Shin and Giga for a lethal Kragen" : "preserve the Kairyu-Shin lock") + label,
            dragon, giga, battle: true);
    }

    private enum StealthState { Active, Set, Disabled, Removed }

    private void KragenRestricted(int restriction, int life, bool trade, bool interrupted = false, bool stealth = false,
        bool disabled = false, bool summoned = false, bool nextTurn = false, bool returned = false, bool otherCopy = false)
    {
        KragenLockBoard(life, 69247929, 0, turn: stealth ? 3 : 2);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var trap = Place(Stealth, CardLocation.SpellZone);
        if (!stealth) trap.Position = (int)CardPosition.FaceDownDefence;
        var stop = Card(restriction, CardLocation.SpellZone, 1);
        string label = " under " + stop.Name + " at " + life + " LP, active Stealth " + stealth;
        if (summoned)
        {
            // Sonar summons Giga, then the Normal Summon puts Kairyu-Shin on the field.
            enemy.SpellZone[0] = stop;
            _duel.LastSummonPlayer = 0;
            var newGiga = otherCopy ? Place(Giga, CardLocation.MonsterZone, 2) : giga;
            _duel.SummoningCards.Add(newGiga);
            _ai.OnSpSummoning();
            _ai.OnSpSummoned();
            _duel.SummoningCards.Clear();
            _duel.SummoningCards.Add(dragon);
            _ai.OnSummoning();
            _duel.SummoningCards.Clear();
            label += " after both summons";
            if (otherCopy)
            {
                Move(newGiga, CardLocation.Grave);
                label += ", original Giga still on field";
            }
            if (returned)
            {
                Move(giga, CardLocation.Removed);
                Move(giga, CardLocation.MonsterZone, 1);
                label += ", Giga returned without a new summon";
            }
            if (nextTurn)
            {
                _duel.Turn += 2;
                _ai.OnNewTurn();
                _ai.OnNewPhase();
                label += " on the next turn";
            }
        }
        if (disabled)
        {
            typeof(ClientCard).GetProperty("Disabled").SetValue(stop, 1);
            label += ", restriction disabled";
        }
        else if (restriction == 34646691) // Stumbling turned both new monsters to Defense Position.
            dragon.Position = giga.Position = (int)CardPosition.FaceUpDefence;
        if (interrupted)
        {
            enemy.SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
            RankFourOffer(0, false, "do not infer an attack restriction from a set card" + label, battle: true);
            enemy.SpellZone[0] = stop;
            typeof(ClientCard).GetProperty("Disabled").SetValue(stop, 1);
            RankFourOffer(0, true, "ignore a disabled restriction" + label, battle: true);
            typeof(ClientCard).GetProperty("Disabled").SetValue(stop, 0);
            enemy.SpellZone[1] = Card(72302403, CardLocation.SpellZone, 1);
            RankFourOffer(0, true, "do not count the Kragen attack through Swords" + label, battle: true);
            enemy.SpellZone[1] = null;
        }
        enemy.SpellZone[0] = stop;
        RankFourOffer(trade ? Kragen : 0, interrupted,
            (trade ? "take Kragen when normal combat falls short" : "preserve Dragon and Giga") + label,
            dragon, giga, battle: true);
        if (restriction != 53239672 || trade || stealth || life > giga.Attack) return;
        var wolf = enemy.MonsterZone[0];
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in life == 2201 ? new[] { dragon, giga } : new[] { giga, dragon })
        {
            attacker.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == dragon
            && Pick(HintMsg.AttackTarget, wolf) == wolf, "lead with Dragon through Spirit Barrier" + label);
        Bot.BattlingMonster = dragon;
        enemy.BattlingMonster = wolf;
        _ai.OnAttack();
        // Warwolf was still on the field during damage calculation, so Spirit Barrier prevented the first hit.
        SendOpponentToGrave(wolf);
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        dragon.Attacked = true;
        battle.AttackableCards.Remove(dragon);
        _duel.Phase = DuelPhase.BattleStep;
        giga.ActionIndex[1] = 0;
        giga.CanDirectAttack = true;
        Check(enemy.LifePoints <= giga.Attack && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
            "attack directly with Giga after clearing the last monster" + label);
    }

    private MainPhase ReefMenu()
    {
        var menu = Menu();
        menu.CanBattlePhase = true;
        if (_duel.Turn == 4)
        {
            var raiho = Bot.Hand.FirstOrDefault(c => c.IsCode(81275309));
            if (raiho != null) menu.SummonableCards.Add(raiho);
            foreach (var body in Bot.MonsterZone.Take(2).Where(c => c.IsDefense()))
            {
                body.ActionIndex[2] = menu.ReposableCards.Count;
                menu.ReposableCards.Add(body);
            }
        }
        return menu;
    }

    private ClientCard DragonSupport(int expected, bool reverse, string label)
    {
        var dragon = Bot.MonsterZone[0];
        var menu = ReefMenu();
        Offer(menu, dragon, 3);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3,
            "search support on turn " + _duel.Turn + label);
        Chain(dragon);
        _duel.SolvingChainIndex = 1;
        var choices = new[] { Ocean, SeaII, Reef, Stealth }.SelectMany(id =>
            Enumerable.Range(0, Bot.GetCardCountInDeck(id)).Select(i => Card(id))).ToArray();
        if (reverse) Array.Reverse(choices);
        var added = Pick(HintMsg.AddToHand, choices);
        Check(choices.Contains(added) && added.Id == expected && !_ai.HaveSelectedCards(),
            "choose " + NamedCard.Get(expected).Name + " on turn " + _duel.Turn + label);
        var support = Place(added.Id, CardLocation.Hand, Bot.Hand.Count);
        End();
        return support;
    }

    private void DelayedReef(int life, int stop, int expected, int obstacle = 0, bool defense = false,
        bool ash = false, bool raiho = false)
    {
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var ocean = Bot.SpellZone[5];
        bool stumble = stop == 34646691;
        enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        if (defense) enemy.MonsterZone[0].Position = (int)CardPosition.FaceUpDefence;
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        var draw = Place(raiho ? 81275309 : ash ? Imperm : 24224830, CardLocation.Hand, 3);
        if (raiho) typeof(ClientCard).GetProperty("Level").SetValue(draw, draw.Data.Level - 1);
        string label = " under " + enemy.SpellZone[0].Name + " at " + life + " LP, draw " + draw.Name
            + (defense ? " against Defense Position" : "") + (ash ? " with Ash on Reef" : "");
        if (obstacle != 0)
        {
            label += " with " + NamedCard.Get(obstacle).Name;
            if (obstacle == Whale || obstacle == SeaII)
            {
                while (Bot.HasInDeck(obstacle)) Place(obstacle, CardLocation.Grave);
                label += " depleted";
            }
            else if (obstacle == Penguin)
            {
                for (int zone = 2; zone <= 3; ++zone)
                    Place(Penguin, CardLocation.MonsterZone, zone).Position = (int)CardPosition.FaceDownDefence;
                label += " occupying two zones";
            }
            else
                enemy.SpellZone[1] = Card(obstacle, CardLocation.SpellZone, 1);
        }
        // Sonar summoned Giga and Dragon was Normal Summoned under Ocean.
        _duel.LastSummonPlayer = 0;
        SpecialSummoned(giga);
        _duel.SummoningCards.Add(dragon);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        if (stumble) dragon.Position = giga.Position = (int)CardPosition.FaceUpDefence;
        var reef = DragonSupport(expected, stumble, label);
        if (life == 1100)
            RankFourOffer(Kragen, stumble, "preserve the immediate 1100 burn" + label, dragon, giga, battle: true);
        if (expected != Reef || life != 2900) return;
        var menu = ReefMenu();
        menu.SpellSetableCards.Add(reef);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.SetSpell, "set Dark Reef" + label);
        Move(reef, CardLocation.SpellZone);
        reef.Position = (int)CardPosition.FaceDownDefence;
        if (!raiho)
        {
            Move(draw, CardLocation.SpellZone, 1);
            draw.Position = (int)CardPosition.FaceDownDefence;
        }
        _duel.Player = 1;
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.End;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Check(!_ai.OnSelectEffectYn(reef, 0) && !_ai.HaveSelectedCards(), "hold the only Umi through turn three" + label);
        _duel.Player = 0;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.Main1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Penguin, CardLocation.Hand, Bot.Hand.Count);
        var sea = DragonSupport(SeaII, !stumble, label);
        menu = ReefMenu();
        Offer(menu, reef, 1);
        Offer(menu, sea, 2);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2,
            "secure the second Umi before Reef" + label);
        Move(sea, CardLocation.SpellZone, 2);
        Chain(sea);
        Check(!_ai.OnSelectEffectYn(reef, 0), "wait for Sea Stealth II to resolve" + label);
        End();
        menu = ReefMenu();
        Offer(menu, reef, 3);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3, "use Dark Reef" + label);
        reef.Position = (int)CardPosition.FaceUpAttack;
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, stumble ? new[] { sea, ocean } : new[] { ocean, sea }) == sea,
            "pay with Sea Stealth II and retain Ocean" + label);
        Move(sea, CardLocation.Grave);
        if (ash)
        {
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
            Check(Bot.Graveyard.Contains(sea) && Bot.SpellZone[5] == ocean && Bot.GetMonsterCount() == 2
                && !_ai.HaveSelectedCards(), "the paid cost stays spent after Ash" + label);
            if (raiho)
            {
                Move(reef, CardLocation.Grave);
                menu = ReefMenu();
                action = _ai.OnSelectIdleCmd(menu);
                Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index] == draw,
                    "release the reserved tribute once Ash stops the direct line" + label);
                dragon.OpParam1 = giga.OpParam1 = 1;
                Check(_ai.OnSelectTribute(new[] { giga, dragon }, 1, 1, HintMsg.Release, false).Single() == giga
                    && !_ai.HaveSelectedCards(), "keep Dragon with Ocean after Ash" + label);
            }
            return;
        }
        _duel.SolvingChainIndex = 1;
        var jelly = Card(Jelly);
        var whale = Card(Whale);
        Check(Pick(HintMsg.SpSummon, whale, Card(Dragon), jelly, Card(Kraken)) == jelly
            && _ai.OnSelectCard(new[] { Card(Kraken), Card(Dragon), whale }, 0, 1, HintMsg.SpSummon, true).Single() == whale
            && !_ai.HaveSelectedCards(), "take Jellyfish then Whale from the split offers" + label);
        foreach (var id in new[] { Jelly, Whale })
        {
            var body = Place(id, CardLocation.MonsterZone, id == Jelly ? 2 : 3);
            body.IsSpecialSummoned = true;
            body.Position = (int)CardPosition.FaceUpDefence;
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
            typeof(ClientCard).GetProperty("Level").SetValue(body, body.Data.Level - 1);
            _duel.SummoningCards.Add(body);
        }
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        End();
        Move(reef, CardLocation.Grave);
        ReefAttacks(label);
    }

    private void ReefAttacks(string label)
    {
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var whale = Bot.MonsterZone[3];
        var menu = ReefMenu();
        Offer(menu, whale, 1, Whale * 16);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "grant direct attacks with Whale in Defense Position" + label);
        Chain(whale, Whale * 16);
        End();
        for (int i = 0; i < 2; ++i)
        {
            menu = ReefMenu();
            if (menu.ReposableCards.Count == 0) break;
            action = _ai.OnSelectIdleCmd(menu);
            Check(action.Action == MainPhaseAction.MainAction.Repos, "recover a surviving attacker" + label);
            var body = menu.ReposableCards[action.Index];
            int old = body.Position;
            body.Position = (int)CardPosition.FaceUpAttack;
            _ai.OnPosChange(body, old, body.Position);
        }
        Check(giga.IsAttack() && dragon.IsAttack() && Bot.GetMonsters().Count(c => c.IsAttack()) == 2,
            "only the original pair can attack" + label);
        menu = ReefMenu();
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "keep Giga for the direct attack after the grant" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(dragon);
        battle.AttackableCards.Add(giga);
        dragon.CanDirectAttack = giga.CanDirectAttack = true;
        giga.ActionIndex[1] = 1;
        foreach (var attacker in new[] { giga, dragon })
        {
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == attacker.ActionIndex[1]
                && _ai.OnSelectBattleDirectAttack(), "attack directly with " + attacker.Name + label);
            _duel.Fields[1].LifePoints -= attacker.Attack;
            attacker.Attacked = true;
            battle.AttackableCards.Remove(attacker);
            _duel.Phase = DuelPhase.BattleStep;
        }
    }

    private void DelayStealth(int stop, int life, bool hold, int obstacle = 0, bool attacked = false, bool targeted = false,
        bool raiho = false, bool blocked = false)
    {
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        if (stop == 34646691) dragon.Position = giga.Position = (int)CardPosition.FaceUpDefence;
        var trap = Place(Stealth, CardLocation.SpellZone);
        trap.Position = (int)CardPosition.FaceDownDefence;
        string label = " under " + enemy.SpellZone[0].Name + " at " + life + " LP";
        if (raiho)
        {
            for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
            var draw = Place(81275309, CardLocation.Hand, 3);
            typeof(ClientCard).GetProperty("Level").SetValue(draw, draw.Data.Level - 1);
            label += " with a Raiho tribute available";
        }
        if (obstacle == Giga)
        {
            Opponent(Giga, 1);
            label += " with a second blocker";
        }
        else if (obstacle != 0)
        {
            enemy.SpellZone[1] = Card(obstacle, CardLocation.SpellZone, 1);
            label += " with " + enemy.SpellZone[1].Name;
        }
        _duel.Player = 1;
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.Standby;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        int response = _ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }, 0);
        Check(response == (hold ? -1 : 0) && !_ai.HaveSelectedCards(),
            (hold ? "delay Stealth for battle damage" : "activate Stealth normally") + label);
        if (!hold)
        {
            if (!raiho) return;
            trap.Position = (int)CardPosition.FaceUpAttack;
            Chain(trap);
            End();
        }
        if (attacked || targeted)
        {
            _duel.Phase = attacked ? DuelPhase.BattleStep : DuelPhase.Main1;
            _ai.OnNewPhase();
            if (attacked)
            {
                Bot.UnderAttack = true;
                Bot.BattlingMonster = dragon;
                enemy.BattlingMonster = enemy.MonsterZone[0];
                _ai.OnAttack();
            }
            else
                ThreatenBackrow(5318639, Bot.SpellZone[5], 1);
            Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }, attacked ? 4096 : 0) == 0,
                (attacked ? "protect the defending Dragon" : "respond when Typhoon targets Ocean") + label);
            return;
        }
        _duel.Phase = DuelPhase.End;
        _ai.OnNewPhase();
        if (hold) Check(!_ai.OnSelectEffectYn(trap, 0), "hold Stealth through the opponent's end phase" + label);
        _duel.Player = 0;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.Main1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        if (raiho)
        {
            Place(Penguin, CardLocation.Hand, Bot.Hand.Count);
            var search = ReefMenu();
            Offer(search, dragon, 1);
            if (hold) Offer(search, trap, 2);
            var activation = _ai.OnSelectIdleCmd(search);
            Check(activation.Action == MainPhaseAction.MainAction.Activate && activation.Index == 1,
                "use Dragon before reconsidering the tribute" + label);
            Chain(dragon);
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
        }
        for (int i = 0; i <= 2; ++i)
        {
            var menu = ReefMenu();
            if (hold) Offer(menu, trap, 1);
            if (blocked)
            {
                menu.ReposableCards.Remove(giga);
                var tribute = _ai.OnSelectIdleCmd(menu);
                Check(tribute.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[tribute.Index].Id == 81275309,
                    "do not credit Giga without a reposition offer" + label);
                return;
            }
            var choice = _ai.OnSelectIdleCmd(menu);
            if (menu.ReposableCards.Count == 0)
            {
                Check(choice.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                    "enter battle with both original attackers" + label);
                break;
            }
            Check(choice.Action == MainPhaseAction.MainAction.Repos, "recover the original attackers before battle" + label);
            var body = menu.ReposableCards[choice.Index];
            int old = body.Position;
            body.Position = (int)CardPosition.FaceUpAttack;
            _ai.OnPosChange(body, old, body.Position);
        }
        WarwolfBattle(trap, hold ? StealthState.Set : StealthState.Active, stop == 34646691, label, delay: hold);
    }

    private void BogTribute(int life, bool interrupted = true, bool called = false, bool main2 = false, bool stopped = false)
    {
        KragenLockBoard(life, 69247929, 0, turn: 4);
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var trap = Place(Stealth, CardLocation.SpellZone);
        _duel.Fields[1].SpellZone[0] = Card(95220856, CardLocation.SpellZone, 1);
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        var draw = called ? Place(24224830, CardLocation.SpellZone, 1) : Place(81275309, CardLocation.Hand, 3);
        if (called) draw.Position = (int)CardPosition.FaceDownDefence;
        else typeof(ClientCard).GetProperty("Level").SetValue(draw, draw.Data.Level - 1);
        Place(Penguin, CardLocation.Hand, Bot.Hand.Count);
        string label = " under Bog Spirit at " + life + " LP with " + draw.Name
            + (interrupted ? " after Ash" : " after finding Reef") + (main2 ? " in Main 2" : stopped ? " after Waboku" : "");
        var menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, dragon, 1);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate,
            "use Dragon's search" + label);
        Chain(dragon);
        if (interrupted)
            NegateFirstLink(Card(Ash, CardLocation.Hand, 1));
        else
        {
            _duel.SolvingChainIndex = 1;
            var found = Pick(HintMsg.AddToHand, Card(Ocean), Card(SeaII), Card(Stealth), Card(Reef));
            Check(found.Id == Reef, "add Dark Reef while Stealth is active" + label);
            Place(found.Id, CardLocation.Hand, Bot.Hand.Count);
            End();
        }
        if (stopped)
        {
            Chain(Card(12607053, CardLocation.SpellZone, 1));
            End();
        }
        if (main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        menu = Menu();
        menu.CanBattlePhase = !main2;
        if (!called) menu.SummonableCards.Add(draw);
        foreach (var rank in Bot.ExtraDeck.Where(c => c.IsCode(Ark, Kragen, Spawn, Spider)))
        {
            rank.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(rank);
        }
        var action = _ai.OnSelectIdleCmd(menu);
        if (main2 || stopped || life > giga.Attack)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index] == draw,
                "allow the nonlethal tribute for Raiho" + label);
            dragon.OpParam1 = giga.OpParam1 = 1;
            Check(_ai.OnSelectTribute(new[] { dragon, giga }, 1, 1, HintMsg.Release, false).Single() == giga
                && !_ai.HaveSelectedCards(), "keep the Dragon lock when paying the tribute" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "keep attack-ready Giga for the winning direct attack" + label);
        WarwolfBattle(trap, StealthState.Active, interrupted, label);
    }

    private void KragenStealth(int life, bool trade, StealthState state = StealthState.Active, bool reverse = false)
    {
        KragenLockBoard(life, 69247929, 0, turn: 3);
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var trap = Place(Stealth, CardLocation.SpellZone);
        if (state == StealthState.Set) trap.Position = (int)CardPosition.FaceDownDefence;
        if (state == StealthState.Disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(trap, 1);
        if (state == StealthState.Removed) Move(trap, CardLocation.Removed);
        string label = " through Warwolf at " + life + " LP, Sea Stealth Attack " + state + ", reversed " + reverse;
        RankFourOffer(trade ? Kragen : 0, reverse, (trade ? "take Kragen over mandatory destruction" : "keep the lock")
            + label, dragon, giga, battle: true);
        if (trade) return;
        WarwolfBattle(trap, state, reverse, label);
    }

    private void WarwolfBattle(ClientCard trap, StealthState state, bool reverse, string label, bool delay = false)
    {
        var enemy = _duel.Fields[1];
        int life = enemy.LifePoints;
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var wolf = enemy.MonsterZone[0];
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(reverse ? giga : dragon);
        battle.AttackableCards.Add(reverse ? dragon : giga);
        dragon.ActionIndex[1] = reverse ? 1 : 0;
        giga.ActionIndex[1] = reverse ? 0 : 1;
        if (delay)
        {
            battle.ActivableCards.Add(trap);
            battle.ActivableDescs.Add(0);
            battle.ActivableIndexes.Add(0);
        }
        var attack = _ai.OnSelectBattleCmd(battle);
        bool destroy = state == StealthState.Active;
        var first = destroy ? dragon : giga;
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == first.ActionIndex[1]
            && Pick(HintMsg.AttackTarget, wolf) == wolf, "lead with " + first.Name + label);
        Bot.BattlingMonster = first;
        enemy.BattlingMonster = wolf;
        _ai.OnAttack();
        if (delay)
        {
            Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }, 4096) == -1,
                "hold Stealth through the attack declaration" + label);
            battle.ActivableCards.Clear();
            battle.ActivableDescs.Clear();
            battle.ActivableIndexes.Clear();
        }
        if (destroy)
        {
            // Both attackers have original Level 5. The mandatory trigger clears Warwolf before damage.
            _duel.Phase = DuelPhase.Damage;
            Chain(trap, Stealth * 16 + 2);
            _duel.SolvingChainIndex = 1;
            SendOpponentToGrave(wolf);
            End();
        }
        else
        {
            enemy.LifePoints -= first.Attack - wolf.Attack;
            SendOpponentToGrave(wolf);
        }
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        first.Attacked = true;
        _duel.Phase = DuelPhase.BattleStep;
        battle.AttackableCards.Remove(first);
        var last = battle.AttackableCards.Single();
        last.CanDirectAttack = true;
        last.ActionIndex[1] = 0;
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && life - enemy.LifePoints + last.Attack == (destroy ? 2650 : 2850), "take the remaining direct attack" + label);
    }

    private enum BurnWindow { Swords, Waboku, Roar, Main2, Drain, Barrier, NegatedBarrier, Peace, OneDraw, TwoMonsters }

    private void KragenBurn(int life, bool trade, BurnWindow window, bool reverse = false, bool swords = true)
    {
        if (window == BurnWindow.Peace || window == BurnWindow.OneDraw)
        {
            // One Day of Peace protects the following turn only if both players drew.
            _duel.Player = 1;
            Chain(Card(33782437, CardLocation.SpellZone, 1));
            _duel.SolvingChainIndex = 1;
            _ai.OnDraw(0);
            if (window == BurnWindow.Peace) _ai.OnDraw(1);
            End();
        }
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        if (window == BurnWindow.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        else if (window == BurnWindow.Waboku || window == BurnWindow.Roar)
        {
            Chain(Card(window == BurnWindow.Waboku ? 12607053 : 36361633, CardLocation.SpellZone, 1));
            End();
        }
        else if (swords)
            enemy.SpellZone[0] = Card(72302403, CardLocation.SpellZone, 1);
        if (window == BurnWindow.Drain)
        {
            enemy.SpellZone[1] = Card(SkillDrain, CardLocation.SpellZone, 1);
            typeof(ClientCard).GetProperty("Disabled").SetValue(dragon, 1);
        }
        if (window == BurnWindow.Barrier || window == BurnWindow.NegatedBarrier)
        {
            Chain(Card(88789641, CardLocation.SpellZone, 1)); // Hallowed Life Barrier
            End(window == BurnWindow.NegatedBarrier);
        }
        if (window == BurnWindow.TwoMonsters)
        {
            // Ancient Rules summons Giga. The only non-WATER monster is still Warwolf.
            var other = Opponent(Giga, 1);
            other.IsSpecialSummoned = true;
            typeof(ClientCard).GetProperty("Level").SetValue(other, 4);
            typeof(ClientCard).GetProperty("Attack").SetValue(other, 2650);
        }
        string label = " at " + life + " LP, " + window + ", reversed " + reverse;
        RankFourOffer(trade ? Kragen : 0, reverse, (trade ? "win with Kragen burn alone" : "decline a nonlethal Kragen") + label,
            dragon, giga, battle: window != BurnWindow.Main2);
        if (window == BurnWindow.Barrier || window == BurnWindow.Peace)
        {
            _duel.Player = 1;
            _duel.Turn++;
            _ai.OnNewTurn();
            _duel.Player = 0;
            _duel.Turn++;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            RankFourOffer(Kragen, reverse, "resume lethal Kragen after damage prevention expires" + label,
                dragon, giga, battle: true);
        }
        if (!trade || window != BurnWindow.TwoMonsters) return;
        Move(dragon, CardLocation.Overlay);
        Move(giga, CardLocation.Overlay);
        var source = FieldExtra(Kragen);
        source.RawOverlays.Add(dragon.RawId);
        source.RawOverlays.Add(giga.RawId);
        var wolf = enemy.MonsterZone[0];
        typeof(ClientCard).GetProperty("Attribute").SetValue(wolf, (int)CardAttribute.Water);
        typeof(ClientCard).GetProperty("Attack").SetValue(wolf, 2200);
        Check(_ai.OnSelectChain(new[] { source }, new[] { Kragen * 16 }, new[] { false }) == 0,
            "activate Kragen against both WATER monsters" + label);
        Chain(source, Kragen * 16);
        _duel.SolvingChainIndex = 1;
        var victims = enemy.GetFaceupMonsters().ToArray();
        if (reverse) Array.Reverse(victims);
        Check(Pick(HintMsg.Destroy, victims) == enemy.MonsterZone[1] && !_ai.HaveSelectedCards(),
            "take the 1325 burn on Giga at resolution" + label);
    }

    private void KragenAfterReef()
    {
        _duel.Turn = 2;
        _duel.Player = 1;
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var reef = Place(Reef, CardLocation.SpellZone);
        Chain(reef);
        Move(ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone, 1);
        jelly.Position = kraken.Position = (int)CardPosition.FaceUpDefence;
        End();
        Move(reef, CardLocation.Grave);
        _duel.Turn++;
        _duel.Player = 0;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var tachyon = Place(Tachyon, CardLocation.SpellZone);
        Chain(tachyon);
        End();
        Move(tachyon, CardLocation.Grave);
        Opponent(69247929, 0);
        RankFourOffer(Kragen, false, "Kragen is still legal under Reef's WATER and Tachyon's Xyz restrictions", jelly, kraken);
    }

    private ClientCard FieldExtra(int id)
    {
        var card = Bot.ExtraDeck.First(c => c.Id == id);
        Bot.ExtraDeck.Remove(card);
        Move(card, CardLocation.MonsterZone);
        card.IsSpecialSummoned = true;
        return card;
    }

    private void KragenDestroy(int life, bool reverse)
    {
        var source = FieldExtra(Kragen);
        var enemy = _duel.Fields[1];
        enemy.LifePoints = life;
        var blue = Opponent(89631139, 0);
        var chixiao = Opponent(69248256, 1);
        var chaos = Opponent(55410871, 2);
        foreach (var card in enemy.GetFaceupMonsters())
            typeof(ClientCard).GetProperty("Attribute").SetValue(card, (int)CardAttribute.Water);
        var menu = Menu();
        Offer(menu, source, 3, Kragen * 16);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " at " + life + " LP, reversed " + reverse;
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 3 && !_ai.HaveSelectedCards(),
            "Kragen does not target or detach on activation" + label);
        Chain(source, Kragen * 16);
        var offers = new[] { chaos, chixiao, blue };
        if (reverse) Array.Reverse(offers);
        Check(_ai.Executor.OnSelectCard(offers, 1, 1, HintMsg.Destroy, false) == null,
            "Kragen does not own a destroy choice before resolution" + label);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Destroy, offers) == (life == 1500 ? blue : chixiao) && !_ai.HaveSelectedCards(),
            "use lethal burn or remove Chixiao instead of protected Chaos MAX" + label);
    }

    private void KragenInterrupted(bool negate)
    {
        var source = FieldExtra(Kragen);
        var blue = Opponent(89631139, 0);
        typeof(ClientCard).GetProperty("Attribute").SetValue(blue, (int)CardAttribute.Water);
        var jelly = Opponent(Jelly, 1);
        var giga = Opponent(Giga, 2);
        Check(_ai.OnSelectChain(new[] { source }, new[] { Kragen * 16 }, new[] { false }) == 0,
            "accept Kragen's Main Phase quick effect");
        Chain(source, Kragen * 16);
        if (negate)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            Check(!_ai.HaveSelectedCards(), "Impermanence leaves no queued Kragen destruction");
            _duel.Turn++;
            _duel.Player = 1;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            Check(_ai.OnSelectChain(new[] { source }, new[] { Kragen * 16 }, new[] { false }) == 0,
                "accept the fresh Kragen offer next turn");
            return;
        }
        // Compulsory returns Kragen to the Extra Deck. Blue-Eyes is LIGHT again.
        Chain(Card(94192409, CardLocation.SpellZone, 1));
        _duel.CurrentChainInfo[1].Targets.Add(source);
        _duel.SolvingChainIndex = 2;
        Move(source, CardLocation.Extra);
        Bot.ExtraDeck.Add(source);
        typeof(ClientCard).GetProperty("Attribute").SetValue(blue, blue.Data.Attribute);
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Destroy, jelly, giga) == giga && !_ai.HaveSelectedCards(),
            "choose from the remaining WATER offers using Kragen's original link after removal");
    }

    private IList<ClientCard> RecoverSpawns(ClientCard source, int limit)
    {
        // The native destruction trigger can arrive as an EffectYn with unknown
        // description. An ordinary graveyard offer does not establish that trigger.
        bool unknown = limit == 1;
        if (unknown)
            Check(_ai.OnSelectChain(new[] { source }, new[] { -1 }, new[] { false }) == -1 && !_ai.HaveSelectedCards(),
                "decline an unknown graveyard chain offer outside Kragen's destruction prompt");
        Check(_ai.OnSelectEffectYn(source, unknown ? -1 : Kragen * 16 + 1) && !_ai.HaveSelectedCards(),
            "use destroyed Kragen's summon trigger without an enemy monster, unknown " + unknown);
        Chain(source, Kragen * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var offers = Bot.ExtraDeck.Where(c => c.Id == Spawn).Reverse().ToArray();
        var picks = _ai.OnSelectCard(offers, 1, limit, HintMsg.SpSummon, false);
        Check(picks.Count == limit && picks.Distinct().Count() == limit && picks.All(c => offers.Contains(c)),
            "summon distinct offered Spawns up to the current limit " + limit);
        for (int i = 0; i < picks.Count; ++i)
        {
            Bot.ExtraDeck.Remove(picks[i]);
            Move(picks[i], CardLocation.MonsterZone, i);
            picks[i].IsSpecialSummoned = true;
        }
        foreach (var spawn in picks)
        {
            Check(_ai.OnSelectEffectYn(spawn, Kragen * 16 + 2), "attach to the newly summoned Spawn");
            var material = Pick(HintMsg.XyzMaterial, Bot.Graveyard.Where(c => c.HasAttribute(CardAttribute.Water)).ToArray());
            Check(material != source && Bot.Graveyard.Contains(material) && !_ai.HaveSelectedCards(),
                "leave Kragen available for revival while attaching a WATER material");
            Bot.Graveyard.Remove(material);
            Move(material, CardLocation.Overlay);
            spawn.RawOverlays.Add(material.RawId);
        }
        End();
        var first = picks.First();
        Check(!_ai.OnSelectEffectYn(first, Kragen * 16 + 2), "attachment permission ends with the summon link");
        return picks;
    }

    private void KragenFloat(int limit)
    {
        var source = FieldExtra(Kragen);
        Move(source, CardLocation.Grave);
        Place(Jelly, CardLocation.Grave);
        Place(43797906, CardLocation.Grave);
        bool unknown = limit == 1;
        var first = RecoverSpawns(source, limit).First();
        var jelly = Opponent(Jelly, 0);
        var giga = Opponent(Giga, 1);
        Check(_ai.OnSelectChain(new[] { first }, new[] { Spawn * 16 }, new[] { false }) == 0
            && !_ai.HaveSelectedCards(), "activate Spawn's own destruction effect");
        Chain(first, Spawn * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Destroy, jelly, giga) == giga, "Spawn removes the stronger offered WATER monster");
        End();
        Move(first, CardLocation.Grave);
        Move(Card(first.RawOverlays.Single(), CardLocation.Overlay), CardLocation.Grave);
        first.RawOverlays.Clear();
        if (unknown)
            Check(_ai.OnSelectChain(new[] { first }, new[] { -1 }, new[] { false }) == -1 && !_ai.HaveSelectedCards(),
                "decline an unknown graveyard chain offer outside Spawn's destruction prompt");
        Check(_ai.OnSelectEffectYn(first, unknown ? -1 : Spawn * 16 + 1),
            "use destroyed Spawn to revive Kragen, unknown " + unknown);
        Chain(first, Spawn * 16 + 1);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, source) == source, "revive the offered Kragen from the graveyard");
        Bot.Graveyard.Remove(source);
        Move(source, CardLocation.MonsterZone);
        Check(_ai.OnSelectEffectYn(source, Spawn * 16 + 2), "accept material for the revived Kragen on Spawn's link");
        Check(Bot.Graveyard.Contains(Pick(HintMsg.XyzMaterial, Bot.Graveyard.ToArray())) && !_ai.HaveSelectedCards(),
            "attach one offered WATER from the graveyard to the revived Kragen");
    }

    private MainPhase SharkMenu(int life)
    {
        _duel.Turn = 2;
        Bot.LifePoints = 2200;
        _duel.Fields[1].LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var menu = Menu();
        menu.CanBattlePhase = true;
        return menu;
    }

    private void RestrictedShark(int stop, int life, int winner, bool hasGiga = false, bool freshGiga = false,
        bool disabled = false, bool onField = false, bool krakenDraw = false)
    {
        var menu = SharkMenu(life);
        var enemy = _duel.Fields[1];
        ClientCard kraken = null;
        if (krakenDraw)
        {
            for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
            enemy.SpellZone[1] = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        }
        if (hasGiga)
        {
            _duel.Turn = 4;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            Opponent(89631139, 0).IsSpecialSummoned = true;
        }
        else
            Opponent(69247929, 0);
        Place(Ocean, CardLocation.Grave);
        var lockCard = Card(stop, CardLocation.SpellZone, 1);
        enemy.SpellZone[0] = lockCard;
        if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(lockCard, 1);
        bool stumble = stop == 34646691 && !disabled;
        var giga = hasGiga ? Place(Giga, CardLocation.MonsterZone, 2) : null;
        if (hasGiga)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(giga, 4);
            typeof(ClientCard).GetProperty("Attack").SetValue(giga, 2650);
            if (freshGiga)
            {
                SpecialSummoned(giga);
                if (stumble) giga.Position = (int)CardPosition.FaceUpDefence;
            }
        }
        if (winner == Giga && stop == 95220856)
        {
            // A stronger, newly summoned WATER must not take the only attack.
            var whale = Place(Whale, CardLocation.MonsterZone, 3);
            typeof(ClientCard).GetProperty("Attack").SetValue(whale, 2750);
            SpecialSummoned(whale);
        }
        var shark = Bot.ExtraDeck.Single(c => c.Id == Shark);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var warrior = Place(43797906, CardLocation.MonsterZone, 1);
        var bodies = new[] { jelly, warrior };
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(jelly);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        SpecialSummoned(warrior);
        foreach (var body in bodies)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, 3);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
            if (stumble) body.Position = (int)CardPosition.FaceUpDefence;
        }
        string label = " under " + lockCard.Name + " at " + life + " LP, disabled " + disabled
            + (hasGiga ? freshGiga ? ", fresh Giga" : ", surviving Giga" : "") + (onField ? ", Shark on field" : "");
        if (!onField)
        {
            shark.ActionIndex[1] = 2;
            menu.SpecialSummonableCards.Add(shark);
            var choice = _ai.OnSelectIdleCmd(menu);
            Check(choice.Action == MainPhaseAction.MainAction.SpSummon && choice.Index == 2,
                "prepare Shark even if it must wait a turn" + label);
            var pair = _ai.OnSelectCard(bodies, 2, 2, HintMsg.XyzMaterial, false);
            Check(pair.Count == 2 && bodies.All(pair.Contains), "use both Level 3 monsters" + label);
            _ai.CleanSelectMaterials();
        }
        foreach (var body in bodies)
        {
            Move(body, CardLocation.Overlay);
            shark.RawOverlays.Add(body.RawId);
            body.OwnTargets.Add(shark);
        }
        FieldExtra(Shark);
        SpecialSummoned(shark);
        typeof(ClientCard).GetProperty("Level").SetValue(shark, 0);
        typeof(ClientCard).GetProperty("Attack").SetValue(shark, 2200);
        if (stumble) shark.Position = (int)CardPosition.FaceUpDefence;
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, shark, 1, Shark * 16 + 1);
        var action = _ai.OnSelectIdleCmd(menu);
        if (winner == 0)
        {
            Check(action.Action != MainPhaseAction.MainAction.Activate && shark.OverlayCount == 2
                && !_ai.HaveSelectedCards(), "save both materials when the grant cannot win" + label);
            if (hasGiga) return;
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            if (krakenDraw) kraken = Place(Kraken, CardLocation.Hand, 3);
            if (stumble)
            {
                menu = Menu();
                menu.CanBattlePhase = true;
                menu.ReposableCards.Add(shark);
                Offer(menu, shark, 1, Shark * 16 + 1);
                Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Repos,
                    "turn the surviving Shark to Attack Position" + label);
                shark.Position = (int)CardPosition.FaceUpAttack;
                _ai.OnPosChange(shark, (int)CardPosition.FaceUpDefence, shark.Position);
            }
            menu = Menu();
            menu.CanBattlePhase = true;
            if (krakenDraw) Offer(menu, kraken, 0, Kraken * 16);
            Offer(menu, shark, 1, Shark * 16 + 1);
            action = _ai.OnSelectIdleCmd(menu);
            winner = Shark;
            label += " on the following turn";
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1, "allow the grant" + label);
        Chain(shark, Shark * 16 + 1);
        Check(Pick(HintMsg.RemoveXyz, warrior, jelly) == jelly, "pay with Jellyfish" + label);
        shark.RawOverlays.Remove(jelly.RawId);
        Move(jelly, CardLocation.Grave);
        var target = winner == Shark ? shark : giga;
        Check(Pick(HintMsg.Faceup, Bot.GetFaceupMonsters().AsEnumerable().Reverse().ToArray()) == target && !_ai.HaveSelectedCards(),
            "choose the attack-ready " + target.Name + label);
        _duel.CurrentChainInfo[0].Targets.Add(target);
        if (krakenDraw)
        {
            KrakenAfterShark(shark, jelly, warrior, kraken, label);
            return;
        }
        End();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        target.CanDirectAttack = true;
        target.ActionIndex[1] = 0;
        battle.AttackableCards.Add(target);
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack() && target.Attack >= enemy.LifePoints,
            "take the single permitted direct attack" + label);
    }

    private void KrakenAfterShark(ClientCard shark, ClientCard jelly, ClientCard warrior, ClientCard kraken, string label)
    {
        var enemy = _duel.Fields[1];
        var wolf = enemy.MonsterZone[0];
        ThreatenBackrow(Imperm, shark, 1);
        Check(!KrakenChain(kraken) && !_ai.HaveSelectedCards(),
            "decline Kraken when Impermanence targets Shark and no ally can return to hand" + label);
        _duel.SolvingChainIndex = 2;
        typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 1);
        _duel.NegatedChainIndexList.Add(1);
        _ai.OnChainSolved(2);
        End();
        _duel.ChainTargets.Clear();
        enemy.SpellZone[1] = null;
        var menu = Menu();
        menu.CanBattlePhase = true;
        menu.ReposableCards.Add(shark);
        Offer(menu, kraken, 0, Kraken * 16);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "keep the disabled Shark for battle instead of returning it to the Extra Deck" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(shark);
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && Pick(HintMsg.AttackTarget, wolf) == wolf && shark.Attack - wolf.Attack == 200,
            "attack Warwolf for 200 without a direct grant" + label);
        Check(Bot.Hand.Contains(kraken) && Bot.Graveyard.Contains(jelly) && shark.RawOverlays.Single() == warrior.RawId,
            "retain Kraken and Warrior with Jellyfish spent" + label);
        SendOpponentToGrave(wolf);
        enemy.LifePoints -= 200;
        _duel.Turn += 2;
        _duel.Phase = DuelPhase.Main1;
        typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 0);
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        menu = Menu();
        menu.CanBattlePhase = true;
        Opponent(69247929, 0);
        Offer(menu, shark, 1, Shark * 16 + 1);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate,
            "retry Shark with its last material on the next turn against another blocker" + label);
        Chain(shark, Shark * 16 + 1);
        Check(Pick(HintMsg.RemoveXyz, warrior) == warrior && Pick(HintMsg.Faceup, shark) == shark,
            "use the remaining Warrior and target Shark" + label);
    }

    private void KrakenSpareWarrior(bool reverse)
    {
        SharkMenu(2200);
        var wolf = Opponent(69247929, 0);
        var shark = FieldExtra(Shark);
        typeof(ClientCard).GetProperty("Attack").SetValue(shark, 2200);
        var spare = Place(43797906, CardLocation.MonsterZone, 1);
        var kraken = Place(Kraken, CardLocation.Hand);
        Chain(shark, Shark * 16 + 1);
        _duel.CurrentChainInfo[0].Targets.Add(shark);
        ThreatenBackrow(Imperm, shark, 1);
        Check(KrakenChain(kraken), "allow Kraken with a spare Warrior beside Shark, reversed " + reverse);
        Chain(kraken, Kraken * 16);
        var offers = reverse ? new[] { spare, shark } : new[] { shark, spare };
        Check(Pick(HintMsg.ReturnToHand, offers) == spare && Pick(HintMsg.Destroy, wolf) == wolf && !_ai.HaveSelectedCards(),
            "return Warrior to remove Warwolf while keeping the targeted Shark, reversed " + reverse);
    }

    private enum JellyPair { Clear, BlueEyes, NoShark, NoNormal, FreshGiga, Drain, NoOffer, Imperm }

    private void JellyPairShark(int life, bool summon, JellyPair test = JellyPair.Clear, bool door = true, bool reverse = false)
    {
        SharkMenu(life);
        _duel.Turn = 4;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var menu = Menu();
        menu.CanBattlePhase = true;
        var enemy = _duel.Fields[1];
        Opponent(test == JellyPair.BlueEyes ? 89631139 : 69247929, 0).IsSpecialSummoned = test == JellyPair.BlueEyes;
        enemy.SpellZone[0] = Card(95220856, CardLocation.SpellZone, 1);
        if (door) enemy.SpellZone[1] = Card(30606547, CardLocation.SpellZone, 1);
        if (test == JellyPair.Drain) enemy.SpellZone[2] = Card(SkillDrain, CardLocation.SpellZone, 1);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var giga = Place(Giga, CardLocation.MonsterZone, 1);
        giga.IsSpecialSummoned = true;
        if (test == JellyPair.FreshGiga) SpecialSummoned(giga);
        Place(Ocean, CardLocation.Grave);
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        var fresh = Place(Jelly, CardLocation.Hand, 3);
        foreach (var card in new[] { jelly, giga, fresh })
        {
            typeof(ClientCard).GetProperty("Level").SetValue(card, card.Data.Level - 1);
            if (card != fresh) typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Data.Attack + 200);
        }
        var shark = Bot.ExtraDeck.Single(c => c.Id == Shark);
        if (test == JellyPair.NoShark) Bot.ExtraDeck.Remove(shark);
        fresh.ActionIndex[0] = 4;
        if (test != JellyPair.NoNormal) menu.SummonableCards.Add(fresh);
        Offer(menu, jelly, 5, Jelly * 16);
        string label = " with duplicate Jellyfish under Bog at " + life + " LP, " + test + ", Door " + door
            + ", reversed " + reverse;
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "keep the second Jellyfish and last Deck Ocean" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 4 && !_ai.HaveSelectedCards(),
            "Normal Summon the second Jellyfish without spending the last Deck Ocean" + label);
        Move(fresh, CardLocation.MonsterZone, 2);
        typeof(ClientCard).GetProperty("Attack").SetValue(fresh, 1600);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(fresh);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        menu = Menu();
        menu.CanBattlePhase = true;
        if (test == JellyPair.NoOffer)
        {
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "skip the missing Xyz offer" + label);
            return;
        }
        shark.ActionIndex[1] = 3;
        menu.SpecialSummonableCards.Add(shark);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 3, "take Nightmare Shark" + label);
        var pair = reverse ? new[] { fresh, jelly } : new[] { jelly, fresh };
        var chosen = _ai.OnSelectCard(pair, 2, 2, HintMsg.XyzMaterial, false);
        Check(chosen.Count == 2 && pair.All(chosen.Contains), "overlay both distinct Jellyfish" + label);
        _ai.CleanSelectMaterials();
        foreach (var body in pair)
        {
            Move(body, CardLocation.Overlay);
            shark.RawOverlays.Add(body.RawId);
            body.OwnTargets.Add(shark);
        }
        FieldExtra(Shark);
        SpecialSummoned(shark);
        typeof(ClientCard).GetProperty("Level").SetValue(shark, 0);
        typeof(ClientCard).GetProperty("Attack").SetValue(shark, 2200);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, shark, 1, Shark * 16 + 1);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1, "grant a direct attack" + label);
        Chain(shark, Shark * 16 + 1);
        var cost = Pick(HintMsg.RemoveXyz, pair);
        Check(pair.Contains(cost), "detach one offered Jellyfish" + label);
        shark.RawOverlays.Remove(cost.RawId);
        Move(cost, CardLocation.Grave);
        Check(Pick(HintMsg.Faceup, reverse ? new[] { giga, shark } : new[] { shark, giga }) == giga
            && !_ai.HaveSelectedCards(), "target the older Giga" + label);
        _duel.CurrentChainInfo[0].Targets.Add(giga);
        if (test == JellyPair.Imperm)
        {
            ThreatenBackrow(Imperm, shark, 2);
            _duel.SolvingChainIndex = 2;
            typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 1);
            _duel.NegatedChainIndexList.Add(1);
            _ai.OnChainSolved(2);
            End();
            _duel.Phase = DuelPhase.BattleStart;
            _ai.OnNewPhase();
            var combat = new BattlePhase { CanMainPhaseTwo = true };
            combat.AttackableCards.Add(giga);
            var wolf = enemy.MonsterZone[0];
            Check(_ai.OnSelectBattleCmd(combat).Action == BattlePhaseAction.BattleAction.Attack
                && Pick(HintMsg.AttackTarget, wolf) == wolf && Bot.Graveyard.Contains(cost) && shark.OverlayCount == 1,
                "attack Warwolf with one material spent after Impermanence" + label);
            return;
        }
        End();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        giga.CanDirectAttack = true;
        battle.AttackableCards.Add(giga);
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack() && giga.Attack >= life && Bot.GetCardCountInDeck(Ocean) == 1,
            "finish directly with Giga and Ocean still in the Deck" + label);
    }

    private enum SharkSetup { Bog, Stumbling, MissingRepos, LostGrant, Spirit, TooHigh, Ordinary }

    private void PenguinAfterReef(int life, bool summon, int stop = 0, bool reverse = false, bool omitted = false)
    {
        _duel.Turn = 8;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        if (stop != 0) enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var stealth = Place(Stealth, CardLocation.SpellZone);
        var dragon = Place(Dragon, CardLocation.MonsterZone, 1);
        var older = Place(Penguin, CardLocation.MonsterZone, 2);
        foreach (int id in new[] { Ocean, Jelly, 43797906, Ash }) Place(id, CardLocation.Grave);
        var gram = Bot.ExtraDeck.Single(c => c.Id == Grampulse);
        Bot.ExtraDeck.Remove(gram);
        Move(gram, CardLocation.Grave);
        foreach (int id in new[] { Penguin, Penguin, Ash, Ash })
        {
            var card = Place(id, CardLocation.Hand, Bot.Hand.Count);
            if (id == Penguin) typeof(ClientCard).GetProperty("Level").SetValue(card, 1);
        }
        Chain(dragon);
        End();
        var sea = Place(SeaII, CardLocation.SpellZone, 2);
        var reef = Place(Reef, CardLocation.SpellZone, 1);
        Chain(reef);
        Move(sea, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        var jelly = Place(Jelly, CardLocation.MonsterZone, 3);
        var mega = Place(Whale, CardLocation.MonsterZone);
        foreach (var card in new[] { jelly, mega })
        {
            card.IsSpecialSummoned = true;
            card.Position = (int)CardPosition.FaceUpDefence;
            _duel.SummoningCards.Add(card);
        }
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
        End();
        Move(reef, CardLocation.Grave);
        foreach (var card in Bot.GetFaceupMonsters())
        {
            typeof(ClientCard).GetProperty("Level").SetValue(card, card.Data.Level - 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Data.Attack + 200);
        }
        var menu = Menu();
        menu.CanBattlePhase = true;
        var hand = Bot.Hand.ToList();
        if (reverse) hand.Reverse();
        foreach (var card in hand)
        {
            if (omitted && card.IsCode(Penguin)) continue;
            card.ActionIndex[0] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
            menu.MonsterSetableCards.Add(card);
        }
        menu.SpecialSummonableCards.Add(Bot.ExtraDeck.Single(c => c.Id == Anemone));
        menu.ReposableCards.Add(dragon);
        menu.ReposableCards.Add(older);
        Offer(menu, older, 0, Penguin * 16 + 1);
        Offer(menu, stealth, 1, Stealth * 16 + 1);
        Offer(menu, mega, 2, Whale * 16);
        Offer(menu, jelly, 3, Jelly * 16);
        string label = " after Reef at " + life + " LP, restriction " + stop + ", reversed " + reverse + ", omitted " + omitted;
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check(action.Action != MainPhaseAction.MainAction.Summon && !_ai.HaveSelectedCards(),
                "keep the Normal Summon when an extra 300 cannot change the result" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index].IsCode(Penguin)
            && !_ai.HaveSelectedCards(), "Normal Summon another First Penguin for the last 300" + label);
        var fresh = menu.SummonableCards[action.Index];
        Move(fresh, CardLocation.MonsterZone, 4);
        typeof(ClientCard).GetProperty("Attack").SetValue(fresh, 300);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(fresh);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, reverse ? older : fresh, 0, Penguin * 16 + 1);
        Offer(menu, reverse ? fresh : older, 1, Penguin * 16 + 1);
        Offer(menu, mega, 2, Whale * 16);
        Offer(menu, stealth, 3, Stealth * 16 + 1);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "keep both Penguins face-up for battle without a search" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in new[] { fresh, older, dragon })
        {
            attacker.CanDirectAttack = true;
            battle.AttackableCards.Add(attacker);
        }
        while (battle.AttackableCards.Count != 0)
        {
            foreach (var card in battle.AttackableCards) card.ActionIndex[1] = battle.AttackableCards.IndexOf(card);
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && _ai.OnSelectBattleDirectAttack(),
                "take the available direct attack" + label);
            var attacker = battle.AttackableCards[attack.Index];
            enemy.LifePoints -= attacker.Attack;
            attacker.Attacked = true;
            battle.AttackableCards.RemoveAt(attack.Index);
        }
        Check(enemy.LifePoints <= 0 && life - enemy.LifePoints == 2800 && Bot.SpellZone[5] == ocean,
            "finish with Dragon and both Penguins under Ocean" + label);
    }

    private enum SwordsBoard { Clear, NoNormal, NoLink, Door, Bog, Imperm, Wrath }

    private void PenguinThroughSwords(int life, bool summon, SwordsBoard board = SwordsBoard.Clear, bool reverse = false)
    {
        _duel.Turn = 6;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var swords = enemy.SpellZone[2] = Card(72302403, CardLocation.SpellZone, 1);
        swords.Sequence = 2;
        if (board == SwordsBoard.Door || board == SwordsBoard.Bog)
            enemy.SpellZone[0] = Card(board == SwordsBoard.Door ? 30606547 : 95220856, CardLocation.SpellZone, 1);
        if (board == SwordsBoard.Imperm || board == SwordsBoard.Wrath)
            enemy.SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var stealth = Place(Stealth, CardLocation.SpellZone);
        var dragon = Place(Dragon, CardLocation.MonsterZone, 1);
        var older = Place(Penguin, CardLocation.MonsterZone, 2);
        foreach (int id in new[] { Ocean, Jelly, 43797906, Ash }) Place(id, CardLocation.Grave);
        var gram = Bot.ExtraDeck.Single(c => c.Id == Grampulse);
        Bot.ExtraDeck.Remove(gram);
        Move(gram, CardLocation.Grave);
        foreach (int id in new[] { Penguin, Reef, Ash, Ash }) Place(id, CardLocation.Hand, Bot.Hand.Count);
        Chain(dragon);
        End();
        var fresh = Bot.Hand[0];
        foreach (var card in new[] { fresh, older, dragon })
        {
            typeof(ClientCard).GetProperty("Level").SetValue(card, card.Data.Level - 1);
            if (card != fresh) typeof(ClientCard).GetProperty("Attack").SetValue(card, card.Data.Attack + 200);
        }
        var link = Bot.ExtraDeck.Single(c => c.Id == Codaedalus);
        var anemone = Bot.ExtraDeck.First(c => c.Id == Anemone);
        var menu = Menu();
        menu.CanBattlePhase = true;
        var hand = Bot.Hand.ToList();
        if (reverse) hand.Reverse();
        foreach (var card in hand)
        {
            if (card == fresh && board == SwordsBoard.NoNormal) continue;
            if (card.IsCode(Reef)) menu.SpellSetableCards.Add(card);
            else
            {
                card.ActionIndex[0] = menu.SummonableCards.Count;
                menu.SummonableCards.Add(card);
                menu.MonsterSetableCards.Add(card);
            }
        }
        if (board != SwordsBoard.NoLink) menu.SpecialSummonableCards.Add(link);
        menu.SpecialSummonableCards.Add(anemone);
        menu.ReposableCards.Add(dragon);
        Offer(menu, stealth, 0, Stealth * 16 + 1);
        Offer(menu, older, 1, Penguin * 16 + 1);
        string label = " through Swords at " + life + " LP, " + board + ", reversed " + reverse;
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check(action.Action != MainPhaseAction.MainAction.Summon && !_ai.HaveSelectedCards(),
                "keep the second Penguin without a Codaedalus finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index] == fresh,
            "Normal Summon another First Penguin to preserve Dragon" + label);
        Move(fresh, CardLocation.MonsterZone, 3);
        typeof(ClientCard).GetProperty("Attack").SetValue(fresh, 300);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(fresh);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        menu = Menu();
        menu.CanBattlePhase = true;
        menu.SpecialSummonableCards.Add(reverse ? anemone : link);
        menu.SpecialSummonableCards.Add(reverse ? link : anemone);
        foreach (var card in menu.SpecialSummonableCards) card.ActionIndex[1] = menu.SpecialSummonableCards.IndexOf(card);
        Offer(menu, stealth, 0, Stealth * 16 + 1);
        Offer(menu, older, 1, Penguin * 16 + 1);
        Offer(menu, fresh, 2, Penguin * 16 + 1);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index] == link,
            "Link Summon Codaedalus before searching" + label);
        var offers = reverse ? new[] { fresh, older, dragon } : new[] { dragon, older, fresh };
        var first = Pick(HintMsg.LinkMaterial, offers);
        var second = Pick(HintMsg.LinkMaterial, offers.Where(c => c != first).ToArray());
        Check((first == older && second == fresh) || (first == fresh && second == older),
            "use both Penguins while preserving Dragon" + label);
        _ai.CleanSelectMaterials();
        Move(first, CardLocation.Grave);
        Move(second, CardLocation.Grave);
        Bot.ExtraDeck.Remove(link);
        Move(link, CardLocation.MonsterZone, reverse ? 5 : 6);
        link.IsSpecialSummoned = true;
        SpecialSummoned(link);
        typeof(ClientCard).GetProperty("Alias").SetValue(link, 22702055);
        typeof(ClientCard).GetProperty("Attack").SetValue(link, 1600);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, stealth, 0, Stealth * 16 + 1);
        Offer(menu, link, 1, Codaedalus * 16 + 2);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "clear Swords with Codaedalus" + label);
        Chain(link, Codaedalus * 16 + 2);
        Check(Pick(HintMsg.ToGrave, reverse ? ocean : link, reverse ? link : ocean) == ocean,
            "pay field Ocean and keep the attacking Link" + label);
        Move(ocean, CardLocation.Grave);
        typeof(ClientCard).GetProperty("Attack").SetValue(link, 1400);
        typeof(ClientCard).GetProperty("Attack").SetValue(dragon, 2000);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 5);
        if (board == SwordsBoard.Imperm || board == SwordsBoard.Wrath)
        {
            if (board == SwordsBoard.Imperm) ThreatenBackrow(Imperm, link, 0);
            else
            {
                enemy.SpellZone[0] = Card(49010598, CardLocation.SpellZone, 1);
                Chain(enemy.SpellZone[0]);
            }
            _duel.SolvingChainIndex = 2;
            _duel.NegatedChainIndexList.Add(1);
            if (board == SwordsBoard.Imperm) typeof(ClientCard).GetProperty("Disabled").SetValue(link, 1);
            else Move(link, CardLocation.Grave);
            _ai.OnChainSolved(2);
            if (board == SwordsBoard.Imperm) End();
            else FinishChain();
            Check(Bot.Graveyard.Contains(ocean) && enemy.SpellZone[2] == swords && !_ai.HaveSelectedCards(),
                "keep Ocean spent and Swords in place after negation" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.ToGrave, swords) == swords && !_ai.HaveSelectedCards(),
            "send Swords on resolution" + label);
        enemy.SpellZone[2] = null;
        swords.Location = CardLocation.Grave;
        enemy.Graveyard.Add(swords);
        _ai.OnMove(swords, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        End();
        FinishAttacks(dragon, link, label);
        Check(life - enemy.LifePoints == 3400, "lose both Ocean bonuses" + label);
    }

    private void SharkBeforePenguin(int response, bool offer = true, SharkSetup setup = SharkSetup.Bog)
    {
        const int wrath = 49010598;
        bool stumble = setup != SharkSetup.Bog;
        SharkMenu(setup == SharkSetup.TooHigh ? 2201 : setup == SharkSetup.Ordinary ? 200 : 2200);
        _duel.Turn = 4;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var enemy = _duel.Fields[1];
        Opponent(69247929, 0);
        enemy.SpellZone[0] = Card(stumble ? 34646691 : 95220856, CardLocation.SpellZone, 1);
        if (setup == SharkSetup.Spirit) enemy.SpellZone[2] = Card(53239672, CardLocation.SpellZone, 1);
        if (response != 0)
            enemy.SpellZone[1] = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        Place(Ocean, CardLocation.Grave);
        var shark = FieldExtra(Shark);
        typeof(ClientCard).GetProperty("Attack").SetValue(shark, 2200);
        typeof(ClientCard).GetProperty("Level").SetValue(shark, 0);
        var jelly = Place(Jelly, CardLocation.Overlay);
        var warrior = Place(43797906, CardLocation.Overlay);
        foreach (var cost in new[] { warrior, jelly })
        {
            shark.RawOverlays.Add(cost.RawId);
            cost.OwnTargets.Add(shark);
        }
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        var penguin = Place(Penguin, CardLocation.Hand, 3);
        typeof(ClientCard).GetProperty("Level").SetValue(penguin, penguin.Data.Level - 1);
        penguin.ActionIndex[0] = 3;
        var menu = Menu();
        menu.CanBattlePhase = true;
        foreach (var hand in Bot.Hand)
        {
            menu.SummonableCards.Add(hand);
            menu.MonsterSetableCards.Add(hand);
        }
        if (stumble)
        {
            shark.Position = (int)CardPosition.FaceUpDefence;
            if (setup != SharkSetup.MissingRepos) menu.ReposableCards.Add(shark);
        }
        if (offer) Offer(menu, shark, 0, Shark * 16 + 1);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " before Penguin, " + setup + ", offer " + offer
            + ", reply " + (response == 0 ? "none" : NamedCard.Get(response).Name);
        if (!offer || setup == SharkSetup.MissingRepos || setup == SharkSetup.Spirit
            || setup == SharkSetup.TooHigh || setup == SharkSetup.Ordinary)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3 && !_ai.HaveSelectedCards(),
                "take the Normal Summon without a winning grant" + label);
            return;
        }
        if (stumble)
        {
            Check(action.Action == MainPhaseAction.MainAction.Repos && action.Index == 0 && !_ai.HaveSelectedCards(),
                "turn Shark to Attack Position" + label);
            shark.Position = (int)CardPosition.FaceUpAttack;
            _ai.OnPosChange(shark, (int)CardPosition.FaceUpDefence, shark.Position);
            menu = Menu();
            menu.CanBattlePhase = true;
            menu.SummonableCards.Add(penguin);
            if (setup != SharkSetup.LostGrant) Offer(menu, shark, 0, Shark * 16 + 1);
            action = _ai.OnSelectIdleCmd(menu);
            if (setup == SharkSetup.LostGrant)
            {
                Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3 && !_ai.HaveSelectedCards(),
                    "recheck the grant after reposition and proceed with Penguin if it disappeared" + label);
                return;
            }
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0 && !_ai.HaveSelectedCards(),
            "try the winning Shark grant" + label);
        Chain(shark, Shark * 16 + 1);
        Check(Pick(HintMsg.RemoveXyz, jelly, warrior) == jelly, "pay Jellyfish first" + label);
        shark.RawOverlays.Remove(jelly.RawId);
        Move(jelly, CardLocation.Grave);
        Check(Pick(HintMsg.Faceup, shark) == shark && !_ai.HaveSelectedCards(), "target Shark itself" + label);
        _duel.CurrentChainInfo[0].Targets.Add(shark);
        if (response == 0)
        {
            End();
            _duel.Phase = DuelPhase.BattleStart;
            _ai.OnNewPhase();
            var battle = new BattlePhase { CanMainPhaseTwo = true };
            shark.CanDirectAttack = true;
            battle.AttackableCards.Add(shark);
            Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
                && _ai.OnSelectBattleDirectAttack() && shark.Attack >= enemy.LifePoints,
                "take the winning direct attack" + label);
            return;
        }
        if (response == wrath)
        {
            enemy.SpellZone[1] = Card(wrath, CardLocation.SpellZone, 1);
            Chain(enemy.SpellZone[1]);
            _duel.SolvingChainIndex = 2;
            _duel.NegatedChainIndexList.Add(1);
            Move(shark, CardLocation.Grave);
            shark.RawOverlays.Clear();
            Move(warrior, CardLocation.Grave);
            _ai.OnChainSolved(2);
            FinishChain();
        }
        else
        {
            ThreatenBackrow(Imperm, shark, 1);
            _duel.SolvingChainIndex = 2;
            typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 1);
            _duel.NegatedChainIndexList.Add(1);
            _ai.OnChainSolved(2);
            End();
        }
        enemy.SpellZone[1] = null;
        menu = Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(penguin);
        if (response == wrath)
        {
            penguin.ActionIndex[1] = 2;
            menu.SpecialSummonableCards.Add(penguin);
        }
        action = _ai.OnSelectIdleCmd(menu);
        Check(Bot.Graveyard.Contains(jelly) && !_ai.HaveSelectedCards() && (response == wrath
            ? action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 2 && Bot.Graveyard.Contains(warrior)
            : action.Action == MainPhaseAction.MainAction.Summon && action.Index == 3 && shark.OverlayCount == 1),
            "Special Summon Penguin only when the field opens after the interruption" + label);
    }

    private enum SharkBarrier { None, Active, Disabled, AtSummon, OnGrant }

    private void SharkOpening(int life, bool summon, bool reverse = false, bool swords = false,
        SharkBarrier barrier = SharkBarrier.None, int blocker = 69247929)
    {
        var menu = SharkMenu(life);
        var enemy = _duel.Fields[1];
        var target = Opponent(blocker, 0);
        if (blocker == 48649353 || blocker == 89631139) target.IsSpecialSummoned = true; // Ancient Rules
        if (swords) enemy.SpellZone[0] = Card(72302403, CardLocation.SpellZone, 1);
        if (barrier == SharkBarrier.Active || barrier == SharkBarrier.Disabled)
        {
            enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
            if (barrier == SharkBarrier.Disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(enemy.SpellZone[0], 1);
        }
        else if (barrier == SharkBarrier.AtSummon || barrier == SharkBarrier.OnGrant)
            enemy.SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        // Jellyfish has paid a second Ocean from the Deck to summon Warrior.
        Place(Ocean, CardLocation.Grave);
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        var warrior = Place(43797906, CardLocation.MonsterZone, 1);
        warrior.IsSpecialSummoned = true;
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        var bodies = new[] { jelly, warrior };
        foreach (var body in bodies)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, 3);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
        }
        var shark = Bot.ExtraDeck.Single(c => c.Id == Shark);
        shark.ActionIndex[1] = 3;
        menu.SpecialSummonableCards.Add(shark);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " against " + target.Name + " at " + life + " LP, reversed " + reverse
            + ", Swords " + swords + ", Spirit Barrier " + barrier;
        if (!summon)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "preserve Jellyfish when Nightmare Shark adds no winning attack" + label);
            if (barrier != SharkBarrier.Active || target.Attack >= warrior.Attack) return;
            _duel.Phase = DuelPhase.BattleStart;
            _ai.OnNewPhase();
            var battle = new BattlePhase { CanMainPhaseTwo = true };
            battle.AttackableCards.Add(jelly);
            battle.AttackableCards.Add(warrior);
            warrior.ActionIndex[1] = 1;
            var attack = _ai.OnSelectBattleCmd(battle);
            var lead = life > jelly.Attack && life <= warrior.Attack && jelly.Attack > target.Attack ? jelly : warrior;
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == lead
                && Pick(HintMsg.AttackTarget, target) == target, "clear the blocker with " + lead.Name + label);
            SendOpponentToGrave(target);
            lead.Attacked = true;
            battle.AttackableCards.Remove(lead);
            var last = battle.AttackableCards.Single();
            last.ActionIndex[1] = 0;
            last.CanDirectAttack = true;
            Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
                && _ai.OnSelectBattleDirectAttack(), "retain the direct hit for " + last.Attack + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 3,
            "summon Nightmare Shark for a direct attack or to beat a stronger blocker" + label);
        if (reverse) Array.Reverse(bodies);
        var pair = _ai.OnSelectCard(bodies, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(jelly) && pair.Contains(warrior),
            "overlay both offered Level 3 WATER monsters under Ocean" + label);
        if (barrier == SharkBarrier.None) return;
        _ai.CleanSelectMaterials();
        foreach (var body in pair)
        {
            Move(body, CardLocation.Overlay);
            shark.RawOverlays.Add(body.RawId);
            body.OwnTargets.Add(shark);
        }
        FieldExtra(Shark);
        typeof(ClientCard).GetProperty("Attack").SetValue(shark, 2200);
        if (barrier == SharkBarrier.AtSummon)
        {
            enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
            Chain(enemy.SpellZone[0]);
            End();
        }
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, shark, 2, Shark * 16 + 1);
        action = _ai.OnSelectIdleCmd(menu);
        if (barrier == SharkBarrier.Active || barrier == SharkBarrier.AtSummon)
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && shark.OverlayCount == 2
                && !_ai.HaveSelectedCards(), "save the detach when Spirit is now visible" + label);
        else
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2,
                "allow the grant while Spirit is hidden or disabled" + label);
            Chain(shark, Shark * 16 + 1);
            Check(Pick(HintMsg.RemoveXyz, warrior, jelly) == jelly, "pay with Jellyfish" + label);
            shark.RawOverlays.Remove(jelly.RawId);
            Move(jelly, CardLocation.Grave);
            Check(Pick(HintMsg.Faceup, shark) == shark, "target the offered Nightmare Shark" + label);
            _duel.CurrentChainInfo[0].Targets.Add(shark);
            if (barrier == SharkBarrier.OnGrant)
            {
                enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
                Chain(enemy.SpellZone[0]);
                _duel.SolvingChainIndex = 2;
                _ai.OnChainSolved(2);
            }
            End();
            shark.CanDirectAttack = true;
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var solo = new BattlePhase { CanMainPhaseTwo = true };
        solo.AttackableCards.Add(shark);
        Check(_ai.OnSelectBattleCmd(solo).Action == BattlePhaseAction.BattleAction.Attack, "attack with Shark" + label);
        if (barrier == SharkBarrier.Disabled)
            Check(_ai.OnSelectBattleDirectAttack(), "take the unblocked direct attack" + label);
        else
            Check((!shark.CanDirectAttack || !_ai.OnSelectBattleDirectAttack()) && Pick(HintMsg.AttackTarget, target) == target,
                "clear the blocker even when Spirit chained to the grant" + label);
    }

    private enum DusterBoard { Ocean, JellyPair, Set, Disabled, Roar, TwoCards, Monster }

    private void DusterFinish(int life, int stop, bool spend, DusterBoard board = DusterBoard.Ocean)
    {
        var menu = SharkMenu(life);
        var enemy = _duel.Fields[1];
        var jelly = Place(Jelly, CardLocation.MonsterZone);
        bool pair = board == DusterBoard.JellyPair;
        var ally = Place(pair ? Jelly : 43797906, CardLocation.MonsterZone, 1);
        ally.IsSpecialSummoned = true;
        if (pair)
            Move(Bot.SpellZone[5], CardLocation.Grave);
        else
        {
            Place(Ocean, CardLocation.Grave);
            foreach (var body in new[] { jelly, ally })
            {
                typeof(ClientCard).GetProperty("Level").SetValue(body, 3);
                typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
            }
            foreach (var card in Bot.ExtraDeck.Where(c => c.IsCode(Grampulse, Shark)))
            {
                card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(card);
            }
        }
        var duster = Place(18144506, CardLocation.Hand);
        Offer(menu, duster, 4);
        var blocker = board == DusterBoard.Set ? new ClientCard(0, CardLocation.SpellZone, 0,
            (int)CardPosition.FaceDownDefence) { Controller = 1 } : Card(stop, CardLocation.SpellZone, 1);
        enemy.SpellZone[0] = blocker;
        if (board == DusterBoard.Disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(blocker, 1);
        if (board == DusterBoard.Monster) Opponent(69247929, 0);
        if (board == DusterBoard.TwoCards)
            enemy.SpellZone[1] = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        if (board == DusterBoard.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
        }
        string label = " against " + (blocker.Name ?? "a set card") + " at " + life + " LP, " + board;
        var action = _ai.OnSelectIdleCmd(menu);
        bool activate = action.Action == MainPhaseAction.MainAction.Activate && action.Index == 4;
        Check(activate == spend, (spend ? "clear the back row with Duster" : "hold Duster") + label);
        if (!spend || board == DusterBoard.TwoCards) return;
        Check(!_ai.HaveSelectedCards(), "Duster has no targeting prompt" + label);
        Move(duster, CardLocation.SpellZone);
        Chain(duster);
        _duel.SolvingChainIndex = 1;
        enemy.SpellZone[0] = null;
        blocker.Location = CardLocation.Grave;
        enemy.Graveyard.Add(blocker);
        _ai.OnMove(blocker, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        End();
        Move(duster, CardLocation.Grave);
        FinishAttacks(jelly, ally, label);
    }

    private enum GrampulseBoard
    {
        Swords, Messenger, Steelcage, Clear, TwoLocks, Wrath, Roar, SharkOath, Imperm, Typhoon, NoLancer, SummonLimit,
        NoFortress, MissingTransfer, UnknownRank
    }

    private void GrampulseOpening(int life, bool summon, GrampulseBoard board = GrampulseBoard.Swords, bool reverse = false,
        bool called = false, int blocker = 0, bool spirit = false, bool throughBlocker = false)
    {
        var menu = SharkMenu(life);
        Bot.LifePoints = life;
        var ocean = Bot.SpellZone[5];
        var enemy = _duel.Fields[1];
        if (board == GrampulseBoard.NoLancer) Bot.ExtraDeck.Remove(Bot.ExtraDeck.Single(c => c.Id == Lancer));
        if (board == GrampulseBoard.NoFortress) Bot.ExtraDeck.Remove(Bot.ExtraDeck.SingleOrDefault(c => c.Id == Fortress));
        var fortress = Bot.ExtraDeck.SingleOrDefault(c => c.Id == Fortress);
        if (board == GrampulseBoard.SharkOath)
        {
            var shark = FieldExtra(Shark);
            shark.RawOverlays.Add(43797906);
            Chain(shark, Shark * 16 + 1);
            _duel.CurrentChainInfo[0].Targets.Add(shark);
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 1);
        }
        if (board == GrampulseBoard.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
        }
        var victim = blocker != 0 ? Opponent(blocker, 0) : null;
        if (spirit) enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
        if (board == GrampulseBoard.TwoLocks) enemy.SpellZone[0] = Card(44656491, CardLocation.SpellZone, 1);
        if (board == GrampulseBoard.Imperm || board == GrampulseBoard.Typhoon || board == GrampulseBoard.SummonLimit)
            enemy.SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        int lockId = board == GrampulseBoard.Messenger ? 44656491 : board == GrampulseBoard.Steelcage ? Steelcage : 72302403;
        var stop = Card(lockId, CardLocation.SpellZone, 1);
        stop.Sequence = 2;
        if (board != GrampulseBoard.Clear) enemy.SpellZone[2] = stop;
        Place(Ocean, CardLocation.Grave);
        for (int i = 0; i < (called ? 2 : 3); ++i) Place(Ash, CardLocation.Hand, i);
        var payment = called ? Place(24224830, CardLocation.Hand, 2) : null;
        if (called) menu.SpellSetableCards.Add(payment);
        var warrior = Place(43797906, CardLocation.MonsterZone, 1);
        warrior.IsSpecialSummoned = true;
        var jelly = Place(Jelly, CardLocation.MonsterZone, 2);
        var bodies = new[] { warrior, jelly };
        foreach (var body in bodies)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, 3);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
        }
        var offers = Bot.ExtraDeck.Where(c => c.IsCode(Grampulse, Shark)).ToList();
        if (!reverse) offers.Reverse();
        foreach (var card in offers)
        {
            card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        string label = " at " + life + " LP, " + board + ", reversed " + reverse + ", Called " + called;
        if (victim != null) label += " against " + victim.Name + ", Spirit Barrier " + spirit;
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check((action.Action == MainPhaseAction.MainAction.ToBattlePhase
                || (called && action.Action == MainPhaseAction.MainAction.SetSpell)) && !_ai.HaveSelectedCards(),
                "preserve both Level 3 monsters without a Grampulse finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && offers[action.Index].Id == Grampulse,
            "summon Grampulse for a finish through one attack restriction" + label);
        if (reverse) Array.Reverse(bodies);
        var pair = _ai.OnSelectCard(bodies, 2, 2, HintMsg.XyzMaterial, true);
        Check(pair.Count == 2 && bodies.All(pair.Contains), "overlay Warrior and Jellyfish for Grampulse" + label);
        _ai.CleanSelectMaterials();
        foreach (var body in bodies) Move(body, CardLocation.Overlay);
        var gram = FieldExtra(Grampulse);
        typeof(ClientCard).GetProperty("Attack").SetValue(gram, 2000);
        typeof(ClientCard).GetProperty("Level").SetValue(gram, 0);
        typeof(ClientCard).GetProperty("Rank").SetValue(gram, 3);
        foreach (var body in bodies)
        {
            gram.RawOverlays.Add(body.RawId);
            body.OwnTargets.Add(gram);
        }
        menu = Menu();
        menu.CanBattlePhase = true;
        if (fortress != null && board != GrampulseBoard.MissingTransfer && board != GrampulseBoard.SummonLimit)
            menu.SpecialSummonableCards.Add(fortress);
        if (board == GrampulseBoard.UnknownRank) typeof(ClientCard).GetProperty("Rank").SetValue(gram, 0);
        if (called)
        {
            menu.SpellSetableCards.Add(payment);
            if (board == GrampulseBoard.SummonLimit)
            {
                enemy.SpellZone[0] = Card(23516703, CardLocation.SpellZone, 1);
                Chain(enemy.SpellZone[0]);
                End();
            }
            else if (board != GrampulseBoard.MissingTransfer)
                menu.SpecialSummonableCards.Add(Bot.ExtraDeck.Single(c => c.Id == Lancer));
        }
        Offer(menu, gram, 0, Grampulse * 16);
        if (board == GrampulseBoard.SummonLimit || board == GrampulseBoard.MissingTransfer
            || board == GrampulseBoard.UnknownRank)
        {
            Check(_ai.OnSelectIdleCmd(menu).Action != MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
                "avoid detaching when the needed transfer is unavailable" + label);
            return;
        }
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
            "use the Grampulse destruction effect without preselecting a target" + label);
        Chain(gram, Grampulse * 16);
        var foreign = new ClientCard(Jelly, CardLocation.Overlay, -1) { Controller = 0 };
        foreign.OwnTargets.Add(Card(Shark, CardLocation.MonsterZone));
        Check(_ai.Executor.OnSelectCard(new[] { foreign }, 1, 1, HintMsg.RemoveXyz, false) == null,
            "do not claim a detach belonging to another Xyz" + label);
        Check(Pick(HintMsg.RemoveXyz, bodies) == jelly, "detach Jellyfish and leave Warrior attached" + label);
        gram.RawOverlays.Remove(jelly.RawId);
        Move(jelly, CardLocation.Grave);
        var targets = new[] { ocean, enemy.SpellZone[0], stop }.Where(c => c != null).ToArray();
        if (reverse) Array.Reverse(targets);
        Check(Pick(HintMsg.Destroy, targets) == stop && !_ai.HaveSelectedCards(),
            "target the opposing attack restriction and retain Ocean" + label);
        _duel.CurrentChainInfo[0].Targets.Add(stop);
        if (board == GrampulseBoard.Imperm)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            menu = Menu();
            menu.CanBattlePhase = true;
            Offer(menu, gram, 0, Grampulse * 16);
            Check(gram.OverlayCount == 1 && Bot.Graveyard.Contains(jelly)
                && _ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "keep the last material without an offered transfer" + label);
            if (fortress == null || victim != null) return;
            menu = Menu();
            menu.CanBattlePhase = true;
            menu.SpecialSummonableCards.Add(fortress);
            Offer(menu, gram, 0, Grampulse * 16);
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate,
                "try Grampulse's last detach with Fortress offered" + label);
            Chain(gram, Grampulse * 16);
            Check(Pick(HintMsg.RemoveXyz, warrior) == warrior, "detach only the remaining Warrior" + label);
            gram.RawOverlays.Clear();
            Move(warrior, CardLocation.Grave);
            Check(Pick(HintMsg.Destroy, ocean, stop) == stop && !_ai.HaveSelectedCards(),
                "retry the surviving attack restriction after Impermanence" + label);
            _duel.CurrentChainInfo[0].Targets.Add(stop);
        }
        if (board == GrampulseBoard.Typhoon)
        {
            enemy.SpellZone[0] = null;
            Chain(Card(5318639, CardLocation.SpellZone, 1));
            _duel.CurrentChainInfo[1].Targets.Add(ocean);
            _duel.SolvingChainIndex = 2;
            Move(ocean, CardLocation.Grave);
            typeof(ClientCard).GetProperty("Attack").SetValue(gram, gram.Data.Attack);
            _ai.OnChainSolved(2);
        }
        _duel.SolvingChainIndex = 1;
        enemy.SpellZone[stop.Sequence] = null;
        stop.Location = CardLocation.Grave;
        enemy.Graveyard.Add(stop);
        _ai.OnMove(stop, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        End();
        if (called)
        {
            int power = Bot.SpellZone[5] == null ? 2500 : 2700;
            bool transfer = victim == null ? life > gram.Attack && life <= power : throughBlocker;
            LancerChoice(gram, payment, transfer, label, board == GrampulseBoard.Wrath);
            return;
        }
        if (fortress != null)
        {
            menu = Menu();
            menu.CanBattlePhase = true;
            fortress.ActionIndex[1] = 2;
            menu.SpecialSummonableCards.Add(fortress);
            action = _ai.OnSelectIdleCmd(menu);
            int power = Bot.SpellZone[5] == null ? 2500 : 2700;
            bool transfer = victim == null ? (life > gram.Attack || gram.OverlayCount == 0) && life <= power : throughBlocker;
            if (transfer)
            {
                Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 2,
                    "select Fortress after clearing the attack restriction without a discard" + label);
                Check(Pick(HintMsg.XyzMaterial, gram) == gram, "transfer the offered Rank 3 Grampulse" + label);
                _ai.CleanSelectMaterials();
                Check(!_ai.HaveSelectedCards() && Bot.Hand.Count == 3 && Bot.Hand.All(c => c.Id == Ash),
                    "keep all three monsters in hand through the transfer" + label);
                int count = gram.OverlayCount + 1;
                Move(gram, CardLocation.Overlay);
                FieldExtra(Fortress);
                fortress.RawOverlays.AddRange(gram.RawOverlays);
                gram.RawOverlays.Clear();
                fortress.RawOverlays.Add(gram.RawId);
                typeof(ClientCard).GetProperty("Attack").SetValue(fortress, power);
                _duel.Phase = DuelPhase.BattleStart;
                _ai.OnNewPhase();
                var attack = new BattlePhase { CanMainPhaseTwo = true };
                fortress.CanDirectAttack = victim == null;
                attack.AttackableCards.Add(fortress);
                Check(fortress.OverlayCount == count && _ai.OnSelectBattleCmd(attack).Action == BattlePhaseAction.BattleAction.Attack,
                    "attack with Fortress after the transfer" + label);
                if (victim == null)
                    Check(_ai.OnSelectBattleDirectAttack(), "attack directly with Fortress" + label);
                else
                    Check(Pick(HintMsg.AttackTarget, victim) == victim && !spirit && power - victim.Attack >= life,
                        "finish through the remaining monster with Fortress" + label);
                return;
            }
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "keep Grampulse when Fortress adds no finish" + label);
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        gram.CanDirectAttack = victim == null;
        gram.ActionIndex[1] = 0;
        battle.AttackableCards.Add(gram);
        Check(gram.OverlayCount == 1 && gram.Attack == (board == GrampulseBoard.Typhoon ? 1800 : 2000)
            && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
            "attack with one material and the observed Grampulse ATK" + label);
        if (victim != null)
        {
            Check(Pick(HintMsg.AttackTarget, victim) == victim, "attack the remaining monster with Grampulse" + label);
            if (board == GrampulseBoard.Typhoon && life > 2500 - victim.Attack)
                Check(gram.Attack > victim.Attack, "keep a winning battle after losing Ocean" + label);
            else
                Check(gram.Attack - victim.Attack >= life, "finish through the remaining monster after destroying the lock" + label);
        }
    }

    private enum GrampulseRetry { TurnFour, Dragon, Flipped, Set, Gravity, Roar, TwoLocks, Messenger }

    private void GrampulseLastMaterial(GrampulseRetry state, bool clear, int life = 2000,
        bool retry = false, bool darkDoor = false, bool wolf = false, bool wrath = false)
    {
        bool early = state == GrampulseRetry.TurnFour;
        bool flipped = state == GrampulseRetry.Flipped || state == GrampulseRetry.Set;
        _duel.Turn = early ? 4 : 6;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        Place(Ocean, CardLocation.Grave);
        Place(Jelly, CardLocation.Grave);
        var gram = Bot.ExtraDeck.Single(c => c.Id == Grampulse);
        Bot.ExtraDeck.Remove(gram);
        Move(gram, CardLocation.MonsterZone, 2);
        gram.IsSpecialSummoned = true;
        typeof(ClientCard).GetProperty("Level").SetValue(gram, 0);
        typeof(ClientCard).GetProperty("Rank").SetValue(gram, 3);
        typeof(ClientCard).GetProperty("Attack").SetValue(gram, 2000);
        typeof(ClientCard).GetProperty("Defense").SetValue(gram, 3000);
        var warrior = new ClientCard(43797906, CardLocation.Overlay, -1) { Controller = 0 };
        warrior.OwnTargets.Add(gram);
        gram.RawOverlays.Add(warrior.RawId);
        var stop = Card(state == GrampulseRetry.Messenger ? 44656491 : 72302403, CardLocation.SpellZone, 1);
        stop.Sequence = 2;
        enemy.SpellZone[2] = stop;
        if (state == GrampulseRetry.Gravity || state == GrampulseRetry.TwoLocks)
            enemy.SpellZone[0] = Card(state == GrampulseRetry.Gravity ? 85742772 : 44656491, CardLocation.SpellZone, 1);
        if (darkDoor) enemy.SpellZone[0] = Card(30606547, CardLocation.SpellZone, 1);
        if (wolf) Opponent(69247929, 0);
        if (state == GrampulseRetry.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
        }
        var penguin = Place(Penguin, CardLocation.MonsterZone, 1);
        if (!flipped) penguin.Position = (int)CardPosition.FaceDownDefence;
        else typeof(ClientCard).GetProperty("Attack").SetValue(penguin, 300);
        Place(Ash, CardLocation.Grave);
        Place(Ash, CardLocation.Hand);
        if (retry) Place(24224830, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        else Place(Ash, CardLocation.Hand, 1);
        var dragon = Place(Dragon, early ? CardLocation.Hand : CardLocation.MonsterZone, early ? 2 : 3);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        var menu = Menu();
        menu.CanBattlePhase = true;
        if (!early)
        {
            typeof(ClientCard).GetProperty("Attack").SetValue(dragon, 2200);
            Place(Penguin, CardLocation.Hand, 2);
            var trap = Place(Stealth, CardLocation.Hand, retry ? 1 : 3);
            if (state == GrampulseRetry.Set)
            {
                Move(trap, CardLocation.SpellZone);
                trap.Position = (int)CardPosition.FaceDownDefence;
            }
            else
            {
                menu.SpellSetableCards.Add(trap);
                menu.SpecialSummonableCards.Add(Bot.ExtraDeck.Single(c => c.Id == Lancer));
            }
            if (!flipped) menu.ReposableCards.Add(penguin);
        }
        gram.ActionIndex[2] = menu.ReposableCards.Count;
        menu.ReposableCards.Add(gram);
        Offer(menu, gram, 0, Grampulse * 16);
        if (flipped) Offer(menu, penguin, 1, Penguin * 16 + 1);
        string label = " at " + life + " LP, " + state + ", Dark Door " + darkDoor + ", Wolf " + wolf;
        var action = _ai.OnSelectIdleCmd(menu);
        bool activate = action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0;
        if (!clear)
        {
            Check(!activate && gram.OverlayCount == 1, "keep Grampulse's last material without a winning ally" + label);
            if (retry && !flipped && !wolf)
                Check(action.Action == MainPhaseAction.MainAction.Repos && menu.ReposableCards[action.Index] == penguin,
                    "flip Penguin before spending the last material" + label);
            return;
        }
        Check(activate, "clear the attack restriction for Dragon after Impermanence" + label);
        Chain(gram, Grampulse * 16);
        Check(Pick(HintMsg.RemoveXyz, warrior) == warrior, "detach the final Warrior from Grampulse" + label);
        gram.RawOverlays.Clear();
        Move(warrior, CardLocation.Grave);
        var targets = new[] { ocean, Bot.SpellZone[0], enemy.SpellZone[0], stop }.Where(c => c != null).ToArray();
        Check(Pick(HintMsg.Destroy, targets) == stop && !_ai.HaveSelectedCards(), "target only the opposing lock" + label);
        _duel.CurrentChainInfo[0].Targets.Add(stop);
        _duel.SolvingChainIndex = 1;
        enemy.SpellZone[stop.Sequence] = null;
        stop.Location = CardLocation.Grave;
        enemy.Graveyard.Add(stop);
        _ai.OnMove(stop, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        End();
        if (retry)
        {
            bool upgrade = life > (darkDoor ? 2200 : 2500);
            LancerChoice(gram, Bot.Hand.Single(c => c.Id == Stealth), upgrade, label, wrath);
            if (wolf)
                Check(enemy.LifePoints == life - 1200 && Bot.Graveyard.Any(c => c.Id == Grampulse)
                    && Bot.Graveyard.Contains(warrior) && Bot.Graveyard.Any(c => c.Id == Stealth),
                    "pay Warrior, transfer Grampulse, discard Stealth and detach Grampulse after 1200 damage" + label);
            if (upgrade) return;
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        if (flipped)
        {
            penguin.CanDirectAttack = true;
            battle.AttackableCards.Add(penguin);
        }
        dragon.ActionIndex[1] = battle.AttackableCards.Count;
        dragon.CanDirectAttack = true;
        battle.AttackableCards.Add(dragon);
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(gram.OverlayCount == 0 && attack.Action == BattlePhaseAction.BattleAction.Attack,
            "attack with an available ally while Grampulse cannot attack" + label);
        var lead = battle.AttackableCards[attack.Index];
        if (life > lead.Attack)
        {
            enemy.LifePoints -= lead.Attack;
            lead.Attacked = true;
            battle.AttackableCards.Remove(lead);
            _duel.Phase = DuelPhase.BattleStep;
            var last = battle.AttackableCards.Single();
            last.ActionIndex[1] = 0;
            Check(flipped && !darkDoor && enemy.LifePoints <= last.Attack
                && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
                "combine both direct attacks without discarding Stealth" + label);
        }
    }

    private void SpiderFinish(int life, int expected, bool reverse = false, int stop = 0, bool negate = false,
        bool offered = true, bool payment = false, int blocker = 21844576)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.Grave);
        var first = Place(Jelly, CardLocation.MonsterZone, 2);
        var second = Place(Jelly, CardLocation.MonsterZone, 1);
        second.IsSpecialSummoned = true;
        if (payment) Place(24224830, CardLocation.Hand);
        if (stop != 0) enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        var victim = blocker == 0 ? null : Opponent(blocker, 0);
        if (stop == 3136426) // Level Limit - Area B
        {
            first.Position = second.Position = (int)CardPosition.FaceUpDefence;
            if (victim != null && victim.Level >= 4) victim.Position = (int)CardPosition.FaceUpDefence;
        }
        var menu = Menu();
        menu.CanBattlePhase = true;
        var offers = Bot.ExtraDeck.Where(c => c.IsCode(Kragen, Spawn, Ark, Anemone) || (offered && c.Id == Spider)).ToList();
        if (reverse) offers.Reverse();
        foreach (var card in offers)
        {
            card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        string label = " against " + (victim == null ? "an open field" : victim.Name) + " at " + life
            + " LP, reversed " + reverse + ", stop " + stop + ", offered " + offered + ", Called " + payment
            + ", Imperm " + negate;
        var action = _ai.OnSelectIdleCmd(menu);
        if (expected == 0)
        {
            var phase = stop == 3136426 ? MainPhaseAction.MainAction.ToEndPhase : MainPhaseAction.MainAction.ToBattlePhase;
            Check(action.Action == phase && !_ai.HaveSelectedCards(), "keep the Jellyfish pair" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && offers[action.Index].Id == expected,
            "choose " + NamedCard.Get(expected).Name + label);
        if (expected != Spider) return;
        var pair = reverse ? new[] { second, first } : new[] { first, second };
        var chosen = _ai.OnSelectCard(pair, 2, 2, HintMsg.XyzMaterial, false);
        Check(chosen.Count == 2 && pair.All(chosen.Contains), "use both WATER materials" + label);
        _ai.CleanSelectMaterials();
        foreach (var card in pair) Move(card, CardLocation.Overlay);
        var spider = FieldExtra(Spider);
        typeof(ClientCard).GetProperty("Level").SetValue(spider, 0);
        typeof(ClientCard).GetProperty("Rank").SetValue(spider, 4);
        foreach (var card in pair)
        {
            spider.RawOverlays.Add(card.RawId);
            card.OwnTargets.Add(spider);
        }
        Check(_ai.OnSelectPosition(Spider, new[] { CardPosition.FaceUpDefence, CardPosition.FaceUpAttack })
            == CardPosition.FaceUpAttack, "summon Spider Shark in attack" + label);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        spider.ActionIndex[1] = 0;
        battle.AttackableCards.Add(spider);
        if (victim == null)
        {
            spider.CanDirectAttack = true;
            Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
                && _ai.OnSelectBattleDirectAttack() && spider.Attack >= life && spider.OverlayCount == 2,
                "finish directly with Spider Shark and both materials" + label);
            return;
        }
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && Pick(HintMsg.AttackTarget, victim) == victim, "attack the lone normal monster" + label);
        Bot.BattlingMonster = spider;
        enemy.BattlingMonster = victim;
        _ai.OnAttack();
        Check(_ai.OnSelectEffectYn(spider, reverse ? -1 : Spider * 16), "use the attack declaration trigger" + label);
        Chain(spider, Spider * 16);
        var cost = Pick(HintMsg.RemoveXyz, pair);
        Check(pair.Contains(cost) && !_ai.HaveSelectedCards(), "detach one offered material without targeting" + label);
        spider.RawOverlays.Remove(cost.RawId);
        Move(cost, CardLocation.Grave);
        if (negate)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            Check(spider.OverlayCount == 1 && Bot.Graveyard.Contains(cost) && !_ai.HaveSelectedCards(),
                "negation leaves Spider Shark's cost spent" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        typeof(ClientCard).GetProperty("Attack").SetValue(victim, Math.Max(0, victim.Attack - 1000));
        End();
        Check(spider.Attack - victim.Attack >= life, "finish after the ATK reduction" + label);
    }

    private void SpiderRevival()
    {
        var spider = FieldExtra(Spider);
        var jelly = Place(Jelly, CardLocation.Grave);
        var giga = Place(Giga, CardLocation.Grave);
        Move(spider, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(spider, Spider * 16 + 1), "use destroyed Spider Shark's recovery");
        Chain(spider, Spider * 16 + 1);
        Check(Pick(HintMsg.SpSummon, jelly, giga) == giga && !_ai.HaveSelectedCards(),
            "target the stronger offered ally when Spider Shark is destroyed");
        _duel.SolvingChainIndex = 1;
        Check(_ai.Executor.OnSelectCard(new[] { jelly }, 1, 1, HintMsg.SpSummon, false) == null,
            "do not retarget a lost Spider Shark revival on resolution");
    }

    private enum CodaBoard { Bog, Door, Imperm, NoLink, NoGrant, NoAlias, Spirit, LateSpirit, TwoBog, ThreeBog, Wrath }

    private void CodaFinish(int life, bool summon, CodaBoard board = CodaBoard.Bog, bool reverse = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Opponent(69247929, 0);
        var bog = enemy.SpellZone[0] = Card(95220856, CardLocation.SpellZone, 1);
        if (board == CodaBoard.Spirit || board == CodaBoard.Door)
            enemy.SpellZone[1] = Card(board == CodaBoard.Spirit ? 53239672 : 30606547, CardLocation.SpellZone, 1);
        if (board == CodaBoard.Imperm || board == CodaBoard.Wrath || board == CodaBoard.LateSpirit)
            enemy.SpellZone[1] = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        if (board == CodaBoard.TwoBog || board == CodaBoard.ThreeBog)
            enemy.SpellZone[1] = Card(95220856, CardLocation.SpellZone, 1);
        if (board == CodaBoard.ThreeBog) enemy.SpellZone[2] = Card(95220856, CardLocation.SpellZone, 1);
        if (enemy.SpellZone[1] != null) enemy.SpellZone[1].Sequence = 1;
        PenguinMaterials(false);
        var penguin = Bot.MonsterZone[0];
        var jelly = Bot.MonsterZone[1];
        var mega = Bot.MonsterZone[2];
        SpecialSummoned(penguin);
        SpecialSummoned(mega);
        var link = Bot.ExtraDeck.Single(c => c.Id == Codaedalus);
        link.ActionIndex[1] = 3;
        var menu = Menu();
        menu.CanBattlePhase = true;
        if (board != CodaBoard.NoLink) menu.SpecialSummonableCards.Add(link);
        string label = " at " + life + " LP with Mega after Ash, " + board + ", reversed " + reverse;
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check(action.Action != MainPhaseAction.MainAction.SpSummon && !_ai.HaveSelectedCards(),
                "retain the WATER monsters without a Codaedalus finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index == 3,
            "Link Summon Codaedalus through Bog" + label);
        var offers = reverse ? new[] { jelly, penguin, mega } : new[] { mega, penguin, jelly };
        var first = Pick(HintMsg.LinkMaterial, offers);
        var second = Pick(HintMsg.LinkMaterial, offers.Where(c => c != first).ToArray());
        Check((first == penguin && second == jelly) || (first == jelly && second == penguin),
            "use Penguin and Jellyfish while preserving Mega" + label);
        _ai.CleanSelectMaterials();
        Move(first, CardLocation.Grave);
        Move(second, CardLocation.Grave);
        Bot.ExtraDeck.Remove(link);
        Move(link, CardLocation.MonsterZone, reverse ? 5 : 6);
        link.IsSpecialSummoned = true;
        SpecialSummoned(link);
        if (board != CodaBoard.NoAlias) typeof(ClientCard).GetProperty("Alias").SetValue(link, 22702055);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, link, 2, Codaedalus * 16 + 2);
        if (board != CodaBoard.NoGrant) Offer(menu, mega, 4, Whale * 16);
        action = _ai.OnSelectIdleCmd(menu);
        if (board == CodaBoard.NoGrant)
        {
            Check(action.Action != MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
                "keep the Link when the grant is unavailable" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 4,
            "use the offered direct grant before paying Codaedalus" + label);
        Chain(mega, Whale * 16);
        if (board == CodaBoard.Imperm)
        {
            ThreatenBackrow(Imperm, mega, 1);
            _duel.SolvingChainIndex = 2;
            _duel.NegatedChainIndexList.Add(1);
            typeof(ClientCard).GetProperty("Disabled").SetValue(mega, 1);
            _ai.OnChainSolved(2);
        }
        End();
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, link, 2, Codaedalus * 16 + 2);
        action = _ai.OnSelectIdleCmd(menu);
        if (board == CodaBoard.Imperm)
        {
            Check(action.Action != MainPhaseAction.MainAction.Activate && !_ai.HaveSelectedCards(),
                "keep Codaedalus after the grant is negated" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2,
            "clear Bog after Mega resolves" + label);
        Chain(link, Codaedalus * 16 + 2);
        Check(Pick(HintMsg.ToGrave, link) == link, "pay the offered Umi from the Monster Zone" + label);
        Move(link, CardLocation.Grave);
        typeof(ClientCard).GetProperty("Alias").SetValue(link, 0);
        if (board == CodaBoard.Wrath || board == CodaBoard.LateSpirit)
        {
            enemy.SpellZone[1] = Card(board == CodaBoard.Wrath ? 49010598 : 53239672, CardLocation.SpellZone, 1);
            enemy.SpellZone[1].Sequence = 1;
            Chain(enemy.SpellZone[1]);
            _duel.SolvingChainIndex = 2;
            if (board == CodaBoard.Wrath) _duel.NegatedChainIndexList.Add(1);
            _ai.OnChainSolved(2);
            if (board == CodaBoard.Wrath)
            {
                FinishChain();
                Check(Bot.Graveyard.Contains(link) && enemy.SpellZone[0] == bog && !_ai.HaveSelectedCards(),
                    "keep the Link spent after Divine Wrath" + label);
                return;
            }
        }
        _duel.SolvingChainIndex = 1;
        var spells = enemy.GetSpells().ToList();
        if (reverse) spells.Reverse();
        var choice = _ai.OnSelectCard(spells, 1, 2, HintMsg.ToGrave, false);
        bool both = board == CodaBoard.TwoBog || board == CodaBoard.LateSpirit;
        Check(choice.Count == (both ? 2 : 1) && choice.Contains(bog) && (!both || choice.Contains(enemy.SpellZone[1]))
            && !_ai.HaveSelectedCards(), "send only the actual attack restrictions on resolution" + label);
        foreach (var card in choice)
        {
            enemy.SpellZone[card.Sequence] = null;
            card.Location = CardLocation.Grave;
            enemy.Graveyard.Add(card);
            _ai.OnMove(card, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        }
        End();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        mega.CanDirectAttack = true;
        battle.AttackableCards.Add(mega);
        Check(_ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack() && mega.Attack == 2550 && mega.Attack >= life,
            "take the single direct Mega attack after Umi leaves" + label);
    }

    private void AnemoneThrough(int life, int blocker, int expected, bool reverse = false, bool payment = false,
        int stop = 0, bool offered = true, bool negate = false)
    {
        if (blocker == 0)
            _duel.Fields[1].MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence)
                { Controller = 1 };
        else
            Opponent(blocker, 0).IsSpecialSummoned = blocker == 48202661; // Ancient Rules into Aitsu
        if (payment) Place(24224830, CardLocation.Hand);
        AnemoneFinish(life, expected, reverse: reverse, stop: stop, offered: offered, negate: negate);
    }

    private void AnemoneFinish(int life, int expected, bool kraken = false, bool reverse = false, int stop = 0,
        bool negate = false, bool offered = true)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.Grave);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 2);
        var partner = Place(kraken ? Kraken : Jelly, CardLocation.MonsterZone, 1);
        partner.IsSpecialSummoned = true;
        if (stop != 0) enemy.SpellZone[stop == 47355498 ? 5 : 0] = Card(stop, CardLocation.SpellZone, 1);
        var menu = Menu();
        menu.CanBattlePhase = true;
        var anemone = Bot.ExtraDeck.Single(c => c.Id == Anemone);
        var offers = Bot.ExtraDeck.Where(c => c.IsCode(Kragen, Spawn, Ark) || (offered && c == anemone)).ToList();
        if (reverse) offers.Reverse();
        foreach (var card in offers)
        {
            card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        string label = " at " + life + " LP with " + partner.Name + ", reversed " + reverse + ", stop " + stop
            + ", offered " + offered + ", Imperm " + negate;
        var blocker = enemy.MonsterZone[0];
        if (blocker != null) label += " against " + (blocker.Name ?? "a set monster") + ", Called " + Bot.HasInHand(24224830);
        var action = _ai.OnSelectIdleCmd(menu);
        if (expected == 0)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "keep both attackers without a live Anemone finish" + label);
            return;
        }
        if (expected != Anemone)
        {
            Check(action.Action == MainPhaseAction.MainAction.SpSummon && offers[action.Index].Id == expected,
                "prefer " + NamedCard.Get(expected).Name + " over Anemone" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && offers[action.Index] == anemone,
            "summon Coral Anemone for the extra damage" + label);
        var pair = reverse ? new[] { partner, jelly } : new[] { jelly, partner };
        var first = Pick(HintMsg.LinkMaterial, pair);
        var second = pair.Single(c => c != first);
        Check(Pick(HintMsg.LinkMaterial, second) == second, "use the two offered WATER materials" + label);
        _ai.CleanSelectMaterials();
        Move(first, CardLocation.Grave);
        Move(second, CardLocation.Grave);
        int zone = reverse ? 5 : 6;
        Check(_ai.OnSelectPlace(Anemone, 1, 1u << zone) == 1u << zone, "use the offered Extra Monster Zone" + label);
        Bot.ExtraDeck.Remove(anemone);
        Move(anemone, CardLocation.MonsterZone, zone);
        anemone.IsSpecialSummoned = true;
        typeof(ClientCard).GetProperty("LinkMarker").SetValue(anemone, anemone.Data.LinkMarker);
        menu = Menu();
        menu.CanBattlePhase = true;
        Offer(menu, anemone, 2, Anemone * 16);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2 && !_ai.HaveSelectedCards(),
            "activate Anemone without a queued revival" + label);
        Chain(anemone, Anemone * 16);
        var target = Pick(HintMsg.SpSummon, pair);
        Check(pair.Contains(target) && target.Id == Jelly && !_ai.HaveSelectedCards(),
            "target an actual Jellyfish material in the Graveyard" + label);
        _duel.CurrentChainInfo[0].Targets.Add(target);
        if (negate)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            Check(Bot.GetMonsterCount() == 1 && pair.All(Bot.Graveyard.Contains) && !_ai.HaveSelectedCards(),
                "negation leaves the materials spent and no pending revival" + label);
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(_ai.Executor.OnSelectCard(pair, 1, 1, HintMsg.SpSummon, false) == null,
            "Anemone never retargets on resolution" + label);
        var positions = new[] { CardPosition.FaceUpDefence, CardPosition.FaceUpAttack };
        int linked = zone == 5 ? 1 : 3;
        Check(anemone.GetLinkedZones() == 1 << linked && _ai.OnSelectPlace(Jelly, 1, 1u << linked) == 1u << linked
            && _ai.OnSelectPosition(Jelly, positions) == CardPosition.FaceUpAttack,
            "revive in attack under Anemone's downward arrow" + label);
        Bot.Graveyard.Remove(target);
        Move(target, CardLocation.MonsterZone, linked);
        target.IsSpecialSummoned = true;
        End();
        FinishAttacks(anemone, target, label);
    }

    private void FinishAttacks(ClientCard first, ClientCard second, string label, int remaining = 0)
    {
        var enemy = _duel.Fields[1];
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(first);
        battle.AttackableCards.Add(second);
        while (battle.AttackableCards.Count != 0)
        {
            foreach (var card in battle.AttackableCards)
            {
                card.CanDirectAttack = enemy.GetMonsterCount() == 0;
                card.ActionIndex[1] = battle.AttackableCards.IndexOf(card);
            }
            var attack = _ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack, "take the offered attack" + label);
            var attacker = battle.AttackableCards[attack.Index];
            var blocker = enemy.MonsterZone[0];
            if (blocker != null)
            {
                Check(attacker == first && attacker.Attack > blocker.Attack && Pick(HintMsg.AttackTarget, blocker) == blocker,
                    "clear the blocker with " + first.Name + label);
                enemy.LifePoints -= attacker.Attack - blocker.Attack;
                SendOpponentToGrave(blocker);
            }
            else
            {
                Check(_ai.OnSelectBattleDirectAttack(), "attack directly on the open field" + label);
                enemy.LifePoints -= attacker.Attack;
            }
            battle.AttackableCards.RemoveAt(attack.Index);
        }
        if (remaining > 0)
            Check(enemy.LifePoints == remaining, "leave " + remaining + " LP after both attacks" + label);
        else
            Check(enemy.LifePoints <= 0, "finish with " + first.Name + " and " + second.Name + label);
    }

    private enum LancerBoard
    {
        Clear, Kraken, Imperm, Swords, Steelcage, Roar, BogSpirit, Ally, UnknownRank, SharkOath, NoCost, NoLancer,
        Typhoon, TrapOnly, Barrier, BarrierDoor, Wrath, NoFortress, MissingTransfer
    }

    private void KragenFortress(int life, bool trade, bool transfer, LancerBoard board = LancerBoard.Clear, bool reverse = false)
    {
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        Place(81275309, CardLocation.Hand, 3);
        if (board == LancerBoard.NoFortress) Bot.ExtraDeck.Remove(Bot.ExtraDeck.SingleOrDefault(c => c.Id == Fortress));
        if (board == LancerBoard.Swords) enemy.SpellZone[0] = Card(72302403, CardLocation.SpellZone, 1);
        Chain(dragon);
        var ash = Card(Ash, CardLocation.Grave, 1);
        enemy.Graveyard.Add(ash);
        NegateFirstLink(ash);
        string label = " after Ash on Dragon at " + life + " LP, " + board + ", reversed " + reverse;
        RankFourOffer(trade ? Kragen : 0, reverse, (trade ? "take Kragen without a discard" : "keep Dragon and Giga")
            + label, dragon, giga, battle: true);
        if (!trade) return;
        var source = KragenAgainstNormal(dragon, giga, enemy.MonsterZone[0], board, label, reverse);
        FortressAfterKragen(source, transfer, board, life, label);
    }

    private void FortressAfterKragen(ClientCard source, bool transfer, LancerBoard board, int life, string label)
    {
        var enemy = _duel.Fields[1];
        var fortress = Bot.ExtraDeck.SingleOrDefault(c => c.Id == Fortress);
        var hand = Bot.Hand.ToArray();
        var menu = Menu();
        menu.CanBattlePhase = true;
        if (fortress != null && board != LancerBoard.MissingTransfer)
        {
            fortress.ActionIndex[1] = 0;
            menu.SpecialSummonableCards.Add(fortress);
        }
        var action = _ai.OnSelectIdleCmd(menu);
        if (!transfer)
        {
            Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
                "keep Kragen without a necessary and available Fortress finish" + label);
            if (board == LancerBoard.Imperm)
                Check(enemy.LifePoints == life && enemy.GetMonsterCount() == 1, "no burn through Impermanence" + label);
            if (board != LancerBoard.Clear) return;
        }
        else
        {
            Check(action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index] == fortress,
                "select Fortress over Rank 4 Kragen" + label);
            Check(Pick(HintMsg.XyzMaterial, source) == source, "transfer the offered Kragen" + label);
            _ai.CleanSelectMaterials();
            Check(!_ai.HaveSelectedCards() && Bot.Hand.SequenceEqual(hand) && Bot.Hand.All(c => c.IsMonster()),
                "keep every monster in hand through the transfer" + label);
            Move(source, CardLocation.Overlay);
            FieldExtra(Fortress);
            fortress.RawOverlays.AddRange(source.RawOverlays);
            source.RawOverlays.Clear();
            fortress.RawOverlays.Add(source.RawId);
            typeof(ClientCard).GetProperty("Attack").SetValue(fortress, Bot.SpellZone[5] == null ? 2500 : 2700);
            source = fortress;
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        source.CanDirectAttack = enemy.GetMonsterCount() == 0;
        battle.AttackableCards.Add(source);
        Check(source.OverlayCount == (transfer ? 3 : 2) && source.CanDirectAttack && source.Attack >= enemy.LifePoints
            && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack
            && _ai.OnSelectBattleDirectAttack(), "finish directly with " + source.Name + label);
    }

    private void KragenLockTransfer(int life, bool trade, bool summon, LancerBoard board = LancerBoard.Clear, bool reverse = false)
    {
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        ClientCard payment = null;
        if (board != LancerBoard.NoCost)
        {
            if (board != LancerBoard.TrapOnly) payment = Place(24224830, CardLocation.Hand, 3);
            var trap = Place(Stealth, CardLocation.Hand, Bot.Hand.Count);
            if (payment == null) payment = trap;
        }
        if (board == LancerBoard.NoLancer) Bot.ExtraDeck.Remove(Bot.ExtraDeck.Single(c => c.Id == Lancer));
        string label = " through Spirit Barrier at " + life + " LP, " + board + ", reversed " + reverse;
        if (board == LancerBoard.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
            RankFourOffer(0, reverse, "keep the lock while Roar prevents Lancer's attack" + label, battle: true);
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            label += " after Roar expires";
        }
        if (board == LancerBoard.Swords || board == LancerBoard.BogSpirit)
            enemy.SpellZone[1] = Card(board == LancerBoard.Swords ? 72302403 : 95220856, CardLocation.SpellZone, 1);
        if (board == LancerBoard.Steelcage) enemy.SpellZone[1] = Card(Steelcage, CardLocation.SpellZone, 1);
        RankFourOffer(trade ? Kragen : 0, reverse, (trade ? "take Kragen" : "keep the active lock") + label,
            dragon, giga, battle: true);
        if (!trade) return;
        var source = KragenAgainstNormal(dragon, giga, enemy.MonsterZone[0], board, label);
        LancerChoice(source, payment, summon, label);
    }

    private void KragenThroughImperm(int life, bool summon, LancerBoard after = LancerBoard.Clear, bool reverse = false)
    {
        KragenLockBoard(life, 69247929, 0);
        var enemy = _duel.Fields[1];
        var dragon = Bot.MonsterZone[0];
        var giga = Bot.MonsterZone[1];
        var wolf = enemy.MonsterZone[0];
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        Place(81275309, CardLocation.Hand, 3);
        Chain(dragon);
        _duel.SolvingChainIndex = 1;
        var payment = Place(Stealth, CardLocation.Hand, 4);
        End();
        string label = " after Impermanence on Kragen at " + life + " LP, " + after + ", reversed " + reverse;
        RankFourOffer(Kragen, reverse, "take Kragen before the interruption" + label, dragon, giga, battle: true);
        var source = KragenAgainstNormal(dragon, giga, wolf, LancerBoard.Imperm, label);
        Check(enemy.LifePoints == life && source.IsDisabled() && source.OverlayCount == 2
            && wolf.HasAttribute(CardAttribute.Earth) && wolf.Attack == 2000, "lose the WATER conversion and burn" + label);
        if (after == LancerBoard.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
        }
        LancerChoice(source, payment, summon, label, after == LancerBoard.Wrath);
    }

    private void SpawnFortress(int life, bool transfer, int stop = 0, bool reverse = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var wolf = Opponent(69247929, 2);
        if (stop != 0) enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        Place(SeaII, CardLocation.SpellZone);
        Place(Jelly, CardLocation.Grave);
        Place(Jelly, CardLocation.Grave);
        var kragen = FieldExtra(Kragen);
        Move(kragen, CardLocation.Grave);
        var pair = RecoverSpawns(kragen, 2).ToArray();
        foreach (var spawn in pair)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(spawn, 0);
            typeof(ClientCard).GetProperty("Rank").SetValue(spawn, 4);
        }
        _duel.Turn += 2;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var jelly = Place(Jelly, CardLocation.MonsterZone, 2);
        var fortress = Bot.ExtraDeck.Single(c => c.Id == Fortress);
        var menu = Menu();
        menu.CanBattlePhase = true;
        menu.SpecialSummonableCards.Add(fortress);
        var action = _ai.OnSelectIdleCmd(menu);
        string label = " with both Spawn and Jellyfish at " + life + " LP, stop " + stop;
        if (!transfer)
        {
            Check(action.Action != MainPhaseAction.MainAction.SpSummon && !_ai.HaveSelectedCards(),
                "keep both Spawn without a Fortress finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index] == fortress,
            "upgrade one Spawn before repositioning" + label);
        if (reverse) Array.Reverse(pair);
        var selected = Pick(HintMsg.XyzMaterial, pair);
        _ai.CleanSelectMaterials();
        var retained = pair.Single(c => c != selected);
        Check(pair.Contains(selected) && retained.OverlayCount == 1 && !_ai.HaveSelectedCards(),
            "spend just one of the two offered Spawn" + label);
        Move(selected, CardLocation.Overlay);
        FieldExtra(Fortress);
        fortress.RawOverlays.AddRange(selected.RawOverlays);
        selected.RawOverlays.Clear();
        fortress.RawOverlays.Add(selected.RawId);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(jelly);
        battle.AttackableCards.Add(retained);
        battle.AttackableCards.Add(fortress);
        for (int i = 0; i < battle.AttackableCards.Count; ++i)
            battle.AttackableCards[i].ActionIndex[1] = i;
        var hit = _ai.OnSelectBattleCmd(battle);
        Check(hit.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[hit.Index] == fortress
            && Pick(HintMsg.AttackTarget, wolf) == wolf, "lead with Fortress over Warwolf" + label);
        enemy.LifePoints -= fortress.Attack - wolf.Attack;
        SendOpponentToGrave(wolf);
        FinishAttacks(retained, jelly, label);
    }

    private void SpawnTransfer(int life, bool summon, LancerBoard board = LancerBoard.Clear)
    {
        // Start at Kragen's graveyard trigger after Divine Wrath. Both materials are available again.
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Opponent(69247929, 0);
        Place(Ocean, CardLocation.SpellZone, 5);
        Place(Sonar, CardLocation.Grave);
        Place(Dragon, CardLocation.Grave);
        Place(Giga, CardLocation.Grave);
        for (int i = 0; i < 3; ++i) Place(Ash, CardLocation.Hand, i);
        Place(81275309, CardLocation.Hand, 3);
        var payment = Place(Stealth, CardLocation.Hand, 4);
        var kragen = FieldExtra(Kragen);
        Move(kragen, CardLocation.Grave);
        var pair = RecoverSpawns(kragen, 2);
        foreach (var spawn in pair)
        {
            typeof(ClientCard).GetProperty("Level").SetValue(spawn, 0);
            typeof(ClientCard).GetProperty("Rank").SetValue(spawn, 4);
            typeof(ClientCard).GetProperty("Attack").SetValue(spawn, 2100);
        }
        if (board == LancerBoard.UnknownRank) typeof(ClientCard).GetProperty("Rank").SetValue(pair[1], 0);
        if (board == LancerBoard.Imperm) typeof(ClientCard).GetProperty("Disabled").SetValue(pair[1], 1);
        if (board == LancerBoard.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
        }
        string label = " with two Spawn at " + life + " LP, " + board;
        LancerChoice(pair[0], payment, summon, label, board == LancerBoard.Wrath);
        Check(Bot.MonsterZone[1] == pair[1] && pair[1].OverlayCount == 1 && Bot.Graveyard.Contains(kragen)
            && Bot.Hand.Contains(payment) == !summon, "preserve the other Spawn and check the discard" + label);
    }

    private void LancerFinish(int life, bool summon, LancerBoard board = LancerBoard.Clear, int remaining = 0,
        bool reverse = false)
    {
        _duel.Turn = 2;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var warwolf = Opponent(69247929, 2);
        var first = Place(Jelly, CardLocation.MonsterZone, 2);
        var second = Place(board == LancerBoard.Kraken ? Kraken : Jelly, CardLocation.MonsterZone, 1);
        second.IsSpecialSummoned = true;
        Place(Ocean, CardLocation.Grave);
        Place(board == LancerBoard.Kraken ? Ash : Jelly, CardLocation.Hand);
        Place(Ash, CardLocation.Hand, 1);
        Place(Ash, CardLocation.Hand, 2);
        var payment = board == LancerBoard.NoCost ? null : Place(24224830, CardLocation.Hand, 3);
        string label = " at " + life + " starting LP, " + board;
        // Double Summon lets the opponent put two normal monsters in attack.
        if (remaining != 0) label += " with " + Opponent(remaining, 1).Name + ", reversed " + reverse;
        if (board == LancerBoard.Swords || board == LancerBoard.BogSpirit)
            enemy.SpellZone[0] = Card(board == LancerBoard.Swords ? 72302403 : 95220856, CardLocation.SpellZone, 1);
        if (board == LancerBoard.Barrier || board == LancerBoard.BarrierDoor)
            enemy.SpellZone[0] = Card(53239672, CardLocation.SpellZone, 1);
        if (board == LancerBoard.BarrierDoor) enemy.SpellZone[1] = Card(30606547, CardLocation.SpellZone, 1);
        RankFourOffer(Kragen, reverse, "start with Kragen against Warwolf" + label, first, second, battle: true);
        var source = KragenAgainstNormal(first, second, warwolf, board, label, reverse);
        if (enemy.LifePoints <= 0)
        {
            Check(!summon && Bot.Hand.Contains(payment) && !_ai.HaveSelectedCards(), "burn alone finishes" + label);
            return;
        }
        if (board == LancerBoard.Ally) Move(Bot.Hand[0], CardLocation.MonsterZone, 1);
        if (board == LancerBoard.Roar)
        {
            Chain(Card(36361633, CardLocation.SpellZone, 1));
            End();
        }
        if (board == LancerBoard.SharkOath)
        {
            var shark = Bot.ExtraDeck.Single(c => c.Id == Shark);
            Bot.ExtraDeck.Remove(shark);
            Move(shark, CardLocation.MonsterZone, 1);
            Chain(shark, Shark * 16 + 1);
            _duel.CurrentChainInfo[0].Targets.Add(shark);
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            Move(shark, CardLocation.Grave);
        }
        LancerChoice(source, payment, summon, label, board == LancerBoard.Wrath);
    }

    private ClientCard KragenAgainstNormal(ClientCard first, ClientCard second, ClientCard blocker, LancerBoard board,
        string label, bool reverse = false)
    {
        var enemy = _duel.Fields[1];
        var ocean = Bot.SpellZone[5];
        Move(first, CardLocation.Overlay);
        Move(second, CardLocation.Overlay);
        var source = FieldExtra(Kragen);
        source.RawOverlays.Add(first.RawId);
        source.RawOverlays.Add(second.RawId);
        typeof(ClientCard).GetProperty("Level").SetValue(source, 0);
        if (board != LancerBoard.UnknownRank) typeof(ClientCard).GetProperty("Rank").SetValue(source, 4);
        var victims = enemy.GetFaceupMonsters().ToArray();
        if (reverse) Array.Reverse(victims);
        foreach (var victim in victims)
            typeof(ClientCard).GetProperty("Attribute").SetValue(victim, (int)CardAttribute.Water);
        if (ocean != null)
        {
            typeof(ClientCard).GetProperty("Attack").SetValue(source, 2100);
            typeof(ClientCard).GetProperty("Attack").SetValue(blocker, blocker.Data.Attack + 200);
        }
        Check(_ai.OnSelectChain(new[] { source }, new[] { Kragen * 16 }, new[] { false }) == 0,
            "accept Kragen's destruction before considering a transfer" + label);
        Chain(source, Kragen * 16);
        if (board == LancerBoard.Imperm)
        {
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
            typeof(ClientCard).GetProperty("Disabled").SetValue(source, 1);
            foreach (var victim in victims)
                typeof(ClientCard).GetProperty("Attribute").SetValue(victim, victim.Data.Attribute);
            typeof(ClientCard).GetProperty("Attack").SetValue(blocker, blocker.Data.Attack);
        }
        else
        {
            if (board == LancerBoard.Typhoon)
            {
                Chain(Card(5318639, CardLocation.SpellZone, 1));
                _duel.CurrentChainInfo[1].Targets.Add(ocean);
                _duel.SolvingChainIndex = 2;
                Move(ocean, CardLocation.Grave);
                typeof(ClientCard).GetProperty("Attack").SetValue(source, source.Data.Attack);
                typeof(ClientCard).GetProperty("Attack").SetValue(blocker, blocker.Data.Attack);
                _ai.OnChainSolved(2);
            }
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.Destroy, victims) == blocker, "destroy " + blocker.Name + " on resolution" + label);
            enemy.LifePoints -= blocker.Attack / 2;
            SendOpponentToGrave(blocker);
            End();
        }
        return source;
    }

    private void GrampulseUpgrade(int life, bool summon, int stop = 0)
    {
        _duel.Turn = 2;
        Bot.LifePoints = _duel.Fields[1].LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.Grave);
        Place(Ocean, CardLocation.Grave);
        Place(Jelly, CardLocation.Grave);
        var gram = FieldExtra(Grampulse);
        typeof(ClientCard).GetProperty("Level").SetValue(gram, 0);
        typeof(ClientCard).GetProperty("Rank").SetValue(gram, 3);
        gram.RawOverlays.Add(43797906);
        if (stop == 69247929) Opponent(stop, 0);
        else if (stop == 36361633)
        {
            Chain(Card(stop, CardLocation.SpellZone, 1));
            End();
        }
        else if (stop != 0) _duel.Fields[1].SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        LancerChoice(gram, Place(24224830, CardLocation.Hand), summon, " at " + life + " LP, stop " + stop);
    }

    private void LancerChoice(ClientCard source, ClientCard payment, bool summon, string label, bool wrath = false)
    {
        var enemy = _duel.Fields[1];
        var menu = Menu();
        menu.CanBattlePhase = true;
        var lancer = Bot.ExtraDeck.Single(c => c.Id == Lancer);
        int overlays = source.OverlayCount + 1;
        if (source.IsCode(Grampulse) && source.OverlayCount == 0)
        {
            menu.ReposableCards.Add(source);
            if (Bot.MonsterZone[1].IsFacedown())
                menu.ReposableCards.Add(Bot.MonsterZone[1]);
            else
                Offer(menu, Bot.MonsterZone[1], 0, Penguin * 16 + 1);
        }
        if (payment != null)
        {
            var fortress = Bot.ExtraDeck.SingleOrDefault(c => c.Id == Fortress);
            if (fortress != null && source.IsCode(Grampulse, Kragen, Spawn))
                menu.SpecialSummonableCards.Add(fortress);
            if (source.IsCode(Spawn))
                foreach (var link in Bot.ExtraDeck.Where(c => c.IsCode(Anemone, Codaedalus)))
                {
                    link.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                    menu.SpecialSummonableCards.Add(link);
                }
            lancer.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(lancer);
            foreach (var card in Bot.Hand.Where(c => c.HasType(CardType.Spell | CardType.Trap)))
                menu.SpellSetableCards.Add(card);
            if (payment.IsCode(24224830) && enemy.Graveyard.Any(c => c.IsMonster())) Offer(menu, payment, 0);
        }
        var action = _ai.OnSelectIdleCmd(menu);
        if (!summon)
        {
            Check(action.Action != MainPhaseAction.MainAction.SpSummon && !_ai.HaveSelectedCards(),
                "retain " + source.Name + " without a necessary and available Lancer finish" + label);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index] == lancer,
            "select Lancer before setting " + payment.Name + label);
        // GameBehavior suppresses cancellation on the first select_unselect pick.
        var costs = menu.SpellSetableCards.AsEnumerable().Reverse().ToArray();
        var materials = source.IsCode(Spawn) ? new[] { Bot.MonsterZone[1], source } : new[] { source };
        Check(Pick(HintMsg.XyzMaterial, materials) == source && Pick(HintMsg.Discard, costs) == payment,
            "overlay " + source.Name + " and discard " + payment.Name + label);
        _ai.CleanSelectMaterials();
        Check(!_ai.HaveSelectedCards(), "no extra choice queued at Lancer's summon" + label);
        Move(payment, CardLocation.Grave);
        Move(source, CardLocation.Overlay);
        lancer = FieldExtra(Lancer);
        if (Bot.SpellZone[5] != null && Bot.SpellZone[5].IsCode(Ocean))
            typeof(ClientCard).GetProperty("Attack").SetValue(lancer, 2700);
        lancer.RawOverlays.AddRange(source.RawOverlays);
        source.RawOverlays.Clear();
        lancer.RawOverlays.Add(source.RawId);
        var blocker = enemy.GetFaceupMonsters().SingleOrDefault();
        if (blocker != null)
        {
            typeof(ClientCard).GetProperty("Attribute").SetValue(blocker, blocker.Data.Attribute);
            typeof(ClientCard).GetProperty("Attack").SetValue(blocker, Math.Max(0, blocker.Attack - 500));
        }
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var attacker in Bot.GetFaceupMonsters().Where(c => c.IsAttack()))
        {
            attacker.CanDirectAttack = blocker == null;
            attacker.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(lancer.OverlayCount == overlays && attack.Action == BattlePhaseAction.BattleAction.Attack
            && battle.AttackableCards[attack.Index] == lancer, "attack with Lancer after the transfer" + label);
        if (blocker == null)
            Check(lancer.Attack >= enemy.LifePoints && _ai.OnSelectBattleDirectAttack(), "finish directly with Lancer" + label);
        else
        {
            Check(Pick(HintMsg.AttackTarget, blocker) == blocker && lancer.Attack > blocker.Attack,
                "attack the remaining monster" + label);
            // Spirit Barrier applies during the first damage calculation, before the blocker leaves.
            if (!enemy.HasInSpellZone(53239672, true, true)) enemy.LifePoints -= lancer.Attack - blocker.Attack;
            if (enemy.LifePoints > 0) LancerFollowUp(lancer, blocker, wrath, label);
        }
    }

    private void LancerFollowUp(ClientCard lancer, ClientCard blocker, bool wrath, string label)
    {
        var enemy = _duel.Fields[1];
        Bot.BattlingMonster = lancer;
        enemy.BattlingMonster = blocker;
        _ai.OnAttack();
        _duel.Phase = DuelPhase.Damage;
        SendOpponentToGrave(blocker);
        lancer.Attacked = true;
        Check(_ai.OnSelectEffectYn(lancer, wrath ? -1 : Lancer * 16 + 3) && !_ai.HaveSelectedCards(),
            "accept the offered follow-up after destroying the last blocker" + label);
        Chain(lancer, Lancer * 16 + 3);
        var materials = lancer.RawOverlays.Select(id => new ClientCard(id, CardLocation.Overlay, -1) { Controller = 0 })
            .Reverse().ToArray();
        foreach (var card in materials) card.OwnTargets.Add(lancer);
        var cost = Pick(HintMsg.RemoveXyz, materials);
        Check(materials.Contains(cost) && cost.OwnTargets.Contains(lancer) && !_ai.HaveSelectedCards()
            && (!materials.Any(c => c.Id == Jelly) || cost.Id == Jelly),
            "detach a transferred material, preferring Jellyfish when present" + label);
        lancer.RawOverlays.Remove(cost.RawId);
        Move(cost, CardLocation.Grave);
        if (wrath)
        {
            NegateFirstLink(Card(49010598, CardLocation.SpellZone, 1));
            Check(Bot.Graveyard.Contains(cost) && !_ai.HaveSelectedCards(),
                "negating the follow-up does not refund its cost" + label);
            return;
        }
        End();
        Check(lancer.OverlayCount == materials.Length - 1 && lancer.Attack >= enemy.LifePoints && enemy.GetMonsterCount() == 0,
            "the follow-up has enough direct damage after the detach" + label);
    }

    private enum SharkResult { NextTurn, Flip, Leave, Negated }

    private void SharkDirect(SharkResult result, bool ally)
    {
        var menu = SharkMenu(ally ? 2650 : 2200);
        Opponent(89631139, 0);
        var shark = FieldExtra(Shark);
        typeof(ClientCard).GetProperty("Attack").SetValue(shark, 2200);
        var target = ally ? Place(Giga, CardLocation.MonsterZone, 1) : shark;
        var whale = Place(Whale, CardLocation.MonsterZone, 2);
        whale.Position = (int)CardPosition.FaceUpDefence;
        foreach (var monster in Bot.GetFaceupMonsters().Where(c => c != shark))
        {
            typeof(ClientCard).GetProperty("Level").SetValue(monster, monster.Data.Level - 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(monster, monster.Data.Attack + 200);
        }
        typeof(ClientCard).GetProperty("Level").SetValue(Place(43797906, CardLocation.Hand), 3);
        // GameBehavior reconstructs each overlay candidate and records its host.
        var jelly = new ClientCard(Jelly, CardLocation.Overlay, -1) { Controller = 0 };
        var warrior = new ClientCard(43797906, CardLocation.Overlay, -1) { Controller = 0 };
        var costs = ally ? new[] { warrior, jelly } : new[] { jelly, warrior };
        foreach (var cost in costs)
        {
            shark.RawOverlays.Add(cost.RawId);
            cost.OwnTargets.Add(shark);
        }
        string label = " for " + target.Name + ", " + result;
        Check(!_ai.OnSelectEffectYn(shark, ally ? -1 : Shark * 16) && !_ai.HaveSelectedCards(),
            "decline optional attachment with two materials" + label);
        Offer(menu, shark, 4, Shark * 16 + 1);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 4 && !_ai.HaveSelectedCards(),
            "use Nightmare Shark's direct attack effect without queued targets" + label);
        Chain(shark, Shark * 16 + 1);
        Check(Pick(HintMsg.RemoveXyz, costs) == jelly, "detach Jellyfish from Nightmare Shark" + label);
        shark.RawOverlays.Remove(jelly.RawId);
        Move(jelly, CardLocation.Grave);
        var targets = Bot.GetFaceupMonsters().ToList();
        if (!ally) targets.Reverse();
        Check(Pick(HintMsg.Faceup, targets.ToArray()) == target && !_ai.HaveSelectedCards(),
            "choose the strongest attacking WATER over a stronger defense monster" + label);
        _duel.CurrentChainInfo[0].Targets.Add(target);
        if (result == SharkResult.Negated)
            NegateFirstLink(Card(Imperm, CardLocation.SpellZone, 1));
        else
            End();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        if (result == SharkResult.Negated)
        {
            Bot.BattlingMonster = target;
            Check(shark.OverlayCount == 1 && Bot.Graveyard.Contains(jelly) && !_ai.OnSelectBattleReplay(),
                "Impermanence leaves the material spent and grants no direct replay" + label);
            return;
        }
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        target.CanDirectAttack = true;
        target.ActionIndex[1] = 2;
        battle.AttackableCards.Add(target);
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 2 && _ai.OnSelectBattleDirectAttack(),
            "take the offered direct attack" + label);
        Bot.BattlingMonster = target;
        _ai.OnAttack();
        Opponent(89631139, 1);
        Check(_ai.OnSelectBattleReplay() && _ai.OnSelectBattleDirectAttack(),
            "keep the resolved direct attack through a replay with two larger defenders" + label);
        if (result == SharkResult.Leave)
        {
            Move(target, CardLocation.Removed);
            Move(target, CardLocation.MonsterZone, 1);
        }
        else if (result == SharkResult.Flip)
        {
            target.Position = (int)CardPosition.FaceDownDefence;
            _ai.OnPosChange(target, (int)CardPosition.FaceUpAttack, target.Position);
            target.Position = (int)CardPosition.FaceUpAttack;
            _ai.OnPosChange(target, (int)CardPosition.FaceDownDefence, target.Position);
        }
        else
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        Check(!_ai.OnSelectBattleReplay(), "retire Nightmare Shark's direct attack permission" + label);
    }

    private MainPhase SharkChoices(ClientCard dragon, ClientCard giga, bool reverse, bool bounced)
    {
        var menu = Menu();
        menu.CanBattlePhase = true;
        if (giga.Location == CardLocation.Hand)
        {
            menu.SummonableCards.Add(giga);
            menu.MonsterSetableCards.Add(giga);
        }
        else
        {
            var ranks = Bot.ExtraDeck.Where(c => c.IsCode(Ark, Kragen, Spawn)).ToList();
            if (!reverse) ranks.Reverse();
            foreach (var rank in ranks)
            {
                rank.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(rank);
            }
            if (!bounced) menu.ReposableCards.Add(giga);
        }
        dragon.ActionIndex[2] = menu.ReposableCards.Count;
        menu.ReposableCards.Add(dragon);
        foreach (var card in Bot.Hand.Where(c => c.IsCode(Stealth, 24224830)))
        {
            card.ActionIndex[4] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        return menu;
    }

    private void SharkLock(int life, int response, bool reverse = false)
    {
        _duel.Turn = 3;
        Bot.LifePoints = life + 1000;
        _duel.Fields[1].LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Opponent(89631139, 0).IsSpecialSummoned = true;
        Place(Ocean, CardLocation.SpellZone, 5);
        Place(Stealth, CardLocation.Hand);
        Place(24224830, CardLocation.Hand, 1);
        var giga = Place(Giga, CardLocation.MonsterZone, 2);
        var dragon = Place(Dragon, CardLocation.MonsterZone, 3);
        giga.IsSpecialSummoned = dragon.IsSpecialSummoned = true;
        var shark = Bot.ExtraDeck.Single(c => c.Id == Shark);
        Bot.ExtraDeck.Remove(shark);
        Move(shark, CardLocation.MonsterZone, 1);
        shark.IsSpecialSummoned = true;
        foreach (var body in Bot.GetFaceupMonsters())
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, body == shark ? 0 : 4);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
        }
        // Give and Take supplied the opponent's Warrior. Jellyfish was our other material.
        var jelly = new ClientCard(Jelly, CardLocation.Overlay, -1) { Controller = 0 };
        var warrior = new ClientCard(43797906, CardLocation.Overlay, -1) { Controller = 0 };
        foreach (var cost in new[] { warrior, jelly })
        {
            shark.RawOverlays.Add(cost.RawId);
            cost.OwnTargets.Add(shark);
        }
        string label = " after " + NamedCard.Get(response).Name + " at " + life + " LP, reversed " + reverse;
        var menu = SharkChoices(dragon, giga, reverse, false);
        Offer(menu, shark, 0, Shark * 16 + 1);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate, "use Shark to grant Giga a direct attack");
        Chain(shark, Shark * 16 + 1);
        Check(Pick(HintMsg.RemoveXyz, warrior, jelly) == jelly, "detach Jellyfish before the response");
        shark.RawOverlays.Remove(jelly.RawId);
        Move(jelly, CardLocation.Grave);
        Check(Pick(HintMsg.Faceup, dragon, shark, giga) == giga, "choose Giga for Shark's attack restriction");
        _duel.CurrentChainInfo[0].Targets.Add(giga);
        Chain(Card(response, CardLocation.SpellZone, 1));
        _duel.SolvingChainIndex = 2;
        bool bounced = response == 94192409;
        bool recall = response == 96404912;
        if (bounced)
        {
            _duel.CurrentChainInfo[1].Targets.Add(giga);
            Move(giga, CardLocation.Hand);
            Bot.Hand.Add(giga);
            giga.IsSpecialSummoned = false;
        }
        else
        {
            _duel.NegatedChainIndexList.Add(1);
            if (recall)
            {
                _ai.OnDraw(0);
                shark.RawOverlays.Clear();
                Move(shark, CardLocation.Grave);
            }
            else
            {
                _duel.CurrentChainInfo[1].Targets.Add(shark);
                typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 1);
            }
        }
        _ai.OnChainSolved(2);
        // Recall negates activation and skips Shark's solved callback. Impermanence disables only its effect.
        if (recall) FinishChain();
        else End();
        if (bounced)
        {
            menu = SharkChoices(dragon, giga, reverse, true);
            Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Summon, "redeploy Level 4 Giga" + label);
            Move(giga, CardLocation.MonsterZone, 2);
            _duel.LastSummonPlayer = 0;
            _duel.SummoningCards.Add(giga);
            _ai.OnSummoning();
            _duel.SummoningCards.Clear();
        }
        bool lethal = recall || life <= 1600;
        menu = SharkChoices(dragon, giga, reverse, bounced);
        var action = _ai.OnSelectIdleCmd(menu);
        if (lethal)
        {
            Check(action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index].Id == Kragen,
                "take a legal Kragen finish" + label);
            return;
        }
        Check((action.Action == MainPhaseAction.MainAction.SetSpell || action.Action == MainPhaseAction.MainAction.Repos
            || action.Action == MainPhaseAction.MainAction.ToBattlePhase) && !_ai.HaveSelectedCards(),
            "preserve the lock when a new Kragen cannot attack" + label);
        _duel.Turn += 2;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        typeof(ClientCard).GetProperty("Disabled").SetValue(shark, 0);
        RankFourOffer(Kragen, reverse, "allow the Kragen attack again on a fresh turn" + label, dragon, giga, battle: true);
    }

    private void SharkRecovery(bool book, bool recover, int life = 2650, int stop = 0)
    {
        _duel.Turn = 5;
        var enemy = _duel.Fields[1];
        Bot.LifePoints = life + 1000;
        enemy.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var blue = Opponent(89631139, 2);
        blue.IsSpecialSummoned = true;
        Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        foreach (int i in new[] { 1, 2, 3 })
            Place(i == 3 ? 24224830 : Imperm, CardLocation.SpellZone, i).Position = (int)CardPosition.FaceDownDefence;
        var ash = Place(Ash, CardLocation.Hand);
        var reef = Place(Reef, CardLocation.Hand, 1);
        var shark = Bot.ExtraDeck.Single(c => c.Id == Shark);
        Bot.ExtraDeck.Remove(shark);
        Move(shark, CardLocation.MonsterZone, 1);
        shark.RawOverlays.Add(43797906);
        typeof(ClientCard).GetProperty("Rank").SetValue(shark, 3);
        var giga = Place(Giga, CardLocation.MonsterZone, 2);
        var dragon = Place(Dragon, CardLocation.MonsterZone, 3);
        giga.Position = (int)(book ? CardPosition.FaceDownDefence : CardPosition.FaceUpDefence);
        dragon.Position = (int)CardPosition.FaceUpDefence;
        foreach (var body in Bot.GetFaceupMonsters())
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, body == shark ? 0 : 4);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
            typeof(ClientCard).GetProperty("Defense").SetValue(body, body.Data.Defense + 200);
        }
        if (stop == 36361633)
        {
            Chain(Card(stop, CardLocation.SpellZone, 1));
            End();
        }
        else if (stop != 0) enemy.SpellZone[0] = Card(stop, CardLocation.SpellZone, 1);
        string label = " after " + (book ? "Book of Moon" : "Impermanence") + " at " + life + " LP, stop " + stop;
        // After the Reef search the face-down Giga does not qualify as a Level 4 material.
        foreach (var target in new[] { giga, dragon })
        {
            var menu = Menu();
            menu.CanBattlePhase = true;
            menu.SummonableCards.Add(ash);
            menu.MonsterSetableCards.Add(ash);
            menu.SpellSetableCards.Add(reef);
            Offer(menu, shark, 0, Shark * 16 + 1);
            Offer(menu, trap, 1, Stealth * 16 + 1);
            foreach (var body in new[] { shark, giga, dragon }.Where(c => c == shark || c.IsDefense()))
            {
                body.ActionIndex[2] = menu.ReposableCards.Count;
                menu.ReposableCards.Add(body);
            }
            foreach (var rank in Bot.ExtraDeck.Where(c => c.Id == Lancer || (giga.IsFaceup() && c.IsCode(Ark, Kragen, Spawn)))
                .Reverse())
            {
                rank.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(rank);
            }
            var action = _ai.OnSelectIdleCmd(menu);
            if (!recover)
            {
                Check(action.Action != MainPhaseAction.MainAction.Repos || menu.ReposableCards[action.Index] != giga,
                    "do not prioritize a nonlethal Giga flip" + label);
                return;
            }
            Check(action.Action == MainPhaseAction.MainAction.Repos && menu.ReposableCards[action.Index] == target,
                "reposition " + target.Name + " before trading away the lock" + label);
            int previous = target.Position;
            target.Position = (int)CardPosition.FaceUpAttack;
            _ai.OnPosChange(target, previous, target.Position);
            typeof(ClientCard).GetProperty("Level").SetValue(target, 4);
            typeof(ClientCard).GetProperty("Attack").SetValue(target, target.Data.Attack + 200);
        }
        RankFourOffer(0, false, "preserve both recovered Level 4 attackers" + label, battle: true);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(giga);
        battle.AttackableCards.Add(dragon);
        dragon.ActionIndex[1] = 1;
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 1
            && Pick(HintMsg.AttackTarget, blue) == blue, "lead with Dragon against Blue-Eyes" + label);
        Bot.BattlingMonster = dragon;
        enemy.BattlingMonster = blue;
        _ai.OnAttack();
        _duel.Phase = DuelPhase.Damage;
        Chain(trap, Stealth * 16 + 2);
        _duel.SolvingChainIndex = 1;
        SendOpponentToGrave(blue);
        End();
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        dragon.Attacked = true;
        battle.AttackableCards.Remove(dragon);
        giga.CanDirectAttack = true;
        _duel.Phase = DuelPhase.BattleStep;
        Check(giga.Attack >= enemy.LifePoints && _ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
            "finish directly with Giga after Stealth destroys Blue-Eyes" + label);
    }

    private void DefensiveChoices()
    {
        Place(Ocean, CardLocation.SpellZone, 5);
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        var kraken = Place(Kraken, CardLocation.Hand);
        var boss = Card(89631139, CardLocation.MonsterZone, 1);
        _duel.Fields[1].MonsterZone[0] = boss;
        Check(!_ai.OnSelectEffectYn(kraken, Kraken * 16), "do not bounce the only Dragon for Kraken");
        var normal = Place(Giga, CardLocation.MonsterZone, 1);
        Check(_ai.OnSelectEffectYn(kraken, Kraken * 16), "accept Kraken with a spare Normal Monster");
        Chain(kraken, Kraken * 16);
        Check(Pick(HintMsg.ReturnToHand, dragon, normal) == normal, "Kraken preserves the lock");
        var unknown = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence) { Controller = 1 };
        Check(Pick(HintMsg.Destroy, unknown, boss) == boss, "choose public threat from offered targets");
        End();
        Chain(Card(Tachyon, CardLocation.SpellZone));
        Check(Pick(HintMsg.Confirm, Card(DarkArk, CardLocation.Extra), Card(Ark, CardLocation.Extra)).Id == Ark,
            "Rank 4 reveal with Dragon already present");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Kraken), Card(Jelly)).Id == Jelly, "choose the Rank 4 Jellyfish");
    }

    private ClientCard Opponent(int id, int slot, bool defense = false)
    {
        var card = Card(id, CardLocation.MonsterZone, 1);
        card.Sequence = slot;
        if (defense)
            card.Position = (int)CardPosition.FaceUpDefence;
        _duel.Fields[1].MonsterZone[slot] = card;
        return card;
    }

    private void SingleUmiReef(bool warrior, bool sea, bool negated)
    {
        _duel.Player = 1;
        _duel.Turn = warrior ? 3 : 6;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = warrior ? 5600 : 3000;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var umi = Place(sea ? SeaII : Ocean, CardLocation.SpellZone, sea ? 2 : 5);
        var reef = Place(Reef, CardLocation.SpellZone, 1);
        reef.Position = (int)CardPosition.FaceDownDefence;
        int choice;
        if (warrior)
        {
            var atlantis = Place(43797906, CardLocation.MonsterZone, 2);
            typeof(ClientCard).GetProperty("Attack").SetValue(atlantis, 2100);
            var called = Place(24224830, CardLocation.SpellZone, 3);
            called.Position = (int)CardPosition.FaceDownDefence;
            _duel.Fields[1].Graveyard.Add(Card(20001443, CardLocation.Grave, 1));
            Opponent(56495148, 0, true);
            Opponent(47710198, 1);
            Opponent(69248256, 2);
            Opponent(56495147, 3);
            choice = _ai.OnSelectChain(new[] { reef, called }, new[] { 0, 0 }, new[] { false, false }, 8);
        }
        else
        {
            Place(Stealth, CardLocation.SpellZone);
            Opponent(70636044, 0);
            Opponent(15291624, 1);
            Opponent(7894706, 2);
            Opponent(59138498, 3);
            Opponent(96345184, 4, true);
            choice = _ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, 8);
        }
        string label = " with " + NamedCard.Get(umi.Id).Name + (warrior ? " and Warrior" : " on an empty monster field");
        Check(choice == 0, "use the sole Umi for Reef before outnumbered defenders take damage" + label);
        reef.Position = (int)CardPosition.FaceUpAttack;
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, umi) == umi, "send the offered Umi as cost" + label);
        Move(umi, CardLocation.Grave);
        if (negated)
        {
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
            Check(Bot.Graveyard.Contains(umi) && !_ai.HaveSelectedCards(), "a stopped Reef leaves its cost paid and no queued summon");
            return;
        }
        _duel.SolvingChainIndex = 1;
        var whale = Card(Whale);
        var kraken = Card(Kraken);
        var normal = Card(Giga);
        var first = _ai.OnSelectCard(new[] { Card(Dragon), Card(Jelly), normal, kraken, whale }, 1, 1, HintMsg.SpSummon, false);
        var second = _ai.OnSelectCard(new[] { normal, Card(Dragon), kraken, Card(Jelly) }, 0, 1, HintMsg.SpSummon, true);
        Check(first.Single() == whale && second.Single() == kraken, "split Reef prompts choose Whale then Kraken" + label);
        Place(Whale, CardLocation.MonsterZone).Position = (int)CardPosition.FaceUpDefence;
        Place(Kraken, CardLocation.MonsterZone, 1).Position = (int)CardPosition.FaceUpDefence;
        Check(_ai.OnSelectYesNo(Reef * 16) && Pick(HintMsg.SpSummon, normal) == normal,
            "accept the separate offered Giga Gagagigo reinforcement" + label);
    }

    private void HoldReef(int keeper)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = keeper != 0 ? 2000 : 6001;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var reef = Place(Reef, CardLocation.SpellZone, 1);
        reef.Position = (int)CardPosition.FaceDownDefence;
        if (keeper != 0)
            Place(keeper, CardLocation.MonsterZone);
        if (keeper == Giga)
            Place(Stealth, CardLocation.SpellZone);
        Opponent(89631139, 0);
        // A WATER attacker can coexist with one non-WATER under Kairyu-Shin.
        Opponent(43793530, 1);
        Check(_ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, 8) == -1 && !_ai.HaveSelectedCards(),
            "hold the sole Umi without a new emergency or with a protected defender " + keeper);
    }

    private void LastBlocker(int life, bool duplicate, bool offered)
    {
        _duel.Turn = 9;
        Bot.LifePoints = life;
        _duel.Fields[1].LifePoints = 6400;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Opponent(93490857, 0, true);
        Opponent(56495148, 1, true);
        var boss = Opponent(96633955, 2);
        typeof(ClientCard).GetProperty("Attack").SetValue(boss, 3200);
        Place(81275309, CardLocation.Hand);
        var menu = Menu();
        menu.CanBattlePhase = true;
        for (int i = 0; i < (duplicate ? 2 : 1); ++i)
        {
            var ash = Place(Ash, CardLocation.Hand, i + 1);
            ash.ActionIndex[0] = ash.ActionIndex[3] = i;
            if (offered)
            {
                menu.SummonableCards.Add(ash);
                menu.MonsterSetableCards.Add(ash);
            }
        }
        var action = _ai.OnSelectIdleCmd(menu);
        bool needed = offered && life <= boss.Attack;
        Check((needed ? action.Action == MainPhaseAction.MainAction.SetMonster && action.Index >= 0
            && action.Index < menu.MonsterSetableCards.Count : action.Action == MainPhaseAction.MainAction.ToEndPhase)
            && !_ai.HaveSelectedCards(), "set an offered Ash only against visible lethal, LP " + life + ", offered " + offered);
    }

    private void LateReef(int timing, int life, bool direct, bool answer)
    {
        _duel.Player = 1;
        _duel.Turn = 8;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Stealth, CardLocation.SpellZone);
        Place(Ocean, CardLocation.SpellZone, 5);
        var reef = Place(Reef, CardLocation.SpellZone, 1);
        reef.Position = (int)CardPosition.FaceDownDefence;
        var enemy = Opponent(7894706, 0);
        // Opposing monsters do not get an Attacked flag from our battle menu.
        if (direct)
        {
            Bot.UnderAttack = true;
            _duel.Fields[1].BattlingMonster = enemy;
        }
        int choice = _ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, timing);
        Check(choice == (answer ? 0 : -1) && !_ai.HaveSelectedCards(),
            "spend Ocean during battle only for a live emergency, timing " + timing + ", LP " + life);
    }

    private void StealthIdentity(bool disabled)
    {
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.BattleStart;
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        var sea = Place(SeaII, CardLocation.SpellZone);
        Place(Stealth, CardLocation.SpellZone, 1);
        if (disabled)
            typeof(ClientCard).GetProperty("Disabled").SetValue(sea, 1);
        Opponent(89631139, 0);
        Bot.BattlingMonster = dragon;
        Check(_ai.OnSelectBattleReplay() == !disabled,
            "only live Sea Stealth II supports the printed-Level battle effect, disabled " + disabled);
    }

    private void ChengyingBattle(bool disabled, bool grave, bool alternative, bool direct, int obstacle = 0)
    {
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = 5250;
        var enemy = _duel.Fields[1];
        enemy.LifePoints = direct ? 1800 : 8000;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        Place(Stealth, CardLocation.SpellZone);
        var dragon = Place(Dragon, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Level").SetValue(dragon, 4);
        typeof(ClientCard).GetProperty("Attack").SetValue(dragon, disabled ? 2200 : 1800);
        var boss = Opponent(96633955, 2);
        typeof(ClientCard).GetProperty("Attack").SetValue(boss, disabled ? 3200 : 3600);
        if (disabled)
            typeof(ClientCard).GetProperty("Disabled").SetValue(boss, 1);
        if (grave)
            foreach (int id in new[] { Imperm, 55273560, 56495147, 20001443, 93490856 })
                enemy.Graveyard.Add(Card(id, CardLocation.Grave, 1));
        if (obstacle == Lancea)
        {
            Chain(Card(Lancea, CardLocation.Grave, 1), Lancea * 16 + 1);
            End();
        }
        else if (obstacle != 0)
            enemy.SpellZone[obstacle == IronWall ? 0 : 5] = Card(obstacle, CardLocation.SpellZone, 1);
        string state = " with replacement cost " + grave + ", disabled " + disabled + " and lock " + obstacle;
        if (alternative)
        {
            var token = Opponent(56495148, 1, true);
            var baronne = Opponent(84815190, 3);
            var choice = _ai.Executor.OnSelectAttackTarget(dragon, new[] { boss, baronne, token });
            Check(choice != null && Pick(HintMsg.AttackTarget, token, boss, baronne) == baronne,
                "use Sea Stealth Attack on the alternative without a destruction replacement");
        }
        else if (direct)
        {
            dragon.CanDirectAttack = true;
            Check(_ai.Executor.OnSelectAttackTarget(dragon, new[] { boss }) != null && _ai.OnSelectBattleDirectAttack(),
                "take an offered direct lethal past Chengying");
        }
        else
        {
            bool attack = disabled || !grave || obstacle != 0;
            Check((_ai.Executor.OnSelectAttackTarget(dragon, new[] { boss }) != null) == attack,
                "assess Chengying before attacking" + state);
            Bot.BattlingMonster = dragon;
            Check(_ai.OnSelectBattleReplay() == attack, "recheck Chengying at replay" + state);
        }
    }

    private void KeepKraken(bool otherDefender, bool pending)
    {
        _duel.Player = 1;
        _duel.Turn = 2;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = 8000;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone);
        var defender = otherDefender ? Place(Jelly, CardLocation.MonsterZone, 1) : kraken;
        _duel.Fields[1].BattlingMonster = Opponent(89631139, 0);
        Bot.BattlingMonster = defender;
        Bot.UnderAttack = true;
        if (pending)
        {
            Check(_ai.OnSelectEffectYn(kraken, Kraken * 16 + 1), "return Kraken to negate an opposing attack");
            Chain(kraken, Kraken * 16 + 1);
        }
        int choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, pending ? 0 : 4096);
        if (pending)
        {
            Check(choice == -1 && !_ai.HaveSelectedCards(), "keep the defender in place until Kraken returns, other defender " + otherDefender);
            End();
        }
        else
        {
            Check(choice == 0, "protect the losing defender when no Kraken return is pending");
            Chain(trap, Stealth * 16 + 1);
            Check(Pick(HintMsg.Remove, defender) == defender, "pay with the defender offered to Sea Stealth Attack");
        }
    }

    private void ProtectedBattle(int bossId, bool disabled, bool weaken, bool alternative)
    {
        _duel.Turn = 5;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = 5550;
        _duel.Fields[1].LifePoints = weaken ? 150 : 8000;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        Place(Stealth, CardLocation.SpellZone);
        var attacker = Place(weaken || bossId == 55410871 ? Giga : 81275309, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(attacker, attacker.Attack + 200);
        typeof(ClientCard).GetProperty("Level").SetValue(attacker, attacker.Level - 1);
        var boss = Opponent(bossId, 0);
        if (disabled)
            typeof(ClientCard).GetProperty("Disabled").SetValue(boss, 1);
        if (weaken)
            typeof(ClientCard).GetProperty("Attack").SetValue(boss, 2500);
        if (alternative)
        {
            var other = Opponent(89631139, 1);
            Check(_ai.Executor.OnSelectAttackTarget(attacker, new[] { boss, other }) != null
                && Pick(HintMsg.AttackTarget, boss, other) == other,
                "prefer the unprotected defender to " + boss.Name);
            return;
        }
        bool attack = disabled || weaken;
        Check((_ai.Executor.OnSelectAttackTarget(attacker, new[] { boss }) != null) == attack,
            "compare real battle power against " + boss.Name + ", disabled " + disabled + ", weakened " + weaken);
        Bot.BattlingMonster = attacker;
        Check(_ai.OnSelectBattleReplay() == attack,
            "reassess " + boss.Name + " on replay, disabled " + disabled + ", weakened " + weaken);
    }

    private void ContestedKraken(bool targetKraken, bool otherDefender)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = 7300;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 1);
        typeof(ClientCard).GetProperty("Attack").SetValue(jelly, 1600);
        var enemy = Opponent(7894706, 0);
        _duel.Fields[1].BattlingMonster = enemy;
        Bot.BattlingMonster = otherDefender ? jelly : kraken;
        Bot.UnderAttack = true;
        Chain(kraken, Kraken * 16 + 1);
        Chain(enemy, 7894706 * 16);
        var target = targetKraken ? kraken : jelly;
        _duel.CurrentChainInfo[1].Targets.Add(target);
        _duel.ChainTargets.Add(target);
        var choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 0);
        if (targetKraken && otherDefender)
        {
            Check(choice == 0, "protect a different losing defender if Chaotic Phantasmal targets the pending Kraken");
            Chain(trap, Stealth * 16 + 1);
            Check(Pick(HintMsg.Remove, kraken, jelly) == jelly, "banish the threatened Jellyfish instead of the returning Kraken");
        }
        else
            Check(choice == -1 && !_ai.HaveSelectedCards(), "hold Stealth without a distinct defender to save, target Kraken " + targetKraken);
    }

    private void ReefThreshold(int lp, int defenders, bool two, bool expected)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = lp;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var reef = Place(Reef, CardLocation.SpellZone, 1);
        reef.Position = (int)CardPosition.FaceDownDefence;
        if (two)
            Place(SeaII, CardLocation.SpellZone, 2);
        for (int i = 0; i < defenders; i++)
        {
            var warrior = Place(43797906, CardLocation.MonsterZone, i);
            typeof(ClientCard).GetProperty("Attack").SetValue(warrior, 2100);
            typeof(ClientCard).GetProperty("Defense").SetValue(warrior, 1400);
            typeof(ClientCard).GetProperty("Level").SetValue(warrior, 3);
        }
        Opponent(89631139, 0);
        Opponent(89631139, 1);
        int choice = _ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, 8);
        string label = "LP " + lp + " Warrior count " + defenders + " two Umi " + two
            + " projected battle damage " + (6000 - defenders * 2100)
            + " Reef index " + choice + " expected " + (expected ? 0 : -1);
        Check(choice == (expected ? 0 : -1), label);
    }

    private void ThreatenBackrow(int id, ClientCard target, int slot)
    {
        var enemy = _duel.Fields[1];
        var threat = Card(id, CardLocation.SpellZone, 1);
        threat.Sequence = slot;
        enemy.SpellZone[slot] = threat;
        Chain(threat);
        if (id == Cyclone) enemy.LifePoints -= 1000;
        if (id == 4178474) enemy.Graveyard.Add(Card(Ash, CardLocation.Grave, 1));
        _duel.CurrentChainInfo.Last().Targets.Add(target);
        _duel.ChainTargets.Add(target);
    }

    private void BackrowResponse(int cycloneTarget, int breakTarget, bool reefOffered = false, bool reverse = false)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = breakTarget == 0 ? 3000 : 8000;
        _duel.Fields[1].LifePoints = 8000;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Opponent(89631139, 0);
        var warrior = Place(43797906, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(warrior, 2100);
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var offers = new List<ClientCard> { trap };
        var descs = new List<int> { Stealth * 16 + 1 };
        ClientCard reef = null, sea = null;
        if (reefOffered)
        {
            reef = Place(Reef, CardLocation.SpellZone, 1);
            reef.Position = (int)CardPosition.FaceDownDefence;
            offers.Insert(reverse ? 0 : 1, reef);
            descs.Insert(reverse ? 0 : 1, 0);
            if (reverse) sea = Place(SeaII, CardLocation.SpellZone, 2);
        }
        var destroy = breakTarget == Ocean ? ocean : trap;
        if (reverse && breakTarget != 0) ThreatenBackrow(4178474, destroy, 1);
        if (cycloneTarget != 0) ThreatenBackrow(Cyclone, cycloneTarget == Ocean ? ocean : trap, 0);
        if (!reverse && breakTarget != 0) ThreatenBackrow(4178474, destroy, 1);
        int choice = _ai.OnSelectChain(offers, descs, offers.Select(c => false).ToArray(), 0);
        string label = " with Cyclone on " + cycloneTarget + ", Break on " + breakTarget + ", reversed " + reverse;
        if (breakTarget != 0 && breakTarget != cycloneTarget)
        {
            Check(choice == offers.IndexOf(trap), "protect a distinct destruction target" + label);
            Chain(trap, Stealth * 16 + 1);
            Check(Pick(HintMsg.Remove, warrior) == warrior, "pay with the offered Warrior" + label);
        }
        else if (reefOffered)
        {
            Check(choice == offers.IndexOf(reef), "use Reef before Cyclone banishes Ocean" + label);
            reef.Position = (int)CardPosition.FaceUpAttack;
            Chain(reef);
            var payments = sea == null ? new[] { ocean } : new[] { sea, ocean };
            Check(Pick(HintMsg.ToGrave, payments) == ocean && !_ai.HaveSelectedCards(),
                "send the targeted Ocean and retain the blocker" + label);
        }
        else
            Check(choice == -1 && !_ai.HaveSelectedCards(), "hold Stealth against banishment" + label);
    }

    private void PendingSeaII(int cycloneTarget)
    {
        // The observed Turn 5 activation offered Reef and Stealth's banish.
        // Only Ocean was payable before Sea Stealth II acquired the Umi name.
        _duel.Turn = 5;
        Bot.LifePoints = 8000;
        _duel.Fields[1].LifePoints = 3150;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Penguin, CardLocation.Hand);
        Place(Penguin, CardLocation.Hand, 1);
        Place(Tachyon, CardLocation.Grave);
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        Place(Imperm, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        var reef = Place(Reef, CardLocation.SpellZone, 2);
        reef.Position = (int)CardPosition.FaceDownDefence;
        var giga = Place(Giga, CardLocation.MonsterZone, 1);
        var dragon = Place(Dragon, CardLocation.MonsterZone, 2);
        foreach (var monster in new[] { giga, dragon })
        {
            typeof(ClientCard).GetProperty("Attack").SetValue(monster, monster.Data.Attack + 200);
            typeof(ClientCard).GetProperty("Level").SetValue(monster, 4);
        }
        var sea = Place(SeaII, CardLocation.Hand, 2);
        Move(sea, CardLocation.SpellZone, 3);
        Chain(sea);
        if (cycloneTarget != 0)
            ThreatenBackrow(Cyclone, cycloneTarget == Ocean ? ocean : sea, 0);
        var offers = new[] { reef, trap };
        var descs = new[] { 0, Stealth * 16 + 1 };
        var forced = new[] { false, false };
        int choice = _ai.OnSelectChain(offers, descs, forced, 0);
        if (cycloneTarget == Ocean)
        {
            Check(choice == 0, "chain Reef when Cyclone threatens the already active Ocean");
            reef.Position = (int)CardPosition.FaceUpAttack;
            Chain(reef);
            Check(Pick(HintMsg.ToGrave, ocean) == ocean, "pay with the only legal targeted Ocean");
            return;
        }
        Check(choice == -1 && !_ai.HaveSelectedCards(), "wait for Sea Stealth II to resolve before paying Reef");
        if (cycloneTarget == SeaII)
        {
            _duel.SolvingChainIndex = 2;
            Move(sea, CardLocation.Removed);
            Bot.Banished.Add(sea);
            _ai.OnChainSolved(2);
        }
        End();
        _duel.ChainTargets.Clear();
        choice = _ai.OnSelectChain(offers, descs, forced, 0);
        if (cycloneTarget == SeaII)
        {
            Check(choice == -1 && !_ai.HaveSelectedCards(), "keep the lone Ocean after Cyclone removes the pending copy");
            return;
        }
        Check(choice == 0, "accept Reef on a fresh offer after Sea Stealth II resolves");
        reef.Position = (int)CardPosition.FaceUpAttack;
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, ocean, sea) == sea, "pay with resolved Sea Stealth II to retain Ocean's bonus");
    }

    private void BreakDuringKraken(int targetId, bool spare = true, bool reverse = false, bool negated = false,
        int life = 5600, bool second = false, bool covered = false)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = second ? DuelPhase.BattleStep : DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone);
        var warrior = spare ? Place(43797906, CardLocation.MonsterZone, 1) : null;
        var blocker = covered ? Place(Jelly, CardLocation.MonsterZone, 2) : null;
        if (blocker != null) blocker.Position = (int)CardPosition.FaceUpDefence;
        foreach (var monster in Bot.GetFaceupMonsters())
        {
            typeof(ClientCard).GetProperty("Attack").SetValue(monster, monster.Data.Attack + 200);
            typeof(ClientCard).GetProperty("Level").SetValue(monster, monster.Data.Level - 1);
        }
        _duel.Fields[1].BattlingMonster = Opponent(89631139, 0);
        var next = second ? Opponent(89631139, 1) : null;
        Bot.BattlingMonster = warrior ?? kraken;
        Bot.UnderAttack = true;
        ClientCard target = warrior;
        if (targetId == Ocean) target = ocean;
        if (targetId == Stealth) target = trap;
        if (targetId == Imperm)
        {
            target = Place(Imperm, CardLocation.SpellZone, 1);
            target.Position = (int)CardPosition.FaceDownDefence;
        }
        if (targetId == SeaII)
        {
            target = Card(SeaII, CardLocation.SpellZone, 1);
            target.Sequence = 1;
            _duel.Fields[1].SpellZone[1] = target;
        }
        Check(_ai.OnSelectEffectYn(kraken, Kraken * 16 + 1), "offer Kraken's attack negate before Raigeki Break");
        Chain(kraken, Kraken * 16 + 1);
        var removal = Card(4178474, CardLocation.SpellZone, 1);
        _duel.Fields[1].SpellZone[0] = removal;
        Chain(removal);
        _duel.Fields[1].Graveyard.Add(Card(Ash, CardLocation.Grave, 1));
        _duel.CurrentChainInfo[1].Targets.Add(target);
        _duel.ChainTargets.Add(target);
        // A defensive snapshot check only. No mid-resolution offer is assumed.
        if (negated) _duel.NegatedChainIndexList.Add(2);
        int choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 0);
        string label = " against Break targeting " + target.Name + ", spare " + spare + ", negated " + negated
            + ", LP " + life + ", second attacker " + second + ", covered " + covered;
        if (!spare || negated || target.Controller != 0 || target.IsFacedown())
        {
            Check(choice == -1 && !_ai.HaveSelectedCards(), "hold Stealth and preserve the pending Kraken" + label);
            return;
        }
        if (next != null && life <= 3000 && !covered && (target == ocean || target == trap))
        {
            Check(choice == -1 && !_ai.HaveSelectedCards(), "keep the last blocker when a direct hit would be lethal" + label);
            _duel.SolvingChainIndex = 2;
            Move(target, CardLocation.Grave);
            if (target == ocean) typeof(ClientCard).GetProperty("Attack").SetValue(warrior, warrior.Data.Attack);
            _ai.OnChainSolved(2);
            _duel.SolvingChainIndex = 1;
            Move(kraken, CardLocation.Hand);
            Bot.Hand.Add(kraken);
            End();
            int remaining = life - (next.Attack - warrior.Attack);
            Check(Bot.GetMonsterCount() == 1 && Bot.MonsterZone[1] == warrior && Bot.Hand.Contains(kraken)
                && remaining == life - (target == ocean ? 1100 : 900) && remaining > 0,
                "Warrior absorbs the second attack with " + remaining + " LP left" + label);
            return;
        }
        Check(choice == 0, "protect the threatened card while Kraken negates the attack" + label);
        Chain(trap, Stealth * 16 + 1);
        var payment = covered ? new[] { blocker, kraken, warrior }
            : reverse ? new[] { warrior, kraken } : new[] { kraken, warrior };
        Check(Pick(HintMsg.Remove, payment) == warrior && !_ai.HaveSelectedCards(),
            "banish Warrior and keep Kraken for its return" + label);
    }

    private void SpecialSummoned(ClientCard monster)
    {
        _duel.SummoningCards.Add(monster);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
    }

    private void FifthSummon(bool keepJelly, int partner)
    {
        _duel.Turn = 9;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var enemy = Opponent(Giga, 0);
        var penguin = Place(Penguin, CardLocation.MonsterZone);
        SpecialSummoned(penguin);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 1);
        _duel.LastSummonPlayer = 0;
        _duel.SummoningCards.Add(jelly);
        _ai.OnSummoning();
        _duel.SummoningCards.Clear();
        var body = Place(partner, CardLocation.Hand);
        Chain(jelly, Jelly * 16);
        Place(Ocean, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        Move(body, CardLocation.MonsterZone, 2);
        SpecialSummoned(body);
        End();
        var sonar = Place(Sonar, CardLocation.SpellZone);
        Chain(sonar);
        _duel.SolvingChainIndex = 1;
        var kraken = Place(Kraken, CardLocation.Hand);
        SpecialSummoned(Place(Giga, CardLocation.MonsterZone, 3));
        End();
        Move(sonar, CardLocation.Grave);
        // Kraken is the fifth summon. Its return and destruction finish before Nibiru can activate.
        Chain(kraken, Kraken * 16);
        _duel.SolvingChainIndex = 1;
        Move(kraken, CardLocation.MonsterZone, 4);
        SpecialSummoned(kraken);
        var returned = keepJelly ? penguin : jelly;
        Move(returned, CardLocation.Hand);
        Bot.Hand.Add(returned);
        _duel.Fields[1].MonsterZone[0] = null;
        enemy.Location = CardLocation.Grave;
        _duel.Fields[1].Graveyard.Add(enemy);
        End();
    }

    private void NibiruResponse(bool keepJelly, bool reverse, int partner = Dragon)
    {
        const int nibiru = 27204311;
        var trap = Place(Stealth, CardLocation.SpellZone, 1);
        FifthSummon(keepJelly, partner);
        var desc = Stealth * 16 + 1;
        Check(_ai.OnSelectChain(new[] { trap }, new[] { desc }, new[] { false }, 0) == -1,
            "five summons alone do not justify a Stealth payment");
        Chain(Card(nibiru, CardLocation.Hand, 1), nibiru * 16);
        if (keepJelly)
        {
            var jelly = Bot.MonsterZone[1];
            var offers = reverse ? new[] { jelly, trap } : new[] { trap, jelly };
            int choice = _ai.OnSelectChain(offers, offers.Select(c => c.Id * 16 + 1).ToArray(), new[] { false, false }, 0);
            Check(choice == Array.IndexOf(offers, jelly), "prefer the live Jellyfish negate to banishing a WATER");
            Chain(jelly, Jelly * 16 + 1);
            Check(_ai.OnSelectChain(new[] { trap }, new[] { desc }, new[] { false }, 0) == -1
                && !_ai.HaveSelectedCards(), "hold Stealth while Jellyfish answers Nibiru");
            _duel.SolvingChainIndex = 2;
            _duel.NegatedChainIndexList.Add(1);
            Check(_ai.OnSelectYesNo(Jelly * 16 + 2), "take the offered Jellyfish boost after negating Nibiru");
            _ai.OnChainSolved(2);
            End();
            Check(_ai.OnSelectChain(new[] { trap }, new[] { desc }, new[] { false }, 0) == -1,
                "retire the Nibiru response after the chain");
            return;
        }
        Check(_ai.OnSelectChain(new[] { trap }, new[] { desc }, new[] { false }, 0) == 0,
            "use Stealth to save a WATER when Jellyfish has returned to hand");
        Chain(trap, desc);
        var cards = Bot.GetFaceupMonsters().ToArray();
        if (reverse) Array.Reverse(cards);
        var saved = Pick(HintMsg.Remove, cards);
        Check(saved == Bot.MonsterZone[2] && !_ai.HaveSelectedCards(),
            "banish the threatened " + NamedCard.Get(partner).Name + " before Nibiru releases the field");
        Move(saved, CardLocation.Removed);
        Bot.Banished.Add(saved);
        _duel.SolvingChainIndex = 2;
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        foreach (var other in Bot.GetFaceupMonsters().ToArray()) Move(other, CardLocation.Grave);
        End();
        Check(Bot.Banished.Contains(saved) && !Bot.Graveyard.Contains(saved) && !_ai.HaveSelectedCards(),
            "the saved card stays outside Nibiru's release group");
    }

    private void DelayReefForNibiru(bool keepJelly, bool imperm = false, bool ash = false)
    {
        var sea = Place(SeaII, CardLocation.SpellZone, 1);
        var reef = Place(Reef, CardLocation.SpellZone, 2);
        reef.Position = (int)CardPosition.FaceDownDefence;
        FifthSummon(keepJelly, keepJelly ? Whale : Dragon);
        var ocean = Bot.SpellZone[5];
        var rock = Card(27204311, CardLocation.Hand, 1);
        Chain(rock, rock.Id * 16);
        if (keepJelly)
        {
            var jelly = Bot.MonsterZone[1];
            Check(_ai.OnSelectChain(new[] { reef, jelly }, new[] { 0, Jelly * 16 + 1 }, new[] { false, false }, 0) == 1,
                "use Jellyfish before committing Reef to the Nibiru chain");
            Chain(jelly, Jelly * 16 + 1);
            if (imperm)
            {
                var negate = Card(Imperm, CardLocation.SpellZone, 1);
                _duel.Fields[1].SpellZone[0] = negate;
                Chain(negate);
                _duel.CurrentChainInfo[2].Targets.Add(jelly);
                _duel.ChainTargets.Add(jelly);
            }
        }
        string label = " with Jellyfish " + keepJelly + ", Imperm " + imperm + ", Ash " + ash;
        Check(_ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, 0) == -1
            && !_ai.HaveSelectedCards(), "hold Reef until Nibiru resolves" + label);
        if (imperm)
        {
            _duel.SolvingChainIndex = 3;
            typeof(ClientCard).GetProperty("Disabled").SetValue(Bot.MonsterZone[1], 1);
            _duel.NegatedChainIndexList.Add(2);
            _ai.OnChainSolved(3);
        }
        bool stopped = keepJelly && !imperm;
        if (keepJelly)
        {
            _duel.SolvingChainIndex = 2;
            if (stopped) _duel.NegatedChainIndexList.Add(1);
            _ai.OnChainSolved(2);
        }
        if (!stopped)
        {
            _duel.SolvingChainIndex = 1;
            var released = Bot.GetFaceupMonsters().ToArray();
            foreach (var other in released) Move(other, CardLocation.Grave);
            rock.Location = CardLocation.MonsterZone;
            _duel.Fields[1].MonsterZone[0] = rock;
            var token = Card(27204312, CardLocation.MonsterZone);
            typeof(ClientCard).GetProperty("Attack").SetValue(token, released.Sum(c => c.Data.Attack));
            typeof(ClientCard).GetProperty("Defense").SetValue(token, released.Sum(c => c.Data.Defense));
            Bot.MonsterZone[0] = token;
        }
        End();
        _duel.ChainTargets.Clear();
        Check(_ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, 0) == 0,
            "accept the fresh Reef offer after the chain" + label);
        reef.Position = (int)CardPosition.FaceUpAttack;
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, ocean, sea) == sea, "pay Sea Stealth II and keep Ocean" + label);
        Move(sea, CardLocation.Grave);
        if (ash)
        {
            NegateFirstLink(Card(Ash, CardLocation.Grave, 1));
            Check(Bot.Graveyard.Contains(sea) && Bot.GetMonsterCount() == 1 && !_ai.HaveSelectedCards(),
                "Ash stops delayed Reef after payment, leaving only the token");
            return;
        }
        _duel.SolvingChainIndex = 1;
        var dragon = Card(Dragon);
        var replacement = Card(Jelly);
        Check(Pick(HintMsg.SpSummon, replacement, dragon) == dragon, "restore Dragon in the first open slot" + label);
        if (!stopped)
        {
            var offers = keepJelly ? new[] { replacement } : new[] { Card(Whale), replacement };
            Check(_ai.OnSelectCard(offers, 0, 1, HintMsg.SpSummon, true).Single() == replacement,
                "add Jellyfish on the second Reef prompt" + label);
        }
    }

    private void ProtectNibiruNegate(int answer = Imperm, int graveTarget = Jelly, bool negated = false)
    {
        const int called = 24224830, crow = 24508238;
        var trap = Place(Stealth, CardLocation.SpellZone, 1);
        var reef = Place(Reef, CardLocation.SpellZone, 2);
        reef.Position = (int)CardPosition.FaceDownDefence;
        Place(SeaII, CardLocation.SpellZone, 3);
        FifthSummon(true, Dragon);
        var jelly = Bot.MonsterZone[1];
        var target = answer == Imperm ? jelly : Place(graveTarget, CardLocation.Grave);
        if (graveTarget != Jelly) Place(Jelly, CardLocation.Grave);
        Chain(Card(27204311, CardLocation.Hand, 1), 27204311 * 16);
        Chain(jelly, Jelly * 16 + 1);
        var reply = Card(answer, answer == crow ? CardLocation.Hand : CardLocation.SpellZone, 1);
        if (answer != crow) _duel.Fields[1].SpellZone[0] = reply;
        Chain(reply);
        if (answer == crow)
        {
            reply.Location = CardLocation.Grave;
            _duel.Fields[1].Graveyard.Add(reply);
        }
        _duel.CurrentChainInfo[2].Targets.Add(target);
        _duel.ChainTargets.Add(target);
        // A negated link is a snapshot control, not an offer during resolution.
        if (negated) _duel.NegatedChainIndexList.Add(3);
        int choice = _ai.OnSelectChain(new[] { reef, trap }, new[] { 0, Stealth * 16 + 1 }, new[] { false, false }, 0);
        if (negated || answer == crow || graveTarget != Jelly)
        {
            Check(choice == -1 && !_ai.HaveSelectedCards(), "keep the Jellyfish negate through " + reply.Name
                + " targeting " + target.Name + ", negated " + negated);
            return;
        }
        Check(choice == 1, "chain Stealth to " + reply.Name + " threatening the pending Jellyfish negate");
        Chain(trap, Stealth * 16 + 1);
        var dragon = Bot.MonsterZone[2];
        var saved = Pick(HintMsg.Remove, Bot.MonsterZone[3], jelly, Bot.MonsterZone[4], dragon);
        Check(saved == (answer == called ? dragon : jelly), answer == called
            ? "save Kairyu-Shin when Called by the Grave will negate Jellyfish by name"
            : "banish the targeted Jellyfish so its negate can stop Nibiru");
    }

    private void RepeatedAttack(int attackerId, int life, bool protect, bool current = false, bool disabled = false,
        int defender = 0)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStep;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone);
        var warrior = Place(43797906, CardLocation.MonsterZone, 1);
        typeof(ClientCard).GetProperty("Attack").SetValue(warrior, warrior.Data.Attack + 200);
        var blocker = defender == 0 ? null : Place(defender, CardLocation.MonsterZone, 2);
        if (blocker != null)
        {
            blocker.Position = (int)(defender == Jelly ? CardPosition.FaceUpDefence : CardPosition.FaceDownDefence);
            if (blocker.IsFaceup()) typeof(ClientCard).GetProperty("Defense").SetValue(blocker, blocker.Data.Defense + 200);
        }
        var repeated = Opponent(attackerId, current ? 0 : 1);
        if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(repeated, 1);
        _duel.Fields[1].BattlingMonster = current ? repeated : Opponent(89631139, 0);
        Bot.BattlingMonster = warrior;
        Bot.UnderAttack = true;
        Chain(kraken, Kraken * 16 + 1);
        ThreatenBackrow(4178474, ocean, 0);
        int choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 0);
        string label = " against " + repeated.Name + " at " + life + " LP, current " + current
            + ", disabled " + disabled + ", retained defender " + defender;
        Check(choice == (protect ? 0 : -1) && !_ai.HaveSelectedCards(),
            "count remaining attacks after Kraken stops the first strike" + label);
        if (!protect) return;
        Chain(trap, Stealth * 16 + 1);
        var payments = defender == Jelly ? new[] { blocker, kraken, warrior } : new[] { kraken, warrior };
        Check(Pick(HintMsg.Remove, payments) == warrior, "protect Ocean without spending Kraken" + label);
    }

    private void OjamaTrio()
    {
        OjamaTokens(29843092, 3);
    }

    private void OjamaTokens(int firstId, int count)
    {
        // Duo and Trio give LIGHT tokens. Destruction burns the previous controller for 300.
        for (int i = 0; i < count; ++i)
        {
            var token = Card(firstId + i, CardLocation.MonsterZone, 1);
            token.Controller = 0;
            token.Position = (int)CardPosition.FaceUpDefence;
            token.Sequence = i + 2;
            Bot.MonsterZone[token.Sequence] = token;
        }
    }

    private void PiercingAttack(int attackerId, int life, int payment, bool disabled = false, bool current = false)
    {
        const int spear = 31553716, marauder = 40225398, darkWitch = 35565537, celticGuardian = 91152256;
        bool trio = attackerId == spear || attackerId == marauder;
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStep;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone);
        var warrior = Place(43797906, CardLocation.MonsterZone, 1);
        typeof(ClientCard).GetProperty("Attack").SetValue(warrior, warrior.Data.Attack + 200);
        if (trio)
            OjamaTrio();
        else
        {
            var jelly = Place(Jelly, CardLocation.MonsterZone, 2);
            jelly.Position = (int)CardPosition.FaceUpDefence;
            typeof(ClientCard).GetProperty("Defense").SetValue(jelly, jelly.Data.Defense + 200);
        }
        var next = Opponent(attackerId, current ? 0 : 1);
        var first = current ? next : Opponent(attackerId == marauder ? celticGuardian : trio ? darkWitch : 89631139, 0);
        if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(next, 1);
        _duel.Fields[1].BattlingMonster = first;
        Bot.BattlingMonster = trio ? Bot.MonsterZone[2] : warrior;
        Bot.UnderAttack = true;
        Chain(kraken, Kraken * 16 + 1);
        ThreatenBackrow(4178474, trio ? trap : ocean, 0);
        int choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 0);
        string label = " against " + next.Name + " at " + life + " LP, disabled " + disabled + ", current " + current;
        Check(choice == (payment == 0 ? -1 : 0) && !_ai.HaveSelectedCards(), "assess the remaining piercing attack" + label);
        if (payment != 0)
        {
            Chain(trap, Stealth * 16 + 1);
            var offers = trio ? new[] { kraken, warrior } : new[] { warrior, Bot.MonsterZone[2], kraken };
            Check(Pick(HintMsg.Remove, offers).Id == payment, "preserve a surviving defender" + label);
            return;
        }
        if (!trio) return;
        _duel.SolvingChainIndex = 2;
        Move(trap, CardLocation.Grave);
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        Move(kraken, CardLocation.Hand);
        Bot.Hand.Add(kraken);
        End();
        _duel.ChainTargets.Clear();
        Bot.BattlingMonster = _duel.Fields[1].BattlingMonster = null;
        Bot.UnderAttack = false;
        Check(_ai.OnSelectEffectYn(kraken, Kraken * 16), "retain Warrior to enable Kraken's hand effect" + label);
        Chain(kraken, Kraken * 16);
        Check(Pick(HintMsg.ReturnToHand, warrior) == warrior && Pick(HintMsg.Destroy, first, next) == next,
            "return Warrior to remove " + next.Name + " before the next attack");
    }

    private enum AttackHistory { Spent, SecondCopy, NextTurn, Revived, Replay }

    private void SpentAttack(AttackHistory history)
    {
        const int wyvern = 17663375, mataza = 22609617;
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = 600;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var kraken = Place(Kraken, CardLocation.MonsterZone);
        var warrior = Place(43797906, CardLocation.MonsterZone, 1);
        OjamaTrio();
        var enemy = _duel.Fields[1];
        var first = Opponent(history == AttackHistory.Replay ? mataza : wyvern, 0);
        var blueEyes = Opponent(89631139, 1);
        if (history == AttackHistory.SecondCopy) Opponent(wyvern, 2);
        enemy.BattlingMonster = first;
        Bot.BattlingMonster = Bot.MonsterZone[2];
        Bot.UnderAttack = true;
        _ai.OnAttack();
        // Wyvern prevents a monster response. Only the trap is offered here.
        Check(_ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 4096) == -1,
            "hold Stealth while the first attacker battles an Ojama Token, " + history);
        if (history == AttackHistory.Replay)
        {
            // Compulsory Evacuation Device removes the target. Replaying into another token
            // still uses only one of Mataza's two attacks.
            var bounce = enemy.SpellZone[1] = Card(94192409, CardLocation.SpellZone, 1);
            Chain(bounce);
            _duel.CurrentChainInfo[0].Targets.Add(Bot.BattlingMonster);
            _duel.SolvingChainIndex = 1;
            Move(Bot.BattlingMonster, (CardLocation)0);
            End();
            Bot.BattlingMonster = Bot.MonsterZone[3];
            _ai.OnAttack();
            Check(_ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 0) == -1,
                "hold Stealth through the replay against another token");
        }
        Bot.UnderAttack = false;
        Move(Bot.BattlingMonster, (CardLocation)0);
        Bot.LifePoints -= 300;
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        if (history == AttackHistory.NextTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (history == AttackHistory.Revived)
        {
            enemy.MonsterZone[0] = null;
            first.Location = CardLocation.Grave;
            enemy.Graveyard.Add(first);
            _ai.OnMove(first, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
            enemy.Graveyard.Remove(first);
            first.Location = CardLocation.MonsterZone;
            enemy.MonsterZone[0] = first;
            _ai.OnMove(first, 1, (int)CardLocation.Grave, 1, (int)CardLocation.MonsterZone);
        }
        enemy.BattlingMonster = blueEyes;
        Bot.BattlingMonster = Bot.MonsterZone[4];
        Bot.UnderAttack = true;
        _ai.OnAttack();
        Check(_ai.OnSelectEffectYn(kraken, Kraken * 16 + 1), "return Kraken against Blue-Eyes, " + history);
        Chain(kraken, Kraken * 16 + 1);
        ThreatenBackrow(4178474, ocean, 0);
        int choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, 0);
        Check(choice == (history == AttackHistory.Spent ? 0 : -1) && !_ai.HaveSelectedCards(),
            "shield Ocean only when no remaining attack can burn the last 300 LP, " + history);
        if (choice != 0) return;
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, kraken, warrior) == warrior, "save Ocean after Wyvern's only attack");
    }

    private void WarriorReplay(int threat, int life, bool save, bool disabled = false, bool typhoon = false)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var warrior = Place(43797906, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(warrior, warrior.Data.Attack + 200);
        if (threat == 55410871) OjamaTrio();
        var attacker = Opponent(threat, 0);
        if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(attacker, 1);
        _duel.Fields[1].BattlingMonster = attacker;
        Bot.BattlingMonster = warrior;
        Bot.UnderAttack = true;
        _ai.OnAttack();
        if (typhoon) ThreatenBackrow(5318639, trap, 0);
        int choice = _ai.OnSelectChain(new[] { trap }, new[] { Stealth * 16 + 1 }, new[] { false }, typhoon ? 0 : 4096);
        string label = " against " + attacker.Name + " at " + life + " LP, disabled " + disabled;
        string action = !typhoon ? "compare the Warrior hit with a replay" : save
            ? "protect Stealth from Typhoon when the replay is safe" : "decline a lethal replay to protect Stealth from Typhoon";
        Check(choice == (save ? 0 : -1) && !_ai.HaveSelectedCards(), action + label);
        if (!save) return;
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, warrior) == warrior, "banish the threatened Warrior" + label);
    }

    private void TwinShield(int life, int payment, bool reverse)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var warrior = Place(43797906, CardLocation.MonsterZone);
        var jelly = Place(Jelly, CardLocation.MonsterZone, 1);
        foreach (var body in new[] { warrior, jelly })
        {
            typeof(ClientCard).GetProperty("Level").SetValue(body, 3);
            typeof(ClientCard).GetProperty("Attack").SetValue(body, body.Data.Attack + 200);
        }
        var trap = Place(Stealth, CardLocation.SpellZone);
        var called = Place(24224830, CardLocation.SpellZone, 1);
        called.Position = (int)CardPosition.FaceDownDefence;
        _duel.Fields[1].Graveyard.Add(Card(70095154, CardLocation.Grave, 1));
        _duel.Fields[1].BattlingMonster = Opponent(74157028, 0);
        Bot.BattlingMonster = warrior;
        Bot.UnderAttack = true;
        _ai.OnAttack();
        ThreatenBackrow(4178474, trap, 0);
        var cards = reverse ? new[] { called, trap } : new[] { trap, called };
        int choice = _ai.OnSelectChain(cards, cards.Select(c => c == trap ? Stealth * 16 + 1 : 0).ToArray(),
            new[] { false, false }, 0);
        string label = " against Cyber Twin at " + life + " LP, reversed " + reverse;
        // Hold both for 700 + 1200. Removing Jelly leaves 700 + 2800, removing Warrior leaves 1200 + 2800.
        Check(choice == (payment == 0 ? -1 : Array.IndexOf(cards, trap)) && !_ai.HaveSelectedCards(),
            (payment == 0 ? "decline Stealth when either WATER payment is lethal" : "shield Stealth from Raigeki Break") + label);
        if (payment == 0) return;
        Chain(trap, Stealth * 16 + 1);
        var costs = reverse ? new[] { jelly, warrior } : new[] { warrior, jelly };
        var expected = payment == Jelly ? jelly : warrior;
        Check(Pick(HintMsg.Remove, costs) == expected && !_ai.HaveSelectedCards(),
            (payment == Jelly ? "banish Jellyfish to avoid a lethal Warrior replay" : "save Warrior when both payments are safe") + label);
    }

    private void TwinDeclaration(bool replay, bool reverse, bool battleHint = false)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = 1800;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        var warrior = Place(43797906, CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(warrior, 2100);
        var trap = Place(Stealth, CardLocation.SpellZone);
        var called = Place(24224830, CardLocation.SpellZone, 1);
        called.Position = (int)CardPosition.FaceDownDefence;
        OjamaTokens(14470846, 2);
        var enemy = _duel.Fields[1];
        enemy.Graveyard.Add(Card(70095154, CardLocation.Grave, 1));
        var twin = Opponent(74157028, 0);
        var cards = reverse ? new[] { called, trap } : new[] { trap, called };
        var descriptions = cards.Select(c => c == trap ? Stealth * 16 + 1 : 0).ToArray();
        var forced = new[] { false, false };
        string label = " against Cyber Twin, replay " + replay + ", reversed " + reverse + ", battle hint " + battleHint;
        enemy.BattlingMonster = twin;
        Bot.BattlingMonster = Bot.MonsterZone[2];
        Bot.UnderAttack = true;
        _ai.OnAttack();
        Check(_ai.OnSelectChain(cards, descriptions, forced, 4096) == -1 && !_ai.HaveSelectedCards(),
            "hold Stealth on the first token" + label);
        if (replay)
        {
            // Offerings to the Doomed destroys the token before damage. Even if a
            // battle hint clears UnderAttack, the token leaves during resolution.
            var spell = enemy.SpellZone[0] = Card(19230407, CardLocation.SpellZone, 1);
            Chain(spell);
            _duel.CurrentChainInfo[0].Targets.Add(Bot.BattlingMonster);
            _duel.SolvingChainIndex = 1;
            if (battleHint) Bot.UnderAttack = false;
        }
        else
            Bot.UnderAttack = false; // MSG_BATTLE, before the destroyed defender leaves.
        Move(Bot.BattlingMonster, (CardLocation)0);
        Bot.LifePoints -= 300;
        if (replay)
        {
            End();
            var spell = enemy.SpellZone[0];
            enemy.SpellZone[0] = null;
            spell.Location = CardLocation.Grave;
            enemy.Graveyard.Add(spell);
            _ai.OnMove(spell, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        }
        else
            Bot.BattlingMonster = enemy.BattlingMonster = null; // No intervening executor prompt.

        enemy.BattlingMonster = twin;
        Bot.BattlingMonster = warrior;
        Bot.UnderAttack = true;
        _ai.OnAttack();
        int choice = _ai.OnSelectChain(cards, descriptions, forced, replay ? 0 : 4096);
        // At 1500 LP a single token hit costs 300. On a replay another 2800 direct follows.
        Check(choice == (replay ? -1 : Array.IndexOf(cards, trap)) && !_ai.HaveSelectedCards(),
            (replay ? "keep Warrior to prevent lethal on a target switch" : "save Warrior on the true second declaration") + label);
        if (replay) return;
        Chain(trap, Stealth * 16 + 1);
        Check(Pick(HintMsg.Remove, warrior) == warrior && !_ai.HaveSelectedCards(),
            "pay with the offered Warrior once" + label);
        Move(warrior, CardLocation.Removed);
        End();
        // Twin declines the replay. Warrior returns at the End Phase.
        Bot.BattlingMonster = enemy.BattlingMonster = null;
        Bot.UnderAttack = false;
        Move(warrior, CardLocation.MonsterZone);
        _duel.Turn += 2;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        enemy.BattlingMonster = twin;
        Bot.BattlingMonster = warrior;
        Bot.UnderAttack = true;
        _ai.OnAttack();
        Check(_ai.OnSelectChain(cards, descriptions, forced, 4096) == -1 && !_ai.HaveSelectedCards(),
            "respect both attacks again next turn" + label);
    }

    private void BattleRemoval(bool whale, int life, bool removeMarauder, int firstId = 89631139,
        bool reverse = false, bool grave = false, bool omitMarauder = false)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Ocean, CardLocation.SpellZone, 5);
        OjamaTrio();
        var enemy = _duel.Fields[1];
        var first = Opponent(firstId, 0);
        var marauder = Opponent(40225398, 1);
        if (firstId == 96633955) typeof(ClientCard).GetProperty("Attack").SetValue(first, first.Data.Attack + 200);
        if (grave) enemy.Graveyard.Add(Card(Ash, CardLocation.Grave, 1));
        if (whale)
        {
            var source = Place(Whale, CardLocation.MonsterZone);
            typeof(ClientCard).GetProperty("Attack").SetValue(source, source.Data.Attack + 200);
            Check(_ai.OnSelectChain(new[] { source }, new[] { Whale * 16 + 1 }, new[] { false }, 8) == 0,
                "use Whale before either attacker moves");
            Chain(source, Whale * 16 + 1);
        }
        else
        {
            var source = Place(Kraken, CardLocation.MonsterZone);
            var warrior = Place(43797906, CardLocation.MonsterZone, 1);
            enemy.BattlingMonster = first;
            Bot.BattlingMonster = Bot.MonsterZone[2];
            Bot.UnderAttack = true;
            _ai.OnAttack();
            Chain(source, Kraken * 16 + 1);
            _duel.SolvingChainIndex = 1;
            Move(source, CardLocation.Hand);
            Bot.Hand.Add(source);
            End();
            Bot.BattlingMonster = enemy.BattlingMonster = null;
            Bot.UnderAttack = false;
            Check(_ai.OnSelectEffectYn(source, Kraken * 16), "use Kraken from hand after stopping the first attack");
            Chain(source, Kraken * 16);
            Check(Pick(HintMsg.ReturnToHand, warrior) == warrior, "return Warrior to destroy an opposing monster");
        }
        var offers = omitMarauder ? new[] { first } : new[] { first, marauder };
        if (reverse) Array.Reverse(offers);
        Check(Pick(HintMsg.Destroy, offers) == (removeMarauder ? marauder : first),
            "choose an offered removal target with " + (whale ? "Whale" : "Kraken") + " at " + life
            + " LP, first " + first.Name + ", grave " + grave + ", reversed " + reverse + ", omitted " + omitMarauder);
    }

    private void TwinSwordBattle(int life, bool spend, int defense, int attack = 0, bool disabled = false)
    {
        _duel.Player = 1;
        _duel.Turn = 4;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var marauder = Opponent(40225398, 0);
        if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(marauder, 1);
        var ocean = Place(Ocean, CardLocation.SpellZone, 5);
        var reef = Place(Reef, CardLocation.SpellZone);
        reef.Position = (int)CardPosition.FaceDownDefence;
        for (int i = 0; i < attack + defense; ++i)
        {
            var penguin = Place(Penguin, CardLocation.MonsterZone, i);
            if (i >= attack) penguin.Position = (int)CardPosition.FaceUpDefence;
            typeof(ClientCard).GetProperty("Defense").SetValue(penguin, penguin.Data.Defense + 200);
            typeof(ClientCard).GetProperty("Attack").SetValue(penguin, penguin.Data.Attack + 200);
        }
        string label = " against Twin-Sword Marauder at " + life + " LP, defense " + defense
            + ", attack " + attack + ", disabled " + disabled;
        int choice = _ai.OnSelectChain(new[] { reef }, new[] { 0 }, new[] { false }, 8);
        Check(choice == (spend ? 0 : -1) && !_ai.HaveSelectedCards(), "assess the conditional second attack" + label);
        if (!spend) return;
        reef.Position = (int)CardPosition.FaceUpAttack;
        Chain(reef);
        Check(Pick(HintMsg.ToGrave, ocean) == ocean, "pay the only Ocean for Reef" + label);
        Move(ocean, CardLocation.Grave);
        if (attack + defense != 2) return;
        // After Ocean leaves, Marauder can still deal 1500 twice through the two Penguins.
        foreach (var penguin in Bot.GetMonsters())
        {
            typeof(ClientCard).GetProperty("Defense").SetValue(penguin, penguin.Data.Defense);
            typeof(ClientCard).GetProperty("Attack").SetValue(penguin, penguin.Data.Attack);
        }
        _duel.SolvingChainIndex = 1;
        var whale = Card(Whale);
        var kraken = Card(Kraken);
        var normal = Card(Giga);
        var offers = new[] { Card(Dragon), kraken, normal, Card(Jelly), whale };
        if (attack > 0) Array.Reverse(offers);
        Check(Pick(HintMsg.SpSummon, offers) == whale, "choose Whale to stop piercing after paying Ocean" + label);
        var second = _ai.OnSelectCard(offers.Where(c => c != whale).ToArray(), 0, 1, HintMsg.SpSummon, true);
        Check(second.Single() == kraken, "take Kraken as the second Reef defender" + label);
        whale = Place(Whale, CardLocation.MonsterZone, 2);
        whale.Position = Place(Kraken, CardLocation.MonsterZone, 3).Position = (int)CardPosition.FaceUpDefence;
        Check(_ai.OnSelectYesNo(Reef * 16) && Pick(HintMsg.SpSummon, normal) == normal,
            "accept the separate normal WATER reinforcement" + label);
        Place(Giga, CardLocation.MonsterZone, 4);
        End();
        Move(reef, CardLocation.Grave);
        Check(_ai.OnSelectChain(new[] { whale }, new[] { Whale * 16 + 1 }, new[] { false }, 0) == 0,
            "use Whale before the first attack" + label);
        Chain(whale, Whale * 16 + 1);
        Check(Pick(HintMsg.Destroy, marauder) == marauder, "remove the piercing attacker" + label);
    }

    private void BattleStartPressure(int threat, int life, bool reef, bool expected, bool disabled = false, bool covered = false)
    {
        _duel.Player = 1;
        _duel.Turn = 2;
        _duel.Phase = DuelPhase.BattleStart;
        Bot.LifePoints = life;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var attacker = Opponent(threat, 0);
        if (disabled) typeof(ClientCard).GetProperty("Disabled").SetValue(attacker, 1);
        var sea = Place(reef ? Ocean : SeaII, CardLocation.SpellZone, reef ? 5 : 0);
        var response = reef ? Place(Reef, CardLocation.SpellZone) : sea;
        if (reef) response.Position = (int)CardPosition.FaceDownDefence;
        var dragon = reef ? Card(Dragon) : Place(Dragon, CardLocation.Hand);
        if (!reef)
            for (int i = 1; i <= 3; ++i) Place(Ash, CardLocation.Hand, i);
        if (covered) Place(43797906, CardLocation.MonsterZone);
        if (threat == 1546123)
        {
            var penguin = Place(Penguin, CardLocation.MonsterZone);
            penguin.Position = (int)CardPosition.FaceUpDefence;
            typeof(ClientCard).GetProperty("Defense").SetValue(penguin, penguin.Data.Defense + 200);
        }
        int desc = reef ? 0 : SeaII * 16;
        int choice = _ai.OnSelectChain(new[] { response }, new[] { desc }, new[] { false }, 8);
        string label = " with " + response.Name + " against " + attacker.Name + " at " + life
            + " LP, disabled " + disabled + ", covered " + covered;
        Check(choice == (expected ? 0 : -1) && !_ai.HaveSelectedCards(), "evaluate lethal before the first attack" + label);
        if (!expected) return;
        response.Position = (int)CardPosition.FaceUpAttack;
        Chain(response, desc);
        if (reef)
        {
            Check(Pick(HintMsg.ToGrave, sea) == sea, "pay the lone Ocean for emergency reinforcements" + label);
            Move(sea, CardLocation.Grave);
        }
        _duel.SolvingChainIndex = 1;
        if (threat == 1546123)
            Check(Pick(HintMsg.SpSummon, dragon, Card(Kraken), Card(Whale)).Id == Whale,
                "take Whale to destroy Cyber End before it can pierce Penguin");
        else if (reef)
            Check(Pick(HintMsg.SpSummon, Card(Jelly), dragon, Card(Whale)) == dragon, "deploy a defender from the Deck" + label);
        else
            Check(Pick(HintMsg.SpSummon, dragon) == dragon, "use the offered hand Dragon to block both attacks" + label);
    }

    public static void Main(string[] args)
    {
        Config.Load(new[] { "UsePreErrataEffects=false" });
        NamedCardsManager.Init(Path.GetFullPath(args[0]));
        var group = MainDeck;
        foreach (string line in File.ReadAllLines(args[1]))
        {
            if (line == "#extra") group = Extra;
            if (line == "!side") break;
            int id;
            if (int.TryParse(line, out id)) group.Add(id);
        }
        var expected = new List<int> { Brionac, Ark, DarkArk, Kragen, Spawn, Spawn, Shark, WhiteAuraWhale, Grampulse, Lancer, Anemone, Spider };
        if (Extra.Contains(Fortress)) expected.Add(Fortress);
        if (Extra.Contains(Gungnir)) expected.Add(Gungnir);
        if (Extra.Contains(Codaedalus)) expected.Add(Codaedalus);
        Check(MainDeck.Count == 40 && MainDeck.Concat(Extra).All(id => NamedCard.Get(id) != null)
            && Extra.Select(id => Card(id, CardLocation.Extra).Id).OrderBy(id => id).SequenceEqual(expected.OrderBy(id => id)),
            "deck entries in configured Standard database");
        if (Extra.Contains(Codaedalus))
        {
            new KairyuShinChecks().CodaFinish(2550, true);
            new KairyuShinChecks().CodaFinish(2551, false);
            new KairyuShinChecks().CodaFinish(2550, true, CodaBoard.Door, reverse: true);
            foreach (var board in new[] { CodaBoard.Imperm, CodaBoard.Wrath, CodaBoard.NoGrant,
                CodaBoard.NoAlias, CodaBoard.LateSpirit, CodaBoard.TwoBog })
                new KairyuShinChecks().CodaFinish(2550, true, board);
            foreach (var board in new[] { CodaBoard.NoLink, CodaBoard.Spirit, CodaBoard.ThreeBog })
                new KairyuShinChecks().CodaFinish(2550, false, board);
        }
        if (Extra.Contains(Gungnir))
        {
            new KairyuShinChecks().GungnirFinish(3900, 2);
            new KairyuShinChecks().GungnirFinish(3901, 0);
            new KairyuShinChecks().GungnirFinish(1900, 1, reverse: true);
            new KairyuShinChecks().GungnirFinish(1901, 2, reverse: true);
            new KairyuShinChecks().GungnirFinish(1900, 1, GungnirBoard.ShortHand);
            new KairyuShinChecks().GungnirFinish(3900, 2, GungnirBoard.Gravity, reverse: true);
            new KairyuShinChecks().GungnirFinish(3900, 2, GungnirBoard.Imperm);
            foreach (var board in new[] { GungnirBoard.ShortHand, GungnirBoard.ThreeTargets, GungnirBoard.NoOffer,
                GungnirBoard.SharkOath, GungnirBoard.Stumbling })
                new KairyuShinChecks().GungnirFinish(3900, 0, board);
        }
        new KairyuShinChecks().PenguinSonar(7000);
        new KairyuShinChecks().PenguinSonar(7000, reverse: true);
        new KairyuShinChecks().PenguinSonar(7001);
        new KairyuShinChecks().PenguinSonar(7000, drawnGiga: true);
        foreach (int stop in new[] { 95220856, 34646691 })
        {
            new KairyuShinChecks().SonarBattle(1100, stop, Dragon);
            new KairyuShinChecks().SonarBattle(1101, stop, Dragon, reverse: true);
            new KairyuShinChecks().SonarBattle(2750, stop, Whale, negated: true);
        }
        new KairyuShinChecks().SonarBattle(2750, Steelcage, Dragon);
        new KairyuShinChecks().SonarBattle(2750, Steelcage, Whale, reverse: true, negated: true);
        new KairyuShinChecks().SonarBattle(1100, 72302403, Dragon);
        new KairyuShinChecks().SonarBattle(1101, 72302403, Dragon, reverse: true);
        new KairyuShinChecks().SonarBattle(1100, 12607053, Dragon);
        new KairyuShinChecks().SonarBattle(1100, 36361633, Dragon, reverse: true);
        new KairyuShinChecks().SonarBattle(1100, 88789641, Dragon);
        new KairyuShinChecks().SonarBattle(1100, 36361633, Whale, negated: true);
        new KairyuShinChecks().SonarBattle(1100, 72302403, Whale, negated: true);
        new KairyuShinChecks().SonarBattle(1100, 0, Dragon, main2: true);
        new KairyuShinChecks().SonarBattle(2750, 0, Whale, reverse: true);
        new KairyuShinChecks().SonarBattle(2751, 0, Dragon);
        new KairyuShinChecks().SonarBattle(2200, 53239672, Dragon);
        new KairyuShinChecks().SonarBattle(2201, 53239672, Dragon, reverse: true);
        new KairyuShinChecks().SonarBattle(2650, 53239672, Dragon);
        new KairyuShinChecks().SonarBattle(2651, 53239672, Dragon);
        new KairyuShinChecks().SonarBattle(2650, 53239672, Whale, negated: true);
        new KairyuShinChecks().SonarBattle(2650, 85742772, Dragon);
        new KairyuShinChecks().SonarBattle(2750, 85742772, Dragon, reverse: true);
        new KairyuShinChecks().SonarBattle(2650, 85742772, Whale, negated: true);
        new KairyuShinChecks().PenguinSynchro(false);
        new KairyuShinChecks().PenguinSynchro(true);
        new KairyuShinChecks().PenguinSynchro(false, destroyed: true);
        new KairyuShinChecks().PenguinSynchro(false, warwolfLife: 4200);
        new KairyuShinChecks().PenguinSynchro(false, warwolfLife: 4201);
        new KairyuShinChecks().PenguinSynchro(false, warwolfLife: 1950);
        new KairyuShinChecks().WhiteAuraDouble(6400, false);
        new KairyuShinChecks().WhiteAuraDouble(4200, true);
        new KairyuShinChecks().WhiteAuraDouble(4201, false, reverse: true);
        new KairyuShinChecks().WhiteAuraDouble(6401, true, reverse: true);
        new KairyuShinChecks().WhiteAuraDouble(5700, false, second: 21844576, reverse: true);
        new KairyuShinChecks().WhiteAuraDouble(5701, true, second: 21844576);
        new KairyuShinChecks().WhiteAuraDouble(5000, false, obstacle: 30606547);
        new KairyuShinChecks().WhiteAuraDouble(5001, true, obstacle: 30606547);
        new KairyuShinChecks().WhiteAuraDouble(6400, true, second: 89631139);
        foreach (int obstacle in new[] { 53239672, 85742772, 95220856, 12607053, Steelcage })
            new KairyuShinChecks().WhiteAuraDouble(6400, true, obstacle: obstacle);
        new KairyuShinChecks().WhiteAuraPierce(2700, true);
        new KairyuShinChecks().WhiteAuraPierce(1400, false);
        new KairyuShinChecks().WhiteAuraPierce(1401, true, reverse: true);
        new KairyuShinChecks().WhiteAuraPierce(2701, false);
        new KairyuShinChecks().WhiteAuraPierce(4000, true, PierceBoard.Pair);
        new KairyuShinChecks().WhiteAuraPierce(4000, true, PierceBoard.Pair, reverse: true);
        new KairyuShinChecks().WhiteAuraPierce(4001, false, PierceBoard.Pair);
        new KairyuShinChecks().WhiteAuraPierce(2700, true, PierceBoard.Mixed);
        new KairyuShinChecks().WhiteAuraDouble(2701, false, Giga, defense: true, first: 69247929);
        new KairyuShinChecks().WhiteAuraDouble(3500, false, Giga, reverse: true, defense: true, first: 69247929);
        new KairyuShinChecks().WhiteAuraPierce(3501, false, PierceBoard.Mixed);
        new KairyuShinChecks().WhiteAuraDouble(4100, true, 48202661, defense: true);
        new KairyuShinChecks().WhiteAuraDouble(4101, false, 48202661, defense: true, reverse: true);
        new KairyuShinChecks().WhiteAuraDouble(6600, false, 48202661, defense: true);
        new KairyuShinChecks().WhiteAuraDouble(6601, false, 48202661, defense: true, summon: false);
        new KairyuShinChecks().WhiteAuraDouble(2700, true, 48202661, 30606547, defense: true);
        new KairyuShinChecks().WhiteAuraDouble(2701, false, 48202661, 30606547, defense: true);
        new KairyuShinChecks().WhiteAuraDouble(5200, false, 48202661, 30606547, reverse: true, defense: true);
        new KairyuShinChecks().WhiteAuraDouble(5201, false, 48202661, 30606547, defense: true, summon: false);
        foreach (int obstacle in new[] { 53239672, 85742772, 95220856, 12607053, Steelcage })
            new KairyuShinChecks().WhiteAuraDouble(6600, false, 48202661, obstacle, defense: true, summon: false);
        new KairyuShinChecks().WhiteAuraPierce(2700, false, PierceBoard.Set);
        foreach (int obstacle in new[] { 72302403, 12607053, 30606547, 53239672, 85742772 })
            new KairyuShinChecks().WhiteAuraPierce(2700, false, obstacle: obstacle);
        foreach (int stop in new[] { 85742772, 95220856 })
        {
            new KairyuShinChecks().BrionacFinish(3700, true, barrier: stop, returnBarrier: true);
            new KairyuShinChecks().BrionacFinish(1700, true, barrier: stop, returnBarrier: true, leaveMonster: true,
                shortHand: true);
            new KairyuShinChecks().BrionacFinish(1701, true, barrier: stop, returnBarrier: true, reverse: true);
            new KairyuShinChecks().BrionacFinish(1701, false, barrier: stop, shortHand: true);
            new KairyuShinChecks().BrionacFinish(3701, false, barrier: stop);
            new KairyuShinChecks().BrionacFinish(3700, true, barrier: stop, returnBarrier: true, negate: true);
            new KairyuShinChecks().BrionacFinish(3700, true, blocker: 0, barrier: stop, returnBarrier: true);
        }
        new KairyuShinChecks().BrionacFinish(3700, false, barrier: 34646691);
        new KairyuShinChecks().BrionacFinish(3700, false, barrier: 3136426);
        new KairyuShinChecks().BrionacFinish(3700, true, barrier: 30606547, returnBarrier: true);
        new KairyuShinChecks().BrionacFinish(2301, true, barrier: 30606547, returnBarrier: true, reverse: true);
        new KairyuShinChecks().BrionacFinish(3700, true, barrier: 30606547, returnBarrier: true, negate: true);
        new KairyuShinChecks().BrionacFinish(3701, false, barrier: 30606547);
        new KairyuShinChecks().BrionacFinish(2301, false, barrier: 30606547, shortHand: true);
        new KairyuShinChecks().BrionacFinish(2300, true, barrier: 30606547, shortHand: true);
        new KairyuShinChecks().BrionacFinish(451, true, barrier: 30606547, reverse: true);
        new KairyuShinChecks().BrionacFinish(450, false, barrier: 30606547);
        new KairyuShinChecks().BrionacFinish(2450, false, blocker: 0, barrier: 30606547);
        new KairyuShinChecks().BrionacFinish(2451, true, blocker: 0, barrier: 30606547, returnBarrier: true);
        new KairyuShinChecks().BrionacFinish(3700, true, blocker: 0, barrier: 30606547, returnBarrier: true);
        new KairyuShinChecks().BrionacFinish(3400, true, blocker: 32274490, barrier: 30606547,
            returnBarrier: true, leaveMonster: true);
        new KairyuShinChecks().BrionacFinish(3401, true, blocker: 32274490, barrier: 30606547, returnBarrier: true);
        new KairyuShinChecks().BrionacFinish(3700, true);
        new KairyuShinChecks().BrionacFinish(1850, false);
        new KairyuShinChecks().BrionacFinish(1851, true, reverse: true);
        new KairyuShinChecks().BrionacFinish(3701, false);
        new KairyuShinChecks().BrionacFinish(3700, true, blocker: 0, swords: true);
        new KairyuShinChecks().BrionacFinish(3700, true, swords: true);
        new KairyuShinChecks().BrionacFinish(3700, true, swords: true, reverse: true, negate: true);
        new KairyuShinChecks().BrionacFinish(3700, true, negate: true);
        new KairyuShinChecks().BrionacFinish(3700, false, swords: true, shortHand: true);
        new KairyuShinChecks().BrionacFinish(8000, true, blocker: 89631139);
        foreach (bool reversed in new[] { false, true })
        {
            new KairyuShinChecks().BrionacFinish(1700, true, swords: true, reverse: reversed, leaveMonster: true);
            new KairyuShinChecks().BrionacFinish(1700, true, swords: true, reverse: reversed, leaveMonster: true, twoLocks: true);
            new KairyuShinChecks().BrionacFinish(1701, true, swords: true, reverse: reversed);
        }
        new KairyuShinChecks().BrionacFinish(1700, true, swords: true, shortHand: true, leaveMonster: true);
        new KairyuShinChecks().BrionacFinish(1701, false, swords: true, shortHand: true);
        new KairyuShinChecks().BrionacFinish(1701, false, swords: true, twoLocks: true);
        new KairyuShinChecks().BrionacFinish(1700, true, swords: true, negate: true, leaveMonster: true);
        new KairyuShinChecks().BrionacFinish(1700, true, swords: true, barrier: 30606547);
        new KairyuShinChecks().BrionacFinish(1700, true, swords: true, barrier: 53239672);
        new KairyuShinChecks().PenguinWhale(2750, false);
        new KairyuShinChecks().PenguinWhale(2750, true);
        new KairyuShinChecks().PenguinWhale(2751, false);
        new KairyuShinChecks().PenguinWhale(2751, true);
        new KairyuShinChecks().PenguinWhale(2750, true, interrupted: true);
        new KairyuShinChecks().PenguinWhale(2700, false, clear: true);
        // Raiho is also available for a 2300 attack after the tribute.
        new KairyuShinChecks().PenguinWhale(2301, true, clear: true);
        new KairyuShinChecks().PenguinWhale(2201, true, clear: true);
        new KairyuShinChecks().PenguinWhale(2200, false, clear: true);
        new KairyuShinChecks().PenguinWhale(2750, true, clear: true);
        new KairyuShinChecks().PenguinWhale(2751, false, clear: true);
        new KairyuShinChecks().PenguinWhale(2700, true, interrupted: true, clear: true);
        foreach (int stop in new[] { 95220856, 34646691 })
        {
            new KairyuShinChecks().RestrictedShark(stop, 2200, 0);
            new KairyuShinChecks().RestrictedShark(stop, 2200, 0, krakenDraw: true);
            new KairyuShinChecks().RestrictedShark(stop, 2200, Shark, disabled: true);
            new KairyuShinChecks().RestrictedShark(stop, 2650, Giga, hasGiga: true);
            new KairyuShinChecks().RestrictedShark(stop, 2650, 0, hasGiga: true, freshGiga: true, onField: true);
            new KairyuShinChecks().RestrictedShark(stop, 2651, 0, hasGiga: true, onField: true);
        }
        new KairyuShinChecks().RestrictedShark(85742772, 2200, Shark, hasGiga: true);
        new KairyuShinChecks().JellyPairShark(2650, true);
        new KairyuShinChecks().JellyPairShark(2650, true, JellyPair.BlueEyes, reverse: true);
        new KairyuShinChecks().JellyPairShark(2651, false);
        new KairyuShinChecks().JellyPairShark(650, false);
        new KairyuShinChecks().JellyPairShark(651, true);
        new KairyuShinChecks().JellyPairShark(2250, false, door: false);
        new KairyuShinChecks().JellyPairShark(2251, true, door: false, reverse: true);
        foreach (var test in new[] { JellyPair.NoShark, JellyPair.NoNormal, JellyPair.FreshGiga, JellyPair.Drain })
            new KairyuShinChecks().JellyPairShark(2650, false, test);
        new KairyuShinChecks().JellyPairShark(2650, true, JellyPair.NoOffer);
        new KairyuShinChecks().JellyPairShark(2650, true, JellyPair.Imperm);
        new KairyuShinChecks().PenguinAfterReef(2700, true);
        new KairyuShinChecks().PenguinAfterReef(2500, false);
        new KairyuShinChecks().PenguinAfterReef(2501, true, reverse: true);
        new KairyuShinChecks().PenguinAfterReef(2800, true);
        new KairyuShinChecks().PenguinAfterReef(2801, false);
        new KairyuShinChecks().PenguinAfterReef(2700, false, omitted: true);
        foreach (int stop in new[] { 30606547, 95220856, 34646691, 85742772, 72302403 })
            new KairyuShinChecks().PenguinAfterReef(2700, false, stop);
        if (Extra.Contains(Codaedalus))
        {
            new KairyuShinChecks().PenguinThroughSwords(2700, true);
            new KairyuShinChecks().PenguinThroughSwords(3400, true, reverse: true);
            new KairyuShinChecks().PenguinThroughSwords(3401, false);
            foreach (var board in new[] { SwordsBoard.NoNormal, SwordsBoard.NoLink, SwordsBoard.Door, SwordsBoard.Bog })
                new KairyuShinChecks().PenguinThroughSwords(2700, false, board);
            foreach (var board in new[] { SwordsBoard.Imperm, SwordsBoard.Wrath })
                new KairyuShinChecks().PenguinThroughSwords(2700, true, board);
        }
        new KairyuShinChecks().SharkBeforePenguin(49010598);
        new KairyuShinChecks().SharkBeforePenguin(Imperm);
        new KairyuShinChecks().SharkBeforePenguin(0);
        new KairyuShinChecks().SharkBeforePenguin(0, offer: false);
        foreach (int reply in new[] { 49010598, Imperm, 0 })
            new KairyuShinChecks().SharkBeforePenguin(reply, setup: SharkSetup.Stumbling);
        new KairyuShinChecks().SharkBeforePenguin(0, false, SharkSetup.Stumbling);
        foreach (var setup in new[] { SharkSetup.MissingRepos, SharkSetup.LostGrant, SharkSetup.Spirit,
            SharkSetup.TooHigh, SharkSetup.Ordinary })
            new KairyuShinChecks().SharkBeforePenguin(0, setup: setup);
        new KairyuShinChecks().KrakenSpareWarrior(false);
        new KairyuShinChecks().KrakenSpareWarrior(true);
        new KairyuShinChecks().RestrictedShark(85742772, 2201, 0, hasGiga: true, onField: true);
        new KairyuShinChecks().SharkOpening(2200, true);
        new KairyuShinChecks().SharkOpening(2200, true, reverse: true);
        new KairyuShinChecks().SharkOpening(2201, false);
        new KairyuShinChecks().SharkOpening(1700, false);
        new KairyuShinChecks().SharkOpening(2200, false, swords: true);
        foreach (int life in new[] { 1601, 1600, 2200, 2201 })
            new KairyuShinChecks().SharkOpening(life, false, barrier: SharkBarrier.Active);
        new KairyuShinChecks().SharkOpening(2100, false, barrier: SharkBarrier.Active, blocker: 21844576);
        new KairyuShinChecks().SharkOpening(2200, false, barrier: SharkBarrier.Active, blocker: 32274490);
        new KairyuShinChecks().SharkOpening(2200, false, barrier: SharkBarrier.Active, blocker: 89631139);
        new KairyuShinChecks().SharkOpening(2200, true, barrier: SharkBarrier.Active, blocker: 48649353);
        new KairyuShinChecks().SharkOpening(2200, true, barrier: SharkBarrier.Disabled);
        new KairyuShinChecks().SharkOpening(2200, true, barrier: SharkBarrier.AtSummon);
        new KairyuShinChecks().SharkOpening(2200, true, reverse: true, barrier: SharkBarrier.OnGrant);
        new KairyuShinChecks().GrampulseOpening(2000, true);
        new KairyuShinChecks().GrampulseOpening(2000, true, reverse: true);
        new KairyuShinChecks().GrampulseOpening(2001, false, GrampulseBoard.NoFortress);
        if (Extra.Contains(Fortress))
        {
            new KairyuShinChecks().GrampulseOpening(2001, true);
            new KairyuShinChecks().GrampulseOpening(2700, true, reverse: true);
            new KairyuShinChecks().GrampulseOpening(2701, false);
            new KairyuShinChecks().GrampulseOpening(2700, true, GrampulseBoard.Imperm);
            new KairyuShinChecks().GrampulseOpening(2500, true, GrampulseBoard.Typhoon);
            new KairyuShinChecks().GrampulseOpening(2501, true, GrampulseBoard.Typhoon);
            new KairyuShinChecks().GrampulseOpening(2700, true, GrampulseBoard.MissingTransfer);
            new KairyuShinChecks().GrampulseOpening(2700, true, GrampulseBoard.UnknownRank);
        }
        foreach (int stop in new[] { 72302403, Steelcage, 44656491, 30606547 })
            new KairyuShinChecks().DusterFinish(3700, stop, true);
        new KairyuShinChecks().DusterFinish(3701, 72302403, false);
        new KairyuShinChecks().DusterFinish(3700, 85742772, false); // Level 3 under Ocean
        new KairyuShinChecks().DusterFinish(2800, 85742772, true, DusterBoard.JellyPair);
        new KairyuShinChecks().DusterFinish(2800, 44656491, false, DusterBoard.JellyPair);
        new KairyuShinChecks().DusterFinish(2100, 30606547, false);
        new KairyuShinChecks().DusterFinish(2101, 30606547, true);
        new KairyuShinChecks().DusterFinish(3700, 53239672, false);
        new KairyuShinChecks().DusterFinish(3701, 72302403, true, DusterBoard.TwoCards);
        foreach (var board in new[] { DusterBoard.Set, DusterBoard.Disabled, DusterBoard.Roar, DusterBoard.Monster })
            new KairyuShinChecks().DusterFinish(3700, 72302403, false, board);
        new KairyuShinChecks().GrampulseOpening(1700, true, blocker: 32274490);
        new KairyuShinChecks().GrampulseOpening(1701, false, GrampulseBoard.NoFortress, blocker: 32274490);
        new KairyuShinChecks().GrampulseOpening(1000, true, reverse: true, blocker: 21844576);
        new KairyuShinChecks().GrampulseOpening(1001, false, GrampulseBoard.NoFortress, blocker: 21844576);
        if (Extra.Contains(Fortress))
        {
            new KairyuShinChecks().GrampulseOpening(2400, true, blocker: 32274490, throughBlocker: true);
            new KairyuShinChecks().GrampulseOpening(1701, true, reverse: true, blocker: 32274490, throughBlocker: true);
            new KairyuShinChecks().GrampulseOpening(2401, false, blocker: 32274490);
            new KairyuShinChecks().GrampulseOpening(1001, true, blocker: 21844576, throughBlocker: true);
            new KairyuShinChecks().GrampulseOpening(700, true, blocker: 69247929, throughBlocker: true);
            new KairyuShinChecks().GrampulseOpening(701, false, blocker: 69247929);
            new KairyuShinChecks().GrampulseOpening(2400, false, blocker: 32274490, spirit: true);
            new KairyuShinChecks().GrampulseOpening(2200, true, GrampulseBoard.Typhoon, blocker: 32274490, throughBlocker: true);
            new KairyuShinChecks().GrampulseOpening(2201, true, GrampulseBoard.Typhoon, blocker: 32274490);
            foreach (var board in new[] { GrampulseBoard.Imperm, GrampulseBoard.UnknownRank, GrampulseBoard.MissingTransfer })
                new KairyuShinChecks().GrampulseOpening(2400, true, board, blocker: 32274490);
        }
        new KairyuShinChecks().GrampulseOpening(1700, false, blocker: 32274490, spirit: true);
        new KairyuShinChecks().GrampulseOpening(1700, true, GrampulseBoard.Imperm, blocker: 32274490);
        new KairyuShinChecks().GrampulseOpening(1500, true, GrampulseBoard.Typhoon, blocker: 32274490);
        new KairyuShinChecks().GrampulseOpening(2000, true, GrampulseBoard.Messenger);
        new KairyuShinChecks().GrampulseOpening(2000, true, GrampulseBoard.Steelcage);
        new KairyuShinChecks().GrampulseOpening(2700, true, GrampulseBoard.Steelcage, reverse: true, called: true);
        new KairyuShinChecks().GrampulseOpening(2701, false, GrampulseBoard.Steelcage, called: true);
        new KairyuShinChecks().KragenLockTransfer(3800, false, false, LancerBoard.Steelcage);
        new KairyuShinChecks().KragenRestricted(Steelcage, 1100, true);
        new KairyuShinChecks().KragenRestricted(Steelcage, 1101, false);
        new KairyuShinChecks().AnemoneFinish(3400, 0, stop: Steelcage);
        new KairyuShinChecks().GrampulseOpening(2000, true, GrampulseBoard.Imperm);
        new KairyuShinChecks().GrampulseOpening(2000, true, GrampulseBoard.Typhoon, reverse: true);
        new KairyuShinChecks().GrampulseOpening(3700, false, GrampulseBoard.Clear);
        new KairyuShinChecks().GrampulseOpening(2000, false, blocker: 69247929);
        foreach (var board in new[] { GrampulseBoard.TwoLocks, GrampulseBoard.Roar, GrampulseBoard.SharkOath })
            new KairyuShinChecks().GrampulseOpening(2000, false, board);
        foreach (var state in new[] { GrampulseRetry.TurnFour, GrampulseRetry.Gravity, GrampulseRetry.Roar,
            GrampulseRetry.TwoLocks })
            new KairyuShinChecks().GrampulseLastMaterial(state, false);
        foreach (var state in new[] { GrampulseRetry.Dragon, GrampulseRetry.Flipped, GrampulseRetry.Set,
            GrampulseRetry.Messenger })
            new KairyuShinChecks().GrampulseLastMaterial(state, true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Dragon, true, 2200);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Dragon, false, 2201);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Dragon, false, 2700, retry: true);
        foreach (int life in new[] { 2000, 2200, 2201, 2500, 2501, 2700 })
            new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Flipped, true, life, retry: true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Flipped, false, 2701, retry: true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Flipped, true, 2500, retry: true, darkDoor: true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Set, false, 2700);
        // Retry through the remaining attacker after Impermanence stopped the first removal.
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Dragon, true, 3900, retry: true, wolf: true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Dragon, true, 3900, retry: true, wolf: true, wrath: true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Dragon, false, 3901, retry: true, wolf: true);
        new KairyuShinChecks().GrampulseLastMaterial(GrampulseRetry.Set, false, 3900, wolf: true);
        new KairyuShinChecks().GrampulseOpening(2000, true, GrampulseBoard.Typhoon, called: true);
        new KairyuShinChecks().GrampulseOpening(1800, true, GrampulseBoard.Typhoon, called: true);
        new KairyuShinChecks().GrampulseOpening(1801, true, GrampulseBoard.Typhoon, called: true);
        new KairyuShinChecks().GrampulseOpening(2000, true, called: true);
        new KairyuShinChecks().GrampulseOpening(2001, true, called: true);
        new KairyuShinChecks().GrampulseOpening(2700, true, reverse: true, called: true);
        new KairyuShinChecks().GrampulseOpening(2701, false, called: true);
        new KairyuShinChecks().GrampulseOpening(2700, true, GrampulseBoard.Messenger, called: true);
        new KairyuShinChecks().GrampulseOpening(2500, true, GrampulseBoard.Typhoon, called: true);
        new KairyuShinChecks().GrampulseOpening(2501, true, GrampulseBoard.Typhoon, called: true);
        new KairyuShinChecks().GrampulseOpening(2700, true, GrampulseBoard.SummonLimit, called: true);
        foreach (var board in new[] { GrampulseBoard.TwoLocks, GrampulseBoard.NoLancer, GrampulseBoard.Roar })
            new KairyuShinChecks().GrampulseOpening(2700, false, board, called: true);
        // After Grampulse clears Swords, Lancer can hit Warwolf for 1200 and attack again for 2700.
        new KairyuShinChecks().GrampulseOpening(3900, true, called: true, blocker: 69247929, throughBlocker: true);
        new KairyuShinChecks().GrampulseOpening(2700, true, reverse: true, called: true, blocker: 69247929, throughBlocker: true);
        new KairyuShinChecks().GrampulseOpening(3901, false, called: true, blocker: 69247929);
        new KairyuShinChecks().GrampulseOpening(1700, true, called: true, blocker: 32274490);
        new KairyuShinChecks().GrampulseOpening(2700, true, called: true, blocker: 69247929, spirit: true, throughBlocker: true);
        new KairyuShinChecks().GrampulseOpening(2701, false, called: true, blocker: 69247929, spirit: true);
        new KairyuShinChecks().GrampulseOpening(3500, true, GrampulseBoard.Typhoon, called: true, blocker: 69247929,
            throughBlocker: true);
        new KairyuShinChecks().GrampulseOpening(3501, true, GrampulseBoard.Typhoon, called: true, blocker: 69247929);
        new KairyuShinChecks().GrampulseOpening(3900, true, GrampulseBoard.Wrath, called: true, blocker: 69247929,
            throughBlocker: true);
        foreach (var board in new[] { GrampulseBoard.Imperm, GrampulseBoard.UnknownRank, GrampulseBoard.MissingTransfer })
            new KairyuShinChecks().GrampulseOpening(3900, true, board, called: true, blocker: 69247929);
        new KairyuShinChecks().GrampulseUpgrade(2500, true);
        new KairyuShinChecks().GrampulseUpgrade(2501, false);
        new KairyuShinChecks().GrampulseUpgrade(2000, true, 69247929);
        new KairyuShinChecks().GrampulseUpgrade(3501, false, 69247929);
        foreach (int stop in new[] { 72302403, 36361633 })
            new KairyuShinChecks().GrampulseUpgrade(2000, false, stop);
        // Avian takes 1800 from ordinary combat, 2400 from Kragen or Anemone, 2600 from Spider Shark.
        new KairyuShinChecks().SpiderFinish(2600, Spider);
        new KairyuShinChecks().SpiderFinish(2401, Spider, reverse: true);
        new KairyuShinChecks().SpiderFinish(1800, 0);
        new KairyuShinChecks().SpiderFinish(2400, Kragen);
        new KairyuShinChecks().SpiderFinish(2601, Kragen);
        new KairyuShinChecks().SpiderFinish(2600, Kragen, offered: false);
        new KairyuShinChecks().SpiderFinish(2600, Kragen, payment: true);
        new KairyuShinChecks().SpiderFinish(2600, Kragen, blocker: 69247929);
        new KairyuShinChecks().SpiderFinish(2600, Spider, negate: true);
        new KairyuShinChecks().SpiderFinish(2600, 0, stop: SkillDrain);
        foreach (int stop in new[] { 85742772, 30606547, 3136426 })
            new KairyuShinChecks().SpiderFinish(2600, Spider, stop: stop);
        foreach (int stop in new[] { 53239672, 72302403, Steelcage })
            new KairyuShinChecks().SpiderFinish(2600, Kragen, stop: stop);
        foreach (int stop in new[] { 85742772, 30606547, 3136426 })
        {
            new KairyuShinChecks().SpiderFinish(2600, Spider, reverse: true, stop: stop, blocker: 0);
            new KairyuShinChecks().SpiderFinish(2601, 0, stop: stop, blocker: 0);
            new KairyuShinChecks().SpiderFinish(2600, 0, stop: stop, offered: false, blocker: 0);
        }
        new KairyuShinChecks().SpiderFinish(1400, 0, stop: 30606547, blocker: 0);
        new KairyuShinChecks().SpiderFinish(1401, Spider, stop: 30606547, blocker: 0);
        new KairyuShinChecks().SpiderFinish(2600, 0, blocker: 0);
        new KairyuShinChecks().SpiderFinish(2600, 0, stop: Steelcage, blocker: 0);
        new KairyuShinChecks().SpiderRevival();
        // Anemone clears the blocker first, leaving the revived Jellyfish to attack directly.
        new KairyuShinChecks().AnemoneThrough(3100, 32274490, Anemone);
        new KairyuShinChecks().AnemoneThrough(2501, 32274490, Anemone, reverse: true);
        new KairyuShinChecks().AnemoneThrough(2500, 32274490, 0);
        new KairyuShinChecks().AnemoneThrough(3101, 32274490, Kragen);
        new KairyuShinChecks().AnemoneThrough(2501, 32274490, Kragen, payment: true);
        new KairyuShinChecks().AnemoneThrough(3100, 32274490, Kragen, offered: false);
        new KairyuShinChecks().AnemoneThrough(3100, 32274490, Kragen, stop: 53239672);
        new KairyuShinChecks().AnemoneThrough(3100, 32274490, Kragen, stop: 72302403);
        new KairyuShinChecks().AnemoneThrough(3100, 32274490, Anemone, negate: true);
        new KairyuShinChecks().AnemoneThrough(2700, 48202661, 0);
        new KairyuShinChecks().AnemoneThrough(2701, 48202661, Anemone);
        new KairyuShinChecks().AnemoneThrough(3300, 48202661, Anemone, reverse: true);
        new KairyuShinChecks().AnemoneThrough(3301, 48202661, Ark);
        new KairyuShinChecks().AnemoneThrough(2501, 0, 0);
        new KairyuShinChecks().AnemoneFinish(3400, Anemone);
        new KairyuShinChecks().AnemoneFinish(2801, Anemone, kraken: true, reverse: true);
        new KairyuShinChecks().AnemoneFinish(2800, 0);
        new KairyuShinChecks().AnemoneFinish(3401, 0);
        new KairyuShinChecks().AnemoneFinish(3400, 0, offered: false);
        new KairyuShinChecks().AnemoneFinish(3400, Anemone, reverse: true, negate: true);
        foreach (int stop in new[] { 47355498, 30241314, SkillDrain, 72302403, 30606547, 85742772 })
            new KairyuShinChecks().AnemoneFinish(3400, 0, stop: stop);
        new KairyuShinChecks().KragenFortress(3201, false, false, LancerBoard.NoFortress);
        if (Extra.Contains(Fortress))
        {
            new KairyuShinChecks().KragenFortress(3800, true, true);
            new KairyuShinChecks().KragenFortress(3201, true, true, reverse: true);
            new KairyuShinChecks().KragenFortress(3200, true, false);
            new KairyuShinChecks().KragenFortress(3801, false, false);
            new KairyuShinChecks().KragenFortress(2850, false, false, reverse: true);
            new KairyuShinChecks().KragenFortress(3500, true, true, LancerBoard.Typhoon);
            new KairyuShinChecks().KragenFortress(3501, true, false, LancerBoard.Typhoon);
            new KairyuShinChecks().KragenFortress(3800, false, false, LancerBoard.Swords);
            new KairyuShinChecks().KragenFortress(3800, true, false, LancerBoard.Imperm);
            new KairyuShinChecks().KragenFortress(3800, true, false, LancerBoard.UnknownRank);
            new KairyuShinChecks().KragenFortress(3800, true, false, LancerBoard.MissingTransfer);
        }
        // Kragen destroys Warwolf for 1100. With Ocean, Kragen hits for 2100 or Lancer for 2700.
        new KairyuShinChecks().KragenLockTransfer(3201, true, true);
        new KairyuShinChecks().KragenLockTransfer(3800, true, true, reverse: true);
        new KairyuShinChecks().KragenLockTransfer(3200, true, false);
        new KairyuShinChecks().KragenLockTransfer(3801, false, false);
        new KairyuShinChecks().KragenLockTransfer(4000, false, false, reverse: true);
        new KairyuShinChecks().KragenLockTransfer(3800, true, true, LancerBoard.TrapOnly);
        new KairyuShinChecks().KragenLockTransfer(3500, true, true, LancerBoard.Typhoon);
        new KairyuShinChecks().KragenLockTransfer(3501, true, false, LancerBoard.Typhoon);
        new KairyuShinChecks().KragenLockTransfer(3800, true, false, LancerBoard.Imperm);
        new KairyuShinChecks().KragenThroughImperm(3800, true);
        new KairyuShinChecks().KragenThroughImperm(3201, true, reverse: true);
        new KairyuShinChecks().KragenThroughImperm(3800, true, LancerBoard.Wrath);
        new KairyuShinChecks().KragenThroughImperm(3800, false, LancerBoard.Roar);
        if (Extra.Contains(Fortress))
        {
            new KairyuShinChecks().SpawnFortress(3500, true);
            new KairyuShinChecks().SpawnFortress(3800, true, reverse: true);
            new KairyuShinChecks().SpawnFortress(3801, false);
            foreach (int stop in new[] { 30606547, 53239672, 95220856, 72302403 })
                new KairyuShinChecks().SpawnFortress(3500, false, stop);
        }
        new KairyuShinChecks().SpawnTransfer(3800, true);
        new KairyuShinChecks().SpawnTransfer(2200, false);
        new KairyuShinChecks().SpawnTransfer(2201, true);
        new KairyuShinChecks().SpawnTransfer(3900, true);
        new KairyuShinChecks().SpawnTransfer(3901, false);
        new KairyuShinChecks().SpawnTransfer(3800, true, LancerBoard.Wrath);
        foreach (var board in new[] { LancerBoard.Imperm, LancerBoard.UnknownRank, LancerBoard.Roar })
            new KairyuShinChecks().SpawnTransfer(3800, false, board);
        new KairyuShinChecks().KragenLockTransfer(3800, true, true, LancerBoard.Roar);
        foreach (var board in new[] { LancerBoard.NoCost, LancerBoard.NoLancer, LancerBoard.Swords, LancerBoard.BogSpirit })
            new KairyuShinChecks().KragenLockTransfer(3201, false, false, board);
        // Warwolf burns for 1000. Kragen can hit Skull Servant for 1600, Lancer for 2500.
        new KairyuShinChecks().LancerFinish(3500, true, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(2601, true, remaining: 32274490, reverse: true);
        new KairyuShinChecks().LancerFinish(2600, false, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(3501, true, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(6000, true, remaining: 32274490, reverse: true);
        new KairyuShinChecks().LancerFinish(6001, false, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(6000, true, LancerBoard.Wrath, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(3000, true, remaining: 21844576);
        new KairyuShinChecks().LancerFinish(3001, true, remaining: 21844576);
        new KairyuShinChecks().LancerFinish(5500, true, remaining: 21844576);
        new KairyuShinChecks().LancerFinish(5501, false, remaining: 21844576);
        new KairyuShinChecks().LancerFinish(3500, true, LancerBoard.Barrier, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(3500, true, LancerBoard.BarrierDoor, remaining: 32274490, reverse: true);
        new KairyuShinChecks().LancerFinish(3501, false, LancerBoard.Barrier, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(2500, true, LancerBoard.Barrier, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(1000, false, LancerBoard.Barrier, remaining: 32274490);
        foreach (var board in new[] { LancerBoard.Imperm, LancerBoard.Swords, LancerBoard.NoCost })
            new KairyuShinChecks().LancerFinish(3500, false, board, remaining: 32274490);
        new KairyuShinChecks().LancerFinish(2900, false);
        new KairyuShinChecks().LancerFinish(2901, true);
        new KairyuShinChecks().LancerFinish(3500, true);
        new KairyuShinChecks().LancerFinish(3500, true, LancerBoard.Kraken);
        new KairyuShinChecks().LancerFinish(3501, false);
        new KairyuShinChecks().LancerFinish(3500, true, LancerBoard.Imperm);
        new KairyuShinChecks().LancerFinish(3501, false, LancerBoard.Imperm);
        foreach (var board in new[] { LancerBoard.Swords, LancerBoard.Roar, LancerBoard.BogSpirit,
            LancerBoard.Ally, LancerBoard.UnknownRank, LancerBoard.SharkOath, LancerBoard.NoCost })
            new KairyuShinChecks().LancerFinish(3500, false, board);
        new KairyuShinChecks().SharkDirect(SharkResult.NextTurn, false);
        new KairyuShinChecks().SharkDirect(SharkResult.Flip, false);
        new KairyuShinChecks().SharkDirect(SharkResult.Leave, true);
        new KairyuShinChecks().SharkDirect(SharkResult.Negated, true);
        new KairyuShinChecks().SharkLock(2650, Imperm);
        new KairyuShinChecks().SharkLock(2650, 94192409, reverse: true);
        new KairyuShinChecks().SharkLock(2650, 96404912);
        new KairyuShinChecks().SharkLock(1600, Imperm, reverse: true);
        new KairyuShinChecks().SharkLock(1600, 94192409);
        new KairyuShinChecks().SharkRecovery(true, true);
        new KairyuShinChecks().SharkRecovery(false, true);
        new KairyuShinChecks().SharkRecovery(true, false, 2651);
        new KairyuShinChecks().SharkRecovery(true, false, stop: 30606547);
        new KairyuShinChecks().SharkRecovery(true, false, stop: 36361633);
        foreach (bool reverse in new[] { false, true })
        {
            new KairyuShinChecks().KragenOpening(reverse, false);
            new KairyuShinChecks().KragenOpening(reverse, true);
            new KairyuShinChecks().KragenDestroy(1500, reverse);
            new KairyuShinChecks().KragenDestroy(1501, reverse);
        }
        new KairyuShinChecks().KragenOpening(false, false, drain: true);
        // ARK can absorb Blue-Eyes and hit for 2100. Kragen can burn for 1500 and hit for 1900.
        new KairyuShinChecks().KragenOrArk(3400, Kragen);
        new KairyuShinChecks().KragenOrArk(3400, Kragen, reverse: true);
        new KairyuShinChecks().KragenOrArk(2100, Ark);
        new KairyuShinChecks().KragenOrArk(2101, Kragen);
        new KairyuShinChecks().KragenOrArk(3401, Ark, reverse: true);
        new KairyuShinChecks().KragenOrArk(3400, Ark, offerKragen: false);
        new KairyuShinChecks().KragenOrArk(3400, Ark, swords: true);
        // Without Kairyu-Shin, the same restrictions still apply to ordinary Jellyfish attacks.
        foreach (int stop in new[] { 53239672, 85742772 }) // Spirit Barrier, Gravity Bind
        {
            new KairyuShinChecks().KragenOrArk(2050, Kragen, blocker: 32274490, restriction: stop);
            new KairyuShinChecks().KragenOrArk(2050, 0, blocker: 32274490, restriction: stop, disabled: true);
            new KairyuShinChecks().KragenOrArk(2100, Ark, reverse: true, blocker: 48202661, restriction: stop);
        }
        new KairyuShinChecks().KragenOrArk(1400, 0, blocker: 32274490, restriction: 53239672);
        new KairyuShinChecks().KragenOrArk(1401, Kragen, reverse: true, blocker: 32274490, restriction: 53239672);
        new KairyuShinChecks().KragenOrArk(1100, 0, blocker: 32274490, door: true);
        new KairyuShinChecks().KragenOrArk(1101, Kragen, blocker: 32274490, door: true);
        new KairyuShinChecks().KragenOrArk(1100, Kragen, blocker: 32274490, restriction: 53239672, door: true);
        new KairyuShinChecks().KragenOrArk(150, Kragen, blocker: 32274490, restriction: 85742772);
        // Against Skull Servant ordinary attacks deal 2500, while Kragen deals just 2050.
        new KairyuShinChecks().KragenOrArk(2500, 0, blocker: 32274490);
        new KairyuShinChecks().KragenOrArk(2051, 0, reverse: true, blocker: 32274490);
        new KairyuShinChecks().KragenOrArk(2501, Kragen, blocker: 32274490);
        new KairyuShinChecks().KragenOrArk(2500, Kragen, swords: true, blocker: 32274490);
        // Against Aitsu the same attackers deal 2700, while ARK deals just 2100.
        new KairyuShinChecks().KragenOrArk(2700, 0, reverse: true, blocker: 48202661);
        new KairyuShinChecks().KragenOrArk(2101, 0, blocker: 48202661);
        new KairyuShinChecks().KragenOrArk(2701, Ark, blocker: 48202661);
        new KairyuShinChecks().KragenOrArk(2700, Ark, swords: true, blocker: 48202661);
        new KairyuShinChecks().KrakenLockFinish(4250, true);
        new KairyuShinChecks().KrakenLockFinish(3801, true, reverse: true);
        new KairyuShinChecks().KrakenLockFinish(3800, false);
        new KairyuShinChecks().KrakenLockFinish(4251, false, reverse: true);
        new KairyuShinChecks().KrakenLockFinish(4250, true, KrakenWindow.Bounce);
        foreach (var window in new[] { KrakenWindow.Swords, KrakenWindow.Gravity, KrakenWindow.Door,
            KrakenWindow.Opponent, KrakenWindow.NoDragon, KrakenWindow.Hidden })
            new KairyuShinChecks().KrakenLockFinish(4250, false, window);
        new KairyuShinChecks().KragenLock(true);
        new KairyuShinChecks().KragenLock(false);
        new KairyuShinChecks().JellyfishKragen(2900, Kragen);
        new KairyuShinChecks().JellyfishKragen(2900, Kragen, reverse: true);
        new KairyuShinChecks().JellyfishKragen(2901, 0, board: LancerBoard.NoFortress);
        new KairyuShinChecks().JellyfishKragen(1000, Kragen, stop: 72302403);
        new KairyuShinChecks().JellyfishKragen(1001, 0, stop: 72302403);
        new KairyuShinChecks().JellyfishKragen(2900, 0, offer: false);
        if (Extra.Contains(Fortress))
        {
            new KairyuShinChecks().JellyfishKragen(3500, Fortress);
            new KairyuShinChecks().JellyfishKragen(2901, Fortress, reverse: true);
            new KairyuShinChecks().JellyfishKragen(3501, 0);
            new KairyuShinChecks().JellyfishKragen(3500, Kragen, board: LancerBoard.Imperm);
            new KairyuShinChecks().JellyfishKragen(3500, Kragen, board: LancerBoard.MissingTransfer);
            new KairyuShinChecks().JellyfishKragen(3500, 0, stop: 95220856);
            new KairyuShinChecks().JellyfishKragen(2100, Ark, blueEyes: true);
            new KairyuShinChecks().JellyfishKragen(3400, Kragen, blueEyes: true);
            new KairyuShinChecks().JellyfishKragen(4000, Fortress, reverse: true, blueEyes: true);
            new KairyuShinChecks().JellyfishKragen(4001, Ark, blueEyes: true);
            new KairyuShinChecks().JellyfishKragen(4000, Ark, blueEyes: true, board: LancerBoard.NoFortress);
        }
        // Normal combat deals 2850. Kragen deals 2100 + half of 2200.
        new KairyuShinChecks().KeepGiga(7000, true);
        new KairyuShinChecks().KeepGiga(5951, true, KrakenRoute.LastOcean);
        new KairyuShinChecks().KeepGiga(7000, true, KrakenRoute.Reset);
        new KairyuShinChecks().KeepGiga(5950, false);
        new KairyuShinChecks().KeepGiga(7001, false);
        foreach (var route in new[] { KrakenRoute.Spirit, KrakenRoute.Door, KrakenRoute.NoWhale, KrakenRoute.NoOcean })
            new KairyuShinChecks().KeepGiga(7000, false, route);
        foreach (var route in new[] { KrakenRoute.NegateJelly, KrakenRoute.NegateWhale, KrakenRoute.Target })
            new KairyuShinChecks().KeepGiga(7000, true, route);
        foreach (int response in new[] { 53239672, Imperm })
        {
            int usual = response == Imperm ? Whale : Giga;
            new KairyuShinChecks().KrakenAfterGrant(7000, response, Jelly);
            new KairyuShinChecks().KrakenAfterGrant(5951, response, Jelly, reverse: true);
            new KairyuShinChecks().KrakenAfterGrant(5950, response, usual);
            new KairyuShinChecks().KrakenAfterGrant(7001, response, usual, reverse: true);
            new KairyuShinChecks().KrakenAfterGrant(7000, response, usual, unused: true);
            new KairyuShinChecks().KrakenAfterGrant(7000, response, usual, omitted: true);
            new KairyuShinChecks().KrakenAfterGrant(7000, response, usual, defense: true);
        }
        new KairyuShinChecks().KrakenAfterGrant(7000, 94192409, Whale);
        new KairyuShinChecks().KragenLockFinish(2900, true);
        new KairyuShinChecks().KragenLockFinish(2900, true, reverse: true, interrupted: true);
        new KairyuShinChecks().KragenLockFinish(2850, false);
        new KairyuShinChecks().KragenLockFinish(2851, true);
        new KairyuShinChecks().KragenLockFinish(3200, true, reverse: true);
        new KairyuShinChecks().KragenLockFinish(3201, false);
        new KairyuShinChecks().KragenLockFinish(4000, false);
        new KairyuShinChecks().KragenLockFinish(2900, false, blocker: 55410871); // Chaos MAX
        new KairyuShinChecks().KragenLockFinish(3125, true, blocker: 49003308); // Gagagigo
        new KairyuShinChecks().KragenLockFinish(3126, false, blocker: 49003308);
        // Warwolf loses Gaia Power on conversion, keeps Sogen and gains Umiiruka only once.
        new KairyuShinChecks().KragenLockFinish(3201, false, field: GaiaPower);
        new KairyuShinChecks().KragenLockFinish(3200, true, reverse: true, interrupted: true, field: GaiaPower);
        new KairyuShinChecks().KragenLockFinish(3300, true, field: Sogen);
        new KairyuShinChecks().KragenLockFinish(3950, true, field: Umiiruka);
        new KairyuShinChecks().KragenLockFinish(3951, false, field: Umiiruka);
        new KairyuShinChecks().KragenLockFinish(3875, true, blocker: 49003308, field: Umiiruka);
        new KairyuShinChecks().KragenLockFinish(3876, false, blocker: 49003308, field: Umiiruka);
        foreach (int stop in new[] { 95220856, 34646691 })
        {
            new KairyuShinChecks().DelayedReef(2900, stop, Reef);
            new KairyuShinChecks().DelayedReef(2900, stop, Reef, ash: true);
            new KairyuShinChecks().DelayedReef(2900, stop, Reef, raiho: true);
            new KairyuShinChecks().DelayedReef(2900, stop, Reef, ash: true, raiho: true);
            new KairyuShinChecks().DelayedReef(4851, stop, Stealth, raiho: true);
            foreach (int life in new[] { 1100, 1101, 2650, 2651, 2850, 4851 })
                new KairyuShinChecks().DelayedReef(life, stop, Stealth);
            foreach (int life in new[] { 2851, 4850 })
                new KairyuShinChecks().DelayedReef(life, stop, Reef);
            new KairyuShinChecks().DelayedReef(2650, stop, Stealth, defense: true);
            new KairyuShinChecks().DelayedReef(2651, stop, Reef, defense: true);
        }
        foreach (int obstacle in new[] { Whale, SeaII, Penguin, 53239672, 85742772, 30606547, Steelcage })
            new KairyuShinChecks().DelayedReef(2900, 95220856, Stealth, obstacle);
        foreach (int stop in new[] { 95220856, 34646691 })
        {
            new KairyuShinChecks().DelayStealth(stop, 2651, true);
            new KairyuShinChecks().DelayStealth(stop, 2850, true);
            new KairyuShinChecks().DelayStealth(stop, 2650, false);
            new KairyuShinChecks().DelayStealth(stop, 2851, false);
        }
        foreach (int stop in new[] { 34646691, 95220856 })
        {
            new KairyuShinChecks().DelayStealth(stop, 2850, true, raiho: true);
            new KairyuShinChecks().DelayStealth(stop, 2651, true, raiho: true);
            new KairyuShinChecks().DelayStealth(stop, 2650, false, raiho: true);
        }
        new KairyuShinChecks().DelayStealth(34646691, 2650, false, raiho: true, blocked: true);
        new KairyuShinChecks().DelayStealth(34646691, 2850, true, attacked: true);
        new KairyuShinChecks().DelayStealth(95220856, 2651, true, targeted: true);
        foreach (int obstacle in new[] { Giga, 53239672, 85742772, 30606547, Steelcage })
            new KairyuShinChecks().DelayStealth(95220856, 2850, false, obstacle);
        new KairyuShinChecks().BogTribute(2650);
        new KairyuShinChecks().BogTribute(2650, interrupted: false);
        new KairyuShinChecks().BogTribute(2650, interrupted: false, called: true);
        new KairyuShinChecks().BogTribute(2651);
        new KairyuShinChecks().BogTribute(2650, main2: true);
        new KairyuShinChecks().BogTribute(2650, stopped: true);
        new KairyuShinChecks().KragenStealth(2850, true);
        new KairyuShinChecks().KragenStealth(2651, true, reverse: true);
        new KairyuShinChecks().KragenStealth(2650, false);
        new KairyuShinChecks().KragenStealth(3201, false, reverse: true);
        new KairyuShinChecks().KragenStealth(2850, false, StealthState.Set);
        new KairyuShinChecks().KragenStealth(2850, false, StealthState.Disabled, reverse: true);
        new KairyuShinChecks().KragenStealth(2850, false, StealthState.Removed);
        foreach (int restriction in new[] { 30606547, 53239672, 85742772 })
        {
            new KairyuShinChecks().KragenRestricted(restriction, 2800, true, interrupted: true);
            new KairyuShinChecks().KragenRestricted(restriction, 3200, true);
            new KairyuShinChecks().KragenRestricted(restriction, 3201, false);
        }
        // The Dark Door permits only Giga's 650. Against Spirit Barrier, save Giga for 2650 direct.
        foreach (int stop in new[] { 95220856, 34646691 }) // Vengeful Bog Spirit and Stumbling
        {
            new KairyuShinChecks().KragenRestricted(stop, 2900, false);
            new KairyuShinChecks().KragenRestricted(stop, 3200, false);
            new KairyuShinChecks().KragenRestricted(stop, 3200, true, disabled: true);
        }
        // ARK cannot finish through Bog Spirit. With Stumbling the Blue-Eyes is already in defense.
        new KairyuShinChecks().KragenOrArk(1500, Kragen, restriction: 95220856);
        new KairyuShinChecks().KragenOrArk(1501, Ark, restriction: 95220856);
        new KairyuShinChecks().KragenOrArk(1500, Ark, restriction: 95220856, disabled: true);
        new KairyuShinChecks().KragenOrArk(1500, Kragen, reverse: true, restriction: 34646691);
        new KairyuShinChecks().KragenOrArk(1500, Ark);
        new KairyuShinChecks().KragenRestricted(95220856, 650, true, summoned: true);
        new KairyuShinChecks().KragenRestricted(95220856, 650, false, summoned: true, returned: true);
        new KairyuShinChecks().KragenRestricted(95220856, 650, false, summoned: true, otherCopy: true);
        new KairyuShinChecks().KragenRestricted(95220856, 651, true, summoned: true, otherCopy: true);
        new KairyuShinChecks().KragenRestricted(95220856, 1100, true, summoned: true);
        new KairyuShinChecks().KragenRestricted(95220856, 1101, false, summoned: true);
        new KairyuShinChecks().KragenRestricted(95220856, 1100, false, summoned: true, nextTurn: true);
        new KairyuShinChecks().KragenRestricted(95220856, 1100, false, summoned: true, disabled: true);
        new KairyuShinChecks().KragenRestricted(34646691, 1100, true);
        new KairyuShinChecks().KragenRestricted(34646691, 1101, false);
        new KairyuShinChecks().KragenRestricted(30606547, 650, false);
        new KairyuShinChecks().KragenRestricted(30606547, 651, true);
        new KairyuShinChecks().KragenRestricted(53239672, 2200, false);
        new KairyuShinChecks().KragenRestricted(53239672, 2201, false);
        new KairyuShinChecks().KragenRestricted(53239672, 2650, false);
        new KairyuShinChecks().KragenRestricted(53239672, 2651, true);
        new KairyuShinChecks().KragenRestricted(53239672, 2650, false, stealth: true);
        new KairyuShinChecks().KragenRestricted(53239672, 2651, true, stealth: true);
        new KairyuShinChecks().KragenRestricted(85742772, 2650, true);
        // A 1500 ATK Blue-Eyes reduced by Shrink supplies only 750 burn.
        new KairyuShinChecks().KragenOrArk(2650, Kragen, shrunk: true);
        new KairyuShinChecks().KragenOrArk(2651, Ark, shrunk: true);
        new KairyuShinChecks().KragenBurn(1100, true, BurnWindow.Swords);
        new KairyuShinChecks().KragenBurn(1101, false, BurnWindow.Swords);
        new KairyuShinChecks().KragenBurn(1100, true, BurnWindow.Waboku, reverse: true);
        new KairyuShinChecks().KragenBurn(1100, true, BurnWindow.Roar);
        new KairyuShinChecks().KragenBurn(1100, true, BurnWindow.Main2);
        new KairyuShinChecks().KragenBurn(1100, false, BurnWindow.Drain);
        new KairyuShinChecks().KragenBurn(1100, false, BurnWindow.Barrier);
        new KairyuShinChecks().KragenBurn(1100, true, BurnWindow.NegatedBarrier);
        new KairyuShinChecks().KragenBurn(1100, false, BurnWindow.Peace);
        new KairyuShinChecks().KragenBurn(2900, false, BurnWindow.Peace, swords: false);
        new KairyuShinChecks().KragenBurn(1100, true, BurnWindow.OneDraw);
        new KairyuShinChecks().KragenBurn(1325, true, BurnWindow.TwoMonsters);
        new KairyuShinChecks().KragenBurn(1325, true, BurnWindow.TwoMonsters, reverse: true);
        new KairyuShinChecks().KragenBurn(1326, false, BurnWindow.TwoMonsters);
        new KairyuShinChecks().KragenOrArk(1500, Kragen, reverse: true, swords: true);
        new KairyuShinChecks().KragenOrArk(1501, Ark, swords: true);
        new KairyuShinChecks().KragenOrArk(1500, Ark, offerKragen: false, swords: true);
        new KairyuShinChecks().KragenAfterReef();
        new KairyuShinChecks().KragenInterrupted(false);
        new KairyuShinChecks().KragenInterrupted(true);
        new KairyuShinChecks().KragenFloat(1);
        new KairyuShinChecks().KragenFloat(2);
        new KairyuShinChecks().JellyfishOpening();
        new KairyuShinChecks().Interruption();
        new KairyuShinChecks().Searches();
        new KairyuShinChecks().StealthReef();
        new KairyuShinChecks().WhaleBarrier(3201);
        new KairyuShinChecks().WhaleBarrier(100);
        foreach (var state in new[] { StealthState.Set, StealthState.Disabled, StealthState.Removed })
            new KairyuShinChecks().WhaleBarrier(2750, state);
        new KairyuShinChecks().WhaleAttackOrder(1600);
        new KairyuShinChecks().WhaleAttackOrder(3201, reverse: true);
        new KairyuShinChecks().WhaleAttackOrder(1600, StealthState.Disabled);
        new KairyuShinChecks().WhaleAttackOrder(1600, StealthState.Set, reverse: true);
        new KairyuShinChecks().WhaleAttackOrder(2750, board: BarrierBoard.Skull, jellyFirst: true);
        new KairyuShinChecks().WhaleAttackOrder(2750, reverse: true, board: BarrierBoard.LateSkull, jellyFirst: true);
        new KairyuShinChecks().WhaleAttackOrder(1601, board: BarrierBoard.LateSkull, jellyFirst: true);
        new KairyuShinChecks().WhaleAttackOrder(1600, board: BarrierBoard.Skull);
        new KairyuShinChecks().WhaleAttackOrder(2751, board: BarrierBoard.Skull);
        new KairyuShinChecks().WhaleAttackOrder(2750, board: BarrierBoard.Door);
        new KairyuShinChecks().WhaleBarrierRecovery();
        new KairyuShinChecks().Battle();
        new KairyuShinChecks().BattleEscape();
        new KairyuShinChecks().BattleStartRevival();
        new KairyuShinChecks().SetReef();
        new KairyuShinChecks().NumberAfterRemoval();
        new KairyuShinChecks().DefensiveChoices();
        new KairyuShinChecks().InterruptedPenguin();
        new KairyuShinChecks().PreserveBackupSearch();
        foreach (bool haveJelly in new[] { false, true })
        {
            new KairyuShinChecks().TachyonWhale(7000, haveJelly);
            new KairyuShinChecks().TachyonWhale(7000, haveJelly, reverse: true);
            new KairyuShinChecks().TachyonWhale(7001, haveJelly);
            new KairyuShinChecks().TachyonWhale(7000, haveJelly, stop: Ash);
            new KairyuShinChecks().TachyonWhale(7000, haveJelly, stop: 53239672);
            new KairyuShinChecks().TachyonWhale(7000, haveJelly, stop: Whale);
        }
        new KairyuShinChecks().InterruptedTachyon();
        new KairyuShinChecks().SearchLock(true);
        new KairyuShinChecks().SearchLock(false);
        new KairyuShinChecks().ResourceLimits();
        new KairyuShinChecks().ChooseSupport(true);
        new KairyuShinChecks().ChooseSupport(false);
        new KairyuShinChecks().NoJellyfishLine(Shifter);
        new KairyuShinChecks().NoJellyfishLine(FossilDyna);
        new KairyuShinChecks().NoJellyfishLine(SkillDrain);
        new KairyuShinChecks().ReefRemoval();
        new KairyuShinChecks().HoldKraken(3400, true);
        new KairyuShinChecks().HoldKraken(3401, true, search: KrakenSearch.Ocean);
        new KairyuShinChecks().HoldKraken(3800, true, reverse: true, search: KrakenSearch.Ocean);
        new KairyuShinChecks().HoldKraken(3400, true, search: KrakenSearch.Stealth);
        new KairyuShinChecks().HoldKraken(3801, false, search: KrakenSearch.Stealth);
        foreach (var search in new[] { KrakenSearch.NoActivation, KrakenSearch.Ash })
            new KairyuShinChecks().HoldKraken(3800, false, search: search);
        new KairyuShinChecks().HoldKraken(3800, true, search: KrakenSearch.Typhoon);
        new KairyuShinChecks().HoldKraken(3401, true, reverse: true, search: KrakenSearch.Typhoon);
        new KairyuShinChecks().HoldKraken(3800, true, GigaRevival.BlueEyes, true, KrakenSearch.Typhoon);
        new KairyuShinChecks().HoldKraken(3800, true, GigaRevival.Belle, search: KrakenSearch.Typhoon);
        new KairyuShinChecks().HoldKraken(3800, false, GigaRevival.Avian, search: KrakenSearch.Typhoon);
        new KairyuShinChecks().HoldKraken(3800, false, GigaRevival.NextTurn, search: KrakenSearch.Typhoon);
        new KairyuShinChecks().HoldKraken(3400, true, GigaRevival.Belle);
        new KairyuShinChecks().HoldKraken(1401, true, reverse: true);
        new KairyuShinChecks().HoldKraken(1400, true);
        new KairyuShinChecks().HoldKraken(1400, true, GigaRevival.BlueEyes);
        new KairyuShinChecks().HoldKraken(1401, true, GigaRevival.BlueEyes, reverse: true);
        new KairyuShinChecks().HoldKraken(3400, true, GigaRevival.BlueEyes);
        new KairyuShinChecks().HoldKraken(2400, false, GigaRevival.Avian);
        new KairyuShinChecks().HoldKraken(2401, true, GigaRevival.Avian);
        new KairyuShinChecks().HoldKraken(3401, false);
        foreach (var board in new[] { GigaRevival.Clear, GigaRevival.Stealth, GigaRevival.NoHandEffect,
            GigaRevival.NoGiga, GigaRevival.Door })
            new KairyuShinChecks().HoldKraken(3400, false, board);
        new KairyuShinChecks().KrakenRevival();
        new KairyuShinChecks().ReplayAndLethal();
        new KairyuShinChecks().LegalColumns();
        new KairyuShinChecks().PreserveNormalUnderMaxx();
        foreach (int obstacle in new[] { IronWall, Lancea, Giga, Ocean, Stealth, 0 })
            new KairyuShinChecks().EscapeDrain(obstacle);
        new KairyuShinChecks().BreakDyna();
        new KairyuShinChecks().SingleUmiReef(false, false, false);
        new KairyuShinChecks().SingleUmiReef(true, false, false);
        new KairyuShinChecks().SingleUmiReef(false, true, true);
        foreach (int defender in new[] { 0, Dragon, Jelly, Whale, Kraken, Giga })
            new KairyuShinChecks().HoldReef(defender);
        new KairyuShinChecks().LateReef(67108864, 200, false, false);
        new KairyuShinChecks().LateReef(16, 200, false, false);
        new KairyuShinChecks().LateReef(4096, 5000, true, true);
        new KairyuShinChecks().LateReef(4096, 5001, true, false);
        new KairyuShinChecks().StealthIdentity(false);
        new KairyuShinChecks().StealthIdentity(true);
        new KairyuShinChecks().LastBlocker(1800, true, true);
        new KairyuShinChecks().LastBlocker(3200, false, true);
        new KairyuShinChecks().LastBlocker(3201, false, true);
        new KairyuShinChecks().LastBlocker(1800, true, false);
        new KairyuShinChecks().ChengyingBattle(false, true, true, false);
        new KairyuShinChecks().ChengyingBattle(false, true, false, false);
        new KairyuShinChecks().ChengyingBattle(true, true, false, false);
        new KairyuShinChecks().ChengyingBattle(false, false, false, false);
        new KairyuShinChecks().ChengyingBattle(false, true, false, true);
        foreach (int obstacle in new[] { IronWall, Lancea, 47355498 })
            new KairyuShinChecks().ChengyingBattle(false, true, false, false, obstacle);
        new KairyuShinChecks().KeepKraken(false, true);
        new KairyuShinChecks().KeepKraken(true, true);
        new KairyuShinChecks().KeepKraken(false, false);
        foreach (int bossId in new[] { 7894706, 55410871 })
        {
            new KairyuShinChecks().ProtectedBattle(bossId, false, false, false);
            new KairyuShinChecks().ProtectedBattle(bossId, false, false, true);
            new KairyuShinChecks().ProtectedBattle(bossId, true, false, false);
            new KairyuShinChecks().ProtectedBattle(bossId, false, true, false);
        }
        new KairyuShinChecks().ContestedKraken(true, true);
        new KairyuShinChecks().ContestedKraken(false, true);
        new KairyuShinChecks().ContestedKraken(true, false);
        new KairyuShinChecks().ReefThreshold(5600, 1, false, false);
        new KairyuShinChecks().ReefThreshold(3900, 1, false, true);
        new KairyuShinChecks().ReefThreshold(3901, 1, false, false);
        new KairyuShinChecks().ReefThreshold(6000, 1, false, false);
        new KairyuShinChecks().ReefThreshold(6001, 1, false, false);
        new KairyuShinChecks().ReefThreshold(5600, 0, false, true);
        new KairyuShinChecks().ReefThreshold(6000, 0, false, true);
        new KairyuShinChecks().ReefThreshold(6001, 0, false, false);
        new KairyuShinChecks().ReefThreshold(5600, 2, false, false);
        new KairyuShinChecks().ReefThreshold(1801, 2, false, false);
        new KairyuShinChecks().ReefThreshold(1800, 2, false, true);
        new KairyuShinChecks().ReefThreshold(5600, 1, true, true);
        new KairyuShinChecks().ReefThreshold(6001, 1, true, true);
        new KairyuShinChecks().BreakDuringKraken(43797906);
        new KairyuShinChecks().BreakDuringKraken(Ocean, spare: false);
        new KairyuShinChecks().BreakDuringKraken(Imperm);
        new KairyuShinChecks().BreakDuringKraken(SeaII);
        new KairyuShinChecks().BreakDuringKraken(Ocean, negated: true);
        foreach (bool reverse in new[] { false, true })
        {
            new KairyuShinChecks().BreakDuringKraken(Ocean, reverse: reverse);
            new KairyuShinChecks().BreakDuringKraken(Stealth, reverse: reverse);
        }
        new KairyuShinChecks().BreakDuringKraken(Ocean, life: 4500, second: true);
        new KairyuShinChecks().BreakDuringKraken(Ocean, life: 2500);
        new KairyuShinChecks().BreakDuringKraken(43797906, life: 2500, second: true);
        foreach (int target in new[] { Ocean, Stealth })
        {
            new KairyuShinChecks().BreakDuringKraken(target, life: 2500, second: true, covered: true);
            new KairyuShinChecks().BreakDuringKraken(target, life: 3001, second: true);
            new KairyuShinChecks().BreakDuringKraken(target, life: 2500, second: true);
            new KairyuShinChecks().BreakDuringKraken(target, life: 3000, second: true);
        }
        foreach (LastUmi scenario in Enum.GetValues(typeof(LastUmi)))
            if (scenario != LastUmi.HeldSeaIIUnderDroll)
                new KairyuShinChecks().ReplaceLastUmi(Ocean, scenario);
        new KairyuShinChecks().ReplaceLastUmi(SeaII, LastUmi.SearchSeaII);
        new KairyuShinChecks().ReplaceLastUmi(SeaII, LastUmi.HeldSeaIIUnderDroll);
        new KairyuShinChecks().ReefRecovery(Valley.Disabled, Ocean);
        new KairyuShinChecks().ReefRecovery(Valley.Set, SeaII);
        new KairyuShinChecks().ReefRecovery(Valley.Active, SeaII, both: true);
        new KairyuShinChecks().ReefRecovery(Valley.Active, Ocean, Ocean);
        new KairyuShinChecks().ReefRecovery(Valley.Active, Ocean);
        new KairyuShinChecks().ReefRecovery(Valley.Active, SeaII, SeaII);
        new KairyuShinChecks().StealthRecovery(Valley.Active, Ocean);
        new KairyuShinChecks().StealthRecovery(Valley.Active, SeaII, handOcean: true);
        new KairyuShinChecks().StealthRecovery(Valley.Disabled, SeaII);
        new KairyuShinChecks().StealthRecovery(Valley.Set, SeaII, full: true);
        new KairyuShinChecks().StealthRecovery(Valley.Set, Ocean, full: true);
        new KairyuShinChecks().ChooseSupport(true, valley: true);
        new KairyuShinChecks().SeaIIBlocker(Dragon, 3001, false);
        new KairyuShinChecks().SeaIIBlocker(Jelly, 3000, false, covered: true);
        new KairyuShinChecks().SeaIIBlocker(Dragon, 3000, true, graveKraken: true);
        new KairyuShinChecks().SeaIIBlocker(Kraken, 8000, true, effectPrompt: true);
        new KairyuShinChecks().SeaIIBlocker(Whale, 8000, true);
        new KairyuShinChecks().SeaIIBlocker(Dragon, 3000, true);
        new KairyuShinChecks().SeaIIBlocker(Jelly, 3000, true, effectPrompt: true);
        new KairyuShinChecks().SeaIIBlocker(Giga, 2500, true);
        new KairyuShinChecks().SeaIIBlocker(Giga, 2500, true, valley: true, graveKraken: true);
        new KairyuShinChecks().SeaIIBlocker(0, 2500, false, valley: true, graveKraken: true);
        new KairyuShinChecks().BackrowResponse(0, Ocean);
        new KairyuShinChecks().BackrowResponse(Ocean, Stealth);
        new KairyuShinChecks().BackrowResponse(Stealth, Ocean, reverse: true);
        new KairyuShinChecks().BackrowResponse(Ocean, 0);
        new KairyuShinChecks().BackrowResponse(Stealth, 0);
        new KairyuShinChecks().BackrowResponse(Ocean, Ocean);
        new KairyuShinChecks().BackrowResponse(Ocean, 0, reefOffered: true);
        new KairyuShinChecks().BackrowResponse(Ocean, 0, reefOffered: true, reverse: true);
        new KairyuShinChecks().PendingSeaII(Ocean);
        new KairyuShinChecks().PendingSeaII(0);
        new KairyuShinChecks().PendingSeaII(SeaII);
        new KairyuShinChecks().NibiruResponse(true, false);
        new KairyuShinChecks().NibiruResponse(true, true);
        new KairyuShinChecks().NibiruResponse(false, false);
        new KairyuShinChecks().NibiruResponse(false, true);
        new KairyuShinChecks().NibiruResponse(false, true, Whale);
        new KairyuShinChecks().ProtectNibiruNegate();
        new KairyuShinChecks().ProtectNibiruNegate(24224830, Ash);
        new KairyuShinChecks().ProtectNibiruNegate(24224830, Jelly, negated: true);
        new KairyuShinChecks().ProtectNibiruNegate(24508238);
        new KairyuShinChecks().ProtectNibiruNegate(24224830);
        new KairyuShinChecks().DelayReefForNibiru(false);
        new KairyuShinChecks().DelayReefForNibiru(true);
        new KairyuShinChecks().DelayReefForNibiru(true, imperm: true);
        new KairyuShinChecks().DelayReefForNibiru(false, ash: true);
        new KairyuShinChecks().RepeatedAttack(22609617, 2500, true, disabled: true);
        new KairyuShinChecks().RepeatedAttack(22609617, 2601, true);
        new KairyuShinChecks().RepeatedAttack(22609617, 2500, false);
        new KairyuShinChecks().RepeatedAttack(22609617, 2600, false);
        new KairyuShinChecks().RepeatedAttack(21015833, 2000, false);
        new KairyuShinChecks().RepeatedAttack(21015833, 2001, true);
        new KairyuShinChecks().RepeatedAttack(74157028, 2800, false, current: true);
        new KairyuShinChecks().RepeatedAttack(74157028, 2801, true, current: true);
        new KairyuShinChecks().RepeatedAttack(74157028, 2800, true, current: true, disabled: true);
        new KairyuShinChecks().PiercingAttack(31553716, 1201, 43797906);
        new KairyuShinChecks().PiercingAttack(31553716, 900, 43797906, disabled: true);
        new KairyuShinChecks().PiercingAttack(31553716, 900, 0);
        new KairyuShinChecks().PiercingAttack(31553716, 1200, 0);
        new KairyuShinChecks().PiercingAttack(1546123, 1900, 0);
        new KairyuShinChecks().PiercingAttack(1546123, 1901, Jelly);
        new KairyuShinChecks().PiercingAttack(1546123, 2100, Jelly);
        new KairyuShinChecks().PiercingAttack(1546123, 2101, 43797906);
        new KairyuShinChecks().PiercingAttack(1546123, 1900, 43797906, disabled: true);
        new KairyuShinChecks().PiercingAttack(55410871, 4200, Jelly);
        new KairyuShinChecks().PiercingAttack(55410871, 4201, 43797906);
        // Mataza can clear a set Penguin and attack directly. Both hits bounce off 1900 DEF.
        new KairyuShinChecks().RepeatedAttack(22609617, 1300, false, defender: Penguin);
        new KairyuShinChecks().RepeatedAttack(22609617, 1301, true, defender: Penguin);
        new KairyuShinChecks().RepeatedAttack(22609617, 1200, true, defender: Jelly);
        new KairyuShinChecks().RepeatedAttack(21015833, 1000, true, defender: Jelly);
        foreach (bool reef in new[] { false, true })
        {
            new KairyuShinChecks().BattleStartPressure(22609617, 2601, reef, false);
            new KairyuShinChecks().BattleStartPressure(22609617, 2500, reef, false, disabled: true);
            new KairyuShinChecks().BattleStartPressure(22609617, 1200, reef, false, covered: true);
            new KairyuShinChecks().BattleStartPressure(22609617, 2500, reef, true);
            new KairyuShinChecks().BattleStartPressure(22609617, 2600, reef, true);
        }
        new KairyuShinChecks().BattleStartPressure(1546123, 3700, true, true);
        new KairyuShinChecks().BattleStartPressure(1546123, 3701, true, false);
        new KairyuShinChecks().BattleStartPressure(1546123, 3700, true, false, disabled: true);
        // A second attack requires reaching the end of damage against a defense target.
        new KairyuShinChecks().TwinSwordBattle(2900, true, 1);
        new KairyuShinChecks().TwinSwordBattle(2901, false, 1);
        new KairyuShinChecks().TwinSwordBattle(1300, false, 1, disabled: true);
        new KairyuShinChecks().TwinSwordBattle(1300, true, 0, 1);
        new KairyuShinChecks().TwinSwordBattle(1301, false, 0, 1);
        new KairyuShinChecks().TwinSwordBattle(1601, false, 0);
        new KairyuShinChecks().TwinSwordBattle(2600, true, 2);
        new KairyuShinChecks().TwinSwordBattle(2601, false, 2);
        new KairyuShinChecks().TwinSwordBattle(2600, true, 1, 1);
        new KairyuShinChecks().TwinSwordBattle(2601, false, 1, 1);
        new KairyuShinChecks().PiercingAttack(40225398, 1800, 0);
        new KairyuShinChecks().PiercingAttack(40225398, 1801, 43797906);
        new KairyuShinChecks().PiercingAttack(40225398, 300, 0, disabled: true);
        new KairyuShinChecks().PiercingAttack(40225398, 301, 43797906, disabled: true);
        new KairyuShinChecks().PiercingAttack(40225398, 300, 43797906, current: true);
        foreach (AttackHistory history in Enum.GetValues(typeof(AttackHistory)))
            new KairyuShinChecks().SpentAttack(history);
        // Chaos MAX hits Warrior for 1900. A replay into a token deals 6000 plus 300 burn.
        new KairyuShinChecks().WarriorReplay(55410871, 1900, true);
        new KairyuShinChecks().WarriorReplay(55410871, 1901, false);
        new KairyuShinChecks().WarriorReplay(55410871, 6300, false);
        new KairyuShinChecks().WarriorReplay(55410871, 6301, true);
        new KairyuShinChecks().WarriorReplay(55410871, 1901, true, disabled: true);
        // Cyber Twin can replay directly and still has its second attack.
        new KairyuShinChecks().WarriorReplay(74157028, 5600, false);
        new KairyuShinChecks().WarriorReplay(74157028, 5601, true);
        new KairyuShinChecks().WarriorReplay(74157028, 5600, true, disabled: true);
        // Typhoon targets Stealth in the attack window. Warrior is the only WATER cost.
        new KairyuShinChecks().WarriorReplay(74157028, 5600, false, typhoon: true);
        new KairyuShinChecks().WarriorReplay(74157028, 5601, true, typhoon: true);
        new KairyuShinChecks().WarriorReplay(55410871, 6300, false, typhoon: true);
        // Even a weaker attacker can replay directly if Warrior leaves.
        new KairyuShinChecks().WarriorReplay(69247929, 2000, false, typhoon: true);
        new KairyuShinChecks().WarriorReplay(69247929, 2001, true, typhoon: true);
        foreach (bool reverse in new[] { false, true })
        {
            new KairyuShinChecks().TwinShield(3501, Jelly, reverse);
            new KairyuShinChecks().TwinShield(3500, 0, reverse);
            new KairyuShinChecks().TwinShield(4000, Jelly, reverse);
            new KairyuShinChecks().TwinShield(4001, 43797906, reverse);
        }
        new KairyuShinChecks().TwinDeclaration(true, false, battleHint: true);
        foreach (bool replay in new[] { true, false })
        {
            new KairyuShinChecks().TwinDeclaration(replay, false);
            new KairyuShinChecks().TwinDeclaration(replay, true);
        }
        foreach (bool whale in new[] { false, true })
        {
            new KairyuShinChecks().BattleRemoval(whale, 1800, true);
            new KairyuShinChecks().BattleRemoval(whale, 1800, true, reverse: true);
            new KairyuShinChecks().BattleRemoval(whale, 1801, false);
            new KairyuShinChecks().BattleRemoval(whale, 1800, false, omitMarauder: true);
        }
        new KairyuShinChecks().BattleRemoval(false, 1800, true, 40225398);
        new KairyuShinChecks().BattleRemoval(true, 1801, true, 96633955, grave: true);
        new KairyuShinChecks().BattleRemoval(true, 1801, false, 96633955);
        new KairyuShinChecks().BattleRemoval(true, 300, false);
        Console.WriteLine("Passed " + _passed + " synthetic checks.");
    }
}
