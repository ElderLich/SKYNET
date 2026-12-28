using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using WindBot.Game.AI.Decks;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

// Reconstructed observed-state/dispatcher fixtures, NOT an ocgcore replay.
// Actual Lua-backed companion cases are run separately. No unknown hand or
// facedown identities from the supplied logs are populated in these fixtures.
internal static class SkyStrikerRecoveryChecks
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly List<object> Results = new List<object>();
    private static int Failures;
    private sealed class Fixture
    {
        public Duel Duel = new Duel();
        public GameAI AI;
        public SkyStriker2026Executor Bot;
        public Fixture(int turn = 15, int player = 1)
        {
            for (int i = 0; i < 2; i++)
            {
                Duel.Fields[i].Init(0, 0, i);
                Duel.Fields[i].LifePoints = 8000;
                Duel.Fields[i].SetInitialDeck(new List<NamedCard>());
            }
            Duel.Turn = turn;
            Duel.Player = player;
            Duel.Phase = DuelPhase.Main1;
            AI = new GameAI(new GameClient(new WindBotInfo { Name = "RecoveryQA",
                Dialog = "default", Chat = false }), Duel);
            Bot = new SkyStriker2026Executor(AI, Duel);
            AI.Executor = Bot;
        }
        public ClientCard Add(int id, int player, CardLocation location, int zone = 0)
        {
            var c = new ClientCard(id, location, zone, (int)CardPosition.FaceUpAttack);
            c.Controller = player;
            foreach (string p in new[] { "Type", "Attack", "Defense", "Attribute", "Race", "Level" })
                typeof(ClientCard).GetProperty(p).SetValue(c,
                    c.Data.GetType().GetProperty(p).GetValue(c.Data, null), null);
            Set(c, "LinkCount", c.HasType(CardType.Link) ? c.Level : 0);
            Set(c, "ProcCompleted", 1);
            var field = Duel.Fields[player];
            if (location == CardLocation.MonsterZone) field.MonsterZone[zone] = c;
            else if (location == CardLocation.SpellZone) field.SpellZone[zone] = c;
            else if (location == CardLocation.Hand) field.Hand.Add(c);
            else if (location == CardLocation.Grave) field.Graveyard.Add(c);
            else if (location == CardLocation.Extra) field.ExtraDeck.Add(c);
            return c;
        }
        public ChainInfo Chain(ClientCard c, int offset, params ClientCard[] targets)
        {
            var info = new ChainInfo(c, c.Controller, c.Id * 16 + offset);
            foreach (var t in targets) info.Targets.Add(t);
            Duel.CurrentChain.Add(c);
            Duel.CurrentChainInfo.Add(info);
            Duel.LastChainPlayer = c.Controller;
            return info;
        }
        public int Offer(params ClientCard[] cards)
        {
            return AI.OnSelectChain(cards, cards.Select(c => c.Id * 16).ToList(),
                cards.Select(c => false).ToList());
        }
        public bool Handler(string method, ClientCard c, int offset = 0)
        {
            Bot.SetCard(ExecutorType.Activate, c, c.Id * 16 + offset);
            return (bool)Call(Bot, method);
        }
    }
    private static object Call(object o, string method, params object[] args)
    {
        return o.GetType().GetMethod(method, Flags).Invoke(o, args);
    }
    private static void Set(object o, string name, object value)
    {
        o.GetType().GetProperty(name, Flags).SetValue(o, value, null);
    }
    private static void Check(string name, string evidence, string expected, Func<object> run)
    {
        object actual;
        try { actual = run(); }
        catch (Exception e) { actual = "ERROR: " + e.GetBaseException().Message; }
        bool pass = Convert.ToString(actual) == expected;
        if (!pass) Failures++;
        Results.Add(new { name, evidence, expected, actual, passed = pass });
        Console.WriteLine((pass ? "PASS " : "FAIL ") + name + " actual=" + actual);
    }
    private static Fixture Ultimate(int id, int offset, out ClientCard sky)
    {
        var f = new Fixture();
        var own = f.Add(26077387, 0, CardLocation.MonsterZone, 0);
        var monster = f.Add(id, 1, CardLocation.MonsterZone, 0);
        f.Add(80280944, 1, CardLocation.MonsterZone, 1); // observed Giant Rex
        sky = f.Add(38817295, 0, CardLocation.SpellZone);
        sky.Position = (int)CardPosition.FaceDownDefence;
        var target = id == 95503687 ? f.Add(77558536, 1, CardLocation.Grave) : own;
        f.Chain(monster, offset, target);
        return f;
    }
    private static void Run()
    {
        Check("Keep both independent draws", "observed Power discard, two duplicate pairs", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Fields[0].Init(30, 0, 0);
            f.Chain(f.Add(71599346, 0, CardLocation.SpellZone), 0);
            var cards = new[] { 70368879, 98338153, 70368879, 98338153, 14558127, 71599346, 34433770 }
                .Select(id => f.Add(id, 0, CardLocation.Hand)).ToList();
            var ordered = (List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", cards, 1, 1);
            return ordered[0].IsCode(98338152);
        });
        Check("Power keeps independent draws across turns", "no starter and only one of each other resource", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            f.Duel.Fields[0].Init(12, 0, 0);
            f.Chain(f.Add(71599346, 0, CardLocation.SpellZone), 0);
            var cards = new[] { 70368879, 10045474, 70368879, 38817296, 59438930, 30271097 }
                .Select(id => f.Add(id, 0, CardLocation.Hand)).ToList();
            var ordered = (List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", cards, 1, 1);
            return !ordered[0].IsCode(70368879);
        });
        Check("Reserve a spare quick play", "empty opener with an active duplicate and Vision left", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(30, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(20508881) });
            f.Add(98338153, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            var spare = f.Add(98338153, 0, CardLocation.Hand);
            f.Duel.MainPhase.SpellSetableCards.Add(spare);
            return f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell &&
                (bool)Call(f.Bot, "HasVisionPayment", (object)null);
        });
        Check("Draw to the next observation", "safe Vision before blind draws with no body", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].Init(30, 0, 0);
            f.Add(98338153, 0, CardLocation.Hand);
            var power = f.Add(71599346, 0, CardLocation.Hand);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            var upstart = f.Add(70368879, 0, CardLocation.Hand);
            foreach (var card in new[] { power, upstart, vision })
            {
                f.Duel.MainPhase.ActivableIndexes.Add(f.Duel.MainPhase.ActivableCards.Count);
                f.Duel.MainPhase.ActivableCards.Add(card);
                f.Duel.MainPhase.ActivableDescs.Add(0);
            }
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            var chosen = Read(f.Bot, "committedRoute");
            return Read(chosen, "Offer") == vision && (string)Read(chosen, "Name") == "PlannedRefill";
        });
        Check("Recount live sources", "one facedown leaving the field releases its risk", "True", () =>
        {
            var f = new Fixture(2, 0);
            var back = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence);
            back.Controller = 1;
            f.Duel.Fields[1].SpellZone[1] = back;
            f.Duel.Fields[1].Hand.Add(new ClientCard(0, CardLocation.Hand, 0, 0));
            var before = Call(f.Bot, "CountResponses");
            f.Duel.Fields[1].SpellZone[1] = null;
            return (int)Read(before, "Sets") == 1 && (int)Read(before, "Hand") == 1 &&
                (int)Read(Call(f.Bot, "CountResponses"), "Sets") == 0;
        });
        Check("Engage supplies missing starter", "check actual remaining deck and normal summon", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389) });
            if (!(bool)Call(f.Bot, "NeedsSearchStarter")) return false;
            f.Add(37351134, 0, CardLocation.Hand);
            return !(bool)Call(f.Bot, "NeedsSearchStarter");
        });
        Check("Clear set defender across the turn boundary", "physical pair and four spells required for second removal", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var azalea = f.Add(98462037, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            var hidden = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].MonsterZone[1] = hidden;
            var field = f.Add(97077563, 1, CardLocation.SpellZone, 1);
            foreach (int id in new[] { 63166095, 98338153, 9726841 }) f.Add(id, 0, CardLocation.Grave);
            if (Call(f.Bot, "EndPhaseBlocker") != null) return false;
            f.Add(20508881, 0, CardLocation.Grave);
            if (!f.Handler("ZeroEffect", zero, 1) || Read(f.Bot, "ZeroDestroyTarget") != hidden) return false;
            f.Duel.Fields[0].MonsterZone[5] = null;
            f.Duel.Fields[1].MonsterZone[1] = null;
            f.Add(26077389, 0, CardLocation.MonsterZone, 0);
            f.Add(37351134, 0, CardLocation.MonsterZone, 1);
            f.Duel.Turn++;
            f.Duel.Player = 0;
            f.Duel.Phase = DuelPhase.Main1;
            f.Bot.OnNewTurn();
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.MainPhase.SpecialSummonableCards.Add(azalea);
            f.Duel.MainPhase.ActivableIndexes.Add(0);
            f.Duel.MainPhase.ActivableCards.Add(f.Add(70368879, 0, CardLocation.Hand));
            f.Duel.MainPhase.ActivableDescs.Add(0);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            return Read(Read(f.Bot, "committedRoute"), "Offer") == azalea &&
                Read(f.Bot, "AzaleaDestroyTarget") == field;
        });
        Check("Mill the missing recycle spell", "one defender, one Striker spell before Kagari", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095) });
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(34433770, 0, CardLocation.Hand);
            f.Add(63166095, 0, CardLocation.Grave);
            f.Add(63288574, 0, CardLocation.Grave);
            f.Add(8491308, 0, CardLocation.MonsterZone, 5);
            var hidden = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].MonsterZone[1] = hidden;
            if ((int)Call(f.Bot, "MissingBounceSpell") != 63166095) return false;
            f.Add(98338153, 0, CardLocation.Grave);
            return (int)Call(f.Bot, "MissingBounceSpell") == 0;
        });
        Check("Price LP before an offered conversion", "Hayate to Zero with a live extension", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(26077389) });
            var hayate = f.Add(8491308, 0, CardLocation.Extra);
            f.Duel.MainPhase.SpecialSummonableCards.Add(hayate);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(37351134, 0, CardLocation.Hand);
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Add(32274490, 1, CardLocation.MonsterZone);
            f.Bot.GetType().GetField("KagariSummoned", Flags).SetValue(f.Bot, true);
            if (!(bool)Call(f.Bot, "CanFinishThroughOfferedHayate")) return false;
            f.Duel.Fields[1].LifePoints = 9000;
            return !(bool)Call(f.Bot, "CanFinishThroughOfferedHayate");
        });
        Check("A declined fuel set cannot suppress the normal", "open attack with a spare spell and Roze", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = f.Duel.MainPhase.CanEndPhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 8491308, 63288574, 76072561 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            var normal = f.Add(37351134, 0, CardLocation.Hand);
            var fuel = f.Add(5318639, 0, CardLocation.Hand);
            f.Duel.MainPhase.SpellSetableCards.Add(fuel);
            f.Duel.MainPhase.SummonableCards.Add(normal);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            return Read(Read(f.Bot, "committedRoute"), "Offer") == normal;
        });
        Check("Set defense before skipping battle", "no attacker and no Main 2 window", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = f.Duel.MainPhase.CanEndPhase = true;
            var defense = f.Add(10045474, 0, CardLocation.Hand);
            f.Duel.MainPhase.SpellSetableCards.Add(defense);
            if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell)
                return false;
            f.Add(26077389, 0, CardLocation.MonsterZone);
            return !(bool)Call(f.Bot, "ClosingWithoutBattle");
        });
        Check("Do not give a free attack when stranded", "available Albion replacement and a public attacker", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(30271097) });
            f.Add(87746184, 0, CardLocation.Extra);
            var fallen = f.Add(30271097, 0, CardLocation.Hand);
            var blocker = f.Add(32274490, 1, CardLocation.MonsterZone);
            return f.Handler("FallenAndVirtuousEffect", fallen) &&
                Read(f.Bot, "FallenAndVirtuousDestroyTarget") == blocker;
        });
        Check("Keep pressure below lethal with interaction", "9000 LP, no extra damage credited", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 9000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            foreach (int id in new[] { 76072561, 63288574, 8491308 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 70368879, 30271097, 38817296 }) f.Add(id, 0, CardLocation.Grave);
            if ((bool)Call(f.Bot, "KeepNonlethalAttack")) return false;
            f.Add(98338153, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            return (bool)Call(f.Bot, "KeepNonlethalAttack") && !f.Handler("RayeEffect", raye) &&
                (bool)Call(f.Bot, "BattleLethalToBattle") &&
                !(bool)Read(Call(f.Bot, "GetBattleRoute", false), "Lethal");
        });
        Check("Extend damage beyond Kagari", "Zero and Hayate spent, defense retained for Main 2", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            f.Duel.Fields[1].LifePoints = 7400;
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Bot.GetType().GetField("KagariSummoned", Flags).SetValue(f.Bot, true);
            f.Add(90673289, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Grave);
            if ((bool)Call(f.Bot, "RecoverForExtraDamage")) return false;
            f.Add(10045474, 0, CardLocation.Hand);
            return (bool)Call(f.Bot, "RecoverForExtraDamage") &&
                !(bool)Read(Call(f.Bot, "GetBattleRoute", true), "Lethal");
        });
        Check("Protect planned Engage replacement", "first search, offered ROTA, spent normal and live attacker", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(26077389) });
            f.Add(76072561, 0, CardLocation.Extra);
            if ((bool)Call(f.Bot, "RetainPlannedReplacement", 9726840)) return false;
            var rota = f.Add(32807848, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(rota);
            if (!(bool)Call(f.Bot, "RetainPlannedReplacement", 9726840)) return false;
            f.Duel.MainPhase.ActivableCards.Clear();
            f.Bot.GetType().GetField("NormalSummoned", Flags).SetValue(f.Bot, true);
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            if (!(bool)Call(f.Bot, "RetainPlannedReplacement", 9726840)) return false;
            f.Add(9726841, 0, CardLocation.Hand);
            return !(bool)Call(f.Bot, "RetainPlannedReplacement", 9726840);
        });
        Check("Set one Power alongside Widow and Imperm", "Daru T1, alternate artwork", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(98338153, 0, CardLocation.SpellZone, 1);
            f.Add(10045474, 0, CardLocation.SpellZone, 2);
            var power = f.Add(71599346, 0, CardLocation.Hand);
            f.Duel.MainPhase.SpellSetableCards.Add(power);
            if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell) return false;
            f.Add(71599345, 0, CardLocation.SpellZone, 3);
            return f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell;
        });
        Check("Power waits until Main 2 and preserves fifth slot", "after battle only", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.SpellSetableCards.Add(f.Add(71599346, 0, CardLocation.Hand));
            if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.SetSpell) return false;
            f.Duel.Phase = DuelPhase.Main2;
            if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell) return false;
            for (int i = 0; i < 4; i++) f.Add(10045474, 0, CardLocation.SpellZone, i);
            return f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell;
        });
        Check("Keep last draw through chip damage", "rebuild only with an empty field", "True", () =>
        {
            var f = new Fixture(2);
            f.Duel.Fields[0].Init(12, 0, 0);
            var power = f.Add(71599346, 0, CardLocation.SpellZone);
            power.Position = (int)CardPosition.FaceDownDefence;
            f.Duel.Phase = DuelPhase.Battle;
            f.Duel.Fields[0].UnderAttack = true;
            var attacker = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(attacker, "Attack", 200);
            f.Duel.Fields[1].BattlingMonster = attacker;
            if (f.Handler("PowerEffect", power)) return false;
            f.Duel.Fields[0].UnderAttack = false;
            f.Duel.Phase = DuelPhase.End;
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Add(98338153, 0, CardLocation.SpellZone, 1);
            return !f.Handler("PowerEffect", power);
        });
        Check("Dig past unusable interaction", "no starter, then a live negate target appears", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].Init(12, 0, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            var power = f.Add(71599346, 0, CardLocation.Hand);
            f.Add(98338153, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Add(26077389, 1, CardLocation.MonsterZone);
            return !f.Handler("PowerEffect", power);
        });
        Check("Banish before normal summon", "require the summon offer, ignore unknown DEF", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 8000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            var power = f.Add(71599346, 0, CardLocation.Hand);
            var raye = f.Add(26077389, 0, CardLocation.Hand);
            foreach (int id in new[] { 63288574, 76072561, 90673289, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            var target = f.Add(89631139, 1, CardLocation.MonsterZone);
            target.Position = (int)CardPosition.FaceDownDefence;
            if ((bool)Call(f.Bot, "ProjectOpeningRemoval", target)) return false;
            f.Duel.MainPhase.SummonableCards.Add(raye);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 2 ||
                Read(f.Bot, "PowerTarget") != target) return false;
            f.Add(32274490, 1, CardLocation.MonsterZone, 1);
            return !(bool)Call(f.Bot, "ProjectOpeningRemoval", target);
        });
        Check("Clear an attacker with a replaceable answer", "require the remaining search and the next cost", "True", () =>
        {
            var f = new Fixture(2);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(30271097) });
            var guard = f.Add(32274490, 1, CardLocation.MonsterZone);
            f.Add(87746184, 0, CardLocation.Extra);
            if (Call(f.Bot, "GetFallenAndVirtuousDestroyTarget") != null) return false;
            f.Add(78397661, 0, CardLocation.Extra);
            return Call(f.Bot, "GetFallenAndVirtuousDestroyTarget") == guard;
        });
        Check("Remove the blocker under a replacement", "only the resolving spell can pay for Linkage", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 8000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 76072561, 90673289, 87746184 })
                f.Add(id, 0, CardLocation.Extra);
            var blocker = f.Add(89631139, 1, CardLocation.MonsterZone);
            if (Call(f.Bot, "FindFallenBattleTarget") != null) return false;
            f.Add(9726841, 0, CardLocation.Hand);
            if (Call(f.Bot, "FindFallenBattleTarget") != blocker) return false;
            blocker.Position = (int)CardPosition.FaceDownDefence;
            return Call(f.Bot, "FindFallenBattleTarget") == null;
        });
        Check("Rebuild protects future sets", "uncovered declaration expires after turn", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Fields[0].Init(12, 0, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            var power = f.Add(71599346, 0, CardLocation.Hand);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Chain(power, 0);
            f.Bot.OnChainSolved(1);
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            f.Bot.OnChainEnd();
            if (((List<CardAttribute>)Read(f.Bot, "PendingFieldPenalty")).Count != 3) return false;
            f.Duel.Turn++;
            f.Bot.OnNewTurn();
            return ((List<CardAttribute>)Read(f.Bot, "PendingFieldPenalty")).Count == 0;
        });
        Check("Closing sets leave a safe refill window", "unstarted opening with alternative sets", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(20, 0, 0);
            foreach (int id in new[] { 10045474, 38817296, 71599346 })
                f.Duel.MainPhase.SpellSetableCards.Add(f.Add(id, 0, CardLocation.Hand));
            f.Duel.MainPhase.CanEndPhase = true;
            var cmd = f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            var selected = Read(f.Bot, "committedRoute");
            return cmd.Action == MainPhaseAction.MainAction.SetSpell &&
                ((ClientCard)Read(selected, "Offer")).IsCode(71599345);
        });
        Check("First-turn setup avoids feeding LP", "draw still offered when access is missing", "True", () =>
        {
            var f = new Fixture(1, 0);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            if (!f.Handler("UpstartGoblinEffect", draw)) return false;
            f.Add(37351134, 0, CardLocation.Hand);
            return !f.Handler("UpstartGoblinEffect", draw);
        });
        Check("Compare paid draw with an offered safe refill", "remove the offer and reconsider", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(20, 0, 0);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            var refill = f.Add(71599346, 0, CardLocation.Hand);
            f.Duel.MainPhase.SpellSetableCards.Add(refill);
            if (f.Handler("UpstartGoblinEffect", draw)) return false;
            f.Duel.MainPhase.SpellSetableCards.Clear();
            return f.Handler("UpstartGoblinEffect", draw);
        });
        Check("Project follow-up on an established attacker", "decline a heal only with the search offered", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> {
                NamedCard.Get(26077389), NamedCard.Get(9726841) });
            f.Add(90673289, 0, CardLocation.MonsterZone, 5);
            f.Add(37351134, 0, CardLocation.Grave);
            foreach (int id in new[] { 76072561, 63288574, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            if ((bool)Call(f.Bot, "ProjectReplacementLethal")) return false;
            f.Duel.MainPhase.ActivableCards.Add(engage);
            if (!(bool)Call(f.Bot, "ProjectReplacementLethal") || f.Handler("UpstartGoblinEffect", draw) ||
                f.Duel.Fields[0].HasInHand(9726840)) return false;
            f.Duel.MainPhase.ActivableCards.Clear();
            return !(bool)Call(f.Bot, "ProjectReplacementLethal");
        });
        Check("Keep a second recovery available", "one copy, then two with and without interaction", "True", () =>
        {
            var f = new Fixture(1, 0);
            foreach (int id in new[] { 76072561, 8491309, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            if ((bool)Call(f.Bot, "CanBankOpeningReplacement")) return false;
            f.Add(63288574, 0, CardLocation.Extra);
            if ((bool)Call(f.Bot, "CanBankOpeningReplacement")) return false;
            f.Add(10045474, 0, CardLocation.Hand);
            return (bool)Call(f.Bot, "CanBankOpeningReplacement");
        });
        Check("Partner search precedes a premature attack", "Raye, Roze in deck and legal search", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(37351134) });
            f.Add(26077389, 0, CardLocation.Hand);
            var search = f.Add(32807848, 0, CardLocation.Hand);
            if ((bool)Call(f.Bot, "CanAddBattlePartner")) return false;
            f.Duel.MainPhase.ActivableCards.Add(search);
            return (bool)Call(f.Bot, "CanAddBattlePartner") &&
                f.Handler("ReinforcementOfTheArmyEffect", search);
        });
        Check("A two-body line takes priority over an unknown refill", "protect both materials", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(12, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(71599346, 0, CardLocation.Hand);
            var body = f.Add(59438930, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(body);
            f.Duel.MainPhase.MonsterSetableCards.Add(f.Add(94145021, 0, CardLocation.Hand));
            return f.Handler("SavePairMaterial", body);
        });
        Check("A set cannot rely on a future partner", "two defensive offers and a single hand trap", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            var body = f.Add(23434538, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(body);
            foreach (int id in new[] { 98338153, 10045474 })
                f.Duel.MainPhase.SpellSetableCards.Add(f.Add(id, 0, CardLocation.Hand));
            return !f.Handler("SavePairMaterial", body);
        });
        Check("Recheck the offered draw after setting a partner", "one remaining body, then none", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(14558127, 0, CardLocation.MonsterZone).Position = (int)CardPosition.FaceDownDefence;
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            if (!f.Handler("UpstartGoblinEffect", draw)) return false;
            f.Add(59438930, 0, CardLocation.Hand);
            return !f.Handler("UpstartGoblinEffect", draw);
        });
        Check("Do not overwrite a searched starter", "new quick prompt after the prior chain closed", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            foreach (int id in new[] { 63288574, 76072561, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(26077389, 0, CardLocation.Hand);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Add(10045474, 0, CardLocation.SpellZone);
            return !f.Handler("LinkageEffect", link) &&
                (bool)Call(f.Bot, "CanUseNormalBeforeLinkage", (object)null);
        });
        Check("Keep a direct attacker replaceable", "hand extender waits for the final replacement", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(8491309, 0, CardLocation.MonsterZone, 5);
            f.Add(9726841, 0, CardLocation.Hand);
            return !f.Handler("RozeEffect", f.Add(37351134, 0, CardLocation.Hand));
        });
        Check("Do not cover the pending search with a voluntary negate", "preserve Linkage through a nested chain", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389) });
            foreach (int id in new[] { 63288574, 76072561, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(87430998, 1, CardLocation.SpellZone, 5);
            var linkage = f.Add(9726841, 0, CardLocation.Hand);
            f.Chain(f.Add(63166095, 0, CardLocation.SpellZone), 0);
            if (f.Handler("UltimateSkyEffect", f.Add(38817296, 0, CardLocation.Hand))) return false;
            f.Chain(f.Add(38817296, 0, CardLocation.SpellZone, 1), 0);
            return !f.Handler("LinkageEffect", linkage);
        });
        Check("Prepare a direct attack over one defender", "require recovery, an unused direct attacker and an empty path", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389) });
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            if ((bool)Call(f.Bot, "CanPrepareDirectBridge")) return false;
            f.Add(8491309, 0, CardLocation.Extra);
            if (!(bool)Call(f.Bot, "CanPrepareDirectBridge")) return false;
            f.Add(32274490, 1, CardLocation.MonsterZone, 1);
            return !(bool)Call(f.Bot, "CanPrepareDirectBridge");
        });
        Check("Reserve space while recovering Linkage", "hold Roze on the Kagari chain", "True", () =>
        {
            var f = new Fixture(2, 0);
            var kagari = f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Grave);
            var roze = f.Add(37351134, 0, CardLocation.Hand);
            f.Chain(kagari, 0);
            return !f.Handler("RozeEffect", roze);
        });
        Check("Reserve a pending split", "no receipt and the opponent can still intervene", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            f.Chain(f.Add(76072561, 0, CardLocation.MonsterZone, 5), 1);
            if (!(bool)Call(f.Bot, "AwaitBattleContinuation")) return false;
            f.Chain(f.Add(10045474, 1, CardLocation.SpellZone), 0);
            return !(bool)Call(f.Bot, "AwaitBattleContinuation");
        });
        Check("Preserve two offered materials before a paid draw", "requires a defensive body and a partner", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(f.Add(59438930, 0, CardLocation.Hand));
            if (!f.Handler("UpstartGoblinEffect", draw)) return false;
            f.Duel.MainPhase.MonsterSetableCards.Add(f.Add(14558127, 0, CardLocation.Hand));
            return !f.Handler("UpstartGoblinEffect", draw);
        });
        Check("Use the direct attack to supply the missing attribute", "Hayate, one blocker, no Kagari left", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 8000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            f.Add(8491309, 0, CardLocation.MonsterZone, 5);
            var defender = f.Add(32274490, 1, CardLocation.MonsterZone);
            Set(defender, "Attack", 500);
            if ((bool)Read(Call(f.Bot, "GetBattleRoute", false), "Lethal")) return false;
            f.Add(9726841, 0, CardLocation.Hand);
            var route = Call(f.Bot, "GetBattleRoute", false);
            return (bool)Read(route, "Lethal") && (int)Read(route, "Damage") == 8500 &&
                (int)Call(f.Bot, "HayateBattleSend", 0) == 26077387 &&
                (int)Call(f.Bot, "HayateBattleSend", (int)CardAttribute.Dark) == 37351133;
        });
        Check("Compare the set spell with its paid draw", "only spend it when the attack covers LP", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 8000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            if ((bool)Call(f.Bot, "CanSendDrawForFinish")) return false;
            f.Duel.MainPhase.SpellSetableCards.Add(draw);
            if (f.Handler("UpstartGoblinEffect", draw) || !f.Handler("SetUrgentLinkageFuel", draw)) return false;
            f.Duel.Fields[1].LifePoints = 9000;
            return f.Handler("UpstartGoblinEffect", draw);
        });
        Check("Build a two-turn exit from non-starters", "set the stronger defender, preserve hand if no partner", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            var first = f.Add(59438930, 0, CardLocation.Hand);
            var second = f.Add(94145021, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(second);
            if ((bool)Call(f.Bot, "SavePairMaterial")) return false;
            f.Duel.MainPhase.MonsterSetableCards.Add(first);
            var cmd = f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            return cmd.Action == MainPhaseAction.MainAction.SetMonster &&
                Read(Read(f.Bot, "committedRoute"), "Offer") == first;
        });
        Check("Pair recovery uses surviving material only", "reobserve setup before normal summon", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 })
                f.Add(id, 0, CardLocation.Extra);
            var second = f.Add(94145021, 0, CardLocation.Hand);
            f.Duel.MainPhase.SummonableCards.Add(second);
            if (f.Handler("CompleteRecoveryPair", second)) return false;
            var body = f.Add(59438930, 0, CardLocation.MonsterZone);
            body.Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("RevealPairMaterial", body) || f.Handler("CompleteRecoveryPair", second)) return false;
            body.Position = (int)CardPosition.FaceUpDefence;
            return f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action == MainPhaseAction.MainAction.Summon;
        });
        Check("Do not occupy a reserved summon zone in the same chain", "Raye tag then optional draw", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            raye.Attacked = true;
            f.Duel.Fields[1].LifePoints = 1400;
            f.Add(63288574, 0, CardLocation.Extra);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            if (!f.Handler("RayeEffect", raye)) return false;
            f.Bot.OnChaining(0, raye);
            f.Chain(raye, 0);
            if (f.Bot.OnPreActivate(vision) || f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            f.Chain(f.Add(10045474, 1, CardLocation.SpellZone), 0, raye);
            return !(bool)Call(f.Bot, "AwaitBattleContinuation");
        });
        Check("Uncertain defense retains a post-attack exit", "no certificate and no premature split", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var source = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            source.Attacked = true;
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            f.Add(10045474, 1, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            return !(bool)Read(Call(f.Bot, "GetBattleRoute", false), "Lethal") &&
                !f.Handler("ZeroEffect", source, 1) && f.Handler("LinkageEffect", link) &&
                (int)Read(f.Bot, "BattleSummonTarget") == 63288573;
        });
        Check("Fourth spell disables only the mill", "survivor still clears the main zone", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            var link = f.Add(63013339, 0, CardLocation.Extra);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            var first = f.Add(59438930, 0, CardLocation.MonsterZone);
            first.Position = (int)CardPosition.FaceUpDefence;
            var second = f.Add(14558127, 0, CardLocation.Hand);
            f.Duel.MainPhase.SummonableCards.Add(second);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            for (int i = 0; i < 3; ++i) f.Add(30271097, 0, CardLocation.Grave);
            if (f.Handler("UpstartGoblinEffect", draw)) return false;
            f.Add(20508881, 0, CardLocation.Grave);
            if (!f.Handler("CompleteRecoveryPair", second)) return false;
            f.Duel.Fields[0].Hand.Remove(second);
            f.Duel.MainPhase.SummonableCards.Clear();
            f.Add(14558127, 0, CardLocation.MonsterZone, 1);
            f.Duel.MainPhase.SpecialSummonableCards.Add(link);
            return f.Handler("ConvertRecoveryPair", link) && !f.Handler("CamelliaEffect", link);
        });
        Check("Pair recovers its battle spell", "Camellia to Kagari after the send", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Add(76072561, 0, CardLocation.Extra);
            var kagari = f.Add(63288574, 0, CardLocation.Extra);
            f.Add(63013339, 0, CardLocation.MonsterZone, 5);
            f.Add(9726841, 0, CardLocation.Grave);
            f.Duel.MainPhase.SpecialSummonableCards.Add(kagari);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            return Read(Read(f.Bot, "committedRoute"), "Offer") == kagari;
        });
        Check("Search before spending the normal summon", "offered starter beats a setup", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            foreach (int id in new[] { 76072561, 63288574, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            var rota = f.Add(32807848, 0, CardLocation.Hand);
            f.Duel.MainPhase.SummonableCards.Add(f.Add(37351134, 0, CardLocation.Hand));
            f.Duel.MainPhase.ActivableCards.Add(rota);
            // This checkout stores the wire index on the card. Newer dispatchers store it on the offer.
            var indexes = typeof(MainPhase).GetProperty("ActivableIndexes");
            if (indexes != null)
                ((IList<int>)indexes.GetValue(f.Duel.MainPhase, null)).Add(0);
            else
                ((IDictionary<int, int>)typeof(ClientCard).GetProperty("ActionActivateIndex").GetValue(rota, null))[0] = 0;
            f.Duel.MainPhase.ActivableDescs.Add(0);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            return Read(Read(f.Bot, "committedRoute"), "Offer") == rota;
        });
        Check("Power defends lethal with other cards at risk", "Daru T2, no inherited attributes", "True", () =>
        {
            var f = new Fixture(2);
            f.Duel.Phase = DuelPhase.Battle;
            f.Duel.Fields[0].LifePoints = 1700;
            f.Duel.Fields[0].UnderAttack = true;
            var power = f.Add(71599346, 0, CardLocation.SpellZone);
            power.Position = (int)CardPosition.FaceDownDefence;
            f.Add(98338153, 0, CardLocation.SpellZone, 1);
            var attacker = f.Add(4881365, 1, CardLocation.MonsterZone);
            f.Duel.Fields[1].BattlingMonster = attacker;
            if (f.Offer(power) != 0) return false;
            var other = f.Add(89631139, 1, CardLocation.MonsterZone, 1);
            return f.Bot.OnSelectCard(
                new List<ClientCard> { other, attacker }, 1, 1, HintMsg.Remove, false).Single() == attacker;
        });
        Check("Power counts only this turn's resolved attributes", "opponent turn with a board", "True", () =>
        {
            var f = new Fixture(2);
            var power = f.Add(71599346, 0, CardLocation.SpellZone);
            power.Position = (int)CardPosition.FaceDownDefence;
            var raye = f.Add(26077389, 0, CardLocation.Grave);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            foreach (var c in new[] { raye, zero })
            {
                if (!f.Bot.OnPreActivate(c)) return false;
                f.Bot.OnChaining(0, c);
                f.Chain(c, 1);
                f.Bot.OnChainSolved(1);
                f.Duel.CurrentChain.Clear();
                f.Duel.CurrentChainInfo.Clear();
                f.Bot.OnChainEnd();
                if (c == raye && f.Handler("PowerEffect", power)) return false;
            }
            if (!f.Handler("PowerEffect", power)) return false;
            f.Duel.Turn++;
            f.Bot.OnNewTurn();
            return !f.Handler("PowerEffect", power);
        });
        Check("Widow answers Queen below protected Alligator", "Daru T2, chain links 1 and 2", "True", () =>
        {
            var f = new Fixture(2);
            var queen = f.Add(26311506, 1, CardLocation.MonsterZone);
            var knight = f.Add(4881365, 1, CardLocation.MonsterZone, 1);
            var widow = f.Add(98338153, 0, CardLocation.SpellZone);
            widow.Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { 63166095, 20508881, 38817296 }) f.Add(id, 0, CardLocation.Grave);
            f.Chain(queen, 0);
            f.Chain(knight, 1);
            if ((bool)Call(f.Bot, "IsWidowTarget", knight) || f.Offer(widow) != 0) return false;
            return f.AI.GetSelectedCards().Select(new List<ClientCard> { knight, queen }, 1, 1).Single() == queen &&
                f.Bot.OnSelectYesNo(98338152 * 16);
        });
        Check("Queen protection is conditional", "field effect and public codes", "True", () =>
        {
            var f = new Fixture(2);
            var queen = f.Add(26311506, 1, CardLocation.MonsterZone);
            var knight = f.Add(4881365, 1, CardLocation.MonsterZone, 1);
            var other = f.Add(23434538, 1, CardLocation.MonsterZone, 2);
            if ((bool)Call(f.Bot, "CanTargetWithMonsterEffect", knight) ||
                !(bool)Call(f.Bot, "CanTargetWithMonsterEffect", other)) return false;
            Set(queen, "Disabled", 1);
            return (bool)Call(f.Bot, "IsWidowTarget", knight);
        });
        Check("Zero removes direct attacker on Wizard", "Daru T2, non-targeting trade", "True", () =>
        {
            var f = new Fixture(2);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(26311506, 0, CardLocation.MonsterZone, 2);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            var knight = f.Add(4881365, 1, CardLocation.MonsterZone);
            var rocket = f.Add(4040906, 1, CardLocation.MonsterZone, 1);
            f.Chain(f.Add(40235813, 1, CardLocation.SpellZone), 0);
            if (!f.Handler("ZeroEffect", zero, 1) || !f.Bot.OnSelectYesNo(76072561 * 16 + 2)) return false;
            var cards = new List<ClientCard> { rocket, knight };
            return ((IList<ClientCard>)Call(f.Bot, "SelectZeroDestroyTarget", cards, 1, 1)).Single() == knight &&
                (bool)Call(f.Bot, "ResistsDestruction", rocket);
        });
        Check("Raye recovers value before second Dice", "Daru T2, one banished and one still in GY", "True", () =>
        {
            var f = new Fixture(2);
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            var kagari = f.Add(63288574, 0, CardLocation.Extra);
            var amatsu = f.Add(25072579, 0, CardLocation.Extra, 1);
            f.Add(63166095, 0, CardLocation.Grave);
            f.Add(76630812, 1, CardLocation.Grave);
            f.Chain(f.Add(76630812, 1, CardLocation.Removed), 1, raye);
            f.Duel.ChainTargets.Add(raye);
            if (!f.Handler("RayeEffect", raye)) return false;
            return f.AI.GetSelectedCards().Select(new List<ClientCard> { amatsu, kagari }, 1, 1).Single() == kagari;
        });
        Check("Widow never forced onto Zero", "Blue-Eyes T4, Azure-Eyes summon effect", "True", () =>
        {
            var f = new Fixture(4, 0);
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var azure = f.Add(40908371, 1, CardLocation.MonsterZone);
            var widow = f.Add(98338153, 0, CardLocation.Hand);
            f.Chain(azure, 0);
            f.Bot.OnChainSolved(1);
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            return !f.Bot.OnPreActivate(widow) && !(bool)Call(f.Bot, "IsWidowTarget", azure);
        });
        Check("Azure-Eyes protects only dragons present at resolution", "Blue-Eyes T4-T5", "True", () =>
        {
            var f = new Fixture(4, 0);
            var azure = f.Add(40908371, 1, CardLocation.MonsterZone);
            var early = f.Add(89631139, 1, CardLocation.MonsterZone, 1);
            f.Chain(azure, 0);
            f.Bot.OnChainSolved(1);
            f.Duel.Turn++;
            var late = f.Add(89631139, 1, CardLocation.MonsterZone, 2);
            bool protectedEarly = !(bool)Call(f.Bot, "CanTargetWithMonsterEffect", early);
            bool lateAllowed = (bool)Call(f.Bot, "CanTargetWithMonsterEffect", late);
            f.Duel.Turn++;
            return protectedEarly && lateAllowed && (bool)Call(f.Bot, "CanTargetWithMonsterEffect", early);
        });
        Check("Negated or standby Azure-Eyes grants no shield", "distinct Lua offsets", "True", () =>
        {
            var f = new Fixture(5);
            var azure = f.Add(40908371, 1, CardLocation.MonsterZone);
            f.Chain(azure, 0);
            f.Duel.NegatedChainIndexList.Add(1);
            f.Bot.OnChainSolved(1);
            f.Chain(azure, 1);
            f.Bot.OnChainSolved(2);
            return (bool)Call(f.Bot, "CanTargetWithMonsterEffect", azure);
        });
        Check("Multirole recycle still needs Shizuku", "intentional self target only", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.End;
            f.Add(24010609, 0, CardLocation.SpellZone);
            var widow = f.Add(98338152, 0, CardLocation.Hand);
            if (f.Bot.OnPreActivate(widow)) return false;
            f.Add(90673288, 0, CardLocation.MonsterZone, 5);
            return f.Bot.OnPreActivate(widow) && f.Handler("WidowAnchorEndPhaseEffect", widow);
        });
        Check("Raye chooses recovery over an unusable Kaina", "Blue-Eyes T5", "True", () =>
        {
            var f = new Fixture(5);
            f.Duel.Phase = DuelPhase.Battle;
            var raye = f.Add(26077387, 0, CardLocation.MonsterZone);
            var kagari = f.Add(63288573, 0, CardLocation.Extra);
            var kaina = f.Add(12421694, 0, CardLocation.Extra);
            f.Add(63166095, 0, CardLocation.Grave);
            f.Chain(f.Add(40908371, 1, CardLocation.MonsterZone), 0);
            f.Bot.OnChainSolved(1);
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            f.Bot.SetCard(ExecutorType.Activate, raye, raye.Id * 16);
            Call(f.Bot, "RayeSelectTarget");
            return f.AI.GetSelectedCards().Select(new List<ClientCard> { kaina, kagari }, 1, 1).Single() == kagari;
        });
        Check("Zero can remove an activating field with follow-up", "Archfiend T3, no set counter", "True", () =>
        {
            var f = new Fixture(3);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(26077387, 0, CardLocation.Grave);
            f.Add(37351133, 0, CardLocation.Grave);
            var field = f.Add(90764871, 1, CardLocation.SpellZone, 5);
            f.Chain(field, 0);
            return f.Handler("ZeroEffect", zero, 1) && Call(f.Bot, "GetBestZeroDestroyTarget") == field;
        });
        Check("Shifter blocks Linkage through the following turn", "Kashtira T1-T2", "True", () =>
        {
            var f = new Fixture(1);
            var linkage = f.Add(9726841, 0, CardLocation.Hand);
            f.Chain(f.Add(91800273, 1, CardLocation.Grave), 0);
            f.Bot.OnChainSolved(1);
            f.Duel.Turn = 2;
            if (f.Bot.OnPreActivate(linkage)) return false;
            f.Duel.Turn = 3;
            return !(bool)Call(f.Bot, "GraveRedirectActive");
        });
        Check("Arise-Heart redirect ends on removal", "live replacement", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(48626373, 1, CardLocation.MonsterZone);
            if (!(bool)Call(f.Bot, "GraveRedirectActive")) return false;
            f.Duel.Fields[1].MonsterZone[0] = null;
            return !(bool)Call(f.Bot, "GraveRedirectActive");
        });
        Check("Reject lethal reflection only", "Burn T9, 1300 LP", "True", () =>
        {
            var f = new Fixture(9, 0);
            f.Duel.Fields[0].LifePoints = 1300;
            var shizuku = f.Add(90673288, 0, CardLocation.MonsterZone, 5);
            var bounder = f.Add(2851070, 1, CardLocation.MonsterZone, 1);
            var other = f.Add(23434538, 1, CardLocation.MonsterZone, 2);
            if (f.Bot.OnPreBattleBetween(shizuku, bounder) || !f.Bot.OnPreBattleBetween(shizuku, other)) return false;
            bounder.Position = (int)CardPosition.FaceUpDefence;
            return !(bool)Call(f.Bot, "LethalReflection", shizuku, bounder);
        });
        Check("Reserve the fifth spell zone", "Burn T9", "True", () =>
        {
            var f = new Fixture(9, 0);
            f.Duel.Phase = DuelPhase.Main2;
            for (int i = 0; i < 3; i++) f.Add(98338152, 0, CardLocation.SpellZone, i);
            if (!(bool)Call(f.Bot, "CanSetInteraction")) return false;
            f.Add(51227866, 0, CardLocation.SpellZone, 3);
            return !(bool)Call(f.Bot, "CanSetInteraction");
        });
        Check("Avoid stranded link in a three-body cleanup", "no second link available", "False", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Main2;
            f.Add(63166095, 0, CardLocation.Hand);
            f.Add(63288573, 0, CardLocation.MonsterZone, 5);
            f.Add(31386180, 0, CardLocation.MonsterZone, 1);
            f.Add(37351133, 0, CardLocation.MonsterZone, 2);
            var zeke = f.Add(75147529, 0, CardLocation.Extra);
            f.Duel.MainPhase.SpecialSummonableCards.Add(zeke);
            f.Bot.SetCard(ExecutorType.SpSummon, zeke, -1);
            return Call(f.Bot, "ClearMainZonesAfterBattle");
        });
        Check("Zero escapes Drillbeam before Maxx C", "Apophis T2, both offered", "1", () =>
        {
            var f = new Fixture(2);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var maxx = f.Add(23434538, 0, CardLocation.Hand);
            f.Add(26077387, 0, CardLocation.Grave);
            f.Add(37351133, 0, CardLocation.Grave);
            f.Chain(f.Add(29095457, 1, CardLocation.SpellZone), 0, zero);
            f.Duel.ChainTargets.Add(zero);
            return f.AI.OnSelectChain(new[] { maxx, zero },
                new[] { maxx.Id * 16, zero.Id * 16 + 1 }, new[] { false, false });
        });
        Check("Widow takes activating Beryl with no other backrow", "opponent Main, three spells", "True", () =>
        {
            var f = new Fixture(2);
            var widow = f.Add(98338152, 0, CardLocation.SpellZone);
            widow.Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { 63166095, 51227866, 34433770 })
                f.Add(id, 0, CardLocation.Grave);
            f.Chain(f.Add(63198739, 1, CardLocation.MonsterZone), 0);
            return f.Offer(widow) == 0 && f.Bot.OnSelectYesNo(98338152 * 16);
        });
        Check("Zero takes a set blocker after splitting", "c76072561 offset 2, unknown identity", "True", () =>
        {
            var f = new Fixture(2, 0);
            var set = new ClientCard(0, CardLocation.MonsterZone, 0,
                (int)CardPosition.FaceDownDefence) { Controller = 1 };
            f.Duel.Fields[1].MonsterZone[0] = set;
            var own = f.Add(26077387, 0, CardLocation.MonsterZone);
            if (!f.Bot.OnSelectYesNo(76072561 * 16 + 2)) return false;
            var cards = new List<ClientCard> { own, set };
            var selected = (IList<ClientCard>)Call(f.Bot, "SelectZeroDestroyTarget", cards, 1, 1);
            return selected.Count == 1 && selected[0] == set;
        });
        Check("Zero passes with only our cards", "No opponent field", "False", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(26077387, 0, CardLocation.MonsterZone);
            return f.Bot.OnSelectYesNo(76072561 * 16 + 2);
        });
        Check("Zero keeps a valid planned answer through resolution", "Existing target still live, chain bonus gone", "True", () =>
        {
            var f = new Fixture(5, 1);
            var planned = f.Add(89631139, 1, CardLocation.MonsterZone);
            var other = f.Add(18940556, 1, CardLocation.MonsterZone, 1);
            typeof(SkyStriker2026Executor).GetField("ZeroDestroyTarget", Flags).SetValue(f.Bot, planned);
            if (!f.Bot.OnSelectYesNo(76072561 * 16 + 2)) return false;
            var offered = new List<ClientCard> { other, planned };
            return ((IList<ClientCard>)Call(f.Bot, "SelectZeroDestroyTarget", offered, 1, 1)).Single() == planned;
        });
        Check("Temporary negation permits removal without a redundant negate", "Tyranno and Winda", "True", () =>
        {
            var f = new Fixture(2, 0);
            var tyranno = f.Add(18940556, 1, CardLocation.MonsterZone);
            var winda = f.Add(94977269, 1, CardLocation.MonsterZone, 1);
            Set(tyranno, "Disabled", 1);
            Set(winda, "Disabled", 1);
            return Call(f.Bot, "GetBestTacticalMonsterTarget", true) == null &&
                (int)Call(f.Bot, "GetLemnisgateBounceValue", tyranno) >= 2500 &&
                (int)Call(f.Bot, "GetRemovalThreatScore", winda) > (int)Call(f.Bot, "GetObservedThreatScore", winda);
        });
        Check("Hold Fallen against an equip alone on the opponent turn", "No removal follow-up", "0", () =>
        {
            var f = new Fixture(3, 1);
            var equip = f.Add(89812483, 1, CardLocation.SpellZone);
            equip.SetEquipTarget(f.Add(27268998, 1, CardLocation.MonsterZone));
            return Call(f.Bot, "GetSpellTrapDestructionScore", equip);
        });
        Check("Winda blocks destruction until disabled", "c94977269 e3, e4", "True", () =>
        {
            var f = new Fixture(2, 0);
            var winda = f.Add(94977269, 1, CardLocation.MonsterZone);
            var score = (int)Call(f.Bot, "GetObservedThreatScore", winda);
            if (f.Bot.OnSelectYesNo(76072561 * 16 + 2) ||
                (bool)Call(f.Bot, "IsLiveAzaleaDestroyTarget", winda)) return false;
            Set(winda, "Disabled", 1);
            return f.Bot.OnSelectYesNo(76072561 * 16 + 2) &&
                (bool)Call(f.Bot, "IsLiveAzaleaDestroyTarget", winda) &&
                (int)Call(f.Bot, "GetObservedThreatScore", winda) < score;
        });
        Check("A fresh shield invalidates the previous Zero target", "Max Metalmorph attached after activation", "True", () =>
        {
            var f = new Fixture(2, 0);
            var boss = f.Add(80870883, 1, CardLocation.MonsterZone);
            if (!f.Bot.OnSelectYesNo(76072561 * 16 + 2)) return false;
            var equip = f.Add(89812483, 1, CardLocation.SpellZone);
            equip.SetEquipTarget(boss);
            Set(boss, "Disabled", 1);
            var cards = new List<ClientCard> { boss, equip };
            var selected = (IList<ClientCard>)Call(f.Bot, "SelectZeroDestroyTarget", cards, 1, 1);
            if (selected.Single() != equip || (bool)Call(f.Bot, "CanDestroyWithFallen", boss)) return false;
            Set(equip, "Disabled", 1);
            return (bool)Call(f.Bot, "CanDestroyWithFallen", boss);
        });
        Check("MST strips protection before guessing at a set card", "Max Metalmorph on a monster in Main1", "True", () =>
        {
            var f = new Fixture(2, 0);
            var set = new ClientCard(0, CardLocation.SpellZone, 0,
                (int)CardPosition.FaceDownDefence) { Controller = 1 };
            f.Duel.Fields[1].SpellZone[0] = set;
            var equip = f.Add(89812483, 1, CardLocation.SpellZone, 1);
            equip.SetEquipTarget(f.Add(80870883, 1, CardLocation.MonsterZone));
            if (!f.Handler("MysticalSpaceTyphoonEffect", f.Add(5318639, 0, CardLocation.Hand))) return false;
            return f.AI.GetSelectedCards().Select(new List<ClientCard> { set, equip }, 1, 1).Single() == equip;
        });
        Check("Hu-Li protects its archetype across the field", "Equip on Ni-Ni, c6327734 protects both", "True", () =>
        {
            var f = new Fixture(2, 0);
            var hu = f.Add(6327734, 1, CardLocation.MonsterZone);
            var ni = f.Add(54862960, 1, CardLocation.MonsterZone, 1);
            var equip = f.Add(43527730, 1, CardLocation.SpellZone);
            equip.SetEquipTarget(ni);
            if ((bool)Call(f.Bot, "CanDestroyWithFallen", ni) ||
                (bool)Call(f.Bot, "IsLiveAzaleaDestroyTarget", equip) ||
                Call(f.Bot, "GetBestTacticalMonsterTarget", true) != null ||
                Call(f.Bot, "GetBestZeroDestroyTarget") != hu) return false;
            Set(hu, "Disabled", 1);
            return (bool)Call(f.Bot, "CanDestroyWithFallen", ni) &&
                (bool)Call(f.Bot, "IsLiveAzaleaDestroyTarget", equip);
        });
        Check("Zeke avoids a self-banish when only the opponent is protected", "c75147529 target required", "False", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(55410871, 1, CardLocation.MonsterZone);
            return f.Handler("ZekeEffect", f.Add(75147529, 0, CardLocation.MonsterZone));
        });
        Check("Lemnisgate can return Chaos MAX through protection", "No targeting at field return", "True", () =>
        {
            var f = new Fixture(2, 0);
            var boss = f.Add(55410871, 1, CardLocation.MonsterZone);
            var body = f.Add(89631139, 1, CardLocation.MonsterZone, 1);
            var selected = (IList<ClientCard>)Call(f.Bot, "SelectLemnisgateBounceTargets",
                new List<ClientCard> { body, boss }, 1, 1);
            return selected.Single() == boss && (int)Call(f.Bot, "GetLemnisgateBounceValue", boss) >= 2500 &&
                (int)Call(f.Bot, "GetZeroDestroyScore", boss) == 0;
        });
        Check("Switch objectives as the public board changes", "Same turn, no hidden information", "Survive,BreakBoard,Control,Rebuild,Finish", () =>
        {
            var f = new Fixture(4, 0);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Duel.Fields[0].LifePoints = 2500;
            var goals = new List<object> { Call(f.Bot, "CurrentGoal") };
            f.Duel.Fields[0].LifePoints = 8000;
            goals.Add(Call(f.Bot, "CurrentGoal"));
            f.Duel.Fields[1].MonsterZone[0] = null;
            f.Add(26077387, 0, CardLocation.Hand);
            goals.Add(Call(f.Bot, "CurrentGoal"));
            f.Duel.Fields[0].Hand.Clear();
            goals.Add(Call(f.Bot, "CurrentGoal"));
            goals.Add(Call(f.Bot, "ChooseGoal", true, true, true, false));
            return string.Join(",", goals);
        });
        Check("Reserve live Lemnisgate only with two pairs in Main 2", "Count both grave resources", "False,False,True", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(34433770, 0, CardLocation.Hand);
            f.Add(26077387, 0, CardLocation.Grave);
            f.Add(63166095, 0, CardLocation.Grave);
            var values = new List<object> { Call(f.Bot, "CanSetLemnisgate") };
            f.Duel.Phase = DuelPhase.Main2;
            values.Add(Call(f.Bot, "CanSetLemnisgate"));
            f.Add(37351133, 0, CardLocation.Grave);
            f.Add(9726840, 0, CardLocation.Grave);
            values.Add(Call(f.Bot, "CanSetLemnisgate"));
            return string.Join(",", values);
        });
        Check("Duster: salvage Shark by banishing public Snow", "232745 turn 5; offers reconstructed; Snow public in GY", "0", () =>
        {
            var f = new Fixture(5);
            var shark = f.Add(51227866, 0, CardLocation.SpellZone);
            shark.Position = (int)CardPosition.FaceDownDefence;
            f.Add(55623480, 1, CardLocation.Grave);
            f.Chain(f.Add(18144506, 1, CardLocation.SpellZone), 0);
            return f.Offer(shark);
        });
        Check("Duster: no monster means no profitable Crown or Widow", "232745 turn 5 empty enemy MZ; hypothetical offers are negative robustness only", "-1", () =>
        {
            var f = new Fixture(5);
            f.Chain(f.Add(18144506, 1, CardLocation.SpellZone), 0);
            return f.Offer(f.Add(98829635, 0, CardLocation.SpellZone, 0),
                f.Add(98338152, 0, CardLocation.SpellZone, 1));
        });
        Check("Lumina revival: Ultimate field mode chains before extension", "232745 turn 15 Main1; matching script offset 0", "0", () =>
        {
            ClientCard sky; var f = Ultimate(95503687, 0, out sky);
            return f.Offer(sky);
        });
        Check("Michael banish: protect own MZ body immediately", "232745 turn 15 target Raye; matching script offset 0", "0", () =>
        {
            ClientCard sky; var f = Ultimate(4779823, 0, out sky);
            return f.Offer(sky);
        });
        Check("Lumina end mill is not its revival", "negative variant: offset 1 End Phase, no target", "-1", () =>
        {
            ClientCard sky; var f = Ultimate(95503687, 1, out sky);
            f.Duel.CurrentChainInfo.Last().Targets.Clear();
            f.Duel.Phase = DuelPhase.End;
            return f.Offer(sky);
        });
        Check("Unavailable Crown cannot veto an offered Widow", "dispatcher negative: Crown exists but is absent from legal offers", "0", () =>
        {
            var f = new Fixture();
            var raiden = f.Add(77558536, 1, CardLocation.MonsterZone);
            f.Chain(raiden, 0);
            f.Add(98829635, 0, CardLocation.SpellZone, 0);
            var widow = f.Add(98338152, 0, CardLocation.SpellZone, 1);
            return f.Offer(widow);
        });
        Check("Inconclusive plan is not a veto over Engage", "232745 repeated considered=4; projection cannot price missing targets", "True", () =>
        {
            var f = new Fixture(14, 0);
            f.Add(63288573, 0, CardLocation.MonsterZone, 5);
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            f.Add(98338152, 0, CardLocation.Hand);
            f.Add(77558536, 1, CardLocation.MonsterZone);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726840) });
            f.Duel.MainPhase.ActivableIndexes.Add(f.Duel.MainPhase.ActivableCards.Count);
            f.Duel.MainPhase.ActivableCards.Add(engage);
            return f.Handler("EngageEffect", engage);
        });
        Check("Battle lethal preserves Upstart and Engage", "controlled variant: 2000 attacker vs 1500 LP, empty board", "False/False", () =>
        {
            var f = new Fixture(14, 0);
            f.Duel.Fields[1].LifePoints = 1500;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            Set(zero, "Attack", 2000);
            var upstart = f.Add(70368879, 0, CardLocation.Hand);
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            return f.Handler("UpstartGoblinEffect", upstart) + "/" +
                f.Bot.OnPreActivate(engage);
        });
        Check("Unknown defense does not manufacture proven lethal", "negative variant: unknown facedown monster", "True", () =>
        {
            var f = new Fixture(14, 0);
            f.Duel.Fields[1].LifePoints = 1500;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Duel.Fields[1].MonsterZone[0] = new ClientCard(0, CardLocation.MonsterZone, 0,
                (int)CardPosition.FaceDownDefence) { Controller = 1 };
            return f.Bot.OnPreActivate(f.Add(63166095, 0, CardLocation.Hand));
        });
        Check("Two attackers prefer battle over a draw", "controlled supported line: Raye + Roze = 3000 vs 2500 LP", "ToBattlePhase", () =>
        {
            var f = new Fixture(14, 0);
            f.Duel.Fields[1].LifePoints = 2500;
            f.Add(26077387, 0, CardLocation.MonsterZone, 0);
            f.Add(37351133, 0, CardLocation.MonsterZone, 1);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableIndexes.Add(f.Duel.MainPhase.ActivableCards.Count);
            f.Duel.MainPhase.ActivableCards.Add(draw);
            f.Duel.MainPhase.ActivableDescs.Add(draw.Id * 16);
            f.Duel.MainPhase.CanBattlePhase = true;
            return f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action;
        });
        Check("Known blocker plus remaining attacker is lethal", "controlled supported line: 3000 destroys 2500 normal Fusion then 1500 direct vs 2000 LP", "False", () =>
        {
            var f = new Fixture(14, 0);
            f.Duel.Fields[1].LifePoints = 2000;
            var attacker = f.Add(63288573, 0, CardLocation.MonsterZone, 5);
            Set(attacker, "Attack", 3000);
            f.Add(26077387, 0, CardLocation.MonsterZone, 0);
            var defender = f.Add(41462083, 1, CardLocation.MonsterZone);
            Set(defender, "Attack", 2500);
            return f.Handler("UpstartGoblinEffect", f.Add(70368879, 0, CardLocation.Hand));
        });
        Check("Lemnisgate bounce defers to free safe battle", "controlled variant: 3000 Kagari vs 2500 normal Fusion, no enemy backrow", "False", () =>
        {
            var f = new Fixture(14, 0);
            var kagari = f.Add(63288573, 0, CardLocation.MonsterZone, 5);
            Set(kagari, "Attack", 3000);
            f.Add(41462083, 1, CardLocation.MonsterZone); // Thousand Dragon, normal Fusion
            foreach (int id in new[] { 98338152, 51227866, 76072561, 90673288 })
                f.Add(id, 0, CardLocation.Grave);
            return f.Handler("LemnisgateEffect", f.Add(34433770, 0, CardLocation.Hand));
        });
        Check("Lemnisgate GY cannot replace a fresh attacking Kagari for free value", "negative variant: opponent battle, no endangered material; Blue-Eyes weaker than Kagari", "False", () =>
        {
            var f = new Fixture(15);
            f.Duel.Phase = DuelPhase.BattleStart;
            var kagari = f.Add(63288573, 0, CardLocation.MonsterZone, 5);
            Set(kagari, "Attack", 4000);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(12421694, 0, CardLocation.Extra);
            return f.Handler("LemnisgateEffect", f.Add(34433770, 0, CardLocation.Grave));
        });
        Check("Lemnisgate GY keeps normal Main Phase link free", "matches existing native lemn-grave fixture", "False", () =>
        {
            var f = new Fixture(14, 0);
            f.Add(52340445, 0, CardLocation.MonsterZone);
            f.Add(63288573, 0, CardLocation.Extra);
            f.Add(63166095, 0, CardLocation.Grave);
            return f.Handler("LemnisgateEffect", f.Add(34433770, 0, CardLocation.Grave));
        });
        Check("Negated monster is not assumed harmless after destruction", "negative: disabled Shaddoll still has unmodeled GY trigger", "True", () =>
        {
            var f = new Fixture(14, 0);
            f.Duel.Fields[1].LifePoints = 100;
            var kagari = f.Add(63288573, 0, CardLocation.MonsterZone, 5);
            Set(kagari, "Attack", 4000);
            var construct = f.Add(20366274, 1, CardLocation.MonsterZone);
            Set(construct, "Disabled", 1);
            return f.Bot.OnPreActivate(f.Add(63166095, 0, CardLocation.Hand));
        });
        // Exercise the printed IDs in the December 19 Main Deck, plus an
        // off-list spell. Engine activation legality is tested separately.
        foreach (int id in new[] { 71599346, 63166095, 98338153, 34433770, 70368879,
            30271097, 32807848, 20508881, 5318639, 38817296, 55144522 })
        {
            Check("Alternate Linkage follows " + id, "pending spell, empty field", "True", () =>
            {
                var f = new Fixture(2, 0);
                f.Add(76072561, 0, CardLocation.Extra);
                var source = f.Add(id, 0, CardLocation.SpellZone);
                var linkage = f.Add(9726841, 0, CardLocation.Hand);
                f.Chain(source, 0);
                return f.Offer(linkage) == 0;
            });
        }
        Check("Send only the offered pending copy", "spell CL1, opponent CL2, alternate Linkage CL3", "True", () =>
        {
            var f = new Fixture(2, 0);
            var source = f.Add(98338153, 0, CardLocation.SpellZone);
            var other = f.Add(98338153, 0, CardLocation.SpellZone, 1);
            var linkage = f.Add(9726841, 0, CardLocation.SpellZone, 2);
            f.Chain(source, 0);
            f.Chain(f.Add(27548199, 1, CardLocation.MonsterZone), 0);
            f.Chain(linkage, 0);
            f.Duel.SolvingChainIndex = 3;
            var cards = new List<ClientCard> { other, source };
            var choice = f.Bot.OnSelectCard(cards, 1, 1, HintMsg.ToGrave, false);
            cards.Remove(source);
            return choice.Single() == source && Call(f.Bot, "PendingLinkageSpell", cards) == null;
        });
        Check("Skip ineligible Linkage sources", "persistent, trap, opposing, negated or resolved", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Chain(f.Add(35371948, 0, CardLocation.SpellZone, 5), 0);
            f.Chain(f.Add(81674782, 0, CardLocation.SpellZone), 0);
            f.Chain(f.Add(56747793, 0, CardLocation.SpellZone, 1), 0);
            f.Chain(f.Add(10045474, 0, CardLocation.SpellZone, 2), 0);
            f.Chain(f.Add(70368879, 1, CardLocation.SpellZone), 0);
            f.Chain(f.Add(32807848, 0, CardLocation.SpellZone, 3), 0);
            f.Duel.NegatedChainIndexList.Add(6);
            f.Chain(f.Add(63166095, 0, CardLocation.SpellZone, 4), 0);
            f.Duel.SolvingChainIndex = 7;
            return Call(f.Bot, "PendingLinkageSpell", new object[] { null }) == null;
        });
        Check("No spell send with occupied EMZ", "existing Ace must leave first", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Chain(f.Add(63166095, 0, CardLocation.SpellZone), 0);
            return Call(f.Bot, "PendingLinkageSpell", new object[] { null }) == null;
        });
        Check("Freshly set Linkage is not future battle fuel", "negative: only lethal with a Quick-Play set this turn", "True", () =>
        {
            var f = new Fixture(14, 0);
            f.Duel.Fields[1].LifePoints = 7000;
            f.Add(8491308, 0, CardLocation.MonsterZone, 5);
            f.Add(63288573, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(26077387, 0, CardLocation.Grave);
            f.Add(37351133, 0, CardLocation.Grave);
            var linkage = f.Add(9726840, 0, CardLocation.SpellZone);
            linkage.Position = (int)CardPosition.FaceDownDefence;
            f.Bot.OnMove(linkage, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
            return f.Bot.OnPreActivate(f.Add(63166095, 0, CardLocation.Hand));
        });
        Check("Lemnisgate GY accepts a real defensive timing gain", "positive: opponent Battle; weaker Shizuku converts to legal Kaina", "True", () =>
        {
            var f = new Fixture(15);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Add(90673288, 0, CardLocation.MonsterZone, 5);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(12421694, 0, CardLocation.Extra);
            return f.Handler("LemnisgateEffect", f.Add(34433770, 0, CardLocation.Grave));
        });
        Check("Lemnisgate keeps free battle plan after entering Battle", "native fixture found Main1 hold could become wasteful BattleStart activation", "False", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Add(89631139, 0, CardLocation.MonsterZone);
            f.Add(41462083, 1, CardLocation.MonsterZone);
            foreach (int id in new[] { 98338152, 51227866, 76072561, 90673288 })
                f.Add(id, 0, CardLocation.Grave);
            return f.Handler("LemnisgateEffect", f.Add(34433770, 0, CardLocation.Hand));
        });
    }
    private static void LiveChecks()
    {
        Check("Reprice Engage after a higher link", "resolved starter, negated starter and limited offer", "True", () =>
        {
            for (int mode = 0; mode < 3; mode++)
            {
                var f = new Fixture(1, 0);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(98338153) });
                f.Add(32807848, 0, CardLocation.Hand);
                var engage = f.Add(63166095, 0, CardLocation.Hand);
                if (!f.Handler("CommitEngageSearch", engage) ||
                    ((int[])Read(f.Bot, "pendingEngageOrder")).First(id => id == 26077387 || id == 98338152) != 26077387)
                    return false;
                f.Chain(engage, 0);
                f.Chain(f.Add(9726841, 0, CardLocation.SpellZone), 0);
                if (mode == 1) f.Duel.NegatedChainIndexList.Add(2);
                else f.Add(76072561, 0, CardLocation.MonsterZone, 5);
                f.Duel.SolvingChainIndex = 1;
                var raye = f.Add(26077389, 0, CardLocation.Deck);
                var widow = f.Add(98338153, 0, CardLocation.Deck);
                var offered = new List<ClientCard> { raye };
                if (mode != 2) offered.Insert(0, widow);
                if (f.Bot.OnSelectCard(offered, 1, 1, HintMsg.AddToHand, false).Single() !=
                    (mode == 0 ? widow : raye) || Read(f.Bot, "pendingEngageOrder") != null) return false;
            }
            return true;
        });
        if (Environment.GetEnvironmentVariable("SKYSTRIKER_LIVE_EXPANSIONS") == "1")
            Check("Public Fusion material pool", "live expansion, grave effect, wrong phase and declaration budget", "True", () =>
            {
                for (int mode = 0; mode < 5; mode++)
                {
                    var f = new Fixture(3, 0);
                    if (mode != 2) f.Duel.Phase = DuelPhase.BattleStart;
                    var activation = new ClientCard(101308066, mode == 1 ? CardLocation.Grave : CardLocation.SpellZone,
                        0, (int)CardPosition.FaceUpAttack) { Controller = 1 };
                    var enemy = f.Add(26077389, 1, CardLocation.MonsterZone);
                    f.Add(8491309, 0, CardLocation.MonsterZone, 5);
                    f.Add(63288574, 0, CardLocation.Extra);
                    var chain = f.Chain(activation, mode == 1 ? 1 : 0);
                    if (mode == 4) f.Duel.NegatedChainIndexList.Add(1);
                    bool threat = mode == 0 || mode == 3;
                    if (mode != 4 && Call(f.Bot, "ForecastImpact", chain).ToString().Contains("FusionMaterial") != threat)
                        return false;
                    var linkage = f.Add(9726841, 0, CardLocation.Hand);
                    if (threat && f.Handler("LinkageEffect", linkage)) return false;
                    var paid = (List<CardAttribute>)Read(f.Bot, "PowerAttributes");
                    paid.Add(CardAttribute.Fire);
                    if (mode != 3) paid.Add(CardAttribute.Dark);
                    var power = f.Add(71599346, 0, CardLocation.Hand);
                    if (threat)
                    {
                        if (f.Offer(linkage, power) != (mode == 0 ? 1 : -1) ||
                            mode == 0 && Read(f.Bot, "PowerTarget") != enemy) return false;
                    }
                    else if (f.Handler("PowerEffect", power)) return false;
                }
                return true;
            });
        Check("Visible token replaces destruction of listed monsters", "guard follows the resolving token only", "True", () =>
        {
            var f = new Fixture(2, 1);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            var attacker = f.Add(77482666, 1, CardLocation.MonsterZone);
            Set(attacker, "Attack", 2100);
            Set(attacker, "Disabled", 1);
            var spell = f.Add(3129527, 1, CardLocation.SpellZone);
            f.Chain(spell, 0);
            f.Duel.SolvingChainIndex = 1;
            var token = f.Add(3129528, 1, CardLocation.MonsterZone, 1);
            Set(token, "Position", (int)CardPosition.FaceUpDefence);
            f.Bot.OnMove(token, 1, 0, 1, (int)CardLocation.MonsterZone);
            f.Duel.SolvingChainIndex = 0;
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            f.Duel.Fields[1].SpellZone[0] = null;
            if (!(bool)Call(f.Bot, "ResistsDestruction", attacker) ||
                f.Handler("ZeroEffect", zero, 1)) return false;
            var other = f.Add(89631139, 1, CardLocation.MonsterZone, 2);
            if ((bool)Call(f.Bot, "ResistsDestruction", other)) return false;
            Set(token, "Disabled", 1);
            if ((bool)Call(f.Bot, "ResistsDestruction", attacker)) return false;
            Set(token, "Disabled", 0);
            f.Bot.OnMove(token, 1, (int)CardLocation.MonsterZone, 1, 0);
            return !(bool)Call(f.Bot, "ResistsDestruction", attacker);
        });
        Check("Reserve the last Linkage only with live payment", "Main 2 closing plan, then occupied main zone", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Main2;
            f.Duel.MainPhase.CanEndPhase = true;
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Duel.MainPhase.SpellSetableCards.Add(f.Add(9726841, 0, CardLocation.Hand));
            if ((bool)Call(f.Bot, "SetLinkage")) return false;
            f.Add(25072579, 0, CardLocation.MonsterZone, 5);
            if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.SetSpell)
                return false;
            f.Add(26077389, 0, CardLocation.MonsterZone);
            return !(bool)Call(f.Bot, "SetLinkage");
        });
        Check("Set Linkage replaces a fixed target", "single-target banish, then negated", "True", () =>
        {
            var f = new Fixture(4);
            var link = f.Add(9726841, 0, CardLocation.SpellZone);
            link.Position = (int)CardPosition.FaceDownDefence;
            var body = f.Add(25072579, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Chain(f.Add(4779823, 1, CardLocation.MonsterZone), 0, body);
            if (f.Offer(link) != 0 || Read(f.Bot, "LinkageOtkSendTarget") != body ||
                (int)Read(f.Bot, "BattleSummonTarget") != 76072561) return false;
            f.Duel.NegatedChainIndexList.Add(1);
            return !f.Handler("LinkageEffect", link);
        });
        Check("Use the attack stop before escaping removal", "room 103 T4, one Kagari left, no Shizuku", "True", () =>
        {
            var f = new Fixture(4);
            f.Duel.IsNewRule = f.Duel.IsNewRule2020 = true;
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Duel.Fields[0].LifePoints = 4100;
            var kaina = f.Add(12421694, 0, CardLocation.MonsterZone, 5);
            var attacker = f.Add(89631139, 1, CardLocation.MonsterZone);
            var grave = f.Add(34433770, 0, CardLocation.Grave);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Chain(f.Add(76630812, 1, CardLocation.Grave), 1, kaina);
            if (f.Offer(kaina, grave) != 0) return false;
            f.Chain(kaina, 0, attacker);
            if (f.Offer(grave) != 0 || Read(f.Bot, "LemnisgateLinkMaterial") != kaina ||
                (int)Read(f.Bot, "LemnisgateLinkDestination") != 63288573) return false;
            f.Duel.NegatedChainIndexList.Add(1);
            return !f.Handler("LemnisgateEffect", grave);
        });
        Check("Respect a visible counter to Ash", "a direct Lua negate releases the search source until the counter is stopped", "True", () =>
        {
            var f = new Fixture(2, 1);
            var field = f.Add(57103969, 1, CardLocation.SpellZone);
            f.Chain(field, 0);
            f.Chain(f.Add(14558127, 0, CardLocation.Hand), 0);
            if ((bool)Call(f.Bot, "CanDestroyWithFallen", field)) return false;
            f.Chain(f.Add(50954680, 1, CardLocation.MonsterZone), 0);
            if (!(bool)Call(f.Bot, "CanDestroyWithFallen", field)) return false;
            f.Duel.NegatedChainIndexList.Add(3);
            return !(bool)Call(f.Bot, "CanDestroyWithFallen", field);
        });
        Check("Recycle through a small defender", "two spells and two Aces make the last 400 matter", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 9000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(99171160, 1, CardLocation.MonsterZone);
            f.Add(34433770, 0, CardLocation.Hand);
            var spell = f.Add(9726841, 0, CardLocation.Hand);
            f.Add(10045474, 0, CardLocation.SpellZone, 0).Position = (int)CardPosition.FaceDownDefence;
            if ((int)Call(f.Bot, "ProjectHayateFinish") != 0) return false;
            var fuel = f.Add(98338153, 0, CardLocation.SpellZone, 1);
            fuel.Position = (int)CardPosition.FaceDownDefence;
            f.Duel.MainPhase.ActivableCards.Add(spell);
            f.Duel.MainPhase.ActivableDescs.Add(0);
            f.Duel.MainPhase.ActivableIndexes.Add(0);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            if (Read(f.Bot, "LinkageOtkSendTarget") != fuel ||
                (int)Read(f.Bot, "plannedLinkageDestination") != 63288573) return false;
            var b = new Fixture(3, 0);
            b.Duel.Phase = DuelPhase.Battle;
            b.Duel.Fields[1].LifePoints = 7500;
            b.Add(99171160, 1, CardLocation.MonsterZone);
            var zero = b.Add(76072561, 0, CardLocation.MonsterZone, 5);
            Set(zero, "Attack", 3000);
            b.Add(90673289, 0, CardLocation.Extra);
            b.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            b.Bot.GetType().GetField("KagariSummoned", Flags).SetValue(b.Bot, true);
            foreach (int id in new[] { 63288574, 8491309, 98338153 }) b.Add(id, 0, CardLocation.Grave);
            var bounce = b.Add(34433770, 0, CardLocation.Hand);
            if (b.Handler("LemnisgateEffect", bounce)) return false;
            b.Add(9726841, 0, CardLocation.Grave);
            return b.Handler("LemnisgateEffect", bounce);
        });
        Check("Price the defender before giving LP", "idle planner recovers Linkage for Hayate, rechecks higher LP", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134),
                NamedCard.Get(63166095), NamedCard.Get(9726841) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(99171160, 1, CardLocation.MonsterZone);
            f.Add(34433770, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            var spell = f.Add(9726841, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(spell);
            f.Duel.MainPhase.ActivableDescs.Add(0);
            f.Duel.MainPhase.ActivableIndexes.Add(0);
            if ((int)Call(f.Bot, "ProjectHayateFinish") < 8000) return false;
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            if ((int)Read(f.Bot, "plannedLinkageDestination") != 63288573) return false;
            f.Duel.Fields[1].LifePoints = 9000;
            return (int)Call(f.Bot, "ProjectHayateFinish") == 0;
        });
        Check("Opening Engage fills the missing role", "fuelled first Zero then Widow after setup, in both prompt orders", "True", () =>
        {
            foreach (bool established in new[] { true, false })
            {
                var f = new Fixture(1, 0);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841),
                    NamedCard.Get(98338153), NamedCard.Get(63166095), NamedCard.Get(26077389) });
                var main = f.Duel.MainPhase;
                var raye = f.Add(26077389, 0, CardLocation.Hand);
                main.SummonableCards.Add(raye);
                f.Add(10045474, 0, CardLocation.Hand);
                f.Add(14558127, 0, CardLocation.Hand);
                f.Add(76072561, 0, CardLocation.Extra);
                f.Add(63288574, 0, CardLocation.Extra);
                if (established)
                {
                    f.Add(76072561, 0, CardLocation.MonsterZone, 5);
                    f.Bot.GetType().GetField("ZeroSummoned", Flags).SetValue(f.Bot, true);
                    f.Bot.GetType().GetField("ZeroEffectSpent", Flags).SetValue(f.Bot, true);
                    foreach (int id in new[] { 63166095, 9726841, 5318639 }) f.Add(id, 0, CardLocation.Grave);
                }
                else main.SpellSetableCards.Add(f.Add(5318639, 0, CardLocation.Hand));
                var engage = f.Add(63166095, 0, CardLocation.Hand);
                main.ActivableCards.Add(engage);
                main.ActivableDescs.Add(0);
                main.ActivableIndexes.Add(0);
                f.AI.OnSelectIdleCmd(main);
                if (Read(f.Bot, "pendingEngageSource") != engage) return false;
                f.Chain(engage, 0);
                f.Duel.SolvingChainIndex = 1;
                var link = f.Add(9726841, 0, CardLocation.Deck);
                var widow = f.Add(98338153, 0, CardLocation.Deck);
                var offered = new List<ClientCard> { link, widow };
                if (!established) offered.Reverse();
                if (f.Bot.OnSelectCard(offered, 1, 1, HintMsg.AddToHand, false).Single() !=
                    (established ? widow : link)) return false;
            }
            return true;
        });
        Check("Price the last attack after Kagari", "3100 LP, either order, both boosts, keep a higher damage finish", "True", () =>
        {
            foreach (int mode in new[] { 0, 1, 2 })
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.BattleStart;
                f.Duel.Fields[1].LifePoints = mode == 2 ? 3000 : 3100;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841),
                    NamedCard.Get(9726841), NamedCard.Get(63166095), NamedCard.Get(98338153) });
                foreach (int id in new[] { 26077389, 37351134, 63166095, 34433770, 5318639, 70368879 })
                    f.Add(id, 0, CardLocation.Grave);
                f.Bot.GetType().GetField("KagariSummoned", Flags).SetValue(f.Bot, true);
                f.Bot.GetType().GetField("ZeroSummoned", Flags).SetValue(f.Bot, mode != 2);
                var kagari = f.Add(63288574, 0, CardLocation.MonsterZone, 5);
                kagari.Attacked = true;
                var link = f.Add(9726841, 0, CardLocation.Hand);
                var cards = new List<ClientCard>();
                foreach (int id in mode == 1 ? new[] { 8491309, 12421694 } : new[] { 12421694, 8491309 })
                    cards.Add(f.Add(id, 0, CardLocation.Extra));
                if (mode == 2) cards.Add(f.Add(76072561, 0, CardLocation.Extra));
                var route = Call(f.Bot, "GetBattleRoute", false);
                if ((int)Read(route, "Damage") != (mode == 2 ? 3000 : 2500) ||
                    !f.Handler("LinkageEffect", link)) return false;
                f.Chain(link, 0);
                f.Duel.SolvingChainIndex = 1;
                if (!f.Bot.OnSelectCard(cards, 1, 1, HintMsg.SpSummon, false).Single()
                    .IsCode(mode == 2 ? 76072561 : 8491308)) return false;
            }
            return true;
        });
        Check("Resolve the last Hayate send", "missing Raye, redundant spell, or grave replacement", "True", () =>
        {
            foreach (int mode in new[] { 0, 1, 2 })
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.Battle;
                f.Bot.GetType().GetField("KagariSummoned", Flags).SetValue(f.Bot, true);
                var deck = new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(9726841),
                    NamedCard.Get(63166095), NamedCard.Get(98338153) };
                if (mode == 0) deck.Add(NamedCard.Get(26077389));
                else f.Add(26077389, 0, CardLocation.Grave);
                f.Duel.Fields[0].SetInitialDeck(deck);
                foreach (int id in new[] { 9726841, 63166095, 34433770 }) f.Add(id, 0, CardLocation.Grave);
                var hayate = f.Add(8491309, 0, CardLocation.MonsterZone, 5);
                if (mode == 2) f.Bot.GetType().GetField("ShifterThroughTurn", Flags).SetValue(f.Bot, 3);
                if (f.Handler("HayateEffect", hayate) != (mode != 2)) return false;
                if (mode == 2) continue;
                var cards = deck.Select(c => f.Add(c.Id, 0, CardLocation.Deck)).ToList();
                var chosen = f.AI.OnSelectCard(cards, 1, 1, HintMsg.ToGrave, false);
                if (!chosen.Single().IsCode(mode == 0 ? 26077387 : 9726840)) return false;
            }
            return true;
        });
        Check("Follow the opening Linkage plan", "resolve with Zero offered or absent after chain", "True", () =>
        {
            foreach (bool missing in new[] { false, true })
            {
                var f = new Fixture(1, 0);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095), NamedCard.Get(9726841) });
                var zero = f.Add(76072561, 0, CardLocation.Extra);
                var kagari = f.Add(63288574, 0, CardLocation.Extra);
                f.Add(63288574, 0, CardLocation.Extra);
                f.Add(8491309, 0, CardLocation.Extra);
                f.Add(98338153, 0, CardLocation.Hand);
                f.Add(34433770, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
                var spell = f.Add(9726841, 0, CardLocation.Hand);
                f.Duel.MainPhase.ActivableCards.Add(spell);
                f.Duel.MainPhase.ActivableDescs.Add(0);
                f.Duel.MainPhase.ActivableIndexes.Add(0);
                f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                if ((int)Read(f.Bot, "plannedLinkageDestination") != 76072561) return false;
                f.Chain(spell, 0);
                f.Duel.SolvingChainIndex = 1;
                var offered = new List<ClientCard> { kagari };
                if (!missing) offered.Add(zero);
                var pick = f.Bot.OnSelectCard(offered, 1, 1, HintMsg.SpSummon, false);
                if (pick.Single() != (missing ? kagari : zero) ||
                    (int)Read(f.Bot, "plannedLinkageDestination") != 0) return false;
            }
            return true;
        });
        Check("Keep both Ace actions", "actual normal offer order and optional partner trigger", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(63166095) });
            var mill = f.Add(63013339, 0, CardLocation.Extra);
            f.Add(98338153, 0, CardLocation.Hand);
            foreach (int id in new[] { 76072561, 63288574, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            var roze = f.Add(37351134, 0, CardLocation.Hand);
            var raye = f.Add(26077389, 0, CardLocation.Hand);
            f.Duel.MainPhase.SummonableCards.Add(roze);
            f.Duel.MainPhase.SummonableCards.Add(raye);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            if (Read(Read(f.Bot, "committedRoute"), "Offer") != raye ||
                (double)Read(Read(f.Bot, "StrategicPlan"), "Score") == double.MinValue) return false;
            f.Duel.Fields[0].Hand.Remove(raye);
            f.Duel.MainPhase.SummonableCards.Clear();
            f.Add(26077389, 0, CardLocation.MonsterZone, 0);
            if (!f.Handler("RozeEffect", roze)) return false;
            f.Duel.Fields[0].Hand.Remove(roze);
            f.Add(37351134, 0, CardLocation.MonsterZone, 1);
            f.Duel.MainPhase.SpecialSummonableCards.Add(mill);
            return f.Handler("ConvertRecoveryPair", mill);
        });
        Check("No draw at the cost of the sole replacement", "search spent, then a second legal payment", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(5318639, 0, CardLocation.Grave);
            if (!f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            f.Bot.GetType().GetField("VisionSearchSpent", Flags).SetValue(f.Bot, true);
            if (f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            f.Add(98338153, 0, CardLocation.Hand);
            return f.Handler("RadiantTyphoonVisionEffect", vision);
        });
        Check("Spent Kagari leaves Linkage for a bounce", "mill, two observed pairs, then an actual return target", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.Battle;
            f.Duel.Fields[1].LifePoints = 6500;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard>
                { NamedCard.Get(63166095), NamedCard.Get(26077389), NamedCard.Get(37351134) });
            f.Bot.GetType().GetField("KagariSummoned", Flags).SetValue(f.Bot, true);
            f.Add(63288574, 0, CardLocation.Grave);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var bounce = f.Add(34433770, 0, CardLocation.Hand);
            var enemy = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(enemy, "Attack", 1400);
            if ((int)Call(f.Bot, "MissingBounceSpell") != 63166095) return false;
            f.Add(63166095, 0, CardLocation.Grave);
            f.Add(8491309, 0, CardLocation.Grave);
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Duel.Fields[0].Hand.Remove(link);
            if (f.Handler("LemnisgateEffect", bounce)) return false;
            f.Add(9726841, 0, CardLocation.Grave);
            return f.Handler("LemnisgateEffect", bounce) &&
                (int)Read(f.Bot, "LemnisgateRecyclePairCount") == 2 &&
                (int)Call(f.Bot, "GetLemnisgateBounceValue", enemy) >= 2500;
        });
        Check("Trade a stalled body for recovery", "Kagari only has Linkage to retrieve", "True", () =>
        {
            var f = new Fixture(6, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(26077389, 0, CardLocation.MonsterZone);
            var enemy = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(enemy, "Attack", 1500);
            f.Add(76072561, 0, CardLocation.Extra);
            var kagari = f.Add(63288574, 0, CardLocation.Extra);
            f.Duel.MainPhase.SpecialSummonableCards.Add(kagari);
            if ((bool)Call(f.Bot, "CanRecoverBattleSpell")) return false;
            f.Add(9726841, 0, CardLocation.Grave);
            return (bool)Call(f.Bot, "CanRecoverBattleSpell") && f.Handler("KagariSummon", kagari);
        });
        Check("Clear a set before attacking", "a second unknown risk needs an affordable follow-up", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            foreach (int id in new[] { 76072561, 63288574, 98462037 }) f.Add(id, 0, CardLocation.Extra);
            var sets = f.Duel.Fields[1].SpellZone;
            for (int i = 0; i < 3; ++i)
            {
                sets[i] = new ClientCard(0, CardLocation.SpellZone, i, (int)CardPosition.FaceDownDefence);
                sets[i].Controller = 1;
                if (i == 0)
                {
                    if (Call(f.Bot, "EndPhaseBlocker") != null) return false;
                    f.Add(9726841, 0, CardLocation.Hand);
                    if (Call(f.Bot, "EndPhaseBlocker") != sets[0]) return false;
                }
                if (i == 1 && Call(f.Bot, "EndPhaseBlocker") != null) return false;
            }
            foreach (int id in new[] { 63166095, 98338153, 9726841, 20508881 }) f.Add(id, 0, CardLocation.Grave);
            return Call(f.Bot, "EndPhaseBlocker") == sets[0];
        });
        Check("Raye loses the first attack", "targeted removal, paid tag, fresh Hayate attack", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 8491309, 76072561 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Chain(f.Add(70342110, 1, CardLocation.SpellZone), 0, raye);
            f.Duel.ChainTargets.Add(raye);
            return f.Handler("RayeEffect", raye) && (int)Read(f.Bot, "BattleTagTarget") == 8491308;
        });
        Check("Project only the confirmed defender", "pending removal does not remove an unknown set", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(37351134), NamedCard.Get(26077389) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 }) f.Add(id, 0, CardLocation.Extra);
            var hidden = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].SpellZone[1] = hidden;
            var enemy = f.Add(80280944, 1, CardLocation.MonsterZone);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Chain(f.Add(30271097, 0, CardLocation.SpellZone), 0, enemy);
            f.Bot.GetType().GetField("LinkageSetupToZeroPending", Flags).SetValue(f.Bot, true);
            if (((int[])Call(f.Bot, "GetLinkageExtraDeckPriority"))[0] != 63288573) return false;
            f.Duel.NegatedChainIndexList.Add(1);
            return ((int[])Call(f.Bot, "GetLinkageExtraDeckPriority"))[0] == 76072561;
        });
        Check("Keep the split for the next Zero", "dispatcher distinguishes targeted banish, group wipe and no Linkage", "True", () =>
        {
            for (int scenario = 0; scenario < 3; ++scenario)
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.BattleStart;
                var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
                f.Add(26077389, 0, CardLocation.Grave);
                f.Add(37351134, 0, CardLocation.Grave);
                f.Add(76072561, 0, CardLocation.Extra);
                f.Add(63288574, 0, CardLocation.Extra);
                var link = f.Add(9726841, 0, CardLocation.Hand);
                if (scenario == 1) f.Chain(f.Add(44095762, 1, CardLocation.SpellZone), 0);
                else
                {
                    f.Chain(f.Add(70342110, 1, CardLocation.SpellZone), 0, zero);
                    f.Duel.ChainTargets.Add(zero);
                }
                var cards = scenario == 2 ? new[] { zero } : new[] { zero, link };
                int decision = f.AI.OnSelectChain(cards, cards.Select(c => c.Id * 16 + (c == zero ? 1 : 0)).ToList(),
                    cards.Select(c => false).ToList());
                if (scenario == 0 && (decision != 1 || Read(f.Bot, "LinkageOtkSendTarget") != zero ||
                    (int)Read(f.Bot, "BattleSummonTarget") != 63288573)) return false;
                if (scenario != 0 && decision != 0) return false;
            }
            return true;
        });
        Check("Wait across summon prompts", "two bodies, fresh Camellia and unavailable idle ignition", "True", () =>
        {
            foreach (bool linked in new[] { false, true })
            {
                var f = new Fixture(3, 0);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(63166095) });
                foreach (int id in new[] { 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
                if (linked) f.Add(63013339, 0, CardLocation.MonsterZone, 5);
                else
                {
                    f.Add(63013339, 0, CardLocation.Extra);
                    f.Add(14558127, 0, CardLocation.MonsterZone, 0);
                    f.Add(26077389, 0, CardLocation.MonsterZone, 1);
                }
                var vision = f.Add(20508881, 0, CardLocation.Hand);
                f.Add(5318639, 0, CardLocation.Hand);
                foreach (int id in new[] { 20508881, 98338153, 70368879 }) f.Add(id, 0, CardLocation.Grave);
                if (!f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
                f.Bot.OnSelectChain(new[] { vision });
                if (f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
                f.Duel.MainPhase = new MainPhase();
                if (!f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            }
            return true;
        });
        Check("Preserve a live mill", "Vision waits for the pair only before the fourth spell", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(63166095) });
            foreach (int id in new[] { 76072561, 63288574, 63013339 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(14558127, 0, CardLocation.MonsterZone).Position = (int)CardPosition.FaceDownDefence;
            f.Add(59438930, 0, CardLocation.Hand);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            f.Add(30271097, 0, CardLocation.Hand);
            f.Duel.Phase = DuelPhase.Draw;
            for (int i = 0; i < 2; i++) f.Add(20508881, 0, CardLocation.Grave);
            if (f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            f.Add(98338153, 0, CardLocation.Grave);
            f.Add(30271097, 0, CardLocation.Grave);
            return f.Handler("RadiantTyphoonVisionEffect", vision);
        });
        Check("Convert an expiring set into draws", "opposing End Phase, live follow-up, avoid collateral loss", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Fields[0].Init(12, 0, 0);
            f.Duel.Phase = DuelPhase.End;
            var power = f.Add(71599346, 0, CardLocation.SpellZone);
            power.Position = (int)CardPosition.FaceDownDefence;
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(63166095, 0, CardLocation.Hand);
            var source = f.Add(45467446, 1, CardLocation.MonsterZone);
            f.Chain(source, 0, power);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Add(26077389, 0, CardLocation.MonsterZone);
            return !f.Handler("PowerEffect", power);
        });
        Check("Protect both summoned Aces", "opponent can attack, only choose offered positions", "True", () =>
        {
            var f = new Fixture(4, 1);
            f.Add(40908371, 1, CardLocation.MonsterZone);
            var both = new List<CardPosition> { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
            return f.AI.OnSelectPosition(37351134, both) == CardPosition.FaceUpDefence &&
                f.AI.OnSelectPosition(26077389, both) == CardPosition.FaceUpDefence &&
                f.AI.OnSelectPosition(37351134, both.Take(1).ToList()) == CardPosition.FaceUpAttack;
        });
        Check("Value a stolen body after transfer", "blocked main zone beside Zero, direct lethal exception", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(63166095, 0, CardLocation.Hand);
            for (int i = 0; i < 3; i++) f.Add(20508881, 0, CardLocation.Grave);
            var target = f.Add(45467446, 1, CardLocation.MonsterZone);
            if ((bool)Call(f.Bot, "CanImmediatelyUseControlledMonster", target, true)) return false;
            f.Duel.Fields[1].LifePoints = 2300;
            return (bool)Call(f.Bot, "CanImmediatelyUseControlledMonster", target, true);
        });
        Check("Attribute filter counts each replacement", "specific hits and unknown filter fallback", "True", () =>
        {
            var f = new Fixture(2, 1);
            const string prefix = "aux.TargetBoolFunction(Card.IsAttribute, ATTRIBUTE_";
            return (int)Call(f.Bot, "ReplacementHitsAffected", prefix + "LIGHT)") == 2 &&
                (int)Call(f.Bot, "ReplacementHitsAffected", prefix + "DARK)") == 2 &&
                (int)Call(f.Bot, "ReplacementHitsAffected", prefix + "FIRE)") == 1 &&
                (int)Call(f.Bot, "ReplacementHitsAffected", "s.target") == 5 &&
                (int)Call(f.Bot, "ReplacementHitsAffected", prefix + "DARK+ATTRIBUTE_LIGHT)") == 5;
        });
        Check("Zero clears before the turn changes", "set defender, three spells and an unrelated attribute penalty", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 98462037, 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            var hidden = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].MonsterZone[1] = hidden;
            f.Add(35956022, 1, CardLocation.SpellZone, 5);
            foreach (int id in new[] { 63166095, 98338153, 20508881 }) f.Add(id, 0, CardLocation.Grave);
            return f.Handler("ZeroEffect", zero, 1) && Read(f.Bot, "ZeroDestroyTarget") == hidden;
        });
        Check("Bound stat loss across replacements", "three spells, printed penalty versus live LP", "True", () =>
        {
            var f = new Fixture(2, 1);
            var field = f.Add(22702055, 1, CardLocation.SpellZone, 5);
            if (!(bool)Call(f.Bot, "CanLeaveFieldForPair", field)) return false;
            f.Duel.Fields[1].LifePoints = 9500;
            return !(bool)Call(f.Bot, "CanLeaveFieldForPair", field);
        });
        Check("Keep the lone removal after Vision", "large normal attacker versus negate", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(87746184, 0, CardLocation.Extra);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            var removal = f.Add(30271097, 0, CardLocation.Hand);
            var negate = f.Add(98338153, 0, CardLocation.Hand);
            var cards = new List<ClientCard> { removal, negate };
            var order = (List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", cards, 1, 1);
            return order[0] == negate;
        });
        Check("Keep the attacker instead of popping a passive field", "three spells and an unused Linkage", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            foreach (int id in new[] { 98462037, 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 63166095, 63166095, 9726841 }) f.Add(id, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Hand);
            var hidden = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].MonsterZone[1] = hidden;
            f.Add(23424603, 1, CardLocation.SpellZone, 5);
            if (!f.Handler("ZeroEffect", zero, 1) || Read(f.Bot, "ZeroDestroyTarget") != hidden) return false;
            f.Duel.Fields[1].MonsterZone[1] = null;
            f.Duel.Player = 0;
            f.Duel.Turn++;
            f.Duel.Phase = DuelPhase.Main1;
            var azalea = f.Add(98462037, 0, CardLocation.MonsterZone, 5);
            return !f.Handler("AzaleaEffect", azalea);
        });
        Check("Preserve flexible interaction against a different starter", "fresh52 16 T6 public Candina prompt", "True", () =>
        {
            var f = new Fixture(6, 1);
            f.Chain(f.Add(61283655, 1, CardLocation.MonsterZone), 0);
            var ash = f.Add(14558127, 0, CardLocation.Hand);
            var imperm = f.Add(10045474, 0, CardLocation.SpellZone);
            imperm.Position = (int)CardPosition.FaceDownDefence;
            return f.Offer(ash, imperm) == 1;
        });
        Check("Learned continuation changes the actual offer", "same search before and after a resolved summon", "True", () =>
        {
            foreach (string context in new[] { "fresh", "resolved", "negated", "reset" })
            {
                var f = new Fixture(1, 1);
                if (context != "fresh")
                {
                    f.Chain(f.Add(64491754, 1, CardLocation.SpellZone), 0);
                    f.Duel.SolvingChainIndex = 1;
                    Call(f.Bot, "ObserveMovement", 1, CardLocation.Deck, 1, CardLocation.MonsterZone);
                    if (context == "negated") f.Duel.NegatedChainIndexList.Add(1);
                    f.Bot.OnChainSolved(1);
                    f.Duel.SolvingChainIndex = 0;
                    f.Bot.OnChainEnd();
                    f.Duel.CurrentChain.Clear();
                    f.Duel.CurrentChainInfo.Clear();
                    f.Duel.NegatedChainIndexList.Clear();
                    if (context == "reset") f.Bot.OnNewTurn();
                }
                f.Chain(f.Add(19434243, 1, CardLocation.MonsterZone), 1);
                var ash = f.Add(14558127, 0, CardLocation.Hand);
                var imperm = f.Add(10045474, 0, CardLocation.Hand);
                int choice = f.Offer(ash, imperm);
                if (choice != (context == "resolved" ? 0 : 1)) return false;
            }
            return true;
        });
        Check("A blind draw supplies no search history", "public movement, no revealed product", "True", () =>
        {
            var f = new Fixture(1, 1);
            f.Chain(f.Add(70368879, 1, CardLocation.SpellZone), 0);
            f.Duel.SolvingChainIndex = 1;
            f.Bot.OnDraw(1);
            f.Bot.OnChainSolved(1);
            return (int)Read(f.Bot, "lastOpponentMove") == 0;
        });
        Check("Continuation cannot invent an option", "only Ash offered despite another card in hand", "True", () =>
        {
            var f = new Fixture(1, 1);
            f.Chain(f.Add(19434243, 1, CardLocation.MonsterZone), 1);
            var ash = f.Add(14558127, 0, CardLocation.Hand);
            f.Add(10045474, 0, CardLocation.Hand);
            return f.Offer(ash) == 0;
        });
        Check("Stop the search, not just the body", "YGOTac RDA starters", "True", () =>
        {
            foreach (int id in new[] { 19434243, 62991792 })
            {
                var f = new Fixture(1, 1);
                var link = f.Chain(f.Add(id, 1, CardLocation.MonsterZone), id == 19434243 ? 1 : 0);
                var ogre = f.Add(59438930, 0, CardLocation.Hand);
                var ash = f.Add(14558127, 0, CardLocation.Hand);
                if (!Call(f.Bot, "ForecastImpact", link).ToString().Contains("Gain") ||
                    f.Offer(ogre, ash) != 1) return false;
            }
            return true;
        });
        Check("Negate a revival while its target remains live", "YGOTac Red Rising Dragon", "True", () =>
        {
            var f = new Fixture(1, 1);
            f.Chain(f.Add(66141736, 1, CardLocation.MonsterZone), 0, f.Add(62991792, 1, CardLocation.Grave));
            var ogre = f.Add(59438930, 0, CardLocation.Hand);
            var negate = f.Add(10045474, 0, CardLocation.Hand);
            return f.Offer(ogre, negate) == 1 && f.Offer(ogre) == 0;
        });
        Check("Remove a persistent summoning engine", "YGOTac Elfnote after cost", "True", () =>
        {
            var f = new Fixture(1, 1);
            f.Chain(f.Add(64491754, 1, CardLocation.SpellZone), 0);
            var ash = f.Add(14558127, 0, CardLocation.Hand);
            var ogre = f.Add(59438930, 0, CardLocation.Hand);
            return f.Offer(ash, ogre) == 1 && f.Offer(ash) == 0;
        });
        Check("Protect new bodies from a pending group", "attack group vs fixed target", "True", () =>
        {
            var choices = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
            foreach (int id in new[] { 44095762, 70342110 })
            {
                var f = new Fixture(2, 0);
                f.Duel.Phase = DuelPhase.Battle;
                var zero = f.Add(76072561, 0, CardLocation.Grave);
                var response = f.Add(id, 1, CardLocation.SpellZone);
                if (id == 44095762) f.Chain(response, 0);
                else f.Chain(response, 0, zero);
                f.Chain(zero, 1);
                f.Duel.SolvingChainIndex = 2;
                if ((bool)Call(f.Bot, "PendingAttackGroupRemoval") != (id == 44095762)) return false;
                if (id == 44095762 && choices[1] != f.Bot.OnSelectPosition(26077389, choices)) return false;
                if (id == 44095762 && choices[1] != f.Bot.OnSelectPosition(37351134, choices)) return false;
                f.Duel.NegatedChainIndexList.Add(1);
                if ((bool)Call(f.Bot, "PendingAttackGroupRemoval")) return false;
            }
            return true;
        });
        Check("Raye escapes a fixed target into search access", "attack intercepted with no Linkage", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.Battle;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Chain(f.Add(70342110, 1, CardLocation.SpellZone), 0, raye);
            f.Duel.ChainTargets.Add(raye);
            return f.Handler("RayeEffect", raye) && (int)Read(f.Bot, "BattleTagTarget") != 0;
        });
        Check("Finish clearing before splitting Zero", "own removal chain and fresh prompt", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            zero.Attacked = true;
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var guard = f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Chain(f.Add(30271097, 0, CardLocation.SpellZone), 0, guard);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            f.Duel.Fields[0].Hand.Remove(link);
            return f.Handler("ZeroEffect", zero, 1);
        });
        Check("Keep a fighter for recovery", "stat field cannot outrank the opposing attacker", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.Main1;
            var body = f.Add(14558127, 0, CardLocation.MonsterZone);
            body.Position = (int)CardPosition.FaceDownDefence;
            f.Add(59438930, 0, CardLocation.Hand);
            f.Add(63013339, 0, CardLocation.Extra);
            f.Add(87746184, 0, CardLocation.Extra);
            f.Add(22702055, 1, CardLocation.SpellZone, 5);
            var threat = f.Add(89631139, 1, CardLocation.MonsterZone);
            return Call(f.Bot, "GetFallenAndVirtuousDestroyTarget") == threat;
        });
        Check("Banish before spending a replacement attack", "single set body under a stat field", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(35956022, 1, CardLocation.SpellZone, 5);
            var guard = f.Add(89631139, 1, CardLocation.MonsterZone);
            guard.Position = (int)CardPosition.FaceDownDefence;
            var power = f.Add(71599346, 0, CardLocation.Hand);
            return f.Handler("PowerEffect", power) && (int)Read(f.Bot, "PowerMode") == 2 &&
                Read(f.Bot, "PowerTarget") == guard;
        });
        Check("Kagari keeps the last hundred damage", "optional recovery against exact LP", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var kagari = f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Add(98338153, 0, CardLocation.Grave);
            Set(kagari, "Attack", 1600);
            f.Duel.Fields[1].LifePoints = 1600;
            if (f.Handler("KagariEffect", kagari)) return false;
            f.Duel.Fields[1].LifePoints = 1500;
            return f.Handler("KagariEffect", kagari);
        });
        Check("Fallen removes the revealed blocker before Zero splits", "preserve a replacement", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            zero.Attacked = true;
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            foreach (int id in new[] { 63288574, 76072561, 87746184 }) f.Add(id, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var fallen = f.Add(30271097, 0, CardLocation.Hand);
            var guard = f.Add(89631139, 1, CardLocation.MonsterZone);
            guard.Position = (int)CardPosition.FaceUpDefence;
            f.Bot.OnSelectChain(new[] { zero, link, fallen });
            return !f.Handler("ZeroEffect", zero, 1) && f.Handler("FallenAndVirtuousEffect", fallen) &&
                Read(f.Bot, "FallenAndVirtuousDestroyTarget") == guard;
        });
        Check("Preserve reusable removal over a redundant negate", "first turn fuel", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Add(87746184, 0, CardLocation.Extra);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(30271097) });
            f.Add(30271097, 0, CardLocation.Hand);
            f.Add(98338153, 0, CardLocation.Hand);
            var spare = f.Add(10045474, 0, CardLocation.Hand);
            return Call(f.Bot, "GetBestLinkageFuelCardFromHand") == spare;
        });
        Check("Recheck a blocker after battle", "set, then revealed above replacement ATK", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            zero.Attacked = true;
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            var spell = f.Add(9726841, 0, CardLocation.Hand);
            var guard = f.Add(89631139, 1, CardLocation.MonsterZone);
            guard.Position = (int)CardPosition.FaceDownDefence;
            if (Call(f.Bot, "SplitBlocker", zero) != null) return false;
            guard.Position = (int)CardPosition.FaceUpDefence;
            return Call(f.Bot, "SplitBlocker", zero) == guard &&
                !f.Handler("LinkageEffect", spell) && f.Handler("ZeroEffect", zero, 1) &&
                Read(f.Bot, "ZeroDestroyTarget") == guard;
        });
        Check("Compare the LP cost before paying for a draw", "Power under Linkage, no inferred draws", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].Init(12, 0, 0);
            f.Duel.Fields[1].LifePoints = 8000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(70368879, 0, CardLocation.Hand);
            var power = f.Add(71599346, 0, CardLocation.Hand);
            if (!(bool)Call(f.Bot, "ProjectPowerBridge", (object)null)) return false;
            var enemy = f.Add(32274490, 1, CardLocation.MonsterZone);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 2 ||
                Read(f.Bot, "PowerTarget") != enemy) return false;
            f.Duel.Fields[1].LifePoints = 9000;
            return !(bool)Call(f.Bot, "ProjectPowerBridge", enemy);
        });
        Check("Recovering the search leaves another attacker", "Kagari already used, one normal blocker", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(98338153) });
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            if ((bool)Call(f.Bot, "NeedBattleReplacement")) return false;
            f.Add(76072561, 0, CardLocation.Extra);
            return (bool)Call(f.Bot, "NeedBattleReplacement");
        });
        Check("Replacement is access only", "unknown defense, then a valid negate target", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            f.Add(90673289, 0, CardLocation.MonsterZone, 5);
            f.Add(63288574, 0, CardLocation.Extra);
            var guard = f.Add(26077387, 1, CardLocation.MonsterZone);
            guard.Position = (int)CardPosition.FaceDownDefence;
            if (!(bool)Call(f.Bot, "NeedBattleReplacement") ||
                (bool)Read(Call(f.Bot, "GetBattleRoute", false), "Lethal")) return false;
            guard.Position = (int)CardPosition.FaceUpAttack;
            return !(bool)Call(f.Bot, "NeedBattleReplacement");
        });
        Check("Keep a pending attack against a stat modifier", "avoid a costly self-interruption", "True", () =>
        {
            var f = new Fixture(2, 0);
            var field = f.Add(50913601, 1, CardLocation.SpellZone, 5);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Duel.Phase = DuelPhase.Battle;
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            f.Duel.Player = 1;
            f.Duel.Phase = DuelPhase.Main1;
            f.Chain(field, 0);
            return (int)Call(f.Bot, "GetZeroDestroyScore", field) == 0 &&
                (int)Call(f.Bot, "GetSpellTrapDestructionScore", field) == 0 &&
                !f.Handler("ZeroEffect", zero, 1);
        });
        Check("Attack penalties do not interrupt but can invalidate forecasts", "negative, variable and positive modifiers", "True", () =>
        {
            foreach (int id in new[] { 35956022, 22702055, 45778932 })
            {
                var f = new Fixture(2, 0);
                var field = f.Add(id, 1, CardLocation.SpellZone, 5);
                f.Add(32274490, 1, CardLocation.MonsterZone);
                f.Add(9726841, 0, CardLocation.Hand);
                f.Add(76072561, 0, CardLocation.Extra);
                var spell = f.Add(38817296, 0, CardLocation.Hand);
                f.Duel.Phase = DuelPhase.Standby;
                if (!(bool)Call(f.Bot, "IsOnlyStatChange", field) ||
                    (bool)Call(f.Bot, "IsPassiveCombatField", field) != (id == 45778932) ||
                    (int)Call(f.Bot, "GetZeroDestroyScore", field) != 0 ||
                    f.Handler("UltimateSkyEffect", spell)) return false;
            }
            return true;
        });
        Check("Wait for public summon evidence", "standby, a single attacker, then a summon effect", "True", () =>
        {
            var f = new Fixture(2);
            f.Duel.Fields[0].Init(15, 0, 0);
            var draw = f.Add(23434538, 0, CardLocation.Hand);
            f.Duel.Phase = DuelPhase.Standby;
            if (f.Handler("RespondToSummonWindow", draw)) return false;
            f.Duel.Phase = DuelPhase.Main1;
            var raye = f.Add(26077387, 1, CardLocation.MonsterZone);
            if (f.Handler("RespondToSummonWindow", draw)) return false;
            f.Chain(raye, 0);
            return f.Handler("RespondToSummonWindow", draw);
        });
        Check("Price a speculative draw against a material", "only an extra copy is expendable", "True", () =>
        {
            var f = new Fixture(2);
            f.Duel.Fields[0].Init(15, 0, 0);
            var draw = f.Add(23434538, 0, CardLocation.Hand);
            f.Add(63013339, 0, CardLocation.Extra);
            f.Add(14558127, 0, CardLocation.MonsterZone).Position = (int)CardPosition.FaceDownDefence;
            f.Add(32274490, 1, CardLocation.MonsterZone);
            var body = f.Add(89631139, 1, CardLocation.MonsterZone, 1);
            if (f.Handler("RespondToSummonWindow", draw)) return false;
            var spare = f.Add(59438930, 0, CardLocation.Hand);
            if (f.Handler("RespondToSummonWindow", draw)) return false;
            f.Bot.OnMove(body, 1, (int)CardLocation.Hand, 1, (int)CardLocation.MonsterZone);
            f.Duel.Fields[0].Hand.Remove(spare);
            if (f.Handler("RespondToSummonWindow", draw)) return false;
            f.Duel.Fields[0].Hand.Add(spare);
            if (!f.Handler("RespondToSummonWindow", draw)) return false;
            f.Bot.OnNewPhase();
            return !f.Handler("RespondToSummonWindow", draw);
        });
        Check("Race a set without certifying lethal", "recheck when the set is revealed", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 2000;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var back = f.Add(47355498, 1, CardLocation.SpellZone);
            back.Position = (int)CardPosition.FaceDownDefence;
            object line = Call(f.Bot, "GetBattleRoute", false);
            if ((bool)Read(line, "Lethal") || !(bool)Read(line, "ConditionalFinish") ||
                !(bool)Call(f.Bot, "BattleLethalToBattle")) return false;
            back.Position = (int)CardPosition.FaceUpAttack;
            return !(bool)Read(Call(f.Bot, "GetBattleRoute", false), "ConditionalFinish");
        });
        Check("Hold the Raye tag against back row", "search after attack, recheck a new blocker", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            foreach (int id in new[] { 76072561, 63288574, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(62265044, 1, CardLocation.SpellZone, 5);
            f.Add(57103969, 1, CardLocation.SpellZone, 0);
            f.Add(10045474, 1, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            if (!(bool)Call(f.Bot, "RayeAttackWindow") || f.Handler("RayeEffect", raye)) return false;
            f.Add(89631139, 1, CardLocation.MonsterZone);
            return !(bool)Call(f.Bot, "RayeAttackWindow");
        });
        Check("Count the pair before both replacements", "LP exceeds the unboosted sequence", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            f.Duel.Fields[1].LifePoints = 9000;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            foreach (int id in new[] { 76072561, 63288574, 98462037 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(37351134, 0, CardLocation.Grave);
            var guard = new ClientCard(0, CardLocation.MonsterZone, 1, (int)CardPosition.FaceDownDefence);
            guard.Controller = 1;
            f.Duel.Fields[1].MonsterZone[1] = guard;
            if (Call(f.Bot, "EndPhaseBlocker") != null) return false;
            f.Add(26077389, 0, CardLocation.Grave);
            return Call(f.Bot, "EndPhaseBlocker") == guard;
        });
        Check("Recover after a spent search", "the field changes ATK but leaves follow-up available", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            zero.Attacked = true;
            f.Bot.GetType().GetField("ZeroEffectSpent", Flags).SetValue(f.Bot, true);
            f.Bot.GetType().GetField("ZeroSummoned", Flags).SetValue(f.Bot, true);
            f.Add(22702055, 1, CardLocation.SpellZone, 5);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(8491309, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            return f.Handler("LinkageEffect", link) && (int)Read(f.Bot, "BattleSummonTarget") == 63288573 &&
                Read(f.Bot, "LinkageOtkSendTarget") == zero;
        });
        Check("Recover on a later turn", "four spells prevent the send but leave the battle mill available", "True", () =>
        {
            var f = new Fixture(5, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095) });
            foreach (int id in new[] { 63013339, 63288574, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 70368879, 70368879, 20508881, 98338153 }) f.Add(id, 0, CardLocation.Grave);
            var body = f.Add(59438930, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(body);
            if (f.Handler("SavePairMaterial", body)) return false;
            f.Duel.MainPhase.MonsterSetableCards.Add(f.Add(14558127, 0, CardLocation.Hand));
            if (!f.Handler("SavePairMaterial", body)) return false;
            f.Duel.Fields[0].ExtraDeck.RemoveAt(0);
            f.Add(63013339, 0, CardLocation.MonsterZone, 5);
            return f.Handler("StartHayateRecovery", f.Duel.Fields[0].ExtraDeck.Last());
        });
        Check("Keep the searched starter under a field modifier", "search resolving on an empty monster field", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389) });
            foreach (int id in new[] { 63288574, 76072561, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(22702055, 1, CardLocation.SpellZone, 5);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var search = f.Add(63166095, 0, CardLocation.SpellZone);
            f.Chain(search, 0);
            if (f.Handler("LinkageEffect", link)) return false;
            f.Bot.GetType().GetField("NormalSummoned", Flags).SetValue(f.Bot, true);
            return f.Handler("LinkageEffect", link);
        });
        Check("Choose the free draw first", "Engage and Upstart offered together in reverse order", "True", () =>
        {
            var f = new Fixture(2, 0);
            var main = f.Duel.MainPhase;
            main.CanBattlePhase = true;
            f.Duel.Fields[0].Init(3, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841),
                NamedCard.Get(37351134), NamedCard.Get(26077389) });
            foreach (int id in new[] { 70368879, 20508881, 98338153 }) f.Add(id, 0, CardLocation.Grave);
            foreach (int id in new[] { 70368879, 63166095 })
            {
                main.ActivableIndexes.Add(main.ActivableCards.Count);
                main.ActivableCards.Add(f.Add(id, 0, CardLocation.Hand));
                main.ActivableDescs.Add(0);
            }
            f.AI.OnSelectIdleCmd(main);
            return (string)Read(Read(f.Bot, "committedRoute"), "Name") == "SearchBeforePaidDraw";
        });
        Check("Price the spell after recovery", "Camellia only upgrades to Engage with the bonus draw", "True", () =>
        {
            foreach (int count in new[] { 2, 3 })
            {
                var f = new Fixture(2, 0);
                f.Duel.MainPhase.CanBattlePhase = true;
                f.Duel.Fields[0].Init(4, 0, 0);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095),
                    NamedCard.Get(9726841), NamedCard.Get(37351134), NamedCard.Get(26077389) });
                f.Add(63288574, 0, CardLocation.Extra);
                for (int i = 0; i < count; i++) f.Add(20508881, 0, CardLocation.Grave);
                var source = f.Add(63013339, 0, CardLocation.MonsterZone, 5);
                f.Chain(source, 0);
                f.Duel.SolvingChainIndex = 1;
                var targets = new List<ClientCard> { new ClientCard(9726841, CardLocation.Deck, 1, 0),
                    new ClientCard(63166095, CardLocation.Deck, 2, 0) };
                var pick = f.Bot.OnSelectCard(targets, 1, 1, HintMsg.ToGrave, false);
                if (pick.Single() != targets[count - 2]) return false;
            }
            return true;
        });
        Check("Restore both defensive Aces", "one missing reposition offer blocks the projected finish", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone, 0);
            var roze = f.Add(37351134, 0, CardLocation.MonsterZone, 1);
            raye.Position = roze.Position = (int)CardPosition.FaceUpDefence;
            f.Add(76072561, 0, CardLocation.Extra);
            f.Duel.MainPhase.ReposableCards.Add(raye);
            f.Bot.SetCard(ExecutorType.Repos, raye, -1);
            if ((bool)Call(f.Bot, "RestorePairAttacks")) return false;
            f.Duel.MainPhase.ReposableCards.Add(roze);
            return (bool)Call(f.Bot, "RestorePairAttacks");
        });
        Check("Preserve replacement at declaration", "Hayate targeted before damage, Kagari already spent", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var body = f.Add(8491309, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Chain(f.Add(70342110, 1, CardLocation.SpellZone), 0, body);
            f.Duel.ChainTargets.Add(body);
            return f.Offer(link) == 0 && !body.Attacked && Read(f.Bot, "LinkageOtkSendTarget") == body &&
                (int)Read(f.Bot, "BattleSummonTarget") == 76072561;
        });
        Check("Price a set before committing attacks", "four spells preserve Azalea, three do not", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            f.Add(26077389, 0, CardLocation.MonsterZone, 0);
            f.Add(37351134, 0, CardLocation.MonsterZone, 1);
            var hidden = new ClientCard(0, CardLocation.SpellZone, 1, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].SpellZone[1] = hidden;
            var azalea = f.Add(98462037, 0, CardLocation.Extra);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(9726841, 0, CardLocation.Hand);
            foreach (int id in new[] { 63166095, 98338153, 9726841 }) f.Add(id, 0, CardLocation.Grave);
            f.Duel.MainPhase.SpecialSummonableCards.Add(azalea);
            f.Bot.SetCard(ExecutorType.SpSummon, azalea, -1);
            if ((bool)Call(f.Bot, "ClearRiskBeforeBattle")) return false;
            f.Add(20508881, 0, CardLocation.Grave);
            return (bool)Call(f.Bot, "ClearRiskBeforeBattle") && Read(f.Bot, "AzaleaDestroyTarget") == hidden;
        });
        Check("Use the attacker before returning it", "actual transfer, spent attacker and attack-restricted revival", "True", () =>
        {
            for (int scenario = 0; scenario < 3; ++scenario)
            {
                var f = new Fixture(2, 0);
                f.Duel.MainPhase.CanBattlePhase = true;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(37351134) });
                f.Add(76072561, 0, CardLocation.Extra);
                var borrowed = f.Add(21249921, 0, CardLocation.MonsterZone);
                borrowed.Attacked = scenario == 1;
                ((List<ClientCard>)Read(f.Bot, "ControlledEnemyCards")).Add(borrowed);
                if (scenario != 2) ((HashSet<ClientCard>)Read(f.Bot, "TransferredAttackers")).Add(borrowed);
                f.Add(34433770, 0, CardLocation.Hand);
                var raye = f.Add(26077389, 0, CardLocation.Hand);
                f.Duel.MainPhase.SummonableCards.Add(raye);
                f.Bot.SetCard(ExecutorType.Summon, raye, -1);
                if ((bool)Call(f.Bot, "CompleteTransferredAttack") != (scenario == 0)) return false;
                if (scenario != 0) continue;
                f.Duel.Fields[0].Hand.Remove(raye);
                f.Add(26077389, 0, CardLocation.MonsterZone, 1);
                object route = Call(f.Bot, "GetBattleRoute", false);
                if (!(bool)Read(route, "ConditionalFinish") || (int)Read(route, "Damage") != 8400)
                    return false;
            }
            return true;
        });
        Check("Resolve the draw before the partner", "a live replacement remains in hand during the chain", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Add(22702055, 1, CardLocation.SpellZone, 5);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            foreach (int id in new[] { 63288574, 76072561, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var partner = f.Add(37351134, 0, CardLocation.Hand);
            f.Chain(f.Add(20508881, 0, CardLocation.SpellZone), 0);
            if (f.Handler("RozeEffect", partner)) return false;
            f.Duel.Fields[0].Hand.Remove(link);
            return f.Handler("RozeEffect", partner);
        });
        Check("Search before setting fuel", "normal available against a stronger face-up attacker", "True", () =>
        {
            var f = new Fixture(2, 0);
            var main = f.Duel.MainPhase;
            main.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 76072561, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(9726841, 0, CardLocation.Hand);
            main.SpellSetableCards.Add(f.Add(34433770, 0, CardLocation.Hand));
            var search = f.Add(32807848, 0, CardLocation.Hand);
            main.ActivableCards.Add(search);
            main.ActivableIndexes.Add(0);
            main.ActivableDescs.Add(0);
            f.AI.OnSelectIdleCmd(main);
            return Read(Read(f.Bot, "committedRoute"), "Offer") == search;
        });
        Check("Distinguish hand ignition from live combat effects", "face-up, hidden and quick effect defenders", "True", () =>
        {
            var f = new Fixture(3, 0);
            var body = f.Add(3431737, 1, CardLocation.MonsterZone);
            if (!(bool)Call(f.Bot, "CanPressPastMonster", body)) return false;
            body.Position = (int)CardPosition.FaceDownDefence;
            if ((bool)Call(f.Bot, "CanPressPastMonster", body)) return false;
            return !(bool)Call(f.Bot, "CanPressPastMonster", f.Add(26077389, 1, CardLocation.MonsterZone, 1));
        });
        Check("Protect the Linkage lane against a passive body", "Hayate offer, then live conditional attack", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 76072561, 90673289 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 63166095, 98338153, 9726841, 37351134 }) f.Add(id, 0, CardLocation.Grave);
            f.Add(3431737, 1, CardLocation.MonsterZone);
            f.Add(57103969, 1, CardLocation.SpellZone);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Duel.MainPhase.SpecialSummonableCards.Add(f.Add(8491309, 0, CardLocation.Extra));
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            if (!(bool)Call(f.Bot, "CanFinishThroughOfferedHayate") || f.Handler("UpstartGoblinEffect", draw)) return false;
            var widow = f.Add(98338153, 0, CardLocation.Hand);
            return !f.Handler("WidowAnchorEffectFirst", widow);
        });
        Check("Reserve a restart only against exposed attacks", "zero credit for Raye, recheck remaining fuel after removal", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 76072561, 90673289, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 63166095, 98338153, 9726841, 20508881 }) f.Add(id, 0, CardLocation.Grave);
            var body = f.Add(26077389, 0, CardLocation.MonsterZone);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            f.Duel.MainPhase.SpellSetableCards.Add(draw);
            if (f.Handler("ReserveBattleRestart", draw)) return false;
            f.Add(10045474, 1, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("ReserveBattleRestart", draw)) return false;
            f.Duel.Fields[0].Hand.Remove(draw);
            var fuel = f.Add(70368879, 0, CardLocation.SpellZone);
            fuel.Position = (int)CardPosition.FaceDownDefence;
            if (f.Handler("ReserveBattleRestart", draw)) return false;
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Duel.Fields[0].MonsterZone[body.Sequence] = null;
            return f.Offer(link) == 0 && Read(f.Bot, "LinkageOtkSendTarget") == fuel &&
                (int)Read(f.Bot, "BattleSummonTarget") == 63288573;
        });
        Check("Unmet Power declaration blocks fallback sets", "Main 2 dispatch before and after confirming attributes", "True", () =>
        {
            foreach (bool covered in new[] { false, true })
            {
                var f = new Fixture(2, 0);
                f.Duel.Phase = DuelPhase.Main2;
                f.Duel.MainPhase.CanEndPhase = true;
                var needed = (List<CardAttribute>)Read(f.Bot, "PendingFieldPenalty");
                needed.AddRange(new[] { CardAttribute.Dark, CardAttribute.Light, CardAttribute.Fire });
                if (covered) ((List<CardAttribute>)Read(f.Bot, "PowerAttributes")).AddRange(needed);
                foreach (int id in new[] { 98338153, 10045474, 71599346 })
                    f.Duel.MainPhase.SpellSetableCards.Add(f.Add(id, 0, CardLocation.Hand));
                var cmd = f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                if ((cmd.Action == MainPhaseAction.MainAction.SetSpell) != covered) return false;
                f.Duel.Phase = DuelPhase.End;
                if (!covered && (bool)Call(f.Bot, "ShouldSetFallenAndVirtuousFromAlbion")) return false;
            }
            return true;
        });
        Check("Do not summon another attacker into pending group removal", "own spell above the opponent response", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Add(76072561, 0, CardLocation.Extra);
            f.Chain(f.Add(44095762, 1, CardLocation.SpellZone), 0);
            f.Chain(f.Add(20508881, 0, CardLocation.SpellZone), 0);
            return !f.Handler("LinkageEffect", f.Add(9726841, 0, CardLocation.Hand));
        });
        Check("Preserve a replacement against one passive defender", "targeted before the first hit", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var body = f.Add(8491309, 0, CardLocation.MonsterZone, 5);
            f.Add(3431737, 1, CardLocation.MonsterZone);
            f.Add(37351134, 0, CardLocation.Grave);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Chain(f.Add(70342110, 1, CardLocation.SpellZone), 0, body);
            f.Duel.ChainTargets.Add(body);
            return f.Offer(link) == 0 && Read(f.Bot, "LinkageOtkSendTarget") == body;
        });
        Check("Do not search a second normal summon", "an active Link can use the replacement spell", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            f.Bot.GetType().GetField("NormalSummoned", Flags).SetValue(f.Bot, true);
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(3431737, 1, CardLocation.MonsterZone);
            return ((int[])Call(f.Bot, "PlanEngageSearch", new[] { 26077387, 9726840 }))[0] == 9726840;
        });
        Check("Restore the missing partner through Shizuku", "both Roze in hand and no copy in deck", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            var roze = f.Add(37351134, 0, CardLocation.Hand);
            f.Add(37351134, 0, CardLocation.Hand);
            f.Add(76072561, 0, CardLocation.Extra);
            var water = f.Add(90673289, 0, CardLocation.Extra);
            f.Duel.MainPhase.SummonableCards.Add(roze);
            if (!f.Handler("RestoreMissingPartner", roze)) return false;
            f.Duel.Fields[0].Hand.Remove(roze);
            f.Add(37351134, 0, CardLocation.MonsterZone);
            if (!f.Handler("BankPartnerForZero", water)) return false;
            f.Duel.Fields[0].MonsterZone[0] = null;
            f.Add(37351134, 0, CardLocation.Grave);
            f.Duel.Fields[0].ExtraDeck.Remove(water);
            var field = f.Add(90673289, 0, CardLocation.MonsterZone, 5);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Duel.Phase = DuelPhase.End;
            if (f.Handler("LinkageEffect", link)) return false;
            f.Chain(field, 0);
            f.Bot.OnChainSolved(1);
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            f.Bot.OnChainEnd();
            return f.Handler("LinkageEffect", link) && Read(f.Bot, "LinkageOtkSendTarget") == field &&
                (int)Read(f.Bot, "plannedLinkageDestination") == 76072561;
        });
        Check("Prepare both attributes before damage", "Roze, then Amatsu, then an offered Hayate", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(34433770) });
            f.Add(37351134, 0, CardLocation.MonsterZone);
            f.Add(9726841, 0, CardLocation.Hand);
            foreach (int id in new[] { 76072561, 63288574, 90673289, 12421694 }) f.Add(id, 0, CardLocation.Extra);
            var amatsu = f.Add(25072579, 0, CardLocation.Extra);
            f.Duel.MainPhase.SpecialSummonableCards.Add(amatsu);
            if (f.Handler("PrepareHayateAttributes", amatsu)) return false;
            f.Duel.MainPhase.SpecialSummonableCards.Add(f.Add(8491309, 0, CardLocation.Extra));
            if (!f.Handler("PrepareHayateAttributes", amatsu)) return false;
            return (int)Call(f.Bot, "HayateBattleSend", (int)(CardAttribute.Dark | CardAttribute.Light)) == 34433770;
        });
        Check("Continue beside an unspent Link", "grave trigger requires a spent Roze and an open arrow", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.IsNewRule = f.Duel.IsNewRule2020 = true;
            f.Duel.Phase = DuelPhase.BattleStep;
            var roze = f.Add(37351134, 0, CardLocation.MonsterZone);
            var fresh = f.Add(12421694, 0, CardLocation.MonsterZone, 5);
            f.Add(90673289, 0, CardLocation.Extra);
            var grave = f.Add(34433770, 0, CardLocation.Grave);
            if (f.Handler("LemnisgateEffect", grave)) return false;
            roze.Attacked = true;
            if (f.Handler("LemnisgateEffect", grave)) return false;
            Set(fresh, "LinkMarker", 4);
            return f.Handler("LemnisgateEffect", grave) && Read(f.Bot, "LemnisgateLinkMaterial") == roze &&
                (int)Read(f.Bot, "LemnisgateLinkDestination") == 90673288;
        });
        Check("Preserve the live attacker before a voluntary trade", "winning attack with Linkage then losing combat", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.BattleStep;
            var body = f.Add(25072579, 0, CardLocation.MonsterZone, 5);
            var defender = f.Add(39552864, 1, CardLocation.MonsterZone);
            f.Duel.Fields[0].BattlingMonster = body;
            f.Duel.Fields[1].BattlingMonster = defender;
            f.Add(9726841, 0, CardLocation.Hand);
            if (f.Handler("AmatsuEffect", body, 1)) return false;
            Set(defender, "Attack", 2000);
            return f.Handler("AmatsuEffect", body, 1);
        });
        Check("Price the last defender by direct damage", "750 LP, two recycle pairs, hidden defender", "True", () =>
        {
            var f = new Fixture(7, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 750;
            var body = f.Add(98462037, 0, CardLocation.MonsterZone, 5);
            var hidden = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence);
            hidden.Controller = 1;
            f.Duel.Fields[1].MonsterZone[0] = hidden;
            var gate = f.Add(34433770, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(gate);
            foreach (int id in new[] { 63288574, 8491309, 63166095 }) f.Add(id, 0, CardLocation.Grave);
            if (f.Handler("LemnisgateEffect", gate)) return false;
            f.Add(9726841, 0, CardLocation.Grave);
            if (!f.Handler("LemnisgateEffect", gate) ||
                f.Handler("UpstartGoblinEffect", f.Add(70368879, 0, CardLocation.Hand))) return false;
            body.Attacked = true;
            return !(bool)Call(f.Bot, "ClearsForDirectDamage", hidden);
        });
        Check("Search for removal before attacking", "only payment would be the last replacement, one hidden spell", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(5318639), NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var body = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Hand);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            f.Duel.Fields[1].LifePoints = 1800;
            if (f.Handler("ClearRiskWithVision", vision)) return false;
            f.Add(44095762, 1, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("ClearRiskWithVision", vision)) return false;
            if (f.Bot.OnSelectOption(new[] { 20508881 * 16 + 2, 20508881 * 16 + 3 }) != 1) return false;
            f.Duel.Fields[0].MonsterZone[body.Sequence] = null;
            f.Chain(body, 1);
            return !(bool)Call(f.Bot, "HasVisionPayment", vision);
        });
        Check("Draw before occupying a main zone", "three spells and a live control target", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].Init(9, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(26077389) });
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            var widow = f.Add(98338153, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(widow);
            var target = f.Add(876330, 1, CardLocation.MonsterZone);
            if (!(bool)Call(f.Bot, "CanPressPastMonster", target)) return false;
            foreach (int id in new[] { 63166095, 5318639 }) f.Add(id, 0, CardLocation.Grave);
            if (f.Handler("SearchBeforeTakingControl", engage)) return false;
            f.Add(20508881, 0, CardLocation.Grave);
            return f.Handler("SearchBeforeTakingControl", engage);
        });
        Check("Keep next turn's material through a pending sweep", "two hand effects do not justify a doomed set", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(63166095) });
            foreach (int id in new[] { 63013339, 8491309, 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 71599346, 71599346, 70368879, 70368879 }) f.Add(id, 0, CardLocation.Grave);
            var body = f.Add(14558127, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(body);
            f.Duel.MainPhase.MonsterSetableCards.Add(f.Add(94145021, 0, CardLocation.Hand));
            ((List<CardAttribute>)Read(f.Bot, "PendingFieldPenalty")).Add(CardAttribute.Light);
            if (f.Handler("SavePairMaterial", body)) return false;
            ((List<CardAttribute>)Read(f.Bot, "PowerAttributes")).Add(CardAttribute.Light);
            return f.Handler("SavePairMaterial", body);
        });
        Check("Search for the funded 9000 line", "a real set makes the difference before and after Engage", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 9000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134),
                NamedCard.Get(9726841) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 70368879, 30271097 }) f.Add(id, 0, CardLocation.Grave);
            var choices = new[] { 26077387, 9726840 };
            if (((int[])Call(f.Bot, "PlanEngageSearch", choices))[0] != 26077387) return false;
            f.Add(98338153, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            if (((int[])Call(f.Bot, "PlanEngageSearch", choices))[0] != 9726840) return false;
            f.Add(63166095, 0, CardLocation.Grave);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(link);
            f.Duel.MainPhase.ActivableDescs.Add(0);
            f.Duel.MainPhase.ActivableIndexes.Add(0);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            return (int)Read(f.Bot, "plannedLinkageDestination") == 63288573;
        });
        Check("Preserve a defender until the usable draw", "no sweep before the second normal summon is available", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(15, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(26077389) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
            var ash = f.Add(14558127, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(ash);
            if (f.Handler("SavePairMaterial", ash)) return false;
            var power = f.Add(71599346, 0, CardLocation.SpellZone);
            power.Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("SavePairMaterial", ash)) return false;
            f.Duel.Fields[0].Hand.Remove(ash);
            var body = f.Add(14558127, 0, CardLocation.MonsterZone);
            body.Position = (int)CardPosition.FaceDownDefence;
            if (!(bool)Call(f.Bot, "CanReserveRefill")) return false;
            f.Duel.Turn = 2;
            f.Duel.Player = 1;
            f.Duel.Phase = DuelPhase.End;
            if (f.Handler("PowerEffect", power)) return false;
            f.Duel.Turn = 3;
            f.Duel.Player = 0;
            f.Duel.Phase = DuelPhase.Main1;
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.MainPhase.ReposableCards.Add(body);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Add(59438930, 0, CardLocation.Hand);
            return !f.Handler("PowerEffect", power);
        });
        Check("Keep main zones clear for the live replacement", "a fresh Zero and optional Roze", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Hand);
            var roze = f.Add(37351134, 0, CardLocation.Hand);
            return !f.Handler("RozeEffect", roze);
        });
        Check("Remove risk without losing the mill", "one spell fits both Vision and Typhoon, two do not", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(5318639), NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 26077389, 37351134, 38817296 }) f.Add(id, 0, CardLocation.Hand);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            f.Add(71599346, 0, CardLocation.Grave);
            f.Add(44095762, 1, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("ClearRiskWithVision", vision)) return false;
            var options = new[] { 20508881 * 16 + 2, 20508881 * 16 + 3 };
            if (f.Bot.OnSelectOption(options) != 1) return false;
            f.Add(70368879, 0, CardLocation.Grave);
            return f.Bot.OnSelectOption(options) == 0;
        });
        Check("Live Engage before voluntary quick play fuel", "three paid spells and the normal summon still open", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389) });
            foreach (int id in new[] { 8491309, 76072561, 63288574 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 20508881, 38817296, 71599346 }) f.Add(id, 0, CardLocation.Grave);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(engage);
            f.Chain(f.Add(20508881, 0, CardLocation.SpellZone), 0);
            if (f.Handler("LinkageEffect", link)) return false;
            f.Duel.MainPhase.ActivableCards.Clear();
            return f.Handler("LinkageEffect", link);
        });
        Check("An idle set must not block the only draw", "Ultimate Sky on an empty opposing board", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].Init(15, 0, 0);
            var idle = f.Add(38817296, 0, CardLocation.SpellZone);
            idle.Position = (int)CardPosition.FaceDownDefence;
            var power = f.Add(71599346, 0, CardLocation.Hand);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Duel.MainPhase.ActivableCards.Add(idle);
            return !f.Handler("PowerEffect", power);
        });
        Check("Preserve the last spell slot while digging", "keep removal and the draw, spend a spare trap", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].Init(15, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574, 87746184 }) f.Add(id, 0, CardLocation.Extra);
            var ash = f.Add(14558127, 0, CardLocation.MonsterZone);
            ash.Position = (int)CardPosition.FaceUpDefence;
            f.Add(39552864, 1, CardLocation.MonsterZone);
            var trap = f.Add(10045474, 0, CardLocation.Hand);
            var fallen = f.Add(30271097, 0, CardLocation.Hand);
            var choices = new List<ClientCard> { f.Add(38817296, 0, CardLocation.Hand),
                f.Add(70368879, 0, CardLocation.Hand), f.Add(98338153, 0, CardLocation.Hand), trap, fallen };
            if (((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", choices, 1, 1)).First() != trap) return false;
            foreach (int id in new[] { 71599346, 70368879, 32807848 }) f.Add(id, 0, CardLocation.Grave);
            f.Duel.MainPhase.SummonableCards.Add(f.Add(26077389, 0, CardLocation.Hand));
            return !f.Handler("FallenAndVirtuousEffect", fallen);
        });
        Check("Protect the first material before there is a target", "keep the only removal through the opening discard", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            foreach (int id in new[] { 63013339, 76072561, 63288574, 87746184 }) f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 14558127, 14558127, 59438930, 10045474 }) f.Add(id, 0, CardLocation.Hand);
            var removal = f.Add(30271097, 0, CardLocation.Hand);
            var other = f.Add(38817296, 0, CardLocation.Hand);
            var pool = new List<ClientCard> { removal, other };
            if (((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", pool, 1, 1)).First() != other) return false;
            f.Duel.Turn = 2;
            f.Duel.Player = 1;
            f.Add(14558127, 0, CardLocation.MonsterZone).Position = (int)CardPosition.FaceDownDefence;
            var attacker = f.Add(39552864, 1, CardLocation.MonsterZone);
            Set(attacker, "Attack", 1850);
            return (int)Call(f.Bot, "GetFallenAndVirtuousDestroyScore", attacker) >= 3500;
        });
        Check("Price the occupied zone before a blind set", "refill and a spare cost but no way to protect one material", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(15, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(26077389) });
            foreach (int id in new[] { 63013339, 76072561, 63288574, 8491309, 87746184 }) f.Add(id, 0, CardLocation.Extra);
            var body = f.Add(59438930, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(body);
            f.Add(71599346, 0, CardLocation.Hand);
            f.Add(34433770, 0, CardLocation.Hand);
            if (f.Handler("SavePairMaterial", body)) return false;
            f.Add(30271097, 0, CardLocation.Hand);
            return f.Handler("SavePairMaterial", body);
        });
        Check("Reserve a spare Roze after split", "defend only against uncovered lethal", "True", () =>
        {
            var f = new Fixture(2, 1);
            var spare = f.Add(37351134, 0, CardLocation.Hand);
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            var roze = f.Add(37351134, 0, CardLocation.MonsterZone, 1);
            Set(raye, "Position", (int)CardPosition.FaceUpDefence);
            Set(roze, "Position", (int)CardPosition.FaceUpDefence);
            f.Duel.Fields[0].LifePoints = 1500;
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(89631139, 1, CardLocation.MonsterZone, 1);
            if (f.Handler("RozeEffect", spare)) return false;
            f.Add(89631139, 1, CardLocation.MonsterZone, 2);
            if (!f.Handler("RozeEffect", spare)) return false;
            f.Duel.Phase = DuelPhase.Main2;
            return !f.Handler("RozeEffect", spare);
        });
        Check("Split at a material conversion window", "a second body exposes a stronger attacker", "True", () =>
        {
            var f = new Fixture(2, 1);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            var backrow = f.Add(98338153, 0, CardLocation.SpellZone);
            Set(backrow, "Position", (int)CardPosition.FaceDownDefence);
            var attacker = f.Add(26077389, 1, CardLocation.MonsterZone);
            Set(attacker, "Attack", 2100);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            var other = f.Add(37351134, 1, CardLocation.MonsterZone, 1);
            Set(other, "Position", (int)CardPosition.FaceDownDefence);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            Set(other, "Position", (int)CardPosition.FaceUpAttack);
            Set(attacker, "Attack", 1500);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            Set(attacker, "Attack", 2100);
            Set(zero, "Disabled", 1);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            Set(zero, "Disabled", 0);
            f.Chain(backrow, 0, other);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            return f.Handler("ZeroEffect", zero, 1) && Read(f.Bot, "ZeroDestroyTarget") == attacker &&
                (bool)Read(f.Bot, "ZeroExitClearancePending");
        });
        Check("Recycled Zero attacks before splitting", "reused card instance on a fresh summon", "True", () =>
        {
            var f = new Fixture(5, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            zero.Attacked = true;
            f.Bot.OnMove(zero, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.MonsterZone);
            if (!zero.Attacked) return false;
            f.Bot.OnMove(zero, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
            if (zero.Attacked || f.Handler("ZeroEffect", zero, 1)) return false;
            zero.Attacked = true;
            return f.Handler("ZeroEffect", zero, 1);
        });
        Check("Keep the only attack lane removal", "Vision discard after drawing a second Vision and Engage", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Fields[0].Init(30, 0, 0);
            f.Add(76072561, 0, CardLocation.Extra);
            var wall = f.Add(26077389, 1, CardLocation.MonsterZone);
            Set(wall, "Attack", 1900);
            f.Chain(f.Add(20508881, 0, CardLocation.SpellZone), 0);
            var cards = new[] { 34433770, 71599346, 9726841, 63166095, 20508881 }
                .Select(id => f.Add(id, 0, CardLocation.Hand)).ToList();
            var payments = cards.Where(c => !c.IsCode(63166095)).ToList();
            var ranked = (List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", payments, 1, 1);
            return !ranked[0].IsCode(71599345, 9726840);
        });
        Check("Rank repeated damage above a larger body", "live Lua, only while public and enabled", "True", () =>
        {
            var f = new Fixture(4, 0);
            var source = f.Add(27704731, 1, CardLocation.MonsterZone);
            var heavy = f.Add(89631139, 1, CardLocation.MonsterZone, 1);
            Set(heavy, "Attack", 4000);
            if ((int)Call(f.Bot, "PossibleChainDamage", source) != 500 ||
                (int)Call(f.Bot, "GetRemovalThreatScore", source) <=
                    (int)Call(f.Bot, "GetRemovalThreatScore", heavy)) return false;
            Set(source, "Disabled", 1);
            if ((int)Call(f.Bot, "PossibleChainDamage", source) != 0) return false;
            Set(source, "Disabled", 0);
            source.Position = (int)CardPosition.FaceDownDefence;
            return (int)Call(f.Bot, "PossibleChainDamage", source) == 0;
        });
        Check("Keep Linkage live after clearing the extra zone", "optional revival can close the lane", "True", () =>
        {
            var f = new Fixture(5, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 4000;
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(8491309, 0, CardLocation.MonsterZone, 5);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Add(26077389, 0, CardLocation.Grave);
            var partner = f.Add(37351134, 0, CardLocation.Grave);
            if (f.Handler("RozeEffect", partner, 1)) return false;
            f.Duel.Fields[0].Hand.Remove(link);
            return f.Handler("RozeEffect", partner, 1);
        });
        Check("Fund a small material across turns", "a main-zone spell cannot protect the set", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard>
            {
                NamedCard.Get(9726841), NamedCard.Get(26077389), NamedCard.Get(37351134)
            });
            foreach (int id in new[] { 63013339, 76072561, 63288574, 87746184 })
                f.Add(id, 0, CardLocation.Extra);
            f.Add(70368879, 0, CardLocation.Grave);
            var body = f.Add(94145021, 0, CardLocation.Hand);
            f.Duel.MainPhase.MonsterSetableCards.Add(body);
            f.Add(30271097, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            f.Add(98338153, 0, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            if (f.Handler("SavePairMaterial", body)) return false;
            f.Add(10045474, 0, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            if (!f.Handler("SavePairMaterial", body)) return false;
            f.Add(70368879, 0, CardLocation.Grave);
            return !f.Handler("SavePairMaterial", body);
        });
        Check("Compare a refill with stranded sets", "waiting body, then a live opposing effect", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].Init(15, 0, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(63013339, 0, CardLocation.Extra);
            f.Add(87746184, 0, CardLocation.Extra);
            var body = f.Add(59438930, 0, CardLocation.MonsterZone);
            body.Position = (int)CardPosition.FaceDownDefence;
            f.Duel.MainPhase.ReposableCards.Add(body);
            f.Add(70368879, 0, CardLocation.Grave);
            f.Add(70368879, 0, CardLocation.Grave);
            var power = f.Add(71599346, 0, CardLocation.Hand);
            f.Add(30271097, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            f.Add(98338153, 0, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            f.Add(10045474, 0, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
            var target = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(target, "Attack", 0);
            if (!f.Handler("PowerEffect", power) || (int)Read(f.Bot, "PowerMode") != 3) return false;
            f.Add(26077389, 1, CardLocation.MonsterZone, 1);
            return !(bool)Call(f.Bot, "CanRefillBeforeAttack");
        });
        Check("Prepare replacement before the normal summon", "exposed first attack and an open Engage window", "True", () =>
        {
            var f = new Fixture(2, 0);
            var main = f.Duel.MainPhase;
            main.CanBattlePhase = true;
            f.Duel.Fields[0].Init(20, 0, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(98338153) });
            foreach (int id in new[] { 63288574, 76072561, 8491309, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            f.Duel.Fields[1].SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0,
                (int)CardPosition.FaceDownDefence) { Controller = 1 };
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            main.SummonableCards.Add(f.Add(26077389, 0, CardLocation.Hand));
            main.ActivableCards.Add(engage);
            main.ActivableDescs.Add(0);
            main.ActivableIndexes.Add(0);
            f.AI.OnSelectIdleCmd(main);
            return Read(f.Bot, "pendingEngageSource") == engage &&
                ((int[])Read(f.Bot, "pendingEngageOrder")).First() == 9726840;
        });
        Check("Replace a lost first hit", "extra search makes up the gap only with enough remaining summons", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(37351134) });
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Bot.GetType().GetField("RayeTagSpent", Flags).SetValue(f.Bot, true);
            f.Bot.GetType().GetField("ZeroSummoned", Flags).SetValue(f.Bot, true);
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(63166095, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Hand);
            f.Add(63288574, 0, CardLocation.Extra);
            f.Add(90673289, 0, CardLocation.Extra);
            if ((bool)Call(f.Bot, "CanExtendAfterLostAttack")) return false;
            f.Add(8491309, 0, CardLocation.Extra);
            return (bool)Call(f.Bot, "CanExtendAfterLostAttack") &&
                f.Handler("ZeroEffect", zero) && (int)Read(f.Bot, "StrategicSearchTargetPending") == 9726840;
        });
        Check("Remove a live penalty before converting Kagari", "field departure can recover the missing attack", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 7600;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 76072561, 8491309, 90673289 }) f.Add(id, 0, CardLocation.Extra);
            var attacker = f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Add(63013339, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Hand);
            var removal = f.Add(5318639, 0, CardLocation.Hand);
            f.Add(22702055, 1, CardLocation.SpellZone, 5);
            Set(f.Add(89631139, 1, CardLocation.MonsterZone), "Attack", 1400);
            f.Bot.SetCard(ExecutorType.Activate, removal, 0);
            if ((bool)Call(f.Bot, "ClearAttackPenalty")) return false;
            Set(attacker, "Attack", 1300);
            if (!(bool)Call(f.Bot, "ClearAttackPenalty")) return false;
            f.Duel.Fields[1].LifePoints = 10000;
            return !(bool)Call(f.Bot, "ClearAttackPenalty");
        });
        Check("A spare trap can pay for Hayate", "Engage into Linkage with no set spell", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 9000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389),
                NamedCard.Get(37351134), NamedCard.Get(9726841) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            foreach (int id in new[] { 70368879, 71599346, 30271097 }) f.Add(id, 0, CardLocation.Grave);
            f.Add(56594520, 1, CardLocation.SpellZone, 5);
            var choices = new[] { 26077387, 9726840 };
            f.Add(10045474, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            if (((int[])Call(f.Bot, "PlanEngageSearch", choices))[0] != 26077387) return false;
            f.Add(10045474, 0, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            if (((int[])Call(f.Bot, "PlanEngageSearch", choices))[0] != 9726840)
                throw new Exception("search before draw / lane=" + Call(f.Bot, "OpenAttackLane", 0) +
                    " projected=" + Call(f.Bot, "EstimateHayateFinish", true));
            f.Add(63166095, 0, CardLocation.Grave);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            f.Duel.MainPhase.ActivableCards.Add(link);
            f.Duel.MainPhase.ActivableDescs.Add(0);
            f.Duel.MainPhase.ActivableIndexes.Add(0);
            var drawn = f.Add(26077389, 0, CardLocation.Hand);
            f.Duel.MainPhase.SummonableCards.Add(drawn);
            if (!(bool)Call(f.Bot, "ProjectStarterLethal", false)) return false;
            f.Duel.MainPhase.SummonableCards.Remove(drawn);
            f.Duel.Fields[0].Hand.Remove(drawn);
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            var fuel = (ClientCard)Read(f.Bot, "LinkageOtkSendTarget");
            return (int)Read(f.Bot, "plannedLinkageDestination") == 63288573 &&
                fuel != null && fuel.IsTrap() && fuel.IsFacedown();
        });
        Check("Keep a shared attack bonus", "a visible two-sided WIND field closes the last 500", "True", () =>
        {
            var f = new Fixture(2, 0);
            var main = f.Duel.MainPhase;
            main.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            var wall = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(wall, "Attack", 1500);
            var field = f.Add(45778932, 1, CardLocation.SpellZone, 5);
            var sky = f.Add(38817296, 0, CardLocation.Hand);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            main.SpellSetableCards.Add(sky);
            main.ActivableCards.Add(sky);
            main.ActivableDescs.Add(0);
            main.ActivableIndexes.Add(0);
            if ((int)Call(f.Bot, "SharedAttackBonus", CardAttribute.Fire) != 0 ||
                (int)Call(f.Bot, "SharedAttackBonus", CardAttribute.Wind) != 500) return false;
            f.AI.OnSelectIdleCmd(main);
            if ((string)Read(Read(f.Bot, "committedRoute"), "Name") != "SetUrgentLinkageFuel")
                throw new Exception("first action " + Read(Read(f.Bot, "committedRoute"), "Name") +
                    " damage=" + Call(f.Bot, "ProjectHayateFinish"));
            f.Duel.Fields[0].Hand.Remove(sky);
            f.Add(38817296, 0, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            main.SpellSetableCards.Clear();
            main.ActivableCards[0] = link;
            f.AI.OnSelectIdleCmd(main);
            if ((int)Read(f.Bot, "plannedLinkageDestination") != 63288573) return false;
            Set(field, "Disabled", 1);
            return (int)Call(f.Bot, "SharedAttackBonus", CardAttribute.Wind) == 0;
        });
        Check("Two copies need a different trigger", "reserve Hayate and convert only the actual pair", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[1].LifePoints = 9000;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 })
                f.Add(id, 0, CardLocation.Extra);
            var kaina = f.Add(12421694, 0, CardLocation.Extra);
            var camellia = f.Add(63013339, 0, CardLocation.Extra);
            f.Add(37351134, 0, CardLocation.MonsterZone);
            var target = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(target, "Attack", 0);
            if (f.Handler("EnablePartnerTrigger", kaina)) return false;
            var partner = f.Add(37351134, 0, CardLocation.Hand);
            if (!f.Handler("EnablePartnerTrigger", kaina)) return false;
            f.Duel.Fields[0].MonsterZone[0] = null;
            f.Duel.Fields[0].ExtraDeck.Remove(kaina);
            f.Add(12421694, 0, CardLocation.MonsterZone, 5);
            f.Add(37351134, 0, CardLocation.Grave);
            if (!f.Handler("RozeEffect", partner) || f.Handler("ConvertLinkAndPartner", camellia)) return false;
            f.Duel.Fields[0].Hand.Remove(partner);
            f.Add(37351134, 0, CardLocation.MonsterZone);
            if (!f.Handler("ConvertLinkAndPartner", camellia)) return false;
            for (int i = 0; i < 4; i++) f.Add(70368879, 0, CardLocation.Grave);
            return !f.Handler("ConvertLinkAndPartner", camellia);
        });
        Check("Search the normal before spending it on the extender", "ROTA is offered alongside Roze", "True", () =>
        {
            var f = new Fixture(3, 0);
            var main = f.Duel.MainPhase;
            main.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            foreach (int id in new[] { 63288574, 8491309, 76072561, 90673289 }) f.Add(id, 0, CardLocation.Extra);
            var wall = f.Add(89631139, 1, CardLocation.MonsterZone);
            Set(wall, "Attack", 1500);
            main.SummonableCards.Add(f.Add(37351134, 0, CardLocation.Hand));
            var search = f.Add(32807848, 0, CardLocation.Hand);
            main.ActivableCards.Add(search);
            main.ActivableDescs.Add(0);
            main.ActivableIndexes.Add(0);
            if (!(bool)Call(f.Bot, "CanAddBattlePartner")) return false;
            f.AI.OnSelectIdleCmd(main);
            if (Read(Read(f.Bot, "committedRoute"), "Offer") != search) return false;
            f.Bot.GetType().GetField("NormalSummoned", Flags).SetValue(f.Bot, true);
            return !(bool)Call(f.Bot, "CanAddBattlePartner");
        });
        Check("Separate ownership from control", "Camellia lent to opponent, then opposing Striker", "True", () =>
        {
            var f = new Fixture(4, 1);
            var borrowed = f.Add(63013339, 1, CardLocation.MonsterZone);
            f.Bot.OnMove(borrowed, 0, (int)CardLocation.Grave, 1, (int)CardLocation.MonsterZone);
            if ((bool)Read(f.Bot, "SkyStrikerMirrorObserved")) return false;
            Set(borrowed, "Owner", 0);
            f.Bot.OnChaining(1, borrowed);
            if ((bool)Read(f.Bot, "SkyStrikerMirrorObserved")) return false;
            var theirs = f.Add(26077389, 1, CardLocation.MonsterZone, 1);
            Set(theirs, "Owner", 1);
            f.Bot.OnMove(theirs, 1, (int)CardLocation.Hand, 1, (int)CardLocation.MonsterZone);
            return (bool)Read(f.Bot, "SkyStrikerMirrorObserved");
        });
        Check("Keep Raye through a harmless attack", "tie in DEF, tie in ATK, losing battle, actual targeting", "True", () =>
        {
            foreach (string mode in new[] { "tie", "trade", "weaker", "losing", "targeted" })
            {
                var f = new Fixture(4, 1);
                f.Duel.Phase = DuelPhase.BattleStart;
                var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
                if (mode != "trade") raye.Position = (int)CardPosition.FaceUpDefence;
                var attacker = f.Add(mode == "losing" ? 70781052 : mode == "weaker" ? 27288416 : 63013339,
                    1, CardLocation.MonsterZone);
                f.Duel.Fields[0].UnderAttack = true;
                f.Duel.Fields[0].BattlingMonster = raye;
                f.Duel.Fields[1].BattlingMonster = attacker;
                f.Add(25072579, 0, CardLocation.Extra);
                f.Add(90673289, 0, CardLocation.Extra);
                if (mode == "targeted")
                {
                    f.Chain(f.Add(10045474, 1, CardLocation.SpellZone), 0, raye);
                    f.Duel.ChainTargets.Add(raye);
                }
                if (mode == "tie" || mode == "weaker")
                {
                    var power = f.Add(71599346, 0, CardLocation.SpellZone);
                    power.Position = (int)CardPosition.FaceDownDefence;
                    ((List<CardAttribute>)Read(f.Bot, "PowerAttributes")).AddRange(
                        new[] { CardAttribute.Dark, CardAttribute.Light });
                    if (f.Handler("PowerEffect", power) ||
                        (int)Call(f.Bot, "GetFallenAndVirtuousDestroyScore", attacker) != 0) return false;
                }
                bool use = f.Offer(raye) == 0;
                if (use != (mode != "tie" && mode != "weaker"))
                    throw new Exception("Raye battle " + mode + " used=" + use);
            }
            return true;
        });
        Check("Do not race a pending attack stop", "field Raye paid, live Kaina or interrupted tag", "True", () =>
        {
            foreach (string mode in new[] { "live", "negated", "challenged", "missing", "other" })
            {
                var f = new Fixture(2, 1);
                f.Duel.Phase = DuelPhase.BattleStart;
                var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
                var attacker = f.Add(70781052, 1, CardLocation.MonsterZone);
                f.Duel.Fields[0].UnderAttack = true;
                f.Duel.Fields[0].BattlingMonster = raye;
                f.Duel.Fields[1].BattlingMonster = attacker;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(30271097) });
                f.Add(87746184, 0, CardLocation.Extra);
                f.Add(90673289, 0, CardLocation.Extra);
                if (mode != "missing") f.Add(12421694, 0, CardLocation.Extra);
                var fallen = f.Add(30271097, 0, CardLocation.SpellZone);
                fallen.Position = (int)CardPosition.FaceDownDefence;
                if (!f.Handler("RayeEffect", raye)) throw new Exception("No Raye tag " + mode);
                f.Bot.OnChaining(0, raye);
                f.Chain(raye, 0);
                f.Duel.Fields[0].MonsterZone[0] = null;
                raye.Location = CardLocation.Grave;
                f.Duel.Fields[0].Graveyard.Add(raye);
                f.Bot.OnMove(raye, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
                if (mode == "negated") f.Duel.NegatedChainIndexList.Add(1);
                if (mode == "challenged") f.Chain(f.Add(24224830, 1, CardLocation.SpellZone), 0, raye);
                ClientCard other = mode == "other" ? f.Add(77585513, 1, CardLocation.MonsterZone, 1) : null;
                bool use = f.Offer(fallen) == 0;
                if (use != (mode != "live") || other != null && Read(f.Bot, "FallenAndVirtuousDestroyTarget") != other)
                    throw new Exception("Fallen competition " + mode + " used=" + use);
            }
            return true;
        });
        Check("Retain Power after an attack stop", "resolution, negation, reset, expiry and distinct copy", "True", () =>
        {
            foreach (string mode in new[] { "live", "negated", "reset", "expired", "copy", "ownTurn", "effect", "departed" })
            {
                var f = new Fixture(2, mode == "ownTurn" ? 0 : 1);
                f.Duel.Phase = DuelPhase.BattleStart;
                var kaina = f.Add(12421694, 0, CardLocation.MonsterZone, 5);
                var threat = f.Add(28803166, 1, CardLocation.MonsterZone);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(90673289) });
                var power = f.Add(71599346, 0, CardLocation.SpellZone);
                power.Position = (int)CardPosition.FaceDownDefence;
                f.Chain(kaina, 0, threat);
                f.Duel.SolvingChainIndex = 1;
                if (mode == "negated") f.Duel.NegatedChainIndexList.Add(1);
                f.Bot.OnChainSolved(1);
                f.Bot.OnChainEnd();
                f.Duel.CurrentChain.Clear();
                f.Duel.CurrentChainInfo.Clear();
                f.Duel.NegatedChainIndexList.Clear();
                f.Duel.SolvingChainIndex = 0;
                if (mode == "expired" || mode == "ownTurn")
                {
                    f.Duel.Turn++;
                    f.Duel.Player = 1 - f.Duel.Player;
                    f.Bot.OnNewTurn();
                    if (mode == "expired") { f.Duel.Turn++; f.Duel.Player = 1; f.Bot.OnNewTurn(); }
                }
                if (mode == "reset") f.Bot.OnPosChange(threat, threat.Position, (int)CardPosition.FaceDownDefence);
                if (mode == "departed")
                {
                    f.Bot.OnMove(threat, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
                    f.Bot.OnMove(threat, 1, (int)CardLocation.Grave, 1, (int)CardLocation.MonsterZone);
                }
                if (mode == "effect") f.Chain(threat, 0);
                if (mode == "live" && ((int)Call(f.Bot, "VisiblePressure") != 0 ||
                    (int)Call(f.Bot, "GetRemainingEnemyBattleAttack") != 0)) return false;
                var other = mode == "copy" ? f.Add(28803166, 1, CardLocation.MonsterZone, 1) : null;
                ((List<CardAttribute>)Read(f.Bot, "PowerAttributes")).AddRange(
                    new[] { CardAttribute.Dark, CardAttribute.Light, CardAttribute.Earth });
                bool use = f.Handler("PowerEffect", power);
                if (use != (mode != "live" && mode != "ownTurn") ||
                    other != null && Read(f.Bot, "PowerTarget") != other)
                    throw new Exception("Power after Kaina " + mode + " used=" + use);
            }
            return true;
        });
        Check("Respect the unresolved Zero removal", "opposing field, CL2 split, then a fresh Fallen offer", "True", () =>
        {
            var f = new Fixture(2, 1);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Add(87746184, 0, CardLocation.Extra);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134), NamedCard.Get(30271097) });
            var fallen = f.Add(30271097, 0, CardLocation.SpellZone);
            fallen.Position = (int)CardPosition.FaceDownDefence;
            var field = f.Add(62265044, 1, CardLocation.SpellZone, 5);
            f.Duel.Fields[1].SpellZone[0] = new ClientCard(0, CardLocation.SpellZone, 0,
                (int)CardPosition.FaceDownDefence) { Controller = 1 };
            f.Chain(field, 0);
            int decision = f.AI.OnSelectChain(new[] { fallen, zero },
                new[] { 0, zero.Id * 16 + 1 }, new[] { false, false });
            if (decision != 1 || Read(f.Bot, "ZeroDestroyTarget") != field)
                throw new Exception("expected split before a second removal");
            f.Bot.OnChaining(0, zero);
            f.Chain(zero, 1);
            f.Duel.Fields[0].MonsterZone[5] = null;
            zero.Location = CardLocation.Grave;
            f.Duel.Fields[0].Graveyard.Add(zero);
            f.Bot.OnMove(zero, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
            if (f.AI.OnSelectChain(new[] { fallen }, new[] { 0 }, new[] { false }) != -1) throw new Exception("spent Fallen on the planned destruction");
            if (!(bool)f.Bot.OnSelectYesNo(76072561 * 16 + 2)) return false;
            var offered = new List<ClientCard> { f.Duel.Fields[1].SpellZone[0], field };
            return ((IList<ClientCard>)Call(f.Bot, "SelectZeroDestroyTarget", offered, 1, 1)).Single() == field;
        });
        Check("Take the opposing End Phase search", "after a split and an empty chain, alternate artwork in grave", "True", () =>
        {
            var f = new Fixture(2, 1);
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Add(37351134, 0, CardLocation.MonsterZone, 1);
            f.Add(76072561, 0, CardLocation.Grave);
            f.Add(63166095, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Grave);
            var shizuku = f.Add(90673289, 0, CardLocation.Extra);
            var amatsu = f.Add(25072579, 0, CardLocation.Extra);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095),
                NamedCard.Get(9726841), NamedCard.Get(98338153), NamedCard.Get(34433770) });
            f.Bot.GetType().GetField("ZeroExitClearancePending", Flags).SetValue(f.Bot, true);
            f.Bot.GetType().GetField("ZeroEffectSpent", Flags).SetValue(f.Bot, true);
            if (f.Offer(raye) != -1) return false;
            f.Duel.Phase = DuelPhase.End;
            f.Chain(f.Add(87746184, 0, CardLocation.Grave), 0);
            if (f.Offer(raye) != -1) return false;
            f.Bot.OnChainEnd();
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            if (f.Offer(raye) != 0) throw new Exception("passed the open search window");
            return f.AI.GetSelectedCards().Select(new List<ClientCard> { amatsu, shizuku }, 1, 1).Single() == shizuku;
        });
        Check("Expiring Widow before a hand trap", "CL2 over removal, CL4 after a monster responds", "True", () =>
        {
            foreach (bool late in new[] { false, true })
            {
                var f = new Fixture(2, 1);
                foreach (int id in new[] { 5318639, 9726841, 63166095 }) f.Add(id, 0, CardLocation.Grave);
                var source = f.Add(77482666, 1, CardLocation.MonsterZone);
                var widow = f.Add(98338153, 0, CardLocation.SpellZone);
                widow.Position = (int)CardPosition.FaceDownDefence;
                var droll = f.Add(94145021, 0, CardLocation.Hand);
                f.Chain(f.Add(5318639, 1, CardLocation.SpellZone), 0, widow);
                f.Bot.GetType().GetField("OpponentAddedFromMainDeckThisTurn", Flags).SetValue(f.Bot, true);
                if (late)
                {
                    f.Chain(droll, 0);
                    f.Chain(source, 0);
                }
                var option = late ? f.Add(14558127, 0, CardLocation.Hand) : droll;
                if (f.Offer(option, widow) != 1 || Read(f.Bot, "WidowAnchorTarget") != source ||
                    !(bool)Read(f.Bot, "WidowAnchorTakeControl")) return false;
            }
            return true;
        });
        Check("Droll ahead of Maxx C", "both offer orders, earlier draw and interrupted lock", "True", () =>
        {
            foreach (string mode in new[] { "draw", "search", "negated", "after Maxx", "expired" })
            {
                var f = new Fixture(2, 1);
                f.Duel.Fields[0].Init(30, 0, 0);
                var maxx = f.Add(23434538, 0, CardLocation.Hand);
                var droll = f.Add(94145021, 0, CardLocation.Hand);
                if (mode == "after Maxx")
                {
                    f.Chain(maxx, 0);
                    f.Duel.SolvingChainIndex = 1;
                    f.Bot.OnChainSolved(1);
                    f.Bot.OnChainEnd();
                    f.Duel.CurrentChain.Clear();
                    f.Duel.CurrentChainInfo.Clear();
                    f.Duel.SolvingChainIndex = 0;
                    f.Bot.OnDraw(0);
                }
                var summon = f.Add(26077387, 1, CardLocation.MonsterZone);
                f.Chain(summon, 0);
                if (mode == "search")
                    f.Bot.OnMove(null, 1, (int)CardLocation.Deck, 1, (int)CardLocation.Hand);
                else f.Bot.OnDraw(1);
                if (mode == "search" ? f.Offer(droll, maxx) != 0 :
                    mode == "after Maxx" ? f.Offer(droll) != 0 : f.Offer(maxx, droll) != 1) return false;
                f.Chain(droll, 0);
                if (mode == "negated") f.Duel.NegatedChainIndexList.Add(2);
                f.Duel.SolvingChainIndex = 2;
                f.Bot.OnChainSolved(2);
                f.Bot.OnChainEnd();
                f.Duel.CurrentChain.Clear();
                f.Duel.CurrentChainInfo.Clear();
                f.Duel.NegatedChainIndexList.Clear();
                f.Duel.SolvingChainIndex = 0;
                if (mode == "expired") f.Bot.OnNewTurn();
                f.Chain(summon, 0);
                if (mode != "after Maxx" && f.Handler("RespondToSummonWindow", maxx) !=
                    (mode == "negated" || mode == "expired")) return false;
            }
            return true;
        });
        Check("Protect pending control", "Ogre preserves only the live accepted steal target", "True", () =>
        {
            foreach (string mode in new[] { "live", "negated", "other" })
            {
                var f = new Fixture(3, 0);
                foreach (int id in new[] { 5318639, 9726841, 63166095 }) f.Add(id, 0, CardLocation.Grave);
                var source = f.Add(77482666, 1, CardLocation.MonsterZone);
                var widow = f.Add(98338153, 0, CardLocation.SpellZone);
                f.Bot.GetType().GetField("WidowAnchorTakeControl", Flags).SetValue(f.Bot, true);
                f.Bot.GetType().GetField("WidowAnchorTarget", Flags).SetValue(f.Bot, source);
                f.Chain(widow, 0, source);
                if (mode == "negated") f.Duel.NegatedChainIndexList.Add(1);
                f.Chain(mode == "other" ? f.Add(50954680, 1, CardLocation.MonsterZone, 1) : source, 0);
                var ogre = f.Add(59438930, 0, CardLocation.Hand);
                if (f.Handler("GhostOgreEffect", ogre) != (mode != "live")) return false;
            }
            return true;
        });
        Check("Respect the accepted search answer", "one live activation, Ash then Zero, MST, Power or Fallen", "True", () =>
        {
            var f = new Fixture(2, 1);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(37351134) });
            var engine = f.Add(57103969, 1, CardLocation.SpellZone);
            f.Chain(engine, 0);
            if ((int)Call(f.Bot, "GetZeroDestroyScore", engine) < 3000) return false;
            var ash = f.Add(14558127, 0, CardLocation.Hand);
            if (!f.Handler("AshBlossomEffect", ash)) return false;
            f.Chain(ash, 0);
            if (f.Handler("ZeroEffect", zero, 1) || (bool)Call(f.Bot, "CanDestroyWithFallen", engine) ||
                (bool)Call(f.Bot, "CanBanishWithPower", engine) ||
                f.Handler("MysticalSpaceTyphoonEffect", f.Add(5318639, 0, CardLocation.SpellZone))) return false;
            var other = f.Add(57103969, 1, CardLocation.SpellZone, 1);
            return f.Handler("ZeroEffect", zero, 1) && Read(f.Bot, "ZeroDestroyTarget") == other;
        });
        Check("Release a challenged interruption", "reported negation or public counter, unrelated response stays covered", "True", () =>
        {
            foreach (int mode in new[] { 0, 1, 2, 3 })
            {
                var f = new Fixture(2, 1);
                var field = f.Add(62265044, 1, CardLocation.SpellZone, 5);
                f.Chain(field, 0);
                var ash = f.Add(14558127, 0, CardLocation.Hand);
                f.Chain(ash, 0);
                if (mode == 0) f.Duel.NegatedChainIndexList.Add(2);
                if (mode == 1) f.Chain(f.Add(24224830, 1, CardLocation.SpellZone), 0, ash);
                if (mode == 2) f.Chain(f.Add(5318639, 1, CardLocation.SpellZone), 0);
                if (mode == 3) f.Chain(f.Add(65681983, 1, CardLocation.SpellZone), 0).Announces.Add(14558127);
                if ((bool)Call(f.Bot, "CanDestroyWithFallen", field) != (mode != 2)) return false;
            }
            return true;
        });
        Check("A stopped activation stays stopped after the chain", "confirmed only, new activation restores the source", "True", () =>
        {
            foreach (bool stopped in new[] { true, false })
            {
                var f = new Fixture(2, 1);
                var source = f.Add(57103969, 1, CardLocation.SpellZone);
                f.Chain(source, 0);
                f.Chain(f.Add(14558127, 0, CardLocation.Hand), 0);
                f.Duel.NegatedChainIndexList.Add(stopped ? 1 : 2);
                f.Bot.OnChainSolved(2);
                f.Bot.OnChainSolved(1);
                f.Bot.OnChainEnd();
                f.Duel.CurrentChain.Clear();
                f.Duel.CurrentChainInfo.Clear();
                f.Duel.NegatedChainIndexList.Clear();
                if (((int)Call(f.Bot, "GetZeroDestroyScore", source) == 0) != stopped) return false;
                f.Bot.OnChaining(1, source);
                f.Chain(source, 0);
                if ((int)Call(f.Bot, "GetZeroDestroyScore", source) == 0) return false;
            }
            return true;
        });
        Check("Separate removal from other chains", "field negate vs draw, and a later independent activation", "True", () =>
        {
            foreach (int id in new[] { 10045474, 98338153, 97268402, 23434538 })
            {
                var f = new Fixture(2, 1);
                var enemy = f.Add(50954680, 1, CardLocation.MonsterZone);
                f.Chain(enemy, 0);
                bool covered = id != 23434538;
                var reply = f.Add(id, 0, id == 97268402 || id == 23434538 ?
                    CardLocation.Hand : CardLocation.SpellZone);
                if (covered) f.Chain(reply, 0, enemy);
                else f.Chain(reply, 0);
                if (((int)Call(f.Bot, "GetZeroDestroyScore", enemy) == 0) != covered) return false;
                f.Duel.NegatedChainIndexList.Add(2);
                if ((int)Call(f.Bot, "GetZeroDestroyScore", enemy) == 0) return false;
            }
            return true;
        });
        Check("Count non-targeting removal without inventing a negate", "Ghost Ogre destroys the source but does not negate", "True", () =>
        {
            var f = new Fixture(2, 1);
            var enemy = f.Add(50954680, 1, CardLocation.MonsterZone);
            f.Chain(enemy, 0);
            f.Chain(f.Add(59438930, 0, CardLocation.Hand), 0);
            if ((bool)Call(f.Bot, "IsCurrentChainHandled", enemy) ||
                (bool)Call(f.Bot, "CanDestroyWithFallen", enemy) ||
                (int)Call(f.Bot, "GetZeroDestroyScore", enemy) != 0) return false;
            f.Duel.NegatedChainIndexList.Add(2);
            return (int)Call(f.Bot, "GetZeroDestroyScore", enemy) > 0;
        });
        Check("Preserve separate reasons to remove", "stopping a search does not stop lethal battle damage", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Fields[0].LifePoints = 1000;
            var enemy = f.Add(50954680, 1, CardLocation.MonsterZone);
            f.Chain(enemy, 0);
            f.Chain(f.Add(10045474, 0, CardLocation.SpellZone), 0, enemy);
            if (!(bool)Call(f.Bot, "IsCurrentChainHandled", enemy) ||
                !(bool)Call(f.Bot, "CanDestroyWithFallen", enemy)) return false;
            enemy.Attacked = true;
            return !(bool)Call(f.Bot, "CanDestroyWithFallen", enemy);
        });
        Check("Release the planned removal on negation", "same object, another copy and a negated split", "True", () =>
        {
            var f = new Fixture(2, 1);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var target = f.Add(57103969, 1, CardLocation.SpellZone, 0);
            var fallen = f.Add(30271097, 0, CardLocation.SpellZone);
            fallen.Position = (int)CardPosition.FaceDownDefence;
            f.Add(87746184, 0, CardLocation.Extra);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(30271097) });
            f.Chain(target, 0);
            f.Bot.GetType().GetField("ZeroDestroyTarget", Flags).SetValue(f.Bot, target);
            if (!(bool)Call(f.Bot, "CanDestroyWithFallen", target)) return false;
            f.Chain(zero, 1);
            var other = f.Add(57103969, 1, CardLocation.SpellZone, 1);
            if ((bool)Call(f.Bot, "CanDestroyWithFallen", target) ||
                !(bool)Call(f.Bot, "CanDestroyWithFallen", other)) return false;
            if (((IList<ClientCard>)Call(f.Bot, "SelectFallenAndVirtuousDestroyTarget",
                new List<ClientCard> { target, other }, 1, 1)).Single() != other) return false;
            f.Duel.Fields[1].SpellZone[1] = null;
            f.Duel.NegatedChainIndexList.Add(2);
            return f.Handler("FallenAndVirtuousEffect", fallen) &&
                Read(f.Bot, "FallenAndVirtuousDestroyTarget") == target;
        });
        Check("Respect accepted removal in both directions", "a pending targeted removal leaves Zero another choice", "True", () =>
        {
            var f = new Fixture(2, 1);
            var field = f.Add(62265044, 1, CardLocation.SpellZone, 5);
            var other = f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Chain(field, 0);
            f.Chain(f.Add(30271097, 0, CardLocation.SpellZone), 0, field);
            if (Call(f.Bot, "GetBestZeroDestroyTarget") != other) return false;
            f.Duel.NegatedChainIndexList.Add(2);
            return Call(f.Bot, "GetBestZeroDestroyTarget") == field;
        });
        Check("Do not spend Raye without a legal search", "no name, closed EMZ, spent Shizuku or search lock", "True", () =>
        {
            foreach (string reason in new[] { "GY", "zone", "spent", "locked" })
            {
                var f = new Fixture(2, 1);
                f.Duel.Phase = DuelPhase.End;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095),
                    NamedCard.Get(26077389), NamedCard.Get(37351134) });
                var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
                f.Add(90673289, 0, CardLocation.Extra);
                if (reason == "GY") f.Add(63166095, 0, CardLocation.Grave);
                if (reason == "zone") f.Add(8491309, 0, CardLocation.MonsterZone, 5);
                if (reason == "spent") f.Bot.GetType().GetField("ShizukuSummoned", Flags).SetValue(f.Bot, true);
                if (reason == "locked") f.Add(71564252, 1, CardLocation.MonsterZone);
                if (f.Offer(raye) != -1) throw new Exception("tagged despite " + reason);
            }
            return true;
        });
        Check("Recheck Shizuku after the tag", "a once-available spell now shares a grave name", "True", () =>
        {
            var f = new Fixture(2, 1);
            f.Duel.Phase = DuelPhase.End;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095),
                NamedCard.Get(98338153), NamedCard.Get(9726841) });
            var shizuku = f.Add(90673289, 0, CardLocation.MonsterZone, 5);
            f.Add(63166095, 0, CardLocation.Grave);
            f.Add(9726841, 0, CardLocation.Grave);
            var options = (int[])Call(f.Bot, "AvailableShizukuSearches");
            if (options.Length != 1 || options[0] != 98338152 || !f.Handler("ShizukuEffect", shizuku)) return false;
            f.Add(98338153, 0, CardLocation.Grave);
            return !f.Handler("ShizukuEffect", shizuku);
        });
        Check("A starter can still fall short", "real idle priority, live blocker and lower LP", "True", () =>
        {
            foreach (int life in new[] { 8000, 7000 })
            {
                var f = new Fixture(2, 0);
                var main = f.Duel.MainPhase;
                main.CanBattlePhase = true;
                f.Duel.Fields[0].Init(3, 0, 0);
                f.Duel.Fields[1].LifePoints = life;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841),
                    NamedCard.Get(37351134), NamedCard.Get(26077389) });
                foreach (int id in new[] { 76072561, 63288574, 8491309, 90673289 })
                    f.Add(id, 0, CardLocation.Extra);
                f.Add(91152256, 1, CardLocation.MonsterZone);
                f.Add(23424603, 1, CardLocation.SpellZone, 5);
                f.Add(20508881, 0, CardLocation.Grave);
                f.Add(38817296, 0, CardLocation.Grave);
                f.Add(26077389, 0, CardLocation.MonsterZone);
                var draw = f.Add(70368879, 0, CardLocation.Hand);
                main.ActivableCards.Add(draw);
                main.ActivableIndexes.Add(0);
                main.ActivableDescs.Add(0);
                f.AI.OnSelectIdleCmd(main);
                var route = Read(f.Bot, "committedRoute");
                if ((string)Read(route, "Name") != (life == 8000 ? "DrawForAttackGap" : "BattleLethalToBattle"))
                    return false;
            }
            return true;
        });
        Check("Keep Raye after clearing a defender", "fast prompt and battle entry share the stat-field line", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841), NamedCard.Get(63166095) });
            foreach (int id in new[] { 76072561, 63288574, 8491309 }) f.Add(id, 0, CardLocation.Extra);
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Add(22702055, 1, CardLocation.SpellZone, 5);
            f.Add(30271097, 0, CardLocation.Grave);
            f.Bot.OnSelectChain(new[] { raye });
            if (f.Handler("RayeEffect", raye)) return false;
            f.Duel.MainPhase = new MainPhase();
            f.Duel.MainPhase.CanBattlePhase = true;
            if (!(bool)Call(f.Bot, "BattleLethalToBattle")) return false;
            f.Chain(f.Add(70342110, 1, CardLocation.SpellZone), 0, raye);
            f.Duel.ChainTargets.Add(raye);
            return f.Handler("RayeEffect", raye);
        });
        Check("Separate stat modifiers from unknown protection", "visible field script, then hidden back row", "True", () =>
        {
            var f = new Fixture(3, 0);
            var field = f.Add(87430998, 1, CardLocation.SpellZone, 5);
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Duel.Fields[1].LifePoints = 2000;
            if (!(bool)Call(f.Bot, "IsPassiveCombatField", field) ||
                !(bool)Read(Call(f.Bot, "GetBattleRoute", false), "Lethal")) return false;
            field.Position = (int)CardPosition.FaceDownDefence;
            if ((bool)Call(f.Bot, "IsPassiveCombatField", field) ||
                !(bool)Call(f.Bot, "HasUnmodeledBattleDefense", (object)null)) return false;
            var other = f.Add(47355498, 1, CardLocation.SpellZone);
            return !(bool)Call(f.Bot, "IsPassiveCombatField", other);
        });
        Check("Preserve a two-card refill before a paid draw", "enough deck to resolve two draws", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Duel.Fields[0].Init(12, 0, 0);
            var power = f.Add(71599346, 0, CardLocation.Hand);
            var negate = f.Add(98338153, 0, CardLocation.Hand);
            f.Add(70368879, 0, CardLocation.Hand);
            var offers = new List<ClientCard> { power, negate };
            return ((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", offers, 1, 1)).First() == negate;
        });
        Check("A defender costs an attack", "return a set blocker over a public stat field", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(9726841, 0, CardLocation.Hand);
            var field = f.Add(87430998, 1, CardLocation.SpellZone, 5);
            var body = f.Add(32274490, 1, CardLocation.MonsterZone);
            body.Position = (int)CardPosition.FaceDownDefence;
            return (int)Call(f.Bot, "GetLemnisgateBounceValue", field) == 0 &&
                (int)Call(f.Bot, "GetLemnisgateBounceValue", body) >= 2500;
        });
        Check("Discard preserves the last draw, a second draw frees it", "live Lua and remaining hand", "True", () =>
        {
            var f = new Fixture(2, 0);
            var draw = f.Add(71599346, 0, CardLocation.Hand);
            var other = f.Add(30271097, 0, CardLocation.Hand);
            var offers = new List<ClientCard> { draw, other };
            if (((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", offers, 1, 1)).First() != other)
                return false;
            f.Add(70368879, 0, CardLocation.Hand);
            return ((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", offers, 1, 1)).First() == draw;
        });
        Check("Discard keeps a starter plus conversion", "preserve route after paying", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Add(63288574, 0, CardLocation.Extra);
            var link = f.Add(9726841, 0, CardLocation.Hand);
            var starter = f.Add(26077389, 0, CardLocation.Hand);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            var offers = new List<ClientCard> { link, starter, draw };
            return ((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", offers, 1, 1)).First() == draw;
        });
        Environment.SetEnvironmentVariable("SKYSTRIKER_LIVE_LUA", "1");
        Check("CrossTurn V52 snapshot", "regular executor, no lab override", "1351", () =>
        {
            var f = new Fixture();
            return ((System.Collections.IDictionary)typeof(SkyStriker2026Executor)
                .GetField("SkyChoices", Flags).GetValue(f.Bot)).Count;
        });
        Check("Existing public disable changes removal priority", "Game 38, same trap before and after binding", "True", () =>
        {
            var f = new Fixture(3, 0);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var trap = f.Add(25542642, 1, CardLocation.SpellZone);
            f.Add(78397661, 0, CardLocation.Extra);
            Set(zero, "Disabled", 1);
            int before = (int)Call(f.Bot, "GetFallenAndVirtuousDestroyScore", trap);
            trap.AddCardTarget(zero);
            int after = (int)Call(f.Bot, "GetFallenAndVirtuousDestroyScore", trap);
            return before < 3500 && after >= 3500 &&
                f.Handler("FallenAndVirtuousEffect", f.Add(30271097, 0, CardLocation.Hand));
        });
        Check("Current target valuation survives an intervening chain", "Game 38, pending public lock", "True", () =>
        {
            var f = new Fixture(3, 0);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(78397661, 0, CardLocation.Extra);
            var trap = f.Add(25542642, 1, CardLocation.SpellZone);
            f.Chain(zero, 0);
            f.Chain(trap, 0, zero);
            var fallen = f.Add(30271097, 0, CardLocation.Hand);
            return f.Offer(fallen) == 0;
        });
        Check("Follow confirmed development across chains", "Elfnote recovery with open hand effect", "True", () =>
        {
            foreach (string state in new[] { "resolved", "negated", "no movement", "used hand", "new turn" })
            {
                var f = new Fixture(1, 1);
                f.Duel.Phase = DuelPhase.Main1;
                if (state == "used hand")
                {
                    var hand = f.Add(56651978, 1, CardLocation.Hand);
                    f.Chain(hand, 0);
                    f.Bot.OnChainSolved(1);
                    f.Duel.CurrentChain.Clear();
                    f.Duel.CurrentChainInfo.Clear();
                    f.Duel.Fields[1].Hand.Remove(hand);
                }
                f.Chain(f.Add(56651978, 1, CardLocation.MonsterZone, 2), 1);
                f.Duel.SolvingChainIndex = 1;
                if (state != "no movement")
                    Call(f.Bot, "ObserveMovement", 1, CardLocation.Deck, 1, CardLocation.MonsterZone);
                if (state == "negated") f.Duel.NegatedChainIndexList.Add(1);
                f.Bot.OnChainSolved(1);
                f.Duel.SolvingChainIndex = 0;
                f.Bot.OnChainEnd();
                f.Duel.CurrentChain.Clear();
                f.Duel.CurrentChainInfo.Clear();
                f.Duel.NegatedChainIndexList.Clear();
                if (state == "new turn") f.Bot.OnNewTurn();
                f.Duel.Fields[1].MonsterZone[2] = null;
                for (int i = 0; i < 2; ++i)
                    f.Duel.Fields[1].Hand.Add(new ClientCard(0, CardLocation.Hand, i, 0));
                var recovery = f.Chain(f.Add(56651978, 1, CardLocation.Grave), 2);
                if ((bool)Call(f.Bot, "LiveResponse", recovery) != (state == "resolved")) return false;
            }
            return true;
        });
        Check("Opponent recovery does not spend an answer on our turn", "same operation, different player", "False/True", () =>
        {
            var f = new Fixture(2, 0);
            var link = f.Chain(f.Add(56651978, 1, CardLocation.Grave), 2);
            object first = Call(f.Bot, "LiveResponse", link);
            f.Duel.Player = 1;
            return first + "/" + Call(f.Bot, "LiveResponse", link);
        });
        Check("Routine Linkage set waits on the first turn", "ordinary set and late fallback differ", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Add(9726841, 0, CardLocation.Hand);
            var spell = f.Add(98338153, 0, CardLocation.Hand);
            f.Bot.SetCard(ExecutorType.SpellSet, spell, -1);
            return !(bool)Call(f.Bot, "SetUrgentLinkageFuel");
        });
        Check("A target check on the spell is different from a check on its victim", "Linkage source dependency", "True", () =>
        {
            var effect = typeof(SkyStriker2026Executor).GetNestedType("LuaEffect", Flags);
            var entry = Activator.CreateInstance(effect, true);
            var op = effect.GetField("Operation", Flags);
            op.SetValue(entry, "local c=e:GetHandler() if not c:IsRelateToEffect(e) then return end");
            var method = typeof(SkyStriker2026Executor).GetMethod("RequiresSpellOnField", Flags);
            if (!(bool)method.Invoke(null, new[] { entry })) return false;
            op.SetValue(entry, "local tc=Duel.GetFirstTarget() if tc:IsRelateToEffect(e) then return end");
            return !(bool)method.Invoke(null, new[] { entry });
        });
        Check("Self recovery is not removal", "Grave operation", "Recover", () =>
        {
            var f = new Fixture();
            var link = f.Chain(f.Add(56651978, 1, CardLocation.Grave), 2);
            return Call(f.Bot, "ForecastImpact", link);
        });
        Check("Banish cost does not remove our field", "Target in the activating grave", "Recover", () =>
        {
            var f = new Fixture();
            f.Add(90673288, 0, CardLocation.MonsterZone, 5);
            var link = f.Chain(f.Add(17751597, 1, CardLocation.Grave), 0, f.Add(44362883, 1, CardLocation.Grave));
            return Call(f.Bot, "ForecastImpact", link);
        });
        Check("Extra dump and deck search use different groups", "Select from a local group", "Gain", () =>
        {
            var f = new Fixture();
            return Call(f.Bot, "ForecastImpact", f.Chain(f.Add(29948294, 1, CardLocation.SpellZone), 0));
        });
        Check("Multiple possible sources stay possible", "Deck or grave", "Gain, Recover", () =>
        {
            var f = new Fixture();
            return Call(f.Bot, "ForecastImpact", f.Chain(f.Add(1984618, 1, CardLocation.SpellZone), 0));
        });
        Check("Draw grant is not a draw now", "Registered operation", "DeferredDraw", () =>
        {
            var f = new Fixture(2, 0);
            return Call(f.Bot, "ForecastImpact", f.Chain(f.Add(42141493, 1, CardLocation.Hand), 0));
        });
        Check("Same operation changes response with board", "Only a monster is exposed", "False/True", () =>
        {
            var f = new Fixture(2, 0);
            var link = f.Chain(f.Add(44146295, 1, CardLocation.MonsterZone), 0);
            var empty = Call(f.Bot, "LiveResponse", link);
            f.Add(90673288, 0, CardLocation.MonsterZone, 5);
            return empty + "/" + Call(f.Bot, "LiveResponse", link);
        });
        Check("New field activation and subsequent effect", "Public transition and target", "Gain/LockTarget", () =>
        {
            var f = new Fixture();
            var field = f.Add(35371948, 1, CardLocation.SpellZone, 5);
            f.Bot.OnMove(field, 1, (int)CardLocation.Hand, 1, (int)CardLocation.SpellZone);
            f.Bot.OnChaining(1, field);
            var link = new ChainInfo(field, 1, 0);
            f.Duel.CurrentChainInfo.Add(link);
            f.Duel.CurrentChain.Add(field);
            var opening = Call(f.Bot, "ForecastImpact", link);
            f.Bot.OnChainEnd();
            f.Duel.CurrentChainInfo.Clear();
            f.Duel.CurrentChain.Clear();
            var target = f.Add(30271097, 0, CardLocation.SpellZone);
            target.Position = (int)CardPosition.FaceDownDefence;
            f.Bot.OnChaining(1, field);
            return opening + "/" + Call(f.Bot, "ForecastImpact", f.Chain(field, 1, target));
        });
        Check("No observed activation remains ambiguous", "Description zero in isolation", "Unknown", () =>
        {
            var f = new Fixture();
            var c = f.Add(35371948, 1, CardLocation.SpellZone, 5);
            var link = new ChainInfo(c, 1, 0);
            f.Duel.CurrentChainInfo.Add(link);
            return Call(f.Bot, "ForecastImpact", link);
        });
        Check("Set from deck depends on available space", "Same link on two boards", "True/False", () =>
        {
            var f = new Fixture();
            var link = f.Chain(f.Add(30741503, 1, CardLocation.MonsterZone), 0,
                f.Add(57835716, 1, CardLocation.Removed));
            var available = Call(f.Bot, "LiveResponse", link);
            for (int i = 0; i < 5; i++) f.Add(25542642, 1, CardLocation.SpellZone, i);
            return available + "/" + Call(f.Bot, "LiveResponse", link);
        });
        Check("Continuous target belongs to the affected player", "Compare the two controllers", "Disable/Unknown", () =>
        {
            var f = new Fixture();
            var trap = f.Add(25542642, 1, CardLocation.SpellZone);
            var link = new ChainInfo(trap, 1, 0);
            f.Duel.CurrentChainInfo.Add(link);
            link.Targets.Add(f.Add(90673288, 0, CardLocation.MonsterZone, 5));
            var ours = Call(f.Bot, "ForecastImpact", link);
            link.Targets.Clear();
            link.Targets.Add(f.Add(30741503, 1, CardLocation.MonsterZone, 6));
            return ours + "/" + Call(f.Bot, "ForecastImpact", link);
        });
        Check("Alternate printing uses base operation", "Script missing for alternate art", "LoadGrave", () =>
        {
            var f = new Fixture();
            var link = new ChainInfo(f.Add(81439174, 1, CardLocation.SpellZone), 1, 0);
            f.Duel.CurrentChainInfo.Add(link);
            return Call(f.Bot, "ForecastImpact", link);
        });
        Check("Movement belongs to its resolving link", "No cost or cross-link leakage", "True", () =>
        {
            var f = new Fixture();
            var first = f.Chain(f.Add(56651978, 1, CardLocation.Grave), 2);
            var last = f.Chain(f.Add(17751597, 1, CardLocation.Grave), 0);
            var seen = (System.Collections.IDictionary)typeof(SkyStriker2026Executor).GetField("observations", Flags).GetValue(f.Bot);
            Call(f.Bot, "ObserveMovement", 1, CardLocation.Deck, 1, CardLocation.Hand);
            if (seen.Count != 0) return false;
            f.Duel.SolvingChainIndex = 2;
            Call(f.Bot, "ObserveMovement", 1, CardLocation.Grave, 1, CardLocation.Hand);
            if (seen.Contains(first) || Convert.ToString(seen[last]) != "Recover") return false;
            f.Bot.OnChainSolved(2);
            return seen.Count == 0;
        });
    }


    private static object Read(object target, string name)
    {
        return target.GetType().GetField(name, Flags).GetValue(target);
    }

    private static System.Collections.IList Project(Fixture f)
    {
        object state = Call(f.Bot, "CaptureSkyStrategicState");
        return (System.Collections.IList)Call(f.Bot, "ProjectOfferedLinks", state);
    }

    private static void RouteChecks()
    {
        Check("Vision waits for the first draw and preserves refill", "second copy in hand", "True", () =>
        {
            var f = new Fixture(1, 0);
            var first = f.Add(20508881, 0, CardLocation.SpellZone);
            var next = f.Add(20508881, 0, CardLocation.Hand);
            var spare = f.Add(30271097, 0, CardLocation.Hand);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095), NamedCard.Get(63166095) });
            f.Chain(first, 0);
            if (f.Handler("RadiantTyphoonVisionEffect", next)) return false;
            var offers = new List<ClientCard> { next, spare };
            if (((List<ClientCard>)Call(f.Bot, "OrderDiscardOptions", offers, 1, 1)).First() != spare)
                return false;
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            return f.Handler("RadiantTyphoonVisionEffect", next);
        });
        Check("Vision protects last Linkage before attack planning", "draw phase with Zero", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Draw;
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var vision = f.Add(20508881, 0, CardLocation.Hand);
            if (!f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            var link = f.Add(9726841, 0, CardLocation.Hand);
            if (f.Handler("RadiantTyphoonVisionEffect", vision) ||
                !(bool)Call(f.Bot, "IsLastBattleLinkage", link)) return false;
            f.Add(9726841, 0, CardLocation.Hand);
            return !(bool)Call(f.Bot, "IsLastBattleLinkage", link);
        });
        Check("Zero waits for our resolving Linkage", "battle replacement before split", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            zero.Attacked = true;
            f.Add(26077389, 0, CardLocation.Grave);
            f.Add(37351134, 0, CardLocation.Grave);
            f.Chain(f.Add(9726841, 0, CardLocation.SpellZone), 0);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            var vision = f.Add(20508881, 0, CardLocation.SpellZone, 1);
            if (f.Handler("RadiantTyphoonVisionEffect", vision)) return false;
            f.Chain(vision, 0);
            if (f.Handler("ZeroEffect", zero, 1)) return false;
            f.Duel.CurrentChain.Clear();
            f.Duel.CurrentChainInfo.Clear();
            return f.Handler("ZeroEffect", zero, 1);
        });
        Check("Keep the planned Shizuku through Main 2", "the only legal search is also in hand or set", "True", () =>
        {
            foreach (var location in new[] { CardLocation.Hand, CardLocation.SpellZone })
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.Main2;
                f.Duel.Fields[1].LifePoints = 600;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(98338153),
                    NamedCard.Get(63166095), NamedCard.Get(9726841), NamedCard.Get(34433770) });
                foreach (int id in new[] { 63166095, 9726841, 34433770, 12421694, 63288574 })
                    f.Add(id, 0, CardLocation.Grave);
                var widow = f.Add(98338153, 0, location);
                if (location == CardLocation.SpellZone) widow.Position = (int)CardPosition.FaceDownDefence;
                var source = f.Add(90673289, 0, CardLocation.MonsterZone, 5);
                f.Bot.GetType().GetField("ShizukuSummoned", Flags).SetValue(f.Bot, true);
                f.Duel.MainPhase.SpecialSummonableCards.Add(f.Add(25072579, 0, CardLocation.Extra));
                f.Duel.MainPhase.CanEndPhase = true;
                if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.ToEndPhase ||
                    Project(f).Count != 0) return false;
                f.Duel.Phase = DuelPhase.End;
                if (!f.Handler("ShizukuEffect", source) ||
                    !((int[])Call(f.Bot, "AvailableShizukuSearches")).SequenceEqual(new[] { 98338152 })) return false;
            }
            return true;
        });
        Check("Choose the final Link directly from Kaina", "same offers, only the location of Widow changes", "True", () =>
        {
            foreach (var location in new[] { CardLocation.Grave, CardLocation.Hand })
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.Main2;
                f.Add(12421694, 0, CardLocation.MonsterZone, 5);
                f.Add(98338153, 0, location);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(98338153) });
                var amatsu = f.Add(25072579, 0, CardLocation.Extra);
                var shizuku = f.Add(90673289, 0, CardLocation.Extra);
                f.Duel.MainPhase.SpecialSummonableCards.Add(shizuku);
                f.Duel.MainPhase.SpecialSummonableCards.Add(amatsu);
                f.Duel.MainPhase.CanEndPhase = true;
                var cmd = f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                var chosen = Read(f.Bot, "committedRoute");
                var expected = location == CardLocation.Grave ? amatsu : shizuku;
                if (cmd.Action != MainPhaseAction.MainAction.SpSummon || chosen == null ||
                    Read(chosen, "Offer") != expected) return false;
            }
            return true;
        });
        Check("Keep real defensive conversions", "large visible attacker, or a stale Shizuku without a pending search", "True", () =>
        {
            foreach (bool fresh in new[] { false, true })
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.Main2;
                var source = f.Add(90673289, 0, CardLocation.MonsterZone, 5);
                f.Bot.GetType().GetField("ShizukuSummoned", Flags).SetValue(f.Bot, fresh);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(98338153) });
                if (fresh) f.Add(89631139, 1, CardLocation.MonsterZone);
                if ((bool)Call(f.Bot, "PreserveEndPhaseAccess", source) ||
                    Call(f.Bot, "MaterialsForAmatsuSummon") == null) return false;
            }
            return true;
        });
        Check("Shared material filter preserves pending access", "quiet field then disabled", "True", () =>
        {
            var f = new Fixture(1, 0);
            var source = f.Add(90673289, 0, CardLocation.MonsterZone, 5);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(63166095) });
            f.Add(98338153, 0, CardLocation.Grave);
            f.Add(98338153, 0, CardLocation.Hand);
            f.Bot.GetType().GetField("ShizukuSummoned", Flags).SetValue(f.Bot, true);
            if (Call(f.Bot, "MaterialsForAmatsuSummon") != null ||
                Call(f.Bot, "MaterialsForKagariSummon") != null ||
                !(bool)Call(f.Bot, "PreserveEndPhaseAccess", source)) return false;
            Set(source, "Disabled", 1);
            return !(bool)Call(f.Bot, "PreserveEndPhaseAccess", source);
        });
        Check("An offered search can make another draw unnecessary", "no invented offers or LP", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(26077389), NamedCard.Get(9726841) });
            var engage = f.Add(63166095, 0, CardLocation.Hand);
            var draw = f.Add(70368879, 0, CardLocation.Hand);
            foreach (int id in new[] { 76072561, 63288574, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            if ((bool)Call(f.Bot, "ProjectStarterLethal", false)) return false;
            f.Duel.MainPhase.ActivableCards.Add(engage);
            if (!(bool)Call(f.Bot, "ProjectStarterLethal", false) ||
                f.Handler("UpstartGoblinEffect", draw) || f.Duel.Fields[0].GetMonsterCount() != 0)
                return false;
            f.Duel.Fields[1].LifePoints = 10000;
            return !(bool)Call(f.Bot, "ProjectStarterLethal", false);
        });
        Check("Pending search protects the next action's zone", "opposing response reopens evaluation", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Phase = DuelPhase.Battle;
            var source = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            var body = f.Add(37351134, 0, CardLocation.Hand);
            f.Bot.GetType().GetField("StrategicSearchTargetPending", Flags).SetValue(f.Bot, 9726840);
            f.Chain(source, 0);
            if (!(bool)Call(f.Bot, "AwaitBattleContinuation") || f.Handler("RozeEffect", body)) return false;
            f.Chain(f.Add(10045474, 1, CardLocation.SpellZone), 0, source);
            if ((bool)Call(f.Bot, "AwaitBattleContinuation")) return false;
            f.Bot.OnChainEnd();
            return (int)Read(f.Bot, "StrategicSearchTargetPending") == 0;
        });
        Check("Missing split material changes the battle route", "use a search and one hand extension", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Add(37351134, 0, CardLocation.Hand);
            f.Add(37351134, 0, CardLocation.Hand);
            f.Add(9726841, 0, CardLocation.Hand);
            foreach (int id in new[] { 76072561, 63288574, 25072579 })
                f.Add(id, 0, CardLocation.Extra);
            f.Duel.Fields[1].LifePoints = 9300;
            var route = Call(f.Bot, "GetBattleRoute", false);
            var steps = ((System.Collections.IEnumerable)Read(route, "Steps")).Cast<object>()
                .Select(step => (string)Read(step, "Kind")).ToArray();
            return (bool)Read(route, "Lethal") && !steps.Contains("zero-exit") &&
                steps.Contains("zero-search") && steps.Count(step => step == "hand-extension") == 1 &&
                (int)Read(route, "Damage") == 9500;
        });
        Check("Respect a lingering name negate in a projected finish", "attack remains legal, effects return after expiry", "True", () =>
        {
            foreach (int stopped in new[] { 76072561, 63288574, 26077389 })
            {
                var f = new Fixture(2, 1);
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
                var removed = f.Add(stopped, 0, CardLocation.Removed);
                f.Chain(f.Add(24224830, 1, CardLocation.SpellZone), 0, removed);
                f.Duel.SolvingChainIndex = 1;
                f.Bot.OnMove(removed, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
                f.Bot.OnChainSolved(1);
                f.Bot.OnChainEnd();
                f.Duel.CurrentChain.Clear();
                f.Duel.CurrentChainInfo.Clear();
                f.Duel.SolvingChainIndex = 0;
                f.Duel.Fields[1].SpellZone[0] = null;
                f.Duel.Player = 0;
                f.Duel.Turn = 3;
                f.Bot.OnNewTurn();
                var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
                Set(raye, "Attack", 1500);
                foreach (int id in new[] { 76072561, 63288574, 8491309 }) f.Add(id, 0, CardLocation.Extra);
                var route = Call(f.Bot, "GetBattleRoute", false);
                if ((bool)Read(route, "Lethal") || (int)Read(route, "Damage") < 1500) return false;
                if (stopped == 76072561 && (bool)Call(f.Bot, "CanSearchBattleLinkage")) return false;
                f.Duel.Turn = 4;
                f.Bot.OnNewTurn();
                if (!(bool)Read(Call(f.Bot, "GetBattleRoute", false), "Lethal")) return false;
            }
            return true;
        });
        Check("Raye searches the missing Battle Linkage", "Zero search consumes split", "True", () =>
        {
            var f = new Fixture(2, 0);
            f.Duel.Fields[1].LifePoints = 8000;
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            Set(raye, "Attack", 1500);
            foreach (int id in new[] { 76072561, 63288574, 8491309 })
                f.Add(id, 0, CardLocation.Extra);
            f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> { NamedCard.Get(9726841) });
            var route = Call(f.Bot, "GetBattleRoute", false);
            var steps = ((System.Collections.IEnumerable)Read(route, "Steps")).Cast<object>()
                .Select(step => (string)Read(step, "Kind")).ToArray();
            Console.WriteLine("Battle search damage=" + Read(route, "Damage") + " steps=" +
                string.Join(",", steps) + " search=" + Call(f.Bot, "CanSearchBattleLinkage") +
                " Raye=" + raye.Id + " reason=" + Read(route, "Reason"));
            return (bool)Read(route, "Lethal") && steps.Contains("zero-search") &&
                !steps.Contains("zero-exit") && steps.Count(step => step == "linkage") == 2;
        });
        Check("Main exit cannot swallow an offered Battle attack", "native exam stale main packet", "Attack", () =>
        {
            var f = new Fixture(3, 0);
            var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
            f.Duel.MainPhase.CanBattlePhase = true;
            f.Duel.MainPhase.CanEndPhase = true;
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            f.Duel.Phase = DuelPhase.BattleStart;
            f.Bot.OnNewPhase();
            var battle = new BattlePhase { CanEndPhase = true, CanMainPhaseTwo = true };
            battle.AttackableCards.Add(zero);
            return f.AI.OnSelectBattleCmd(battle).Action;
        });
        Check("Widow projects a controlled material with Roze", "Tiras to Zeke, then free Engage", "True", () =>
        {
            var f = new Fixture(3, 0);
            var tiras = f.Add(31386180, 1, CardLocation.MonsterZone);
            var roze = f.Add(37351134, 0, CardLocation.Hand);
            f.Add(63166095, 0, CardLocation.Hand);
            for (int i = 0; i < 3; ++i) f.Add(70368879, 0, CardLocation.Grave);
            f.Duel.Phase = DuelPhase.Main2;
            if ((int)Call(f.Bot, "ProjectControlExit", tiras) != 0) return false;
            f.Add(75147529, 0, CardLocation.Extra);
            if ((int)Call(f.Bot, "ProjectControlExit", tiras) != 75147529 ||
                !(bool)Call(f.Bot, "CanImmediatelyUseControlledMonster", tiras, false)) return false;
            if (tiras.Controller != 1 || Project(f).Count != 0) return false;
            f.Duel.Fields[1].MonsterZone[0] = null;
            f.Duel.Fields[0].MonsterZone[0] = tiras;
            tiras.Controller = 0;
            ((List<ClientCard>)Read(f.Bot, "ControlledEnemyCards")).Add(tiras);
            f.Duel.MainPhase.SummonableCards.Add(roze);
            if (f.AI.OnSelectIdleCmd(f.Duel.MainPhase).Action != MainPhaseAction.MainAction.Summon) return false;
            var g = new Fixture(3, 0);
            g.Duel.Phase = DuelPhase.Main2;
            var controlled = g.Add(31386180, 0, CardLocation.MonsterZone);
            ((List<ClientCard>)Read(g.Bot, "ControlledEnemyCards")).Add(controlled);
            g.Add(37351134, 0, CardLocation.MonsterZone, 1);
            g.Add(63166095, 0, CardLocation.Hand);
            var zeke = g.Add(75147529, 0, CardLocation.Extra);
            g.Duel.MainPhase.SpecialSummonableCards.Add(zeke);
            var links = Project(g);
            if (links.Count != 1 || (int)Read(Read(links[0], "After"), "MainOther") != 0) return false;
            g.AI.OnSelectIdleCmd(g.Duel.MainPhase);
            return Read(Read(g.Bot, "committedRoute"), "Offer") == zeke;
        });
        Check("Modern Link pairs use the same candidates without reserving targets", "visible threat and 2 materials", "True", () =>
        {
            foreach (int id in new[] { 75147529, 63013339, 98462037 })
            {
                var f = new Fixture(4, 0);
                f.Duel.Phase = DuelPhase.Main2;
                f.Add(89631139, 1, CardLocation.MonsterZone);
                f.Add(26077389, 0, CardLocation.MonsterZone, 0);
                f.Add(25072579, 0, CardLocation.MonsterZone, 5);
                for (int i = 0; i < (id == 98462037 ? 4 : 1); i++)
                    f.Add(70368879, 0, CardLocation.Grave);
                var link = f.Add(id, 0, CardLocation.Extra);
                f.Duel.MainPhase.SpecialSummonableCards.Add(link);
                var moves = Project(f);
                if (moves.Count != 1 || Read(f.Bot, "AzaleaDestroyTarget") != null ||
                    (int)Read(Read(moves[0], "After"), "MainRaye") != 0) return false;
                f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                var chosen = Read(f.Bot, "committedRoute");
                if (chosen == null || Read(chosen, "Offer") != link) return false;
            }
            return true;
        });
        Check("Every Alter printing binds its registered actions", "40 main / 15 extra, no side, hypothetical offers", "True", () =>
        {
            var f = new Fixture(3, 0);
            var main = f.Duel.MainPhase;
            var cards = new List<ClientCard>();
            var location = CardLocation.Hand;
            foreach (string line in File.ReadAllLines("Decks/AI_SkyStriker2026.ydk"))
            {
                if (line.Trim() == "!side") break;
                if (line.Trim() == "#extra") location = CardLocation.Extra;
                int id;
                if (!int.TryParse(line, out id)) continue;
                ClientCard card = f.Add(id, 0, location);
                cards.Add(card);
                main.ActivableCards.Add(card);
                main.ActivableDescs.Add(id * 16);
                if (location == CardLocation.Extra) main.SpecialSummonableCards.Add(card);
                else if (card.IsMonster()) main.SummonableCards.Add(card);
                else main.SpellSetableCards.Add(card);
            }
            Type planner = f.Bot.GetType().GetNestedType("SkyStrategicPlanner", Flags);
            var handlers = (List<CardExecutor>)Read(f.Bot, "skyHandlers");
            var branches = ((System.Collections.IEnumerable)planner.GetMethod("BindMain", Flags)
                .Invoke(null, new object[] { handlers, main })).Cast<object>().ToList();
            foreach (var card in cards)
            {
                var matches = branches.Where(b => Read(b, "Offer") == card)
                    .Select(b => (CardExecutor)Read(b, "Handler")).Where(h => h.CardId > 0).ToList();
                if (!matches.Any(h => h.Type == ExecutorType.Activate)) return false;
                if (handlers.Any(h => h.CardId > 0 && card.IsOriginalCode(h.CardId) &&
                    !matches.Contains(h))) return false;
            }
            return cards.Count == 55 && cards.Select(c => c.Id).Distinct().Count() == 30 &&
                Read(f.Bot, "committedRoute") == null && f.Bot.Executors.Count == handlers.Count;
        });
        Check("Closing plan reserves a slot and does not count duplicate Power", "T1 offers", "True", () =>
        {
            var f = new Fixture(1, 0);
            f.Add(98338153, 0, CardLocation.SpellZone, 0);
            f.Add(98338153, 0, CardLocation.SpellZone, 1);
            foreach (int id in new[] { 71599346, 71599346, 10045474 })
                f.Duel.MainPhase.SpellSetableCards.Add(f.Add(id, 0, CardLocation.Hand));
            f.Duel.MainPhase.CanEndPhase = true;
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            object plan = Read(f.Bot, "StrategicPlan");
            var sets = ((System.Collections.IEnumerable)Read(plan, "ClosingSets")).Cast<object>().ToList();
            return sets.Count == 2 && (string)Read(sets[0], "Name") == "CanSetInteraction" &&
                (string)Read(sets[1], "Name") == "SetPower" && Read(plan, "Selected") == sets[0];
        });
        Check("Battle and end are separate guarded exits", "no imaginary attacker on the second prompt", "True", () =>
        {
            foreach (bool attacker in new[] { true, false })
            {
                var f = new Fixture(4, 0);
                if (attacker) f.Add(89631139, 0, CardLocation.MonsterZone);
                f.Duel.MainPhase.CanBattlePhase = true;
                f.Duel.MainPhase.CanEndPhase = true;
                f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                object selected = Read(Read(f.Bot, "StrategicPlan"), "Selected");
                if (selected == null || (string)Read(selected, "Name") !=
                    (attacker ? "FinishMainForBattle" : "FinishMainForEnd")) return false;
            }
            return true;
        });
        Check("Only an offered backrow Engage can enter the root", "set spell is not in hand", "True", () =>
        {
            var f = new Fixture(2, 0);
            var engage = f.Add(63166095, 0, CardLocation.SpellZone);
            if ((bool)Read(Call(f.Bot, "CaptureSkyStrategicState"), "HandEngage")) return false;
            f.Duel.MainPhase.ActivableCards.Add(engage);
            if (!(bool)Read(Call(f.Bot, "CaptureSkyStrategicState"), "HandEngage")) return false;
            f.Bot.OnSelectChain(new ClientCard[0]);
            return !(bool)Read(Call(f.Bot, "CaptureSkyStrategicState"), "HandEngage");
        });
        Check("TY-PHON is conditional on the visible threat", "alternate extra route in Main 2", "True", () =>
        {
            var f = new Fixture(4, 0);
            f.Duel.Phase = DuelPhase.Main2;
            f.Add(89631139, 1, CardLocation.MonsterZone);
            f.Add(25072579, 0, CardLocation.MonsterZone, 5);
            var typhon = f.Add(93039339, 0, CardLocation.Extra);
            f.Duel.MainPhase.SpecialSummonableCards.Add(typhon);
            f.Duel.MainPhase.CanEndPhase = true;
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            object selected = Read(Read(f.Bot, "StrategicPlan"), "Selected");
            return Read(selected, "Offer") == typhon && (string)Read(selected, "Name") == "SuperStarslayerTyphonSummon";
        });
        Check("Zero shares its search and split allowance", "legal Link still clears the zone after a split", "True", () =>
        {
            var f = new Fixture(3, 0);
            f.Duel.Phase = DuelPhase.Main2;
            f.Bot.OnChaining(0, f.Add(76072561, 0, CardLocation.Grave));
            f.Add(37351134, 0, CardLocation.MonsterZone);
            f.Add(63288574, 0, CardLocation.MonsterZone, 5);
            f.Duel.MainPhase.SpecialSummonableCards.Add(f.Add(76072561, 0, CardLocation.Extra));
            var moves = Project(f);
            return moves.Count == 1 && !(bool)Read(Read(moves[0], "After"), "PendingZeroSearch");
        });
        Check("Use offered Engage when Zero has no search", "spent split, skipped trigger and live summon prompt", "True", () =>
        {
            foreach (string mode in new[] { "spent", "skipped", "live" })
            {
                var f = new Fixture(3, 0);
                f.Duel.Phase = DuelPhase.Main2;
                f.Duel.Fields[0].SetInitialDeck(new List<NamedCard> {
                    NamedCard.Get(98338153), NamedCard.Get(63166095), NamedCard.Get(9726841) });
                if (mode == "spent") f.Bot.OnChaining(0, f.Add(76072561, 0, CardLocation.Grave));
                var engage = f.Add(63166095, 0, CardLocation.Hand);
                var zero = f.Add(76072561, 0, CardLocation.MonsterZone, 5);
                f.Bot.OnMove(zero, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
                if ((bool)Read(f.Bot, "ZeroSearchPending") != (mode != "spent")) return false;
                if (mode == "live")
                {
                    if (!f.AI.OnSelectEffectYn(zero, -1) || (bool)Read(f.Bot, "ZeroSearchPending")) return false;
                    continue;
                }
                var main = f.Duel.MainPhase;
                main.CanEndPhase = true;
                main.ActivableCards.Add(engage);
                main.ActivableDescs.Add(0);
                main.ActivableIndexes.Add(0);
                if (f.AI.OnSelectIdleCmd(main).Action != MainPhaseAction.MainAction.Activate ||
                    Read(f.Bot, "pendingEngageSource") != engage || (bool)Read(f.Bot, "ZeroSearchPending")) return false;
            }
            return true;
        });
        Check("Roze plus an existing Link projects Zero and frees the MMZ", "Games 5/16/17/18/20/23/27", "True", () =>
        {
            foreach (int id in new[] { 63288574, 25072579, 90673289, 12421694 })
            {
                var f = new Fixture(4, 0);
                f.Duel.Phase = DuelPhase.Main2;
                var roze = f.Add(37351134, 0, CardLocation.MonsterZone, 0);
                var link = f.Add(id, 0, CardLocation.MonsterZone, 5);
                var zero = f.Add(76072561, 0, CardLocation.Extra);
                f.Duel.MainPhase.SpecialSummonableCards.Add(zero);
                var moves = Project(f);
                if (moves.Count != 1) return false;
                var after = Read(moves[0], "After");
                if (Read(Read(moves[0], "Action"), "Kind").ToString() != "LinkZero" ||
                    (int)Read(after, "MainRoze") != 0 || !(bool)Read(after, "GraveRoze") ||
                    !(bool)Read(after, "PendingZeroSearch") || (int)Read(after, "GraveAceMonsters") != 2 ||
                    f.Duel.Fields[0].MonsterZone[0] != roze || f.Duel.Fields[0].MonsterZone[5] != link ||
                    (bool)Read(f.Bot, "ZeroSummoned")) return false;
                f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                var chosen = Read(f.Bot, "committedRoute");
                if (chosen == null || Read(chosen, "Offer") != zero) return false;
            }
            return true;
        });
        Check("Offered Link rotations share material checks", "Kagari, Hayate, Amatsu, Kaina, Shizuku", "True", () =>
        {
            foreach (var pair in new[] { new[] {63288574, 25072579}, new[] {25072579, 90673289},
                new[] {12421694, 90673289}, new[] {8491309, 63288574}, new[] {90673289, 63288574},
                new[] {25072579, 12421694}, new[] {63288574, 8491309} })
            {
                var f = new Fixture(4, 0);
                if (pair[1] != 8491309) f.Duel.Phase = DuelPhase.Main2;
                f.Add(pair[0], 0, CardLocation.MonsterZone, 5);
                f.Add(63166095, 0, CardLocation.Grave);
                f.Add(89631139, 1, CardLocation.MonsterZone);
                var link = f.Add(pair[1], 0, CardLocation.Extra);
                if (Project(f).Count != 0) return false;
                f.Duel.MainPhase.SpecialSummonableCards.Add(link);
                var moves = Project(f);
                if (moves.Count != 1 || (bool)Read(f.Bot, "KagariSummoned") ||
                    (bool)Read(f.Bot, "ShizukuSummoned") || (bool)Read(f.Bot, "HayateSummoned") ||
                    (bool)Read(f.Bot, "KainaSummoned")) return false;
                f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
                var chosen = Read(f.Bot, "committedRoute");
                if (chosen == null || Read(chosen, "Offer") != link) return false;
            }
            return true;
        });
        Check("Raye quick window cannot reuse idle normal summon", "Game 8 T1", "True", () =>
        {
            var f = new Fixture(1, 0);
            var raye = f.Add(26077389, 0, CardLocation.MonsterZone);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Duel.MainPhase.SummonableCards.Add(f.Add(37351134, 0, CardLocation.Hand));
            f.Bot.OnSelectChain(new[] { raye });
            var state = Call(f.Bot, "CaptureSkyStrategicState");
            object route = Call(f.Bot, "GetStrategicRecommendation");
            return (int)Read(state, "RootActionMask") == (1 << 7) &&
                route != null && Read(route, "Kind").ToString() == "RayeTagZero" &&
                Project(f).Count == 0;
        });
        Check("Quick Linkage reuses set card, then idle prompt refreshes", "Game 28 T1", "True", () =>
        {
            var f = new Fixture(1, 0);
            var quick = f.Add(9726841, 0, CardLocation.Hand);
            f.Add(98338153, 0, CardLocation.SpellZone);
            f.Add(76072561, 0, CardLocation.Extra);
            f.Bot.OnSelectChain(new[] { quick });
            var route = Call(f.Bot, "GetStrategicRecommendation");
            if (route == null || Read(route, "Kind").ToString() != "ActivateLinkage") return false;
            f.Duel.MainPhase = new MainPhase();
            f.Duel.MainPhase.ActivableCards.Add(f.Add(63166095, 0, CardLocation.Hand));
            return (int)Call(f.Bot, "CurrentRootMask") == (1 << 2);
        });
        Check("Physical copies and effect descriptions remain distinct", "one main command, two descriptions", "True", () =>
        {
            var f = new Fixture(3, 0);
            var power = f.Add(71599346, 0, CardLocation.Hand);
            var second = f.Add(71599346, 0, CardLocation.Hand);
            foreach (var card in new[] { power, power, second })
            {
                f.Duel.MainPhase.ActivableCards.Add(card);
                f.Duel.MainPhase.ActivableDescs.Add(10 + f.Duel.MainPhase.ActivableDescs.Count);
            }
            f.Duel.MainPhase.SpellSetableCards.Add(power);
            f.Duel.MainPhase.CanEndPhase = true;
            f.AI.OnSelectIdleCmd(f.Duel.MainPhase);
            var rows = ((System.Collections.IEnumerable)Read(f.Bot, "promptRoutes")).Cast<object>().ToList();
            var modes = rows.Where(r => (string)Read(r, "Name") == "PowerEffect").ToList();
            return modes.Count == 3 && modes.Select(r => (int)Read(r, "Description")).SequenceEqual(new[] {10,11,12}) &&
                Read(modes[2], "Offer") == second && rows.Any(r => (string)Read(r, "Name") == "SetPower") &&
                rows.Any(r => (string)Read(r, "Name") == "FinishMainForEnd");
        });
    }

    public static int Main(string[] args)
    {
        NamedCardsManager.Init(Path.GetFullPath(args[0]));
        Run();
        RouteChecks();
        if (args.Contains("--live-lua")) LiveChecks();
        File.WriteAllText(args[1], new JavaScriptSerializer().Serialize(new {
            kind = "observed-state-dispatcher; not engine legality", checks = Results,
            passed = Failures == 0, failures = Failures }));
        return Failures == 0 ? 0 : 1;
    }
}
