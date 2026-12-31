// Compile with csc /langversion:6 /reference:WindBot.exe DarkTimeWizardChecks.cs in an isolated
// WindBot output directory. Run DarkTimeWizardChecks.exe <cards.cdb> <AI_DarkTimeWizard.ydk>.
// Use the English database with Last Time Magic. Synthetic offers do not run Lua or generate rolls.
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

internal sealed class DarkTimeWizardChecks
{
    private const int Wizard = 71625222, Tomorrow = 26273196, Deployment = 6498706, Instant = 1845204;
    private const int Dark = 40235813, Exceed = 17242022, Rocket = 4040906, Panther = 77482666;
    private const int Knight = 4881365, Fisherman = 76660178, Jinzo = 40275470;
    private const int Box = 2606417, Robber = 65118318, BlueEyes = 89631139;
    private const int Magic = 101308066, RedEyes = 74677422, Queen = 26311506;
    private const int Sleepy = 3129527, Sheep = 3129528, Dice = 76630812, Droll = 94145021;
    private const int Search = Dark * 16 + 1, Toss = Dark * 16 + 2;
    private const int Duster = 18144506, Storm = 14532163, DarkMagicAttack = 2314238, Ogre = 59438930;
    private const int ImperialOrder = 61740673, AntiSpell = 58921041;
    private static readonly List<int> MainDeck = new List<int>();
    private static readonly List<int> Extra = new List<int>();
    private static int _passed;
    private readonly Duel _duel = new Duel { Turn = 2, Phase = DuelPhase.Main1, IsNewRule = true, IsNewRule2020 = true };
    private readonly GameAI _ai;
    private ClientField Bot { get { return _duel.Fields[0]; } }
    private ClientField Enemy { get { return _duel.Fields[1]; } }

    private DarkTimeWizardChecks()
    {
        Bot.Init(MainDeck.Count, 0, 0);
        Bot.SetInitialDeck(MainDeck.Select(NamedCard.Get));
        Enemy.Init(40, 0, 1);
        Bot.LifePoints = Enemy.LifePoints = 8000;
        foreach (int id in Extra)
            Bot.ExtraDeck.Add(Card(id, CardLocation.Extra));
        _ai = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "DarkTimeWizard", Dialog = "default" }), _duel);
        _ai.Executor = new DarkTimeWizardExecutor(_ai, _duel);
        _ai.OnNewTurn();
        _ai.OnNewPhase();
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
        _passed++;
    }

    private static void Set(ClientCard card, string property, int value)
    {
        typeof(ClientCard).GetProperty(property).SetValue(card, value);
    }

    private static ClientCard Card(int id, CardLocation location = CardLocation.Deck, int player = 0)
    {
        if (id == 0)
            return new ClientCard(0, location, 0, (int)CardPosition.FaceDownDefence) { Controller = player };
        var card = new ClientCard(id, location, 0, (int)CardPosition.FaceUpAttack) { Controller = player };
        foreach (string field in new[] { "Type", "Level", "Attribute", "Attack", "Defense" })
            Set(card, field, (int)typeof(NamedCard).GetProperty(field).GetValue(card.Data));
        return card;
    }

    private ClientCard Place(int id, CardLocation location, int slot = 0, int player = 0)
    {
        var field = _duel.Fields[player];
        int printing = player == 0 ? MainDeck.Concat(Extra).First(raw => new ClientCard(raw, CardLocation.Deck, 0).Id == id) : id;
        ClientCard card = Card(printing, location, player);
        card.Sequence = slot;
        if (location == CardLocation.Hand) field.Hand.Add(card);
        if (location == CardLocation.MonsterZone) field.MonsterZone[slot] = card;
        if (location == CardLocation.SpellZone) field.SpellZone[slot] = card;
        if (location == CardLocation.Grave) field.Graveyard.Add(card);
        if (player == 0)
        {
            ClientCard extra = Bot.ExtraDeck.FirstOrDefault(c => c.Id == card.Id);
            if (extra != null)
                Bot.ExtraDeck.Remove(extra);
            else
            {
                typeof(ClientField).GetMethod("TrackRemoveFromDeck", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(Bot, new object[] { card.RawId });
                Bot.Deck.RemoveAt(Bot.Deck.Count - 1);
            }
        }
        return card;
    }

    private void Chain(ClientCard card, int desc = 0)
    {
        _ai.OnChaining(card, card.Controller);
        _duel.ChainTargetOnly.Clear();
        _duel.CurrentChain.Add(card);
        _duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, desc));
        _duel.LastChainPlayer = card.Controller;
    }

    private void End(bool negated = false)
    {
        for (int i = _duel.CurrentChain.Count; i > 0; i--)
        {
            _duel.SolvingChainIndex = i;
            if (negated && i == _duel.CurrentChain.Count) _duel.NegatedChainIndexList.Add(i);
            _ai.OnChainSolved(i);
        }
        _ai.OnChainEnd();
        _duel.CurrentChain.Clear();
        _duel.CurrentChainInfo.Clear();
        _duel.ChainTargets.Clear();
        _duel.LastChainTargets.Clear();
        _duel.ChainTargetOnly.Clear();
        _duel.NegatedChainIndexList.Clear();
        _duel.LastChainPlayer = -1;
        _duel.SolvingChainIndex = 0;
    }

    private ClientCard Pick(int hint, params ClientCard[] cards)
    {
        return _ai.OnSelectCard(cards, 1, 1, hint, false).Single();
    }

    private void OriginalWizard()
    {
        Check(!_ai.Executor.OnSelectHand(), "prefer going second");
        var wizard = Place(Wizard, CardLocation.MonsterZone);
        Check(!_ai.OnSelectEffectYn(wizard, Wizard * 16), "reject a coin toss against an empty board");
        Place(0, CardLocation.MonsterZone, 0, 1);
        Bot.LifePoints = 250;
        Check(!_ai.OnSelectEffectYn(wizard, Wizard * 16) && !_ai.HaveSelectedCards(), "reject exactly lethal 250 LP risk");
        Bot.LifePoints++;
        Check(_ai.OnSelectEffectYn(wizard, Wizard * 16), "accept a safe attempt against an unidentified defender");
        Set(wizard, "Attack", 1501);
        Bot.LifePoints = 750;
        Check(!_ai.OnSelectEffectYn(wizard, Wizard * 16), "use current ATK for original Wizard damage");
        Bot.LifePoints++;
        var rocket = Place(Rocket, CardLocation.MonsterZone, 1);
        Check(_ai.OnSelectEffectYn(wizard, Wizard * 16), "exclude protected Rocket and floor odd damage");
        Set(rocket, "Disabled", 1);
        Check(!_ai.OnSelectEffectYn(wizard, Wizard * 16), "disabled Rocket loses destruction protection");
        Set(wizard, "Disabled", 1);
        Bot.LifePoints = 8000;
        Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        Check(!_ai.OnSelectEffectYn(wizard, Wizard * 16), "negated Wizard declines activation");
    }

    private enum WizardGuardian
    {
        Fresh, Reversed, SearchOnly, Spent, NextTurn, NoLo, LoSpell, NoBarrier, Disabled, Defence,
        NoSet, OtherNormal, OtherSet, Backrow, OwnBody, Main2, JustSafe, Unsafe, Alone, EqualAttack
    }

    private void WizardIntoGuardian(WizardGuardian line)
    {
        // d21 #108. Wizard is the only normal summon or monster set. Red-Eyes has no tribute.
        const int guardian = 10774240;
        _duel.Turn = 4;
        _duel.Phase = line == WizardGuardian.Main2 ? DuelPhase.Main2 : DuelPhase.Main1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Bot.LifePoints = line == WizardGuardian.Unsafe ? 250 : line == WizardGuardian.JustSafe ? 251 : 6900;
        Enemy.LifePoints = 7600;
        if (line != WizardGuardian.Reversed && line != WizardGuardian.Alone) Place(RedEyes, CardLocation.Hand);
        var wizard = Place(Wizard, CardLocation.Hand, Bot.Hand.Count);
        if (line == WizardGuardian.Reversed) Place(RedEyes, CardLocation.Hand, 1);
        var lo = Place(25801745, CardLocation.MonsterZone, 1, 1);
        lo.Position = (int)CardPosition.FaceUpDefence;
        var boss = Place(guardian, CardLocation.MonsterZone, line == WizardGuardian.Reversed ? 3 : 2, 1);
        Place(4810828, CardLocation.MonsterZone, line == WizardGuardian.Reversed ? 2 : 3, 1);
        Place(39114494, CardLocation.SpellZone, 1, 1);
        if (line != WizardGuardian.NoBarrier) Place(98477480, CardLocation.SpellZone, 2, 1);
        Set(boss, "Attack", 4100);
        if (line == WizardGuardian.Disabled)
        {
            Set(boss, "Disabled", 1);
            Set(boss, "Attack", 2050);
        }
        if (line == WizardGuardian.EqualAttack) Set(boss, "Attack", wizard.Attack);
        if (line == WizardGuardian.Defence) boss.Position = (int)CardPosition.FaceUpDefence;
        if (line == WizardGuardian.NoLo) Move958(lo, CardLocation.Grave);
        if (line == WizardGuardian.LoSpell)
        {
            Move958(lo, CardLocation.SpellZone, 3);
            lo.Position = (int)CardPosition.FaceUpAttack;
        }
        if (line == WizardGuardian.SearchOnly)
        {
            Chain(boss, guardian * 16);
            End();
        }
        if (line == WizardGuardian.Spent || line == WizardGuardian.NextTurn)
        {
            var duster = Place(Duster, CardLocation.Hand, Bot.Hand.Count);
            var first = RocketMenu(new[] { duster }, wizard);
            var choice = _ai.OnSelectIdleCmd(first);
            Check(choice.Action == MainPhaseAction.MainAction.Activate && first.ActivableCards[choice.Index] == duster,
                "try Duster before committing Wizard");
            Move958(duster, CardLocation.SpellZone, 2);
            duster.Position = (int)CardPosition.FaceUpAttack;
            Chain(duster);
            Chain(boss, guardian * 16 + 1);
            _duel.NegatedChainIndexList.Add(1);
            End();
            Move958(duster, CardLocation.Grave);
            if (line == WizardGuardian.NextTurn)
            {
                _duel.Turn += 2;
                _ai.OnNewTurn();
                _ai.OnNewPhase();
            }
        }
        if (line == WizardGuardian.OtherSet) Place(Box, CardLocation.Hand, Bot.Hand.Count);
        if (line == WizardGuardian.Backrow) Covered(Box, 3);
        if (line == WizardGuardian.OwnBody) Place(Rocket, CardLocation.MonsterZone, 1);
        var normals = line == WizardGuardian.OtherNormal
            ? new[] { Place(14558127, CardLocation.Hand, Bot.Hand.Count), wizard } : new[] { wizard };
        var main = RocketMenu(new ClientCard[0], normals);
        main.CanBattlePhase = _duel.Phase == DuelPhase.Main1;
        if (line == WizardGuardian.NoSet) main.MonsterSetableCards.Clear();
        var action = _ai.OnSelectIdleCmd(main);
        bool cover = line == WizardGuardian.Fresh || line == WizardGuardian.Reversed || line == WizardGuardian.SearchOnly
            || line == WizardGuardian.NextTurn || line == WizardGuardian.LoSpell || line == WizardGuardian.NoBarrier
            || line == WizardGuardian.JustSafe || line == WizardGuardian.Alone;
        Check(!_ai.HaveSelectedCards() && !_ai.HaveSelectedPosition()
            && (cover ? action.Action == MainPhaseAction.MainAction.SetMonster && main.MonsterSetableCards[action.Index] == wizard
                : line == WizardGuardian.Unsafe ? action.Action == MainPhaseAction.MainAction.ToEndPhase
                : action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == wizard),
            "d21 #108 set Wizard only against a live Guardian without another play under " + line);
        if (line == WizardGuardian.Fresh)
        {
            Move958(wizard, CardLocation.MonsterZone, 2);
            wizard.Position = (int)CardPosition.FaceDownDefence;
            Check(_ai.OnSelectIdleCmd(RocketMenu(new ClientCard[0])).Action == MainPhaseAction.MainAction.ToEndPhase
                && Bot.Hand.Single().IsCode(RedEyes) && !_ai.HaveSelectedCards(), "end behind the set Wizard with Red-Eyes in hand");
        }
        if (line != WizardGuardian.Spent) return;
        Move958(wizard, CardLocation.MonsterZone, 2);
        NormalSummon(wizard);
        main = RocketMenu(new[] { wizard });
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == wizard
            && !_ai.HaveSelectedCards(), "take Wizard's ignition after Guardian spent its negate on Duster");
    }

    private void DeploymentLine()
    {
        var deployment = Place(Deployment, CardLocation.Hand);
        var wizard = Place(Wizard, CardLocation.Hand);
        var instant = Place(Instant, CardLocation.Hand);
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Bot.LifePoints = 250;
        Check(!_ai.OnSelectEffectYn(deployment, 0), "Deployment accounts for the new Wizard's ATK");
        Bot.LifePoints = 8000;
        var main = _duel.MainPhase;
        main.ActivableCards.Add(instant);
        main.ActivableCards.Add(deployment);
        main.ActivableDescs.Add(0);
        main.ActivableDescs.Add(0);
        main.ActivableIndexes.Add(0);
        main.ActivableIndexes.Add(1);
        main.SummonableCards.Add(wizard);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1, "Deployment before Instant or a normal summon");
        Chain(deployment);
        Chain(Card(23434538, CardLocation.Grave, 1));
        _duel.SolvingChainIndex = 1;
        ClientCard reveal = Bot.ExtraDeck.First(c => c.Id == Tomorrow);
        Check(Pick(HintMsg.Confirm, reveal) == reveal, "reveal offered Tomorrow under newer link");
        ClientCard fromDeck = Card(Wizard);
        Check(Pick(HintMsg.SpSummon, wizard, fromDeck) == fromDeck, "prefer the deck Wizard to the hand copy");
        End();
        Place(Wizard, CardLocation.MonsterZone);
        Check(!_ai.OnSelectEffectYn(deployment, 0), "avoid duplicate Wizard exposure");
        Bot.MonsterZone[0] = null;
        Bot.ExtraDeck.Clear();
        Check(!_ai.OnSelectEffectYn(deployment, 0) && !_ai.HaveSelectedCards(), "reject Deployment after reveal loss");
    }

    private enum StoppedRocket
    {
        Ryzeal, TrapHole, RocketFirst, NoInstant, Unsafe, OneLife, AlreadySummoned,
        NoAttackTarget, NoDice, MissingDiceOffer, MissingInstantOffer, NoRocketNormal, NoBattle, DrollLock
    }

    private MainPhase RocketMenu(IEnumerable<ClientCard> activations, params ClientCard[] normals)
    {
        var main = OpeningMenu(activations.ToArray());
        main.CanBattlePhase = true;
        for (int i = 0; i < main.ActivableCards.Count; i++)
            if (main.ActivableCards[i].IsCode(Instant, 10045474)) main.ActivableDescs[i] = 0;
        foreach (var card in normals)
        {
            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = main.SummonableCards.Count;
            card.ActionIndex[(int)MainPhaseAction.MainAction.SetMonster] = main.MonsterSetableCards.Count;
            main.SummonableCards.Add(card);
            main.MonsterSetableCards.Add(card);
        }
        return main;
    }

    private void NormalAfterStoppedRocket(StoppedRocket line)
    {
        // S_822144031 #41-51. Rocket paid Last but stayed in hand. Last's GY search failed too.
        bool trap = line == StoppedRocket.TrapHole || line == StoppedRocket.RocketFirst || line == StoppedRocket.NoInstant;
        var wizard = Place(Wizard, CardLocation.Hand);
        var instant = line == StoppedRocket.NoInstant ? null : Place(Instant, CardLocation.Hand, 1);
        Place(Robber, CardLocation.Hand, 2);
        var rocket = Place(Rocket, CardLocation.Hand, 3);
        var dice = line == StoppedRocket.NoDice ? null : Place(Dice, CardLocation.Hand, 4);
        var imperm = trap ? Place(10045474, CardLocation.Hand, 5) : null;
        var other = instant == null ? Place(10045474, CardLocation.Hand, 1) : null;
        if (trap) Place(Fisherman, CardLocation.MonsterZone, 2, 1);
        else
        {
            Set(Place(10045474, CardLocation.Grave), "Disabled", 1);
            Place(7511613, CardLocation.MonsterZone, 4, 1);
            Place(34909328, CardLocation.MonsterZone, 6, 1);
            Place(6798031, CardLocation.SpellZone, 5, 1);
        }
        Place(0, CardLocation.SpellZone, 0, 1);
        Chain(rocket, Rocket * 16);
        var last = Place(Magic, CardLocation.Grave);
        if (line == StoppedRocket.AlreadySummoned)
        {
            Bot.Hand.Remove(rocket);
            rocket.Location = CardLocation.MonsterZone;
            Bot.MonsterZone[0] = rocket;
            SpecialSummon(rocket);
            rocket = Place(Rocket, CardLocation.Hand, 3);
        }
        else
        {
            if (trap)
            {
                Chain(Card(31548215, CardLocation.SpellZone, 1));
                Bot.LifePoints -= 2000;
            }
            _duel.NegatedChainIndexList.Add(1);
        }
        End();
        var spells = new List<ClientCard>();
        if (instant != null && line != StoppedRocket.MissingInstantOffer) spells.Add(instant);
        if (other != null) spells.Add(other);
        if (dice != null && line != StoppedRocket.MissingDiceOffer) spells.Add(dice);
        if (imperm != null) spells.Add(imperm);
        var normals = line == StoppedRocket.NoRocketNormal ? new[] { wizard } : line == StoppedRocket.RocketFirst
            ? new[] { rocket, wizard } : new[] { wizard, rocket };
        if (line == StoppedRocket.Ryzeal || trap)
        {
            var roll = RocketMenu(spells.Concat(new[] { last }), normals);
            var first = _ai.OnSelectIdleCmd(roll);
            Check(first.Action == MainPhaseAction.MainAction.Activate && roll.ActivableCards[first.Index] == last,
                "offer the paid Last roll before committing a normal under " + line);
        }
        BanishMagic(last);
        Chain(Card(trap ? 67750322 : 14558127, CardLocation.Grave, 1));
        _duel.NegatedChainIndexList.Add(1);
        End();
        if (line == StoppedRocket.Unsafe || line == StoppedRocket.OneLife)
            Bot.LifePoints = line == StoppedRocket.Unsafe ? 4750 : 4751;
        if (line == StoppedRocket.NoAttackTarget)
            foreach (int id in new[] { Rocket, Fisherman })
                while (Bot.HasInDeck(id)) Place(id, CardLocation.Grave, Bot.Graveyard.Count);
        if (line == StoppedRocket.DrollLock)
        {
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            End();
        }
        var main = RocketMenu(spells, normals);
        main.CanBattlePhase = line != StoppedRocket.NoBattle;
        var action = _ai.OnSelectIdleCmd(main);
        if (line == StoppedRocket.AlreadySummoned)
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == dice,
                "use Dice with the successful Rocket instead of normal summoning another copy");
            return;
        }
        bool protect = line == StoppedRocket.Ryzeal || line == StoppedRocket.TrapHole
            || line == StoppedRocket.RocketFirst || line == StoppedRocket.OneLife;
        Check(action.Action == MainPhaseAction.MainAction.Summon
            && main.SummonableCards[action.Index] == (protect ? rocket : wizard) && !_ai.HaveSelectedCards(),
            "choose the normal after Rocket was interrupted under " + line);
        if (!protect) return;
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        rocket.Sequence = 2;
        Bot.MonsterZone[2] = rocket;
        NormalSummon(rocket);
        Check(_ai.OnSelectChain(new[] { dice }, new[] { Dice * 16 }, new[] { false }, 64) == 0,
            "use the offered Dice on normal Rocket at the summon window for " + line);
    }

    private void TomorrowRisk()
    {
        var instant = Place(Instant, CardLocation.Hand);
        var enemy = Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Set(enemy, "Attack", 0);
        Bot.LifePoints = 3500;
        Check(!_ai.OnSelectEffectYn(instant, 0), "1000 LP plus 2500 printed damage is lethal");
        Bot.LifePoints++;
        Check(_ai.OnSelectEffectYn(instant, 0), "Instant Fusion with one LP margin");
        Chain(instant);
        _duel.SolvingChainIndex = 1;
        var choice = Bot.ExtraDeck.First(c => c.Id == Tomorrow);
        Check(Pick(HintMsg.SpSummon, choice) == choice, "only summon offered Tomorrow");
        End();
        var tomorrow = Place(Tomorrow, CardLocation.MonsterZone);
        Bot.LifePoints = 2500;
        Check(!_ai.OnSelectEffectYn(tomorrow, Tomorrow * 16), "reassess both sides after LP loss");
        Bot.LifePoints++;
        Check(_ai.OnSelectEffectYn(tomorrow, Tomorrow * 16), "do not charge Instant Fusion twice");
        Chain(tomorrow);
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectOption(new[] { 61, 60 }) == 0, "use an offered coin index");
    }

    private void DarkModes()
    {
        var dark = Place(Dark, CardLocation.Hand);
        Place(Rocket, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "open with Dark search on empty board");
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Search }) == 0, "single search option");
        Check(!_ai.OnSelectEffectYn(Card(Dark, CardLocation.Hand), Dark * 16), "avoid self-chain");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Panther), Card(Knight)).Id == Knight, "search Knight with a revealed partner");
        End();
        Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "no repeated search");
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "flip remains available after search");
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss }) == 0, "single toss option");
        End(true);
        Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "interrupted flip remains spent");
        _duel.Turn++;
        _ai.OnNewTurn();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "new turn restores modes");
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Search, Toss }) == 1, "prefer toss into a live board");
        End();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "search separately reset");
    }

    private void RespondWithDark()
    {
        _duel.Player = 1;
        var dark = Place(Dark, CardLocation.SpellZone);
        dark.Position = (int)CardPosition.FaceDownDefence;
        var monster = Place(Knight, CardLocation.MonsterZone, 0, 1);
        Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "hold against one idle monster");
        Chain(monster, Knight * 16 + 1);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }) == 0,
            "respond to one opponent monster effect");
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Search, Toss }) == 1, "Dark at chain link two remembers the opposing link");
        _duel.SolvingChainIndex = 2;
        Check(_ai.OnSelectOption(new[] { 60, 61 }) == 0, "coin choice is separate from the mode");
        End();
        Chain(monster, Knight * 16 + 1);
        Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "spent flip does not cause a second response");
    }

    private enum RocketReduction { FiveMonsters, Reordered, BelowRobber, Ordinary, DisabledExceed, OnlyExceed }

    private void RocketReductionTarget(RocketReduction line)
    {
        bool full = line == RocketReduction.FiveMonsters || line == RocketReduction.Reordered;
        bool ordinary = line == RocketReduction.Ordinary;
        bool nested = line == RocketReduction.BelowRobber;
        // one37 #114 and aimY37 #133-134. Queen has the highest affected ATK.
        if (full || ordinary)
        {
            _duel.Turn = 4;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        var offers = new List<ClientCard>();
        if (full)
        {
            offers.Add(Place(Knight, CardLocation.MonsterZone, 0, 1));
            offers.Add(Place(Fisherman, CardLocation.MonsterZone, 1, 1));
        }
        else if (line != RocketReduction.OnlyExceed) offers.Add(Place(Rocket, CardLocation.MonsterZone, 1, 1));
        var center = Place(ordinary ? Queen : 17242023, CardLocation.MonsterZone, 2, 1);
        if (line == RocketReduction.DisabledExceed) Set(center, "Disabled", 1);
        offers.Add(center);
        if (full)
        {
            offers.Add(Place(Queen, CardLocation.MonsterZone, 3, 1));
            offers.Add(Place(Rocket, CardLocation.MonsterZone, 4, 1));
        }
        if (ordinary) offers.Add(Place(Fisherman, CardLocation.MonsterZone, 3, 1));
        if (line == RocketReduction.Reordered) offers.Reverse();

        var rocket = Place(Rocket, CardLocation.Hand, full ? 0 : 1);
        Chain(rocket, Rocket * 16);
        // Model the paid Deck send. The selection under test comes after the hand summon.
        if (nested)
        {
            // fonly39 #54. Graverobber at link 2 has finished setting Dark.
            var robber = Place(Robber, CardLocation.Grave, 1);
            var dark = Place(Dark, CardLocation.Grave, 2);
            Chain(robber, Robber * 16 + 1);
            Bot.Graveyard.Remove(robber);
            robber.Location = CardLocation.Removed;
            Bot.Banished.Add(robber);
            _duel.SolvingChainIndex = 2;
            Bot.Graveyard.Remove(dark);
            dark.Location = CardLocation.SpellZone;
            dark.Position = (int)CardPosition.FaceDown;
            Bot.SpellZone[2] = dark;
            _ai.OnChainSolved(2);
        }
        else Place(ordinary ? Dice : Magic, CardLocation.Grave);

        _duel.SolvingChainIndex = 1;
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        rocket.Sequence = nested ? 0 : ordinary ? 2 : 1;
        Bot.MonsterZone[rocket.Sequence] = rocket;
        Check(_ai.OnSelectYesNo(Rocket * 16 + 3), "accept Rocket's reduction after its summon on " + line);
        var target = Pick(HintMsg.Faceup, offers.ToArray());
        var expected = full ? Enemy.MonsterZone[3] : nested ? Enemy.MonsterZone[1] : center;
        Check(target == expected && offers.Contains(target) && !_ai.HaveSelectedCards(),
            "choose the offered ATK reduction on " + line);
    }

    private enum RocketRitual
    {
        Battle, Reversed, Removed, SearchOnly, NextTurn, Droll, Waboku, DisabledBarrier, LoGone,
        NoBattle, Main2, Defence, RocketDefence, DisabledRocket, OtherAttacker, AlreadyWeaker, Tie
    }

    private void RocketThroughBarrier(RocketRitual line)
    {
        // t02 #49. Guardian stopped Duster. Lo keeps Barrier's attack restriction active.
        const int guardian = 10774240;
        var barrier = Place(98477480, CardLocation.SpellZone, 2, 1);
        var lo = Place(25801745, CardLocation.MonsterZone, 1, 1);
        lo.Position = (int)CardPosition.FaceUpDefence;
        var boss = Place(guardian, CardLocation.MonsterZone, 2, 1);
        Set(boss, "Attack", 4100);
        var ritual = Place(4810828, CardLocation.MonsterZone, 3, 1);
        if (line == RocketRitual.SearchOnly)
        {
            Chain(boss, guardian * 16);
            End();
        }
        else
        {
            var duster = Place(Duster, CardLocation.SpellZone, 2);
            Chain(duster);
            Chain(boss, guardian * 16 + 1);
            _duel.NegatedChainIndexList.Add(1);
            End();
            Move958(duster, CardLocation.Grave);
        }
        if (line == RocketRitual.NextTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == RocketRitual.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        if (line == RocketRitual.Droll)
        {
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            End();
        }
        if (line == RocketRitual.Waboku)
        {
            Chain(Card(12607053, CardLocation.SpellZone, 1));
            End();
        }
        if (line == RocketRitual.Removed) Move958(ritual, CardLocation.Removed);
        if (line == RocketRitual.DisabledBarrier) Set(barrier, "Disabled", 1);
        if (line == RocketRitual.LoGone) Move958(lo, CardLocation.Grave);
        if (line == RocketRitual.Defence) ritual.Position = (int)CardPosition.FaceUpDefence;
        if (line == RocketRitual.AlreadyWeaker) Set(Place(4810828, CardLocation.MonsterZone, 4, 1), "Attack", 1400);
        if (line == RocketRitual.Tie) Set(ritual, "Attack", 3000);
        if (line == RocketRitual.OtherAttacker) Place(Fisherman, CardLocation.MonsterZone, 1);
        Covered(Dark, 2);
        var rocket = Place(Rocket, CardLocation.Hand);
        var main = RocketMenu(new[] { rocket }, rocket);
        main.CanBattlePhase = line != RocketRitual.NoBattle && line != RocketRitual.Main2;
        Chain(rocket, Rocket * 16);
        Place(Dice, CardLocation.Grave, Bot.Graveyard.Count);
        _duel.SolvingChainIndex = 1;
        Move958(rocket, CardLocation.MonsterZone, 2);
        if (line == RocketRitual.RocketDefence) rocket.Position = (int)CardPosition.FaceUpDefence;
        if (line == RocketRitual.DisabledRocket) Set(rocket, "Disabled", 1);
        SpecialSummon(rocket);
        var offers = Enemy.GetFaceupMonsters().ToList();
        if (line == RocketRitual.Reversed) offers.Reverse();
        Check(_ai.OnSelectYesNo(Rocket * 16 + 3), "take the offered Rocket reduction under " + line);
        var target = Pick(HintMsg.Faceup, offers.ToArray());
        bool attack = line == RocketRitual.Battle || line == RocketRitual.Reversed;
        Check(target == (attack ? ritual : boss) && offers.Contains(target) && !_ai.HaveSelectedCards(),
            "t02 #49 reduce the beatable Ritual only with a live Rocket attack under " + line);
        Set(target, "Attack", target.Attack - 1500);
        End();
        if (!attack) return;

        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = _duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
        battle.AttackableCards.Add(rocket);
        var choice = _ai.OnSelectBattleCmd(battle);
        Check(choice.Action == BattlePhaseAction.BattleAction.Attack && choice.Index == 0
            && Pick(HintMsg.AttackTarget, boss, ritual) == ritual && ritual.Attack == 1100
            && boss.Attack == 4100 && !_ai.HaveSelectedCards(), "attack the reduced Ritual through Barrier");
        Check(_ai.OnSelectEffectYn(rocket, Rocket * 16 + 2), "use Rocket's attack declaration search");
        Chain(rocket, Rocket * 16 + 2);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Fisherman)).IsCode(Fisherman)
            && !_ai.HaveSelectedCards(), "find Fisherman among the offered Level 4 Warriors");
        End();
    }

    private void FollowUp()
    {
        var knight = Place(Knight, CardLocation.MonsterZone);
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var dark = Card(Dark);
        var robber = Card(Robber);
        var picks = _ai.OnSelectCard(new[] { Card(Box), robber, dark, Card(Dark) }, 1, 2, HintMsg.AddToHand, false);
        Check(picks.SequenceEqual(new[] { dark, robber }), "Knight adds two distinct names");
        Check(_ai.OnSelectCard(new[] { Card(Box), robber }, 0, 1, HintMsg.AddToHand, true).Single() == robber,
            "finishable subgroup picks the second name");
        Check(Pick(HintMsg.Discard, Card(Dark, CardLocation.Hand), Card(Robber, CardLocation.Hand)).Id == Robber,
            "discard reusable Graverobber");
        End();
        Chain(Card(Panther, CardLocation.MonsterZone));
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1, "Panther chooses the recruitment option");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Knight), Card(Jinzo)).Id == Jinzo, "avoid a spent Knight search");
        End();
        _duel.Turn++;
        _ai.OnNewTurn();
        Chain(Card(Panther, CardLocation.MonsterZone));
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Jinzo), Card(Knight)).Id == Knight, "Knight priority resets");
        End();
        var enemy = Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        var weaker = Place(Rocket, CardLocation.MonsterZone, 1, 1);
        Chain(Card(Rocket, CardLocation.Hand));
        Check(Pick(HintMsg.ToGrave, Card(Box), Card(Robber)).Id == Robber, "Rocket sends reusable trap as cost");
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectYesNo(Rocket * 16 + 3) && Pick(HintMsg.Faceup, weaker, enemy) == enemy,
            "Rocket weakens highest offered ATK");
        Set(enemy, "Attack", 0);
        Set(weaker, "Attack", 0);
        Check(!_ai.OnSelectYesNo(Rocket * 16 + 3), "decline pointless reduction");
        End();
        _duel.Player = 1;
        Chain(Card(Box, CardLocation.SpellZone), Box * 16 + 1);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Jinzo), Card(Fisherman)).Id == Fisherman, "Box summons Fisherman into an enemy board");
        End();
        Chain(Card(Robber, CardLocation.SpellZone));
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectYesNo(Robber * 16 + 2), "accept optional Graverobber revival");
        ClientCard publicGrave = Card(BlueEyes, CardLocation.Grave, 1);
        Check(Pick(HintMsg.SpSummon, Card(Wizard, CardLocation.Grave), publicGrave) == publicGrave,
            "Graverobber can use a stronger public opposing GY offer");
    }

    private void GraverobberAndKnight()
    {
        var robber = Place(Robber, CardLocation.Grave);
        var unusable = Place(6498706, CardLocation.Grave, 0, 1);
        Check(!_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "keep Graverobber without a useful set target");
        var duster = Place(18144506, CardLocation.Grave, 0, 1);
        Check(_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "recover a public opposing staple");
        Chain(robber, Robber * 16 + 1);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Set, unusable, duster) == duster, "prefer the supported public spell");
        Check(Pick(HintMsg.Set, duster, Card(Dark, CardLocation.Grave)).Id == Dark,
            "recover our Dark Time Wizard first");
        End();
        var knight = Place(Knight, CardLocation.MonsterZone);
        var defender = Place(Wizard, CardLocation.MonsterZone, 0, 1);
        knight.CanDirectAttack = true;
        Enemy.LifePoints = 1650;
        Check(_ai.Executor.OnSelectAttackTarget(knight, new[] { defender }) != null &&
            _ai.OnSelectBattleDirectAttack(), "Knight chooses lethal direct damage when offered");
    }

    private enum KnightDirect
    {
        Normal, Boosted, Defence, Lethal, OneShort, Mixed, DisabledPhantom, CoveredPhantom,
        Unknown, DisabledKnight, OtherAttacker, ZeroAttack, Backrow, Pain, NoOffer
    }

    private void DirectAgainstPhantom(KnightDirect line)
    {
        // directLow and directDiag. The host asks description 31 after a defender was chosen.
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var attacker = Place(line == KnightDirect.OtherAttacker ? Fisherman : Knight, CardLocation.MonsterZone, 1);
        bool ordinary = line == KnightDirect.Lethal || line == KnightDirect.OneShort;
        var defender = Place(ordinary ? Wizard : line == KnightDirect.Unknown ? 0 : 80453041,
            CardLocation.MonsterZone, 2, 1);
        if (line == KnightDirect.Boosted) Set(attacker, "Attack", 5300);
        if (line == KnightDirect.ZeroAttack) Set(attacker, "Attack", 0);
        if (line == KnightDirect.DisabledKnight) Set(attacker, "Disabled", 1);
        if (line == KnightDirect.DisabledPhantom) Set(defender, "Disabled", 1);
        if (line == KnightDirect.CoveredPhantom) defender.Position = (int)CardPosition.FaceDownDefence;
        if (line == KnightDirect.Defence) defender.Position = (int)CardPosition.FaceUpDefence;
        if (line == KnightDirect.Mixed) Place(Wizard, CardLocation.MonsterZone, 1, 1);
        if (line == KnightDirect.Backrow) Place(0, CardLocation.SpellZone, 2, 1);
        if (line == KnightDirect.Pain) Place(65261141, CardLocation.SpellZone, 2, 1);
        if (line == KnightDirect.NoOffer)
        {
            // With no direct prompt, the normal mandatory target selection still applies.
            Check(_ai.Executor.OnSelectAttackTarget(attacker, new[] { defender }) != null
                && !attacker.CanDirectAttack && !_ai.Executor.OnSelectBattleDirectAttack(attacker, false)
                && Pick(HintMsg.AttackTarget, defender) == defender, "keep the offered defender without direct permission");
            return;
        }

        if (ordinary)
        {
            attacker.CanDirectAttack = true;
            Enemy.LifePoints = line == KnightDirect.Lethal ? 1700 : 1701;
            Check(_ai.Executor.OnSelectAttackTarget(attacker, new[] { defender }) != null
                && _ai.OnSelectBattleDirectAttack() == (line == KnightDirect.Lethal),
                "preserve Knight's direct lethal boundary against an ordinary target at " + Enemy.LifePoints);
            return;
        }
        if (line == KnightDirect.Normal || line == KnightDirect.Boosted)
        {
            Place(Panther, CardLocation.MonsterZone, 2).Attacked = true;
            Place(Rocket, CardLocation.MonsterZone, 3);
            Covered(Magic, 1);
            Covered(Magic, 2);
            Covered(Box, 3);
        }
        _ai.Attack(attacker, defender);
        bool accept = line == KnightDirect.Normal || line == KnightDirect.Boosted || line == KnightDirect.Defence;
        Check(_ai.OnSelectBattleDirectAttack() == accept && attacker.CanDirectAttack,
            "answer the late direct prompt with a pending defender at " + attacker.Attack + " ATK under " + line);
    }

    private enum KnightYubel
    {
        Pair, Reversed, Mixed, MixedWizard, DisabledYubel, DisabledSpirit, DisabledKnight,
        ChangedAttack, Defence, SameSpirit, Unknown, ThirdCovered, Backrow, Pain, NoOffer
    }

    private void DirectAgainstYubelPair(KnightYubel line)
    {
        // S_822144014 #149 and spiritDiagC. Description 31 arrives with a defender pending.
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        Enemy.LifePoints = line == KnightYubel.Pair ? 4800 : 6000;
        var knight = Place(Knight, CardLocation.MonsterZone);
        if (line == KnightYubel.Pair)
        {
            Place(Queen, CardLocation.MonsterZone, 1);
            Place(Exceed, CardLocation.MonsterZone, 2);
            Place(Rocket, CardLocation.MonsterZone, 3);
            Covered(Box, 1);
            Covered(Dark, 2);
            Covered(Robber, 3);
        }

        bool mixed = line == KnightYubel.Mixed || line == KnightYubel.MixedWizard;
        bool reversed = line == KnightYubel.Reversed || line == KnightYubel.Mixed;
        int other = mixed ? Rocket : line == KnightYubel.Unknown ? 0 : line == KnightYubel.SameSpirit ? 90829280 : 78371393;
        var partner = Place(other, CardLocation.MonsterZone, reversed ? 3 : 1, 1);
        var spirit = Place(90829280, CardLocation.MonsterZone, reversed ? 1 : 3, 1);
        if (mixed)
        {
            // mixedDiagC also has Time Wizard. Knight can remove Rocket and deal 200.
            if (line == KnightYubel.MixedWizard) Place(Wizard, CardLocation.MonsterZone, 2, 1);
            var targets = Enemy.GetMonsters();
            Check(_ai.Executor.OnSelectAttackTarget(knight, targets.OrderByDescending(c => c.Attack).ToList()) != null
                && !_ai.OnSelectBattleDirectAttack() && knight.CanDirectAttack
                && Pick(HintMsg.AttackTarget, targets.ToArray()) == partner,
                "keep Knight's legal Rocket target beside Spirit under " + line);
            return;
        }

        if (line == KnightYubel.DisabledYubel) Set(partner, "Disabled", 1);
        if (line == KnightYubel.DisabledSpirit) Set(spirit, "Disabled", 1);
        if (line == KnightYubel.DisabledKnight) Set(knight, "Disabled", 1);
        if (line == KnightYubel.ChangedAttack) Set(partner, "Attack", 500);
        if (line == KnightYubel.Defence) partner.Position = (int)CardPosition.FaceUpDefence;
        if (line == KnightYubel.ThirdCovered) Place(0, CardLocation.MonsterZone, 2, 1);
        if (line == KnightYubel.Backrow) Place(0, CardLocation.SpellZone, 2, 1);
        if (line == KnightYubel.Pain) Place(65261141, CardLocation.SpellZone, 2, 1);
        _ai.Attack(knight, spirit);
        if (line == KnightYubel.NoOffer)
        {
            Check(!knight.CanDirectAttack && !_ai.Executor.OnSelectBattleDirectAttack(knight, false)
                && Pick(HintMsg.AttackTarget, partner, spirit) == spirit, "keep Spirit without a direct offer");
            return;
        }

        bool accept = line == KnightYubel.Pair || line == KnightYubel.Reversed;
        Check(_ai.OnSelectBattleDirectAttack() == accept && knight.CanDirectAttack,
            "answer Knight's late direct prompt beside Spirit under " + line);
    }

    private enum QueenNormal
    {
        Walls, Boosted, AlreadyLethal, LowRoll, Withdrawn, Exact, Short, DiceExact, DiceShort,
        NoDice, NegatedDice, UnevenDice, PriorQueen, Main2, NoBattle, Monster, UnknownMonster,
        CoveredSpell, Swords, Defence, Attacked, Disabled
    }

    private void QueenFinishHistory(QueenNormal line, bool walls, int boost)
    {
        // S_822144030 #180-190 and stop49a-d #47-57. Preserve contact, recovery and the Robber set.
        var knight = Place(Knight, CardLocation.MonsterZone, 1);
        var fish = Place(Fisherman, CardLocation.MonsterZone, walls ? 3 : 2);
        if (walls)
        {
            Place(Rocket, CardLocation.MonsterZone, 0);
            Place(Rocket, CardLocation.MonsterZone, 2);
            Place(Rocket, CardLocation.Hand);
            Place(Box, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceUp;
            Covered(Dark, 2);
            Place(16528181, CardLocation.SpellZone, 2, 1).Position = (int)CardPosition.FaceUp;
            Place(26984177, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
            foreach (int id in new[] { Wizard, 24224830, Fisherman, Deployment, Wizard, Jinzo })
                Place(id, CardLocation.Grave, Bot.Graveyard.Count);
            foreach (int id in new[] { Knight, Robber, Knight, Robber })
                Bot.Banished.Add(Place(id, CardLocation.Removed, Bot.Banished.Count));
        }
        else
        {
            Place(Duster, CardLocation.Hand);
            Covered(10045474, 3);
            var dice = Covered(Dice, 1);
            dice.Position = (int)CardPosition.FaceUp;
            Chain(dice, Dice * 16);
            End();
            Bot.SpellZone[1] = null;
            dice.Location = CardLocation.Grave;
            Bot.Graveyard.Add(dice);
            Set(knight, "Attack", 1700 + boost);
            Set(fish, "Attack", 1850 + boost);
            var rocket = Place(Rocket, CardLocation.Hand, 1);
            Chain(rocket, Rocket * 16);
            var robber = Place(Robber, CardLocation.Grave, 1);
            Chain(robber, Robber * 16 + 1);
            Bot.Graveyard.Remove(robber);
            robber.Location = CardLocation.Removed;
            Bot.Banished.Add(robber);
            Covered(Box, 2);
            Bot.Hand.Remove(rocket);
            rocket.Location = CardLocation.MonsterZone;
            rocket.Sequence = 3;
            Bot.MonsterZone[3] = rocket;
            SpecialSummon(rocket);
            Set(rocket, "Attack", 1500 + boost);
            End();
        }

        var main = RocketMenu(new ClientCard[0], Bot.Hand.Where(c => c.IsCode(Rocket)).ToArray());
        foreach (var queen in Bot.ExtraDeck.Where(c => c.IsCode(Queen)))
        {
            queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
            main.SpecialSummonableCards.Add(queen);
        }
        var action = _ai.OnSelectIdleCmd(main);
        var materials = Bot.GetMonsters();
        Check(action.Action == MainPhaseAction.MainAction.SpSummon && main.SpecialSummonableCards[action.Index].IsCode(Queen)
            && Pick(HintMsg.FusionMaterial, materials.ToArray()) == knight
            && Pick(HintMsg.FusionMaterial, materials.Where(c => c != knight).ToArray()) == fish,
            "contact Queen with Knight and Fisherman before the final normal under " + line);
        foreach (var card in new[] { knight, fish })
        {
            Bot.MonsterZone[card.Sequence] = null;
            card.Location = CardLocation.Grave;
            card.Sequence = Bot.Graveyard.Count;
            Set(card, "Attack", card.Data.Attack);
            Bot.Graveyard.Add(card);
        }
        _ai.CleanSelectMaterials(); // GameBehavior.OnSpSummoning ends contact selection.
        var boss = Place(Queen, CardLocation.MonsterZone, walls ? 1 : 2);
        boss.LastLocation = CardLocation.Extra;
        SpecialSummon(boss);
        Set(boss, "Attack", 2600 + boost);
        Chain(boss, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var offered = Bot.Graveyard.AsEnumerable().Reverse().Where(c => c.IsCode(Fisherman, Knight, Jinzo, Dice))
            .Concat(Bot.Banished.AsEnumerable().Reverse()).ToList();
        var picks = _ai.OnSelectCard(offered, 1, 2, HintMsg.AddToHand, false);
        var defense = Bot.Banished.Last(c => c.IsCode(Robber));
        Check(picks.Count == 2 && picks[0] == defense && picks[1] == fish,
            "recover Robber and the offered Fisherman under " + line);
        Bot.Banished.Remove(defense);
        Bot.Graveyard.Remove(fish);
        defense.Location = fish.Location = CardLocation.Hand;
        Bot.Hand.Insert(walls ? 0 : 1, fish);
        Bot.Hand.Insert(walls ? 0 : 2, defense);
        End();

        for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
        main = RocketMenu(new ClientCard[0], Bot.Hand.Where(c => c.IsMonster()).ToArray());
        if (walls) main.ReposableCards.Add(Bot.MonsterZone[2]);
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == defense,
            "set the recovered Robber before considering a normal under " + line);
        Bot.Hand.Remove(defense);
        defense.Location = CardLocation.SpellZone;
        defense.Position = (int)CardPosition.FaceDown;
        defense.Sequence = walls ? 3 : 1;
        Bot.SpellZone[defense.Sequence] = defense;
    }

    private void NormalAfterQueen(QueenNormal line)
    {
        bool walls = line == QueenNormal.Walls || line == QueenNormal.Withdrawn;
        bool native = line == QueenNormal.Boosted || line == QueenNormal.AlreadyLethal || line == QueenNormal.LowRoll;
        _duel.Turn = walls ? 4 : 3;
        Bot.LifePoints = walls ? 7800 : 8000;
        Enemy.LifePoints = walls ? 6000 : 8000;
        if (walls || native)
        {
            int boost = walls ? 0 : line == QueenNormal.AlreadyLethal ? 2000 : line == QueenNormal.LowRoll ? 1000 : 1400;
            QueenFinishHistory(line, walls, boost);
        }
        else
        {
            bool adjusted = line == QueenNormal.DiceExact || line == QueenNormal.DiceShort
                || line == QueenNormal.NoDice || line == QueenNormal.NegatedDice || line == QueenNormal.UnevenDice;
            if (adjusted && line != QueenNormal.NoDice)
            {
                Chain(Card(Dice, CardLocation.Hand), Dice * 16);
                End(line == QueenNormal.NegatedDice);
            }
            var queen = Place(Queen, CardLocation.MonsterZone, 2);
            queen.LastLocation = CardLocation.Extra;
            SpecialSummon(queen);
            if (line == QueenNormal.PriorQueen)
            {
                _duel.Turn += 2;
                _ai.OnNewTurn();
                _ai.OnNewPhase();
            }
            var rocket = Place(Rocket, CardLocation.MonsterZone, 3);
            Place(Fisherman, CardLocation.Hand);
            if (adjusted)
            {
                // A 6100 board reaches 8950 only with the continuing field boost.
                Set(queen, "Attack", 3600);
                Set(rocket, "Attack", line == QueenNormal.UnevenDice ? 2300 : 2500);
                if (line == QueenNormal.DiceExact) Enemy.LifePoints = 8950;
                if (line == QueenNormal.DiceShort) Enemy.LifePoints = 8951;
            }
            else Enemy.LifePoints = line == QueenNormal.Short ? 5951 : 5950;
            if (line == QueenNormal.Monster) Place(Wizard, CardLocation.MonsterZone, 1, 1);
            if (line == QueenNormal.UnknownMonster) Place(0, CardLocation.MonsterZone, 1, 1);
            if (line == QueenNormal.CoveredSpell) Place(0, CardLocation.SpellZone, 1, 1);
            if (line == QueenNormal.Swords) Place(72302403, CardLocation.SpellZone, 1, 1);
            if (line == QueenNormal.Defence) rocket.Position = (int)CardPosition.FaceUpDefence;
            if (line == QueenNormal.Attacked) queen.Attacked = true;
            if (line == QueenNormal.Disabled) Set(rocket, "Disabled", 1);
            if (line == QueenNormal.Main2)
            {
                _duel.Phase = DuelPhase.Main2;
                _ai.OnNewPhase();
            }
        }

        // #193 and stop49 #60. Rebuild the legal normal menu after setting Robber.
        for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
        var normals = Bot.Hand.Where(c => c.IsMonster() && (line != QueenNormal.Withdrawn || !c.IsCode(Fisherman))).ToArray();
        var main = RocketMenu(new ClientCard[0], normals);
        if (walls) main.ReposableCards.Add(Bot.MonsterZone[2]);
        main.CanBattlePhase = line != QueenNormal.NoBattle && line != QueenNormal.Main2;
        var action = _ai.OnSelectIdleCmd(main);
        bool finish = line == QueenNormal.Walls || line == QueenNormal.Boosted || line == QueenNormal.LowRoll
            || line == QueenNormal.Exact || line == QueenNormal.DiceExact;
        if (finish)
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index].IsCode(Fisherman),
                "normal Fisherman to finish after Queen under " + line);
        else
            Check(action.Action == (main.CanBattlePhase ? MainPhaseAction.MainAction.ToBattlePhase : MainPhaseAction.MainAction.ToEndPhase),
                "preserve the existing phase choice after Queen under " + line);
    }

    private enum RobberFallback
    {
        Impulse, Reversed, Warning, Deflector, NoCost, PreviousTurn, CoveredLast, SpareLast, NoNormal,
        NoSpace, OtherSet, LiveDark, OwnSleepy, OwnBox, OwnLast, PriorTarget, Stopped, Withdrawn
    }

    private enum HeldReset
    {
        Sole, Reverse, Deflector, Warning, Impulse, NoWaboku, WarningOnly, NoRoll, NoNormal, SpareLast, PriorReset,
        Cyclone, LateDeflector, LateWarning, Withdrawn, Disabled, Defending, Stopped
    }

    private static void CheckHeldTrap()
    {
        foreach (HeldReset line in Enum.GetValues(typeof(HeldReset)))
            new DarkTimeWizardChecks().HeldResetAfterLast(line);
        new DarkTimeWizardChecks().OtherCoveredTrap();
    }

    private void OtherCoveredTrap()
    {
        // A previously set Magic Deflector is also a free-chain trap. It cannot stop battle damage.
        var other = Card(96474800, CardLocation.SpellZone);
        other.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = other;
        _duel.Player = 1;
        _duel.Turn++;
        _ai.OnNewTurn();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        Enemy.BattlingMonster = Place(RedEyes, CardLocation.MonsterZone, 2, 1);
        Bot.UnderAttack = true;
        _ai.OnAttack();
        Check(_ai.OnSelectChain(new[] { other }, new[] { 0 }, new bool[1], 0x1000) == -1,
            "leave an unrelated free-chain trap covered on attack");
    }

    private void HeldResetAfterLast(HeldReset line)
    {
        const int waboku = 12607053, deflector = 96474800, warning = 84749824, impulse = 40366667;
        var robber = Place(Robber, CardLocation.Grave);
        var pot = Place(55144522, CardLocation.Grave, 0, 1);
        var gold = Place(75500286, CardLocation.Grave, 1, 1);
        var bow = Place(4280258, CardLocation.MonsterZone, 6, 1);
        var hearts = Place(21848500, CardLocation.MonsterZone, 3, 1);
        Set(bow, "Attack", 0);
        if (line != HeldReset.NoRoll)
        {
            BanishMagic(Place(Magic, CardLocation.Grave, 1));
            Chain(Card(67750322, CardLocation.Hand, 1));
            _duel.NegatedChainIndexList.Add(1);
            End();
        }
        if (line != HeldReset.NoNormal)
        {
            var wizard = Place(Wizard, CardLocation.MonsterZone, 2);
            NormalSummon(wizard);
            Chain(hearts, 21848500 * 16);
            Bot.MonsterZone[2] = null;
            wizard.Location = CardLocation.Removed;
            Bot.Banished.Add(wizard);
            End();
        }
        if (line == HeldReset.SpareLast)
        {
            var spare = Place(Magic, CardLocation.Grave, 1);
            Place(waboku, CardLocation.Grave, 2, 1);
            var choice = _ai.OnSelectIdleCmd(RocketMenu(new[] { robber, spare }));
            Check(choice.Action == MainPhaseAction.MainAction.Activate && choice.Index == 1,
                "keep a second offered Last attempt before Waboku");
            return;
        }
        var offered = new List<ClientCard> { pot, gold };
        if (line == HeldReset.Cyclone)
            offered.Add(Place(8267140, CardLocation.Grave, 2, 1));
        if (line == HeldReset.Deflector || line == HeldReset.NoWaboku || line == HeldReset.LateDeflector)
            offered.Add(Place(deflector, CardLocation.Grave, 2, 1));
        if (line == HeldReset.Warning || line == HeldReset.WarningOnly || line == HeldReset.LateWarning)
            offered.Add(Place(warning, CardLocation.Grave, 2, 1));
        ClientCard trap = null;
        if (line != HeldReset.NoWaboku && line != HeldReset.WarningOnly)
        {
            trap = Place(waboku, CardLocation.Grave, Enemy.Graveyard.Count, 1);
            offered.Add(trap);
        }
        if (line == HeldReset.Impulse) offered.Add(Place(impulse, CardLocation.Grave, Enemy.Graveyard.Count, 1));
        if (line == HeldReset.PriorReset) offered.Add(Place(Dark, CardLocation.Grave, 1));
        if (line == HeldReset.Reverse || line == HeldReset.LateWarning || line == HeldReset.LateDeflector)
            offered.Reverse();
        var action = _ai.OnSelectIdleCmd(RocketMenu(new[] { robber }));
        bool reset = trap != null && line != HeldReset.NoRoll && line != HeldReset.NoNormal;
        Check((action.Action == MainPhaseAction.MainAction.Activate) == reset && !_ai.HaveSelectedCards(),
            "narrow Graverobber recovery under " + line);
        if (!reset) return;
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        if (line == HeldReset.Stopped)
        {
            End(true);
            Check(!_ai.HaveSelectedCards() && Bot.GetSpellCountWithoutField() == 0, "stopped Waboku reset leaves no pending set");
            return;
        }
        if (line == HeldReset.Withdrawn) offered.Remove(trap);
        _duel.SolvingChainIndex = 1;
        var expected = line == HeldReset.Impulse || line == HeldReset.PriorReset ? offered.Last() : trap;
        var selected = Pick(HintMsg.Set, offered.ToArray());
        Check(offered.Contains(selected) && (line == HeldReset.Withdrawn || selected == expected) && !_ai.HaveSelectedCards(),
            "select the exact offered trap after other resets under " + line);
        End();
        if (line != HeldReset.Sole && line != HeldReset.Disabled && line != HeldReset.Defending) return;

        Enemy.Graveyard.Remove(trap);
        trap.Controller = 0;
        trap.Location = CardLocation.SpellZone;
        trap.Sequence = 2;
        trap.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[2] = trap;
        _duel.Player = 1;
        _duel.Turn++;
        _ai.OnNewTurn();
        _duel.Phase = DuelPhase.Main1;
        _ai.OnNewPhase();
        Chain(Card(Deployment, CardLocation.SpellZone, 1));
        Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new bool[1], 0) == -1, "hold Waboku on Deployment");
        End();
        var dragon = Place(RedEyes, CardLocation.MonsterZone, 2, 1);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        // The native client retains phase 8 through declarations. 0x1000 is TIMING_ATTACK.
        Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new bool[1], 8) == -1, "hold before an attack");
        Enemy.BattlingMonster = bow;
        Bot.UnderAttack = true;
        _ai.OnAttack();
        Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new bool[1], 0x1000) == -1, "pass zero ATK Apollousa");
        if (line == HeldReset.Disabled) Set(trap, "Disabled", 1);
        if (line == HeldReset.Defending) Bot.BattlingMonster = Place(Rocket, CardLocation.MonsterZone, 2);
        Enemy.BattlingMonster = dragon;
        Bot.UnderAttack = true;
        _ai.OnAttack();
        Check(_ai.OnSelectChain(new[] { trap }, new[] { 0 }, new bool[1], 0x1000) == (line == HeldReset.Sole ? 0 : -1)
            && !_ai.HaveSelectedCards(), "respond to a live direct attack with the covered Waboku under " + line);
    }


    private void RobberAfterLast(RobberFallback line)
    {
        const int impulse = 40366667;
        // Two hand attempts were negated. Rocket paid Graverobber before its summon failed.
        var bow = Place(4280258, CardLocation.MonsterZone, 6, 1);
        var hearts = Place(21848500, CardLocation.MonsterZone, 3, 1);
        var knight = Place(Knight, CardLocation.Hand);
        var rocket = Place(Rocket, CardLocation.Hand, 1);
        Place(Fisherman, CardLocation.Hand, 2);
        Place(Fisherman, CardLocation.Hand, 3);
        Chain(knight, Knight * 16);
        Chain(bow, 4280258 * 16);
        _duel.NegatedChainIndexList.Add(1);
        End();
        Chain(rocket, Rocket * 16);
        var robber = Place(Robber, CardLocation.Grave);
        Chain(bow, 4280258 * 16);
        _duel.NegatedChainIndexList.Add(1);
        End();
        Set(bow, "Attack", 0);

        var pot = Place(55144522, CardLocation.Grave, 0, 1);
        var gold = Place(75500286, CardLocation.Grave, 1, 1);
        int id = line == RobberFallback.Warning ? 84749824 : line == RobberFallback.Deflector ? 96474800 : impulse;
        var trap = Place(id, CardLocation.Grave, 2, 1);
        if (line == RobberFallback.NoCost) Bot.Banished.Add(Place(Magic, CardLocation.Removed));
        else
        {
            var last = Place(Magic, CardLocation.Grave, 1);
            if (line == RobberFallback.Impulse)
            {
                var choice = _ai.OnSelectIdleCmd(RocketMenu(new[] { robber, last }));
                Check(choice.Action == MainPhaseAction.MainAction.Activate && choice.Index == 1,
                    "keep Last's graveyard attempt before Graverobber even with public Impulse");
            }
            BanishMagic(last);
            Chain(Card(67750322, CardLocation.Hand, 1));
            _duel.NegatedChainIndexList.Add(1);
            End();
            if (line == RobberFallback.CoveredLast) last.Position = (int)CardPosition.FaceDownDefence;
            if (line == RobberFallback.PreviousTurn)
            {
                _duel.Turn += 2;
                _ai.OnNewTurn();
                _ai.OnNewPhase();
            }
        }
        if (line != RobberFallback.NoNormal)
        {
            var wizard = Place(Wizard, CardLocation.MonsterZone, 2);
            NormalSummon(wizard);
            Chain(hearts, 21848500 * 16);
            Bot.MonsterZone[2] = null;
            wizard.Location = CardLocation.Removed;
            Bot.Banished.Add(wizard);
            End();
        }
        if (line == RobberFallback.SpareLast) Place(Magic, CardLocation.Grave);
        if (line == RobberFallback.NoSpace)
            for (int i = 0; i < 5; i++)
                Place(i < 2 ? Box : Sleepy, CardLocation.SpellZone, i).Position = (int)CardPosition.FaceDownDefence;
        if (line == RobberFallback.OtherSet) Place(10045474, CardLocation.Hand, Bot.Hand.Count);
        ClientCard better = null;
        if (line == RobberFallback.LiveDark) better = Place(Dark, CardLocation.Grave, 1);
        if (line == RobberFallback.OwnSleepy) better = Place(Sleepy, CardLocation.Grave, 1);
        if (line == RobberFallback.OwnBox)
        {
            better = Place(Box, CardLocation.Grave, 1);
            Place(Magic, CardLocation.Grave, 2);
        }
        if (line == RobberFallback.OwnLast)
        {
            _duel.Player = 1;
            _duel.Turn++;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            better = Place(Magic, CardLocation.Grave, 1);
            Check(_ai.OnSelectChain(new[] { robber }, new[] { Robber * 16 + 1 }, new bool[1], 0) == 0,
                "reset an available Last on the opposing turn");
        }
        if (line == RobberFallback.PriorTarget) better = Place(10045474, CardLocation.Grave, 3, 1);

        bool reset = line == RobberFallback.Impulse || line == RobberFallback.Reversed
            || line == RobberFallback.Stopped || line == RobberFallback.Withdrawn || better != null;
        if (line != RobberFallback.OwnLast)
        {
            var action = _ai.OnSelectIdleCmd(RocketMenu(new[] { robber }));
            Check((action.Action == MainPhaseAction.MainAction.Activate) == reset && !_ai.HaveSelectedCards(),
                "choose Graverobber only with a usable reset after Last under " + line);
        }
        if (!reset) return;
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        if (line == RobberFallback.Stopped)
        {
            End(true);
            Check(!_ai.HaveSelectedCards() && Bot.GetSpellCountWithoutField() == 0, "stopped reset leaves no pending set");
            return;
        }
        _duel.SolvingChainIndex = 1;
        var offered = new List<ClientCard> { pot, gold, trap };
        if (better != null) offered.Add(better);
        if (line == RobberFallback.OwnBox) offered.Add(Bot.Graveyard.Single(c => c.IsCode(Magic)));
        if (line == RobberFallback.Reversed) offered.Reverse();
        if (line == RobberFallback.Withdrawn) offered.Remove(trap);
        var selected = Pick(HintMsg.Set, offered.ToArray());
        Check(offered.Contains(selected) && (line == RobberFallback.Withdrawn || selected == (better ?? trap))
            && !_ai.HaveSelectedCards(), "choose the exact offered reset at resolution under " + line);
        End();
        if (line != RobberFallback.Impulse) return;

        Enemy.Graveyard.Remove(trap);
        trap.Controller = 0;
        trap.Location = CardLocation.SpellZone;
        trap.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[2] = trap;
        _duel.Player = 1;
        _duel.Turn++;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Chain(Place(Sleepy, CardLocation.SpellZone, 1));
        Check(!_ai.OnSelectEffectYn(trap, impulse * 16), "do not negate our own summon effect");
        End();
        Chain(Card(Deployment, CardLocation.SpellZone, 1));
        Check(!_ai.OnSelectEffectYn(Card(impulse, CardLocation.Hand), impulse * 16), "no Impulse from hand");
        Check(_ai.OnSelectChain(new[] { trap }, new[] { impulse * 16 }, new bool[1], 0) == 0,
            "answer opposing Deployment with the trap actually offered from our backrow");
        End();
    }

    private enum CrypterLine
    {
        Arena, Native, Charged, DisabledBow, NoBow, NoFuel, CoveredFuel, Unrelated, NoCrypter,
        DisabledCrypter, NoLast, LastNotOffered, NoPantherOffer, NoFisherman, SpentFisherman,
        FreshKnight, FreshRocket, Body, Clear, Alone
    }

    private void RefreshHand(params int[] ids)
    {
        // OnShuffleHand reuses the slots. Refresh the card queries before the next menu.
        for (int i = 0; i < ids.Length; i++)
        {
            var c = Bot.Hand[i];
            c.SetId(ids[i]);
            foreach (string field in new[] { "Type", "Level", "Attribute", "Attack", "Defense" })
                Set(c, field, (int)typeof(NamedCard).GetProperty(field).GetValue(c.Data));
        }
    }

    private void PantherBeforeWizard(CrypterLine line)
    {
        // S_226029804 #57-65 and malP #29-37. Both hand effects failed and the field search is fresh.
        bool arena = line == CrypterLine.Arena;
        bool native = line == CrypterLine.Native;
        Enemy.LifePoints = arena ? 9300 : 6200;
        if (arena)
        {
            Chain(Card(23434538, CardLocation.Hand, 1));
            End();
            Place(69272449, CardLocation.MonsterZone, 0, 1);
            Place(95454996, CardLocation.MonsterZone, 1, 1);
            Set(Place(39138610, CardLocation.MonsterZone, 3, 1), "Attack", 2800);
            Place(68059897, CardLocation.MonsterZone, 4, 1);
            Place(0, CardLocation.SpellZone, 4, 1);
            foreach (int id in new[] { 20938824, 73628505, 59859086, 30118811, 96676583, 3723262, 23434538, 20726052 })
                Place(id, CardLocation.Grave, Enemy.Graveyard.Count, 1);
            Enemy.Banished.Add(Card(30342076, CardLocation.Removed, 1));
            Enemy.Banished.Add(Card(32061192, CardLocation.Removed, 1));
        }
        else Place(75500286, CardLocation.Grave, 0, 1); // Gold Sarcophagus keeps Robber legally available.
        var bow = Place(4280258, CardLocation.MonsterZone, 6, 1);
        Set(bow, "Attack", 1600);
        var crypter = Place(21848500, CardLocation.MonsterZone, arena ? 2 : 3, 1);
        Place(0, CardLocation.SpellZone, 2, 1);
        Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
        int banished = line == CrypterLine.CoveredFuel ? 0 : line == CrypterLine.Unrelated ? 30342076 : 93453053;
        var fuel = Card(banished, CardLocation.Removed, 1);
        fuel.Sequence = Enemy.Banished.Count;
        if (line != CrypterLine.NoFuel) Enemy.Banished.Add(fuel);

        var h = Bot.Hand;
        foreach (int id in new[] { Knight, Fisherman, Magic, Rocket, Panther, Wizard })
            Place(id, CardLocation.Hand, h.Count);
        if (arena || native)
        {
            var opening = RocketMenu(new[] { h[0], h[3], h[2] }, h[1], h[3], h[4], h[5]);
            var first = _ai.OnSelectIdleCmd(opening);
            Check(first.Action == MainPhaseAction.MainAction.Activate && opening.ActivableCards[first.Index] == h[0],
                "try Knight before Rocket under " + line);
        }
        if (line != CrypterLine.FreshKnight)
        {
            Chain(h[0], Knight * 16);
            if (arena || native)
                Check(Pick(HintMsg.Confirm, h[1], h[2], h[3], h[4]) == h[3], "reveal Rocket under " + line);
            if (arena) RefreshHand(Rocket, Knight, Magic, Panther, Fisherman, Wizard);
            if (native) RefreshHand(Knight, Magic, Fisherman, Rocket, Panther, Wizard);
            Chain(bow, 4280258 * 16);
            _duel.NegatedChainIndexList.Add(1);
            End();
        }
        Set(bow, "Attack", 800);
        if (native) RefreshHand(Panther, Fisherman, Rocket, Magic, Wizard, Knight);
        else RefreshHand(Wizard, Magic, Fisherman, Panther, Knight, Rocket);
        var rocket = h.Single(c => c.IsCode(Rocket));
        if (arena || native)
        {
            var follow = RocketMenu(new[] { rocket, h.Single(c => c.IsCode(Magic)) },
                h.Where(c => c.IsMonster() && c.Id != Knight).ToArray());
            var second = _ai.OnSelectIdleCmd(follow);
            Check(second.Action == MainPhaseAction.MainAction.Activate && follow.ActivableCards[second.Index] == rocket,
                "spend Rocket into the last 800 ATK under " + line);
        }
        if (line != CrypterLine.FreshRocket)
        {
            Chain(rocket, Rocket * 16);
            if (arena || native)
            {
                var ids = new[] { Robber, Robber, Box, Box, Magic, Magic, Dice, Dice, Dark, Dark, Dark, Sleepy, Sleepy, Sleepy };
                Check(Pick(HintMsg.ToGrave, ids.Select(id => Card(id)).ToArray()).IsCode(Robber),
                    "send Robber before the second negation under " + line);
            }
            Chain(bow, 4280258 * 16);
            _duel.NegatedChainIndexList.Add(1);
            End();
        }
        var robber = Place(Robber, CardLocation.Grave);
        Set(bow, "Attack", line == CrypterLine.Charged ? 800 : 0);
        if (line == CrypterLine.DisabledBow) Set(bow, "Disabled", 1);
        if (line == CrypterLine.NoBow) Enemy.MonsterZone[6] = null;
        if (line == CrypterLine.DisabledCrypter) Set(crypter, "Disabled", 1);
        if (line == CrypterLine.NoCrypter) Enemy.MonsterZone[crypter.Sequence] = null;
        if (line == CrypterLine.Body) Place(Fisherman, CardLocation.MonsterZone, 1);
        if (line == CrypterLine.Clear)
        {
            Array.Clear(Enemy.MonsterZone, 0, Enemy.MonsterZone.Length);
            Array.Clear(Enemy.SpellZone, 0, Enemy.SpellZone.Length);
        }
        if (arena) RefreshHand(Magic, Knight, Wizard, Panther, Fisherman, Rocket);
        else RefreshHand(Panther, Wizard, line == CrypterLine.NoFisherman ? Jinzo : Fisherman,
            Knight, Rocket, line == CrypterLine.NoLast ? RedEyes : Magic);
        var panther = h.Single(c => c.IsCode(Panther));
        var wizard = h.Single(c => c.IsCode(Wizard));
        var last = h.FirstOrDefault(c => c.IsCode(Magic));
        if (line == CrypterLine.SpentFisherman)
        {
            Chain(h.Single(c => c.IsCode(Fisherman)), Fisherman * 16);
            End(true);
        }
        if (line == CrypterLine.Alone)
        {
            foreach (var c in h.Where(c => c != panther && c != last).ToList()) h.Remove(c);
            for (int i = 0; i < h.Count; i++) h[i].Sequence = i;
            var lone = RocketMenu(new[] { robber }, panther);
            var choice = _ai.OnSelectIdleCmd(lone);
            Check(choice.Action == MainPhaseAction.MainAction.SetSpell && lone.SpellSetableCards[choice.Index] == last,
                "hold a lone Panther with no monster to release");
            return;
        }
        var spells = last == null || line == CrypterLine.LastNotOffered ? new[] { robber } : new[] { last, robber };
        var normals = h.Where(c => c.IsCode(Wizard, Panther, Fisherman, Rocket)
            && (line != CrypterLine.NoPantherOffer || c != panther)).ToArray();
        var menu = RocketMenu(spells, normals);
        var action = _ai.OnSelectIdleCmd(menu);
        if (line == CrypterLine.NoPantherOffer)
            Check(action.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[action.Index] == last,
                "keep Last when the Panther normal is not offered");
        else
        {
            var expected = arena || native || line == CrypterLine.Clear ? panther : wizard;
            Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index] == expected
                && !_ai.HaveSelectedCards(), "normal " + expected.Name + " under " + line);
        }
        if (native) RecruitPastCrypter(panther, wizard, last, robber, crypter, fuel);
    }

    private void RecruitPastCrypter(ClientCard panther, ClientCard wizard, ClientCard last, ClientCard robber,
        ClientCard crypter, ClientCard fuel)
    {
        // malP #40-48. The release happens before Crypter returns its targeted banished card.
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[2] = panther;
        panther.Sequence = 2;
        NormalSummon(panther);
        for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
        Check(_ai.OnSelectChain(new[] { last, robber, panther }, new[] { Magic * 16, Robber * 16 + 1, Panther * 16 },
            new bool[3], 64) == 2, "activate Panther on the summon window before Wizard would have priority");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, Bot.Hand.Where(c => c.IsMonster()).ToArray()) == wizard
            && _ai.OnSelectOption(new[] { Panther * 16 + 2, Panther * 16 + 3 }) == 0,
            "release hand Wizard for Panther's summon mode");
        Bot.Hand.Remove(wizard);
        wizard.Location = CardLocation.Grave;
        Bot.Graveyard.Add(wizard);
        for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
        Chain(crypter, 21848500 * 16);
        _duel.CurrentChainInfo.Last().Targets.Add(fuel);
        _duel.ChainTargets.Add(fuel);
        Check(_ai.OnSelectChain(new[] { last, robber }, new[] { Magic * 16, Robber * 16 + 1 }, new bool[2], 0) == -1,
            "keep Last while Crypter targets its banished card");
        Enemy.Banished.Remove(fuel);
        Bot.MonsterZone[2] = null;
        panther.Location = CardLocation.Removed;
        Bot.Banished.Add(panther);
        _ai.OnMove(panther, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Removed);
        _duel.SolvingChainIndex = 1;
        var deck = new[] { Fisherman, Rocket, Rocket, Knight, Knight, Jinzo }.Select(id => Card(id)).ToArray();
        for (int i = 0; i < deck.Length; i++) deck[i].Sequence = i;
        var eligible = deck.Concat(Bot.Hand.Where(c => c.IsMonster())).ToArray();
        Check(Pick(HintMsg.SpSummon, eligible) == deck[3], "resolve banished Panther for the first offered deck Knight");
        _ai.CleanSelectMaterials();
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        SpecialSummon(knight);
        End();
        Check(_ai.OnSelectEffectYn(knight, Knight * 16 + 1), "use Knight's separate on-summon search");
        Chain(knight, Knight * 16 + 1);
        var fish = Bot.Hand.Single(c => c.IsCode(Fisherman));
        Check(_ai.OnSelectChain(new[] { fish, last, robber }, new[] { Fisherman * 16, Magic * 16, Robber * 16 + 1 },
            new bool[3], 0) == 0, "follow the Crypter activation with Fisherman above Knight");
    }

    private void MalissWizardControl()
    {
        // S_226029924 #50-54. Sleepy was stopped, no Last, no Crypter and both negates remain.
        Enemy.LifePoints = 6200;
        Place(68059897, CardLocation.MonsterZone, 1, 1);
        Set(Place(39138610, CardLocation.MonsterZone, 2, 1), "Attack", 3300);
        Place(95454996, CardLocation.MonsterZone, 3, 1);
        Set(Place(4280258, CardLocation.MonsterZone, 6, 1), "Attack", 1600);
        Place(0, CardLocation.SpellZone, 2, 1);
        Place(0, CardLocation.SpellZone, 3, 1);
        Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
        Place(40366667, CardLocation.Grave, 0, 1);
        Place(10045474, CardLocation.Grave);
        Place(Sleepy, CardLocation.Grave, 1);
        Bot.Banished.Add(Place(14558127, CardLocation.Removed));
        var panther = Place(Panther, CardLocation.Hand);
        var wizard = Place(Wizard, CardLocation.Hand, 1);
        var fish = Place(Fisherman, CardLocation.Hand, 2);
        var menu = RocketMenu(new ClientCard[0], panther, wizard, fish);
        var choice = _ai.OnSelectIdleCmd(menu);
        Check(choice.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[choice.Index] == wizard,
            "retain Wizard without Crypter or Last against a live Apollousa");
        Bot.Hand.Remove(wizard);
        wizard.Location = CardLocation.MonsterZone;
        wizard.Sequence = 2;
        Bot.MonsterZone[2] = wizard;
        Set(wizard, "Attack", 400);
        NormalSummon(wizard);
        Check(_ai.OnSelectIdleCmd(RocketMenu(new[] { wizard })).Action == MainPhaseAction.MainAction.Activate,
            "retain the offered Wizard ignition against a live Apollousa");
    }

    private void QueenBeforeFisherman()
    {
        // S_226029844 #16-25. Three covered cards, no opposing monster. Contact before the normal.
        foreach (int i in new[] { 1, 2, 3 }) Place(0, CardLocation.SpellZone, i, 1);
        Place(Sleepy, CardLocation.Grave);
        Place(RedEyes, CardLocation.Hand);
        Place(24224830, CardLocation.Hand, 1);
        Place(Box, CardLocation.Hand, 2);
        var fish = Place(Fisherman, CardLocation.Hand, 3);
        var wizard = Place(Wizard, CardLocation.Hand, 4);
        var sheep = new[] { Token(1, Sheep + 1), Token(2, Sheep), Token(3, Sheep + 2) };
        var menu = RocketMenu(new ClientCard[0], fish, wizard);
        foreach (var q in Bot.ExtraDeck.Where(c => c.IsCode(Queen)))
        {
            q.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(q);
        }
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.SpSummon
            && _ai.OnSelectCard(sheep, 1, 1, HintMsg.FusionMaterial, true).Single() == sheep[0]
            && _ai.OnSelectCard(sheep.Skip(1).ToArray(), 1, 1, HintMsg.FusionMaterial, true).Single() == sheep[1],
            "keep contact Queen with two Sheep against covered backrow");
        Bot.MonsterZone[1] = Bot.MonsterZone[2] = null;
        _ai.CleanSelectMaterials();
        var queen = Place(Queen, CardLocation.MonsterZone, 2);
        queen.LastLocation = CardLocation.Extra;
        SpecialSummon(queen);
        Chain(queen, Queen * 16);
        var imperm = Enemy.SpellZone[1];
        imperm.SetId(10045474);
        imperm.Position = (int)CardPosition.FaceUp;
        Chain(imperm);
        _duel.CurrentChainInfo.Last().Targets.Add(queen);
        Set(queen, "Disabled", 1);
        _duel.NegatedChainIndexList.Add(1);
        End();
        Enemy.SpellZone[1] = null;
        imperm.Location = CardLocation.Grave;
        Enemy.Graveyard.Add(imperm);
        menu = RocketMenu(new ClientCard[0], fish, wizard);
        var choice = _ai.OnSelectIdleCmd(menu);
        Check(choice.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[choice.Index] == fish,
            "keep normal Fisherman after Queen's recovery is negated");
    }

    private enum FirewallLine
    {
        Arena, RedRansom, WhiteBinder, DisabledSupport, Vertical, Reversed, OneWay, Unlinked,
        DisabledFirewall, DisabledHearts, HiddenFuel, UnrelatedFuel, MissingLast, NoSet,
        FreshKnight, FreshDeployment, OwnMonster, OtherActivation, ExtraMonster, NoPanther, SpellLock, Main2
    }

    private ClientCard OpposingLink(int id, int slot, int marker)
    {
        var card = Place(id, CardLocation.MonsterZone, slot, 1);
        Set(card, "LinkMarker", marker);
        return card;
    }

    private void FirewallNormal(FirewallLine line)
    {
        // S_627487394 #71, wall52b and wallP #49. Knight, Sleepy and Deployment were stopped.
        bool arena = line == FirewallLine.Arena;
        bool horizontal = arena || line == FirewallLine.RedRansom || line == FirewallLine.WhiteBinder
            || line == FirewallLine.DisabledSupport;
        Enemy.LifePoints = arena ? 6600 : 4700;
        Chain(Card(23434538, CardLocation.Hand, 1));
        End();
        var firewall = OpposingLink(5043010, horizontal ? 3 : 6, 170);
        int slot = horizontal || line == FirewallLine.Unlinked || line == FirewallLine.OneWay ? 1 : 3;
        var hearts = OpposingLink(21848500, slot, 133);
        if (arena || line == FirewallLine.RedRansom) OpposingLink(68059897, 2, 42);
        if (line == FirewallLine.DisabledSupport) Set(OpposingLink(68059897, 2, 42), "Disabled", 1);
        if (arena || line == FirewallLine.WhiteBinder) OpposingLink(95454996, 4, 168);
        if (line == FirewallLine.OneWay) OpposingLink(68059897, 3, 42); // Firewall points down, Ransom has no up arrow.
        if (arena)
        {
            Place(20938824, CardLocation.MonsterZone, 0, 1);
            Set(OpposingLink(39138610, 6, 47), "Attack", 3300);
            Place(0, CardLocation.SpellZone, 1, 1);
            foreach (int id in new[] { 32061192, 69272449, 96676583, 30342076 })
                Enemy.Banished.Add(Card(id, CardLocation.Removed, 1));
        }
        Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
        int fuel = line == FirewallLine.HiddenFuel ? 0 : line == FirewallLine.UnrelatedFuel ? 30342076 : 93453053;
        Enemy.Banished.Add(Card(fuel, CardLocation.Removed, 1));
        if (line == FirewallLine.DisabledFirewall) Set(firewall, "Disabled", 1);
        if (line == FirewallLine.DisabledHearts) Set(hearts, "Disabled", 1);
        if (line == FirewallLine.SpellLock) Place(AntiSpell, CardLocation.SpellZone, 0, 1);

        if (line != FirewallLine.FreshKnight)
        {
            var knight = Place(Knight, CardLocation.Hand);
            Chain(knight, Knight * 16);
            Chain(Card(arena ? 40366667 : 40605147, CardLocation.SpellZone, 1), arena ? 40366667 * 16 : 0);
            _duel.NegatedChainIndexList.Add(1);
            End();
            Bot.Hand.Remove(knight);
            knight.Location = arena ? CardLocation.Removed : CardLocation.Grave;
            if (arena) Bot.Banished.Add(knight);
            else Bot.Graveyard.Add(knight);
        }
        var sleepy = Place(Sleepy, arena ? CardLocation.Removed : CardLocation.Grave, arena ? 0 : Bot.Graveyard.Count);
        if (arena)
        {
            Bot.Banished.Insert(0, sleepy);
            Bot.Banished[1].Sequence = 1;
        }
        if (line != FirewallLine.FreshDeployment)
        {
            var deployment = Place(Deployment, CardLocation.SpellZone, 2);
            Chain(deployment);
            Chain(Card(0, CardLocation.Hand, 1), -1);
            Place(14558127, CardLocation.Grave, 0, 1);
            _duel.NegatedChainIndexList.Add(1);
            End();
            Bot.SpellZone[2] = null;
            deployment.Location = CardLocation.Grave;
            deployment.Sequence = Bot.Graveyard.Count;
            Bot.Graveyard.Add(deployment);
        }
        if (line == FirewallLine.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        if (line == FirewallLine.OwnMonster) Place(Fisherman, CardLocation.MonsterZone);
        var ids = arena ? new[] { Panther, Wizard, Magic } : line == FirewallLine.Reversed
            ? new[] { Magic, Wizard, Panther } : new[] { Panther, Magic, Wizard };
        foreach (int id in ids)
            if (line != FirewallLine.MissingLast || id != Magic) Place(id, CardLocation.Hand, Bot.Hand.Count);
        var panther = Bot.Hand.Single(c => c.IsCode(Panther));
        var wizard = Bot.Hand.Single(c => c.IsCode(Wizard));
        var activations = new List<ClientCard>();
        if (line == FirewallLine.ExtraMonster)
        {
            Place(Jinzo, CardLocation.Hand, Bot.Hand.Count);
            activations.Add(Bot.Hand.Single(c => c.IsCode(Magic)));
        }
        if (line == FirewallLine.OtherActivation) activations.Add(Place(Dice, CardLocation.Hand, Bot.Hand.Count));
        var menu = RocketMenu(activations, Bot.Hand.Where(c => c == wizard
            || (c == panther && line != FirewallLine.NoPanther)).ToArray());
        if (line == FirewallLine.NoSet) menu.SpellSetableCards.Clear();
        var choice = _ai.OnSelectIdleCmd(menu);
        bool prefer = horizontal || line == FirewallLine.Vertical || line == FirewallLine.Reversed;
        var expected = prefer ? panther : wizard;
        Check(choice.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[choice.Index] == expected
            && !_ai.HaveSelectedCards(), "normal " + expected.Name + " against Firewall under " + line);
        if (line != FirewallLine.Reversed) return;

        // wallP #52-56. Firewall returns Panther after it has paid Wizard.
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        panther.Sequence = 2;
        Bot.MonsterZone[2] = panther;
        NormalSummon(panther);
        Check(_ai.OnSelectChain(new[] { panther }, new[] { Panther * 16 }, new[] { false }, 64) == 0,
            "use Panther in the summon window against Firewall");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, wizard) == wizard, "release the only offered Wizard against Firewall");
        Bot.Hand.Remove(wizard);
        wizard.Location = CardLocation.Grave;
        wizard.Sequence = Bot.Graveyard.Count;
        Bot.Graveyard.Add(wizard);
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 2, Panther * 16 + 3 }) == 0,
            "choose Panther's summon mode before Firewall responds");
        Chain(firewall, 5043010 * 16);
        _duel.CurrentChainInfo.Last().Targets.Add(panther);
        _duel.ChainTargets.Add(panther);
        Bot.MonsterZone[2] = null;
        panther.Location = CardLocation.Hand;
        Bot.Hand.Insert(0, panther);
        for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
        _ai.OnMove(panther, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Hand);
        _duel.SolvingChainIndex = 1;
        var deck = new[] { Fisherman, Fisherman, Rocket, Rocket, Rocket, Knight, Knight, Jinzo }.Select(id => Card(id)).ToArray();
        for (int i = 0; i < deck.Length; i++) deck[i].Sequence = i;
        Check(Pick(HintMsg.SpSummon, deck) == deck[5], "recruit the offered deck Knight after Firewall returns Panther");
    }

    private void PreserveDark()
    {
        var knight = Place(Knight, CardLocation.Hand);
        var dark = Place(Dark, CardLocation.Hand);
        _duel.Phase = DuelPhase.Draw;
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == -1,
            "wait through Draw so Knight can reveal Dark before a coin toss");
        _duel.Phase = DuelPhase.Main1;
        var main = _duel.MainPhase;
        main.ActivableCards.Add(dark);
        main.ActivableCards.Add(knight);
        main.ActivableDescs.Add(Dark * 16);
        main.ActivableDescs.Add(Knight * 16);
        main.ActivableIndexes.Add(0);
        main.ActivableIndexes.Add(1);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "Knight reveals Dark before losing its only reveal");
        Chain(knight);
        Check(Pick(HintMsg.Confirm, dark) == dark, "use the offered Dark for Knight");
        Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "do not chain a coin toss to the reveal");
        End();
        Bot.Hand.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = knight;
        Chain(knight, Knight * 16 + 1);
        Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "finish Knight's search before choosing between Dark's modes");
        End();
        var robber = Place(Robber, CardLocation.Grave);
        Chain(dark);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1,
            "preserve Knight and resolve the Rocket search with Graverobber available");
        End();
        _duel.Turn++;
        _ai.OnNewTurn();
        Enemy.MonsterZone[0] = null;
        Chain(dark);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Panther), Card(Rocket)).Id == Rocket,
            "single-mode search without a SELECT_OPTION packet finds Rocket");
        End();
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        Check(!_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "save the only returning Dark for the End Phase");
        Chain(Card(Rocket, CardLocation.Hand));
        Check(Pick(HintMsg.ToGrave, Card(Dark), Card(Robber), Card(Box)).Id == Box,
            "Rocket sends Box while Graverobber is live");
        var box = Place(Box, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "Graverobber can now set Box");
        Chain(robber);
        _duel.SolvingChainIndex = 2;
        Check(Pick(HintMsg.Set, dark, box) == box, "set Box instead of the returning Dark");
        End();
        Place(Box, CardLocation.Hand);
        Chain(Card(Rocket, CardLocation.Hand));
        Check(Pick(HintMsg.ToGrave, Card(Dark), Card(Robber), Card(Box)).Id == Dark,
            "send spare Dark instead of duplicating a Box in hand");
        End();
        _duel.Turn++;
        _ai.OnNewTurn();
        Chain(robber);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Set, box, dark) == dark, "Dark reservation expires on turn change");
        End();
        Place(Rocket, CardLocation.MonsterZone, 1);
        Chain(Card(Dark, CardLocation.SpellZone));
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Panther)).Id == Panther,
            "extend with Panther instead of searching a second Rocket");
    }

    private void TwoTraps()
    {
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        var partner = Place(Panther, CardLocation.Hand);
        Chain(Card(Dark, CardLocation.SpellZone));
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "Dark finds Knight before risking the Panther opening");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Knight), Card(Rocket)).Id == Knight, "Panther can reveal for Knight");
        End();
        Chain(Place(Knight, CardLocation.MonsterZone), Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Dark), Card(Box), Card(Robber) }, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.All(c => c.IsCode(Box, Robber)), "take both traps when Dark returns later");
        var robber = Place(Robber, CardLocation.Hand);
        var box = Place(Box, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, robber, box, partner) == partner, "discard the spent reveal and keep both traps");
        End();
        _duel.Phase = DuelPhase.End;
        Check(!_ai.OnSelectEffectYn(Place(Dark, CardLocation.Hand), Dark * 16),
            "do not immediately gamble the returning Dark with Knight on the field");
    }

    private void WizardBattleWindow(DuelPhase phase, bool canBattle)
    {
        // S_367190147 #60. Keep the two attackers even when Queen is also offered.
        _duel.Phase = phase;
        _ai.OnNewPhase();
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        var jinzo = Place(Jinzo, CardLocation.MonsterZone, 1);
        exceed.Attacked = jinzo.Attacked = phase == DuelPhase.Main2;
        var wizard = Place(Wizard, CardLocation.Hand);
        Enemy.LifePoints = exceed.Attack + jinzo.Attack + wizard.Attack;
        var main = OpeningMenu();
        main.CanBattlePhase = canBattle;
        main.SummonableCards.Add(wizard);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == (canBattle ? MainPhaseAction.MainAction.Summon : MainPhaseAction.MainAction.ToEndPhase)
            && !_ai.HaveSelectedCards(), canBattle ? "normal summon Wizard for exact lethal alongside Exceed and Jinzo"
                : "keep Wizard in hand and Exceed with Jinzo when battle is unavailable in " + phase);
    }

    private void ExceedLine()
    {
        var main = _duel.MainPhase;
        main.CanEndPhase = true;
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Exceed));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.ToEndPhase && !_ai.HaveSelectedCards(),
            "reject Exceed without a public tribute");
        var weak = Place(Knight, CardLocation.MonsterZone, 0, 1);
        var strong = Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        var third = Place(Jinzo, CardLocation.MonsterZone, 2, 1);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon, "take an offered Exceed summon");
        Check(Pick(HintMsg.Release, weak, third, strong) == strong, "release the highest opposing threat");
        Enemy.MonsterZone[1] = null;
        _ai.CleanSelectMaterials(); // GameBehavior.OnSpSummoning ends SelectUnselect material collection.
        _ai.OnSpSummoning();
        _ai.OnSpSummoned();
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        var wizard = Place(Wizard, CardLocation.Grave);
        var knight = Place(Knight, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(exceed, Exceed * 16), "accept Exceed trigger");
        Chain(exceed, Exceed * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, knight, wizard) == wizard, "revive Wizard on favorable board");
        Bot.LifePoints = 1950;
        Check(Pick(HintMsg.SpSummon, wizard, knight) == knight, "switch to Knight when a miss would be lethal");
    }

    private void BattleFusion()
    {
        _duel.Player = 1;
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var partner = Place(Fisherman, CardLocation.Hand);
        Place(0, CardLocation.MonsterZone, 0, 1);
        var threat = Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "opponent main phase cannot supply the Red-Eyes material");
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        Enemy.MonsterZone[1] = null;
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16) && !_ai.HaveSelectedCards(),
            "a hidden defender is never a Last Time Magic material");
        Enemy.MonsterZone[1] = threat;
        var weaker = Place(Wizard, CardLocation.MonsterZone, 2, 1);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "a set Magic cannot use the GY description");
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }) == 0,
            "activate set Last Time Magic with Fisherman and an opposing Battle Phase material");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        Chain(Card(23434538, CardLocation.Grave, 1));
        _duel.SolvingChainIndex = 1;
        var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.SpSummon, exceed) == exceed, "recognize offered Overframe Exceed under a later link");
        Check(Pick(HintMsg.FusionMaterial, weaker, threat, partner) == threat,
            "use the strongest face-up opposing material first");
        Check(Pick(HintMsg.FusionMaterial, partner) == partner && !_ai.HaveSelectedCards(),
            "complete Exceed with our offered partner and no stale queue");
        End();
    }

    private void FusionBoundaries()
    {
        var magic = Place(Magic, CardLocation.Hand);
        Place(Wizard, CardLocation.Hand);
        Place(Fisherman, CardLocation.Hand);
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        _duel.Phase = DuelPhase.BattleStep;
        _ai.OnNewPhase();
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "our Battle Phase supplies neither an opposing Red-Eyes nor a Tomorrow fusion");
        _duel.Phase = DuelPhase.Main2;
        _ai.OnNewPhase();
        Place(RedEyes, CardLocation.Grave);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "a Red-Eyes in the GY cannot pay for Exceed");
        var main = _duel.MainPhase;
        main.SpellSetableCards.Add(magic);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SetSpell,
            "set the dormant Quick-Play for the next opposing Battle Phase");
    }

    private enum SaveLast
    {
        Battle, Reversed, KnightRemoved, SearchOnly, SolePartner, ThreatenedSpell, Main2,
        NewTurn, NoExceed, SecondSet, WeakerGuardian
    }

    private void LastAgainstLittleKnight(SaveLast line)
    {
        const int guardian = 10774240, lo = 25801745, littleKnight = 29301450;
        _duel.Player = 1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var magic = Covered(Magic, 2);
        var knight = Place(Knight, CardLocation.MonsterZone, 1);
        var queen = Place(Queen, CardLocation.MonsterZone, 2);
        var rocket = line == SaveLast.SolePartner ? null : Place(Rocket, CardLocation.MonsterZone, 3);
        var fish = Place(Fisherman, CardLocation.Grave);
        Place(Robber, CardLocation.Grave, 1);
        var boss = Place(guardian, CardLocation.MonsterZone, 2, 1);
        Set(boss, "Attack", 4100);
        Chain(boss, guardian * 16);
        var prayer = Place(lo, CardLocation.Grave, 0, 1);
        Chain(prayer);
        Move958(prayer, CardLocation.MonsterZone, 1);
        End();

        // spare0 #69. The earlier search is separate from the negate above Fisherman at CL5.
        if (line != SaveLast.SearchOnly)
        {
            var trap = Place(10045474, CardLocation.SpellZone, 1);
            var second = Place(Fisherman, CardLocation.Hand);
            Chain(prayer);
            Chain(trap);
            _duel.CurrentChainInfo.Last().Targets.Add(prayer);
            _duel.ChainTargets.Add(prayer);
            Chain(Card(0, CardLocation.Hand, 1), -1);
            Chain(second, Fisherman * 16);
            Chain(boss, guardian * 16 + 1);
            _duel.NegatedChainIndexList.Add(2);
            _duel.NegatedChainIndexList.Add(4);
            Move958(second, CardLocation.Grave);
            End();
            Move958(trap, CardLocation.Grave);
        }
        if (line == SaveLast.NewTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == SaveLast.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        if (line == SaveLast.NoExceed)
            foreach (var card in Bot.ExtraDeck.Where(c => c.IsCode(Exceed)).ToList()) Bot.ExtraDeck.Remove(card);
        if (line == SaveLast.SecondSet) Covered(Magic, 4);
        if (line == SaveLast.WeakerGuardian) Set(boss, "Attack", 2050);
        Place(98477480, CardLocation.SpellZone, 2, 1);
        var link = Place(littleKnight, CardLocation.MonsterZone, 6, 1);
        link.LastLocation = CardLocation.Extra;
        link.IsSpecialSummoned = true;
        Chain(link, littleKnight * 16);
        var target = line == SaveLast.ThreatenedSpell ? magic : queen;
        _duel.CurrentChainInfo.Last().Targets.Add(target);
        _duel.ChainTargets.Add(target);
        _duel.LastChainTargets.Add(target);
        _duel.ChainTargetOnly.Add(target);
        bool save = line == SaveLast.Battle || line == SaveLast.Reversed || line == SaveLast.KnightRemoved;
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new bool[1], 0) == (save ? -1 : 0)
            && !_ai.HaveSelectedCards(), "save Last for Guardian over the S:P rescue only under " + line);
        if (!save)
        {
            if (line != SaveLast.SolePartner) return;
            magic.Position = (int)CardPosition.FaceUpAttack;
            Chain(magic, Magic * 16);
            _duel.SolvingChainIndex = 2;
            Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.IsCode(Queen))).IsCode(Queen)
                && Pick(HintMsg.FusionMaterial, knight, queen) == queen && Pick(HintMsg.FusionMaterial, knight) == knight,
                "rescue the targeted Queen with a sole partner");
            return;
        }

        Move958(queen, CardLocation.Removed);
        End();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        Check(magic.IsFacedown() && _ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new bool[1], 8) == 0,
            "use the original set Last at Battle Start under " + line);
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        bool removed = line == SaveLast.KnightRemoved;
        if (removed)
        {
            // S:P can still remove itself and Knight in response to Last.
            Chain(link, littleKnight * 16 + 1);
            foreach (var card in new[] { link, knight })
            {
                _duel.CurrentChainInfo.Last().Targets.Add(card);
                _duel.ChainTargets.Add(card);
                Move958(card, CardLocation.Removed);
            }
        }
        _duel.SolvingChainIndex = 1;
        var exceed = Bot.ExtraDeck.First(c => c.IsCode(Exceed));
        var fusions = removed ? new[] { exceed } : new[] { Bot.ExtraDeck.First(c => c.IsCode(Queen)), exceed };
        var materials = removed ? new[] { rocket, prayer, boss } : new[] { prayer, boss, link, knight, rocket };
        if (line == SaveLast.Reversed)
        {
            Array.Reverse(fusions);
            Array.Reverse(materials);
        }
        var partners = removed ? new[] { rocket } : new[] { rocket, knight };
        var paid = removed ? rocket : knight;
        Check(Pick(HintMsg.SpSummon, fusions) == exceed && Pick(HintMsg.FusionMaterial, materials) == boss
            && Pick(HintMsg.FusionMaterial, partners) == paid && !_ai.HaveSelectedCards(),
            "make Exceed with Guardian and an offered survivor under " + line);
        Move958(boss, CardLocation.Grave);
        Move958(paid, CardLocation.Grave);
        Move958(exceed, CardLocation.MonsterZone, 2);
        SpecialSummon(exceed);
        End();
        Move958(magic, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(exceed, Exceed * 16), "revive after Guardian leaves the field");
        Chain(exceed, Exceed * 16);
        _duel.SolvingChainIndex = 1;
        var choices = Bot.Graveyard.Where(c => c.IsMonster()).Reverse().ToArray();
        var revived = Pick(HintMsg.SpSummon, choices);
        Check(choices.Contains(revived) && revived.IsCode(Fisherman) && choices.Contains(fish),
            "recover Fisherman while Lo remains without Ritual protection");
        Move958(revived, CardLocation.MonsterZone, 1);
        SpecialSummon(revived);
        End();
        FishermanTarget(revived, removed ? prayer : link, line.ToString(),
            removed ? new[] { prayer } : new[] { prayer, link });
    }

    private void DisruptedBattleFusion(bool fallback)
    {
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStep;
        _ai.OnNewPhase();
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var threat = Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        var other = Place(Knight, CardLocation.MonsterZone, 1, 1);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "two opposing monsters cannot supply both materials");
        var fisherman = Place(Fisherman, CardLocation.Hand);
        var jinzo = Place(Jinzo, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(magic, Magic * 16), "accept battle fusion with two own alternatives");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        if (fallback)
        {
            // Book of Eclipse flips both possible opposing materials before our link resolves.
            Chain(Card(35480699, CardLocation.SpellZone, 1));
            threat.Position = other.Position = (int)CardPosition.FaceDownDefence;
        }
        _duel.SolvingChainIndex = 1;
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
        if (fallback)
        {
            Check(Pick(HintMsg.SpSummon, queen) == queen,
                "replan to the offered Queen after opposing materials disappear");
            var pair = _ai.OnSelectCard(new[] { fisherman, jinzo }, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Count == 2 && pair.Contains(fisherman) && pair.Contains(jinzo),
                "use two distinct offered own materials after interruption");
        }
        else
        {
            Check(Pick(HintMsg.SpSummon, queen, exceed) == exceed,
                "prefer removing an opposing threat with Exceed over using both own cards for Queen");
            var pair = _ai.OnSelectCard(new[] { other, jinzo, threat, fisherman }, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Count == 2 && pair.Contains(threat) && pair.Count(c => c.Controller == 1) == 1,
                "take just the strongest opposing offer even when a second foe mentions Dark");
        }
        End();
        Check(!_ai.HaveSelectedCards(), "retire the interrupted or completed Fusion selection");
    }

    private void OpposingPartner(bool dragon)
    {
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStep;
        _ai.OnNewPhase();
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var own = dragon ? Place(RedEyes, CardLocation.Hand) : Token(0, Sheep);
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "a temporary Red-Eyes name alone cannot satisfy a listed partner requirement");
        var knight = Place(Knight, CardLocation.MonsterZone, 1, 1);
        if (!dragon)
        {
            Set(own, "Level", 2);
            Check(!_ai.OnSelectEffectYn(magic, Magic * 16), "Queen checks the token's current Level");
            Set(own, "Level", 1);
        }
        Check(_ai.OnSelectEffectYn(magic, Magic * 16), dragon
            ? "an opposing Knight can supply the listed partner for our Red-Eyes"
            : "an opposing Knight can pair with a Level 1 EARTH token for Queen");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        var fusion = Bot.ExtraDeck.First(c => c.Id == (dragon ? Exceed : Queen));
        Check(Pick(HintMsg.SpSummon, fusion) == fusion, "accept the offered fusion for the opposing partner");
        var pair = _ai.OnSelectCard(new[] { own, knight }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Count == 2 && pair.Contains(own) && pair.Contains(knight),
            "use the offered opposing partner with our distinct material");
        End();
    }

    private void RescueMaterial()
    {
        _duel.Player = 1;
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var threatened = Place(Panther, CardLocation.MonsterZone);
        var knight = Place(Knight, CardLocation.MonsterZone, 1);
        var token = Token(2, Sheep);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "save Last Time Magic while the field pair can contact summon later");
        Chain(Card(4178474, CardLocation.SpellZone, 1)); // Raigeki Break
        _duel.ChainTargets.Add(threatened);
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }) == 0,
            "chain Last Time Magic to targeted removal during the opposing Main Phase");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 2;
        Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(Pick(HintMsg.FusionMaterial, token, knight, threatened) == threatened
            && Pick(HintMsg.FusionMaterial, knight, token) == token,
            "fuse away the targeted Panther and a Sheep while keeping Knight");
        End();
    }

    private void DeploymentFusion(bool negated)
    {
        var deployment = Place(Deployment, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand);
        var partner = Place(Fisherman, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(deployment, 0), "open Deployment on an empty board to supply Red-Eyes");
        Chain(deployment);
        if (negated)
        {
            Chain(Card(14558127, CardLocation.Grave, 1));
            _duel.NegatedChainIndexList.Add(1);
            End();
            Check(!_ai.OnSelectEffectYn(magic, Magic * 16) && !_ai.HaveSelectedCards(),
                "Ash on Deployment leaves no phantom Red-Eyes");
            return;
        }
        _duel.SolvingChainIndex = 1;
        var reveal = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.First(c => c.Id == Tomorrow), reveal) == reveal,
            "reveal Exceed ahead of Tomorrow with a live Last Time Magic");
        Check(Pick(HintMsg.SpSummon, Card(RedEyes)).Id == RedEyes, "summon the named Red-Eyes from deck");
        var dragon = Place(RedEyes, CardLocation.MonsterZone);
        End();
        Check(_ai.OnSelectEffectYn(magic, -1), "use field Red-Eyes with a Joey monster in hand");
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, reveal) == reveal, "summon the offered Exceed");
        var pair = _ai.OnSelectCard(new[] { partner, dragon }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Count == 2 && pair.Contains(dragon) && pair.Contains(partner),
            "combine precisely the offered field and hand materials");
        End();
    }

    private void BanishMagic(ClientCard magic)
    {
        Chain(magic, Magic * 16 + 1);
        Bot.Graveyard.Remove(magic);
        magic.Location = CardLocation.Removed;
        Bot.Banished.Add(magic);
    }

    private void DiceSearch()
    {
        var first = Place(Magic, CardLocation.Grave);
        var second = Place(Magic, CardLocation.Grave);
        Check(!_ai.OnSelectEffectYn(first, Magic * 16), "a spent Magic cannot use the fusion description");
        Chain(Card(Droll, CardLocation.Grave, 1));
        End();
        Check(!_ai.OnSelectEffectYn(first, Magic * 16 + 1) && !_ai.HaveSelectedCards(),
            "hold the GY cost under resolved Droll");
        _duel.Turn += 2;
        _ai.OnNewTurn();
        Check(_ai.OnSelectEffectYn(first, Magic * 16 + 1),
            "Last Time Magic can search once Droll expires");
        BanishMagic(first);
        // A total below six ends the chain without any card selection.
        End();
        Check(!_ai.HaveSelectedCards() && _ai.OnSelectEffectYn(second, -1),
            "a missed roll leaves another copy live with unknown description");
        BanishMagic(second);
        _duel.SolvingChainIndex = 1;
        var rocket = Card(Rocket);
        Check(Pick(HintMsg.AddToHand, Card(RedEyes), Card(Knight), rocket) == rocket,
            "successful roll takes the live Rocket starter without a reveal");
        End();
    }

    private void DiceRecovery()
    {
        Place(Panther, CardLocation.Hand);
        var first = Place(Magic, CardLocation.Grave);
        var second = Place(Magic, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(first, Magic * 16 + 1), "offer GY ignition with a live reveal");
        BanishMagic(first);
        Chain(Card(14558127, CardLocation.Grave, 1));
        _duel.NegatedChainIndexList.Add(1);
        End();
        Check(Bot.Banished.Contains(first) && !_ai.HaveSelectedCards() && _ai.OnSelectEffectYn(second, Magic * 16 + 1),
            "Ash leaves the cost banished and a separate GY copy usable");
        BanishMagic(second);
        _duel.SolvingChainIndex = 1;
        var knight = Card(Knight);
        Check(Pick(HintMsg.AddToHand, Card(Rocket), knight, Card(RedEyes)) == knight,
            "dice search chooses Knight with a Panther reveal");
        End();
    }

    private void RocketMagic(bool missed)
    {
        var rocket = Place(Rocket, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(rocket, Rocket * 16), "start with Rocket alone");
        Chain(rocket, Rocket * 16);
        var cost = Card(Magic);
        Check(Pick(HintMsg.ToGrave, Card(Robber), Card(Box), Card(Sleepy), cost) == cost,
            "Rocket sends Last Time Magic when Graverobber has nothing to set");
        var magic = Place(Magic, CardLocation.Grave);
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = rocket;
        End();
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "use the paid cost for a GY roll");
        BanishMagic(magic);
        _duel.SolvingChainIndex = 1;
        if (!missed)
        {
            var panther = Card(Panther);
            Check(Pick(HintMsg.AddToHand, Card(Knight), Card(Rocket), panther, Card(RedEyes)) == panther,
                "find Panther with a Rocket body and no Knight reveal");
        }
        End();
        var main = _duel.MainPhase;
        main.CanEndPhase = true;
        if (!missed) main.SummonableCards.Add(Place(Panther, CardLocation.Hand));
        Check(_ai.OnSelectIdleCmd(main).Action == (missed ? MainPhaseAction.MainAction.ToEndPhase
            : MainPhaseAction.MainAction.Summon) && !_ai.HaveSelectedCards(),
            missed ? "a failed roll stops cleanly with no invented draw" : "normal summon the acquired Panther");
    }

    private ClientCard Token(int slot, int printing)
    {
        var token = Card(printing, CardLocation.MonsterZone);
        token.Sequence = slot;
        token.Position = (int)CardPosition.FaceUpDefence;
        Bot.MonsterZone[slot] = token;
        return token;
    }

    private void SheepRoute(bool goingSecond)
    {
        var sleepy = Place(Sleepy, CardLocation.Hand);
        var dark = Place(Dark, CardLocation.Hand);
        if (goingSecond) Place(69247929, CardLocation.MonsterZone, 0, 1); // Gene-Warped Warwolf
        var main = _duel.MainPhase;
        main.ActivableCards.Add(dark);
        main.ActivableCards.Add(sleepy);
        main.ActivableDescs.Add(Dark * 16);
        main.ActivableDescs.Add(Sleepy * 16);
        main.ActivableIndexes.Add(0);
        main.ActivableIndexes.Add(1);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "IMPH 1787 starts with Sleepy ahead of Dark");
        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = sleepy;
        Chain(sleepy, Sleepy * 16);
        if (goingSecond)
            Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == -1,
                "do not chain Dark to Sleepy and risk removing the only opposing monster");
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 4, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 3, "leave a tribute and two Sheep for Queen");
        var tribute = Token(0, Sheep);
        var first = Token(1, Sheep + 1);
        var second = Token(2, Sheep + 2);
        if (goingSecond)
            Check(_ai.OnSelectYesNo(Sleepy * 16 + 2) && Pick(HintMsg.SpSummon, Card(Panther)).Id == Panther,
                "the preserved Warwolf enables Panther from deck");
        End();
        Bot.SpellZone[0] = null;
        sleepy.Location = CardLocation.Grave;
        Bot.Graveyard.Add(sleepy);
        if (!goingSecond)
        {
            Chain(dark, Dark * 16);
            Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "search instead of risking the Sheep");
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Knight), Card(Panther)).Id == Panther,
                "search Panther when the opponent has no monster for Sleepy");
            End();
            Bot.Hand.Remove(dark);
            dark.Location = CardLocation.Grave;
            Bot.Graveyard.Add(dark);
        }
        var panther = Place(Panther, CardLocation.MonsterZone, 3);
        var ash = Place(14558127, CardLocation.Hand);
        if (goingSecond)
            Check(_ai.OnSelectChain(new[] { dark, panther }, new[] { Dark * 16, Panther * 16 },
                new[] { false, false }, 0) == 1, "use Panther before Dark despite reversed offer order");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, ash, tribute) == tribute, "release the Sheep instead of a hand trap");
        Bot.MonsterZone[0] = null;
        if (goingSecond)
            Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "do not interrupt Panther's recruitment");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Fisherman), Card(Knight)).Id == Knight, "recruit Knight with Panther");
        End();
        var knight = Place(Knight, CardLocation.MonsterZone, 0);
        Chain(knight, Knight * 16 + 1);
        if (goingSecond)
            Check(!_ai.OnSelectEffectYn(dark, Dark * 16), "finish Knight before choosing a Dark mode");
        _duel.SolvingChainIndex = 1;
        var traps = _ai.OnSelectCard(new[] { Card(Magic), Card(Dark), Card(Box), Card(Robber) },
            1, 2, HintMsg.AddToHand, false);
        Check(traps.Count == 2 && traps.Any(c => c.Id == Robber) && traps.Any(c => c.Id == Box),
            "take Graverobber and Box after Sleepy");
        var box = Place(Box, CardLocation.Hand);
        var robber = Place(Robber, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, ash, box, robber) == robber, "discard Graverobber to reset Sleepy");
        Bot.Hand.Remove(robber);
        robber.Location = CardLocation.Grave;
        Bot.Graveyard.Add(robber);
        End();
        Check(_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "the used Sleepy is a live set target");
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        _duel.SolvingChainIndex = 1;
        var offers = goingSecond ? new[] { sleepy } : new[] { dark, sleepy };
        Check(Pick(HintMsg.Set, offers) == sleepy, "set the used Sleepy with Graverobber");
        End();
        Bot.Graveyard.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        sleepy.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = sleepy;
        var recovery = new List<ClientCard> { dark, robber };
        if (goingSecond)
        {
            Check(_ai.OnSelectEffectYn(dark, Dark * 16), "use Dark after Graverobber resets Sleepy");
            Chain(dark, Dark * 16);
            Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "preserve the Panther board for Queen");
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.AddToHand, Card(Panther), Card(Rocket), Card(Knight)).Id == Rocket,
                "add Rocket after Sleepy supplied Panther");
            End();
            Bot.Hand.Remove(dark);
            dark.Location = CardLocation.Grave;
            Bot.Graveyard.Add(dark);
            var rocket = Place(Rocket, CardLocation.Hand);
            Chain(rocket, Rocket * 16);
            Check(Pick(HintMsg.ToGrave, Card(Robber), Card(Box), Card(Magic), Card(Dice)).Id == Dice,
                "send live Dice instead of a second Graverobber after the GY set was used");
            recovery.Add(Place(Dice, CardLocation.Grave));
            Bot.Hand.Remove(rocket);
            rocket.Location = CardLocation.MonsterZone;
            rocket.Sequence = 4;
            Bot.MonsterZone[4] = rocket;
            End();
        }
        main.ActivableCards.Clear();
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
            "contact summon Queen using the two remaining Sheep");
        Check(Pick(HintMsg.FusionMaterial, knight, first, panther, second) == first
            && Pick(HintMsg.FusionMaterial, panther, knight, second) == second,
            "preserve Panther and Knight across one-at-a-time Fusion choices");
        _ai.CleanSelectMaterials();
        _ai.OnSpSummoning();
        Bot.MonsterZone[1] = Bot.MonsterZone[2] = null;
        var queen = Place(Queen, CardLocation.MonsterZone, 1);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectCard(recovery, 1, 2, HintMsg.AddToHand, false).Single() == robber,
            "recover banished Graverobber while leaving delayed Dark and live Dice in the GY");
        End();
    }

    private void SleepyUnderChain()
    {
        var sleepy = Place(Sleepy, CardLocation.SpellZone);
        sleepy.Position = (int)CardPosition.FaceDownDefence;
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Place(Wizard, CardLocation.MonsterZone, 0);
        Place(Rocket, CardLocation.MonsterZone, 1);
        var lost = Place(Fisherman, CardLocation.MonsterZone, 2);
        Check(_ai.OnSelectEffectYn(sleepy, Sleepy * 16), "use Sleepy with an opposing monster");
        sleepy.Position = (int)CardPosition.FaceUpAttack;
        Chain(sleepy, Sleepy * 16);
        Chain(Card(4178474, CardLocation.SpellZone, 1)); // Raigeki Break frees a zone.
        _duel.SolvingChainIndex = 2;
        Bot.MonsterZone[2] = null;
        lost.Location = CardLocation.Grave;
        Bot.Graveyard.Add(lost);
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 2, "recount zones after removal and leave one for Panther");
        Token(2, Sheep);
        var sheep = Token(3, Sheep + 1);
        Check(_ai.OnSelectYesNo(Sleepy * 16 + 2), "accept Panther after making Sheep on a live enemy board");
        Check(Pick(HintMsg.SpSummon, Card(Panther)).Id == Panther, "summon the offered Panther");
        Check(_ai.OnSelectEffectYn(sheep, 96), "honor an offered token replacement for a listed card");
    }

    private void GraveDiceAfterSummon(bool wizard, bool reverse)
    {
        // one35 #133-135 and one37 #144-146. Both copies are optional.
        _duel.Turn = 5;
        _duel.Player = 1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var first = Place(Dice, CardLocation.Grave, 1);
        var second = Place(Dice, CardLocation.Grave, 3);
        var offers = reverse ? new[] { second, first } : new[] { first, second };
        var descs = new[] { Dice * 16 + 1, Dice * 16 + 1 };
        var optional = new[] { false, false };
        Place(Rocket, CardLocation.MonsterZone, 4, 1);
        if (!wizard)
        {
            SpecialSummon(Place(Rocket, CardLocation.MonsterZone, 2, 1));
            Check(_ai.OnSelectChain(offers, descs, optional, 8421376) == -1 && !_ai.HaveSelectedCards(),
                "keep both graveyard Dice against two protected Rockets");
        }
        else
        {
            Place(Knight, CardLocation.MonsterZone, 0, 1);
            Place(17242023, CardLocation.MonsterZone, 2, 1);
        }

        // A later summon must get a fresh decision even after passing on Rocket.
        NormalSummon(Place(Wizard, CardLocation.MonsterZone, 1, 1));
        Check(_ai.OnSelectChain(offers, descs, optional, 64) == 0,
            "take the first offered graveyard Dice against the summoned Wizard");
        Chain(offers[0], Dice * 16 + 1);
        Bot.Graveyard.Remove(offers[0]);
        offers[0].Location = CardLocation.Removed;
        Bot.Banished.Add(offers[0]);
        Check(_ai.OnSelectChain(new[] { offers[1] }, new[] { Dice * 16 + 1 }, new[] { false }, 0) == 0,
            "keep the second Dice live above the first roll");
    }

    private void GraveDiceOnExceed()
    {
        // fknight39 #313. Only Exceed has arrived. Its revival is still pending.
        _duel.Turn = 5;
        _duel.Player = 1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var dice = Place(Dice, CardLocation.Grave, 7);
        var boss = Place(17242023, CardLocation.MonsterZone, 2, 1);
        SpecialSummon(boss);
        Chain(boss, Exceed * 16);
        _duel.LastSummonPlayer = -1;
        Check(_ai.OnSelectChain(new[] { dice }, new[] { Dice * 16 + 1 }, new[] { false }, 0) == -1,
            "do not banish Dice for Exceed before Knight arrives");
        _duel.SolvingChainIndex = 1;
        SpecialSummon(Place(Knight, CardLocation.MonsterZone, 1, 1));
        End();
        Check(_ai.OnSelectEffectYn(dice, Dice * 16 + 1), "allow the next trigger after the revival resolves");
    }

    private void GraveDiceControl(int id)
    {
        var grave = Place(Dice, CardLocation.Grave);
        Place(Rocket, CardLocation.MonsterZone, 2, 1);
        var other = Place(id, CardLocation.MonsterZone, 1, 1);
        if (id != 0) Set(other, "Disabled", 1);
        Check(_ai.OnSelectEffectYn(grave, Dice * 16 + 1), id == 0
            ? "do not infer destruction protection for an unknown monster"
            : "allow Dice against disabled " + other.Name + " beside an active Rocket");
    }

    private void HandDiceBoost()
    {
        var hand = Place(Dice, CardLocation.Hand);
        var grave = Place(Dice, CardLocation.Grave);
        Place(Knight, CardLocation.MonsterZone);
        var main = OpeningMenu(hand);
        main.CanBattlePhase = true;
        Check(!_ai.OnSelectEffectYn(grave, Dice * 16 + 1), "decline a graveyard check without an opposing monster");
        Place(Rocket, CardLocation.MonsterZone, 2, 1);
        Check(_ai.OnSelectEffectYn(hand, Dice * 16), "keep the hand Dice boost against destruction protection");
    }

    private void DiceAfterVarudras()
    {
        // S_597234910 #59-64. Inject the old Panther branch independently of the #54 Last check.
        var first = Place(Dice, CardLocation.SpellZone, 2);
        var left = Place(Magic, CardLocation.Hand);
        var right = Place(Magic, CardLocation.Hand, 1);
        var fish = Place(Fisherman, CardLocation.Hand, 2);
        var second = Place(Dice, CardLocation.Hand, 3);
        var panther = Place(Panther, CardLocation.MonsterZone, 2);
        NormalSummon(panther);
        OpeningMenu().CanBattlePhase = true;
        var requiem = Place(2463794, CardLocation.MonsterZone, 0, 1);
        Place(80453041, CardLocation.MonsterZone, 1, 1);
        var varudras = Place(70636044, CardLocation.MonsterZone, 2, 1);
        Place(67680512, CardLocation.MonsterZone, 3, 1);
        Place(29479265, CardLocation.MonsterZone, 6, 1);
        var pain = Place(65261141, CardLocation.SpellZone, 2, 1);
        Place(93729896, CardLocation.SpellZone, 5, 1);

        Chain(first, Dice * 16);
        Chain(varudras, 70636044 * 16 + 1);
        Check(_ai.OnSelectChain(new[] { left, right, second, panther },
            new[] { Magic * 16, Magic * 16, Dice * 16, Panther * 16 }, new bool[4], 0) == 3,
            "keep Panther available above Varudras and the first Dice");
        Chain(panther, Panther * 16);
        Bot.Hand.Remove(fish);
        fish.Location = CardLocation.Grave;
        Bot.Graveyard.Add(fish);
        second.Sequence = 2;
        Chain(Card(0, CardLocation.Hand, 1), -1); // The fourth link's identity is not public.
        Chain(requiem, 2463794 * 16);
        Enemy.MonsterZone[0] = null;
        requiem.Location = CardLocation.Grave;
        Enemy.Graveyard.Add(requiem);
        Check(_ai.OnSelectChain(new[] { second }, new[] { Dice * 16 }, new[] { false }, 0) == -1,
            "do not double the pending Dice under Requiem");
        _duel.SolvingChainIndex = 5;
        var lacrima = Place(28803166, CardLocation.MonsterZone, 0, 1);
        lacrima.Position = (int)CardPosition.FaceUpDefence;
        SpecialSummon(lacrima);
        _duel.NegatedChainIndexList.Add(1);
        End();
        Bot.SpellZone[2] = null;
        first.Location = CardLocation.Grave;
        Bot.Graveyard.Add(first);
        Chain(lacrima, 28803166 * 16);
        Check(_ai.OnSelectChain(new[] { second }, new[] { Dice * 16 }, new[] { false }, 0) == -1,
            "decline the sole hand Dice above Lacrima when Phantom is the only permitted attack target");
        Set(pain, "Disabled", 1);
        Check(_ai.OnSelectChain(new[] { second }, new[] { Dice * 16 }, new[] { false }, 0) == 0,
            "the same Lacrima response can boost Panther when Nightmare Pain is disabled");
        End();
    }

    private void DiceBesidePanther(bool spent)
    {
        // bsideP42 #12 and #15. Panther can still release Fisherman and attack.
        Place(80453041, CardLocation.MonsterZone, 2, 1);
        Place(65261141, CardLocation.SpellZone, 2, 1);
        var panther = Place(Panther, CardLocation.MonsterZone, 2);
        NormalSummon(panther);
        if (spent) Set(panther, "Attack", 2400);
        Place(Dice, spent ? CardLocation.Grave : CardLocation.Hand);
        Place(Magic, CardLocation.Hand, Bot.Hand.Count);
        Place(Magic, CardLocation.Hand, Bot.Hand.Count);
        Place(Fisherman, CardLocation.Hand, Bot.Hand.Count);
        Place(Dice, CardLocation.Hand, Bot.Hand.Count);
        var offers = Bot.Hand.Where(c => c.IsSpell()).Concat(new[] { panther }).ToArray();
        OpeningMenu().CanBattlePhase = true;
        Check(_ai.OnSelectChain(offers, offers.Select(c => c.Id * 16).ToArray(), new bool[offers.Length], 0)
            == offers.Length - 1, "allow Panther before adding reflected damage with " + (spent ? "one Dice" : "two Dice"));
    }

    private void DiceBesideRocket(bool spent)
    {
        // brollT42 #15 and #18. Last in the graveyard becomes available at idle.
        Place(80453041, CardLocation.MonsterZone, 2, 1);
        Place(65261141, CardLocation.SpellZone, 2, 1);
        var rocket = Place(Rocket, CardLocation.Hand);
        var last = Place(Magic, CardLocation.Grave);
        Chain(rocket, Rocket * 16);
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        rocket.Sequence = 2;
        Bot.MonsterZone[2] = rocket;
        SpecialSummon(rocket);
        End();
        if (spent) Set(rocket, "Attack", 3500);
        Place(Dice, spent ? CardLocation.Grave : CardLocation.Hand, spent ? 1 : 0);
        Place(Dice, CardLocation.Hand, Bot.Hand.Count);
        Place(Robber, CardLocation.Hand, Bot.Hand.Count);
        Place(Box, CardLocation.Hand, Bot.Hand.Count);
        Place(Box, CardLocation.Hand, Bot.Hand.Count);
        var dice = Bot.Hand.Where(c => c.IsCode(Dice)).ToArray();
        var main = OpeningMenu(dice.Concat(new[] { last }).ToArray());
        main.CanBattlePhase = true;
        main.CanEndPhase = false;
        Check(_ai.OnSelectChain(dice, dice.Select(c => Dice * 16).ToArray(), new bool[dice.Length], 0) == -1,
            "decline the reflected Rocket boost with " + dice.Length + " available Dice");
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == last,
            "use the offered Last roll at idle instead of boosting Rocket under Pain");
    }

    private enum DicePressure
    {
        NoPain, CoveredPain, DisabledPain, Defence, DisabledPhantom, Ordinary, SecondYubel,
        WizardOnly, OwnBattle, EnemyBattle, Graveyard
    }

    private void DiceUnderPain(DicePressure line)
    {
        var attacker = Place(line == DicePressure.WizardOnly ? Wizard : Rocket, CardLocation.MonsterZone, 2);
        var target = Place(line == DicePressure.Ordinary ? Rocket : 80453041, CardLocation.MonsterZone, 2, 1);
        if (line == DicePressure.Defence) target.Position = (int)CardPosition.FaceUpDefence;
        if (line == DicePressure.DisabledPhantom) Set(target, "Disabled", 1);
        if (line == DicePressure.SecondYubel)
            Place(90829280, CardLocation.MonsterZone, 1, 1).Position = (int)CardPosition.FaceUpDefence;
        if (line != DicePressure.NoPain)
        {
            var pain = Place(65261141, CardLocation.SpellZone, 2, 1);
            if (line == DicePressure.DisabledPain) Set(pain, "Disabled", 1);
            if (line == DicePressure.CoveredPain) pain.Position = (int)CardPosition.FaceDown;
        }
        if (line == DicePressure.EnemyBattle)
        {
            _duel.Turn = 3;
            _duel.Player = 1;
            _ai.OnNewTurn();
            Place(BlueEyes, CardLocation.MonsterZone, 3, 1);
        }
        if (line == DicePressure.OwnBattle || line == DicePressure.EnemyBattle)
        {
            _duel.Phase = DuelPhase.BattleStart;
            _ai.OnNewPhase();
        }
        OpeningMenu().CanBattlePhase = _duel.Phase == DuelPhase.Main1;
        if (line == DicePressure.Graveyard)
        {
            SpecialSummon(target);
            var grave = Place(Dice, CardLocation.Grave);
            Check(_ai.OnSelectChain(new[] { grave }, new[] { Dice * 16 + 1 }, new[] { false }, 0) == 0,
                "graveyard Dice can still destroy a newly summoned Phantom under Pain");
            return;
        }
        var dice = line == DicePressure.EnemyBattle ? Covered(Dice, 2) : Place(Dice, CardLocation.Hand);
        int expected = line == DicePressure.OwnBattle ? -1 : 0;
        Check(_ai.OnSelectChain(new[] { dice }, new[] { Dice * 16 }, new[] { false }, 0) == expected,
            "check optional Dice for " + attacker.Name + " under " + line);
    }

    private void SkullDice()
    {
        _duel.Player = 1;
        var dice = Place(Dice, CardLocation.SpellZone);
        dice.Position = (int)CardPosition.FaceDownDefence;
        var weaker = Place(Knight, CardLocation.MonsterZone, 0, 1);
        var stronger = Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        Check(!_ai.OnSelectEffectYn(dice, Dice * 16), "keep the combat dice through the enemy Main Phase");
        _duel.Phase = DuelPhase.BattleStep;
        _ai.OnNewPhase();
        Check(_ai.OnSelectEffectYn(dice, Dice * 16), "use Graceful & Skull Dice against an attack threat");
        var spent = Place(Dice, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(spent, Dice * 16 + 1), "use the GY dice on a summon");
        Chain(spent, Dice * 16 + 1);
        Check(Pick(HintMsg.Destroy, weaker, stronger) == stronger,
            "target the highest offered ATK before the dice result");
        End();
    }

    private void KnightQueen()
    {
        var dark = Place(Dark, CardLocation.Hand);
        var knight = Place(Knight, CardLocation.MonsterZone);
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var sleepy = Card(Sleepy);
        var robber = Card(Robber);
        var first = Pick(HintMsg.AddToHand, Card(Box), Card(Magic), sleepy, robber);
        var second = _ai.OnSelectCard(new[] { Card(Box), Card(Dark), sleepy, robber }
            .Where(c => c != first).ToList(), 0, 1, HintMsg.AddToHand, true);
        Check(second.Count == 1 && new[] { first, second[0] }.Contains(sleepy)
            && new[] { first, second[0] }.Contains(robber),
            "IMPH 1766 takes Sleepy and Graverobber through two subgroup prompts");
        End();
        Place(Sleepy, CardLocation.Hand);
        var spent = Place(Robber, CardLocation.Grave);
        Chain(dark, Dark * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Panther), Card(Rocket), Card(Box)).Id == Rocket,
            "complete the Knight pair with Rocket");
        End();
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        var rocket = Place(Rocket, CardLocation.MonsterZone, 1);
        Bot.Graveyard.Remove(spent);
        spent.Location = CardLocation.Removed;
        Bot.Banished.Add(spent);
        Place(Box, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        var main = _duel.MainPhase;
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
            "convert Knight and Rocket into Queen after setting Box");
        _ai.CleanSelectMaterials();
        _ai.OnSpSummoning();
        Bot.MonsterZone[0] = Bot.MonsterZone[1] = null;
        rocket.Location = knight.Location = CardLocation.Grave;
        Bot.Graveyard.Add(rocket);
        Bot.Graveyard.Add(knight);
        var queen = Place(Queen, CardLocation.MonsterZone);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var picks = _ai.OnSelectCard(new[] { dark, knight, rocket, spent }, 1, 2, HintMsg.AddToHand, false);
        Check(picks.Count == 2 && picks.Contains(rocket) && picks.Contains(spent),
            "recover Rocket and banished Graverobber without stealing the scheduled Dark return");
        End();
    }

    private void NegatedDark()
    {
        var dark = Place(Dark, CardLocation.SpellZone);
        var spare = Place(Dark, CardLocation.Hand);
        var robber = Place(Robber, CardLocation.Grave);
        Chain(dark, Dark * 16); // No monster means no option packet.
        Chain(Card(14558127, CardLocation.Grave, 1));
        _duel.NegatedChainIndexList.Add(1);
        End();
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        Check(!_ai.OnSelectEffectYn(spare, Dark * 16),
            "a single-mode Dark search is spent even after Ash");
        Check(_ai.OnSelectEffectYn(robber, Robber * 16 + 1),
            "no delayed return is reserved after a negated search");
        _duel.Turn += 2;
        _ai.OnNewTurn();
        Check(_ai.OnSelectEffectYn(spare, Dark * 16), "the negated search resets next turn");
    }

    private void ObservedToss(bool won)
    {
        var dark = Place(Dark, CardLocation.SpellZone);
        var rocket = Place(Rocket, CardLocation.MonsterZone);
        var knight = Place(Knight, CardLocation.MonsterZone, 1);
        var enemy = Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Search, Toss }) == 1, "call Dark against a stronger monster with protected Rocket");
        // Supply the observed aftermath. Only an offered Exceed proves the destruction condition.
        if (won)
        {
            Enemy.MonsterZone[0] = null;
            enemy.Location = CardLocation.Grave;
            Enemy.Graveyard.Add(enemy);
        }
        else
        {
            Bot.MonsterZone[1] = null;
            knight.Location = CardLocation.Grave;
            Bot.Graveyard.Add(knight);
        }
        End();
        var main = _duel.MainPhase;
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Exceed));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
            "accept Exceed after observed destruction by Dark");
        Check(won ? Pick(HintMsg.Release, knight, rocket) == rocket : Pick(HintMsg.Release, rocket, enemy) == enemy,
            won ? "release the smaller survivor after a successful toss" : "recover from a miss by releasing the enemy and keeping Rocket");
    }

    private void ExceedFollowUp()
    {
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        var ash = Place(14558127, CardLocation.Hand);
        Check(!_ai.OnSelectEffectYn(exceed, Exceed * 16), "keep Ash when it is the only hand summon");
        var dragon = Place(RedEyes, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(exceed, Exceed * 16), "Exceed can revive the spent Red-Eyes instead");
        Chain(exceed, Exceed * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, ash, dragon) == dragon, "preserve Ash despite reversed summon offers");
        End();
    }

    private void ProtectExceed()
    {
        Place(Exceed, CardLocation.MonsterZone);
        var magic = Place(Magic, CardLocation.Hand);
        Place(Fisherman, CardLocation.Hand);
        Check(!_ai.OnSelectEffectYn(magic, Magic * 16),
            "do not trade an unthreatened Exceed for Queen");
    }

    private enum PantherRelease
    {
        SetLast, Main2, DirectKnight, HeldLast, HeldAndGrave, SpareAsh,
        GraveOnly, MissingRoll, DrollLock, Disabled, Targeted, NoLast
    }

    private void KeepExceedForLast(PantherRelease line)
    {
        // S_822143991 #196. Knight can finish directly only while a Battle Phase remains.
        bool pressure = line == PantherRelease.SetLast || line == PantherRelease.Main2 || line == PantherRelease.DirectKnight;
        bool held = line == PantherRelease.HeldLast || line == PantherRelease.HeldAndGrave || line == PantherRelease.SpareAsh;
        _duel.Phase = line == PantherRelease.Main2 ? DuelPhase.Main2 : DuelPhase.Main1;
        _duel.Turn = pressure ? 12 : 2;
        _ai.OnNewPhase();
        var exceed = Place(Exceed, CardLocation.MonsterZone, 2);
        var panther = Place(Panther, CardLocation.MonsterZone, 1);
        ClientCard last = null, grave = null, instant = null, ash = null;
        if (pressure)
        {
            Enemy.LifePoints = line == PantherRelease.SetLast ? 7100 : 1700;
            int[] defenders = { 34909328, 35844557, 72238166, 7511613, 34909328, 7511613 };
            for (int i = 0; i < defenders.Length; i++)
                Place(defenders[i], CardLocation.MonsterZone, i, 1).Position = (int)CardPosition.FaceUpDefence;
            instant = Place(Instant, CardLocation.Hand);
            last = Place(Magic, CardLocation.SpellZone, 2);
            last.Position = (int)CardPosition.FaceDownDefence;
            Bot.Banished.Add(Place(Magic, CardLocation.Removed));
            NormalSummon(panther);
        }
        else
        {
            // bossL34 and bossA33 #18. Exceed revived Panther using the first Last.
            Place(RedEyes, CardLocation.Grave);
            if (line != PantherRelease.NoLast && line != PantherRelease.HeldLast)
                grave = Place(Magic, CardLocation.Grave, 1);
            if (held)
            {
                Place(10045474, CardLocation.Hand);
                if (line == PantherRelease.SpareAsh) ash = Place(14558127, CardLocation.Hand, 1);
                else Place(10045474, CardLocation.Hand, 1);
                last = Place(Magic, CardLocation.Hand, 2);
            }
            if (line == PantherRelease.DrollLock)
            {
                Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
                End();
            }
            SpecialSummon(panther);
        }
        if (line == PantherRelease.Disabled) Set(exceed, "Disabled", 1);
        if (line == PantherRelease.Targeted) OpposingTarget(4178474, exceed);
        var main = OpeningMenu();
        main.CanBattlePhase = _duel.Phase == DuelPhase.Main1;
        var options = last == null ? new[] { panther } : new[] { last, panther };
        bool release = line == PantherRelease.DirectKnight || line == PantherRelease.SpareAsh
            || line == PantherRelease.DrollLock || line == PantherRelease.Disabled
            || line == PantherRelease.Targeted || line == PantherRelease.NoLast;
        int choice = _ai.OnSelectChain(options, options.Select(c => c.Id * 16).ToArray(),
            new bool[options.Length], line == PantherRelease.Targeted ? 0 : pressure ? 64 : 32896);
        Check(choice == (release ? options.Length - 1 : -1) && !_ai.HaveSelectedCards(),
            "check Panther's release before spending the only Exceed for " + line);
        if (release)
        {
            Chain(panther, Panther * 16);
            var costs = ash == null ? new[] { exceed } : new[] { ash, exceed };
            Check(Pick(HintMsg.Release, costs) == (ash ?? exceed), "pay the available Panther cost for " + line);
            return;
        }

        // The GY ignition can only be offered on the next idle menu.
        var activations = new List<ClientCard> { panther };
        if (last != null) activations.Add(last);
        if (instant != null) activations.Add(instant);
        if (grave != null && line != PantherRelease.MissingRoll) activations.Add(grave);
        main = OpeningMenu(activations.ToArray());
        main.CanBattlePhase = _duel.Phase == DuelPhase.Main1;
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        var action = _ai.OnSelectIdleCmd(main);
        if (pressure)
            Check(action.Action == (main.CanBattlePhase ? MainPhaseAction.MainAction.ToBattlePhase
                : MainPhaseAction.MainAction.ToEndPhase) && !_ai.HaveSelectedCards(),
                "keep Panther, Exceed and the covered Last through the idle menu for " + line);
        else if (line == PantherRelease.HeldLast)
            Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == last,
                "set the held Last while keeping both bodies");
        else
            Check(action.Action == MainPhaseAction.MainAction.Activate
                && main.ActivableCards[action.Index] == (line == PantherRelease.MissingRoll ? panther : grave),
                "defer Panther only for an offered Last roll at idle for " + line);
    }

    private void InterruptedKnight()
    {
        var knight = Place(Knight, CardLocation.MonsterZone);
        var rocket = Place(Rocket, CardLocation.Hand);
        Chain(knight, Knight * 16 + 1);
        Chain(Card(10045474, CardLocation.SpellZone, 1)); // Infinite Impermanence
        _duel.NegatedChainIndexList.Add(1);
        Set(knight, "Disabled", 1);
        End();
        Check(_ai.OnSelectEffectYn(rocket, Rocket * 16), "continue with Rocket after Impermanence stops Knight");
        Chain(rocket, Rocket * 16);
        Check(Pick(HintMsg.ToGrave, Card(Robber), Card(Magic), Card(Dark), Card(Box)).Id == Dark,
            "send Dark as Rocket's cost to recover the lost search through Queen");
        var dark = Place(Dark, CardLocation.Grave);
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        rocket.Sequence = 1;
        Bot.MonsterZone[1] = rocket;
        End();
        var main = _duel.MainPhase;
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
            "contact summon Queen using the disabled Knight and spent Rocket");
        _ai.CleanSelectMaterials();
        _ai.OnSpSummoning();
        Bot.MonsterZone[0] = Bot.MonsterZone[1] = null;
        rocket.Location = knight.Location = CardLocation.Grave;
        Bot.Graveyard.Add(rocket);
        Bot.Graveyard.Add(knight);
        var queen = Place(Queen, CardLocation.MonsterZone);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var picks = _ai.OnSelectCard(new[] { knight, rocket, dark }, 1, 2, HintMsg.AddToHand, false);
        Check(picks.Count == 2 && picks.Contains(rocket) && picks.Contains(dark),
            "recover Dark and Rocket ahead of the spent Knight");
        foreach (var card in picks)
        {
            Bot.Graveyard.Remove(card);
            card.Location = CardLocation.Hand;
            Bot.Hand.Add(card);
        }
        End();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "activate the recovered Dark");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        _duel.SolvingChainIndex = 1;
        var magic = Card(Magic);
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Panther), Card(Fisherman), magic) == magic,
            "find Last Time Magic for the opposing Battle Phase instead of a duplicate spent Rocket");
        End();
    }

    private void OpposingTarget(int id, ClientCard target)
    {
        Chain(Card(id, CardLocation.SpellZone, 1));
        _duel.CurrentChainInfo.Last().Targets.Add(target);
        _duel.ChainTargets.Add(target);
        _duel.LastChainTargets.Clear();
        _duel.LastChainTargets.Add(target);
        _duel.ChainTargetOnly.Add(target);
    }

    private void RescueRedEyes(bool covered)
    {
        _duel.Player = 1;
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var dragon = Place(RedEyes, CardLocation.MonsterZone);
        if (covered) dragon.Position = (int)CardPosition.FaceDownDefence;
        var partner = Place(Fisherman, CardLocation.Hand);
        var unrelated = Place(Wizard, CardLocation.MonsterZone, 1);
        OpposingTarget(4178474, unrelated); // Raigeki Break
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }) == -1
            && !_ai.HaveSelectedCards(), "save Last when only the original Wizard is targeted");
        End();
        Bot.MonsterZone[1] = null;
        unrelated.Location = CardLocation.Grave;
        Bot.Graveyard.Add(unrelated);
        OpposingTarget(4178474, dragon);
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }) == 0,
            covered ? "save our known face-down Red-Eyes from targeted removal"
                : "chain Last Time Magic when Raigeki Break targets our Red-Eyes in the enemy Main Phase");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 2;
        var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.SpSummon, exceed) == exceed &&
            Pick(HintMsg.FusionMaterial, partner, dragon) == dragon && Pick(HintMsg.FusionMaterial, partner) == partner,
            "use the targeted Red-Eyes and the offered hand partner for Exceed");
        End();
    }

    private void RescueSetMagic()
    {
        _duel.Player = 1;
        var spare = Place(Magic, CardLocation.SpellZone);
        var targeted = Place(Magic, CardLocation.SpellZone, 1);
        spare.Position = targeted.Position = (int)CardPosition.FaceDownDefence;
        var covered = Place(Fisherman, CardLocation.MonsterZone);
        covered.Position = (int)CardPosition.FaceDownDefence;
        var partner = Place(Jinzo, CardLocation.Hand);
        OpposingTarget(5318639, targeted); // Mystical Space Typhoon
        Check(_ai.OnSelectChain(new[] { spare, targeted }, new[] { Magic * 16, Magic * 16 }, new[] { false, false }) == 1,
            "answer Typhoon with the targeted set copy of Last rather than the first offered copy");
        targeted.Position = (int)CardPosition.FaceUpAttack;
        Chain(targeted, Magic * 16);
        _duel.SolvingChainIndex = 2;
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        Check(Pick(HintMsg.SpSummon, queen) == queen, "use the targeted spell for Queen with two own materials");
        var pair = _ai.OnSelectCard(new[] { partner, covered }, 2, 2, HintMsg.FusionMaterial, false);
        Check(pair.Count == 2 && pair.Contains(covered) && pair.Contains(partner),
            "our known face-down Fisherman can pair with Jinzo in hand");
        End();
    }

    private void NoRedEyesRescue()
    {
        _duel.Player = 1;
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var dragon = Place(RedEyes, CardLocation.MonsterZone);
        Place(Fisherman, CardLocation.Hand);
        Place(Jinzo, CardLocation.Hand);
        foreach (var exceed in Bot.ExtraDeck.Where(c => c.Id == Exceed).ToList())
            Bot.ExtraDeck.Remove(exceed);
        OpposingTarget(4178474, dragon);
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }) == -1,
            "a threatened Red-Eyes does not justify spending two unrelated hand materials for Queen");
        End();
    }

    private void InterruptedBattleMagic(bool queenLive)
    {
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var magic = Place(Magic, CardLocation.SpellZone);
        var dark = Place(Dark, CardLocation.SpellZone, 1);
        magic.Position = dark.Position = (int)CardPosition.FaceDownDefence;
        var partner = Place(Fisherman, CardLocation.MonsterZone);
        var threat = Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        var backup = queenLive ? Place(Jinzo, CardLocation.Hand) : null;
        Check(_ai.OnSelectChain(new[] { dark, magic }, new[] { Dark * 16, Magic * 16 }, new[] { false, false }) == 1,
            "use the opposing attacker for Last before gambling with Dark");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }) == -1,
            "Dark must not erase the only opposing material while Last is pending");
        if (queenLive)
        {
            OpposingTarget(14087893, threat); // Book of Moon covers their only monster.
            threat.Position = (int)CardPosition.FaceDownDefence;
            _duel.SolvingChainIndex = 1;
            var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
            Check(Pick(HintMsg.SpSummon, queen) == queen,
                "switch to Queen after Book removes the only opposing Red-Eyes material");
            var pair = _ai.OnSelectCard(new[] { backup, partner }, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Count == 2 && pair.Contains(partner) && pair.Contains(backup),
                "combine the remaining offered hand and field monsters for Queen");
            End();
            return;
        }

        OpposingTarget(4178474, partner); // Raigeki Break destroys our sole partner.
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }) == -1,
            "a newer enemy link must not hide our pending Last from Dark");
        Bot.MonsterZone[0] = null;
        partner.Location = CardLocation.Grave;
        Bot.Graveyard.Add(partner);
        _ai.OnMove(partner, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        // The script recomputes its group. It has no fusion or material prompt here.
        End();
        Bot.SpellZone[0] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        Check(!_ai.HaveSelectedCards() && _ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }) == 0,
            "after Last loses its only partner, the independent defensive toss is still available");
        dark.Position = (int)CardPosition.FaceUpAttack;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Search, Toss }) == 1,
            "use the actual Dark prompt after the failed fusion");
        End();
        _duel.Player = 0;
        _duel.Turn++;
        _duel.Phase = DuelPhase.Main1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1),
            "the spent spell can still use its independent GY ignition next turn");
    }

    private void OpposingMagic()
    {
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStep;
        _ai.OnNewPhase();
        var dark = Place(Dark, CardLocation.SpellZone);
        dark.Position = (int)CardPosition.FaceDownDefence;
        Place(Knight, CardLocation.MonsterZone, 0, 1);
        Chain(Card(Magic, CardLocation.SpellZone, 1), Magic * 16);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }) == 0,
            "the opponent's Last does not reserve our Dark toss");
        End();
    }

    private enum PantherPressure
    {
        Mirror, AfterInstant, FullBoard, TwoActive, SingleLast, SpareAsh, NoEnemy, DisabledSecond,
        NormalSecond, NoQueen, NoExceed, Order
    }

    private void QueenUnderPressure(PantherPressure line)
    {
        // S_597234910 #54 and the mirror have the same hand and idle menu.
        bool instant = line == PantherPressure.AfterInstant;
        bool single = line == PantherPressure.SingleLast;
        var ids = instant ? new[] { Magic, Panther, Magic, Fisherman, Instant, 10045474 }
            : single ? new[] { Dice, Magic, Fisherman, Dice, Panther }
            : new[] { Dice, Magic, Magic, Fisherman, line == PantherPressure.SpareAsh ? 14558127 : Dice, Panther };
        var hand = ids.Select((id, i) => Place(id, CardLocation.Hand, i)).ToArray();
        var panther = hand.Single(c => c.Id == Panther);
        var fish = hand.Single(c => c.Id == Fisherman);
        var normals = hand.Where(c => c.IsMonster()).ToArray();
        if (instant)
        {
            // S_822144022 #26-30. Pay for Instant first. The response negates it.
            Bot.LifePoints = 6800;
            Place(84815190, CardLocation.MonsterZone, 1, 1);
            Place(69248256, CardLocation.MonsterZone, 2, 1);
            var foe = Place(9464441, CardLocation.MonsterZone, 3, 1);
            Place(0, CardLocation.SpellZone, 2, 1);
            var spell = hand[4];
            var first = RocketMenu(new[] { spell, hand[0], hand[2], hand[5] }, normals);
            var attempt = _ai.OnSelectIdleCmd(first);
            Check(attempt.Action == MainPhaseAction.MainAction.Activate && first.ActivableCards[attempt.Index] == spell,
                "try Instant before spending either Last under pressure");
            Bot.Hand.Remove(spell);
            spell.Location = CardLocation.SpellZone;
            spell.Sequence = 2;
            Bot.SpellZone[2] = spell;
            Bot.LifePoints -= 1000;
            Chain(spell);
            Chain(foe, foe.Id * 16 + 1);
            Check(_ai.OnSelectChain(new[] { hand[0], hand[2] }, new[] { Magic * 16, Magic * 16 },
                new[] { false, false }, 0) == -1, "wait for Instant to resolve before choosing Queen");
            _duel.NegatedChainIndexList.Add(1);
            End();
            Bot.SpellZone[2] = null;
            spell.Location = CardLocation.Grave;
            Bot.Graveyard.Add(spell);
        }
        else if (line == PantherPressure.FullBoard)
        {
            var foes = new[] { 2463794, 80453041, 70636044, 67680512, 29479265 };
            for (int i = 0; i < foes.Length; i++) Place(foes[i], CardLocation.MonsterZone, i == 4 ? 6 : i, 1);
            Place(65261141, CardLocation.SpellZone, 2, 1);
            Place(93729896, CardLocation.SpellZone, 5, 1);
        }
        else if (line != PantherPressure.NoEnemy)
        {
            Place(Queen, CardLocation.MonsterZone, 1, 1);
            var second = Place(line == PantherPressure.NormalSecond ? BlueEyes : 17242023, CardLocation.MonsterZone, 2, 1);
            if (line == PantherPressure.DisabledSecond) Set(second, "Disabled", 1);
            if (line == PantherPressure.Mirror || single)
            {
                Place(Rocket, CardLocation.MonsterZone, 3, 1);
                for (int i = 0; i < 4; i++) Place(!single && i == 2 ? Box : 0, CardLocation.SpellZone, i, 1);
            }
            if (single) Place(10045474, CardLocation.Grave);
            if (line == PantherPressure.Order) Place(ImperialOrder, CardLocation.SpellZone, 2, 1);
            if (line == PantherPressure.NoQueen || line == PantherPressure.NoExceed)
            {
                int id = line == PantherPressure.NoQueen ? Queen : Exceed;
                foreach (var fusion in Bot.ExtraDeck.Where(c => c.Id == id).ToList()) Bot.ExtraDeck.Remove(fusion);
            }
        }
        var spells = Bot.Hand.Where(c => !c.IsMonster() && (line != PantherPressure.NoQueen || c.Id != Magic));
        var main = RocketMenu(spells, normals);
        var action = _ai.OnSelectIdleCmd(main);
        if (line != PantherPressure.Mirror && line != PantherPressure.TwoActive && line != PantherPressure.FullBoard && !instant)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == panther,
                "preserve the Panther normal under " + line);
            if (single) SavePantherFromDice(hand, panther);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index].Id == Magic,
            "use one Last before risking the only Panther cost under " + line);
        if (line != PantherPressure.Mirror) return;

        var magic = main.ActivableCards[action.Index];
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        magic.Sequence = 2;
        Bot.SpellZone[2] = magic;
        Chain(magic, Magic * 16);
        var spare = Bot.Hand.Single(c => c.Id == Magic);
        Check(_ai.OnSelectChain(new[] { hand[0], spare, hand[4] }, new[] { Dice * 16, Magic * 16, Dice * 16 },
            new[] { false, false, false }, 0) == -1, "keep the second Last while the first resolves");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.Where(c => c.Id == Queen).ToArray()).Id == Queen,
            "only Queen is offered from Panther and Fisherman");
        var firstMaterial = Pick(HintMsg.FusionMaterial, fish, panther);
        var remaining = firstMaterial == fish ? panther : fish;
        Check(Pick(HintMsg.FusionMaterial, remaining) == remaining && !_ai.HaveSelectedCards(),
            "use both hand materials without committing the normal summon");
        foreach (var material in new[] { fish, panther })
        {
            Bot.Hand.Remove(material);
            material.Location = CardLocation.Grave;
            Bot.Graveyard.Add(material);
        }
        var queen = Place(Queen, CardLocation.MonsterZone);
        queen.LastLocation = CardLocation.Extra;
        _ai.OnMove(queen, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        SpecialSummon(queen);
        End();
        Bot.SpellZone[2] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { panther, magic, fish }, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Contains(magic) && pair.Contains(fish) && Bot.Hand.Contains(spare),
            "Queen returns spent Last and Fisherman with the spare Last intact");
        End();
    }

    private void SavePantherFromDice(ClientCard[] hand, ClientCard panther)
    {
        // one35 #28-30. The opponent's GY Dice targets Panther, then Robber chains to our Dice.
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        panther.Sequence = 2;
        Bot.MonsterZone[2] = panther;
        NormalSummon(panther);
        var foe = Card(Dice, CardLocation.Grave, 1);
        Chain(foe, Dice * 16 + 1);
        foe.Location = CardLocation.Removed;
        Enemy.Banished.Add(foe);
        _duel.CurrentChainInfo.Last().Targets.Add(panther);
        _duel.ChainTargets.Add(panther);
        var dice = hand[0];
        Bot.Hand.Remove(dice);
        dice.Location = CardLocation.SpellZone;
        dice.Sequence = 2;
        Bot.SpellZone[2] = dice;
        Chain(dice, Dice * 16);
        Chain(Place(Robber, CardLocation.SpellZone, 1, 1), Robber * 16);
        Check(_ai.OnSelectChain(new[] { hand[1], hand[3], panther }, new[] { Magic * 16, Dice * 16, Panther * 16 },
            new[] { false, false, false }, 0) == 0, "use the single Last to save Panther from pending Dice");
    }

    private void PantherBeforeQueen(bool canSummon, bool dragonInHand, bool droll = false)
    {
        _duel.Turn = 1;
        var magic = Place(Magic, CardLocation.Hand);
        var fisherman = Place(Fisherman, CardLocation.Hand);
        var panther = Place(Panther, CardLocation.Hand);
        if (dragonInHand) Place(RedEyes, CardLocation.Hand);
        if (droll)
        {
            Chain(Card(Droll, CardLocation.Grave, 1));
            End();
        }
        var main = _duel.MainPhase;
        main.ActivableCards.Add(magic);
        main.ActivableDescs.Add(Magic * 16);
        main.ActivableIndexes.Add(0);
        main.SpellSetableCards.Add(magic);
        if (canSummon)
        {
            main.SummonableCards.Add(fisherman);
            panther.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
            main.SummonableCards.Add(panther);
        }
        var action = _ai.OnSelectIdleCmd(main);
        if (!canSummon || dragonInHand || droll)
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
                dragonInHand ? "take a live Exceed before normal summoning Panther"
                    : droll ? "keep the Queen recovery line under resolved Droll"
                    : "keep the Queen line when a Panther summon is unavailable");
            Chain(magic, Magic * 16);
            _duel.SolvingChainIndex = 1;
            var targets = Bot.ExtraDeck.Where(c => c.Id == Queen || (dragonInHand && c.Id == Exceed))
                .OrderByDescending(c => c.Id == Queen).ToArray();
            Check(Pick(HintMsg.SpSummon, targets).Id == (dragonInHand ? Exceed : Queen),
                "choose the appropriate offered fusion with Panther in hand");
            End();
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 1 && !_ai.HaveSelectedCards(),
            "summon Panther before spending Panther and Fisherman on Queen");
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = panther;
        Check(_ai.OnSelectChain(new[] { magic, panther }, new[] { Magic * 16, Panther * 16 },
            new[] { false, false }, 0) == 1, "recruit before fusing away the new Panther");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, fisherman) == fisherman, "pay Fisherman to recruit Knight");
        Bot.Hand.Remove(fisherman);
        fisherman.Location = CardLocation.Grave;
        Bot.Graveyard.Add(fisherman);
        Chain(Card(14558127, CardLocation.Grave, 1));
        _duel.NegatedChainIndexList.Add(1);
        End();
        _duel.MainPhase = new MainPhase();
        _duel.MainPhase.SpellSetableCards.Add(magic);
        Check(_ai.OnSelectIdleCmd(_duel.MainPhase).Action == MainPhaseAction.MainAction.SetSpell
            && !_ai.HaveSelectedCards(), "after Ash keep the cost paid and set Last for the surviving Panther");
    }

    private enum DeploymentAccess
    {
        None, Live, Used, Full, FullBackrow, Crossout, NoDragon, NoLast, AntiSpell, ImperialOrder,
        ChainOrder, ChainAntiSpell
    }

    private void KnightWithRedEyes(bool spentDark, bool haveDragon, bool haveExceed,
        DeploymentAccess access = DeploymentAccess.None, int knownTrap = -1, bool disabled = false)
    {
        bool chainLock = access == DeploymentAccess.ChainOrder || access == DeploymentAccess.ChainAntiSpell;
        _duel.Turn = chainLock || knownTrap >= 0 ? 2 : 1;
        if (chainLock) Place(0, CardLocation.SpellZone, 0, 1);
        if (knownTrap >= 0)
        {
            var trap = ConfirmSet(knownTrap);
            if (disabled)
            {
                trap.Position = (int)CardPosition.FaceUpAttack;
                Set(trap, "Disabled", 1);
            }
        }
        var dragon = haveDragon ? Place(RedEyes, CardLocation.Hand) : null;
        var deployment = access == DeploymentAccess.None ? null : Place(Deployment, CardLocation.Hand);
        var fisherman = Place(Fisherman, CardLocation.Hand);
        Place(Wizard, CardLocation.Hand);
        if (access != DeploymentAccess.Used) Place(Duster, CardLocation.Hand);
        if (access == DeploymentAccess.NoDragon) Place(RedEyes, CardLocation.Grave);
        if (access == DeploymentAccess.NoLast)
            for (int i = 0; i < 3; i++) Place(Magic, CardLocation.Grave);
        if (!haveExceed)
        {
            foreach (var target in Bot.ExtraDeck.Where(c => c.Id == Exceed).ToList())
                Bot.ExtraDeck.Remove(target);
        }
        if (spentDark)
        {
            var dark = Place(Dark, CardLocation.SpellZone);
            Chain(dark, Dark * 16);
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Panther), Card(Knight)).Id == Knight,
                "Dark acquires Knight with Fisherman available for its reveal");
            End();
            Bot.SpellZone[0] = null;
            dark.Location = CardLocation.Grave;
            Bot.Graveyard.Add(dark);
        }
        if (access == DeploymentAccess.Used)
        {
            // An Ash-negated effect still consumes the activation for this turn.
            var previous = Place(Deployment, CardLocation.SpellZone);
            Chain(previous);
            Chain(Card(14558127, CardLocation.Grave, 1));
            _duel.NegatedChainIndexList.Add(1);
            End();
            Bot.SpellZone[0] = null;
            previous.Location = CardLocation.Grave;
            Bot.Graveyard.Add(previous);
        }
        if (access == DeploymentAccess.Crossout)
        {
            Chain(Card(65681983, CardLocation.SpellZone, 1));
            _duel.SolvingChainIndex = 1;
            var revealed = Card(Deployment, CardLocation.Removed, 1);
            Enemy.Banished.Add(revealed);
            _ai.OnMove(revealed, 1, (int)CardLocation.Deck, 1, (int)CardLocation.Removed);
            End();
        }
        if (access == DeploymentAccess.AntiSpell) Place(AntiSpell, CardLocation.SpellZone, 0, 1);
        if (access == DeploymentAccess.ImperialOrder) Place(ImperialOrder, CardLocation.SpellZone, 0, 1);
        if (access == DeploymentAccess.FullBackrow)
        {
            int[] backrow = { 10045474, 10045474, 24224830, Robber, Box };
            for (int i = 0; i < backrow.Length; i++)
                Place(backrow[i], CardLocation.SpellZone, i).Position = (int)CardPosition.FaceDownDefence;
        }
        if (access == DeploymentAccess.Full)
            for (int i = 1; i < 5; i++) Token(i, Sheep + i - 1);
        var knight = Place(Knight, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(knight, Knight * 16), "start Knight with a legal Fisherman reveal");
        Chain(knight, Knight * 16);
        Check(Pick(HintMsg.Confirm, fisherman) == fisherman, "reveal the offered Fisherman");
        Bot.Hand.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = knight;
        End();
        Chain(knight, Knight * 16 + 1);
        if (chainLock)
        {
            // The higher link has resolved, but it remains in CurrentChain until ChainEnd.
            var revealedTrap = Enemy.SpellZone[0];
            revealedTrap.SetId(access == DeploymentAccess.ChainOrder ? ImperialOrder : AntiSpell);
            revealedTrap.Position = (int)CardPosition.FaceUpAttack;
            Chain(revealedTrap);
            _duel.SolvingChainIndex = 2;
            _ai.OnChainSolved(2);
        }
        _duel.SolvingChainIndex = 1;
        var offered = new[] { Card(Robber), Card(Box), Card(Sleepy), Card(Dark), Card(Dice), Card(Magic) };
        if (access == DeploymentAccess.NoLast) offered = offered.Where(c => c.Id != Magic).ToArray();
        var first = Pick(HintMsg.AddToHand, offered);
        var rest = _ai.OnSelectCard(offered.Where(c => c.Id != first.Id).Reverse().ToList(),
            0, 1, HintMsg.AddToHand, true);
        var pair = new[] { first.Id }.Concat(rest.Select(c => c.Id)).OrderBy(id => id);
        if (!spentDark || (!haveDragon && access != DeploymentAccess.Live) || !haveExceed)
        {
            Check(pair.SequenceEqual(new[] { Dark, Robber }),
                !haveExceed ? "keep the default pair with no Exceed left"
                    : access != DeploymentAccess.None ? "keep the default pair with unavailable Deployment (" + access + ")"
                    : !spentDark ? "keep the Dark and Robber line before Dark searches"
                    : "keep the default pair without Red-Eyes");
            if (chainLock)
            {
                _ai.OnChainSolved(1);
                _ai.OnChainEnd();
            }
            else End();
            return;
        }
        Check(pair.SequenceEqual(new[] { Dice, Magic }),
            deployment == null ? "Knight searches Last and Dice when Dark has searched and Red-Eyes is in hand"
                : "Knight searches Last and Dice when Deployment can supply Red-Eyes");
        var magic = Place(Magic, CardLocation.Hand);
        var dice = Place(Dice, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == dice,
            "discard live GY Dice and preserve access to the spell and Red-Eyes");
        Bot.Hand.Remove(dice);
        dice.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dice);
        End();
        if (deployment != null) dragon = SupplyRedEyes(deployment, magic);
        Check(_ai.OnSelectEffectYn(magic, Magic * 16), "activate the fetched Last with a real Red-Eyes");
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = magic;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.Id == Queen),
            Bot.ExtraDeck.First(c => c.Id == Exceed)).Id == Exceed,
            "choose Exceed instead of consuming Knight and Fisherman for Queen");
        Check(Pick(HintMsg.FusionMaterial, fisherman, knight, dragon) == dragon,
            "select the real Red-Eyes with a choice of two listed partners");
        Check(Pick(HintMsg.FusionMaterial, knight, fisherman) == fisherman,
            "keep Knight on the field when Fisherman can fuse from hand");
        End();
    }

    private ClientCard SupplyRedEyes(ClientCard deployment, ClientCard magic)
    {
        var main = _duel.MainPhase;
        main.ActivableCards.Add(magic);
        main.ActivableCards.Add(deployment);
        main.ActivableDescs.Add(Magic * 16);
        main.ActivableDescs.Add(0);
        main.ActivableIndexes.Add(0);
        main.ActivableIndexes.Add(1);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "deploy Red-Eyes before Last can combine Knight and Fisherman for Queen");
        Bot.Hand.Remove(deployment);
        deployment.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = deployment;
        Chain(deployment);
        _duel.SolvingChainIndex = 1;
        var reveal = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.Confirm, Bot.ExtraDeck.First(c => c.Id == Tomorrow), reveal) == reveal,
            "reveal Exceed with Knight on the field");
        var target = Pick(HintMsg.SpSummon, Card(RedEyes));
        Check(target.Id == RedEyes, "Deployment supplies the named Dragon from the deck");
        var dragon = Place(target.Id, CardLocation.MonsterZone, 1);
        End();
        Bot.SpellZone[0] = null;
        deployment.Location = CardLocation.Grave;
        Bot.Graveyard.Add(deployment);
        return dragon;
    }

    private void SoleKnightPartner()
    {
        Place(Knight, CardLocation.MonsterZone);
        Place(RedEyes, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand);
        Check(_ai.OnSelectEffectYn(magic, Magic * 16), "Knight alone on the field can partner a hand Red-Eyes");
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.Where(c => c.Id == Exceed).ToArray()).Id == Exceed,
            "Last makes Exceed without requiring another Joey card in hand");
        End();
    }

    private void PendingDroll(bool intervening)
    {
        var dark = Place(Dark, CardLocation.Hand);
        var first = Place(Magic, CardLocation.Grave);
        var robber = intervening ? Place(Robber, CardLocation.Grave) : null;
        var box = intervening ? Place(Box, CardLocation.Grave) : null;
        if (intervening)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
            Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        }
        // A successful Last roll adds Knight. Only now can Droll start a fresh chain.
        BanishMagic(first);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Knight)).Id == Knight,
            "take Knight with Dark available for a reveal");
        Place(Knight, CardLocation.Hand);
        End();
        Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
        if (intervening)
        {
            Check(_ai.OnSelectChain(new[] { dark, robber }, new[] { Dark * 16, Robber * 16 + 1 },
                new[] { false, false }, 0) == 1, "allow the live Graverobber reset above Droll");
            Chain(robber, Robber * 16 + 1);
            Bot.Graveyard.Remove(robber);
            robber.Location = CardLocation.Removed;
            Bot.Banished.Add(robber);
        }
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == 0,
            intervening ? "see pending Droll beneath Graverobber" : "chain Dark before Droll locks an empty board");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        if (intervening)
            Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1,
                "take the last available search above Droll even with a live coin target");
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        Check(Pick(HintMsg.AddToHand, Card(Fisherman), Card(Rocket), Card(Panther)).Id == Rocket,
            "get Rocket before Droll resolves so Knight retains a reveal");
        Place(Rocket, CardLocation.Hand);
        if (intervening)
        {
            _duel.SolvingChainIndex = 2;
            Check(Pick(HintMsg.Set, box) == box, "return to the intervening Graverobber prompt");
            Bot.Graveyard.Remove(box);
            box.Location = CardLocation.SpellZone;
            box.Position = (int)CardPosition.FaceDownDefence;
            Bot.SpellZone[1] = box;
        }
        End();
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        var spare = Place(Magic, CardLocation.Grave);
        Check(!_ai.OnSelectEffectYn(spare, Magic * 16 + 1) && !_ai.HaveSelectedCards(),
            "reserve a second Last after Droll resolves");
        if (intervening)
            Check(_ai.OnSelectEffectYn(Place(Dark, CardLocation.Hand), Dark * 16),
                "the defensive toss remains live after the search and lock");
    }

    private void DrollBoundary(bool negated)
    {
        var dark = Place(Dark, CardLocation.Hand);
        Chain(Card(23434538, CardLocation.Grave, 1)); // Maxx C
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == -1,
            "do not spend Dark to answer an unrelated hand trap on an empty board");
        End();
        BanishMagic(Place(Magic, CardLocation.Grave));
        _duel.SolvingChainIndex = 1;
        var added = Pick(HintMsg.AddToHand, Card(Rocket), Card(Knight));
        Place(added.Id, CardLocation.Hand);
        End();
        Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
        if (negated)
        {
            Chain(Place(24224830, CardLocation.SpellZone)); // Called by the Grave
            _duel.NegatedChainIndexList.Add(1);
        }
        End();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16) == negated && !_ai.HaveSelectedCards(),
            negated ? "negated Droll does not lock an unspent Dark" : "resolved Droll locks even an unspent Dark");
        _duel.Turn += 2;
        _ai.OnNewTurn();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "Dark searches again on a fresh own turn");
    }

    private void BackrowWipe(int id, bool save, int mode = -1, bool negated = false, bool friendly = false)
    {
        _duel.Player = friendly ? 0 : 1;
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var partner = Place(Knight, CardLocation.MonsterZone);
        var other = Place(id == Duster ? RedEyes : Fisherman, CardLocation.Hand);
        if (friendly) Place(0, CardLocation.SpellZone, 0, 1);
        if (id == DarkMagicAttack) Place(46986414, CardLocation.MonsterZone, 0, 1);
        Chain(Place(id, CardLocation.SpellZone, friendly ? 1 : 0, _duel.Player));
        if (mode >= 0) _duel.CurrentChainInfo.Last().Announces.Add(Storm * 16 + mode);
        if (negated) _duel.NegatedChainIndexList.Add(1);
        int answer = _ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }, 0);
        Check(answer == (save ? 0 : -1) && !_ai.HaveSelectedCards(),
            (save ? "rescue set Last from " : "keep Last against ") + NamedCard.Get(id).Name
            + (friendly ? " of our own" : negated ? " already negated" : id != Storm ? ""
                : mode == 1 ? " on backrow" : mode == 0 ? " on attackers" : " with no mode observed"));
        if (save)
        {
            magic.Position = (int)CardPosition.FaceUpAttack;
            Chain(magic, Magic * 16);
            _duel.SolvingChainIndex = 2;
            int fusion = id == Duster ? Exceed : Queen;
            var targets = Bot.ExtraDeck.Where(c => c.Id == fusion).ToArray();
            Check(Pick(HintMsg.SpSummon, targets).Id == fusion, "use the live Fusion before the backrow wipe");
            var pair = _ai.OnSelectCard(new[] { other, partner }, 2, 2, HintMsg.FusionMaterial, false);
            Check(pair.Count == 2 && pair.Contains(other) && pair.Contains(partner),
                "pair the offered field and hand materials for the threatened spell");
        }
        End();
    }

    private void OgreOnKnight(bool fromHand, bool intervening = false, bool negated = false)
    {
        var magic = Place(Magic, fromHand ? CardLocation.Hand : CardLocation.SpellZone);
        if (!fromHand) magic.Position = (int)CardPosition.FaceDownDefence;
        var knight = Place(Knight, CardLocation.MonsterZone);
        var sheep = Token(1, Sheep);
        var spare = Token(2, Sheep + 1);
        Chain(knight, Knight * 16 + 1);
        if (intervening)
        {
            // Baronne answers Knight and our face-up Box responds to Baronne.
            // Ogre can destroy Box here. It cannot reach back to Knight.
            var baronne = Place(84815190, CardLocation.MonsterZone, 0, 1);
            Chain(baronne, 84815190 * 16 + 1);
            Chain(Place(Box, CardLocation.SpellZone, 1), Box * 16 + 1);
            _duel.CurrentChainInfo.Last().Targets.Add(baronne);
            _duel.ChainTargets.Add(baronne);
            _duel.LastChainTargets.Add(baronne);
            _duel.ChainTargetOnly.Add(baronne);
        }
        Chain(Card(Ogre, CardLocation.Grave, 1));
        if (negated) _duel.NegatedChainIndexList.Add(_duel.CurrentChain.Count);
        int answer = _ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }, 0);
        if (negated || intervening)
        {
            Check(answer == -1 && !_ai.HaveSelectedCards(),
                negated ? "negated Ogre does not threaten Knight" : "Ogre on Box leaves the earlier Knight safe");
            End();
            return;
        }
        Check(answer == 0, fromHand ? "chain Last from hand to rescue Knight from Ogre"
            : "chain set Last to rescue Knight from Ogre");
        if (fromHand)
        {
            Bot.Hand.Remove(magic);
            magic.Location = CardLocation.SpellZone;
            Bot.SpellZone[0] = magic;
        }
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 3;
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        Check(Pick(HintMsg.SpSummon, queen) == queen && Pick(HintMsg.FusionMaterial, spare, sheep, knight) == knight,
            "use the exact threatened Knight before either cheaper Sheep");
        Check(Pick(HintMsg.FusionMaterial, spare, sheep).HasType(CardType.Token),
            "complete Queen with one of the two remaining Sheep");
        End();
    }

    private void OpponentDraw()
    {
        _duel.Player = 1;
        _duel.Turn = 3;
        _duel.Phase = DuelPhase.Draw;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
    }

    private ClientCard Covered(int id, int slot)
    {
        var card = Place(id, CardLocation.SpellZone, slot);
        card.Position = (int)CardPosition.FaceDown;
        return card;
    }

    private int DrawResponse(params ClientCard[] offers)
    {
        var descs = offers.Select(c => c.Id == Box ? 0 : c.Id * 16 + (c.Location == CardLocation.Grave ? 1 : 0));
        return _ai.OnSelectChain(offers, descs.ToArray(), new bool[offers.Length], 0);
    }

    private void SleepyRecruit(ClientCard sleepy, int count)
    {
        sleepy.Position = (int)CardPosition.FaceUp;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        var numbers = count == 3 ? new[] { 1, 4, 3, 2, 1 } : new[] { 1, 3, 2, 1 };
        Check(numbers[_ai.OnAnnounceNumber(numbers)] == count, "choose " + count + " Sheep before recruiting Panther");
        for (int i = 0; i < count; ++i) Token(i + (count == 3 ? 0 : 2), Sheep + i);
        var recruits = Enumerable.Range(0, Bot.GetCardCountInDeck(Panther)).Select(i => Card(Panther)).ToArray();
        Check(_ai.OnSelectYesNo(Sleepy * 16 + 2) && recruits.Contains(Pick(HintMsg.SpSummon, recruits)),
            "accept the Panther prompt and select an offered copy");
    }

    private void SleepyAfterKnightTax()
    {
        const int lovely = 2347656, bigWelcome = 92714517;
        // #822144003. Model a resolved Maxx C and a stopped field search before menu 47.
        Chain(Card(23434538, CardLocation.Hand, 1));
        End();
        var boss = Place(lovely, CardLocation.MonsterZone, 2, 1);
        var clock = Place(2511, CardLocation.MonsterZone, 4, 1);
        clock.Position = (int)CardPosition.FaceUpDefence;
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        Chain(knight, Knight * 16 + 1);
        Chain(Card(14558127, CardLocation.Hand, 1));
        _duel.NegatedChainIndexList.Add(1);
        End();
        Bot.MonsterZone[2] = null;
        knight.Location = CardLocation.Grave;
        Bot.Graveyard.Add(knight);
        var sleepy = Place(Sleepy, CardLocation.Hand);
        var main = OpeningMenu(sleepy);
        main.CanBattlePhase = true;
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == sleepy,
            "set the sole Sleepy after the stopped search while Maxx C is active");

        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        sleepy.Sequence = 2;
        sleepy.Position = (int)CardPosition.FaceDown;
        Bot.SpellZone[2] = sleepy;
        OpponentDraw();
        // 51 and 52. Big Welcome itself does not establish a destruction.
        Chain(Place(bigWelcome, CardLocation.SpellZone, 4, 1));
        Check(DrawResponse(sleepy) == -1, "wait on Big Welcome before a removal effect appears");
        Chain(Card(0, CardLocation.Hand, 1), -1);
        Check(DrawResponse(sleepy) == -1, "do not infer a threat from an unknown higher link");
        End();
        Enemy.SpellZone[4] = null;
        Enemy.MonsterZone[4] = null;

        // 53. Lovely chooses on resolution. None of the four links targets Sleepy.
        var arianna = Place(1225009, CardLocation.MonsterZone, 0, 1);
        Chain(boss, lovely * 16 + 1);
        Chain(arianna, arianna.Id * 16);
        Chain(Place(37629703, CardLocation.Grave, 5, 1), 37629703 * 16 + 1);
        Chain(Place(5380979, CardLocation.Grave, 3, 1), 5380979 * 16 + 1);
        Check(DrawResponse(sleepy) == 0, "chain the sole Sleepy above Lovely's destruction after the tax expires");
        SleepyRecruit(sleepy, 3);
    }

    private enum SleepyThreat
    {
        Typhoon, OtherTarget, NoEnemy, FaceDownEnemy, SpareHand, SpareMonster, Standby, Negated,
        MaxxC, Fuwalos, StoppedTax, UnknownLovely, GraveRobber, GraveRobberFirst, SetRobber, PendingRobber
    }

    private void SleepyUnderThreat(SleepyThreat line)
    {
        OpponentDraw();
        if (line == SleepyThreat.Standby)
        {
            _duel.Phase = DuelPhase.Standby;
            _ai.OnNewPhase();
        }
        if (line == SleepyThreat.MaxxC || line == SleepyThreat.Fuwalos || line == SleepyThreat.StoppedTax)
        {
            Chain(Card(line == SleepyThreat.Fuwalos ? 42141493 : 23434538, CardLocation.Hand, 1));
            End(line == SleepyThreat.StoppedTax);
        }

        // doubleL37. The core offered slot 2 alone and Typhoon targeted this instance.
        var sleepy = Covered(Sleepy, 2);
        if (line == SleepyThreat.UnknownLovely)
        {
            Chain(Place(2347656, CardLocation.MonsterZone, 2, 1), -1);
            Check(DrawResponse(sleepy) == -1, "require Lovely's actual destruction description");
            return;
        }
        if (line == SleepyThreat.FaceDownEnemy) Place(0, CardLocation.MonsterZone, 0, 1);
        else if (line != SleepyThreat.NoEnemy) Place(Rocket, CardLocation.MonsterZone, 0, 1);
        if (line == SleepyThreat.SpareHand) Place(14558127, CardLocation.Hand);
        if (line == SleepyThreat.SpareMonster) Place(Knight, CardLocation.MonsterZone, 2);
        var target = line == SleepyThreat.OtherTarget ? Place(0, CardLocation.SpellZone, 3, 1) : sleepy;
        Chain(Place(5318639, CardLocation.SpellZone, 1, 1));
        _duel.CurrentChainInfo.Last().Targets.Add(target);
        _duel.ChainTargets.Add(target);
        _duel.LastChainTargets.Add(target);
        _duel.ChainTargetOnly.Add(target);
        if (line == SleepyThreat.Negated) _duel.NegatedChainIndexList.Add(1);
        if (line == SleepyThreat.SetRobber || line == SleepyThreat.GraveRobber || line == SleepyThreat.GraveRobberFirst)
        {
            var robber = line == SleepyThreat.SetRobber ? Covered(Robber, 1) : Place(Robber, CardLocation.Grave);
            if (robber.Location == CardLocation.Grave) Place(Magic, CardLocation.Grave, 1);
            var offers = line == SleepyThreat.GraveRobberFirst ? new[] { robber, sleepy } : new[] { sleepy, robber };
            Check(DrawResponse(offers) == Array.IndexOf(offers, robber), "preserve Graverobber priority under " + line);
            return;
        }
        if (line == SleepyThreat.PendingRobber) Chain(Place(Robber, CardLocation.SpellZone, 1), Robber * 16);
        bool save = line == SleepyThreat.Typhoon || line == SleepyThreat.StoppedTax;
        Check(DrawResponse(sleepy) == (save ? 0 : -1) && !_ai.HaveSelectedCards(),
            "answer targeted removal with the sole Sleepy only when live under " + line);
        if (save) SleepyRecruit(sleepy, 3);
    }

    private void SleepyAboveDice()
    {
        // lovely37, 45-48. The Dice pay by banishing themselves. Neither promises a summon.
        OpponentDraw();
        var sleepy = Covered(Sleepy, 2);
        var first = Place(Dice, CardLocation.Grave);
        var second = Place(Dice, CardLocation.Grave, 1);
        Place(Rocket, CardLocation.MonsterZone, 1, 1);
        Place(Rocket, CardLocation.MonsterZone, 2, 1);
        Chain(Place(92714517, CardLocation.SpellZone, 2, 1));
        Check(DrawResponse(sleepy) == -1, "wait on Big Welcome with two opposing Rockets");
        End();
        Enemy.SpellZone[2] = null;
        Enemy.MonsterZone[1] = null;
        Chain(Place(2347656, CardLocation.MonsterZone, 3, 1), 2347656 * 16 + 1);
        foreach (var dice in new[] { first, second })
        {
            var offers = Bot.Graveyard.ToArray();
            Check(DrawResponse(offers) == 0 && offers[0] == dice, "activate the first offered graveyard Dice");
            Chain(dice, Dice * 16 + 1);
            Bot.Graveyard.Remove(dice);
            second.Sequence = 0;
            dice.Location = CardLocation.Removed;
            dice.Sequence = Bot.Banished.Count;
            Bot.Banished.Add(dice);
        }
        Check(DrawResponse(sleepy) == 0, "save Sleepy above the two paid Dice and Lovely's pending destruction");
        SleepyRecruit(sleepy, 3);
    }

    private void SleepyAfterRobber()
    {
        // #597235039, 123-125. Big Welcome activated in the GY. Use Box then Robber.
        OpponentDraw();
        Place(Panther, CardLocation.MonsterZone, 2);
        Place(Rocket, CardLocation.MonsterZone, 4);
        var spare = Covered(Sleepy, 0);
        var robber = Covered(Robber, 1);
        var box = Covered(Box, 2);
        var sleepy = Covered(Sleepy, 3);
        var lady = Place(81497285, CardLocation.MonsterZone, 2, 1);
        Chain(Place(92714517, CardLocation.Grave, 5, 1));
        Check(DrawResponse(box, sleepy, robber, spare) == 0, "open Box before either Sleepy");
        box.Position = (int)CardPosition.FaceUp;
        Chain(box);
        Check(DrawResponse(sleepy, robber, spare) == 1, "resolve Graverobber ahead of both Sleepys");
        robber.Position = (int)CardPosition.FaceUp;
        Chain(robber, Robber * 16);
        Chain(lady, lady.Id * 16 + 1);
        Check(DrawResponse(sleepy, spare) == -1, "leave space for the pending Graverobber summon");
        End();

        // 133-137. Fisherman arrived, then S:P answered its effect and removed Panther.
        Bot.SpellZone[1] = null;
        robber.Location = CardLocation.Grave;
        Bot.Graveyard.Add(robber);
        var dark = Place(Dark, CardLocation.Grave, 5);
        var fish = Place(Fisherman, CardLocation.MonsterZone, 1);
        Chain(fish, Fisherman * 16 + 1);
        Chain(Place(29301450, CardLocation.MonsterZone, 1, 1), 29301450 * 16 + 1);
        Check(DrawResponse(sleepy, spare, robber) == 2, "reset Dark through the graveyard Robber first");
        Chain(robber, Robber * 16 + 1);
        Check(DrawResponse(sleepy, spare) == -1, "hold both Sleepys above the reset");
        _duel.SolvingChainIndex = 3;
        Check(Pick(HintMsg.Set, dark, Card(10045474, CardLocation.Grave, 1)) == dark, "take the offered Dark");
        End();
        Bot.Graveyard.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        dark.Position = (int)CardPosition.FaceDown;
        dark.Sequence = 1;
        Bot.SpellZone[1] = dark;
        Bot.MonsterZone[2] = null;
        Check(DrawResponse(sleepy, spare) == 0, "use the first offered Sleepy once Panther leaves");
        SleepyRecruit(sleepy, 2);
    }

    private enum SheepReplacement
    {
        SpentSleepy, LiveBox, TwoTyphoons, Lovely, RaigekiBreak, OtherCopy, PendingSleepy, StoppedSleepy
    }

    private void SheepDuringRemoval(SheepReplacement line)
    {
        OpponentDraw();
        var sleepy = Covered(Sleepy, 2);
        Place(Rocket, CardLocation.MonsterZone, 2, 1);
        if (line == SheepReplacement.Lovely)
        {
            // lovely38. Only when Lovely resolves does she choose the recruited Panther.
            Chain(Place(2347656, CardLocation.MonsterZone, 3, 1), 2347656 * 16 + 1);
            for (int i = 0; i < 2; ++i)
            {
                var dice = Place(Dice, CardLocation.Grave);
                Chain(dice, Dice * 16 + 1);
                Bot.Graveyard.Remove(dice);
                dice.Location = CardLocation.Removed;
                dice.Sequence = i;
                Bot.Banished.Add(dice);
            }
            Check(DrawResponse(sleepy) == 0, "chain Sleepy before Lovely chooses a card");
            SleepyRecruit(sleepy, 3);
            var panther = Place(Panther, CardLocation.MonsterZone, 3);
            for (int i = 4; i > 1; --i)
            {
                _duel.SolvingChainIndex = i;
                _ai.OnChainSolved(i);
            }
            _duel.SolvingChainIndex = 1;
            _duel.CurrentChainInfo[0].Targets.Add(panther);
            _duel.ChainTargets.Add(panther);
            Check(_ai.OnSelectEffectYn(Bot.MonsterZone[1], 96), "protect Panther when Lovely chooses it on resolution");
            return;
        }

        // aimL38. The sole covered card is still face-up when Typhoon resolves.
        // The other cases isolate the replacement prompt after different legal chains.
        ClientCard box = null;
        if (line == SheepReplacement.LiveBox || line == SheepReplacement.TwoTyphoons)
            box = Place(Box, CardLocation.SpellZone, 1);
        if (line == SheepReplacement.OtherCopy || line == SheepReplacement.PendingSleepy)
        {
            sleepy.Position = (int)CardPosition.FaceUp;
            Chain(sleepy, Sleepy * 16);
        }
        if (line == SheepReplacement.RaigekiBreak)
            OpposingTarget(4178474, Place(Knight, CardLocation.MonsterZone, 4));
        else
        {
            var target = line == SheepReplacement.LiveBox ? box : sleepy;
            Chain(Place(5318639, CardLocation.SpellZone, 1, 1));
            _duel.CurrentChainInfo.Last().Targets.Add(target);
            _duel.ChainTargets.Add(target);
        }
        if (line == SheepReplacement.TwoTyphoons)
        {
            var second = Place(5318639, CardLocation.SpellZone, 3, 1);
            Chain(second);
            _duel.CurrentChainInfo.Last().Targets.Add(box);
            _duel.ChainTargets.Add(box);
        }
        int removalIndex = _duel.CurrentChain.Count;
        ClientCard sheep;
        if (line == SheepReplacement.SpentSleepy)
        {
            Place(Rocket, CardLocation.MonsterZone, 1, 1);
            Check(DrawResponse(sleepy) == 0, "save the targeted Sleepy before Typhoon resolves");
            SleepyRecruit(sleepy, 3);
            Place(Panther, CardLocation.MonsterZone, 3);
            sheep = Bot.MonsterZone[1];
        }
        else
        {
            sheep = Token(0, Sheep);
            if (line == SheepReplacement.OtherCopy) sleepy = Covered(Sleepy, 3);
            if (line != SheepReplacement.PendingSleepy)
            {
                sleepy.Position = (int)CardPosition.FaceUp;
                Chain(sleepy, Sleepy * 16);
                if (line == SheepReplacement.StoppedSleepy)
                {
                    Chain(Card(14558127, CardLocation.Hand, 1));
                    _duel.NegatedChainIndexList.Add(2);
                }
            }
        }
        for (int i = _duel.CurrentChain.Count; i > removalIndex; --i)
        {
            _duel.SolvingChainIndex = i;
            _ai.OnChainSolved(i);
        }
        _duel.SolvingChainIndex = removalIndex;
        Check(_ai.OnSelectEffectYn(sheep, 96) == (line != SheepReplacement.SpentSleepy),
            "decline replacement only for Typhoon on the exact spent Sleepy under " + line);
    }

    private void SaveSleepyAndRobber()
    {
        _duel.Player = 1;
        // The IMPH 1766 board on the opponent's first Main Phase.
        Place(Queen, CardLocation.MonsterZone);
        Place(Rocket, CardLocation.MonsterZone, 1);
        Place(Box, CardLocation.SpellZone);
        var robber = Place(Robber, CardLocation.SpellZone, 1);
        var sleepy = Place(Sleepy, CardLocation.SpellZone, 2);
        robber.Position = sleepy.Position = (int)CardPosition.FaceDownDefence;
        Chain(Place(Duster, CardLocation.SpellZone, 0, 1));
        Check(_ai.OnSelectChain(new[] { robber, sleepy }, new[] { Robber * 16, Sleepy * 16 },
            new[] { false, false }, 0) == 1, "chain Sleepy first to Duster with three open zones");
        sleepy.Position = (int)CardPosition.FaceUpAttack;
        Chain(sleepy, Sleepy * 16);
        Check(_ai.OnSelectChain(new[] { robber }, new[] { Robber * 16 }, new[] { false }, 0) == 0,
            "chain set Graverobber above Sleepy even without an opposing monster");
        robber.Position = (int)CardPosition.FaceUpAttack;
        Chain(robber, Robber * 16);
        _duel.SolvingChainIndex = 3;
        Check(Pick(HintMsg.ToGrave, Card(Fisherman), Card(Knight), Card(Rocket)).Id == Knight,
            "send a fresh Knight before Sheep occupy the other zones");
        var knight = Place(Knight, CardLocation.Grave);
        Check(_ai.OnSelectYesNo(Robber * 16 + 2) && Pick(HintMsg.SpSummon, knight) == knight,
            "revive the newly sent Knight with Graverobber");
        Bot.Graveyard.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        knight.Sequence = 2;
        Bot.MonsterZone[2] = knight;
        _ai.OnChainSolved(3);
        _duel.SolvingChainIndex = 2;
        var numbers = new[] { 1, 2, 1 };
        Check(numbers[_ai.OnAnnounceNumber(numbers)] == 2,
            "recount two remaining zones after the higher revival resolves");
        Token(3, Sheep);
        var sheep = Token(4, Sheep + 1);
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        Check(_ai.OnSelectEffectYn(sheep, 96), "use an offered Sheep replacement to protect face-up Box from Duster");
    }

    private enum RobberPair
    {
        Live, Alone, DeckKnight, TwoFree, GraveFish, NoDice, LastDice, NoSearch, OneFree,
        Negated, Replaced, EnemyHand, SpentKnight, SpentFish, DrollLock, NoFoe
    }

    private void RobberAboveFisherman(RobberPair line)
    {
        // pair33d #63-68 and alone33 #63-67. Robber resolves before the hand summon.
        _duel.Player = 1;
        Place(Rocket, CardLocation.MonsterZone, 1);
        Place(Queen, CardLocation.MonsterZone, 2);
        Place(Box, CardLocation.SpellZone, 2);
        var robber = Place(Robber, CardLocation.SpellZone, 1);
        var spare = Place(Robber, CardLocation.SpellZone, 3);
        robber.Position = spare.Position = (int)CardPosition.FaceDownDefence;
        Place(Wizard, CardLocation.Hand);
        Place(Dark, CardLocation.Hand, 1);
        Place(Rocket, CardLocation.Hand, 2);
        if (line == RobberPair.TwoFree || line == RobberPair.OneFree) Token(4, Sheep);
        if (line == RobberPair.OneFree) Token(0, Sheep + 1);
        if (line == RobberPair.SpentKnight)
        {
            Chain(Place(Knight, CardLocation.MonsterZone, 3), Knight * 16 + 1);
            End(true);
        }
        if (line == RobberPair.DrollLock)
        {
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            End();
        }
        var knight = line == RobberPair.DeckKnight ? null : Place(Knight, CardLocation.Grave);
        if (line == RobberPair.GraveFish) Place(Fisherman, CardLocation.Grave, 1);
        if (line == RobberPair.NoDice || line == RobberPair.LastDice || line == RobberPair.NoSearch)
            foreach (int id in new[] { Box, Magic, Dice, Dark, Sleepy })
            {
                if (line == RobberPair.NoDice && id != Dice) continue;
                int keep = id == Dice && line == RobberPair.LastDice ? 1 : 0;
                while (Bot.GetCardCountInDeck(id) > keep) Place(id, CardLocation.Grave, Bot.Graveyard.Count);
            }
        var fish = line == RobberPair.SpentFish ? FishermanRemoval(true)
            : Place(line == RobberPair.Alone ? Duster : Fisherman, CardLocation.Hand, 3);
        if (line == RobberPair.SpentFish)
        {
            Bot.MonsterZone[3] = null;
            fish.Location = CardLocation.Hand;
            Bot.Hand.Add(fish);
            _ai.OnMove(fish, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Hand);
        }
        var foe = Place(56495147, CardLocation.MonsterZone, 0, 1);
        var publicGrave = Place(55273560, CardLocation.Grave, 0, 1);
        if (line == RobberPair.Live)
            Check(_ai.OnSelectChain(new[] { fish, robber, spare }, new[] { Fisherman * 16, Robber * 16, Robber * 16 },
                new[] { false, false, false }, 32896) == 0, "start with the offered hand Fisherman");
        if (line == RobberPair.EnemyHand)
        {
            Place(Panther, CardLocation.MonsterZone, 1, 1);
            Chain(Card(Fisherman, CardLocation.Hand, 1), Fisherman * 16);
        }
        else if (line != RobberPair.Alone) Chain(fish, Fisherman * 16);
        if (line == RobberPair.Live || line == RobberPair.Alone)
            Check(_ai.OnSelectChain(new[] { robber, spare }, new[] { Robber * 16, Robber * 16 },
                new[] { false, false }, line == RobberPair.Alone ? 32896 : 0) == 0, "activate set Graverobber for " + line);
        robber.Position = (int)CardPosition.FaceUpAttack;
        Chain(robber, Robber * 16);
        if (line == RobberPair.Negated) _duel.NegatedChainIndexList.Add(1);
        if (line == RobberPair.NoFoe) Enemy.MonsterZone[0] = null;
        if (line == RobberPair.Replaced)
        {
            Bot.Hand.Remove(fish);
            fish.Location = CardLocation.Grave;
            Bot.Graveyard.Add(fish);
            _ai.OnMove(fish, 0, (int)CardLocation.Hand, 0, (int)CardLocation.Grave);
            Place(Fisherman, CardLocation.Hand, 3);
        }
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        var deck = new[] { Box, Magic, Dice, Dark, Sleepy, Panther, Fisherman, Rocket, Knight, Jinzo }
            .SelectMany(id => Enumerable.Range(0, Bot.GetCardCountInDeck(id)).Select(i => Card(id))).ToArray();
        int send = line == RobberPair.Live || line == RobberPair.TwoFree || line == RobberPair.GraveFish
            ? Dice : line == RobberPair.DeckKnight || line == RobberPair.NoDice || line == RobberPair.LastDice
                || line == RobberPair.Replaced || line == RobberPair.NoFoe ? Knight : Fisherman;
        Check(Pick(HintMsg.ToGrave, deck).Id == send, "choose Graverobber's live send for " + line);
        var sent = Place(send, CardLocation.Grave, Bot.Graveyard.Count);
        if (knight == null) knight = sent;
        var grave = new[] { publicGrave }.Concat(Bot.Graveyard.Where(c => c.IsMonster()).Reverse()).ToArray();
        var revive = _ai.OnSelectYesNo(Robber * 16 + 2) ? Pick(HintMsg.SpSummon, grave) : null;
        int expected = line == RobberPair.Replaced || send == Fisherman ? Fisherman : Knight;
        Check(revive != null && Bot.Graveyard.Contains(revive) && revive.Id == expected,
            "revive the offered partner above Fisherman for " + line);
        if (line != RobberPair.Live) return;

        Bot.Graveyard.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = knight;
        SpecialSummon(knight);
        _duel.SolvingChainIndex = 1;
        Bot.Hand.Remove(fish);
        fish.Location = CardLocation.MonsterZone;
        fish.Sequence = 3;
        Bot.MonsterZone[3] = fish;
        SpecialSummon(fish);
        End();
        Check(_ai.OnSelectChain(new[] { fish, knight }, new[] { Fisherman * 16 + 1, Knight * 16 + 1 },
            new[] { false, false }, 8421504) == 0, "use Fisherman's destruction with a fresh Knight beside it");
        Chain(fish, Fisherman * 16 + 1);
        Check(Pick(HintMsg.Destroy, foe) == foe && _ai.OnSelectEffectYn(knight, Knight * 16 + 1),
            "keep the separate Knight search after targeting the opposing monster");
    }

    private enum FishermanZone
    {
        Main1, Main2, HandNegated, FieldNegated, NoFisherman, NoSetImperm,
        NoQueen, NoExceed, TwoFree, Vanilla, Battle, EndPhase, DusterPending
    }

    private void ReserveFishermanZone(FishermanZone line)
    {
        // cancelq32 #112. Only Impermanence and Sleepy are offered on Wizard's summon.
        _duel.Player = 1;
        _duel.Turn = 3;
        _ai.OnNewTurn();
        Place(Knight, CardLocation.MonsterZone);
        Place(line == FishermanZone.NoExceed ? Rocket : Exceed, CardLocation.MonsterZone, 1);
        Place(line == FishermanZone.NoQueen ? Rocket : Queen, CardLocation.MonsterZone, 2);
        if (line == FishermanZone.FieldNegated) FishermanRemoval(true);
        else if (line != FishermanZone.TwoFree) Place(Jinzo, CardLocation.MonsterZone, 3);
        Place(Rocket, CardLocation.Hand);
        var fish = line == FishermanZone.NoFisherman ? null : Place(Fisherman, CardLocation.Hand, 1);
        Place(Dark, CardLocation.Hand, 2);
        var sleepy = Place(Sleepy, CardLocation.SpellZone, 3);
        sleepy.Position = (int)CardPosition.FaceDownDefence;
        var offers = new List<ClientCard>();
        if (line == FishermanZone.NoSetImperm) Place(10045474, CardLocation.Hand);
        else
        {
            for (int i = 2; i >= 1; i--)
            {
                var trap = Place(10045474, CardLocation.SpellZone, i);
                trap.Position = (int)CardPosition.FaceDownDefence;
                if (line != FishermanZone.Vanilla) offers.Add(trap);
            }
        }
        var foe = Place(line == FishermanZone.Vanilla ? BlueEyes : Wizard, CardLocation.MonsterZone, 0, 1);
        if (line == FishermanZone.HandNegated)
        {
            Chain(foe, Wizard * 16);
            End(true);
            Chain(fish, Fisherman * 16);
            End(true);
        }
        _duel.Phase = line == FishermanZone.Main2 ? DuelPhase.Main2 : line == FishermanZone.Battle
            ? DuelPhase.BattleStart : line == FishermanZone.EndPhase ? DuelPhase.End : DuelPhase.Main1;
        _ai.OnNewPhase();
        if (line == FishermanZone.DusterPending) Chain(Place(Duster, CardLocation.SpellZone, 0, 1));
        offers.Add(sleepy);
        var descs = offers.Select(c => c == sleepy ? Sleepy * 16 : 0).ToArray();
        var forced = new bool[offers.Count];
        bool reserve = line == FishermanZone.Main1 || line == FishermanZone.Main2;
        int choice = _ai.OnSelectChain(offers, descs, forced, reserve ? 64 : 0);
        Check(choice == (reserve ? -1 : offers.Count - 1) && !_ai.HaveSelectedCards(),
            "hold Sleepy in the final zone only for live Fisherman and Imperm on " + line);
        if (line != FishermanZone.Main1) return;

        Chain(foe, Wizard * 16);
        Check(_ai.OnSelectChain(offers, descs, forced, 0) == 0, "chain the first Imperm above Wizard");
        var imperm = offers[0];
        imperm.Position = (int)CardPosition.FaceUpAttack;
        Chain(imperm);
        Check(Pick(HintMsg.Disable, foe) == foe, "target the activating Wizard");
        _duel.CurrentChainInfo.Last().Targets.Add(foe);
        _duel.ChainTargets.Add(foe);
        _duel.SolvingChainIndex = 2;
        _ai.OnHintZone(0, 0x100 << imperm.Sequence);
        Set(foe, "Disabled", 1);
        _duel.NegatedChainIndexList.Add(1);
        End();
        Bot.SpellZone[imperm.Sequence] = null;
        imperm.Location = CardLocation.Grave;
        Bot.Graveyard.Add(imperm);
        _ai.OnMove(imperm, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        // fight32 #98. A fresh trigger window follows resolution of the monster effect.
        Check(!_ai.HaveSelectedCards() && Bot.MonsterZone[4] == null
            && _ai.OnSelectChain(new[] { fish, sleepy }, new[] { Fisherman * 16, Sleepy * 16 },
                new[] { false, false }, 8421376) == 0 && !_ai.HaveSelectedCards(),
            "take Fisherman's delayed summon after Imperm while keeping Sleepy set");
    }

    private void ReserveRobberZone(int free)
    {
        _duel.Player = 1;
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        for (int i = 0; i < 5 - free; i++)
            Place(new[] { Rocket, Queen, Knight, Wizard }[i], CardLocation.MonsterZone, i);
        var robber = Place(Robber, CardLocation.SpellZone);
        var sleepy = Place(Sleepy, CardLocation.SpellZone, 1);
        robber.Position = sleepy.Position = (int)CardPosition.FaceDownDefence;
        Chain(Place(Duster, CardLocation.SpellZone, 0, 1));
        if (free == 1)
            Check(_ai.OnSelectChain(new[] { sleepy, robber }, new[] { Sleepy * 16, Robber * 16 },
                new[] { false, false }, 0) == 1, "prefer the set Graverobber in the last open zone");
        // Graverobber is already on the chain when Sleepy is offered.
        robber.Position = (int)CardPosition.FaceUpAttack;
        Chain(robber, Robber * 16);
        int answer = _ai.OnSelectChain(new[] { sleepy }, new[] { Sleepy * 16 }, new[] { false }, 0);
        if (free == 1)
        {
            Check(answer == -1, "do not let a Sheep consume the final zone promised to Graverobber");
            return;
        }
        Check(answer == 0, "chain Sleepy with space beside a pending Graverobber revival");
        sleepy.Position = (int)CardPosition.FaceUpAttack;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 3;
        var counts = free == 4 ? new[] { 1, 4, 3, 2, 1 } : new[] { 1, 2, 1 };
        int sheep = counts[_ai.OnAnnounceNumber(counts)];
        Check(sheep == (free == 4 ? 2 : 1), "reserve the revival slot while declaring Sheep");
        for (int i = 0; i < sheep; i++) Token(5 - free + i, Sheep + i);
        Check(_ai.OnSelectYesNo(Sleepy * 16 + 2) == (free == 4),
            free == 4 ? "recruit Panther while leaving one revival slot" : "decline Panther in Graverobber's last slot");
        if (free == 4) Place(Panther, CardLocation.MonsterZone, 3);
        _ai.OnChainSolved(3);
        _duel.SolvingChainIndex = 2;
        Check(Pick(HintMsg.ToGrave, Card(Knight), Card(Fisherman)).Id == Fisherman,
            "send Fisherman into a live opposing board");
        var fisherman = Place(Fisherman, CardLocation.Grave);
        Check(_ai.OnSelectYesNo(Robber * 16 + 2) && Pick(HintMsg.SpSummon, fisherman) == fisherman,
            "use the reserved slot to revive Fisherman");
    }

    private void WaitToResetBox()
    {
        _duel.Player = 1;
        var robber = Place(Robber, CardLocation.Grave);
        var box = Place(Box, CardLocation.Grave);
        var sleepy = Place(Sleepy, CardLocation.SpellZone);
        sleepy.Position = (int)CardPosition.FaceDownDefence;
        var duster = Place(Duster, CardLocation.SpellZone, 0, 1);
        Chain(duster);
        Check(_ai.OnSelectChain(new[] { robber }, new[] { Robber * 16 + 1 }, new[] { false }, 0) == -1,
            "delay the GY Graverobber reset while Duster would destroy it");
        End();
        Bot.SpellZone[0] = Enemy.SpellZone[0] = null;
        sleepy.Location = duster.Location = CardLocation.Grave;
        Bot.Graveyard.Add(sleepy);
        Enemy.Graveyard.Add(duster);
        Check(_ai.OnSelectChain(new[] { robber }, new[] { Robber * 16 + 1 }, new[] { false }, 0) == 0,
            "use GY Graverobber immediately after Duster resolves");
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Set, duster, sleepy, box) == box, "recover Box over spent Duster and Sleepy");
        End();
    }

    private void SheepOnWipe(int id, bool liveBox, bool setBox = false)
    {
        _duel.Player = 1;
        var sleepy = Place(Sleepy, CardLocation.SpellZone);
        sleepy.Position = (int)CardPosition.FaceDownDefence;
        if (liveBox || setBox)
        {
            var box = Place(Box, CardLocation.SpellZone, 1);
            if (setBox) box.Position = (int)CardPosition.FaceDownDefence;
        }
        if (id == DarkMagicAttack) Place(46986414, CardLocation.MonsterZone, 0, 1);
        Chain(Place(id, CardLocation.SpellZone, 0, 1));
        if (id == Storm) _duel.CurrentChainInfo.Last().Announces.Add(Storm * 16 + 1);
        Check(_ai.OnSelectChain(new[] { sleepy }, new[] { Sleepy * 16 }, new[] { false }, 0) == 0,
            "use set Sleepy under " + NamedCard.Get(id).Name);
        sleepy.Position = (int)CardPosition.FaceUpAttack;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 2;
        var counts = new[] { 1, 4, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 3, "declare three Sheep on the open board");
        var sheep = Token(0, Sheep);
        Token(1, Sheep + 1);
        Token(2, Sheep + 2);
        if (id == DarkMagicAttack && _ai.OnSelectYesNo(Sleepy * 16 + 2)) Place(Panther, CardLocation.MonsterZone, 3);
        _ai.OnChainSolved(2);
        _duel.SolvingChainIndex = 1;
        // Sleepy is still face-up until the chain ends, but has already resolved.
        Check(_ai.OnSelectEffectYn(sheep, 96) == liveBox,
            liveBox ? "spend a Sheep for face-up Box against " + NamedCard.Get(id).Name
                : setBox ? "a face-down Box is ineligible for replacement"
                : "keep the Sheep when only spent Sleepy would be protected from " + NamedCard.Get(id).Name);
    }

    private void SheepOnMonster(bool storm)
    {
        _duel.Player = 1;
        var knight = Place(Knight, CardLocation.MonsterZone);
        var sheep = Token(1, Sheep);
        Place(Sleepy, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (storm)
        {
            Chain(Place(Storm, CardLocation.SpellZone, 0, 1));
            _duel.CurrentChainInfo.Last().Announces.Add(Storm * 16);
        }
        else
        {
            Chain(Place(Duster, CardLocation.SpellZone, 0, 1));
            OpposingTarget(4178474, knight);
        }
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        Check(!_ai.OnSelectEffectYn(sheep, 95) && _ai.OnSelectEffectYn(sheep, 96),
            storm ? "defense Sheep may save attack Knight from Storm's monster mode"
                : "protect Knight from a resolving Raigeki Break above an unrelated Duster");
    }

    private enum FishermanPosition
    {
        BattleStart, Reversed, QueuedAttack, AttackOnly, OwnBattle, MainPhase, DisabledBarrier,
        NoLo, NonRitual, Defence, EqualAttack, Negated, DisabledExceed, OtherSource, OtherMonster
    }

    private void ReviveBehindBarrier(FishermanPosition line)
    {
        // ash0 #62-66. Prayers is below Exceed. Only the existing 2050 ATK Ritual is visible.
        _duel.Player = line == FishermanPosition.OwnBattle ? 0 : 1;
        _duel.Phase = line == FishermanPosition.MainPhase ? DuelPhase.Main1 : DuelPhase.BattleStart;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var barrier = Place(98477480, CardLocation.SpellZone, 2, 1);
        if (line == FishermanPosition.DisabledBarrier) Set(barrier, "Disabled", 1);
        if (line != FishermanPosition.NoLo)
            Place(25801745, CardLocation.MonsterZone, 1, 1).Position = (int)CardPosition.FaceUpDefence;
        var enemy = Card(line == FishermanPosition.NonRitual ? BlueEyes : 10774240, CardLocation.MonsterZone, 1);
        var attack = CardPosition.FaceUpAttack;
        var defence = CardPosition.FaceUpDefence;
        _duel.AddCard(CardLocation.MonsterZone, enemy, 1, 2,
            (int)(line == FishermanPosition.Defence ? defence : attack), enemy.RawId);
        // Impermanence stopped Guardian's own boost, but Barrier still protects it.
        if (line != FishermanPosition.NonRitual) Set(enemy, "Disabled", 1);
        if (line == FishermanPosition.EqualAttack) Set(enemy, "Attack", NamedCard.Get(Fisherman).Attack);

        Place(Queen, CardLocation.MonsterZone, 2);
        var rocket = Place(Rocket, CardLocation.Grave);
        var fish = Place(Fisherman, CardLocation.Grave, 1);
        var exceed = Bot.ExtraDeck.First(c => c.IsCode(Exceed));
        Move958(exceed, CardLocation.MonsterZone, 1);
        SpecialSummon(exceed);
        if (line == FishermanPosition.OtherSource)
            Chain(Place(Robber, CardLocation.SpellZone), Robber * 16);
        else
        {
            var prayers = Place(52472775, CardLocation.Grave, 0, 1);
            Chain(prayers);
            Move958(prayers, CardLocation.Removed);
            if (line == FishermanPosition.BattleStart || line == FishermanPosition.Reversed)
                Check(_ai.OnSelectChain(new[] { exceed }, new[] { Exceed * 16 }, new bool[1], 0) == 0,
                    "accept Exceed above the pending Ritual summon");
            Chain(exceed, Exceed * 16);
        }
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        if (line == FishermanPosition.Negated) _duel.NegatedChainIndexList.Add(_duel.SolvingChainIndex);
        if (line == FishermanPosition.DisabledExceed) Set(exceed, "Disabled", 1);
        if (line == FishermanPosition.BattleStart || line == FishermanPosition.Reversed)
        {
            var offers = line == FishermanPosition.BattleStart ? new[] { fish, rocket } : new[] { rocket, fish };
            Check(Pick(HintMsg.SpSummon, offers) == fish, "preserve Exceed's choice of the offered Fisherman");
        }
        if (line == FishermanPosition.QueuedAttack) _ai.SelectPosition(attack);
        var positions = line == FishermanPosition.AttackOnly ? new[] { attack }
            : line == FishermanPosition.Reversed ? new[] { defence, attack } : new[] { attack, defence };
        int id = line == FishermanPosition.OtherMonster ? Rocket : Fisherman;
        bool protect = line == FishermanPosition.BattleStart || line == FishermanPosition.Reversed;
        Check(_ai.OnSelectPosition(id, positions) == (protect ? defence : attack) && !_ai.HaveSelectedPosition(),
            "choose defence only for Exceed's exposed Fisherman under " + line);
        if (!protect) return;
        End();
        Check(_ai.OnSelectPosition(Fisherman, new[] { attack, defence }) == attack && !_ai.HaveSelectedPosition(),
            "no position preference survives the Exceed chain");
    }

    private enum HandFishermanPosition
    {
        Draw, Reversed, DisabledGuardian, QueuedAttack, AttackOnly, LoOnly, Main1, OwnDraw,
        NoLo, DisabledBarrier, Defence, AlreadyAttacked, EqualAttack, Negated, OtherRitual,
        UnknownDescription, OtherMonster, OtherSource
    }

    private void FishermanFromHand(HandFishermanPosition line)
    {
        const int guardian = 10774240;
        var attack = CardPosition.FaceUpAttack;
        var defence = CardPosition.FaceUpDefence;
        _duel.Player = line == HandFishermanPosition.OwnDraw ? 0 : 1;
        _duel.Turn = _duel.Player == 0 ? 4 : 3;
        _duel.Phase = line == HandFishermanPosition.Main1 || line == HandFishermanPosition.LoOnly
            ? DuelPhase.Main1 : DuelPhase.Draw;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Rocket, CardLocation.MonsterZone, 2);
        var fish = Place(Fisherman, CardLocation.Hand);
        var barrier = Place(98477480, CardLocation.SpellZone, 2, 1);
        var lo = Place(25801745, CardLocation.MonsterZone, 1, 1);
        lo.Position = (int)defence;
        if (line == HandFishermanPosition.LoOnly)
            Chain(lo);
        else
        {
            var boss = Place(line == HandFishermanPosition.OtherRitual ? 4810828 : guardian, CardLocation.MonsterZone, 3, 1);
            if (boss.IsCode(guardian)) Set(boss, "Attack", 4100);
            if (line == HandFishermanPosition.Draw || line == HandFishermanPosition.Reversed)
            {
                // t11 #72-74. Guardian stopped Box. Fisherman's delayed trigger starts a fresh chain.
                var box = Place(Box, CardLocation.SpellZone, 1);
                var dark = Place(Dark, CardLocation.SpellZone, 2);
                Chain(box);
                Chain(boss, guardian * 16 + 1);
                Chain(dark, Dark * 16);
                _duel.NegatedChainIndexList.Add(1);
                End();
                Move958(box, CardLocation.Grave);
                Move958(dark, CardLocation.Grave);
            }
            if (line == HandFishermanPosition.DisabledGuardian)
            {
                Set(boss, "Disabled", 1);
                Set(boss, "Attack", 2050);
            }
            if (line == HandFishermanPosition.NoLo) Move958(lo, CardLocation.Grave);
            if (line == HandFishermanPosition.DisabledBarrier) Set(barrier, "Disabled", 1);
            if (line == HandFishermanPosition.Defence) boss.Position = (int)defence;
            if (line == HandFishermanPosition.AlreadyAttacked) boss.Attacked = true;
            if (line == HandFishermanPosition.EqualAttack) Set(boss, "Attack", NamedCard.Get(Fisherman).Attack);
        }

        if (line == HandFishermanPosition.OtherSource)
            Chain(Place(Robber, CardLocation.SpellZone), Robber * 16);
        else
        {
            if (line == HandFishermanPosition.Draw || line == HandFishermanPosition.Reversed || line == HandFishermanPosition.LoOnly)
                Check(_ai.OnSelectChain(new[] { fish }, new[] { Fisherman * 16 }, new bool[1], 0) == 0
                    && !_ai.HaveSelectedCards() && !_ai.HaveSelectedPosition(), "accept Fisherman without queuing a position under " + line);
            Chain(fish, line == HandFishermanPosition.UnknownDescription ? -1 : Fisherman * 16);
        }
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        if (line == HandFishermanPosition.Negated) _duel.NegatedChainIndexList.Add(_duel.SolvingChainIndex);
        if (line == HandFishermanPosition.QueuedAttack) _ai.SelectPosition(attack);
        var positions = line == HandFishermanPosition.AttackOnly ? new[] { attack }
            : line == HandFishermanPosition.Reversed || line == HandFishermanPosition.QueuedAttack
                ? new[] { defence, attack } : new[] { attack, defence };
        int id = line == HandFishermanPosition.OtherMonster ? Rocket : Fisherman;
        bool protect = line == HandFishermanPosition.Draw || line == HandFishermanPosition.Reversed
            || line == HandFishermanPosition.DisabledGuardian;
        Check(_ai.OnSelectPosition(id, positions) == (protect ? defence : attack) && !_ai.HaveSelectedPosition(),
            "t11 #74 defend hand Fisherman only against the protected attacking Guardian under " + line);
        if (!protect) return;
        End();
        Check(_ai.OnSelectPosition(Fisherman, new[] { attack, defence }) == attack && !_ai.HaveSelectedPosition(),
            "no position preference survives the hand summon chain");
    }

    private enum PendingRitual
    {
        Live, Reversed, NoLoLink, NegatedPrayers, NegatedFish, AlreadyResolved, OurPrayers,
        NoBarrier, DisabledBarrier, LoGone, FullField, OwnTurn, Main2, QueuedAttack, AttackOnly
    }

    private void FishermanAbovePrayers(PendingRitual line)
    {
        // d12 #82. No Ritual is visible. The opponent paid for Prayers before Fisherman joined the chain.
        _duel.Player = line == PendingRitual.OwnTurn ? 0 : 1;
        _duel.Turn = _duel.Player == 0 ? 4 : 3;
        _duel.Phase = line == PendingRitual.Main2 ? DuelPhase.Main2 : DuelPhase.Main1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Place(Rocket, CardLocation.MonsterZone, 2);
        var fish = Place(Fisherman, CardLocation.Hand);
        var barrier = Place(98477480, CardLocation.SpellZone, 2, 1);
        var lo = Place(25801745, CardLocation.MonsterZone, 1, 1);
        lo.Position = (int)CardPosition.FaceUpDefence;
        if (line != PendingRitual.NoLoLink) Chain(lo);
        var prayers = line == PendingRitual.OurPrayers ? Card(52472775, CardLocation.Grave)
            : Place(52472775, CardLocation.Grave, 0, 1);
        if (line == PendingRitual.OurPrayers) Bot.Graveyard.Add(prayers);
        if (line == PendingRitual.AlreadyResolved) Chain(fish, Fisherman * 16);
        Chain(prayers);
        Move958(prayers, CardLocation.Removed);
        if (line == PendingRitual.AlreadyResolved)
        {
            _duel.SolvingChainIndex = 3;
            _ai.OnChainSolved(3);
            _duel.SolvingChainIndex = 2;
        }
        else
        {
            if (line == PendingRitual.Live || line == PendingRitual.Reversed)
                Check(_ai.OnSelectChain(new[] { fish }, new[] { Fisherman * 16 }, new bool[1], 0) == 0
                    && !_ai.HaveSelectedCards() && !_ai.HaveSelectedPosition(), "accept hand Fisherman above Lo and Prayers");
            Chain(fish, Fisherman * 16);
            _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        }
        if (line == PendingRitual.NegatedPrayers) _duel.NegatedChainIndexList.Add(2);
        if (line == PendingRitual.NegatedFish) _duel.NegatedChainIndexList.Add(3);
        if (line == PendingRitual.NoBarrier) Move958(barrier, CardLocation.Grave);
        if (line == PendingRitual.DisabledBarrier) Set(barrier, "Disabled", 1);
        if (line == PendingRitual.LoGone) Move958(lo, CardLocation.Grave);
        if (line == PendingRitual.FullField)
            foreach (int slot in new[] { 0, 2, 3, 4 }) Place(0, CardLocation.MonsterZone, slot, 1);

        var attack = CardPosition.FaceUpAttack;
        var defence = CardPosition.FaceUpDefence;
        if (line == PendingRitual.QueuedAttack) _ai.SelectPosition(attack);
        var positions = line == PendingRitual.AttackOnly ? new[] { attack }
            : line == PendingRitual.Reversed || line == PendingRitual.QueuedAttack
                ? new[] { defence, attack } : new[] { attack, defence };
        bool protect = line == PendingRitual.Live || line == PendingRitual.Reversed || line == PendingRitual.NoLoLink;
        Check(_ai.OnSelectPosition(Fisherman, positions) == (protect ? defence : attack) && !_ai.HaveSelectedPosition(),
            "d12 #82 defend Fisherman only above a live opposing Prayers under " + line);
        if (!protect) return;
        End();
        Check(_ai.OnSelectPosition(Fisherman, new[] { attack, defence }) == attack && !_ai.HaveSelectedPosition(),
            "the spent Prayers chain leaves no pending position");
    }

    private enum FishermanRevival
    {
        Stock, HandFirst, GraveFirst, HandOnly, GraveOnly, Valley, CrowTakesFish, CrowTakesDragon,
        ReadyKnight, JinzoRemoval, RocketProtection, WizardBoard, EnemyBattle
    }

    private static void CheckFishermanRevival()
    {
        foreach (FishermanRevival line in Enum.GetValues(typeof(FishermanRevival)))
            new DarkTimeWizardChecks().ExceedFisherman(line);
    }

    private void ExceedFisherman(FishermanRevival line)
    {
        bool stock = line == FishermanRevival.Stock;
        if (line == FishermanRevival.EnemyBattle)
        {
            _duel.Player = 1;
            _duel.Turn = 3;
            _duel.Phase = DuelPhase.BattleStart;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
            Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        }

        // testY52 #82. Knight has already searched and the opposing field spell remains.
        if (stock)
        {
            Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
            var spent = Place(Knight, CardLocation.MonsterZone);
            Chain(spent, Knight * 16 + 1);
            End();
            Bot.MonsterZone[0] = null;
            spent.Location = CardLocation.Grave;
            Bot.Graveyard.Add(spent);
            Place(Knight, CardLocation.Hand);
            Place(Rocket, CardLocation.Hand, 1);
        }

        var hand = line == FishermanRevival.GraveOnly ? null : Place(Fisherman, CardLocation.Hand, Bot.Hand.Count);
        var grave = line == FishermanRevival.HandOnly ? null : Place(Fisherman, CardLocation.Grave, Bot.Graveyard.Count);
        var dragon = stock ? null : Place(RedEyes, CardLocation.Grave, Bot.Graveyard.Count);
        var expected = grave ?? hand;
        if (stock) Place(Wizard, CardLocation.Grave, Bot.Graveyard.Count);
        if (line == FishermanRevival.ReadyKnight)
            expected = Place(Knight, CardLocation.Hand, Bot.Hand.Count);
        if (line == FishermanRevival.JinzoRemoval)
        {
            Place(0, CardLocation.SpellZone, 0, 1);
            expected = Place(Jinzo, CardLocation.Grave, Bot.Graveyard.Count);
        }
        if (line == FishermanRevival.RocketProtection)
            expected = Place(Rocket, CardLocation.Grave, Bot.Graveyard.Count);
        if (line == FishermanRevival.WizardBoard)
        {
            Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
            Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
            expected = Place(Wizard, CardLocation.Grave, Bot.Graveyard.Count);
        }
        if (line == FishermanRevival.EnemyBattle)
            Place(Knight, CardLocation.Hand, Bot.Hand.Count);
        if (line == FishermanRevival.Valley)
        {
            Place(47355498, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
            Place(Panther, CardLocation.Hand, Bot.Hand.Count);
            expected = hand;
        }

        var exceed = Place(Exceed, CardLocation.MonsterZone, 2);
        Check(_ai.OnSelectEffectYn(exceed, Exceed * 16), "accept offered Exceed trigger under " + line);
        Chain(exceed, Exceed * 16);
        if (line == FishermanRevival.CrowTakesFish || line == FishermanRevival.CrowTakesDragon)
        {
            var target = line == FishermanRevival.CrowTakesFish ? grave : dragon;
            var crow = Place(24508238, CardLocation.Grave, 0, 1);
            crow.LastLocation = CardLocation.Hand;
            Chain(crow, 24508238 * 16);
            _duel.CurrentChainInfo.Last().Targets.Add(target);
            _duel.ChainTargets.Add(target);
            _duel.SolvingChainIndex = 2;
            target.LastLocation = CardLocation.Grave;
            _duel.RemoveCard(CardLocation.Grave, target, 0, target.Sequence);
            _duel.AddCard(CardLocation.Removed, target, 0, 0, (int)CardPosition.FaceUp, target.RawId);
            _ai.OnMove(target, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
            if (target == grave) expected = hand;
        }
        _duel.SolvingChainIndex = 1;
        var offered = Bot.Hand.ToList();
        if (line != FishermanRevival.Valley) offered.AddRange(Bot.Graveyard);
        if (line == FishermanRevival.GraveFirst) offered.Reverse();
        var pick = Pick(HintMsg.SpSummon, offered.ToArray());
        Check(pick == expected && offered.Contains(pick) && !_ai.HaveSelectedCards(),
            "choose the offered " + expected.Name + " from " + expected.Location + " under " + line);
        End();
    }

    private enum TaxFinish
    {
        Native, Empty, Exact, ThreeRemaining, NegatedRoar, NegatedWaboku, PriorRoar, PriorWaboku, NegatedDroll,
        NoTax, NegatedTax, PriorTax, TwoRemaining, DrollLock, Roar, Waboku, Short, Defender, CoveredMonster,
        SetBackrow, Swords, NegatedFish, NoReturn, FishDisabled, FishSpent, ExceedSpent,
        FishDefence, ExceedDefence, ChangedFish, ChangedExceed, Main2, NoBattle
    }

    private static void CheckTaxFinish()
    {
        foreach (TaxFinish line in Enum.GetValues(typeof(TaxFinish)))
            new DarkTimeWizardChecks().ExceedUnderTax(line);
    }

    private void ExceedUnderTax(TaxFinish line)
    {
        const int maxx = 23434538, roar = 36361633, waboku = 12607053;
        _duel.MainPhase.CanBattlePhase = true;
        bool stale = line == TaxFinish.PriorRoar || line == TaxFinish.PriorWaboku || line == TaxFinish.PriorTax;
        if (stale)
        {
            if (line == TaxFinish.PriorTax) Chain(Card(maxx, CardLocation.Hand, 1));
            else Chain(Card(line == TaxFinish.PriorRoar ? roar : waboku, CardLocation.SpellZone, 1));
            End();
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line != TaxFinish.NoTax && line != TaxFinish.PriorTax)
        {
            Chain(Card(maxx, CardLocation.Hand, 1));
            End(line == TaxFinish.NegatedTax);
        }
        if (line == TaxFinish.Roar || line == TaxFinish.NegatedRoar
            || line == TaxFinish.Waboku || line == TaxFinish.NegatedWaboku)
        {
            bool isRoar = line == TaxFinish.Roar || line == TaxFinish.NegatedRoar;
            Chain(Card(isRoar ? roar : waboku, CardLocation.SpellZone, 1));
            End(line == TaxFinish.NegatedRoar || line == TaxFinish.NegatedWaboku);
        }

        // tax52 #68. The hand effects and the normal summon have already been spent.
        var rocket = Place(Rocket, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand, 1);
        var spare = Place(Knight, CardLocation.Hand, 2);
        Chain(spare, Knight * 16);
        End(true);
        Chain(rocket, Rocket * 16);
        End(true);
        Place(Robber, CardLocation.Grave);
        var panther = Place(Panther, CardLocation.MonsterZone);
        NormalSummon(panther);
        Bot.MonsterZone[0] = null;
        panther.Location = CardLocation.Removed;
        Bot.Banished.Add(panther);
        Place(Wizard, CardLocation.Grave, 1);
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        SpecialSummon(knight);
        Chain(knight, Knight * 16 + 1);
        var fish = Place(Fisherman, CardLocation.Hand, 3);
        Chain(fish, Fisherman * 16);
        Bot.Hand.Remove(fish);
        fish.Location = CardLocation.MonsterZone;
        fish.Sequence = 1;
        Bot.MonsterZone[1] = fish;
        SpecialSummon(fish);
        End();

        // Supply the observed aftermath of Dark destroying the target above Fisherman.
        var target = Place(21848500, CardLocation.MonsterZone, 0, 1);
        if (line != TaxFinish.NoReturn)
        {
            Chain(fish, Fisherman * 16 + 1);
            _duel.CurrentChainInfo.Last().Targets.Add(target);
            _duel.ChainTargets.Add(target);
        }
        if (line == TaxFinish.NegatedFish) _duel.NegatedChainIndexList.Add(1);
        var dark = Place(Dark, CardLocation.SpellZone, 2);
        Chain(dark, Dark * 16);
        if (line == TaxFinish.DrollLock || line == TaxFinish.NegatedDroll)
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
        Enemy.MonsterZone[0] = null;
        target.Location = CardLocation.Grave;
        Enemy.Graveyard.Add(target);
        End(line == TaxFinish.NegatedDroll);
        dark.Position = (int)CardPosition.FaceDown; // Robber reset after the observed destruction.
        if (line != TaxFinish.Empty)
            Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
        Enemy.LifePoints = line == TaxFinish.Exact ? 5250 : line == TaxFinish.Short ? 5251 : 4950;

        if (line == TaxFinish.TwoRemaining || line == TaxFinish.ThreeRemaining)
        {
            int remaining = line == TaxFinish.TwoRemaining ? 2 : 3;
            while (Enemy.Deck.Count > remaining) Enemy.Deck.RemoveAt(Enemy.Deck.Count - 1);
        }
        bool canBattle = line != TaxFinish.Main2 && line != TaxFinish.NoBattle;
        if (line == TaxFinish.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        var main = OpeningMenu(magic);
        main.CanBattlePhase = canBattle;
        if (line == TaxFinish.Native)
        {
            foreach (var card in Bot.ExtraDeck.Where(c => c.IsCode(Queen, Exceed)).OrderBy(c => c.IsCode(Exceed)))
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
                main.SpecialSummonableCards.Add(card);
            }
            var summon = _ai.OnSelectIdleCmd(main);
            Check(summon.Action == MainPhaseAction.MainAction.SpSummon
                && main.SpecialSummonableCards[summon.Index].IsCode(Exceed)
                && Pick(HintMsg.Release, fish, knight) == knight,
                "tax52 #68-69 release spent Knight for Exceed and keep returning Fisherman");
        }
        Bot.MonsterZone[2] = null;
        knight.Location = CardLocation.Grave;
        knight.Sequence = Bot.Graveyard.Count;
        Bot.Graveyard.Add(knight);
        _ai.CleanSelectMaterials(); // GameBehavior.OnSpSummoning ends the release prompt.
        var boss = Place(Exceed, CardLocation.MonsterZone, 2);
        SpecialSummon(boss);
        if (line == TaxFinish.Defender) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line == TaxFinish.CoveredMonster) Place(0, CardLocation.MonsterZone, 0, 1);
        if (line == TaxFinish.SetBackrow) Place(0, CardLocation.SpellZone, 0, 1);
        if (line == TaxFinish.Swords) Place(72302403, CardLocation.SpellZone, 0, 1);
        if (line == TaxFinish.FishDisabled) Set(fish, "Disabled", 1);
        if (line == TaxFinish.FishSpent) fish.Attacked = true;
        if (line == TaxFinish.ExceedSpent) boss.Attacked = true;
        if (line == TaxFinish.FishDefence) fish.Position = (int)CardPosition.FaceUpDefence;
        if (line == TaxFinish.ExceedDefence) boss.Position = (int)CardPosition.FaceUpDefence;
        if (line == TaxFinish.ChangedFish) Set(fish, "Attack", 1950);
        if (line == TaxFinish.ChangedExceed) Set(boss, "Attack", 3500);

        bool finish = line == TaxFinish.Native || line == TaxFinish.Empty || line == TaxFinish.Exact
            || line == TaxFinish.NegatedRoar || line == TaxFinish.NegatedWaboku || line == TaxFinish.NegatedDroll
            || line == TaxFinish.ThreeRemaining
            || line == TaxFinish.PriorRoar || line == TaxFinish.PriorWaboku;
        Check(_ai.OnSelectEffectYn(boss, Exceed * 16) == !finish && !_ai.HaveSelectedCards(),
            "tax52 #72-73 check the optional Exceed summon under " + line);

        // Independently offer the idle menu after passing Exceed, even in the controls.
        main = OpeningMenu(magic);
        main.CanBattlePhase = canBattle;
        var action = _ai.OnSelectIdleCmd(main);
        if (!finish)
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == magic,
                "allow the offered Last fusion when the taxed finish is unconfirmed under " + line);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == magic
            && !_ai.HaveSelectedCards(), "set Last without fusing away the hand under " + line);
        Bot.Hand.Remove(magic);
        spare.Sequence = 1;
        magic.Location = CardLocation.SpellZone;
        magic.Position = (int)CardPosition.FaceDown;
        magic.Sequence = 1;
        Bot.SpellZone[1] = magic;
        main = OpeningMenu();
        main.CanBattlePhase = true;
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards()
            && Bot.Hand.Contains(rocket) && Bot.Hand.Contains(spare) && Bot.MonsterZone[1] == fish && Bot.MonsterZone[2] == boss,
            "take the offered Battle Phase with 5250 and both hand monsters under " + line);
    }

    private enum RocketFinish
    {
        Native, Empty, LastSet, JustAboveQueen, Exact, QueenExact, Short, Roar, Waboku, Defender,
        HiddenMonster, HiddenSet, Swords, LostReturn, Disabled, Attacked, Defence, Modified, NoBattle, Main2
    }

    private static void CheckRocketFinish()
    {
        foreach (RocketFinish line in Enum.GetValues(typeof(RocketFinish)))
            new DarkTimeWizardChecks().RocketBeforeQueen(line);
    }

    private void RocketBeforeQueen(RocketFinish line)
    {
        // Vary LP at the taxHold2 #77 recruit and #81 contact menus. Exceed plus Queen has only 6000.
        Enemy.LifePoints = 6150;
        if (line == RocketFinish.JustAboveQueen) Enemy.LifePoints = 6001;
        if (line == RocketFinish.QueenExact) Enemy.LifePoints = 6000;
        if (line == RocketFinish.Exact) Enemy.LifePoints = 6750;
        if (line == RocketFinish.Short) Enemy.LifePoints = 6751;
        _duel.MainPhase.CanBattlePhase = true;
        Chain(Card(23434538, CardLocation.Hand, 1));
        End();
        if (line == RocketFinish.Roar || line == RocketFinish.Waboku)
        {
            Chain(Card(line == RocketFinish.Roar ? 36361633 : 12607053, CardLocation.SpellZone, 1));
            End();
        }
        if (line != RocketFinish.Empty)
            Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
        var magic = line == RocketFinish.LastSet ? Covered(Magic, 1) : Place(Magic, CardLocation.Hand);
        var rocket = Place(Rocket, CardLocation.Hand, Bot.Hand.Count);
        var spare = Place(Knight, CardLocation.Hand, Bot.Hand.Count);
        Chain(spare, Knight * 16);
        End(true);
        Chain(rocket, Rocket * 16);
        End(true);
        var panther = Place(Panther, CardLocation.MonsterZone);
        NormalSummon(panther);
        Bot.MonsterZone[0] = null;
        panther.Location = CardLocation.Removed;
        Bot.Banished.Add(panther);
        var wizard = Place(Wizard, CardLocation.Grave);
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        Chain(knight, Knight * 16 + 1);
        End();
        var fish = FishermanRemoval(line == RocketFinish.LostReturn);
        Covered(Dark, 2);
        Bot.MonsterZone[2] = null;
        knight.Location = CardLocation.Grave;
        knight.Sequence = Bot.Graveyard.Count;
        Bot.Graveyard.Add(knight);
        var boss = Place(Exceed, CardLocation.MonsterZone, 2);
        SpecialSummon(boss);
        Check(_ai.OnSelectEffectYn(boss, Exceed * 16), "5250 still needs Exceed's recruit under " + line);
        Chain(boss, Exceed * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, rocket, spare, knight, wizard) == rocket,
            "summon the offered hand Rocket ahead of spent Knight under " + line);
        Bot.Hand.Remove(rocket);
        spare.Sequence = Bot.Hand.Count - 1;
        rocket.Location = CardLocation.MonsterZone;
        rocket.Sequence = 1;
        Bot.MonsterZone[1] = rocket;
        SpecialSummon(rocket);
        End();

        if (line == RocketFinish.Defender) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line == RocketFinish.HiddenMonster) Place(0, CardLocation.MonsterZone, 0, 1);
        if (line == RocketFinish.HiddenSet) Place(0, CardLocation.SpellZone, 0, 1);
        if (line == RocketFinish.Swords) Place(72302403, CardLocation.SpellZone, 0, 1);
        if (line == RocketFinish.Disabled) Set(rocket, "Disabled", 1);
        if (line == RocketFinish.Attacked) rocket.Attacked = true;
        if (line == RocketFinish.Defence) fish.Position = (int)CardPosition.FaceUpDefence;
        if (line == RocketFinish.Modified) Set(rocket, "Attack", 1600);
        if (line == RocketFinish.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }

        bool finish = line == RocketFinish.Native || line == RocketFinish.Empty || line == RocketFinish.LastSet
            || line == RocketFinish.JustAboveQueen || line == RocketFinish.Exact;
        for (int i = 0; i < 2; i++)
        {
            var main = Bot.Hand.Contains(magic) ? OpeningMenu(magic) : OpeningMenu();
            main.CanBattlePhase = line != RocketFinish.NoBattle && line != RocketFinish.Main2;
            foreach (var queen in Bot.ExtraDeck.Where(c => c.IsCode(Queen)))
            {
                queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
                main.SpecialSummonableCards.Add(queen);
            }
            var action = _ai.OnSelectIdleCmd(main);
            if (!finish)
            {
                Check(action.Action == MainPhaseAction.MainAction.SpSummon
                    && main.SpecialSummonableCards[action.Index].IsCode(Queen) && _ai.HaveSelectedCards(),
                    "preserve contact Queen outside Rocket's direct finish under " + line);
                return;
            }
            if (!Bot.Hand.Contains(magic))
            {
                Check(action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards()
                    && Bot.Hand.Contains(spare) && Bot.MonsterZone[1] == rocket && Bot.MonsterZone[2] == boss
                    && Bot.MonsterZone[3] == fish, "keep all three attackers through the next Queen offer under " + line);
                return;
            }
            Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == magic
                && !_ai.HaveSelectedCards(), "set Last before the 6750 direct attacks under " + line);
            Bot.Hand.Remove(magic);
            spare.Sequence = 0;
            magic.Location = CardLocation.SpellZone;
            magic.Position = (int)CardPosition.FaceDown;
            magic.Sequence = 1;
            Bot.SpellZone[1] = magic;
        }
    }

    private enum LastQueenWindow
    {
        Old, Gain, Open, Empty, Reversed, FirstPoint, Exact, NegatedRoar,
        Enough, Short, NoKnight, NoKnightOffer, NoRocket, LostOffer, Main2, NoBattle, Roar, Waboku,
        Defender, SetMonster, SetTrap, Swords, FishDown, BossDown, FishSpent, BossSpent,
        FishDisabled, FishWeakened, BossWeakened, BossBoosted, SaveFish, SaveBoss
    }

    private static void CheckQueenFinish()
    {
        foreach (LastQueenWindow line in Enum.GetValues(typeof(LastQueenWindow)))
            new DarkTimeWizardChecks().QueenAfterDarkMiss(line);
    }

    private void QueenAfterDarkMiss(LastQueenWindow line)
    {
        // taxOld2 #79-84, taxGain2 #82-87 and taxOpen2 #77-82. After Dark misses,
        // Exceed releases Apollousa and revives Fisherman. Both hand effects are spent.
        if (line != LastQueenWindow.Open)
        {
            Chain(Card(23434538, CardLocation.Hand, 1));
            End();
        }
        if (line == LastQueenWindow.Roar || line == LastQueenWindow.Waboku || line == LastQueenWindow.NegatedRoar)
        {
            Chain(Card(line == LastQueenWindow.Waboku ? 12607053 : 36361633, CardLocation.SpellZone, 1));
            End(line == LastQueenWindow.NegatedRoar);
        }
        var knight = line == LastQueenWindow.NoKnight ? null : Place(Knight, CardLocation.Hand);
        var rocket = line == LastQueenWindow.NoRocket ? null : Place(Rocket, CardLocation.Hand, Bot.Hand.Count);
        var last = Place(Magic, CardLocation.Hand, Bot.Hand.Count);
        foreach (var card in Bot.Hand.Where(c => c.IsMonster()))
        {
            Chain(card, card.Id * 16);
            End(true);
        }
        Covered(Dark, 2);
        var boss = Place(Exceed, CardLocation.MonsterZone, 2);
        SpecialSummon(boss);
        var fish = Place(Fisherman, CardLocation.Grave);
        Chain(boss, Exceed * 16);
        Bot.Graveyard.Remove(fish);
        fish.Location = CardLocation.MonsterZone;
        fish.Sequence = 1;
        Bot.MonsterZone[1] = fish;
        SpecialSummon(fish);
        End();
        if (line != LastQueenWindow.Empty)
            Place(68337209, CardLocation.SpellZone, 5, 1).Position = (int)CardPosition.FaceUp;
        Enemy.LifePoints = line == LastQueenWindow.Enough ? 6000 : line == LastQueenWindow.FirstPoint ? 6001
            : line == LastQueenWindow.Exact ? 7850 : line == LastQueenWindow.Short ? 7851
            : line == LastQueenWindow.Gain ? 7400 : 6200;
        if (line == LastQueenWindow.Defender) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line == LastQueenWindow.SetMonster) Place(0, CardLocation.MonsterZone, 0, 1);
        if (line == LastQueenWindow.SetTrap) Place(0, CardLocation.SpellZone, 0, 1);
        if (line == LastQueenWindow.Swords) Place(72302403, CardLocation.SpellZone, 0, 1);
        if (line == LastQueenWindow.FishDown) fish.Position = (int)CardPosition.FaceUpDefence;
        if (line == LastQueenWindow.BossDown) boss.Position = (int)CardPosition.FaceUpDefence;
        if (line == LastQueenWindow.FishSpent) fish.Attacked = true;
        if (line == LastQueenWindow.BossSpent) boss.Attacked = true;
        if (line == LastQueenWindow.FishDisabled) Set(fish, "Disabled", 1);
        if (line == LastQueenWindow.FishWeakened) Set(fish, "Attack", 100);
        if (line == LastQueenWindow.BossWeakened) Set(boss, "Attack", 1500);
        if (line == LastQueenWindow.BossBoosted) Set(boss, "Attack", 3800);
        if (line == LastQueenWindow.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        var main = OpeningMenu(last);
        main.CanBattlePhase = line != LastQueenWindow.Main2 && line != LastQueenWindow.NoBattle;
        bool rescue = line == LastQueenWindow.SaveFish || line == LastQueenWindow.SaveBoss;
        if (rescue)
        {
            OpposingTarget(4178474, line == LastQueenWindow.SaveBoss ? boss : fish);
            Check(_ai.OnSelectChain(new[] { last }, new[] { Magic * 16 }, new[] { false }, 0) == 0,
                "chain Last to Raigeki Break under " + line);
        }
        else
        {
            foreach (var card in Bot.ExtraDeck.Where(c => c.IsCode(Queen)))
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
                main.SpecialSummonableCards.Add(card);
            }
            var action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == last,
                "activate Last before contact after the Exceed revival under " + line);
        }

        Bot.Hand.Remove(last);
        last.Location = CardLocation.SpellZone;
        last.Sequence = 0;
        Bot.SpellZone[0] = last;
        Chain(last, Magic * 16);
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        var queens = Bot.ExtraDeck.Where(c => c.IsCode(Queen)).ToArray();
        Check(queens.Contains(Pick(HintMsg.SpSummon, queens)), "choose an offered Queen under " + line);
        var offers = new[] { rocket, knight, fish, boss }.Where(c => c != null).ToList();
        if (line == LastQueenWindow.NoKnightOffer) offers.Remove(knight);
        if (line == LastQueenWindow.Reversed) offers.Reverse();
        var first = Pick(HintMsg.FusionMaterial, offers.ToArray());
        var expected = line == LastQueenWindow.SaveBoss ? boss
            : line == LastQueenWindow.SaveFish || line == LastQueenWindow.FishDisabled || knight == null
                || line == LastQueenWindow.NoKnightOffer ? fish : knight;
        Check(first == expected && !_ai.HaveSelectedCards(), "choose the first offered Queen material under " + line);
        offers.Remove(first);
        if (line == LastQueenWindow.LostOffer) offers.Remove(rocket);
        var second = Pick(HintMsg.FusionMaterial, offers.ToArray());
        bool finish = line == LastQueenWindow.Old || line == LastQueenWindow.Gain || line == LastQueenWindow.Open
            || line == LastQueenWindow.Empty || line == LastQueenWindow.Reversed || line == LastQueenWindow.FirstPoint
            || line == LastQueenWindow.Exact || line == LastQueenWindow.NegatedRoar;
        expected = finish ? rocket : first == knight ? fish
            : line == LastQueenWindow.NoKnightOffer ? rocket : knight ?? rocket;
        Check(second == expected && offers.Contains(second) && !_ai.HaveSelectedCards(),
            "use the second offered Queen material and preserve lethal Fisherman under " + line);
        End();
    }


    private enum StopDiceLine
    {
        Native, Reversed, LaterDraw, LowLife, Single, PriorGrave, MissingLast, Hand,
        NoPain, Unknown, DisabledPain, Defence, DisabledPhantom, Ordinary, OtherMonster,
        MissingPanther, ExtraSpell, IronWall, Shifter, NegatedShifter, InChain,
        OwnDraw, Standby, Main, WizardChain
    }

    private static void CheckStopDice()
    {
        foreach (StopDiceLine line in Enum.GetValues(typeof(StopDiceLine)))
            new DarkTimeWizardChecks().StopDiceBeforeSummon(line);
    }

    private void StopDiceForcedAttack(ClientCard panther, ClientCard phantom, bool low)
    {
        // stopP46 #12-40. Ash stopped the summon but did not refund Panther's tribute.
        Bot.LifePoints = low ? 2200 : 8000;
        var first = Place(Dice, CardLocation.Hand);
        var left = Place(Magic, CardLocation.Hand, 1);
        var right = Place(Magic, CardLocation.Hand, 2);
        var fish = Place(Fisherman, CardLocation.Hand, 3);
        var second = Place(Dice, CardLocation.Hand, 4);
        NormalSummon(panther);
        OpeningMenu().CanBattlePhase = true;
        Check(_ai.OnSelectChain(new[] { first, left, right, second, panther },
            new[] { Dice * 16, Magic * 16, Magic * 16, Dice * 16, Panther * 16 }, new bool[5], 64) == 4,
            "start with Panther before boosting into Nightmare Pain");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, fish) == fish, "release the only offered Fisherman before Ash");
        Bot.Hand.Remove(fish);
        fish.Location = CardLocation.Grave;
        fish.Sequence = 0;
        Bot.Graveyard.Add(fish);
        second.Sequence = 3;
        _ai.OnMove(fish, 0, (int)CardLocation.Hand, 0, (int)CardLocation.Grave);
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 2, Panther * 16 + 3 }) == 0,
            "choose Panther's summon mode before the response");
        Chain(Card(14558127, CardLocation.Hand, 1), 14558127 * 16);
        Check(_ai.OnSelectChain(new[] { first, second }, new[] { Dice * 16, Dice * 16 }, new bool[2], 0) == -1,
            "never increase the mandatory reflected damage while Ash is pending");
        End();
        foreach (int slot in new[] { 2, 1, 3, 0 })
        {
            for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
            var menu = OpeningMenu(Bot.Hand.Where(c => c.IsCode(Dice)).ToArray());
            menu.CanBattlePhase = true;
            menu.CanEndPhase = false;
            var action = _ai.OnSelectIdleCmd(menu);
            Check(action.Action == MainPhaseAction.MainAction.SetSpell
                && menu.SpellSetableCards[action.Index].IsCode(slot == 2 || slot == 1 ? Magic : Dice),
                "preserve the two Last sets then both Dice before mandatory battle in slot " + slot);
            var set = menu.SpellSetableCards[action.Index];
            Bot.Hand.Remove(set);
            set.Location = CardLocation.SpellZone;
            set.Sequence = slot;
            set.Position = (int)CardPosition.FaceDown;
            Bot.SpellZone[slot] = set;
        }
        var only = OpeningMenu();
        only.CanBattlePhase = true;
        only.CanEndPhase = false;
        Check(_ai.OnSelectIdleCmd(only).Action == MainPhaseAction.MainAction.ToBattlePhase,
            "enter the mandatory battle without boosting Panther");
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = _duel.BattlePhase = new BattlePhase();
        battle.AttackableCards.Add(panther);
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0
            && Pick(HintMsg.AttackTarget, phantom) == phantom && panther.Attack == 2000,
            "attack the only legal Phantom with the original 2000 ATK");
        // Use the observed loss for the next board. At 2200 even the minimum +400 was fatal.
        Bot.LifePoints -= panther.Attack;
        _duel.Phase = DuelPhase.Main2;
        _ai.OnNewPhase();
        Check(_ai.OnSelectIdleCmd(OpeningMenu()).Action == MainPhaseAction.MainAction.ToEndPhase
            && Bot.LifePoints == (low ? 200 : 6000), "keep the unboosted post-battle LP");
    }

    private void StopDiceBeforeSummon(StopDiceLine line)
    {
        // stopP46 #41 and s5Dice1 #41. Neither the next summon nor any hidden hand is known.
        var panther = Place(line == StopDiceLine.MissingPanther ? Rocket : Panther, CardLocation.MonsterZone, 2);
        var phantom = Place(line == StopDiceLine.Ordinary ? Rocket : 80453041, CardLocation.MonsterZone, 2, 1);
        if (line == StopDiceLine.Defence) phantom.Position = (int)CardPosition.FaceUpDefence;
        if (line == StopDiceLine.DisabledPhantom) Set(phantom, "Disabled", 1);
        if (line == StopDiceLine.OtherMonster) Place(BlueEyes, CardLocation.MonsterZone, 3, 1);
        if (line != StopDiceLine.NoPain)
        {
            var pain = Place(line == StopDiceLine.Unknown ? 0 : 65261141, CardLocation.SpellZone, 2, 1);
            pain.Position = (int)(line == StopDiceLine.Unknown ? CardPosition.FaceDown : CardPosition.FaceUp);
            if (line == StopDiceLine.DisabledPain) Set(pain, "Disabled", 1);
        }
        if (line == StopDiceLine.ExtraSpell) Place(0, CardLocation.SpellZone, 0, 1);
        if (line == StopDiceLine.IronWall) Place(30459350, CardLocation.SpellZone, 0, 1);
        if (line == StopDiceLine.Native || line == StopDiceLine.LowLife)
            StopDiceForcedAttack(panther, phantom, line == StopDiceLine.LowLife);
        else
        {
            Bot.LifePoints = 6000;
            Place(Fisherman, CardLocation.Grave);
            Covered(Dice, 0);
            Covered(Magic, 1);
            if (line != StopDiceLine.MissingLast) Covered(Magic, 2);
            // There are only two Dice in stock. The previous GY copy replaces a set copy.
            if (line == StopDiceLine.PriorGrave) Place(Dice, CardLocation.Grave, 1);
            else if (line != StopDiceLine.Single) Covered(Dice, 3);
            if (line == StopDiceLine.Hand) Place(14558127, CardLocation.Hand);
        }
        _duel.Player = line == StopDiceLine.OwnDraw ? 0 : 1;
        _duel.Turn = line == StopDiceLine.LaterDraw ? 5 : line == StopDiceLine.OwnDraw ? 4 : 3;
        _duel.Phase = line == StopDiceLine.Standby ? DuelPhase.Standby
            : line == StopDiceLine.Main || line == StopDiceLine.WizardChain ? DuelPhase.Main1 : DuelPhase.Draw;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        if (line == StopDiceLine.Shifter || line == StopDiceLine.NegatedShifter || line == StopDiceLine.InChain)
        {
            Chain(Card(91800273, CardLocation.Grave, 1));
            if (line != StopDiceLine.InChain) End(line == StopDiceLine.NegatedShifter);
        }
        if (line == StopDiceLine.WizardChain)
        {
            var monster = Place(Wizard, CardLocation.MonsterZone, 1, 1);
            NormalSummon(monster);
            Chain(monster, Wizard * 16);
        }
        var offers = new[] { Bot.SpellZone[3], Bot.SpellZone[0] }.Where(c => c != null).ToList();
        if (line == StopDiceLine.Reversed) offers.Reverse();
        int timing = _duel.CurrentChain.Count != 0 ? 0 : _duel.Phase == DuelPhase.Standby ? 2
            : _duel.Phase == DuelPhase.Main1 ? 4 : 2162688;
        int pick = _ai.OnSelectChain(offers, offers.Select(c => Dice * 16).ToArray(), new bool[offers.Count], timing);
        bool use = line == StopDiceLine.Native || line == StopDiceLine.Reversed || line == StopDiceLine.LaterDraw
            || line == StopDiceLine.LowLife || line == StopDiceLine.NegatedShifter;
        Check(pick == (use ? 0 : -1) && !_ai.HaveSelectedCards(), "choose the Draw Phase Dice expense under " + line);
        if (line != StopDiceLine.Native) return;

        var used = offers[pick];
        var spare = offers[1];
        Check(used == Bot.SpellZone[3] && spare == Bot.SpellZone[0], "activate slot three and retain slot zero");
        used.Position = (int)CardPosition.FaceUp;
        Chain(used, Dice * 16);
        Check(_ai.OnSelectChain(new[] { spare }, new[] { Dice * 16 }, new bool[1], 0) == -1,
            "do not chain the second Dice over the first");
        End();
        Bot.SpellZone[used.Sequence] = null;
        used.Location = CardLocation.Grave;
        used.Sequence = Bot.Graveyard.Count;
        Bot.Graveyard.Add(used);
        Set(panther, "Attack", 2600);
        _ai.OnMove(used, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        Check(_ai.OnSelectChain(new[] { spare }, new[] { Dice * 16 }, new bool[1], 8421376) == -1
            && _ai.OnSelectChain(new[] { spare }, new[] { Dice * 16 }, new bool[1], 1) == -1,
            "keep the other set Dice after the first reaches the graveyard");
        _duel.Phase = DuelPhase.Standby;
        _ai.OnNewPhase();
        Check(_ai.OnSelectChain(new[] { spare }, new[] { Dice * 16 }, new bool[1], 2) == -1,
            "still preserve the spare in Standby");
        _duel.Phase = DuelPhase.Main1;
        _ai.OnNewPhase();
        var wizard = Place(Wizard, CardLocation.MonsterZone, 1, 1);
        Set(wizard, "Attack", 0);
        NormalSummon(wizard);
        // s5Dice1 #47 is an effect prompt. #48 confirms the GY link and banish.
        Check(_ai.OnSelectEffectYn(used, Dice * 16 + 1), "allow the fresh graveyard trigger even against 0 ATK");
        Chain(used, Dice * 16 + 1);
        Bot.Graveyard.Remove(used);
        used.Location = CardLocation.Removed;
        used.Sequence = 0;
        Bot.Banished.Add(used);
        Check(_ai.OnSelectChain(new[] { spare }, new[] { Dice * 16 }, new bool[1], 0) == -1
            && Bot.SpellZone[0] == spare && !_ai.HaveSelectedCards(), "keep the other Dice through the GY response");
    }


    private enum PantherPay
    {
        Native, Reversed, Low, High, NoSpare, NoRocket, NoKnight, GraveOnly, NegatedDice,
        UnboostedKnight, UnboostedRocket, DisabledKnight, KnightDefence, UsedRocket,
        NoBattle, MainTwo, Opponent, Full, SheepFirst, WizardFirst, FishFirst
    }

    private static void CheckPantherPay()
    {
        foreach (PantherPay line in Enum.GetValues(typeof(PantherPay)))
            new DarkTimeWizardChecks().PantherCost(line);
        new DarkTimeWizardChecks().PantherPriorCost(false);
        new DarkTimeWizardChecks().PantherPriorCost(true);
        new DarkTimeWizardChecks().ContactWithoutPanther();
    }

    private void MoveForPanther(ClientCard card, CardLocation destination, int slot = 0)
    {
        var old = card.Location;
        card.LastLocation = old;
        _duel.RemoveCard(old, card, 0, card.Sequence);
        _duel.AddCard(destination, card, 0, slot, (int)CardPosition.FaceUpAttack, card.RawId);
        _ai.OnMove(card, 0, (int)old, 0, (int)destination);
    }

    private void PantherPriorCost(bool afterLast)
    {
        // S_378862960 #36. A graveyard Dice is no proof of a current boost.
        Set(Place(2347656, CardLocation.MonsterZone, 0, 1), "Attack", 1400);
        Place(Duster, CardLocation.Grave);
        Place(Dice, CardLocation.Grave, 1);
        Bot.Banished.Add(Place(Robber, CardLocation.Removed));
        Covered(Sleepy, 2);
        if (afterLast) Bot.Banished.Add(Place(Magic, CardLocation.Removed, 1));
        var spare = Place(Panther, CardLocation.Hand);
        var rocket = Place(Rocket, CardLocation.Hand, 1);
        Chain(rocket, Rocket * 16);
        MoveForPanther(rocket, CardLocation.MonsterZone, 2);
        SpecialSummon(rocket);
        End();
        var lead = Place(Panther, CardLocation.MonsterZone, 1);
        NormalSummon(lead);
        RocketMenu(new ClientCard[0]);
        Chain(lead, Panther * 16);
        Check(Pick(HintMsg.Release, spare, rocket) == rocket, afterLast
            ? "preserve Rocket release after Last while Knight search is live"
            : "S_378862960 #36 preserve unboosted Rocket release");
        if (afterLast) return;
        MoveForPanther(rocket, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        var recruits = new[] { Card(Fisherman), Card(Fisherman), Card(Rocket), Card(Rocket),
            Card(Knight), Card(Knight), Card(Knight), Card(Jinzo) };
        Check(Pick(HintMsg.SpSummon, recruits) == recruits[4], "S_378862960 #39 still recruit the first Knight");
    }

    private void ContactWithoutPanther()
    {
        // S_378863040 #46 was a Queen menu, with no Panther release.
        var rocket = Place(Rocket, CardLocation.MonsterZone, 1);
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        Covered(Box, 2);
        Place(Robber, CardLocation.Hand);
        Place(10045474, CardLocation.Hand, 1);
        var last = Place(Magic, CardLocation.Hand, 2);
        var called = Place(24224830, CardLocation.Hand, 3);
        Place(14558127, CardLocation.Grave);
        Place(Dark, CardLocation.Grave, 1);
        Bot.Banished.Add(Place(Robber, CardLocation.Removed));
        Set(Place(67680512, CardLocation.MonsterZone, 5, 1), "Attack", 300);
        Place(0, CardLocation.SpellZone, 2, 1);
        Place(0, CardLocation.SpellZone, 4, 1);
        // The native menu includes Called because live targets were in the public graveyard.
        Place(92714517, CardLocation.Grave, 0, 1);
        Place(1225009, CardLocation.Grave, 1, 1);
        Place(81497285, CardLocation.Grave, 2, 1);
        Place(41165831, CardLocation.Grave, 3, 1);
        Place(24269961, CardLocation.Grave, 4, 1);
        var menu = RocketMenu(new[] { last, called });
        menu.ActivableDescs[1] = 0;
        foreach (var queen in Bot.ExtraDeck.Where(c => c.Id == Queen))
        {
            queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(queen);
        }
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.SpSummon,
            "S_378863040 #46 keep Queen before Last on the unrelated Knight and Rocket menu");
        Check(_ai.OnSelectCard(new[] { rocket, knight }, 1, 1, HintMsg.FusionMaterial, true).Single() == knight
            && _ai.OnSelectCard(new[] { rocket }, 1, 1, HintMsg.FusionMaterial, true).Single() == rocket,
            "S_378863040 #47-48 use Knight then Rocket as contact materials");
    }

    private void PantherCost(PantherPay line)
    {
        // S_378863000 #24-49. Positions and boosts are public. Keep both sets unidentified.
        bool native = line == PantherPay.Native;
        int boost = line == PantherPay.Low ? 400 : line == PantherPay.High ? 2400 : 1200;
        var lovely = Place(2347656, CardLocation.MonsterZone, 4, 1);
        var rage = Place(67680512, CardLocation.MonsterZone, 6, 1);
        Place(0, CardLocation.SpellZone, 1, 1);
        Place(0, CardLocation.SpellZone, 3, 1);
        Place(Jinzo, CardLocation.Grave);
        var lead = Place(Panther, CardLocation.Hand);
        var dice = Place(Dice, CardLocation.Hand, 1);
        var spare = Place(Panther, CardLocation.Hand, 2);
        var knight = Place(Knight, CardLocation.Hand, 3);
        var rocket = Place(Rocket, CardLocation.Hand, 4);
        var main = RocketMenu(new[] { knight, rocket, dice }, lead, spare, rocket);
        if (native)
        {
            var first = _ai.OnSelectIdleCmd(main);
            Check(first.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[first.Index] == knight,
                "S_378863000 #24 activate Knight before the normal");
        }
        Chain(knight, Knight * 16);
        if (native)
            Check(Pick(HintMsg.Confirm, lead, dice, spare, rocket) == rocket, "S_378863000 #25 reveal Rocket");
        MoveForPanther(knight, CardLocation.MonsterZone, 2);
        SpecialSummon(knight);
        End();
        Bot.Hand.Remove(rocket);
        Bot.Hand.Insert(1, rocket);
        for (int i = 0; i < Bot.Hand.Count; ++i) Bot.Hand[i].Sequence = i;
        Chain(knight, Knight * 16 + 1);
        // The hand link is masked. Its public graveyard move is visible at #30.
        Chain(Card(0, CardLocation.Hand, 1), -1);
        Place(14558127, CardLocation.Grave, 0, 1);
        if (native)
            Check(_ai.OnSelectChain(new[] { dice }, new[] { Dice * 16 }, new bool[1], 0) == 0,
                "S_378863000 #30 use Dice above the opposed Knight search");
        if (line != PantherPay.GraveOnly)
        {
            MoveForPanther(dice, CardLocation.SpellZone, 2);
            Chain(dice, Dice * 16);
        }
        _duel.NegatedChainIndexList.Add(1);
        End(line == PantherPay.NegatedDice);
        MoveForPanther(dice, CardLocation.Grave);
        Set(knight, "Attack", 1700 + boost);
        Set(lovely, "Attack", Math.Max(0, 2900 - boost));
        Set(rage, "Attack", Math.Max(0, 1800 - boost));
        main = RocketMenu(new[] { rocket }, lead, rocket, spare);
        if (native)
        {
            var move = _ai.OnSelectIdleCmd(main);
            Check(move.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[move.Index] == rocket,
                "S_378863000 #34 use Rocket before normal Panther");
        }
        Chain(rocket, Rocket * 16);
        if (native)
        {
            var sends = new[] { Card(Robber), Card(Robber), Card(Box), Card(Box), Card(Magic), Card(Magic),
                Card(Magic), Card(Dice), Card(Dark), Card(Dark), Card(Dark), Card(Sleepy), Card(Sleepy), Card(Sleepy) };
            Check(Pick(HintMsg.ToGrave, sends) == sends[8], "S_378863000 #35 send the first offered Dark");
        }
        Place(Dark, CardLocation.Grave, 2);
        _duel.SolvingChainIndex = 1;
        MoveForPanther(rocket, CardLocation.MonsterZone, 1);
        SpecialSummon(rocket);
        Set(rocket, "Attack", 1500 + boost);
        if (native)
            Check(Pick(HintMsg.Faceup, lovely, rage) == lovely, "S_378863000 #40 reduce the 1700 ATK defender");
        Set(lovely, "Attack", Math.Max(0, lovely.Attack - 1500));
        End();
        main = RocketMenu(new ClientCard[0], lead, spare);
        foreach (var queen in Bot.ExtraDeck.Where(c => c.Id == Queen))
        {
            queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
            main.SpecialSummonableCards.Add(queen);
        }
        if (native)
        {
            var normal = _ai.OnSelectIdleCmd(main);
            Check(normal.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[normal.Index] == lead,
                "S_378863000 #42 normal the first Panther before Queen");
        }
        MoveForPanther(lead, CardLocation.MonsterZone, 3);
        NormalSummon(lead);
        Set(lead, "Attack", 2000 + boost);
        if (native)
            Check(_ai.OnSelectChain(new[] { lead }, new[] { Panther * 16 }, new bool[1], 64) == 0,
                "S_378863000 #45 take the normal summon window");

        // Isolated variations at the cost window. Do not select the activating Panther.
        var costs = new List<ClientCard> { spare, rocket, knight };
        ClientCard expected = knight;
        if (line == PantherPay.NoSpare)
        {
            costs.Remove(spare);
            MoveForPanther(spare, CardLocation.Grave);
        }
        if (line == PantherPay.NoRocket)
        {
            costs.Remove(rocket);
            MoveForPanther(rocket, CardLocation.Grave);
        }
        if (line == PantherPay.NoKnight)
        {
            costs.Remove(knight);
            MoveForPanther(knight, CardLocation.Grave);
            expected = rocket;
        }
        if (line == PantherPay.UnboostedKnight) Set(knight, "Attack", 1700);
        if (line == PantherPay.UnboostedRocket) Set(rocket, "Attack", 1500);
        if (line == PantherPay.DisabledKnight) Set(knight, "Disabled", 1);
        if (line == PantherPay.KnightDefence) knight.Position = (int)CardPosition.FaceUpDefence;
        if (line == PantherPay.UsedRocket) rocket.Attacked = true;
        if (line == PantherPay.NoBattle) main.CanBattlePhase = false;
        if (line == PantherPay.MainTwo)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        if (line == PantherPay.Opponent)
        {
            _duel.Turn = 3;
            _duel.Player = 1;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == PantherPay.Full)
        {
            costs.Add(Place(Queen, CardLocation.MonsterZone, 0));
            costs.Add(Place(RedEyes, CardLocation.MonsterZone, 4));
        }
        if (line == PantherPay.SheepFirst) costs.Add(expected = Token(0, Sheep));
        if (line == PantherPay.WizardFirst) costs.Add(expected = Place(Wizard, CardLocation.Hand, 1));
        if (line == PantherPay.FishFirst) costs.Add(expected = Place(Fisherman, CardLocation.Hand, 1));
        if (line == PantherPay.Reversed) costs.Reverse();
        bool keep = native || line == PantherPay.Reversed || line == PantherPay.Low || line == PantherPay.High;
        if (keep) expected = spare;
        Chain(lead, Panther * 16);
        string label = "S_378863000 " + line;
        var payment = Pick(HintMsg.Release, costs.ToArray());
        Check(payment == expected && !_ai.HaveSelectedCards(), label + " #46 release " + expected.Name);
        if (!keep) return;
        MoveForPanther(payment, CardLocation.Grave);
        Check(Bot.MonsterZone[1] == rocket && Bot.MonsterZone[2] == knight && Bot.MonsterZone[3] == lead
            && Bot.Hand.Count == 0 && Bot.Graveyard.Last() == spare,
            label + " preserve both boosted attackers and the activating Panther");
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 2, Panther * 16 + 3 }) == 0,
            label + " choose the summon mode after payment");
        _duel.SolvingChainIndex = 1;
        var offers = new[] { Card(Fisherman), Card(Fisherman), Card(Rocket), Card(Rocket), Card(Knight), Card(Knight) };
        Check(Pick(HintMsg.SpSummon, offers) == offers[0], label + " #49 keep the first offered Fisherman");
    }

    private enum Revive958
    {
        Native, Reversed, Swapped, Upper, Zero, Over, Unknown, Defence, Disabled, Other, ExtraMonster,
        Backrow, NoBattle, MainTwo, Roar, Waboku, SpentRocket, SpentNormal, SpentPanther,
        SpentQueen, NoReset, NoToss, NoKnightHand, FreshSearch, NoJinzo, NoDice, Redirect,
        ExtraBody, Weakened, BossDown, BossDisabled, HigherChain, NoKnight, NoRocket,
        NoPanther, FishFirst, JinzoFirst, Hit, PriorRocket
    }

    private enum JinzoFinish
    {
        Native, Exact, Short, Low, NoTrapBonus, QueenEnough, Reordered, KeepJinzo,
        Backrow, Extra, Defence, Missing, Other, FaceDown, Spent, Disabled, Equipped, Weak,
        NoBattle, MainTwo, NoRelease, Stopped, NoNormal, NoRocket, NoDice, Waboku, Roar, Reset
    }

    private void JinzoBeforeContact(JinzoFinish line)
    {
        // In the native line Rocket sent Graverobber, which reset Box.
        // Knight paid for Panther and Jinzo destroyed both opposing traps.
        bool keep = line == JinzoFinish.Native || line == JinzoFinish.Exact || line == JinzoFinish.Low
            || line == JinzoFinish.Reordered;
        int gain = line == JinzoFinish.Low || line == JinzoFinish.NoTrapBonus ? 1000 : 1400;
        int bonus = line == JinzoFinish.NoTrapBonus ? 0 : line == JinzoFinish.Low ? 300 : 600;
        Enemy.LifePoints = line == JinzoFinish.Exact ? 10300 : line == JinzoFinish.Short ? 10301
            : line == JinzoFinish.QueenEnough ? 7000 : line == JinzoFinish.Reordered ? 7700 : 8000;
        var lovely = Place(2347656, CardLocation.MonsterZone, 4, 1);
        Set(lovely, "Attack", Math.Max(0, 1400 - gain));
        var rage = Place(line == JinzoFinish.Other ? Wizard : 67680512, CardLocation.MonsterZone, 6, 1);
        Set(rage, "Attack", 1800 - gain);
        if (line == JinzoFinish.Defence) lovely.Position = (int)CardPosition.FaceUpDefence;
        if (line == JinzoFinish.FaceDown) lovely.Position = (int)CardPosition.FaceDownDefence;
        if (line == JinzoFinish.Backrow) Place(0, CardLocation.SpellZone, 2, 1);
        if (line == JinzoFinish.Extra) Place(0, CardLocation.MonsterZone, 2, 1);
        if (line == JinzoFinish.Waboku || line == JinzoFinish.Roar)
        {
            Chain(Card(line == JinzoFinish.Waboku ? 12607053 : 36361633, CardLocation.SpellZone, 1));
            End();
        }
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        SpecialSummon(knight);
        Chain(knight, Knight * 16 + 1);
        Chain(Card(0, CardLocation.Hand, 1), -1);
        Chain(Card(Dice, CardLocation.SpellZone), Dice * 16);
        _duel.NegatedChainIndexList.Add(1);
        End(line == JinzoFinish.NoDice);
        Place(Dice, CardLocation.Grave);
        var rocket = Place(Rocket, CardLocation.Hand);
        if (line != JinzoFinish.NoRocket)
        {
            Chain(rocket, Rocket * 16);
            if (line == JinzoFinish.Native)
            {
                Bot.Banished.Add(Place(Robber, CardLocation.Removed));
                Covered(Box, 2);
            }
            else Place(Dark, CardLocation.Grave, 1);
            End();
        }
        bool last = line == JinzoFinish.KeepJinzo;
        Move958(rocket, CardLocation.MonsterZone, line == JinzoFinish.Reordered ? 3 : 1);
        SpecialSummon(rocket);
        var panther = Place(Panther, CardLocation.MonsterZone, line == JinzoFinish.Reordered ? 1 : last ? 0 : 3);
        if (line != JinzoFinish.NoNormal) NormalSummon(panther);
        else SpecialSummon(panther);
        if (line != JinzoFinish.NoRelease) Chain(panther, Panther * 16);
        if (line == JinzoFinish.Native)
            Check(Pick(HintMsg.Release, rocket, knight) == knight, "Jinzo line pays Knight when no spare Panther is offered");
        Move958(knight, CardLocation.Grave);
        if (line == JinzoFinish.Native)
        {
            _duel.SolvingChainIndex = 1;
            var target = Card(Jinzo);
            Check(Pick(HintMsg.SpSummon, Card(Fisherman), Card(Rocket), Card(Knight), target) == target,
                "Panther still recruits the offered Jinzo after Knight");
        }
        if (line != JinzoFinish.NoRelease) End(line == JinzoFinish.Stopped);
        var jinzo = Place(line == JinzoFinish.Missing ? Fisherman : Jinzo, CardLocation.MonsterZone, 2);
        SpecialSummon(jinzo);
        Set(rocket, "Attack", 1500 + gain);
        Set(panther, "Attack", 2000 + gain);
        Set(jinzo, "Attack", 2400 + gain + bonus);
        if (line == JinzoFinish.Spent) rocket.Attacked = true;
        if (line == JinzoFinish.Disabled) Set(jinzo, "Disabled", 1);
        if (line == JinzoFinish.Equipped)
        {
            Bot.SpellZone[1] = Card(61127349, CardLocation.SpellZone);
            Bot.SpellZone[1].SetEquipTarget(rocket);
        }
        if (line == JinzoFinish.Weak) Set(rocket, "Attack", 1500);
        if (line == JinzoFinish.MainTwo)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        if (line == JinzoFinish.Reset)
        {
            _duel.Turn = 4;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        var box = line == JinzoFinish.Native ? Place(Box, CardLocation.Hand) : null;
        var menu = RocketMenu(new ClientCard[0]);
        menu.CanBattlePhase = line != JinzoFinish.NoBattle && line != JinzoFinish.MainTwo;
        OfferQueens958(menu);
        var action = _ai.OnSelectIdleCmd(menu);
        if (box != null)
        {
            Check(action.Action == MainPhaseAction.MainAction.SetSpell && menu.SpellSetableCards[action.Index] == box
                && !_ai.HaveSelectedCards(), "Jinzo #57 set Box before contact costs the third attack");
            Move958(box, CardLocation.SpellZone, 3);
            menu = RocketMenu(new ClientCard[0]);
            OfferQueens958(menu);
            action = _ai.OnSelectIdleCmd(menu);
        }
        Check(keep ? action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards()
            : action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index].IsCode(Queen),
            "Preserve three boosted attackers with Jinzo " + line);
    }


    private static void CheckQueen958()
    {
        foreach (Revive958 line in Enum.GetValues(typeof(Revive958)))
            new DarkTimeWizardChecks().ReviveKnight958(line);
        foreach (Finish958 line in Enum.GetValues(typeof(Finish958)))
            new DarkTimeWizardChecks().Contact958(line);
        new DarkTimeWizardChecks().SheepQueen978();
    }

    private void Move958(ClientCard card, CardLocation destination, int slot = 0)
    {
        var old = card.Location;
        card.LastLocation = old;
        int player = card.Controller;
        _duel.RemoveCard(old, card, player, card.Sequence);
        var position = destination == CardLocation.SpellZone ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack;
        _duel.AddCard(destination, card, player, slot, (int)position, card.RawId);
        _ai.OnMove(card, player, (int)old, player, (int)destination);
    }

    private void ReviveKnight958(Revive958 line)
    {
        // S_378862958. Record the spent activations through the normal chain callbacks.
        bool native = line == Revive958.Native;
        if (line == Revive958.Roar || line == Revive958.Waboku)
        {
            Chain(Card(line == Revive958.Roar ? 36361633 : 12607053, CardLocation.SpellZone, 1));
            End();
        }
        var raviel = Place(96345184, CardLocation.MonsterZone, 1, 1);
        raviel.Position = (int)CardPosition.FaceUpDefence;
        var link = Place(line == Revive958.Unknown ? 0 : line == Revive958.Other || line == Revive958.Defence ? Wizard : 41999284,
            CardLocation.MonsterZone, line == Revive958.Unknown || line == Revive958.Other || line == Revive958.Defence ? 3 : 6, 1);
        var left = Place(line == Revive958.Hit ? Panther : Rocket, CardLocation.Hand);
        Place(10045474, CardLocation.Hand, 1);
        var right = Place(line == Revive958.Hit ? Rocket : Panther, CardLocation.Hand, 2);
        var rocket = line == Revive958.Hit ? right : left;
        var panther = line == Revive958.Hit ? left : right;
        Place(10045474, CardLocation.Grave);
        Place(Duster, CardLocation.Grave, 1);
        var first = Place(Dark, CardLocation.SpellZone, 2);
        Chain(first, Dark * 16);
        _duel.SolvingChainIndex = 1;
        var added = Pick(HintMsg.AddToHand, Card(Panther), Card(Fisherman), Card(Rocket), Card(Knight), Card(Jinzo));
        if (native) Check(added.Id == Knight, "S_378862958 #35 search Knight with Rocket available");
        End();
        Move958(first, CardLocation.Grave);
        var knight = Place(Knight, CardLocation.Hand, 3);
        if (line != Revive958.NoKnightHand)
        {
            Chain(knight, Knight * 16);
            if (native) Check(Pick(HintMsg.Confirm, rocket, panther) == rocket, "S_378862958 #38 reveal Rocket");
            End();
        }
        Move958(knight, CardLocation.MonsterZone, 2);
        SpecialSummon(knight);
        if (line != Revive958.FreshSearch)
        {
            Chain(knight, Knight * 16 + 1);
            End();
        }
        var robber = Place(Robber, CardLocation.Grave, 3);
        var second = Place(Dark, CardLocation.SpellZone, 2);
        if (line != Revive958.NoToss)
        {
            Chain(second, Dark * 16);
            End();
        }
        Move958(knight, CardLocation.Grave);
        Move958(second, CardLocation.Grave);
        if (line != Revive958.NoReset)
        {
            Chain(robber, Robber * 16 + 1);
            Move958(robber, CardLocation.Removed);
            _duel.SolvingChainIndex = 1;
            Move958(second, CardLocation.SpellZone, 2);
            End();
        }
        else Move958(robber, CardLocation.Removed);

        if (line == Revive958.Redirect)
        {
            Chain(Card(91800273, CardLocation.Grave, 1));
            End();
        }
        var menu = RocketMenu(new[] { rocket }, rocket, panther);
        foreach (var card in Bot.ExtraDeck.Where(c => c.Id == Exceed))
        {
            card.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        if (native)
        {
            var action = _ai.OnSelectIdleCmd(menu);
            Check(action.Action == MainPhaseAction.MainAction.SpSummon
                && menu.SpecialSummonableCards[action.Index].Id == Exceed,
                "S_378862958 #57 take Exceed before hand Rocket or either normal");
            Check(_ai.OnSelectCard(new[] { raviel, link }, 1, 1, HintMsg.Release, true).Single() == raviel,
                "S_378862958 #58 release Raviel and leave Linkuriboh");
            _ai.CleanSelectMaterials();
        }
        Move958(raviel, CardLocation.Grave);
        if (line == Revive958.Hit)
        {
            // q958Bk #64 after a hit, both defenders gone and Knight used for Exceed.
            Move958(link, CardLocation.Grave);
            Enemy.LifePoints = 5850;
        }
        // Independent selection controls change one resource or public condition at a time.
        if (line == Revive958.SpentRocket)
        {
            Chain(rocket, Rocket * 16);
            End(true);
        }
        if (line == Revive958.SpentNormal)
        {
            var normal = Place(Wizard, CardLocation.MonsterZone, 1);
            NormalSummon(normal);
            Move958(normal, CardLocation.Removed);
        }
        if (line == Revive958.SpentPanther || line == Revive958.SpentQueen)
        {
            var spent = Place(line == Revive958.SpentQueen ? Queen : Panther, CardLocation.MonsterZone, 1);
            if (line == Revive958.SpentQueen) spent.LastLocation = CardLocation.Extra;
            SpecialSummon(spent);
            if (line == Revive958.SpentPanther)
            {
                Chain(spent, Panther * 16);
                End();
            }
            Move958(spent, CardLocation.Removed);
        }
        if (line == Revive958.NoJinzo) Bot.Banished.Add(Place(Jinzo, CardLocation.Removed, 1));
        if (line == Revive958.NoDice)
            for (int i = 1; i <= 2; ++i) Bot.Banished.Add(Place(Dice, CardLocation.Removed, i));
        if (line == Revive958.Zero) Set(link, "Attack", 0);
        if (line == Revive958.Upper) Set(link, "Attack", 1500);
        if (line == Revive958.Over) Set(link, "Attack", 1501);
        if (line == Revive958.Disabled) Set(link, "Disabled", 1);
        if (line == Revive958.Defence) link.Position = (int)CardPosition.FaceUpDefence;
        if (line == Revive958.ExtraMonster) Place(0, CardLocation.MonsterZone, 0, 1);
        if (line == Revive958.Backrow) Place(0, CardLocation.SpellZone, 3, 1);
        if (line == Revive958.ExtraBody) Place(RedEyes, CardLocation.MonsterZone, 0);
        if (line == Revive958.NoBattle) menu.CanBattlePhase = false;
        if (line == Revive958.MainTwo)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        var boss = Place(Exceed, CardLocation.MonsterZone, 2);
        boss.LastLocation = CardLocation.Extra;
        SpecialSummon(boss);
        if (line == Revive958.Weakened) Set(boss, "Attack", 3300);
        if (line == Revive958.BossDown) boss.Position = (int)CardPosition.FaceUpDefence;
        if (line == Revive958.BossDisabled) Set(boss, "Disabled", 1);
        if (native) Check(_ai.OnSelectEffectYn(boss, Exceed * 16), "S_378862958 use the Exceed revival");
        Chain(boss, Exceed * 16);
        if (line == Revive958.HigherChain) Chain(Card(12607053, CardLocation.SpellZone, 1));
        _duel.SolvingChainIndex = 1;
        if (line == Revive958.PriorRocket)
        {
            // Resume the old branch independently of the changed Exceed selection.
            Move958(rocket, CardLocation.MonsterZone, 1);
            SpecialSummon(rocket);
            End();
            PriorRocket958(rocket, panther, boss, knight, first, robber);
            return;
        }
        var offers = new List<ClientCard> { left, right, knight };
        var expected = rocket;
        if (native || line == Revive958.Reversed || line == Revive958.Swapped || line == Revive958.Upper || line == Revive958.FreshSearch)
            expected = knight;
        if (line == Revive958.Swapped)
        {
            var impermanence = Bot.Hand[1];
            Bot.Hand.Clear();
            Bot.Hand.Add(panther);
            Bot.Hand.Add(rocket);
            Bot.Hand.Add(impermanence);
            impermanence.Sequence = 2;
            panther.Sequence = 0;
            rocket.Sequence = 1;
            offers = new List<ClientCard> { panther, rocket, knight };
        }
        if (line == Revive958.Reversed) offers.Reverse();
        if (line == Revive958.NoKnight) offers.Remove(knight);
        if (line == Revive958.NoPanther) offers.Remove(panther);
        if (line == Revive958.NoRocket)
        {
            offers.Remove(rocket);
            expected = knight;
        }
        if (line == Revive958.FishFirst || line == Revive958.JinzoFirst)
            offers.Add(expected = Place(line == Revive958.FishFirst ? Fisherman : Jinzo, CardLocation.Hand, 3));
        Check(Pick(HintMsg.SpSummon, offers.ToArray()) == expected && !_ai.HaveSelectedCards(),
            "S_378862958 #64 " + line + " exact offered " + expected.Name);
        if (native) AfterKnight958(rocket, panther, boss, knight, link);
    }

    private void OfferQueens958(MainPhase menu)
    {
        foreach (var queen in Bot.ExtraDeck.Where(c => c.Id == Queen))
        {
            queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(queen);
        }
    }

    private void PriorRocket958(ClientCard rocket, ClientCard panther, ClientCard boss,
        ClientCard knight, ClientCard dark, ClientCard robber)
    {
        var menu = RocketMenu(new ClientCard[0], panther);
        OfferQueens958(menu);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Summon,
            "S_378862958 old #68 normal Panther before Queen");
        Move958(panther, CardLocation.MonsterZone, 3);
        NormalSummon(panther);
        Check(_ai.OnSelectChain(new[] { panther }, new[] { Panther * 16 }, new bool[1], 64) == 0,
            "S_378862958 old #71 use Panther");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, rocket, boss) == rocket, "S_378862958 old #72 save Exceed");
        Move958(rocket, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        var recruits = new[] { Card(Fisherman), Card(Fisherman), Card(Rocket), Card(Rocket),
            Card(Knight), Card(Knight), Card(Jinzo) };
        Check(Pick(HintMsg.SpSummon, recruits) == recruits[6], "S_378862958 old #75 take Jinzo");
        var jinzo = Place(Jinzo, CardLocation.MonsterZone, 1);
        SpecialSummon(jinzo);
        End();
        menu = RocketMenu(new ClientCard[0]);
        OfferQueens958(menu);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.SpSummon
            && _ai.OnSelectCard(new[] { jinzo, boss, panther }, 1, 1, HintMsg.FusionMaterial, true).Single() == jinzo
            && _ai.OnSelectCard(new[] { boss, panther }, 1, 1, HintMsg.FusionMaterial, true).Single() == panther,
            "S_378862958 old #79-81 preserve Exceed when Queen takes Jinzo and Panther");
        _ai.CleanSelectMaterials();
        Move958(jinzo, CardLocation.Grave);
        Move958(panther, CardLocation.Grave);
        var queen = Place(Queen, CardLocation.MonsterZone, 1);
        queen.LastLocation = CardLocation.Extra;
        SpecialSummon(queen);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var picks = _ai.OnSelectCard(new[] { panther, jinzo, rocket, knight, dark, robber },
            1, 2, HintMsg.AddToHand, false);
        Check(picks.Count == 2 && picks.Contains(robber) && picks.Contains(rocket),
            "S_378862958 old #87 recover Graverobber and the still usable Rocket");
        Move958(robber, CardLocation.Hand);
        Move958(rocket, CardLocation.Hand);
        End();
        menu = RocketMenu(new[] { rocket });
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.Activate,
            "S_378862958 old #89 still summon the recovered Rocket");
        Chain(rocket, Rocket * 16);
        PayDice958("S_378862958 old #90");
    }

    private void PayDice958(string label)
    {
        var costs = new[] { Card(Robber), Card(Box), Card(Box), Card(Magic), Card(Magic), Card(Magic),
            Card(Dice), Card(Dice), Card(Dark), Card(Sleepy), Card(Sleepy), Card(Sleepy) };
        Check(Pick(HintMsg.ToGrave, costs) == costs[6], label + " send Dice");
    }

    private void AfterKnight958(ClientCard rocket, ClientCard panther, ClientCard boss, ClientCard knight, ClientCard link)
    {
        // q958kb #52-71, also test the #958 hand with a single Impermanence left.
        Move958(knight, CardLocation.MonsterZone, 1);
        SpecialSummon(knight);
        End();
        var menu = RocketMenu(new[] { rocket }, rocket, panther);
        OfferQueens958(menu);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Activate && menu.ActivableCards[action.Index] == rocket,
            "q958kb #56 activate the saved Rocket before Queen or the normal");
        Chain(rocket, Rocket * 16);
        PayDice958("q958kb #57");
        Place(Dice, CardLocation.Grave, 3);
        _duel.SolvingChainIndex = 1;
        Move958(rocket, CardLocation.MonsterZone, 3);
        SpecialSummon(rocket);
        Check(_ai.OnSelectYesNo(Rocket * 16 + 3) && Pick(HintMsg.Faceup, link) == link,
            "q958kb #62 reduce Linkuriboh");
        Set(link, "Attack", 0);
        End();
        menu = RocketMenu(new ClientCard[0], panther);
        OfferQueens958(menu);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index] == panther,
            "q958kb #64 normal Panther before Queen");
        Move958(panther, CardLocation.MonsterZone, 0);
        NormalSummon(panther);
        Check(_ai.OnSelectChain(new[] { panther }, new[] { Panther * 16 }, new bool[1], 64) == 0,
            "q958kb #67 use Panther");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, knight, boss, rocket) == knight, "q958kb #68 release the spent Knight");
        Move958(knight, CardLocation.Grave);
        _duel.SolvingChainIndex = 1;
        var recruits = new[] { Card(Fisherman), Card(Fisherman), Card(Rocket), Card(Rocket),
            Card(Knight), Card(Knight), Card(Jinzo) };
        Check(Pick(HintMsg.SpSummon, recruits) == recruits[6], "q958kb #71 take Jinzo");
        var jinzo = Place(Jinzo, CardLocation.MonsterZone, 1);
        SpecialSummon(jinzo);
        End();
        menu = RocketMenu(new ClientCard[0]);
        OfferQueens958(menu);
        action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && menu.SpellSetableCards[action.Index].IsCode(10045474),
            "S_378862958 after Knight set Impermanence without trading Panther and Jinzo");
        Move958(menu.SpellSetableCards[action.Index], CardLocation.SpellZone, 1);
        menu = RocketMenu(new ClientCard[0]);
        OfferQueens958(menu);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards(),
            "S_378862958 keep four attackers through the renewed Queen offers");
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var battle = _duel.BattlePhase = new BattlePhase();
        foreach (var attacker in new[] { panther, jinzo, boss, rocket })
        {
            attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        var attack = _ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == boss
            && _ai.OnSelectCard(new[] { link }, 1, 1, HintMsg.AttackTarget, true).Single() == link, "S_378862958 attack Linkuriboh first with Exceed");
    }

    private enum Finish958
    {
        Native, Exact, Low, AlreadyEnough, Over, Reordered, Still300, Other, Covered, ExtraDefender,
        Backrow, MainTwo, NoBattle, Roar, Waboku, Spent, Disabled, Defending, Boosted, Equipped,
        NoJinzo, ExtraBody, NoNormal, NoRocketUse, NoPantherUse
    }

    private void Contact958(Finish958 line)
    {
        // Enter the material decision independently of the revival choice. P + J in slots 0 and 1
        // normally leave 3400 + 1500 + 2600. P + R instead leave 3400 + 2400 + 2600.
        bool keep = line == Finish958.Native || line == Finish958.Exact || line == Finish958.Low;
        Enemy.LifePoints = line == Finish958.Exact ? 9300 : line == Finish958.Over ? 9301
            : line == Finish958.AlreadyEnough ? 7500 : line == Finish958.Low ? 7501 : 8000;
        var link = Place(line == Finish958.Covered ? 0 : line == Finish958.Other ? Wizard : 41999284,
            CardLocation.MonsterZone, line == Finish958.Covered || line == Finish958.Other ? 3 : 6, 1);
        if (line != Finish958.Still300) Set(link, "Attack", 0);
        if (line == Finish958.ExtraDefender) Place(0, CardLocation.MonsterZone, 0, 1);
        if (line == Finish958.Backrow) Place(0, CardLocation.SpellZone, 0, 1);
        if (line == Finish958.Roar || line == Finish958.Waboku)
        {
            Chain(Card(line == Finish958.Roar ? 36361633 : 12607053, CardLocation.SpellZone, 1));
            End();
        }
        var boss = Place(Exceed, CardLocation.MonsterZone, 2);
        boss.LastLocation = CardLocation.Extra;
        SpecialSummon(boss);
        var rocket = Place(Rocket, CardLocation.Hand);
        if (line != Finish958.NoRocketUse)
        {
            Chain(rocket, Rocket * 16);
            Place(Dice, CardLocation.Grave);
            End();
        }
        Move958(rocket, CardLocation.MonsterZone, line == Finish958.Reordered ? 1 : 3);
        SpecialSummon(rocket);
        var panther = Place(Panther, CardLocation.MonsterZone, 0);
        if (line != Finish958.NoNormal) NormalSummon(panther);
        else SpecialSummon(panther);
        if (line != Finish958.NoPantherUse)
        {
            Chain(panther, Panther * 16);
            End();
        }
        var recruit = Place(line == Finish958.NoJinzo ? Fisherman : Jinzo,
            CardLocation.MonsterZone, line == Finish958.Reordered ? 3 : 1);
        SpecialSummon(recruit);
        if (line == Finish958.ExtraBody) Place(Wizard, CardLocation.MonsterZone, 4);
        if (line == Finish958.Spent) rocket.Attacked = true;
        if (line == Finish958.Disabled) Set(boss, "Disabled", 1);
        if (line == Finish958.Defending) recruit.Position = (int)CardPosition.FaceUpDefence;
        if (line == Finish958.Boosted) Set(panther, "Attack", 2100);
        if (line == Finish958.Equipped)
        {
            Bot.SpellZone[1] = Card(61127349, CardLocation.SpellZone);
            Bot.SpellZone[1].SetEquipTarget(rocket);
        }
        if (line == Finish958.MainTwo)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        var menu = RocketMenu(new ClientCard[0]);
        menu.CanBattlePhase = line != Finish958.NoBattle && line != Finish958.MainTwo;
        OfferQueens958(menu);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(keep ? action.Action == MainPhaseAction.MainAction.ToBattlePhase && !_ai.HaveSelectedCards()
            : action.Action == MainPhaseAction.MainAction.SpSummon && menu.SpecialSummonableCards[action.Index].IsCode(Queen),
            "S_378862958 contact guard " + line);
        if (line == Finish958.AlreadyEnough || line == Finish958.Over || line == Finish958.Reordered)
        {
            var second = line == Finish958.Reordered ? rocket : recruit;
            var fourth = line == Finish958.Reordered ? recruit : rocket;
            Check(_ai.OnSelectCard(new[] { panther, second, boss, fourth }, 1, 1, HintMsg.FusionMaterial, true).Single() == panther
                && _ai.OnSelectCard(new[] { second, boss, fourth }, 1, 1, HintMsg.FusionMaterial, true).Single() == second,
                "S_378862958 retain actual Queen materials " + line);
            _ai.CleanSelectMaterials();
        }
    }

    private void SheepQueen978()
    {
        // S_378862978 #20-50. Unknown covered spell, three Sheep, spent Dark search.
        Place(0, CardLocation.SpellZone, 4, 1);
        Place(14558127, CardLocation.Grave);
        var sleepy = Place(Sleepy, CardLocation.Grave, 1);
        var dark = Place(Dark, CardLocation.SpellZone, 2);
        var box = Place(Box, CardLocation.Hand);
        var panther = Place(Panther, CardLocation.Hand, 1);
        var wizard = Place(Wizard, CardLocation.Hand, 2);
        var a = Token(1, Sheep + 1);
        var b = Token(2, Sheep);
        var c = Token(3, Sheep + 2);
        RocketMenu(new ClientCard[0]);
        Chain(dark, Dark * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Knight), Card(Rocket), Card(Panther)).Id == Knight,
            "S_378862978 #20 add Knight after three Sheep");
        End();
        Move958(dark, CardLocation.Grave);
        var knight = Place(Knight, CardLocation.Hand, 3);
        Chain(knight, Knight * 16);
        Check(Pick(HintMsg.Confirm, box, panther) == panther, "S_378862978 #23 reveal Panther");
        Move958(knight, CardLocation.MonsterZone);
        SpecialSummon(knight);
        End();
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var adds = new[] { Card(Robber), Card(Robber), Card(Box), Card(Magic), Card(Magic), Card(Magic),
            Card(Dice), Card(Dice), Card(Dark), Card(Dark), Card(Sleepy), Card(Sleepy) };
        Check(Pick(HintMsg.AddToHand, adds) == adds[0]
            && _ai.OnSelectCard(adds.Skip(2).ToArray(), 0, 1, HintMsg.AddToHand, true).Single() == adds[2],
            "S_378862978 #29-30 take Graverobber and Box");
        Place(Robber, CardLocation.Hand, 3);
        Place(Box, CardLocation.Hand, 4);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == panther,
            "S_378862978 #31 discard Panther for Queen recovery");
        Move958(panther, CardLocation.Grave);
        End();
        var menu = RocketMenu(new ClientCard[0], wizard);
        OfferQueens958(menu);
        Check(_ai.OnSelectIdleCmd(menu).Action == MainPhaseAction.MainAction.SpSummon
            && _ai.OnSelectCard(new[] { knight, a, b, c }, 1, 1, HintMsg.FusionMaterial, true).Single() == a
            && _ai.OnSelectCard(new[] { knight, b, c }, 1, 1, HintMsg.FusionMaterial, true).Single() == b,
            "S_378862978 #33-35 contact with the first two Sheep");
        _ai.CleanSelectMaterials();
        Bot.MonsterZone[1] = Bot.MonsterZone[2] = null;
        var queen = Place(Queen, CardLocation.MonsterZone, 2);
        queen.LastLocation = CardLocation.Extra;
        SpecialSummon(queen);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var recovered = _ai.OnSelectCard(new[] { panther, dark, sleepy }, 1, 2, HintMsg.AddToHand, false);
        Check(recovered.Count == 2 && recovered.Contains(panther) && recovered.Contains(sleepy),
            "S_378862978 #41 recover Sleepy and Panther while reserving Dark");
        Move958(panther, CardLocation.Hand);
        Move958(sleepy, CardLocation.Hand);
        End();
        menu = RocketMenu(new[] { sleepy }, wizard, panther);
        var action = _ai.OnSelectIdleCmd(menu);
        Check(action.Action == MainPhaseAction.MainAction.Summon && menu.SummonableCards[action.Index] == panther,
            "S_378862978 #43 normal Panther with the spare Sheep");
        Move958(panther, CardLocation.MonsterZone, 1);
        NormalSummon(panther);
        Check(_ai.OnSelectChain(new[] { sleepy, panther }, new[] { Sleepy * 16, Panther * 16 }, new bool[2], 64) == 1,
            "S_378862978 #46 Panther before Sleepy");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, wizard, knight, queen, c) == c,
            "S_378862978 #47 release the final Sheep and preserve Knight and Queen");
        Bot.MonsterZone[3] = null;
        _duel.SolvingChainIndex = 1;
        var recruits = new[] { Card(Fisherman), Card(Fisherman), Card(Rocket), Card(Rocket),
            Card(Rocket), Card(Knight), Card(Knight), Card(Jinzo) };
        Check(Pick(HintMsg.SpSummon, recruits) == recruits[7], "S_378862978 #50 retain Jinzo after spent Knight");
    }

    private void ExceedAfterEscape(int partner, bool pressure = false, int otherGrave = 0)
    {
        var knight = Place(Knight, CardLocation.MonsterZone);
        var dragon = Place(RedEyes, CardLocation.Hand);
        var spare = Place(partner, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand);
        var alternative = otherGrave == 0 ? null : Place(otherGrave, CardLocation.Grave);
        if (pressure)
        {
            if (partner == Fisherman) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
            else Place(0, CardLocation.SpellZone, 1, 1);
        }
        Chain(knight, Knight * 16 + 1);
        OpposingTarget(10045474, knight); // Infinite Impermanence
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new[] { false }, 0) == 0,
            "chain Last to Impermanence on Knight's search");
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = magic;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 3;
        var target = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.Id == Queen), target) == target
            && Pick(HintMsg.FusionMaterial, spare, dragon, knight) == dragon
            && Pick(HintMsg.FusionMaterial, spare, knight) == knight,
            "use the threatened Knight with Red-Eyes and keep the spare in hand");
        Bot.MonsterZone[0] = null;
        Bot.Hand.Remove(dragon);
        knight.Location = dragon.Location = CardLocation.Grave;
        Bot.Graveyard.Add(knight);
        Bot.Graveyard.Add(dragon);
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        _duel.SolvingChainIndex = 1;
        var picks = _ai.OnSelectCard(new[] { Card(Box), Card(Robber), Card(Dark) }, 1, 2, HintMsg.AddToHand, false);
        Check(picks.Count == 2 && picks.Any(c => c.Id == Dark) && picks.Any(c => c.Id == Robber),
            "resolve Knight after it escapes Impermanence");
        Place(Dark, CardLocation.Hand);
        var robber = Place(Robber, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == robber, "discard Robber to reset Last");
        Bot.Hand.Remove(robber);
        robber.Location = CardLocation.Grave;
        Bot.Graveyard.Add(robber);
        End();
        Bot.SpellZone[0] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        var imperm = Place(10045474, CardLocation.Grave, 0, 1);
        Chain(exceed, Exceed * 16);
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        _duel.SolvingChainIndex = 2;
        Check(Pick(HintMsg.Set, imperm, magic) == magic, "set our used Last before resolving Exceed");
        Bot.Graveyard.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        magic.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = magic;
        _duel.SolvingChainIndex = 1;
        var offered = new[] { spare, dragon, knight, alternative }.Where(c => c != null).ToArray();
        var summoned = Pick(HintMsg.SpSummon, offered);
        Check(summoned == (pressure ? spare : alternative ?? knight),
            pressure ? "keep the hand summon when it answers the opposing field"
                : alternative != null ? "keep the stronger GY priority for " + alternative.Name
                : "revive spent Knight for Queen and save the hand " + spare.Name);
        End();
    }

    private ClientCard ConfirmSet(int id)
    {
        var card = Place(0, CardLocation.SpellZone, 0, 1);
        // GameBehavior.OnConfirmCards supplies a positive ID for a publicly shown card.
        // Confirmation does not turn the card face-up. An unknown stays at zero.
        if (id > 0) card.SetId(id);
        return card;
    }

    private void ConfirmedOrderScope()
    {
        var order = ConfirmSet(ImperialOrder);
        var dark = Place(Dark, CardLocation.Hand);
        var deployment = Place(Deployment, CardLocation.Hand);
        var last = Place(Magic, CardLocation.Hand);
        var route = new[] { dark, deployment, last };
        var setLast = Place(Magic, CardLocation.SpellZone);
        setLast.Position = (int)CardPosition.FaceDownDefence;
        var duster = Place(Duster, CardLocation.Hand);
        Check(order.IsFacedown() && !_ai.Executor.OnPreActivate(duster) && !_ai.Executor.OnPreActivate(setLast),
            "preserve default activation checks for unrelated spells and set copies");
        _duel.Player = 1;
        Check(route.All(c => !_ai.Executor.OnPreActivate(c)), "no hand exception on the opposing turn");
        _duel.Player = 0;
        _duel.Phase = DuelPhase.Standby;
        Check(route.All(c => !_ai.Executor.OnPreActivate(c)), "no hand exception outside our Main Phase");
        _duel.Phase = DuelPhase.Main2;
        _ai.OnNewPhase();
        Check(route.All(c => _ai.Executor.OnPreActivate(c)),
            "a confirmed face-down Order leaves all three hand spells available");
        Check(_ai.OnSelectEffectYn(dark, Dark * 16),
            "Dark searches in Main Phase 2 past the inactive Order");
        order.Position = (int)CardPosition.FaceUpAttack;
        Check(route.All(c => !_ai.Executor.OnPreActivate(c)), "an active Order still stops all three hand spells");
        Set(order, "Disabled", 1);
        Check(route.All(c => _ai.Executor.OnPreActivate(c)),
            "a disabled face-up Order leaves all three hand spells available");
    }

    private void ConfirmedOrderCrossout(int id)
    {
        ConfirmSet(ImperialOrder);
        var hand = Place(id, CardLocation.Hand);
        Chain(Card(65681983, CardLocation.SpellZone, 1));
        _duel.SolvingChainIndex = 1;
        var revealed = Card(id, CardLocation.Removed, 1);
        Enemy.Banished.Add(revealed);
        _ai.OnMove(revealed, 1, (int)CardLocation.Deck, 1, (int)CardLocation.Removed);
        End();
        Check(!_ai.Executor.OnPreActivate(hand), "preserve Crossout's observed negation of " + hand.Name);
    }

    private void ExceedIntoAlditia()
    {
        const int Alditia = 92990170, Vijam = 15610297;
        var enemy = Place(Alditia, CardLocation.MonsterZone, 0, 1);
        var seeds = new[] { Place(Vijam, CardLocation.Grave, 0, 1), Place(Vijam, CardLocation.Grave, 1, 1) };
        Set(enemy, "Attack", 1600); // 800 for each public Vijam in the GY.
        var knight = Place(Knight, CardLocation.MonsterZone);
        var dragon = Place(RedEyes, CardLocation.Hand);
        var fisherman = Place(Fisherman, CardLocation.Hand);
        Chain(knight, Knight * 16 + 1);
        Chain(Card(Ogre, CardLocation.Grave, 1));
        Chain(Place(Magic, CardLocation.SpellZone), Magic * 16);
        Bot.Hand.Remove(dragon);
        dragon.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dragon);
        Bot.MonsterZone[0] = null;
        knight.Location = CardLocation.Grave;
        Bot.Graveyard.Add(knight);
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        var dark = Place(Dark, CardLocation.Hand);
        Place(Robber, CardLocation.Grave);
        End();
        var magic = Bot.SpellZone[0];
        Bot.SpellZone[0] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        Chain(exceed, Exceed * 16);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == -1,
            "wait for Exceed's summon before risking the field against Alditia");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, knight, dragon, fisherman) == fisherman,
            "summon Fisherman to answer Alditia");
        Bot.Hand.Remove(fisherman);
        fisherman.Location = CardLocation.MonsterZone;
        fisherman.Sequence = 1;
        Bot.MonsterZone[1] = fisherman;
        End();
        Chain(fisherman, Fisherman * 16 + 1);
        _duel.CurrentChainInfo.Last().Targets.Add(enemy);
        _duel.ChainTargets.Add(enemy);
        Chain(enemy, Alditia * 16 + 1);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == -1,
            "allow Fisherman's target to resolve its response before using Dark");
        enemy.Location = CardLocation.Extra;
        Enemy.ExtraDeck.Add(enemy);
        for (int i = 0; i < seeds.Length; i++)
        {
            Enemy.Graveyard.Remove(seeds[i]);
            seeds[i].Location = CardLocation.MonsterZone;
            Enemy.MonsterZone[i] = seeds[i];
        }
        End();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "Dark can still search after both Vijam return");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "protect Exceed and Fisherman from a low-value flip");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Knight), Card(Panther), Card(Rocket)).Id == Rocket,
            "acquire Rocket after Knight's search and the escape from Ogre");
        End();
    }

    private void DarkBesideExceed(int enemyAttack, bool toss, bool disabled = false, bool opposingTurn = false)
    {
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        if (disabled) Set(exceed, "Disabled", 1);
        var enemy = Place(enemyAttack < 0 ? 0 : BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (enemyAttack >= 0) Set(enemy, "Attack", enemyAttack);
        _duel.Player = opposingTurn ? 1 : 0;
        _duel.Phase = opposingTurn ? DuelPhase.BattleStep : DuelPhase.Main2;
        _ai.OnNewPhase();
        var dark = Place(Dark, opposingTurn ? CardLocation.SpellZone : CardLocation.Hand);
        if (opposingTurn) dark.Position = (int)CardPosition.FaceDownDefence;
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "keep a live Dark action with Exceed present");
        Bot.Hand.Remove(dark);
        dark.Position = (int)CardPosition.FaceUpAttack;
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Search, Toss }) == (toss ? 1 : 0),
            opposingTurn ? "keep the defensive flip in the enemy Battle Phase"
                : disabled ? "a disabled Exceed does not suppress the flip"
                : enemyAttack < 0 ? "an unknown defender is outside the visible ATK comparison"
                : toss ? "keep the flip against equal or greater visible ATK"
                : "use the search with Exceed ahead in Main Phase 2");
        End();
    }

    private void WaitForJoey(int source)
    {
        var exceed = Place(Exceed, CardLocation.MonsterZone);
        var handler = source == Exceed ? exceed : Place(Fisherman, CardLocation.MonsterZone, 1);
        if (source == Exceed) Place(Fisherman, CardLocation.Hand);
        var dark = Place(Dark, CardLocation.Hand);
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        Chain(handler, source == Exceed ? Exceed * 16 : Fisherman * 16 + 1);
        Check(_ai.OnSelectChain(new[] { dark }, new[] { Dark * 16 }, new[] { false }, 0) == -1,
            "finish " + handler.Name + " before considering a toss against the stronger board");
        End();
    }

    private MainPhase OpeningMenu(params ClientCard[] activations)
    {
        var main = _duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (var card in activations)
        {
            main.ActivableIndexes.Add(main.ActivableCards.Count);
            main.ActivableCards.Add(card);
            main.ActivableDescs.Add(card.Id * 16 + (card.Location == CardLocation.Grave ? 1 : 0));
        }
        foreach (var card in Bot.Hand.Where(c => c.IsSpell() || c.IsTrap()))
        {
            card.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
            main.SpellSetableCards.Add(card);
        }
        return main;
    }

    private ClientCard[] MakeFourSheep(ClientCard sleepy, int start)
    {
        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = sleepy;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 1, 4, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 4, "choose four Sheep from the offered counts");
        var tokens = Enumerable.Range(0, 4).Select(i => Token(start + i, Sheep + i)).ToArray();
        End();
        Bot.SpellZone[0] = null;
        sleepy.Location = CardLocation.Grave;
        Bot.Graveyard.Add(sleepy);
        return tokens;
    }

    private void PantherAndSleepy(bool overflow, bool droll = false)
    {
        _duel.Turn = 1;
        var sleepy = Place(Sleepy, CardLocation.Hand);
        var panther = Place(Panther, CardLocation.Hand);
        Place(Duster, CardLocation.Hand);
        var filler = Place(overflow ? 24224830 : 14558127, CardLocation.Hand);
        Place(10045474, CardLocation.Hand);
        var main = OpeningMenu(sleepy);
        main.SummonableCards.Add(panther);
        if (!overflow) main.SummonableCards.Add(filler);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 0,
            "PASO 2669 normal summons Panther before activating Sleepy");
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = panther;
        main = overflow ? OpeningMenu(sleepy) : OpeningMenu(panther, sleepy);
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == sleepy,
            "fill the four remaining zones before releasing any hand monster");
        var tokens = MakeFourSheep(sleepy, 1);
        Check(_ai.OnSelectEffectYn(panther, Panther * 16), "start Panther on the full board");
        Chain(panther, Panther * 16);
        var costs = overflow ? tokens : new[] { filler }.Concat(tokens).ToArray();
        Check(Pick(HintMsg.Release, costs) == tokens[0], "release a Sheep to free Knight's zone");
        Bot.MonsterZone[1] = null;
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1,
            "choose Panther's summon after paying the tribute");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Fisherman), Card(Knight)).Id == Knight, "use the freed slot for Knight");
        var knight = Place(Knight, CardLocation.MonsterZone, 1);
        End();
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var picks = _ai.OnSelectCard(new[] { Card(Magic), Card(Sleepy), Card(Dark), Card(Robber), Card(Box) },
            1, 2, HintMsg.AddToHand, false);
        Check(picks.Count == 2 && picks.Any(c => c.Id == Dark) && picks.Any(c => c.Id == Robber),
            "Knight fetches Dark and Graverobber on the four-Sheep opening");
        var dark = Place(Dark, CardLocation.Hand);
        var robber = Place(Robber, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == robber, "discard the reusable trap");
        Bot.Hand.Remove(robber);
        robber.Location = CardLocation.Grave;
        Bot.Graveyard.Add(robber);
        End();
        var offers = new[] { robber, dark };
        var descriptions = new[] { Robber * 16 + 1, Dark * 16 };
        Check(_ai.OnSelectChain(offers, descriptions, new[] { false, false }, 0) == -1,
            "wait through Knight's add window before committing Dark or Graverobber");
        if (droll)
        {
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            Check(_ai.OnSelectChain(offers, descriptions, new[] { false, false }, 0) == 1,
                "chain Dark above Droll on the full Panther board");
        }
        else
        {
            main = OpeningMenu(robber, dark);
            main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
                "search with Dark before resetting Sleepy or summoning Queen");
        }
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "preserve all three remaining Sheep");
        _duel.SolvingChainIndex = droll ? 2 : 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Panther), Card(Magic)).Id == Magic,
            "take Last on a full Panther board");
        var magic = Place(Magic, CardLocation.Hand);
        End();
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        main = OpeningMenu(robber, magic);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
            "banish Graverobber before contact summoning Queen");
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        _duel.SolvingChainIndex = 1;
        var reset = Pick(HintMsg.Set, sleepy, dark);
        Check(reset == (overflow ? sleepy : dark), overflow ? "reset Sleepy to leave Dark for its delayed return"
            : "reset Dark immediately when all five cards can fit");
        Bot.Graveyard.Remove(reset);
        reset.Location = CardLocation.SpellZone;
        reset.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = reset;
        End();
        main = OpeningMenu(magic);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
            "keep Last for the opponent and contact summon Queen");
        Check(Pick(HintMsg.FusionMaterial, panther, knight, tokens[1], tokens[2], tokens[3]) == tokens[1]
            && Pick(HintMsg.FusionMaterial, knight, tokens[2], tokens[3], panther) == tokens[2],
            "use two Sheep for Queen and leave one to protect the field");
        _ai.CleanSelectMaterials();
        _ai.OnSpSummoning();
        Bot.MonsterZone[2] = Bot.MonsterZone[3] = null;
        var queen = Place(Queen, CardLocation.MonsterZone, 2);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var recovered = _ai.OnSelectCard(new[] { overflow ? dark : sleepy, robber }, 1, 2, HintMsg.AddToHand, false);
        Check(recovered.Contains(robber) && recovered.Count == (overflow ? 1 : 2) && !recovered.Contains(dark),
            overflow ? "Queen gets only Graverobber while Dark is reserved" : "Queen gets Sleepy and banished Graverobber");
        foreach (var card in recovered)
        {
            Bot.Graveyard.Remove(card);
            Bot.Banished.Remove(card);
            card.Location = CardLocation.Hand;
            Bot.Hand.Add(card);
        }
        End();
        for (int slot = 1; slot < 5; slot++)
        {
            main = Bot.Hand.Contains(magic) ? OpeningMenu(magic) : OpeningMenu();
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.SetSpell, "use backrow slot " + (slot + 1));
            var selected = main.SpellSetableCards[action.Index];
            Bot.Hand.Remove(selected);
            selected.Location = CardLocation.SpellZone;
            selected.Position = (int)CardPosition.FaceDownDefence;
            selected.Sequence = slot;
            Bot.SpellZone[slot] = selected;
        }
        int[] expected = { Magic, Robber, Sleepy, 10045474, overflow ? 24224830 : Dark };
        Check(expected.All(id => Bot.HasInSpellZone(id)), "keep all five intended interactions for the next turn");
    }

    private void SoloSleepy(bool withLast)
    {
        _duel.Turn = 1;
        var sleepy = Place(Sleepy, CardLocation.Hand);
        var other = Place(withLast ? Magic : 14558127, CardLocation.Hand);
        Place(Duster, CardLocation.Hand);
        Place(24224830, CardLocation.Hand);
        Place(10045474, CardLocation.Hand);
        var main = OpeningMenu(sleepy);
        if (!withLast) main.SummonableCards.Add(other);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
            "open with Sleepy on an empty field");
        var tokens = MakeFourSheep(sleepy, 0);
        main = withLast ? OpeningMenu(other) : OpeningMenu();
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
            withLast ? "save the only Last when Queen can use two Sheep directly"
                : "PASO 2646 contact summons Queen with no second starter");
        Check(Pick(HintMsg.FusionMaterial, tokens) == tokens[0]
            && Pick(HintMsg.FusionMaterial, tokens.Skip(1).ToArray()) == tokens[1],
            "contact Queen with two Sheep and leave two for protection");
        _ai.CleanSelectMaterials();
        _ai.OnSpSummoning();
        Bot.MonsterZone[0] = Bot.MonsterZone[1] = null;
        var queen = Place(Queen, CardLocation.MonsterZone);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, sleepy) == sleepy, "Queen returns the spent Sleepy");
        Bot.Graveyard.Remove(sleepy);
        sleepy.Location = CardLocation.Hand;
        Bot.Hand.Add(sleepy);
        End();
        main = withLast ? OpeningMenu(sleepy, other) : OpeningMenu(sleepy);
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell
            && main.SpellSetableCards[action.Index] == (withLast ? other : sleepy),
            "set the follow-up instead of filling the last zones with more Sheep");
    }

    private void ThreeSheepControl(int partner, bool noQueen = false, bool opposingSet = false)
    {
        var sleepy = Place(Sleepy, CardLocation.Hand);
        Place(partner, CardLocation.Hand);
        if (opposingSet) Place(0, CardLocation.SpellZone, 0, 1);
        if (noQueen)
        {
            foreach (var target in Bot.ExtraDeck.Where(c => c.Id == Queen).ToList())
                Bot.ExtraDeck.Remove(target);
        }
        Check(_ai.OnSelectEffectYn(sleepy, Sleepy * 16), "keep the ordinary Sleepy activation");
        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = sleepy;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 1, 4, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 3,
            noQueen ? "keep three Sheep without a contact Queen"
                : opposingSet ? "an unknown opposing set card is outside the empty-board line"
                : "leave room for the " + NamedCard.Get(partner).Name + " continuation");
        End();
    }

    private enum RollOutcome { Low, Ash, High }

    private void QueenRecoveryControl(bool spare)
    {
        Place(Queen, CardLocation.MonsterZone);
        Token(1, Sheep);
        Token(2, Sheep + 1);
        var sleepy = Place(Sleepy, CardLocation.Grave);
        var magic = Place(Magic, CardLocation.Grave);
        if (spare)
        {
            Place(Magic, CardLocation.Hand);
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            End();
        }
        Chain(Bot.MonsterZone[0], Queen * 16);
        _duel.SolvingChainIndex = 1;
        var recovered = _ai.OnSelectCard(new[] { sleepy, magic }, 1, 2, HintMsg.AddToHand, false);
        Check(recovered.Contains(magic) && recovered.Contains(sleepy),
            spare ? "recover both spells under resolved Droll" : "recover both spells when Last has no spare");
        End();
    }

    private void DuplicateLast(RollOutcome outcome)
    {
        _duel.Turn = 1;
        var sleepy = Place(Sleepy, CardLocation.Hand);
        var first = Place(Magic, CardLocation.Hand);
        var second = Place(Magic, CardLocation.Hand);
        var ash = Place(14558127, CardLocation.Hand);
        Place(Duster, CardLocation.Hand);
        var main = OpeningMenu(sleepy);
        main.SummonableCards.Add(ash);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 0,
            "open with Sleepy before either Last has material");
        var tokens = MakeFourSheep(sleepy, 0);
        main = OpeningMenu(first, second);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate,
            "PASO 2670 spends one of two Last copies for Queen before the free contact option");
        var magic = main.ActivableCards[action.Index];
        var spare = magic == first ? second : first;
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = magic;
        Chain(magic, Magic * 16);
        Check(_ai.OnSelectChain(new[] { spare }, new[] { Magic * 16 }, new[] { false }, 0) == -1,
            "do not chain the spare Last to the first copy");
        _duel.SolvingChainIndex = 1;
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        Check(Pick(HintMsg.SpSummon, queen) == queen && Pick(HintMsg.FusionMaterial, tokens) == tokens[0]
            && Pick(HintMsg.FusionMaterial, tokens.Skip(1).ToArray()) == tokens[1], "fuse two of the four Sheep");
        Bot.MonsterZone[0] = Bot.MonsterZone[1] = null;
        queen = Place(Queen, CardLocation.MonsterZone);
        End();
        Bot.SpellZone[0] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var recovery = _ai.OnSelectCard(new[] { magic, sleepy }, 1, 2, HintMsg.AddToHand, false);
        Check(recovery.Count == 1 && recovery[0] == sleepy, "return only Sleepy and leave the spent Last for its roll");
        Bot.Graveyard.Remove(sleepy);
        sleepy.Location = CardLocation.Hand;
        Bot.Hand.Add(sleepy);
        End();
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "use the independent GY ignition with a live Panther");
        BanishMagic(magic);
        if (outcome != RollOutcome.High)
        {
            if (outcome == RollOutcome.Ash)
            {
                Chain(Card(14558127, CardLocation.Grave, 1));
                _duel.NegatedChainIndexList.Add(1);
            }
            End(); // Neither a low total nor a negated roll offers a card from the Deck.
            Check(Bot.Banished.Contains(magic) && !_ai.HaveSelectedCards() && !Bot.HasInHand(Panther),
                "keep the banishment cost without a phantom Panther after " + outcome);
            main = OpeningMenu(sleepy);
            main.SummonableCards.Add(ash);
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == spare,
                "set the spare Last while keeping Queen, two Sheep and the recovered Sleepy");
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Knight), Card(Rocket), Card(RedEyes), Card(Panther)).Id == Panther,
            "a successful roll finds Panther while Sheep can pay its tribute");
        var panther = Place(Panther, CardLocation.Hand);
        End();
        main = OpeningMenu(sleepy);
        main.SummonableCards.Add(ash);
        main.SummonableCards.Add(panther);
        panther.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 1, "normal summon the searched Panther");
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        panther.Sequence = 1;
        Bot.MonsterZone[1] = panther;
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, queen, ash, tokens[2], tokens[3]) == tokens[2],
            "release one Sheep while keeping Queen, Ash and the last replacement");
        Bot.MonsterZone[2] = null;
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Fisherman), Card(Knight)).Id == Knight, "recruit Knight on the high roll");
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        End();
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Sleepy), Card(Dark), Card(Robber), Card(Box) }, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Any(c => c.Id == Robber) && pair.Any(c => c.Id == Dark),
            "Knight supplies Dark and Graverobber after the high roll");
        var dark = Place(Dark, CardLocation.Hand);
        var robber = Place(Robber, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == robber, "discard Graverobber without spending the spare Last");
        Bot.Hand.Remove(robber);
        robber.Location = CardLocation.Grave;
        Bot.Graveyard.Add(robber);
        End();
        Check(_ai.OnSelectEffectYn(dark, Dark * 16), "use Dark while the high-roll board is in place");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "preserve the Queen field after the roll");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Fisherman), Card(Knight)).Id == Fisherman,
            "find Fisherman for the opposing turn");
        Place(Fisherman, CardLocation.Hand);
        End();
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        Check(_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "allow the high-roll Graverobber reset of Dark");
        Chain(robber, Robber * 16 + 1);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Set, dark) == dark, "set Dark for the opponent alongside the saved Last and Sleepy");
        End();
    }

    private enum RocketLine { SpareLast, SpareLastAsh, Solo, SoloAsh, Late, ImpermFirst, NoCalled, CalledNotOffered, Sauravis }

    private void RocketOpening(RollOutcome outcome, RocketLine line = RocketLine.SpareLast)
    {
        bool late = line == RocketLine.Late || line == RocketLine.Sauravis;
        bool calledLast = line == RocketLine.ImpermFirst || line == RocketLine.CalledNotOffered;
        ClientCard sauravis = null;
        bool solo = line != RocketLine.SpareLast && line != RocketLine.SpareLastAsh;
        bool withAsh = line == RocketLine.SoloAsh || line == RocketLine.SpareLastAsh || line == RocketLine.NoCalled;
        _duel.Turn = late ? 3 : 1;
        if (late)
        {
            // Two earlier paid copies, one previous Rocket and an opposing board.
            Place(Rocket, CardLocation.Grave);
            for (int i = 0; i < 2; i++)
            {
                var previous = Place(Magic, CardLocation.Grave);
                Bot.Graveyard.Remove(previous);
                previous.Location = CardLocation.Removed;
                Bot.Banished.Add(previous);
            }
            if (line == RocketLine.Sauravis)
                sauravis = Place(4810828, CardLocation.MonsterZone, 0, 1);
            else Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
            Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        }
        var rocket = Place(Rocket, CardLocation.Hand);
        var saved = solo ? null : Place(Magic, CardLocation.Hand);
        Place(Duster, late ? CardLocation.Grave : CardLocation.Hand);
        var filler = late ? null : Place(withAsh ? 14558127 : solo ? 10045474 : 24224830, CardLocation.Hand);
        // After the hand shuffle, both Imperms can occur before Called.
        if (calledLast || line == RocketLine.NoCalled) Place(10045474, CardLocation.Hand);
        else if (solo && !late) Place(24224830, CardLocation.Hand);
        Place(calledLast ? 24224830 : 10045474, CardLocation.Hand);
        var main = OpeningMenu(rocket);
        main.SummonableCards.Add(rocket);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate, "PASO 2668 keeps the normal summon for Panther");
        Chain(rocket, Rocket * 16);
        Check(Pick(HintMsg.ToGrave, Card(Box), Card(Robber), Card(Magic)).Id == Magic,
            solo ? "start from Rocket alone by paying Last from the deck"
                : "pay a deck copy of Last while keeping the hand copy");
        var spent = Place(Magic, CardLocation.Grave);
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = rocket;
        End();
        Check(_ai.OnSelectEffectYn(spent, Magic * 16 + 1), "roll the copy paid for Rocket");
        BanishMagic(spent);
        if (late)
            Check(!Bot.HasInDeck(Magic) && Bot.Banished.Count(c => c.Id == Magic) == 3,
                "all three Last copies are now banished");
        if (outcome != RollOutcome.High)
        {
            if (outcome == RollOutcome.Ash)
            {
                Chain(Card(14558127, CardLocation.Grave, 1));
                _duel.NegatedChainIndexList.Add(1);
            }
            End();
            main = OpeningMenu();
            action = _ai.OnSelectIdleCmd(main);
            if (solo)
            {
                Check(Bot.Banished.Contains(spent) && !_ai.HaveSelectedCards() && Bot.MonsterZone[0] == rocket
                    && !Bot.HasInHand(Magic) && !Bot.HasInHand(Panther)
                    && action.Action == MainPhaseAction.MainAction.SetSpell
                    && main.SpellSetableCards[action.Index].IsCode(10045474, 24224830),
                    "set only available defense after Rocket's failed roll with no spare Last");
                return;
            }
            Check(Bot.Banished.Contains(spent) && !_ai.HaveSelectedCards() && Bot.MonsterZone[0] == rocket
                && action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == saved,
                "preserve Rocket and set the original Last after " + outcome);
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(RedEyes), Card(Knight), Card(Panther)).Id == Panther,
            "choose Panther on a high roll with Rocket on the field");
        var panther = Place(Panther, CardLocation.Hand);
        End();
        main = solo ? OpeningMenu() : OpeningMenu(saved);
        main.SummonableCards.Add(panther);
        if (withAsh) main.SummonableCards.Add(filler);
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Summon && action.Index == 0,
            "normal summon Panther before fusing the field Rocket and the hand Panther");
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        panther.Sequence = 1;
        Bot.MonsterZone[1] = panther;
        main = solo ? OpeningMenu(panther) : OpeningMenu(saved, panther);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == panther,
            "recruit Knight before an early contact Queen");
        Chain(panther, Panther * 16);
        var releases = withAsh ? new[] { filler, rocket } : new[] { rocket };
        Check(Pick(HintMsg.Release, releases) == rocket, "release the spent field Rocket and keep any Ash in hand");
        Bot.MonsterZone[0] = null;
        rocket.Location = CardLocation.Grave;
        Bot.Graveyard.Add(rocket);
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1,
            "choose Panther's summon with Knight available");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Fisherman), Card(Knight)).Id == Knight, "recruit Knight after releasing Rocket");
        var knight = Place(Knight, CardLocation.MonsterZone);
        End();
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Sleepy), Card(Dark), Card(Robber), Card(Box) }, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Any(c => c.Id == Robber) && pair.Any(c => c.Id == Dark),
            "use Knight to get Dark and Graverobber after releasing Rocket");
        var dark = Place(Dark, CardLocation.Hand);
        var robber = Place(Robber, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == robber, "leave Graverobber available for Sleepy");
        Bot.Hand.Remove(robber);
        robber.Location = CardLocation.Grave;
        Bot.Graveyard.Add(robber);
        End();
        main = solo ? OpeningMenu(dark) : OpeningMenu(saved, dark);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == dark,
            "search before contact Queen");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "keep Panther and Knight for the Sheep line");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Fisherman), Card(Sleepy)).Id == Sleepy,
            "Dark searches Sleepy after Rocket has already been used");
        var sleepy = Place(Sleepy, CardLocation.Hand);
        End();
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        main = solo ? OpeningMenu(robber, sleepy) : OpeningMenu(saved, robber, sleepy);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == sleepy,
            "activate Sleepy even though Knight has finished searching");
        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = sleepy;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 1, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 3, "fill the three open zones alongside Panther and Knight");
        var first = Token(2, Sheep);
        var second = Token(3, Sheep + 1);
        var reserve = Token(4, Sheep + 2);
        End();
        Bot.SpellZone[0] = null;
        sleepy.Location = CardLocation.Grave;
        Bot.Graveyard.Add(sleepy);
        Check(_ai.OnSelectEffectYn(robber, Robber * 16 + 1), "reset Sleepy before the contact summon");
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Set, dark, sleepy) == sleepy, "reserve Dark's delayed return in PASO 2668");
        Bot.Graveyard.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        sleepy.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = sleepy;
        End();
        main = solo ? OpeningMenu() : OpeningMenu(saved);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon
            && Pick(HintMsg.FusionMaterial, knight, panther, first, second, reserve) == first
            && Pick(HintMsg.FusionMaterial, knight, panther, second, reserve) == second,
            "contact Queen with two Sheep while preserving Panther and Knight");
        _ai.CleanSelectMaterials();
        if (sauravis != null)
        {
            NegateContactWithSauravis(sauravis, main.SpecialSummonableCards.Single());
            Check(Bot.GetMonsterCount() == 3 && Bot.MonsterZone[0] == knight && Bot.MonsterZone[1] == panther
                && Bot.MonsterZone[4] == reserve && Bot.SpellZone[0] == sleepy && Bot.Graveyard.Contains(dark)
                && Bot.Banished.Contains(robber) && Bot.Banished.Contains(spent) && !Bot.HasInHand(Magic) && !Bot.HasInHand(Robber),
                "preserve Panther, Knight, the remaining Sheep, reset Sleepy and Dark's return without a Queen recovery");
            return;
        }
        _ai.OnSpSummoning();
        Bot.MonsterZone[2] = Bot.MonsterZone[3] = null;
        var queen = Place(Queen, CardLocation.MonsterZone, 2);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var offers = Bot.Graveyard.Concat(Bot.Banished).Where(c => c.IsCode(Magic, Rocket, Dark, Robber)).ToList();
        var recovered = _ai.OnSelectCard(offers, 1, 2, HintMsg.AddToHand, false);
        Check(recovered.Count == 2 && recovered.Contains(robber)
            && (solo ? recovered.Any(c => c.IsCode(Magic) && Bot.Banished.Contains(c)) : recovered.Contains(rocket)),
            solo ? "restore a banished Last alongside Graverobber when no copy is in hand"
                : "recover Rocket and Graverobber over the spent Last and returning Dark");
        foreach (var card in recovered)
        {
            Bot.Graveyard.Remove(card);
            Bot.Banished.Remove(card);
            card.Location = CardLocation.Hand;
            Bot.Hand.Add(card);
        }
        End();
        int sets = late || (withAsh && !solo) ? 4 : 5;
        for (int slot = 1; slot < sets; slot++)
        {
            main = OpeningMenu();
            if (slot == 4 && line == RocketLine.CalledNotOffered)
            {
                var called = Bot.Hand.Single(c => c.IsCode(24224830));
                main.SpellSetableCards.Remove(called);
                for (int index = 0; index < main.SpellSetableCards.Count; index++)
                    main.SpellSetableCards[index].ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = index;
            }
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.SetSpell, "set the PASO 2668 backrow in slot " + (slot + 1));
            var selected = main.SpellSetableCards[action.Index];
            if (slot == 4 && line == RocketLine.ImpermFirst)
                Check(Bot.HasInSpellZone(10045474) && Bot.HasInHand(10045474) && selected.IsCode(24224830),
                    "keep Called in the fifth slot over the second offered Imperm");
            if (slot == 4 && line == RocketLine.NoCalled)
                Check(Bot.HasInSpellZone(10045474) && selected.IsCode(10045474),
                    "set the second Imperm when Called is unavailable");
            if (slot == 4 && line == RocketLine.CalledNotOffered)
                Check(Bot.HasInSpellZone(10045474) && Bot.HasInHand(24224830)
                    && !main.SpellSetableCards.Any(c => c.IsCode(24224830)) && selected.IsCode(10045474),
                    "set the second Imperm when Called is in hand but omitted from the legal set menu");
            Bot.Hand.Remove(selected);
            selected.Location = CardLocation.SpellZone;
            selected.Position = (int)CardPosition.FaceDownDefence;
            selected.Sequence = slot;
            Bot.SpellZone[slot] = selected;
        }
        Check(Bot.HasInSpellZone(Magic) && Bot.HasInSpellZone(Robber) && Bot.HasInSpellZone(10045474)
            && (!withAsh || Bot.Hand.Contains(filler)) && (sets == 4 || line == RocketLine.NoCalled
                || (line == RocketLine.CalledNotOffered ? Bot.HasInHand(24224830) : Bot.HasInSpellZone(24224830)))
            && ((line != RocketLine.Solo && line != RocketLine.ImpermFirst) || Bot.HasInHand(10045474))
            && (solo ? Bot.Graveyard.Contains(rocket) : Bot.Hand.Contains(rocket)) && Bot.Graveyard.Contains(dark),
            "preserve the Dark return while setting all available defenses");
    }

    private enum RocketMiss
    {
        Low, Ash, High, SpareLast, OtherNormal, NoQueen, NoExceed, EnemyBody, MaxxC, NextTurn,
        NegatedQueen, MissingFisherman
    }

    private void FishermanAfterMiss(RocketMiss line)
    {
        // Rocket sent Last. Only the high roll supplies Panther for the usual normal summon.
        _duel.Turn = 1;
        var rocket = Place(Rocket, CardLocation.Hand);
        var fish = Place(Fisherman, CardLocation.Hand, 1);
        Place(Duster, CardLocation.Hand, 2);
        Place(10045474, CardLocation.Hand, 3);
        var lastSlot = Place(line == RocketMiss.SpareLast ? Magic : line == RocketMiss.OtherNormal ? 14558127 : 10045474,
            CardLocation.Hand, 4);
        var main = line == RocketMiss.SpareLast ? OpeningMenu(lastSlot, rocket) : OpeningMenu(rocket);
        main.SummonableCards.Add(fish);
        main.SummonableCards.Add(rocket);
        if (line == RocketMiss.OtherNormal) main.SummonableCards.Add(lastSlot);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == rocket,
            "use Rocket before the normal summon under " + line);
        Chain(rocket, Rocket * 16);
        Check(Pick(HintMsg.ToGrave, Card(Robber), Card(Magic), Card(Box)).IsCode(Magic),
            "pay Last from the Deck with Fisherman in hand");
        var magic = Place(Magic, CardLocation.Grave);
        if (line == RocketMiss.MaxxC) Chain(Card(23434538, CardLocation.Grave, 1));
        Move958(rocket, CardLocation.MonsterZone);
        SpecialSummon(rocket);
        End();
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "try the paid Last before using Fisherman");
        BanishMagic(magic);
        if (line == RocketMiss.Ash)
        {
            Chain(Card(14558127, CardLocation.Grave, 1));
            _duel.NegatedChainIndexList.Add(1);
        }
        if (line == RocketMiss.EnemyBody)
        {
            var orochi = Card(71197066, CardLocation.Hand, 1);
            Chain(orochi, orochi.Id * 16);
            Move958(orochi, CardLocation.MonsterZone);
        }
        if (line == RocketMiss.High)
        {
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.AddToHand, Card(Knight), Card(Panther), Card(Fisherman)).IsCode(Panther),
                "a hit still finds Panther with Fisherman in hand");
        }
        End();
        if (line == RocketMiss.NextTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == RocketMiss.NoQueen || line == RocketMiss.NoExceed)
            foreach (var fusion in Bot.ExtraDeck.Where(c => c.IsCode(line == RocketMiss.NoQueen ? Queen : Exceed)).ToList())
                Bot.ExtraDeck.Remove(fusion);
        main = line == RocketMiss.SpareLast ? OpeningMenu(lastSlot) : OpeningMenu();
        main.CanBattlePhase = line == RocketMiss.NextTurn;
        main.SummonableCards.Add(fish);
        main.MonsterSetableCards.Add(fish);
        if (line == RocketMiss.OtherNormal) main.SummonableCards.Add(lastSlot);
        if (line == RocketMiss.High)
        {
            var panther = Place(Panther, CardLocation.Hand, Bot.Hand.Count);
            panther.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
            main.SummonableCards.Add(panther);
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == panther,
                "Panther still takes the normal on a hit");
            return;
        }
        action = _ai.OnSelectIdleCmd(main);
        bool recover = line == RocketMiss.Low || line == RocketMiss.Ash || line == RocketMiss.NegatedQueen
            || line == RocketMiss.MissingFisherman;
        Check(Bot.Banished.Contains(magic) && !_ai.HaveSelectedCards()
            && (recover ? action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == fish
                : line == RocketMiss.SpareLast ? action.Action == MainPhaseAction.MainAction.Activate
                    && main.ActivableCards[action.Index] == lastSlot : action.Action == MainPhaseAction.MainAction.SetSpell),
            "normal Fisherman only for a live first-turn Last recovery under " + line);
        if (!recover) return;

        Move958(fish, CardLocation.MonsterZone, 1);
        NormalSummon(fish);
        main = OpeningMenu();
        var queen = Bot.ExtraDeck.First(c => c.IsCode(Queen));
        main.SpecialSummonableCards.Add(queen);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon
            && Pick(HintMsg.FusionMaterial, rocket, fish) == fish && Pick(HintMsg.FusionMaterial, rocket) == rocket,
            "use the normal Fisherman and spent Rocket for contact Queen");
        _ai.CleanSelectMaterials();
        Move958(fish, CardLocation.Grave);
        Move958(rocket, CardLocation.Grave);
        Move958(queen, CardLocation.MonsterZone);
        SpecialSummon(queen);
        Check(_ai.OnSelectEffectYn(queen, Queen * 16), "use Queen to recover the paid Last");
        Chain(queen, Queen * 16);
        if (line == RocketMiss.NegatedQueen)
        {
            Chain(Card(10045474, CardLocation.SpellZone, 1));
            _duel.CurrentChainInfo.Last().Targets.Add(queen);
            _duel.ChainTargets.Add(queen);
            _duel.NegatedChainIndexList.Add(1);
            Set(queen, "Disabled", 1);
            End();
            main = OpeningMenu();
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index].IsCode(10045474)
                && Bot.Banished.Contains(magic) && Bot.Graveyard.Contains(fish) && !_ai.HaveSelectedCards(),
                "negated Queen leaves Last banished and only the available defense to set");
            return;
        }
        _duel.SolvingChainIndex = 1;
        var offers = line == RocketMiss.MissingFisherman ? new[] { rocket, magic }
            : line == RocketMiss.Ash ? new[] { fish, magic, rocket } : new[] { rocket, magic, fish };
        var pair = _ai.OnSelectCard(offers, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Contains(magic) && pair.Contains(line == RocketMiss.MissingFisherman ? rocket : fish),
            "recover banished Last and the offered Fisherman before Rocket under " + line);
        foreach (var card in pair) Move958(card, CardLocation.Hand);
        End();
        if (line == RocketMiss.MissingFisherman) return;
        main = OpeningMenu();
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == magic
            && Bot.Hand.Contains(fish) && Bot.Graveyard.Contains(rocket), "set Last and keep Fisherman live in hand");
        Move958(magic, CardLocation.SpellZone);
        _duel.Turn++;
        _duel.Player = 1;
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        var foe = Place(69247929, CardLocation.MonsterZone, 0, 1);
        Check(_ai.OnSelectChain(new[] { magic }, new[] { Magic * 16 }, new bool[1]) == 0,
            "use the recovered Last in the opposing Battle Phase");
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        var exceed = Bot.ExtraDeck.First(c => c.IsCode(Exceed));
        Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.IsCode(Queen)), exceed) == exceed
            && Pick(HintMsg.FusionMaterial, fish, queen, foe) == foe
            && Pick(HintMsg.FusionMaterial, queen, fish) == fish && !_ai.HaveSelectedCards(),
            "make Exceed with the opposing monster and recovered Fisherman, preserving Queen");
        End();
    }

    private enum RocketReserve
    {
        Miss, Reversed, KnightHit, DisabledQueen, EnemyBody, NoFish, NoLast, NotSettable,
        DisabledSet, NoExceed, OtherMonster, NoEnd
    }

    private MainPhase ReserveMenu(ClientCard rocket, params ClientCard[] activations)
    {
        var main = RocketMenu(activations, rocket);
        main.CanBattlePhase = false;
        return main;
    }

    private void RecoveredRocket(RocketReserve line)
    {
        // spare2. Ash stopped the first Last. The other copy fused Rocket and Fisherman.
        _duel.Turn = 1;
        var rocket = Place(Rocket, CardLocation.Hand);
        var fish = Place(Fisherman, CardLocation.Hand, 1);
        var duster = Place(Duster, CardLocation.Hand, 2);
        var trap = Place(10045474, CardLocation.Hand, 3);
        var spare = Place(Magic, CardLocation.Hand, 4);
        Chain(rocket, Rocket * 16);
        var last = Place(Magic, CardLocation.Grave);
        Move958(rocket, CardLocation.MonsterZone);
        SpecialSummon(rocket);
        End();
        BanishMagic(last);
        Chain(Card(14558127, CardLocation.Grave, 1));
        _duel.NegatedChainIndexList.Add(1);
        End();
        Move958(spare, CardLocation.SpellZone);
        spare.Position = (int)CardPosition.FaceUpAttack;
        Chain(spare, Magic * 16);
        Move958(fish, CardLocation.Grave);
        Move958(rocket, CardLocation.Grave);
        var queen = Bot.ExtraDeck.First(c => c.IsCode(Queen));
        Move958(queen, CardLocation.MonsterZone, 2);
        SpecialSummon(queen);
        End();
        Move958(spare, CardLocation.Grave);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var offers = new[] { last, rocket, fish, spare };
        if (line == RocketReserve.Reversed) Array.Reverse(offers);
        var pair = _ai.OnSelectCard(offers, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Contains(last) && pair.Contains(rocket),
            "spare2 #22 recover Rocket and banished Last, leaving the second roll live");
        foreach (var card in pair) Move958(card, CardLocation.Hand);
        End();
        Move958(line == RocketReserve.Reversed ? duster : trap, CardLocation.Hand);
        var main = ReserveMenu(rocket, spare);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == spare,
            "spare2 #24 roll the second Last before setting the recovered copy");
        BanishMagic(spare);
        if (line == RocketReserve.KnightHit)
        {
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.AddToHand, Card(Panther), Card(Fisherman), Card(Rocket), Card(Knight)).IsCode(Knight),
                "spare2b #26 a hit can still find Knight");
            End();
            RevealAfterRoll(rocket, last);
            var knight = Bot.MonsterZone[4];
            Chain(knight, Knight * 16 + 1);
            var robber = Place(Robber, CardLocation.Grave, Bot.Graveyard.Count);
            var dark = Place(Dark, CardLocation.Hand, Bot.Hand.Count);
            End();
            Move958(dark, CardLocation.SpellZone);
            dark.Position = (int)CardPosition.FaceUpAttack;
            Chain(dark, Dark * 16);
            _duel.SolvingChainIndex = 1;
            Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Fisherman), Card(Knight)).IsCode(Fisherman),
                "spare2b #42 search Fisherman after Knight");
            var other = Place(Fisherman, CardLocation.Hand, Bot.Hand.Count);
            End();
            Move958(dark, CardLocation.Grave);
            main = RocketMenu(new[] { robber }, other, rocket);
            main.CanBattlePhase = false;
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == rocket
                && !_ai.HaveSelectedCards(), "spare2b #44 still normal Rocket beside Knight and Queen");
            return;
        }
        End();
        if (line == RocketReserve.DisabledQueen) Set(queen, "Disabled", 1);
        if (line == RocketReserve.EnemyBody) Place(71197066, CardLocation.MonsterZone, 0, 1);
        if (line == RocketReserve.NoFish) Move958(fish, CardLocation.Removed);
        if (line == RocketReserve.NoLast) Move958(last, CardLocation.Removed);
        if (line == RocketReserve.DisabledSet)
        {
            Move958(last, CardLocation.SpellZone, 1);
            Set(last, "Disabled", 1);
        }
        if (line == RocketReserve.NoExceed)
            foreach (var card in Bot.ExtraDeck.Where(c => c.IsCode(Exceed)).ToList()) Bot.ExtraDeck.Remove(card);
        if (line == RocketReserve.OtherMonster) Place(14558127, CardLocation.Hand, Bot.Hand.Count);
        main = ReserveMenu(rocket);
        if (line == RocketReserve.NotSettable) main.SpellSetableCards.Remove(last);
        if (line == RocketReserve.NoEnd) main.CanEndPhase = false;
        if (line == RocketReserve.OtherMonster)
        {
            var ash = Bot.Hand.Last();
            ash.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
            ash.ActionIndex[(int)MainPhaseAction.MainAction.SetMonster] = 1;
            main.SummonableCards.Add(ash);
            main.MonsterSetableCards.Add(ash);
        }
        action = _ai.OnSelectIdleCmd(main);
        if (line != RocketReserve.Miss && line != RocketReserve.Reversed)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == rocket
                && !_ai.HaveSelectedCards(), "keep the ordinary Rocket normal under " + line);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == last
            && !_ai.HaveSelectedCards(), "spare2 #27 set Last before exposing the recovered Rocket under " + line);
        Move958(last, CardLocation.SpellZone, 1);
        main = ReserveMenu(rocket);
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == trap,
            "keep Rocket in hand while setting Impermanence");
        Move958(trap, CardLocation.SpellZone, 3);
        Check(_ai.OnSelectIdleCmd(ReserveMenu(rocket)).Action == MainPhaseAction.MainAction.ToEndPhase
            && Bot.Hand.Contains(rocket) && !_ai.HaveSelectedCards(), "decline both the summon and set after both defenses");
        RescueWithHandRocket(rocket, queen, last, trap, line == RocketReserve.Miss);
    }

    private void RescueWithHandRocket(ClientCard rocket, ClientCard queen, ClientCard last, ClientCard trap, bool negate)
    {
        const int guardian = 10774240, littleKnight = 29301450;
        _duel.Turn++;
        _duel.Player = 1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Move958(trap, CardLocation.Grave);
        var boss = Place(guardian, CardLocation.MonsterZone, 2, 1);
        Set(boss, "Attack", 4100);
        Place(25801745, CardLocation.MonsterZone, 1, 1);
        Place(98477480, CardLocation.SpellZone, 2, 1);
        var link = Place(littleKnight, CardLocation.MonsterZone, 6, 1);
        link.LastLocation = CardLocation.Extra;
        link.IsSpecialSummoned = true;
        Chain(link, littleKnight * 16);
        _duel.CurrentChainInfo.Last().Targets.Add(queen);
        _duel.ChainTargets.Add(queen);
        _duel.LastChainTargets.Add(queen);
        _duel.ChainTargetOnly.Add(queen);
        Check(_ai.OnSelectChain(new[] { last }, new[] { Magic * 16 }, new bool[1], 0) == 0
            && !_ai.HaveSelectedCards(), "spare2 #58 answer S:P targeting Queen with Rocket still in hand");
        last.Position = (int)CardPosition.FaceUpAttack;
        Chain(last, Magic * 16);
        if (!negate)
        {
            _duel.SolvingChainIndex = 2;
            Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.IsCode(Queen))).IsCode(Queen)
                && Pick(HintMsg.FusionMaterial, rocket, queen) == queen && Pick(HintMsg.FusionMaterial, rocket) == rocket
                && !_ai.HaveSelectedCards(), "fuse the targeted Queen and hand Rocket if Guardian passes");
            return;
        }
        Chain(boss, guardian * 16 + 1);
        _duel.NegatedChainIndexList.Add(2);
        Move958(last, CardLocation.Grave);
        Move958(queen, CardLocation.Removed);
        End();
        _duel.Turn++;
        _duel.Player = 0;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        BanishMagic(last);
        End();
        var main = RocketMenu(new[] { rocket }, rocket);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == rocket
            && Bot.Hand.Contains(rocket) && !_ai.HaveSelectedCards(),
            "after Guardian stops Last, Rocket can restart next turn even on another miss");
    }

    private void NegateContactWithSauravis(ClientCard sauravis, ClientCard queen)
    {
        // The two Sheep have already left. The summon attempt has no success callback.
        Bot.MonsterZone[2] = queen;
        Bot.MonsterZone[3] = null;
        Bot.ExtraDeck.Remove(queen);
        queen.Location = CardLocation.MonsterZone;
        queen.Sequence = 2;
        _ai.OnMove(queen, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        _duel.LastSummonedCards.Clear();
        _duel.SummoningCards.Add(queen);
        _duel.LastSummonPlayer = 0;
        _ai.OnSpSummoning();
        Chain(sauravis, sauravis.Id * 16 + 1);
        Enemy.MonsterZone[0] = null;
        sauravis.Location = CardLocation.Hand;
        Enemy.Hand.Add(sauravis);
        _ai.OnMove(sauravis, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Hand);
        _duel.SolvingChainIndex = 1;
        Bot.MonsterZone[2] = null;
        queen.Location = CardLocation.Removed;
        queen.Position = (int)CardPosition.FaceUpAttack;
        Bot.Banished.Add(queen);
        _ai.OnMove(queen, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Removed);
        End();
        _duel.SummoningCards.Clear();
        var main = OpeningMenu();
        var action = _ai.OnSelectIdleCmd(main);
        Check(!queen.IsSpecialSummoned && !_ai.HaveSelectedCards() && action.Action == MainPhaseAction.MainAction.SetSpell
            && main.SpellSetableCards[action.Index].IsCode(10045474),
            "set Imperm on the next menu after Sauravis negates and banishes the attempted Queen");
        var imperm = main.SpellSetableCards[action.Index];
        Bot.Hand.Remove(imperm);
        imperm.Location = CardLocation.SpellZone;
        imperm.Position = (int)CardPosition.FaceDownDefence;
        imperm.Sequence = 1;
        Bot.SpellZone[1] = imperm;
        Check(_ai.OnSelectIdleCmd(OpeningMenu()).Action == MainPhaseAction.MainAction.ToEndPhase && !_ai.HaveSelectedCards(),
            "finish the interrupted line when no further contact summon is offered");
    }

    private void NormalSummon(ClientCard card)
    {
        _duel.LastSummonedCards.Clear();
        _duel.SummoningCards.Add(card);
        _duel.LastSummonPlayer = card.Controller;
        _ai.OnSummoning();
        _duel.LastSummonedCards.Add(card);
        _duel.SummoningCards.Clear();
    }

    private void SpecialSummon(ClientCard card)
    {
        _duel.LastSummonedCards.Clear();
        _duel.SummoningCards.Add(card);
        _duel.LastSummonPlayer = card.Controller;
        _ai.OnSpSummoning();
        card.IsSpecialSummoned = true;
        _duel.LastSummonedCards.Add(card);
        _ai.OnSpSummoned();
        _duel.SummoningCards.Clear();
    }

    private void RevealAfterRoll(ClientCard reveal, ClientCard alternate = null)
    {
        var knight = Place(Knight, CardLocation.Hand);
        var main = OpeningMenu(knight);
        var action = _ai.OnSelectIdleCmd(main);
        Check(main.SummonableCards.Count == 0 && action.Action == MainPhaseAction.MainAction.Activate
            && main.ActivableCards[action.Index] == knight, "start Knight without another normal summon");
        Chain(knight, Knight * 16);
        var offers = alternate == null ? new[] { reveal } : new[] { alternate, reveal };
        Check(Pick(HintMsg.Confirm, offers) == reveal, "show the live reveal " + reveal.Name);
        Bot.Hand.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        knight.Sequence = 4;
        Bot.MonsterZone[4] = knight;
        SpecialSummon(knight);
        End();
        Check(_ai.OnSelectEffectYn(knight, Knight * 16 + 1), "the searched Knight can use its field trigger");
    }

    private void FishermanContactRoll(bool normal)
    {
        // S_590489609, actions 147-171. The normal summon is followed by two special summons.
        _duel.Turn = 3;
        var first = Place(Fisherman, CardLocation.MonsterZone);
        var second = Place(Fisherman, CardLocation.MonsterZone, 1);
        if (normal) NormalSummon(second);
        else SpecialSummon(second);
        Place(Wizard, CardLocation.Hand);
        Place(10045474, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        Place(Box, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        var rocket = Place(Rocket, CardLocation.Grave);
        var robber = Place(Robber, CardLocation.Grave);
        var main = OpeningMenu();
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon
            && Pick(HintMsg.FusionMaterial, first, second) == first && Pick(HintMsg.FusionMaterial, second) == second,
            "contact Queen with both Fishermen");
        _ai.CleanSelectMaterials();
        foreach (var fish in new[] { first, second })
        {
            Bot.MonsterZone[fish.Sequence] = null;
            fish.Location = CardLocation.Grave;
            Bot.Graveyard.Add(fish);
            _ai.OnMove(fish, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        var queen = Place(Queen, CardLocation.MonsterZone);
        SpecialSummon(queen);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(Bot.Graveyard.ToList(), 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Contains(rocket) && pair.Contains(robber),
            "recover Rocket and Graverobber over the two Fishermen");
        foreach (var card in pair)
        {
            Bot.Graveyard.Remove(card);
            card.Location = CardLocation.Hand;
            Bot.Hand.Add(card);
        }
        End();
        Check(_ai.OnSelectEffectYn(rocket, Rocket * 16), "start the recovered Rocket");
        Chain(rocket, Rocket * 16);
        Check(Pick(HintMsg.ToGrave, Card(Box), Card(Robber), Card(Magic)).Id == Magic, "pay Last after the recovery");
        var magic = Place(Magic, CardLocation.Grave);
        Bot.Hand.Remove(rocket);
        rocket.Location = CardLocation.MonsterZone;
        rocket.Sequence = 1;
        Bot.MonsterZone[1] = rocket;
        SpecialSummon(rocket);
        End();
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "roll the Last sent for the recovered Rocket");
        BanishMagic(magic);
        _duel.SolvingChainIndex = 1;
        var pick = Pick(HintMsg.AddToHand, Card(Panther), Card(Panther), Card(Rocket), Card(Rocket),
            Card(Knight), Card(Knight), Card(RedEyes), Card(Jinzo));
        Check(pick.Id == (normal ? Knight : Panther), normal
            ? "choose Knight when Fisherman spent the normal summon and Graverobber is still in hand"
            : "choose Panther when both Fishermen were already available without a normal summon");
        End();
        if (normal)
        {
            RevealAfterRoll(robber);
            return;
        }
        var panther = Place(Panther, CardLocation.Hand);
        main = OpeningMenu();
        main.SummonableCards.Add(panther);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon,
            "use the available normal summon for Panther with Rocket on the field");
    }

    private enum NormalRoll { SpareLast, RecoveredSleepy, Opponent, NewTurn, NoReveal, NoKnight }

    private void RollAfterNormal(NormalRoll line)
    {
        int player = line == NormalRoll.Opponent ? 1 : 0;
        var normal = Place(Wizard, CardLocation.MonsterZone, 4, player);
        NormalSummon(normal);
        _duel.Fields[player].MonsterZone[4] = null;
        normal.Location = CardLocation.Grave;
        _duel.Fields[player].Graveyard.Add(normal);
        _ai.OnMove(normal, player, (int)CardLocation.MonsterZone, player, (int)CardLocation.Grave);
        if (line == NormalRoll.NewTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == NormalRoll.NoReveal || line == NormalRoll.NoKnight)
            Place(Rocket, CardLocation.MonsterZone);
        else
        {
            Place(Queen, CardLocation.MonsterZone);
            Token(1, Sheep);
            Token(2, Sheep + 1);
        }
        var spare = Place(line == NormalRoll.NoReveal ? Duster : Magic, CardLocation.Hand);
        var reveal = line == NormalRoll.RecoveredSleepy ? Place(Sleepy, CardLocation.Hand) : spare;
        if (line == NormalRoll.NoKnight)
            while (Bot.HasInDeck(Knight)) Place(Knight, CardLocation.Grave);
        var magic = Place(Magic, CardLocation.Grave);
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "offer the GY roll after " + line);
        BanishMagic(magic);
        _duel.SolvingChainIndex = 1;
        var offers = new List<ClientCard> { Card(Panther), Card(Rocket), Card(RedEyes) };
        if (Bot.HasInDeck(Knight)) offers.Add(Card(Knight));
        bool canExtend = line == NormalRoll.SpareLast || line == NormalRoll.RecoveredSleepy;
        Check(Pick(HintMsg.AddToHand, offers.ToArray()).Id == (canExtend ? Knight : Panther),
            "choose Knight only after our spent normal with a live reveal and offered Knight under " + line);
        End();
        if (canExtend) RevealAfterRoll(reveal, spare == reveal ? null : spare);
    }

    private void KeepFieldRocket()
    {
        // S_508882345, actions 24-35. Rocket summoned itself and Graverobber reset Dark.
        var field = Place(Rocket, CardLocation.Hand);
        var rocket = Place(Rocket, CardLocation.Hand);
        var fish = Place(Fisherman, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand);
        var held = Place(Robber, CardLocation.Hand);
        Chain(field, Rocket * 16);
        var robber = Place(Robber, CardLocation.Grave);
        Bot.Hand.Remove(field);
        field.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = field;
        SpecialSummon(field);
        End();
        var dark = Place(Dark, CardLocation.Grave);
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        Bot.Graveyard.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        dark.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = dark;
        End();
        var main = OpeningMenu(magic);
        main.SummonableCards.Add(rocket);
        main.SummonableCards.Add(fish);
        fish.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Activate,
            "use Last before committing either normal summon when Rocket is already live");
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        magic.Sequence = 1;
        Bot.SpellZone[1] = magic;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        Check(Pick(HintMsg.SpSummon, queen) == queen
            && Pick(HintMsg.FusionMaterial, field, rocket, fish) == fish
            && Pick(HintMsg.FusionMaterial, field, rocket) == rocket,
            "fuse the hand Rocket and Fisherman while keeping the field Rocket");
        foreach (var material in new[] { fish, rocket })
        {
            Bot.Hand.Remove(material);
            material.Location = CardLocation.Grave;
            Bot.Graveyard.Add(material);
        }
        queen = Place(Queen, CardLocation.MonsterZone, 1);
        SpecialSummon(queen);
        End();
        Bot.SpellZone[1] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { magic, fish, rocket, robber }, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Contains(magic) && pair.Contains(fish)
            && Bot.Hand.Contains(held) && Bot.MonsterZone[0] == field && Bot.SpellZone[0] == dark,
            "take Last and Fisherman over duplicate Rocket and Graverobber in the field Rocket line");
        End();
    }

    private enum QueenOffer { HeldRocket, NoRocket, LastInHand, LastSet, LiveDark, RobberSet }

    private void QueenAfterKnightSave(QueenOffer line)
    {
        // S_508882361, action 34. Queen has just saved Knight using Last.
        var queen = Place(Queen, CardLocation.MonsterZone);
        if (line != QueenOffer.NoRocket) Place(Rocket, CardLocation.Hand);
        Place(Panther, CardLocation.Hand);
        Place(Wizard, CardLocation.Hand);
        if (line == QueenOffer.LastInHand) Place(Magic, CardLocation.Hand);
        if (line == QueenOffer.LastSet) Place(Magic, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (line == QueenOffer.RobberSet) Place(Robber, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        var magic = Place(Magic, CardLocation.Grave);
        var robber = Place(Robber, CardLocation.Grave);
        Place(Knight, CardLocation.Grave);
        var rocket = Place(Rocket, CardLocation.Grave);
        var dark = line == QueenOffer.LiveDark ? Place(Dark, CardLocation.Grave) : null;
        var fish = line == QueenOffer.RobberSet ? Place(Fisherman, CardLocation.Grave) : null;
        Chain(queen, Queen * 16);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(Bot.Graveyard.ToList(), 1, 2, HintMsg.AddToHand, false);
        bool original = line == QueenOffer.NoRocket || line == QueenOffer.LastInHand || line == QueenOffer.LastSet;
        Check(pair.Count == 2 && pair.Contains(original ? rocket : magic) && pair.Contains(dark ?? fish ?? robber),
            "take Last over a duplicate Rocket after Knight's escape while preserving live recovery under " + line);
        End();
    }

    private enum DefenseMenu { Covered, FourthSlot, OpenZone, NoCalled, CalledNotOffered, FirstRobber, FirstSleepy, Last, ReversalBox }

    private void DefenseBeforeDuplicates(DefenseMenu menu)
    {
        // S_508882351, action 84. Both listed defenses are already set and no monster slot is open.
        Place(Panther, CardLocation.MonsterZone);
        if (menu != DefenseMenu.OpenZone) Place(Panther, CardLocation.MonsterZone, 1);
        Place(Knight, CardLocation.MonsterZone, 2);
        Place(Rocket, CardLocation.MonsterZone, 3);
        Place(Queen, CardLocation.MonsterZone, 4);
        if (menu != DefenseMenu.FirstSleepy) Place(Sleepy, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (menu != DefenseMenu.FirstRobber) Place(Robber, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        if (menu == DefenseMenu.FourthSlot) Place(10045474, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        var called = menu == DefenseMenu.NoCalled || menu == DefenseMenu.CalledNotOffered ? null : Place(24224830, CardLocation.Hand);
        var robber = menu == DefenseMenu.FirstSleepy ? null : Place(Robber, CardLocation.Hand);
        var sleepy = Place(Sleepy, CardLocation.Hand);
        if (menu == DefenseMenu.CalledNotOffered) called = Place(24224830, CardLocation.Hand);
        ClientCard expected = robber;
        if (menu == DefenseMenu.Covered || menu == DefenseMenu.FourthSlot) expected = called;
        if (menu == DefenseMenu.FirstSleepy) expected = sleepy;
        if (menu == DefenseMenu.Last) expected = Place(Magic, CardLocation.Hand);
        if (menu == DefenseMenu.ReversalBox) expected = Place(Box, CardLocation.Hand);
        var main = OpeningMenu();
        if (menu == DefenseMenu.CalledNotOffered) main.SpellSetableCards.Remove(called);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == expected,
            "prioritize an offered distinct defense ahead of redundant sets under " + menu);
        if (menu != DefenseMenu.Covered) return;
        Bot.Hand.Remove(called);
        called.Location = CardLocation.SpellZone;
        called.Position = (int)CardPosition.FaceDownDefence;
        called.Sequence = 2;
        Bot.SpellZone[2] = called;
        main = OpeningMenu();
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == robber,
            "use the ordinary fourth slot for Graverobber after securing Called");
        Bot.Hand.Remove(robber);
        robber.Location = CardLocation.SpellZone;
        robber.Position = (int)CardPosition.FaceDownDefence;
        robber.Sequence = 3;
        Bot.SpellZone[3] = robber;
        Check(_ai.OnSelectIdleCmd(OpeningMenu()).Action == MainPhaseAction.MainAction.ToEndPhase && Bot.Hand.Contains(sleepy),
            "hold duplicate Sleepy at four sets on a full monster board");
    }

    private enum ImpermResult { Column, FromHand, Negated }

    private void ImpermColumn(int player, int sequence, ImpermResult result, int targetSlot = 0)
    {
        const int Imperm = 10045474;
        var owner = _duel.Fields[player];
        var target = _duel.Fields[1 - player].MonsterZone[targetSlot];
        var trap = owner.SpellZone[sequence] ?? Place(player == 0 ? Imperm : 0, result == ImpermResult.FromHand ?
            CardLocation.Hand : CardLocation.SpellZone, sequence, player);
        if (result == ImpermResult.FromHand)
        {
            owner.Hand.Remove(trap);
            owner.SpellZone[sequence] = trap;
            trap.Location = CardLocation.SpellZone;
            _ai.OnMove(trap, player, (int)CardLocation.Hand, player, (int)CardLocation.SpellZone);
        }
        // Only the activated card becomes public. The core sends a zone hint on a successful set copy.
        if (player == 1) trap.SetId(Imperm);
        trap.Position = (int)CardPosition.FaceUpAttack;
        Chain(trap, Imperm * 16);
        _duel.CurrentChainInfo.Last().Targets.Add(target);
        _duel.ChainTargets.Add(target);
        _duel.SolvingChainIndex = 1;
        if (result == ImpermResult.Column) _ai.OnHintZone(player, 0x100 << sequence);
        End(result == ImpermResult.Negated);
        owner.SpellZone[sequence] = null;
        trap.Location = CardLocation.Grave;
        owner.Graveyard.Add(trap);
        _ai.OnMove(trap, player, (int)CardLocation.SpellZone, player, (int)CardLocation.Grave);
    }

    private void PlaceAfterImperm()
    {
        // S_508882344, actions 46-51. GameAI receives raw place bits 8-12 for our Spell/Trap zones.
        Place(Queen, CardLocation.MonsterZone);
        Place(0, CardLocation.SpellZone, 0, 1);
        Place(0, CardLocation.SpellZone, 2, 1);
        Check(_ai.OnSelectPlace(0, 1, 0x1f00u) == 0x400u, "unidentified backrow alone does not close a column");
        ImpermColumn(1, 2, ImpermResult.Column);
        Check(_ai.OnSelectPlace(Sleepy, 1, 0x1f00u) == 0x200u && _ai.OnSelectPlace(0, 1, 0x1f00u) == 0x200u,
            "place Sleepy outside the resolved center column even with an empty card hint");
        Check(_ai.OnSelectPlace(Magic, 1, 0x400u) == 0x400u,
            "keep the only legal Spell/Trap zone when it is marked");
        Check(_ai.OnSelectPlace(Queen, 1, 0x1eu) == 0x4u && _ai.OnSelectPlace(0, 1, 0x1e000000u) == 0x4000000u,
            "leave monster and opposing Spell/Trap placement unchanged");
        Place(Knight, CardLocation.MonsterZone, 1);
        ImpermColumn(1, 3, ImpermResult.Column, 1);
        Check(_ai.OnSelectPlace(Dark, 1, 0x1f00u) == 0x800u,
            "avoid both the center and our column one after enemy column three resolves");
        Check(_ai.OnSelectPlace(0, 1, 0x600u) == 0x400u, "fall back to legal placement when every offer is marked");
        _duel.Turn++;
        _duel.Player = 1;
        _ai.OnNewTurn();
        Check(_ai.OnSelectPlace(0, 1, 0x1f00u) == 0x400u, "the center column is available again next turn");
    }

    private void ImpermPlacementControl(int player, ImpermResult result)
    {
        Place(player == 0 ? BlueEyes : Queen, CardLocation.MonsterZone, 0, 1 - player);
        ImpermColumn(player, player == 0 ? 1 : 2, result);
        Check(player == 0 ? _ai.OnSelectPlace(0, 1, 0xa00u) == 0x800u
            : _ai.OnSelectPlace(0, 1, 0x1f00u) == 0x400u,
            player == 0 ? "our own set Imperm uses its actual column without mirroring"
                : "no column is marked by an unhinted Imperm after " + result);
    }

    private void LastAboveImperm()
    {
        var knight = Place(Knight, CardLocation.MonsterZone);
        var partner = Place(Fisherman, CardLocation.Hand);
        var last = Place(Magic, CardLocation.Hand);
        var trap = Place(0, CardLocation.SpellZone, 2, 1);
        trap.SetId(10045474);
        trap.Position = (int)CardPosition.FaceUpAttack;
        Chain(trap, 10045474 * 16);
        _duel.CurrentChainInfo.Last().Targets.Add(knight);
        _duel.ChainTargets.Add(knight);
        Check(_ai.OnSelectChain(new[] { last }, new[] { Magic * 16 }, new[] { false }) == 0
            && _ai.OnSelectPlace(Magic, 1, 0x1f00u) == 0x400u,
            "Last can resolve in the same column above a pending set Imperm");
        Bot.Hand.Remove(last);
        last.Location = CardLocation.SpellZone;
        last.Sequence = 2;
        Bot.SpellZone[2] = last;
        Chain(last, Magic * 16);
        _duel.SolvingChainIndex = 2;
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        Check(Pick(HintMsg.SpSummon, queen) == queen && Pick(HintMsg.FusionMaterial, partner, knight) == knight
            && Pick(HintMsg.FusionMaterial, partner) == partner, "take Knight away from Imperm into Queen");
        Bot.MonsterZone[0] = null;
        Bot.Hand.Remove(partner);
        knight.Location = partner.Location = CardLocation.Grave;
        Bot.Graveyard.Add(knight);
        Bot.Graveyard.Add(partner);
        SpecialSummon(Place(Queen, CardLocation.MonsterZone));
        End(); // The lower link lost its target and emitted no zone hint.
        Bot.SpellZone[2] = Enemy.SpellZone[2] = null;
        last.Location = trap.Location = CardLocation.Grave;
        Bot.Graveyard.Add(last);
        Enemy.Graveyard.Add(trap);
        Check(_ai.OnSelectPlace(Sleepy, 1, 0x1f00u) == 0x400u,
            "a lost Imperm target leaves no lasting column restriction");
    }

    private enum KnightRecovery { Negated, Successful, SheepPresent, ThreeSlots, NoDark, PantherTargeted, UnrelatedLink }

    private void SleepyAfterKnight(KnightRecovery line)
    {
        // S_367190131 #63-71: Knight spends both effects. The second copy cannot summon itself.
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        var knight = Place(Knight, CardLocation.Hand);
        var duplicate = Place(Knight, CardLocation.Hand);
        var sleepy = Place(Sleepy, CardLocation.Hand);
        var spare = Place(Sleepy, CardLocation.Hand);
        var wizard = Place(Wizard, CardLocation.Hand);
        var dark = line == KnightRecovery.NoDark ? null : Place(Dark, CardLocation.Hand);
        var main = dark == null ? OpeningMenu(knight, duplicate, sleepy, spare)
            : OpeningMenu(knight, duplicate, sleepy, spare, dark);
        main.SummonableCards.Add(wizard);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == knight,
            "keep the unspent Knight starter ahead of Sleepy");
        Chain(knight, Knight * 16);
        var reveals = dark == null ? new[] { sleepy, spare, duplicate } : new[] { sleepy, spare, duplicate, dark };
        Check(Pick(HintMsg.Confirm, reveals) == (dark ?? duplicate), "show a legal card for the first Knight");
        Bot.Hand.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        knight.Sequence = 2;
        Bot.MonsterZone[2] = knight;
        SpecialSummon(knight);
        End();
        Check(_ai.OnSelectEffectYn(knight, Knight * 16 + 1), "attempt the field search before the interruption");
        Chain(knight, Knight * 16 + 1);
        if (line == KnightRecovery.Successful)
        {
            _duel.SolvingChainIndex = 1;
            var adds = _ai.OnSelectCard(new[] { Card(Robber), Card(Box) }, 1, 2, HintMsg.AddToHand, false);
            foreach (var add in adds) Place(add.Id, CardLocation.Hand);
            var discard = Pick(HintMsg.Discard, Bot.Hand.ToArray());
            Bot.Hand.Remove(discard);
            discard.Location = CardLocation.Grave;
            Bot.Graveyard.Add(discard);
        }
        else
        {
            OpposingTarget(10045474, knight);
            Check(_ai.OnSelectChain(new[] { sleepy, spare }, new[] { Sleepy * 16, Sleepy * 16 },
                new[] { false, false }, 0) == -1, "do not chain Sleepy to the pending interruption");
            _duel.NegatedChainIndexList.Add(1);
            Set(knight, "Disabled", 1);
        }
        End();
        if (line == KnightRecovery.SheepPresent) Token(0, Sheep);
        if (line == KnightRecovery.ThreeSlots) Place(Fisherman, CardLocation.MonsterZone);
        main = dark == null ? OpeningMenu(sleepy, spare) : OpeningMenu(sleepy, spare, dark);
        main.SummonableCards.Add(duplicate);
        main.SummonableCards.Add(wizard);
        wizard.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
        action = _ai.OnSelectIdleCmd(main);
        bool useSleepy = action.Action == MainPhaseAction.MainAction.Activate
            && main.ActivableCards[action.Index].IsCode(Sleepy);
        bool interruptDark = line == KnightRecovery.PantherTargeted || line == KnightRecovery.UnrelatedLink;
        Check(useSleepy == (line == KnightRecovery.Negated || interruptDark),
            "recover with Sleepy only on the disabled Knight line under " + line);
        if (!useSleepy) return;

        sleepy = main.ActivableCards[action.Index];
        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = sleepy;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 1, 4, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 3, "reserve the fourth free zone for Panther");
        Token(0, Sheep);
        Token(1, Sheep + 1);
        Token(3, Sheep + 2);
        Check(_ai.OnSelectYesNo(Sleepy * 16 + 2) && Pick(HintMsg.SpSummon, Card(Panther)).Id == Panther,
            "summon Panther while the opposing monster remains");
        var panther = Place(Panther, CardLocation.MonsterZone, 4);
        SpecialSummon(panther);
        End();
        Bot.SpellZone[0] = null;
        sleepy.Location = CardLocation.Grave;
        Bot.Graveyard.Add(sleepy);
        main = OpeningMenu(panther, dark);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == dark,
            "resolve Dark before Panther releases a Sheep or Queen consumes two");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "preserve the recovered board with Dark's search");
        if (interruptDark)
        {
            // pending24 #31: Imperm targets Panther above Dark. An unrelated link should leave all three Sheep.
            bool targeted = line == KnightRecovery.PantherTargeted;
            if (targeted) OpposingTarget(10045474, panther);
            else Chain(Card(23434538, CardLocation.Grave, 1)); // Maxx "C"
            int response = _ai.OnSelectChain(new[] { panther }, new[] { Panther * 16 }, new[] { false }, 0);
            Check(response == (targeted ? 0 : -1), targeted
                ? "chain Panther before Imperm disables it above Dark"
                : "keep Panther and all three Sheep through an unrelated response to Dark");
            if (targeted)
            {
                Chain(panther, Panther * 16);
                var release = Pick(HintMsg.Release, wizard, duplicate, knight,
                    Bot.MonsterZone[0], Bot.MonsterZone[1], Bot.MonsterZone[3]);
                Check(release.HasType(CardType.Token), "release one Sheep to open a zone for Panther");
                Bot.MonsterZone[release.Sequence] = null;
                Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1,
                    "choose Panther's summon above Imperm");
                _duel.SolvingChainIndex = 3;
                Check(Pick(HintMsg.SpSummon, duplicate, Card(Knight), Card(Rocket), Card(Fisherman), Card(Jinzo)).Id == Jinzo,
                    "recruit Jinzo after Knight has spent its search");
                SpecialSummon(Place(Jinzo, CardLocation.MonsterZone, release.Sequence));
                _duel.SolvingChainIndex = 2;
                Set(panther, "Disabled", 1);
                Check(Bot.GetMonsters().Count(c => c.HasType(CardType.Token)) == 2,
                    "keep two Sheep for Queen after the interruption");
            }
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Panther), Card(Magic)).Id == Magic,
            "find Last for the opposing Battle Phase after Knight is negated under " + line);
        End();
    }

    private enum ShifterLine { Active, Negated, Expired, NoDragon, NoLast, NoExceed, NoQueen, NoSheep, AntiSpell }

    private void DarkUnderShifter(ShifterLine line)
    {
        // S_758797560 #58. A redirected Deck cost leaves Rocket without its hand ignition.
        _duel.Turn = 1;
        _duel.Player = 1;
        _ai.OnNewTurn();
        _ai.OnNewPhase();
        Chain(Card(91800273, CardLocation.Grave, 1)); // Dimension Shifter
        End(line == ShifterLine.Negated);
        while (_duel.Turn < (line == ShifterLine.Expired ? 4 : 2))
        {
            _duel.Turn++;
            _duel.Player = 1 - _duel.Player;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == ShifterLine.NoExceed || line == ShifterLine.NoQueen)
        {
            int id = line == ShifterLine.NoExceed ? Exceed : Queen;
            foreach (var fusion in Bot.ExtraDeck.Where(c => c.Id == id).ToList()) Bot.ExtraDeck.Remove(fusion);
        }
        Place(69247929, CardLocation.MonsterZone, 0, 1); // Gene-Warped Warwolf
        var panther = Place(Panther, CardLocation.MonsterZone);
        var knight = Place(Knight, CardLocation.MonsterZone, 1);
        var sheep = line == ShifterLine.NoSheep ? null : Token(2, Sheep);
        var spare = Place(Panther, CardLocation.Hand);
        var deployment = Place(Deployment, CardLocation.Hand);
        Place(Box, CardLocation.Hand);
        var dragon = line == ShifterLine.NoDragon ? null : Place(RedEyes, CardLocation.Hand);
        Chain(knight, Knight * 16 + 1);
        End();
        var dark = Place(Dark, CardLocation.SpellZone);
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "preserve Knight and Panther under " + line);
        if (line == ShifterLine.AntiSpell) Chain(Place(AntiSpell, CardLocation.SpellZone, 0, 1));
        _duel.SolvingChainIndex = 1;
        var offers = new List<ClientCard> { Card(Rocket), Card(Panther), Card(Fisherman), Card(Knight) };
        if (line != ShifterLine.NoLast) offers.Add(Card(Magic));
        var pick = Pick(HintMsg.AddToHand, offers.ToArray());
        Check(pick.Id == (line == ShifterLine.Active ? Magic : Rocket),
            "take Last over Rocket only with a live banishment effect and both Fusion routes under " + line);
        End();
        if (line != ShifterLine.Active) return;

        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Removed;
        Bot.Banished.Add(dark);
        var last = Place(Magic, CardLocation.Hand);
        var main = OpeningMenu(deployment, last);
        main.SummonableCards.Add(spare);
        var queen = Bot.ExtraDeck.First(c => c.Id == Queen);
        main.SpecialSummonableCards.Add(queen);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == last,
            "use the real Red-Eyes for Last before Deployment, normal Panther or contact Queen");
        Bot.Hand.Remove(last);
        last.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = last;
        Chain(last, Magic * 16);
        _duel.SolvingChainIndex = 1;
        var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.SpSummon, queen, exceed) == exceed
            && Pick(HintMsg.FusionMaterial, spare, panther, knight, dragon) == dragon
            && Pick(HintMsg.FusionMaterial, spare, panther, knight) == knight
            && Bot.MonsterZone[0] == panther && Bot.MonsterZone[2] == sheep,
            "use Red-Eyes and the spent Knight for Exceed, leaving Panther and Sheep for Queen");
        End();
    }

    private enum PantherContact { Free, Threat, NoSummon, NoQueen, NoContactOffer, ActiveKnight }

    private void ContactAfterDisabledKnight(PantherContact line)
    {
        // S_758797566 #60. Knight is on the field. Only Panther and Last remain in hand.
        var knight = Place(Knight, CardLocation.Hand);
        var panther = Place(Panther, CardLocation.Hand);
        var last = Place(Magic, CardLocation.Hand);
        Chain(knight, Knight * 16);
        Check(Pick(HintMsg.Confirm, last, panther) == panther, "reveal Panther for Knight before the interruption");
        Bot.Hand.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        knight.Sequence = 2;
        Bot.MonsterZone[2] = knight;
        SpecialSummon(knight);
        End();
        Chain(knight, Knight * 16 + 1);
        if (line == PantherContact.ActiveKnight)
            Chain(Card(14558127, CardLocation.Grave, 1)); // Ash negates only the search.
        else
        {
            OpposingTarget(10045474, knight);
            Set(knight, "Disabled", 1);
        }
        _duel.NegatedChainIndexList.Add(1);
        End();
        if (line == PantherContact.NoQueen)
            foreach (var fusion in Bot.ExtraDeck.Where(c => c.Id == Queen).ToList()) Bot.ExtraDeck.Remove(fusion);
        var main = line == PantherContact.NoQueen ? OpeningMenu() : OpeningMenu(last);
        if (line != PantherContact.NoSummon) main.SummonableCards.Add(panther);
        var action = _ai.OnSelectIdleCmd(main);
        if (line == PantherContact.NoSummon || line == PantherContact.ActiveKnight)
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == last,
                "preserve the existing Last Fusion under " + line);
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == panther,
            "normal summon Panther alongside the disabled Knight under " + line);
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = panther;
        NormalSummon(panther);
        if (line == PantherContact.NoQueen)
        {
            Check(_ai.OnSelectChain(new[] { panther }, new[] { Panther * 16 }, new[] { false }, 0) == 0,
                "recruit normally when Queen is exhausted and Last has no Fusion target");
            return;
        }
        var cards = new[] { panther, last };
        var effects = new[] { Panther * 16, Magic * 16 };
        var optional = new[] { false, false };
        if (line == PantherContact.Threat)
        {
            OpposingTarget(4178474, knight); // Raigeki Break
            Check(_ai.OnSelectChain(cards, effects, optional, 0) == 1,
                "use Last to rescue the targeted Knight before removal");
            return;
        }
        Check(_ai.OnSelectChain(cards, effects, optional, 0) == -1,
            "wait for the actual contact menu before releasing the only partner");
        main = OpeningMenu(panther, last);
        if (line == PantherContact.NoContactOffer)
        {
            action = _ai.OnSelectIdleCmd(main);
            Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == panther,
                "let Panther recruit if contact Queen is not offered");
            return;
        }
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon
            && Pick(HintMsg.FusionMaterial, panther, knight) == knight
            && Pick(HintMsg.FusionMaterial, panther) == panther && Bot.Hand.Contains(last),
            "contact Queen with Knight and Panther while retaining Last for battle");
        _ai.CleanSelectMaterials();
    }

    private enum HandKnightRoll { Empty, DisabledQueen, Fresh, NextTurn, NoFodder, NormalSpent, NoPanther, RocketLive }

    private void RollAfterHandKnight(HandKnightRoll line)
    {
        // S_758797530 #28-62. Knight's hand ignition failed, then Last used it with Rocket for Queen.
        var knight = Place(Knight, CardLocation.Hand);
        var rocket = Place(Rocket, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand);
        if (line != HandKnightRoll.Fresh)
        {
            Chain(knight, Knight * 16);
            Check(Pick(HintMsg.Confirm, magic, rocket) == rocket, "reveal Rocket before the hand summon fails");
            End(true);
        }
        if (line != HandKnightRoll.RocketLive)
        {
            Chain(rocket, Rocket * 16);
            Place(Robber, CardLocation.Grave);
            Bot.Hand.Remove(rocket);
            rocket.Location = CardLocation.MonsterZone;
            Bot.MonsterZone[0] = rocket;
            SpecialSummon(rocket);
            End();
        }
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = magic;
        Chain(magic, Magic * 16);
        Bot.MonsterZone[0] = null;
        Bot.Hand.Remove(rocket);
        Bot.Hand.Remove(knight);
        rocket.Location = knight.Location = CardLocation.Grave;
        Bot.Graveyard.Add(rocket);
        Bot.Graveyard.Add(knight);
        var queen = Place(Queen, CardLocation.MonsterZone);
        SpecialSummon(queen);
        End();
        Bot.SpellZone[0] = null;
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        Set(queen, "Disabled", 1);
        if (line != HandKnightRoll.DisabledQueen)
        {
            Bot.MonsterZone[0] = null;
            queen.Location = CardLocation.Grave;
            Bot.Graveyard.Add(queen);
            _ai.OnMove(queen, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        var jinzo = line == HandKnightRoll.NoFodder ? null : Place(Jinzo, CardLocation.Hand);
        var wizard = line == HandKnightRoll.NoFodder ? null : Place(Wizard, CardLocation.Hand);
        if (line == HandKnightRoll.NormalSpent || line == HandKnightRoll.NextTurn)
        {
            var used = Place(Wizard, CardLocation.MonsterZone);
            NormalSummon(used);
            Bot.MonsterZone[0] = null;
            used.Location = CardLocation.Grave;
            Bot.Graveyard.Add(used);
            _ai.OnMove(used, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        if (line == HandKnightRoll.NextTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == HandKnightRoll.NoPanther || line == HandKnightRoll.RocketLive)
            while (Bot.HasInDeck(Panther)) Place(Panther, CardLocation.Grave);
        Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line == HandKnightRoll.DisabledQueen) Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        Check(_ai.OnSelectEffectYn(magic, Magic * 16 + 1), "offer the spent Last roll under " + line);
        BanishMagic(magic);
        _duel.SolvingChainIndex = 1;
        var offers = new List<ClientCard>();
        foreach (int id in new[] { Panther, Fisherman, Rocket, Knight, RedEyes, Jinzo })
            for (int i = 0; i < Bot.GetCardCountInDeck(id); i++) offers.Add(Card(id));
        bool extend = line == HandKnightRoll.Empty || line == HandKnightRoll.DisabledQueen;
        bool fresh = line == HandKnightRoll.Fresh || line == HandKnightRoll.NextTurn;
        int expected = extend ? Panther : fresh ? Knight : line == HandKnightRoll.RocketLive ? Rocket : Fisherman;
        Check(Pick(HintMsg.AddToHand, offers.ToArray()).Id == expected,
            "respect the hand summon, remaining normal and live tributes after Last under " + line);
        End();
        if (!extend) return;

        var panther = Place(Panther, CardLocation.Hand);
        var main = OpeningMenu();
        main.SummonableCards.Add(wizard);
        main.SummonableCards.Add(panther);
        panther.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == panther,
            "normal summon the searched Panther before risking Wizard under " + line);
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        panther.Sequence = 1;
        Bot.MonsterZone[1] = panther;
        NormalSummon(panther);
        Check(_ai.OnSelectEffectYn(panther, Panther * 16), "use Panther after the normal summon");
        Chain(panther, Panther * 16);
        var costs = line == HandKnightRoll.DisabledQueen ? new[] { queen, jinzo, wizard } : new[] { jinzo, wizard };
        Check(Pick(HintMsg.Release, costs) == wizard, "release the hand Wizard for Panther");
        Bot.Hand.Remove(wizard);
        wizard.Location = CardLocation.Grave;
        Bot.Graveyard.Add(wizard);
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1,
            "choose the summon mode after paying Panther's tribute");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Fisherman), jinzo, Card(Rocket), Card(Knight)).Id == Knight,
            "recruit a fresh Knight from deck while its field effect is live");
        var recruited = Place(Knight, CardLocation.MonsterZone, 2);
        SpecialSummon(recruited);
        End();
        Check(_ai.OnSelectEffectYn(recruited, Knight * 16 + 1),
            "the spent hand effect does not consume Knight's field search");
    }

    private enum LostKnight { Live, Fresh, NoEnemy, NoDeployment, NoDragon, NoQueen, NoExceed, NoDice, NoSleepy, NoLast, BlockedSleepy, AntiSpell }

    private void DarkAfterLostKnight(LostKnight line)
    {
        // S_758797529 #20-29. Knight revealed Panther but was banished before it could summon itself.
        var panther = Place(Panther, CardLocation.Hand);
        var wizard = Place(Wizard, CardLocation.Hand);
        var deployment = line == LostKnight.NoDeployment ? null : Place(Deployment, CardLocation.Hand);
        Place(24224830, CardLocation.Hand);
        var dark = Place(Dark, CardLocation.Hand);
        if (line != LostKnight.NoEnemy) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line != LostKnight.Fresh)
        {
            var knight = Place(Knight, CardLocation.Hand);
            Chain(knight, Knight * 16);
            Check(Pick(HintMsg.Confirm, panther, dark) == panther, "reveal Panther before Knight is banished");
            Bot.Hand.Remove(knight);
            knight.Location = CardLocation.Removed;
            Bot.Banished.Add(knight);
            _ai.OnMove(knight, 0, (int)CardLocation.Hand, 0, (int)CardLocation.Removed);
            End();
        }
        if (line == LostKnight.NoExceed || line == LostKnight.NoQueen)
        {
            int id = line == LostKnight.NoExceed ? Exceed : Queen;
            foreach (var fusion in Bot.ExtraDeck.Where(c => c.Id == id).ToList()) Bot.ExtraDeck.Remove(fusion);
        }
        if (line == LostKnight.NoDragon) Place(RedEyes, CardLocation.Grave);
        if (line == LostKnight.NoDice || line == LostKnight.NoLast || line == LostKnight.NoSleepy)
        {
            int id = line == LostKnight.NoDice ? Dice : line == LostKnight.NoLast ? Magic : Sleepy;
            while (Bot.HasInDeck(id)) Place(id, CardLocation.Grave);
        }
        if (line == LostKnight.BlockedSleepy)
        {
            Chain(Card(65681983, CardLocation.SpellZone, 1)); // Crossout Designator
            _duel.SolvingChainIndex = 1;
            var banished = Card(Sleepy, CardLocation.Removed, 1);
            Enemy.Banished.Add(banished);
            _ai.OnMove(banished, 1, (int)CardLocation.Deck, 1, (int)CardLocation.Removed);
            End();
        }
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        if (line == LostKnight.AntiSpell) Chain(Place(AntiSpell, CardLocation.SpellZone, 0, 1));
        _duel.SolvingChainIndex = 1;
        var offers = new List<ClientCard>();
        foreach (int id in new[] { Robber, Box, Magic, Dice, Sleepy, Panther, Fisherman, Rocket, Knight, Jinzo })
            for (int i = 0; i < Bot.GetCardCountInDeck(id); i++) offers.Add(Card(id));
        bool direct = line == LostKnight.NoQueen || line == LostKnight.NoDice
            || line == LostKnight.NoSleepy || line == LostKnight.BlockedSleepy;
        int expected = line == LostKnight.Fresh || line == LostKnight.NoEnemy ? Knight
            : line == LostKnight.Live ? Sleepy : direct ? Magic : Rocket;
        Check(Pick(HintMsg.AddToHand, offers.ToArray()).Id == expected,
            "select a live starter from Dark after the hand summon under " + line);
        End();
        if (line != LostKnight.Live && line != LostKnight.NoEnemy && line != LostKnight.NoSleepy) return;
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        var added = Place(expected, CardLocation.Hand);
        var main = line == LostKnight.Live ? OpeningMenu(deployment, added) : OpeningMenu(deployment);
        main.SummonableCards.Add(wizard);
        main.SummonableCards.Add(panther);
        panther.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = 1;
        var action = _ai.OnSelectIdleCmd(main);
        if (line == LostKnight.NoEnemy)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == panther,
                "preserve the empty-board Panther normal with the searched Knight still in hand");
            return;
        }
        Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index] == (direct ? deployment : added),
            direct ? "deploy Red-Eyes with Last and Panther in hand" : "play Sleepy before Deployment or normal Wizard");
        if (direct) return;

        Bot.Hand.Remove(added);
        added.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = added;
        Chain(added, Sleepy * 16);
        _duel.SolvingChainIndex = 1;
        var numbers = new[] { 1, 4, 3, 2, 1 };
        Check(numbers[_ai.OnAnnounceNumber(numbers)] == 3, "use three Sheep while preserving a zone for Deployment");
        var tribute = Token(0, Sheep);
        var first = Token(2, Sheep + 1);
        var second = Token(3, Sheep + 2);
        Check(_ai.OnSelectYesNo(Sleepy * 16 + 2) && Pick(HintMsg.SpSummon, Card(Panther)).Id == Panther,
            "summon Panther from the deck despite another copy in hand");
        var field = Place(Panther, CardLocation.MonsterZone, 4);
        SpecialSummon(field);
        End();
        Bot.SpellZone[0] = null;
        added.Location = CardLocation.Grave;
        Bot.Graveyard.Add(added);
        Check(_ai.OnSelectEffectYn(field, Panther * 16), "start Panther with the field search still available");
        Chain(field, Panther * 16);
        Check(Pick(HintMsg.Release, wizard, panther, tribute, first, second) == tribute, "release one Sheep for Knight");
        Bot.MonsterZone[0] = null;
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1, "choose Panther's summon");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.SpSummon, Card(Rocket), Card(Fisherman), Card(Knight)).Id == Knight, "recruit the next Knight");
        var recruited = Place(Knight, CardLocation.MonsterZone);
        SpecialSummon(recruited);
        End();
        Chain(recruited, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Robber), Card(Box), Card(Magic), Card(Dice) }, 1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Any(c => c.Id == Magic) && pair.Any(c => c.Id == Dice),
            "take Last and Dice after Dark has searched Sleepy");
        var last = Place(Magic, CardLocation.Hand);
        var dice = Place(Dice, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == dice, "discard Dice without losing either Fusion card");
        Bot.Hand.Remove(dice);
        dice.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dice);
        End();
        OpeningMenu().SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        SupplyRedEyes(deployment, last);
        Check(Bot.MonsterZone[2] == first && Bot.MonsterZone[3] == second && Bot.HasInExtra(Queen),
            "keep two Sheep for Queen after Deployment supplies Red-Eyes");
    }

    private enum BattleContact
    {
        Live, Main1, MissingLast, HiddenLast, NoQueen, NoExceed, NoDragon, NoJinzo,
        FreshRocket, EnemyMonster, SpellLock, LockOnQueen, SpentQueen, PriorTurnQueen, CanceledQueen, EnemyQueen
    }

    private void EarlierBattleQueen(BattleContact line)
    {
        int player = line == BattleContact.EnemyQueen ? 1 : 0;
        var field = _duel.Fields[player];
        var queen = Place(Queen, CardLocation.MonsterZone, 3, player);
        queen.LastLocation = CardLocation.Extra;
        _ai.OnMove(queen, player, (int)CardLocation.Extra, player, (int)CardLocation.MonsterZone);
        if (line == BattleContact.CanceledQueen)
        {
            // A negated contact attempt never receives OnSpSummoned.
            _duel.LastSummonedCards.Clear();
            _duel.SummoningCards.Add(queen);
            _duel.LastSummonPlayer = player;
            _ai.OnSpSummoning();
            _duel.SummoningCards.Clear();
        }
        else SpecialSummon(queen);
        field.MonsterZone[queen.Sequence] = null;
        queen.LastLocation = CardLocation.MonsterZone;
        queen.Location = CardLocation.Removed;
        queen.IsSpecialSummoned = false;
        field.Banished.Add(queen);
        _ai.OnMove(queen, player, (int)CardLocation.MonsterZone, player, (int)CardLocation.Removed);
        if (line == BattleContact.PriorTurnQueen)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
    }

    private void ContactAfterRocketBattle(BattleContact line)
    {
        // S_758797556 #75. Rocket attacked and found Fisherman. The phase change clears Attacked.
        bool earlierQueen = line == BattleContact.SpentQueen || line == BattleContact.PriorTurnQueen
            || line == BattleContact.CanceledQueen || line == BattleContact.EnemyQueen;
        if (earlierQueen) EarlierBattleQueen(line);
        bool spent = line != BattleContact.FreshRocket;
        var rocket = Place(Rocket, spent ? CardLocation.Hand : CardLocation.MonsterZone);
        if (spent) Chain(rocket, Rocket * 16);
        bool rolled = line != BattleContact.MissingLast && line != BattleContact.HiddenLast;
        var sleepy = Place(Sleepy, CardLocation.Grave);
        var magic = rolled ? Place(Magic, CardLocation.Grave) : null;
        if (spent)
        {
            Bot.Hand.Remove(rocket);
            rocket.Location = CardLocation.MonsterZone;
            Bot.MonsterZone[0] = rocket;
            SpecialSummon(rocket);
            End();
        }
        if (rolled)
        {
            BanishMagic(magic);
            End(); // Low roll, no add.
        }
        if (line == BattleContact.HiddenLast)
        {
            var hidden = Place(Magic, CardLocation.Removed);
            hidden.Position = (int)CardPosition.FaceDownDefence;
            Bot.Banished.Add(hidden);
        }
        var dragon = line == BattleContact.NoDragon ? null : Place(RedEyes, CardLocation.Hand);
        var jinzo = line == BattleContact.NoJinzo ? null : Place(Jinzo, CardLocation.Hand);
        var fish = Place(Fisherman, CardLocation.Hand);
        Place(24224830, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (line == BattleContact.EnemyMonster) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line == BattleContact.SpellLock) Place(AntiSpell, CardLocation.SpellZone, 0, 1);
        if (line == BattleContact.NoQueen || line == BattleContact.NoExceed)
        {
            int id = line == BattleContact.NoQueen ? Queen : Exceed;
            foreach (var fusion in Bot.ExtraDeck.Where(c => c.Id == id).ToList()) Bot.ExtraDeck.Remove(fusion);
        }
        _duel.Phase = line == BattleContact.Main1 ? DuelPhase.Main1 : DuelPhase.Main2;
        _ai.OnNewPhase();
        var main = OpeningMenu();
        main.CanBattlePhase = line == BattleContact.Main1;
        main.SummonableCards.Add(fish);
        if (earlierQueen)
        {
            main.MonsterSetableCards.Add(fish);
            var expected = line == BattleContact.SpentQueen ? MainPhaseAction.MainAction.ToEndPhase
                : MainPhaseAction.MainAction.Summon;
            Check(Bot.ExtraDeck.Count(c => c.Id == Queen) == (line == BattleContact.EnemyQueen ? 3 : 2)
                && _ai.OnSelectIdleCmd(main).Action == expected && !_ai.HaveSelectedCards(),
                "reserve Fisherman only after our successful Queen summon this turn for " + line);
            return;
        }
        bool recover = line == BattleContact.Live || line == BattleContact.LockOnQueen;
        Check((_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon) == recover,
            "normal summon Fisherman only with a live post-battle Last recovery for " + line);
        if (!recover) return;

        Bot.Hand.Remove(fish);
        fish.Location = CardLocation.MonsterZone;
        fish.Sequence = 1;
        Bot.MonsterZone[1] = fish;
        NormalSummon(fish);
        main = OpeningMenu();
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon
            && Pick(HintMsg.FusionMaterial, rocket, fish) == fish && Pick(HintMsg.FusionMaterial, rocket) == rocket,
            "contact Queen with Fisherman and spent Rocket after battle");
        _ai.CleanSelectMaterials();
        foreach (var material in new[] { fish, rocket })
        {
            Bot.MonsterZone[material.Sequence] = null;
            material.Location = CardLocation.Grave;
            Bot.Graveyard.Add(material);
            _ai.OnMove(material, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        var queen = Place(Queen, CardLocation.MonsterZone);
        queen.LastLocation = CardLocation.Extra;
        _ai.OnMove(queen, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        SpecialSummon(queen);
        Chain(queen, Queen * 16);
        if (line == BattleContact.LockOnQueen) Chain(Place(AntiSpell, CardLocation.SpellZone, 0, 1));
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { rocket, sleepy, fish, magic }, 1, 2, HintMsg.AddToHand, false);
        if (line == BattleContact.LockOnQueen)
        {
            Check(pair.Contains(rocket) && pair.Contains(magic), "keep ordinary Queen recovery after Anti-Spell resolves above it");
            End();
            return;
        }
        Check(pair.Count == 2 && pair.Contains(magic) && pair.Contains(fish),
            "recover face-up banished Last and Fisherman over spent Rocket and Sleepy");
        foreach (var card in pair)
        {
            Bot.Graveyard.Remove(card);
            Bot.Banished.Remove(card);
            card.Location = CardLocation.Hand;
            Bot.Hand.Add(card);
        }
        End();
        Check(_ai.OnSelectIdleCmd(OpeningMenu(magic)).Action == MainPhaseAction.MainAction.Activate,
            "use recovered Last for Exceed in Main Phase 2");
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        magic.Sequence = 1;
        Bot.SpellZone[1] = magic;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = 1;
        var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
        Check(Pick(HintMsg.SpSummon, exceed) == exceed
            && Pick(HintMsg.FusionMaterial, fish, queen, jinzo, dragon) == dragon
            && Pick(HintMsg.FusionMaterial, fish, queen, jinzo) == jinzo,
            "fuse Red-Eyes with Jinzo for Exceed and keep Fisherman for their turn");
        End();
    }

    private void FishermanTarget(ClientCard fish, ClientCard expected, string line, params ClientCard[] offers)
    {
        Check(_ai.OnSelectEffectYn(fish, Fisherman * 16 + 1), "accept Fisherman's field trigger on " + line);
        Chain(fish, Fisherman * 16 + 1);
        // The script targets one monster at activation, before any link resolves.
        var pick = Pick(HintMsg.Destroy, offers);
        Check(offers.Contains(pick) && (expected == null || pick == expected) && !_ai.HaveSelectedCards(),
            "choose the offered Fisherman target on " + line);
        _duel.CurrentChainInfo.Last().Targets.Add(pick);
        _duel.ChainTargets.Add(pick);
    }

    private enum FishermanOpening
    {
        Reflected, Defence, MissingPain, Ordinary, DisabledPain, CoveredPain, UnknownSet,
        NoBattle, Main2, OwnMonster, HandPartner, Duster
    }

    private void FishermanUnderPain(FishermanOpening line)
    {
        // Turn two, apain42 #9. The host still offers End until Fisherman is summoned.
        var fisherman = Place(Fisherman, CardLocation.Hand);
        Place(Dice, CardLocation.Hand, 1);
        Place(Dice, CardLocation.Hand, 2);
        Place(24224830, CardLocation.Hand, 3);
        Place(Box, CardLocation.Hand, 4);
        Place(line == FishermanOpening.HandPartner ? RedEyes :
            line == FishermanOpening.Duster ? Duster : Box, CardLocation.Hand, 5);
        var foe = Place(line == FishermanOpening.Ordinary ? Rocket : 80453041, CardLocation.MonsterZone, 2, 1);
        if (line == FishermanOpening.Defence) foe.Position = (int)CardPosition.FaceUpDefence;
        if (line != FishermanOpening.MissingPain)
        {
            var pain = Place(line == FishermanOpening.UnknownSet ? 0 : 65261141, CardLocation.SpellZone, 2, 1);
            pain.Position = (int)(line == FishermanOpening.CoveredPain || line == FishermanOpening.UnknownSet
                ? CardPosition.FaceDown : CardPosition.FaceUp);
            if (line == FishermanOpening.DisabledPain) Set(pain, "Disabled", 1);
        }
        if (line == FishermanOpening.OwnMonster)
            Place(RedEyes, CardLocation.MonsterZone).Position = (int)CardPosition.FaceUpDefence;
        if (line == FishermanOpening.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }

        var main = RocketMenu(Bot.Hand.Where(c => c.IsCode(Dice, Duster)), fisherman);
        main.CanBattlePhase = line != FishermanOpening.NoBattle && line != FishermanOpening.Main2;
        if (line == FishermanOpening.Duster) main.ActivableDescs[2] = 0;
        var action = _ai.OnSelectIdleCmd(main);
        if (line == FishermanOpening.Duster)
        {
            Check(action.Action == MainPhaseAction.MainAction.Activate && main.ActivableCards[action.Index].IsCode(Duster),
                "remove Nightmare Pain with the offered Duster first");
            return;
        }
        if (line != FishermanOpening.Reflected)
        {
            Check(action.Action == MainPhaseAction.MainAction.Summon && main.SummonableCards[action.Index] == fisherman,
                "preserve Fisherman's normal summon under " + line);
            return;
        }

        Check(action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index].IsCode(Box),
            "set Box before exposing a lone Fisherman to Nightmare Pain and attack-position Phantom");
        int slot = 0;
        while (action.Action == MainPhaseAction.MainAction.SetSpell && slot < 5)
        {
            var set = main.SpellSetableCards[action.Index];
            Bot.Hand.Remove(set);
            set.Location = CardLocation.SpellZone;
            set.Position = (int)CardPosition.FaceDown;
            set.Sequence = slot;
            Bot.SpellZone[slot++] = set;
            main = RocketMenu(Bot.Hand.Where(c => c.IsCode(Dice)), fisherman);
            action = _ai.OnSelectIdleCmd(main);
        }
        Check(action.Action == MainPhaseAction.MainAction.ToEndPhase && Bot.Hand.Contains(fisherman),
            "keep Fisherman through the remaining sets and end before the forced attack");
    }

    private enum PhantomAttack
    {
        Native, Reversed, PreferAttack, PreferDefence, DefenceTie,
        NoPain, DisabledPain, CoveredPain, Optional, OnlyAttack, OnlyDefence,
        DisabledAttack, DisabledDefence, BothAttack, HigherDefence, AttackTie, Piercing, NoPreference
    }

    private void AttackUnderPain(PhantomAttack line)
    {
        // twin43 #32. Hint 549 identifies the two copies by their opposing monster slots.
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        var fisherman = Place(Fisherman, CardLocation.MonsterZone, 2);
        Set(fisherman, "Attack", 6450);
        Set(fisherman, "Defense", 6200);
        Covered(Box, 1);
        Covered(Box, 2);
        Covered(24224830, 3);
        Place(Dice, CardLocation.Grave);
        Place(Dice, CardLocation.Grave, 1);
        var defence = Place(80453041, CardLocation.MonsterZone, 1, 1);
        var attack = Place(80453041, CardLocation.MonsterZone, 2, 1);
        if (line != PhantomAttack.BothAttack) defence.Position = (int)CardPosition.FaceUpDefence;
        if (line == PhantomAttack.DisabledAttack) Set(attack, "Disabled", 1);
        if (line == PhantomAttack.DisabledDefence) Set(defence, "Disabled", 1);
        if (line == PhantomAttack.DefenceTie) Set(defence, "Defense", fisherman.Attack);
        if (line == PhantomAttack.HigherDefence) Set(defence, "Defense", fisherman.Attack + 1);
        if (line == PhantomAttack.AttackTie) Set(attack, "Attack", fisherman.Attack);
        if (line != PhantomAttack.NoPain)
        {
            var pain = Place(65261141, CardLocation.SpellZone, 2, 1);
            pain.Position = (int)(line == PhantomAttack.CoveredPain ? CardPosition.FaceDown : CardPosition.FaceUp);
            if (line == PhantomAttack.DisabledPain) Set(pain, "Disabled", 1);
        }

        if (line == PhantomAttack.Piercing)
        {
            Place(61127349, CardLocation.SpellZone, 0, 1).SetEquipTarget(fisherman); // Big Bang Shot
            Set(fisherman, "Attack", 6850);
        }
        var offered = line == PhantomAttack.Reversed ? new[] { attack, defence } : new[] { defence, attack };
        if (line == PhantomAttack.OnlyAttack) offered = new[] { attack };
        if (line == PhantomAttack.OnlyDefence) offered = new[] { defence };
        if (line == PhantomAttack.NoPreference)
        {
            Check(_ai.Executor.OnSelectLegalAttackTarget(fisherman, null, offered, false) == null,
                "do not replace a missing preferred defender under Pain");
            return;
        }
        if (line == PhantomAttack.Native)
        {
            var battle = _duel.BattlePhase = new BattlePhase();
            battle.AttackableCards.Add(fisherman);
            var action = _ai.OnSelectBattleCmd(battle);
            Check(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index == 0,
                "declare the required attack with Fisherman before the legal target prompt");
        }
        else
            _ai.Attack(fisherman, line == PhantomAttack.PreferDefence ? defence : attack);

        var picked = _ai.OnSelectCard(offered, 1, 1, HintMsg.AttackTarget, line == PhantomAttack.Optional);
        bool safe = line == PhantomAttack.Native || line == PhantomAttack.Reversed || line == PhantomAttack.PreferAttack
            || line == PhantomAttack.PreferDefence || line == PhantomAttack.DefenceTie || line == PhantomAttack.OnlyDefence;
        Check(picked.Count == 1 && picked[0] == (safe ? defence : attack),
            "respect the legal Phantom offer and choose slot " + (safe ? 1 : 2) + " under " + line);
    }

    private void BattleFishermanTarget(bool knight, bool reverse)
    {
        // double37 #124 and double36 #106. Exceed and Rocket are active.
        OpponentDraw();
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        if (!knight) Place(Exceed, CardLocation.MonsterZone, 1);
        Place(Queen, CardLocation.MonsterZone, 2);
        var fish = Place(Fisherman, CardLocation.MonsterZone, knight ? 1 : 3);
        var boss = Place(17242023, CardLocation.MonsterZone, 2, 1);
        var rocket = Place(Rocket, CardLocation.MonsterZone, 3, 1);
        var target = Place(knight ? Knight : Panther, CardLocation.MonsterZone, knight ? 4 : 0, 1);
        var offers = knight ? new[] { boss, rocket, target } : new[] { target, boss, rocket };
        if (reverse) Array.Reverse(offers);
        FishermanTarget(fish, target, target.Name + (reverse ? " in reverse order" : " in battle"), offers);
    }

    private enum FishermanBoard
    {
        Small, Big, OnlyProtected, DisabledExceed, DisabledRocket, Ordinary, Hidden, Known, Rockets, Return
    }

    private void FishermanTargetControl(FishermanBoard line)
    {
        if (line == FishermanBoard.Small || line == FishermanBoard.Big || line == FishermanBoard.OnlyProtected)
        {
            // fsmall39 and fbig39 #23, fonly39 #22. Use the actual Main Phase 1 menus.
            var ours = Place(Fisherman, CardLocation.MonsterZone, 1);
            Place(Exceed, CardLocation.MonsterZone, 2);
            int id = line == FishermanBoard.Small ? Wizard : line == FishermanBoard.Big ? Fisherman : Rocket;
            var target = Place(id, CardLocation.MonsterZone, 1, 1);
            var other = Place(id == Rocket ? Exceed : Rocket, CardLocation.MonsterZone, 2, 1);
            FishermanTarget(ours, id == Rocket ? other : target, line.ToString(), target, other);
            return;
        }

        OpponentDraw();
        var fish = Place(Fisherman, CardLocation.MonsterZone, 2);
        var first = Place(line == FishermanBoard.Rockets || line == FishermanBoard.Return ? Rocket
            : line == FishermanBoard.Ordinary ? BlueEyes : Exceed, CardLocation.MonsterZone, 1, 1);
        var second = Place(line == FishermanBoard.Ordinary || line == FishermanBoard.DisabledExceed
            ? Panther : Rocket, CardLocation.MonsterZone, 2, 1);
        if (line == FishermanBoard.DisabledExceed) Set(first, "Disabled", 1);
        if (line == FishermanBoard.DisabledRocket) Set(second, "Disabled", 1);
        if (line == FishermanBoard.Hidden || line == FishermanBoard.Known)
        {
            var unknown = Place(0, CardLocation.MonsterZone, 3, 1);
            if (line == FishermanBoard.Hidden)
                FishermanTarget(fish, unknown, "covered monster beside two protected monsters", first, second, unknown);
            else
            {
                var weak = Place(Wizard, CardLocation.MonsterZone, 4, 1);
                FishermanTarget(fish, weak, "vulnerable face-up monster beside a covered one", unknown, first, weak, second);
            }
            return;
        }
        if (line == FishermanBoard.DisabledRocket)
        {
            var wizard = Place(Wizard, CardLocation.MonsterZone, 0, 1);
            FishermanTarget(fish, second, "disabled Rocket ahead of Wizard", first, wizard, second);
            return;
        }
        if (line == FishermanBoard.Rockets || line == FishermanBoard.Return)
        {
            // aimY37 #53. Both targets resist destruction. The End Phase return
            // still registers on resolution while Fisherman remains related.
            var knight = line == FishermanBoard.Return ? Place(Knight, CardLocation.MonsterZone) : null;
            var magic = line == FishermanBoard.Return ? Covered(Magic, 1) : null;
            FishermanTarget(fish, null, "two protected Rockets", first, second);
            End();
            if (magic == null) return;
            _duel.Phase = DuelPhase.BattleStart;
            _ai.OnNewPhase();
            Check(_ai.OnSelectEffectYn(magic, Magic * 16), "use Last after Fisherman resolved against a protected Rocket");
            magic.Position = (int)CardPosition.FaceUp;
            Chain(magic, Magic * 16);
            _duel.SolvingChainIndex = 1;
            var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
            Check(Pick(HintMsg.SpSummon, Bot.ExtraDeck.First(c => c.Id == Queen), exceed) == exceed
                && Pick(HintMsg.FusionMaterial, fish, knight, first, second).Controller == 1
                && Pick(HintMsg.FusionMaterial, fish, knight) == knight,
                "preserve the returning Fisherman over the equally costly Knight");
            return;
        }
        FishermanTarget(fish, first, line.ToString(), second, first);
    }

    private ClientCard FishermanRemoval(bool negated)
    {
        var fisherman = Place(Fisherman, CardLocation.MonsterZone, 3);
        var target = Place(92990170, CardLocation.MonsterZone, 0, 1); // Alditia
        Check(_ai.OnSelectEffectYn(fisherman, Fisherman * 16 + 1), "use Fisherman's field trigger on Alditia");
        Chain(fisherman, Fisherman * 16 + 1);
        Check(Pick(HintMsg.Destroy, target) == target, "select the offered opposing monster");
        _duel.CurrentChainInfo.Last().Targets.Add(target);
        _duel.ChainTargets.Add(target);
        End(negated);
        Enemy.MonsterZone[0] = null;
        target.Location = negated ? CardLocation.Extra : CardLocation.Grave;
        if (negated) Enemy.ExtraDeck.Add(target); // Alditia can leave for the Extra Deck on its own.
        else Enemy.Graveyard.Add(target);
        return fisherman;
    }

    private enum PhantomRecruit
    {
        Native, Reversed, Hand, HandEffect, NewTurn, NoPain, DisabledPain, Defence, Ordinary,
        DisabledPhantom, SecondMonster, NoBattle, Main2, Missing, Disabled, Spent, Negated,
        CalledBy, Crossout, BeforeResolution, Optional
    }

    private void PantherUnderPain(PhantomRecruit line)
    {
        // openP44 #12-16. The Fisherman released at activation is not the copy in the Deck offer.
        bool spent = line == PhantomRecruit.Spent || line == PhantomRecruit.Negated || line == PhantomRecruit.NewTurn;
        var first = Place(Dice, CardLocation.Hand);
        var left = Place(Magic, CardLocation.Hand, 1);
        var right = Place(Magic, CardLocation.Hand, 2);
        var cost = spent ? FishermanRemoval(line != PhantomRecruit.Spent) : Place(Fisherman, CardLocation.Hand, 3);
        var last = Place(line == PhantomRecruit.Hand ? Fisherman : Dice, CardLocation.Hand, Bot.Hand.Count);
        if (line == PhantomRecruit.NewTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        if (line == PhantomRecruit.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }
        var target = Place(line == PhantomRecruit.Ordinary ? Rocket : 80453041, CardLocation.MonsterZone, 2, 1);
        if (line == PhantomRecruit.Defence) target.Position = (int)CardPosition.FaceUpDefence;
        if (line == PhantomRecruit.DisabledPhantom) Set(target, "Disabled", 1);
        if (line == PhantomRecruit.SecondMonster) Place(BlueEyes, CardLocation.MonsterZone, 1, 1);
        if (line != PhantomRecruit.NoPain)
        {
            var pain = Place(65261141, CardLocation.SpellZone, 2, 1);
            pain.Position = (int)CardPosition.FaceUp;
            if (line == PhantomRecruit.DisabledPain) Set(pain, "Disabled", 1);
        }

        var panther = Place(Panther, CardLocation.MonsterZone, 2);
        NormalSummon(panther);
        OpeningMenu().CanBattlePhase = line != PhantomRecruit.NoBattle && line != PhantomRecruit.Main2;
        if (line == PhantomRecruit.HandEffect)
        {
            Chain(Card(92990170, CardLocation.MonsterZone, 1));
            Chain(cost, Fisherman * 16);
            End(true); // The hand effect and destruction effect have separate limits.
        }
        if (line == PhantomRecruit.Native)
            Check(_ai.OnSelectChain(new[] { first, left, right, last, panther },
                new[] { Dice * 16, Magic * 16, Magic * 16, Dice * 16, Panther * 16 }, new bool[5], 64) == 4,
                "use Panther after the normal summon under Nightmare Pain");
        Chain(panther, Panther * 16);
        if (line == PhantomRecruit.Native)
            Check(Pick(HintMsg.Release, cost) == cost, "release the offered hand Fisherman for Panther");
        if (spent) Bot.MonsterZone[cost.Sequence] = null;
        else Bot.Hand.Remove(cost);
        cost.Location = CardLocation.Grave;
        Bot.Graveyard.Add(cost);
        last.Sequence = 3;
        if (line == PhantomRecruit.Native)
        {
            Check(_ai.OnSelectOption(new[] { Panther * 16 + 2, Panther * 16 + 3 }) == 0,
                "choose Panther's summon option under Pain");
            Check(_ai.OnSelectChain(new[] { first, last }, new[] { Dice * 16, Dice * 16 }, new bool[2], 0) == -1,
                "wait on both Dice while Panther recruits");
        }
        if (line == PhantomRecruit.CalledBy || line == PhantomRecruit.Crossout)
        {
            bool called = line == PhantomRecruit.CalledBy;
            Chain(Card(called ? 24224830 : 65681983, CardLocation.SpellZone, 1));
            _duel.SolvingChainIndex = 2;
            var removed = called ? cost : Card(Fisherman, CardLocation.Removed, 1);
            if (called) Bot.Graveyard.Remove(removed);
            removed.Location = CardLocation.Removed;
            _duel.Fields[removed.Controller].Banished.Add(removed);
            _ai.OnMove(removed, removed.Controller, (int)(called ? CardLocation.Grave : CardLocation.Deck),
                removed.Controller, (int)CardLocation.Removed);
        }

        _duel.SolvingChainIndex = line == PhantomRecruit.BeforeResolution ? 0 : 1;
        var fish = line == PhantomRecruit.Hand ? last : Card(Fisherman);
        if (line == PhantomRecruit.Disabled) Set(fish, "Disabled", 1);
        var offers = new List<ClientCard> { fish, Card(Rocket), Card(Rocket), Card(Rocket),
            Card(Knight), Card(Knight), Card(Knight), Card(Jinzo) };
        if (line == PhantomRecruit.Missing) offers.Remove(fish);
        if (line == PhantomRecruit.Reversed) offers.Reverse();
        for (int i = 0; i < offers.Count; i++)
            if (offers[i].Location == CardLocation.Deck) offers[i].Sequence = i;
        var pick = _ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, line == PhantomRecruit.Optional).Single();
        bool remove = line == PhantomRecruit.Native || line == PhantomRecruit.Reversed || line == PhantomRecruit.Hand
            || line == PhantomRecruit.HandEffect || line == PhantomRecruit.NewTurn;
        Check(offers.Contains(pick) && (remove ? pick == fish : pick.Id == Knight),
            "recruit " + (remove ? "Fisherman" : "Knight") + " with Panther under " + line);
        if (line != PhantomRecruit.Native) return;
        var summoned = Place(Fisherman, CardLocation.MonsterZone, 1);
        SpecialSummon(summoned);
        End();
        FishermanTarget(summoned, target, "the only Phantom after Panther resolves", target);
        End();
    }

    private enum ContactFinish
    {
        Native, Exact, Short, NoPain, NoBoost, NoBattle, Main2, Defence, Covered, Disabled, Attacked,
        Occupied, HiddenMonster, HiddenBackrow, Swords, NoRelease, PriorRelease, NoReturn, Returned, ThirdBody
    }

    private void KeepPantherAndFisherman(ContactFinish line)
    {
        // openP46 #16-29. Panther paid a release and Fisherman cleared the last monster.
        bool native = line == ContactFinish.Native;
        var first = Place(Dice, CardLocation.Hand);
        Place(Magic, CardLocation.Hand, 1);
        Place(Magic, CardLocation.Hand, 2);
        var cost = Place(Fisherman, line == ContactFinish.NoRelease ? CardLocation.Grave : CardLocation.Hand, 3);
        var second = Place(Dice, CardLocation.Hand, Bot.Hand.Count);
        var panther = Place(Panther, CardLocation.MonsterZone, 2);
        NormalSummon(panther);
        OpeningMenu().CanBattlePhase = true;
        if (line != ContactFinish.NoPain)
            Place(65261141, CardLocation.SpellZone, 2, 1).Position = (int)CardPosition.FaceUp;
        var target = line == ContactFinish.NoReturn ? null : Place(80453041, CardLocation.MonsterZone, 2, 1);
        if (line != ContactFinish.NoRelease)
        {
            Chain(panther, Panther * 16);
            Bot.Hand.Remove(cost);
            cost.Location = CardLocation.Grave;
            cost.Sequence = 0;
            Bot.Graveyard.Add(cost);
            _ai.OnMove(cost, 0, (int)CardLocation.Hand, 0, (int)CardLocation.Grave);
            _duel.SolvingChainIndex = 1;
            if (line == ContactFinish.PriorRelease)
            {
                End();
                _duel.Turn += 2;
                _ai.OnNewTurn();
                _ai.OnNewPhase();
            }
        }
        var fish = Place(Fisherman, CardLocation.MonsterZone, 1);
        SpecialSummon(fish);
        if (_duel.CurrentChain.Count != 0) End();
        if (target != null)
        {
            if (native) FishermanTarget(fish, target, "Phantom before direct attacks", target);
            else Chain(fish, Fisherman * 16 + 1);
            _duel.SolvingChainIndex = 1;
            Enemy.MonsterZone[2] = null;
            target.Location = CardLocation.Grave;
            Enemy.Graveyard.Add(target);
            End();
        }
        // Use the two observed ATK changes, without generating a roll or setting CanDirectAttack.
        foreach (var dice in new[] { first, second })
        {
            var hand = Bot.Hand.ToArray();
            for (int i = 0; i < hand.Length; i++) hand[i].Sequence = i;
            if (native)
                Check(_ai.OnSelectChain(hand, hand.Select(c => c.Id * 16).ToArray(), new bool[hand.Length],
                    dice == first ? 8945664 : 8421376) == dice.Sequence, "use the offered Dice after Phantom leaves");
            Bot.Hand.Remove(dice);
            if (line != ContactFinish.NoBoost)
            {
                dice.Location = CardLocation.SpellZone;
                dice.Sequence = 2;
                Bot.SpellZone[2] = dice;
                Chain(dice, Dice * 16);
                int boost = dice == first ? 1200 : 2200;
                foreach (var body in new[] { fish, panther })
                {
                    Set(body, "Attack", body.Attack + boost);
                    Set(body, "Defense", body.Defense + boost);
                }
                End();
                Bot.SpellZone[2] = null;
            }
            dice.Location = CardLocation.Grave;
            dice.Sequence = Bot.Graveyard.Count;
            Bot.Graveyard.Add(dice);
        }
        if (line == ContactFinish.Exact) Enemy.LifePoints = 10650;
        if (line == ContactFinish.Short) Enemy.LifePoints = 10651;
        if (line == ContactFinish.Defence) fish.Position = (int)CardPosition.FaceUpDefence;
        if (line == ContactFinish.Covered) panther.Position = (int)CardPosition.FaceDownDefence;
        if (line == ContactFinish.Disabled) Set(fish, "Disabled", 1);
        if (line == ContactFinish.Attacked) panther.Attacked = true;
        if (line == ContactFinish.Occupied) Place(BlueEyes, CardLocation.MonsterZone, 0, 1);
        if (line == ContactFinish.HiddenMonster) Place(0, CardLocation.MonsterZone, 0, 1);
        if (line == ContactFinish.HiddenBackrow) Place(0, CardLocation.SpellZone, 0, 1);
        if (line == ContactFinish.Swords) Place(72302403, CardLocation.SpellZone, 0, 1);
        if (line == ContactFinish.ThirdBody) Place(Rocket, CardLocation.MonsterZone, 3);
        if (line == ContactFinish.Returned)
        {
            Bot.MonsterZone[1] = null;
            fish.Location = CardLocation.Grave;
            Bot.Graveyard.Add(fish);
            _ai.OnMove(fish, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
            Bot.Graveyard.Remove(fish);
            fish.Location = CardLocation.MonsterZone;
            Bot.MonsterZone[1] = fish;
            SpecialSummon(fish);
        }
        if (line == ContactFinish.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }

        bool finish = native || line == ContactFinish.Exact || line == ContactFinish.NoPain;
        for (int sets = 0; sets <= 2; sets++)
        {
            for (int i = 0; i < Bot.Hand.Count; i++) Bot.Hand[i].Sequence = i;
            var main = OpeningMenu(Bot.Hand.ToArray());
            main.CanBattlePhase = line != ContactFinish.NoBattle && line != ContactFinish.Main2;
            foreach (var queen in Bot.ExtraDeck.Where(c => c.IsCode(Queen)))
            {
                queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
                main.SpecialSummonableCards.Add(queen);
            }
            var action = _ai.OnSelectIdleCmd(main);
            if (!finish)
            {
                Check(action.Action == MainPhaseAction.MainAction.SpSummon
                    && main.SpecialSummonableCards[action.Index].IsCode(Queen) && _ai.HaveSelectedCards(),
                    "preserve the Queen contact when the direct finish is unconfirmed under " + line);
                return;
            }
            if (action.Action == MainPhaseAction.MainAction.ToBattlePhase)
            {
                Check(!_ai.HaveSelectedCards(), "enter Battle with Panther and Fisherman and no queued materials under " + line);
                return;
            }
            Check(sets < 2 && action.Action == MainPhaseAction.MainAction.SetSpell
                && main.SpellSetableCards[action.Index].IsCode(Magic) && !_ai.HaveSelectedCards(),
                "keep both attackers while setting Last under " + line);
            var set = main.SpellSetableCards[action.Index];
            Bot.Hand.Remove(set);
            set.Location = CardLocation.SpellZone;
            set.Position = (int)CardPosition.FaceDown;
            set.Sequence = 2 - sets;
            Bot.SpellZone[set.Sequence] = set;
        }
    }

    private enum ExceedFinish
    {
        Covered, Clear, JustAboveQueen, Exact, QueenExact, Short, Revived, NoRelease,
        NoBattle, Main2, Monster, UnknownMonster, Swords, TwoSets, Defence, Attacked, Disabled, Modified
    }

    private void ExceedBeforeQueen(ExceedFinish line)
    {
        // S_597234881 #70 and clear48a #54. Contact spends Knight and Panther, leaving Exceed.
        bool revived = line == ExceedFinish.Revived;
        bool covered = line == ExceedFinish.Covered;
        bool clear = line == ExceedFinish.Clear;
        Enemy.LifePoints = 6750;
        if (line == ExceedFinish.QueenExact) Enemy.LifePoints = 6000;
        if (line == ExceedFinish.JustAboveQueen) Enemy.LifePoints = 6001;
        if (line == ExceedFinish.Exact) Enemy.LifePoints = 7100;
        if (line == ExceedFinish.Short) Enemy.LifePoints = 7101;
        if (revived)
        {
            // S_822144178 #168. Panther released a Sheep earlier and Exceed revived it.
            _duel.Turn = 4;
            Bot.LifePoints = 2000;
            Enemy.LifePoints = 3900;
            Place(Box, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceUp;
            Covered(Sleepy, 3);
            Place(53813120, CardLocation.SpellZone, 2, 1).Position = (int)CardPosition.FaceUp;
        }
        if (covered || line == ExceedFinish.TwoSets)
            Place(0, CardLocation.SpellZone, 2, 1).Position = (int)CardPosition.FaceDown;
        if (line == ExceedFinish.TwoSets) Place(0, CardLocation.SpellZone, 1, 1);
        if (line == ExceedFinish.Swords) Place(72302403, CardLocation.SpellZone, 2, 1);
        if (line == ExceedFinish.Monster) Place(BlueEyes, CardLocation.MonsterZone, 2, 1);
        if (line == ExceedFinish.UnknownMonster) Place(0, CardLocation.MonsterZone, 2, 1);

        var boss = revived ? null : Place(Exceed, CardLocation.MonsterZone, 1);
        var panther = Place(Panther, CardLocation.MonsterZone, revived ? 0 : 3);
        if (!revived) NormalSummon(panther);
        if (line != ExceedFinish.NoRelease)
        {
            var cost = revived ? Token(1, Sheep + 1) : Place(Wizard, CardLocation.MonsterZone, 2);
            Chain(panther, Panther * 16);
            if (covered || clear)
                Check(Pick(HintMsg.Release, boss, cost) == cost, "release Wizard and retain Exceed under " + line);
            Bot.MonsterZone[cost.Sequence] = null;
            if (!revived)
            {
                cost.Location = CardLocation.Grave;
                Bot.Graveyard.Add(cost);
            }
            else
            {
                Chain(Card(48130397, CardLocation.SpellZone, 1));
                _duel.SolvingChainIndex = 2;
                Bot.MonsterZone[0] = null;
                panther.Location = CardLocation.Grave;
                Bot.Graveyard.Add(panther);
                _ai.OnMove(panther, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
            }
            _duel.SolvingChainIndex = 1;
        }
        var knight = Place(Knight, CardLocation.MonsterZone, 2);
        SpecialSummon(knight);
        if (_duel.CurrentChain.Count != 0) End();
        Chain(knight, Knight * 16 + 1);
        End();
        if (revived)
        {
            boss = Place(Exceed, CardLocation.MonsterZone, 1);
            Chain(boss, Exceed * 16);
            _duel.SolvingChainIndex = 1;
            Bot.Graveyard.Remove(panther);
            panther.Location = CardLocation.MonsterZone;
            panther.Sequence = 3;
            Bot.MonsterZone[3] = panther;
            SpecialSummon(panther);
            End();
        }
        if (covered || clear)
        {
            Covered(Dark, 2);
            Place(Robber, CardLocation.Hand);
            if (clear) Place(10045474, CardLocation.Hand, 1);
            Place(Dark, CardLocation.Hand, Bot.Hand.Count);
        }
        if (line == ExceedFinish.Defence) knight.Position = (int)CardPosition.FaceUpDefence;
        if (line == ExceedFinish.Attacked) boss.Attacked = true;
        if (line == ExceedFinish.Disabled) Set(panther, "Disabled", 1);
        if (line == ExceedFinish.Modified) Set(knight, "Attack", 2100);
        if (line == ExceedFinish.Main2)
        {
            _duel.Phase = DuelPhase.Main2;
            _ai.OnNewPhase();
        }

        bool keep = covered || clear || line == ExceedFinish.JustAboveQueen || line == ExceedFinish.Exact;
        int[] slots = { 1, 3, 0 };
        for (int i = 0; i <= slots.Length; i++)
        {
            for (int j = 0; j < Bot.Hand.Count; j++) Bot.Hand[j].Sequence = j;
            var main = OpeningMenu();
            main.CanBattlePhase = line != ExceedFinish.NoBattle && line != ExceedFinish.Main2;
            foreach (var queen in Bot.ExtraDeck.Where(c => c.IsCode(Queen)))
            {
                queen.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
                main.SpecialSummonableCards.Add(queen);
            }
            var action = _ai.OnSelectIdleCmd(main);
            if (!keep)
            {
                Check(action.Action == MainPhaseAction.MainAction.SpSummon
                    && main.SpecialSummonableCards[action.Index].IsCode(Queen) && _ai.HaveSelectedCards(),
                    "preserve Queen contact beside Exceed under " + line);
                if (revived || line == ExceedFinish.QueenExact)
                    Check(Pick(HintMsg.FusionMaterial, boss, knight, panther) == knight
                        && Pick(HintMsg.FusionMaterial, boss, panther) == panther,
                        "keep Exceed and use Knight plus Panther for Queen under " + line);
                return;
            }
            if (action.Action == MainPhaseAction.MainAction.ToBattlePhase)
            {
                Check(!_ai.HaveSelectedCards(), "enter Battle with all 7100 ATK and no queued materials under " + line);
                return;
            }
            Check(i < slots.Length && action.Action == MainPhaseAction.MainAction.SetSpell
                && Bot.Hand.Contains(main.SpellSetableCards[action.Index]) && !_ai.HaveSelectedCards(),
                "keep Knight and Panther through the offered sets under " + line);
            var set = main.SpellSetableCards[action.Index];
            Bot.Hand.Remove(set);
            set.Location = CardLocation.SpellZone;
            set.Position = (int)CardPosition.FaceDown;
            set.Sequence = slots[i];
            Bot.SpellZone[set.Sequence] = set;
        }
    }

    private enum FishermanLine
    {
        Fresh, HandTrigger, EnemyTrigger, Removed, Negated, SpentKnight, Crossout, DrollPending,
        DrollResolved, NoSpellTrap, NoKnight, NewTurn
    }

    private void PantherAfterFisherman(FishermanLine line)
    {
        _duel.Player = 1;
        var panther = Place(Panther, CardLocation.MonsterZone);
        var original = Place(Knight, CardLocation.MonsterZone, 1);
        Place(Queen, CardLocation.MonsterZone, 2);
        if (line == FishermanLine.HandTrigger)
        {
            var enemy = Place(92990170, CardLocation.MonsterZone, 0, 1);
            Chain(enemy, enemy.Id * 16);
            var hand = Place(Fisherman, CardLocation.Hand);
            Chain(hand, Fisherman * 16);
            Bot.Hand.Remove(hand);
            hand.Location = CardLocation.MonsterZone;
            hand.Sequence = 3;
            Bot.MonsterZone[3] = hand;
            End();
        }
        else if (line == FishermanLine.EnemyTrigger)
        {
            Chain(Place(Fisherman, CardLocation.MonsterZone, 0, 1), Fisherman * 16 + 1);
            End(true);
        }
        else if (line != FishermanLine.Fresh)
            FishermanRemoval(line == FishermanLine.Negated);

        Place(15610297, CardLocation.MonsterZone, 1, 1); // Vijam
        if (line == FishermanLine.SpentKnight)
        {
            Chain(original, Knight * 16 + 1);
            End(true);
        }
        if (line == FishermanLine.Crossout)
        {
            Chain(Card(65681983, CardLocation.SpellZone, 1));
            _duel.SolvingChainIndex = 1;
            var revealed = Card(Knight, CardLocation.Removed, 1);
            Enemy.Banished.Add(revealed);
            _ai.OnMove(revealed, 1, (int)CardLocation.Deck, 1, (int)CardLocation.Removed);
            End();
        }
        if (line == FishermanLine.NoSpellTrap)
            foreach (int id in new[] { Dark, Magic, Box, Robber, Sleepy, Dice })
                while (Bot.HasInDeck(id)) Place(id, CardLocation.Grave);
        if (line == FishermanLine.NoKnight)
            while (Bot.HasInDeck(Knight)) Place(Knight, CardLocation.Grave);
        if (line == FishermanLine.NewTurn)
        {
            _duel.Turn += 2;
            _ai.OnNewTurn();
            _ai.OnNewPhase();
        }
        var sheep = Token(4, Sheep);
        if (line == FishermanLine.DrollPending || line == FishermanLine.DrollResolved)
        {
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            if (line == FishermanLine.DrollResolved) End();
        }
        Check(_ai.OnSelectEffectYn(panther, Panther * 16), "use Panther into a visible threat after " + line);
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, original, sheep) == sheep, "pay the Sheep to open a zone for Panther");
        Bot.MonsterZone[4] = null;
        if (line != FishermanLine.NoSpellTrap)
            Check(_ai.OnSelectOption(new[] { Panther * 16 + 3, Panther * 16 + 2 }) == 1, "recruit a monster with Panther");
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        var offers = new List<ClientCard> { Card(Jinzo), Card(Fisherman) };
        if (Bot.HasInDeck(Knight)) offers.Add(Card(Knight));
        bool live = line == FishermanLine.Removed || line == FishermanLine.Negated;
        Check(Pick(HintMsg.SpSummon, offers.ToArray()).Id == (live ? Knight : Fisherman),
            "prefer Knight only after spending our own removal with a live search remaining under " + line);
        End();
        if (!live) return;
        var knight = Place(Knight, CardLocation.MonsterZone, 4);
        Check(_ai.OnSelectEffectYn(knight, Knight * 16 + 1), "the newly recruited Knight can search");
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Robber), Card(Box), Card(Dark), Card(Sleepy) },
            1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair[0].Id != pair[1].Id, "Knight takes two distinct listed spells or traps");
        foreach (var card in pair) Place(card.Id, CardLocation.Hand);
        Check(Bot.Hand.Contains(Pick(HintMsg.Discard, Bot.Hand.ToArray())), "discard from the actual Knight adds");
        End();
    }

    private enum BoxRecruit
    {
        Fresh, Spent, Reversed, Negated, SpentKnight, NoKnight, NoSearch, DrollResolved, NewTurn
    }

    private void BoxAfterFisherman(BoxRecruit line)
    {
        _duel.Player = 1;
        var box = Place(Box, CardLocation.SpellZone);
        if (line != BoxRecruit.Fresh)
        {
            var first = FishermanRemoval(line == BoxRecruit.Negated);
            if (line == BoxRecruit.NewTurn)
            {
                Bot.MonsterZone[first.Sequence] = null;
                first.Location = CardLocation.Hand;
                Bot.Hand.Add(first);
                _ai.OnMove(first, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Hand);
                _duel.Turn += 2;
                _ai.OnNewTurn();
                _ai.OnNewPhase();
            }
        }
        if (line == BoxRecruit.SpentKnight)
        {
            Chain(Place(Knight, CardLocation.MonsterZone), Knight * 16 + 1);
            End(true);
        }
        if (line == BoxRecruit.NoKnight)
            while (Bot.HasInDeck(Knight)) Place(Knight, CardLocation.Grave);
        if (line == BoxRecruit.NoSearch)
            foreach (int id in new[] { Dark, Magic, Box, Robber, Sleepy, Dice })
                while (Bot.HasInDeck(id)) Place(id, CardLocation.Grave);
        if (line == BoxRecruit.DrollResolved)
        {
            Chain(Card(Droll, CardLocation.Grave, 1), Droll * 16);
            End();
        }

        // Box has a counter. Exercise the coin branch that actually offers a Deck summon.
        var wizard = Place(Wizard, CardLocation.MonsterZone, 1, 1);
        Chain(wizard, Wizard * 16);
        Check(_ai.OnSelectChain(new[] { box }, new[] { Box * 16 + 1 }, new bool[1], 0) == 0,
            "chain Box to the opposing Wizard under " + line);
        Chain(box, Box * 16 + 1);
        _duel.CurrentChainInfo.Last().Targets.Add(wizard);
        _duel.ChainTargets.Add(wizard);
        _duel.SolvingChainIndex = 2;
        Check(_ai.OnSelectOption(new[] { 61, 60 }) == 0, "announce an offered coin side for Box");
        var fish = Card(Fisherman);
        var knight = Card(Knight);
        var offers = new List<ClientCard> { fish, Card(Rocket), Card(Jinzo) };
        if (Bot.HasInDeck(Knight)) offers.Add(knight);
        if (line == BoxRecruit.Reversed) offers.Reverse();
        bool search = line == BoxRecruit.Spent || line == BoxRecruit.Reversed || line == BoxRecruit.Negated;
        Check(Pick(HintMsg.SpSummon, offers.ToArray()) == (search ? knight : fish) && !_ai.HaveSelectedCards(),
            "Box recruits " + (search ? "a fresh Knight" : "Fisherman") + " under " + line);
        if (!search) return;
        var summoned = Place(Knight, CardLocation.MonsterZone);
        _duel.NegatedChainIndexList.Add(1);
        End();
        Check(_ai.OnSelectEffectYn(summoned, Knight * 16 + 1), "search after Box stops Wizard");
        Chain(summoned, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Sleepy), Card(Robber), Card(Box), Card(Dark) },
            1, 2, HintMsg.AddToHand, false);
        Check(pair.Count == 2 && pair.Any(c => c.IsCode(Dark)) && pair.Any(c => c.IsCode(Robber)),
            "Knight adds Dark and Graverobber after Box");
        foreach (var card in pair) Place(card.Id, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()).IsCode(Robber) && !_ai.HaveSelectedCards(),
            "discard the added Graverobber and keep Dark");
        End();
    }

    private enum FishermanCost { Returning, Negated, Revived, Threatened, Disabled, Sole }

    private void ReturningFisherman(FishermanCost line)
    {
        _duel.Player = 1;
        var magic = Place(Magic, CardLocation.SpellZone);
        magic.Position = (int)CardPosition.FaceDownDefence;
        var fisherman = FishermanRemoval(line == FishermanCost.Negated);
        if (line == FishermanCost.Revived)
        {
            Bot.MonsterZone[3] = null;
            fisherman.Location = CardLocation.Grave;
            Bot.Graveyard.Add(fisherman);
            _ai.OnMove(fisherman, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
            Bot.Graveyard.Remove(fisherman);
            fisherman.Location = CardLocation.MonsterZone;
            Bot.MonsterZone[3] = fisherman;
            _ai.OnMove(fisherman, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        }
        if (line == FishermanCost.Disabled) Set(fisherman, "Disabled", 1);
        var own = new List<ClientCard> { fisherman };
        if (line != FishermanCost.Sole)
        {
            var knight = Place(Knight, CardLocation.MonsterZone);
            Chain(knight, Knight * 16 + 1);
            End(true);
            own.Add(knight);
        }
        var vijam = Place(15610297, CardLocation.MonsterZone, 1, 1);
        _duel.Phase = DuelPhase.BattleStart;
        _ai.OnNewPhase();
        if (line == FishermanCost.Threatened) OpposingTarget(4178474, fisherman);
        Check(_ai.OnSelectEffectYn(magic, Magic * 16), "start Last in the opposing Battle Phase after " + line);
        magic.Position = (int)CardPosition.FaceUpAttack;
        Chain(magic, Magic * 16);
        _duel.SolvingChainIndex = _duel.CurrentChain.Count;
        var exceed = Bot.ExtraDeck.First(c => c.Id == Exceed);
        var fusions = own.Count == 1 ? new[] { exceed } : new[] { Bot.ExtraDeck.First(c => c.Id == Queen), exceed };
        Check(Pick(HintMsg.SpSummon, fusions) == exceed
            && Pick(HintMsg.FusionMaterial, own.Concat(new[] { vijam }).ToArray()) == vijam,
            "consume Vijam as Red-Eyes for Exceed");
        Check(Pick(HintMsg.FusionMaterial, own.ToArray()) == (line == FishermanCost.Returning ? own[1] : fisherman),
            "save a returning Fisherman only as the tie-break for " + line);
        End();
    }

    private enum KnightLine { Normal, NegateQueen, NoQueen, NegatePanther, WithDeployment, DuplicateLast }

    private void KnightWithLast(KnightLine line)
    {
        _duel.Turn = 1;
        var knight = Place(Knight, CardLocation.Hand);
        var magic = Place(Magic, CardLocation.Hand);
        var filler = Place(line == KnightLine.WithDeployment ? Deployment
            : line == KnightLine.DuplicateLast ? Magic : Duster, CardLocation.Hand);
        Place(line == KnightLine.NegatePanther ? 10045474 : 24224830, CardLocation.Hand);
        Place(10045474, CardLocation.Hand);
        if (line == KnightLine.NoQueen)
        {
            foreach (var target in Bot.ExtraDeck.Where(c => c.Id == Queen).ToList())
                Bot.ExtraDeck.Remove(target);
        }
        var main = OpeningMenu(knight);
        main.SummonableCards.Add(knight);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Activate,
            "PASO 2654 keeps the normal summon by revealing Last");
        Chain(knight, Knight * 16);
        var reveals = line == KnightLine.DuplicateLast ? new[] { magic, filler } : new[] { magic };
        Check(Pick(HintMsg.Confirm, reveals).Id == Magic, "show Last as the only legal reveal name");
        Bot.Hand.Remove(knight);
        knight.Location = CardLocation.MonsterZone;
        Bot.MonsterZone[0] = knight;
        End();
        Chain(knight, Knight * 16 + 1);
        _duel.SolvingChainIndex = 1;
        var pair = _ai.OnSelectCard(new[] { Card(Robber), Card(Box), Card(Sleepy), Card(Dark), Card(Dice) },
            1, 2, HintMsg.AddToHand, false);
        if (line == KnightLine.NoQueen || line == KnightLine.WithDeployment || line == KnightLine.DuplicateLast)
        {
            Check(pair.Count == 2 && pair.Any(c => c.Id == Robber) && pair.Any(c => c.Id == Dark),
                line == KnightLine.NoQueen ? "without Queen keep Knight's regular Dark and Graverobber pair"
                    : line == KnightLine.DuplicateLast ? "keep the standard pair when two copies of Last are available"
                    : "do not discard Last when Deployment can reveal Exceed");
            End();
            return;
        }
        Check(pair.Count == 2 && pair.Any(c => c.Id == Dark) && pair.Any(c => c.Id == Sleepy),
            "Knight takes Dark and Sleepy before the Panther send route");
        var dark = Place(Dark, CardLocation.Hand);
        var sleepy = Place(Sleepy, CardLocation.Hand);
        Check(Pick(HintMsg.Discard, Bot.Hand.ToArray()) == magic, "discard Last for the later Graverobber reset");
        Bot.Hand.Remove(magic);
        magic.Location = CardLocation.Grave;
        Bot.Graveyard.Add(magic);
        End();
        main = OpeningMenu(magic, sleepy, dark);
        var action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2,
            "hold the Last roll and use Dark before Sleepy");
        Bot.Hand.Remove(dark);
        dark.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = dark;
        Chain(dark, Dark * 16);
        Check(_ai.OnSelectOption(new[] { Toss, Search }) == 1, "preserve Knight while searching Panther");
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.AddToHand, Card(Rocket), Card(Fisherman), Card(Panther)).Id == Panther,
            "Dark searches Panther with Sleepy ready and Knight on the field");
        var panther = Place(Panther, CardLocation.Hand);
        End();
        Bot.SpellZone[0] = null;
        dark.Location = CardLocation.Grave;
        Bot.Graveyard.Add(dark);
        main = OpeningMenu(magic, sleepy);
        main.SummonableCards.Add(panther);
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon,
            "normal summon Panther before filling three zones with Sheep");
        Bot.Hand.Remove(panther);
        panther.Location = CardLocation.MonsterZone;
        panther.Sequence = 1;
        Bot.MonsterZone[1] = panther;
        main = OpeningMenu(magic, panther, sleepy);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 2,
            "use Sleepy before Panther can release Knight or Queen can consume both");
        Bot.Hand.Remove(sleepy);
        sleepy.Location = CardLocation.SpellZone;
        Bot.SpellZone[0] = sleepy;
        Chain(sleepy, Sleepy * 16);
        _duel.SolvingChainIndex = 1;
        var counts = new[] { 1, 3, 2, 1 };
        Check(counts[_ai.OnAnnounceNumber(counts)] == 3, "use the three available zones for Sheep");
        var tribute = Token(2, Sheep);
        var first = Token(3, Sheep + 1);
        var second = Token(4, Sheep + 2);
        End();
        Bot.SpellZone[0] = null;
        sleepy.Location = CardLocation.Grave;
        Bot.Graveyard.Add(sleepy);
        main = OpeningMenu(magic, panther);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "use Panther before contact Queen while all three Sheep remain");
        Chain(panther, Panther * 16);
        Check(Pick(HintMsg.Release, knight, tribute, first, second) == tribute, "release the first Sheep for the send mode");
        Bot.MonsterZone[2] = null;
        Check(_ai.OnSelectOption(new[] { Panther * 16 + 2, Panther * 16 + 3 }) == 1,
            "switch Panther to its send mode after Knight has already searched");
        if (line == KnightLine.NegatePanther)
        {
            Chain(Card(14558127, CardLocation.Grave, 1));
            _duel.NegatedChainIndexList.Add(1);
            End();
            Check(!_ai.HaveSelectedCards() && !Bot.HasInGraveyard(Robber) && Bot.Graveyard.Contains(magic),
                "a negated send leaves Last in the GY and no Robber prompt");
            return;
        }
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.ToGrave, Card(Box), Card(Sleepy), Card(Robber), Card(Dark)).Id == Robber,
            "send Graverobber directly from the deck");
        var robber = Place(Robber, CardLocation.Grave);
        End();
        main = OpeningMenu(magic, robber);
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        action = _ai.OnSelectIdleCmd(main);
        Check(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 1,
            "banish Graverobber before rolling Last or summoning Queen");
        Chain(robber, Robber * 16 + 1);
        Bot.Graveyard.Remove(robber);
        robber.Location = CardLocation.Removed;
        Bot.Banished.Add(robber);
        _duel.SolvingChainIndex = 1;
        Check(Pick(HintMsg.Set, sleepy, dark, magic) == magic, "secure Last before Queen's recovery can be interrupted");
        Bot.Graveyard.Remove(magic);
        magic.Location = CardLocation.SpellZone;
        magic.Position = (int)CardPosition.FaceDownDefence;
        Bot.SpellZone[0] = magic;
        End();
        main = OpeningMenu();
        main.SpecialSummonableCards.Add(Bot.ExtraDeck.First(c => c.Id == Queen));
        Check(_ai.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon
            && Pick(HintMsg.FusionMaterial, knight, panther, first, second) == first
            && Pick(HintMsg.FusionMaterial, knight, panther, second) == second,
            "use the final two Sheep for Queen while retaining Panther and Knight");
        _ai.CleanSelectMaterials();
        _ai.OnSpSummoning();
        Bot.MonsterZone[3] = Bot.MonsterZone[4] = null;
        var queen = Place(Queen, CardLocation.MonsterZone, 2);
        _ai.OnSpSummoned();
        Chain(queen, Queen * 16);
        if (line == KnightLine.NegateQueen)
        {
            OpposingTarget(10045474, queen);
            _duel.NegatedChainIndexList.Add(1);
            End();
            Check(!_ai.HaveSelectedCards() && Bot.SpellZone[0] == magic && Bot.Graveyard.Contains(sleepy)
                && Bot.Banished.Contains(robber), "Impermanence on Queen leaves the secured Last in place");
            return;
        }
        _duel.SolvingChainIndex = 1;
        var recovered = _ai.OnSelectCard(new[] { dark, sleepy, robber }, 1, 2, HintMsg.AddToHand, false);
        Check(recovered.Count == 2 && recovered.Contains(sleepy) && recovered.Contains(robber),
            "recover Sleepy and banished Graverobber without stealing Dark's delayed return");
        End();
    }

    public static void Main(string[] args)
    {
        NamedCardsManager.Init(Path.GetFullPath(args[0]));
        var group = MainDeck;
        foreach (string line in File.ReadAllLines(args[1]))
        {
            if (line == "#extra") group = Extra;
            if (line == "!side") break;
            int id;
            if (int.TryParse(line, out id)) group.Add(id);
        }
        Check(MainDeck.Count == 40 && MainDeck.Concat(Extra).All(id => NamedCard.Get(id) != null),
            "all deck printings resolve in the selected database");
        new DarkTimeWizardChecks().OriginalWizard();
        foreach (WizardGuardian line in Enum.GetValues(typeof(WizardGuardian)))
            new DarkTimeWizardChecks().WizardIntoGuardian(line);
        new DarkTimeWizardChecks().DeploymentLine();
        new DarkTimeWizardChecks().TomorrowRisk();
        foreach (StoppedRocket line in Enum.GetValues(typeof(StoppedRocket)))
            new DarkTimeWizardChecks().NormalAfterStoppedRocket(line);
        foreach (PantherPressure line in Enum.GetValues(typeof(PantherPressure)))
            new DarkTimeWizardChecks().QueenUnderPressure(line);
        new DarkTimeWizardChecks().DarkModes();
        new DarkTimeWizardChecks().RespondWithDark();
        new DarkTimeWizardChecks().FollowUp();
        new DarkTimeWizardChecks().GraverobberAndKnight();
        new DarkTimeWizardChecks().PreserveDark();
        new DarkTimeWizardChecks().TwoTraps();
        new DarkTimeWizardChecks().ExceedLine();
        new DarkTimeWizardChecks().WizardBattleWindow(DuelPhase.Main2, false);
        new DarkTimeWizardChecks().WizardBattleWindow(DuelPhase.Main1, false);
        new DarkTimeWizardChecks().WizardBattleWindow(DuelPhase.Main1, true);
        new DarkTimeWizardChecks().BattleFusion();
        foreach (SaveLast line in Enum.GetValues(typeof(SaveLast)))
            new DarkTimeWizardChecks().LastAgainstLittleKnight(line);
        new DarkTimeWizardChecks().DiceSearch();
        new DarkTimeWizardChecks().DiceRecovery();
        new DarkTimeWizardChecks().FusionBoundaries();
        new DarkTimeWizardChecks().DisruptedBattleFusion(false);
        new DarkTimeWizardChecks().DisruptedBattleFusion(true);
        new DarkTimeWizardChecks().OpposingPartner(false);
        new DarkTimeWizardChecks().OpposingPartner(true);
        new DarkTimeWizardChecks().RescueMaterial();
        new DarkTimeWizardChecks().DeploymentFusion(false);
        new DarkTimeWizardChecks().DeploymentFusion(true);
        new DarkTimeWizardChecks().RocketMagic(false);
        new DarkTimeWizardChecks().RocketMagic(true);
        new DarkTimeWizardChecks().SheepRoute(false);
        new DarkTimeWizardChecks().SheepRoute(true);
        new DarkTimeWizardChecks().SleepyUnderChain();
        new DarkTimeWizardChecks().SkullDice();
        new DarkTimeWizardChecks().KnightQueen();
        new DarkTimeWizardChecks().NegatedDark();
        new DarkTimeWizardChecks().ObservedToss(true);
        new DarkTimeWizardChecks().ObservedToss(false);
        new DarkTimeWizardChecks().ExceedFollowUp();
        new DarkTimeWizardChecks().ProtectExceed();
        foreach (PantherRelease line in Enum.GetValues(typeof(PantherRelease)))
            new DarkTimeWizardChecks().KeepExceedForLast(line);
        new DarkTimeWizardChecks().InterruptedKnight();
        new DarkTimeWizardChecks().RescueSetMagic();
        new DarkTimeWizardChecks().RescueRedEyes(false);
        new DarkTimeWizardChecks().RescueRedEyes(true);
        new DarkTimeWizardChecks().NoRedEyesRescue();
        new DarkTimeWizardChecks().InterruptedBattleMagic(false);
        new DarkTimeWizardChecks().InterruptedBattleMagic(true);
        new DarkTimeWizardChecks().OpposingMagic();
        new DarkTimeWizardChecks().PantherBeforeQueen(true, true);
        new DarkTimeWizardChecks().PantherBeforeQueen(false, false);
        new DarkTimeWizardChecks().PantherBeforeQueen(true, false, true);
        new DarkTimeWizardChecks().PantherBeforeQueen(true, false);
        new DarkTimeWizardChecks().SoleKnightPartner();
        new DarkTimeWizardChecks().KnightWithRedEyes(false, true, true);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, true, false);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, true, true);
        new DarkTimeWizardChecks().DrollBoundary(false);
        new DarkTimeWizardChecks().DrollBoundary(true);
        new DarkTimeWizardChecks().PendingDroll(false);
        new DarkTimeWizardChecks().PendingDroll(true);
        new DarkTimeWizardChecks().BackrowWipe(Duster, false, friendly: true);
        new DarkTimeWizardChecks().BackrowWipe(Duster, false, negated: true);
        new DarkTimeWizardChecks().BackrowWipe(Storm, false);
        new DarkTimeWizardChecks().BackrowWipe(Storm, false, 0);
        new DarkTimeWizardChecks().BackrowWipe(12580477, false); // Raigeki
        new DarkTimeWizardChecks().BackrowWipe(53129443, false); // Dark Hole
        new DarkTimeWizardChecks().OgreOnKnight(true, true);
        new DarkTimeWizardChecks().OgreOnKnight(false, negated: true);
        new DarkTimeWizardChecks().BackrowWipe(Duster, true);
        new DarkTimeWizardChecks().BackrowWipe(Storm, true, 1);
        new DarkTimeWizardChecks().BackrowWipe(DarkMagicAttack, true);
        new DarkTimeWizardChecks().OgreOnKnight(false);
        new DarkTimeWizardChecks().OgreOnKnight(true);
        new DarkTimeWizardChecks().SaveSleepyAndRobber();
        foreach (RobberPair line in Enum.GetValues(typeof(RobberPair)))
            new DarkTimeWizardChecks().RobberAboveFisherman(line);
        foreach (FishermanZone line in Enum.GetValues(typeof(FishermanZone)))
            new DarkTimeWizardChecks().ReserveFishermanZone(line);
        new DarkTimeWizardChecks().ReserveRobberZone(1);
        new DarkTimeWizardChecks().ReserveRobberZone(2);
        new DarkTimeWizardChecks().ReserveRobberZone(4);
        new DarkTimeWizardChecks().WaitToResetBox();
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, false, DeploymentAccess.Live);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.NoDragon);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.NoLast);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.FullBackrow);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.AntiSpell);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.ImperialOrder);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Full);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Crossout);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Used);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Live);
        new DarkTimeWizardChecks().SheepOnMonster(true);
        new DarkTimeWizardChecks().SheepOnMonster(false);
        new DarkTimeWizardChecks().SheepOnWipe(Duster, true);
        new DarkTimeWizardChecks().SheepOnWipe(Storm, true);
        new DarkTimeWizardChecks().SheepOnWipe(Duster, false);
        new DarkTimeWizardChecks().SheepOnWipe(Duster, false, true);
        new DarkTimeWizardChecks().SheepOnWipe(Storm, false);
        new DarkTimeWizardChecks().SheepOnWipe(DarkMagicAttack, false);
        new DarkTimeWizardChecks().ExceedAfterEscape(Fisherman, true);
        new DarkTimeWizardChecks().ExceedAfterEscape(Jinzo, true);
        new DarkTimeWizardChecks().ExceedAfterEscape(Fisherman, false, Jinzo);
        new DarkTimeWizardChecks().ExceedAfterEscape(Fisherman);
        new DarkTimeWizardChecks().ExceedAfterEscape(Jinzo);
        new DarkTimeWizardChecks().ExceedAfterEscape(Jinzo, false, Fisherman);
        new DarkTimeWizardChecks().ExceedAfterEscape(Fisherman, false, Fisherman);
        new DarkTimeWizardChecks().ExceedAfterEscape(Fisherman, false, Rocket);
        new DarkTimeWizardChecks().ConfirmedOrderCrossout(Dark);
        new DarkTimeWizardChecks().ConfirmedOrderCrossout(Deployment);
        new DarkTimeWizardChecks().ConfirmedOrderCrossout(Magic);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Live, 0);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Live, AntiSpell, true);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Live, ImperialOrder, true);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Live, AntiSpell);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.Live, ImperialOrder);
        new DarkTimeWizardChecks().ConfirmedOrderScope();
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.ChainOrder);
        new DarkTimeWizardChecks().KnightWithRedEyes(true, false, true, DeploymentAccess.ChainAntiSpell);
        new DarkTimeWizardChecks().DarkBesideExceed(3400, true);
        new DarkTimeWizardChecks().DarkBesideExceed(4000, true);
        new DarkTimeWizardChecks().DarkBesideExceed(1600, true, disabled: true);
        new DarkTimeWizardChecks().DarkBesideExceed(1600, true, opposingTurn: true);
        new DarkTimeWizardChecks().DarkBesideExceed(-1, true);
        new DarkTimeWizardChecks().ExceedIntoAlditia();
        new DarkTimeWizardChecks().DarkBesideExceed(3000, false);
        new DarkTimeWizardChecks().WaitForJoey(Exceed);
        new DarkTimeWizardChecks().WaitForJoey(Fisherman);
        new DarkTimeWizardChecks().PantherAndSleepy(false);
        new DarkTimeWizardChecks().PantherAndSleepy(true);
        new DarkTimeWizardChecks().ThreeSheepControl(Dark);
        new DarkTimeWizardChecks().ThreeSheepControl(Rocket);
        new DarkTimeWizardChecks().ThreeSheepControl(14558127, true);
        new DarkTimeWizardChecks().ThreeSheepControl(14558127, opposingSet: true);
        new DarkTimeWizardChecks().SoloSleepy(false);
        new DarkTimeWizardChecks().SoloSleepy(true);
        new DarkTimeWizardChecks().PantherAndSleepy(false, true);
        new DarkTimeWizardChecks().QueenRecoveryControl(false);
        new DarkTimeWizardChecks().QueenRecoveryControl(true);
        new DarkTimeWizardChecks().DuplicateLast(RollOutcome.Low);
        new DarkTimeWizardChecks().DuplicateLast(RollOutcome.Ash);
        new DarkTimeWizardChecks().DuplicateLast(RollOutcome.High);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.Low);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.Ash);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.SpareLastAsh);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.Low, RocketLine.SoloAsh);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.Ash, RocketLine.SoloAsh);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.SoloAsh);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.Solo);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.Late);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.ImpermFirst);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.NoCalled);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.CalledNotOffered);
        new DarkTimeWizardChecks().RocketOpening(RollOutcome.High, RocketLine.Sauravis);
        foreach (RocketMiss line in Enum.GetValues(typeof(RocketMiss)))
            new DarkTimeWizardChecks().FishermanAfterMiss(line);
        foreach (RocketReserve line in Enum.GetValues(typeof(RocketReserve)))
            new DarkTimeWizardChecks().RecoveredRocket(line);
        new DarkTimeWizardChecks().FishermanContactRoll(true);
        new DarkTimeWizardChecks().FishermanContactRoll(false);
        foreach (NormalRoll line in Enum.GetValues(typeof(NormalRoll)))
            new DarkTimeWizardChecks().RollAfterNormal(line);
        new DarkTimeWizardChecks().KeepFieldRocket();
        foreach (QueenOffer line in Enum.GetValues(typeof(QueenOffer)))
            new DarkTimeWizardChecks().QueenAfterKnightSave(line);
        foreach (DefenseMenu menu in Enum.GetValues(typeof(DefenseMenu)))
            new DarkTimeWizardChecks().DefenseBeforeDuplicates(menu);
        new DarkTimeWizardChecks().PlaceAfterImperm();
        new DarkTimeWizardChecks().ImpermPlacementControl(0, ImpermResult.Column);
        new DarkTimeWizardChecks().ImpermPlacementControl(1, ImpermResult.FromHand);
        new DarkTimeWizardChecks().ImpermPlacementControl(1, ImpermResult.Negated);
        new DarkTimeWizardChecks().LastAboveImperm();
        foreach (KnightRecovery line in Enum.GetValues(typeof(KnightRecovery)))
            new DarkTimeWizardChecks().SleepyAfterKnight(line);
        foreach (ShifterLine line in Enum.GetValues(typeof(ShifterLine)))
            new DarkTimeWizardChecks().DarkUnderShifter(line);
        foreach (PantherContact line in Enum.GetValues(typeof(PantherContact)))
            new DarkTimeWizardChecks().ContactAfterDisabledKnight(line);
        foreach (HandKnightRoll line in Enum.GetValues(typeof(HandKnightRoll)))
            new DarkTimeWizardChecks().RollAfterHandKnight(line);
        foreach (LostKnight line in Enum.GetValues(typeof(LostKnight)))
            new DarkTimeWizardChecks().DarkAfterLostKnight(line);
        foreach (BattleContact line in Enum.GetValues(typeof(BattleContact)))
            new DarkTimeWizardChecks().ContactAfterRocketBattle(line);
        new DarkTimeWizardChecks().KnightWithLast(KnightLine.NoQueen);
        new DarkTimeWizardChecks().KnightWithLast(KnightLine.WithDeployment);
        new DarkTimeWizardChecks().KnightWithLast(KnightLine.DuplicateLast);
        new DarkTimeWizardChecks().KnightWithLast(KnightLine.Normal);
        new DarkTimeWizardChecks().KnightWithLast(KnightLine.NegateQueen);
        new DarkTimeWizardChecks().KnightWithLast(KnightLine.NegatePanther);
        foreach (FishermanLine line in Enum.GetValues(typeof(FishermanLine)))
            new DarkTimeWizardChecks().PantherAfterFisherman(line);
        foreach (BoxRecruit line in Enum.GetValues(typeof(BoxRecruit)))
            new DarkTimeWizardChecks().BoxAfterFisherman(line);
        foreach (FishermanCost line in Enum.GetValues(typeof(FishermanCost)))
            new DarkTimeWizardChecks().ReturningFisherman(line);
        new DarkTimeWizardChecks().SleepyAfterRobber();
        new DarkTimeWizardChecks().SleepyAfterKnightTax();
        new DarkTimeWizardChecks().SleepyAboveDice();
        foreach (SleepyThreat line in Enum.GetValues(typeof(SleepyThreat)))
            new DarkTimeWizardChecks().SleepyUnderThreat(line);
        foreach (SheepReplacement line in Enum.GetValues(typeof(SheepReplacement)))
            new DarkTimeWizardChecks().SheepDuringRemoval(line);
        new DarkTimeWizardChecks().BattleFishermanTarget(false, false);
        new DarkTimeWizardChecks().BattleFishermanTarget(false, true);
        new DarkTimeWizardChecks().BattleFishermanTarget(true, false);
        new DarkTimeWizardChecks().BattleFishermanTarget(true, true);
        foreach (FishermanBoard line in Enum.GetValues(typeof(FishermanBoard)))
            new DarkTimeWizardChecks().FishermanTargetControl(line);
        foreach (RocketReduction line in Enum.GetValues(typeof(RocketReduction)))
            new DarkTimeWizardChecks().RocketReductionTarget(line);
        foreach (RocketRitual line in Enum.GetValues(typeof(RocketRitual)))
            new DarkTimeWizardChecks().RocketThroughBarrier(line);
        new DarkTimeWizardChecks().GraveDiceAfterSummon(false, false);
        new DarkTimeWizardChecks().GraveDiceAfterSummon(false, true);
        new DarkTimeWizardChecks().GraveDiceAfterSummon(true, false);
        new DarkTimeWizardChecks().GraveDiceOnExceed();
        new DarkTimeWizardChecks().GraveDiceControl(Rocket);
        new DarkTimeWizardChecks().GraveDiceControl(Exceed);
        new DarkTimeWizardChecks().GraveDiceControl(0);
        new DarkTimeWizardChecks().HandDiceBoost();
        foreach (FishermanOpening line in Enum.GetValues(typeof(FishermanOpening)))
            new DarkTimeWizardChecks().FishermanUnderPain(line);
        new DarkTimeWizardChecks().DiceAfterVarudras();
        new DarkTimeWizardChecks().DiceBesidePanther(false);
        new DarkTimeWizardChecks().DiceBesidePanther(true);
        new DarkTimeWizardChecks().DiceBesideRocket(false);
        new DarkTimeWizardChecks().DiceBesideRocket(true);
        foreach (DicePressure line in Enum.GetValues(typeof(DicePressure)))
            new DarkTimeWizardChecks().DiceUnderPain(line);
        foreach (PhantomAttack line in Enum.GetValues(typeof(PhantomAttack)))
            new DarkTimeWizardChecks().AttackUnderPain(line);
        foreach (PhantomRecruit line in Enum.GetValues(typeof(PhantomRecruit)))
            new DarkTimeWizardChecks().PantherUnderPain(line);
        foreach (ContactFinish line in Enum.GetValues(typeof(ContactFinish)))
            new DarkTimeWizardChecks().KeepPantherAndFisherman(line);
        foreach (KnightDirect line in Enum.GetValues(typeof(KnightDirect)))
            new DarkTimeWizardChecks().DirectAgainstPhantom(line);
        foreach (ExceedFinish line in Enum.GetValues(typeof(ExceedFinish)))
            new DarkTimeWizardChecks().ExceedBeforeQueen(line);
        foreach (KnightYubel line in Enum.GetValues(typeof(KnightYubel)))
            new DarkTimeWizardChecks().DirectAgainstYubelPair(line);
        foreach (QueenNormal line in Enum.GetValues(typeof(QueenNormal)))
            new DarkTimeWizardChecks().NormalAfterQueen(line);
        foreach (CrypterLine line in Enum.GetValues(typeof(CrypterLine)))
            new DarkTimeWizardChecks().PantherBeforeWizard(line);
        new DarkTimeWizardChecks().MalissWizardControl();
        new DarkTimeWizardChecks().QueenBeforeFisherman();
        foreach (FirewallLine line in Enum.GetValues(typeof(FirewallLine)))
            new DarkTimeWizardChecks().FirewallNormal(line);
        foreach (RobberFallback line in Enum.GetValues(typeof(RobberFallback)))
            new DarkTimeWizardChecks().RobberAfterLast(line);
        CheckFishermanRevival();
        foreach (FishermanPosition line in Enum.GetValues(typeof(FishermanPosition)))
            new DarkTimeWizardChecks().ReviveBehindBarrier(line);
        foreach (HandFishermanPosition line in Enum.GetValues(typeof(HandFishermanPosition)))
            new DarkTimeWizardChecks().FishermanFromHand(line);
        foreach (PendingRitual line in Enum.GetValues(typeof(PendingRitual)))
            new DarkTimeWizardChecks().FishermanAbovePrayers(line);
        CheckTaxFinish();
        CheckRocketFinish();
        CheckQueenFinish();
        CheckStopDice();
        CheckHeldTrap();
        CheckPantherPay();
        CheckQueen958();
        foreach (JinzoFinish line in Enum.GetValues(typeof(JinzoFinish)))
            new DarkTimeWizardChecks().JinzoBeforeContact(line);
        Console.WriteLine("Passed " + _passed + " synthetic checks.");
    }
}
