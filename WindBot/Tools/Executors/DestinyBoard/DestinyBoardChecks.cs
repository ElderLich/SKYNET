using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

// Synthetic offered-action and callback checks. These do not execute Lua,
// establish core legality, or substitute for native combo/Arena results.
internal static class DestinyBoardChecks
{
    private const int Board = 94212438, Sanctuary = 16625614, Sentence = 40771118, Mastery = 14386013;
    private const int LetterI = 31893528, LetterN = 67287533, LetterA = 94772232, LetterL = 30170981;
    private const int Ruler = 90249148, Zorc = 73320394, Rhino = 81035362, Tour = 10802915, Doomdog = 58616392;
    private const int Necrofear = 31829185, Curse = 14509651, Malice = 87988305, Banishment = 51993760;
    private const int Cherubini = 58699500, Muckraker = 71607202, Dharc = 8264361, Phoenix = 2857636;
    private const int Unicorn = 38342335, Rage = 21419436, Abomination = 29479265, Goddess = 98127546;
    private const int Darius = 51497409, Machinex = 46593546, Dingirsu = 93854893, Hope = 63767246, LittleKnight = 29301450;
    private const int Pot = 55144522, Charity = 79571449, Ash = 14558127, Baronne = 84815190;
    private const int Ka = 100280001, Wave = 100280007, Camouflage = 100280008;
    private const int Crow = 24508238, Called = 24224830;
    private const int Reborn = 83764718, Warwolf = 69247929, Foolish = 81439173;
    private const int Judgment = 41420027, Shield = 8324284;
    private const int Prison = 70342110, Armor = 56120475, Cylinder = 62279055;
    private const int Swords = 72302403, Bounder = 2851070;
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static readonly Type ExecutorClass = typeof(Executor).Assembly.GetType("WindBot.Game.AI.Decks.DestinyBoardExecutor");
    private static readonly List<int> MainDeck = new List<int>();
    private static readonly List<int> Extra = new List<int>();
    private static readonly List<Dictionary<string, object>> Results = new List<Dictionary<string, object>>();

    private sealed class Fixture
    {
        internal readonly Duel Duel = new Duel();
        internal readonly GameAI AI;
        internal readonly Executor Executor;
        internal ClientField Bot { get { return Duel.Fields[0]; } }

        internal Fixture()
        {
            Bot.Init(MainDeck.Count, 0, 0);
            Duel.Fields[1].Init(40, 0, 1);
            Bot.SetInitialDeck(MainDeck.Select(NamedCard.Get));
            foreach (int id in Extra) Bot.ExtraDeck.Add(Card(id, CardLocation.Extra));
            Duel.Turn = 1;
            Duel.Player = 0;
            Duel.Phase = DuelPhase.Main1;
            Duel.IsNewRule = true;
            Duel.IsNewRule2020 = true;
            AI = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "DestinyBoard", Dialog = "default" }), Duel);
            Executor = (Executor)Activator.CreateInstance(ExecutorClass, AI, Duel);
            AI.Executor = Executor;
            Executor.Deck = "AI_DestinyBoard";
            AI.OnNewTurn();
            AI.OnNewPhase();
        }

        internal ClientCard Add(int id, CardLocation location, int controller = 0, int slot = -1)
        {
            ClientCard card = Card(id, location);
            card.Controller = controller;
            var field = Duel.Fields[controller];
            if (location == CardLocation.Hand) field.Hand.Add(card);
            else if (location == CardLocation.Grave) field.Graveyard.Add(card);
            else if (location == CardLocation.Removed) field.Banished.Add(card);
            else if (location == CardLocation.MonsterZone)
            {
                if (slot < 0) slot = Array.FindIndex(field.MonsterZone, value => value == null);
                card.Sequence = slot;
                field.MonsterZone[slot] = card;
            }
            else if (location == CardLocation.SpellZone)
            {
                if (slot < 0) slot = id == Sanctuary ? 5 : Array.FindIndex(field.SpellZone, value => value == null);
                card.Sequence = slot;
                field.SpellZone[slot] = card;
            }
            if (controller == 0 && Bot.HasInDeck(card.Id))
            {
                typeof(ClientField).GetMethod("TrackRemoveFromDeck", Flags).Invoke(Bot, new object[] { id });
                if (Bot.Deck.Count > 0) Bot.Deck.RemoveAt(Bot.Deck.Count - 1);
            }
            return card;
        }

        internal void Chain(ClientCard card, int description, bool resolving = false)
        {
            Duel.CurrentChain.Clear();
            Duel.CurrentChainInfo.Clear();
            AppendChain(card, description);
            Duel.SolvingChainIndex = resolving ? 1 : 0;
        }

        internal void AppendChain(ClientCard card, int description)
        {
            Duel.CurrentChain.Add(card);
            Duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, description));
            Duel.LastChainPlayer = card.Controller;
            Duel.LastChainLocation = card.Location;
        }

        internal bool Activate(ClientCard card, int offset)
        {
            bool accepted = AI.OnSelectEffectYn(card, Desc(card.Id, offset));
            if (accepted) Announce(card, offset);
            return accepted;
        }

        // GameBehavior calls OnChaining before appending the new link. The native
        // host announces Wave and Camouflage before the cost and target prompts.
        internal void Announce(ClientCard card, int offset)
        {
            Duel.LastChainLocation = card.Location;
            AI.OnChaining(card, card.Controller);
            Duel.ChainTargetOnly.Clear();
            AppendChain(card, Desc(card.Id, offset));
        }

        internal void Target(ClientCard card)
        {
            Duel.ChainTargets.Add(card);
            Duel.ChainTargetOnly.Add(card);
            Duel.LastChainTargets.Clear();
            Duel.LastChainTargets.Add(card);
            Duel.CurrentChainInfo.Last().Targets.Add(card);
        }

        internal void Move(ClientCard card, CardLocation destination)
        {
            int player = card.Controller;
            var field = Duel.Fields[player];
            CardLocation origin = card.Location;
            int slot = 0;
            if (destination == CardLocation.MonsterZone || destination == CardLocation.SpellZone)
            {
                var row = destination == CardLocation.MonsterZone ? field.MonsterZone : field.SpellZone;
                slot = Array.FindIndex(row, 0, 5, c => c == null);
                Require(slot >= 0, "No free zone for fixture move");
            }
            if (player == 0 && (origin == CardLocation.Deck || destination == CardLocation.Deck))
                typeof(ClientField).GetMethod(origin == CardLocation.Deck ? "TrackRemoveFromDeck" : "TrackAddToDeck", Flags)
                    .Invoke(Bot, new object[] { card.RawId });
            card.LastLocation = origin;
            Duel.RemoveCard(origin, card, player, card.Sequence);
            int position = (int)(destination == CardLocation.SpellZone || destination == CardLocation.Deck
                ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack);
            Duel.AddCard(destination, card, player, slot, position, card.RawId);
            AI.OnMove(card, player, (int)origin, player, (int)destination);
        }

        internal void EndChain(bool negated = false, Action<int> resolve = null)
        {
            for (int index = Duel.CurrentChainInfo.Count; index > 0; index--)
            {
                Duel.SolvingChainIndex = index;
                if (negated && index == Duel.CurrentChainInfo.Count) Duel.NegatedChainIndexList.Add(index);
                if (resolve != null) resolve(index);
                AI.OnChainSolved(index);
            }
            AI.OnChainEnd();
            Duel.CurrentChain.Clear();
            Duel.CurrentChainInfo.Clear();
            Duel.ChainTargets.Clear();
            Duel.ChainTargetOnly.Clear();
            Duel.LastChainTargets.Clear();
            Duel.NegatedChainIndexList.Clear();
            Duel.SolvingChainIndex = 0;
            Duel.LastChainPlayer = -1;
        }

        internal IList<ClientCard> Select(int hint, int min, int max, params ClientCard[] offered)
        {
            IList<ClientCard> selected = AI.OnSelectCard(offered, min, max, hint, false);
            Require(selected != null && selected.Count >= min && selected.Count <= max,
                "Selection count violated the offered bounds");
            Require(selected.Distinct().Count() == selected.Count && selected.All(offered.Contains),
                "Selection did not contain distinct offered objects");
            return selected;
        }

        internal ClientCard Select(int hint, params ClientCard[] offered)
        {
            return Select(hint, 1, 1, offered)[0];
        }

        internal bool Summon(int id)
        {
            var main = new MainPhase { CanEndPhase = true };
            ClientCard candidate = Bot.ExtraDeck.First(card => card.Id == id);
            main.SpecialSummonableCards.Add(candidate);
            Duel.MainPhase = main;
            return AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon;
        }

        internal bool CanSet(ClientCard trap)
        {
            var main = new MainPhase { CanEndPhase = true };
            main.SpellSetableCards.Add(trap);
            Duel.MainPhase = main;
            return AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SetSpell;
        }

        internal int Queued
        {
            get { return ((ICollection)typeof(GameAI).GetField("m_selector", Flags).GetValue(AI)).Count; }
        }
    }

    private static ClientCard Card(int id, CardLocation location)
    {
        var card = new ClientCard(id, location, 0, (int)CardPosition.FaceUpAttack) { Controller = 0 };
        Require(card.Data != null, "Missing card database entry " + id);
        foreach (string name in new[] { "Type", "Level", "Race", "Attribute", "Attack", "Defense" })
        {
            object value = card.Data.GetType().GetProperty(name, Flags).GetValue(card.Data, null);
            typeof(ClientCard).GetProperty(name, Flags).SetValue(card, value, null);
        }
        Set(card, "BaseAttack", card.Attack);
        Set(card, "BaseDefense", card.Defense);
        if (card.HasType(CardType.Xyz)) { Set(card, "Rank", card.Level); Set(card, "Level", 0); }
        if (card.HasType(CardType.Link))
        {
            Set(card, "LinkCount", card.Level);
            Set(card, "LinkMarker", card.Data.LinkMarker);
            Set(card, "Level", 0);
        }
        return card;
    }

    private static void Set(ClientCard card, string property, int value)
    {
        typeof(ClientCard).GetProperty(property, Flags).SetValue(card, value, null);
    }

    private static void MessageMonster(ClientCard card)
    {
        Set(card, "Type", (int)(CardType.Monster | CardType.Normal));
        Set(card, "Race", (int)CardRace.Fiend);
        Set(card, "Level", 1);
        Set(card, "Attack", 0);
        Set(card, "Defense", 0);
    }

    private static void UnknownBackrow(Fixture fixture)
    {
        fixture.Duel.Fields[1].SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0,
            (int)CardPosition.FaceDownDefence) { Controller = 1 };
    }

    private static int Desc(int id, int offset) { return id * 16 + offset; }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Is(ClientCard actual, ClientCard expected, string detail)
    {
        Require(actual == expected, detail + "; expected " + expected.Id + ", got " + actual.Id);
    }

    private static void Run(string name, Action test)
    {
        bool passed = false;
        string detail = "passed";
        try { test(); passed = true; }
        catch (Exception error) { detail = (error.InnerException ?? error).Message; }
        Results.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed }, { "detail", detail } });
        Console.WriteLine((passed ? "PASS " : "FAIL ") + name + ": " + detail);
    }

    private static void Effects()
    {
        Run("Zorc discards Rhino while preserving the next Spirit Message", () =>
        {
            var f = new Fixture();
            var zorc = f.Add(Zorc, CardLocation.Hand);
            var letter = f.Add(LetterI, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            Require(f.Activate(zorc, 0), "Zorc search rejected");
            Is(f.Select(HintMsg.Discard, letter, rhino), rhino, "Zorc lost its graveyard setup");
        });
        Run("Mandatory Doomdog resolution searches summonable Ruler without an activation flag", () =>
        {
            var f = new Fixture();
            var dog = f.Add(Doomdog, CardLocation.Grave);
            f.Add(Tour, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Grave);
            f.Chain(dog, Desc(Doomdog, 0), true);
            var ruler = Card(Ruler, CardLocation.Deck);
            Is(f.Select(HintMsg.AddToHand, Card(Necrofear, CardLocation.Deck), ruler), ruler,
                "Mandatory search ignored the available Ruler summon");
        });
        Run("Sentence acceleration preserves I and N and places L first", () =>
        {
            var f = new Fixture();
            var sentence = f.Add(Sentence, CardLocation.Grave);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(Sanctuary, CardLocation.SpellZone);
            f.Chain(sentence, Desc(Sentence, 1), true);
            var last = Card(LetterL, CardLocation.Deck);
            Is(f.Select(HintMsg.ToField, Card(LetterI, CardLocation.Deck), Card(LetterN, CardLocation.Deck),
                Card(LetterA, CardLocation.Deck), last), last, "Sentence blocked natural letter progression");
        });
        Run("Sentence next acceleration chooses missing A instead of duplicate L", () =>
        {
            var f = new Fixture();
            var sentence = f.Add(Sentence, CardLocation.Grave);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(LetterL, CardLocation.SpellZone);
            f.Chain(sentence, Desc(Sentence, 1), true);
            var a = Card(LetterA, CardLocation.Deck);
            Is(f.Select(HintMsg.ToField, Card(LetterI, CardLocation.Deck), a, Card(LetterN, CardLocation.Deck)), a,
                "Sentence failed to choose the last missing late letter");
        });
        Run("Ruler control selection belongs to resolving link rather than newest chain", () =>
        {
            var f = new Fixture();
            var ruler = f.Add(Ruler, CardLocation.Hand);
            var low = f.Add(Ash, CardLocation.MonsterZone, 1);
            var high = f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(ruler, Desc(Ruler, 1));
            f.AppendChain(low, Desc(Ash, 0));
            f.Duel.SolvingChainIndex = 1;
            f.Executor.SetCard(ExecutorType.Activate, low, Desc(Ash, 0));
            Is(f.Select(HintMsg.Control, low, high), high, "Ruler used stale candidate/latest-chain context");
        });
        Run("Zorc adverse die result preserves Board while Ruler offers a payoff", () =>
        {
            var f = new Fixture();
            var zorc = f.Add(Zorc, CardLocation.MonsterZone);
            var board = f.Add(Board, CardLocation.SpellZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(zorc, Desc(Zorc, 2), true);
            Is(f.Select(HintMsg.Destroy, board, zorc, ruler), ruler, "Adverse roll broke the Board instead of triggering Ruler");
        });
        Run("Muckraker target prompt precedes its resolution discard", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone);
            var ruler = f.Add(Ruler, CardLocation.Grave);
            var dog = f.Add(Doomdog, CardLocation.Grave);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            var letter = f.Add(LetterI, CardLocation.Hand);
            Require(f.Activate(muck, 0), "Useful Muckraker revival rejected");
            Is(f.Select(HintMsg.SpSummon, dog, ruler), ruler, "Revival target was confused with discard");
            f.Duel.SolvingChainIndex = 1;
            Is(f.Select(HintMsg.Discard, letter, rhino), rhino, "Resolution discard consumed a required letter");
            Require(f.Queued == 0, "Muckraker left a duplicated target/discard selector");
        });
        Run("Cherubini mill and boost are separate prompts", () =>
        {
            var f = new Fixture();
            var cherubini = f.Add(Cherubini, CardLocation.MonsterZone, 0, 5);
            f.Add(Ruler, CardLocation.Hand);
            Require(f.Activate(cherubini, 0), "Cherubini setup rejected");
            var rhino = Card(Rhino, CardLocation.Deck);
            Is(f.Select(HintMsg.ToGrave, Card(Tour, CardLocation.Deck), rhino), rhino, "Cherubini failed to mill Rhino");
            Is(f.Select(HintMsg.Faceup, cherubini), cherubini, "Cherubini lost its boost target");
            Require(f.Queued == 0, "Cherubini left a duplicate selector");
        });
        Run("S:P quick effect preserves Ruler across two separate REMOVE prompts", () =>
        {
            var f = new Fixture();
            var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(enemy, Desc(Baronne, 0));
            Require(f.Activate(sp, 1), "S:P response rejected");
            Is(f.Select(HintMsg.Remove, ruler, sp), sp, "S:P failed to preserve the active Ruler");
            Is(f.Select(HintMsg.Remove, ruler, enemy), enemy, "S:P second prompt consumed its own Ruler");
            Require(f.Queued == 0, "S:P left a duplicated target selector");
        });
        Run("Hope Harbinger never negates our own draw spell", () =>
        {
            var f = new Fixture();
            var hope = f.Add(Hope, CardLocation.MonsterZone);
            var pot = f.Add(Pot, CardLocation.SpellZone);
            f.Chain(pot, Desc(Pot, 0));
            Require(!f.Activate(hope, 0), "Hope Harbinger chained to its own Pot of Greed");
            Require(f.Queued == 0, "Rejected negate left a queued response");
        });
        Run("Hope Harbinger accepts an opponent field spell effect", () =>
        {
            var f = new Fixture();
            var hope = f.Add(Hope, CardLocation.MonsterZone);
            var pot = f.Add(Pot, CardLocation.SpellZone, 1);
            f.Chain(pot, Desc(Pot, 0));
            Require(f.Activate(hope, 0), "Opponent draw spell was left unopposed");
        });
        Run("Machinex keeps its monster interaction instead of entering an unusable scale", () =>
        {
            var f = new Fixture();
            f.Duel.Phase = DuelPhase.Standby;
            var machinex = f.Add(Machinex, CardLocation.MonsterZone);
            machinex.RawOverlays.AddRange(new[] { Darius, Tour, Doomdog });
            Require(!f.Activate(machinex, 3), "Machinex moved itself to an unusable Pendulum Zone");
        });
        Run("Machinex accepts its actual absorption description on an enemy activation", () =>
        {
            var f = new Fixture();
            var machinex = f.Add(Machinex, CardLocation.MonsterZone);
            machinex.RawOverlays.AddRange(new[] { Darius, Tour, Doomdog });
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(enemy, Desc(Baronne, 0));
            Require(f.Activate(machinex, 2), "Machinex absorption rejected");
            f.Duel.SolvingChainIndex = 2;
            var selected = f.Select(HintMsg.RemoveXyz, 2, 2, Card(Darius, CardLocation.Overlay),
                Card(Tour, CardLocation.Overlay), Card(Doomdog, CardLocation.Overlay));
            Require(selected.Count == 2, "Machinex did not pay its two-material resolution requirement");
        });
        Run("Dingirsu chooses send-to-grave by offered option identity", () =>
        {
            var f = new Fixture();
            var dingirsu = f.Add(Dingirsu, CardLocation.MonsterZone);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(dingirsu, -1);
            int option = f.AI.OnSelectOption(new[] { Desc(Dingirsu, 2), Desc(Dingirsu, 1) });
            Require(option == 1, "Dingirsu assumed option index zero meant removal");
        });
        Run("Dingirsu mandatory-style resolution removes an opposing card without activation flags", () =>
        {
            var f = new Fixture();
            var dingirsu = f.Add(Dingirsu, CardLocation.MonsterZone);
            var low = f.Add(Ash, CardLocation.MonsterZone, 1);
            var high = f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(dingirsu, -1, true);
            Is(f.Select(HintMsg.ToGrave, low, high), high, "Dingirsu lacked a resolution-owned removal choice");
        });
        Run("Rage Abominator cannot destroy our activating monster through its grave effect", () =>
        {
            var f = new Fixture();
            var rage = f.Add(Rage, CardLocation.Grave);
            f.Add(Abomination, CardLocation.MonsterZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            f.Chain(ruler, Desc(Ruler, 0));
            Require(!f.Activate(rage, 1), "Rage grave effect destroyed our own activating monster");
        });
        Run("Rage destruction selection does not sacrifice an immune message instead of Ruler", () =>
        {
            var f = new Fixture();
            var rage = f.Add(Rage, CardLocation.MonsterZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var letter = f.Add(LetterL, CardLocation.MonsterZone);
            MessageMonster(letter);
            f.Add(Sanctuary, CardLocation.SpellZone);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Chain(rage, Desc(Rage, 0), true);
            Is(f.Select(HintMsg.Destroy, letter, rage, ruler), ruler, "Rage chose a message that cannot pay its destruction requirement");
        });
        Run("Link material selection preserves the active message when expendable bodies suffice", () =>
        {
            var f = new Fixture();
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            f.Add(Board, CardLocation.SpellZone);
            var tour = f.Add(Tour, CardLocation.MonsterZone);
            var dog = f.Add(Doomdog, CardLocation.MonsterZone);
            f.Add(Pot, CardLocation.SpellZone, 1);
            f.Add(Rhino, CardLocation.Hand);
            Require(f.Summon(Phoenix), "Useful Phoenix summon rejected");
            var chosen = f.Select(HintMsg.LinkMaterial, 2, 2, letter, tour, dog);
            Require(!chosen.Contains(letter), "Link material fallback consumed a Spirit Message");
        });
        Run("Unicorn refuses a removal line whose only target is our Board package", () =>
        {
            var f = new Fixture();
            var unicorn = f.Add(Unicorn, CardLocation.MonsterZone);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(LetterI, CardLocation.SpellZone);
            f.Add(Rhino, CardLocation.Hand);
            Require(!f.Activate(unicorn, 0), "Unicorn activated with no worthwhile enemy target");
            Require(f.Queued == 0, "Rejected Unicorn effect left selectors");
        });
        Run("Abomination declines an optional pop that only breaks our Board", () =>
        {
            var f = new Fixture();
            var abomination = f.Add(Abomination, CardLocation.MonsterZone);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(LetterL, CardLocation.SpellZone);
            f.Duel.Phase = DuelPhase.End;
            Require(!f.Activate(abomination, 2), "Abomination destroyed its own winning engine without a payoff");
        });
        Run("Cherubini is a useful opening summon from Tour Guide and Doomdog", () =>
        {
            var f = new Fixture();
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.Summon(Cherubini), "Opening Cherubini route rejected");
        });
        Run("Phoenix is held when no opposing backrow needs removal", () =>
        {
            var f = new Fixture();
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Rhino, CardLocation.MonsterZone);
            f.Add(Malice, CardLocation.Hand);
            Require(!f.Summon(Phoenix), "Phoenix consumed two bodies without a target or route");
        });
        Run("Dharc is held when there is no opposing DARK graveyard target", () =>
        {
            var f = new Fixture();
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Rhino, CardLocation.MonsterZone);
            Require(!f.Summon(Dharc), "Dharc consumed two bodies without a useful revival");
        });
        Run("S:P holds its optional first effect when direct attacks already win", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Fields[1].LifePoints = 2000;
            var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
            f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Ash, CardLocation.Grave, 1);
            Require(!f.Activate(sp, 0), "S:P blocked an available direct lethal just to remove a graveyard card");
        });
        Run("S:P can use its first effect after the battle opportunity has passed", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Main2;
            f.Duel.Fields[1].LifePoints = 2000;
            var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
            f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Ash, CardLocation.Grave, 1);
            Require(f.Activate(sp, 0), "S:P unnecessarily rejected useful post-battle removal");
        });
        Run("Darius remains a fallback when Cherubini is no longer in the Extra Deck", () =>
        {
            var f = new Fixture();
            foreach (var card in f.Bot.ExtraDeck.Where(c => c.Id == Cherubini).ToArray()) f.Bot.ExtraDeck.Remove(card);
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.Summon(Darius), "Unavailable Cherubini permanently suppressed Darius/Machinex fallback");
        });
        Run("Darius bridges to Machinex with both Rhino copies already drawn", () =>
        {
            var f = new Fixture();
            f.Add(Rhino, CardLocation.Hand);
            f.Add(Rhino, CardLocation.Hand);
            var tour = f.Add(Tour, CardLocation.MonsterZone);
            var dog = f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.Summon(Darius), "No-mill Darius route rejected");
            var materials = f.Select(HintMsg.XyzMaterial, 2, 2, dog, tour);
            Require(materials.Contains(tour) && materials.Contains(dog), "Darius lost its level-three materials");
            f.Bot.MonsterZone[tour.Sequence] = null;
            f.Bot.MonsterZone[dog.Sequence] = null;
            f.AI.OnSpSummoning();
            var darius = f.Add(Darius, CardLocation.MonsterZone);
            darius.RawOverlays.AddRange(new[] { Tour, Doomdog });
            Require(f.Summon(Machinex), "Darius failed to become Machinex");
            Is(f.Select(HintMsg.XyzMaterial, darius), darius, "Machinex material was not its D/D/D bridge");
        });
        Run("Muckraker Fiend lock survives a lost revival target and resets next turn", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
            var ruler = f.Add(Ruler, CardLocation.Grave);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            Require(f.Activate(muck, 0), "Muckraker activation rejected");
            Is(f.Select(HintMsg.SpSummon, ruler), ruler, "Muckraker failed to target Ruler");
            // An opponent removes the target, but the non-negated resolution still
            // discards and establishes the script's Fiend-only restriction.
            f.Bot.Graveyard.Remove(ruler);
            ruler.Location = CardLocation.Removed;
            f.Bot.Banished.Add(ruler);
            f.Duel.SolvingChainIndex = 1;
            Is(f.Select(HintMsg.Discard, rhino), rhino, "Muckraker lost the resolution discard");
            f.EndChain();
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(!f.Summon(Cherubini), "Muckraker lost its lock when revival failed");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Summon(Cherubini), "Fiend lock incorrectly persisted into the next turn");
        });
        Run("Effect-negated Muckraker does not invent a Fiend lock", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
            f.Add(Ruler, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Hand);
            Require(f.Activate(muck, 0), "Muckraker activation rejected");
            f.EndChain(true);
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.Summon(Cherubini), "Negated effect incorrectly established a Fiend lock");
        });
        Run("Muckraker cannot be used as Link material in its Link Summon turn", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
            f.AI.OnMove(muck, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
            f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Malice, CardLocation.Hand);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(!f.Summon(Unicorn), "Planner consumed a newly Link Summoned Muckraker");
        });
        Run("Sentence placement and recovery share their once-per-turn use", () =>
        {
            var f = new Fixture();
            var first = f.Add(Sentence, CardLocation.SpellZone);
            var second = f.Add(Sentence, CardLocation.SpellZone);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(Ruler, CardLocation.Grave);
            Require(f.Activate(first, 1), "Sentence acceleration rejected");
            f.EndChain();
            Require(!f.Activate(second, 0), "Sentence allowed recovery after already placing a letter");
            Require(!f.Activate(second, 1), "Second Sentence bypassed the shared once-per-turn placement limit");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Activate(second, 1), "Sentence's shared use did not reset next turn");
        });
        Run("Ruler placement avoids Cherubini's effect-destruction protection when possible", () =>
        {
            var f = new Fixture();
            f.Add(Cherubini, CardLocation.MonsterZone, 0, 5);
            int available = (1 << 0) | (1 << 2) | (1 << 4);
            int place = f.Executor.OnSelectPlace(Ruler, 0, CardLocation.MonsterZone, available);
            Require(place == (1 << 4), "Ruler was placed in a protected lane despite an unlinked lane being available");
        });
        Run("Rejected Muckraker activation does not discard the only Spirit Message", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone);
            f.Add(Ruler, CardLocation.Grave);
            f.Add(LetterI, CardLocation.Hand);
            Require(!f.Activate(muck, 0), "Muckraker spent the only natural next letter");
            Require(f.Queued == 0, "Rejected revival left selectors");
        });
        Run("Dharc material plan frees an occupied Extra Monster Zone", () =>
        {
            var f = new Fixture();
            var dingirsu = f.Add(Dingirsu, CardLocation.MonsterZone, 0, 5);
            var stolen = f.Add(70088809, CardLocation.MonsterZone, 0, 0);
            var guide = f.Add(Tour, CardLocation.MonsterZone, 0, 1);
            f.Add(Zorc, CardLocation.Grave, 1);
            // Native pilot v2 repeatedly planned stolen Harmonia + Tour Guide,
            // although Dingirsu occupied the only usable Extra Monster Zone.
            // The host could offer Dharc using Dingirsu instead. Either preserve
            // the more valuable Dingirsu or explicitly free its occupied zone.
            if (f.Summon(Dharc))
            {
                var chosen = f.Select(HintMsg.LinkMaterial, 2, 2, stolen, guide, dingirsu);
                Require(chosen.Contains(dingirsu), "Dharc retained the blocking Dingirsu and had no legal destination");
            }
        });
        Run("Direct battle skips zero-ATK messages before a real attacker", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Battle;
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            letter.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 0;
            ruler.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
            var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
            battle.AttackableCards.Add(letter);
            battle.AttackableCards.Add(ruler);
            f.Duel.BattlePhase = battle;
            var action = f.AI.OnSelectBattleCmd(battle);
            Require(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index == 1,
                "A Spirit Message attacked first and exposed a pointless battle-response window");
        });
        Run("Only-message battle board advances phase instead of declaring a zero-damage attack", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Battle;
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
            battle.AttackableCards.Add(letter);
            f.Duel.BattlePhase = battle;
            var action = f.AI.OnSelectBattleCmd(battle);
            Require(action.Action != BattlePhaseAction.BattleAction.Attack, "The executor attacked with its only Spirit Message");
        });
        Run("Message battle callback also rejects direct attacks through existing defenders", () =>
        {
            var f = new Fixture();
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            letter.CanDirectAttack = true;
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(f.Executor.OnSelectAttackTarget(letter, new[] { enemy }) == null,
                "The base direct-attack fallback bypassed message protection");
        });
        Run("Resolved Droll prevents spending two cards on Zorc's search", () =>
        {
            var f = new Fixture();
            var bird = f.Add(94145021, CardLocation.Grave, 1);
            f.Chain(bird, Desc(94145021, 0), true);
            f.EndChain();
            var zorc = f.Add(Zorc, CardLocation.Hand);
            f.Add(Rhino, CardLocation.Hand);
            Require(!f.Activate(zorc, 0), "Zorc spent two cards on a known blocked search");
            Require(f.Queued == 0, "Rejected search left selectors");
        });
        Run("Droll does not prevent Mastery recovering an existing Board from the graveyard", () =>
        {
            var f = new Fixture();
            var bird = f.Add(94145021, CardLocation.Grave, 1);
            f.Chain(bird, Desc(94145021, 0), true);
            f.EndChain();
            var mastery = f.Add(Mastery, CardLocation.Hand);
            f.Add(Rhino, CardLocation.Hand);
            var board = f.Add(Board, CardLocation.Grave);
            Require(f.Activate(mastery, 0), "Mastery lost its legal graveyard recovery under Droll");
            f.Duel.SolvingChainIndex = 1;
            Is(f.Select(HintMsg.AddToHand, board), board, "Mastery did not recover Board");
        });
        Run("A rejected Zorc offer does not consume its later valid search", () =>
        {
            var f = new Fixture();
            var zorc = f.Add(Zorc, CardLocation.Hand);
            f.Add(LetterI, CardLocation.Hand);
            Require(!f.Activate(zorc, 0), "Zorc discarded a required letter without a good payoff");
            f.Add(Rhino, CardLocation.Hand);
            Require(f.Activate(zorc, 0), "Earlier rejected offer incorrectly marked Zorc as used");
        });
        Run("Unusable material plan cancels once and does not repeat the unchanged summon", () =>
        {
            var f = new Fixture();
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var zorc = f.Add(Zorc, CardLocation.MonsterZone);
            f.Add(Rhino, CardLocation.Hand);
            f.Add(Pot, CardLocation.SpellZone, 1);
            Require(f.Summon(Phoenix), "Useful Phoenix summon rejected");
            // The engine can apply material restrictions absent from our shallow
            // prediction. It offers a cancelable set excluding the cheap pair.
            var response = f.AI.OnSelectCard(new[] { ruler, zorc }, 2, 2, HintMsg.LinkMaterial, true);
            Require(response != null && response.Count == 0, "Executor spent unplanned bosses instead of canceling");
            Require(!f.Summon(Phoenix), "Canceled material plan repeated immediately without a state change");
            var changed = f.Add(Malice, CardLocation.Grave);
            f.AI.OnMove(changed, 0, (int)CardLocation.Hand, 0, (int)CardLocation.Grave);
            Require(f.Summon(Phoenix), "A later observed movement never retired the failed-summon suppression");
        });
        Run("A field Dark Spirit can pay its cost to open a full monster zone", () =>
        {
            foreach (int id in new[] { Malice, Banishment })
            {
                var f = new Fixture();
                var spirit = f.Add(id, CardLocation.MonsterZone);
                f.Add(Tour, CardLocation.MonsterZone);
                f.Add(Rhino, CardLocation.MonsterZone);
                f.Add(Doomdog, CardLocation.MonsterZone);
                f.Add(Zorc, CardLocation.MonsterZone);
                f.Add(Ruler, CardLocation.Grave);
                var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
                f.Chain(enemy, Desc(Baronne, 0));
                Require(f.Activate(spirit, 0), "Field Spirit " + id + " ignored the monster zone freed by its own cost");
            }
        });
        Run("A hand Dark Spirit does not claim that its cost frees a full monster zone", () =>
        {
            foreach (int id in new[] { Malice, Banishment })
            {
                var f = new Fixture();
                var spirit = f.Add(id, CardLocation.Hand);
                f.Add(Tour, CardLocation.MonsterZone);
                f.Add(Rhino, CardLocation.MonsterZone);
                f.Add(Doomdog, CardLocation.MonsterZone);
                f.Add(Zorc, CardLocation.MonsterZone);
                f.Add(Curse, CardLocation.MonsterZone);
                f.Add(Ruler, CardLocation.Grave);
                var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
                f.Chain(enemy, Desc(Baronne, 0));
                Require(!f.Activate(spirit, 0), "Hand Spirit " + id + " incorrectly assumed its cost opened a monster zone");
            }
        });
        Run("Muckraker replacement does not mistake cheap backrow for a safe Fiend tribute", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone);
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(8324284, CardLocation.SpellZone);
            Require(!f.AI.OnSelectEffectYn(muck, 96),
                "Muckraker accepted a replacement using its backrow as proof of a non-message Fiend tribute");
        });
        Run("Muckraker replacement accepts a real expendable Fiend and selects it", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone);
            var dog = f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.AI.OnSelectEffectYn(muck, 96), "Muckraker rejected an available expendable Fiend tribute");
            Is(f.Select(HintMsg.DestroyReplace, dog), dog, "Muckraker did not use its expendable Fiend");
        });
        Run("Muckraker declines replacement while a message could become the only legal tribute", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone);
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            f.Add(Doomdog, CardLocation.MonsterZone);
            // Public client state cannot prove that Doomdog is not simultaneously
            // marked for destruction and absent from the later tribute offer.
            Require(!f.AI.OnSelectEffectYn(muck, 96), "Muckraker risked a mandatory later message tribute");
        });
        Run("Cherubini declines replacement while a Board card could become the only legal payment", () =>
        {
            var f = new Fixture();
            var cherubini = f.Add(Cherubini, CardLocation.MonsterZone);
            f.Add(Board, CardLocation.SpellZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(!f.AI.OnSelectEffectYn(cherubini, 96), "Cherubini risked sending the Board as a mandatory replacement");
        });
        Run("Darius can battle a stronger vanilla monster when its pop is useful and LP survive", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Battle;
            f.Bot.LifePoints = 8000;
            var darius = f.Add(Darius, CardLocation.MonsterZone);
            darius.RawOverlays.AddRange(new[] { Tour, Doomdog });
            f.Add(89631139, CardLocation.MonsterZone, 1);
            var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
            battle.AttackableCards.Add(darius);
            f.Duel.BattlePhase = battle;
            Require(f.AI.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
                "Darius failed to use its battle destruction line against a stronger vanilla monster");
        });
        Run("Darius does not take lethal battle damage merely because it prevents its own destruction", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.Battle;
            f.Bot.LifePoints = 500;
            var darius = f.Add(Darius, CardLocation.MonsterZone);
            darius.RawOverlays.AddRange(new[] { Tour, Doomdog });
            f.Add(89631139, CardLocation.MonsterZone, 1);
            var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
            battle.AttackableCards.Add(darius);
            f.Duel.BattlePhase = battle;
            Require(f.AI.OnSelectBattleCmd(battle).Action != BattlePhaseAction.BattleAction.Attack,
                "Darius confused battle indestructibility with damage prevention");
        });
        Run("Machinex is not delayed for a Darius battle line that would lose on damage", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Bot.LifePoints = 500;
            var darius = f.Add(Darius, CardLocation.MonsterZone);
            darius.RawOverlays.AddRange(new[] { Tour, Doomdog });
            f.Add(89631139, CardLocation.MonsterZone, 1);
            Require(f.Summon(Machinex), "Machinex waited for an unusable lethal-damage Darius battle");
        });
        Run("Charity preserves sole Sentence and Judgment over a recoverable late letter", () =>
        {
            foreach (int id in new[] { LetterA, LetterL })
            {
                var f = new Fixture();
                f.Add(Board, CardLocation.SpellZone);
                var charity = f.Add(Charity, CardLocation.SpellZone);
                var letter = f.Add(id, CardLocation.Hand);
                var sentence = f.Add(Sentence, CardLocation.Hand);
                var judgment = f.Add(41420027, CardLocation.Hand);
                var rhino = f.Add(Rhino, CardLocation.Hand);
                f.Chain(charity, Desc(Charity, 0), true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, sentence, judgment, letter, rhino);
                Require(chosen.Contains(rhino) && chosen.Contains(letter),
                    "Charity discarded essential protection/acceleration instead of recoverable late letter " + id);
            }
        });
        Run("Charity still preserves the naturally due I despite available recovery", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterI, CardLocation.Hand);
            var sentence = f.Add(Sentence, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, sentence, judgment, letter, rhino);
            Require(!chosen.Contains(letter), "Charity stranded the next natural Board placement");
        });
        Run("Charity preserves late letters when no recovery card is available", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            var pot = f.Add(Pot, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, judgment, letter, rhino, pot);
            Require(!chosen.Contains(letter), "Late-letter discard assumed unavailable recovery");
        });
        Run("Charity preserves the fourth missing letter of an imminent Board win", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            f.Add(LetterI, CardLocation.SpellZone);
            f.Add(LetterN, CardLocation.SpellZone);
            f.Add(LetterA, CardLocation.SpellZone);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var sentence = f.Add(Sentence, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, sentence, judgment, letter, rhino);
            Require(!chosen.Contains(letter), "Charity sacrificed an imminent fourth letter");
        });
        Run("Charity does not discard a late letter together with its only Sentence recovery", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var sentence = f.Add(Sentence, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, sentence, letter, judgment);
            Require(!(chosen.Contains(letter) && chosen.Contains(sentence)),
                "Independent discard scores removed both the letter and its only recovery route");
        });
        Run("An existing Mastery graveyard recycle makes a late letter recoverable", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Add(Board, CardLocation.SpellZone);
            f.Add(Mastery, CardLocation.Grave);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            var pot = f.Add(Pot, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, judgment, letter, rhino, pot);
            Require(chosen.Contains(rhino) && chosen.Contains(letter),
                "Charity failed to preserve protection despite existing Mastery recovery");
        });
        Run("Phoenix preserves an active Ruler recovery plan against unknown backrow", () =>
        {
            var f = new Fixture();
            f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Malice, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Hand);
            f.Add(89631139, CardLocation.MonsterZone, 1);
            UnknownBackrow(f);
            Require(!f.Summon(Phoenix), "Phoenix consumed the live Ruler plan just to probe unknown backrow");
        });
        Run("Phoenix can spend Ruler to remove a visible relevant floodgate", () =>
        {
            var f = new Fixture();
            f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Malice, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Hand);
            f.Add(89631139, CardLocation.MonsterZone, 1);
            f.Add(30241314, CardLocation.SpellZone, 1);
            Require(f.Summon(Phoenix), "Ruler protection incorrectly blocked removal of visible Macro Cosmos");
        });
        Run("Phoenix may use a disabled Ruler against unknown backrow", () =>
        {
            var f = new Fixture();
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            Set(ruler, "Disabled", 1);
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Malice, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Hand);
            f.Add(89631139, CardLocation.MonsterZone, 1);
            UnknownBackrow(f);
            Require(f.Summon(Phoenix), "Planner preserved a disabled Ruler at the expense of a useful removal line");
        });
        Run("Phoenix can use spare bodies while preserving the live Ruler", () =>
        {
            var f = new Fixture();
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var guide = f.Add(Tour, CardLocation.MonsterZone);
            var dog = f.Add(Doomdog, CardLocation.MonsterZone);
            f.Add(Malice, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Hand);
            f.Add(89631139, CardLocation.MonsterZone, 1);
            UnknownBackrow(f);
            Require(f.Summon(Phoenix), "Ruler preservation incorrectly suppressed the spare-body Phoenix route");
            var chosen = f.Select(HintMsg.LinkMaterial, 2, 2, ruler, guide, dog);
            Require(!chosen.Contains(ruler), "Phoenix consumed Ruler despite spare materials");
        });
        Run("Royal Decree prevents treating a retained Sentence as usable letter recovery", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            f.Add(51452091, CardLocation.SpellZone, 1);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var sentence = f.Add(Sentence, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, letter, sentence, judgment, rhino);
            Require(!chosen.Contains(letter), "Letter recovery relied on a Sentence negated by Royal Decree");
        });
        Run("A Zorc discard does not rely on hand Mastery while Imperial Order prevents its activation", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            f.Add(61740673, CardLocation.SpellZone, 1);
            var zorc = f.Add(Zorc, CardLocation.Hand);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var mastery = f.Add(Mastery, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            Require(f.Activate(zorc, 0), "Zorc's monster effect was incorrectly prevented by Imperial Order");
            var chosen = f.Select(HintMsg.Discard, 1, 1, letter, mastery, judgment);
            Require(!chosen.Contains(letter), "Letter recovery relied on a hand Mastery the bot cannot activate");
        });
        Run("Macro Cosmos does not turn a discarded letter into recoverable graveyard fuel", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            f.Add(30241314, CardLocation.SpellZone, 1);
            var charity = f.Add(Charity, CardLocation.SpellZone);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var sentence = f.Add(Sentence, CardLocation.Hand);
            var judgment = f.Add(41420027, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            f.Chain(charity, Desc(Charity, 0), true);
            var chosen = f.Select(HintMsg.Discard, 2, 2, letter, sentence, judgment, rhino);
            Require(!chosen.Contains(letter), "Letter discard ignored its known banish replacement");
        });
    }

    private static void KaDiabound()
    {
        foreach (int source in new[] { Zorc, Mastery, Doomdog })
        {
            Run(NamedCard.Get(source).Name + " accesses Ka for immediate removal", () =>
            {
                var f = new Fixture();
                f.Add(Board, CardLocation.SpellZone);
                f.Add(Baronne, CardLocation.MonsterZone, 1);
                var search = f.Add(source, source == Mastery ? CardLocation.SpellZone : CardLocation.Grave);
                // Octhros is mandatory and has no script description.
                f.Chain(search, source == Doomdog ? -1 : Desc(source, 0), true);
                var ka = Card(Ka, CardLocation.Deck);
                Is(f.Select(HintMsg.AddToHand, Card(Ruler, CardLocation.Deck), ka), ka,
                    "Search missed a live removal and Trap search");
            });
        }
        Run("An uncontested Octhros still finds a live Ruler before Ka", () =>
        {
            var f = new Fixture();
            var dog = f.Add(Doomdog, CardLocation.Grave);
            f.Add(Tour, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Grave);
            f.Chain(dog, -1, true);
            var ruler = Card(Ruler, CardLocation.Deck);
            Is(f.Select(HintMsg.AddToHand, Card(Ka, CardLocation.Deck), ruler), ruler, "Lost the Ruler opening");
        });
        Run("Ka targets a public enemy ahead of our own Octhros in either order", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var ka = f.Add(Ka, CardLocation.Hand);
                var dog = f.Add(Doomdog, CardLocation.MonsterZone);
                var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
                Require(f.Activate(ka, 0), "Ka declined enemy removal");
                var offers = reverse ? new[] { enemy, dog } : new[] { dog, enemy };
                Is(f.Select(HintMsg.Destroy, offers), enemy, "Ka spent our own starter");
                Require(f.Queued == 0, "Ka left an extra destruction selector");
            }
        });
        Run("Ka declines a lone message and can spend the next Octhros offer", () =>
        {
            var f = new Fixture();
            f.Add(Board, CardLocation.SpellZone);
            f.Add(Sanctuary, CardLocation.SpellZone);
            var letter = f.Add(LetterI, CardLocation.MonsterZone);
            MessageMonster(letter);
            var ka = f.Add(Ka, CardLocation.Hand);
            Require(!f.AI.OnSelectEffectYn(ka, Desc(Ka, 0)) && f.Queued == 0, "Ka risked a Spirit Message");
            var dog = f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.Activate(ka, 0), "Rejected offer consumed Ka");
            Is(f.Select(HintMsg.Destroy, letter, dog), dog, "Ka missed Octhros");
        });
        Run("Ka frees its own zone using Rhino instead of a protected Fiend", () =>
        {
            var f = new Fixture();
            var ka = f.Add(Ka, CardLocation.Hand);
            var dog = f.Add(Doomdog, CardLocation.MonsterZone);
            var rhino = f.Add(Rhino, CardLocation.MonsterZone);
            var other = f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Zorc, CardLocation.MonsterZone);
            f.Add(Tour, CardLocation.MonsterZone);
            Require(f.Activate(ka, 0), "Ka ignored the zone freed by Rhino");
            Is(f.Select(HintMsg.Destroy, dog, other, rhino), rhino, "Rhino protects all other Fiends");
        });
        Run("Ka applies its lock even after target loss and resets next turn", () =>
        {
            var f = new Fixture();
            var ka = f.Add(Ka, CardLocation.Hand);
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(f.Activate(ka, 0), "Ka rejected");
            Is(f.Select(HintMsg.Destroy, enemy), enemy, "Ka failed to target");
            f.Target(enemy);
            f.Duel.Fields[1].MonsterZone[enemy.Sequence] = null;
            enemy.Location = CardLocation.Removed;
            f.Duel.Fields[1].Banished.Add(enemy);
            f.EndChain();
            f.Add(Ash, CardLocation.Grave, 1);
            Require(f.Activate(f.Add(83764718, CardLocation.Hand), 0), "Ka wrongly excluded a Zombie revival");
            f.EndChain();
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(!f.Summon(Cherubini), "Ka allowed a Fairy after failed destruction");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Summon(Cherubini), "Ka lock persisted across turns");
        });
        Run("Negated Ka spends its summon use without imposing a summon lock", () =>
        {
            var f = new Fixture();
            var ka = f.Add(Ka, CardLocation.Hand);
            var other = f.Add(Ka, CardLocation.Hand);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(f.Activate(ka, 0), "Ka activation rejected");
            f.EndChain(true);
            Require(!f.Activate(other, 0), "Second Ka repeated a negated hand effect");
            f.Add(Tour, CardLocation.MonsterZone);
            f.Add(Doomdog, CardLocation.MonsterZone);
            Require(f.Summon(Cherubini), "Negated Ka incorrectly locked Special Summons");
        });
        Run("Ka search follows the resolving link and prioritizes Wave", () =>
        {
            var f = new Fixture();
            var ka = f.Add(Ka, CardLocation.MonsterZone);
            Require(f.Activate(ka, 1), "Ka search rejected");
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.AppendChain(enemy, Desc(Baronne, 0));
            f.Duel.SolvingChainIndex = 1;
            f.Executor.SetCard(ExecutorType.Activate, enemy, Desc(Baronne, 0));
            var wave = Card(Wave, CardLocation.Deck);
            Is(f.Select(HintMsg.AddToHand, Card(Camouflage, CardLocation.Deck), wave), wave, "Ka missed Wave");
            Require(f.Queued == 0, "Ka left an extra search selector");
        });
        Run("Ka search is independent of the summon and cannot retry after Ash", () =>
        {
            var f = new Fixture();
            var ka = f.Add(Ka, CardLocation.Hand);
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(f.Activate(ka, 0), "Ka summon rejected");
            f.Target(enemy);
            f.EndChain();
            f.Bot.Hand.Remove(ka);
            ka.Location = CardLocation.MonsterZone;
            f.Bot.MonsterZone[0] = ka;
            Require(f.Activate(ka, 1), "Hand activation blocked the summon trigger");
            f.AppendChain(f.Add(Ash, CardLocation.Grave, 1), Desc(Ash, 0));
            f.Duel.NegatedChainIndexList.Add(1);
            f.EndChain();
            var second = f.Add(Ka, CardLocation.MonsterZone);
            Require(!f.Activate(second, 1) && f.Queued == 0, "Negated search left a retry or stale prompt");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Activate(second, 1), "Ka search did not reset next turn");
        });
        Run("A resolved Droll blocks the Ka search but leaves removal available", () =>
        {
            var f = new Fixture();
            f.Chain(f.Add(94145021, CardLocation.Grave, 1), Desc(94145021, 0), true);
            f.EndChain();
            var ka = f.Add(Ka, CardLocation.MonsterZone);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(!f.Activate(ka, 1), "Ka tried adding a Trap under Droll");
            Require(f.Activate(f.Add(Ka, CardLocation.Hand), 0), "Droll incorrectly prevented removal");
        });
        Run("An idle Dark Spirit enables Ka but a live revival stays in hand", () =>
        {
            foreach (int id in new[] { Malice, Banishment })
            {
                foreach (bool live in new[] { true, false })
                {
                    var f = new Fixture();
                    var ka = f.Add(Ka, CardLocation.Hand);
                    var spirit = f.Add(id, CardLocation.Hand);
                    if (live) f.Add(Ruler, CardLocation.Grave);
                    var main = new MainPhase { CanEndPhase = true };
                    main.SummonableCards.Add(spirit);
                    f.Duel.MainPhase = main;
                    var action = f.AI.OnSelectIdleCmd(main).Action;
                    if (live)
                    {
                        Require(action == MainPhaseAction.MainAction.ToEndPhase, "Spent a live Spirit revival");
                        continue;
                    }
                    Require(action == MainPhaseAction.MainAction.Summon, "Idle Spirit did not open Ka");
                    f.Bot.Hand.Remove(spirit);
                    spirit.Location = CardLocation.MonsterZone;
                    f.Bot.MonsterZone[0] = spirit;
                    Require(f.Activate(ka, 0), "Ka declined the summoned Spirit");
                    Is(f.Select(HintMsg.Destroy, spirit), spirit, "Ka lost the Spirit destruction target");
                }
            }
        });
        Run("Muckraker defers to the only live Ka against a Warwolf", () =>
        {
            foreach (bool reversed in new[] { true, false })
            {
                var f = new Fixture();
                f.Duel.Turn = 3;
                var muck = f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
                f.Duel.Fields[1].LifePoints = 8000;
                var enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var spent = f.Add(Ruler, CardLocation.Grave);
                Require(f.Activate(spent, 1), "Could not establish the spent return effect");
                f.EndChain(true);
                f.Move(spent, CardLocation.MonsterZone);
                f.Add(Rhino, CardLocation.Grave);
                var ka = f.Add(Ka, CardLocation.Hand);
                f.Add(LetterN, CardLocation.Hand);
                var main = new MainPhase { CanEndPhase = true };
                foreach (var offered in reversed ? new[] { ka, muck } : new[] { muck, ka })
                {
                    main.ActivableCards.Add(offered);
                    main.ActivableDescs.Add(Desc(offered.Id, 0));
                    main.ActivableIndexes.Add(offered == ka ? 4 : 2);
                }
                f.Duel.MainPhase = main;
                var action = f.AI.OnSelectIdleCmd(main);
                Require(action.Action == MainPhaseAction.MainAction.Activate && action.Index == 4,
                    "Muckraker would have discarded Ka instead of removing Warwolf");
                f.Announce(ka, 0);
                Is(f.Select(HintMsg.Destroy, f.Bot.MonsterZone[0], enemy), enemy, "Ka did not clear Warwolf");
            }
        });
        Run("Muckraker keeps Wave when its only Level 8 target is leaving the graveyard", () =>
        {
            var f = new Fixture();
            var muck = f.Add(Muckraker, CardLocation.MonsterZone);
            var ka = f.Add(Ka, CardLocation.Grave);
            var wave = f.Add(Wave, CardLocation.Hand);
            var malice = f.Add(Malice, CardLocation.Hand);
            Require(f.Activate(muck, 0), "Muckraker declined Ka");
            Is(f.Select(HintMsg.SpSummon, f.Add(Rhino, CardLocation.Grave), ka), ka, "Muckraker lost Ka");
            f.Target(ka);
            f.Duel.SolvingChainIndex = 1;
            Is(f.Select(HintMsg.Discard, wave, malice), malice, "Discard stranded Wave after Ka left the graveyard");
        });
        Run("Board keeps its last Sanctuary slot against both Ka and Wave", () =>
        {
            var f = new Fixture();
            foreach (int id in new[] { Board, LetterI, LetterN, LetterA, Sentence, Sanctuary })
                f.Add(id, CardLocation.SpellZone);
            foreach (int id in new[] { Ruler, Curse, Zorc, Necrofear }) f.Add(id, CardLocation.MonsterZone);
            f.Add(Ka, CardLocation.Grave);
            f.Add(69247929, CardLocation.MonsterZone, 1);
            Require(!f.Activate(f.Add(Wave, CardLocation.Grave), 1), "Wave crowded out L");
            Require(!f.Activate(f.Add(Ka, CardLocation.Hand), 0), "Ka crowded out L");
        });
    }

    private static void SpiralWave()
    {
        Run("Charity prepares Ka and Wave together while keeping the Board opening", () =>
        {
            var f = new Fixture();
            f.Chain(f.Add(Charity, CardLocation.SpellZone), Desc(Charity, 0), true);
            var ka = f.Add(Ka, CardLocation.Hand);
            var wave = f.Add(Wave, CardLocation.Hand);
            var chosen = f.Select(HintMsg.Discard, 2, 2, f.Add(Board, CardLocation.Hand),
                f.Add(Sanctuary, CardLocation.Hand), ka, f.Add(LetterI, CardLocation.Hand), wave);
            Require(chosen.Contains(ka) && chosen.Contains(wave), "Charity separated the revival pair");
        });
        Run("Wave waits for live Mastery before a recycle and resumes if Mastery is lost", () =>
        {
            var f = new Fixture();
            f.Add(Ka, CardLocation.Grave);
            var wave = f.Add(Wave, CardLocation.Grave);
            var mastery = f.Add(Mastery, CardLocation.Hand);
            f.Add(Camouflage, CardLocation.Hand);
            f.Add(Sanctuary, CardLocation.SpellZone);
            Require(!f.Activate(wave, 1), "Wave revived Ka before Camouflage could pay with Wave");
            f.Bot.Hand.Remove(mastery);
            Require(f.Activate(wave, 1), "Wave waited for an unavailable Mastery");
        });
        Run("Wave shares its use across the field wipe and grave revival even if negated", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.SpellZone);
            wave.Position = (int)CardPosition.FaceDownDefence;
            f.Add(Ka, CardLocation.MonsterZone);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Add(Ruler, CardLocation.Grave);
            Require(f.Activate(wave, 0), "Wave declined the wipe");
            f.EndChain(true);
            f.Bot.SpellZone[wave.Sequence] = null;
            wave.Location = CardLocation.Grave;
            wave.Position = (int)CardPosition.FaceUpAttack;
            f.Bot.Graveyard.Add(wave);
            Require(!f.Activate(wave, 1), "Wave bypassed its shared use");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Activate(wave, 1), "Wave revival never reset");
        });
        Run("Wave revives Ka before the optional discard and opposing destruction", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var ka = f.Add(Ka, CardLocation.Grave);
            var ruler = f.Add(Ruler, CardLocation.Grave);
            var letter = f.Add(LetterI, CardLocation.Hand);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            var weak = f.Add(Ash, CardLocation.MonsterZone, 1);
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(f.Activate(wave, 1), "Wave declined a live Ka");
            f.Move(wave, CardLocation.Removed);
            Is(f.Select(HintMsg.SpSummon, ruler, ka), ka, "Wave missed Ka's live Trap search");
            f.Target(ka);
            f.Duel.SolvingChainIndex = 1;
            f.Move(ka, CardLocation.MonsterZone);
            Require(f.AI.OnSelectYesNo(Desc(Wave, 2)), "Wave declined profitable removal");
            Is(f.Select(HintMsg.Discard, letter, rhino), rhino, "Wave spent the next letter");
            Is(f.Select(HintMsg.Destroy, weak, enemy), enemy, "Wave missed the larger threat");
            Require(f.Queued == 0, "Wave left a stale selection");
        });
        Run("Wave can revive without spending the sole Spirit Message", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var ka = f.Add(Ka, CardLocation.Grave);
            f.Add(LetterI, CardLocation.Hand);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(f.Activate(wave, 1), "Wave declined a free revival");
            f.Move(wave, CardLocation.Removed);
            f.Target(ka);
            f.Duel.SolvingChainIndex = 1;
            f.Move(ka, CardLocation.MonsterZone);
            Require(!f.AI.OnSelectYesNo(Desc(Wave, 2)) && f.Queued == 0, "Wave stranded the Board");
        });
        Run("Wave does not revive an improperly summoned original Necrofear", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var necro = f.Add(Necrofear, CardLocation.Grave);
            Require(!f.Activate(wave, 1), "Revival without a legal Fiend");
            Set(necro, "ProcCompleted", 1);
            Require(f.Activate(wave, 1), "A properly summoned Necrofear was still excluded");
        });
        Run("Wave holds under Necrovalley without leaving a selection", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            f.Add(Ka, CardLocation.Grave);
            f.Add(47355498, CardLocation.SpellZone, 1, 5);
            Require(!f.Activate(wave, 1) && f.Queued == 0, "Wave wasted its banish cost under Necrovalley");
        });
        Run("A rank-eight Xyz does not enable Wave's field wipe", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.SpellZone);
            wave.Position = (int)CardPosition.FaceDownDefence;
            var xyz = f.Add(Dingirsu, CardLocation.MonsterZone);
            Set(xyz, "Race", (int)CardRace.Fiend);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            Require(!f.Activate(wave, 0), "Wave substituted a Rank for a Level");
        });
        Run("Wave and Camouflage reserve the remaining message zones", () =>
        {
            foreach (int id in new[] { Wave, Camouflage })
            {
                var f = new Fixture();
                f.Add(Board, CardLocation.SpellZone);
                f.Add(LetterI, CardLocation.SpellZone);
                f.Add(LetterN, CardLocation.SpellZone);
                f.Add(LetterA, CardLocation.SpellZone);
                f.Add(Ka, CardLocation.MonsterZone);
                var trap = f.Add(id, CardLocation.Hand);
                Require(!f.CanSet(trap), "Trap took L's only zone");
                f.Add(Sanctuary, CardLocation.SpellZone);
                Require(f.CanSet(trap), "Trap ignored the open Sanctuary monster zone");
            }
        });
    }

    private static BattlePhaseAction.BattleAction BattleMenu(Fixture f, ClientCard camo, params ClientCard[] attackers)
    {
        var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
        if (camo != null)
        {
            battle.ActivableCards.Add(camo);
            battle.ActivableDescs.Add(Desc(Camouflage, 0));
            battle.ActivableIndexes.Add(0);
        }
        foreach (var attacker in attackers)
        {
            attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        // GameBehavior maps absence from the host's current attack menu to
        // Attacked, including cards that have never issued an attack command.
        foreach (var monster in f.Bot.GetMonsters())
        {
            monster.Attacked = !battle.AttackableCards.Contains(monster);
            monster.CanDirectAttack = !monster.Attacked && f.Duel.Fields[1].GetMonsterCount() == 0;
        }
        f.Duel.BattlePhase = battle;
        return f.AI.OnSelectBattleCmd(battle).Action;
    }

    private static void ShadowCamouflage()
    {
        Run("Camouflage saves the exact targeted Fiend and accepts its revival", () =>
        {
            var f = new Fixture();
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            var ka = f.Add(Ka, CardLocation.MonsterZone);
            var targeted = f.Add(Ruler, CardLocation.MonsterZone);
            f.Chain(f.Add(10045474, CardLocation.SpellZone, 1), -1);
            f.Target(targeted);
            Require(f.AI.OnSelectChain(new[] { camo }, new[] { Desc(Camouflage, 0) }, new[] { false }) == 0,
                "Camouflage did not respond to targeted negation");
            f.Announce(camo, 0);
            Is(f.Select(HintMsg.ToGrave, ka, targeted), targeted, "Camouflage dodged with the wrong monster");
            f.Target(targeted);
            f.Duel.SolvingChainIndex = 2;
            f.Bot.MonsterZone[targeted.Sequence] = null;
            targeted.Location = CardLocation.Grave;
            f.Bot.Graveyard.Add(targeted);
            Require(f.AI.OnSelectYesNo(Desc(Camouflage, 3)) && f.Queued == 0, "Target was left in the graveyard");
        });
        Run("Camouflage can refresh a disabled Fiend once per face-up copy", () =>
        {
            var f = new Fixture();
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var zorc = f.Add(Zorc, CardLocation.MonsterZone);
            Require(!f.Activate(camo, 0), "Camouflage cycled an unused boss");
            Set(zorc, "Disabled", 1);
            Require(f.Activate(camo, 0), "Disabled Fiend not refreshed");
            Is(f.Select(HintMsg.ToGrave, ruler, zorc), zorc, "Camouflage ignored the negated Fiend");
            f.EndChain(true);
            Require(!f.Activate(camo, 0), "Camouflage reused the same copy");
            Require(f.Activate(f.Add(Camouflage, CardLocation.SpellZone), 0), "Camouflage locked an independent copy");
        });
        Run("Camouflage refreshes a spent Level 8 during battle", () =>
        {
            foreach (DuelPhase phase in new[] { DuelPhase.BattleStart, DuelPhase.BattleStep, DuelPhase.Battle })
            {
                var f = new Fixture();
                f.Duel.Turn = 3;
                f.Duel.Phase = phase;
                var camo = f.Add(Camouflage, CardLocation.SpellZone);
                var ruler = f.Add(Ruler, CardLocation.MonsterZone);
                var other = f.Add(Zorc, CardLocation.MonsterZone);
                Require(BattleMenu(f, camo, ruler) == BattlePhaseAction.BattleAction.Attack, "Spent Camouflage before battle");
                Require(BattleMenu(f, camo) == BattlePhaseAction.BattleAction.Activate, "Missed a second attack in " + phase);
                f.Announce(camo, 0);
                Is(f.Select(HintMsg.ToGrave, other, ruler), ruler, "Camouflage selected a body without an attack order");
                f.Target(ruler);
                f.EndChain(resolve: index =>
                {
                    f.Move(ruler, CardLocation.Grave);
                    Require(f.AI.OnSelectYesNo(Desc(Camouflage, 3)), "Declined the spent attacker's revival");
                    f.Move(ruler, CardLocation.MonsterZone);
                });
                Require(BattleMenu(f, camo, ruler) == BattlePhaseAction.BattleAction.Attack, "Missed the revived attacker");
                Require(BattleMenu(f, camo) != BattlePhaseAction.BattleAction.Activate, "Reused the same Camouflage");
            }
        });
        Run("Camouflage accepts a spent attack into a defeated defender", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 3;
            f.Duel.Phase = DuelPhase.BattleStart;
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
            Require(BattleMenu(f, camo, ruler) == BattlePhaseAction.BattleAction.Attack, "Missed the battle target");
            f.Move(enemy, CardLocation.Grave);
            Require(BattleMenu(f, camo) == BattlePhaseAction.BattleAction.Activate, "Lost the attack order against a defender");
        });
        Run("Camouflage ignores unavailable, moved and still battling attackers", () =>
        {
            foreach (string state in new[] { "never attacked", "still available", "moved", "battling", "next turn",
                "Swords", "S:P", "opponent", "Main Phase 2" })
            {
                var f = new Fixture();
                f.Duel.Turn = 3;
                f.Duel.Phase = DuelPhase.Battle;
                var camo = f.Add(Camouflage, CardLocation.SpellZone);
                var ruler = f.Add(Ruler, CardLocation.MonsterZone);
                if (state != "never attacked")
                    Require(BattleMenu(f, null, ruler) == BattlePhaseAction.BattleAction.Attack, "No opening attack");
                if (state == "moved")
                {
                    f.Move(ruler, CardLocation.Grave);
                    f.Move(ruler, CardLocation.MonsterZone);
                }
                if (state == "next turn")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                }
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "S:P")
                {
                    var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
                    f.Chain(sp, Desc(LittleKnight, 0));
                    f.EndChain();
                }
                if (state == "battling") f.Bot.BattlingMonster = ruler;
                if (state == "opponent") f.Duel.Player = 1;
                if (state == "Main Phase 2") f.Duel.Phase = DuelPhase.Main2;
                if (state == "still available")
                    Require(BattleMenu(f, camo, ruler) == BattlePhaseAction.BattleAction.Attack, "Refreshed an available attacker");
                else
                {
                    ruler.Attacked = true;
                    Require(!f.Activate(camo, 0), "False attack refresh: " + state);
                }
            }
        });
        Run("Camouflage does not send its only Fiend into Macro Cosmos", () =>
        {
            var f = new Fixture();
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            Set(f.Add(Ruler, CardLocation.MonsterZone), "Disabled", 1);
            f.Add(30241314, CardLocation.SpellZone, 1);
            Require(!f.Activate(camo, 0) && f.Queued == 0, "Camouflage banished its own monster");
        });
        Run("Camouflage replaces destruction without a tribute or target selection", () =>
        {
            var f = new Fixture();
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            f.Add(Ka, CardLocation.MonsterZone);
            f.Chain(f.Add(44095762, CardLocation.SpellZone, 1), -1, true);
            Require(f.AI.OnSelectEffectYn(camo, 96), "Camouflage declined replacement");
            Require(f.Queued == 0, "Replacement queued payment from another effect");
        });
        Run("Camouflage pays with Wave before the earlier revival resolves", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var camo = f.Add(Camouflage, CardLocation.Grave);
            var ka = f.Add(Ka, CardLocation.Grave);
            var other = f.Add(Sentence, CardLocation.Removed);
            f.Chain(wave, Desc(Wave, 1));
            f.Bot.Graveyard.Remove(wave);
            wave.Location = CardLocation.Removed;
            f.Bot.Banished.Add(wave);
            f.Target(ka);
            Require(f.Activate(camo, 2), "Camouflage failed to chain to Wave");
            Is(f.Select(HintMsg.ToDeck, other, wave), wave, "Camouflage did not recycle Wave for Ka");
            f.Bot.Banished.Remove(wave);
            wave.Location = CardLocation.Deck;
            f.EndChain(true);
            Require(!f.Activate(camo, 2), "Camouflage repeated a negated set");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Activate(camo, 2), "Camouflage graveyard use did not reset");
        });
        Run("Camouflage rejects face-down costs and preserves the last Board slot", () =>
        {
            var f = new Fixture();
            var camo = f.Add(Camouflage, CardLocation.Grave);
            var wave = f.Add(Wave, CardLocation.Removed);
            wave.Position = (int)CardPosition.FaceDownDefence;
            Require(!f.Activate(camo, 2), "Face-down banished card used as a Trap");
            wave.Position = (int)CardPosition.FaceUpAttack;
            f.Add(Board, CardLocation.SpellZone);
            Require(!f.Activate(camo, 2), "Camouflage ignored the four reserved message slots");
            f.Add(Sanctuary, CardLocation.SpellZone);
            Require(f.Activate(camo, 2), "Camouflage ignored open monster zones under Sanctuary");
        });
        Run("Camouflage reserves a message slot when Wave will fill the last monster zone", () =>
        {
            var f = new Fixture();
            foreach (int id in new[] { Board, LetterI, LetterN, LetterA, Sanctuary }) f.Add(id, CardLocation.SpellZone);
            foreach (int id in new[] { Ruler, Curse, Zorc, Necrofear }) f.Add(id, CardLocation.MonsterZone);
            var camo = f.Add(Camouflage, CardLocation.Grave);
            var wave = f.Add(Wave, CardLocation.Grave);
            f.Chain(wave, Desc(Wave, 1));
            f.Bot.Graveyard.Remove(wave);
            wave.Location = CardLocation.Removed;
            f.Bot.Banished.Add(wave);
            f.Target(f.Add(Ka, CardLocation.Grave));
            Require(!f.Activate(camo, 2), "Camouflage counted the zone reserved for Wave twice");
        });
    }

    private static void StartWave(Fixture f, ClientCard wave, ClientCard target)
    {
        Require(f.AI.OnSelectChain(new[] { wave }, new[] { Desc(Wave, 1) }, new[] { false }) == 0,
            "Wave declined a live Level 8 revival");
        f.Announce(wave, 1);
        f.Move(wave, CardLocation.Removed);
        Is(f.Select(HintMsg.SpSummon, target), target, "Wrong Wave revival target");
        f.Target(target);
    }

    private static void ReturnWave(Fixture f, ClientCard camo, ClientCard wave)
    {
        Require(f.AI.OnSelectChain(new[] { camo }, new[] { Desc(Camouflage, 2) }, new[] { false }) == 0,
            "Camouflage did not chain for the banished Wave");
        f.Announce(camo, 2);
        Is(f.Select(HintMsg.ToDeck, wave), wave, "Camouflage missed its cost");
        f.Target(wave);
        f.Move(wave, CardLocation.Deck);
        Require(f.Bot.GetCardCountInDeck(Wave) == 1, "Wave was not returned as an activation cost");
    }

    private static void WaveResolution()
    {
        // Lua offers the optional discard only after a successful revival. The
        // negative yes/no probes below test ownership of a stale callback, not
        // a claim that the native engine asks the question on a failed summon.
        Run("Crow removes Ka after Camouflage pays with Wave and sets itself", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var ka = f.Add(Ka, CardLocation.Grave);
            var camo = f.Add(Camouflage, CardLocation.Grave);
            var discard = f.Add(Rhino, CardLocation.Hand);
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            StartWave(f, wave, ka);
            var crow = f.Add(Crow, CardLocation.Hand, 1);
            f.Announce(crow, 0);
            f.Move(crow, CardLocation.Grave);
            f.Target(ka);
            ReturnWave(f, camo, wave);
            f.EndChain(resolve: index =>
            {
                if (index == 3) f.Move(camo, CardLocation.SpellZone);
                if (index == 2) f.Move(ka, CardLocation.Removed);
                if (index == 1)
                {
                    Require(f.Queued == 0 && !f.AI.OnSelectYesNo(Desc(Wave, 2)),
                        "A lost revival target authorized Wave's discard and destruction");
                }
            });
            Require(f.Bot.Hand.Contains(discard) && enemy.Location == CardLocation.MonsterZone
                && f.Bot.Banished.Contains(ka) && f.Bot.GetCardCountInDeck(Wave) == 1
                && camo.Location == CardLocation.SpellZone && camo.IsFacedown(), "The interruption lost a paid cost");
            Require(f.Queued == 0 && !f.AI.OnSelectYesNo(Desc(Wave, 2)), "Wave leaked into the next chain");
            var other = f.Add(Ka, CardLocation.MonsterZone);
            Require(f.Activate(other, 1), "Absent Ka summon consumed a later valid search");
            f.Duel.SolvingChainIndex = 1;
            Is(f.Select(HintMsg.AddToHand, wave), wave, "Ka lost the recycled Wave");
            f.Move(wave, CardLocation.Hand);
            f.EndChain();
            f.Move(wave, CardLocation.Grave);
            f.Add(Ruler, CardLocation.Grave);
            Require(!f.Activate(wave, 1), "Losing the original target refunded Wave's use");
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Activate(wave, 1), "Wave failed to reset for the next turn");
        });
        Run("A surviving Ka allows one Wave discard after Camouflage recycled the Trap", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var ka = f.Add(Ka, CardLocation.Grave);
            var camo = f.Add(Camouflage, CardLocation.Grave);
            var rhino = f.Add(Rhino, CardLocation.Hand);
            var letter = f.Add(LetterI, CardLocation.Hand);
            var spare = f.Add(Zorc, CardLocation.Hand);
            var enemy = f.Add(Baronne, CardLocation.MonsterZone, 1);
            StartWave(f, wave, ka);
            ReturnWave(f, camo, wave);
            f.EndChain(resolve: index =>
            {
                if (index == 2) f.Move(camo, CardLocation.SpellZone);
                if (index != 1) return;
                f.Move(ka, CardLocation.MonsterZone);
                Require(f.AI.OnSelectYesNo(Desc(Wave, 2)), "Moving Wave to the Deck lost the real revival link");
                Is(f.Select(HintMsg.Discard, letter, spare, rhino), rhino, "Wave lost the next letter");
                f.Move(rhino, CardLocation.Grave);
                Is(f.Select(HintMsg.Destroy, enemy), enemy, "Wave lost its opposing removal");
                Require(!f.AI.OnSelectYesNo(Desc(Wave, 2)) && f.Queued == 0, "One revival allowed two discard prompts");
            });
            Require(f.Activate(ka, 1), "Revived Ka did not search the recycled Trap");
            f.Duel.SolvingChainIndex = 1;
            Is(f.Select(HintMsg.AddToHand, wave), wave, "Wave's previous prompts displaced Ka's search");
        });
        Run("A negated Wave does not offer a follow-up payment", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var ka = f.Add(Ka, CardLocation.Grave);
            f.Add(Rhino, CardLocation.Hand);
            StartWave(f, wave, ka);
            f.Announce(f.Add(Baronne, CardLocation.MonsterZone, 1), 1);
            f.Duel.NegatedChainIndexList.Add(1);
            f.EndChain(resolve: index =>
            {
                if (index == 1) Require(!f.AI.OnSelectYesNo(Desc(Wave, 2)), "Wave tried to pay through negation");
            });
            Require(f.Bot.Banished.Contains(wave) && f.Queued == 0, "Negation refunded the payment or queued a prompt");
        });
        Run("A different link reviving Ka cannot authorize Wave's optional destruction", () =>
        {
            foreach (bool sameInstance in new[] { true, false })
            {
                var f = new Fixture();
                var wave = f.Add(Wave, CardLocation.Grave);
                var ka = f.Add(Ka, CardLocation.Grave);
                var malice = f.Add(Malice, CardLocation.Hand);
                var revived = sameInstance ? ka : f.Add(Ka, CardLocation.Grave);
                f.Add(Rhino, CardLocation.Hand);
                f.Add(Baronne, CardLocation.MonsterZone, 1);
                StartWave(f, wave, ka);
                var crow = f.Add(Crow, CardLocation.Hand, 1);
                f.Announce(crow, 0);
                f.Move(crow, CardLocation.Grave);
                f.Target(ka);
                f.Announce(malice, 0);
                f.Move(malice, CardLocation.Grave);
                f.Target(revived);
                f.EndChain(resolve: index =>
                {
                    if (index == 3) f.Move(revived, CardLocation.MonsterZone);
                    if (index == 2 && !sameInstance) f.Move(ka, CardLocation.Removed);
                    if (index == 1) Require(!f.AI.OnSelectYesNo(Desc(Wave, 2)),
                        "Wave claimed a Dark Spirit revival");
                });
            }
        });
    }

    private static void BanishThreat(Fixture f, int id, ClientCard target)
    {
        // The opposing card is public at this point, when its activation arrives.
        var source = f.Add(id, id == Crow ? CardLocation.Hand : CardLocation.SpellZone, 1);
        f.Announce(source, 0);
        if (id == Crow) f.Move(source, CardLocation.Grave);
        f.Target(target);
    }

    private static Fixture AfterBanish(int id)
    {
        var f = new Fixture();
        var ka = f.Add(Ka, CardLocation.Grave);
        BanishThreat(f, id, ka);
        f.EndChain(resolve: index => f.Move(ka, CardLocation.Removed));
        if (id == Called) f.Move(f.Duel.Fields[1].SpellZone[0], CardLocation.Grave);
        return f;
    }

    private static void BanishmentResponses()
    {
        Run("Zorc, Mastery and Octhros avoid Ka only while Called suppresses the name", () =>
        {
            foreach (int id in new[] { Called, Crow })
            foreach (int source in new[] { Zorc, Mastery, Doomdog })
            {
                var f = AfterBanish(id);
                f.Add(Baronne, CardLocation.MonsterZone, 1);
                f.Add(Board, CardLocation.SpellZone);
                var search = f.Add(source, source == Mastery ? CardLocation.SpellZone
                    : source == Zorc ? CardLocation.Hand : CardLocation.Grave);
                f.Chain(search, source == Doomdog ? -1 : Desc(source, 0), true);
                if (source == Zorc) f.Move(search, CardLocation.Grave);
                var ka = Card(Ka, CardLocation.Deck);
                var ruler = Card(Ruler, CardLocation.Deck);
                Is(f.Select(HintMsg.AddToHand, ka, ruler), id == Called ? ruler : ka,
                    "Search ignored the exact banish effect for " + source);
            }
        });
        Run("Called suppresses another Ka for two turns while Crow only removes its target", () =>
        {
            foreach (int id in new[] { Called, Crow })
            {
                var f = AfterBanish(id);
                var ka = f.Add(Ka, CardLocation.Hand);
                f.Add(Baronne, CardLocation.MonsterZone, 1);
                if (id == Called)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Require(!f.Activate(ka, 0), "Ka attempted to resolve through Called");
                        f.Duel.Turn++;
                        f.AI.OnNewTurn();
                    }
                }
                Require(f.Activate(ka, 0), "Ka stayed blocked without a live name restriction");
            }
        });
        Run("Wave prefers Ruler over a Called Ka yet can still revive the sole body", () =>
        {
            foreach (int id in new[] { Called, Crow })
            {
                var f = AfterBanish(id);
                var ka = f.Add(Ka, CardLocation.Grave);
                var wave = f.Add(Wave, CardLocation.Grave);
                var ruler = f.Add(Ruler, CardLocation.Grave);
                Require(f.Activate(wave, 1), "Wave revival rejected");
                f.Move(wave, CardLocation.Removed);
                Is(f.Select(HintMsg.SpSummon, ka, ruler), id == Called ? ruler : ka,
                    "Wave counted a suppressed Ka search or overreacted to Crow");
            }
            var lone = AfterBanish(Called);
            StartWave(lone, lone.Add(Wave, CardLocation.Grave), lone.Add(Ka, CardLocation.Grave));
        });
        Run("Camouflage does not spend a refresh on a name still negated by Called", () =>
        {
            var f = AfterBanish(Called);
            var ka = f.Add(Ka, CardLocation.MonsterZone);
            Set(ka, "Disabled", 1);
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            Require(!f.Activate(camo, 0), "Resetting the body cannot undo Called");
            f.Chain(f.Add(70342110, CardLocation.SpellZone, 1), -1);
            f.Target(ka);
            Require(f.Activate(camo, 0), "Camouflage did not protect the threatened body");
        });
        Run("Wave chains before removal and rescues the exact threatened Fiend", () =>
        {
            foreach (int id in new[] { Called, Crow })
            {
                var f = new Fixture();
                var wave = f.Add(Wave, CardLocation.Grave);
                var ka = f.Add(Ka, CardLocation.Grave);
                var ruler = f.Add(Ruler, CardLocation.Grave);
                BanishThreat(f, id, ruler);
                Require(f.Activate(wave, 1), "Wave missed the rescue window");
                f.Move(wave, CardLocation.Removed);
                Is(f.Select(HintMsg.SpSummon, ka, ruler), ruler, "Wave ignored imminent removal");
            }
        });
    }

    private static void MaliceRescue()
    {
        Run("Malice saves Wave's target before Camouflage recycles Wave", () =>
        {
            foreach (int id in new[] { Called, Crow })
            foreach (bool reverse in new[] { true, false })
            {
                var f = new Fixture();
                var ka = f.Add(Ka, CardLocation.Grave);
                var wave = f.Add(Wave, CardLocation.Grave);
                var camo = f.Add(Camouflage, CardLocation.Grave);
                var malice = f.Add(Malice, CardLocation.Hand);
                f.Add(Rhino, CardLocation.Hand);
                f.Add(Baronne, CardLocation.MonsterZone, 1);
                StartWave(f, wave, ka);
                BanishThreat(f, id, ka);
                var choices = reverse ? new[] { camo, malice } : new[] { malice, camo };
                int[] descs = choices.Select(c => Desc(c.Id, c == malice ? 0 : 2)).ToArray();
                int selected = f.AI.OnSelectChain(choices, descs, new[] { false, false });
                Require(selected >= 0 && choices[selected] == malice, "Camouflage closed the Malice response window");
                f.Announce(malice, 0);
                f.Move(malice, CardLocation.Grave);
                Is(f.Select(HintMsg.SpSummon, f.Add(Ruler, CardLocation.Grave), ka), ka, "Malice missed Wave's exact target");
                f.Target(ka);
                ReturnWave(f, camo, wave);
                f.EndChain(resolve: index =>
                {
                    if (index == 4) f.Move(camo, CardLocation.SpellZone);
                    if (index == 3)
                    {
                        f.Move(ka, CardLocation.MonsterZone);
                        Set(ka, "Disabled", 1);
                    }
                    if (index == 1) Require(!f.AI.OnSelectYesNo(Desc(Wave, 2)), "Wave claimed Malice's summon");
                });
                Require(!f.Activate(ka, 1) && f.Queued == 0, "Disabled Ka consumed the live search");
                f.Duel.Turn++;
                f.Duel.Player = 1;
                f.AI.OnNewTurn();
                camo.Position = (int)CardPosition.FaceUpAttack;
                Require(f.Activate(camo, 0), "Camouflage could not refresh the rescued Ka");
                f.Target(ka);
                f.EndChain(resolve: index =>
                {
                    f.Move(ka, CardLocation.Grave);
                    Require(f.AI.OnSelectYesNo(Desc(Camouflage, 3)), "Camouflage declined the fresh summon");
                    Set(ka, "Disabled", 0);
                    f.Move(ka, CardLocation.MonsterZone);
                });
                Require(f.Activate(ka, 1), "An unsuccessful banish prevented Ka from searching");
                f.Duel.SolvingChainIndex = 1;
                Is(f.Select(HintMsg.AddToHand, wave), wave, "Ka lost the recycled Trap");
            }
        });
        Run("Malice does not preempt Wave when Crow targets a different copy", () =>
        {
            var f = new Fixture();
            var wave = f.Add(Wave, CardLocation.Grave);
            var camo = f.Add(Camouflage, CardLocation.Grave);
            var malice = f.Add(Malice, CardLocation.Hand);
            StartWave(f, wave, f.Add(Ka, CardLocation.Grave));
            BanishThreat(f, Crow, f.Add(Ka, CardLocation.Grave));
            int choice = f.AI.OnSelectChain(new[] { malice, camo },
                new[] { Desc(Malice, 0), Desc(Camouflage, 2) }, new[] { false, false });
            Require(choice == 1 && f.Queued == 0, "A different copy's removal stole the real revival");
        });
    }

    private static ClientCard ChooseActivation(Fixture f, params ClientCard[] cards)
    {
        var main = new MainPhase { CanEndPhase = true };
        foreach (var card in cards)
        {
            main.ActivableCards.Add(card);
            main.ActivableDescs.Add(card.Id == Reborn || card.Id == Foolish ? -1 : Desc(card.Id, 0));
            main.ActivableIndexes.Add(main.ActivableIndexes.Count);
        }
        f.Duel.MainPhase = main;
        var action = f.AI.OnSelectIdleCmd(main);
        Require(action.Action == MainPhaseAction.MainAction.Activate && action.Index >= 0
            && action.Index < cards.Length, "No offered activation selected");
        return cards[action.Index];
    }

    private static Fixture RulerOpening(int fuel = 3)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Duel.Fields[1].LifePoints = 8000;
        foreach (int id in new[] { Rhino, Necrofear, Curse }.Take(fuel)) f.Add(id, CardLocation.Grave);
        return f;
    }

    private static void RulerFinish()
    {
        Run("Reborn into Ka preserves the Warwolf for Ruler's control and burn", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = RulerOpening();
                var ka = f.Add(Ka, CardLocation.Hand);
                var reborn = f.Add(Reborn, CardLocation.Hand);
                var ruler = f.Add(Ruler, CardLocation.Grave);
                var enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var offers = reverse ? new[] { reborn, ka } : new[] { ka, reborn };
                Is(ChooseActivation(f, offers), reborn, "Ka removed the monster before Ruler could exploit it");
                f.Move(reborn, CardLocation.SpellZone);
                reborn.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(reborn, -1);
                Is(f.Select(HintMsg.SpSummon, f.Bot.Graveyard.First(), ruler), ruler, "Reborn missed Ruler");
                f.Target(ruler);
                f.EndChain(resolve: index => f.Move(ruler, CardLocation.MonsterZone));
                f.Move(reborn, CardLocation.Grave);
                Is(ChooseActivation(f, ka), ka, "Ka did not resume after Reborn");
                f.Announce(ka, 0);
                Is(f.Select(HintMsg.Destroy, enemy, ruler), ruler, "Ka destroyed the monster needed for lethal");
                f.Target(ruler);
                f.EndChain(resolve: index =>
                {
                    f.Move(ruler, CardLocation.Grave);
                    f.Move(ka, CardLocation.MonsterZone);
                });
                Require(f.Activate(ruler, 1), "Destroyed Ruler did not trigger");
                f.EndChain(resolve: index =>
                {
                    f.Move(ruler, CardLocation.Hand);
                    Is(f.Select(HintMsg.Control, enemy), enemy, "Ruler missed the last opposing monster");
                    f.Duel.RemoveCard(CardLocation.MonsterZone, enemy, 1, enemy.Sequence);
                    f.Duel.AddCard(CardLocation.MonsterZone, enemy, 0, 1, enemy.Position, enemy.RawId);
                    f.AI.OnMove(enemy, 1, (int)CardLocation.MonsterZone, 0, (int)CardLocation.MonsterZone);
                    Require(f.AI.OnSelectYesNo(Desc(Ruler, 2)), "Ruler declined the half-ATK burn");
                });
                Require(f.Activate(ruler, 0), "Ruler did not use the three remaining Fiends");
            }
        });
        Run("Ka directly removes a defender when Ruler cannot complete the finish", () =>
        {
            foreach (string reason in new[] { "fuel", "zones", "Rhino", "Called", "unknown", "life points", "hand Ruler" })
            {
                var f = RulerOpening(reason == "fuel" ? 2 : 3);
                var reborn = f.Add(Reborn, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var ruler = f.Add(Ruler, CardLocation.Grave);
                if (reason == "zones")
                    foreach (int id in new[] { Tour, Doomdog, Zorc }) f.Add(id, CardLocation.MonsterZone);
                if (reason == "Rhino") f.Add(Rhino, CardLocation.MonsterZone);
                if (reason == "Called")
                {
                    var other = f.Add(Ruler, CardLocation.Grave);
                    BanishThreat(f, Called, other);
                    f.EndChain(resolve: index => f.Move(other, CardLocation.Removed));
                }
                if (reason == "life points") f.Duel.Fields[1].LifePoints = 9000;
                ClientCard enemy;
                if (reason == "unknown")
                {
                    enemy = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence) { Controller = 1 };
                    f.Duel.Fields[1].MonsterZone[0] = enemy;
                }
                else enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var offers = reason == "hand Ruler" ? new[] { reborn, f.Add(Ruler, CardLocation.Hand), ka }
                    : new[] { reborn, ka };
                Is(ChooseActivation(f, offers), ka, "Delayed removal despite " + reason);
                f.Announce(ka, 0);
                Is(f.Select(HintMsg.Destroy, enemy), enemy, "Ka missed the available opposing monster");
                Require(f.Queued == 0 && ruler.Location == CardLocation.Grave, "A rejected finish left stale prompts");
            }
        });
        Run("Ka destroys a live field Ruler for lethal burn after battle", () =>
        {
            var f = RulerOpening(0);
            f.Duel.Phase = DuelPhase.Main2;
            f.Duel.Fields[1].LifePoints = 1000;
            var ruler = f.Add(Ruler, CardLocation.MonsterZone);
            var enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
            Require(f.Activate(f.Add(Ka, CardLocation.Hand), 0), "Ka declined lethal burn");
            Is(f.Select(HintMsg.Destroy, enemy, ruler), ruler, "Ka removed Ruler's only control target");
        });
        Run("Ka preserves a protected Ruler or one without a spare control zone", () =>
        {
            foreach (bool protect in new[] { true, false })
            {
                var f = RulerOpening(0);
                f.Duel.Fields[1].LifePoints = 1000;
                var ruler = f.Add(Ruler, CardLocation.MonsterZone);
                if (protect) f.Add(Rhino, CardLocation.MonsterZone);
                else
                {
                    foreach (int id in new[] { Zorc, Curse, Necrofear }) f.Add(id, CardLocation.MonsterZone);
                    foreach (int id in new[] { Board, Sanctuary, LetterI, LetterN, LetterA, Sentence })
                        f.Add(id, CardLocation.SpellZone);
                }
                var enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var ka = f.Add(Ka, CardLocation.Hand);
                if (!protect) Require(!f.Activate(ka, 0), "Ka stole the last Sanctuary letter slot");
                else
                {
                    Require(f.Activate(ka, 0), "Ka refused ordinary removal");
                    Is(f.Select(HintMsg.Destroy, ruler, enemy), enemy, "Ka tried to destroy Rhino's protected Fiend");
                }
            }
        });
    }

    private static void StandardFallback()
    {
        Run("The default Bakura deck follows the available card database", () =>
        {
            var f = new Fixture();
            bool complete = new[] { Ka, Wave, Camouflage }.All(id => NamedCard.Get(id) != null);
            string expected = complete ? "AI_DestinyBoard" : "AI_DestinyBoard_Standard";
            string actual = (string)ExecutorClass.GetProperty("DefaultDeckFile", Flags).GetValue(f.Executor, null);
            Require(actual == expected, "Unexpected default deck for this database: " + actual);
        });
        // These are synthetic offers on both databases. The native runner only
        // places Foolish in a hand when the supplied Standard list contains it.
        Run("Foolish Burial sends Rhino before Rhino sends a revivable Ruler", () =>
        {
            var f = new Fixture();
            var spell = f.Add(Foolish, CardLocation.Hand);
            f.Add(Reborn, CardLocation.Hand);
            Is(ChooseActivation(f, spell), spell, "Foolish was not activated");
            f.Move(spell, CardLocation.SpellZone);
            spell.Position = (int)CardPosition.FaceUpAttack;
            f.Chain(spell, -1, true);
            var ruler = Card(Ruler, CardLocation.Deck);
            var rhino = Card(Rhino, CardLocation.Deck);
            var malice = Card(Malice, CardLocation.Deck);
            Is(f.Select(HintMsg.ToGrave, ruler, malice, rhino), rhino, "Foolish skipped a live Rhino");
            f.EndChain();
            f.Move(spell, CardLocation.Grave);
            Require(f.Activate(f.Add(Rhino, CardLocation.Grave), 0), "Rhino was not offered its follow-up");
            f.EndChain(resolve: index =>
                Is(f.Select(HintMsg.ToGrave, malice, ruler), ruler, "Rhino did not set up Monster Reborn"));
        });
        Run("Foolish Burial sends Ruler directly when both Rhinos are already drawn", () =>
        {
            var f = new Fixture();
            f.Add(Rhino, CardLocation.Hand);
            f.Add(Rhino, CardLocation.Hand);
            f.Add(Reborn, CardLocation.Hand);
            f.Chain(f.Add(Foolish, CardLocation.SpellZone), -1, true);
            var ruler = Card(Ruler, CardLocation.Deck);
            Is(f.Select(HintMsg.ToGrave, Card(Malice, CardLocation.Deck), ruler), ruler, "Missed the direct mill");
        });
        Run("Foolish Burial skips a Rhino still negated by Called but not after Crow", () =>
        {
            foreach (int id in new[] { Called, Crow })
            {
                var f = new Fixture();
                f.Duel.Player = 1;
                var first = f.Add(Rhino, CardLocation.Grave);
                BanishThreat(f, id, first);
                f.EndChain(resolve: index => f.Move(first, CardLocation.Removed));
                if (id == Called) f.Move(f.Duel.Fields[1].SpellZone[0], CardLocation.Grave);
                f.Duel.Player = 0;
                f.Duel.Turn++;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Add(Reborn, CardLocation.Hand);
                f.Chain(f.Add(Foolish, CardLocation.SpellZone), -1, true);
                var second = Card(Rhino, CardLocation.Deck);
                var ruler = Card(Ruler, CardLocation.Deck);
                Is(f.Select(HintMsg.ToGrave, second, ruler), id == Called ? ruler : second,
                    "Foolish ignored the previous turn's removal " + id);
            }
        });
        Run("Foolish Burial waits under Macro Cosmos or Imperial Order", () =>
        {
            foreach (int floodgate in new[] { 30241314, 61740673 })
            {
                var f = new Fixture();
                f.Add(floodgate, CardLocation.SpellZone, 1);
                var spell = f.Add(Foolish, CardLocation.Hand);
                Require(!f.AI.OnSelectEffectYn(spell, -1) && f.Queued == 0,
                    "Committed Foolish despite public suppression " + floodgate);
            }
        });
    }

    // Three Sanctuary messages and one body leave just one Main Monster
    // Zone. A spare Spell/Trap Zone is the control for every optional play.
    private static Fixture FinalMessage(bool spare, int body = Tour)
    {
        var f = new Fixture();
        f.Add(Sanctuary, CardLocation.SpellZone);
        f.Add(Board, CardLocation.SpellZone);
        foreach (int id in new[] { Reborn, Shield, Sentence, Judgment }.Take(spare ? 3 : 4))
            f.Add(id, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        foreach (int id in new[] { LetterI, LetterN, LetterA })
            MessageMonster(f.Add(id, CardLocation.MonsterZone));
        f.Add(body, CardLocation.MonsterZone);
        f.Add(LetterL, CardLocation.Hand);
        return f;
    }

    private static void MessageCapacity()
    {
        Run("Judgment and Shield preserve all five backrow slots for Board and letters", () =>
        {
            foreach (int id in new[] { Judgment, Shield })
            foreach (string state in new[] { "absent", "hand", "set", "active" })
            foreach (bool sanctuary in new[] { false, true })
            {
                var f = new Fixture();
                if (state == "hand") f.Add(Board, CardLocation.Hand);
                if (state == "set" || state == "active")
                {
                    var board = f.Add(Board, CardLocation.SpellZone);
                    if (state == "set") board.Position = (int)CardPosition.FaceDownDefence;
                }
                if (sanctuary) f.Add(Sanctuary, CardLocation.SpellZone);
                Require(f.CanSet(f.Add(id, CardLocation.Hand)) == (sanctuary || state == "absent"),
                    "Unsafe support reservation for " + state + " Board with trap " + id);
            }
        });
        Run("Sentence can free its own last backrow slot to place an accessible L", () =>
        {
            foreach (CardLocation source in new[] { CardLocation.Hand, CardLocation.Deck, CardLocation.Grave, CardLocation.Removed })
            foreach (int floodgate in new[] { 0, 51452091, 30241314 })
            {
                var f = new Fixture();
                foreach (int id in new[] { Board, LetterI, LetterN, LetterA }) f.Add(id, CardLocation.SpellZone);
                if (source != CardLocation.Deck) f.Add(LetterL, source);
                if (floodgate != 0) f.Add(floodgate, CardLocation.SpellZone, 1);
                bool eligible = source != CardLocation.Removed && floodgate == 0;
                Require(f.CanSet(f.Add(Sentence, CardLocation.Hand)) == eligible,
                    "Last-slot Sentence misread " + source + " and floodgate " + floodgate);
            }
            var early = new Fixture();
            foreach (int id in new[] { Board, LetterI, LetterN, Shield }) early.Add(id, CardLocation.SpellZone);
            Require(!early.CanSet(early.Add(Sentence, CardLocation.Hand)), "Set Sentence too early with no spare slot");
        });
        Run("Tour Guide and the other normal summons leave space for the final message", () =>
        {
            foreach (bool spare in new[] { false, true })
            {
                foreach (int id in new[] { Tour, Rhino, Doomdog, Malice, Banishment })
                {
                    var f = FinalMessage(spare);
                    var main = new MainPhase { CanEndPhase = true };
                    main.SummonableCards.Add(f.Add(id, CardLocation.Hand));
                    f.Duel.MainPhase = main;
                    Require((f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon) == spare,
                        "Normal summon ignored remaining message capacity for " + id);
                }
                var guide = FinalMessage(spare);
                Require(guide.Activate(guide.Bot.MonsterZone[3], 0) == spare, "Tour Guide miscounted recruitment space");
            }
        });
        Run("A field Spirit can replace itself where a hand Spirit would displace L", () =>
        {
            foreach (int id in new[] { Malice, Banishment })
            foreach (bool spare in new[] { false, true })
            foreach (bool onField in new[] { false, true })
            {
                var f = FinalMessage(spare, onField ? id : Tour);
                var spirit = onField ? f.Bot.MonsterZone[3] : f.Add(id, CardLocation.Hand);
                f.Add(Ruler, CardLocation.Grave);
                f.Duel.Player = 1;
                if (id == Malice) f.Chain(f.Add(Baronne, CardLocation.MonsterZone, 1), Desc(Baronne, 0));
                else f.Duel.Fields[1].BattlingMonster = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                Require(f.Activate(spirit, 0) == (onField || spare), "Miscounted Dark Spirit cost for " + id);
            }
        });
        Run("Optional Level 8 summons leave room for L and mandatory Curse still resolves", () =>
        {
            foreach (bool spare in new[] { false, true })
            {
                foreach (int id in new[] { Curse, Ruler, Necrofear })
                {
                    var f = FinalMessage(spare);
                    foreach (int fuel in new[] { Rhino, Malice, Banishment })
                        f.Add(fuel, id == Curse ? CardLocation.Removed : CardLocation.Grave);
                    var body = f.Add(id, CardLocation.Hand);
                    if (id == Necrofear)
                    {
                        var main = new MainPhase { CanEndPhase = true };
                        main.SpecialSummonableCards.Add(body);
                        f.Duel.MainPhase = main;
                        Require((f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon) == spare,
                            "Necrofear ignored final letter capacity");
                    }
                    else Require(f.Activate(body, 0) == spare, "Hand summon miscounted remaining space for " + id);
                }
                var forced = FinalMessage(spare);
                Require(forced.Activate(forced.Add(Curse, CardLocation.Grave), 1), "Suppressed Curse maintenance");
            }
        });
        Run("Optional control and revival effects preserve the final Sanctuary zone", () =>
        {
            foreach (bool spare in new[] { false, true })
            {
                var field = FinalMessage(spare, Zorc);
                var enemy = field.Add(Warwolf, CardLocation.MonsterZone, 1);
                field.Chain(field.Bot.MonsterZone[3], Desc(Zorc, 2), true);
                Is(field.Select(HintMsg.OperateCard, enemy), enemy, "Zorc failed the public monster selection");
                Require(field.AI.OnSelectYesNo(Desc(Zorc, 3)) == spare, "Zorc did not choose destruction when crowded");
                foreach (int id in new[] { Ruler, Zorc })
                {
                    var f = FinalMessage(spare);
                    f.Add(Warwolf, CardLocation.MonsterZone, 1);
                    Require(f.Activate(f.Add(id, CardLocation.Grave), 1) == spare, "GY effect ignored space for " + id);
                }
                var dharc = FinalMessage(spare);
                dharc.Add(Doomdog, CardLocation.Grave, 1);
                Require(dharc.Activate(dharc.Add(Dharc, CardLocation.MonsterZone, 0, 6), 0) == spare,
                    "Dharc ignored remaining message capacity");
            }
        });
        Run("A set Monster Reborn frees an alternate slot for L", () =>
        {
            var f = FinalMessage(false);
            f.Add(Ruler, CardLocation.Grave);
            var reborn = f.Bot.SpellZone.First(c => c != null && c.Id == Reborn);
            Is(ChooseActivation(f, reborn), reborn, "Treated set Reborn as a permanent occupant");
        });
    }

    private static void AttackRestrictions()
    {
        Run("Only our resolved first S:P effect removes the direct attack finish", () =>
        {
            foreach (string state in new[] { "resolved", "negated", "quick", "opponent", "next turn" })
            {
                var f = RulerOpening();
                f.Duel.Fields[1].LifePoints = 7500;
                var sp = f.Add(LittleKnight, CardLocation.MonsterZone, state == "opponent" ? 1 : 0);
                f.Chain(sp, Desc(LittleKnight, state == "quick" ? 1 : 0));
                f.EndChain(state == "negated");
                f.Move(sp, CardLocation.Grave);
                if (state == "next turn")
                {
                    f.Duel.Turn += 2;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
                f.Add(Bounder, CardLocation.MonsterZone, 1);
                f.Add(Ruler, CardLocation.Grave);
                var reborn = f.Add(Reborn, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                Is(ChooseActivation(f, ka, reborn), state == "resolved" ? ka : reborn,
                    "Ruler projected the wrong direct attacks after S:P " + state);
            }
        });
        Run("Swords requires one removable blocker, live Wave and available Phoenix", () =>
        {
            foreach (string state in new[] { "search", "in hand", "two blockers", "missing Wave",
                "missing Phoenix", "Called Phoenix", "disabled", "unknown", "Macro Cosmos" })
            {
                var f = RulerOpening();
                f.Duel.Fields[1].LifePoints = 7500;
                f.Add(Bounder, CardLocation.MonsterZone, 1);
                f.Add(Ruler, CardLocation.Grave);
                var reborn = f.Add(Reborn, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                if (state == "unknown") UnknownBackrow(f);
                else
                {
                    var blocker = f.Add(Swords, CardLocation.SpellZone, 1);
                    if (state == "disabled") Set(blocker, "Disabled", 1);
                    if (state == "two blockers") f.Add(Swords, CardLocation.SpellZone, 1);
                    if (state == "Macro Cosmos") f.Add(30241314, CardLocation.SpellZone, 1);
                }
                if (state == "in hand") f.Add(Wave, CardLocation.Hand);
                if (state == "missing Wave" || state == "disabled" || state == "unknown")
                    f.Add(Wave, CardLocation.Removed);
                var phoenix = f.Bot.ExtraDeck.First(c => c.Id == Phoenix);
                if (state == "missing Phoenix") f.Move(phoenix, CardLocation.Grave);
                if (state == "Called Phoenix")
                {
                    f.Move(phoenix, CardLocation.Grave);
                    BanishThreat(f, Called, phoenix);
                    f.EndChain(resolve: index => f.Move(phoenix, CardLocation.Removed));
                    f.Move(f.Duel.Fields[1].SpellZone.First(c => c != null && c.Id == Called), CardLocation.Grave);
                    f.Move(phoenix, CardLocation.Extra);
                }
                bool finish = state == "search" || state == "in hand" || state == "disabled" || state == "unknown";
                Is(ChooseActivation(f, ka, reborn), finish ? reborn : ka, "Misread the Swords line: " + state);
            }
        });
        Run("Swords prevents direct attack estimates from suppressing Phoenix", () =>
        {
            foreach (bool disabled in new[] { false, true })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.Duel.Fields[1].LifePoints = 2000;
                f.Add(Tour, CardLocation.MonsterZone);
                f.Add(Rhino, CardLocation.MonsterZone);
                f.Add(Malice, CardLocation.Hand);
                var swords = f.Add(Swords, CardLocation.SpellZone, 1);
                if (disabled) Set(swords, "Disabled", 1);
                Require(f.Summon(Phoenix) != disabled, "Phoenix failed to distinguish disabled Swords");
            }
        });
        Run("Phoenix discards a live Wave and selects Swords over unknown backrow", () =>
        {
            foreach (bool blocked in new[] { false, true })
            {
                var f = new Fixture();
                UnknownBackrow(f);
                var swords = f.Add(Swords, CardLocation.SpellZone, 1);
                if (blocked) f.Add(30241314, CardLocation.SpellZone, 1);
                f.Add(Ka, CardLocation.Grave);
                var wave = f.Add(Wave, CardLocation.Hand);
                var rhino = f.Add(Rhino, CardLocation.Hand);
                Require(f.Activate(f.Add(Phoenix, CardLocation.MonsterZone), 0), "Phoenix declined Swords");
                Is(f.Select(HintMsg.Discard, rhino, wave), blocked ? rhino : wave, "Incorrect Wave discard value");
                Is(f.Select(HintMsg.Destroy, f.Duel.Fields[1].SpellZone[0], swords), swords, "Missed active Swords");
            }
        });
        Run("Wave revives spent Ka over a second Ruler only for an available direct finish", () =>
        {
            foreach (string state in new[] { "clear", "Swords", "life points", "S:P" })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.Duel.Fields[1].LifePoints = state == "life points" ? 8000 : 6650;
                var ka = f.Add(Ka, CardLocation.MonsterZone);
                Require(f.Activate(ka, 1), "Ka did not spend the search");
                f.EndChain();
                f.Move(ka, CardLocation.Grave);
                f.Add(Phoenix, CardLocation.MonsterZone);
                f.Add(Ruler, CardLocation.MonsterZone);
                var ruler = f.Add(Ruler, CardLocation.Grave);
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "S:P")
                {
                    var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
                    f.Chain(sp, Desc(LittleKnight, 0));
                    f.EndChain();
                    f.Move(sp, CardLocation.Grave);
                }
                var wave = f.Add(Wave, CardLocation.Grave);
                Require(f.Activate(wave, 1), "Wave missed the second Level 8");
                f.Move(wave, CardLocation.Removed);
                Is(f.Select(HintMsg.SpSummon, ruler, ka), state == "clear" ? ka : ruler,
                    "Misread Wave's available damage under " + state);
            }
        });
    }

    private static void KaRevivalDamage()
    {
        Run("Swords projection counts the remaining GY monsters and excludes the Reborn target", () =>
        {
            foreach (string state in new[] { "exact", "short", "opponent GY", "Skill Drain", "same name" })
            {
                var f = RulerOpening();
                f.Add(state == "same name" ? Ka : Bounder, CardLocation.MonsterZone, 1);
                f.Add(Swords, CardLocation.SpellZone, 1);
                f.Add(Ruler, CardLocation.Grave);
                f.Add(Mastery, CardLocation.Grave);
                if (state == "opponent GY") f.Add(Ash, CardLocation.Grave, 1);
                if (state == "Skill Drain") f.Add(82732705, CardLocation.SpellZone, 1);
                // Bounder burn 850 + Phoenix 1900 + Ruler 2200 + Ka 3000
                // plus 100 for each GY monster other than the departing Ruler.
                f.Duel.Fields[1].LifePoints = state == "short" || state == "opponent GY" ? 8251 : 8250;
                var reborn = f.Add(Reborn, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                bool finish = state == "exact" || state == "opponent GY";
                Is(ChooseActivation(f, ka, reborn), finish ? reborn : ka, "Invalid Phoenix damage estimate: " + state);
            }
        });
        Run("Wave counts only monsters remaining after Ka leaves the graveyard", () =>
        {
            foreach (string state in new[] { "exact", "short", "Skill Drain", "disabled Drain", "Bagooska" })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.Duel.Fields[1].LifePoints = state == "short" ? 6601 : 6600;
                var ka = f.Add(Ka, CardLocation.MonsterZone);
                Require(f.Activate(ka, 1), "Did not spend Ka's search");
                f.EndChain();
                f.Move(ka, CardLocation.Grave);
                f.Add(Muckraker, CardLocation.MonsterZone);
                var live = f.Add(Ruler, CardLocation.MonsterZone);
                var ruler = f.Add(Ruler, CardLocation.Grave);
                f.Add(Curse, CardLocation.Grave);
                f.Add(Necrofear, CardLocation.Grave);
                f.Add(Ash, CardLocation.Grave, 1);
                f.Add(Reborn, CardLocation.Grave);
                if (state == "Skill Drain" || state == "disabled Drain")
                {
                    var drain = f.Add(82732705, CardLocation.SpellZone, 1);
                    if (state == "disabled Drain") Set(drain, "Disabled", 1);
                }
                if (state == "Bagooska")
                {
                    live.Position = (int)CardPosition.FaceUpDefence;
                    f.Add(90590303, CardLocation.MonsterZone).Position = (int)CardPosition.FaceUpDefence;
                }
                var wave = f.Add(Wave, CardLocation.Grave);
                Require(f.Activate(wave, 1), "Declined Wave after Muckraker");
                f.Move(wave, CardLocation.Removed);
                bool finish = state == "exact" || state == "disabled Drain";
                Is(f.Select(HintMsg.SpSummon, ruler, ka), finish ? ka : ruler, "Invalid Ka revival estimate: " + state);
            }
        });
    }

    private static void AbominationBurn()
    {
        Run("Abomination destroys our Ruler in the End Phase for visible lethal damage", () =>
        {
            foreach (bool reversed in new[] { false, true })
            {
                var f = new Fixture();
                f.Duel.Phase = DuelPhase.End;
                f.Duel.Fields[1].LifePoints = 1000;
                var boss = f.Add(Abomination, CardLocation.MonsterZone);
                var ruler = f.Add(Ruler, CardLocation.MonsterZone);
                var warwolf = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var wall = f.Add(67284908, CardLocation.MonsterZone, 1);
                wall.Position = (int)CardPosition.FaceUpDefence;
                var offered = new[] { boss, warwolf, wall, ruler };
                if (reversed) Array.Reverse(offered);
                Require(f.Activate(boss, 2), "Abomination declined the End Phase trigger");
                Is(f.Select(HintMsg.Destroy, offered), ruler, "Abomination missed the lethal Ruler trigger");
                f.Target(ruler);
                f.EndChain(resolve: index => f.Move(ruler, CardLocation.Grave));
                Require(f.Activate(ruler, 1), "Ruler did not trigger after destruction");
                f.EndChain(resolve: index =>
                {
                    f.Move(ruler, CardLocation.Hand);
                    Is(f.Select(HintMsg.Control, wall, warwolf), warwolf, "Ruler took a high-DEF monster over lethal ATK");
                });
            }
        });
        Run("Abomination keeps Ruler when burn is short, unavailable or protected", () =>
        {
            foreach (string state in new[] { "short", "protected", "spent", "Called", "Necrovalley", "unknown", "not offered" })
            {
                var f = new Fixture();
                f.Duel.Phase = DuelPhase.End;
                f.Duel.Fields[1].LifePoints = state == "short" ? 1001 : 1000;
                var boss = f.Add(Abomination, CardLocation.MonsterZone);
                var ruler = f.Add(Ruler, CardLocation.MonsterZone);
                ClientCard enemy;
                if (state == "unknown")
                {
                    enemy = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence) { Controller = 1 };
                    f.Duel.Fields[1].MonsterZone[0] = enemy;
                }
                else enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "protected") f.Add(Rhino, CardLocation.MonsterZone);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "spent")
                {
                    Require(f.Activate(f.Add(Ruler, CardLocation.Grave), 1), "Failed to spend Ruler's trigger");
                    f.EndChain(true);
                }
                if (state == "Called")
                {
                    var other = f.Add(Ruler, CardLocation.Grave);
                    BanishThreat(f, Called, other);
                    f.EndChain(resolve: index => f.Move(other, CardLocation.Removed));
                    f.Move(f.Duel.Fields[1].SpellZone[0], CardLocation.Grave);
                }
                Require(f.Activate(boss, 2), "Skipped ordinary opponent removal under " + state);
                var offered = state == "not offered" ? new[] { boss, enemy } : new[] { ruler, boss, enemy };
                Is(f.Select(HintMsg.Destroy, offered), enemy, "Spent Ruler despite " + state);
            }
        });
        Run("Abomination tracks all three destruction triggers independently even when negated", () =>
        {
            var f = new Fixture();
            var boss = f.Add(Abomination, CardLocation.MonsterZone);
            f.Add(Warwolf, CardLocation.MonsterZone, 1);
            foreach (int effect in new[] { 0, 1, 2 })
            {
                if (effect == 1) f.Duel.Phase = DuelPhase.Battle;
                if (effect == 2) f.Duel.Phase = DuelPhase.End;
                Require(f.Activate(boss, effect), "Suppressed an independent trigger " + effect);
                f.EndChain(true);
                Require(!f.Activate(boss, effect), "Repeated a spent trigger " + effect);
            }
            f.Duel.Turn++;
            f.AI.OnNewTurn();
            Require(f.Activate(boss, 2), "Abomination did not reset next turn");
        });
        Run("Only an immediate Ruler burn may spend the last reserved Sanctuary zone", () =>
        {
            foreach (int life in new[] { 1000, 1001 })
            {
                var f = FinalMessage(false);
                f.Duel.Fields[1].LifePoints = life;
                f.Add(Warwolf, CardLocation.MonsterZone, 1);
                Require(f.Activate(f.Add(Ruler, CardLocation.Grave), 1) == (life == 1000),
                    "Ruler misread the final zone at " + life + " LP");
            }
        });
    }

    private static Fixture MuckrakerOpening(int life)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Duel.Fields[1].LifePoints = life;
        // Marshmallon is public only after the opposing set card reaches the GY.
        f.Add(31305911, CardLocation.Grave, 1);
        var ka = f.Add(Ka, CardLocation.MonsterZone);
        Require(f.Activate(ka, 1), "Could not spend Ka's search");
        f.EndChain();
        f.Move(ka, CardLocation.Grave);
        f.Add(Wave, CardLocation.Hand);
        f.Add(Rhino, CardLocation.Hand);
        foreach (int id in new[] { Curse, Ruler, Ruler, Necrofear }) f.Add(id, CardLocation.Grave);
        f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
        return f;
    }

    private static void MuckrakerFinish()
    {
        Run("Muckraker spends Curse only where Ruler and Ka fall short of lethal", () =>
        {
            foreach (int life in new[] { 6600, 6601, 7200, 7201 })
            foreach (bool reversed in new[] { true, false })
            {
                var f = MuckrakerOpening(life);
                var wave = f.Bot.Hand.First(c => c.Id == Wave);
                var rhino = f.Bot.Hand.First(c => c.Id == Rhino);
                var ka = f.Bot.Graveyard.First(c => c.Id == Ka);
                var curse = f.Bot.Graveyard.First(c => c.Id == Curse);
                var ruler = f.Bot.Graveyard.First(c => c.Id == Ruler);
                bool trade = life > 6600 && life <= 7200;
                var offered = new[] { ka, curse, ruler };
                if (reversed) Array.Reverse(offered);
                Require(f.Activate(f.Bot.MonsterZone[5], 0), "Muckraker missed a live revival");
                var chosen = f.Select(HintMsg.SpSummon, offered);
                Is(chosen, trade ? curse : ruler, "Wrong first revival at " + life);
                f.Target(chosen);
                f.EndChain(resolve: index =>
                {
                    var discard = f.Select(HintMsg.Discard, rhino, wave);
                    Is(discard, trade ? wave : rhino, "Wrong discard at " + life);
                    f.Move(discard, CardLocation.Grave);
                    f.Move(chosen, CardLocation.MonsterZone);
                });
                if (!trade) continue;
                Require(f.Activate(wave, 1), "Wave did not continue after Curse");
                f.Move(wave, CardLocation.Removed);
                Is(f.Select(HintMsg.SpSummon, ruler, ka), ka, "Wave missed lethal Ka after Curse");
            }
        });
        Run("Muckraker keeps Ruler when Wave, a second zone or direct attacks are unavailable", () =>
        {
            foreach (string state in new[] { "no Wave", "Iron Wall", "Lancea", "Necrovalley", "Skill Drain",
                "Called", "S:P", "Swords", "one zone", "final letter" })
            {
                var f = MuckrakerOpening(7000);
                if (state == "no Wave") f.Move(f.Bot.Hand.First(c => c.Id == Wave), CardLocation.Removed);
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "Skill Drain") f.Add(82732705, CardLocation.SpellZone, 1);
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1); // The hand tribute uses the quick effect, not the GY trigger.
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                if (state == "Called")
                {
                    var other = f.Add(Ka, CardLocation.Grave);
                    BanishThreat(f, Called, other);
                    f.EndChain(resolve: index => f.Move(other, CardLocation.Removed));
                    f.Move(f.Duel.Fields[1].SpellZone[0], CardLocation.Grave);
                }
                if (state == "S:P")
                {
                    var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
                    f.Chain(sp, Desc(LittleKnight, 0));
                    f.EndChain();
                    f.Move(sp, CardLocation.Grave);
                }
                if (state == "one zone" || state == "final letter")
                {
                    foreach (int id in new[] { Tour, Rhino, Doomdog }.Take(state == "one zone" ? 3 : 2))
                        f.Add(id, CardLocation.MonsterZone).Position = (int)CardPosition.FaceUpDefence;
                    if (state == "final letter")
                        foreach (int id in new[] { Board, Sanctuary, LetterI, LetterN, LetterA, Judgment })
                            f.Add(id, CardLocation.SpellZone);
                    f.Move(f.Bot.MonsterZone[5], CardLocation.MonsterZone);
                }
                // Isolate ranking of offered targets, independent of whether
                // activation would have been worthwhile under a floodgate.
                var muck = f.Bot.MonsterZone.First(c => c != null && c.Id == Muckraker);
                f.Chain(muck, Desc(Muckraker, 0));
                var ruler = f.Bot.Graveyard.First(c => c.Id == Ruler);
                var curse = f.Bot.Graveyard.First(c => c.Id == Curse);
                Is(f.Select(HintMsg.SpSummon, curse, ruler), ruler, "Projected a blocked finish under " + state);
            }
        });
        Run("Crow removing Ka after Muckraker targeted Curse cancels the Wave discard", () =>
        {
            var f = MuckrakerOpening(7000);
            var ka = f.Bot.Graveyard.First(c => c.Id == Ka);
            var curse = f.Bot.Graveyard.First(c => c.Id == Curse);
            var ruler = f.Bot.Graveyard.First(c => c.Id == Ruler);
            Require(f.Activate(f.Bot.MonsterZone[5], 0), "Muckraker declined the finish");
            Is(f.Select(HintMsg.SpSummon, ruler, curse, ka), curse, "Did not establish the Curse route");
            f.Target(curse);
            BanishThreat(f, Crow, ka);
            f.EndChain(resolve: index =>
            {
                if (index == 2) f.Move(ka, CardLocation.Removed);
                else
                {
                    var rhino = f.Bot.Hand.First(c => c.Id == Rhino);
                    Is(f.Select(HintMsg.Discard, f.Bot.Hand.First(c => c.Id == Wave), rhino), rhino,
                        "Paid Wave for a missing second revival");
                }
            });
        });
    }

    private static Fixture CamouflageOpening(int spirit = Malice)
    {
        var f = new Fixture();
        f.Duel.Turn = 3;
        f.Duel.Fields[1].LifePoints = 6000;
        f.Add(Ka, CardLocation.MonsterZone);
        f.Add(spirit, CardLocation.MonsterZone);
        f.Add(Camouflage, CardLocation.SpellZone);
        f.Add(Doomdog, CardLocation.Grave);
        f.Add(Rhino, CardLocation.Hand);
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        main.SpecialSummonableCards.Add(f.Bot.ExtraDeck.First(c => c.Id == Muckraker));
        f.Duel.MainPhase = main;
        return f;
    }

    private static void CamouflageFinish()
    {
        Run("An open Ka and Dark Spirit preserve Camouflage for the second attack", () =>
        {
            foreach (int spirit in new[] { Malice, Banishment })
            foreach (int life in new[] { 6000, 7600 })
            {
                var f = CamouflageOpening(spirit);
                f.Duel.Fields[1].LifePoints = life;
                var ka = f.Bot.MonsterZone[0];
                var partner = f.Bot.MonsterZone[1];
                var camo = f.Bot.SpellZone[0];
                var main = f.Duel.MainPhase;
                main.ActivableCards.Add(camo);
                main.ActivableDescs.Add(Desc(Camouflage, 0));
                main.ActivableIndexes.Add(0);
                Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.ToBattlePhase,
                    "Spent Ka on Muckraker or an early refresh at " + life);
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                Require(BattleMenu(f, camo, ka, partner) == BattlePhaseAction.BattleAction.Attack,
                    "Spent Camouflage before the first attack");
                f.Duel.Fields[1].LifePoints -= ka.Attack;
                Require(BattleMenu(f, camo, partner) == BattlePhaseAction.BattleAction.Activate,
                    "Missed the refresh with a second attacker still available");
                f.Announce(camo, 0);
                Is(f.Select(HintMsg.ToGrave, ka), ka, "Refresh missed the spent Ka");
            }
        });
        Run("An unavailable second attack does not suppress offered Muckraker lines", () =>
        {
            foreach (string state in new[] { "7601 LP", "no battle", "set", "used", "Decree", "borrowed",
                "disabled", "Swords", "Macro Cosmos", "Necrovalley", "S:P" })
            {
                var f = CamouflageOpening();
                var ka = f.Bot.MonsterZone[0];
                var camo = f.Bot.SpellZone[0];
                if (state == "7601 LP") f.Duel.Fields[1].LifePoints = 7601;
                if (state == "no battle") f.Duel.MainPhase.CanBattlePhase = false;
                if (state == "set") camo.Position = (int)CardPosition.FaceDownDefence;
                if (state == "used")
                {
                    f.Duel.Fields[1].LifePoints = 9000;
                    Require(f.Activate(camo, 0), "Could not spend Camouflage on the live Ka search");
                    f.EndChain(true);
                    f.Duel.Fields[1].LifePoints = 6000;
                }
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
                if (state == "borrowed") Set(ka, "Owner", 1);
                if (state == "disabled") Set(ka, "Disabled", 1);
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "Macro Cosmos") f.Add(30241314, CardLocation.SpellZone, 1);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "S:P")
                {
                    var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
                    f.Chain(sp, Desc(LittleKnight, 0));
                    f.EndChain();
                    f.Move(sp, CardLocation.Grave);
                }
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.SpSummon,
                    "Projected an unavailable second swing under " + state);
            }
        });
        Run("A targeted or disabled Ka may still use Camouflage before battle", () =>
        {
            foreach (bool targeted in new[] { true, false })
            {
                var f = CamouflageOpening();
                var ka = f.Bot.MonsterZone[0];
                if (targeted)
                {
                    f.Chain(f.Add(10045474, CardLocation.SpellZone, 1), -1);
                    f.Target(ka);
                }
                else Set(ka, "Disabled", 1);
                Require(f.Activate(f.Bot.SpellZone[0], 0), "Held Camouflage past a necessary response");
                Is(f.Select(HintMsg.ToGrave, ka), ka, "Missed the threatened Ka");
            }
        });
    }

    // Reconstruct the public progress of one Board through moves on its own
    // resolving links. A third letter placed by Sentence never advances it.
    private static Fixture CrowdedBoard(int accelerated = 0)
    {
        var f = new Fixture();
        var board = f.Add(Board, CardLocation.SpellZone);
        f.Add(Camouflage, CardLocation.SpellZone);
        f.Add(Shield, CardLocation.SpellZone);
        f.Add(Sanctuary, CardLocation.SpellZone);
        f.Add(Ka, CardLocation.MonsterZone);
        f.Add(Tour, CardLocation.MonsterZone);
        f.Add(Doomdog, CardLocation.MonsterZone);
        f.Add(Malice, CardLocation.MonsterZone);
        f.Duel.Player = 1;
        f.Duel.Phase = DuelPhase.End;
        f.Duel.Turn = 2;
        foreach (int id in new[] { LetterI, LetterN, accelerated == 0 ? LetterA : accelerated })
        {
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var letter = f.Add(id, CardLocation.Hand);
            if (id == accelerated)
            {
                var sentence = f.Add(Sentence, CardLocation.SpellZone);
                f.Chain(sentence, Desc(Sentence, 1));
                f.Move(sentence, CardLocation.Grave);
            }
            else f.Chain(board, -1);
            f.EndChain(resolve: link =>
            {
                f.Move(letter, id == LetterI ? CardLocation.MonsterZone : CardLocation.SpellZone);
                if (id == LetterI) MessageMonster(letter);
                else letter.Position = (int)CardPosition.FaceUpAttack;
            });
            f.Duel.Turn += 2;
        }
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Chain(board, -1);
        return f;
    }

    private static void CamouflageMessage()
    {
        Run("Camouflage opens the last Sanctuary slot for the exact natural message", () =>
        {
            foreach (int accelerated in new[] { 0, LetterL })
            foreach (bool inHand in new[] { false, true })
            {
                var f = CrowdedBoard(accelerated);
                int due = accelerated == 0 ? LetterL : LetterA;
                var letter = inHand ? f.Add(due, CardLocation.Hand) : Card(due, CardLocation.Deck);
                var camo = f.Bot.SpellZone[1];
                var ka = f.Bot.MonsterZone[0];
                Require(f.AI.OnSelectChain(new[] { camo }, new[] { Desc(Camouflage, 0) }, new[] { false }) == 0,
                    "Missed a winning response for " + due);
                f.Announce(camo, 0);
                Is(f.Select(HintMsg.ToGrave, ka), ka, "Missed the available Main Monster Zone");
                f.Target(ka);
                f.EndChain(resolve: link =>
                {
                    if (link == 2)
                    {
                        f.Move(ka, CardLocation.Grave);
                        Require(!f.AI.OnSelectYesNo(Desc(Camouflage, 3)), "Refilled the only remaining zone");
                    }
                    else
                    {
                        Require(f.AI.OnSelectYesNo(Desc(Sanctuary, 0)), "Declined the winning Sanctuary placement");
                        f.Move(letter, CardLocation.MonsterZone);
                        MessageMonster(letter);
                    }
                });
                Require(f.Bot.Graveyard.Contains(ka) && f.Bot.MonsterZone.Contains(letter) && f.Queued == 0,
                    "The final placement left an unexpected body or queued prompt");
            }
        });
        Run("Camouflage waits when the due letter cannot win through this Board", () =>
        {
            foreach (string state in new[] { "other Board", "negated", "disabled", "no Sanctuary", "early A",
                "grave", "banished", "monster space", "spell space", "our End", "Main", "no link" })
            {
                var f = CrowdedBoard(state == "early A" ? LetterA : 0);
                if (state == "other Board")
                {
                    f.Move(f.Bot.SpellZone[2], CardLocation.Grave);
                    f.Chain(f.Add(Board, CardLocation.SpellZone), -1);
                }
                if (state == "negated") f.Duel.NegatedChainIndexList.Add(1);
                if (state == "disabled") Set(f.Bot.SpellZone[0], "Disabled", 1);
                if (state == "no Sanctuary") f.Move(f.Bot.SpellZone[5], CardLocation.Grave);
                if (state == "grave") f.Add(LetterL, CardLocation.Grave);
                if (state == "banished") f.Add(LetterL, CardLocation.Removed);
                if (state == "monster space") f.Move(f.Bot.MonsterZone[1], CardLocation.Grave);
                if (state == "spell space") f.Move(f.Bot.SpellZone[2], CardLocation.Grave);
                if (state == "our End") f.Duel.Player = 0;
                if (state == "Main") f.Duel.Phase = DuelPhase.Main2;
                if (state == "no link")
                {
                    f.EndChain();
                    f.Add(Wave, CardLocation.Grave);
                }
                Require(!f.Activate(f.Bot.SpellZone[1], 0) && f.Queued == 0,
                    "Gave up Ka without a winning lower Board link under " + state);
            }
        });
        Run("Camouflage rechecks the lower Board and available zones at revival", () =>
        {
            foreach (string change in new[] { "monster space", "spell space", "lost Sanctuary", "negated", "lost L" })
            {
                var f = CrowdedBoard();
                var camo = f.Bot.SpellZone[1];
                var ka = f.Bot.MonsterZone[0];
                f.Announce(camo, 0);
                f.Target(ka);
                f.Duel.SolvingChainIndex = 2;
                if (change == "monster space") f.Move(f.Bot.MonsterZone[1], CardLocation.Grave);
                if (change == "spell space") f.Move(f.Bot.SpellZone[2], CardLocation.Grave);
                if (change == "lost Sanctuary") f.Move(f.Bot.SpellZone[5], CardLocation.Grave);
                if (change == "negated") f.Duel.NegatedChainIndexList.Add(1);
                if (change == "lost L") f.Add(LetterL, CardLocation.Grave);
                f.Move(ka, CardLocation.Grave);
                Require(f.AI.OnSelectYesNo(Desc(Camouflage, 3)) && f.Queued == 0,
                    "Needlessly declined Ka's revival after " + change);
            }
        });
        Run("A completed Board link cannot reserve a zone during a later revival prompt", () =>
        {
            var f = CrowdedBoard();
            var ka = f.Bot.MonsterZone[0];
            f.Chain(f.Bot.SpellZone[1], Desc(Camouflage, 0));
            f.Target(ka);
            f.AppendChain(f.Bot.SpellZone[0], -1);
            f.EndChain(resolve: link =>
            {
                if (link != 1) return;
                f.Move(ka, CardLocation.Grave);
                Require(f.AI.OnSelectYesNo(Desc(Camouflage, 3)), "Counted an already resolved higher Board link");
            });
        });
    }

    private static Fixture RulerUnderAttack(int trap, int life, bool issueOrder = true)
    {
        var f = new Fixture();
        f.Duel.Turn = 7;
        f.Duel.Phase = DuelPhase.BattleStart;
        f.Duel.Fields[1].LifePoints = life;
        f.Bot.LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        var ruler = f.Add(Ruler, CardLocation.MonsterZone);
        var camo = f.Add(Camouflage, CardLocation.SpellZone);
        f.Add(Judgment, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        f.Add(Wave, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        if (issueOrder)
            Require(BattleMenu(f, camo, ruler) == BattlePhaseAction.BattleAction.Attack, "No direct attack ordered");
        f.Bot.BattlingMonster = ruler;
        f.Chain(f.Add(trap, CardLocation.SpellZone, 1), -1);
        f.Target(ruler);
        return f;
    }

    private static ClientCard TrapResponse(Fixture f, params ClientCard[] choices)
    {
        var descriptions = choices.Select(c => c.Id == Judgment ? -1 : Desc(c.Id, c.Id == Shield ? 1 : 0)).ToArray();
        int selected = f.AI.OnSelectChain(choices, descriptions, new bool[choices.Length]);
        Require(selected >= 0 && selected < choices.Length, "No offered response selected");
        return choices[selected];
    }

    private static void AttackTrapResponses()
    {
        Run("Judgment protects both Ruler hits when Camouflage must wait for damage", () =>
        {
            foreach (int id in new[] { Prison, Armor, Cylinder })
            foreach (int life in new[] { 2201, 3600, 4400 })
            {
                var f = RulerUnderAttack(id, life);
                var camo = f.Bot.SpellZone[0];
                var judgment = f.Bot.SpellZone[1];
                var ruler = f.Bot.BattlingMonster;
                Is(TrapResponse(f, camo, f.Bot.SpellZone[2], judgment), judgment,
                    "Lost the first hit against " + id + " at " + life);
                f.AppendChain(judgment, -1);
                f.Duel.NegatedChainIndexList.Add(1);
                f.EndChain();
                f.Bot.BattlingMonster = null;
                f.Duel.Fields[1].LifePoints -= ruler.Attack;
                Require(BattleMenu(f, camo) == BattlePhaseAction.BattleAction.Activate,
                    "Did not refresh the spent attacker after Judgment");
                f.Announce(camo, 0);
                Is(f.Select(HintMsg.ToGrave, ruler), ruler, "Lost the second attack target");
            }
        });
        Run("Spirit Shield pays for Sakuretsu Armor and keeps Camouflage for the second hit", () =>
        {
            var f = RulerUnderAttack(Armor, 3600);
            var shield = f.Add(Shield, CardLocation.SpellZone);
            var ruler = f.Add(Ruler, CardLocation.Grave);
            var tour = f.Add(Tour, CardLocation.Grave);
            var camo = f.Bot.SpellZone[0];
            Is(TrapResponse(f, f.Bot.SpellZone[1], camo, shield), shield, "Paid half LP with Spirit Shield ready");
            f.Announce(shield, 1);
            Is(f.Select(HintMsg.Remove, ruler, tour), tour, "Banished a live Ruler before Tour Guide");
            f.Move(tour, CardLocation.Removed);
            Require(!f.Activate(camo, 0) && f.Queued == 0, "Camouflage chained above Shield for the same threat");
            f.Duel.NegatedChainIndexList.Add(2);
            Require(f.Activate(camo, 0), "Camouflage ignored the original threat after Shield was negated");
        });
        Run("Camouflage remains the dodge without a needed and achievable second hit", () =>
        {
            foreach (int id in new[] { Prison, Armor, Cylinder })
            foreach (string state in new[] { "one hit", "short", "no counter", "no order", "no active attack" })
            {
                int life = state == "one hit" ? 2200 : state == "short" ? 4401 : 3600;
                var f = RulerUnderAttack(id, life, state != "no order");
                if (state == "no active attack") f.Bot.BattlingMonster = null;
                var camo = f.Bot.SpellZone[0];
                var choices = new List<ClientCard> { f.Bot.SpellZone[2], camo };
                if (state != "no counter")
                {
                    choices.Insert(0, f.Bot.SpellZone[1]);
                    if (id == Armor)
                    {
                        f.Add(Ruler, CardLocation.Grave);
                        choices.Insert(0, f.Add(Shield, CardLocation.SpellZone));
                    }
                }
                Is(TrapResponse(f, choices.ToArray()), camo, "Unneeded priority against " + id + " under " + state);
            }
        });
        Run("A new enemy target above Spirit Shield still needs Camouflage", () =>
        {
            var f = RulerUnderAttack(Armor, 3600);
            var ruler = f.Bot.BattlingMonster;
            f.Announce(f.Add(Shield, CardLocation.SpellZone), 1);
            f.Move(f.Add(Tour, CardLocation.Grave), CardLocation.Removed);
            var ka = f.Add(Ka, CardLocation.MonsterZone);
            f.AppendChain(f.Add(10045474, CardLocation.SpellZone, 1), -1);
            f.Target(ka);
            Require(f.Activate(f.Bot.SpellZone[0], 0), "Ignored the later targeting effect");
            Is(f.Select(HintMsg.ToGrave, ruler, ka), ka, "Treated the countered Armor as an active threat");
        });
        Run("Wave saves its shared use against a transient attack Trap alone", () =>
        {
            foreach (int id in new[] { Prison, Armor, Cylinder })
            {
                var f = RulerUnderAttack(id, 5800);
                var wave = f.Bot.SpellZone[2];
                Require(!f.Activate(wave, 0) && f.Queued == 0, "Spent Wave on the resolving attack Trap " + id);
                f.Add(Shield, CardLocation.SpellZone, 1);
                Require(f.Activate(wave, 0), "Ignored another face-up card while the attack Trap was pending");
            }
        });
        Run("Wave can open a necessary back row for a real fourth message", () =>
        {
            foreach (string state in new[] { "full", "free monster", "no Sanctuary", "missing L", "early A" })
            {
                var f = CrowdedBoard(state == "early A" ? LetterA : 0);
                f.EndChain();
                f.Duel.Player = 0;
                f.Duel.Turn++;
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Move(f.Bot.SpellZone[2], CardLocation.Grave);
                var wave = f.Add(Wave, CardLocation.SpellZone);
                wave.Position = (int)CardPosition.FaceDownDefence;
                if (state == "free monster" || state == "no Sanctuary") f.Move(f.Bot.MonsterZone[1], CardLocation.Grave);
                if (state == "no Sanctuary") f.Move(f.Bot.SpellZone[5], CardLocation.Grave);
                if (state == "missing L") f.Add(LetterL, CardLocation.Grave);
                f.Bot.BattlingMonster = f.Bot.MonsterZone[0];
                f.Chain(f.Add(Prison, CardLocation.SpellZone, 1), -1);
                f.Target(f.Bot.BattlingMonster);
                Require(f.Activate(wave, 0) == (state == "full" || state == "no Sanctuary"),
                    "Wrong final message exception for " + state);
            }
        });
    }

    // Both effects have been negated, but Ka still has its printed ATK.
    // The opposing set card remains unknown throughout the material decision.
    private static Fixture KaBattleOffer(bool canBattle, params int[] links)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Add(Ruler, CardLocation.Grave);
        f.Add(Mastery, CardLocation.Grave);
        f.Add(Ruler, CardLocation.Hand);
        Set(f.Add(Tour, CardLocation.MonsterZone), "Disabled", 1);
        Set(f.Add(Ka, CardLocation.MonsterZone), "Disabled", 1);
        f.Add(69248256, CardLocation.MonsterZone, 1); // Swordsoul Grandmaster - Chixiao
        UnknownBackrow(f);
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = canBattle };
        foreach (int id in links)
        {
            var link = f.Bot.ExtraDeck.First(c => c.Id == id);
            link.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
            main.SpecialSummonableCards.Add(link);
        }
        f.Duel.MainPhase = main;
        return f;
    }

    private static void KaBeforeLink()
    {
        Run("Negated Ka can battle over Chixiao before Phoenix or Muckraker uses it", () =>
        {
            foreach (var links in new[] { new[] { Phoenix, Muckraker }, new[] { Muckraker, Phoenix },
                new[] { Phoenix }, new[] { Muckraker } })
            {
                var f = KaBattleOffer(true, links);
                var tour = f.Bot.MonsterZone[0];
                var ka = f.Bot.MonsterZone[1];
                var chixiao = f.Duel.Fields[1].MonsterZone[0];
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.ToBattlePhase
                    && f.Queued == 0, "Spent the sole 3000 ATK attacker on " + string.Join(",", links));
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
                battle.AttackableCards.Add(tour);
                battle.AttackableCards.Add(ka);
                ka.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
                f.Duel.BattlePhase = battle;
                var command = f.AI.OnSelectBattleCmd(battle);
                Require(command.Action == BattlePhaseAction.BattleAction.Attack && command.Index == 1,
                    "Did not order Ka to attack");
                Is(f.Select(HintMsg.AttackTarget, chixiao), chixiao, "Missed the visible battle target");
                // Continue with the public state if the attack cleared Chixiao.
                f.Move(chixiao, CardLocation.Grave);
                ka.Attacked = true;
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                f.Duel.MainPhase.CanBattlePhase = false;
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.SpSummon,
                    "Held the offered Link after combat");
            }
        });
        Run("A blocked or unprofitable battle does not prevent the offered Link", () =>
        {
            foreach (string state in new[] { "no Battle", "Swords", "equal", "larger", "smaller", "defense",
                "spent", "Ka in defense", "another enemy" })
            {
                var f = KaBattleOffer(state != "no Battle", Phoenix, Muckraker);
                var ka = f.Bot.MonsterZone[1];
                var enemy = f.Duel.Fields[1].MonsterZone[0];
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "equal") Set(enemy, "Attack", 3000);
                if (state == "larger") Set(enemy, "Attack", 3100);
                if (state == "smaller") Set(enemy, "Attack", 1800);
                if (state == "defense") enemy.Position = (int)CardPosition.FaceUpDefence;
                if (state == "spent") ka.Attacked = true;
                if (state == "Ka in defense") ka.Position = (int)CardPosition.FaceUpDefence;
                if (state == "another enemy") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.SpSummon,
                    "Withheld a Link under " + state);
            }
        });
        Run("Only an available Wave discard can reopen the early Link through this battle", () =>
        {
            foreach (bool lanceaResolved in new[] { false, true })
            {
                var f = KaBattleOffer(true, Phoenix, Muckraker);
                f.Add(Wave, CardLocation.Hand);
                if (lanceaResolved)
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                var expected = lanceaResolved ? MainPhaseAction.MainAction.ToBattlePhase : MainPhaseAction.MainAction.SpSummon;
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == expected, "Misread the live Wave discard");
            }
        });
        Run("A spare pair can still make Phoenix while Ka keeps the combat advantage", () =>
        {
            var f = KaBattleOffer(true, Phoenix);
            var tour = f.Bot.MonsterZone[0];
            var ka = f.Bot.MonsterZone[1];
            var rhino = f.Add(Rhino, CardLocation.MonsterZone);
            Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.SpSummon,
                "Held Phoenix despite expendable Link materials");
            var selected = f.Select(HintMsg.LinkMaterial, 2, 2, ka, tour, rhino);
            Require(selected.Contains(tour) && selected.Contains(rhino), "Spent Ka despite a spare pair");
        });
    }

    private static Fixture OpenKaBattle(params int[] links)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Add(Ka, CardLocation.MonsterZone);
        f.Add(Ruler, CardLocation.MonsterZone);
        f.Add(Phoenix, CardLocation.MonsterZone, 0, 5);
        f.Add(Camouflage, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        UnknownBackrow(f);
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (int id in links)
        {
            var link = f.Bot.ExtraDeck.First(c => c.Id == id);
            link.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
            main.SpecialSummonableCards.Add(link);
        }
        f.Duel.MainPhase = main;
        return f;
    }

    private static void OpenBattleDamage()
    {
        Run("Estimating Ka's battle restores both existing battle power values", () =>
        {
            var f = KaBattleOffer(true, Phoenix, Muckraker);
            var ka = f.Bot.MonsterZone[1];
            var enemy = f.Duel.Fields[1].MonsterZone[0];
            ka.RealPower = 117;
            enemy.RealPower = 219;
            Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.ToBattlePhase,
                "Stale battle values changed the forecast");
            Require(ka.RealPower == 117 && enemy.RealPower == 219, "A material forecast changed live battle values");
        });
        Run("Ka, Ruler and Phoenix can deal 7100 before linking in Main Phase 2", () =>
        {
            foreach (var links in new[] { new[] { Rage, Abomination, Muckraker, Unicorn },
                new[] { Abomination, Rage }, new[] { Rage }, new[] { Abomination } })
            {
                var f = OpenKaBattle(links);
                var main = f.Duel.MainPhase;
                Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.ToBattlePhase
                    && f.Queued == 0, "Exchanged an open field for a weaker Link before battle");
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                var remaining = f.Bot.GetMonsters().ToList();
                while (remaining.Count > 0)
                {
                    // Simulate each later menu only if the previous attack connected.
                    var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
                    foreach (var attacker in remaining)
                    {
                        attacker.CanDirectAttack = true;
                        attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                        battle.AttackableCards.Add(attacker);
                    }
                    f.Duel.BattlePhase = battle;
                    var action = f.AI.OnSelectBattleCmd(battle);
                    Require(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index >= 0
                        && action.Index < remaining.Count, "Did not order an available direct attack");
                    var chosen = remaining[action.Index];
                    chosen.Attacked = true;
                    f.Duel.Fields[1].LifePoints -= chosen.Attack;
                    remaining.Remove(chosen);
                }
                Require(f.Duel.Fields[1].LifePoints == 900, "Missed one of the three direct attacks");
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                main.CanBattlePhase = false;
                var next = f.AI.OnSelectIdleCmd(main);
                Require(next.Action == MainPhaseAction.MainAction.SpSummon
                    && new[] { Rage, Abomination }.Contains(main.SpecialSummonableCards[next.Index].Id),
                    "The open attack guard persisted after combat");
            }
        });
        Run("Rage and Abomination remain available when an open attack is blocked or another line exists", () =>
        {
            foreach (string state in new[] { "no Battle", "Main 2", "Swords", "S:P", "defense", "spent", "hand",
                "Wave", "active backrow", "monster" })
            {
                var f = OpenKaBattle(Rage, Abomination);
                var ka = f.Bot.MonsterZone[0];
                if (state == "no Battle") f.Duel.MainPhase.CanBattlePhase = false;
                if (state == "Main 2")
                {
                    f.Duel.Phase = DuelPhase.Main2;
                    f.Duel.MainPhase.CanBattlePhase = false;
                    f.AI.OnNewPhase();
                }
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "S:P")
                {
                    var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
                    f.Chain(sp, Desc(LittleKnight, 0));
                    f.EndChain();
                    f.Move(sp, CardLocation.Grave);
                }
                if (state == "defense") ka.Position = (int)CardPosition.FaceUpDefence;
                if (state == "spent") ka.Attacked = true;
                if (state == "hand") f.Add(Rhino, CardLocation.Hand);
                if (state == "Wave") f.Add(Wave, CardLocation.Grave);
                if (state == "active backrow") f.Add(Shield, CardLocation.SpellZone, 1);
                if (state == "monster") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.SpSummon,
                    "Incorrectly delayed a Link under " + state);
            }
        });
        Run("Rage may use a defensive Ruler and Phoenix only without losing available damage", () =>
        {
            foreach (int delta in new[] { -200, 0, 1 })
            {
                var f = OpenKaBattle(Rage);
                var ka = f.Bot.MonsterZone[0];
                var ruler = f.Bot.MonsterZone[1];
                var phoenix = f.Bot.MonsterZone[5];
                ruler.Position = (int)CardPosition.FaceUpDefence;
                Set(ruler, "Disabled", 1);
                Set(phoenix, "Attack", f.Duel.MainPhase.SpecialSummonableCards[0].Attack + delta);
                var expected = delta > 0 ? MainPhaseAction.MainAction.ToBattlePhase : MainPhaseAction.MainAction.SpSummon;
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == expected, "Wrong material threshold at " + delta);
                if (delta > 0) continue;
                var chosen = f.Select(HintMsg.LinkMaterial, 2, 2, ka, ruler, phoenix);
                Require(chosen.Contains(phoenix) && chosen.Contains(ruler), "Consumed Ka instead of the spare material");
            }
        });
    }

    private static MainPhaseAction MuckrakerMenu(Fixture f, bool reverse, ClientCard[] links,
        ClientCard activation = null, bool battle = true)
    {
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = battle };
        foreach (var link in reverse ? links.Reverse() : links.AsEnumerable())
        {
            link.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
            main.SpecialSummonableCards.Add(link);
        }
        var traps = f.Bot.Hand.Where(c => c.Id == Sentence || c.Id == Camouflage || c.Id == Shield);
        foreach (var trap in reverse ? traps.Reverse() : traps)
        {
            trap.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
            main.SpellSetableCards.Add(trap);
        }
        if (activation != null)
        {
            main.ActivableCards.Add(activation);
            main.ActivableDescs.Add(Desc(activation.Id, activation.Id == Zorc ? 2 : 0));
            main.ActivableIndexes.Add(0);
        }
        f.Duel.MainPhase = main;
        return f.AI.OnSelectIdleCmd(main);
    }

    private static void PlaceMuckraker(Fixture f, ClientCard muck, int slot)
    {
        f.Duel.RemoveCard(CardLocation.Extra, muck, 0, f.Bot.ExtraDeck.IndexOf(muck));
        f.Duel.AddCard(CardLocation.MonsterZone, muck, 0, slot, (int)CardPosition.FaceUpAttack, muck.RawId);
        f.AI.OnMove(muck, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        f.AI.OnSpSummoning();
        f.AI.OnSpSummoned();
    }

    private static Fixture FirstMuckraker(bool reverse)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        var ruler = f.Add(Ruler, CardLocation.MonsterZone);
        var ka = f.Add(Ka, CardLocation.MonsterZone);
        var zorc = f.Add(Zorc, CardLocation.MonsterZone);
        f.Add(Sentence, CardLocation.Hand);
        var camo = f.Add(Camouflage, CardLocation.Hand);
        f.Add(Shield, CardLocation.Hand);
        var wave = f.Add(Wave, CardLocation.Removed);
        var spirit = f.Add(Banishment, CardLocation.Grave);
        foreach (int id in new[] { Pot, Charity, Charity, Reborn }) f.Add(id, CardLocation.Grave);
        var links = f.Bot.ExtraDeck.Where(c => c.Id == Muckraker || c.Id == Phoenix || c.Id == Unicorn || c.Id == Rage).ToArray();
        var action = MuckrakerMenu(f, reverse, links, zorc);
        Require(action.Action == MainPhaseAction.MainAction.SpSummon, "Skipped the first Muckraker");
        var muck = f.Duel.MainPhase.SpecialSummonableCards[action.Index];
        Require(muck.Id == Muckraker, "Skipped the live revival for a different Link");
        var pair = f.Select(HintMsg.LinkMaterial, 2, 2, reverse ? new[] { zorc, ka, ruler } : new[] { ruler, ka, zorc });
        Require(pair.Contains(ka) && pair.Contains(zorc), "First Muckraker consumed Ruler");
        f.Move(ka, CardLocation.Grave);
        f.Move(zorc, CardLocation.Grave);
        PlaceMuckraker(f, muck, 5);
        Require((muck.GetLinkedZones() & 31) != 0, "The second Link has no linked Main Monster Zone");
        Require(MuckrakerMenu(f, reverse, new ClientCard[0], muck).Action == MainPhaseAction.MainAction.Activate,
            "Missed the first revival before the Trap sets");
        f.Announce(muck, 0);
        Is(f.Select(HintMsg.SpSummon, zorc, ka, spirit), ka, "Muckraker failed to revive Ka");
        f.Target(ka);
        f.EndChain(resolve: link =>
        {
            Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), camo, "Missed Camouflage as payment");
            f.Move(camo, CardLocation.Grave);
            f.Move(ka, CardLocation.MonsterZone);
            Set(ka, "Attack", 3300); // Public power of this revived copy.
        });
        ReturnWave(f, camo, wave);
        f.EndChain(resolve: link => f.Move(camo, CardLocation.SpellZone));
        Require(f.Bot.GetMonsters().Sum(c => c.Attack) == 6500 && f.Queued == 0,
            "Did not reach the three-attack offer after resetting Camouflage");
        return f;
    }

    private static Fixture MuckrakerPair(bool negated = false, bool directLocked = false)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        if (directLocked)
        {
            var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
            f.Chain(sp, Desc(LittleKnight, 0));
            f.EndChain();
            f.Move(sp, CardLocation.Grave);
        }
        var muck = f.Bot.ExtraDeck.First(c => c.Id == Muckraker);
        PlaceMuckraker(f, muck, 5);
        f.Add(Ruler, CardLocation.MonsterZone);
        var target = f.Add(negated ? Zorc : Ka, CardLocation.Grave);
        if (negated) f.Add(Ka, CardLocation.MonsterZone);
        var tour = f.Add(Tour, CardLocation.Hand);
        var letter = f.Add(LetterI, CardLocation.Hand);
        Require(f.Activate(muck, 0), "Could not spend the first Muckraker");
        Is(f.Select(HintMsg.SpSummon, target), target, "Wrong first target");
        f.Target(target);
        f.EndChain(negated, link =>
        {
            if (negated) return;
            Is(f.Select(HintMsg.Discard, letter, tour), tour, "Lost I while preparing the second Link");
            f.Move(tour, CardLocation.Grave);
            f.Move(target, CardLocation.MonsterZone);
        });
        if (!negated) f.Add(Doomdog, CardLocation.Hand);
        return f;
    }

    private static MainPhaseAction SecondMuckrakerMenu(Fixture f, bool reverse = false, bool battle = true)
    {
        var links = f.Bot.ExtraDeck.Where(c => c.Id == Muckraker || c.Id == Phoenix).ToArray();
        Require(links.Count(c => c.Id == Muckraker) == 1, "The first copy remained in the Extra Deck");
        return MuckrakerMenu(f, reverse, links, null, battle);
    }

    private static void SpentMuckraker()
    {
        Run("The live Muckraker sets up three attacks before the second copy is considered", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = FirstMuckraker(reverse);
                var set = SecondMuckrakerMenu(f, reverse);
                Require(set.Action == MainPhaseAction.MainAction.SetSpell
                    && f.Duel.MainPhase.SpellSetableCards[set.Index].Id == Sentence,
                    "The second Muckraker spent Ka and Ruler before setting Sentence");
                f.Move(f.Bot.Hand.Single(c => c.Id == Sentence), CardLocation.SpellZone);
                Require(SecondMuckrakerMenu(f, reverse).Action == MainPhaseAction.MainAction.ToBattlePhase && f.Queued == 0,
                    "The spent Link displaced the three available attacks");
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                foreach (int id in new[] { Ka, Ruler, Muckraker })
                {
                    var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
                    foreach (var attacker in f.Bot.GetMonsters().Where(c => !c.Attacked))
                    {
                        attacker.CanDirectAttack = true;
                        attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                        battle.AttackableCards.Add(attacker);
                    }
                    f.Duel.BattlePhase = battle;
                    var order = f.AI.OnSelectBattleCmd(battle);
                    Require(order.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[order.Index].Id == id,
                        "Missed the available attack by " + id);
                    battle.AttackableCards[order.Index].Attacked = true;
                }
                Require(BattleMenu(f, null) == BattlePhaseAction.BattleAction.ToMainPhaseTwo, "Missed Main Phase 2");
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                Require(SecondMuckrakerMenu(f, reverse, false).Action == MainPhaseAction.MainAction.ToEndPhase,
                    "Consumed both Level 8s with reset Camouflage still set after combat");
            }
        });
        Run("The revival stays spent after negation or removal and refreshes on our next turn", () =>
        {
            foreach (bool negated in new[] { false, true })
            foreach (bool removed in new[] { false, true })
            {
                var f = MuckrakerPair(negated);
                if (removed) f.Move(f.Bot.MonsterZone[5], CardLocation.Grave);
                Require(SecondMuckrakerMenu(f).Action == MainPhaseAction.MainAction.ToBattlePhase && f.Queued == 0,
                    "Relied on a second revival after negation or removal");
            }
            var next = MuckrakerPair();
            next.Duel.Turn = 4;
            next.AI.OnNewTurn();
            next.AI.OnNewPhase();
            Require(SecondMuckrakerMenu(next).Action == MainPhaseAction.MainAction.SpSummon,
                "A fresh Link was still blocked after the turn reset");
            var ka = next.Bot.GetMonsters().Single(c => c.Id == Ka);
            var first = next.Bot.MonsterZone[5];
            var ruler = next.Bot.GetMonsters().Single(c => c.Id == Ruler);
            var materials = next.Select(HintMsg.LinkMaterial, 2, 2, first, ka, ruler);
            Require(materials.Contains(ka) && materials.Contains(ruler), "Fresh Muckraker lost the available pair");
            next.Move(ka, CardLocation.Grave);
            next.Move(ruler, CardLocation.Grave);
            int slot = Enumerable.Range(0, 5).First(i => (first.GetLinkedZones() & (1 << i)) != 0);
            var second = next.Bot.ExtraDeck.Single(c => c.Id == Muckraker);
            PlaceMuckraker(next, second, slot);
            var chosen = ChooseActivation(next, first, second);
            next.Announce(chosen, 0);
            Is(next.Select(HintMsg.SpSummon, ruler, ka), ka, "Missed the fresh Ka revival");
        });
        Run("A spent Muckraker still allows other materials and productive Phoenix removal", () =>
        {
            var f = MuckrakerPair();
            var dog = f.Bot.Hand.Single(c => c.Id == Doomdog);
            f.Move(dog, CardLocation.MonsterZone);
            f.Add(Shield, CardLocation.Hand);
            var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
            var ruler = f.Bot.GetMonsters().Single(c => c.Id == Ruler);
            Require(SecondMuckrakerMenu(f).Action == MainPhaseAction.MainAction.SpSummon,
                "Banned all Muckraker materials after the revival");
            var pair = f.Select(HintMsg.LinkMaterial, 2, 2, ruler, ka, dog);
            Require(pair.Contains(dog), "Missed an available Octhros search");

            f = MuckrakerPair();
            f.Add(Swords, CardLocation.SpellZone, 1);
            var clear = SecondMuckrakerMenu(f, true);
            Require(clear.Action == MainPhaseAction.MainAction.SpSummon
                && f.Duel.MainPhase.SpecialSummonableCards[clear.Index].Id == Phoenix,
                "Preserved attacks that require Phoenix to remove Swords");
        });
        Run("A second Muckraker remains available with a blocked attack, opposing set card or live Wave", () =>
        {
            foreach (string state in new[] { "no Battle", "S:P", "defense", "no attack", "set backrow", "live Wave" })
            {
                var f = MuckrakerPair(false, state == "S:P");
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                if (state == "defense") ka.Position = (int)CardPosition.FaceUpDefence;
                if (state == "no attack") Set(ka, "Attack", 0);
                if (state == "set backrow") UnknownBackrow(f);
                if (state == "live Wave") f.Add(Wave, CardLocation.Grave);
                var second = f.Bot.ExtraDeck.Single(c => c.Id == Muckraker);
                var action = MuckrakerMenu(f, false, new[] { second }, null, state != "no Battle");
                Require(action.Action == MainPhaseAction.MainAction.SpSummon, "Blocked the Link under " + state);
            }
        });
        Run("Main Phase 2 keeps the last Camouflage bodies unless the set Trap cannot help", () =>
        {
            foreach (string state in new[] { "set", "none", "face-up", "Decree", "spare Fiend", "live Wave", "blocked Wave" })
            {
                var f = MuckrakerPair();
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                if (state != "none")
                {
                    var camo = f.Add(Camouflage, CardLocation.SpellZone);
                    if (state != "face-up") camo.Position = (int)CardPosition.FaceDownDefence;
                }
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone);
                if (state == "spare Fiend") f.Add(Curse, CardLocation.MonsterZone);
                if (state == "live Wave" || state == "blocked Wave") f.Add(Wave, CardLocation.Grave);
                if (state == "blocked Wave") f.Add(30459350, CardLocation.SpellZone);
                var action = SecondMuckrakerMenu(f, false, false);
                var expected = state == "set" || state == "blocked Wave" ?
                    MainPhaseAction.MainAction.ToEndPhase : MainPhaseAction.MainAction.SpSummon;
                Require(action.Action == expected, "Wrong second Link decision with " + state);
            }
        });
        Run("A single newly enabled Ruler or Necrofear is available after the stronger attacks", () =>
        {
            foreach (int id in new[] { Ruler, Necrofear })
            foreach (bool blocked in new[] { false, true })
            {
                var f = MuckrakerPair();
                var held = f.Add(id, CardLocation.Hand);
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                Set(ka, "Attack", 3300);
                f.Add(Camouflage, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                if (blocked) f.Add(30459350, CardLocation.SpellZone); // Stops a banish cost, not Ruler's count.
                Require(SecondMuckrakerMenu(f).Action == MainPhaseAction.MainAction.ToBattlePhase,
                    "Traded the two attackers for a weaker pre-battle summon");
                foreach (var attacker in f.Bot.GetMonsters()) attacker.Attacked = true;
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                var action = SecondMuckrakerMenu(f, false, false);
                if (blocked && id == Necrofear)
                {
                    Require(action.Action == MainPhaseAction.MainAction.ToEndPhase, "Counted a prohibited banish cost");
                    continue;
                }
                Require(action.Action == MainPhaseAction.MainAction.SpSummon, "Missed a newly enabled Main Phase 2 summon");
                var ruler = f.Bot.GetMonsters().Single(c => c.Id == Ruler);
                var first = f.Bot.MonsterZone[5];
                var next = f.Duel.MainPhase.SpecialSummonableCards[action.Index];
                Require(next.Id == Muckraker, "Wrong post-battle Link");
                f.Select(HintMsg.LinkMaterial, 2, 2, ruler, ka);
                f.Move(ruler, CardLocation.Grave);
                f.Move(ka, CardLocation.Grave);
                PlaceMuckraker(f, next, Enumerable.Range(0, 5).First(i => (first.GetLinkedZones() & (1 << i)) != 0));
                if (id == Ruler) Is(ChooseActivation(f, held), held, "Missed Ruler after the new fuel");
                else
                {
                    var main = new MainPhase { CanEndPhase = true };
                    main.SpecialSummonableCards.Add(held);
                    f.Duel.MainPhase = main;
                    Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon,
                        "Missed Necrofear after the new fuel");
                }
            }
        });
        Run("Necrofear plus Curse can improve the first battle only if the two summons fit", () =>
        {
            foreach (string state in new[] { "open", "one zone", "Iron Wall", "spent Curse" })
            {
                var f = MuckrakerPair();
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                var ruler = f.Bot.GetMonsters().Single(c => c.Id == Ruler);
                var first = f.Bot.MonsterZone[5];
                Set(ka, "Attack", 3300);
                var original = f.Add(Necrofear, CardLocation.Hand);
                var curse = f.Add(Curse, CardLocation.Hand);
                if (state == "one zone")
                    foreach (int id in new[] { Tour, Rhino, Rhino })
                        f.Add(id, CardLocation.MonsterZone).Position = (int)CardPosition.FaceDownDefence;
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone);
                if (state == "spent Curse")
                {
                    foreach (int id in new[] { Zorc, Banishment, Malice }) f.Add(id, CardLocation.Removed);
                    Require(f.Activate(curse, 0), "Could not spend the Curse effect");
                    f.EndChain(true);
                }
                var action = SecondMuckrakerMenu(f);
                if (state != "open")
                {
                    Require(action.Action == MainPhaseAction.MainAction.ToBattlePhase, "Projected two summons with " + state);
                    continue;
                }
                Require(action.Action == MainPhaseAction.MainAction.SpSummon, "Missed the available double extension");
                var next = f.Duel.MainPhase.SpecialSummonableCards[action.Index];
                Require(next.Id == Muckraker, "Wrong Link for Necrofear and Curse");
                f.Select(HintMsg.LinkMaterial, 2, 2, ka, ruler);
                f.Move(ka, CardLocation.Grave);
                f.Move(ruler, CardLocation.Grave);
                PlaceMuckraker(f, next, Enumerable.Range(0, 5).First(i => (first.GetLinkedZones() & (1 << i)) != 0));
                var main = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
                main.SpecialSummonableCards.Add(original);
                f.Duel.MainPhase = main;
                Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.SpSummon, "Missed original Necrofear");
                var cost = f.Select(HintMsg.Remove, 3, 3, ka, ruler, f.Bot.Graveyard.Single(c => c.Id == Tour));
                foreach (var card in cost) f.Move(card, CardLocation.Removed);
                f.Move(original, CardLocation.MonsterZone);
                f.AI.OnSpSummoning();
                f.AI.OnSpSummoned();
                Is(ChooseActivation(f, curse), curse, "Missed the three banished Fiends");
                f.Announce(curse, 0);
                var recycle = f.Select(HintMsg.ToDeck, 3, 3, cost.ToArray());
                foreach (var card in recycle) f.Target(card);
                f.EndChain(resolve: link =>
                {
                    f.Move(curse, CardLocation.MonsterZone);
                    foreach (var card in recycle) f.Move(card, CardLocation.Deck);
                });
                Require(f.Bot.GetMonsters().Sum(c => c.Attack) == 7000 && f.Queued == 0,
                    "The modeled double extension did not leave 7000 attack power");
            }
        });
    }

    private static void ZorcDiscard()
    {
        Run("Zorc keeps a live Octhros after Mastery discarded Wave to find Ka", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (bool announced in new[] { false, true })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Add(Warwolf, CardLocation.MonsterZone, 1);
                f.Add(Warwolf, CardLocation.MonsterZone, 1);
                UnknownBackrow(f);
                f.Add(Sanctuary, CardLocation.SpellZone);
                var zorc = f.Add(Zorc, CardLocation.Hand);
                var dog = f.Add(Doomdog, CardLocation.Hand);
                var shield = f.Add(Shield, CardLocation.Hand);
                var wave = f.Add(Wave, CardLocation.Hand);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var ka = Card(Ka, CardLocation.Deck);
                var ruler = Card(Ruler, CardLocation.Deck);
                Is(ChooseActivation(f, zorc, mastery), mastery, "Did not begin with Mastery");
                f.Move(mastery, CardLocation.SpellZone);
                mastery.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(mastery, 0);
                Is(f.Select(HintMsg.Discard, zorc, dog, shield, wave), wave, "Missed the Wave discard");
                f.Move(wave, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.AddToHand, Card(Board, CardLocation.Deck), ruler, ka), ka, "Missed Ka");
                    f.Move(ka, CardLocation.Hand);
                });
                f.Move(mastery, CardLocation.Grave);
                Is(ChooseActivation(f, ka, zorc), zorc, "Did not offer the Zorc search before Ka");
                // Exercise both the accepted action and the announced link.
                // Zorc itself is excluded by Lua from the additional discard.
                if (announced) f.Announce(zorc, 0);
                var offered = reverse ? new[] { shield, dog, ka } : new[] { dog, shield, ka };
                Is(f.Select(HintMsg.Discard, offered), shield, "Spent Octhros because the offer order changed");
                if (!announced) f.Announce(zorc, 0);
                f.Move(shield, CardLocation.Grave);
                f.Move(zorc, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.AddToHand, Card(Ka, CardLocation.Deck), ruler), ruler, "Missed Ruler");
                    f.Move(ruler, CardLocation.Hand);
                });
                StartWave(f, wave, zorc);
                f.EndChain(resolve: link =>
                {
                    f.Move(zorc, CardLocation.MonsterZone);
                    Require(f.AI.OnSelectYesNo(Desc(Wave, 2)), "Wave declined the optional removal");
                    Is(f.Select(HintMsg.Discard, dog, ka, ruler), ruler, "Wave discarded the saved starter");
                    f.Move(ruler, CardLocation.Grave);
                });
                Require(f.Bot.Hand.Contains(dog) && f.Bot.Hand.Contains(ka) && f.Queued == 0,
                    "The discard sequence lost a starter or retained a selector");
            }
        });
        Run("A searchable Ka makes Octhros live before Zorc's discard", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var zorc = f.Add(Zorc, CardLocation.Hand);
                var shield = f.Add(Shield, CardLocation.Hand);
                var dog = f.Add(Doomdog, CardLocation.Hand);
                var ka = Card(Ka, CardLocation.Deck);
                var ruler = Card(Ruler, CardLocation.Deck);
                Require(f.Activate(zorc, 0), "Zorc declined a live Ka search");
                var offered = reverse ? new[] { shield, dog } : new[] { dog, shield };
                Is(f.Select(HintMsg.Discard, offered), shield, "Spent Octhros before searching Ka");
                f.Move(shield, CardLocation.Grave);
                f.Move(zorc, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.AddToHand, ruler, ka), ka, "Did not search Ka with Octhros retained");
                    f.Move(ka, CardLocation.Hand);
                });
                var main = new MainPhase { CanEndPhase = true };
                main.SummonableCards.Add(dog);
                f.Duel.MainPhase = main;
                Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon,
                    "Did not normal summon the retained Octhros");
                f.Move(dog, CardLocation.MonsterZone);
                Require(f.Activate(ka, 0), "Ka declined to use the summoned Octhros");
                Is(f.Select(HintMsg.Destroy, dog), dog, "Missed Octhros as Ka's target");
                f.Target(dog);
                f.EndChain(resolve: link =>
                {
                    f.Move(dog, CardLocation.Grave);
                    f.Move(ka, CardLocation.MonsterZone);
                });
                f.Announce(dog, 0);
                f.EndChain(resolve: link =>
                    Is(f.Select(HintMsg.AddToHand, Card(Ka, CardLocation.Deck), ruler), ruler,
                        "The Octhros trigger did not preserve the Ruler search"));
            }
        });
        Run("Zorc retains Shield when Ka cannot use the normal Octhros line", () =>
        {
            foreach (string state in new[] { "no Ka", "Called", "Guide", "normal spent", "full", "Macro", "dog spent" })
            foreach (bool reverse in new[] { false, true })
            {
                var f = state == "Called" ? AfterBanish(Called) : new Fixture();
                if (state == "normal spent")
                {
                    var main = new MainPhase { CanEndPhase = true };
                    var rhino = f.Add(Rhino, CardLocation.Hand);
                    main.SummonableCards.Add(rhino);
                    f.Duel.MainPhase = main;
                    Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon, "Normal was not spent");
                    f.Move(rhino, CardLocation.MonsterZone);
                }
                if (state == "full")
                    foreach (int body in new[] { Tour, Rhino, Malice, Ruler, Curse }) f.Add(body, CardLocation.MonsterZone);
                if (state == "Macro") f.Add(30241314, CardLocation.SpellZone, 1);
                if (state == "Guide") f.Add(Tour, CardLocation.Hand);
                if (state == "no Ka")
                {
                    f.Add(Ka, CardLocation.Removed);
                    f.Add(Ka, CardLocation.Removed);
                    Require(!f.Bot.HasInDeck(Ka), "Ka was still searchable");
                }
                else f.Add(Ka, CardLocation.Hand);
                var dog = f.Add(Doomdog, state == "dog spent" ? CardLocation.Grave : CardLocation.Hand);
                if (state == "dog spent")
                {
                    f.Announce(dog, 0);
                    f.EndChain(true);
                    f.Move(dog, CardLocation.Hand);
                }
                var shield = f.Add(Shield, CardLocation.Hand);
                var zorc = f.Add(Zorc, CardLocation.Hand);
                Require(f.Activate(zorc, 0), "Zorc declined a payable search at " + state);
                var offered = f.Bot.Hand.Where(c => c != zorc).ToList();
                if (reverse) offered.Reverse();
                Is(f.Select(HintMsg.Discard, offered.ToArray()), dog, "Lost Shield despite " + state);
            }
        });
        Run("Unrelated discard ties retain the existing offer order", () =>
        {
            foreach (string state in new[] { "no Shield", "no Octhros", "Mastery" })
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var ka = f.Add(Ka, CardLocation.Hand);
                var a = f.Add(state == "no Octhros" ? Shield : Doomdog, CardLocation.Hand);
                var b = f.Add(state == "Mastery" ? Shield : Judgment, CardLocation.Hand);
                var source = state == "Mastery" ? f.Add(Mastery, CardLocation.SpellZone) : f.Add(Zorc, CardLocation.Hand);
                Require(f.Activate(source, 0), "Declined a payable effect without the Shield and Octhros choice");
                var offered = reverse ? new[] { b, a, ka } : new[] { a, b, ka };
                Is(f.Select(HintMsg.Discard, offered), offered[0], "Changed an unrelated tie for " + state);
            }
        });
        Run("A better discard still takes precedence over Shield and Octhros", () =>
        {
            foreach (int id in new[] { Wave, Malice, Rhino })
            {
                var f = new Fixture();
                var dog = f.Add(Doomdog, CardLocation.Hand);
                var shield = f.Add(Shield, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var other = f.Add(id, CardLocation.Hand);
                Require(f.Activate(f.Add(Zorc, CardLocation.Hand), 0), "Zorc declined the live discard");
                Is(f.Select(HintMsg.Discard, dog, shield, ka, other), other, "Overrode a better discard " + id);
            }
        });
    }

    private static MainPhaseAction SetMenu(Fixture f, bool battle, params ClientCard[] cards)
    {
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = battle };
        foreach (var card in cards)
        {
            card.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
            main.SpellSetableCards.Add(card);
        }
        f.Duel.MainPhase = main;
        return f.AI.OnSelectIdleCmd(main);
    }

    private static Fixture WaveSecondMain()
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Duel.Phase = DuelPhase.Main2;
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        return f;
    }

    private static void WaveBesideBoard()
    {
        Run("Board is set first and Wave can clear a public threat before the first letter", () =>
        {
            foreach (bool reversed in new[] { false, true })
            {
                var f = WaveSecondMain();
                f.Add(Goddess, CardLocation.MonsterZone, 0, 5);
                f.Add(Ruler, CardLocation.MonsterZone);
                f.Add(Ka, CardLocation.Grave);
                f.Add(Doomdog, CardLocation.Hand);
                var board = f.Add(Board, CardLocation.Hand);
                var wave = f.Add(Wave, CardLocation.Hand);
                var dragon = f.Add(80870883, CardLocation.MonsterZone, 1); // Red-Eyes Black Fullmetal Dragon
                Set(dragon, "Attack", 3800);
                Set(dragon, "Disabled", 1);
                var regained = f.Add(34090915, CardLocation.SpellZone, 1);
                var equip = f.Add(89812483, CardLocation.SpellZone, 1);
                var menu = reversed ? new[] { wave, board } : new[] { board, wave };
                var first = SetMenu(f, false, menu);
                Require(first.Action == MainPhaseAction.MainAction.SetSpell && menu[first.Index] == board,
                    "Wave displaced the Board set");
                f.Move(board, CardLocation.SpellZone);
                Require(f.CanSet(wave), "Wave missed a live wipe after Board was set");
                f.Move(wave, CardLocation.SpellZone);

                f.Duel.Player = 1;
                f.Duel.Turn++;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.AI.OnSelectChain(new[] { wave, board }, new[] { Desc(Wave, 0), -1 }, new bool[2]) == 1,
                    "Wave displaced Board on the first chain");
                board.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(board, -1);
                Require(f.AI.OnSelectChain(new[] { wave }, new[] { Desc(Wave, 0) }, new bool[1]) == 0,
                    "Field Wave missed its activation above Board");
                wave.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(wave, 0);
                f.EndChain(resolve: link =>
                {
                    if (link != 2) return;
                    foreach (var target in new[] { dragon, regained, equip }) f.Move(target, CardLocation.Grave);
                });
                f.Move(wave, CardLocation.Grave);
                f.Duel.Phase = DuelPhase.End;
                f.AI.OnNewPhase();
                Require(f.AI.OnSelectChain(new[] { board }, new[] { -1 }, new bool[1]) == 0,
                    "Board missed the natural placement after Wave");
                f.Chain(board, -1);
                f.EndChain(resolve: link =>
                {
                    var letter = Card(LetterI, CardLocation.Deck);
                    Is(f.Select(Desc(Board, 1), letter), letter, "Board lost the natural I offer");
                    var placed = f.Add(LetterI, CardLocation.SpellZone);
                    f.AI.OnMove(placed, 0, (int)CardLocation.Deck, 0, (int)CardLocation.SpellZone);
                });
                Require(f.Bot.SpellZone.Take(5).Count(c => c == null) == 3 && f.Queued == 0,
                    "Wave failed to leave room for N, A and L");
            }
        });
        Run("Wave needs a lasting Level 8 and at least two visible cards including a monster", () =>
        {
            foreach (string state in new[] { "pair", "low Fiend", "set Fiend", "temporary", "no enemy", "one monster",
                "one plus set", "two spells", "two monsters" })
            {
                var f = WaveSecondMain();
                f.Add(Board, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                if (state == "temporary")
                {
                    var ruler = f.Add(Ruler, CardLocation.Grave);
                    var borrowed = f.Add(Ka, CardLocation.MonsterZone, 1);
                    f.Chain(ruler, Desc(Ruler, 1));
                    f.EndChain(resolve: link =>
                    {
                        f.Move(ruler, CardLocation.Hand);
                        f.Duel.RemoveCard(CardLocation.MonsterZone, borrowed, 1, borrowed.Sequence);
                        f.Duel.AddCard(CardLocation.MonsterZone, borrowed, 0, 0, borrowed.Position, borrowed.RawId);
                        f.AI.OnMove(borrowed, 1, (int)CardLocation.MonsterZone, 0, (int)CardLocation.MonsterZone);
                    });
                }
                else
                {
                    var body = f.Add(state == "low Fiend" ? Tour : Ka, CardLocation.MonsterZone);
                    if (state == "set Fiend") body.Position = (int)CardPosition.FaceDownDefence;
                }
                if (state != "no enemy")
                {
                    if (state == "two spells") f.Add(Swords, CardLocation.SpellZone, 1);
                    else f.Add(Warwolf, CardLocation.MonsterZone, 1);
                    if (state == "one plus set") UnknownBackrow(f);
                    else if (state == "two monsters") f.Add(Bounder, CardLocation.MonsterZone, 1);
                    else if (state != "one monster") f.Add(34090915, CardLocation.SpellZone, 1);
                }
                bool live = state == "pair" || state == "two monsters";
                Require(f.CanSet(f.Add(Wave, CardLocation.Hand)) == live && f.Queued == 0,
                    "Incorrect opening Wave for " + state);
            }
        });
        Run("Only opening Wave may borrow a reserved slot after combat or under active Swords", () =>
        {
            foreach (string state in new[] { "Main1", "Swords", "disabled Swords", "occupied", "one letter", "last letter",
                "Sanctuary", "Decree", "disabled Decree", "Jinzo", "disabled Jinzo" })
            {
                var f = WaveSecondMain();
                f.Duel.Turn = 4;
                f.Add(Board, CardLocation.SpellZone);
                f.Add(Ka, CardLocation.MonsterZone);
                f.Add(Warwolf, CardLocation.MonsterZone, 1);
                f.Add(Bounder, CardLocation.MonsterZone, 1);
                if (state == "Main1" || state.Contains("Swords"))
                {
                    f.Duel.Phase = DuelPhase.Main1;
                    f.AI.OnNewPhase();
                    if (state.Contains("Swords"))
                        Set(f.Add(Swords, CardLocation.SpellZone, 1), "Disabled", state == "Swords" ? 0 : 1);
                }
                if (state == "occupied") f.Add(Sentence, CardLocation.SpellZone);
                if (state == "one letter") f.Add(LetterI, CardLocation.SpellZone);
                if (state == "last letter")
                    foreach (int id in new[] { LetterI, LetterN, LetterA }) f.Add(id, CardLocation.SpellZone);
                if (state == "Sanctuary") f.Add(Sanctuary, CardLocation.SpellZone);
                if (state.Contains("Decree")) Set(f.Add(51452091, CardLocation.SpellZone, 1), "Disabled", state == "Decree" ? 0 : 1);
                if (state.Contains("Jinzo")) Set(f.Add(77585513, CardLocation.MonsterZone, 1), "Disabled", state == "Jinzo" ? 0 : 1);
                bool live = state == "Swords" || state == "Sanctuary" || state == "disabled Decree" || state == "disabled Jinzo";
                Require(f.CanSet(f.Add(Wave, CardLocation.Hand)) == live, "Wave reservation ignored " + state);
                Require(f.CanSet(f.Add(Camouflage, CardLocation.Hand)) == (state == "Sanctuary") && f.Queued == 0,
                    "Camouflage borrowed a Wave slot or lost ordinary space under " + state);
            }
        });
        Run("Camouflage cannot recycle Wave into the slot reserved for the next Board message", () =>
        {
            var f = WaveSecondMain();
            f.Duel.Turn = 4;
            f.Add(Board, CardLocation.SpellZone);
            f.Add(LetterI, CardLocation.SpellZone);
            f.Add(Ruler, CardLocation.MonsterZone);
            f.Add(Baronne, CardLocation.MonsterZone, 1);
            f.Add(34090915, CardLocation.SpellZone, 1);
            var wave = f.Add(Wave, CardLocation.Removed);
            var camo = f.Add(Camouflage, CardLocation.Grave);
            Require(!f.Activate(camo, 2) && f.Queued == 0, "Camouflage occupied a reserved slot with Board and I");
            f.Add(Sanctuary, CardLocation.SpellZone);
            Require(f.Activate(camo, 2), "Open Sanctuary space did not restore Camouflage");
            Is(f.Select(HintMsg.ToDeck, wave), wave, "Camouflage missed the actual banished Wave");
        });
    }

    private static MainPhaseAction CherubiniMenu(Fixture f, ClientCard ka, ClientCard other = null)
    {
        var main = new MainPhase { CanEndPhase = true };
        foreach (var card in f.Bot.Hand.Where(c => c.Id == Sentence || c.Id == Board || c.Id == Wave || c.Id == Camouflage))
        {
            card.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
            main.SpellSetableCards.Add(card);
        }
        foreach (var card in new[] { ka, other }.Where(c => c != null))
        {
            if (card.Id == Necrofear || card.Location == CardLocation.Extra)
            {
                main.SpecialSummonableCards.Add(card);
                continue;
            }
            main.ActivableCards.Add(card);
            main.ActivableDescs.Add(card.Id == Reborn ? -1 : Desc(card.Id, 0));
            main.ActivableIndexes.Add(main.ActivableIndexes.Count);
        }
        f.Duel.MainPhase = main;
        return f.AI.OnSelectIdleCmd(main);
    }

    private static Fixture CherubiniOpening(bool mill = true, int turn = 1)
    {
        var f = new Fixture();
        f.Duel.Turn = turn;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Add(Sentence, CardLocation.Hand);
        f.Add(Board, CardLocation.Hand);
        var ka = f.Add(Ka, CardLocation.Hand);
        var tour = f.Add(Tour, CardLocation.Hand);
        var main = new MainPhase { CanEndPhase = true };
        main.SummonableCards.Add(tour);
        f.Duel.MainPhase = main;
        Require(f.AI.OnSelectIdleCmd(main).Action == MainPhaseAction.MainAction.Summon, "Missed Tour Guide");
        f.Move(tour, CardLocation.MonsterZone);
        var rhino = Card(Rhino, CardLocation.Deck);
        Require(f.Activate(tour, 0), "Tour Guide declined its effect");
        f.EndChain(resolve: link =>
        {
            Is(f.Select(HintMsg.SpSummon, Card(Tour, CardLocation.Deck), rhino), rhino, "Tour missed Rhino");
            f.Move(rhino, CardLocation.MonsterZone);
            Set(rhino, "Disabled", 1);
        });
        // Present the Extra Deck offer alongside Ka on the live material pair.
        var cherubini = f.Bot.ExtraDeck.First(c => c.Id == Cherubini);
        Require(CherubiniMenu(f, ka, cherubini).Action == MainPhaseAction.MainAction.SpSummon, "Ka consumed the link pair");
        f.Select(HintMsg.LinkMaterial, 2, 2, tour, rhino);
        f.Move(tour, CardLocation.Grave);
        f.Move(rhino, CardLocation.Grave);
        Set(rhino, "Disabled", 0);
        f.Duel.RemoveCard(CardLocation.Extra, cherubini, 0, f.Bot.ExtraDeck.IndexOf(cherubini));
        f.Duel.AddCard(CardLocation.MonsterZone, cherubini, 0, 5, cherubini.Position, cherubini.RawId);
        f.AI.OnMove(cherubini, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        f.AI.OnSpSummoning();
        f.AI.OnSpSummoned();
        Require(f.Activate(rhino, 0), "Material Rhino did not trigger");
        f.EndChain(resolve: link =>
        {
            var malice = Card(Malice, CardLocation.Deck);
            Is(f.Select(HintMsg.ToGrave, Card(Zorc, CardLocation.Deck), malice), malice, "Rhino lost Malice");
            f.Move(malice, CardLocation.Grave);
        });
        if (!mill) return f;
        var choice = CherubiniMenu(f, ka, cherubini);
        Require(choice.Action == MainPhaseAction.MainAction.Activate && choice.Index == 1, "Ka preempted the mill");
        var second = Card(Rhino, CardLocation.Deck);
        Is(f.Select(HintMsg.ToGrave, second, Card(Tour, CardLocation.Deck)), second, "Cherubini lost its cost");
        f.Move(second, CardLocation.Grave);
        Is(f.Select(HintMsg.Faceup, cherubini), cherubini, "Cherubini lost its boost target");
        f.Announce(cherubini, 0);
        f.Target(cherubini);
        f.EndChain();
        return f;
    }

    private static void SpentCherubini()
    {
        Run("After the opening mill Ka converts lone Cherubini and still sets Sentence and Board", () =>
        {
            foreach (bool alreadySet in new[] { false, true })
            {
                var f = CherubiniOpening();
                var ka = f.Bot.Hand.Single(c => c.Id == Ka);
                var board = f.Bot.Hand.Single(c => c.Id == Board);
                var sentence = f.Bot.Hand.Single(c => c.Id == Sentence);
                var cherubini = f.Bot.MonsterZone[5];
                if (alreadySet)
                {
                    f.Move(sentence, CardLocation.SpellZone);
                    f.Move(board, CardLocation.SpellZone);
                }
                var choice = CherubiniMenu(f, ka);
                Require(choice.Action == MainPhaseAction.MainAction.Activate && choice.Index == 0,
                    "Ka stranded a spent Cherubini before setting or ending");
                f.Announce(ka, 0);
                Is(f.Select(HintMsg.Destroy, cherubini), cherubini, "Ka lost the offered spent Link");
                f.Target(cherubini);
                f.EndChain(resolve: link =>
                {
                    f.Move(cherubini, CardLocation.Grave);
                    f.Move(ka, CardLocation.MonsterZone);
                });
                Require(f.AI.OnSelectChain(new[] { ka }, new[] { Desc(Ka, 1) }, new bool[1]) == 0,
                    "Ka missed the summon search");
                f.Announce(ka, 1);
                var wave = Card(Wave, CardLocation.Deck);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.AddToHand, Card(Camouflage, CardLocation.Deck), wave), wave,
                        "Ka missed Wave after the spent Link trade");
                    f.Move(wave, CardLocation.Hand);
                });
                if (!alreadySet)
                {
                    var first = SetMenu(f, false, wave, sentence, board);
                    Require(first.Action == MainPhaseAction.MainAction.SetSpell && first.Index == 1,
                        "Wave displaced Sentence");
                    f.Move(sentence, CardLocation.SpellZone);
                    var next = SetMenu(f, false, wave, board);
                    Require(next.Action == MainPhaseAction.MainAction.SetSpell && next.Index == 1,
                        "Wave displaced Board");
                    f.Move(board, CardLocation.SpellZone);
                }
                Require(!f.CanSet(wave) && f.Bot.SpellZone.Contains(board) && f.Bot.SpellZone.Contains(sentence)
                    && f.Bot.Hand.Contains(wave) && f.Bot.MonsterZone.Contains(ka) && f.Queued == 0,
                    "The opening lost its body, held Wave or Board package");
            }
        });
        Run("Ka preserves an available Ruler, revival spell or independent Special Summon", () =>
        {
            foreach (int id in new[] { Ruler, Reborn, Necrofear })
            {
                var f = CherubiniOpening();
                var ka = f.Bot.Hand.Single(c => c.Id == Ka);
                var other = f.Add(id, CardLocation.Hand);
                var choice = CherubiniMenu(f, ka, other);
                Require(id == Necrofear ? choice.Action == MainPhaseAction.MainAction.SpSummon
                    : choice.Action == MainPhaseAction.MainAction.Activate && choice.Index == 1,
                    "Ka preempted extender " + id);
                Require(f.Bot.MonsterZone[5].Id == Cherubini && f.Queued == 0, "Lost Cherubini prematurely");
            }
        });
        Run("Ka holds Cherubini without a live opening trade or a searchable Trap", () =>
        {
            foreach (string state in new[] { "unused", "later turn", "Droll", "no Traps", "occupied", "full" })
            {
                var f = CherubiniOpening(state != "unused", state == "later turn" ? 3 : 1);
                var ka = f.Bot.Hand.Single(c => c.Id == Ka);
                if (state == "Droll")
                {
                    f.Chain(f.Add(94145021, CardLocation.Grave, 1), Desc(94145021, 0), true);
                    f.EndChain();
                }
                if (state == "no Traps")
                {
                    f.Add(Wave, CardLocation.Hand);
                    f.Add(Camouflage, CardLocation.Hand);
                }
                if (state == "occupied") f.Add(Ruler, CardLocation.MonsterZone);
                if (state == "full")
                    foreach (int id in new[] { Ruler, Necrofear, Curse, Zorc, Ka }) f.Add(id, CardLocation.MonsterZone);
                var choice = CherubiniMenu(f, ka);
                Require(choice.Action == MainPhaseAction.MainAction.SetSpell && f.Queued == 0,
                    "Ka spent the Link with " + state);
            }
        });
    }

    private static Fixture ShieldOpening()
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Duel.Player = 1;
        f.Duel.Phase = DuelPhase.Draw;
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Add(Shield, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        return f;
    }

    private static void EarlyShield()
    {
        const int storm = 14532163, treasures = 69299029;
        Run("Shield goes live before a wipe and pays its actual counter cost without spending Wave", () =>
        {
            var f = ShieldOpening();
            var shield = f.Bot.SpellZone[0];
            var camo = f.Add(Camouflage, CardLocation.SpellZone);
            var wave = f.Add(Wave, CardLocation.SpellZone);
            wave.Position = camo.Position = (int)CardPosition.FaceDownDefence;
            f.Add(Ka, CardLocation.MonsterZone);
            f.Add(27204312, CardLocation.MonsterZone); // Primal Being Token
            var tour = f.Add(Tour, CardLocation.Grave);
            var ruler = f.Add(Ruler, CardLocation.Grave);
            var rhino = f.Add(Rhino, CardLocation.Grave);
            Require(f.AI.OnSelectChain(new[] { shield, camo }, new[] { -1, -1 }, new bool[2]) == 1,
                "Lost the offered Camouflage activation");
            camo.Position = (int)CardPosition.FaceUpAttack;
            f.Chain(camo, -1);
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1]) == -1,
                "Flipped Shield while Camouflage was still resolving");
            f.EndChain();
            Require(f.AI.OnSelectChain(new[] { shield, camo }, new[] { -1, Desc(Camouflage, 0) }, new bool[2]) == 0,
                "Missed the early Shield flip without Board");
            shield.Position = (int)CardPosition.FaceUpAttack;
            f.Chain(shield, -1);
            f.EndChain();
            Require(f.Bot.Graveyard.Contains(tour) && f.Queued == 0, "Opening Shield selected a counter cost");

            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            var spell = f.Add(storm, CardLocation.SpellZone, 1);
            f.Chain(spell, -1);
            Is(TrapResponse(f, wave, camo, shield), shield, "Missed the direct destruction counter");
            Is(f.Select(HintMsg.Remove, ruler, rhino, tour), tour, "Shield paid a live Ruler before Tour");
            f.Move(tour, CardLocation.Removed);
            f.Announce(shield, 1);
            Require(f.AI.OnSelectChain(new[] { wave, camo }, new[] { Desc(Wave, 0), Desc(Camouflage, 0) },
                new bool[2]) == -1 && f.Queued == 0, "Spent another Trap above the Storm counter");
            f.EndChain(resolve: link =>
            {
                if (link == 2) f.Duel.NegatedChainIndexList.Add(1);
            });
            f.Move(spell, CardLocation.Grave);
            f.Add(Warwolf, CardLocation.MonsterZone, 1);
            Is(TrapResponse(f, wave), wave, "Wave was not available against the next visible monster");
        });
        Run("An early Shield flip needs a stable Level 8, payable cost and opposing Draw or Standby", () =>
        {
            foreach (string state in new[] { "Standby", "Zombie", "empty", "wrong fuel", "no body", "low", "set",
                "Main", "our turn", "Necrovalley", "Iron Wall", "Lancea", "Decree", "Jinzo", "disabled Wall" })
            {
                var f = ShieldOpening();
                var shield = f.Bot.SpellZone[0];
                if (state == "Standby") f.Duel.Phase = DuelPhase.Standby;
                if (state == "Main") f.Duel.Phase = DuelPhase.Main1;
                if (state == "our turn")
                {
                    f.Duel.Turn++;
                    f.Duel.Player = 0;
                    f.AI.OnNewTurn();
                }
                f.AI.OnNewPhase();
                if (state != "no body")
                {
                    var body = f.Add(state == "low" ? Tour : Ruler, CardLocation.MonsterZone);
                    if (state == "set") body.Position = (int)CardPosition.FaceDownDefence;
                }
                if (state != "empty") f.Add(state == "Zombie" ? Ash : state == "wrong fuel" ? Cherubini : Doomdog,
                    CardLocation.Grave);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "Iron Wall" || state == "disabled Wall")
                    Set(f.Add(30459350, CardLocation.SpellZone, 1), "Disabled", state == "Iron Wall" ? 0 : 1);
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
                if (state == "Jinzo") f.Add(77585513, CardLocation.MonsterZone, 1);
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                bool live = state == "Standby" || state == "Zombie" || state == "disabled Wall";
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1]) == (live ? 0 : -1)
                    && f.Queued == 0, "Incorrect early Shield activation with " + state);
            }
        });
        Run("Wave checks whether Shield actually counters the only transient threat", () =>
        {
            foreach (string state in new[] { "Storm", "bare", "negated", "Break", "Break and monster", "Phoenix", "Diagram" })
            {
                var f = ShieldOpening();
                f.Duel.Phase = DuelPhase.Main1;
                f.AI.OnNewPhase();
                var shield = f.Bot.SpellZone[0];
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Add(Ka, CardLocation.MonsterZone);
                var wave = f.Add(Wave, CardLocation.SpellZone);
                wave.Position = (int)CardPosition.FaceDownDefence;
                var tour = f.Add(Tour, CardLocation.Grave);
                if (state == "Break and monster") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "Storm") UnknownBackrow(f);
                int id = state.StartsWith("Break") ? 4178474 : state == "Phoenix" ? Phoenix : state == "Diagram" ? 13035077 : storm;
                var threat = f.Add(id, id == Phoenix ? CardLocation.MonsterZone : CardLocation.SpellZone, 1,
                    id == 13035077 ? 5 : -1);
                f.Chain(threat, -1);
                if (id == Phoenix || id == 4178474) f.Target(wave);
                f.AppendChain(shield, state == "bare" ? -1 : Desc(Shield, 1));
                if (state != "bare") f.Move(tour, CardLocation.Removed);
                // Synthetic snapshot verifies the guard for an invalidated response.
                if (state == "negated") f.Duel.NegatedChainIndexList.Add(2);
                bool live = state != "Storm" && state != "Break";
                Require(f.AI.OnSelectChain(new[] { wave }, new[] { Desc(Wave, 0) }, new bool[1]) == (live ? 0 : -1)
                    && f.Queued == 0, "Incorrect Wave response under " + state);
            }
        });
        Run("Opening Shield still flips with Board or an enemy chain when no payment is ready", () =>
        {
            foreach (bool board in new[] { true, false })
            {
                var f = ShieldOpening();
                if (board) f.Add(Board, CardLocation.SpellZone);
                else
                {
                    f.Duel.Phase = DuelPhase.Main1;
                    f.AI.OnNewPhase();
                    f.Chain(f.Add(storm, CardLocation.SpellZone, 1), -1);
                }
                Require(f.AI.OnSelectChain(new[] { f.Bot.SpellZone[0] }, new[] { -1 }, new bool[1]) == 0
                    && f.Queued == 0, "Early Shield conditions displaced the ordinary activation");
            }
        });
        Run("Wave still interrupts Treasures of the Kings on activation", () =>
        {
            var f = ShieldOpening();
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            f.Add(Ka, CardLocation.MonsterZone);
            var wave = f.Add(Wave, CardLocation.SpellZone);
            wave.Position = (int)CardPosition.FaceDownDefence;
            UnknownBackrow(f);
            f.Chain(f.Add(treasures, CardLocation.SpellZone, 1, 5), -1);
            Is(TrapResponse(f, wave), wave, "Wave missed a persistent Field Spell");
        });
    }

    private static Fixture WaveWaiting()
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Duel.Player = 1;
        f.Duel.Phase = DuelPhase.Main1;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Add(Sanctuary, CardLocation.SpellZone);
        f.Add(Ka, CardLocation.MonsterZone, 0, 2);
        f.Add(Doomdog, CardLocation.Grave);
        f.Add(Ruler, CardLocation.Hand);
        f.Add(Wave, CardLocation.SpellZone, 0, 0).Position = (int)CardPosition.FaceDownDefence;
        f.Add(Sentence, CardLocation.SpellZone, 0, 2).Position = (int)CardPosition.FaceDownDefence;
        return f;
    }

    private static void HoldWave()
    {
        const int terraforming = 73628505, wraitsoth = 71832012, birth = 69540484, duster = 18144506;
        Run("Wave waits past a lone search or draw and answers Wraitsoth on the next chain", () =>
        {
            foreach (int id in new[] { terraforming, Pot })
            {
                var f = WaveWaiting();
                var wave = f.Bot.SpellZone[0];
                var menu = new[] { wave, f.Bot.SpellZone[2] };
                var descriptions = new[] { Desc(Wave, 0), 0 };
                var spell = f.Add(id, CardLocation.SpellZone, 1);
                f.Chain(spell, -1);
                Require(f.AI.OnSelectChain(menu, descriptions, new bool[2]) == -1 && f.Queued == 0,
                    "Spent Wave without stopping the search or draw from " + id);
                f.EndChain();
                f.Move(spell, CardLocation.Grave);
                var field = f.Add(wraitsoth, CardLocation.SpellZone, 1, 5);
                f.Chain(field, -1);
                Require(f.AI.OnSelectChain(menu, descriptions, new bool[2]) == 0 && f.Queued == 0,
                    "Missed the later Field Spell after " + id);
                wave.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(wave, 0);
                f.EndChain(resolve: link =>
                {
                    if (link == 2) f.Move(field, CardLocation.Grave);
                });
                f.Move(wave, CardLocation.Grave);
                f.Add(Ruler, CardLocation.Grave);
                Require(!f.Activate(wave, 1) && f.Queued == 0, "The wipe did not spend the shared activation");
                f.Duel.Player = 0;
                f.Duel.Turn++;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.Activate(wave, 1), "The hold leaked into a later turn");
            }
        });
        Run("Wave still answers Birth, Duster and an additional visible card", () =>
        {
            foreach (string state in new[] { "Birth", "Duster", "monster", "active Birth", "unknown only" })
            {
                var f = WaveWaiting();
                if (state == "monster") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "active Birth") f.Add(birth, CardLocation.SpellZone, 1);
                if (state == "unknown only") UnknownBackrow(f);
                int id = state == "Birth" ? birth : state == "Duster" ? duster : state == "monster" ? Pot : terraforming;
                f.Chain(f.Add(id, CardLocation.SpellZone, 1), -1);
                var wave = f.Bot.SpellZone[0];
                Require(f.AI.OnSelectChain(new[] { wave }, new[] { Desc(Wave, 0) }, new bool[1])
                    == (state == "unknown only" ? -1 : 0) && f.Queued == 0, "Incorrect Wave response under " + state);
            }
        });
        Run("Wave can vacate the only reachable fourth message slot even above Terraforming", () =>
        {
            foreach (string state in new[] { "full", "free monster", "missing L", "early A" })
            {
                var f = CrowdedBoard(state == "early A" ? LetterA : 0);
                f.EndChain();
                f.Duel.Phase = DuelPhase.Main1;
                f.AI.OnNewPhase();
                f.Move(f.Bot.SpellZone[2], CardLocation.Grave);
                var wave = f.Add(Wave, CardLocation.SpellZone);
                wave.Position = (int)CardPosition.FaceDownDefence;
                if (state == "free monster") f.Move(f.Bot.MonsterZone[1], CardLocation.Grave);
                if (state == "missing L") f.Add(LetterL, CardLocation.Grave);
                f.Chain(f.Add(terraforming, CardLocation.SpellZone, 1), -1);
                Require(f.Activate(wave, 0) == (state == "full") && f.Queued == 0,
                    "Misread the remaining natural letter slot with " + state);
            }
        });
    }

    private static void ResolveSanctuary(Fixture f, ClientCard sanctuary)
    {
        f.Duel.RemoveCard(CardLocation.Hand, sanctuary, 0, sanctuary.Sequence);
        f.Duel.AddCard(CardLocation.SpellZone, sanctuary, 0, 5, (int)CardPosition.FaceUpAttack, sanctuary.RawId);
        f.AI.OnMove(sanctuary, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        f.Chain(sanctuary, -1);
        f.EndChain();
    }

    private static void CharityAccess()
    {
        Run("Charity keeps the only Mastery on the second draw without changing the cheaper first pair", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var first = f.Add(Charity, CardLocation.SpellZone);
                var zorc = f.Add(Zorc, CardLocation.Hand);
                var second = f.Add(Charity, CardLocation.Hand);
                var letter = f.Add(LetterA, CardLocation.Hand);
                var sanctuary = f.Add(Sanctuary, CardLocation.Hand);
                var ruler = f.Add(Ruler, CardLocation.Hand);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var offered = new[] { zorc, second, letter, sanctuary, ruler, mastery, ka };
                if (reverse) Array.Reverse(offered);
                f.Chain(first, -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Contains(zorc) && chosen.Contains(ruler), "Displaced the cheaper Zorc and Ruler pair");
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(first, CardLocation.Grave);

                Is(ChooseActivation(f, mastery, second), second, "Skipped the second draw");
                f.Move(second, CardLocation.SpellZone);
                second.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(second, -1, true);
                var pot = f.Add(Pot, CardLocation.Hand);
                var third = f.Add(Charity, CardLocation.Hand);
                var otherPot = f.Add(Pot, CardLocation.Hand);
                offered = new[] { sanctuary, pot, third, mastery, letter, ka, otherPot };
                if (reverse) Array.Reverse(offered);
                chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Contains(letter) && chosen.Contains(ka), "Lost the only Board search or a draw Spell");
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(second, CardLocation.Grave);
                Require(f.Bot.Hand.Contains(mastery) && f.Bot.Hand.Contains(sanctuary) && f.Queued == 0,
                    "Mastery lost its payment or inherited a stale selector");
            }
        });
        Run("With two late letters Charity spends L and Mastery can recover it on a later turn", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var charity = f.Add(Charity, CardLocation.SpellZone);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var a = f.Add(LetterA, CardLocation.Hand);
                var last = f.Add(LetterL, CardLocation.Hand);
                var payment = f.Add(Tour, CardLocation.Hand);
                var offered = new[] { mastery, a, ka, last, payment };
                if (reverse) Array.Reverse(offered);
                f.Chain(charity, -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Contains(last) && chosen.Contains(ka), "Did not save the earlier A");
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(charity, CardLocation.Grave);
                var board = Card(Board, CardLocation.Deck);
                Is(ChooseActivation(f, mastery), mastery, "Retained Mastery had no usable search");
                f.Move(mastery, CardLocation.SpellZone);
                mastery.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(mastery, 0);
                Is(f.Select(HintMsg.Discard, a, payment), payment, "Mastery spent the other letter");
                f.Move(payment, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.AddToHand, ka, board), board, "Retained Mastery missed Board");
                    f.Move(board, CardLocation.Hand);
                });
                f.Move(mastery, CardLocation.Grave);
                Require(f.CanSet(board), "Board could not be set after the search");
                f.Move(board, CardLocation.SpellZone);
                f.Duel.Turn = 3;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.Activate(mastery, 1), "Mastery failed to recycle on a later turn");
                f.Move(mastery, CardLocation.Removed);
                f.EndChain(resolve: link =>
                {
                    var recycled = f.Select(HintMsg.ToDeck, 1, 2, a, last);
                    Require(recycled.Contains(last) && f.Queued == 0, "Mastery did not return the discarded L");
                });
            }
        });
        Run("Charity keeps I and N and requires a remaining payment and an accessible Board", () =>
        {
            foreach (string state in new[] { "I", "N", "no payment", "letters only", "no Board", "Board in hand",
                "Board set", "Mastery set", "no Mastery", "Mistake", "GY Board", "ordinary" })
            {
                var f = new Fixture();
                var charity = f.Add(Charity, CardLocation.SpellZone);
                var letter = f.Add(state == "I" ? LetterI : state == "N" ? LetterN : LetterL, CardLocation.Hand);
                var other = f.Add(state == "no Mastery" ? Tour : Mastery, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                if (state != "no payment") f.Add(state == "letters only" ? LetterI : Pot, CardLocation.Hand);
                if (state == "Board in hand") f.Add(Board, CardLocation.Hand);
                if (state == "Board set" || state == "Mastery set")
                    f.Add(state == "Board set" ? Board : Mastery, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                if (state == "no Board")
                    foreach (int id in MainDeck.Where(code => code == Board)) f.Add(id, CardLocation.Removed);
                if (state == "Mistake" || state == "GY Board") f.Add(59305593, CardLocation.SpellZone, 1);
                if (state == "GY Board") f.Add(Board, CardLocation.Grave);
                f.Chain(charity, -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, f.Bot.Hand.ToArray());
                bool live = state == "ordinary" || state == "GY Board";
                Require(chosen.Contains(ka) && chosen.Contains(live ? letter : other) && f.Queued == 0,
                    "Incorrect Mastery or late-letter decision with " + state);
            }
        });
        Run("Charity cannot rely on locked or spent Mastery to retrieve the late letter", () =>
        {
            foreach (string state in new[] { "Necrovalley", "Macro", "Iron Wall", "Lancea", "set first", "Droll",
                "spent search", "spent draw" })
            {
                var f = new Fixture();
                f.Duel.Turn = 3;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var letter = f.Add(LetterA, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var pot = f.Add(Pot, CardLocation.Hand);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "Macro") f.Add(30241314, CardLocation.SpellZone, 1);
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
                if (state == "set first") f.Add(58921041, CardLocation.SpellZone, 1);
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                if (state == "Droll")
                {
                    // Defensive callback only. A resolved draw lock normally prevents a new Charity.
                    f.Chain(f.Add(94145021, CardLocation.Grave, 1), Desc(94145021, 0), true);
                    f.EndChain();
                }
                if (state == "spent search")
                {
                    var prior = f.Add(Mastery, CardLocation.SpellZone);
                    var cost = f.Add(Zorc, CardLocation.Hand);
                    Require(f.Activate(prior, 0), "Could not spend the previous Mastery");
                    f.Move(cost, CardLocation.Grave);
                    f.EndChain(true);
                    f.Move(prior, CardLocation.Grave);
                }
                if (state == "spent draw")
                {
                    var prior = f.Add(Mastery, CardLocation.Grave);
                    Require(f.Activate(prior, 1), "Could not spend the previous recycle");
                    f.Move(prior, CardLocation.Removed);
                    f.EndChain(true);
                }
                var mastery = f.Add(Mastery, CardLocation.Hand);
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, letter, pot, mastery, ka);
                Require(chosen.Contains(mastery) && chosen.Contains(ka) && f.Queued == 0,
                    "Charity stranded A with " + state);
            }
        });
        Run("Sanctuary activates before Mastery and cannot be its only remaining payment", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (bool spare in new[] { false, true })
            {
                var f = new Fixture();
                var charity = f.Add(Charity, CardLocation.SpellZone);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var letter = f.Add(LetterA, CardLocation.Hand);
                var sanctuary = f.Add(Sanctuary, CardLocation.Hand);
                var guide = spare ? f.Add(Tour, CardLocation.Hand) : null;
                var offered = f.Bot.Hand.ToArray();
                if (reverse) Array.Reverse(offered);
                f.Chain(charity, -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Contains(ka) && chosen.Contains(spare ? letter : mastery),
                    "Miscounted payment after the field activation with spare=" + spare);
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(charity, CardLocation.Grave);
                if (!spare)
                {
                    Require(f.Bot.Hand.Contains(letter) && f.Bot.Hand.Contains(sanctuary) && f.Queued == 0,
                        "Stranded A with no other payment");
                    continue;
                }
                Is(ChooseActivation(f, mastery, sanctuary), sanctuary, "Sanctuary did not take priority");
                ResolveSanctuary(f, sanctuary);
                Is(ChooseActivation(f, mastery), mastery, "Could not activate after the field Spell");
                f.Move(mastery, CardLocation.SpellZone);
                mastery.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(mastery, 0);
                Is(f.Select(HintMsg.Discard, guide), guide, "The remaining payment disappeared");
            }
        });
        Run("An otherwise unusable sole payment cannot strand a late letter", () =>
        {
            foreach (string state in new[] { "Charity", "unoffered", "active Sanctuary" })
            {
                var f = new Fixture();
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var letter = f.Add(LetterL, CardLocation.Hand);
                var other = f.Add(state == "Charity" ? Charity : state == "unoffered" ? Tour : Sanctuary, CardLocation.Hand);
                if (state == "active Sanctuary") f.Add(Sanctuary, CardLocation.SpellZone);
                var offered = state == "unoffered" ? new[] { mastery, ka, letter } : f.Bot.Hand.ToArray();
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                if (state == "active Sanctuary")
                    Require(chosen.Contains(other) && chosen.Contains(letter),
                        "Missed the expendable field copy while Ka remains available as payment");
                else Require(chosen.Contains(mastery) && chosen.Contains(ka), "Assumed a payment from " + state);
            }
        });
        Run("When both Masteries would leave, Charity can retain exactly one live search", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var offered = new[] { Mastery, Mastery, LetterA, Ka, Tour }.Select(id => f.Add(id, CardLocation.Hand)).ToArray();
                if (reverse) Array.Reverse(offered);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Count(c => c.Id == Mastery) == 1 && chosen.Any(c => c.Id == LetterA),
                    "Both copies were discarded even though a payment remained");
            }
        });
        Run("Duplicate Mastery keeps Board and one Tour Guide for the Ruler line", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var first = f.Add(Charity, CardLocation.SpellZone);
                var offered = new[] { Ruler, Tour, Mastery, Necrofear, Charity, Tour, Sanctuary }
                    .Select(id => f.Add(id, CardLocation.Hand)).ToArray();
                var ruler = offered[0];
                var guide = offered[1];
                var mastery = offered[2];
                var original = offered[3];
                var second = offered[4];
                var otherGuide = offered[5];
                var sanctuary = offered[6];
                if (reverse) Array.Reverse(offered);
                f.Chain(first, -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Contains(ruler) && chosen.Contains(original), "Lost the two Fiends on the first Charity");
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(first, CardLocation.Grave);

                Is(ChooseActivation(f, mastery, sanctuary, second), second, "Skipped the second Charity");
                f.Move(second, CardLocation.SpellZone);
                second.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(second, -1, true);
                var board = f.Add(Board, CardLocation.Hand);
                var malice = f.Add(Malice, CardLocation.Hand);
                var duplicate = f.Add(Mastery, CardLocation.Hand);
                offered = new[] { sanctuary, board, guide, mastery, malice, duplicate, otherGuide };
                if (reverse) Array.Reverse(offered);
                chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Count(c => c.Id == Mastery) == 1 && chosen.Contains(malice),
                    "Charity changed the spare Mastery and Malice pair");
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(second, CardLocation.Grave);

                var retained = f.Bot.Hand.Single(c => c.Id == Mastery);
                Is(ChooseActivation(f, retained, sanctuary), sanctuary, "Skipped Sanctuary before Mastery");
                ResolveSanctuary(f, sanctuary);
                Is(ChooseActivation(f, retained), retained, "Lost the retained Mastery");
                f.Move(retained, CardLocation.SpellZone);
                retained.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(retained, 0);
                var payment = f.Select(HintMsg.Discard, board, guide, otherGuide);
                Require(payment.Id == Tour, "Spent Board instead of a duplicate Tour Guide");
                f.Move(payment, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    var found = f.Select(HintMsg.AddToHand, Card(Board, CardLocation.Deck), Card(Ka, CardLocation.Deck),
                        ruler, Card(Zorc, CardLocation.Deck), original, Card(Ruler, CardLocation.Deck));
                    Require(found.Id == Ruler, "Mastery missed Ruler with three available Fiends");
                    f.Move(found, CardLocation.Hand);
                });
                f.Move(retained, CardLocation.Grave);
                Require(f.Bot.Hand.Contains(board) && f.Bot.Hand.Count(c => c.Id == Tour) == 1 && f.Queued == 0,
                    "Mastery lost Board or the remaining normal summon");
            }
        });
        Run("Drawing a second Mastery keeps a spare copy expendable even without Board", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var offered = new[] { Mastery, Mastery, LetterA, Malice, Pot }
                    .Select(id => f.Add(id, CardLocation.Hand)).ToArray();
                if (reverse) Array.Reverse(offered);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Count(c => c.Id == Mastery) == 1 && chosen.Any(c => c.Id == Malice),
                    "Sacrificed a late letter despite an extra Mastery");
            }
        });
        Run("Keeping Mastery for Board does not change Zorc's single discard", () =>
        {
            var f = new Fixture();
            var zorc = f.Add(Zorc, CardLocation.Hand);
            var mastery = f.Add(Mastery, CardLocation.Hand);
            var letter = f.Add(LetterL, CardLocation.Hand);
            var guide = f.Add(Tour, CardLocation.Hand);
            Require(f.Activate(zorc, 0), "Zorc declined a payable search");
            Is(f.Select(HintMsg.Discard, letter, guide, mastery), mastery, "Charity logic leaked into Zorc");
        });
        Run("A live Ka and Wave pair still takes priority over Mastery", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var offered = new[] { Mastery, Ka, LetterL, Wave, Pot }.Select(id => f.Add(id, CardLocation.Hand)).ToArray();
                if (reverse) Array.Reverse(offered);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Any(c => c.Id == Ka) && chosen.Any(c => c.Id == Wave), "Split the live revival pair");
            }
        });
    }

    private static void StartMuckrakerRevival(Fixture f, ClientCard target)
    {
        var muck = f.Bot.MonsterZone[5] ?? f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
        Is(ChooseActivation(f, muck), muck, "Muckraker missed a live target");
        f.Announce(muck, 0);
        var offered = f.Bot.Graveyard.Where(c => c == target || c.Id == Tour || c.Id == Rhino || c.Id == Doomdog || c.Id == Zorc).ToArray();
        Is(f.Select(HintMsg.SpSummon, offered), target, "Wrong Muckraker revival target");
        f.Target(target);
    }

    private static void MuckrakerPayment()
    {
        Run("Muckraker gives the recovered Malice a live Curse after Ruler leaves the graveyard", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                var curse = f.Add(Curse, CardLocation.Hand);
                var letter = f.Add(LetterN, CardLocation.Hand);
                var board = f.Add(Board, CardLocation.Hand);
                foreach (int id in new[] { Doomdog, Tour, Rhino }) f.Add(id, CardLocation.Grave);
                var malice = f.Add(Malice, CardLocation.Grave);
                var ruler = f.Add(Ruler, CardLocation.MonsterZone);
                f.Move(ruler, CardLocation.Grave);
                f.Add(Cherubini, CardLocation.Grave);
                f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
                Require(f.Activate(malice, 1), "Malice missed its recovery after Ruler was linked");
                f.EndChain(resolve: link => f.Move(malice, CardLocation.Hand));

                StartMuckrakerRevival(f, ruler);
                var offered = new[] { curse, letter, board, malice };
                if (reverse) Array.Reverse(offered);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.Discard, offered), curse, "Lost Malice while reviving its only target");
                    f.Move(curse, CardLocation.Grave);
                    f.Move(ruler, CardLocation.MonsterZone);
                });
                Require(f.CanSet(board), "Board was not set after Muckraker");
                f.Move(board, CardLocation.SpellZone);
                f.Duel.Turn++;
                f.Duel.Player = 1;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.AI.OnSelectChain(new[] { board }, new[] { -1 }, new bool[1]) == 0,
                    "Missed the next Board activation");
                board.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(board, -1);
                f.EndChain();
                f.Duel.Phase = DuelPhase.Main1;
                f.AI.OnNewPhase();
                f.Chain(f.Add(Pot, CardLocation.SpellZone, 1), -1);
                Require(f.AI.OnSelectChain(new[] { malice }, new[] { Desc(Malice, 0) }, new bool[1]) == 0,
                    "Recovered Malice missed the opponent's activation");
                f.Announce(malice, 0);
                f.Move(malice, CardLocation.Grave);
                Is(f.Select(HintMsg.SpSummon, curse), curse, "Malice lost the discarded Curse");
                f.Target(curse);
                f.EndChain(resolve: link =>
                {
                    if (link != 2) return;
                    f.Move(curse, CardLocation.MonsterZone);
                    Set(curse, "Disabled", 1);
                });
                Require(f.Bot.MonsterZone.Contains(ruler) && f.Bot.MonsterZone.Contains(curse)
                    && f.Bot.Hand.Contains(letter) && f.Bot.SpellZone.Contains(board) && f.Queued == 0,
                    "Lost a revived body or a Board piece");
            }
        });
        Run("An available Curse summon, another revival target or a cheaper payment changes the discard", () =>
        {
            foreach (string state in new[] { "Ka", "two banished", "three banished", "one hidden", "Necrofear in hand",
                "unrevivable Necrofear", "another target", "Rhino", "Banishment" })
            {
                var f = new Fixture();
                var target = f.Add(state == "Ka" ? Ka : Ruler, CardLocation.Grave);
                var curse = f.Add(Curse, CardLocation.Hand);
                var malice = f.Add(Malice, CardLocation.Hand);
                f.Add(Board, CardLocation.Hand);
                f.Add(LetterN, CardLocation.Hand);
                if (state == "two banished" || state == "three banished" || state == "one hidden")
                {
                    f.Add(Tour, CardLocation.Removed);
                    f.Add(Doomdog, CardLocation.Removed);
                    if (state != "two banished")
                    {
                        var third = f.Add(Rhino, CardLocation.Removed);
                        if (state == "one hidden") third.Position = (int)CardPosition.FaceDownDefence;
                    }
                }
                if (state == "Necrofear in hand")
                {
                    f.Add(Necrofear, CardLocation.Hand);
                    foreach (int id in new[] { Tour, Rhino, Doomdog }) f.Add(id, CardLocation.Grave);
                }
                if (state == "unrevivable Necrofear") f.Add(Necrofear, CardLocation.Grave);
                if (state == "another target") f.Add(Zorc, CardLocation.Grave);
                var expected = state == "Ka" || state == "two banished" || state == "one hidden"
                    || state == "unrevivable Necrofear" ? curse : malice;
                if (state == "Rhino") expected = f.Add(Rhino, CardLocation.Hand);
                if (state == "Banishment") f.Add(Banishment, CardLocation.Hand); // Malice is the earlier equal-cost offer.
                StartMuckrakerRevival(f, target);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), expected, "Incorrect payment with " + state);
                });
                Require(f.Queued == 0, "Left a discard selector with " + state);
            }
        });
        Run("Muckraker checks the resolving target, graveyard redirects and the remaining zone", () =>
        {
            foreach (string state in new[] { "Crow", "Shifter", "Necrovalley", "Skill Drain", "one slot", "two slots", "final letter" })
            {
                var f = new Fixture();
                if (state == "one slot" || state == "two slots")
                    foreach (int id in new[] { Tour, Rhino, Doomdog, Ka }.Take(state == "one slot" ? 4 : 3))
                        f.Add(id, CardLocation.MonsterZone);
                if (state == "final letter")
                {
                    f.Add(Sanctuary, CardLocation.SpellZone);
                    f.Add(Board, CardLocation.SpellZone);
                    foreach (int id in new[] { Judgment, Shield, Sentence, Camouflage })
                        f.Add(id, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                    foreach (int id in new[] { LetterI, LetterN, LetterA })
                        MessageMonster(f.Add(id, CardLocation.MonsterZone));
                }
                var ruler = f.Add(Ruler, CardLocation.Grave);
                var malice = f.Add(Malice, CardLocation.Hand);
                var curse = f.Add(Curse, CardLocation.Hand);
                StartMuckrakerRevival(f, ruler);
                if (state == "Crow") BanishThreat(f, Crow, ruler);
                if (state == "Shifter")
                {
                    var shifter = f.Add(91800273, CardLocation.Hand, 1);
                    f.Announce(shifter, 0);
                    f.Move(shifter, CardLocation.Grave);
                }
                // Defensive callback snapshots for suppression during resolution.
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "Skill Drain") f.Add(82732705, CardLocation.SpellZone, 1);
                f.EndChain(resolve: link =>
                {
                    if (link == 2 && state == "Crow") f.Move(ruler, CardLocation.Removed);
                    if (link != 1) return;
                    Is(f.Select(HintMsg.Discard, malice, curse), state == "two slots" ? curse : malice,
                        "Incorrect conditional discard with " + state);
                });
            }
        });
        Run("A recovered but already used Malice does not change the payment", () =>
        {
            var f = new Fixture();
            var ruler = f.Add(Ruler, CardLocation.Grave);
            var cherubini = f.Add(Cherubini, CardLocation.MonsterZone, 0, 5);
            var malice = f.Add(Malice, CardLocation.Hand);
            var curse = f.Add(Curse, CardLocation.Hand);
            var veiler = f.Add(97268402, CardLocation.Hand, 1);
            f.Announce(veiler, 0);
            f.Move(veiler, CardLocation.Grave);
            f.Target(cherubini);
            Require(f.Activate(malice, 0), "Malice missed an earlier response");
            f.Move(malice, CardLocation.Grave);
            Is(f.Select(HintMsg.SpSummon, ruler), ruler, "Malice missed Ruler");
            f.Target(ruler);
            f.EndChain(resolve: link =>
            {
                if (link != 2) return;
                f.Move(ruler, CardLocation.MonsterZone);
                Set(ruler, "Disabled", 1);
            });
            f.Move(cherubini, CardLocation.Grave);
            f.Move(ruler, CardLocation.Grave);
            Set(ruler, "Disabled", 0);
            f.Add(Muckraker, CardLocation.MonsterZone, 0, 5);
            Require(f.Activate(malice, 1), "Malice could not recover after spending its first effect");
            f.EndChain(resolve: link => f.Move(malice, CardLocation.Hand));
            StartMuckrakerRevival(f, ruler);
            f.EndChain(resolve: link =>
                Is(f.Select(HintMsg.Discard, curse, malice), malice, "Projected a second hand activation"));
        });
        Run("Mastery keeps its ordinary payment over Curse", () =>
        {
            var f = new Fixture();
            var mastery = f.Add(Mastery, CardLocation.Hand);
            var malice = f.Add(Malice, CardLocation.Hand);
            var curse = f.Add(Curse, CardLocation.Hand);
            f.Add(Ruler, CardLocation.Grave);
            Require(f.Activate(mastery, 0), "Mastery activation declined");
            Is(f.Select(HintMsg.Discard, curse, malice), malice, "Muckraker preference leaked into Mastery");
        });
    }

    private static Fixture UnicornOpening(bool secondMain = false)
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        if (secondMain) f.Duel.Phase = DuelPhase.Main2;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        UnknownBackrow(f);
        return f;
    }

    private static void UnicornPayment()
    {
        Run("Unicorn preserves the opening Sentence through both discard orders and the next L placement", () =>
        {
            foreach (string order in new[] { "Sentence first", "Judgment first", "Mastery first", "Spirit chain" })
            {
                var f = UnicornOpening();
                var board = f.Add(Board, CardLocation.Hand);
                var sentence = f.Add(Sentence, CardLocation.Hand);
                var judgment = f.Add(Judgment, CardLocation.Hand);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var offered = new[] { board, sentence, judgment, mastery };
                if (order == "Judgment first") offered = new[] { board, judgment, sentence, mastery };
                if (order == "Mastery first") Array.Reverse(offered);
                var previous = f.Add(Mastery, CardLocation.SpellZone);
                var original = f.Add(Necrofear, CardLocation.Hand);
                Require(f.Activate(previous, 0), "Earlier Mastery activation declined");
                Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), original, "Earlier Mastery spent a trap");
                f.Move(original, CardLocation.Grave);
                f.EndChain();
                f.Move(previous, CardLocation.Grave);
                var unicorn = f.Add(Unicorn, CardLocation.MonsterZone, 0, 5);
                bool spirits = order == "Spirit chain";
                if (spirits)
                {
                    // Both recoveries resolve after the Unicorn cost.
                    f.Add(Ruler, CardLocation.Grave);
                    f.Announce(f.Add(Banishment, CardLocation.Grave), 1);
                    f.Announce(f.Add(Malice, CardLocation.Grave), 1);
                }
                Require(f.Activate(unicorn, 0), "Unicorn declined a set opposing target");
                var cost = f.Select(HintMsg.Discard, offered);
                Is(cost, order == "Mastery first" ? mastery : judgment, "Unicorn payment with " + order);
                f.Move(cost, CardLocation.Grave);
                var target = f.Duel.Fields[1].SpellZone[0];
                Is(f.Select(HintMsg.ToDeck, unicorn, target), target, "The cost displaced Unicorn's target");
                f.Target(target);
                f.EndChain(resolve: link =>
                {
                    if (!spirits || link == 3) f.Duel.Fields[1].SpellZone[0] = null;
                    else f.Move(f.Bot.Graveyard.Single(c => c.Id == (link == 2 ? Malice : Banishment)), CardLocation.Hand);
                });
                Require(f.CanSet(board), "Unicorn payment prevented setting Board");
                f.Move(board, CardLocation.SpellZone);
                Require(f.CanSet(sentence), "The preserved Sentence could not be set");
                f.Move(sentence, CardLocation.SpellZone);
                f.Duel.Player = 1;
                f.Duel.Turn = 3;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                foreach (var trap in new[] { board, sentence })
                {
                    Require(f.AI.OnSelectChain(new[] { trap }, new[] { -1 }, new bool[1]) == 0,
                        "Missed the opening trap activation for " + trap.Id);
                    trap.Position = (int)CardPosition.FaceUpAttack;
                    f.Chain(trap, -1);
                    f.EndChain();
                }
                Require(f.Activate(sentence, 1), "Sentence declined an accessible late letter");
                f.Move(sentence, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    var last = Card(LetterL, CardLocation.Deck);
                    Is(f.Select(HintMsg.ToField, Card(LetterI, CardLocation.Deck), Card(LetterN, CardLocation.Deck),
                        Card(LetterA, CardLocation.Deck), last), last, "The retained Sentence missed L");
                    var placed = f.Add(LetterL, CardLocation.SpellZone);
                    f.AI.OnMove(placed, 0, (int)CardLocation.Deck, 0, (int)CardLocation.SpellZone);
                });
                Require(f.Bot.HasInDeck(LetterI) && f.Queued == 0, "Sentence displaced the natural I or leaked selectors");
            }
        });
        Run("Unicorn respects available Judgment space, existing protection and cheaper payments", () =>
        {
            foreach (string state in new[] { "Sanctuary", "held Sanctuary", "no Board", "active Board", "second Sentence",
                "set Sentence", "no late letter", "Decree", "Jinzo", "Macro", "Rhino", "Phoenix" })
            {
                var f = UnicornOpening();
                if (state == "active Board") f.Add(Board, CardLocation.SpellZone);
                else if (state != "no Board") f.Add(Board, CardLocation.Hand);
                var sentence = f.Add(Sentence, CardLocation.Hand);
                var judgment = f.Add(Judgment, CardLocation.Hand);
                f.Add(Mastery, CardLocation.Hand);
                if (state == "Sanctuary") f.Add(Sanctuary, CardLocation.SpellZone);
                if (state == "held Sanctuary") f.Add(Sanctuary, CardLocation.Hand);
                if (state == "second Sentence") f.Add(Sentence, CardLocation.Hand);
                if (state == "set Sentence") f.Add(Sentence, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                if (state == "no late letter")
                {
                    f.Add(LetterL, CardLocation.Removed);
                    f.Add(LetterA, CardLocation.Removed);
                }
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
                if (state == "Jinzo") f.Add(77585513, CardLocation.MonsterZone, 1);
                if (state == "Macro") f.Add(30241314, CardLocation.SpellZone, 1);
                var expected = state == "Rhino" ? f.Add(Rhino, CardLocation.Hand) : sentence;
                var link = f.Add(state == "Phoenix" ? Phoenix : Unicorn, CardLocation.MonsterZone, 0, 5);
                Require(f.Activate(link, 0), "No removal activation with " + state);
                Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), expected, "Altered the cost with " + state);
                if (state == "Sanctuary")
                {
                    f.Move(sentence, CardLocation.Grave);
                    f.EndChain();
                    Require(f.CanSet(judgment), "Sanctuary left the retained Judgment unusable");
                }
            }
        });
        Run("Unicorn checks the remaining slots for a held or set Board and counts a graveyard L", () =>
        {
            foreach (bool set in new[] { false, true })
            foreach (string state in new[] { "room", "tight", "Necrovalley" })
            {
                var f = UnicornOpening(true);
                var board = f.Add(Board, set ? CardLocation.SpellZone : CardLocation.Hand);
                if (set) board.Position = (int)CardPosition.FaceDownDefence;
                var sentence = f.Add(Sentence, CardLocation.Hand);
                var judgment = f.Add(Judgment, CardLocation.Hand);
                f.Add(LetterL, CardLocation.Grave);
                f.Add(LetterA, CardLocation.Removed);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                foreach (int id in state == "tight" ? new[] { Shield, Mastery, Reborn } : new[] { Shield, Mastery })
                    f.Add(id, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                Require(f.Activate(f.Add(Unicorn, CardLocation.MonsterZone, 0, 5), 0), "Unicorn declined in Main 2");
                Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), state == "room" ? judgment : sentence,
                    "Unicorn misread set Board=" + set + " and " + state);
            }
        });
    }

    private static Fixture LostBoard(int remainingMasteries = 0)
    {
        var f = new Fixture();
        f.Duel.Turn = 3;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        int copies = MainDeck.Count(id => id == Mastery) - remainingMasteries;
        for (int i = 0; i < copies; i++) f.Add(Mastery, CardLocation.Grave);
        f.Add(Board, CardLocation.Grave);
        return f;
    }

    private static MainPhaseAction MasteryMenu(Fixture f, params ClientCard[] cards)
    {
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = f.Duel.Phase == DuelPhase.Main1 };
        foreach (var card in cards)
        {
            main.ActivableCards.Add(card);
            main.ActivableDescs.Add(Desc(Mastery, card.Location == CardLocation.Grave ? 1 : 0));
            main.ActivableIndexes.Add(main.ActivableIndexes.Count);
        }
        foreach (var card in f.Bot.Hand.Where(c => c.Id == Tour))
        {
            main.SummonableCards.Add(card);
        }
        f.Duel.MainPhase = main;
        return f.AI.OnSelectIdleCmd(main);
    }

    private static void StrandedBoard()
    {
        Run("Mastery keeps the live Board search then recycles before the lone Guide if the search fails", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = LostBoard(1);
                f.Duel.Turn = 4;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var old = f.Bot.Graveyard.First(c => c.Id == Mastery);
                var board = f.Bot.Graveyard.Single(c => c.Id == Board);
                var judgment = f.Add(Judgment, CardLocation.Hand);
                var held = f.Add(Mastery, CardLocation.Hand);
                var guide = f.Add(Tour, CardLocation.Hand);
                var offers = reverse ? new[] { old, held } : new[] { held, old };
                var first = MasteryMenu(f, offers);
                Require(first.Action == MainPhaseAction.MainAction.Activate && offers[first.Index] == held,
                    "Recycled before the available Board search");
                f.Move(held, CardLocation.SpellZone);
                held.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(held, 0);
                Is(f.Select(HintMsg.Discard, judgment, guide), judgment, "Mastery discarded Guide");
                f.Move(judgment, CardLocation.Grave);
                f.EndChain(true);
                f.Move(held, CardLocation.Grave);
                // Only the older copy is offered after the search.
                var next = MasteryMenu(f, old);
                Require(next.Action == MainPhaseAction.MainAction.Activate && next.Index == 0,
                    "Summoned Guide before recycling the stranded Board");
                f.Announce(old, 1);
                f.Move(old, CardLocation.Removed);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.ToDeck, board), board, "Mastery missed the only graveyard Board");
                    f.Move(board, CardLocation.Deck);
                });
                Require(f.Bot.Banished.Contains(old) && f.Bot.Graveyard.Contains(held) && f.Bot.Hand.Contains(guide)
                    && !f.Bot.Graveyard.Contains(board) && f.Queued == 0, "Incorrect payment, Board or retained Guide");
            }
        });
        Run("Two graveyard Masteries permit a draw before Guide only if no third search remains", () =>
        {
            var f = LostBoard(MainDeck.Count(id => id == Mastery) - 2);
            f.Add(Sanctuary, CardLocation.Grave);
            bool standard = MainDeck.Contains(Foolish);
            if (!standard) f.Add(Ka, CardLocation.Hand);
            f.Add(Ruler, CardLocation.Hand);
            f.Add(Tour, CardLocation.Hand);
            var offers = f.Bot.Graveyard.Where(c => c.Id == Mastery).ToArray();
            var action = MasteryMenu(f, offers);
            Require(action.Action == (standard ? MainPhaseAction.MainAction.Summon : MainPhaseAction.MainAction.Activate)
                && f.Queued == 0, "Miscalculated the number of remaining searches");
            if (standard) return;
            var source = offers[action.Index];
            f.Announce(source, 1);
            f.Move(source, CardLocation.Removed);
            f.EndChain(true);
            Require(!f.Activate(offers.Single(c => c != source), 1) && f.Queued == 0,
                "A negated draw was retried with the other Mastery");
        });
        Run("Mastery preserves Board access and respects draw, graveyard and banish locks", () =>
        {
            foreach (string state in new[] { "deck", "hand", "set", "held Board", "set Board", "two fallen",
                "Droll", "Necrovalley", "Iron Wall", "Lancea", "one card", "two cards", "Main 2" })
            {
                var f = LostBoard(state == "deck" || state == "hand" || state == "set" ? 1 : 0);
                var source = f.Bot.Graveyard.First(c => c.Id == Mastery);
                if (state == "hand") f.Add(Mastery, CardLocation.Hand);
                if (state == "held Board") f.Add(Board, CardLocation.Hand);
                if (state == "set" || state == "set Board")
                    f.Add(state == "set" ? Mastery : Board, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                if (state == "two fallen") f.Add(Board, CardLocation.Grave);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
                if (state == "Lancea" || state == "Droll")
                {
                    var stop = f.Add(state == "Lancea" ? 34267821 : 94145021, CardLocation.Hand, 1);
                    f.Announce(stop, state == "Lancea" ? 1 : 0);
                    f.Move(stop, CardLocation.Grave);
                    f.EndChain();
                }
                if (state == "one card" || state == "two cards")
                {
                    int left = state == "one card" ? 1 : 2;
                    var remaining = MainDeck.Where(id => id != Mastery).ToList();
                    remaining.Remove(Board);
                    foreach (int id in remaining.Skip(left)) f.Add(id, CardLocation.Removed);
                    Require(f.Bot.Deck.Count == left, "Incorrect low-deck fixture");
                }
                if (state == "Main 2")
                {
                    f.Duel.Phase = DuelPhase.Main2;
                    f.AI.OnNewPhase();
                }
                bool live = state == "two cards" || state == "Main 2";
                Require(f.Activate(source, 1) == live && f.Queued == 0, "Incorrect Board recycle with " + state);
            }
        });
        Run("Mastery recycles a real letter before a stranded Board and retains the active Board exception", () =>
        {
            foreach (string state in new[] { "hand", "grave", "active Board" })
            {
                var f = LostBoard();
                var source = f.Bot.Graveyard.First(c => c.Id == Mastery);
                var board = f.Bot.Graveyard.Single(c => c.Id == Board);
                bool active = state == "active Board";
                var other = active ? f.Add(Board, CardLocation.SpellZone)
                    : f.Add(LetterL, state == "hand" ? CardLocation.Hand : CardLocation.Grave);
                Require(f.Activate(source, 1), "Existing Mastery recycle declined for " + state);
                f.Move(source, CardLocation.Removed);
                f.EndChain(resolve: link =>
                {
                    if (active) Is(f.Select(HintMsg.ToDeck, board), board, "Did not return a spare Board");
                    else
                    {
                        var selected = f.Select(HintMsg.ToDeck, 1, 2, board, other);
                        Require(selected.Count == 1 && selected[0] == other, "Added Board to a live letter draw");
                    }
                });
            }
        });
        Run("Only the resolving graveyard Mastery may return the surviving Board after paying its cost", () =>
        {
            foreach (string state in new[] { "paid", "Lancea after cost", "Crow", "unpaid", "negated", "same name", "new Board" })
            {
                var f = LostBoard();
                var source = f.Bot.Graveyard.First(c => c.Id == Mastery);
                var board = f.Bot.Graveyard.Single(c => c.Id == Board);
                Require(f.Activate(source, 1), "Mastery missed the opening draw for " + state);
                if (state != "unpaid") f.Move(source, CardLocation.Removed);
                if (state == "Crow") BanishThreat(f, Crow, board);
                if (state == "Lancea after cost")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                }
                f.EndChain(state == "negated", link =>
                {
                    if (link == 2 && state == "Crow") f.Move(board, CardLocation.Removed);
                    if (link != 1) return;
                    // Defensive probes use a cancelable callback so mandatory fallback
                    // cannot mask a stale choice. Lua need not issue these prompts.
                    if (state == "new Board") f.Add(Board, CardLocation.Hand);
                    var offer = state == "same name" ? Card(Board, CardLocation.Grave) : board;
                    var answer = f.Executor.OnSelectCard(new[] { offer }, 1, 1, HintMsg.ToDeck, true);
                    bool valid = state == "paid" || state == "Lancea after cost";
                    Require(answer != null && (valid ? answer.Count == 1 && answer[0] == board : answer.Count == 0),
                        "Incorrect post-cost Mastery choice with " + state);
                });
                Require(f.Queued == 0 && !f.Activate(f.Bot.Graveyard.Last(c => c.Id == Mastery), 1),
                    "A spent or disrupted draw left another selection with " + state);
            }
        });
    }

    private static Fixture GuideFinish(int life = 5800, bool curseInGrave = false)
    {
        var f = new Fixture();
        f.Duel.Turn = 4;
        f.Duel.Fields[1].LifePoints = life;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        foreach (int id in new[] { Board, LetterI, LetterL }) f.Add(id, CardLocation.SpellZone);
        f.Add(Unicorn, CardLocation.MonsterZone, 0, 5);
        foreach (int id in new[] { Zorc, Mastery, Ruler, Necrofear, Judgment, Sentence })
            f.Add(id, CardLocation.Grave);
        foreach (int id in new[] { Banishment, Malice, curseInGrave ? Rhino : Curse })
            f.Add(id, CardLocation.Removed);
        f.Add(curseInGrave ? Curse : Zorc, CardLocation.Grave);
        f.Add(Mastery, CardLocation.Hand);
        f.Add(Tour, CardLocation.Hand);
        return f;
    }

    private static MainPhaseAction GuideCommand(Fixture f, bool battle, bool summon, params ClientCard[] cards)
    {
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = battle };
        if (summon) main.SummonableCards.Add(f.Bot.Hand.Single(c => c.Id == Tour));
        foreach (var card in cards)
        {
            if (card.Location == CardLocation.Extra)
            {
                card.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
                main.SpecialSummonableCards.Add(card);
                continue;
            }
            main.ActivableCards.Add(card);
            main.ActivableDescs.Add(Desc(card.Id, 0));
            main.ActivableIndexes.Add(main.ActivableIndexes.Count);
        }
        f.Duel.MainPhase = main;
        return f.AI.OnSelectIdleCmd(main);
    }

    private static void GuideLethal()
    {
        Run("Tour Guide preserves a direct finish through Octhros, the Rhino boost and the Ruler offer", () =>
        {
            foreach (string state in new[] { "ordinary", "reverse", "boost negated" })
            {
                var f = GuideFinish();
                var mastery = f.Bot.Hand.Single(c => c.Id == Mastery);
                var tour = f.Bot.Hand.Single(c => c.Id == Tour);
                var unicorn = f.Bot.MonsterZone[5];
                Require(GuideCommand(f, true, true, mastery).Action == MainPhaseAction.MainAction.Summon,
                    "Mastery consumed the only Guide");
                f.Move(tour, CardLocation.MonsterZone);
                Require(f.Activate(tour, 0), "Guide declined Octhros");
                var dog = Card(Doomdog, CardLocation.Deck);
                var rhino = Card(Rhino, CardLocation.Deck);
                var spare = Card(Tour, CardLocation.Deck);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.SpSummon, rhino, spare, dog), dog, "Guide missed the Ruler search");
                    f.Move(dog, CardLocation.MonsterZone);
                    Set(dog, "Disabled", 1);
                });
                var cherubini = f.Bot.ExtraDeck.First(c => c.Id == Cherubini);
                var muck = f.Bot.ExtraDeck.First(c => c.Id == Muckraker);
                var choice = GuideCommand(f, true, false, muck, cherubini);
                Require(choice.Action == MainPhaseAction.MainAction.SpSummon && choice.Index == 1,
                    "Lost the boost to another Link");
                f.Select(HintMsg.LinkMaterial, 2, 2, dog, tour);
                f.Move(dog, CardLocation.Grave);
                f.Move(tour, CardLocation.Grave);
                Set(dog, "Disabled", 0);
                Require((unicorn.GetLinkedZones() & (1 << 1)) != 0, "Unicorn did not point to the freed main zone");
                f.Duel.RemoveCard(CardLocation.Extra, cherubini, 0, f.Bot.ExtraDeck.IndexOf(cherubini));
                f.Duel.AddCard(CardLocation.MonsterZone, cherubini, 0, 1, cherubini.Position, cherubini.RawId);
                f.AI.OnMove(cherubini, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
                f.AI.OnSpSummoning();
                f.AI.OnSpSummoned();
                f.Announce(dog, 0);
                var ruler = Card(Ruler, CardLocation.Deck);
                f.EndChain(resolve: link =>
                {
                    var offered = MainDeck.Contains(Ka) ? new[] { Card(Ka, CardLocation.Deck), ruler } : new[] { ruler };
                    Is(f.Select(HintMsg.AddToHand, offered), ruler, "Octhros missed the live Ruler");
                    f.Move(ruler, CardLocation.Hand);
                });
                var options = new[] { mastery, ruler, cherubini };
                if (state == "reverse") Array.Reverse(options);
                choice = GuideCommand(f, true, false, options);
                Require(choice.Action == MainPhaseAction.MainAction.Activate && options[choice.Index] == cherubini,
                    "Spent the searched Ruler before the boost");
                Is(f.Select(HintMsg.ToGrave, spare, rhino), rhino, "Cherubini missed the 1400 ATK boost");
                f.Move(rhino, CardLocation.Grave);
                Is(f.Select(HintMsg.Faceup, cherubini), cherubini, "Cherubini missed its boost target");
                f.Announce(cherubini, 0);
                f.Target(cherubini);
                bool negated = state == "boost negated";
                f.EndChain(negated);
                if (!negated) Set(cherubini, "Attack", cherubini.Attack + rhino.Data.Attack);
                Require(f.Activate(rhino, 0), "Rhino did not trigger");
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.ToGrave, spare, Card(Tour, CardLocation.Deck)), spare, "Unexpected Rhino mill");
                    f.Move(spare, CardLocation.Grave);
                });
                options = state == "reverse" ? new[] { ruler, mastery } : new[] { mastery, ruler };
                choice = GuideCommand(f, true, false, options);
                Require(choice.Action == MainPhaseAction.MainAction.Activate && options[choice.Index] == (negated ? mastery : ruler),
                    "Misread the remaining direct damage after " + state);
                if (negated) continue;
                f.Announce(ruler, 0);
                f.EndChain(resolve: link => f.Move(ruler, CardLocation.MonsterZone));
                Require(unicorn.Attack + cherubini.Attack + ruler.Attack == 6300 && f.Bot.Hand.Contains(mastery)
                    && GuideCommand(f, true, false, muck).Action == MainPhaseAction.MainAction.ToBattlePhase && f.Queued == 0,
                    "Spent a required attacker or missed the battle offer");
            }
        });
        Run("Mastery keeps the immediate Ruler or Curse finish and avoids projecting excess damage", () =>
        {
            foreach (bool curse in new[] { false, true })
            foreach (int life in new[] { 4400, 4401, 5000, 5001, 6300, 6301 })
            {
                var f = GuideFinish(life, curse);
                var mastery = f.Bot.Hand.Single(c => c.Id == Mastery);
                bool guide = life > (curse ? 5000 : 4400) && life <= 6300;
                var choice = GuideCommand(f, true, true, mastery);
                Require(choice.Action == (guide ? MainPhaseAction.MainAction.Summon : MainPhaseAction.MainAction.Activate),
                    "Misread the damage threshold with Curse=" + curse + " and LP=" + life);
            }
        });
        Run("With both Rulers in the graveyard Mastery pays Guide and recovers the live Curse", () =>
        {
            var f = GuideFinish(5800, true);
            f.Add(Ruler, CardLocation.Grave);
            var mastery = f.Bot.Hand.Single(c => c.Id == Mastery);
            var guide = f.Bot.Hand.Single(c => c.Id == Tour);
            var curse = f.Bot.Graveyard.Single(c => c.Id == Curse);
            Require(GuideCommand(f, true, true, mastery).Action == MainPhaseAction.MainAction.Activate,
                "Projected an impossible Ruler search from the Deck");
            f.Move(mastery, CardLocation.SpellZone);
            mastery.Position = (int)CardPosition.FaceUpAttack;
            f.Announce(mastery, 0);
            Is(f.Select(HintMsg.Discard, guide), guide, "Mastery missed the sole payment");
            f.Move(guide, CardLocation.Grave);
            f.EndChain(resolve: link =>
            {
                var targets = f.Bot.Graveyard.Where(c => c.Id == Ruler || c.Id == Curse || c.Id == Zorc).ToArray();
                Is(f.Select(HintMsg.AddToHand, targets), curse, "Missed the available recovery");
                f.Move(curse, CardLocation.Hand);
            });
            f.Move(mastery, CardLocation.Grave);
            Is(ChooseActivation(f, curse), curse, "Did not use the recovered Curse");
        });
        Run("Guide needs the real offer, open attack, linked zone, available effects and deck targets", () =>
        {
            foreach (string state in new[] { "no summon", "no battle", "backrow", "defender", "S:P", "Droll",
                "Fiend lock", "blocked zone", "third letter", "no Octhros", "no Rhino", "no Cherubini",
                "spent Rhino", "spent Ruler", "other payment", "competing Curse" })
            {
                var f = GuideFinish();
                if (state == "backrow") UnknownBackrow(f);
                if (state == "defender") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "third letter") f.Add(LetterN, CardLocation.SpellZone);
                if (state == "no Octhros") f.Add(Doomdog, CardLocation.Grave);
                if (state == "blocked zone")
                    f.Add(Rhino, CardLocation.MonsterZone, 0, 1).Position = (int)CardPosition.FaceDownDefence;
                if (state == "no Rhino")
                    foreach (int id in MainDeck.Where(id => id == Rhino)) f.Add(id, CardLocation.Grave);
                if (state == "no Cherubini")
                    foreach (var card in f.Bot.ExtraDeck.Where(c => c.Id == Cherubini).ToArray()) f.Move(card, CardLocation.Grave);
                if (state == "competing Curse")
                {
                    f.Move(f.Bot.Banished.Single(c => c.Id == Curse), CardLocation.Deck);
                    f.Add(Rhino, CardLocation.Removed);
                }
                if (state == "Droll")
                {
                    f.Chain(f.Add(94145021, CardLocation.Grave, 1), Desc(94145021, 0));
                    f.EndChain();
                }
                if (state == "S:P" || state == "Fiend lock")
                {
                    var link = f.Add(state == "S:P" ? LittleKnight : Muckraker, CardLocation.MonsterZone, 0, 1);
                    f.Chain(link, Desc(link.Id, 0));
                    f.EndChain();
                    f.Move(link, CardLocation.Grave);
                }
                if (state == "spent Rhino" || state == "spent Ruler")
                {
                    var prior = state == "spent Rhino" ? f.Add(Rhino, CardLocation.Grave)
                        : f.Bot.Graveyard.First(c => c.Id == Ruler);
                    if (prior.Id == Ruler) f.Move(prior, CardLocation.Hand);
                    Require(f.Activate(prior, 0), "Could not spend the previous activation");
                    f.EndChain(true);
                    if (prior.Id == Ruler) f.Move(prior, CardLocation.Grave);
                }
                var mastery = f.Bot.Hand.Single(c => c.Id == Mastery);
                if (state == "other payment") f.Add(Rhino, CardLocation.Hand);
                var action = GuideCommand(f, state != "no battle", state != "no summon", mastery);
                Require(action.Action == MainPhaseAction.MainAction.Activate && f.Queued == 0,
                    "Guide displaced Mastery with " + state);
            }
        });
    }

    private static void BoardAfterBattle()
    {
        Run("Board stays in hand before combat and is still set after the field is cleared", () =>
        {
            foreach (int id in new[] { Tour, Phoenix })
            foreach (bool cleared in new[] { false, true })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var sanctuary = f.Add(Sanctuary, CardLocation.SpellZone);
                var attacker = f.Add(id, CardLocation.MonsterZone, 0, id == Phoenix ? 5 : 0);
                var defender = f.Add(Doomdog, CardLocation.MonsterZone, 1);
                var board = f.Add(Board, CardLocation.Hand);
                var letter = f.Add(LetterI, CardLocation.Hand);
                Require(SetMenu(f, true, board).Action == MainPhaseAction.MainAction.ToBattlePhase && f.Queued == 0,
                    "Exposed a Board piece before attacking with " + id);
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                Require(BattleMenu(f, null, attacker) == BattlePhaseAction.BattleAction.Attack, "Missed the available attack");
                Is(f.Select(HintMsg.AttackTarget, defender), defender, "Missed the offered battle target");
                if (cleared)
                {
                    f.Move(attacker, CardLocation.Removed);
                    f.Move(sanctuary, CardLocation.Removed);
                    f.Move(defender, CardLocation.Removed);
                }
                else
                {
                    attacker.Attacked = true;
                    f.Move(defender, CardLocation.Grave);
                }
                Require(BattleMenu(f, null) == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                    "Skipped the second Main Phase with Board in hand");
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                var set = SetMenu(f, false, board);
                Require(set.Action == MainPhaseAction.MainAction.SetSpell && set.Index == 0 && f.Queued == 0,
                    "Did not set the exact Board after battle");
                f.Move(board, CardLocation.SpellZone);
                Require(f.Bot.Hand.Contains(letter) && f.Bot.SpellZone.Contains(board), "Lost the reserved letter");
            }
        });
        Run("No viable combat window means Board can be set immediately", () =>
        {
            foreach (string state in new[] { "first turn", "backrow only", "no battle", "no attacker", "defense", "spent", "empty",
                "zero ATK", "message only", "Swords" })
            {
                var f = new Fixture();
                f.Duel.Turn = state == "first turn" ? 1 : 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                if (state == "backrow only") UnknownBackrow(f);
                else if (state != "empty" && state != "first turn") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "message only")
                {
                    f.Add(Sanctuary, CardLocation.SpellZone);
                    MessageMonster(f.Add(LetterI, CardLocation.MonsterZone));
                }
                else if (state != "no attacker")
                {
                    var attacker = f.Add(Tour, CardLocation.MonsterZone);
                    if (state == "defense") attacker.Position = (int)CardPosition.FaceUpDefence;
                    if (state == "spent") attacker.Attacked = true;
                    if (state == "zero ATK") Set(attacker, "Attack", 0);
                }
                var board = f.Add(Board, CardLocation.Hand);
                bool battle = state != "no battle" && state != "first turn";
                Require(SetMenu(f, battle, board).Action == MainPhaseAction.MainAction.SetSpell,
                    "Failed to set Board immediately under " + state);
            }
        });
        Run("Board timing follows current attack opportunities without guessing a set monster", () =>
        {
            foreach (string change in new[] { "defense", "removed", "defender left" })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var board = f.Add(Board, CardLocation.Hand);
                var attacker = f.Add(Tour, CardLocation.MonsterZone);
                f.Duel.Fields[1].MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0,
                    (int)CardPosition.FaceDownDefence) { Controller = 1 };
                Require(SetMenu(f, true, board).Action == MainPhaseAction.MainAction.ToBattlePhase,
                    "Ignored an opposing set monster without Sanctuary");
                if (change == "defense") attacker.Position = (int)CardPosition.FaceUpDefence;
                if (change == "removed") f.Move(attacker, CardLocation.Removed);
                if (change == "defender left") f.Duel.Fields[1].MonsterZone[0] = null;
                Require(SetMenu(f, true, board).Action == MainPhaseAction.MainAction.SetSpell,
                    "Kept an obsolete battle plan after " + change);
            }
        });
        Run("After battle an occupied Board still blocks the duplicate", () =>
        {
            foreach (bool faceDown in new[] { false, true })
            {
                var f = new Fixture();
                f.Duel.Turn = 2;
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                var occupied = f.Add(Board, CardLocation.SpellZone);
                if (faceDown) occupied.Position = (int)CardPosition.FaceDownDefence;
                var copy = f.Add(Board, CardLocation.Hand);
                var letter = f.Add(LetterN, CardLocation.Hand);
                Require(SetMenu(f, false, copy).Action == MainPhaseAction.MainAction.ToEndPhase
                    && f.Bot.Hand.Contains(letter) && f.Queued == 0,
                    "Set a duplicate Board or displaced a letter");
            }
        });
    }

    private static void FixedPairDeadline()
    {
        // Run after the ordinary dispatcher checks. Stop the clock at the
        // deadline so host speed cannot affect which masks are admitted.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 25) System.Threading.Thread.Sleep(1);
        watch.Stop();
        var capture = ExecutorClass.GetMethod("Capture", Flags);
        var find = ExecutorClass.GetMethod("FindMaterialPlan", Flags);
        Func<Fixture, int, object> plan = (f, id) =>
            find.Invoke(f.Executor, new object[] { id, capture.Invoke(f.Executor, null), watch });

        Run("An expired clock still permits the only useful Phoenix pair beside a message", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                MessageMonster(f.Add(LetterI, CardLocation.MonsterZone));
                f.Add(Board, CardLocation.SpellZone);
                var first = f.Add(reverse ? Doomdog : Tour, CardLocation.MonsterZone);
                var second = f.Add(reverse ? Tour : Doomdog, CardLocation.MonsterZone);
                f.Add(Pot, CardLocation.SpellZone, 1);
                f.Add(Rhino, CardLocation.Hand);
                var result = plan(f, Phoenix);
                Require(result != null, "Lost the sole Phoenix pair on entry");
                var cards = (IList<ClientCard>)result.GetType().GetField("Cards", Flags).GetValue(result);
                Require(cards.Count == 2 && cards.Contains(first) && cards.Contains(second) && f.Queued == 0,
                    "The fixed pair consumed the letter or queued an unrequested selection");
                Require(plan(f, Cherubini) != null && plan(f, Darius) == null,
                    "The available Level 3 pair should bypass enumeration only for the Link summon");
            }
        });
        Run("The fixed pair respects the search deadline, legality, value and Ruler protection", () =>
        {
            foreach (string state in new[] { "three bodies", "same name", "no backrow", "no discard",
                "blocked zone", "protected Ruler", "visible floodgate" })
            {
                var f = new Fixture();
                bool ruler = state == "protected Ruler" || state == "visible floodgate";
                f.Add(Tour, CardLocation.MonsterZone);
                f.Add(ruler ? Ruler : state == "same name" ? Tour : Doomdog, CardLocation.MonsterZone);
                if (state == "three bodies") f.Add(Rhino, CardLocation.MonsterZone);
                if (state == "blocked zone")
                    f.Add(Darius, CardLocation.MonsterZone, 0, 5).Position = (int)CardPosition.FaceDownDefence;
                if (state != "no discard") f.Add(Rhino, CardLocation.Hand);
                if (ruler) f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "visible floodgate") f.Add(30241314, CardLocation.SpellZone, 1);
                else if (state != "no backrow") UnknownBackrow(f);
                Require((plan(f, Phoenix) != null) == (state == "visible floodgate"),
                    "Unexpected expired Phoenix decision with " + state);
            }
        });
    }

    private static Fixture CharityField()
    {
        var f = new Fixture();
        f.Duel.Turn = 2;
        f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        return f;
    }

    private static void CharityKaSearch()
    {
        Run("Charity preserves the sole live Ka search and a normal Guide in either offer order", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (bool interrupted in new[] { false, true })
            {
                var f = CharityField();
                var removed = f.Add(Board, CardLocation.Removed);
                var enemy = f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var charity = f.Add(Charity, CardLocation.SpellZone);
                var first = f.Add(Tour, CardLocation.Hand);
                var mastery = f.Add(Mastery, CardLocation.Hand);
                var second = f.Add(Tour, CardLocation.Hand);
                var ruler = f.Add(Ruler, CardLocation.Hand);
                var shield = f.Add(Shield, CardLocation.Hand);
                var offered = new[] { first, mastery, second, ruler, shield };
                if (reverse) Array.Reverse(offered);
                f.Chain(charity, -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                Require(chosen.Contains(ruler) && chosen.Contains(shield) && f.Queued == 0,
                    "Charity lost Mastery despite the spare Guide and visible target");
                foreach (var card in chosen) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(charity, CardLocation.Grave);
                var next = MasteryMenu(f, mastery);
                Require(next.Action == MainPhaseAction.MainAction.Activate && next.Index == 0,
                    "Summoned a Guide before spending the spare");
                f.Move(mastery, CardLocation.SpellZone);
                mastery.Position = (int)CardPosition.FaceUpAttack;
                f.Announce(mastery, 0);
                var payment = f.Select(HintMsg.Discard, reverse ? new[] { second, first } : new[] { first, second });
                f.Move(payment, CardLocation.Grave);
                var ka = Card(Ka, CardLocation.Deck);
                if (interrupted) f.EndChain(true);
                else f.EndChain(resolve: link =>
                {
                    // Only the other copy of Board can appear in this synthetic offer.
                    Is(f.Select(HintMsg.AddToHand, Card(Board, CardLocation.Deck), ruler, ka), ka,
                        "Mastery missed the live Ka removal");
                    f.Move(ka, CardLocation.Hand);
                });
                f.Move(mastery, CardLocation.Grave);
                if (interrupted)
                {
                    Require(!f.Bot.Hand.Any(c => c.Id == Ka) && f.Bot.Graveyard.Contains(payment),
                        "A negated search added Ka or returned its payment");
                }
                else
                {
                    var command = GuideCommand(f, true, true, ka);
                    Require(command.Action == MainPhaseAction.MainAction.Activate && command.Index == 0,
                        "Spent the normal summon before Ka");
                    f.Announce(ka, 0);
                    Is(f.Select(HintMsg.Destroy, enemy), enemy, "Ka missed the visible target");
                    f.Target(enemy);
                    f.EndChain(resolve: link =>
                    {
                        f.Move(enemy, CardLocation.Grave);
                        f.Move(ka, CardLocation.MonsterZone);
                    });
                    Require(f.Activate(ka, 1), "Ka declined the offered trap search");
                    f.EndChain(resolve: link =>
                    {
                        var wave = Card(Wave, CardLocation.Deck);
                        Is(f.Select(HintMsg.AddToHand, Card(Camouflage, CardLocation.Deck), wave), wave,
                            "Ka lost the Wave search");
                        f.Move(wave, CardLocation.Hand);
                    });
                }
                Require(f.Bot.Banished.Contains(removed) && f.Bot.Hand.Single(c => c.Id == Tour) == (payment == first ? second : first)
                    && GuideCommand(f, true, true).Action == MainPhaseAction.MainAction.Summon && f.Queued == 0,
                    "Lost the remaining Guide or assumed the banished Board returned");
            }
        });
        Run("Charity compares live Ka access after a banish, a negated Mastery or a turn change", () =>
        {
            foreach (string state in new[] { "Crow", "Called", "spent", "reset", "two letters", "ordinary" })
            {
                var f = CharityField();
                if (state == "Crow" || state == "Called")
                {
                    var lost = f.Add(Ka, CardLocation.Grave);
                    BanishThreat(f, state == "Called" ? Called : Crow, lost);
                    f.EndChain(resolve: link => f.Move(lost, CardLocation.Removed));
                }
                if (state == "spent" || state == "reset")
                {
                    var old = f.Add(Mastery, CardLocation.Hand);
                    var cost = f.Add(Zorc, CardLocation.Hand);
                    Is(ChooseActivation(f, old), old, "Could not spend the previous Mastery");
                    f.Move(old, CardLocation.SpellZone);
                    old.Position = (int)CardPosition.FaceUpAttack;
                    f.Announce(old, 0);
                    Is(f.Select(HintMsg.Discard, cost), cost, "Mastery lost its payment");
                    f.Move(cost, CardLocation.Grave);
                    f.EndChain(true);
                    f.Move(old, CardLocation.Grave);
                    if (state == "reset")
                    {
                        f.Duel.Turn += 2;
                        f.AI.OnNewTurn();
                        f.AI.OnNewPhase();
                    }
                }
                f.Add(Warwolf, CardLocation.MonsterZone, 1);
                var offered = new[] { Tour, Mastery, Tour, Ruler, Shield }.Select(id => f.Add(id, CardLocation.Hand)).ToList();
                if (state == "two letters")
                {
                    offered.Add(f.Add(LetterI, CardLocation.Hand));
                    offered.Add(f.Add(LetterN, CardLocation.Hand));
                }
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered.ToArray());
                bool blocked = state == "Called" || state == "spent";
                Require(chosen.Contains(offered[3]) && chosen.Contains(offered[blocked ? 1 : 4]) && f.Queued == 0,
                    "Incorrect Ka access after " + state);
            }
        });
        Run("Charity leaves the Mastery and Shield tie alone without a spare Guide and live removal", () =>
        {
            foreach (string state in new[] { "single Guide", "second Mastery", "set Mastery", "Board in hand",
                "active Board", "set Board", "Ka in hand", "no Ka", "no target", "unknown", "Mistake",
                "set first", "no space", "spent Ka", "other payment", "other player", "not resolving" })
            {
                var f = CharityField();
                if (state == "unknown")
                    f.Duel.Fields[1].MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0,
                        (int)CardPosition.FaceDownDefence) { Controller = 1 };
                else if (state != "no target") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "Mistake") f.Add(59305593, CardLocation.SpellZone, 1);
                if (state == "set first") f.Add(58921041, CardLocation.SpellZone, 1);
                if (state == "active Board") f.Add(Board, CardLocation.SpellZone);
                if (state == "set Board" || state == "set Mastery")
                    f.Add(state == "set Board" ? Board : Mastery, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                if (state == "no Ka")
                    foreach (int id in MainDeck.Where(c => c == Ka)) f.Add(id, CardLocation.Removed);
                if (state == "no space")
                    foreach (int id in new[] { Rhino, Doomdog, Banishment }) f.Add(id, CardLocation.MonsterZone);
                if (state == "spent Ka")
                {
                    var prior = f.Add(Ka, CardLocation.Hand);
                    Require(f.Activate(prior, 0), "Could not spend Ka");
                    f.EndChain(true);
                    f.Move(prior, CardLocation.Grave);
                }
                var offered = new[] { Tour, Mastery, state == "single Guide" ? LetterI : Tour, Ruler, Shield }
                    .Select(id => f.Add(id, CardLocation.Hand)).ToList();
                if (state == "Board in hand") offered.Add(f.Add(Board, CardLocation.Hand));
                if (state == "second Mastery") offered.Add(f.Add(Mastery, CardLocation.Hand));
                if (state == "Ka in hand") offered.Add(f.Add(Ka, CardLocation.Hand));
                if (state == "other payment") offered.Add(f.Add(Sanctuary, CardLocation.Hand));
                // Foreign or unresolved links deliberately probe callback ownership.
                f.Chain(f.Add(Charity, CardLocation.SpellZone, state == "other player" ? 1 : 0), -1, state != "not resolving");
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered.ToArray());
                Require(chosen.Contains(offered[1]) && chosen.Contains(offered[3]) && f.Queued == 0,
                    "Changed a discard tie with " + state);
            }
        });
        Run("Spent normal summons and cheaper Charity payments keep their existing priority", () =>
        {
            foreach (bool spent in new[] { false, true })
            {
                var f = CharityField();
                f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (spent)
                {
                    var guide = f.Add(Tour, CardLocation.Hand);
                    Require(GuideCommand(f, true, true).Action == MainPhaseAction.MainAction.Summon, "Guide was declined");
                    f.Move(guide, CardLocation.MonsterZone);
                }
                var offered = new[] { Tour, Mastery, Tour, Ruler, Shield }.Select(id => f.Add(id, CardLocation.Hand)).ToList();
                if (!spent) offered.Add(f.Add(Rhino, CardLocation.Hand));
                f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                var chosen = f.Select(HintMsg.Discard, 2, 2, offered.ToArray());
                Require(chosen.Contains(offered[spent ? 0 : 3]) && chosen.Contains(offered[spent ? 2 : 5]) && f.Queued == 0,
                    "Displaced two cheaper payments");
            }
        });
    }

    private static void MasteryShieldControls()
    {
        if (!MainDeck.Contains(Ka))
        {
            Run("Standard Charity cannot assume that Mastery will find Ka", () =>
            {
                foreach (bool reverse in new[] { false, true })
                {
                    var f = CharityField();
                    f.Add(Board, CardLocation.Removed);
                    f.Add(Warwolf, CardLocation.MonsterZone, 1);
                    var offered = new[] { Tour, Mastery, Tour, Ruler, Shield }.Select(id => f.Add(id, CardLocation.Hand)).ToArray();
                    var expected = offered[reverse ? 4 : 1];
                    var ruler = offered[3];
                    if (reverse) Array.Reverse(offered);
                    f.Chain(f.Add(Charity, CardLocation.SpellZone), -1, true);
                    var chosen = f.Select(HintMsg.Discard, 2, 2, offered);
                    Require(chosen.Contains(expected) && chosen.Contains(ruler) && f.Queued == 0,
                        "Standard lost the original tie order");
                }
            });
        }
        Run("An active Board keeps I while graveyard Mastery recycles A and hand Mastery pays a spare Shield", () =>
        {
            var f = new Fixture();
            f.Duel.Turn = 4;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var board = f.Add(Board, CardLocation.SpellZone);
            var first = f.Add(LetterI, CardLocation.SpellZone);
            f.Add(Abomination, CardLocation.MonsterZone, 0, 5);
            foreach (int id in new[] { Tour, Doomdog, Malice }) f.Add(id, CardLocation.Grave);
            var old = f.Add(Mastery, CardLocation.Grave);
            var letter = f.Add(LetterA, CardLocation.Hand);
            var shield = f.Add(Shield, CardLocation.Hand);
            var held = f.Add(Mastery, CardLocation.Hand);
            var menu = MasteryMenu(f, old, held);
            Require(menu.Action == MainPhaseAction.MainAction.Activate && menu.Index == 0,
                "Skipped the offered graveyard recycle");
            f.Announce(old, 1);
            f.Move(old, CardLocation.Removed);
            f.EndChain(resolve: link =>
            {
                Is(f.Select(HintMsg.ToDeck, letter), letter, "Mastery lost the available A");
                f.Move(letter, CardLocation.Deck);
            });
            var drawn = f.Add(Shield, CardLocation.Hand);
            Require(MasteryMenu(f, held).Action == MainPhaseAction.MainAction.Activate, "Lost the distinct hand search");
            f.Move(held, CardLocation.SpellZone);
            held.Position = (int)CardPosition.FaceUpAttack;
            f.Announce(held, 0);
            var payment = f.Select(HintMsg.Discard, drawn, shield);
            f.Move(payment, CardLocation.Grave);
            var ruler = Card(Ruler, CardLocation.Deck);
            f.EndChain(resolve: link =>
            {
                var offered = new List<ClientCard> { Card(Board, CardLocation.Deck), ruler, Card(Zorc, CardLocation.Deck) };
                if (MainDeck.Contains(Ka)) offered.Add(Card(Ka, CardLocation.Deck));
                Is(f.Select(HintMsg.AddToHand, offered.ToArray()), ruler, "Mastery missed the live Ruler");
                f.Move(ruler, CardLocation.Hand);
            });
            f.Move(held, CardLocation.Grave);
            Require(f.Bot.Banished.Contains(old) && f.Bot.Hand.Contains(payment == drawn ? shield : drawn)
                && f.Bot.GetSpells().Contains(board) && f.Bot.GetSpells().Contains(first) && f.Queued == 0,
                "Lost Board progress or the other Shield");
            Is(ChooseActivation(f, ruler), ruler, "Skipped the offered Ruler summon");
        });
    }

    private static Fixture DisabledZorcField(bool spentSearch = true, bool spentWave = true)
    {
        var f = CharityField();
        var berry = f.Add(20747792, CardLocation.MonsterZone, 1);
        UnknownBackrow(f);
        f.Add(44947065, CardLocation.SpellZone, 1); // Burden of the Mighty
        f.Add(68337209, CardLocation.SpellZone, 1, 5); // Maliss in Underground
        var zorc = f.Add(Zorc, CardLocation.Hand);
        var wave = f.Add(Wave, CardLocation.Hand);
        var malice = f.Add(Malice, CardLocation.Hand);
        var sentence = f.Add(Sentence, CardLocation.Hand);
        Require(f.Activate(zorc, 0), "Zorc declined the search");
        Is(f.Select(HintMsg.Discard, wave, malice, sentence), wave, "Zorc did not pay Wave");
        f.Move(zorc, CardLocation.Grave);
        f.Move(wave, CardLocation.Grave);
        var ka = Card(Ka, CardLocation.Deck);
        f.EndChain(resolve: link =>
        {
            Is(f.Select(HintMsg.AddToHand, Card(Ruler, CardLocation.Deck), ka), ka, "Zorc did not search Ka");
            f.Move(ka, CardLocation.Hand);
        });
        if (spentWave)
        {
            StartWave(f, wave, zorc);
            f.EndChain(true);
        }
        else f.Move(wave, CardLocation.Removed);

        Require(f.Activate(ka, 0), "Ka declined the visible target");
        Is(f.Select(HintMsg.Destroy, berry), berry, "Ka lost its target");
        f.Target(berry);
        f.Announce(berry, 1);
        Require(f.Activate(malice, 0), "Malice declined the opposing link");
        f.Move(malice, CardLocation.Grave);
        Is(f.Select(HintMsg.SpSummon, zorc), zorc, "Malice missed Zorc");
        f.Target(zorc);
        f.EndChain(resolve: link =>
        {
            if (link == 3)
            {
                f.Move(zorc, CardLocation.MonsterZone);
                Set(zorc, "Disabled", 1);
                Set(zorc, "Attack", 1900);
            }
            if (link == 2) f.Add(7198399, CardLocation.MonsterZone, 1); // Chocolate Magician Girl
            if (link == 1)
            {
                f.Move(berry, CardLocation.Grave);
                f.Move(ka, CardLocation.MonsterZone);
                Set(ka, "Attack", 2200);
            }
        });
        f.Move(malice, CardLocation.Removed);
        f.Add(60242223, CardLocation.MonsterZone, 1); // Bystial Saronir, 2500 ATK
        if (spentSearch)
        {
            Require(f.Activate(ka, 1), "Ka declined the offered Camouflage search");
            f.EndChain(resolve: link =>
            {
                var camo = Card(Camouflage, CardLocation.Deck);
                Is(f.Select(HintMsg.AddToHand, camo), camo, "Ka missed Camouflage");
                f.Move(camo, CardLocation.Hand);
            });
        }
        else f.Add(Camouflage, CardLocation.Hand);
        Require(f.Bot.Graveyard.Count == 0 && zorc.IsDisabled() && f.Queued == 0, "Incorrect state before Link choice");
        return f;
    }

    private static ClientCard ZorcLinkChoice(Fixture f, bool reverse, bool diceOffered = true)
    {
        var options = f.Bot.ExtraDeck.Where(c => c.Id == Phoenix || c.Id == Muckraker).ToArray();
        var zorc = f.Bot.GetMonsters().SingleOrDefault(c => c.Id == Zorc);
        var choice = MuckrakerMenu(f, reverse, options, diceOffered ? zorc : null, f.Duel.Phase == DuelPhase.Main1);
        return choice.Action == MainPhaseAction.MainAction.SpSummon
            ? f.Duel.MainPhase.SpecialSummonableCards[choice.Index] : null;
    }

    private static void ZorcRefresh()
    {
        Run("An empty graveyard gains both Link materials before Muckraker targets the disabled Zorc", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (string outcome in new[] { "control", "own destruction", "target lost", "negated" })
            {
                var f = DisabledZorcField();
                var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                var camo = f.Bot.Hand.Single(c => c.Id == Camouflage);
                var wave = f.Bot.Banished.Single(c => c.Id == Wave);
                var sentence = f.Bot.Hand.Single(c => c.Id == Sentence);
                var muck = ZorcLinkChoice(f, reverse);
                Require(muck != null && muck.Id == Muckraker, "Missed the available Zorc refresh");
                var pair = f.Select(HintMsg.LinkMaterial, 2, 2, reverse ? new[] { ka, zorc } : new[] { zorc, ka });
                Require(pair.Contains(ka) && pair.Contains(zorc), "Wrong Link materials");
                foreach (var card in pair) f.Move(card, CardLocation.Grave);
                Set(zorc, "Disabled", 0); // The field-only Malice negation retired on movement.
                PlaceMuckraker(f, muck, 5);
                Is(ChooseActivation(f, muck), muck, "Missed the real revival offer");
                f.Announce(muck, 0);
                Is(f.Select(HintMsg.SpSummon, reverse ? new[] { zorc, ka } : new[] { ka, zorc }), zorc,
                    "Preferred Ka after its search was spent");
                f.Target(zorc);
                Require(f.Bot.Hand.Contains(camo) && f.Queued == 0, "Discarded before resolution");
                bool negated = outcome == "negated";
                bool lost = outcome == "target lost";
                if (lost) f.Move(zorc, CardLocation.Removed);
                f.EndChain(negated, link =>
                {
                    if (negated) return;
                    Is(f.Select(HintMsg.Discard, reverse ? new[] { camo, sentence } : new[] { sentence, camo }),
                        camo, "Muckraker missed the recyclable discard");
                    f.Move(camo, CardLocation.Grave);
                    if (!lost) f.Move(zorc, CardLocation.MonsterZone);
                });
                Require(f.Bot.Hand.Contains(sentence) && f.Bot.Hand.Contains(camo) == negated && f.Queued == 0,
                    "Wrong payment after " + outcome);
                if (!negated)
                {
                    ReturnWave(f, camo, wave);
                    f.EndChain(resolve: link => f.Move(camo, CardLocation.SpellZone));
                }
                Require(!f.Activate(muck, 0), "Offered a second revival on the same turn");
                if (!negated && !lost)
                {
                    Require(f.Activate(zorc, 2), "The fresh Zorc lost its dice effect under the Fiend lock");
                    f.EndChain(resolve: link =>
                    {
                        if (outcome == "control")
                        {
                            var foes = f.Duel.Fields[1].GetMonsters().ToArray();
                            Is(f.Select(HintMsg.OperateCard, foes), foes.Single(c => c.Attack == 2500),
                                "Zorc missed the stronger public attacker");
                            Require(f.AI.OnSelectYesNo(Desc(Zorc, 3)), "Declined the offered control change");
                        }
                        else f.Select(HintMsg.Destroy, camo, muck, zorc);
                    });
                    Require(!f.Activate(zorc, 2) && !f.AI.OnSelectYesNo(Desc(Zorc, 3)), "Zorc leaked its choice or use");
                    continue;
                }

                // Ka permits a Zombie. Isolate that target so only Muckraker's
                // resolving link can close the route after the target disappears.
                foreach (var card in f.Bot.Graveyard.Where(c => c.IsMonster()).ToList()) f.Move(card, CardLocation.Removed);
                f.Add(Ash, CardLocation.Grave, 1);
                var reborn = f.Add(Reborn, CardLocation.Hand);
                Require(f.Activate(reborn, 0) == negated, "Incorrect Fiend restriction after " + outcome);
                if (negated) f.EndChain(true);
                f.Duel.Turn += 2;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Add(Ruler, CardLocation.Grave);
                Require(f.Activate(muck, 0), "Muckraker did not refresh on the next turn");
                f.EndChain(true);
            }
        });
        Run("The Zorc refresh needs real pressure, legal materials, a fresh revival and recoverable Wave", () =>
        {
            foreach (string state in new[] { "one foe", "tie", "defense", "unknown", "Swords", "Macro", "Fissure",
                "Necrovalley", "Skill Drain", "spent revival", "spent dice", "live Zorc", "fresh search", "unused Wave",
                "no Wave", "no Camouflage", "cheaper payment", "Board", "prior Fiend", "Main 2" })
            {
                var f = DisabledZorcField(state != "fresh search", state != "unused Wave");
                var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
                var threat = f.Duel.Fields[1].GetMonsters().Single(c => c.Attack == 2500);
                if (state == "one foe" || state == "unknown")
                {
                    var small = f.Duel.Fields[1].GetMonsters().Single(c => c != threat);
                    int slot = small.Sequence;
                    f.Move(small, CardLocation.Grave);
                    if (state == "unknown")
                        f.Duel.Fields[1].MonsterZone[slot] = new ClientCard(0, CardLocation.MonsterZone, slot,
                            (int)CardPosition.FaceDownDefence) { Controller = 1 };
                }
                if (state == "tie") Set(threat, "Attack", 2200);
                if (state == "defense") threat.Position = (int)CardPosition.FaceUpDefence;
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "Macro") f.Add(30241314, CardLocation.SpellZone, 1);
                if (state == "Fissure") f.Add(81674782, CardLocation.SpellZone, 1);
                if (state == "Necrovalley")
                {
                    f.Move(f.Duel.Fields[1].SpellZone[5], CardLocation.Grave);
                    f.Add(47355498, CardLocation.SpellZone, 1, 5);
                }
                if (state == "Skill Drain") f.Add(82732705, CardLocation.SpellZone, 1);
                if (state == "spent revival")
                {
                    var first = f.Bot.ExtraDeck.First(c => c.Id == Muckraker);
                    PlaceMuckraker(f, first, 5);
                    var target = f.Add(Tour, CardLocation.Grave);
                    Require(f.Activate(first, 0), "Could not spend the previous revival");
                    f.Target(target);
                    f.EndChain(true);
                    f.Move(target, CardLocation.Removed);
                    f.Move(first, CardLocation.Removed);
                }
                if (state == "spent dice" || state == "live Zorc") Set(zorc, "Disabled", 0);
                if (state == "spent dice")
                {
                    Require(f.Activate(zorc, 2), "Could not spend the earlier dice effect");
                    f.EndChain(true);
                    Set(zorc, "Disabled", 1);
                }
                if (state == "no Wave") f.Move(f.Bot.Banished.Single(c => c.Id == Wave), CardLocation.Deck);
                if (state == "no Camouflage") f.Move(f.Bot.Hand.Single(c => c.Id == Camouflage), CardLocation.Grave);
                if (state == "cheaper payment") f.Add(Rhino, CardLocation.Hand);
                if (state == "Board") f.Add(Board, CardLocation.SpellZone);
                if (state == "prior Fiend") f.Add(Ruler, CardLocation.Grave);
                if (state == "Main 2")
                {
                    f.Duel.Phase = DuelPhase.Main2;
                    f.AI.OnNewPhase();
                }
                var choice = ZorcLinkChoice(f, false, state != "spent dice");
                Require((choice == null || choice.Id != Muckraker) && f.Queued == 0,
                    "Relied on a speculative refresh with " + state);
                if (state == "Swords" || state == "Macro" || state == "Fissure")
                    Require(choice != null && choice.Id == Phoenix, "Lost Phoenix against " + state);
            }
        });
        foreach (bool fieldOnly in new[] { false, true })
        {
            Run(fieldOnly ? "Hold Ka and Zorc when only the opposing Field Spell remains"
                : "Hold Ka and Zorc when neither offered Link is Phoenix", () =>
            {
                foreach (bool reverse in new[] { false, true })
                {
                    var f = DisabledZorcField();
                    var enemy = f.Duel.Fields[1];
                    var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                    var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
                    if (fieldOnly)
                    {
                        enemy.SpellZone[0] = null; // No unknown set in this variant.
                        f.Move(enemy.SpellZone[1], CardLocation.Grave);
                        // Without Burden, use printed ATK and a larger public attacker.
                        Set(ka, "Attack", ka.Data.Attack);
                        Set(zorc, "Attack", zorc.Data.Attack);
                        Set(enemy.GetMonsters().Single(c => c.Id == 60242223), "Attack", 3300);
                        Require(enemy.SpellZone[5] != null && enemy.GetSpellCountWithoutField() == 0,
                            "Unexpected regular backrow target");
                    }
                    var links = f.Bot.ExtraDeck.Where(c => c.Id == Muckraker || fieldOnly && c.Id == Phoenix).ToArray();
                    Require(links.Count(c => c.Id == Muckraker) == 2 && links.Any(c => c.Id == Phoenix) == fieldOnly
                        && enemy.GetMonsters().Any(c => c.IsAttack() && c.Attack > Math.Max(ka.Attack, zorc.Attack)),
                        "Lost the competing Link offers or the stronger attacker");
                    for (int i = 0; i < 2; i++)
                    {
                        var action = MuckrakerMenu(f, reverse, links, zorc);
                        var sets = f.Duel.MainPhase.SpellSetableCards;
                        Require(action.Action == MainPhaseAction.MainAction.SetSpell
                            && action.Index >= 0 && action.Index < sets.Count && f.Bot.Hand.Contains(sets[action.Index]),
                            "Linked away the attackers instead of using an offered set");
                        f.Move(sets[action.Index], CardLocation.SpellZone);
                    }
                    Require(MuckrakerMenu(f, reverse, links, zorc).Action == MainPhaseAction.MainAction.ToBattlePhase
                        && f.Bot.GetMonsters().Contains(ka) && f.Bot.GetMonsters().Contains(zorc) && f.Queued == 0,
                        "Spent the pair before the available battle");
                }
            });
        }
        Run("Phoenix still spends live Wave with Ka beside Octhros or Abomination and keeps Board progress", () =>
        {
            foreach (bool dog in new[] { false, true })
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                f.Duel.Turn = 4;
                f.Duel.Fields[1].LifePoints = 8000;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                UnknownBackrow(f);
                f.Add(dog ? 69272449 : 32061192, CardLocation.MonsterZone, 1); // White Rabbit or Dormouse
                var board = f.Add(Board, CardLocation.SpellZone);
                var ka = f.Add(Ka, CardLocation.MonsterZone);
                var partner = f.Add(dog ? Doomdog : Abomination, CardLocation.MonsterZone, 0, dog ? 1 : 5);
                ClientCard keep;
                if (dog)
                {
                    f.Add(Sanctuary, CardLocation.SpellZone);
                    keep = f.Add(LetterI, CardLocation.MonsterZone);
                    MessageMonster(keep);
                    f.Add(Judgment, CardLocation.Hand);
                }
                else
                {
                    f.Add(LetterL, CardLocation.SpellZone);
                    f.Add(LetterI, CardLocation.SpellZone);
                    keep = f.Add(Ruler, CardLocation.MonsterZone);
                    f.Add(Banishment, CardLocation.Grave);
                }
                var follow = f.Add(dog ? Camouflage : Malice, CardLocation.Hand);
                var wave = f.Add(Wave, CardLocation.Hand);
                var phoenix = ZorcLinkChoice(f, reverse);
                Require(phoenix != null && phoenix.Id == Phoenix, "Lost the live Wave route");
                var materials = f.Select(HintMsg.LinkMaterial, 2, 2,
                    reverse ? new[] { partner, ka, keep } : new[] { keep, ka, partner });
                Require(materials.Contains(ka) && materials.Contains(partner), "Spent I or the remaining Ruler");
                foreach (var card in materials) f.Move(card, CardLocation.Grave);
                f.Duel.RemoveCard(CardLocation.Extra, phoenix, 0, f.Bot.ExtraDeck.IndexOf(phoenix));
                f.Duel.AddCard(CardLocation.MonsterZone, phoenix, 0, 5, (int)CardPosition.FaceUpAttack, phoenix.RawId);
                f.AI.OnMove(phoenix, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
                f.AI.OnSpSummoning();
                f.AI.OnSpSummoned();
                Require(f.Activate(phoenix, 0), "Phoenix missed the offered removal");
                Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), wave, "Phoenix lost its Wave discard");
                f.Move(wave, CardLocation.Grave);
                f.EndChain();
                if (dog)
                {
                    f.Announce(partner, 0);
                    var spare = Card(Ka, CardLocation.Deck);
                    f.EndChain(resolve: link =>
                    {
                        Is(f.Select(HintMsg.AddToHand, Card(Ruler, CardLocation.Deck), spare), spare,
                            "Octhros missed the next Ka");
                        f.Move(spare, CardLocation.Hand);
                    });
                }
                StartWave(f, wave, ka);
                f.EndChain(resolve: link =>
                {
                    f.Move(ka, CardLocation.MonsterZone);
                    Require(f.AI.OnSelectYesNo(Desc(Wave, 2)), "Wave declined the optional removal");
                    Is(f.Select(HintMsg.Discard, f.Bot.Hand.ToArray()), follow, "Wave displaced the follow-up payment");
                    f.Move(follow, CardLocation.Grave);
                });
                Require(f.Bot.GetSpells().Contains(board) && f.Bot.GetMonsters().Contains(keep)
                    && f.Bot.GetMonsters().Contains(ka) && f.Queued == 0, "Lost a retained card after Wave");
            }
        });
    }

    private static Fixture KaFinishField(int life, bool orders = true)
    {
        var f = DisabledZorcField();
        var enemy = f.Duel.Fields[1];
        enemy.LifePoints = life;
        enemy.SpellZone[0] = null;
        f.Move(enemy.SpellZone[5], CardLocation.Grave);
        if (orders) f.Add(52503575, CardLocation.SpellZone, 1, 0); // Final Attack Orders
        var skull = f.Add(32274490, CardLocation.MonsterZone, 1); // Skull Servant
        Require(skull.Attack == 300 && enemy.GetMonsters().Single(c => c.Id == 7198399).Attack == 1600
            && enemy.GetMonsters().Single(c => c.Id == 60242223).Attack == 2500
            && enemy.GetSpells().Any(c => c.Id == 44947065)
            && f.Bot.GetMonsters().Single(c => c.Id == Ka).Attack == 2200
            && f.Bot.GetMonsters().Single(c => c.Id == Zorc).Attack == 1900, "Lost the public Burden values");
        return f;
    }

    private static void KaFinishAttack(Fixture f, bool reverse, bool offerSkull, int expected)
    {
        f.Duel.Phase = DuelPhase.BattleStart;
        f.AI.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
        var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
        var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
        foreach (var attacker in reverse ? new[] { zorc, ka } : new[] { ka, zorc })
        {
            attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        f.Duel.BattlePhase = battle;
        var command = f.AI.OnSelectBattleCmd(battle);
        Require(command.Action == BattlePhaseAction.BattleAction.Attack && command.Index == (reverse ? 1 : 0),
            "Failed to attack with Ka before the weaker Zorc");
        var offers = f.Duel.Fields[1].GetMonsters().Where(c => offerSkull || c.Id != 32274490).ToArray();
        if (reverse) Array.Reverse(offers);
        Is(f.Select(HintMsg.AttackTarget, offers), offers.Single(c => c.Id == expected),
            "Wrong attack target at " + f.Duel.Fields[1].LifePoints + " LP with Skull offered = " + offerSkull);
        Require(f.Queued == 0, "A stale selector survived the target prompt");
    }

    private static void KaBattleFinish()
    {
        Run("Ka attacks Skull Servant for 1900 and retries against the actual legal defenders", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                KaFinishAttack(KaFinishField(1875), reverse, true, 32274490);
                KaFinishAttack(KaFinishField(1875), reverse, false, 7198399);
                KaFinishAttack(KaFinishField(2000), reverse, true, 7198399);
            }
        });
        Run("The immediate Ka finish survives both sets and the last Link offer", () =>
        {
            foreach (int life in new[] { 1875, 1900 })
            foreach (bool reverse in new[] { false, true })
            {
                var f = KaFinishField(life);
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
                var skull = f.Duel.Fields[1].GetMonsters().Single(c => c.Id == 32274490);
                var links = f.Bot.ExtraDeck.Where(c => c.Id == Muckraker || c.Id == Phoenix).ToArray();
                Require(links.Any(c => c.Id == Muckraker) && links.Any(c => c.Id == Phoenix)
                    && f.Bot.Hand.Any(c => c.Id == Sentence) && f.Bot.Hand.Any(c => c.Id == Camouflage),
                    "Missing a competing Link or set");
                ka.RealPower = 117;
                skull.RealPower = 219;
                for (int i = 0; i < 2; i++)
                {
                    var action = MuckrakerMenu(f, reverse, links, zorc);
                    var sets = f.Duel.MainPhase.SpellSetableCards;
                    Require(action.Action == MainPhaseAction.MainAction.SetSpell
                        && action.Index >= 0 && action.Index < sets.Count && f.Bot.Hand.Contains(sets[action.Index]),
                        "Lost the immediate attack before set " + (i + 1));
                    f.Move(sets[action.Index], CardLocation.SpellZone);
                }
                Require(MuckrakerMenu(f, reverse, links, zorc).Action == MainPhaseAction.MainAction.ToBattlePhase
                    && f.Bot.GetMonsters().Contains(ka) && f.Bot.GetMonsters().Contains(zorc) && f.Queued == 0,
                    "Spent the pair before Ka could finish");
                Require(ka.RealPower == 117 && skull.RealPower == 219, "A finish probe changed live battle power");
                KaFinishAttack(f, reverse, true, 32274490);
            }
        });
        Run("Denied battle, blocked Ka and insufficient damage keep the productive Link", () =>
        {
            foreach (string state in new[] { "2000 LP", "one short", "no battle", "Swords", "spent Ka",
                "defending Ka", "defending Skull", "hidden defender", "less damage" })
            {
                int life = state == "2000 LP" ? 2000 : state == "one short" ? 1901 : 1875;
                var f = KaFinishField(life, state != "defending Ka" && state != "defending Skull");
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
                var enemy = f.Duel.Fields[1];
                var skull = enemy.GetMonsters().Single(c => c.Id == 32274490);
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "spent Ka") ka.Attacked = true;
                if (state == "defending Ka") ka.Position = (int)CardPosition.FaceUpDefence;
                if (state == "defending Skull") skull.Position = (int)CardPosition.FaceUpDefence;
                if (state == "hidden defender")
                    enemy.MonsterZone[skull.Sequence] = new ClientCard(0, CardLocation.MonsterZone,
                        skull.Sequence, (int)CardPosition.FaceDownDefence) { Controller = 1 };
                if (state == "less damage") Set(ka, "Attack", 2100);
                var links = f.Bot.ExtraDeck.Where(c => c.Id == Muckraker || c.Id == Phoenix).ToArray();
                var action = MuckrakerMenu(f, false, links, zorc, state != "no battle");
                int expected = state == "Swords" || state == "defending Ka" ? Phoenix : Muckraker;
                Require(action.Action == MainPhaseAction.MainAction.SpSummon && action.Index >= 0
                    && action.Index < links.Length && links[action.Index].Id == expected,
                    "Changed the existing Link choice with " + state);
            }
        });
    }

    private static void FiveMonsterRefresh()
    {
        Run("Muckraker takes Ka and disabled Zorc against five attackers and targets Zorc when offered", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                // Keep the search and use history, then populate the public field at decision 87.
                var f = DisabledZorcField();
                var enemy = f.Duel.Fields[1];
                f.Bot.LifePoints = 8000;
                enemy.LifePoints = 3800;
                enemy.Graveyard.Clear();
                Array.Clear(enemy.MonsterZone, 0, enemy.MonsterZone.Length);
                int[] ids = { 20938824, 20938824, 39138610, 68059897, 95454996 };
                int[] attacks = { 600, 600, 3300, 2300, 2300 };
                for (int i = 0; i < ids.Length; i++)
                    Set(f.Add(ids[i], CardLocation.MonsterZone, 1, i), "Attack", attacks[i]);
                enemy.SpellZone[0] = null;
                enemy.SpellZone[1] = null; // No Burden of the Mighty.
                enemy.SpellZone[3] = new ClientCard(0, CardLocation.SpellZone, 3,
                    (int)CardPosition.FaceDownDefence) { Controller = 1 };
                enemy.SpellZone[5].Position = (int)CardPosition.FaceUp;
                Require(enemy.SpellZone[5].Id == 68337209 && enemy.GetSpellCountWithoutField() == 1
                    && enemy.GetFaceupMonsters().Count(c => c.IsAttack()) == 5, "Incorrect opposing field");

                var zorc = f.Bot.GetMonsters().Single(c => c.Id == Zorc);
                var ka = f.Bot.GetMonsters().Single(c => c.Id == Ka);
                Array.Clear(f.Bot.MonsterZone, 0, f.Bot.MonsterZone.Length);
                f.Bot.MonsterZone[1] = zorc;
                zorc.Sequence = 1;
                f.Bot.MonsterZone[2] = ka;
                ka.Sequence = 2;
                Set(zorc, "Attack", 1500);
                Set(ka, "Attack", 2400);
                var mastery = f.Add(Mastery, CardLocation.Removed);
                f.Bot.Banished.Remove(mastery);
                f.Bot.Banished.Insert(0, mastery);
                f.Add(Rhino, CardLocation.Removed);
                f.Add(Charity, CardLocation.Removed);
                for (int i = 0; i < f.Bot.Banished.Count; i++)
                {
                    f.Bot.Banished[i].Sequence = i;
                    f.Bot.Banished[i].Position = (int)CardPosition.FaceUp;
                }
                Require(f.Bot.Banished.Select(c => c.Id).SequenceEqual(new[] { Mastery, Wave, Malice, Rhino, Charity })
                    && f.Bot.Hand.Select(c => c.Id).SequenceEqual(new[] { Sentence, Camouflage })
                    && f.Bot.Graveyard.Count == 0 && zorc.IsDisabled() && zorc.IsAttack() && ka.IsAttack(),
                    "Lost the empty graveyard, attack positions or available payments");

                var phoenix = f.Bot.ExtraDeck.Single(c => c.Id == Phoenix);
                var links = new[] { phoenix }.Concat(f.Bot.ExtraDeck.Where(c => c.Id == Muckraker)).ToArray();
                var choice = MuckrakerMenu(f, reverse, links, zorc);
                var offered = f.Duel.MainPhase.SpecialSummonableCards;
                Require(offered.Count == 3 && choice.Action == MainPhaseAction.MainAction.SpSummon
                    && choice.Index >= 0 && choice.Index < offered.Count && offered[choice.Index].Id == Muckraker,
                    "Missed Muckraker against the five public attackers");
                var muck = offered[choice.Index];
                var pair = f.Select(HintMsg.LinkMaterial, 2, 2, reverse ? new[] { ka, zorc } : new[] { zorc, ka });
                Require(pair.Contains(ka) && pair.Contains(zorc), "Wrong Link material instances");
                foreach (var card in pair) f.Move(card, CardLocation.Grave);
                Set(zorc, "Disabled", 0);
                PlaceMuckraker(f, muck, 5);
                Is(ChooseActivation(f, muck), muck, "Missed the offered revival");
                f.Announce(muck, 0);
                Is(f.Select(HintMsg.SpSummon, reverse ? new[] { zorc, ka } : new[] { ka, zorc }), zorc,
                    "Chose spent-search Ka over Zorc");
                Require(f.Bot.Hand.Count == 2 && f.Queued == 0, "Paid before resolving Muckraker");
            }
        });
    }

    private static Fixture OpeningRage(bool spendSearch = true, bool spendWave = true, bool spendRhino = true)
    {
        var f = new Fixture();
        f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
        f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
        f.Add(Pot, CardLocation.Grave);
        var ka = f.Add(Ka, CardLocation.Grave);
        var wave = f.Add(Wave, CardLocation.Grave);
        f.Add(Charity, CardLocation.Grave);
        if (spendWave)
        {
            StartWave(f, wave, ka);
            f.EndChain(resolve: link => f.Move(ka, CardLocation.MonsterZone));
        }
        else
        {
            f.Move(wave, CardLocation.Removed);
            f.Move(ka, CardLocation.MonsterZone);
        }
        if (spendSearch)
        {
            Require(f.Activate(ka, 1), "Could not spend the Ka search");
            f.EndChain(resolve: link =>
            {
                var camo = Card(Camouflage, CardLocation.Deck);
                Is(f.Select(HintMsg.AddToHand, camo), camo, "Ka lost Camouflage");
                f.Move(camo, CardLocation.Hand);
            });
        }
        else f.Add(Camouflage, CardLocation.Hand);
        var rhino = f.Add(Rhino, CardLocation.Grave);
        f.Add(Mastery, CardLocation.Grave);
        if (spendRhino)
        {
            Require(f.Activate(rhino, 0), "Could not spend the earlier Rhino");
            f.EndChain();
        }
        f.Add(Reborn, CardLocation.Grave);
        var guide = f.Add(Tour, CardLocation.Hand);
        Require(GuideCommand(f, false, true).Action == MainPhaseAction.MainAction.Summon, "Missed Tour Guide");
        f.Move(guide, CardLocation.MonsterZone);
        f.Move(guide, CardLocation.Grave);
        f.Add(Doomdog, CardLocation.Grave);
        var malice = f.Add(Malice, CardLocation.Grave);
        f.Move(ka, CardLocation.Grave);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == Cherubini), CardLocation.Grave);
        f.Add(Ruler, CardLocation.MonsterZone, 0, 0);
        var rage = f.Bot.ExtraDeck.Single(c => c.Id == Rage);
        PlaceMuckraker(f, rage, 5); // Same Extra Deck to EMZ callbacks for either Link.
        Require(f.Activate(malice, 1), "Malice missed the Level 8 material");
        f.EndChain(resolve: link => f.Move(malice, CardLocation.Hand));
        foreach (int id in new[] { Tour, Board, Mastery, Ka }) f.Add(id, CardLocation.Hand);
        Require(f.Bot.Graveyard.Count == 9 && f.Bot.Hand.Count == 6 && f.Queued == 0,
            "Incorrect state before the next Link offer");
        return f;
    }

    private static MainPhaseAction OpeningLinkMenu(Fixture f, bool reverse)
    {
        var main = new MainPhase { CanEndPhase = true };
        var order = new[] { LittleKnight, Abomination, Phoenix, Dharc, Muckraker };
        var links = f.Bot.ExtraDeck.Where(c => order.Contains(c.Id)
            && (c.Id != Abomination || f.Bot.GetMonsters().Any(m => m.HasType(CardType.Link))))
            .OrderBy(c => Array.IndexOf(order, c.Id)).ToArray();
        var sets = f.Bot.Hand.Where(c => c.Id == Board || c.Id == Mastery || c.Id == Camouflage || c.Id == Shield).ToArray();
        if (reverse)
        {
            Array.Reverse(links);
            Array.Reverse(sets);
        }
        foreach (var link in links)
        {
            link.ActionIndex[(int)MainPhaseAction.MainAction.SpSummon] = main.SpecialSummonableCards.Count;
            main.SpecialSummonableCards.Add(link);
        }
        foreach (var trap in sets)
        {
            trap.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
            main.SpellSetableCards.Add(trap);
        }
        main.ActivableCards.Add(f.Bot.Hand.Single(c => c.Id == Ka));
        main.ActivableDescs.Add(Desc(Ka, 0));
        main.ActivableIndexes.Add(0);
        f.Duel.MainPhase = main;
        return f.AI.OnSelectIdleCmd(main);
    }

    private static void KeepOpeningRage()
    {
        Run("Keep Rage and Ruler through Board's set and the following Link offer", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = OpeningRage();
                var ruler = f.Bot.MonsterZone[0];
                var rage = f.Bot.MonsterZone[5];
                var board = f.Bot.Hand.Single(c => c.Id == Board);
                var action = OpeningLinkMenu(f, reverse);
                var main = f.Duel.MainPhase;
                Require(main.SpecialSummonableCards.Count == 6 && main.SpecialSummonableCards.Count(c => c.Id == Muckraker) == 2
                    && action.Action == MainPhaseAction.MainAction.SetSpell && main.SpellSetableCards[action.Index] == board,
                    "Spent the live Rage pair before setting Board");
                f.Move(board, CardLocation.SpellZone);
                Require(OpeningLinkMenu(f, reverse).Action == MainPhaseAction.MainAction.ToEndPhase
                    && f.Bot.GetSpellCountWithoutField() == 1 && f.Bot.Hand.Any(c => c.Id == Camouflage)
                    && f.Bot.MonsterZone[5] == rage && f.Bot.MonsterZone[0] == ruler && f.Queued == 0,
                    "Spent the pair or occupied a reserved message zone after setting Board");

                f.Duel.Turn = 2;
                f.Duel.Player = 1;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.AI.OnSelectChain(new[] { board }, new[] { -1 }, new bool[1]) == 0, "Board failed to flip");
                board.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(board, -1);
                f.EndChain();
                f.Duel.Phase = DuelPhase.Main1;
                f.AI.OnNewPhase();
                var cyber = f.Add(70095154, CardLocation.MonsterZone, 1);
                Require(f.AI.OnSelectChain(new[] { rage }, new[] { Desc(Rage, 0) }, new bool[1]) == 0,
                    "Rage missed the opposing Special Summon");
                f.Announce(rage, 0);
                f.Target(cyber); // The script targets the only eligible opposing monster automatically.
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.Destroy, reverse ? new[] { ruler, rage } : new[] { rage, ruler }), ruler,
                        "Rage failed to destroy Ruler on resolution");
                    f.Move(ruler, CardLocation.Grave);
                    Set(cyber, "Disabled", 1);
                });
                Require(f.Activate(ruler, 1), "Destroyed Ruler did not trigger");
                f.EndChain(resolve: link =>
                {
                    f.Move(ruler, CardLocation.Hand);
                    Is(f.Select(HintMsg.Control, cyber), cyber, "Ruler missed Cyber Dragon");
                    f.Duel.RemoveCard(CardLocation.MonsterZone, cyber, 1, cyber.Sequence);
                    f.Duel.AddCard(CardLocation.MonsterZone, cyber, 0, 0, cyber.Position, cyber.RawId);
                    f.AI.OnMove(cyber, 1, (int)CardLocation.MonsterZone, 0, (int)CardLocation.MonsterZone);
                    Require(f.AI.OnSelectYesNo(Desc(Ruler, 2)), "Declined the offered half-ATK damage");
                });
                Require(f.Bot.Hand.Contains(ruler) && f.Bot.MonsterZone[0] == cyber && f.Bot.MonsterZone[5] == rage
                    && f.Bot.GetSpells().Contains(board) && f.Queued == 0, "Lost Board or the defensive exchange");
            }
        });
        Run("An unavailable Rage exchange or a productive discard keeps Muckraker available", () =>
        {
            foreach (string state in new[] { "disabled Rage", "disabled Ruler", "spent Rage", "spent recovery",
                "no Board", "Sanctuary", "live search", "unspent Wave", "hidden Wave", "no Camouflage",
                "cheaper Rhino", "Spirit recovery" })
            {
                var f = OpeningRage(state != "live search", state != "unspent Wave", state != "cheaper Rhino");
                var rage = f.Bot.MonsterZone[5];
                if (state == "disabled Rage") Set(rage, "Disabled", 1);
                if (state == "disabled Ruler") Set(f.Bot.MonsterZone[0], "Disabled", 1);
                if (state == "spent Rage" || state == "spent recovery")
                {
                    var earlier = f.Add(60242223, CardLocation.MonsterZone, 1);
                    if (state == "spent Rage")
                    {
                        Require(f.Activate(rage, 0), "Could not spend the earlier Rage activation");
                        f.Target(earlier);
                    }
                    else Require(f.Activate(f.Add(Ruler, CardLocation.Grave), 1), "Could not spend the earlier recovery");
                    f.EndChain(true);
                    f.Move(earlier, CardLocation.Removed);
                }
                if (state == "no Board") f.Move(f.Bot.Hand.Single(c => c.Id == Board), CardLocation.Deck);
                if (state == "Sanctuary") f.Add(Sanctuary, CardLocation.SpellZone);
                if (state == "hidden Wave") f.Bot.Banished.Single().Position = (int)CardPosition.FaceDownDefence;
                if (state == "no Camouflage") f.Move(f.Bot.Hand.Single(c => c.Id == Camouflage), CardLocation.Deck);
                if (state == "cheaper Rhino") f.Add(Rhino, CardLocation.Hand);
                if (state == "Spirit recovery") f.Add(Banishment, CardLocation.Grave);
                var action = OpeningLinkMenu(f, false);
                Require(action.Action == MainPhaseAction.MainAction.SpSummon
                    && f.Duel.MainPhase.SpecialSummonableCards[action.Index].Id == Muckraker,
                    "Lost the offered Muckraker with " + state);
            }
        });
        Run("Banishment beside Ruler still leads to Muckraker and a Camouflage set", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = new Fixture();
                f.Bot.LifePoints = f.Duel.Fields[1].LifePoints = 8000;
                f.Add(Pot, CardLocation.Grave);
                var zorc = f.Add(Zorc, CardLocation.Grave);
                var rhino = f.Add(Rhino, CardLocation.Grave);
                var old = f.Add(Ruler, CardLocation.Grave);
                var ruler = f.Add(Ruler, CardLocation.MonsterZone, 0, 0);
                var spirit = f.Add(Banishment, CardLocation.MonsterZone, 0, 2);
                var shield = f.Add(Shield, CardLocation.Hand);
                var ka = f.Add(Ka, CardLocation.Hand);
                var camo = f.Add(Camouflage, CardLocation.Hand);
                var action = OpeningLinkMenu(f, reverse);
                Require(action.Action == MainPhaseAction.MainAction.SpSummon, "Skipped the Banishment Link");
                var muck = f.Duel.MainPhase.SpecialSummonableCards[action.Index];
                Require(muck.Id == Muckraker, "Wrong Link beside Banishment");
                var pair = f.Select(HintMsg.LinkMaterial, 2, 2, reverse ? new[] { spirit, ruler } : new[] { ruler, spirit });
                foreach (var card in pair) f.Move(card, CardLocation.Grave);
                PlaceMuckraker(f, muck, 5);
                Is(ChooseActivation(f, ka, muck), muck, "Missed the available revival");
                f.Announce(muck, 0);
                var targets = new[] { spirit, ruler, old, rhino, zorc };
                if (reverse) Array.Reverse(targets);
                var target = f.Select(HintMsg.SpSummon, targets);
                Require(target.Id == Ruler, "Missed both offered Rulers");
                f.Target(target);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.Discard, shield, ka, camo), shield, "Lost Camouflage on the observed payment offer");
                    f.Move(shield, CardLocation.Grave);
                    f.Move(target, CardLocation.MonsterZone);
                });
                Require(f.CanSet(camo), "Missed the Camouflage set");
                f.Move(camo, CardLocation.SpellZone);
                Require(GuideCommand(f, false, false, ka).Action == MainPhaseAction.MainAction.ToEndPhase
                    && f.Bot.GetMonsters().Contains(target) && f.Bot.GetMonsters().Contains(muck)
                    && f.Bot.GetSpells().Contains(camo) && f.Queued == 0, "Lost the Banishment opening");
            }
        });
    }

    private static void ShieldForDirectAttack(bool standard)
    {
        Run("Shield flips at Battle Start and pays Tour Guide on the subsequent direct attack", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = ShieldOpening();
                f.Duel.Turn = 3;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var shield = f.Bot.SpellZone[0];
                var elf = f.Add(69140098, CardLocation.MonsterZone, 1); // Gemini Elf
                f.Add(68462976, CardLocation.SpellZone, 1, 5); // Secret Village
                var revive = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                var guide = f.Add(Tour, CardLocation.Grave);
                foreach (int id in new[] { Charity, LetterI, Judgment }) f.Add(id, CardLocation.Hand);
                var choices = new[] { shield };
                var flip = new[] { -1 };
                var optional = new bool[1];
                foreach (int timing in new[] { 2162688, 1, 2, 4 })
                {
                    f.Duel.Phase = timing == 4 ? DuelPhase.Main1 : timing == 2 ? DuelPhase.Standby : DuelPhase.Draw;
                    f.AI.OnNewPhase();
                    Require(f.AI.OnSelectChain(choices, flip, optional, timing) == -1,
                        "Exposed Shield before combat at timing " + timing);
                }
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                Require(elf.IsAttack() && elf.Attack == 1900 && f.Bot.GetMonsterCount() == 0
                    && f.AI.OnSelectChain(choices, flip, optional, 8) == 0, "Missed the opening Battle Start offer");
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(shield, -1);
                f.EndChain();
                Require(f.Queued == 0 && f.Bot.Graveyard.Contains(guide) && f.Bot.Graveyard.Contains(revive),
                    "The initial flip prematurely selected a banish cost");

                // The native host stays in BattleStart for the attack declaration.
                f.Duel.Fields[1].BattlingMonster = elf;
                f.Bot.UnderAttack = true;
                Require(f.AI.OnSelectChain(choices, new[] { Desc(Shield, 0) }, optional, 4096) == 0,
                    "The face-up Shield missed the declaration");
                Is(f.Select(HintMsg.Remove, reverse ? new[] { guide, revive } : new[] { revive, guide }), guide,
                    "Spent the Level 8 instead of Tour Guide");
                f.Move(guide, CardLocation.Removed);
                f.Announce(shield, 0);
                f.EndChain();
                Require(f.Bot.Banished.Contains(guide) && f.Bot.Graveyard.Contains(revive) && f.Queued == 0,
                    "The attack payment lost the revival target");
            }
        });
        Run("Only an exposed attack with an expendable cost opens the additional Shield window", () =>
        {
            foreach (string state in new[] { "Guide", "Dog", "Rhino", "no fuel", "only Level 8", "only Spirit",
                "wrong fuel", "no attacker", "defense", "hidden", "zero", "own body", "our turn", "Main",
                "Battle Step", "unknown timing", "no hint", "declaration", "mixed timing", "battling",
                "own chain", "Necrovalley",
                "Iron Wall", "disabled Wall", "Lancea", "Decree", "Jinzo" })
            {
                var f = ShieldOpening();
                f.Duel.Phase = state == "Main" ? DuelPhase.Main1 :
                    state == "Battle Step" ? DuelPhase.BattleStep : DuelPhase.BattleStart;
                if (state == "our turn")
                {
                    f.Duel.Player = 0;
                    f.Duel.Turn++;
                    f.AI.OnNewTurn();
                }
                f.AI.OnNewPhase();
                var shield = f.Bot.SpellZone[0];
                if (state != "no fuel")
                {
                    int cost = state == "Dog" ? Doomdog : state == "Rhino" ? Rhino : state == "only Spirit" ? Malice
                        : state == "only Level 8" ? (standard ? Ruler : Ka) : state == "wrong fuel" ? Cherubini : Tour;
                    f.Add(cost, CardLocation.Grave);
                }
                if (state == "hidden")
                    f.Duel.Fields[1].MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0,
                        (int)CardPosition.FaceDownDefence) { Controller = 1 };
                else if (state != "no attacker")
                {
                    var foe = f.Add(69140098, CardLocation.MonsterZone, 1);
                    if (state == "defense") foe.Position = (int)CardPosition.FaceUpDefence;
                    if (state == "zero") Set(foe, "Attack", 0);
                    if (state == "battling") f.Duel.Fields[1].BattlingMonster = foe;
                }
                if (state == "own body") f.Add(Rhino, CardLocation.MonsterZone);
                if (state == "own chain") f.Chain(f.Add(Shield, CardLocation.SpellZone), -1);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 1, 5);
                if (state == "Iron Wall" || state == "disabled Wall")
                    Set(f.Add(30459350, CardLocation.SpellZone, 1), "Disabled", state == "Iron Wall" ? 0 : 1);
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
                if (state == "Jinzo") f.Add(77585513, CardLocation.MonsterZone, 1);
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                int timing = state == "unknown timing" ? -1 : state == "no hint" ? 0 :
                    state == "declaration" ? 4096 : state == "mixed timing" ? 4104 : 8;
                bool early = state == "Guide" || state == "Dog" || state == "Rhino" || state == "disabled Wall";
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], timing) == (early ? 0 : -1)
                    && f.Queued == 0, "Unexpected Battle Start Shield choice with " + state);
            }
        });
    }

    private static void ShieldTrigger(bool standard)
    {
        Run("Shield answers the direct attack trigger and keeps the Level 8 for revival", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (bool spare in new[] { false, true })
            {
                var f = ShieldOpening();
                f.Duel.Turn = 3;
                f.AI.OnNewTurn();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                var shield = f.Bot.SpellZone[0];
                var elf = f.Add(69140098, CardLocation.MonsterZone, 1);
                var mystic = f.Add(15025844, CardLocation.MonsterZone, 1);
                f.Add(68462976, CardLocation.SpellZone, 1, 5);
                var revive = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                var guide = f.Add(Tour, CardLocation.Grave);
                var rhino = spare ? f.Add(Rhino, CardLocation.Grave) : null;
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], 8) == 0,
                    "Missed the opening flip against two attackers");
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(shield, -1);
                f.EndChain();
                foreach (var attacker in new[] { mystic, elf })
                {
                    f.Duel.Fields[1].BattlingMonster = attacker;
                    f.Bot.UnderAttack = true;
                    // GameBehavior maps the generic 221 and 0 trigger descriptions to -1.
                    var payment = attacker == mystic ? guide : rhino;
                    Require(f.AI.OnSelectEffectYn(shield, -1) == (payment != null),
                        "Wrong direct attack decision against " + attacker.Attack + " ATK");
                    if (payment != null)
                    {
                        var offered = f.Bot.Graveyard.ToArray();
                        if (reverse) Array.Reverse(offered);
                        Is(f.Select(HintMsg.Remove, offered), payment, "Shield lost the cheaper payment");
                        f.Move(payment, CardLocation.Removed);
                        f.Announce(shield, 0);
                        f.EndChain();
                    }
                    f.Duel.Fields[1].BattlingMonster = null;
                    f.Bot.UnderAttack = false;
                }
                Require(f.Bot.Banished.Contains(guide) && (!spare || f.Bot.Banished.Contains(rhino))
                    && f.Bot.Graveyard.Single() == revive && f.Queued == 0, "Paid the Level 8 on a later attack");
            }
        });
        Run("An unnamed Shield response needs a real direct attack and payable cost", () =>
        {
            foreach (string state in new[] { "Golem", "Dog", "no attack", "missing attacker", "unknown", "zero",
                "defense", "set Shield", "departed", "our turn", "Main", "our monster", "no cost", "only Level 8", "Iron Wall", "Decree",
                "pending chain", "other description", "ordinary chain prompt" })
            {
                var f = ShieldOpening();
                if (state == "our turn") f.Duel.Player = 0;
                f.Duel.Phase = state == "Main" ? DuelPhase.Main1 : DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                var shield = f.Bot.SpellZone[0];
                shield.Position = (int)CardPosition.FaceUpAttack;
                var foe = f.Add(state == "Golem" ? 83104731 : 69140098, CardLocation.MonsterZone, 1);
                if (state == "defense") foe.Position = (int)CardPosition.FaceUpDefence;
                if (state == "zero") Set(foe, "Attack", 0);
                if (state == "unknown")
                {
                    foe = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceUpAttack) { Controller = 1 };
                    Set(foe, "Attack", 1900);
                    f.Duel.Fields[1].MonsterZone[0] = foe;
                }
                if (state == "set Shield") shield.Position = (int)CardPosition.FaceDownDefence;
                if (state == "departed") f.Move(foe, CardLocation.Grave);
                f.Bot.UnderAttack = state != "no attack";
                if (state != "missing attacker") f.Duel.Fields[1].BattlingMonster = foe;
                if (state == "our monster") f.Bot.BattlingMonster = f.Add(Rhino, CardLocation.MonsterZone);
                if (state != "no cost")
                    f.Add(state == "only Level 8" ? (standard ? Ruler : Ka) : state == "Dog" ? Doomdog : Tour,
                        CardLocation.Grave);
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
                if (state == "pending chain") f.Chain(f.Add(Shield, CardLocation.SpellZone, 1), -1);
                bool accepted = state == "ordinary chain prompt"
                    ? f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], 4096) == 0
                    : f.AI.OnSelectEffectYn(shield, state == "other description" ? Desc(Shield, 4) : -1);
                Require(accepted == (state == "Golem" || state == "Dog") && f.Queued == 0,
                    "Unexpected unnamed Shield response with " + state);
            }
        });
        Run("Explicit Shield attack, destruction and maintenance effects retain their own rules", () =>
        {
            var f = ShieldOpening();
            f.Duel.Phase = DuelPhase.BattleStart;
            f.AI.OnNewPhase();
            var shield = f.Bot.SpellZone[0];
            shield.Position = (int)CardPosition.FaceUpAttack;
            var target = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
            f.Bot.UnderAttack = true;
            f.Duel.Fields[1].BattlingMonster = f.Add(Warwolf, CardLocation.MonsterZone, 1);
            Require(!f.AI.OnSelectEffectYn(shield, -1) && f.AI.OnSelectEffectYn(shield, Desc(Shield, 0)),
                "The generic trigger changed the explicit attack response");
            Is(f.Select(HintMsg.Remove, target), target, "Missed the sole offered named cost");
            f.Move(target, CardLocation.Removed);
            f.Announce(shield, 0);
            f.EndChain();
            f.Bot.UnderAttack = false;
            f.Duel.Fields[1].BattlingMonster = null;
            f.Duel.Phase = DuelPhase.Main2;
            f.AI.OnNewPhase();
            var guide = f.Add(Tour, CardLocation.Grave);
            f.Chain(f.Add(18144506, CardLocation.SpellZone, 1), -1);
            Require(f.AI.OnSelectEffectYn(shield, Desc(Shield, 1)), "Lost the named destruction response");
            Is(f.Select(HintMsg.Remove, guide), guide, "Missed the counter payment");
            f.Move(guide, CardLocation.Removed);
            f.Announce(shield, 1);
            f.EndChain();
            f.Duel.Phase = DuelPhase.End;
            f.AI.OnNewPhase();
            Require(f.AI.OnSelectEffectYn(shield, Desc(Shield, 2)) && f.Queued == 0, "Lost Shield maintenance");
        });
    }

    private static void ShieldLethal(bool standard)
    {
        const int golem = 83104731, elf = 69140098, mystic = 15025844;
        Run("Shield prepares for a lethal direct attack even when only a revival target remains", () =>
        {
            foreach (int lp in new[] { 3000, 2000, 3001 })
            foreach (string state in new[] { "clear", "defense", "our monster", "no cost", "Iron Wall", "Decree" })
            {
                var f = ShieldOpening();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                f.Bot.LifePoints = lp;
                var shield = f.Bot.SpellZone[0];
                var foe = f.Add(golem, CardLocation.MonsterZone, 1);
                if (state == "defense") foe.Position = (int)CardPosition.FaceUpDefence;
                if (state == "our monster") f.Add(Rhino, CardLocation.MonsterZone);
                if (state != "no cost") f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
                if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
                bool prepare = state == "clear" && lp <= 3000;
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], 8) == (prepare ? 0 : -1)
                    && f.Bot.Banished.Count == 0 && f.Queued == 0, "Incorrect opening at " + lp + " LP with " + state);
            }
        });
        Run("Shield checks the declaring attacker before spending the last revival target", () =>
        {
            foreach (bool named in new[] { false, true })
            foreach (int lp in new[] { 1900, 1400, 1901 })
            {
                var f = ShieldOpening();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                f.Bot.LifePoints = lp;
                var shield = f.Bot.SpellZone[0];
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Add(golem, CardLocation.MonsterZone, 1);
                var attacker = f.Add(elf, CardLocation.MonsterZone, 1);
                var fuel = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                f.Bot.UnderAttack = true;
                f.Duel.Fields[1].BattlingMonster = attacker;
                bool pay = named || lp <= 1900;
                Require(f.AI.OnSelectEffectYn(shield, named ? Desc(Shield, 0) : -1) == pay
                    && f.Queued == 0, "Wrong Shield declaration at " + lp + " LP, named " + named);
                if (!pay) continue;
                Is(f.Select(HintMsg.Remove, fuel), fuel, "Failed to pay the sole offered revival target");
                f.Move(fuel, CardLocation.Removed);
                f.Announce(shield, 0);
                f.EndChain();
                Require(f.Bot.Banished.Single() == fuel && f.Queued == 0, "Lost the actual attack payment");
            }
        });
        Run("Shield pays the cheaper card first and rechecks the second direct attack", () =>
        {
            foreach (bool reverse in new[] { true, false })
            foreach (int lp in new[] { 1400, 1901 })
            {
                var f = ShieldOpening();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                f.Bot.LifePoints = lp;
                var shield = f.Bot.SpellZone[0];
                var first = f.Add(mystic, CardLocation.MonsterZone, 1);
                var second = f.Add(elf, CardLocation.MonsterZone, 1);
                var fuel = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                var guide = f.Add(Tour, CardLocation.Grave);
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], 8) == 0,
                    "Missed Shield with an expendable Guide");
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(shield, -1);
                f.EndChain();
                f.Bot.UnderAttack = true;
                f.Duel.Fields[1].BattlingMonster = first;
                Require(f.AI.OnSelectEffectYn(shield, -1), "Declined Guide for the first attack");
                Is(f.Select(HintMsg.Remove, reverse ? new[] { guide, fuel } : new[] { fuel, guide }),
                    guide, "Lost the revival target too early");
                f.Move(guide, CardLocation.Removed);
                f.Announce(shield, 0);
                f.EndChain();
                f.Duel.Fields[1].BattlingMonster = second;
                Require(f.AI.OnSelectEffectYn(shield, -1) == (lp <= 1900) && f.Queued == 0,
                    "Wrong second payment at " + lp + " LP");
                if (lp <= 1900)
                {
                    Is(f.Select(HintMsg.Remove, fuel), fuel, "Reused Guide for the second attack");
                    f.Move(fuel, CardLocation.Removed);
                    f.Announce(shield, 0);
                    f.EndChain();
                }
                Require(f.Bot.Banished.Contains(guide) && f.Bot.Banished.Contains(fuel) == (lp <= 1900)
                    && f.Queued == 0, "Unexpected graveyard after two attacks");
            }
        });
        Run("An interrupted Shield setup does not authorize an unpaid or stale lethal response", () =>
        {
            foreach (string change in new[] { "lost cost", "Iron Wall", "lost ATK", "our monster", "lost attacker", "new turn" })
            {
                var f = ShieldOpening();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                f.Bot.LifePoints = 1900;
                var shield = f.Bot.SpellZone[0];
                var foe = f.Add(elf, CardLocation.MonsterZone, 1);
                var fuel = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(shield, -1);
                f.EndChain();
                if (change == "lost cost") f.Move(fuel, CardLocation.Removed);
                if (change == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
                if (change == "lost ATK") Set(foe, "Attack", 1800);
                if (change == "lost attacker") f.Move(foe, CardLocation.Grave);
                if (change == "our monster") f.Bot.BattlingMonster = f.Add(Rhino, CardLocation.MonsterZone);
                if (change == "new turn")
                {
                    f.Duel.Turn++;
                    f.Duel.Player = 0;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                }
                f.Bot.UnderAttack = true;
                f.Duel.Fields[1].BattlingMonster = foe;
                Require(!f.AI.OnSelectEffectYn(shield, -1) && f.Queued == 0, "Used stale Shield state after " + change);
            }
        });
        Run("Shield preserves revival under visible damage prevention and checks halved damage", () =>
        {
            foreach (int side in new[] { 0, 1 })
            foreach (int field in new[] { 67616300, 99795159 })
            foreach (int lp in new[] { 1500, 1501, 3000 })
            foreach (bool tied in new[] { true, false })
            {
                var f = ShieldOpening();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                f.Bot.LifePoints = lp;
                f.Duel.Fields[1].LifePoints = tied ? lp : 8000;
                f.Add(field, CardLocation.SpellZone, side, 5);
                var attacker = f.Add(golem, CardLocation.MonsterZone, 1);
                f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                var shield = f.Bot.SpellZone[0];
                bool lethal = field == 67616300 ? tied : lp <= 1500;
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], 8) == (lethal ? 0 : -1),
                    "Misread the public Field Spell at Battle Start");
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Duel.Fields[1].BattlingMonster = attacker;
                f.Bot.UnderAttack = true;
                Require(f.AI.OnSelectEffectYn(shield, -1) == lethal && f.Queued == 0,
                    "Misread direct damage at declaration");
            }
        });
    }

    private static void ShieldProtocol(bool standard)
    {
        const int protocol = 27541563, hexstia = 1508649, faker = 42790071, typhoon = 5318639;
        Run("Shield keeps the Level 8 when Protocol makes Hexstia impossible to negate", () =>
        {
            foreach (string state in new[] { "active", "absent", "set", "disabled", "ours", "higher spell" })
            {
                var f = ShieldOpening();
                f.Duel.Turn = 5;
                f.Bot.LifePoints = 6000;
                f.Duel.Fields[1].LifePoints = 4000;
                f.AI.OnNewTurn();
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                var shield = f.Bot.SpellZone[0];
                var guide = f.Add(Tour, CardLocation.Grave);
                var revive = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
                var attacker = f.Add(faker, CardLocation.MonsterZone, 1, 1);
                var hex = f.Add(hexstia, CardLocation.MonsterZone, 1, 5);
                Set(hex, "Attack", 2700);
                if (state == "set") UnknownBackrow(f);
                else if (state != "absent")
                {
                    var trap = f.Add(protocol, CardLocation.SpellZone, state == "ours" ? 0 : 1, 3);
                    if (state == "disabled") Set(trap, "Disabled", 1);
                }
                var board = state == "higher spell" ? f.Add(Board, CardLocation.SpellZone) : null;
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { 0 }, new bool[1], 8) == 0,
                    "Lost the Battle Start flip with " + state);
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(shield, 0);
                f.EndChain();
                f.Bot.UnderAttack = true;
                f.Duel.Fields[1].BattlingMonster = attacker;
                Require(f.AI.OnSelectEffectYn(shield, -1), "Lost the offered direct attack response");
                f.Announce(shield, 0);
                Is(f.Select(HintMsg.Remove, revive, guide), guide, "Shield lost the cheap attack payment");
                f.Move(guide, CardLocation.Removed);
                f.Move(attacker, CardLocation.Grave);
                Set(hex, "Attack", 1500);
                f.Announce(hex, 0);
                if (board != null)
                {
                    // A distinct higher destruction link can still be stopped.
                    f.AppendChain(f.Add(typhoon, CardLocation.SpellZone, 1), 0);
                    f.Target(board);
                }
                int reply = f.AI.OnSelectChain(new[] { shield }, new[] { Desc(Shield, 1) }, new bool[1], 0);
                Require(reply == (state == "active" ? -1 : 0) && f.Queued == 0,
                    "Wrong destruction counter with Protocol " + state);
                Require(f.Bot.Banished.Single() == guide && f.Bot.Graveyard.Single() == revive,
                    "Changed a payment before the actual removal prompt");
                if (reply == 0)
                {
                    f.Announce(shield, 1);
                    Is(f.Select(HintMsg.Remove, revive), revive, "Lost the payable counter with " + state);
                }
            }
        });
        Run("Protocol protects neither unrelated removal nor a Hexstia chain after it leaves", () =>
        {
            var f = ShieldOpening();
            var shield = f.Bot.SpellZone[0];
            shield.Position = (int)CardPosition.FaceUpAttack;
            var trap = f.Add(protocol, CardLocation.SpellZone, 1, 3);
            var hex = f.Add(hexstia, CardLocation.MonsterZone, 1, 5);
            var guide = f.Add(Tour, CardLocation.Grave);
            var revive = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
            // Decline one protected chain. A new chain should still be payable.
            var first = f.Add(Board, CardLocation.SpellZone);
            var linked = f.Add(faker, CardLocation.MonsterZone, 1, 1);
            f.Chain(first, 0);
            f.Move(linked, CardLocation.Grave);
            f.Announce(hex, 0);
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { Desc(Shield, 1) }, new bool[1]) == -1
                && f.Queued == 0, "Paid for a protected negate above Board");
            f.EndChain(resolve: link =>
            {
                if (link != 2) return;
                f.Duel.NegatedChainIndexList.Add(1);
                f.Move(first, CardLocation.Grave);
            });
            f.Duel.Phase = DuelPhase.Main1;
            f.AI.OnNewPhase();
            var duster = f.Add(18144506, CardLocation.SpellZone, 1);
            f.Chain(duster, 0);
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { Desc(Shield, 1) }, new bool[1]) == 0,
                "Protocol blocked an unrelated Harpie's Feather Duster counter");
            f.Announce(shield, 1);
            Is(f.Select(HintMsg.Remove, guide, revive), guide, "Lost payment for unrelated removal");
            f.Move(guide, CardLocation.Removed);
            f.EndChain(resolve: link =>
            {
                if (link == 2) f.Duel.NegatedChainIndexList.Add(1);
            });
            f.Move(duster, CardLocation.Grave);
            f.Duel.Turn++;
            f.Duel.Player = 0;
            f.Duel.Phase = DuelPhase.Draw;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            var spoof = f.Add(53936268, CardLocation.SpellZone, 1, 4);
            f.Chain(spoof, Desc(spoof.Id, 0));
            f.Move(trap, CardLocation.Deck);
            f.EndChain();
            var material = f.Add(faker, CardLocation.MonsterZone, 1, 1);
            f.Chain(f.Add(Board, CardLocation.SpellZone), 0);
            f.Move(material, CardLocation.Grave);
            f.Announce(hex, 0);
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { Desc(Shield, 1) }, new bool[1]) == 0
                && f.Queued == 0, "Applied departed Protocol or a stale turn limit to a fresh chain");
            f.Announce(shield, 1);
            Is(f.Select(HintMsg.Remove, revive), revive, "Lost the remaining unprotected payment");
        });
        Run("A Protocol flip still on the same chain cannot protect Hexstia yet", () =>
        {
            var f = ShieldOpening();
            var shield = f.Bot.SpellZone[0];
            shield.Position = (int)CardPosition.FaceUpAttack;
            var revive = f.Add(standard ? Ruler : Ka, CardLocation.Grave);
            var hex = f.Add(hexstia, CardLocation.MonsterZone, 1, 5);
            var material = f.Add(faker, CardLocation.MonsterZone, 1, 1);
            f.Chain(f.Add(protocol, CardLocation.SpellZone, 1, 3), Desc(protocol, 0));
            f.AppendChain(f.Add(Board, CardLocation.SpellZone), 0);
            f.Move(material, CardLocation.Grave);
            f.Announce(hex, 0);
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { Desc(Shield, 1) }, new bool[1]) == 0
                && f.Queued == 0, "Credited unresolved Protocol with continuous protection");
            f.Announce(shield, 1);
            Is(f.Select(HintMsg.Remove, revive), revive, "Lost the payment before Protocol resolved");
        });
        Run("An independent resolved Protocol protects Hexstia during another Protocol flip", () =>
        {
            var f = ShieldOpening();
            var shield = f.Bot.SpellZone[0];
            shield.Position = (int)CardPosition.FaceUpAttack;
            f.Add(standard ? Ruler : Ka, CardLocation.Grave);
            var hex = f.Add(hexstia, CardLocation.MonsterZone, 1, 5);
            var linked = f.Add(faker, CardLocation.MonsterZone, 1, 1);
            f.Add(protocol, CardLocation.SpellZone, 1, 2);
            f.Chain(f.Add(protocol, CardLocation.SpellZone, 1, 3), Desc(protocol, 0));
            f.AppendChain(f.Add(Board, CardLocation.SpellZone), 0);
            f.Move(linked, CardLocation.Grave);
            f.Announce(hex, 0);
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { Desc(Shield, 1) }, new bool[1]) == -1
                && f.Queued == 0, "Ignored an already resolved Protocol");
        });
    }

    private static Fixture LastShieldWindow(string state)
    {
        var f = new Fixture();
        var board = f.Add(Board, CardLocation.SpellZone, 0, 2);
        int[] letters = { LetterI, LetterN, LetterA };
        int[] slots = { 0, 4, 1 };
        f.Duel.Player = 1;
        f.Duel.Phase = DuelPhase.End;
        for (int i = 0; i < (state == "early" ? 2 : 3); i++)
        {
            f.Duel.Turn = 5 + 2 * i;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            if (i == 2 && state == "Sentence placed A")
            {
                var sentence = f.Add(Sentence, CardLocation.SpellZone, 0, 3);
                f.Chain(sentence, Desc(Sentence, 1));
                f.Move(sentence, CardLocation.Grave);
            }
            else f.Chain(board, -1);
            f.EndChain(resolve: link =>
            {
                var placed = f.Add(letters[i], CardLocation.SpellZone, 0, slots[i]);
                f.AI.OnMove(placed, 0, (int)(i == 0 ? CardLocation.Hand : CardLocation.Deck), 0,
                    (int)CardLocation.SpellZone);
            });
        }
        f.Duel.Turn = state == "early" ? 8 : 10;
        f.Duel.Player = 0;
        f.Duel.Phase = DuelPhase.Main1;
        f.Bot.LifePoints = state == "calm" ? 2500 : 1000;
        f.Duel.Fields[1].LifePoints = 8000;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        if (state != "no cost") f.Add(Necrofear, CardLocation.Grave);
        if (state == "grave") f.Add(LetterL, CardLocation.Grave);
        if (state == "removed") f.Add(LetterL, CardLocation.Removed);
        if (state == "disabled Board") Set(board, "Disabled", 1);
        if (state == "our monster") f.Add(Tour, CardLocation.MonsterZone);
        f.Add(41999284, CardLocation.MonsterZone, 1, 5); // Linkuriboh
        if (state != "no lethal") f.Add(1508649, CardLocation.MonsterZone, 1, 1); // Altergeist Hexstia
        f.Add(53936268, CardLocation.SpellZone, 1, 1); // Personal Spoofing
        f.Add(68462976, CardLocation.SpellZone, 1, 5); // Secret Village
        if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone, 1);
        if (state == "Decree") f.Add(51452091, CardLocation.SpellZone, 1);
        foreach (int id in new[] { Shield, Sanctuary, Judgment, Charity, Charity, Charity,
            state == "hand" ? LetterL : Sanctuary }) f.Add(id, CardLocation.Hand);
        return f;
    }

    private static void ShieldForLastMessage()
    {
        Run("Shield protects a due fourth Message from lethal pressure on an empty monster field", () =>
        {
            foreach (bool reverse in new[] { true, false })
            foreach (bool attack in new[] { false, true })
            foreach (string state in new[] { "deck", "hand" })
            {
                var f = LastShieldWindow(state);
                var main = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
                var sets = f.Bot.Hand.Where(c => c.Id != LetterL);
                foreach (var card in reverse ? sets.Reverse() : sets)
                {
                    card.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
                    main.SpellSetableCards.Add(card);
                }
                f.Duel.MainPhase = main;
                var action = f.AI.OnSelectIdleCmd(main);
                var shield = f.Bot.Hand.Single(c => c.Id == Shield);
                Require(action.Action == MainPhaseAction.MainAction.SetSpell
                    && main.SpellSetableCards[action.Index] == shield && f.Queued == 0,
                    "Missed the sole payable Shield with L in " + state);
                f.Move(shield, CardLocation.SpellZone);
                Require(f.Bot.SpellZone[3] == shield && f.Bot.SpellZone[2].Id == Board
                    && f.Bot.SpellZone[0].Id == LetterI && f.Bot.SpellZone[4].Id == LetterN
                    && f.Bot.SpellZone[1].Id == LetterA, "The set displaced a Board piece");
                f.Duel.Turn++;
                f.Duel.Player = 1;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { -1 }, new bool[1], 1) == 0
                    && f.Bot.Banished.Count == 0 && f.Queued == 0, "Failed to expose Shield before a possible pass");
                ResolveLastShield(f, shield, attack, reverse);
            }
        });
        Run("Maintenance before Board preserves the final slot in both forced orders", () =>
        {
            foreach (bool reverse in new[] { true, false })
            {
                var f = LastShieldWindow("deck");
                var shield = f.Bot.Hand.Single(c => c.Id == Shield);
                f.Move(shield, CardLocation.SpellZone);
                f.Duel.Turn++;
                f.Duel.Player = 1;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                ResolveLastShield(f, shield, false, reverse);
            }
        });
        Run("An offered Sentence that can send itself has priority over borrowing the final zone", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (bool macro in new[] { false, true })
            foreach (string state in new[] { "deck", "hand" })
            {
                var f = LastShieldWindow(state);
                f.Move(f.Bot.Hand.Last(c => c.Id == Sanctuary), CardLocation.Deck);
                var sentence = f.Add(Sentence, CardLocation.Hand);
                var shield = f.Bot.Hand.Single(c => c.Id == Shield);
                if (macro) f.Add(30241314, CardLocation.SpellZone, 1, 0);
                var main = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
                var sets = f.Bot.Hand.Where(c => c.Id != LetterL);
                foreach (var card in reverse ? sets.Reverse() : sets)
                {
                    card.ActionIndex[(int)MainPhaseAction.MainAction.SetSpell] = main.SpellSetableCards.Count;
                    main.SpellSetableCards.Add(card);
                }
                f.Duel.MainPhase = main;
                var action = f.AI.OnSelectIdleCmd(main);
                Require(action.Action == MainPhaseAction.MainAction.SetSpell && f.Queued == 0
                    && main.SpellSetableCards[action.Index] == (macro ? shield : sentence),
                    macro ? "Sentence cannot pay through Macro Cosmos" : "Shield displaced the faster Sentence finish");
            }
        });
        Run("Shield preserves the Message zones without a live, payable final rescue", () =>
        {
            foreach (string state in new[] { "early", "Sentence placed A", "grave", "removed", "disabled Board",
                "calm", "our monster", "no lethal", "no cost", "Iron Wall", "Decree" })
            {
                var f = LastShieldWindow(state);
                Require(!f.CanSet(f.Bot.Hand.Single(c => c.Id == Shield))
                    && !f.CanSet(f.Bot.Hand.Single(c => c.Id == Judgment)) && f.Queued == 0,
                    "Borrowed a Message zone under " + state);
            }
        });
    }

    private static void ResolveLastShield(Fixture f, ClientCard shield, bool attack, bool reverse)
    {
        // Continue after taking the offered bare flip on the opponent's Draw Phase.
        shield.Position = (int)CardPosition.FaceUpAttack;
        f.Chain(shield, 0);
        f.EndChain();
        var board = f.Bot.SpellZone[2];
        var fuel = f.Bot.Graveyard.Single(c => c.Id == Necrofear);
        if (attack)
        {
            f.Duel.Phase = DuelPhase.BattleStart;
            f.AI.OnNewPhase();
            f.Bot.UnderAttack = true;
            f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[5];
            Require(!f.AI.OnSelectEffectYn(shield, -1) && f.Queued == 0,
                "Spent the sole revival target against Linkuriboh before the lethal hit");
            f.Bot.LifePoints -= 300;
            f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[1];
            Require(f.AI.OnSelectEffectYn(shield, -1), "Missed the lethal Hexstia attack");
            f.Announce(shield, 0);
            Is(f.Select(HintMsg.Remove, fuel), fuel, "Lost the actual Hexstia payment");
            f.Move(fuel, CardLocation.Removed);
            f.EndChain();
            f.Bot.UnderAttack = false;
            f.Duel.Fields[1].BattlingMonster = null;
        }
        f.Duel.Phase = DuelPhase.End;
        f.AI.OnNewPhase();
        var pair = reverse ? new[] { shield, board } : new[] { board, shield };
        var effects = pair.Select(c => c == shield ? Desc(Shield, 2) : Desc(Board, 0)).ToArray();
        int picked = f.AI.OnSelectChain(pair, effects, new[] { true, true }, 32);
        Require(picked == (reverse ? 0 : 1) && f.Queued == 0, "Board resolved into a full row before Shield left");
        f.Announce(shield, 2);
        f.EndChain(resolve: link => f.Move(shield, CardLocation.Grave));
        Require(f.Bot.SpellZone[3] == null && f.Bot.Banished.Contains(fuel) == attack
            && f.Bot.Graveyard.Contains(fuel) != attack, "Maintenance spent fuel or kept the last zone");
        Require(f.AI.OnSelectChain(new[] { board }, new[] { Desc(Board, 0) }, new[] { true }, 32) == 0,
            "Missed the subsequent mandatory Board offer");
        f.Announce(board, 0);
        f.EndChain(resolve: link =>
        {
            var letter = f.Bot.Hand.SingleOrDefault(c => c.Id == LetterL) ?? Card(LetterL, CardLocation.Deck);
            Is(f.Select(Desc(Board, 1), letter), letter, "Lost the actual L offer");
            if (letter.Location == CardLocation.Hand)
            {
                f.Move(letter, CardLocation.SpellZone);
                letter.Position = (int)CardPosition.FaceUpAttack;
            }
            else
            {
                var placed = f.Add(LetterL, CardLocation.SpellZone);
                f.AI.OnMove(placed, 0, (int)CardLocation.Deck, 0, (int)CardLocation.SpellZone);
            }
        });
        Require(f.Bot.SpellZone.Take(5).All(c => c != null && c.IsFaceup())
            && f.Bot.SpellZone.Take(5).Select(c => c.Id).SequenceEqual(new[] { LetterI, LetterA, Board, LetterL, LetterN })
            && f.Queued == 0, "The fourth natural letter did not complete the row");
    }

    private static void ShieldForCombinedPressure()
    {
        Run("Two exposed attacks can end the duel before the fourth natural Message", () =>
        {
            foreach (int lp in new[] { 1600, 1800 })
            foreach (bool attack in new[] { false, true })
            foreach (bool reverse in new[] { false, true })
            {
                var f = LastShieldWindow(reverse ? "hand" : "deck");
                f.Bot.LifePoints = lp;
                var shield = f.Bot.Hand.Single(c => c.Id == Shield);
                Require(f.CanSet(shield) && f.Queued == 0, "Missed the final Shield at " + lp + " LP");
                f.Move(shield, CardLocation.SpellZone);
                Require(f.Bot.SpellZone[3] == shield, "Shield displaced a Board piece");
                f.Duel.Turn++;
                f.Duel.Player = 1;
                f.Duel.Phase = DuelPhase.Draw;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { 0 }, new bool[1], 2162688) == 0
                    && f.Queued == 0, "Missed the bare flip before a possible pass");
                ResolveLastShield(f, shield, attack, reverse);
                Require(f.Bot.LifePoints == lp - (attack ? 300 : 0), "Misread the remaining LP");
            }
        });
        Run("The same final Shield can pay for Linkuriboh when Hexstia attacks first", () =>
        {
            var f = LastShieldWindow("deck");
            f.Bot.LifePoints = 1600;
            var shield = f.Bot.Hand.Single(c => c.Id == Shield);
            Require(f.CanSet(shield), "Could not set the payable Shield");
            f.Move(shield, CardLocation.SpellZone);
            f.Duel.Turn++;
            f.Duel.Player = 1;
            f.Duel.Phase = DuelPhase.Draw;
            f.AI.OnNewTurn();
            f.AI.OnNewPhase();
            Require(f.AI.OnSelectChain(new[] { shield }, new[] { 0 }, new bool[1], 2162688) == 0,
                "Missed the offered flip");
            shield.Position = (int)CardPosition.FaceUpAttack;
            f.Chain(shield, 0);
            f.EndChain();
            f.Duel.Phase = DuelPhase.BattleStart;
            f.AI.OnNewPhase();
            f.Bot.UnderAttack = true;
            f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[1];
            Require(!f.AI.OnSelectEffectYn(shield, -1) && f.Queued == 0, "Spent the sole cost on a nonlethal hit");
            f.Bot.LifePoints -= 1500;
            f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[5];
            Require(f.AI.OnSelectEffectYn(shield, -1), "Missed Linkuriboh at 100 LP");
            f.Announce(shield, 0);
            var fuel = f.Bot.Graveyard.Single(c => c.Id == Necrofear);
            Is(f.Select(HintMsg.Remove, fuel), fuel, "Missed the sole offered payment");
            f.Move(fuel, CardLocation.Removed);
            f.EndChain();
            Require(f.Bot.Banished.Single() == fuel && f.Queued == 0, "A stale payment survived the second attack");
        });
        Run("Public damage prevention and attack limits preserve the last Message slot", () =>
        {
            const int chicken = 67616300, mansion = 99795159, door = 30606547, messenger = 44656491;
            foreach (string state in new[] { "near", "Chicken", "Chicken tie", "Mansion", "Door", "Messenger",
                "defender", "no lethal", "no cost", "Iron Wall", "Decree", "grave", "Sentence placed A",
                "disabled Chicken", "disabled Mansion", "disabled Door", "disabled Messenger", "masked" })
            {
                var f = LastShieldWindow(state);
                f.Bot.LifePoints = state == "near" ? 1801 : 1600;
                if (state == "Chicken tie") f.Duel.Fields[1].LifePoints = 1600;
                bool disabled = state.StartsWith("disabled ");
                if (state.Contains("Chicken") || state.Contains("Mansion"))
                {
                    f.Move(f.Duel.Fields[1].SpellZone[5], CardLocation.Grave);
                    var field = f.Add(state.Contains("Chicken") ? chicken : mansion, CardLocation.SpellZone, 1, 5);
                    if (disabled) Set(field, "Disabled", 1);
                }
                if (state.Contains("Door") || state.Contains("Messenger"))
                {
                    var limit = f.Add(state.Contains("Door") ? door : messenger, CardLocation.SpellZone, 1, 3);
                    if (disabled) Set(limit, "Disabled", 1);
                }
                if (state == "masked") UnknownBackrow(f);
                if (state == "defender")
                {
                    f.Move(f.Duel.Fields[1].MonsterZone[1], CardLocation.Grave);
                    f.Add(Warwolf, CardLocation.MonsterZone, 1, 1).Position = (int)CardPosition.FaceUpDefence;
                }
                // The opponent can decline Messenger's next upkeep before attacking.
                bool take = disabled || state == "masked" || state == "Messenger";
                Require(f.CanSet(f.Bot.Hand.Single(c => c.Id == Shield)) == take && f.Queued == 0,
                    "Wrong combined damage estimate under " + state);
                Require(!f.CanSet(f.Bot.Hand.Single(c => c.Id == Judgment)), "Judgment occupied the final slot");
            }
        });
    }

    private static Fixture GuideShieldWindow(int lp, string state, int spare = 0)
    {
        const int door = 30606547, messenger = 44656491;
        var f = new Fixture();
        f.Duel.Turn = 3;
        f.Duel.Player = 1;
        f.Duel.Phase = DuelPhase.BattleStart;
        f.Bot.LifePoints = lp;
        f.Duel.Fields[1].LifePoints = lp == 8000 ? 8000 : 5500;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        if (spare == 0) f.Add(Necrofear, CardLocation.Hand);
        foreach (int id in new[] { Charity, LetterI, Judgment }) f.Add(id, CardLocation.Hand);
        var shield = f.Add(Shield, CardLocation.SpellZone, 0, 2);
        shield.Position = (int)CardPosition.FaceDownDefence;
        if (spare != 0) f.Add(spare, CardLocation.Grave);
        f.Add(Tour, CardLocation.Grave);
        f.Add(15025844, CardLocation.MonsterZone, 1, 1); // Mystical Elf
        if (state != "alone")
        {
            var next = f.Add(69140098, CardLocation.MonsterZone, 1, 2); // Gemini Elf
            if (state == "defense") next.Position = (int)CardPosition.FaceUpDefence;
        }
        f.Add(state == "Mansion" ? 99795159 : 68462976, CardLocation.SpellZone, 1, 5);
        if (state == "masked") UnknownBackrow(f);
        if (state.Contains("Door") || state.Contains("Messenger"))
        {
            var limit = f.Add(state.Contains("Door") ? door : messenger, CardLocation.SpellZone, 1, 3);
            if (state.StartsWith("disabled ")) Set(limit, "Disabled", 1);
        }
        Require(f.AI.OnSelectChain(new[] { shield }, new[] { 0 }, new bool[1], 8) == 0
            && f.Queued == 0, "Missed the bare Battle Start flip in " + state);
        shield.Position = (int)CardPosition.FaceUpAttack;
        f.Chain(shield, 0);
        f.EndChain();
        return f;
    }

    private static void ShieldWithOneGuide(bool standard)
    {
        Run("Shield holds the sole Guide for an exposed second attacker that can already end the duel", () =>
        {
            foreach (int lp in new[] { 801, 1400, 1900 })
            foreach (bool largeFirst in new[] { false, true })
            {
                var f = GuideShieldWindow(lp, "clear");
                var shield = f.Bot.SpellZone[2];
                var guide = f.Bot.Graveyard.Single();
                f.Bot.UnderAttack = true;
                if (!largeFirst)
                {
                    f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[1];
                    Require(!f.AI.OnSelectEffectYn(shield, -1) && f.Queued == 0
                        && f.Bot.Graveyard.Single() == guide && f.Bot.Banished.Count == 0,
                        "Spent the sole Guide against 800 before an exposed 1900 at " + lp + " LP");
                    f.Bot.LifePoints -= 800;
                }
                f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[2];
                Require(f.AI.OnSelectEffectYn(shield, -1) && f.Queued == 0, "Missed the lethal Gemini Elf declaration");
                f.Announce(shield, 0);
                Is(f.Select(HintMsg.Remove, guide), guide, "Lost the actual single Guide offer");
                f.Move(guide, CardLocation.Removed);
                f.EndChain();
                Require(f.Bot.Banished.Single() == guide && f.Bot.Graveyard.Count == 0 && f.Queued == 0,
                    "Retained an unavailable second payment");
            }
        });
        Run("Shield respects actual LP boundaries and public limits on the next attacker", () =>
        {
            foreach (int lp in new[] { 600, 800, 1400, 1901, 8000 })
            foreach (string state in new[] { "clear", "defense", "alone", "Door", "Messenger", "Mansion",
                "disabled Door", "disabled Messenger", "masked" })
            {
                if (state == "Mansion" && lp <= 800) continue;
                var f = GuideShieldWindow(lp, state);
                var shield = f.Bot.SpellZone[2];
                f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[1];
                f.Bot.UnderAttack = true;
                bool hold = lp == 1400 && (state == "clear" || state == "masked" || state.StartsWith("disabled "));
                Require(f.AI.OnSelectEffectYn(shield, -1) == !hold && f.Queued == 0,
                    "Wrong 800 response under " + state + " at " + lp + " LP");
            }
        });
        Run("After stopping a lethal hit, use the other cheap cost against the remaining attacker", () =>
        {
            var f = GuideShieldWindow(1400, "clear", Doomdog);
            var shield = f.Bot.SpellZone[2];
            var first = f.Bot.Graveyard.First();
            var second = f.Bot.Graveyard.Last();
            f.Bot.UnderAttack = true;
            f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[2];
            Require(f.AI.OnSelectEffectYn(shield, -1), "Missed the first lethal attack");
            f.Announce(shield, 0);
            Is(f.Select(HintMsg.Remove, first, second), first, "Did not pay the first cost");
            f.Move(first, CardLocation.Removed);
            f.EndChain();
            f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[1];
            Require(f.AI.OnSelectEffectYn(shield, -1), "Saved a payment for the attacker already stopped");
            f.Announce(shield, 0);
            Is(f.Select(HintMsg.Remove, second), second, "Lost the remaining cost");
            f.Move(second, CardLocation.Removed);
            f.EndChain();
            Require(f.Bot.Graveyard.Count == 0 && f.Queued == 0, "A removed cost survived");
        });
        Run("A spare Level 8 still protects the second declaration after Shield spends Guide first", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = GuideShieldWindow(1400, "clear", standard ? Ruler : Ka);
                var shield = f.Bot.SpellZone[2];
                var guide = f.Bot.Graveyard.Single(c => c.Id == Tour);
                var spare = f.Bot.Graveyard.Single(c => c != guide);
                f.Bot.UnderAttack = true;
                f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[1];
                Require(f.AI.OnSelectEffectYn(shield, -1), "Saved Guide despite a second actual cost");
                f.Announce(shield, 0);
                Is(f.Select(HintMsg.Remove, reverse ? spare : guide, reverse ? guide : spare), guide,
                    "Spent the revival target first");
                f.Move(guide, CardLocation.Removed);
                f.EndChain();
                f.Duel.Fields[1].BattlingMonster = f.Duel.Fields[1].MonsterZone[2];
                Require(f.AI.OnSelectEffectYn(shield, -1), "Missed the lethal second declaration");
                f.Announce(shield, 0);
                Is(f.Select(HintMsg.Remove, spare), spare, "Did not recheck the second offered cost");
                f.Move(spare, CardLocation.Removed);
                f.EndChain();
                Require(f.Bot.Graveyard.Count == 0 && f.Bot.Banished.Count == 2 && f.Queued == 0,
                    "Reused a paid cost");
            }
        });
    }

    private static void ShieldGuidePublicLimits()
    {
        const int bind = 85742772, mask = 56948373;
        Run("Shield checks the second attacker's current level and actual equip relation", () =>
        {
            foreach (string state in new[] { "clear", "Bind", "disabled Bind", "Bind level three",
                "Mask", "disabled Mask", "other Mask" })
            {
                var f = new Fixture();
                f.Duel.Turn = 3;
                f.Duel.Player = 1;
                f.Duel.Phase = DuelPhase.BattleStart;
                f.Bot.LifePoints = 1400;
                f.Duel.Fields[1].LifePoints = 5500;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var guide = f.Add(Tour, CardLocation.Grave);
                var shield = f.Add(Shield, CardLocation.SpellZone, 0, 2);
                shield.Position = (int)CardPosition.FaceDownDefence;
                var small = f.Add(3573512, CardLocation.MonsterZone, 1, 1); // Swordsman of Landstar
                bool low = state == "Bind level three";
                var large = f.Add(low ? 23635815 : 69140098, CardLocation.MonsterZone, 1, 2);
                if (!low) f.Add(68462976, CardLocation.SpellZone, 1, 5);
                if (state != "clear")
                {
                    bool equip = state.Contains("Mask");
                    var limiter = f.Add(equip ? mask : bind, CardLocation.SpellZone, 1, 3);
                    if (state.StartsWith("disabled ")) Set(limiter, "Disabled", 1);
                    if (state == "other Mask")
                    {
                        var other = f.Add(Warwolf, CardLocation.MonsterZone, 1, 4);
                        other.Position = (int)CardPosition.FaceUpDefence;
                        limiter.SetEquipTarget(other);
                    }
                    else if (equip) limiter.SetEquipTarget(large);
                }
                Require(f.AI.OnSelectChain(new[] { shield }, new[] { 0 }, new bool[1], 8) == 0,
                    "Missed the available Battle Start flip");
                shield.Position = (int)CardPosition.FaceUpAttack;
                f.Chain(shield, 0);
                f.EndChain();
                f.Bot.UnderAttack = true;
                f.Duel.Fields[1].BattlingMonster = small;
                bool blocked = state == "Bind" || state == "Mask";
                Require(f.AI.OnSelectEffectYn(shield, -1) == blocked && f.Queued == 0,
                    "Wrong 500 response under " + state);
                if (!blocked)
                {
                    f.Bot.LifePoints -= 500;
                    f.Duel.Fields[1].BattlingMonster = large;
                    Require(f.AI.OnSelectEffectYn(shield, -1), "Missed the payable second attack under " + state);
                }
                f.Announce(shield, 0);
                Is(f.Select(HintMsg.Remove, guide), guide, "Lost the sole Guide cost");
                f.Move(guide, CardLocation.Removed);
                f.EndChain();
                Require(f.Bot.Banished.Single() == guide && f.Queued == 0, "Invalid payment under " + state);
            }
        });
    }

    // Main list only. The masked Set occupies S4 throughout the searches.
    private static Fixture NecrofearPairField(bool afterKa)
    {
        var f = CharityField();
        f.Bot.LifePoints = 8000;
        f.Duel.Fields[1].SpellZone[4] = new ClientCard(0, CardLocation.SpellZone, 4,
            (int)CardPosition.FaceDownDefence) { Controller = 1 };
        f.Add(90249149, CardLocation.MonsterZone, 0, 0); // Ruler overframe
        f.Add(Board, CardLocation.Hand);
        f.Add(LetterL, CardLocation.Hand);
        f.Add(Wave, CardLocation.Removed);
        foreach (int id in new[] { Charity, Charity, Charity, Pot, Pot, Mastery, Mastery, Reborn, Camouflage, Ruler, Ka })
            f.Add(id, CardLocation.Grave);
        f.Add(Malice, afterKa ? CardLocation.Hand : CardLocation.Grave);
        f.Add(Doomdog, afterKa ? CardLocation.Grave : CardLocation.Hand);
        if (afterKa)
        {
            f.Add(Ka, CardLocation.MonsterZone, 0, 2);
            f.Add(Shield, CardLocation.Grave);
            f.Add(Zorc, CardLocation.Grave);
        }
        else f.Add(Ka, CardLocation.Hand);
        return f;
    }

    private static void NecrofearPair()
    {
        Run("Resolving Zorc retains Dog and Ka and takes original Necrofear for the open attack", () =>
        {
            foreach (bool reverse in new[] { false, true })
            {
                var f = NecrofearPairField(false);
                var zorc = f.Add(Zorc, CardLocation.Hand);
                var shield = f.Add(Shield, CardLocation.Hand);
                Require(f.Activate(zorc, 0), "Zorc declined the live hand search");
                var costs = f.Bot.Hand.Where(c => c != zorc).ToArray();
                if (reverse) Array.Reverse(costs);
                Is(f.Select(HintMsg.Discard, costs), shield, "Spent a required starter or Board piece");
                f.Move(zorc, CardLocation.Grave);
                f.Move(shield, CardLocation.Grave);
                f.EndChain(resolve: link =>
                {
                    var original = Card(Necrofear, CardLocation.Deck);
                    var options = new[] { Card(Zorc, CardLocation.Deck), original, Card(Curse, CardLocation.Deck) };
                    if (reverse) Array.Reverse(options);
                    Is(f.Select(HintMsg.AddToHand, options), original, "Searched a second Zorc instead of original Necrofear");
                });
                Require(f.Queued == 0, "Zorc left a selector");
            }
        });
        Run("Zorc keeps its ordinary search outside a payable battle finish", () =>
        {
            foreach (string state in new[] { "no battle", "MP2", "one defender", "Swords", "Spoofing", "board progress",
                "Iron Wall", "Necrovalley", "Lancea", "missing Dog", "missing Ka", "Tour", "Rhino", "Ruler in hand",
                "two stable Fiends", "no Curse", "no original", "already enough", "not enough" })
            {
                var f = NecrofearPairField(false);
                if (state == "no battle" || state == "MP2") f.Duel.MainPhase.CanBattlePhase = false;
                if (state == "MP2") f.Duel.Phase = DuelPhase.Main2;
                if (state == "one defender") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "Spoofing") f.Add(53936268, CardLocation.SpellZone, 1);
                if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
                if (state == "board progress")
                {
                    f.Add(Board, CardLocation.SpellZone);
                    f.Add(LetterI, CardLocation.SpellZone);
                }
                if (state == "Iron Wall") f.Add(30459350, CardLocation.SpellZone);
                if (state == "Necrovalley") f.Add(47355498, CardLocation.SpellZone, 0, 5);
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                if (state == "missing Dog") f.Move(f.Bot.Hand.Single(c => c.Id == Doomdog), CardLocation.Removed);
                if (state == "missing Ka") f.Move(f.Bot.Hand.Single(c => c.Id == Ka), CardLocation.Removed);
                if (state == "Rhino") f.Add(Rhino, CardLocation.Hand);
                if (state == "Tour") f.Add(Tour, CardLocation.Hand);
                if (state == "Ruler in hand")
                {
                    f.Move(f.Bot.Graveyard.Single(c => c.Id == Ruler), CardLocation.Hand);
                    f.Add(Rhino, CardLocation.Grave);
                }
                if (state == "two stable Fiends") f.Move(f.Bot.Graveyard.Single(c => c.Id == Ka), CardLocation.Removed);
                if (state == "already enough") f.Duel.Fields[1].LifePoints = 7400;
                if (state == "not enough") f.Duel.Fields[1].LifePoints = 10300;
                var zorc = f.Add(Zorc, CardLocation.Hand);
                f.Announce(zorc, 0);
                f.Move(zorc, CardLocation.Grave);
                f.Add(Shield, CardLocation.Grave);
                var spare = Card(Zorc, CardLocation.Deck);
                var options = new List<ClientCard> { spare };
                if (state == "no original") f.Add(Necrofear, CardLocation.Removed);
                else options.Add(Card(Necrofear, CardLocation.Deck));
                if (state == "no Curse") f.Add(Curse, CardLocation.Removed);
                else options.Add(Card(Curse, CardLocation.Deck));
                f.EndChain(resolve: link => Is(f.Select(HintMsg.AddToHand, options.ToArray()), spare,
                    "Overrode Zorc with " + state));
                Require(f.Queued == 0, "Left a selector with " + state);
            }
        });
        Run("Mandatory Octhros rechecks the attack and the held original before taking Curse", () =>
        {
            foreach (string state in new[] { "open", "reverse", "new blocker", "lost Ka", "lost original", "lost battle", "revived Ka" })
            {
                var f = NecrofearPairField(true);
                var original = f.Add(Necrofear, CardLocation.Hand);
                if (state == "new blocker") f.Add(Warwolf, CardLocation.MonsterZone, 1);
                if (state == "revived Ka")
                {
                    f.Duel.Fields[1].LifePoints = 10400;
                    f.Bot.MonsterZone[2].LastLocation = CardLocation.Grave;
                    Set(f.Bot.MonsterZone[2], "Attack", 3400);
                }
                if (state == "lost Ka") f.Move(f.Bot.MonsterZone[2], CardLocation.Removed);
                if (state == "lost original") f.Move(original, CardLocation.Removed);
                if (state == "lost battle") f.Duel.MainPhase.CanBattlePhase = false;
                var dog = f.Bot.Graveyard.Single(c => c.Id == Doomdog);
                f.Duel.LastChainLocation = CardLocation.Grave;
                f.AI.OnChaining(dog, 0);
                f.AppendChain(dog, 0);
                var spare = Card(Zorc, CardLocation.Deck);
                var curse = Card(Curse, CardLocation.Deck);
                var options = state == "reverse" ? new[] { curse, spare } : new[] { spare, curse };
                f.EndChain(resolve: link => Is(f.Select(HintMsg.AddToHand, options),
                    state == "open" || state == "reverse" ? curse : spare, "Wrong Octhros search with " + state));
                Require(f.Queued == 0, "Octhros left a selector");
            }
        });
        Run("Defer Phoenix and Muckraker only for an offered hand summon with live Curse", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (string state in new[] { "open", "prior Zorc", "Lancea", "no Curse", "no battle" })
            {
                var f = NecrofearPairField(true);
                var original = f.Add(state == "prior Zorc" ? Zorc : Necrofear, CardLocation.Hand);
                f.Add(Curse, state == "no Curse" ? CardLocation.Removed : CardLocation.Hand);
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                var phoenix = f.Bot.ExtraDeck.Single(c => c.Id == Phoenix);
                var summons = f.Bot.ExtraDeck.Where(c => c.Id == Muckraker).ToList();
                summons.Add(phoenix);
                if (state != "prior Zorc" && state != "Lancea") summons.Add(original);
                var action = MuckrakerMenu(f, reverse, summons.ToArray(), null, state != "no battle");
                Require(action.Action == MainPhaseAction.MainAction.SpSummon, "Missed a legal summon with " + state);
                Is(f.Duel.MainPhase.SpecialSummonableCards[action.Index], state == "open" ? original : phoenix,
                    "Wrong summon priority with " + state);
                Require(f.Queued == 0, "Summon left a selector");
            }
        });
    }

    private static void NecrofearPairLock()
    {
        Run("A resolved Waboku or Threatening Roar stops the attack plan only this turn", () =>
        {
            foreach (int id in new[] { 12607053, 36361633 })
            foreach (string state in new[] { "resolved", "negated", "expired" })
            {
                var f = NecrofearPairField(false);
                var trap = f.Add(id, CardLocation.SpellZone, 1, 3);
                f.Duel.LastChainLocation = CardLocation.SpellZone;
                f.AI.OnChaining(trap, 1);
                f.AppendChain(trap, 0);
                f.EndChain(state == "negated");
                f.Move(trap, CardLocation.Grave);
                if (state == "expired")
                {
                    f.Duel.Turn = 3;
                    f.Duel.Player = 1;
                    f.AI.OnNewTurn();
                    f.Duel.Turn = 4;
                    f.Duel.Player = 0;
                    f.AI.OnNewTurn();
                    f.AI.OnNewPhase();
                    f.Duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
                }
                var zorc = f.Add(Zorc, CardLocation.Hand);
                f.Announce(zorc, 0);
                f.Move(zorc, CardLocation.Grave);
                f.Add(Shield, CardLocation.Grave);
                var spare = Card(Zorc, CardLocation.Deck);
                var original = Card(Necrofear, CardLocation.Deck);
                f.EndChain(resolve: link =>
                {
                    Is(f.Select(HintMsg.AddToHand, spare, original, Card(Curse, CardLocation.Deck)),
                        state == "resolved" ? spare : original, "Wrong Zorc search with " + state + " trap " + id);
                });
                Require(f.Queued == 0, "Held a selector after the trap");
            }
        });
        Run("Lancea chained to mandatory Doomdog changes only the live Curse follow-up", () =>
        {
            foreach (bool negated in new[] { false, true })
            {
                var f = NecrofearPairField(true);
                f.Add(Necrofear, CardLocation.Hand);
                var dog = f.Bot.Graveyard.Single(c => c.Id == Doomdog);
                f.Duel.LastChainLocation = CardLocation.Grave;
                f.AI.OnChaining(dog, 0);
                f.AppendChain(dog, 0);
                var lancea = f.Add(34267821, CardLocation.Hand, 1);
                f.Announce(lancea, 1);
                f.Move(lancea, CardLocation.Grave);
                var spare = Card(Zorc, CardLocation.Deck);
                var curse = Card(Curse, CardLocation.Deck);
                f.EndChain(negated, link =>
                {
                    if (link == 1) Is(f.Select(HintMsg.AddToHand, spare, curse), negated ? curse : spare,
                        "Ignored the current resolution of Lancea");
                });
                Require(f.Queued == 0, "Lancea left a selector");
            }
        });
    }

    private static void CharitySpareGuide(bool standard)
    {
        Run("Charity preserves original Necrofear and a Normal Summon under lethal attack", () =>
        {
            foreach (bool reverse in new[] { false, true })
            foreach (string state in new[] { "live", "clear", "two Guides", "disabled Wall", "disabled Macro",
                "one Guide", "nonlethal", "Vanity", "Kycoo", "second Kycoo", "too large", "set Shield", "second attacker", "defense", "our monster", "Called Rhino", "Lancea", "Wall",
                "Macro", "Fissure", "Necrovalley", "Soul Drain" })
            {
                var f = CharityField();
                f.Duel.Turn = 4;
                f.Bot.LifePoints = state == "nonlethal" ? 3001 : 3000;
                f.Duel.Fields[1].LifePoints = 5500;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                var golem = f.Add(state == "Kycoo" ? 88240808 : 83104731, CardLocation.MonsterZone, 1, 2);
                if (state == "Kycoo") f.Bot.LifePoints = 1800;
                if (state == "second Kycoo")
                    f.Add(88240808, CardLocation.MonsterZone, 1, 0).Position = (int)CardPosition.FaceUpDefence;
                if (state == "Vanity") f.Add(5851097, CardLocation.SpellZone, 1, 3);
                if (state == "too large") f.Bot.LifePoints = 800;
                if (state == "second attacker") f.Add(Warwolf, CardLocation.MonsterZone, 1, 1);
                if (state == "defense") golem.Position = (int)CardPosition.FaceUpDefence;
                if (state == "our monster") f.Add(Doomdog, CardLocation.MonsterZone);
                if (!state.EndsWith("Kycoo")) f.Add(state == "Necrovalley" ? 47355498 : 68462976, CardLocation.SpellZone, 1, 5);
                var set = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence) { Controller = 1 };
                if (state != "clear") f.Duel.Fields[1].SpellZone[1] = set;
                if (state.Contains("Wall") || state.Contains("Macro") || state == "Fissure" || state == "Soul Drain")
                {
                    int id = state.Contains("Wall") ? 30459350 : state.Contains("Macro") ? 30241314
                        : state == "Fissure" ? 81674782 : 73599290;
                    var floodgate = f.Add(id, CardLocation.SpellZone, 1, 3);
                    if (state.StartsWith("disabled ")) Set(floodgate, "Disabled", 1);
                }
                if (state == "Lancea")
                {
                    var lancea = f.Add(34267821, CardLocation.Hand, 1);
                    f.Announce(lancea, 1);
                    f.Move(lancea, CardLocation.Grave);
                    f.EndChain();
                }
                if (state == "Called Rhino")
                {
                    var spent = f.Add(Rhino, CardLocation.Grave);
                    var called = f.Add(Called, CardLocation.SpellZone, 1, 3);
                    f.Chain(called, 0);
                    f.Target(spent);
                    f.EndChain(resolve: link => f.Move(spent, CardLocation.Removed));
                    f.Move(called, CardLocation.Grave);
                }
                if (!standard) f.Add(Ka, CardLocation.Removed);
                if (state == "set Shield")
                    f.Add(Shield, CardLocation.SpellZone, 0, 0).Position = (int)CardPosition.FaceDownDefence;
                else f.Add(Shield, CardLocation.Grave);
                var charity = f.Add(Charity, CardLocation.SpellZone, 0, 2);
                var original = f.Add(Necrofear, CardLocation.Hand);
                f.Add(Tour, CardLocation.Hand);
                f.Add(Judgment, CardLocation.Hand);
                var rhino = f.Add(Rhino, CardLocation.Hand);
                f.Add(state == "one Guide" ? LetterA : Tour, CardLocation.Hand);
                f.Add(state == "one Guide" || state == "two Guides" ? LetterN : Tour, CardLocation.Hand);
                f.Add(LetterI, CardLocation.Hand);
                f.Chain(charity, 0, true);
                var offers = f.Bot.Hand.ToArray();
                if (reverse) Array.Reverse(offers);
                var pair = f.Select(HintMsg.Discard, 2, 2, offers);
                bool preserve = state == "live" || state == "clear" || state == "two Guides" || state.StartsWith("disabled ");
                Require(pair.Contains(rhino) && (preserve ? pair.Count(c => c.Id == Tour) == 1 : pair.Contains(original))
                    && f.Queued == 0, "Incorrect Charity pair with " + state);
                if (state != "live") continue;
                foreach (var card in pair) f.Move(card, CardLocation.Grave);
                f.EndChain();
                f.Move(charity, CardLocation.Grave);
                Require(f.Bot.Graveyard.Count(c => c.IsMonster()) == 2 && f.Bot.Hand.Count(c => c.Id == Tour) == 2
                    && f.Bot.Hand.Contains(original), "Counted a banished card or spent the last Guide");
                Require(f.Activate(rhino, 0), "Missed Rhino's offered trigger");
                var malice = Card(Malice, CardLocation.Deck);
                var mill = new List<ClientCard> { malice, Card(Doomdog, CardLocation.Deck), Card(Banishment, CardLocation.Deck),
                    Card(Ruler, CardLocation.Deck), Card(Ruler, CardLocation.Deck), Card(Zorc, CardLocation.Deck),
                    Card(Zorc, CardLocation.Deck), Card(Curse, CardLocation.Deck) };
                if (!standard) mill.Insert(3, Card(Ka, CardLocation.Deck));
                if (reverse) mill.Reverse();
                f.EndChain(resolve: link => Is(f.Select(HintMsg.ToGrave, mill.ToArray()), malice, "Lost Rhino's actual Fiend mill"));
                f.Move(malice, CardLocation.Grave);
                var main = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
                foreach (var guide in f.Bot.Hand.Where(c => c.Id == Tour))
                {
                    guide.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = main.SummonableCards.Count;
                    main.SummonableCards.Add(guide);
                }
                main.SpecialSummonableCards.Add(original);
                f.Duel.MainPhase = main;
                var normal = f.AI.OnSelectIdleCmd(main);
                Require(normal.Action == MainPhaseAction.MainAction.Summon, "Spent the three Fiends before the normal Guide");
                var tour = main.SummonableCards[normal.Index];
                f.Move(tour, CardLocation.MonsterZone);
                Require(f.Activate(tour, 0), "Missed Tour Guide");
                // The opposing card becomes public only upon activation in response to Guide.
                set.Position = (int)CardPosition.FaceUpAttack;
                set.SetId(34717238);
                f.AppendChain(set, 0);
                f.EndChain(resolve: link =>
                {
                    if (link != 2) return;
                    f.Duel.NegatedChainIndexList.Add(1);
                    f.Move(tour, CardLocation.Grave);
                });
                f.Move(set, CardLocation.Grave);
                var next = MuckrakerMenu(f, reverse, new[] { original });
                Require(next.Action == MainPhaseAction.MainAction.SpSummon
                    && f.Duel.MainPhase.SpecialSummonableCards[next.Index] == original, "Lost the offered recovery summon");
                var costs = f.Bot.Graveyard.Where(c => c.IsMonster()).ToArray();
                if (reverse) Array.Reverse(costs);
                var paid = f.AI.OnSelectCard(costs, 3, 3, HintMsg.Remove, true);
                Require(costs.Length == 4 && paid != null && paid.Count == 3 && paid.Distinct().Count() == 3
                    && paid.All(costs.Contains) && paid.Contains(rhino) && paid.Count(c => c.Id == Tour) == 2
                    && f.Queued == 0, "Necrofear lost the exact legal three or spent Malice");
            }
        });
    }

    private static Fixture RulerBattleField(string state)
    {
        var f = new Fixture();
        f.Duel.Turn = 6;
        f.Bot.LifePoints = 8000;
        f.Duel.Fields[1].LifePoints = state == "tie" ? 1850 : state == "one hit" ? 1851
            : state == "short" ? 4051 : 1750;
        f.AI.OnNewTurn();
        f.AI.OnNewPhase();
        var main = new MainPhase { CanEndPhase = true, CanBattlePhase = state != "closed" };
        f.Duel.MainPhase = main;
        var dharc = f.Add(Dharc, CardLocation.MonsterZone, 0, 1);
        var unicorn = f.Add(Unicorn, CardLocation.MonsterZone, 0, 5);
        var shield = f.Add(Shield, CardLocation.SpellZone, 0, 2);
        shield.Position = (int)CardPosition.FaceDownDefence;
        f.Add(LetterL, CardLocation.Hand);
        f.Add(LetterA, CardLocation.Hand);
        var ruler = f.Add(90249149, CardLocation.Hand);
        foreach (int id in new[] { Pot, Rhino, Tour, Judgment, Zorc, Doomdog, Tour, Rhino, Malice, Tour })
            f.Add(id, CardLocation.Grave);
        if (state == "spent") dharc.Attacked = true;
        if (state == "defense")
        {
            f.Move(dharc, CardLocation.Grave);
            f.Add(Warwolf, CardLocation.MonsterZone, 0, 1).Position = (int)CardPosition.FaceUpDefence;
        }
        if (state == "masked")
            f.Duel.Fields[1].SpellZone[4] = new ClientCard(0, CardLocation.SpellZone, 4,
                (int)CardPosition.FaceDownDefence) { Controller = 1 };
        if (state == "defender") f.Add(Warwolf, CardLocation.MonsterZone, 1);
        if (state == "Swords") f.Add(Swords, CardLocation.SpellZone, 1);
        if (state == "Messenger") f.Add(44656491, CardLocation.SpellZone, 1);
        if (state == "Mansion") f.Add(99795159, CardLocation.SpellZone, 1, 5);
        if (state == "Chicken") f.Add(67616300, CardLocation.SpellZone, 0, 5);
        if (state == "Board")
        {
            f.Add(Board, CardLocation.SpellZone);
            f.Add(LetterI, CardLocation.SpellZone);
        }
        if (state == "S:P")
        {
            var sp = f.Add(LittleKnight, CardLocation.MonsterZone);
            f.Chain(sp, Desc(LittleKnight, 0));
            f.EndChain();
            f.Move(sp, CardLocation.Removed);
        }
        if (state == "Waboku" || state == "Roar" || state == "negated")
        {
            var trap = f.Add(state == "Roar" ? 36361633 : 12607053, CardLocation.SpellZone, 1);
            f.Chain(trap, 0);
            f.EndChain(state == "negated");
            f.Move(trap, CardLocation.Grave);
        }
        if (state == "reverse")
        {
            main.ActivableCards.Add(shield);
            main.ActivableDescs.Add(0);
            main.ActivableIndexes.Add(0);
        }
        main.ActivableCards.Add(ruler);
        main.ActivableDescs.Add(Desc(Ruler, 0));
        main.ActivableIndexes.Add(state == "reverse" ? 1 : 0);
        if (state != "reverse")
        {
            main.ActivableCards.Add(shield);
            main.ActivableDescs.Add(0);
            main.ActivableIndexes.Add(1);
        }
        foreach (var card in f.Bot.ExtraDeck.Where(c => c.IsCode(Phoenix, Muckraker, Rage, Abomination, LittleKnight)))
            if (state != "defense" && (state != "S:P" || !card.IsCode(LittleKnight))) main.SpecialSummonableCards.Add(card);
        Require(dharc.Attack == 1850 && unicorn.Attack == 2200 && !unicorn.CanDirectAttack,
            "The idle menu must not assume a direct attack offer");
        return f;
    }

    private static void RulerBattleChecks()
    {
        Run("Two lethal attackers take the open battle before hand Ruler", () =>
        {
            foreach (string state in new[] { "clear", "reverse", "tie", "negated" })
            {
                var f = RulerBattleField(state);
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.ToBattlePhase,
                    "Spent the hand Ruler before battle with " + state);
                Require(f.Queued == 0, "Held a selector after entering battle");
                f.Duel.Phase = DuelPhase.BattleStart;
                f.AI.OnNewPhase();
                var dharc = f.Bot.MonsterZone[1];
                var unicorn = f.Bot.MonsterZone[5];
                var battle = new BattlePhase { CanMainPhaseTwo = true, CanEndPhase = true };
                f.Duel.BattlePhase = battle;
                dharc.Attacked = state == "tie";
                unicorn.Attacked = state == "reverse";
                foreach (var c in new[] { dharc, unicorn }.Where(c => !c.Attacked))
                {
                    c.CanDirectAttack = true;
                    c.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
                    battle.AttackableCards.Add(c);
                }
                var answer = f.AI.OnSelectBattleCmd(battle);
                Require(answer.Action == BattlePhaseAction.BattleAction.Attack
                    && battle.AttackableCards[answer.Index] == (state == "reverse" ? dharc : unicorn),
                    "Missed the strongest available legal attack with " + state);
                f.Duel.Phase = DuelPhase.Main2;
                f.AI.OnNewPhase();
                f.Duel.MainPhase = new MainPhase { CanEndPhase = true };
                f.Duel.MainPhase.ActivableCards.Add(f.Bot.Hand.Single(c => c.IsCode(Ruler)));
                f.Duel.MainPhase.ActivableDescs.Add(Desc(Ruler, 0));
                f.Duel.MainPhase.ActivableIndexes.Add(0);
                Require(f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.Activate,
                    "Entering battle consumed an unplayed Ruler");
            }
        });
        Run("Keep Shield with Board and Ruler when the open finish is uncertain", () =>
        {
            foreach (string state in new[] { "closed", "spent", "defense", "one hit", "short", "defender", "masked",
                "Swords", "Messenger", "Chicken", "Mansion", "Board", "S:P", "Waboku", "Roar" })
            {
                var f = RulerBattleField(state);
                var answer = f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                Require(answer.Action == MainPhaseAction.MainAction.Activate && answer.Index == (state == "Board" ? 1 : 0),
                    "Changed the existing activation with " + state);
            }
        });
        Run("Battle without an offered attack returns to Main Phase 2", () =>
        {
            var f = RulerBattleField("clear");
            f.Duel.Phase = DuelPhase.BattleStart;
            f.AI.OnNewPhase();
            Require(BattleMenu(f, null) == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                "Ordered an attack without an offered attacker");
        });
    }

    private static void RulerBattleInterruptions()
    {
        Run("Only public interruptions that exhaust the available attacks delay battle", () =>
        {
            foreach (string state in new[] { "public", "turtle", "swords", "resolved", "negated", "Tasuke",
                "one negate", "two negates", "Bacon twice", "replay and negate", "boost", "cannot direct", "disabled", "reserved", "negated reserve", "next turn" })
            {
                var f = RulerBattleField("clear");
                if (state == "public")
                    foreach (int id in new[] { 25926710, 74078255, 21074344, 21074344, 17266660, 21074344, 99937011 })
                        f.Add(id, CardLocation.Grave, 1);
                if (state == "turtle") f.Add(34710660, CardLocation.Grave, 1);
                if (state == "swords") f.Add(78625592, CardLocation.Grave, 1);
                if (state == "resolved" || state == "negated")
                {
                    var trap = f.Add(78625592, CardLocation.Grave, 1);
                    f.Chain(trap, Desc(78625592, 1));
                    f.Move(trap, CardLocation.Removed);
                    f.EndChain(state == "negated");
                }
                if (state == "Tasuke")
                {
                    Require(f.Duel.Fields[1].GetHandCount() == 0, "Expected empty opposing hand");
                    f.Add(86039057, CardLocation.Grave, 1);
                }
                if (state == "one negate" || state == "two negates") f.Add(4906301, CardLocation.Grave, 1);
                if (state == "two negates") f.Add(27660735, CardLocation.Grave, 1);
                if (state == "Bacon twice" || state == "replay and negate") f.Add(82593786, CardLocation.Grave, 1);
                if (state == "Bacon twice") f.Add(82593786, CardLocation.Grave, 1);
                if (state == "replay and negate") f.Add(2830693, CardLocation.Grave, 1);
                if (state == "boost")
                {
                    f.Duel.Fields[1].LifePoints = 2000;
                    Set(f.Bot.MonsterZone[1], "Attack", 2350);
                }
                if (state == "cannot direct")
                {
                    f.Move(f.Bot.MonsterZone[1], CardLocation.Grave);
                    f.Add(88472456, CardLocation.MonsterZone, 0, 1); // Zombyra the Dark
                    f.Duel.MainPhase.SpecialSummonableCards.Clear();
                }
                if (state == "disabled") Set(f.Bot.MonsterZone[1], "Disabled", 1);
                if (state == "reserved" || state == "negated reserve" || state == "next turn")
                {
                    f.Add(82593786, CardLocation.Grave, 1);
                    var blocker = f.Add(4906301, CardLocation.Grave, 1);
                    f.Chain(blocker, Desc(4906301, 0));
                    f.Move(blocker, CardLocation.Removed);
                    f.EndChain(state == "negated reserve");
                    if (state == "next turn")
                    {
                        f.Duel.Turn += 2;
                        f.AI.OnNewTurn();
                        f.AI.OnNewPhase();
                    }
                }
                bool battle = state == "negated reserve" || state == "next turn"
                    || state == "public" || state == "one negate" || state == "Bacon twice" || state == "negated";
                var answer = f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                Require(battle ? answer.Action == MainPhaseAction.MainAction.ToBattlePhase
                    : answer.Action == MainPhaseAction.MainAction.Activate && answer.Index == 0,
                    "Unexpected Ruler or battle decision with " + state);
            }
        });
    }

    // Main list only. Preserve both offered Ruler activations with Perlereino,
    // then the later Banishment Normal Summon and Battle transition.
    private static void RulerWithPerlereino()
    {
        Run("Ruler retains priority over battle with Perlereino and Board progress", () =>
        {
            foreach (int turn in new[] { 2, 6 })
            {
                var f = new Fixture();
                f.Duel.Turn = turn;
                f.Bot.LifePoints = turn == 2 ? 8000 : 2400;
                f.Duel.Fields[1].LifePoints = turn == 2 ? 8000 : 3000;
                f.AI.OnNewTurn();
                f.AI.OnNewPhase();
                f.Add(77103950, CardLocation.SpellZone, 1, 5);
                if (turn == 2)
                {
                    int[] enemies = { 84330567, 92731385, 21044178, 94977269 };
                    int[] attacks = { 3500, 2800, 1700, 2700 };
                    for (int i = 0; i < enemies.Length; i++)
                        Set(f.Add(enemies[i], CardLocation.MonsterZone, 1, i), "Attack", attacks[i]);
                    f.Add(Zorc, CardLocation.Hand);
                }
                else
                {
                    Set(f.Add(21887175, CardLocation.MonsterZone, 0, 1), "Owner", 1);
                    f.Add(98127547, CardLocation.MonsterZone, 0, 5);
                    f.Add(LetterL, CardLocation.SpellZone, 0, 0);
                    f.Add(LetterI, CardLocation.SpellZone, 0, 1);
                    f.Add(Camouflage, CardLocation.SpellZone, 0, 2);
                    f.Add(Board, CardLocation.SpellZone, 0, 4);
                }
                var ruler = f.Add(90249149, CardLocation.Hand);
                if (turn == 2)
                {
                    f.Add(LetterA, CardLocation.Hand);
                    f.Add(Curse, CardLocation.Hand);
                }
                var spirit = f.Add(Banishment, CardLocation.Hand);
                var other = f.Add(turn == 2 ? Tour : Malice, CardLocation.Hand);
                foreach (int id in new[] { Tour, Rhino, Zorc }) f.Add(id, CardLocation.Grave);
                for (int step = 0; step < (turn == 2 ? 1 : 3); step++)
                {
                    var main = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
                    f.Duel.MainPhase = main;
                    main.ActivableCards.Add(step == 0 ? ruler : f.Bot.SpellZone[2]);
                    main.ActivableDescs.Add(Desc(step == 0 ? Ruler : Camouflage, 0));
                    main.ActivableIndexes.Add(0);
                    if (step < 2)
                        foreach (var card in new[] { spirit, other })
                        {
                            card.ActionIndex[(int)MainPhaseAction.MainAction.Summon] = main.SummonableCards.Count;
                            main.SummonableCards.Add(card);
                            main.MonsterSetableCards.Add(card);
                        }
                    if (turn == 6)
                    {
                        var ids = step == 0 ? new[] { LittleKnight, Phoenix, Muckraker }
                            : step == 1 ? new[] { LittleKnight, Rage, Unicorn, Phoenix, Dharc, Muckraker }
                            : new[] { LittleKnight, Abomination, Rage, Unicorn, Phoenix, Dharc, Muckraker };
                        foreach (int id in ids)
                            foreach (var card in f.Bot.ExtraDeck.Where(c => c.Id == id))
                                main.SpecialSummonableCards.Add(card);
                    }
                    var answer = f.AI.OnSelectIdleCmd(main);
                    if (step == 0)
                    {
                        Require(answer.Action == MainPhaseAction.MainAction.Activate && answer.Index == 0,
                            "Skipped the offered Ruler on turn " + turn);
                        f.Announce(ruler, 0);
                        f.Move(ruler, CardLocation.MonsterZone);
                        f.EndChain();
                    }
                    else if (step == 1)
                    {
                        Require(answer.Action == MainPhaseAction.MainAction.Summon && answer.Index == 0,
                            "Skipped the offered Banishment");
                        f.Move(spirit, CardLocation.MonsterZone);
                    }
                    else Require(answer.Action == MainPhaseAction.MainAction.ToBattlePhase && f.Queued == 0,
                        "Missed the later battle window");
                }
            }
        });
    }

    private static string Hash(string path)
    {
        using (var sha = SHA256.Create())
        using (var stream = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    public static int Main(string[] args)
    {
        if (args.Length != 3 || ExecutorClass == null) return 2;
        NamedCardsManager.Init(Path.GetFullPath(args[0]));
        typeof(Executor).Assembly.GetType("WindBot.Program").GetProperty("Rand", Flags).SetValue(null, new Random(20261102));
        bool extra = false;
        foreach (string raw in File.ReadAllLines(args[1]))
        {
            string line = raw.Trim();
            if (line == "#extra") { extra = true; continue; }
            if (line == "!side") break;
            int id;
            if (int.TryParse(line, out id)) (extra ? Extra : MainDeck).Add(id);
        }
        bool standard = MainDeck.Contains(Foolish) && !MainDeck.Any(id => id == Ka || id == Wave || id == Camouflage);
        Effects();
        StandardFallback();
        MessageCapacity();
        UnicornPayment();
        StrandedBoard();
        GuideLethal();
        BoardAfterBattle();
        AbominationBurn();
        if (!standard)
        {
            KaDiabound();
            SpiralWave();
            WaveBesideBoard();
            SpentCherubini();
            EarlyShield();
            HoldWave();
            CharityAccess();
            MuckrakerPayment();
            ShadowCamouflage();
            WaveResolution();
            BanishmentResponses();
            MaliceRescue();
            RulerFinish();
            AttackRestrictions();
            KaRevivalDamage();
            MuckrakerFinish();
            CamouflageFinish();
            CamouflageMessage();
            AttackTrapResponses();
            KaBeforeLink();
            OpenBattleDamage();
            SpentMuckraker();
            ZorcDiscard();
        }
        FixedPairDeadline();
        if (!standard) CharityKaSearch();
        MasteryShieldControls();
        if (!standard) ZorcRefresh();
        if (!standard) KaBattleFinish();
        if (!standard) FiveMonsterRefresh();
        if (!standard) KeepOpeningRage();
        ShieldForDirectAttack(standard);
        ShieldTrigger(standard);
        ShieldLethal(standard);
        ShieldProtocol(standard);
        ShieldForLastMessage();
        ShieldForCombinedPressure();
        ShieldWithOneGuide(standard);
        ShieldGuidePublicLimits();
        if (!standard)
        {
            NecrofearPair();
            NecrofearPairLock();
        }
        CharitySpareGuide(standard);
        RulerBattleChecks();
        RulerBattleInterruptions();
        if (!standard) RulerWithPerlereino();
        File.WriteAllText(args[2], new JavaScriptSerializer().Serialize(new Dictionary<string, object>
        {
            { "format", "destiny-board-focused-checks-v1" },
            { "evidence", "Synthetic dispatcher and callback cases; no Lua execution or duel strength claim." },
            { "executableSha256", Hash(typeof(Executor).Assembly.Location) },
            { "databaseSha256", Hash(args[0]) },
            { "deckSha256", Hash(args[1]) },
            { "standardDeck", standard },
            { "harnessSha256", Hash(Assembly.GetExecutingAssembly().Location) },
            { "passed", Results.All(item => (bool)item["passed"]) },
            { "checks", Results }
        }));
        return Results.All(item => (bool)item["passed"]) ? 0 : 1;
    }
}
