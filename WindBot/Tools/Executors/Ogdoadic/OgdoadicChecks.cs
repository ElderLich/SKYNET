using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using WindBot.Game.AI.Decks;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;
using L = YGOSharp.OCGWrapper.Enums.CardLocation;
using A = WindBot.Game.MainPhaseAction.MainAction;

// Run in an isolated WindBot output directory with the Standard CDB as argument.
// Offered cards and events are synthetic. The dispatcher and card metadata are real.
internal class OgdoadicChecks
{
    private const int Nunu = 36010310, Nauya = 62405028, Zohah = 35998832, Keurse = 62383431;
    private const int Aron = 34172284, NightSword = 20295753, SnakeRain = 17189677;
    private const int Lily = 24050692, Daybreak = 78789356, Token = 78789357;
    private const int Habakiri = 13332685, Murakumo = 19899073, Futsu = 55397172;
    private const int Saji = 18176525, Aramasa = 40543231, Kusanagi = 82782870;
    private const int Prayers = 45171524, Ritual = 81560239, Purification = 17954937;
    private const int King = 11398059, Spider = 98978921, Lizardose = 9763474;
    private const int Unicorn = 38342335, Bao = 4731783, Masquerena = 65741786, Knight = 29301450;
    private const int Raviel = 96345184, Hamon = 50251045;
    private static int checkedCount;
    private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly List<int> MainDeck = new List<int>(), Extra = new List<int>();

    private readonly Duel duel = new Duel { IsNewRule = true, IsNewRule2020 = true, Turn = 1, Phase = DuelPhase.Main1 };
    private readonly GameAI ai;
    private ClientField Bot { get { return duel.Fields[0]; } }

    private OgdoadicChecks()
    {
        Bot.Init(40, 0, 0);
        duel.Fields[1].Init(40, 0, 1);
        Bot.LifePoints = 8000;
        Bot.SetInitialDeck(MainDeck.Select(NamedCard.Get));
        foreach (int id in Extra) Bot.ExtraDeck.Add(Card(id, L.Extra));
        ai = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "Ogdoadic", Dialog = "default" }), duel);
        ai.Executor = DecksManager.Instantiate(ai, duel);
        if (!(ai.Executor is OgdoadicExecutor) || ai.Executor.Deck != "AI_Ogdoadic") throw new Exception("registration");
        ai.OnNewTurn();
        ai.OnNewPhase();
    }

    private static void Assert(bool passed, string label)
    {
        if (!passed) throw new Exception("FAIL " + label);
        Console.WriteLine("PASS " + label);
        checkedCount++;
    }

    private static ClientCard Card(int id, L loc, int player = 0)
    {
        var c = new ClientCard(id, loc, 0, (int)CardPosition.FaceUpAttack) { Controller = player };
        if (c.Data == null) return c;
        foreach (string field in new[] { "Type", "Level", "Attribute", "Race", "Attack", "Defense", "LinkMarker" })
            typeof(ClientCard).GetProperty(field).SetValue(c, typeof(YGOSharp.OCGWrapper.Card).GetProperty(field).GetValue(c.Data));
        if (c.HasType(CardType.Link)) typeof(ClientCard).GetProperty("LinkCount").SetValue(c, c.Data.Level);
        if (c.HasType(CardType.Xyz) || c.HasType(CardType.Link)) typeof(ClientCard).GetProperty("Level").SetValue(c, 0);
        return c;
    }

    private ClientCard Add(int id, L loc, int player = 0)
    {
        var c = Card(id, loc, player);
        var field = duel.Fields[player];
        if (loc == L.Hand) field.Hand.Add(c);
        if (loc == L.Grave) field.Graveyard.Add(c);
        if (loc == L.MonsterZone)
        {
            c.Sequence = Array.IndexOf(field.MonsterZone, null);
            field.MonsterZone[c.Sequence] = c;
        }
        if (player == 0 && MainDeck.Contains(id))
        {
            typeof(ClientField).GetMethod("TrackRemoveFromDeck", Flags).Invoke(Bot, new object[] { id });
            Bot.Deck.RemoveAt(0);
        }
        return c;
    }

    private void Chain(ClientCard c, int offset = 0, int? description = null)
    {
        ai.OnChaining(c, c.Controller);
        duel.CurrentChain.Add(c);
        duel.CurrentChainInfo.Add(new ChainInfo(c, c.Controller, description ?? c.Id * 16 + offset));
        duel.LastChainPlayer = c.Controller;
    }

    private void End()
    {
        ai.OnChainEnd();
        duel.CurrentChain.Clear();
        duel.CurrentChainInfo.Clear();
        duel.SolvingChainIndex = 0;
        duel.LastChainPlayer = -1;
        duel.NegatedChainIndexList.Clear();
    }

    private void Resolve(int id, bool negated = false)
    {
        Chain(Card(id, L.Hand, 1));
        duel.SolvingChainIndex = 1;
        if (negated) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        End();
    }

    private bool Accept(ClientCard c, int offset = 0)
    {
        return ai.OnSelectEffectYn(c, c.Id * 16 + offset);
    }

    private int Pick(int hint, params ClientCard[] cards)
    {
        return ai.OnSelectCard(cards, 1, 1, hint, false).Single().Id;
    }

    private int DeckPick(int hint, params int[] ids)
    {
        return Pick(hint, ids.Select(id => Card(id, L.Deck)).ToArray());
    }

    private A Summon(int id)
    {
        var main = new MainPhase { CanEndPhase = true };
        main.SpecialSummonableCards.Add(Card(id, L.Extra));
        duel.MainPhase = main;
        return ai.OnSelectIdleCmd(main).Action;
    }

    private static void Opening()
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Hand);
        Assert(f.Accept(nunu), "Nunu opens");
        f.Chain(nunu);
        nunu.Location = L.Grave;
        f.Chain(Card(14558127, L.Hand, 1));
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Saji, Zohah) == Zohah, "Nunu resolution uses original link through movement and later opponent link");
        f.duel.SolvingChainIndex = 2;
        Assert(f.ai.Executor.OnSelectCard(new[] { Card(Saji, L.Deck), Card(Zohah, L.Deck) }, 1, 1, HintMsg.ToGrave, false) == null, "opponent resolution untouched");
        f.End();

        f = new OgdoadicChecks();
        f.Add(Nunu, L.Grave);
        var zohah = f.Add(Zohah, L.Grave);
        var keurse = f.Add(Keurse, L.Hand);
        var haba = f.Add(Habakiri, L.Hand);
        Assert(f.Accept(zohah, 1), "Zohah recovery");
        Assert(f.Pick(HintMsg.ToGrave, haba, keurse) == Keurse, "recover Zohah by sending stranded Keurse before chain notification");
        f.End();
        Assert(f.ai.Executor.OnSelectCard(new[] { haba, keurse }, 1, 1, HintMsg.ToGrave, false) == null, "interrupted pre-chain cost owner retired");
        f = new OgdoadicChecks();
        var nauya = f.Add(Nauya, L.Hand);
        Assert(!f.Accept(nauya) && !f.ai.HaveSelectedCards(), "lone Nauya avoids hand send");
        var main = new MainPhase { CanEndPhase = true };
        main.SummonableCards.Add(nauya);
        main.ActivableCards.Add(nauya);
        main.ActivableIndexes.Add(0);
        main.ActivableDescs.Add(Nauya * 16);
        f.duel.MainPhase = main;
        Assert(f.ai.OnSelectIdleCmd(main).Action == A.Summon, "lone Nauya takes offered normal summon");
        f.Bot.Hand.Remove(nauya);
        f.Chain(Card(Nauya, L.MonsterZone), 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Daybreak, Lily) == Lily, "Nauya takes Water Lily");
        f.End();
        f.Add(Nauya, L.MonsterZone);
        f.Chain(Card(Lily, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, NightSword, Keurse, Nunu) == Nunu, "Water Lily sends Nunu");
        f.End();
        f.Chain(Card(King, L.MonsterZone));
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Habakiri) == Habakiri, "King bridges resolved Nauya to Habakiri");
        f.End();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.Chain(Card(King, L.MonsterZone));
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Habakiri, Nauya) == Nauya, "new turn clears Nauya usage");
        f.End();

        f = new OgdoadicChecks();
        var king = f.Add(King, L.MonsterZone);
        var other = f.Add(Aramasa, L.MonsterZone);
        var snake = f.Add(Nauya, L.Hand);
        Assert(f.Accept(snake), "Nauya uses King as future tribute");
        f.Chain(snake);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Keurse) == Keurse, "Nauya sends Keurse");
        f.End();
        var light = f.Add(Keurse, L.Grave);
        var dark = f.Add(Nauya, L.Grave);
        Assert(f.Accept(light), "Keurse offers revival");
        Assert(f.Pick(HintMsg.Release, other, king) == King, "Keurse spends King");
        f.End();
        f.Chain(Card(Keurse, L.MonsterZone), 1);
        Assert(f.Pick(HintMsg.SpSummon, Card(Nunu, L.Grave), dark) == Nauya, "Keurse targets Nauya");
        f.End();
        f.Bot.Graveyard.Remove(light);
        light.Location = L.MonsterZone;
        light.Sequence = 2;
        f.Bot.MonsterZone[2] = light;
        f.Chain(Card(Nauya, L.MonsterZone), 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Lily, Daybreak) == Daybreak, "Keurse on board enables Daybreak");
    }

    private static void Tokens()
    {
        var f = new OgdoadicChecks();
        var day = f.Add(Daybreak, L.Hand);
        var nauya = f.Add(Nauya, L.MonsterZone);
        Assert(!f.Accept(day) && !f.ai.HaveSelectedCards(), "no Daybreak without valuable tribute");
        var light = f.Add(Keurse, L.MonsterZone);
        Assert(f.Accept(day), "Daybreak available after Keurse");
        Assert(f.Pick(0, nauya, light) == Keurse, "Daybreak unhinted cost");
        f.Chain(day);
        f.duel.SolvingChainIndex = 1;
        Assert(Enumerable.Range(0, 3).All(i => f.ai.OnSelectYesNo(210)), "all three additional tokens");
        f.End();

        int[] ladder = { Spider, Lizardose, Unicorn, Bao };
        for (int i = 0; i < ladder.Length; i++)
        {
            f = new OgdoadicChecks();
            var keep = f.Add(Nauya, L.MonsterZone);
            var token = f.Add(Token, L.MonsterZone);
            var previous = f.Add(i == 0 ? Token : ladder[i - 1], L.MonsterZone);
            Assert(f.Summon(ladder[i]) == A.SpSummon, "ladder accepts " + ladder[i]);
            int count = i == 0 ? 1 : 2;
            var materials = f.ai.OnSelectCard(new[] { keep, token, previous }, count, count, HintMsg.LinkMaterial, false);
            Assert(materials.Count == count && !materials.Contains(keep) && materials.Distinct().Count() == count, "ladder preserves Nauya for " + ladder[i]);
        }
        f = new OgdoadicChecks();
        f.Add(Lizardose, L.MonsterZone);
        f.Add(Nauya, L.MonsterZone);
        Assert(f.Summon(Unicorn) == A.ToEndPhase && !f.ai.HaveSelectedCards(), "missing token does not spend Nauya or queue materials");
        f.Add(Nunu, L.Grave);
        f.Add(14558127, L.Hand);
        var bao = f.Add(Bao, L.MonsterZone);
        Assert(f.Accept(bao), "Bao extends one level four");
        Assert(f.ai.OnSelectOption(new[] { Bao * 16 + 2, Bao * 16 + 3 }) == 1, "Bao chooses revival");
        f.Chain(bao);
        f.duel.SolvingChainIndex = 1;
        Assert(f.Pick(HintMsg.SpSummon, Card(Keurse, L.Grave), Card(Nunu, L.Grave)) == Nunu, "Bao revives missing level four");
    }

    private static void Mitsurugi()
    {
        var f = new OgdoadicChecks();
        var haba = f.Add(Habakiri, L.Hand);
        var prayers = f.Add(Prayers, L.Hand);
        Assert(!f.Accept(prayers), "hold Prayers when Habakiri can start");
        Assert(f.Accept(haba), "Habakiri hand opener");
        f.Chain(haba);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Kusanagi, Aramasa, Saji) == Saji, "summon Saji");
        Assert(f.Pick(HintMsg.Release, Card(King, L.MonsterZone), Card(Saji, L.MonsterZone)) == Saji, "tribute Saji");
        f.End();
        Assert(f.Accept(prayers), "Prayers after Habakiri");
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 1), "Prayers enables both effects");
        Assert(f.Pick(HintMsg.Release, Card(Futsu, L.Hand), haba) == Habakiri, "Prayers spends revealed Habakiri");
        f.Chain(prayers);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Futsu, Murakumo, Aramasa) == Aramasa, "Prayers adds Aramasa");
        var aramasa = f.Add(Aramasa, L.Hand);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 3), "pay 800 with summon");
        Assert(f.Pick(HintMsg.SpSummon, Card(Saji, L.Grave), aramasa) == Aramasa, "special summon Aramasa");
        f.Bot.LifePoints = 800;
        Assert(!f.ai.OnSelectYesNo(Prayers * 16 + 3), "refuse lethal damage");
        f.End();
        f.Chain(Card(Habakiri, L.Grave), 2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Prayers, Ritual) == Ritual, "tribute search adds Ritual");
        f.End();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        Assert(!f.Accept(haba), "Habakiri remains used next turn");
        f.duel.Turn = 1;
        f.ai.OnNewTurn();
        Assert(f.Accept(haba), "new duel clears Habakiri usage");

        f = new OgdoadicChecks();
        var murakumo = f.Add(Murakumo, L.Hand);
        f.Chain(Card(Saji, L.Grave));
        f.End();
        var ritual = f.Add(Ritual, L.Hand);
        Assert(f.Accept(ritual), "Ritual offered");
        Assert(f.ai.OnSelectOption(new[] { Ritual * 16 + 1, Ritual * 16 + 2 }) == 1, "Ritual from hand first");
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.Release, Aron, NightSword, Kusanagi) == Kusanagi, "first material Kusanagi");
        Assert(f.DeckPick(HintMsg.Release, Saji, NightSword) == NightSword, "second material Night Sword");
        f.End();
        f.Chain(Card(Kusanagi, L.Grave));
        Assert(f.Pick(HintMsg.AddToHand, Card(Saji, L.Grave), Card(Ritual, L.Grave)) == Ritual, "Kusanagi recovers Ritual");
        f.End();
        f.Bot.Hand.Remove(murakumo);
        murakumo.Location = L.MonsterZone;
        f.Bot.MonsterZone[0] = murakumo;
        Assert(f.ai.OnSelectOption(new[] { Ritual * 16 + 2, Ritual * 16 + 1 }) == 1, "Ritual switches to deck when Murakumo already present");
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Habakiri, Futsu) == Futsu, "deck mode summons Futsu");
        Assert(f.Pick(HintMsg.Release, murakumo, Card(Aron, L.Hand)) == Aron, "Aron covers eight levels");
        f.End();
        var aron = f.Add(Aron, L.Grave);
        Assert(!f.Accept(aron), "missing second tribute rejects Aron");
        var futsu = f.Add(Futsu, L.MonsterZone);
        Assert(f.Accept(aron), "Aron revives with two reusable rituals");
        var group = f.ai.OnSelectCard(new[] { Card(King, L.MonsterZone), murakumo, futsu }, 2, 2, HintMsg.Release, false);
        Assert(group.Contains(murakumo) && group.Contains(futsu), "Aron selects exact ritual pair");
    }

    private static void Interruptions()
    {
        var f = new OgdoadicChecks();
        var rain = f.Add(SnakeRain, L.Hand);
        f.Add(14558127, L.Hand);
        Assert(f.Accept(rain), "Rain can pay discard");
        f.Chain(rain);
        f.duel.SolvingChainIndex = 1;
        var rainTargets = new[] { Nunu, Nunu, Aron, Zohah, Keurse, Nauya, NightSword }.Select(id => Card(id, L.Deck)).ToList();
        var picked = f.ai.OnSelectCard(rainTargets, 4, 4, HintMsg.ToGrave, false);
        Assert(picked.Select(c => c.Id).SequenceEqual(new[] { Nunu, Nauya, Keurse, Zohah }), "Rain selects four distinct names");
        f.End();
        f.Resolve(91800273);
        Assert(!f.Accept(rain) && !f.ai.HaveSelectedCards(), "Shifter blocks Rain");
        f.duel.Turn++;
        f.ai.OnNewTurn();
        Assert(!f.Accept(rain), "Shifter persists next turn");
        f.duel.Turn++;
        f.ai.OnNewTurn();
        Assert(f.Accept(rain), "Shifter expires");
        f.End();
        f = new OgdoadicChecks();
        var king = f.Add(King, L.MonsterZone);
        f.Resolve(94145021);
        Assert(!f.Accept(king) && !f.ai.HaveSelectedCards(), "Droll blocks King");
        f.duel.Turn++;
        f.ai.OnNewTurn();
        f.Resolve(94145021, true);
        Assert(f.Accept(king), "negated Droll does not block King");
        f.End();
        typeof(ClientCard).GetProperty("Disabled").SetValue(king, 1);
        Assert(!f.Accept(king), "disabled King declines");
        f.Add(Nauya, L.Grave);
        Assert(f.Accept(f.Add(Keurse, L.Grave)), "Keurse recovers through disabled King");
        f.End();
        f = new OgdoadicChecks();
        f.Add(Nauya, L.Grave);
        f.Add(King, L.MonsterZone);
        f.Chain(Card(Lily, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Keurse) == Keurse, "Lily recovers missing Keurse after stopped Nauya");
        f.End();
        f.Resolve(23434538);
        f.Add(Keurse, L.MonsterZone);
        Assert(!f.Accept(f.Add(Daybreak, L.Hand)), "resolved Maxx C stops token ladder");
        f = new OgdoadicChecks();
        f.duel.Player = 1;
        var trap = f.Add(Purification, L.SpellZone);
        Assert(!f.Accept(trap), "trap rejects empty chain");
        f.Chain(Card(14558127, L.Hand, 1));
        Assert(f.Accept(trap), "trap answers enemy");
        Assert(f.Pick(0, Card(Keurse, L.MonsterZone), Card(Murakumo, L.MonsterZone)) == Murakumo, "trap prefers tribute payoff");
        f.End();
        f.Chain(Card(Masquerena, L.MonsterZone));
        f.duel.SolvingChainIndex = 1;
        Assert(f.Pick(HintMsg.SpSummon, Card(Unicorn, L.Extra), Card(Knight, L.Extra)) == Knight, "I:P chooses S:P");
        f.End();
        f.Chain(Card(Knight, L.MonsterZone));
        var faceDown = new ClientCard(0, L.MonsterZone, 0, (int)CardPosition.FaceDownDefence) { Controller = 1 };
        Assert(f.Pick(HintMsg.Remove, Card(Murakumo, L.MonsterZone), faceDown) == 0, "S:P takes offered opposing unknown card without identity");
        Assert(f.ai.Executor.OnSelectPlace(King, 0, L.MonsterZone, 0x42) == 0x02, "King leaves offered extra zone clear");
    }

    private static void Recovery()
    {
        var f = new OgdoadicChecks();
        var day = f.Add(Daybreak, L.Hand);
        f.Add(Keurse, L.MonsterZone);
        f.Chain(Card(27204311, L.Hand, 1));
        Assert(f.Accept(day), "Daybreak chains before Nibiru removes Keurse");
        f.Chain(day);
        f.duel.SolvingChainIndex = 2;
        Assert(!f.ai.OnSelectYesNo(210), "no excess tokens before Nibiru");
        f.End();

        f = new OgdoadicChecks();
        var primal = f.Add(27204312, L.MonsterZone);
        var nibiru = f.Add(27204311, L.MonsterZone, 1);
        var usedDay = f.Add(Daybreak, L.Grave);
        Assert(f.Accept(usedDay, 1), "Daybreak GY extension after wipe");
        Assert(f.Pick(HintMsg.ToDeck, Card(Nunu, L.Removed), Card(NightSword, L.Removed)) == NightSword,
            "recycle banished Night Sword");
        f.Chain(usedDay, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Aron, Saji, NightSword) == NightSword, "mill Night Sword for token partner");
        f.End();
        Assert(f.Accept(Card(NightSword, L.Grave)), "Night Sword trigger");
        f.End();
        var serpent = f.Add(NightSword, L.MonsterZone);
        Assert(f.Summon(8602351) == A.SpSummon, "Echidna recovery offered");
        Assert(f.ai.OnSelectCard(new[] { primal, serpent }, 2, 2, HintMsg.LinkMaterial, false).Count == 2,
            "Echidna uses token and Reptile");
        f.ai.CleanSelectMaterials();
        var echidna = Card(8602351, L.MonsterZone);
        Assert(f.Accept(echidna), "Echidna on summon");
        Assert(f.Pick(HintMsg.Faceup, Card(NightSword, L.MonsterZone, 1), nibiru) == 27204311, "zero highest attack");
        f.End();
        Assert(!f.Accept(echidna, 1), "no search if zero attack effect interrupted");
        typeof(ClientCard).GetProperty("Attack").SetValue(nibiru, 0);
        Assert(f.Accept(echidna, 1), "Echidna search after observed attack change");
        f.Chain(echidna, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Aron, Habakiri) == Habakiri, "recover Habakiri after Nibiru");

        f = new OgdoadicChecks();
        var saji = f.Add(Saji, L.MonsterZone);
        f.Chain(saji);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Purification, Ritual, Prayers) == Prayers, "Saji fetches Prayers");
        f.End();
        var reptile = f.Add(Aron, L.Hand);
        var prayer = f.Add(Prayers, L.Hand);
        Assert(f.Accept(prayer) && f.ai.OnSelectYesNo(Prayers * 16 + 1), "Saji plus Reptile activates both Prayers modes");
        Assert(f.Pick(HintMsg.Release, saji, reptile) == Aron, "Saji preserved as Xyz material");
        f.Chain(prayer);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Habakiri, Aramasa) == Aramasa, "Prayers obtains a second level four");
        f.End();
        var aramasa = f.Add(Aramasa, L.MonsterZone);
        f.Chain(aramasa);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Murakumo, Habakiri) == Habakiri, "Aramasa bridges to Habakiri");
        f.End();
        Assert(f.Summon(King) == A.SpSummon, "King on two level fours");
        Assert(f.ai.OnSelectCard(new[] { saji, aramasa }, 2, 2, HintMsg.XyzMaterial, false).Count == 2, "King material pair");
        f.ai.CleanSelectMaterials();

        f = new OgdoadicChecks();
        f.duel.Player = 1;
        var mural = f.Add(Murakumo, L.Grave);
        var setPrayer = f.Add(Prayers, L.SpellZone);
        f.Add(Nauya, L.MonsterZone, 1);
        Assert(!f.Accept(setPrayer), "no revival assumed for unsummoned ritual");
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(mural, 1);
        Assert(f.Accept(setPrayer), "opponent-turn Prayers revives properly summoned ritual");
        f.Chain(setPrayer);
        f.duel.SolvingChainIndex = 1;
        Assert(!f.ai.OnSelectYesNo(Prayers * 16 + 2), "skip exclusive search to revive");
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4), "take revival offer");
        Assert(f.Pick(HintMsg.SpSummon, Card(Saji, L.Grave), mural) == Murakumo, "revive Murakumo on opposing field");
        f.End();
        var boss = Card(Murakumo, L.MonsterZone);
        Assert(f.Accept(boss), "Murakumo wipe");
        f.End();
        Assert(!f.Accept(boss, 1), "Murakumo ignores empty chain");
        f.Chain(Card(Nauya, L.MonsterZone, 1));
        Assert(f.Accept(boss, 1), "Murakumo discard or negate");
        f.End();
        var futsu = Card(Futsu, L.MonsterZone);
        Assert(f.Accept(futsu), "Futsu answer to opposing summon");
        Assert(f.Pick(HintMsg.SpSummon, Card(Aron, L.Grave), mural) == Murakumo, "Futsu prefers wipe");
        f.End();
        f.Chain(Card(Futsu, L.Grave), 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Purification) == Purification, "Futsu takes second backrow with Prayers set");
        Assert(f.ai.OnSelectYesNo(Futsu * 16 + 2), "Futsu revive after tribute");
        f.End();
        f.Add(King, L.MonsterZone);
        var purge = f.Add(Purification, L.Grave);
        Assert(f.Accept(purge, 1), "Purification grave revival");
        Assert(f.Pick(HintMsg.SpSummon, Card(Nauya, L.Grave), mural) == Murakumo, "Purification targets Murakumo");
        f.Chain(purge, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.Pick(HintMsg.Release, futsu, Card(King, L.MonsterZone)) == King, "Purification releases spare monster");
    }

    // Bao destroys on resolution. Duster still clears our set cards.
    // Duster threatens the only set card after Habakiri's reveal was used.
    private static void PrayersAgainstDuster(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        var haba = f.Add(Habakiri, L.Hand);
        if (branch != "unused reveal")
        {
            f.Chain(haba);
            f.Solve(1);
        }
        if (branch == "no Habakiri") f.Move(haba, L.Grave);
        if (!reverse) f.Add(14558127, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        var saji = f.Add(Saji, L.Grave);
        var kusa = f.Add(Kusanagi, L.Grave);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 1);
        var aron = f.Add(Aron, L.Grave);
        f.Move(aron, L.MonsterZone, 2);
        var prayer = f.Bot.SpellZone[2] = f.Add(Prayers, L.SpellZone);
        prayer.Sequence = 2;
        prayer.Position = (int)CardPosition.FaceDownDefence;
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        if (branch == "low LP") f.Bot.LifePoints = 800;
        var enemy = f.duel.Fields[1];
        var duster = enemy.SpellZone[0] = Card(18144506, L.SpellZone, 1);
        f.Chain(duster, description: 0);
        string label = ", " + branch + ", reversed " + reverse;
        var replies = reverse ? new[] { prayer, bao } : new[] { bao, prayer };
        int choice = f.ai.OnSelectChain(replies, replies.Select(c => c.Id * 16).ToArray(), new bool[2]);
        if (branch != "save")
        {
            Assert(choice == -1 && !f.ai.HaveSelectedCards(), "hold Prayers and Bao against Duster" + label);
            return;
        }
        Assert(choice == Array.IndexOf(replies, prayer), "use set Prayers before Duster resolves" + label);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 1), "enable both Prayers effects before Duster" + label);
        var costs = reverse ? new[] { haba, nunu, aron } : new[] { aron, nunu, haba };
        Assert(f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single() == haba,
            "tribute the revealed hand copy and keep Aron and Nunu" + label);
        f.Move(haba, L.Grave);
        prayer.Position = (int)CardPosition.FaceUpAttack;
        f.Chain(prayer);
        f.duel.SolvingChainIndex = 2;
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 2)
            && f.DeckPick(HintMsg.AddToHand, Murakumo, Futsu, Aramasa) == Aramasa,
            "search Aramasa before paying damage on chain link two" + label);
        var aramasa = f.Add(Aramasa, L.Hand);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 3), "take survivable damage to summon Aramasa" + label);
        f.Bot.LifePoints -= 800;
        var targets = reverse ? new[] { aramasa, saji, kusa } : new[] { kusa, saji, aramasa };
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4) && f.Pick(HintMsg.SpSummon, targets) == Aramasa,
            "summon the searched Aramasa over the other Mikoto" + label);
        var positions = reverse ? new[] { CardPosition.FaceUpAttack }
            : new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        var chosen = f.ai.OnSelectPosition(Aramasa, positions);
        Assert(chosen == (reverse ? CardPosition.FaceUpAttack : CardPosition.FaceUpDefence)
            && !f.ai.HaveSelectedPosition(), "defend with Aramasa above Duster only when offered" + label);
        aramasa.Position = (int)chosen;
        f.Move(aramasa, L.MonsterZone, 0);
        f.Solve(2);
        f.Move(prayer, L.Grave);
        f.Solve(1);
        Assert(!f.ai.Executor.OnSelectBattleDirectAttack(aramasa, true)
            && f.ai.Executor.OnSelectBattleDirectAttack(aron, true),
            "only the Prayers summon loses direct attacks" + label);
    }

    // After Aron's revival, Duster threatens Prayers and a set Called
    // by the Grave. The same hand can have spent Called on the prior turn.
    private static void PrayersWithCalled(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        var haba = f.Add(Habakiri, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        var nauya = f.Add(Nauya, L.Hand);
        f.Chain(haba);
        f.Solve(1);
        var saji = f.Add(Saji, L.Grave);
        var old = f.Add(Aramasa, L.Grave);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 1);
        var aron = f.Add(Aron, L.Grave);
        f.Move(aron, L.MonsterZone, 2);
        var prayer = f.Bot.SpellZone[2] = f.Add(Prayers, L.SpellZone);
        prayer.Sequence = 2;
        prayer.Position = (int)CardPosition.FaceDownDefence;
        var called = f.Bot.SpellZone[1] = f.Add(24224830, L.SpellZone);
        called.Sequence = 1;
        called.Position = (int)CardPosition.FaceDownDefence;
        if (branch == "spent") f.Move(called, L.Grave);
        if (branch == "another Called" || branch == "other set")
        {
            var other = f.Bot.SpellZone[0] = f.Add(branch == "other set" ? Lily : 24224830, L.SpellZone);
            other.Position = (int)CardPosition.FaceDownDefence;
        }
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = branch == "low LP" ? 800 : 7200;
        var enemy = f.duel.Fields[1];
        var duster = enemy.SpellZone[2] = Card(18144506, L.SpellZone, 1);
        duster.Sequence = 2;
        f.Chain(duster, description: 0);
        string label = ", " + branch + ", reversed " + reverse;
        var replies = reverse ? new[] { prayer, bao } : new[] { bao, prayer };
        int choice = f.ai.OnSelectChain(replies, replies.Select(c => c.Id * 16).ToArray(), new bool[2]);
        if (branch == "other set" || branch == "low LP")
        {
            Assert(choice == -1 && !f.ai.HaveSelectedCards(), "hold Prayers with another set or insufficient LP" + label);
            return;
        }
        Assert(choice == Array.IndexOf(replies, prayer) && !f.ai.HaveSelectedCards(),
            "chain Prayers to Duster with Called by the Grave set or spent" + label);
        prayer.Position = (int)CardPosition.FaceUpAttack;
        f.Chain(prayer);
        var costs = new[] { haba, nunu, nauya, aron };
        if (reverse) Array.Reverse(costs);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 1)
            && f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single() == haba,
            "pay only the spent reveal and keep Aron and both Remnants" + label);
        f.Move(haba, L.Grave);
        f.duel.SolvingChainIndex = 2;
        var search = new[] { Kusanagi, Aramasa, Futsu, Murakumo, Habakiri, Habakiri };
        if (reverse) Array.Reverse(search);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 2) && f.DeckPick(HintMsg.AddToHand, search) == Aramasa,
            "search the remaining Aramasa above Duster" + label);
        var added = f.Add(Aramasa, L.Hand);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 3), "take 800 while the Mikoto summon is live" + label);
        f.Bot.LifePoints -= 800;
        var targets = reverse ? new[] { saji, old, added } : new[] { added, old, saji };
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4), "accept a summon before losing Prayers" + label);
        var target = f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single();
        Assert((target == added || target == old) && f.ai.OnSelectPosition(target.Id,
            new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence }) == CardPosition.FaceUpDefence,
            "summon an offered Aramasa in defense" + label);
        target.Position = (int)CardPosition.FaceUpDefence;
        f.Move(target, L.MonsterZone, 3);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        foreach (var card in f.Bot.GetSpells().ToArray()) f.Move(card, L.Grave);
        f.Solve(1);
        Assert(!f.ai.HaveSelectedCards() && f.Bot.LifePoints == 6400 && f.Bot.Graveyard.Contains(haba)
            && f.Bot.Graveyard.Contains(called) && f.Bot.GetMonsters().Contains(target)
            && f.Accept(haba, 2), "retain Habakiri's tribute trigger after the back row clears" + label);
    }

    private static void BaoAgainstDuster(string branch, bool reverse, bool calledSet = false)
    {
        var f = new OgdoadicChecks();
        var reveal = f.Add(Habakiri, L.Hand);
        f.Chain(reveal);
        f.Solve(1);
        f.Add(Nunu, L.Hand);
        f.Add(Kusanagi, L.Grave);
        f.Add(Saji, L.Grave);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 5);
        var aron = f.Add(Aron, L.MonsterZone);
        var set = f.Bot.SpellZone[0] = f.Add(branch == "alone" ? Lily : Prayers, L.SpellZone);
        set.Position = (int)CardPosition.FaceDownDefence;
        if (calledSet)
        {
            var called = f.Bot.SpellZone[2] = f.Add(24224830, L.SpellZone);
            called.Sequence = 2;
            called.Position = (int)CardPosition.FaceDownDefence;
        }
        var replies = new List<ClientCard> { bao };
        if (set.IsCode(Prayers)) replies.Add(set);
        ClientCard preferred = null;
        if (branch == "monster")
        {
            f.Add(18294799, L.MonsterZone, 1);
            preferred = bao;
        }
        if (branch == "Murakumo" || branch == "Purification")
        {
            preferred = f.Add(Murakumo, L.MonsterZone);
            replies.Add(preferred);
            if (branch == "Purification")
            {
                preferred = f.Bot.SpellZone[1] = f.Add(Purification, L.SpellZone);
                preferred.Sequence = 1;
                preferred.Position = (int)CardPosition.FaceDownDefence;
                replies.Add(preferred);
            }
        }
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var enemy = f.duel.Fields[1];
        var duster = enemy.SpellZone[0] = Card(18144506, L.SpellZone, 1);
        f.Chain(duster, description: 0);
        if (reverse) replies.Reverse();
        string label = ", " + branch + ", reversed " + reverse;
        int choice = f.ai.OnSelectChain(replies, replies.Select(c => c.IsCode(Purification) ? 0
            : c.Id * 16 + (c.IsCode(Murakumo) ? 1 : 0)).ToArray(), new bool[replies.Count]);
        if (preferred != null)
        {
            Assert(choice == replies.IndexOf(preferred), "keep the useful response to Duster" + label);
            return;
        }
        if (set.IsCode(Prayers))
        {
            Assert(choice == replies.IndexOf(set), "hold Bao for the later threat and respond with Prayers" + label);
            return;
        }
        Assert(choice == -1 && !f.ai.HaveSelectedCards(), "hold Bao against Duster alone" + label);
        f.Solve(1);
        f.Move(set, L.Grave);
        f.duel.RemoveCard(L.SpellZone, duster, 1, 0);
        f.duel.AddCard(L.Grave, duster, 1, 0, duster.Position, duster.Id);
        var dragon = f.Add(44698398, L.MonsterZone, 1);
        dragon.RawOverlays.Add(18294799);
        dragon.RawOverlays.Add(88774734);
        f.duel.LastSummonedCards.Add(dragon);
        f.Chain(dragon);
        Assert(f.ai.OnSelectChain(new[] { bao }, new[] { Bao * 16 }, new[] { false }) == 0,
            "Bao responds to Dragluxion after Duster" + label);
        var costs = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(costs);
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single();
        Assert(costs.Contains(paid), "pay only an offered discard on the new chain" + label);
        f.Move(paid, L.Grave);
        Assert(f.ai.OnSelectOption(new[] { Bao * 16 + 3, Bao * 16 + 2 }) == 1,
            "choose destruction against Dragluxion" + label);
        f.Chain(bao);
        f.duel.SolvingChainIndex = 2;
        Assert(f.Pick(HintMsg.Destroy, aron, dragon, bao) == dragon.Id,
            "destroy the opposing Xyz monster on the new chain" + label);
    }

    // Duster has resolved. Destroying the lone Seventh Tachyon does
    // not stop its search. Keep Bao for the two Level 8 monsters.
    private static void BaoAgainstSeventh(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 6400;
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 1);
        var aron = f.Add(Aron, L.Grave);
        f.Move(aron, L.MonsterZone, 2);
        var aramasa = f.Add(Aramasa, L.Grave);
        f.Move(aramasa, L.MonsterZone, 3);
        aramasa.Position = (int)CardPosition.FaceUpDefence;
        var nunu = f.Add(Nunu, L.Hand);
        var boss = f.Add(Murakumo, branch == "Murakumo" ? L.MonsterZone : L.Hand);
        var nauya = f.Add(Nauya, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        var haba = f.Add(Habakiri, L.Grave);
        f.Add(Saji, L.Grave);
        f.Add(Prayers, L.Grave);
        f.Add(24224830, L.Grave);
        var enemy = f.duel.Fields[1];
        f.Add(18144506, L.Grave, 1);
        var seventh = enemy.SpellZone[2] = Card(7477101, L.SpellZone, 1);
        seventh.Sequence = 2;
        if (branch == "monster") f.Add(18294799, L.MonsterZone, 1);
        if (branch == "other set")
            enemy.SpellZone[0] = new ClientCard(0, L.SpellZone, 0, (int)CardPosition.FaceDownDefence) { Controller = 1 };
        f.Chain(seventh, description: 0);
        if (branch == "Crow")
        {
            f.Chain(Card(24508238, L.Hand, 1));
            f.duel.CurrentChainInfo.Last().Targets.Add(haba);
        }
        var replies = branch == "Murakumo" ? new[] { bao, boss } : new[] { bao };
        if (reverse) Array.Reverse(replies);
        string label = ", " + branch + ", reversed " + reverse;
        int choice = f.ai.OnSelectChain(replies, replies.Select(c => c.Id * 16 + (c == boss ? 1 : 0)).ToArray(),
            new bool[replies.Length]);
        if (branch == "monster" || branch == "other set" || branch == "Murakumo")
        {
            Assert(choice == Array.IndexOf(replies, branch == "Murakumo" ? boss : bao),
                "preserve a useful response when Seventh has company or a negate is offered" + label);
            return;
        }
        Assert(choice == -1 && !f.ai.HaveSelectedCards(), "hold Bao against the lone Seventh Tachyon" + label);
        if (branch == "Crow") return;
        f.Solve(1);
        f.duel.RemoveCard(L.SpellZone, seventh, 1, seventh.Sequence);
        f.duel.AddCard(L.Grave, seventh, 1, 0, seventh.Position, seventh.Id);
        var infinity = f.Add(18294799, L.Hand, 1);
        f.Chain(infinity, description: 0);
        Assert(f.ai.OnSelectChain(new[] { bao }, new[] { Bao * 16 }, new[] { false }) == -1
            && !f.ai.HaveSelectedCards(), "wait for the monsters to reach the field" + label);
        f.duel.SolvingChainIndex = 1;
        f.duel.RemoveCard(L.Hand, infinity, 1, infinity.Sequence);
        f.duel.AddCard(L.MonsterZone, infinity, 1, 2, infinity.Position, infinity.Id);
        var spiral = enemy.MonsterZone[1] = Card(88774734, L.MonsterZone, 1);
        spiral.Sequence = 1;
        spiral.Position = (int)CardPosition.FaceUpDefence;
        f.Solve(1);
        f.duel.LastSummonedCards.Add(infinity);
        f.duel.LastSummonedCards.Add(spiral);
        Assert(f.ai.OnSelectChain(new[] { bao }, new[] { Bao * 16 }, new[] { false }, 32896) == 0,
            "use Bao before the Rank 8 summon" + label);
        f.Chain(bao);
        var costs = new[] { nunu, boss, nauya, ritual };
        var options = new[] { Bao * 16 + 2, Bao * 16 + 3 };
        if (reverse)
        {
            Array.Reverse(costs);
            Array.Reverse(options);
        }
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single();
        Assert(paid == nunu || paid == nauya, "discard an offered Remnant and keep Murakumo and Ritual" + label);
        f.Move(paid, L.Grave);
        Assert(options[f.ai.OnSelectOption(options)] == Bao * 16 + 2, "choose destruction after the summons" + label);
        f.duel.SolvingChainIndex = 1;
        var targets = new[] { spiral, infinity, bao, aron, aramasa };
        if (reverse) Array.Reverse(targets);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.Destroy, false).Single() == spiral && !f.ai.HaveSelectedCards(),
            "remove the opposing Galactic Spiral Dragon" + label);
        f.Solve(1);
    }

    // Spiral's recovery only needs its target to remain in the Grave.
    private static void BaoAgainstSpiral(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        bool original = branch == "Nauya";
        f.Bot.LifePoints = original ? 6400 : 7200;
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 1);
        var aron = f.Add(Aron, L.Grave);
        f.Move(aron, L.MonsterZone, 2);
        var aramasa = f.Add(Aramasa, L.Grave);
        f.Move(aramasa, L.MonsterZone, 3);
        aramasa.Position = (int)CardPosition.FaceUpDefence;
        if (original) f.Add(Nauya, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        var boss = f.Add(Murakumo, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        f.Add(Saji, L.Grave);
        var haba = f.Add(Habakiri, L.Grave);
        if (original) f.Add(24224830, L.Grave);
        else
        {
            var maxx = f.Add(23434538, L.Hand);
            f.Chain(maxx, description: 0);
            f.Move(maxx, L.Grave);
            f.Solve(1);
        }
        f.Add(Prayers, L.Grave);
        var enemy = f.duel.Fields[1];
        if (original) f.Add(34090915, L.Grave, 1);
        f.Add(18144506, L.Grave, 1);
        f.Add(32731036, L.Grave, 1);
        int mode = branch == "destroy" ? 0 : branch == "revive" ? 2 : 1;
        var target = f.Add(mode == 2 ? 88177324 : branch == "Cloudragon" ? 72705654 : 8038143, L.Grave, 1);
        target.Sequence = enemy.Graveyard.IndexOf(target);
        if (mode == 2) typeof(ClientCard).GetProperty("ProcCompleted").SetValue(target, 1);
        if (mode == 0)
        {
            f.Add(88177324, L.MonsterZone, 1);
            typeof(ClientCard).GetProperty("Disabled").SetValue(aron, 1);
        }
        if (branch == "monster") f.Add(33854624, L.MonsterZone, 1);
        if (branch == "other set")
            enemy.SpellZone[0] = new ClientCard(0, L.SpellZone, 0, (int)CardPosition.FaceDownDefence) { Controller = 1 };
        var spiral = enemy.SpellZone[2] = Card(71083002, L.SpellZone, 1);
        spiral.Sequence = 2;
        f.Chain(spiral, mode);
        if (mode != 0 && branch != "missing target")
            f.duel.CurrentChainInfo.Last().Targets.Add(target);
        string label = ", " + branch + ", reversed " + reverse;
        int choice = f.ai.OnSelectChain(new[] { bao }, new[] { Bao * 16 }, new[] { false });
        if (!original && branch != "save" && branch != "Cloudragon")
        {
            Assert(choice == 0, "keep Bao available against another mode, threat or incomplete target data" + label);
            return;
        }
        Assert(choice == -1 && !f.ai.HaveSelectedCards() && f.Bot.Hand.Count == (original ? 4 : 3),
            "hold Bao against the lone Tachyon Spiral recovering a card" + label);
        if (original || branch == "Cloudragon") return;
        f.duel.SolvingChainIndex = 1;
        f.duel.RemoveCard(L.Grave, target, 1, target.Sequence);
        f.duel.AddCard(L.Hand, target, 1, 0, target.Position, target.Id);
        f.Solve(1);
        f.duel.RemoveCard(L.SpellZone, spiral, 1, spiral.Sequence);
        f.duel.AddCard(L.Grave, spiral, 1, 0, spiral.Position, spiral.Id);
        f.DragonLink(33854624, haba);
        Assert(f.ai.OnSelectChain(new[] { bao }, new[] { Bao * 16 }, new[] { false }) == -1
            && !f.ai.HaveSelectedCards(), "wait for Magnamhut to leave the hand" + label);
        f.duel.SolvingChainIndex = 1;
        f.Move(haba, L.Removed);
        var dragon = f.duel.CurrentChainInfo.Last().RelatedCard;
        f.duel.RemoveCard(L.Hand, dragon, 1, dragon.Sequence);
        f.duel.AddCard(L.MonsterZone, dragon, 1, 2, dragon.Position, dragon.Id);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        var draw = f.Add(Nunu, L.Hand);
        f.Chain(dragon, description: 0);
        Assert(f.ai.OnSelectChain(new[] { bao }, new[] { Bao * 16 }, new[] { false }) == 0,
            "use Bao on the field activation before Magnamhut can be tributed" + label);
        f.Chain(bao);
        var costs = new[] { ritual, boss, nunu, draw };
        var options = new[] { Bao * 16 + 2, Bao * 16 + 3 };
        if (reverse)
        {
            Array.Reverse(costs);
            Array.Reverse(options);
        }
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single();
        Assert(paid == nunu || paid == draw, "discard one offered Nunu and keep Ritual and Murakumo" + label);
        f.Move(paid, L.Grave);
        Assert(options[f.ai.OnSelectOption(options)] == Bao * 16 + 2, "choose destruction against Magnamhut" + label);
        f.duel.SolvingChainIndex = 2;
        var targets = new[] { dragon, bao, aron, aramasa };
        if (reverse) Array.Reverse(targets);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.Destroy, false).Single() == dragon
            && !f.ai.HaveSelectedCards(), "destroy Magnamhut and keep the three allied monsters" + label);
        f.duel.RemoveCard(L.MonsterZone, dragon, 1, 2);
        f.duel.AddCard(L.Grave, dragon, 1, 0, dragon.Position, dragon.Id);
        f.Solve(2);
        f.Solve(1);
    }

    private static void Responses()
    {
        var f = new OgdoadicChecks();
        var maxx = f.Add(23434538, L.Hand);
        Assert(!f.Accept(maxx), "reserve Maxx C");
        f.duel.Player = 1;
        Assert(f.Accept(maxx), "Maxx C on opponent turn");
        f.End();
        f.Chain(Card(Nauya, L.Hand, 1));
        Assert(f.Accept(f.Add(14558127, L.Hand)), "Ash opposing deck effect");
        f.End();
        var ash = f.Add(14558127, L.Grave, 1);
        f.Chain(ash);
        Assert(f.Accept(f.Add(24224830, L.Hand)), "Called by the Grave answers Ash");
        Assert(f.Pick(HintMsg.Remove, Card(94145021, L.Grave, 1), ash) == 14558127, "Called by targets correct opponent card");
        f.End();
        var opposing = f.Add(19899073, L.MonsterZone, 1);
        var own = f.Add(Murakumo, L.MonsterZone);
        var sp = f.Add(Knight, L.MonsterZone);
        f.duel.ChainTargets.Add(own);
        f.Chain(Card(10045474, L.SpellZone, 1));
        Assert(f.Accept(sp, 1), "S:P temporary response");
        Assert(f.Pick(HintMsg.Remove, sp, own) == Murakumo, "S:P saves targeted own ritual");
        Assert(f.ai.OnSelectCard(new[] { sp, opposing }, 1, 1, HintMsg.Remove, false).Single() == opposing,
            "S:P second target opposing face-up monster");
        f.End();
        var bao = f.Add(Bao, L.MonsterZone);
        Assert(f.Accept(bao), "Bao pop on opposing board");
        Assert(f.ai.OnSelectOption(new[] { Bao * 16 + 3, Bao * 16 + 2 }) == 1, "Bao chooses destruction index");
        f.Chain(bao);
        f.duel.SolvingChainIndex = 1;
        Assert(f.ai.OnSelectCard(new[] { own, opposing }, 1, 1, HintMsg.Destroy, false).Single() == opposing, "Bao destroys opponent only");
        f.End();
        f.duel.Player = 0;
        f.duel.Phase = DuelPhase.Standby;
        Assert(f.Accept(bao, 1), "Bao standby draw filter");
        f.Chain(bao, 1);
        f.duel.SolvingChainIndex = 1;
        var toDeck = f.ai.OnSelectCard(new[] { Card(Ritual, L.Hand), Card(NightSword, L.Hand), Card(Keurse, L.Hand) }, 2, 2, HintMsg.ToDeck, false);
        Assert(toDeck.Count == 2 && toDeck.All(c => !c.IsCode(Ritual)), "Bao returns exact count while preserving Ritual");
        f.End();
        f = new OgdoadicChecks();
        f.Add(Nunu, L.Grave);
        var liz = f.Add(Lizardose, L.MonsterZone);
        Assert(f.Accept(liz), "Lizardose draw is useful");
        Assert(f.Pick(HintMsg.Remove, Card(Nauya, L.MonsterZone), Card(Nunu, L.Grave)) == Nunu, "banish spent grave Reptile");
        Assert(f.Pick(HintMsg.Target, liz, Card(Nauya, L.MonsterZone, 1)) == Nauya, "Lizardose target stage");
        f.End();
        var unicorn = Card(Unicorn, L.MonsterZone);
        Assert(!f.Accept(unicorn), "no Unicorn self-removal");
        f.Add(14558127, L.Hand);
        opposing = f.Add(19899073, L.MonsterZone, 1);
        Assert(f.Accept(unicorn), "Unicorn removal available");
        Assert(f.Pick(HintMsg.ToDeck, liz, opposing) == Murakumo, "Unicorn targets opponent");
        f.End();
        f = new OgdoadicChecks();
        var king = f.Add(King, L.MonsterZone);
        var aron = f.Add(Aron, L.MonsterZone);
        var futsu = f.Add(Futsu, L.MonsterZone);
        Assert(f.Accept(aron, 1), "Aron reacts to opposing add");
        f.End();
        Assert(f.Accept(aron, 2), "Aron resource recovery");
        f.Chain(aron, 2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Habakiri) == Habakiri, "Aron searches unused starter");
        f.End();
        Assert(f.Summon(Masquerena) == A.SpSummon, "I:P assembled with partner left");
        var pair = f.ai.OnSelectCard(new[] { king, aron, futsu }, 2, 2, HintMsg.LinkMaterial, false);
        Assert(!pair.Contains(futsu), "I:P protects Futsu");
    }

    private static void Extensions()
    {
        var f = new OgdoadicChecks();
        f.Add(Nunu, L.Grave);
        f.Add(Nauya, L.Grave);
        f.Add(Keurse, L.Grave);
        f.Add(Zohah, L.Grave);
        var lily = f.Add(Lily, L.Hand);
        Assert(f.Accept(lily), "Water Lily four-name extension");
        f.Chain(lily);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Nauya, Aramasa) == Aramasa, "Water Lily chooses a fifth distinct name");
        Assert(f.ai.OnSelectYesNo(Lily * 16), "accept offered Water Lily revival");
        Assert(f.Pick(HintMsg.SpSummon, Card(Zohah, L.Grave), Card(Aramasa, L.Grave)) == Aramasa, "Water Lily bridges to Mitsurugi");

        f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.End();
        f.Add(Nauya, L.MonsterZone);
        var unicorn = f.Add(Unicorn, L.MonsterZone);
        var day = f.Add(Daybreak, L.Grave);
        Assert(f.Accept(day, 1), "three-token line extends with Daybreak");
        f.Chain(day, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Aron, NightSword, Nunu) == Nunu, "unused Nunu pairs with Nauya after third token");
        f.End();
        var king = f.Add(King, L.MonsterZone);
        Assert(f.Summon(Bao) == A.SpSummon, "Unicorn can use spent King with no fourth token");
        var materials = f.ai.OnSelectCard(new[] { f.Bot.MonsterZone[0], unicorn, king }, 2, 2, HintMsg.LinkMaterial, false);
        Assert(materials.Contains(king) && materials.Contains(unicorn), "three-token Bao materials");
        f.ai.CleanSelectMaterials();
        f = new OgdoadicChecks();
        var saji = f.Add(Saji, L.Hand);
        var haba = f.Add(Habakiri, L.Hand);
        var main = new MainPhase { CanEndPhase = true };
        main.SummonableCards.Add(saji);
        main.ActivableCards.Add(haba);
        main.ActivableIndexes.Add(0);
        main.ActivableDescs.Add(Habakiri * 16);
        f.duel.MainPhase = main;
        Assert(f.ai.OnSelectIdleCmd(main).Action == A.Summon, "drawn Saji is summoned instead of expecting a second copy");
        f = new OgdoadicChecks();
        f.Chain(Card(Ritual, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.Release, NightSword, Saji) == Saji, "unused Saji is tribute priority after Kusanagi");
        Assert(f.ai.OnSelectCard(new[] { Card(Saji, L.Deck) }, 0, 1, HintMsg.Release, true).Count == 0,
            "stop at a complete ritual selection");
        f.End();
        f = new OgdoadicChecks();
        var cost = f.Add(Zohah, L.Grave);
        f.Add(Nunu, L.Grave);
        f.Add(14558127, L.Hand);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        Assert(!f.Accept(cost, 1), "no Zohah cost after normal summon spent");
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        Assert(f.Accept(cost, 1), "normal summon restored next turn");
    }

    private MainPhase Menu()
    {
        return duel.MainPhase = new MainPhase { CanEndPhase = true };
    }

    private static void Offer(MainPhase menu, ClientCard card, int index, int desc = 0)
    {
        menu.ActivableCards.Add(card);
        menu.ActivableDescs.Add(desc);
        menu.ActivableIndexes.Add(index);
    }

    private void Move(ClientCard card, L destination, int zone = 0)
    {
        var source = card.Location;
        duel.RemoveCard(source, card, 0, card.Sequence);
        duel.AddCard(destination, card, 0, zone, card.Position, card.Id);
        ai.OnMove(card, 0, (int)source, 0, (int)destination);
    }

    private void Solve(int index, bool negated = false)
    {
        duel.SolvingChainIndex = index;
        if (negated)
            duel.NegatedChainIndexList.Add(index);
        ai.OnChainSolved(index);
        if (index == 1)
            End();
    }

    private bool CanProject(int id, L from, bool freesZone = false)
    {
        var capture = typeof(OgdoadicExecutor).GetMethod("Capture", Flags);
        var position = capture.Invoke(ai.Executor, new object[] { Menu() });
        return (bool)position.GetType().GetMethod("CanSpecial", Flags)
            .Invoke(position, new object[] { id, from, freesZone });
    }

    private static void RainAgainstAsh(bool drawTax)
    {
        var f = new OgdoadicChecks();
        f.Resolve(23434538, !drawTax);
        var rain = f.Add(SnakeRain, L.Hand);
        var habakiri = f.Add(Habakiri, L.Hand);
        f.Add(23434538, L.Hand);
        f.Add(23434538, L.Hand);
        f.Add(23434538, L.Hand);
        var menu = f.Menu();
        Offer(menu, habakiri, 7, Habakiri * 16);
        Offer(menu, rain, 2);
        var action = f.ai.OnSelectIdleCmd(menu);
        if (drawTax)
        {
            Assert(action.Action == A.Activate && action.Index == 7,
                "resolved Maxx C favors the shorter Habakiri line over Snake Rain");
            return;
        }
        Assert(action.Action == A.Activate && action.Index == 2,
            "with no draw pressure, use Snake Rain before spending Habakiri");
        f.Move(rain, L.SpellZone);
        var paid = f.ai.OnSelectCard(f.Bot.Hand, 1, 1, HintMsg.Discard, false).Single();
        Assert(paid.Id == 23434538 && f.Bot.Hand.Contains(paid),
            "Rain discards an offered duplicate, retaining the once-per-duel starter");
        f.Move(paid, L.Grave);
        f.Chain(rain);
        f.Chain(f.Add(14558127, L.Grave, 1));
        f.Solve(2);
        f.Solve(1, true);
        f.Move(rain, L.Grave);
        menu = f.Menu();
        Offer(menu, habakiri, 4, Habakiri * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 4 && !f.ai.HaveSelectedCards() &&
            f.Bot.Graveyard.SequenceEqual(new[] { paid, rain }) && f.Bot.Hand.Count == 3,
            "after Ash, keep the payment and replan to the actual Habakiri offer without four imagined mills");
        f.Chain(habakiri);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Aramasa, Kusanagi, Saji) == Saji,
            "the first new summon prompt belongs to Habakiri");
        var saji = f.Add(Saji, L.MonsterZone);
        Assert(f.Pick(HintMsg.Release, saji) == Saji, "the recruited Saji is available for tribute");
        f.Move(saji, L.Grave);
        f.Solve(1);
        f.Chain(saji);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers) == Prayers, "Saji bridges to Prayers after the interruption");
        f.Solve(1);
    }

    private static void RainBeforeSerpent(bool reverse)
    {
        var f = new OgdoadicChecks();
        var rain = f.Add(SnakeRain, L.Hand);
        var snake = f.Add(NightSword, L.Hand);
        var ash = f.Add(14558127, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        var called = f.Add(24224830, L.Hand);
        var menu = f.Menu();
        var normals = new[] { snake, ash, maxx };
        if (reverse) Array.Reverse(normals);
        for (int i = 0; i < normals.Length; ++i)
        {
            normals[i].ActionIndex[0] = i;
            menu.SummonableCards.Add(normals[i]);
        }
        Offer(menu, rain, 2);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2,
            "activate Snake Rain before normal Night Sword, reversed " + reverse);
        f.Move(rain, L.SpellZone);
        var costs = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(costs);
        Assert(f.ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single() == snake,
            "discard the drawn Night Sword and retain both hand traps, reversed " + reverse);
        f.Move(snake, L.Grave);
        f.Chain(rain);
        if (!reverse)
        {
            f.duel.SolvingChainIndex = 1;
            var offered = new[] { Aron, Zohah, Nunu, Keurse, Saji, Nauya }.Select(id => Card(id, L.Deck)).ToArray();
            var sent = f.ai.OnSelectCard(offered, 4, 4, HintMsg.ToGrave, false);
            Assert(sent.Count == 4 && sent.All(offered.Contains)
                && new HashSet<int>(sent.Select(c => c.Id)).SetEquals(new[] { Nunu, Nauya, Keurse, Zohah }),
                "resolved Rain loads the four Ogdoadics after Night Sword was paid as cost");
            return;
        }
        // If Ash resolves, the discard stays spent and the four sends never happened.
        f.Chain(f.Add(14558127, L.Grave, 1));
        f.Solve(2);
        f.Solve(1, true);
        f.Move(rain, L.Grave);
        menu = f.Menu();
        menu.SummonableCards.Add(ash);
        menu.SummonableCards.Add(maxx);
        menu.SpellSetableCards.Add(called);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.SetSpell && !f.ai.HaveSelectedCards()
            && f.Bot.Graveyard.SequenceEqual(new[] { snake, rain }) && f.Bot.Hand.SequenceEqual(new[] { ash, maxx, called }),
            "after negated Rain set Called by with no invented revival or stale send");
    }

    private static void KeepCalledBy()
    {
        var f = new OgdoadicChecks();
        var rain = f.Add(SnakeRain, L.Hand);
        var habakiri = f.Add(Habakiri, L.Hand);
        var called = f.Add(24224830, L.Hand);
        f.Add(23434538, L.Hand);
        f.Add(23434538, L.Hand);
        var menu = f.Menu();
        Offer(menu, rain, 2);
        Offer(menu, habakiri, 7, Habakiri * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "start with Snake Rain when holding protection");
        f.Move(rain, L.SpellZone);
        var paid = f.ai.OnSelectCard(f.Bot.Hand, 1, 1, HintMsg.Discard, false).Single();
        Assert(paid.Id == 23434538 && f.Bot.Hand.Contains(paid),
            "discard a duplicate Maxx C and preserve the only Called by the Grave for Ash");
        f.Move(paid, L.Grave);
        f.Chain(rain);
        var ash = f.Add(14558127, L.Grave, 1);
        f.Chain(ash);
        Assert(f.Accept(called), "protect Snake Rain after the opponent actually discards Ash");
        Assert(f.Pick(HintMsg.Remove, ash) == 14558127, "target the public Ash in the opposing graveyard");
    }

    // Exercise the legal Called response in isolation. If Ash is also offered
    // against Maxx C, the shared chain dispatcher can answer with Ash first.
    private void AnswerWithCalled(ClientCard called, int enemyId)
    {
        var enemy = Add(enemyId, L.Grave, 1);
        Chain(enemy);
        int interrupted = duel.CurrentChain.Count;
        Assert(ai.OnSelectChain(new[] { called }, new[] { 0 }, new[] { false }) == 0,
            "answer the public hand trap with Called " + enemyId);
        Move(called, L.SpellZone);
        Assert(ai.OnSelectCard(new[] { enemy }, 1, 1, HintMsg.Remove, false).Single() == enemy
            && !ai.HaveSelectedCards(), "consume the Called target exactly once " + enemyId);
        Chain(called);
        duel.CurrentChainInfo.Last().Targets.Add(enemy);
        duel.SolvingChainIndex = interrupted + 1;
        duel.RemoveCard(L.Grave, enemy, 1, enemy.Sequence);
        duel.AddCard(L.Removed, enemy, 1, 0, enemy.Position, enemy.Id);
        ai.OnMove(enemy, 1, (int)L.Grave, 1, (int)L.Removed);
        Solve(interrupted + 1);
        Solve(interrupted, true);
    }

    private static void RainAfterCalled(bool fallback, bool reverse, bool expired = false, bool cheaper = false)
    {
        var f = new OgdoadicChecks();
        f.duel.Phase = DuelPhase.Standby;
        f.ai.OnNewPhase();
        var rain = f.Add(SnakeRain, L.Hand);
        var partner = f.Add(cheaper ? NightSword : Habakiri, L.Hand);
        var ash = f.Add(14558127, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        var called = f.Add(24224830, L.Hand);
        f.AnswerWithCalled(called, maxx.Id);
        f.Move(called, L.Grave);
        if (expired)
        {
            f.duel.Turn++;
            f.duel.Player = 1;
            f.ai.OnNewTurn();
            f.duel.Turn++;
            f.duel.Player = 0;
            f.ai.OnNewTurn();
        }
        f.duel.Phase = DuelPhase.Main1;
        f.ai.OnNewPhase();
        string label = ", fallback " + fallback + ", reversed " + reverse;
        var menu = f.Menu();
        if (reverse) Offer(menu, rain, 2);
        if (cheaper) menu.SummonableCards.Add(partner);
        else Offer(menu, partner, 7, Habakiri * 16);
        if (!reverse) Offer(menu, rain, 2);
        if (fallback)
            Assert(InterruptTree(f, true) == null, "cancel Rain search before taking the tactical offer" + label);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "take Rain after Called stopped Maxx C" + label);
        f.Move(rain, L.SpellZone);
        var costs = f.Bot.Hand.ToArray();
        if (reverse)
        {
            Array.Reverse(costs);
            Assert(f.ai.Executor.OnSelectCard(costs, 1, 1, HintMsg.ToGrave, false) == null,
                "Rain ignores a hand send before chain notification" + label);
            f.Chain(rain);
            var early = new[] { Nunu, Nauya, Keurse, Zohah }.Select(id => Card(id, L.Deck)).ToArray();
            Assert(f.ai.Executor.OnSelectCard(early, 4, 4, HintMsg.ToGrave, false) == null,
                "Rain does not send from the Deck at activation" + label);
        }
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single();
        if (expired || cheaper)
        {
            Assert(paid == (cheaper ? partner : ash), cheaper
                ? "the cheaper Night Sword discard still wins over disabled Maxx C"
                : "expired Called no longer promotes Maxx C over the first tied cost");
            return;
        }
        Assert(paid == maxx && !f.ai.HaveSelectedCards(),
            "discard the Maxx C disabled through next turn and keep live Ash" + label);
        f.Move(paid, L.Grave);
        if (reverse)
        {
            f.duel.SolvingChainIndex = 1;
            Assert(f.ai.Executor.OnSelectCard(f.Bot.Hand, 1, 1, HintMsg.Discard, false) == null,
                "Rain does not own another discard at resolution" + label);
            var offered = new[] { NightSword, Aron, Keurse, Zohah, Nunu, Nauya, Nunu }.Select(id => Card(id, L.Deck)).ToArray();
            var sent = f.ai.OnSelectCard(offered, 4, 4, HintMsg.ToGrave, false);
            Assert(sent.Count == 4 && sent.All(offered.Contains)
                && new HashSet<int>(sent.Select(c => c.Id)).SetEquals(new[] { Nunu, Nauya, Keurse, Zohah }),
                "Rain sends the four offered Ogdoadics and saves Night Sword for Ritual" + label);
            return;
        }
        f.Chain(rain);
        f.Chain(f.Add(14558127, L.Grave, 1));
        f.Solve(2);
        f.Solve(1, true);
        f.Move(rain, L.Grave);
        menu = f.Menu();
        Offer(menu, partner, 4, Habakiri * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 4 && !f.ai.HaveSelectedCards()
            && f.Bot.Graveyard.SequenceEqual(new[] { called, maxx, rain }) && f.Bot.Hand.SequenceEqual(new[] { partner, ash }),
            "after opposing Ash keep the paid cost and recover with Habakiri without any Rain sends" + label);
        f.Chain(partner);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Kusanagi, Aramasa, Saji) == Saji,
            "the new recruit prompt belongs to Habakiri" + label);
    }

    private static void PayAfterNunu(int source, bool fallback, bool reverse = false)
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Hand);
        var partner = f.Add(source == SnakeRain ? SnakeRain : Habakiri, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        var ash = f.Add(14558127, L.Hand);
        var called = f.Add(24224830, L.Hand);
        Assert(f.Accept(nunu), "Nunu can open alongside " + partner.Name);
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        f.AnswerWithCalled(called, ash.Id);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Saji, Zohah) == Zohah, "Nunu resolves below Called and the stopped Ash");
        var zohah = f.Add(Zohah, L.Grave);
        f.Solve(1);
        f.Move(called, L.Grave);
        if (source == Zohah)
        {
            f.ZohahAfterPrayers(partner, zohah, maxx, ash, fallback, reverse);
            return;
        }
        var menu = f.Menu();
        Offer(menu, nunu, 3, Nunu * 16 + 1);
        Offer(menu, partner, 2);
        Offer(menu, zohah, 5, Zohah * 16 + 1);
        Assert(InterruptTree(f, true) == null, "cancel the new search after Nunu resolves");
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "fallback uses Rain after protecting Nunu with Called");
        f.Move(partner, L.SpellZone);
        f.Chain(partner);
        Assert(f.ai.OnSelectCard(new[] { maxx, ash }, 1, 1, HintMsg.Discard, false).Single() == ash
            && !f.ai.HaveSelectedCards(), "pay the disabled Ash and keep live Maxx C after Nunu");
    }

    private void ZohahAfterPrayers(ClientCard haba, ClientCard zohah, ClientCard maxx, ClientCard ash,
        bool fallback, bool reverse)
    {
        // Recreate the observed searches and summons up to the competing Ritual and Zohah offers.
        Chain(haba);
        duel.SolvingChainIndex = 1;
        var saji = Add(Saji, L.MonsterZone);
        Move(saji, L.Grave);
        Solve(1);
        Chain(saji);
        var prayers = Add(Prayers, L.Hand);
        Solve(1);
        Move(prayers, L.SpellZone);
        Chain(prayers);
        Move(haba, L.Grave);
        duel.SolvingChainIndex = 1;
        var aramasa = Add(Aramasa, L.Hand);
        Bot.LifePoints -= 800;
        Move(aramasa, L.MonsterZone);
        Solve(1);
        Move(prayers, L.Grave);
        Chain(haba, 2);
        Chain(aramasa);
        var boss = Add(Murakumo, L.Hand);
        Solve(2);
        var ritual = Add(Ritual, L.Hand);
        Solve(1);

        string label = ", fallback " + fallback + ", reversed " + reverse;
        var menu = Menu();
        menu.SummonableCards.Add(maxx);
        menu.SummonableCards.Add(ash);
        menu.SpellSetableCards.Add(ritual);
        Offer(menu, maxx, 0, maxx.Id * 16);
        if (reverse) Offer(menu, ritual, 2, Ritual * 16);
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        if (!reverse) Offer(menu, ritual, 2, Ritual * 16);
        if (fallback)
            Assert(InterruptTree(this, true) == null, "cancel the search with Ritual and Zohah offered" + label);
        var action = ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 1, "recover Zohah before Ritual" + label);
        var hand = new[] { maxx, boss, ritual, ash };
        if (reverse)
        {
            Array.Reverse(hand);
            Assert(ai.Executor.OnSelectCard(hand, 1, 1, HintMsg.Discard, false) == null,
                "Zohah sends by cost instead of discarding" + label);
        }
        else Chain(zohah, 1);
        var paid = ai.OnSelectCard(hand, 1, 1, HintMsg.ToGrave, false).Single();
        Assert(paid == ash && !ai.HaveSelectedCards(), "Zohah sends disabled Ash and preserves live Maxx C" + label);
        Move(paid, L.Grave);
        if (reverse) Chain(zohah, 1);
        duel.SolvingChainIndex = 1;
        Assert(ai.Executor.OnSelectCard(Bot.Hand, 1, 1, HintMsg.ToGrave, false) == null,
            "Zohah recovery never pays a second time at resolution" + label);
        Move(zohah, L.Hand);
        Solve(1);
        Assert(Bot.Hand.Contains(maxx) && Bot.Hand.Contains(zohah) && Bot.Graveyard.Contains(ash)
            && ai.Executor.OnSelectCard(Bot.Hand, 1, 1, HintMsg.ToGrave, false) == null,
            "Zohah returns and retires its payment prompt" + label);
    }

    private static void TwoRemnants()
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Hand);
        var nauya = f.Add(Nauya, L.Hand);
        f.Add(14558127, L.Hand);
        f.Add(23434538, L.Hand);
        f.Add(24224830, L.Hand);
        var menu = f.Menu();
        nunu.ActionIndex[0] = 4;
        nauya.ActionIndex[0] = 5;
        menu.SummonableCards.Add(nauya);
        menu.SummonableCards.Add(nunu);
        Offer(menu, nauya, 3, Nauya * 16);
        Offer(menu, nunu, 6, Nunu * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 6, "with both Remnants, use Nunu before the Normal Summon");
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Zohah, Saji) == Zohah, "Nunu loads Zohah while Nauya is held");
        var zohah = f.Add(Zohah, L.Grave);
        f.Solve(1);
        menu = f.Menu();
        menu.SummonableCards.Add(nauya);
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        Offer(menu, nunu, 7, Nunu * 16 + 1);
        Offer(menu, nauya, 3, Nauya * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 3, "Nauya puts Keurse in the graveyard before spending a discard");
        f.Chain(nauya);
        f.Move(nauya, L.Grave);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Keurse, Aron) == Keurse, "Nauya sends Keurse");
        var keurse = f.Add(Keurse, L.Grave);
        f.Solve(1);
        menu = f.Menu();
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        Offer(menu, nunu, 7, Nunu * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 7, "bring back Nunu without an early Zohah hand cost");
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nunu, L.MonsterZone);
        f.Solve(1);
        menu = f.Menu();
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        Offer(menu, keurse, 8, Keurse * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 8 && f.Pick(HintMsg.Release, nunu) == Nunu,
            "Keurse releases the self-revived Nunu");
        f.Move(nunu, L.Removed);
        f.Chain(keurse);
        f.duel.SolvingChainIndex = 1;
        f.Move(keurse, L.MonsterZone);
        f.Solve(1);
        Assert(f.Accept(keurse, 1), "Keurse accepts its revival trigger");
        f.Chain(keurse, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.Pick(HintMsg.SpSummon, zohah, nauya) == Nauya, "Keurse chooses Nauya over Zohah");
        f.Move(nauya, L.MonsterZone, 1);
        f.Solve(1);
        Assert(f.Accept(nauya, 1), "the revived Nauya can search");
        f.Chain(nauya, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Daybreak, Lily) == Lily, "use Water Lily for the Night Sword pair");
        var lily = f.Add(Lily, L.Hand);
        f.Solve(1);
        menu = f.Menu();
        Offer(menu, lily, 3);
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 3, "use Lily before Zohah");
        f.Move(lily, L.SpellZone);
        f.Chain(lily);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Aramasa, NightSword) == NightSword,
            "send Night Sword by effect with fewer than five graveyard names");
        var serpent = f.Add(NightSword, L.Grave);
        f.Solve(1);
        f.Move(lily, L.Grave);
        Assert(f.Accept(serpent), "revive Night Sword after Lily sends it by effect");
        f.Chain(serpent);
        f.duel.SolvingChainIndex = 1;
        f.Move(serpent, L.MonsterZone, 2);
        f.Solve(1);
        menu = f.Menu();
        var link = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        var xyz = f.Bot.ExtraDeck.First(c => c.Id == King);
        link.ActionIndex[1] = 2;
        xyz.ActionIndex[1] = 4;
        menu.SpecialSummonableCards.Add(link);
        menu.SpecialSummonableCards.Add(xyz);
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.SpSummon && action.Index == 4,
            "overlay the two level fours for King before committing either to I:P");
        var pair = f.ai.OnSelectCard(new[] { serpent, nauya }, 2, 2, HintMsg.XyzMaterial, false);
        Assert(pair.Count == 2 && pair.Contains(serpent) && pair.Contains(nauya),
            "keep Keurse and overlay Nauya with Night Sword");
    }

    // ivanryan1, Nunu + Discard, drawn Night Sword Serpent variation.
    private static void DrawnSerpent(bool ash, bool reverse)
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Hand);
        var snake = f.Add(NightSword, L.Hand);
        f.Add(14558127, L.Hand);
        f.Add(23434538, L.Hand);
        f.Add(ash ? 23434538 : 24224830, L.Hand);
        string label = ", Ash " + ash + ", reversed " + reverse;
        var menu = f.Menu();
        nunu.ActionIndex[0] = 2;
        snake.ActionIndex[0] = 5;
        menu.SummonableCards.Add(reverse ? nunu : snake);
        menu.SummonableCards.Add(reverse ? snake : nunu);
        Offer(menu, nunu, 3, Nunu * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 3, "use Nunu before normal Night Sword" + label);
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        ClientCard zohah = null;
        if (ash)
        {
            f.Chain(Card(14558127, L.Grave, 1));
            f.Solve(2);
            f.Solve(1, true);
            Assert(f.Bot.Graveyard.Contains(nunu) && f.Bot.HasInDeck(Zohah),
                "Ash stops the send but Nunu remains paid");
        }
        else
        {
            f.duel.SolvingChainIndex = 1;
            Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Zohah, Saji) == Zohah,
                "load Zohah as backup with Night Sword in hand" + label);
            zohah = f.Add(Zohah, L.Grave);
            f.Solve(1);
        }
        menu = f.Menu();
        menu.SummonableCards.Add(snake);
        if (!reverse && zohah != null) Offer(menu, zohah, 1, Zohah * 16 + 1);
        Offer(menu, nunu, 7, Nunu * 16 + 1);
        if (reverse && zohah != null) Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 7 && !f.ai.HaveSelectedCards(),
            "revive Nunu on an empty field without paying Zohah" + label);
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nunu, L.MonsterZone);
        f.Solve(1);
        menu = f.Menu();
        menu.SummonableCards.Add(snake);
        if (zohah != null) Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Summon && action.Index == 5, "normal the drawn Night Sword" + label);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(snake, L.MonsterZone, 1);
        menu = f.Menu();
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        king.ActionIndex[1] = 4;
        menu.SpecialSummonableCards.Add(king);
        if (zohah != null) Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.SpSummon && action.Index == 4, "overlay for King with three cards retained" + label);
        var pair = f.ai.OnSelectCard(new[] { snake, nunu }, 2, 2, HintMsg.XyzMaterial, false);
        Assert(pair.Count == 2 && pair.Contains(nunu) && pair.Contains(snake) && f.Bot.Hand.Count == 3,
            "King uses Nunu and Night Sword" + label);
        f.ai.CleanSelectMaterials();
        foreach (var material in pair)
        {
            f.Move(material, L.Overlay);
            king.RawOverlays.Add(material.RawId);
        }
        f.Move(king, L.MonsterZone);
        f.duel.SummoningCards.Add(king);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        menu = f.Menu();
        Offer(menu, king, 2);
        if (zohah != null) Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "use the first King before a discard" + label);
        Assert(f.Pick(HintMsg.RemoveXyz, snake, nunu) == Nunu, "detach spent Nunu" + label);
        king.RawOverlays.Remove(nunu.RawId);
        f.Move(nunu, L.Grave);
        f.Chain(king);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Habakiri, Aron, Nauya) == Nauya, "King finds Nauya for Keurse" + label);
        var nauya = f.Add(Nauya, L.Hand);
        f.Solve(1);
        menu = f.Menu();
        Offer(menu, nauya, 6, Nauya * 16);
        if (zohah != null) Offer(menu, zohah, 1, Zohah * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 6, "activate the searched Nauya" + label);
        f.Chain(nauya);
        f.Move(nauya, L.Grave);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Aron, Keurse) == Keurse, "Nauya loads Keurse" + label);
        var keurse = f.Add(Keurse, L.Grave);
        f.Solve(1);
        Assert(f.Accept(keurse) && f.Pick(HintMsg.Release, king) == King,
            "Keurse can release the searched-out King" + label);
    }

    private static OgdoadicChecks OpenKeurseKing(bool reverse)
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Hand);
        var keurse = f.Add(Keurse, L.Hand);
        f.Add(14558127, L.Hand);
        f.Add(14558127, L.Hand);
        f.Add(23434538, L.Hand);
        var menu = f.Menu();
        menu.SummonableCards.Add(nunu);
        Offer(menu, nunu, 5, Nunu * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 5, "open Nunu with Keurse and three hand traps");
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Zohah) == Zohah, "send Zohah to load the drawn Keurse");
        var zohah = f.Add(Zohah, L.Grave);
        f.Solve(1);
        menu = f.Menu();
        if (reverse) Offer(menu, nunu, 2, Nunu * 16 + 1);
        Offer(menu, zohah, 1, Zohah * 16 + 1);
        if (!reverse) Offer(menu, nunu, 2, Nunu * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        var costs = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(costs);
        Assert(action.Action == A.Activate && action.Index == 1 && f.Pick(HintMsg.ToGrave, costs) == Keurse,
            "recover Zohah by sending Keurse");
        f.Move(keurse, L.Grave);
        f.Chain(zohah, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(zohah, L.Hand);
        f.Solve(1);
        menu = f.Menu();
        zohah.ActionIndex[0] = 4;
        menu.SummonableCards.Add(zohah);
        Offer(menu, nunu, 2, Nunu * 16 + 1);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "revive Nunu while the field is empty");
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nunu, L.MonsterZone, 1);
        f.Solve(1);
        menu = f.Menu();
        menu.SummonableCards.Add(zohah);
        Offer(menu, keurse, 7, Keurse * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Summon && action.Index == 4, "normal Zohah before paying Keurse");
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(zohah, L.MonsterZone);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        menu = f.Menu();
        Offer(menu, keurse, 7, Keurse * 16);
        king.ActionIndex[1] = 6;
        menu.SpecialSummonableCards.Add(king);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.SpSummon && action.Index == 6, "make King before reviving Keurse");
        var pair = reverse ? new[] { nunu, zohah } : new[] { zohah, nunu };
        var materials = f.ai.OnSelectCard(pair, 2, 2, HintMsg.XyzMaterial, false);
        f.ai.CleanSelectMaterials();
        foreach (var material in materials)
        {
            f.Move(material, L.Overlay);
            king.RawOverlays.Add(material.RawId);
        }
        f.Move(king, L.MonsterZone);
        f.duel.SummoningCards.Add(king);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        menu = f.Menu();
        if (!reverse) Offer(menu, keurse, 7, Keurse * 16);
        Offer(menu, king, 3, King * 16);
        if (reverse) Offer(menu, keurse, 7, Keurse * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 3 && f.Pick(HintMsg.RemoveXyz, pair) == Nunu,
            "take King's search first and detach Nunu");
        king.RawOverlays.Remove(nunu.RawId);
        f.Move(nunu, L.Grave);
        f.Chain(king);
        return f;
    }

    private enum KingBranch { Search, Ash, Direct, Belle, Crow, Veiler }
    private enum AshRevival { Declined, Accepted, Droll, StopSearch }

    private static void KeurseAfterKing(KingBranch branch, bool reverse, AshRevival revival = AshRevival.Declined)
    {
        var f = OpenKeurseKing(reverse);
        var king = f.Bot.MonsterZone.First(c => c != null && c.Id == King);
        var keurse = f.Bot.Graveyard.First(c => c.Id == Keurse);
        var nunu = f.Bot.Graveyard.First(c => c.Id == Nunu);
        string label = ", " + branch + ", reversed " + reverse + ", Ash revival " + revival;
        if (branch == KingBranch.Search)
        {
            f.duel.SolvingChainIndex = 1;
            Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Aron, Habakiri) == Habakiri,
                "uninterrupted King keeps the Mitsurugi line" + label);
            return;
        }
        var ash = f.Add(14558127, L.Grave, 1);
        f.Chain(ash);
        f.Solve(2);
        f.Solve(1, true);
        Assert(king.RawOverlays.SequenceEqual(new[] { Zohah }) && f.Bot.Hand.Count == 3 && !king.IsDisabled(),
            "Ash negates the search after detaching Nunu without disabling King" + label);
        if (branch == KingBranch.Direct)
            Assert(f.Accept(keurse), "accept Keurse with Zohah still under the spent King" + label);
        else
        {
            var menu = f.Menu();
            Offer(menu, keurse, 7, Keurse * 16);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 7, "recover through Keurse after Ash on King" + label);
        }
        Assert(f.Pick(HintMsg.Release, king) == King, "release the spent King for Keurse" + label);
        var zohah = Card(king.RawOverlays.Single(), L.Overlay);
        king.RawOverlays.Clear();
        f.Move(king, L.Grave);
        f.Move(zohah, L.Grave);
        f.Chain(keurse);
        if (branch == KingBranch.Belle)
        {
            f.Chain(f.Add(73642296, L.Grave, 1));
            f.Solve(2);
            f.Solve(1, true);
            Assert(f.ai.OnSelectIdleCmd(f.Menu()).Action == A.ToEndPhase && !f.ai.HaveSelectedCards()
                && f.Bot.GetMonsterCount() == 0 && f.Bot.Graveyard.Contains(zohah),
                "Belle stops Keurse without refunding King or inventing a revival" + label);
            return;
        }
        if (branch == KingBranch.Crow)
        {
            f.Chain(f.Add(24508238, L.Grave, 1));
            f.duel.SolvingChainIndex = 2;
            f.Move(zohah, L.Removed);
            f.Solve(2);
        }
        f.duel.SolvingChainIndex = 1;
        f.Move(keurse, L.MonsterZone);
        if (revival != AshRevival.Declined)
        {
            f.duel.RemoveCard(L.Grave, ash, 1, ash.Sequence);
            f.duel.AddCard(L.MonsterZone, ash, 1, 0, (int)CardPosition.FaceUpDefence, ash.Id);
            f.ai.OnMove(ash, 1, (int)L.Grave, 1, (int)L.MonsterZone);
            typeof(ClientCard).GetProperty("Disabled").SetValue(ash, 1);
        }
        f.Solve(1);
        Assert(f.Accept(keurse, 1), "Keurse can target after King and its material leave" + label);
        if (branch == KingBranch.Crow)
        {
            Assert(f.Pick(HintMsg.SpSummon, nunu) == Nunu, "Crow leaves only Nunu as a legal target" + label);
            return;
        }
        Assert(f.Pick(HintMsg.SpSummon, reverse ? new[] { zohah, nunu } : new[] { nunu, zohah }) == Zohah,
            "revive the detached Zohah over the spent Nunu" + label);
        f.Chain(keurse, 1);
        f.duel.SolvingChainIndex = 1;
        zohah.LastLocation = L.Grave;
        f.Move(zohah, L.MonsterZone, 1);
        f.Solve(1);
        Assert(f.Accept(zohah), "use Zohah's separate on-revival effect" + label);
        f.Chain(zohah);
        Assert(f.ai.Executor.OnSelectCard(f.Bot.Hand, 1, 1, HintMsg.ToGrave, false) == null,
            "the on-revival effect has no activation payment" + label);
        if (branch == KingBranch.Veiler)
        {
            f.Chain(f.Add(97268402, L.Grave, 1));
            f.Solve(2);
            typeof(ClientCard).GetProperty("Disabled").SetValue(zohah, 1);
            f.Solve(1, true);
            Assert(!f.ai.HaveSelectedCards() && f.Bot.Hand.Count == 3 && f.Bot.HasInDeck(Aron),
                "stopped Zohah has no send or Aron payment" + label);
            KeurseLink(f, keurse, zohah, null, reverse, false, revival, label);
            return;
        }
        f.duel.SolvingChainIndex = 1;
        f.Add(0, L.Hand, 1);
        Assert(f.DeckPick(HintMsg.AddToHand, reverse ? new[] { Aron, Nunu, Nauya } : new[] { Nauya, Nunu, Aron }) == Aron,
            "find Aron when the normal summon and both Nunu effects are spent" + label);
        var aron = f.Add(Aron, L.Hand);
        var hand = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(hand);
        Assert(f.Pick(HintMsg.ToGrave, hand) == Aron, "send the searched Aron by effect instead of a hand trap" + label);
        f.Move(aron, L.Grave);
        f.Solve(1);
        if (revival == AshRevival.Droll)
            f.Resolve(94145021);
        if (branch == KingBranch.Direct && revival == AshRevival.Declined)
            Assert(f.Accept(aron), "take the actual Aron offer after Zohah resolves" + label);
        else if (KeurseLink(f, keurse, zohah, aron, reverse, branch == KingBranch.Direct, revival, label))
            return;
        var pair = reverse ? new[] { zohah, keurse } : new[] { keurse, zohah };
        var tribute = f.ai.OnSelectCard(pair, 2, 2, HintMsg.Release, false);
        Assert(tribute.Contains(keurse) && tribute.Contains(zohah) && f.Bot.Hand.Count == 3,
            "pay both spent monsters while keeping the hand traps" + label);
        f.Move(keurse, L.Grave);
        f.Move(zohah, L.Removed);
        f.Chain(aron);
        f.duel.SolvingChainIndex = 1;
        f.Move(aron, L.MonsterZone);
        f.Solve(1);
    }

    private static bool KeurseLink(OgdoadicChecks f, ClientCard keurse, ClientCard zohah, ClientCard aron,
        bool reverse, bool direct, AshRevival revival, string label)
    {
        const int Echidna = 8602351;
        var menu = f.Menu();
        if (direct) f.duel.MainPhase = null;
        if (aron != null) Offer(menu, aron, 9, Aron * 16);
        var links = new[] { Masquerena, Knight, Echidna };
        if (reverse) Array.Reverse(links);
        foreach (int id in links)
        {
            var link = f.Bot.ExtraDeck.First(c => c.Id == id);
            link.ActionIndex[1] = id == Echidna ? 7 : id == Knight ? 5 : 3;
            menu.SpecialSummonableCards.Add(link);
        }
        var action = f.ai.OnSelectIdleCmd(menu);
        if (revival == AshRevival.Declined || revival == AshRevival.Droll)
        {
            if (aron == null)
                Assert(action.Action == A.ToEndPhase && !f.ai.HaveSelectedCards(), "no opposing body for Echidna" + label);
            else
                Assert(action.Action == A.Activate && action.Index == 9, "keep Aron when Echidna cannot search" + label);
            return false;
        }
        Assert(action.Action == A.SpSummon && action.Index == 7, "use the revived zero ATK Ash for Echidna" + label);
        var pair = reverse ? new[] { zohah, keurse } : new[] { keurse, zohah };
        var materials = f.ai.OnSelectCard(pair, 2, 2, HintMsg.LinkMaterial, false);
        Assert(materials.Contains(keurse) && materials.Contains(zohah), "use Keurse and revived Zohah as materials" + label);
        f.ai.CleanSelectMaterials();
        f.Move(keurse, L.Grave);
        f.Move(zohah, L.Removed);
        var echidna = f.Bot.ExtraDeck.First(c => c.Id == Echidna);
        f.Move(echidna, L.MonsterZone, 5);
        f.duel.SummoningCards.Add(echidna);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        // Ash already has 0 ATK, so there is no on-summon attack change.
        Assert(f.Accept(echidna, 1), "search directly with Echidna" + label);
        f.Chain(echidna, 1);
        if (revival == AshRevival.StopSearch)
        {
            f.Chain(f.Add(97268402, L.Grave, 1));
            f.Solve(2);
            typeof(ClientCard).GetProperty("Disabled").SetValue(echidna, 1);
            f.Solve(1, true);
            Assert(f.CanProject(Masquerena, L.Extra) && !f.ai.HaveSelectedCards() && !f.Bot.Hand.Any(c => c.Id == Habakiri),
                "Veiler prevents both the search and the Reptile restriction" + label);
            return true;
        }
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Saji, Habakiri) == Habakiri,
            "Echidna finds Habakiri over another Remnant" + label);
        var haba = f.Add(Habakiri, L.Hand);
        f.Solve(1);
        Assert(!f.CanProject(Masquerena, L.Extra) && f.CanProject(King, L.Extra) && f.Accept(haba),
            "continue into Mitsurugi under the Reptile restriction" + label);
        return true;
    }

    private static void DrawnKeurse()
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Hand);
        var snake = f.Add(NightSword, L.Hand);
        var keurse = f.Add(Keurse, L.Hand);
        var ash = f.Add(14558127, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        Assert(f.Accept(nunu), "Nunu opens with Night Sword and Keurse in hand");
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Zohah) == Zohah, "Zohah can load the drawn Keurse");
        var zohah = f.Add(Zohah, L.Grave);
        f.Solve(1);
        Assert(f.Accept(zohah, 1) && f.Pick(HintMsg.ToGrave, snake, ash, maxx, keurse) == Keurse,
            "a live Keurse payment still justifies Zohah with Night Sword drawn");
        f.Move(keurse, L.Grave);
        f.Chain(zohah, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(zohah, L.Hand);
        f.Solve(1);
        Assert(f.Bot.Graveyard.Contains(keurse) && f.Bot.Hand.Contains(snake) && !f.ai.HaveSelectedCards(),
            "Zohah keeps the drawn Night Sword and clears its cost selection");
    }

    // Keurse revived a zero ATK monster for the opponent. Lizardose
    // can still draw without removing that potential Echidna search.
    private static void LizardoseAfterKing(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = 8000;
        f.Add(Aron, L.Hand);
        f.Add(24224830, L.Grave);
        f.Add(Ritual, L.Grave);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == King), L.Grave);
        var zohah = f.Add(Zohah, L.Grave);
        var sword = f.Add(NightSword, L.Grave);
        var keurse = f.Add(Keurse, L.Grave);
        f.Add(Daybreak, L.Grave);
        var spider = f.Bot.ExtraDeck.First(c => c.Id == Spider);
        f.Move(spider, L.Grave);
        f.Move(f.Add(Purification, L.Hand), L.Removed);
        var nauya = f.Add(Nauya, L.Grave);
        f.Move(nauya, L.MonsterZone, 1);
        nauya.Position = (int)CardPosition.FaceUpDefence;
        foreach (int i in new[] { 3, 4 })
            f.duel.AddCard(L.MonsterZone, Card(Token, L.MonsterZone), 0, i, (int)CardPosition.FaceUpDefence, Token);
        var liz = f.Bot.ExtraDeck.First(c => c.Id == Lizardose);
        f.Move(liz, L.MonsterZone, 5);
        var zero = f.Add(branch == "Veiler" ? 97268402 : 14558127, L.MonsterZone, 1);
        zero.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Disabled").SetValue(zero, 1);
        var dragon = branch == "Baldrake" ? f.Add(72656408, L.MonsterZone, 1) : null;
        string label = ", " + branch + ", reversed " + reverse;
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, liz, 0);
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate, "activate Lizardose with a revived defender" + label);
        f.Chain(liz, description: 0);
        var costs = new List<ClientCard> { nauya, f.Bot.MonsterZone[3], f.Bot.MonsterZone[4], liz, spider, keurse, sword, zohah };
        if (reverse) costs.Reverse();
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single();
        Assert(paid == sword, "banish Night Sword from the offered grave cards" + label);
        if (branch != "unobserved") f.Move(paid, L.Removed);
        var targets = new List<ClientCard> { nauya, f.Bot.MonsterZone[3], f.Bot.MonsterZone[4], liz, zero };
        if (branch == "missing") targets.Remove(nauya);
        if (dragon != null) targets.Add(dragon);
        if (reverse) targets.Reverse();
        var target = f.ai.OnSelectCard(targets, 1, 1, HintMsg.Target, false).Single();
        var expected = dragon ?? (branch == "unobserved" || branch == "missing" ? zero : nauya);
        Assert(target == expected && !f.ai.HaveSelectedCards(),
            "keep the opposing zero ATK by targeting the planned Nauya when still offered" + label);
        f.duel.CurrentChainInfo[0].Targets.Add(target);
        if (branch == "Book")
        {
            f.Chain(Card(14087893, L.SpellZone, 1), description: 0);
            f.duel.CurrentChainInfo[1].Targets.Add(nauya);
            int before = nauya.Position;
            nauya.Position = (int)CardPosition.FaceDownDefence;
            f.ai.OnPosChange(nauya, before, nauya.Position);
            f.Solve(2);
            f.Solve(1);
            Assert(f.Bot.Banished.Contains(sword) && f.Bot.Hand.Single().Id == Aron
                && f.ai.Executor.OnSelectCard(targets, 1, 1, HintMsg.Target, false) == null
                && !f.ai.HaveSelectedCards(), "retire the interrupted draw without refunding Night Sword");
        }
    }

    private static void SerpentPayment(bool offered, bool reverse, bool direct)
    {
        var f = new OgdoadicChecks();
        // After the first King was tributed both materials reached the grave.
        // Only Nunu has used its own revival.
        var nunu = f.Add(Nunu, L.Grave);
        f.Chain(nunu, 1);
        f.Solve(1);
        var snake = f.Add(NightSword, L.Grave);
        var day = f.Add(Daybreak, L.Grave);
        var nauya = f.Add(Nauya, L.MonsterZone);
        var tokens = new[] { f.Add(Token, L.MonsterZone), f.Add(Token, L.MonsterZone) };
        var liz = f.Bot.ExtraDeck.First(c => c.Id == Lizardose);
        f.Move(liz, L.MonsterZone, 5);
        string label = ", Night Sword offered " + offered + ", reversed " + reverse + ", direct " + direct;
        if (direct)
            Assert(f.Accept(liz), "accept Lizardose before the cost prompt" + label);
        else
        {
            var menu = f.Menu();
            Offer(menu, liz, 6);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 6, "activate Lizardose on the token climb" + label);
        }
        var costs = new List<ClientCard> { nauya, nunu };
        if (offered) costs.Add(snake);
        if (reverse) costs.Reverse();
        var payment = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single();
        Assert(payment == (offered ? snake : nunu), "banish Night Sword for Daybreak when offered" + label);
        f.Move(payment, L.Removed);
        var targets = new[] { liz, nauya, tokens[0], tokens[1] }.Where(c => c.Attack != payment.Attack).ToArray();
        var target = f.ai.OnSelectCard(targets, 1, 1, HintMsg.Target, false).Single();
        Assert(targets.Contains(target) && !f.ai.HaveSelectedCards(), "target a different ATK after payment" + label);
        f.Chain(liz);
        if (!offered || reverse || direct) return;

        // Nibiru removes the target before the draw. Daybreak still has the
        // banished cost, as well as Nauya which was revived by Keurse.
        f.Chain(Card(27204311, L.Hand, 1));
        f.duel.SolvingChainIndex = 2;
        f.Move(liz, L.Grave);
        f.Move(nauya, L.Removed);
        foreach (var token in tokens) f.duel.RemoveCard(L.MonsterZone, token, 0, token.Sequence);
        f.Add(27204312, L.MonsterZone);
        f.Add(27204311, L.MonsterZone, 1);
        f.Solve(2);
        f.Solve(1);
        Assert(f.Bot.Banished.Contains(snake) && !f.ai.HaveSelectedCards(),
            "interrupted Lizardose keeps the cost spent and clears target state");
        var recovery = f.Menu();
        Offer(recovery, day, 3, Daybreak * 16 + 1);
        var next = f.ai.OnSelectIdleCmd(recovery);
        Assert(next.Action == A.Activate && next.Index == 3, "start Daybreak recovery after Nibiru");
        f.Move(day, L.Removed);
        Assert(f.Pick(HintMsg.ToDeck, nauya, snake) == NightSword, "return Night Sword over the banished Nauya");
        f.Chain(day, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(snake, L.Deck);
        typeof(ClientField).GetMethod("TrackAddToDeck", Flags).Invoke(f.Bot, new object[] { NightSword });
        Assert(f.ai.OnSelectYesNo(Daybreak * 16 + 2)
            && f.DeckPick(HintMsg.ToGrave, Aron, Saji, NightSword) == NightSword,
            "send the returned Night Sword by effect for the Primal Being Token");
        f.Move(snake, L.Grave);
        typeof(ClientField).GetMethod("TrackRemoveFromDeck", Flags).Invoke(f.Bot, new object[] { NightSword });
        f.Solve(1);
        Assert(f.Accept(snake), "take the live Night Sword revival after Daybreak");
    }

    // Nauya + drawn Zohah. Both Keurse effects have been spent on the
    // Daybreak line and Zohah is the only Level 4 Bao can bring back.
    private static void SaveZohah(bool direct, bool reverse, bool restricted)
    {
        var f = new OgdoadicChecks();
        var nauya = f.Add(Nauya, L.Hand);
        var zohah = f.Add(Zohah, L.Hand);
        f.Add(14558127, L.Hand);
        f.Add(23434538, L.Hand);
        f.Add(24224830, L.Hand);
        f.Chain(nauya);
        f.Move(nauya, L.Grave);
        var keurse = f.Add(Keurse, L.Grave);
        f.Solve(1);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(zohah, L.MonsterZone);
        f.Chain(keurse);
        f.Move(zohah, L.Grave);
        f.duel.SolvingChainIndex = 1;
        f.Move(keurse, L.MonsterZone);
        f.Solve(1);
        f.Chain(keurse, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nauya, L.MonsterZone, 1);
        f.Solve(1);
        f.Chain(nauya, 1);
        var day = f.Add(Daybreak, L.Hand);
        f.Solve(1);
        f.Move(day, L.SpellZone);
        f.Chain(day);
        f.Move(keurse, L.Grave);
        f.Solve(1);
        f.Move(day, L.Grave);
        var tokens = new[] { f.Add(Token, L.MonsterZone), f.Add(Token, L.MonsterZone) };
        var liz = f.Bot.ExtraDeck.First(c => c.Id == Lizardose);
        var unicorn = f.Bot.ExtraDeck.First(c => c.Id == Unicorn);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == Spider), L.Grave);
        f.Move(liz, L.MonsterZone, 5);
        string label = ", direct " + direct + ", reversed " + reverse + ", restricted " + restricted;
        if (direct)
            Assert(f.Accept(liz), "accept Lizardose with spent Keurse" + label);
        else
        {
            var menu = f.Menu();
            menu.SpecialSummonableCards.Add(unicorn);
            Offer(menu, liz, 6);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 6, "use Lizardose before Unicorn" + label);
        }
        var costs = new List<ClientCard> { nauya, zohah };
        if (!restricted) costs.Add(keurse);
        if (reverse) costs.Reverse();
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single();
        Assert(paid == (restricted ? zohah : keurse), "preserve Zohah if spent Keurse is offered" + label);
        if (restricted || reverse || direct) return;

        f.Move(paid, L.Removed);
        var targets = new[] { tokens[1], nauya, tokens[0], liz };
        var target = f.ai.OnSelectCard(targets, 1, 1, HintMsg.Target, false).Single();
        Assert(targets.Contains(target) && target.Attack != paid.Attack, "Lizardose targets a different ATK from Keurse");
        f.Chain(liz);
        f.duel.SolvingChainIndex = 1;
        typeof(ClientCard).GetProperty("Attack").SetValue(target, paid.Attack);
        f.Add(Nunu, L.Hand); // Observed only after the draw.
        f.Solve(1);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.duel.RemoveCard(L.MonsterZone, tokens[0], 0, tokens[0].Sequence);
        f.Move(liz, L.Grave);
        f.Move(unicorn, L.MonsterZone, 5);
        f.duel.RemoveCard(L.MonsterZone, tokens[1], 0, tokens[1].Sequence);
        f.Move(unicorn, L.Grave);
        f.Move(bao, L.MonsterZone, 5);
        Assert(f.Accept(bao), "Bao can revive the preserved Zohah");
        var discard = f.ai.OnSelectCard(f.Bot.Hand.ToArray(), 1, 1, HintMsg.Discard, false).Single();
        Assert(f.Bot.Hand.Contains(discard) && !discard.IsCode(Nunu), "Bao keeps the drawn Nunu available");
        f.Move(discard, L.Grave);
        Assert(f.ai.OnSelectOption(new[] { Bao * 16 + 2, Bao * 16 + 3 }) == 1, "choose Bao revival after discarding");
        f.Chain(bao);
        f.duel.SolvingChainIndex = 1;
        f.Move(bao, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, unicorn, zohah) == Zohah, "Bao revives Zohah over Knightmare Unicorn");
        f.Move(zohah, L.MonsterZone);
        f.Solve(1);
        Assert(f.Bot.GetFaceupMonsters().Contains(nauya) && f.Bot.GetFaceupMonsters().Contains(zohah)
            && f.Bot.Graveyard.Contains(day) && f.Bot.Banished.Contains(keurse),
            "Nauya and Zohah can overlay without using the Daybreak grave effect");
    }

    // Bao revived Zohah beside the spent Nauya. A second Nauya cannot
    // mill, and the exchange would give the opponent a draw.
    private static void ZohahAfterBao(string branch, bool generic)
    {
        var f = new OgdoadicChecks();
        f.duel.Fields[1].LifePoints = 8000;
        for (int i = 0; i < 5; i++) f.Add(0, L.Hand, 1);
        var called = f.Add(24224830, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        var drawn = f.Add(Nunu, L.Hand);
        f.Add(14558127, L.Grave);
        var nunu = f.Add(Nunu, L.Grave);
        var zohah = f.Add(Zohah, L.Grave);
        var nauya = f.Add(Nauya, L.Grave);
        var keurse = f.Add(Keurse, L.Grave);
        var day = f.Add(Daybreak, L.Grave);
        foreach (int id in new[] { King, Spider, Lizardose, Unicorn })
            f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        foreach (var source in new[] { Card(Nunu, L.Hand), nunu, Card(Nauya, L.Hand), keurse })
        {
            if (branch == "live Nunu" && source.Location == L.Hand && source.IsCode(Nunu)) continue;
            if (branch == "live mill" && source.IsCode(Nauya)) continue;
            f.Chain(source, source == nunu ? 1 : 0);
            f.Solve(1);
        }
        f.Chain(Card(Keurse, L.MonsterZone), 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nauya, L.MonsterZone, 1);
        nauya.Position = (int)CardPosition.FaceUpDefence;
        f.Solve(1);
        if (branch != "live search")
        {
            f.Chain(nauya, 1);
            f.Solve(1);
        }
        f.Move(nunu, L.Removed);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 5);
        var ash = f.Add(14558127, L.Hand);
        f.Chain(bao);
        f.Move(ash, L.Grave);
        f.duel.SolvingChainIndex = 1;
        f.Move(bao, L.Removed);
        f.Move(zohah, L.MonsterZone, 2);
        f.Solve(1);

        if (branch == "reset")
        {
            f.duel.Turn = 3;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        if (branch == "Aron") f.Add(Aron, L.MonsterZone);
        if (branch == "duplicate") f.Add(23434538, L.Hand);
        if (branch == "trap") f.Add(Purification, L.Hand);
        if (branch == "Maxx") f.Resolve(23434538);
        if (branch == "Droll") f.Resolve(94145021);
        if (branch == "no King")
            foreach (var king in f.Bot.ExtraDeck.Where(c => c.IsCode(King)).ToArray()) f.Move(king, L.Grave);
        if (branch == "no Saji") f.Add(Saji, L.Grave);
        if (branch == "no Habakiri")
            foreach (int id in MainDeck.Where(i => i == Habakiri)) f.Add(id, L.Grave);

        string label = ", " + branch + ", generic " + generic;
        bool exchange = f.ai.OnSelectEffectYn(zohah, generic ? -1 : Zohah * 16);
        if (branch == "keep" || branch == "Droll")
        {
            Assert(!exchange && !f.ai.HaveSelectedCards() && f.Bot.Hand.Contains(maxx)
                && f.Bot.Hand.Contains(called) && f.Bot.Hand.Contains(drawn) && f.Bot.Graveyard.Contains(day),
                "decline Zohah after both Remnants are spent and keep Maxx C" + label);
            return;
        }
        Assert(exchange && !f.ai.HaveSelectedCards(), "keep the useful Zohah exchange" + label);
        if (branch != "trap" && branch != "duplicate") return;
        f.Chain(zohah);
        f.duel.SolvingChainIndex = 1;
        f.Add(0, L.Hand, 1);
        Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Nauya, Nunu, Aron) == Nauya,
            "take Nauya only after the opposing draw" + label);
        f.Add(Nauya, L.Hand);
        var hand = f.Bot.Hand.ToArray();
        if (generic) Array.Reverse(hand);
        var sent = f.ai.OnSelectCard(hand, 1, 1, HintMsg.ToGrave, false).Single();
        Assert(sent.IsCode(branch == "trap" ? Purification : 23434538) && !f.ai.HaveSelectedCards(),
            "spend the trap or a duplicate instead of the sole Maxx C" + label);
        f.Move(sent, L.Grave);
        f.Solve(1);
    }

    // Continue the Nibiru branch after Echidna reduces Nibiru to 0 ATK.
    private static void EchidnaRecovery(int life, bool negated = false, bool reset = false,
        bool restricted = false, bool direct = false)
    {
        const int Echidna = 8602351;
        var f = new OgdoadicChecks();
        f.Bot.LifePoints = life;
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        var nibiru = f.Add(27204311, L.MonsterZone, 1);
        typeof(ClientCard).GetProperty("Attack").SetValue(nibiru, 0);
        var link = f.Bot.ExtraDeck.First(c => c.Id == Echidna);
        f.Move(link, L.MonsterZone, 5);
        string label = " at " + life + " LP, negated " + negated + ", reset " + reset
            + ", restricted " + restricted + ", direct " + direct;
        var haba = negated ? f.Add(Habakiri, L.Hand) : null;
        Assert(f.Accept(link, 1), "search with Echidna after Nibiru" + label);
        f.Chain(link, 1);
        if (negated)
        {
            f.Chain(Card(14558127, L.Grave, 1));
            f.Solve(2);
            f.Solve(1, true);
        }
        else
        {
            f.duel.SolvingChainIndex = 1;
            Assert(f.DeckPick(HintMsg.AddToHand, Aron, Saji, Habakiri) == Habakiri,
                "find Habakiri from the zero ATK search" + label);
            haba = f.Add(Habakiri, L.Hand);
            f.Solve(1);
        }
        if (reset)
        {
            f.duel.Turn = 3;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        Assert(f.CanProject(Masquerena, L.Extra) == (negated || reset) && f.CanProject(King, L.Extra),
            "only a resolved Echidna search restricts the Extra Deck this turn" + label);
        if (direct)
            Assert(f.Accept(haba), "accept offered Habakiri" + label);
        else
        {
            var menu = f.Menu();
            Offer(menu, haba, 4, Habakiri * 16);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 4, "activate Habakiri after Echidna" + label);
        }
        f.Chain(haba);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Kusanagi, Aramasa, Saji) == Saji, "recruit Saji" + label);
        var saji = f.Add(Saji, L.MonsterZone);
        var costs = restricted ? new[] { saji } : direct ? new[] { link, saji } : new[] { saji, link };
        bool keepSaji = !negated && !reset && !restricted && life > 800;
        var tribute = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single();
        Assert(tribute == (keepSaji ? link : saji), "release spent Echidna only for a live Prayers pair" + label);
        f.Move(tribute, L.Grave);
        f.Solve(1);
        if (!keepSaji || direct) return;

        Assert(f.Accept(saji), "Saji searches while remaining on the field");
        f.Chain(saji);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Purification, Prayers) == Prayers, "Saji finds Prayers after Nibiru");
        var prayer = f.Add(Prayers, L.Hand);
        f.Solve(1);
        var recovery = f.Menu();
        Offer(recovery, prayer, 3);
        var next = f.ai.OnSelectIdleCmd(recovery);
        Assert(next.Action == A.Activate && next.Index == 3 && f.ai.OnSelectYesNo(Prayers * 16 + 1),
            "activate both modes of Prayers for the second Level 4");
        Assert(f.Pick(HintMsg.Release, saji, haba) == Habakiri, "tribute revealed Habakiri and retain Saji");
        f.Move(haba, L.Grave);
        f.Move(prayer, L.SpellZone);
        f.Chain(prayer);
        f.duel.SolvingChainIndex = 1;
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 2)
            && f.DeckPick(HintMsg.AddToHand, Murakumo, Futsu, Aramasa) == Aramasa, "find Aramasa for King");
        var aramasa = f.Add(Aramasa, L.Hand);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 3), "take survivable Prayers damage");
        f.Bot.LifePoints -= 800;
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4) && f.Pick(HintMsg.SpSummon, aramasa) == Aramasa,
            "summon the searched Aramasa after damage");
        f.Move(aramasa, L.MonsterZone, 1);
        f.Solve(1);
        Assert(f.Bot.GetFaceupMonsters().Contains(saji) && f.Bot.GetFaceupMonsters().Contains(aramasa)
            && f.CanProject(King, L.Extra) && !f.CanProject(Masquerena, L.Extra),
            "Saji and Aramasa survive for the Reptile rank four after Echidna leaves");
    }

    // After S:P and Numeron returned, Draglubion was still on the
    // field. A battle target is distinct from an effect target.
    private static void BattleBeforeRitual(bool reverse, bool limited)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 1700;
        for (int i = 1; i <= 2; ++i)
        {
            enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            enemy.SpellZone[i].Sequence = i;
            enemy.SpellZone[i].Position = (int)CardPosition.FaceDown;
        }
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(sp, L.MonsterZone, 1);
        var boss = f.Add(Murakumo, L.Hand);
        f.Move(boss, L.MonsterZone, 2);
        var numeron = f.Add(57314798, L.MonsterZone, 1);
        var dragon = f.Add(28400508, L.MonsterZone, 1);
        f.Add(Aron, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        var nauya = f.Add(Nauya, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        var activations = reverse ? new[] { nunu, ritual, nauya } : new[] { nauya, ritual, nunu };
        foreach (var card in activations)
            Offer(menu, card, card == ritual ? 16 : card == nunu ? 17 : 15, card.Id * 16);
        string label = ", reversed " + reverse + ", limited " + limited;
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
            "battle before Ritual against the returned Numeron Dragon" + label);
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        boss.ActionIndex[1] = 4;
        sp.ActionIndex[1] = 7;
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(reverse ? boss : sp);
        battle.AttackableCards.Add(reverse ? sp : boss);
        var action = f.ai.OnSelectBattleCmd(battle);
        Assert(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index == 4,
            "declare with Murakumo over S:P at 1700 LP" + label);
        var defenders = limited ? new[] { dragon } : reverse ? new[] { numeron, dragon } : new[] { dragon, numeron };
        var chosen = f.ai.OnSelectCard(defenders, 1, 1, HintMsg.AttackTarget, true);
        Assert(chosen.Single() == (limited ? dragon : numeron),
            "take Numeron when offered and recheck legal defenders" + label);
    }

    private static void BattleBeforeSetting(int life, bool battle, string branch)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = life;
        var boss = f.Add(Murakumo, L.MonsterZone);
        if (branch == "spent") boss.Attacked = true;
        if (branch == "defending") boss.Position = (int)CardPosition.FaceUpDefence;
        if (branch != "empty")
        {
            var enemy = f.Add(branch == "unknown" ? 0 : branch == "dangerous" ? 78371393 : 18294799, L.MonsterZone, 1);
            if (branch == "defense") enemy.Position = (int)CardPosition.FaceUpDefence;
            if (branch == "unknown") enemy.Position = (int)CardPosition.FaceDownDefence;
        }
        if (branch == "locked")
        {
            f.Chain(f.Add(Knight, L.MonsterZone));
            f.Solve(1);
            Assert(!f.ai.Executor.OnSelectBattleDirectAttack(boss, true), "S:P still forbids direct damage");
        }
        var menu = f.Menu();
        menu.CanBattlePhase = branch != "unavailable";
        var trap = f.Add(Purification, L.Hand);
        trap.ActionIndex[4] = 7;
        menu.SpellSetableCards.Add(trap);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert((battle ? action.Action == A.ToBattlePhase : action.Action == A.SetSpell && action.Index == 7)
            && !f.ai.HaveSelectedCards(), "battle over setting only for safe monster damage at " + life + " LP, " + branch);
    }

    private static void DirectAfterWipe(string branch, int life, bool battle)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 6800;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = life;
        for (int i = 1; i <= 3; ++i)
        {
            enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            enemy.SpellZone[i].Sequence = i;
            enemy.SpellZone[i].Position = (int)CardPosition.FaceDown;
        }
        var dragon = f.Add(18294799, L.MonsterZone, 1);
        var boss = f.Add(Murakumo, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        ClientCard futsu = null;
        if (branch == "partner")
        {
            futsu = f.Add(Futsu, L.Grave);
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
            f.Chain(Card(Prayers, L.SpellZone));
            f.duel.SolvingChainIndex = 1;
            f.Move(futsu, L.MonsterZone, 2);
            f.Solve(1);
        }
        else if (branch == "observed")
            futsu = f.Add(Futsu, L.MonsterZone);
        if (branch == "prayers" || branch == "previous")
            f.Chain(Card(Prayers, L.SpellZone));
        else
            f.Chain(boss, 2);
        f.duel.SolvingChainIndex = 1;
        f.Move(boss, L.MonsterZone, 1);
        f.Solve(1);
        f.Chain(boss);
        f.duel.SolvingChainIndex = 1;
        f.duel.RemoveCard(L.MonsterZone, dragon, 1, dragon.Sequence);
        f.duel.AddCard(L.Grave, dragon, 1, 0, dragon.Position, dragon.Id);
        f.Solve(1);
        if (branch == "locked" || branch == "negated" || branch == "expired")
        {
            var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
            f.Move(sp, L.MonsterZone, 5);
            f.Chain(sp);
            f.Solve(1, branch == "negated");
        }
        if (branch == "previous" || branch == "expired")
        {
            f.duel.Turn = 7;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        string label = ", " + branch + ", " + life + " LP";
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        if (branch == "observed")
        {
            var nunu = f.Add(Nunu, L.Hand);
            f.Add(Aron, L.Hand);
            var prayers = f.Add(Prayers, L.Hand);
            var nauya = f.Add(Nauya, L.Hand);
            Offer(menu, nauya, 12, Nauya * 16);
            Offer(menu, nunu, 13, Nunu * 16);
            Offer(menu, prayers, 14, Prayers * 16);
        }
        else
        {
            var trap = f.Add(Purification, L.Hand);
            trap.ActionIndex[4] = 7;
            menu.SpellSetableCards.Add(trap);
        }
        // Direct-attack permission arrives with the Battle command.
        Assert(!boss.CanDirectAttack && f.ai.Executor.OnSelectBattleDirectAttack(boss, true)
            == (branch != "prayers" && branch != "previous" && branch != "locked"), "respect direct restrictions before battle" + label);
        if (branch == "partner")
            Assert(!f.ai.Executor.OnSelectBattleDirectAttack(futsu, true), "Prayers restricts only the revived Futsu");
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert((battle ? action.Action == A.ToBattlePhase : action.Action == A.SetSpell && action.Index == 7)
            && !f.ai.HaveSelectedCards(), "take direct Murakumo lethal before extending after the wipe" + label);
        if (!battle) return;
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        var attacks = new BattlePhase { CanMainPhaseTwo = true };
        if (branch == "observed")
        {
            futsu.CanDirectAttack = true;
            futsu.ActionIndex[1] = 2;
            attacks.AttackableCards.Add(futsu);
        }
        boss.CanDirectAttack = true;
        boss.ActionIndex[1] = 4;
        attacks.AttackableCards.Add(boss);
        var attack = f.ai.OnSelectBattleCmd(attacks);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 4,
            "use the offered direct attack with Murakumo" + label);
    }

    private static void PrayersAfterSet(string branch)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 4;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var boss = f.Add(Murakumo, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        f.Chain(Card(Prayers, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        f.Bot.LifePoints -= 800;
        f.Move(boss, L.MonsterZone, 1);
        f.Solve(1);
        bool defense = branch == "defense";
        if (defense)
        {
            int before = boss.Position;
            boss.Position = (int)CardPosition.FaceUpDefence;
            f.ai.OnPosChange(boss, before, boss.Position);
        }
        f.duel.Turn = 5;
        f.duel.Player = 0;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = 3200;
        string label = ", " + branch;
        Assert(!f.ai.Executor.OnSelectBattleDirectAttack(boss, true),
            "Prayers still restricts the same face-up Murakumo on the next turn" + label);
        if (branch == "locked")
        {
            var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
            f.Move(sp, L.MonsterZone, 5);
            f.Chain(sp);
            f.Solve(1);
        }
        var changed = branch == "ally" ? f.Add(Saji, L.MonsterZone) : boss;
        bool negated = branch == "negated";
        if (!defense)
        {
            bool daruma = branch == "Daruma";
            f.Chain(Card(daruma ? 30748475 : 14087893, L.SpellZone, 1), description: 0);
            if (!daruma)
            {
                f.duel.CurrentChainInfo[0].Targets.Add(changed);
                f.duel.ChainTargets.Add(changed);
            }
            if (negated)
            {
                f.Chain(boss, 1);
                f.Solve(2);
            }
            f.duel.SolvingChainIndex = 1;
        }
        if (!negated && !defense)
        {
            int before = changed.Position;
            changed.Position = (int)CardPosition.FaceDownDefence;
            f.ai.OnPosChange(changed, before, changed.Position);
        }
        if (!defense)
        {
            f.Solve(1, negated);
            f.duel.ChainTargets.Clear();
        }
        if (!negated)
        {
            int before = changed.Position;
            changed.Position = (int)CardPosition.FaceUpAttack;
            f.ai.OnPosChange(changed, before, changed.Position);
        }
        bool legal = branch == "Book" || branch == "Daruma";
        Assert(f.ai.Executor.OnSelectBattleDirectAttack(boss, true) == legal,
            "clear the Prayers restriction only after Murakumo actually turned face-down" + label);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SpellSetableCards.Add(f.Add(Purification, L.Hand));
        Assert(f.ai.OnSelectIdleCmd(menu).Action == (legal ? A.ToBattlePhase : A.SetSpell),
            "reassess direct lethal after the observed position change" + label);
    }

    // After Daruma, a set Murakumo can flip before Keurse spends a body.
    private static void RiseAfterDaruma(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 6;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        f.duel.Fields[1].LifePoints = 2800;
        f.Add(14558127, L.Hand);
        f.Add(Habakiri, L.Hand);
        f.Add(Zohah, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        var keurse = f.Add(Keurse, L.Grave);
        f.Add(Nauya, L.Grave);
        var trap = f.Bot.SpellZone[1] = f.Add(Purification, L.SpellZone);
        var prayers = f.Bot.SpellZone[2] = f.Add(Prayers, L.SpellZone);
        trap.Position = prayers.Position = (int)CardPosition.FaceDown;
        trap.Sequence = 1;
        prayers.Sequence = 2;
        var bodies = new[] { Murakumo, Aron, Futsu, NightSword, Aramasa }
            .Select(id => f.Add(id, L.MonsterZone)).ToList();
        var boss = bodies[0];
        foreach (var card in bodies)
        {
            card.ActionIndex[2] = card.Sequence;
            if (card.Id != Aramasa) card.Position = (int)CardPosition.FaceDownDefence;
        }
        if (branch == "defense") boss.Position = (int)CardPosition.FaceUpDefence;
        if (branch == "blocker") f.Add(18294799, L.MonsterZone, 1);
        if (branch == "locked")
        {
            f.Chain(Card(Knight, L.MonsterZone));
            f.Solve(1);
        }
        var menu = f.Menu();
        menu.CanBattlePhase = branch != "unavailable";
        if (reverse) bodies.Reverse();
        foreach (var card in bodies)
            if (card != boss || branch != "unoffered") menu.ReposableCards.Add(card);
        Offer(menu, keurse, 0, Keurse * 16);
        Offer(menu, nunu, 1, Nunu * 16);
        Offer(menu, prayers, 2, Prayers * 16);
        string label = ", " + branch + ", reversed " + reverse;
        var action = f.ai.OnSelectIdleCmd(menu);
        if (branch != "flip" && branch != "removed")
        {
            Assert(action.Action == A.Activate, "keep the extension when a direct flip is unavailable" + label);
            return;
        }
        Assert(action.Action == A.Repos && action.Index == 0 && !f.ai.HaveSelectedCards(),
            "flip Murakumo before extending with Keurse" + label);
        int before = boss.Position;
        boss.Position = (int)CardPosition.FaceUpAttack;
        f.ai.OnPosChange(boss, before, boss.Position);
        if (branch == "removed") f.Move(boss, L.Grave);
        var next = f.Menu();
        next.CanBattlePhase = true;
        Offer(next, keurse, 0, Keurse * 16);
        Offer(next, nunu, 1, Nunu * 16);
        Offer(next, prayers, 2, Prayers * 16);
        var follow = f.ai.OnSelectIdleCmd(next);
        Assert(follow.Action == (branch == "removed" ? A.Activate : A.ToBattlePhase),
            "recheck the actual attacker before entering battle" + label);
    }

    // After Daruma, Murakumo has already flipped. Recheck the offers
    // before battle without predicting a response from the opposing hand.
    private static void AronAfterDaruma(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 6;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = branch == "enough" ? 1200 : 2800;
        if (branch != "empty")
            for (int i = 0; i < 4; ++i) f.Add(0, L.Hand, 1);
        var daruma = f.Add(30748475, L.Grave, 1);
        var rollback = f.Add(6351147, L.Grave, 1);
        enemy.Banished.Add(Card(6351147, L.Removed, 1));
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, King, Aramasa, Spider, Nauya,
            Lizardose, 23434538, Ritual, Prayers, 14558127, King, Nunu, Habakiri, Keurse, Masquerena, Nunu, Nauya })
        {
            if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
            else f.Add(id, L.Grave);
        }
        for (int i = 0; i < 2; ++i) f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        bool spent = branch == "spent";
        foreach (int id in new[] { Habakiri, Zohah, 14558127, spent ? Habakiri : Nunu }) f.Add(id, L.Hand);
        var prayer = f.Add(Prayers, L.SpellZone);
        var trap = f.Add(Purification, L.SpellZone);
        prayer.Sequence = spent ? 2 : 1;
        trap.Sequence = spent ? 1 : 2;
        prayer.Position = trap.Position = (int)CardPosition.FaceDown;
        f.Bot.SpellZone[prayer.Sequence] = prayer;
        f.Bot.SpellZone[trap.Sequence] = trap;
        if (branch == "noTrap") f.Move(trap, L.Grave);
        var boss = f.Add(Murakumo, L.MonsterZone);
        var aron = f.Add(Aron, L.MonsterZone);
        var futsu = f.Add(Futsu, L.MonsterZone);
        var sword = f.Add(NightSword, L.MonsterZone);
        var aramasa = f.Add(Aramasa, L.MonsterZone);
        aron.Position = sword.Position = futsu.Position = (int)CardPosition.FaceDownDefence;
        foreach (var c in new[] { boss, futsu }) typeof(ClientCard).GetProperty("ProcCompleted").SetValue(c, 1);
        if (branch == "noFutsu") f.Move(futsu, L.Grave);
        if (branch == "short" || branch == "exact")
            typeof(ClientCard).GetProperty("Attack").SetValue(aron, branch == "short" ? 1599 : 1600);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        foreach (var extra in f.Bot.ExtraDeck.Where(c => c.IsCode(Knight, 8602351, Lizardose)).OrderBy(c =>
            c.IsCode(Knight) ? 0 : c.IsCode(8602351) ? 1 : 2))
        {
            extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(extra);
        }
        var offers = f.Bot.GetMonsters().Where(c => c != boss && (branch != "unoffered" || c != aron)).ToList();
        if (reverse) offers.Reverse();
        foreach (var c in offers)
        {
            c.ActionIndex[2] = menu.ReposableCards.Count;
            menu.ReposableCards.Add(c);
        }
        Offer(menu, f.Bot.Graveyard.First(c => c.Id == Keurse), 0, Keurse * 16);
        if (!spent) Offer(menu, f.Bot.Hand.First(c => c.Id == Nunu), 1, Nunu * 16);
        Offer(menu, prayer, spent ? 1 : 2, Prayers * 16);
        string label = ", " + branch + ", reversed " + reverse;
        var action = f.ai.OnSelectIdleCmd(menu);
        if (branch != "held" && !spent && branch != "exact" && branch != "removed")
        {
            Assert(action.Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
                "keep the Murakumo attack without a useful spare flip" + label);
            return;
        }
        Assert(action.Action == A.Repos && menu.ReposableCards[action.Index] == aron && !f.ai.HaveSelectedCards(),
            "flip Aron before battle while keeping Futsu set for Purification" + label);
        int before = aron.Position;
        aron.Position = (int)CardPosition.FaceUpAttack;
        f.ai.OnPosChange(aron, before, aron.Position);
        f.duel.LastSummonPlayer = 0;
        f.duel.LastSummonedCards.Add(aron);
        int choice = f.ai.OnSelectChain(new[] { prayer }, new[] { Prayers * 16 }, new[] { false }, 256);
        Assert(choice == -1 && !f.ai.HaveSelectedCards(), "hold Prayers after the second flip" + label);
        if (branch == "removed") f.Move(aron, L.Grave);
        var follow = f.Menu();
        follow.CanBattlePhase = true;
        follow.ReposableCards.Add(futsu);
        Offer(follow, f.Bot.Graveyard.First(c => c.Id == Keurse), 0, Keurse * 16);
        Assert(f.ai.OnSelectIdleCmd(follow).Action == A.ToBattlePhase && futsu.IsFacedown(),
            "recheck the live Murakumo after the flip window" + label);
        if (branch == "removed" || branch == "exact") return;

        f.duel.Phase = DuelPhase.BattleStart;
        f.ai.OnNewPhase();
        f.Chain(rollback, description: 0);
        enemy.LifePoints = 1400;
        enemy.Graveyard.Remove(rollback);
        rollback.Location = L.Removed;
        enemy.Banished.Add(rollback);
        f.duel.CurrentChainInfo[0].Targets.Add(daruma);
        f.duel.ChainTargets.Add(daruma);
        var replies = new List<ClientCard> { trap, boss, prayer };
        var costs = new List<ClientCard> { boss, aron, futsu };
        if (reverse)
        {
            replies.Reverse();
            costs.Reverse();
        }
        choice = f.ai.OnSelectChain(replies, replies.Select(c => c == trap ? 0 : c.Id * 16 + (c == boss ? 1 : 0)).ToArray(),
            new bool[replies.Count], 0);
        Assert(choice == replies.IndexOf(trap), "answer Rollback after flipping Aron" + label);
        trap.Position = (int)CardPosition.FaceUp;
        f.Chain(trap, description: 0);
        Assert(f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single() == futsu,
            "release set Futsu even when Aron covers the remaining 1400" + label);
        futsu.Position = (int)CardPosition.FaceUp;
        f.Move(futsu, L.Grave);
        f.Solve(2);
        f.Solve(1, true);
        f.Move(trap, L.Grave);
        if (!spent)
        {
            Assert(f.Accept(futsu, 1), "take the search while the last Habakiri remains" + label);
            f.Chain(futsu, 1);
            f.Chain(Card(14558127, L.Hand, 1));
            f.Solve(2);
            f.Solve(1, true);
        }
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var c in new[] { boss, aron, aramasa })
        {
            c.CanDirectAttack = true;
            c.ActionIndex[1] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(c);
        }
        var attack = f.ai.OnSelectBattleCmd(battle);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0,
            "lead with Murakumo without relying on Futsu's return" + label);
        f.Bot.BattlingMonster = boss;
        var lady = f.Add(81497285, L.MonsterZone, 1);
        lady.Position = (int)CardPosition.FaceUpDefence;
        Assert(f.ai.OnSelectBattleReplay() && f.Pick(HintMsg.AttackTarget, lady) == lady.Id,
            "replay into the newly offered Lady" + label);
        f.duel.RemoveCard(L.MonsterZone, lady, 1, lady.Sequence);
        f.duel.AddCard(L.Grave, lady, 1, 0, (int)CardPosition.FaceUp, lady.Id);
        f.Bot.BattlingMonster = null;
        boss.Attacked = true;
        battle.AttackableCards.Remove(boss);
        aron.ActionIndex[1] = 0;
        aramasa.ActionIndex[1] = 1;
        attack = f.ai.OnSelectBattleCmd(battle);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == aron
            && !f.ai.HaveSelectedCards(), "finish with the offered Aron after Lady blocked Murakumo" + label);
    }

    private static void PrayersAfterFlip(string branch)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 6;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 2800;
        for (int i = 0; i < 4; ++i) f.Add(0, L.Hand, 1);
        var daruma = f.Add(30748475, L.Grave, 1);
        var rollback = f.Add(6351147, L.Grave, 1);
        enemy.Banished.Add(Card(6351147, L.Removed, 1));
        var haba = f.Add(Habakiri, L.Hand);
        f.Add(Zohah, L.Hand);
        f.Add(14558127, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, King, Aramasa, Spider, Nauya,
            Lizardose, 23434538, Ritual, Prayers, 14558127, King, Nunu, Habakiri, Keurse, Masquerena, Nunu, Nauya })
        {
            if (branch == "search" && id == Saji) continue;
            if (branch == "ritual" && id == Ritual && f.Bot.Graveyard.Any(c => c.Id == Ritual)) continue;
            if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
            else f.Add(id, L.Grave);
        }
        for (int i = 0; i < 2; ++i) f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        var prayers = f.Bot.SpellZone[1] = f.Add(Prayers, L.SpellZone);
        var trap = f.Bot.SpellZone[2] = f.Add(Purification, L.SpellZone);
        prayers.Position = trap.Position = (int)CardPosition.FaceDown;
        prayers.Sequence = 1;
        trap.Sequence = 2;
        var menu = f.Menu();
        menu.CanBattlePhase = branch != "unavailable";
        foreach (int id in new[] { Murakumo, Aron, Futsu, NightSword, Aramasa })
        {
            var c = f.Add(id, L.MonsterZone);
            if (id != Aramasa) c.Position = (int)CardPosition.FaceDownDefence;
            c.ActionIndex[2] = c.Sequence;
            menu.ReposableCards.Add(c);
        }
        var boss = f.Bot.MonsterZone[0];
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        Offer(menu, f.Bot.Graveyard.First(c => c.Id == Keurse), 0, Keurse * 16);
        Offer(menu, nunu, 1, Nunu * 16);
        Offer(menu, prayers, 2, Prayers * 16);
        int before = boss.Position;
        boss.Position = (int)CardPosition.FaceUpAttack;
        f.ai.OnPosChange(boss, before, boss.Position);
        f.duel.LastSummonPlayer = 0;
        f.duel.LastSummonedCards.Add(boss);
        if (branch == "room")
        {
            f.Move(f.Bot.MonsterZone[3], L.Grave);
            f.Move(f.Bot.ExtraDeck.First(c => c.Id == Knight), L.MonsterZone, 6);
        }
        if (branch == "enemy" || branch == "response") f.Add(18294799, L.MonsterZone, 1);
        if (branch == "response")
        {
            f.duel.Turn = 7;
            f.duel.Player = 1;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        string label = ", " + branch;
        // The optional response directly after a flip uses TIMING_FLIPSUMMON.
        int timing = branch == "ordinary" || branch == "response" ? 0 : 256;
        int choice = f.ai.OnSelectChain(new[] { prayers }, new[] { Prayers * 16 }, new[] { false }, timing);
        if (branch != "flip")
        {
            Assert(choice == 0, "retain a live Prayers activation" + label);
            return;
        }
        Assert(choice == -1 && !f.ai.HaveSelectedCards(), "save Prayers after flipping Murakumo with only a duplicate Habakiri left");
        Assert(f.Bot.Deck.Count == 11 && f.Bot.HasInDeck(Habakiri) && f.Bot.Hand.Contains(haba)
            && !f.Bot.HasInDeck(Saji, Aramasa, Kusanagi, Futsu, Murakumo, Prayers, Ritual, Purification),
            "keep the last tribute search target in deck through the free chain window");
        f.duel.Phase = DuelPhase.BattleStart;
        f.ai.OnNewPhase();
        f.Chain(rollback, description: 0);
        enemy.LifePoints = 1400;
        enemy.Graveyard.Remove(rollback);
        rollback.Location = L.Removed;
        enemy.Banished.Add(rollback);
        f.duel.CurrentChainInfo[0].Targets.Add(daruma);
        f.duel.ChainTargets.Add(daruma);
        choice = f.ai.OnSelectChain(new[] { trap, boss }, new[] { 0, Murakumo * 16 + 1 }, new[] { false, false }, 0);
        Assert(choice == 0, "answer Transaction Rollback copying Daruma with Great Purification");
        f.Chain(trap, description: 0);
        Assert(f.Pick(HintMsg.Release, boss, f.Bot.MonsterZone[1], f.Bot.MonsterZone[2]) == Murakumo,
            "release Murakumo for Great Purification");
        f.Move(boss, L.Grave);
        f.Solve(2);
        f.Solve(1, true);
        f.Move(trap, L.Grave);
        Assert(f.Accept(boss, 2), "trigger the tributed Murakumo after Rollback is negated");
        f.Chain(boss, 2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Habakiri) == Habakiri && f.ai.OnSelectYesNo(Murakumo * 16 + 4),
            "add Habakiri and take Murakumo's return offer");
    }

    private static void PurificationAfterPrayers(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = branch == "opponent" ? 7 : 6;
        f.duel.Player = branch == "opponent" ? 1 : 0;
        f.duel.Phase = branch == "main" ? DuelPhase.Main1 : DuelPhase.BattleStart;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        for (int i = 0; i < 4; ++i) f.Add(0, L.Hand, 1);
        var daruma = f.Add(30748475, L.Grave, 1);
        var rollback = f.Add(6351147, L.Grave, 1);
        rollback.Sequence = 1;
        enemy.Banished.Add(Card(6351147, L.Removed, 1));
        foreach (int id in new[] { Nunu, 14558127, Habakiri, Zohah }) f.Add(id, L.Hand);
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, King, Aramasa, Spider, Nauya,
            Lizardose, 23434538, Ritual, Prayers, 14558127, King, Nunu, Habakiri, Keurse, Masquerena, Nunu, Nauya })
        {
            if ((branch == "ritual" || branch == "heldSpell") && id == Ritual && f.Bot.Graveyard.Any(c => c.Id == Ritual)) continue;
            if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
            else f.Add(id, L.Grave);
        }
        for (int i = 0; i < 2; ++i) f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        // Resolving Prayers exchanged the Habakiri in hand for the last copy.
        // Holding it lets a properly summoned Futsu add Habakiri and return.
        bool held = branch.StartsWith("held");
        var trap = f.Add(Purification, L.SpellZone);
        trap.Sequence = held ? 1 : 2;
        trap.Position = (int)CardPosition.FaceDown;
        f.Bot.SpellZone[trap.Sequence] = trap;
        if (!held)
        {
            f.Add(Habakiri, L.Grave);
            f.Add(Prayers, L.Grave);
        }
        else
        {
            var prayers = f.Bot.SpellZone[2] = f.Add(Prayers, L.SpellZone);
            prayers.Sequence = 2;
            prayers.Position = (int)CardPosition.FaceDown;
        }
        var boss = f.Add(Murakumo, L.MonsterZone);
        var aron = f.Add(Aron, L.MonsterZone);
        var futsu = f.Add(Futsu, L.MonsterZone);
        var sword = f.Add(NightSword, L.MonsterZone);
        var aramasa = f.Add(Aramasa, L.MonsterZone);
        aron.Position = sword.Position = futsu.Position = (int)CardPosition.FaceDownDefence;
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        if (branch != "heldNoProof") typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        if (branch == "heldUsed")
        {
            f.Move(futsu, L.Grave);
            f.Chain(futsu, 1);
            f.duel.SolvingChainIndex = 1;
            f.Move(futsu, L.MonsterZone, 2);
            f.Solve(1);
            futsu.Position = (int)CardPosition.FaceDownDefence;
        }
        if (branch == "heldMaxx") f.Resolve(23434538);
        if (branch == "heldDroll") f.Resolve(94145021);
        if (branch == "unavailable" || branch == "heldMissing") f.Move(futsu, L.Grave);
        if (branch == "faceup") futsu.Position = (int)CardPosition.FaceUpDefence;
        if (branch == "blocker") f.Add(18294799, L.MonsterZone, 1);
        if (branch == "backrow")
        {
            var set = enemy.SpellZone[0] = Card(0, L.SpellZone, 1);
            set.Position = (int)CardPosition.FaceDown;
        }
        if (branch == "locked" || branch == "heldLocked")
        {
            f.Chain(Card(Knight, L.MonsterZone));
            f.Solve(1);
        }
        f.Chain(rollback, description: 0);
        enemy.LifePoints = branch == "enough" ? 1200 : branch == "short" ? 3201 : branch == "exact" ? 3200 : 1400;
        enemy.Graveyard.Remove(rollback);
        rollback.Location = L.Removed;
        enemy.Banished.Add(rollback);
        f.duel.CurrentChainInfo[0].Targets.Add(daruma);
        f.duel.ChainTargets.Add(daruma);
        var replies = new List<ClientCard> { trap, boss };
        if (held) replies.Add(f.Bot.SpellZone[2]);
        if (reverse) replies.Reverse();
        string label = ", " + branch + ", reversed " + reverse;
        int choice = f.ai.OnSelectChain(replies, replies.Select(c => c == trap ? 0 : c.Id * 16 + (c == boss ? 1 : 0)).ToArray(),
            new bool[replies.Count], 0);
        Assert(choice == replies.IndexOf(trap), "answer Rollback with the set Purification" + label);
        trap.Position = (int)CardPosition.FaceUp;
        bool early = branch == "early" || branch == "heldEarly";
        if (!early) f.Chain(trap, description: 0);
        var costs = new List<ClientCard> { boss, aron };
        if (futsu.Location == L.MonsterZone) costs.Add(futsu);
        if (reverse) costs.Reverse();
        var selected = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single();
        bool revive = branch == "held" || branch == "heldEarly" || branch == "heldAsh";
        bool keep = branch == "spent" || branch == "early" || branch == "exact" || revive;
        Assert(selected == (keep ? futsu : boss), "release set Futsu to preserve the direct attack or enable a second attacker" + label);
        if (early) f.Chain(trap, description: 0);
        selected.Position = (int)CardPosition.FaceUp;
        f.Move(selected, L.Grave);
        f.Solve(2);
        f.Solve(1, true);
        f.Move(trap, L.Grave);
        if (keep && !revive)
            Assert(f.Bot.Deck.Count == 10 && boss.Location == L.MonsterZone && !f.ai.HaveSelectedCards(),
                "keep Murakumo available after the interrupted Battle Start" + label);
        if (!revive) return;
        Assert(f.Bot.Deck.Count == 11 && f.Accept(futsu, 1), "activate the tributed Futsu after negating Rollback" + label);
        f.Chain(futsu, 1);
        if (branch == "heldAsh")
        {
            f.Chain(Card(14558127, L.Hand, 1), description: 0);
            f.Solve(2);
            f.Solve(1, true);
            Assert(futsu.Location == L.Grave && boss.Location == L.MonsterZone && !f.ai.HaveSelectedCards(),
                "keep Murakumo without assuming a return through Ash");
            return;
        }
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Habakiri) == Habakiri, "Futsu searches the last Habakiri" + label);
        f.Add(Habakiri, L.Hand);
        Assert(f.ai.OnSelectYesNo(Futsu * 16 + 2), "accept the return in the released slot" + label);
        var position = f.ai.OnSelectPosition(Futsu, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence });
        Assert(position == CardPosition.FaceUpAttack && futsu.Attack == 2000, "return Futsu in attack" + label);
        futsu.Position = (int)position;
        f.Move(futsu, L.MonsterZone, 2);
        f.Solve(1);
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        boss.CanDirectAttack = futsu.CanDirectAttack = aramasa.CanDirectAttack = true;
        boss.ActionIndex[1] = 0;
        futsu.ActionIndex[1] = 1;
        aramasa.ActionIndex[1] = 2;
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(boss);
        battle.AttackableCards.Add(futsu);
        battle.AttackableCards.Add(aramasa);
        var attack = f.ai.OnSelectBattleCmd(battle);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0,
            "lead with Murakumo into the empty field" + label);
        f.Bot.BattlingMonster = boss;
        // The hand effect remains unknown until Lady appears on the field.
        var unknown = enemy.Hand[2];
        f.Chain(unknown, description: -1);
        var prayer = f.Bot.SpellZone[2];
        Assert(f.ai.OnSelectChain(new[] { boss, prayer }, new[] { Murakumo * 16 + 1, Prayers * 16 }, new bool[2], 0) == 0,
            "answer the opposing hand effect during the attack" + label);
        f.Chain(boss, 1);
        enemy.Hand.RemoveAt(0);
        enemy.Graveyard.Add(Card(2347656, L.Grave, 1));
        f.Solve(2);
        enemy.Hand.Remove(unknown);
        var lady = Card(81497285, L.MonsterZone, 1);
        f.duel.AddCard(L.MonsterZone, lady, 1, 0, (int)CardPosition.FaceUpDefence, lady.Id);
        f.Solve(1);
        Assert(f.ai.OnSelectBattleReplay(), "replay Murakumo against the newly summoned Lady" + label);
        boss.Attacked = true;
        f.duel.RemoveCard(L.MonsterZone, lady, 1, 0);
        f.duel.AddCard(L.Grave, lady, 1, 0, (int)CardPosition.FaceUp, lady.Id);
        battle.AttackableCards.Remove(boss);
        futsu.ActionIndex[1] = 0;
        aramasa.ActionIndex[1] = 1;
        attack = f.ai.OnSelectBattleCmd(battle);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0,
            "use the returned Futsu for the remaining 1400 LP" + label);
    }

    private static void AttackReturnedTyphon(string branch, int life, bool battle)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 8;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 6400;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = life;
        var menu = f.Menu();
        menu.CanBattlePhase = branch != "unavailable";
        f.Add(Murakumo, L.Hand);
        f.Add(Zohah, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == Knight), L.MonsterZone, 0);
        f.Add(Futsu, L.MonsterZone);
        f.Add(Kusanagi, L.MonsterZone);
        var aron = f.Add(Aron, L.MonsterZone);
        var haba = f.Add(Habakiri, L.MonsterZone);
        if (branch == "aron") haba.Position = (int)CardPosition.FaceUpDefence;
        if (branch == "haba") aron.Position = (int)CardPosition.FaceUpDefence;
        if (branch == "spent") aron.Attacked = haba.Attacked = true;
        var typhon = Card(93039339, L.MonsterZone, 1);
        typhon.LastLocation = L.Removed;
        if (branch != "full") typeof(ClientCard).GetProperty("Attack").SetValue(typhon, 2100);
        if (branch == "full") typeof(ClientCard).GetProperty("Disabled").SetValue(haba, 1);
        if (branch == "material") typhon.RawOverlays.Add(1225009);
        if (branch != "empty")
            f.duel.AddCard(L.MonsterZone, typhon, 1, 2, (int)(branch == "defense" ? CardPosition.FaceUpDefence :
                CardPosition.FaceUpAttack), typhon.Id);
        if (branch == "backrow")
        {
            var set = enemy.SpellZone[0] = Card(0, L.SpellZone, 1);
            set.Position = (int)CardPosition.FaceDown;
        }
        if (branch == "pair")
        {
            for (int i = 0; i < 2; ++i)
            {
                f.Move(f.Add(Daybreak, L.Hand), L.Removed);
                f.Add(0, L.Hand, 1);
                enemy.Banished.Add(Card(6351147, L.Removed, 1));
            }
            enemy.Banished.Add(Card(81497285, L.Removed, 1));
            foreach (int id in new[] { 30748475, 2347656, 1225009 }) f.Add(id, L.Grave, 1);
            foreach (int id in new[] { Prayers, Saji, Ritual, 14558127, King, Aramasa, Spider, Nauya, Lizardose,
                23434538, Prayers, 14558127, King, Nunu, Habakiri, Masquerena, Nunu, Purification, Prayers,
                Nauya, Keurse, King, Aramasa, Nunu, Lily, NightSword, Nauya, Habakiri, Ritual, 14558127 })
            {
                if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
                else f.Add(id, L.Grave);
            }
            foreach (var extra in f.Bot.ExtraDeck.Where(c => c.IsCode(Knight, 8602351, Unicorn, Lizardose)))
            {
                extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(extra);
            }
            foreach (var card in f.Bot.MonsterZone.Skip(1).Take(4))
            {
                card.ActionIndex[2] = menu.ReposableCards.Count;
                menu.ReposableCards.Add(card);
            }
            Offer(menu, f.Bot.Graveyard.First(c => c.Id == Keurse), 0, Keurse * 16);
            Offer(menu, maxx, 1, 23434538 * 16);
        }
        else
        {
            var trap = f.Add(Purification, L.Hand);
            trap.ActionIndex[4] = 7;
            menu.SpellSetableCards.Add(trap);
        }
        string label = ", " + branch + ", opposing LP " + life;
        var result = f.ai.OnSelectIdleCmd(menu);
        Assert(result.Action == (battle ? A.ToBattlePhase : A.SetSpell) && !f.ai.HaveSelectedCards(),
            "attack the returned TY-PHON before Keurse only for sufficient public damage" + label);
        if (!battle) return;
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        var attacks = new BattlePhase { CanMainPhaseTwo = true };
        foreach (var c in f.Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked))
        {
            c.ActionIndex[1] = attacks.AttackableCards.Count;
            attacks.AttackableCards.Add(c);
        }
        var attack = f.ai.OnSelectBattleCmd(attacks);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack
            && attacks.AttackableCards[attack.Index].Attack - typhon.Attack >= life
            && f.ai.OnSelectCard(new[] { typhon }, 1, 1, HintMsg.AttackTarget, true).Single() == typhon,
            "select an offered attacker and TY-PHON for lethal damage" + label);
    }

    private static void BattleOrder()
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        var strong = f.Add(Murakumo, L.MonsterZone);
        var small = f.Add(Saji, L.MonsterZone);
        strong.ActionIndex[1] = 4;
        small.ActionIndex[1] = 8;
        strong.CanDirectAttack = small.CanDirectAttack = true;
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = 900;
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(small);
        battle.AttackableCards.Add(strong);
        var action = f.ai.OnSelectBattleCmd(battle);
        Assert(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index == 4,
            "take direct lethal with the strongest legal attacker");

        f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        strong = f.Add(Murakumo, L.MonsterZone);
        small = f.Add(Kusanagi, L.Grave);
        f.Chain(Card(Prayers, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        f.Move(small, L.MonsterZone, 1);
        f.Solve(1);
        strong.ActionIndex[1] = 4;
        small.ActionIndex[1] = 8;
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = 3200;
        var blocker = f.Add(Saji, L.MonsterZone, 1);
        battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(strong);
        battle.AttackableCards.Add(small);
        action = f.ai.OnSelectBattleCmd(battle);
        Assert(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index == 8,
            "use the Prayers revival to clear a blocker and preserve Murakumo for direct damage");
        f.Bot.BattlingMonster = small;
        typeof(ClientCard).GetProperty("Attack").SetValue(blocker, 3000);
        Assert(!f.ai.OnSelectBattleReplay(), "decline a losing replay after the defender changes");
        f.duel.RemoveCard(L.MonsterZone, blocker, 1, blocker.Sequence);
        Assert(!f.ai.OnSelectBattleReplay(), "a Prayers revival cannot replay directly after the last blocker leaves");
    }

    private static void DamageTarget(int life, bool magician, bool limited, bool unsafeOnly, bool prayer)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        var boss = f.Add(Murakumo, prayer ? L.Grave : L.MonsterZone);
        if (prayer)
        {
            f.Chain(Card(Prayers, L.SpellZone));
            f.duel.SolvingChainIndex = 1;
            f.Move(boss, L.MonsterZone);
            f.Solve(1);
        }
        var dark = f.Add(46986414, L.MonsterZone, 1);
        var blue = f.Add(89631139, L.MonsterZone, 1);
        if (unsafeOnly)
            typeof(ClientCard).GetProperty("Attack").SetValue(blue, 4000);
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = life;
        boss.ActionIndex[1] = 4;
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(boss);
        var action = f.ai.OnSelectBattleCmd(battle);
        Assert(action.Action == BattlePhaseAction.BattleAction.Attack && action.Index == 4,
            "Murakumo can attack a face-up defender at " + life + " LP");
        var offered = limited ? new[] { blue } : new[] { blue, dark };
        var chosen = f.ai.OnSelectCard(offered, 1, 1, HintMsg.AttackTarget, true);
        if (unsafeOnly)
            Assert(chosen.Count == 0, "cancel after losing the lethal target when the only legal defender wins");
        else if (limited)
            Assert(chosen.Single() == blue, "recheck the server's actual defenders when Dark Magician is absent");
        else
            Assert(chosen.Single() == (magician ? dark : blue), "choose " + (magician ? "Dark Magician for lethal" :
                "Blue-Eyes for the larger trade") + " at " + life + " LP");
        if (prayer)
            Assert(!f.ai.Executor.OnSelectBattleDirectAttack(boss, true),
                "a Prayers revival can deal lethal through a monster but cannot attack directly");
    }

    private static void RecheckDamage()
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        var boss = f.Add(Murakumo, L.MonsterZone);
        var blue = f.Add(89631139, L.MonsterZone, 1);
        var dark = f.Add(46986414, L.MonsterZone, 1);
        var smaller = f.Add(Saji, L.MonsterZone, 1);
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = 600;
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(boss);
        Assert(f.ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.Attack,
            "choose a live natural lethal with multiple defenders");
        var chosen = f.ai.OnSelectCard(new[] { blue, dark }, 1, 1, HintMsg.AttackTarget, true);
        Assert(chosen.Single() == dark && !chosen.Contains(smaller),
            "preserve lethal when only Blue-Eyes and Dark Magician are offered");
    }

    private static OgdoadicChecks LoneNauya()
    {
        var f = new OgdoadicChecks();
        var card = f.Add(Nauya, L.Hand);
        card.ActionIndex[0] = 7;
        var menu = f.Menu();
        menu.SummonableCards.Add(card);
        Offer(menu, card, 2, Nauya * 16);
        return f;
    }

    private static object InterruptTree(OgdoadicChecks f, bool cancelled)
    {
        var model = typeof(OgdoadicExecutor);
        var cap = (int)model.GetField("BudgetMs", Flags).GetRawConstantValue();
        var state = model.GetMethod("Capture", Flags).Invoke(f.ai.Executor, new object[] { f.duel.MainPhase });
        var search = model.GetMethod("Search", Flags);
        var expired = Stopwatch.StartNew();
        if (!cancelled)
            Thread.Sleep(cap + 1);
        object outcome = search.Invoke(null, new object[] { state, expired, new CancellationToken(cancelled) });
        // Feed the real cutoff result back to its original menu. A second search here
        // would hide a no-action decision accepted just inside the scheduling reserve.
        model.GetField("_menu", Flags).SetValue(f.ai.Executor, f.duel.MainPhase);
        model.GetField("_decision", Flags).SetValue(f.ai.Executor, outcome);
        return outcome;
    }

    private static void ExpiredTree(bool cancelled)
    {
        var f = LoneNauya();
        object outcome = InterruptTree(f, cancelled);
        Assert(!f.ai.HaveSelectedCards() && f.Bot.Hand.Single().Id == Nauya,
            "search cutoffs leave live state untouched");
        var action = f.ai.OnSelectIdleCmd(f.duel.MainPhase);
        Assert(action.Action == A.Summon && action.Index == 7, cancelled
            ? "a cancelled tree cannot veto the offered Nauya summon"
            : "an expired tree cannot veto the offered Nauya summon");
        Assert(outcome == null, "an interrupted tree without a settled action releases tactical fallback");
    }

    private static void BlockedNauya(bool cancel, bool closeToCutoff)
    {
        var f = LoneNauya();
        var model = typeof(OgdoadicExecutor);
        var gate = (SemaphoreSlim)model.GetField("SearchSlots", Flags).GetValue(null);
        var request = model.GetField("_request", Flags);
        int cap = (int)model.GetField("BudgetMs", Flags).GetRawConstantValue();
        int held = 0;
        Exception error = null;
        MainPhaseAction action = null;
        var worker = new Thread(() =>
        {
            try { action = f.ai.OnSelectIdleCmd(f.duel.MainPhase); }
            catch (Exception ex) { error = ex; }
        });
        worker.IsBackground = true;
        try
        {
            while (gate.Wait(0)) held++;
            worker.Start();
            Assert(SpinWait.SpinUntil(() => request.GetValue(f.ai.Executor) != null, cap + 300),
                "the live idle dispatcher entered the search queue");
            if (cancel)
            {
                var active = (CancellationTokenSource)request.GetValue(f.ai.Executor);
                active.Cancel();
            }
            if (closeToCutoff)
            {
                Thread.Sleep(Math.Max(0, cap - 17));
                gate.Release();
                held--;
            }
            Assert(worker.Join(cap + 500) && error == null && request.GetValue(f.ai.Executor) == null,
                "the blocked dispatcher returns and retires its search");
            string reason = cancel ? "cancellation" : closeToCutoff ? "a late slot" : "queue timeout";
            Assert(action != null && action.Action == A.Summon && action.Index == 7,
                "lone Nauya still takes its offered Normal Summon after " + reason);
            Assert(!f.ai.HaveSelectedCards() && f.Bot.Hand.Single().Id == Nauya,
                "fallback leaves no invented cards or stale selections");
        }
        finally
        {
            if (held > 0) gate.Release(held);
        }
    }

    private static void FreePrayersAfterAron(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 6;
        f.duel.Phase = branch == "main" ? DuelPhase.Main1 : DuelPhase.Main2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = branch == "unsafe" ? 800 : branch == "exact" ? 801 : 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 200;
        for (int i = 0; i < 2; ++i)
        {
            f.Add(0, L.Hand, 1);
            enemy.Banished.Add(Card(6351147, L.Removed, 1));
            f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        }
        f.Add(30748475, L.Grave, 1);
        f.Add(2347656, L.Grave, 1);
        var lady = Card(81497285, L.MonsterZone, 1);
        f.duel.AddCard(L.MonsterZone, lady, 1, 4, (int)CardPosition.FaceUpDefence, lady.Id);
        foreach (int id in new[] { Habakiri, Habakiri, Nunu, Zohah, 14558127 }) f.Add(id, L.Hand);
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, King, Aramasa, Spider, Nauya,
            Lizardose, 23434538, Ritual, Prayers, 14558127, King, Nunu, Habakiri, Masquerena, Nunu, Nauya, Purification })
        {
            if (branch == "search" && id == Saji || branch == "trap" && id == Purification) continue;
            if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
            else f.Add(id, L.Grave);
        }
        var prayer = f.Bot.SpellZone[2] = f.Add(Prayers, L.SpellZone);
        prayer.Sequence = 2;
        prayer.Position = (int)CardPosition.FaceDown;
        var boss = f.Add(Murakumo, L.MonsterZone);
        f.Add(Keurse, L.MonsterZone);
        var futsu = f.Add(Futsu, L.MonsterZone);
        var sword = f.Add(NightSword, L.MonsterZone);
        f.Add(Aramasa, L.MonsterZone);
        var aron = f.Add(Aron, L.Grave);
        futsu.Position = sword.Position = (int)CardPosition.FaceDownDefence;
        if (branch != "improper") typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(f.Bot.Graveyard.First(c => c.Id == Habakiri), 1);
        f.Chain(aron);
        f.Move(futsu, L.Grave);
        f.Move(sword, L.Grave);
        futsu.Position = sword.Position = (int)CardPosition.FaceUp;
        f.duel.SolvingChainIndex = 1;
        f.Move(aron, L.MonsterZone, 2);
        f.Solve(1);
        f.duel.LastSummonedCards.Add(aron);
        if (branch == "full") f.Move(f.Bot.Hand.First(c => c.Id == Nunu), L.MonsterZone, 3);
        if (branch == "lock") enemy.SpellZone[5] = Card(47355498, L.SpellZone, 1);
        string label = ", " + branch + ", reversed " + reverse;
        int choice = f.ai.OnSelectChain(new[] { prayer }, new[] { Prayers * 16 }, new[] { false }, 32896);
        if (branch == "unsafe" || branch == "full" || branch == "improper" || branch == "lock")
        {
            Assert(choice == -1 && !f.ai.HaveSelectedCards(), "skip Prayers without a legal affordable ritual revival" + label);
            return;
        }
        Assert(choice == 0, "activate set Prayers after Aron's revival" + label);
        prayer.Position = (int)CardPosition.FaceUp;
        if (branch != "early") f.Chain(prayer);
        bool pay = f.ai.OnSelectYesNo(Prayers * 16 + 1);
        if (branch == "search" || branch == "trap" || branch == "main")
        {
            Assert(pay, "keep the existing Prayers tribute outside the exhausted Main 2 search" + label);
            var costs = f.Bot.Hand.Where(c => c.Id != 14558127).Concat(f.Bot.GetFaceupMonsters()).ToList();
            if (reverse) costs.Reverse();
            Assert(f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single().Id == Habakiri,
                "pay with an offered spent Habakiri" + label);
            return;
        }
        Assert(!pay && !f.ai.HaveSelectedCards(), "revive Futsu without spending a hand Habakiri" + label);
        if (branch == "early") f.Chain(prayer);
        if (branch == "negated")
        {
            f.Solve(1, true);
            Assert(futsu.Location == L.Grave && !f.ai.HaveSelectedCards(), "negation leaves no queued Prayers target");
            return;
        }
        Assert(f.Bot.Deck.Count == 10 && !f.Bot.HasInDeck(Habakiri, Futsu, Murakumo, Aramasa, Saji, Kusanagi,
            Prayers, Ritual, Purification), "neither Prayers nor a Habakiri tribute can search" + label);
        // No search or optional damage prompt. The summon prompt follows damage.
        f.duel.SolvingChainIndex = 1;
        f.Bot.LifePoints -= 800;
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4), "take the revival after paying 800 once" + label);
        var offers = new[] { Futsu, Habakiri, Aramasa, Kusanagi, Saji }
            .Select(id => f.Bot.Graveyard.First(c => c.Id == id)).ToList();
        if (reverse) offers.Reverse();
        Assert(f.ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single() == futsu,
            "revive the properly summoned Futsu from the offered grave cards" + label);
        futsu.Position = (int)CardPosition.FaceUpAttack;
        f.Move(futsu, L.MonsterZone, 3);
        f.Solve(1);
        f.Move(prayer, L.Grave);
        Assert(f.Bot.Hand.Count(c => c.Id == Habakiri) == 2 && !f.ai.HaveSelectedCards()
            && !f.ai.Executor.OnSelectBattleDirectAttack(futsu, true) && f.ai.Executor.OnSelectBattleDirectAttack(boss, true),
            "keep both Habakiri and restrict only the revived Futsu" + label);
    }

    private static void LilyAfterAron(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        if (branch != "reveal")
        {
            f.Chain(Card(Habakiri, L.Hand));
            f.Solve(1);
        }
        f.duel.Turn = 6;
        f.duel.Phase = branch == "main" ? DuelPhase.Main1 : DuelPhase.Main2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 6400;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 200;
        for (int i = 0; i < 2; ++i)
        {
            f.Add(0, L.Hand, 1);
            enemy.Banished.Add(Card(6351147, L.Removed, 1));
            f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        }
        enemy.Banished.Add(Card(81497285, L.Removed, 1));
        f.Add(30748475, L.Grave, 1);
        f.Add(2347656, L.Grave, 1);
        f.Add(Habakiri, L.Hand);
        f.Add(Habakiri, L.Hand);
        var lily = f.Add(Lily, L.Hand);
        f.Add(Zohah, L.Hand);
        f.Add(14558127, L.Hand);
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, King, Aramasa, Spider, Nauya, Lizardose,
            23434538, Ritual, Prayers, 14558127, King, Habakiri, Masquerena, Nunu, Purification, Prayers,
            Nauya, Keurse, King, Aramasa, Nauya, NightSword })
        {
            if (id == Ritual && branch == "live" && f.Bot.Graveyard.Any(c => c.Id == Ritual)) continue;
            if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
            else f.Add(id, L.Grave);
        }
        var saji = f.Bot.Graveyard.First(c => c.Id == Saji);
        var kusa = f.Bot.Graveyard.First(c => c.Id == Kusanagi);
        foreach (var card in f.Bot.Graveyard.Where(c => c.IsCode(Habakiri, King, Lizardose)))
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(card, 1);
        f.Add(Murakumo, L.MonsterZone);
        f.Add(Futsu, L.MonsterZone);
        f.Add(Aron, L.MonsterZone);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == Knight), L.MonsterZone, 5);
        var nunu = f.Add(Nunu, L.Grave);
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        nunu.Position = (int)CardPosition.FaceUpDefence;
        f.Move(nunu, L.MonsterZone, 4);
        f.Solve(1);
        if (branch == "spent")
        {
            f.Chain(kusa);
            f.Solve(1, true);
        }
        if (branch == "held") f.Move(f.Bot.Graveyard.First(c => c.Id == Ritual), L.Hand);
        if (branch == "droll") f.Resolve(94145021);
        string label = ", " + branch + ", reversed " + reverse;
        if (branch == "plan")
        {
            var menu = f.Menu();
            foreach (int id in new[] { 8602351, Lizardose })
            {
                var extra = f.Bot.ExtraDeck.First(c => c.Id == id);
                extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(extra);
            }
            menu.SpellSetableCards.Add(lily);
            Offer(menu, lily, 0);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 0, "activate Lily after Aron's two releases" + label);
        }
        f.Move(lily, L.SpellZone, 2);
        f.Chain(lily, description: 0);
        if (branch == "absent")
        {
            f.Chain(Card(24508238, L.Hand, 1));
            f.duel.SolvingChainIndex = 2;
            f.Move(kusa, L.Removed);
            f.Solve(2);
        }
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu) == Nunu, "mill the only offered Reptile" + label);
        f.Add(Nunu, L.Grave);
        Assert(f.ai.OnSelectYesNo(Lily * 16), "accept the five-name revival" + label);
        var offers = f.Bot.Graveyard.Reverse().Where(c => c.HasRace(CardRace.Reptile)).ToList();
        if (branch == "plan")
            Assert(f.Bot.Deck.Count == 8 && offers.Count == 16 && offers[14] == kusa && offers[15] == saji,
                "match the observed Lily revival candidates" + label);
        if (reverse) offers.Reverse();
        var chosen = f.ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
        bool retrieve = branch == "plan" || branch == "fallback" || branch == "droll" || branch == "crow";
        int expected = retrieve ? Kusanagi : branch == "reveal" ? Aramasa : Saji;
        Assert(chosen.Id == expected, "revive Kusanagi over Saji only for a live grave recovery" + label);
        if (!retrieve) return;
        f.Move(chosen, L.MonsterZone, 3);
        f.Solve(1);
        f.Move(lily, L.Grave);
        Assert(f.Accept(kusa), "activate the recovered Kusanagi on summon" + label);
        f.Chain(kusa);
        var targets = f.Bot.Graveyard.Reverse().Where(c => c.IsCode(Prayers, Saji, Ritual, Aramasa, Habakiri, Purification)).ToList();
        if (reverse) targets.Reverse();
        var spell = f.ai.OnSelectCard(targets, 1, 1, HintMsg.AddToHand, false).Single();
        Assert(spell.Id == Ritual, "target an offered Ritual in the graveyard" + label);
        f.duel.CurrentChainInfo[0].Targets.Add(spell);
        f.duel.ChainTargets.Add(spell);
        if (branch == "crow")
        {
            f.Chain(Card(24508238, L.Hand, 1));
            f.duel.SolvingChainIndex = 2;
            f.Move(spell, L.Removed);
            f.Solve(2);
        }
        else
        {
            f.duel.SolvingChainIndex = 1;
            f.Move(spell, L.Hand);
        }
        f.Solve(1);
        Assert(f.Bot.Hand.Contains(spell) == (branch != "crow") && !f.ai.HaveSelectedCards(),
            "honor the actual Ritual recovery after the response window" + label);
    }

    private static void FutsuAfterTyphon(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 7;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 6400;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 200;
        f.Add(0, L.Hand, 1);
        foreach (int id in new[] { 30748475, 2347656, 14558127 }) f.Add(id, L.Grave, 1);
        for (int i = 0; i < 2; ++i)
        {
            f.Add(Habakiri, L.Hand);
            f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        }
        f.Add(Zohah, L.Hand);
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, King, Aramasa, Spider, Nauya,
            Lizardose, 23434538, Ritual, Prayers, 14558127, King, Habakiri, Masquerena, Nunu, Purification,
            Keurse, NightSword, Prayers, Nauya, Nauya, King, Aramasa, 14558127 })
        {
            if (branch == "live" && id == Purification) continue;
            if (Extra.Contains(id)) f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
            else f.Add(id, L.Grave);
        }
        var boss = f.Add(Murakumo, L.MonsterZone);
        f.Add(Nunu, L.MonsterZone).Position = (int)CardPosition.FaceUpDefence;
        var aron = f.Add(Aron, L.MonsterZone);
        var futsu = f.Add(Futsu, L.MonsterZone);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == Knight), L.MonsterZone, 5);
        var kusa = f.Bot.Graveyard.First(c => c.Id == Kusanagi);
        if (branch == "boss") f.Move(boss, L.Grave);
        if (branch == "aron") f.Move(aron, L.Grave);
        if (branch == "absent") f.Move(kusa, L.Removed);
        if (branch == "spent")
        {
            f.Chain(kusa);
            f.Solve(1, true);
        }
        foreach (var card in f.Bot.Graveyard.Where(c => c.IsCode(Habakiri, King, Lizardose, Murakumo)))
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(card, 1);
        var typhon = Card(93039339, L.MonsterZone, 1);
        typhon.RawOverlays.Add(1225009);
        f.duel.AddCard(L.MonsterZone, typhon, 1, 4, typhon.Position, typhon.Id);
        f.duel.LastSummonPlayer = 1;
        f.duel.LastSummonedCards.Add(typhon);
        string label = ", " + branch + ", reversed " + reverse;
        Assert(f.Accept(futsu), "offer Futsu on the opposing summon" + label);
        if (branch != "early") f.Chain(futsu);
        var offers = f.Bot.Graveyard.Reverse().Where(c => c.HasRace(CardRace.Reptile)).ToList();
        if (branch == "recover")
            Assert(offers.Count == 15 && offers[13] == kusa && offers[14].Id == Saji, "match Futsu's grave offer" + label);
        if (reverse) offers.Reverse();
        var chosen = f.ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
        bool recover = branch == "recover" || branch == "early" || branch == "negated";
        int expected = recover ? Kusanagi : branch == "boss" ? Murakumo : branch == "aron" ? Aron : Saji;
        Assert(chosen.Id == expected, "Futsu chooses live Kusanagi over exhausted Saji" + label);
        if (!recover) return;
        if (branch == "early") f.Chain(futsu);
        f.duel.CurrentChainInfo[0].Targets.Add(chosen);
        f.duel.ChainTargets.Add(chosen);
        if (branch == "negated")
        {
            f.Solve(1, true);
            Assert(kusa.Location == L.Grave && !f.ai.HaveSelectedCards(), "a negated Futsu queues no recovery");
            return;
        }
        f.duel.SolvingChainIndex = 1;
        f.Move(kusa, L.MonsterZone, 4);
        f.Solve(1);
        Assert(f.Accept(kusa), "activate Kusanagi after the Futsu revival" + label);
        f.Chain(kusa);
        var targets = f.Bot.Graveyard.Reverse().Where(c => c.IsCode(Prayers, Saji, Ritual, Aramasa, Habakiri, Purification)).ToList();
        if (reverse) targets.Reverse();
        var spell = f.ai.OnSelectCard(targets, 1, 1, HintMsg.AddToHand, false).Single();
        Assert(spell.Id == Ritual, "recover an offered Ritual after Futsu" + label);
        f.duel.CurrentChainInfo[0].Targets.Add(spell);
        f.duel.SolvingChainIndex = 1;
        f.Move(spell, L.Hand);
        f.Solve(1);
        Assert(f.Bot.Hand.Contains(spell) && !f.ai.HaveSelectedCards(), "finish the grave recovery without a queued target" + label);
    }

    private static void PaidPrayers(int life)
    {
        var f = new OgdoadicChecks();
        f.Bot.LifePoints = life;
        var saji = f.Add(Saji, L.MonsterZone);
        var aron = f.Add(Aron, L.Hand);
        var prayer = f.Add(Prayers, L.Hand);
        Assert(f.Accept(prayer) && f.ai.OnSelectYesNo(Prayers * 16 + 1),
            "activate both Prayers modes at " + life + " LP");
        Assert(f.Pick(HintMsg.Release, saji, aron) == Aron, "Prayers tributes the spare Reptile");
        f.Move(aron, L.Grave);
        f.Chain(prayer);
        f.duel.SolvingChainIndex = 1;
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 2), "search before the optional Prayers damage");
        Assert(f.DeckPick(HintMsg.AddToHand, Habakiri, Aramasa) == Aramasa,
            "Prayers obtains a legal summon before the damage prompt");
        var aramasa = f.Add(Aramasa, L.Hand);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 3), "take the survivable 800 damage at " + life + " LP");
        f.Bot.LifePoints -= 800;
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4),
            "Prayers has already dealt damage at " + f.Bot.LifePoints + " LP");
        Assert(f.Pick(HintMsg.SpSummon, aramasa) == Aramasa,
            "accept the offered Aramasa after paying exactly once");
        f.Move(aramasa, L.MonsterZone, 1);
        f.Solve(1);
        Assert(!f.ai.Executor.OnSelectBattleDirectAttack(aramasa, true),
            "the resolved Prayers summon retains its direct-attack restriction");
    }

    private static void PrayersAccess(int floodgate, bool proper)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.Bot.LifePoints = 801;
        f.Add(Nauya, L.MonsterZone, 1);
        var boss = f.Add(Murakumo, L.Grave);
        if (proper)
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        if (floodgate != 0)
        {
            int zone = floodgate == 47355498 ? 5 : 0;
            f.duel.Fields[1].SpellZone[zone] = Card(floodgate, L.SpellZone, 1);
        }
        var prayer = Card(Prayers, L.SpellZone);
        bool live = proper && floodgate == 0;
        Assert(f.Accept(prayer) == live, "revival needs a properly summoned ritual and an accessible graveyard");
        if (live)
        {
            f.Chain(prayer);
            f.duel.SolvingChainIndex = 1;
            Assert(!f.ai.OnSelectYesNo(Prayers * 16 + 2), "skip the search for an exclusive revival");
            f.Bot.LifePoints -= 800;
            Assert(f.ai.OnSelectYesNo(Prayers * 16 + 4), "revive the proper ritual at one remaining LP");
            Assert(f.Pick(HintMsg.SpSummon, boss) == Murakumo, "revive the offered Murakumo");
            return;
        }
        // A newly resolved lock after a tribute and search can strand the only
        // summonable card in the graveyard while the damage prompt remains legal.
        f.Chain(prayer);
        f.duel.SolvingChainIndex = 1;
        Assert(!f.ai.OnSelectYesNo(Prayers * 16 + 3), "do not pay for an inaccessible revival");
        f.Add(Aramasa, L.Hand);
        Assert(f.ai.OnSelectYesNo(Prayers * 16 + 3), "a legal hand summon bypasses a graveyard restriction");
    }

    private static void OptionalWipe(int life, bool prayer)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.duel.Fields[1].LifePoints = life;
        f.Menu().CanBattlePhase = true;
        f.Add(46986414, L.MonsterZone, 1);
        var boss = f.Add(Murakumo, prayer ? L.Grave : L.MonsterZone);
        if (prayer)
        {
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
            f.Chain(Card(Prayers, L.SpellZone));
            f.duel.SolvingChainIndex = 1;
            f.Move(boss, L.MonsterZone);
            f.Solve(1);
        }
        bool clear = !prayer || life > 700;
        Assert(f.Accept(boss) == clear, clear
            ? "keep Murakumo's optional wipe when it does not remove a unique lethal target"
            : "keep the only lethal target when Prayers prevents direct damage");
    }

    private static void NegatedReveal()
    {
        var f = new OgdoadicChecks();
        var first = f.Add(Habakiri, L.Hand);
        var other = f.Add(Habakiri, L.Hand);
        var menu = f.Menu();
        Offer(menu, first, 3, Habakiri * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 3, "take a legal Habakiri reveal");
        f.Chain(first);
        f.Chain(f.Add(14558127, L.Grave, 1));
        f.Solve(2);
        f.Solve(1, true);
        Assert(!f.Accept(other) && !f.ai.HaveSelectedCards(), "another copy cannot retry a negated once-per-duel reveal");
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        Assert(!f.Accept(other), "the negated reveal remains spent across turns");
        f.duel.Turn = 1;
        f.ai.OnNewTurn();
        Assert(f.Accept(other), "a new duel makes the reveal available again");
    }

    // Apply Aron's tribute to a fresh copy of the observed field. Inspect
    // the predicted destination without moving the real offered instance.
    private void CheckRedirect(ClientCard card, bool banish, string label)
    {
        var model = typeof(OgdoadicExecutor);
        var position = model.GetMethod("Capture", Flags).Invoke(ai.Executor, new object[] { null });
        model.GetMethod("Leave", Flags).Invoke(null, new object[] { position, card.Sequence, true, false, false });
        var grave = (List<int>)position.GetType().GetField("Grave", Flags).GetValue(position);
        var removed = (List<int>)position.GetType().GetField("Banished", Flags).GetValue(position);
        Assert(grave.Contains(card.Id) == !banish && removed.Contains(card.Id) == banish
            && Bot.MonsterZone[card.Sequence] == card, "project the tribute destination of " + card.Id + label);
    }

    private static void RedirectAfterSet(int id, string branch)
    {
        var f = new OgdoadicChecks();
        var revived = f.Add(id, L.Grave);
        var partner = f.Add(id == Nunu ? Nauya : Murakumo, L.MonsterZone);
        bool keurse = branch == "Keurse";
        var source = keurse ? f.Add(Keurse, L.MonsterZone) : revived;
        f.Chain(source, keurse || id == Nunu ? 1 : 0);
        if (keurse) f.duel.CurrentChainInfo[0].Targets.Add(revived);
        f.duel.SolvingChainIndex = 1;
        f.Move(revived, L.MonsterZone, 2);
        f.Solve(1);
        string label = ", " + branch;
        f.CheckRedirect(revived, true, " before the position change" + label);
        bool lockNunu = id == Nunu && !keurse;
        Assert(f.CanProject(Masquerena, L.Extra) == !lockNunu,
            "only Nunu's own revival imposes the Reptile limit" + label);
        bool echidna = branch == "Echidna";
        if (echidna)
        {
            f.Add(14558127, L.MonsterZone, 1);
            var link = f.Bot.ExtraDeck.First(c => c.Id == 8602351);
            f.Move(link, L.MonsterZone, 5);
            f.Chain(link, 1);
            f.Solve(1);
        }
        var changed = branch == "ally" ? partner : revived;
        bool set = branch != "defense" && branch != "unchanged";
        if (branch != "unchanged")
        {
            int before = changed.Position;
            changed.Position = (int)(set ? CardPosition.FaceDownDefence : CardPosition.FaceUpDefence);
            f.ai.OnPosChange(changed, before, changed.Position);
        }
        bool reset = set && changed == revived;
        f.CheckRedirect(revived, !reset, " after the position change" + label);
        if (id == NightSword && branch == "Daruma")
        {
            int before = partner.Position;
            partner.Position = (int)CardPosition.FaceDownDefence;
            f.ai.OnPosChange(partner, before, partner.Position);
            f.duel.Turn = 3;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
            var aron = f.Add(Aron, L.Grave);
            var menu = f.Menu();
            Offer(menu, aron, 6, Aron * 16);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 6, "revive Aron using the two set monsters");
            var cost = f.ai.OnSelectCard(new[] { revived, partner }, 2, 2, HintMsg.Release, false);
            Assert(cost.Contains(revived) && cost.Contains(partner), "release set Night Sword and Murakumo for Aron");
            f.CheckRedirect(revived, false, " while still set on the following turn");
            return;
        }
        if (set)
        {
            int before = changed.Position;
            changed.Position = (int)CardPosition.FaceUpAttack;
            f.ai.OnPosChange(changed, before, changed.Position);
        }
        f.CheckRedirect(revived, !reset, " after reassessing the visible field" + label);
        Assert(f.CanProject(King, L.Extra) && f.CanProject(Masquerena, L.Extra) == (!echidna && (!lockNunu || reset)),
            "separate Nunu's restriction from the resolved Echidna search" + label);
        if (echidna)
        {
            f.duel.Turn = 3;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
            Assert(f.CanProject(Masquerena, L.Extra), "only Echidna's turn restriction remained after Nunu was set");
        }
    }

    private static void NunuRestriction()
    {
        var f = new OgdoadicChecks();
        var nunu = f.Add(Nunu, L.Grave);
        var nauya = f.Add(Nauya, L.MonsterZone);
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nunu, L.MonsterZone, 1);
        f.Solve(1);
        Assert(f.CanProject(King, L.Extra) && !f.CanProject(Masquerena, L.Extra),
            "Nunu's self-revival permits King but blocks a non-Reptile Link");
        f.duel.RemoveCard(L.MonsterZone, nunu, 0, nunu.Sequence);
        f.duel.RemoveCard(L.MonsterZone, nauya, 0, nauya.Sequence);
        nunu.Location = nauya.Location = L.Overlay;
        f.ai.OnMove(nunu, 0, (int)L.MonsterZone, 0, (int)L.Overlay);
        f.ai.OnMove(nauya, 0, (int)L.MonsterZone, 0, (int)L.Overlay);
        var king = f.Add(King, L.MonsterZone);
        king.RawOverlays.Add(Nunu);
        king.RawOverlays.Add(Nauya);
        f.Bot.ExtraDeck.Remove(f.Bot.ExtraDeck.First(c => c.Id == King));
        Assert(f.CanProject(Masquerena, L.Extra), "Nunu beneath King no longer restricts the next Link Summon");
        f = new OgdoadicChecks();
        nunu = f.Add(Nunu, L.Grave);
        f.Chain(nunu, 1);
        f.Solve(1, true);
        Assert(f.CanProject(Masquerena, L.Extra), "negated Nunu does not impose a field restriction");
    }

    private static void OccupiedZones()
    {
        var f = new OgdoadicChecks();
        f.Add(Keurse, L.Grave);
        f.Add(Nauya, L.Grave);
        foreach (int id in new[] { Nunu, Zohah, NightSword, Aramasa, Saji })
            f.Add(id, L.MonsterZone);
        Assert(!f.CanProject(Nauya, L.Grave) && f.CanProject(Keurse, L.Grave, true),
            "Keurse can release a main-zone body where a free revival would overflow");
        f.Add(42009836, L.MonsterZone, 1);
        Assert(!f.CanProject(Keurse, L.Grave, true), "making room cannot bypass Fossil Dyna");
        f = new OgdoadicChecks();
        var valley = f.Add(47355498, L.Hand, 1);
        f.duel.RemoveCard(L.Hand, valley, 1, valley.Sequence);
        f.duel.AddCard(L.SpellZone, valley, 1, 5, valley.Position, valley.Id);
        Assert(!f.CanProject(Keurse, L.Grave, true), "Necrovalley prevents a projected graveyard revival");
        f = new OgdoadicChecks();
        f.Add(94977269, L.MonsterZone, 1);
        Assert(f.CanProject(Nunu, L.Grave), "Winda allows the first revival");
        var nunu = f.Add(Nunu, L.MonsterZone);
        f.duel.SummoningCards.Add(nunu);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        Assert(!f.CanProject(Keurse, L.Grave, true), "Keurse cannot bypass Winda by releasing the first summon");
    }

    private static void RitualAndKeurse()
    {
        var f = new OgdoadicChecks();
        var ritual = f.Add(Ritual, L.Hand);
        var keurse = f.Add(Keurse, L.Hand);
        var menu = f.Menu();
        Offer(menu, ritual, 3);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 3, "the held Keurse enables Ritual from deck");
        f.Move(ritual, L.SpellZone);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Habakiri, Futsu, Murakumo) == Murakumo,
            "Ritual chooses Murakumo to recover after tribute");
        Assert(f.Pick(HintMsg.Release, keurse) == Keurse, "use the Level 8 Keurse as the single material");
        f.Move(keurse, L.Grave);
        var murakumo = f.Add(Murakumo, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(murakumo, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        menu = f.Menu();
        Offer(menu, keurse, 6, Keurse * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 6,
            "Keurse can release the properly summoned ritual even without a Nauya revival target");
        Assert(f.Pick(HintMsg.Release, murakumo) == Murakumo, "release Murakumo to trigger its recovery");
        f.Move(murakumo, L.Grave);
        f.Chain(keurse);
        f.duel.SolvingChainIndex = 1;
        f.Move(keurse, L.MonsterZone);
        f.Solve(1);
        Assert(f.Accept(murakumo, 2), "take the tributed Murakumo trigger");
        f.Chain(murakumo, 2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers, Purification) == Prayers,
            "recover Prayers for follow-up");
        Assert(f.ai.OnSelectYesNo(Murakumo * 16 + 4), "return the properly summoned Murakumo");
        f.Solve(1);
    }

    private static void KnightWipe(int effect, bool allies, bool enemy)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        var first = f.Add(Murakumo, L.MonsterZone);
        var second = sp;
        if (allies)
        {
            f.Add(Aron, L.MonsterZone);
            second = f.Add(Futsu, L.MonsterZone);
        }
        var threat = effect == Murakumo ? f.Add(Murakumo, L.MonsterZone, 1) : Card(effect, L.SpellZone, 1);
        if (enemy && effect != Murakumo)
            f.Add(46986414, L.MonsterZone, 1);
        f.Chain(threat);
        string label = " against " + effect + ", extra allies " + allies + ", opposing body " + enemy;
        Assert(f.Accept(sp, 1), "S:P responds to untargeted removal" + label);
        // The script asks for one friendly target, then any other eligible
        // face-up monster. The second offer can include friendly cards only.
        var mine = f.Bot.GetFaceupMonsters().ToList();
        var selected = f.ai.OnSelectCard(mine, 1, 1, HintMsg.Remove, false).Single();
        Assert(selected == first, "S:P saves Murakumo first" + label);
        var remaining = f.duel.Fields[1].GetFaceupMonsters().Concat(mine.Where(c => c != selected)).ToArray();
        var next = f.ai.OnSelectCard(remaining, 1, 1, HintMsg.Remove, false).Single();
        Assert(next == second && next != selected, "S:P saves a distinct second ally" + label);
    }

    private static void KnightHold(bool token, bool wipe)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        if (token)
            f.Add(Token, L.MonsterZone);
        else if (wipe)
            f.Add(46986414, L.MonsterZone, 1);
        else
            f.Add(Murakumo, L.MonsterZone);
        f.Chain(Card(wipe ? 53129443 : 55144522, L.SpellZone, 1));
        Assert(!f.Accept(sp, 1) && !f.ai.HaveSelectedCards(), "S:P avoids a wasted temporary pair, token " +
            token + ", wipe " + wipe);
    }

    private static void KnightCombat(int life)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = life;
        f.Menu().CanBattlePhase = true;
        var boss = f.Add(Murakumo, L.MonsterZone);
        var sp = f.Add(Knight, L.MonsterZone);
        var target = f.Add(28279543, L.MonsterZone, 1);
        f.duel.LastSummonedCards.Add(sp);
        bool remove = life > boss.Attack - target.Attack;
        Assert(f.Accept(sp) == remove, "S:P on-Link effect respects Murakumo's damage threshold at " + life);
        if (remove)
            Assert(f.Pick(HintMsg.Remove, sp, target) == target.Id, "S:P removes the offered defender above lethal range");
    }

    private static void KnightLock(bool negated, int life)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = life;
        f.Menu().CanBattlePhase = true;
        var sp = f.Add(Knight, L.MonsterZone);
        f.Add(46986414, L.MonsterZone, 1);
        f.Chain(sp);
        f.Solve(1, negated);
        var boss = f.Add(Murakumo, L.MonsterZone);
        f.duel.LastSummonedCards.Add(boss);
        string label = " after S:P, negated " + negated + ", " + life + " LP";
        Assert(f.ai.Executor.OnSelectBattleDirectAttack(boss, true) == negated,
            "only resolved S:P prevents direct attacks" + label);
        Assert(f.Accept(boss) == (negated || life > 700), "Murakumo preserves a lethal battle target" + label);
    }

    private static void JointResponse(int count)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        for (int i = 0; i < count; ++i)
            f.duel.Fields[1].Hand.Add(Card(0, L.Hand, 1));
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Murakumo, L.MonsterZone);
        var other = f.Add(Futsu, L.MonsterZone);
        f.Add(Saji, L.MonsterZone);
        var prayers = f.Bot.SpellZone[0] = f.Add(Prayers, L.SpellZone);
        prayers.Position = (int)CardPosition.FaceDownDefence;
        f.Chain(Card(12580477, L.SpellZone, 1));
        var choice = f.ai.OnSelectChain(new[] { boss, prayers, sp },
            new[] { Murakumo * 16 + 1, Prayers * 16, Knight * 16 + 1 }, new[] { false, false, false });
        Assert(choice == (count == 0 ? 0 : 2), "select the best wipe response with opposing hand count " + count);
        if (count > 0)
        {
            f.Chain(sp, 1);
            Assert(f.Pick(HintMsg.Remove, sp, other, boss) == Murakumo, "combined wipe offer saves Murakumo");
            Assert(f.Pick(HintMsg.Remove, sp, other) == Futsu, "combined wipe offer saves Futsu second");
        }
    }

    private static void ChainedWipe(int effect)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var futsu = f.Add(Futsu, L.MonsterZone);
        var saji = f.Add(Saji, L.MonsterZone);
        var sp = f.Add(Knight, L.MonsterZone);
        f.Chain(Card(effect, L.SpellZone, 1));
        Assert(f.Accept(sp, 1), "S:P answers wipe " + effect + " with two allies");
        f.Chain(sp, 1);
        Assert(f.Pick(HintMsg.Remove, sp, saji, futsu) == Futsu, "S:P at chain link two saves Futsu against " + effect);
        Assert(f.Pick(HintMsg.Remove, sp, saji) == Saji, "the second S:P prompt saves Saji against " + effect);
    }

    private static void InterveningReply()
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Add(Futsu, L.MonsterZone);
        var sp = f.Add(Knight, L.MonsterZone);
        f.Chain(Card(12580477, L.SpellZone, 1));
        f.Chain(Card(67723438, L.SpellZone, 1));
        Assert(!f.Accept(sp, 1) && !f.ai.HaveSelectedCards(),
            "a response to Emergency Teleport does not reuse an earlier Raigeki selector");
    }

    private static void PurificationPriority(bool set, int handCount)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        for (int i = 0; i < handCount; ++i)
            f.duel.Fields[1].Hand.Add(Card(0, L.Hand, 1));
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Murakumo, L.MonsterZone);
        var king = f.Add(King, L.MonsterZone);
        var futsu = f.Add(Futsu, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        var trap = f.Add(Purification, set ? L.SpellZone : L.Grave);
        if (set)
        {
            f.Bot.SpellZone[0] = trap;
            trap.Position = (int)CardPosition.FaceDownDefence;
        }
        f.Chain(Card(12580477, L.SpellZone, 1));
        var choice = f.ai.OnSelectChain(new[] { trap, boss, sp },
            new[] { set ? 0 : Purification * 16 + 1, Murakumo * 16 + 1, Knight * 16 + 1 }, new[] { false, false, false });
        string label = " with Purification set " + set + " and opposing hand count " + handCount;
        Assert(choice == (set ? 0 : handCount == 0 ? 1 : 2),
            "prefer an actual negate or S:P over an exposed grave revival" + label);
        if (choice == 0)
            Assert(f.Pick(0, boss) == Murakumo, "only the Level 8 ritual can pay the set trap cost" + label);
        if (choice == 2)
        {
            f.Chain(sp, 1);
            Assert(f.Pick(HintMsg.Remove, king, sp, boss) == Murakumo, "S:P saves Murakumo before Raigeki");
            Assert(f.Pick(HintMsg.Remove, king, sp) == Knight, "S:P keeps its body over a spent King");
        }
    }

    private static void PurificationFallback(bool wipe)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var king = f.Add(King, L.MonsterZone);
        var futsu = f.Add(Futsu, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        var trap = f.Add(Purification, L.Grave);
        trap.Sequence = 1;
        f.Chain(Card(wipe ? 12580477 : 67723438, L.SpellZone, 1));
        int choice;
        if (wipe)
            choice = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        else
        {
            var boss = f.Add(Murakumo, L.MonsterZone);
            choice = f.ai.OnSelectChain(new[] { trap, boss },
                new[] { Purification * 16 + 1, Murakumo * 16 + 1 }, new[] { false, false });
        }
        Assert(choice == 0, "grave Purification remains available without a competing wipe response, wipe " + wipe);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, futsu) == Futsu, "grave Purification pays before targeting Futsu, wipe " + wipe);
        f.duel.SolvingChainIndex = 2;
        f.Move(futsu, L.MonsterZone, 2);
        Assert(f.Pick(HintMsg.Release, king) == King, "release the spare King after Futsu returns, wipe " + wipe);
    }

    private static void PurificationChained()
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].Hand.Add(Card(0, L.Hand, 1));
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Murakumo, L.MonsterZone);
        var king = f.Add(King, L.MonsterZone);
        var futsu = f.Add(Futsu, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        var trap = f.Add(Purification, L.Grave);
        trap.Sequence = 1;
        f.Chain(Card(12580477, L.SpellZone, 1));
        Assert(f.Accept(sp, 1), "S:P can cover the wipe");
        f.Chain(sp, 1);
        var first = f.ai.OnSelectCard(new[] { sp, king, boss }, 1, 1, HintMsg.Remove, false).Single();
        var second = f.ai.OnSelectCard(new[] { sp, king }, 1, 1, HintMsg.Remove, false).Single();
        Assert(first == boss && second == sp, "S:P marks Murakumo and itself");
        f.duel.ChainTargets.Add(first);
        f.duel.ChainTargets.Add(second);
        var choice = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        Assert(choice == -1, "hold grave Purification while Raigeki is pending beneath S:P");

        // Isolate chain cleanup on the same board without inferring resolution.
        f.End();
        f.duel.ChainTargets.Clear();
        Assert(f.Accept(trap, 1), "grave Purification is available again after chain cleanup");
    }

    // Draglubion cannot be targeted. Its effect can still offer S:P
    // because both of our monsters are legal temporary targets.
    private static void KnightAgainstDraglubion(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 4;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(sp, L.MonsterZone, 5);
        var boss = f.Add(Murakumo, L.MonsterZone);
        var dragon = f.Add(28400508, L.MonsterZone, 1);
        dragon.RawOverlays.Add(18294799);
        dragon.RawOverlays.Add(88774734);
        bool save = branch == "targeted";
        string label = ", " + branch + ", reversed " + reverse;
        ClientCard target = null;
        if (save)
        {
            var trap = f.duel.Fields[1].SpellZone[0] = Card(10045474, L.SpellZone, 1);
            f.Chain(trap);
            f.duel.CurrentChainInfo[0].Targets.Add(boss);
            f.duel.ChainTargets.Add(boss);
        }
        else
        {
            if (branch == "disabled")
            {
                typeof(ClientCard).GetProperty("Disabled").SetValue(dragon, 1);
                target = dragon;
            }
            if (branch == "partner")
                target = f.Add(72656408, L.MonsterZone, 1);
            f.Chain(dragon);
            dragon.RawOverlays.Remove(88774734);
            f.Add(88774734, L.Grave, 1);
        }
        var descriptions = new[] { Knight * 16 + 1 };
        int reply = f.ai.OnSelectChain(new[] { sp }, descriptions, new[] { false });
        if (branch == "alone")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "hold S:P against untargetable Draglubion" + label);
            f.duel.SolvingChainIndex = 1;
            target = f.Add(57314798, L.MonsterZone, 1);
            target.RawOverlays.Add(88177324);
            f.Solve(1);
            f.Chain(target);
            target.RawOverlays.Remove(88177324);
            f.Add(88177324, L.Grave, 1);
            reply = f.ai.OnSelectChain(new[] { sp }, descriptions, new[] { false });
        }
        Assert(reply == 0, "use the temporary banish when a target or rescue is available" + label);
        if (reverse) f.Chain(sp, 1);
        var allies = reverse ? new[] { boss, sp } : new[] { sp, boss };
        var first = f.ai.OnSelectCard(allies, 1, 1, HintMsg.Remove, false).Single();
        Assert(first == (save ? boss : sp), "choose the threatened ally or S:P first" + label);
        var offers = save ? new[] { sp } : reverse ? new[] { target, boss } : new[] { boss, target };
        var second = f.ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        Assert(second == (save ? sp : target), "use the offered second target and preserve Murakumo" + label);
    }

    private static void KnightLinkTargets(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.duel.Phase = DuelPhase.Main2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var boss = f.Add(Murakumo, L.Hand);
        f.Move(boss, L.MonsterZone, 2);
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(sp, L.MonsterZone, 5);
        f.duel.LastSummonedCards.Add(sp);
        var sets = new List<ClientCard>();
        for (int i = 1; i <= 3; ++i)
        {
            var set = f.duel.Fields[1].SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
            sets.Add(set);
        }
        // GameBehavior cancels the optional field-only prompt. Recreate
        // the full, mandatory on-Link offer, including our own graveyard.
        var offers = new List<ClientCard> { boss, sp };
        foreach (int id in new[] { Nauya, Masquerena, King, Aramasa, Kusanagi, Aramasa, Saji, Nunu,
            Prayers, Habakiri, Lily, Zohah, King, NightSword, Ritual, 24224830 })
            offers.Add(Card(id, L.Grave));
        if (branch != "unoffered") offers.AddRange(sets);
        var duster = f.Add(18144506, L.Grave, 1);
        var ash = f.Add(14558127, L.Grave, 1);
        offers.Add(ash);
        offers.Add(duster);
        if (branch == "Seventh") offers.Add(f.Add(7477101, L.Grave, 1));
        ClientCard live = null;
        if (branch == "Released") live = f.Add(38776201, L.Grave, 1);
        if (branch == "monster") live = f.Add(72656408, L.MonsterZone, 1);
        // Draglubion is public in the rescue variant but cannot be offered.
        if (branch == "rescue") f.Add(28400508, L.MonsterZone, 1);
        if (live != null) offers.Add(live);
        if (reverse) offers.Reverse();
        string label = ", " + branch + ", reversed " + reverse;
        Assert(f.Accept(sp), "take the on-Link offer in Main 2" + label);
        f.Chain(sp);
        var selected = f.ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        if (live != null)
            Assert(selected == live, "keep the offered live threat ahead of unknown sets" + label);
        else if (branch == "unoffered")
            Assert(selected == ash || selected == duster, "use an offered opposing grave card when sets are absent" + label);
        else
            Assert(sets.Contains(selected), "banish an offered set over spent Ash and Duster" + label);
        if (branch == "rescue")
        {
            f.duel.CurrentChainInfo[0].Targets.Add(selected);
            f.duel.ChainTargets.Add(selected);
            var trap = sets.First(c => c != selected);
            trap.SetId(10045474);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Chain(trap);
            f.duel.CurrentChainInfo[1].Targets.Add(boss);
            f.duel.ChainTargets.Add(boss);
            Assert(f.Accept(sp, 1), "respond separately to Impermanence targeting Murakumo" + label);
            f.Chain(sp, 1);
            Assert(f.Pick(HintMsg.Remove, sp, boss) == Murakumo && f.Pick(HintMsg.Remove, sp) == Knight,
                "use two allies for the rescue without reusing the pending set target" + label);
        }
        Assert(!f.ai.HaveSelectedCards(), "no queued S:P target" + label);
    }

    // Schwarzschild summoned Galactic Spiral in Defense Position with
    // its effects disabled. Only Schwarzschild could attack S:P this turn.
    private static void KnightAgainstSchwarzschild(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 4;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 1700;
        var boss = f.Add(Murakumo, L.Hand);
        f.Move(boss, L.MonsterZone, 2);
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        sp.LastLocation = L.Extra;
        f.Move(sp, L.MonsterZone, 6);
        sp.IsSpecialSummoned = true;
        var defender = Card(branch == "live" ? 63767246 : 88774734, L.MonsterZone, 1);
        defender.Position = (int)(branch == "both" ? CardPosition.FaceUpAttack : CardPosition.FaceUpDefence);
        defender.LastLocation = branch == "live" ? L.Extra : L.Deck;
        defender.IsSpecialSummoned = true;
        if (branch == "live")
            defender.RawOverlays.Add(45710945);
        else
            typeof(ClientCard).GetProperty("Disabled").SetValue(defender, 1);
        f.duel.AddCard(L.MonsterZone, defender, 1, 1, defender.Position, defender.Id);
        var attacker = Card(18294799, L.MonsterZone, 1);
        attacker.LastLocation = L.Hand;
        attacker.IsSpecialSummoned = true;
        if (branch != "absent")
        {
            f.duel.AddCard(L.MonsterZone, attacker, 1, 2, attacker.Position, attacker.Id);
            f.duel.LastSummonedCards.Add(attacker);
        }
        f.duel.LastSummonPlayer = 1;
        if (branch != "live" && branch != "both") f.duel.LastSummonedCards.Add(defender);
        string label = ", " + branch + ", reversed " + reverse;
        if (branch == "temporary")
        {
            f.Chain(Card(10045474, L.SpellZone, 1), description: 0);
            f.duel.CurrentChainInfo[0].Targets.Add(boss);
            f.duel.ChainTargets.Add(boss);
            Assert(f.Accept(sp, 1), "respond to Impermanence with the temporary banish" + label);
            f.Chain(sp, 1);
            Assert(f.Pick(HintMsg.Remove, sp, boss) == Murakumo
                && f.Pick(HintMsg.Remove, attacker, sp, defender) == defender.Id,
                "keep the temporary pair separate from S:P's on-Link choice" + label);
            return;
        }
        var offers = new List<ClientCard> { defender };
        if (branch != "absent") offers.Add(attacker);
        for (int i = 1; i <= 2; ++i)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
            offers.Add(set);
        }
        foreach (int id in new[] { 18144506, 14558127, 45710945, 7477101 })
            f.Add(id, L.Grave, 1);
        offers.AddRange(enemy.Graveyard.Reverse());
        offers.Add(boss);
        offers.Add(sp);
        foreach (int id in new[] { Nauya, Masquerena, King, Aramasa, Kusanagi, Aramasa, Saji, Nunu,
            Prayers, Habakiri, Lily, Zohah, King, NightSword, Ritual, 24224830 })
            offers.Add(Card(id, L.Grave));
        if (reverse) offers.Reverse();
        Assert(f.Accept(sp), "take the on-Link banish after I:P" + label);
        f.Chain(sp);
        var chosen = f.ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        Assert(chosen == (branch == "pair" ? attacker : defender) && !f.ai.HaveSelectedCards(),
            "remove the lone attacker over newly summoned disabled Galactic Spiral" + label);
    }

    private static void KnightAgainstBaldrake(string branch, bool reverse, int discarded = 72656408)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 4;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 1700;
        var boss = f.Add(Murakumo, L.Hand);
        f.Move(boss, L.MonsterZone, 2);
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(sp, L.MonsterZone, 6);
        sp.LastLocation = L.Extra;
        sp.IsSpecialSummoned = true;
        f.duel.LastSummonedCards.Add(sp);
        var offers = new List<ClientCard>();
        var sets = new List<ClientCard>();
        string label = ", " + branch + ", reversed " + reverse;
        ClientCard expected = null;
        if (branch == "Regained")
        {
            expected = enemy.SpellZone[0] = Card(34090915, L.SpellZone, 1);
            offers.Add(expected);
        }
        int count = branch == "bare" ? 0 : branch == "Seventh" ? 2 : 3;
        for (int i = 1; i <= count; ++i)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
            sets.Add(set);
        }
        offers.AddRange(sets);
        f.Add(18144506, L.Grave, 1);
        f.Add(14558127, L.Grave, 1);
        if (branch == "Lubellion") f.Add(32731036, L.Grave, 1);
        var bystial = f.Add(discarded, L.Grave, 1);
        if (discarded != 72656408) bystial.LastLocation = branch == "field" ? L.MonsterZone : L.Hand;
        label += ", Bystial " + discarded;
        if (branch == "Seventh") f.Add(7477101, L.Grave, 1);
        if (branch == "Released") expected = f.Add(38776201, L.Grave, 1);
        if (branch == "Lubellion" || branch == "bare" || branch == "field") expected = bystial;
        if (branch == "temporary")
        {
            var dragon = f.Add(33854624, L.MonsterZone, 1);
            f.Chain(dragon, description: 0);
            Assert(f.Accept(sp, 1), "respond to Magnamhut after its summon" + label);
            f.Chain(sp, 1);
            Assert(f.Pick(HintMsg.Remove, boss, sp) == Knight && f.Pick(HintMsg.Remove, dragon, boss) == dragon.Id,
                "temporarily remove S:P with Magnamhut in separate field prompts" + label);
            return;
        }
        offers.AddRange(enemy.Graveyard.Reverse());
        offers.Add(boss);
        offers.Add(sp);
        offers.Add(Card(Nauya, L.Grave));
        offers.Add(Card(Masquerena, L.Grave));
        offers.Add(Card(King, L.Grave));
        // When the Bystial discards itself, its target still leaves the grave.
        if (branch != "discard" && branch != "bare") offers.Add(Card(Aramasa, L.Grave));
        foreach (int id in new[] { Kusanagi, Aramasa, Saji, Nunu, Prayers, Habakiri, Lily, Zohah, King, NightSword, Ritual, 24224830 })
            offers.Add(Card(id, L.Grave));
        if (reverse) offers.Reverse();
        Assert(f.Accept(sp), "take the on-Link offer after Murakumo's discard" + label);
        f.Chain(sp);
        var chosen = f.ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        if (expected == null)
            Assert(sets.Contains(chosen), "banish an offered set over the discarded Bystial and spent cards" + label);
        else
            Assert(chosen == expected, "retain the existing offered target outside the spent graveyard" + label);
    }

    // The opposing Gradielle detaches at resolution. S:P first targets
    // itself, then chooses a different face-up monster on a second prompt.
    private static void KnightAgainstGradielle(string branch, bool reverse)
    {
        const int Gradielle = 92015800, Sharna = 74212164, Lapi = 47828069, Kulshe = 10611873;
        var f = new OgdoadicChecks();
        f.duel.Turn = 4;
        f.duel.Player = 1;
        f.duel.Phase = DuelPhase.Draw;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = branch == "low" ? 6300 : branch == "edge" ? 6301 : 8000;
        f.duel.Fields[1].LifePoints = 8000;
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(sp, L.MonsterZone, 2);
        var first = f.Add(branch == "decoy" ? Gradielle : Lapi, L.MonsterZone, 1);
        var source = f.Add(Gradielle, L.MonsterZone, 1);
        var sharna = f.Add(Sharna, L.MonsterZone, 1);
        first.Position = source.Position = sharna.Position = (int)CardPosition.FaceUpDefence;
        var enemies = new List<ClientCard> { first, source, sharna };
        if (branch == "decoy") first.RawOverlays.Add(Lapi);
        else enemies.Add(f.Add(Sharna, L.MonsterZone, 1));
        source.RawOverlays.Add(47605577);
        source.RawOverlays.Add(Nunu);
        bool pending = branch == "permanent" || branch == "stopped permanent";
        var maxx = f.Add(23434538, pending ? L.Grave : L.Hand);
        if (pending)
        {
            f.Chain(sp);
            f.duel.CurrentChainInfo[0].Targets.Add(source);
            if (branch == "stopped permanent") f.duel.NegatedChainIndexList.Add(1);
        }
        else
        {
            f.Chain(Card(Kulshe, L.Hand, 1), description: -1);
            f.Chain(maxx);
            f.Move(maxx, L.Grave);
        }
        f.Chain(source, description: branch == "unknown" ? -1 : Gradielle * 16);
        f.duel.CurrentChainInfo.Last().Targets.Add(maxx);
        f.duel.ChainTargets.Add(maxx);
        if (branch == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(source, 1);
        if (branch == "negated") f.duel.NegatedChainIndexList.Add(3);
        if (branch == "no overlay") source.RawOverlays.Clear();
        if (branch == "lost") f.Move(maxx, L.Removed);
        if (branch == "absent") enemies.Remove(source);
        if (reverse) enemies.Reverse();
        string label = ", " + branch + ", reversed " + reverse;
        Assert(f.ai.OnSelectChain(new[] { sp }, new[] { Knight * 16 + 1 }, new[] { false }, 0) == 0,
            "answer Gradielle with S:P in the opposing Draw Phase" + label);
        f.Chain(sp, 1);
        Assert(f.ai.OnSelectCard(new[] { sp }, 1, 1, HintMsg.Remove, false).Single() == sp,
            "use the sole offered ally on S:P's first prompt" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(sp);
        var chosen = f.ai.OnSelectCard(enemies, 1, 1, HintMsg.Remove, false).Single();
        bool stop = branch == "active" || branch == "edge" || branch == "decoy"
            || branch == "stopped permanent" || branch == "interrupt";
        var expected = stop ? source : enemies.First(c => c.Id == Sharna);
        Assert(chosen == expected && !f.ai.HaveSelectedCards(),
            "banish the active Gradielle over Sharna only for a live attachment and nonlethal visible attackers" + label);
        if (branch != "interrupt") return;
        f.duel.CurrentChainInfo.Last().Targets.Add(chosen);
        f.Chain(Card(10045474, L.SpellZone, 1), description: 0);
        f.duel.CurrentChainInfo.Last().Targets.Add(sp);
        f.Solve(5);
        f.Solve(4, true);
        f.Solve(3);
        f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        f.duel.Turn = 6;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Chain(Card(Kulshe, L.Hand, 1), description: -1);
        Assert(f.Accept(sp, 1), "S:P remains available on the later turn after Impermanence" + label);
        f.Chain(sp, 1);
        Assert(f.Pick(HintMsg.Remove, sp) == Knight && f.Pick(HintMsg.Remove, enemies.ToArray()) == Sharna
            && !f.ai.HaveSelectedCards(), "no stale Gradielle selection on the later chain" + label);
        f.End();
    }

    private static void KnightAgainstTyphon(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 7;
        f.duel.Player = 1;
        f.duel.Phase = branch == "late" ? DuelPhase.Main2 : DuelPhase.Main1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 6400;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = branch == "exact" ? 300 : branch == "short" ? 301 : 200;
        f.Add(0, L.Hand, 1);
        f.Add(0, L.Hand, 1);
        f.Add(Zohah, L.Hand);
        bool lily = branch == "lily";
        if (!lily) f.Add(Habakiri, L.Hand);
        var ash = f.Add(14558127, L.Hand);
        if (!lily) f.Add(Habakiri, L.Hand);
        var boss = f.Add(Murakumo, L.MonsterZone);
        f.Add(Futsu, L.MonsterZone);
        if (lily) f.Add(Kusanagi, L.MonsterZone);
        var aron = f.Add(Aron, L.MonsterZone);
        if (lily) f.Add(Habakiri, L.MonsterZone);
        else
        {
            f.Add(Saji, L.MonsterZone);
            f.Add(Nunu, L.MonsterZone).Position = (int)CardPosition.FaceUpDefence;
        }
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(sp, L.MonsterZone, 5);
        int zone = lily ? 4 : 0;
        var arianna = Card(1225009, L.MonsterZone, 1);
        f.duel.AddCard(L.MonsterZone, arianna, 1, zone, arianna.Position, arianna.Id);
        string label = ", " + branch + ", reversed " + reverse;
        if (branch == "pair" || lily)
        {
            f.Chain(arianna);
            var replies = new List<ClientCard> { ash, boss, sp };
            if (reverse) replies.Reverse();
            int choice = f.ai.OnSelectChain(replies, replies.Select(c => c == ash ? 0 : c.Id * 16 + 1).ToArray(),
                new bool[3], 0);
            Assert(choice == replies.IndexOf(ash), "keep Ash first for Arianna's search" + label);
            f.Chain(ash, description: 0);
            f.Move(ash, L.Grave);
            f.Solve(2);
            f.Solve(1, true);
        }
        f.duel.RemoveCard(L.MonsterZone, arianna, 1, zone);
        var typhon = Card(93039339, L.MonsterZone, 1);
        f.duel.AddCard(L.MonsterZone, typhon, 1, zone, typhon.Position, typhon.Id);
        if (lily) typeof(ClientCard).GetProperty("Attack").SetValue(typhon, 2100);
        typhon.LastLocation = L.Extra;
        typhon.IsSpecialSummoned = true;
        f.duel.LastSummonedCards.Add(typhon);
        if (branch == "material") typhon.RawOverlays.Add(23995346);
        if (branch == "backrow")
        {
            var set = enemy.SpellZone[0] = Card(0, L.SpellZone, 1);
            set.Position = (int)CardPosition.FaceDown;
        }
        if (branch == "unavailable") boss.Position = (int)CardPosition.FaceDownDefence;
        if (branch == "defense") boss.Position = (int)CardPosition.FaceUpDefence;
        f.Chain(typhon, 1);
        f.duel.AddCard(L.Grave, arianna, 1, 0, (int)CardPosition.FaceUp, arianna.Id);
        Assert(f.ai.OnSelectChain(new[] { sp }, new[] { Knight * 16 + 1 }, new[] { false }, 0) == 0,
            "chain the offered temporary banish after TY-PHON detaches" + label);
        f.Chain(sp, 1);
        // TY-PHON chooses at resolution. No public target is known at CL2.
        var offers = f.Bot.GetFaceupMonsters().ToList();
        if (reverse) offers.Reverse();
        var first = f.ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        bool save = branch == "pair" || branch == "exact";
        Assert(first == (save ? boss : sp), "protect Murakumo when its next attack covers TY-PHON and the remaining LP" + label);
        if (!reverse)
        {
            f.duel.CurrentChainInfo[1].Targets.Add(first);
            f.duel.ChainTargets.Add(first);
        }
        offers.Remove(first);
        offers.Insert(reverse ? offers.Count : 0, typhon);
        var second = f.ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        Assert(second == typhon && !f.ai.HaveSelectedCards(), "banish the offered TY-PHON with the chosen ally" + label);
        if (!save) return;
        f.duel.SolvingChainIndex = 2;
        f.Move(boss, L.Removed);
        f.duel.RemoveCard(L.MonsterZone, typhon, 1, zone);
        f.duel.AddCard(L.Removed, typhon, 1, 0, typhon.Position, typhon.Id);
        f.Solve(2);
        // Model the opponent choosing another remaining body on resolution.
        f.duel.SolvingChainIndex = 1;
        f.Move(aron, L.Hand);
        f.Solve(1);
        f.duel.Phase = DuelPhase.End;
        f.ai.OnNewPhase();
        f.duel.RemoveCard(L.Removed, typhon, 1, 0);
        f.duel.AddCard(L.MonsterZone, typhon, 1, zone, typhon.Position, typhon.Id);
        f.Move(boss, L.MonsterZone);
        f.duel.Turn++;
        f.duel.Player = 0;
        f.duel.Phase = DuelPhase.Main1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.ToBattlePhase, "enter battle after both monsters return" + label);
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        boss.ActionIndex[1] = 0;
        var battle = new BattlePhase { CanMainPhaseTwo = true };
        battle.AttackableCards.Add(boss);
        var attack = f.ai.OnSelectBattleCmd(battle);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0
            && f.ai.OnSelectCard(new[] { typhon }, 1, 1, HintMsg.AttackTarget, true).Single() == typhon,
            "choose the returned TY-PHON for the 300 damage attack" + label);
    }

    private static void KnightOverlap(bool linked, bool alternative, bool negated)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.duel.Player = 1;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(7894706, L.MonsterZone, 1);
        var other = f.Add(15291624, L.MonsterZone, 1);
        f.Chain(sp);
        f.duel.CurrentChainInfo[0].Targets.Add(boss);
        if (negated) f.duel.NegatedChainIndexList.Add(1);
        f.Chain(boss);
        f.duel.ChainTargets.Add(sp);
        Assert(f.Accept(sp, 1), "Respond to the opposing monster targeting S:P");
        if (linked) f.Chain(sp, 1);
        Assert(f.Pick(HintMsg.Remove, sp) == Knight, "Protect S:P first");
        var offers = alternative ? new[] { boss, other } : new[] { boss };
        Assert(f.Pick(HintMsg.Remove, offers) == (alternative && !negated ? other.Id : boss.Id),
            "Preserve the unresolved permanent banish when a second enemy is legal");
        f.End();
    }

    // After Ritual met Ash, Purification saved Nauya. The second King
    // detached Nunu and still has Nauya. Isolate the Main 2 Link decision.
    private static void MasquerenaAfterBattle(bool defender, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 1700;
        var ash = f.Add(14558127, L.Grave, 1);
        f.Add(18144506, L.Grave, 1);
        for (int i = 0; i < 3; ++i)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDownDefence;
        }
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(king, L.MonsterZone, 1);
        king.RawOverlays.Add(Nauya);
        king.RawOverlays.Add(Nunu);
        f.Chain(king);
        king.RawOverlays.Remove(Nunu);
        f.Add(Nunu, L.Grave);
        f.Solve(1);
        var ip = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        f.Move(ip, L.MonsterZone, 5);
        var boss = f.Add(Murakumo, L.MonsterZone);
        f.duel.Phase = DuelPhase.Main2;
        f.ai.OnNewPhase();
        king.Attacked = ip.Attacked = boss.Attacked = true;
        var target = defender ? f.Add(72656408, L.MonsterZone, 1) : null;
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        var unicorn = f.Bot.ExtraDeck.First(c => c.Id == Unicorn);
        var menu = f.Menu();
        sp.ActionIndex[1] = 4;
        unicorn.ActionIndex[1] = 6;
        menu.SpecialSummonableCards.Add(reverse ? sp : unicorn);
        menu.SpecialSummonableCards.Add(reverse ? unicorn : sp);
        var action = f.ai.OnSelectIdleCmd(menu);
        string label = ", defender " + defender + ", reversed " + reverse;
        var offers = reverse ? new[] { ip, king, boss } : new[] { boss, king, ip };
        if (!defender)
        {
            Assert(action.Action == A.ToEndPhase && !f.ai.HaveSelectedCards(),
                "keep King and I:P against three unknown sets after Ash" + label);
            f.duel.Player = 1;
            f.duel.Turn = 4;
            f.duel.Phase = DuelPhase.Main1;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
            target = f.Add(72656408, L.MonsterZone, 1);
            Assert(f.Accept(ip), "held I:P responds to an opposing body" + label);
            f.Chain(ip);
            f.duel.SolvingChainIndex = 1;
            Assert(f.Pick(HintMsg.SpSummon, reverse ? new[] { sp, unicorn } : new[] { unicorn, sp }) == Knight,
                "summon S:P on the opposing turn" + label);
        }
        else
            Assert(action.Action == A.SpSummon && action.Index == 4, "use S:P against a visible monster in Main 2" + label);
        var pair = f.ai.OnSelectCard(offers, 2, 2, HintMsg.LinkMaterial, false);
        Assert(pair.Contains(ip) && pair.Contains(king), "keep Murakumo as King and I:P make S:P" + label);
        f.ai.CleanSelectMaterials();
        king.RawOverlays.Clear();
        f.Move(king, L.Grave);
        f.Move(ip, L.Grave);
        f.Move(sp, L.MonsterZone, 5);
        if (!defender) f.Solve(1);
        f.duel.LastSummonedCards.Add(sp);
        Assert(f.Accept(sp), "take S:P's on-Link banish" + label);
        var targets = reverse ? new[] { target, ash, boss, enemy.SpellZone[0] } : new[] { enemy.SpellZone[0], boss, ash, target };
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single() == target,
            "banish the offered opposing monster over spent Ash" + label);
    }

    private static void MasquerenaAgainstSeventh(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 4;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(king, L.MonsterZone);
        king.RawOverlays.Add(Nauya);
        var ip = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        f.Move(ip, L.MonsterZone, 5);
        var boss = f.Add(Murakumo, L.Hand);
        f.Move(boss, L.MonsterZone, 2);
        var spells = f.duel.Fields[1].SpellZone;
        for (int i = 1; i <= 2; ++i)
        {
            spells[i] = Card(0, L.SpellZone, 1);
            spells[i].Sequence = i;
            spells[i].Position = (int)CardPosition.FaceDown;
        }
        f.Add(14558127, L.Grave, 1);
        f.Add(18144506, L.Grave, 1);
        var seventh = spells[3] = Card(7477101, L.SpellZone, 1);
        seventh.Sequence = 3;
        bool direct = branch == "Schwarzschild";
        if (branch == "monster") f.Add(72656408, L.MonsterZone, 1);
        if (direct)
        {
            spells[3] = null;
            f.Chain(Card(18294799, L.Hand, 1));
        }
        else
            f.Chain(seventh, description: 0);
        string label = ", " + branch + ", reversed " + reverse;
        if (branch == "only")
        {
            Assert(f.ai.OnSelectChain(new[] { ip }, new[] { Masquerena * 16 }, new[] { false }) == -1,
                "hold I:P if only it is offered against the search" + label);
            return;
        }
        var replies = reverse ? new[] { boss, ip } : new[] { ip, boss };
        int reply = f.ai.OnSelectChain(replies, replies.Select(c => c.Id * 16 + (c == boss ? 1 : 0)).ToArray(), new bool[2]);
        Assert(reply == Array.IndexOf(replies, boss), "give Murakumo the first response" + label);
        f.Chain(boss, 1);
        if (branch == "targeted")
        {
            var trap = spells[1];
            trap.SetId(10045474);
            trap.Position = (int)CardPosition.FaceUpAttack;
            f.Chain(trap);
            f.duel.CurrentChainInfo[2].Targets.Add(ip);
            f.duel.ChainTargets.Add(ip);
        }
        reply = f.ai.OnSelectChain(new[] { ip }, new[] { Masquerena * 16 }, new[] { false });
        if (branch != "sets")
        {
            Assert(reply == 0, "use I:P when a live threat is present" + label);
            return;
        }
        Assert(reply == -1 && !f.ai.HaveSelectedCards(), "hold I:P above Murakumo on Seventh Tachyon" + label);
        f.Solve(2);
        f.Solve(1);
        f.duel.RemoveCard(L.SpellZone, seventh, 1, 3);
        f.duel.AddCard(L.Grave, seventh, 1, 0, seventh.Position, seventh.Id);
        Assert(f.ai.OnSelectChain(new[] { ip }, new[] { Masquerena * 16 }, new[] { false }) == -1
            && !f.ai.HaveSelectedCards(), "keep I:P in the empty chain window after Seventh" + label);
        // Only the next public activation supplies evidence of a summon.
        f.Chain(Card(18294799, L.Hand, 1));
        Assert(f.ai.OnSelectChain(new[] { ip }, new[] { Masquerena * 16 }, new[] { false }) == 0,
            "answer Schwarzschild after Seventh resolves" + label);
        f.Chain(ip);
        f.duel.SolvingChainIndex = 2;
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        var unicorn = f.Bot.ExtraDeck.First(c => c.Id == Unicorn);
        Assert(f.Pick(HintMsg.SpSummon, reverse ? new[] { sp, unicorn } : new[] { unicorn, sp }) == Knight,
            "link into S:P above the summon" + label);
        var offers = reverse ? new[] { boss, king, ip } : new[] { ip, king, boss };
        var pair = f.ai.OnSelectCard(offers, 2, 2, HintMsg.LinkMaterial, false);
        Assert(pair.Contains(ip) && pair.Contains(king), "preserve Murakumo for the next turn" + label);
    }

    private static void MasquerenaTiming(bool purification, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var ip = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        f.Move(ip, L.MonsterZone, 5);
        var futsu = f.Add(Futsu, L.MonsterZone);
        // Cyber Emergency has no later grave search. Released alone
        // does not justify spending the partner either.
        var spell = f.duel.Fields[1].SpellZone[0] = Card(purification ? 60600126 : 38776201, L.SpellZone, 1);
        string label = ", Purification " + purification + ", reversed " + reverse;
        if (purification)
        {
            var boss = f.Add(Murakumo, L.MonsterZone);
            var trap = f.Bot.SpellZone[0] = f.Add(Purification, L.SpellZone);
            trap.Position = (int)CardPosition.FaceDownDefence;
            f.Add(0, L.Hand, 1);
            f.Chain(spell);
            var offers = reverse ? new[] { ip, boss, trap } : new[] { trap, boss, ip };
            int choice = f.ai.OnSelectChain(offers,
                offers.Select(c => c == trap ? 0 : c.Id * 16 + (c == boss ? 1 : 0)).ToArray(), new bool[3]);
            Assert(choice == Array.IndexOf(offers, trap), "negate Cyber Emergency with the set trap" + label);
            trap.Position = (int)CardPosition.FaceUpAttack;
            Assert(f.Pick(0, reverse ? new[] { boss, futsu } : new[] { futsu, boss }) == Murakumo,
                "tribute Murakumo for Purification" + label);
            f.Chain(trap);
            f.Move(boss, L.Grave);
            Assert(f.ai.OnSelectChain(new[] { ip }, new[] { Masquerena * 16 }, new[] { false }) == -1
                && !f.ai.HaveSelectedCards(), "hold I:P above Purification against Cyber Emergency" + label);
            f.Solve(2);
            f.Solve(1, true);
            f.Move(trap, L.Grave);
        }
        else
        {
            f.Chain(spell);
            Assert(!f.Accept(ip) && !f.ai.HaveSelectedCards(), "hold I:P against Released alone" + label);
            f.Solve(1);
        }
        f.duel.RemoveCard(L.SpellZone, spell, 1, 0);
        f.duel.AddCard(L.Grave, spell, 1, 0, spell.Position, spell.Id);
        if (reverse)
        {
            var thunderclap = f.duel.Fields[1].SpellZone[0] = Card(1259915, L.SpellZone, 1);
            f.Chain(thunderclap);
        }
        else
            f.Chain(f.Add(Raviel, L.MonsterZone, 1), 1);
        Assert(f.Accept(ip), "I:P remains available for " + (reverse ? "Thunderclap" : "Raviel") + label);
        f.Chain(ip);
        f.duel.SolvingChainIndex = 2;
        var knight = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        var unicorn = f.Bot.ExtraDeck.First(c => c.Id == Unicorn);
        Assert(f.Pick(HintMsg.SpSummon, reverse ? new[] { knight, unicorn } : new[] { unicorn, knight }) == Knight,
            "link into S:P on resolution" + label);
        var materials = f.ai.OnSelectCard(reverse ? new[] { ip, futsu } : new[] { futsu, ip }, 2, 2, HintMsg.LinkMaterial, false);
        Assert(materials.Contains(ip) && materials.Contains(futsu), "use I:P and Futsu as the two effect monsters" + label);
    }

    private static void ReleasedAfterTribute(string state, bool reverse, string followup = null)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var ip = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        var knight = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(ip, L.MonsterZone, 5);
        f.Move(bao, L.MonsterZone, 3);
        f.Add(Zohah, L.Hand);
        f.Add(Lily, L.Hand);
        var prayers = f.Bot.SpellZone[2] = f.Add(Prayers, L.SpellZone);
        prayers.Sequence = 2;
        prayers.Position = (int)CardPosition.FaceDownDefence;
        var futsu = f.Add(Futsu, L.MonsterZone);
        var boss = f.Add(Murakumo, state == "old grave" || state == "spent" ? L.Grave : L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        if (state == "spent")
        {
            f.Chain(boss, 2);
            f.duel.SolvingChainIndex = 1;
            f.Move(boss, L.MonsterZone, 1);
            f.Solve(1);
        }
        if (state == "Droll") f.Resolve(94145021);
        if (state == "no Knight")
            foreach (var copy in f.Bot.ExtraDeck.Where(c => c.Id == Knight).ToArray())
                f.Move(copy, L.Removed);
        var released = f.duel.Fields[1].SpellZone[0] = Card(38776201, L.SpellZone, 1);
        var trap = f.Bot.SpellZone[0] = f.Add(Purification, L.SpellZone);
        trap.Position = (int)CardPosition.FaceDownDefence;
        f.Add(0, L.Hand, 1);
        f.Chain(released);
        string label = ", " + state + ", reversed " + reverse;
        var offers = new List<ClientCard> { ip, trap };
        if (boss.Location == L.MonsterZone) offers.Add(boss);
        if (reverse) offers.Reverse();
        int answer = f.ai.OnSelectChain(offers, offers.Select(c => c == trap ? 0 : c.Id * 16 + (c == boss ? 1 : 0)).ToArray(),
            new bool[offers.Count]);
        Assert(answer == offers.IndexOf(trap), "Purification first against Released" + label);
        trap.Position = (int)CardPosition.FaceUpAttack;
        var costs = boss.Location == L.Grave ? new[] { futsu } : reverse ? new[] { futsu, boss } : new[] { boss, futsu };
        int cost = f.Pick(0, costs);
        Assert(cost == (state == "old grave" ? Futsu : Murakumo), "use an offered tribute" + label);
        // MSG_CHAINING precedes MSG_MOVE for the paid tribute.
        f.Chain(trap, -trap.Id * 16);
        f.Move(cost == Futsu ? futsu : boss, L.Grave);
        int response = f.ai.OnSelectChain(new[] { ip }, new[] { Masquerena * 16 }, new[] { false });
        if (state != "live")
        {
            Assert(response == -1 && !f.ai.HaveSelectedCards(), "no simultaneous search and removal" + label);
            return;
        }
        Assert(response == 0, "I:P joins Purification after Murakumo was tributed" + label);
        f.Chain(ip);
        f.duel.SolvingChainIndex = 3;
        var unicorn = f.Bot.ExtraDeck.First(c => c.Id == Unicorn);
        Assert(f.Pick(HintMsg.SpSummon, unicorn, knight) == Knight, "choose S:P over Unicorn" + label);
        Assert(f.Pick(HintMsg.LinkMaterial, bao, futsu, ip) == Masquerena
            && f.Pick(HintMsg.LinkMaterial, bao, futsu) == Futsu, "use I:P and Futsu, keep A Bao" + label);
        f.Move(ip, L.Grave);
        f.Move(futsu, L.Grave);
        f.Move(knight, L.MonsterZone, 5);
        f.Solve(3);
        f.duel.SolvingChainIndex = 2;
        f.duel.RemoveCard(L.SpellZone, released, 1, 0);
        f.duel.AddCard(L.Grave, released, 1, 0, released.Position, released.Id);
        f.Solve(2);
        f.Solve(1, true);
        f.Move(trap, L.Grave);
        var triggers = reverse ? new[] { boss, knight } : new[] { knight, boss };
        int first = f.ai.OnSelectChain(triggers, triggers.Select(c => c.Id * 16 + (c == boss ? 2 : 0)).ToArray(), new bool[2]);
        Assert(first == Array.IndexOf(triggers, boss), "start the next chain with Murakumo" + label);
        f.Chain(boss, 2);
        Assert(f.Accept(knight), "S:P can follow the tribute trigger" + label);
        f.Chain(knight);
        Assert(f.Pick(HintMsg.Remove, knight, bao, boss, futsu, ip, trap, prayers, released) == released.Id,
            "remove Released from the opposing graveyard" + label);
        f.duel.SolvingChainIndex = 2;
        f.duel.RemoveCard(L.Grave, released, 1, released.Sequence);
        f.duel.AddCard(L.Removed, released, 1, 0, released.Position, released.Id);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers, Habakiri) == Ritual && f.ai.OnSelectYesNo(Murakumo * 16 + 4),
            "resolve the offered Ritual search and Murakumo revival" + label);
        var ritual = f.Add(Ritual, L.Hand);
        f.Move(boss, L.MonsterZone, 1);
        f.Solve(1);
        if (followup == null) return;

        // The set trap was used last turn. S:P returned at the End Phase.
        f.Move(prayers, L.Grave);
        f.Move(f.Bot.Hand.First(c => c.Id == Zohah), L.Grave);
        f.Move(knight, L.Removed);
        f.Move(knight, L.MonsterZone, 2);
        f.duel.Player = 0;
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Add(Raviel, L.MonsterZone, 1).Position = (int)CardPosition.FaceUpDefence;
        var saji = f.Add(Saji, L.Grave);
        var nauya = f.Add(Nauya, L.Hand);
        f.Add(Aramasa, L.Hand);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        f.Chain(bao);
        f.Move(nauya, L.Grave);
        f.duel.SolvingChainIndex = 1;
        f.Move(bao, L.Removed);
        f.Move(futsu, L.MonsterZone);
        f.Solve(1);
        f.Move(ritual, L.SpellZone);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        f.Move(boss, L.Grave);
        var haba = f.Add(Habakiri, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(haba, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);

        label = ", " + followup + ", reversed " + reverse;
        Assert(f.Accept(boss, 2), "search after Murakumo was tributed for Habakiri" + label);
        f.Chain(boss, 2);
        var called = f.duel.Fields[1].SpellZone[0] = Card(24224830, L.SpellZone, 1);
        f.Chain(called, -called.Id * 16);
        var target = followup == "other" ? saji : boss;
        f.duel.CurrentChainInfo.Last().Targets.Add(target);
        f.duel.ChainTargets.Add(target);
        f.duel.LastChainTargets.Add(target);
        var replies = reverse ? new[] { trap, knight } : new[] { knight, trap };
        int reply = f.ai.OnSelectChain(replies, replies.Select(c => c.Id * 16 + 1).ToArray(), new bool[2]);
        if (followup == "other")
        {
            Assert(reply == Array.IndexOf(replies, knight), "keep the normal S:P response when Called targets Saji" + label);
            return;
        }
        Assert(reply == Array.IndexOf(replies, trap), "rescue Murakumo with Purification before Called resolves" + label);
        if (!reverse)
        {
            f.Chain(trap, 1);
            f.Move(trap, L.Removed);
        }
        var choices = reverse ? new[] { boss, nauya, saji } : new[] { saji, nauya, boss };
        Assert(f.ai.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == boss,
            "target the exact Murakumo threatened by Called" + label);
        if (reverse)
        {
            f.Chain(trap, 1);
            f.Move(trap, L.Removed);
        }
        f.duel.CurrentChainInfo.Last().Targets.Add(boss);
        if (followup == "Crow")
        {
            f.Chain(f.Add(24508238, L.Grave, 1));
            f.duel.CurrentChainInfo.Last().Targets.Add(boss);
            f.duel.SolvingChainIndex = 4;
            f.Move(boss, L.Removed);
            f.Solve(4);
            Assert(!f.ai.HaveSelectedCards(), "Crow leaves no queued release when the revival fails" + label);
        }
        else
        {
            f.duel.SolvingChainIndex = 3;
            f.Move(boss, L.MonsterZone, 3);
            var tribute = reverse ? new[] { haba, knight, futsu } : new[] { futsu, knight, haba };
            Assert(f.Pick(HintMsg.Release, tribute) == Habakiri, "release the live Habakiri after revival" + label);
            f.Move(haba, L.Grave);
        }
        f.Solve(3);
        f.Solve(2);
        // Called lost its target in both branches. The original effect can
        // still add a card but cannot summon Murakumo a second time.
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers, Kusanagi) == Prayers,
            "retain the original Murakumo search after it left the graveyard" + label);
        f.Add(Prayers, L.Hand);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert(trap.Location == L.Removed && knight.Location == L.MonsterZone && futsu.Location == L.MonsterZone
            && boss.Location == (followup == "Crow" ? L.Removed : L.MonsterZone)
            && haba.Location == (followup == "Crow" ? L.MonsterZone : L.Grave) && !f.ai.HaveSelectedCards(),
            "keep the paid trap spent and release only after a successful revival" + label);
    }

    private void BanishThreat(ClientCard target, bool crow)
    {
        if (crow)
        {
            var bird = Card(24508238, L.Hand, 1);
            Chain(bird);
            duel.AddCard(L.Grave, bird, 1, 0, bird.Position, bird.Id);
            ai.OnMove(bird, 1, (int)L.Hand, 1, (int)L.Grave);
        }
        else
        {
            var called = duel.Fields[1].SpellZone[0] = Card(24224830, L.SpellZone, 1);
            Chain(called, -called.Id * 16);
        }
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.ChainTargets.Add(target);
        duel.LastChainTargets.Clear();
        duel.LastChainTargets.Add(target);
    }

    private static void OrdinaryPurification()
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Add(Raviel, L.MonsterZone, 1);
        var spare = f.Add(Saji, L.MonsterZone);
        var boss = f.Add(Murakumo, L.Grave);
        var aron = f.Add(Aron, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        var trap = f.Add(Purification, L.Grave);
        f.BanishThreat(boss, false);
        Assert(f.Accept(trap, 1), "ordinary Murakumo revival remains available without a pending search");
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, aron, boss) == Murakumo, "keep the ordinary ritual target");
        f.duel.SolvingChainIndex = 2;
        f.Move(boss, L.MonsterZone, 1);
        Assert(f.Pick(HintMsg.Release, spare) == Saji, "pay the available spare after normal revival");
    }

    private static void AronRecovery(bool proactive, bool crow, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var trap = f.Add(Purification, L.Grave);
        var aron = f.Add(Aron, L.Grave);
        var other = f.Add(reverse && !proactive ? Murakumo : Zohah, L.Grave);
        if (other.Id == Murakumo) typeof(ClientCard).GetProperty("ProcCompleted").SetValue(other, 1);
        var haba = f.Add(Habakiri, L.MonsterZone);
        var futsu = f.Add(Futsu, L.MonsterZone);
        var saji = f.Add(Saji, L.MonsterZone);
        f.Chain(saji);
        f.Solve(1);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        var nauya = f.Add(Nauya, L.MonsterZone);
        f.Chain(nauya, 1);
        f.duel.SolvingChainIndex = 1;
        var day = f.Add(Daybreak, L.Hand);
        f.Solve(1);
        string label = ", proactive " + proactive + ", Crow " + crow + ", reversed " + reverse;
        if (proactive)
        {
            var menu = f.Menu();
            Offer(menu, trap, 4, Purification * 16 + 1);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 4, "plan the grave revival after Nauya finds Daybreak" + label);
        }
        else
        {
            f.BanishThreat(aron, crow);
            Assert(f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false }) == 0,
                "rescue Aron before the opposing banish" + label);
        }
        var targets = reverse ? new[] { other, aron } : new[] { aron, other };
        if (reverse)
            Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aron,
                "take the threatened Aron before chain notification" + label);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        if (!reverse)
            Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aron,
                "target Aron after paying the grave trap" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        if (proactive)
        {
            f.BanishThreat(aron, crow);
            f.duel.SolvingChainIndex = 2;
            f.Move(aron, L.Removed);
            f.Solve(2);
            f.Solve(1);
            if (!crow)
            {
                var called = f.duel.Fields[1].SpellZone[0];
                f.duel.RemoveCard(L.SpellZone, called, 1, 0);
                f.duel.AddCard(L.Grave, called, 1, 0, called.Position, called.Id);
            }
            f.duel.ChainTargets.Clear();
            f.duel.LastChainTargets.Clear();
            Assert(!f.ai.HaveSelectedCards() && trap.Location == L.Removed && f.Bot.GetMonsterCount() == 4,
                "a banished recovery target consumes the trap without a release" + label);
            var menu = f.Menu();
            Offer(menu, day, 6, Daybreak * 16);
            var action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 6, "replan Daybreak from the four remaining monsters" + label);
            var bodies = reverse ? new[] { saji, haba, futsu, nauya } : new[] { nauya, futsu, haba, saji };
            var payment = f.ai.OnSelectCard(bodies, 1, 1, 0, false).Single();
            Assert(bodies.Contains(payment) && !f.ai.HaveSelectedCards(), "Daybreak takes one current field payment" + label);
            return;
        }
        f.duel.SolvingChainIndex = 2;
        f.Move(aron, L.MonsterZone, 4);
        var costs = reverse ? new[] { nauya, haba, futsu, saji } : new[] { saji, futsu, haba, nauya };
        Assert(f.Pick(HintMsg.Release, costs) == Nauya, "release the spent Nauya and leave Saji for Daybreak" + label);
        f.Move(nauya, L.Grave);
        f.Solve(2);
        f.Solve(1);
    }

    private static void AronWithHabakiri(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        string label = ", " + branch + ", reversed " + reverse;
        var trap = f.Add(Purification, L.Grave);
        var aron = f.Add(Aron, L.Grave);
        // Futsu already returned this turn. Only the live Habakiri can
        // replace itself if Purification releases it after reviving Aron.
        var futsu = f.Add(Futsu, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        f.Chain(futsu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Add(Prayers, L.Hand);
        f.Move(futsu, L.MonsterZone);
        f.Solve(1);
        var haba = f.Add(Habakiri, branch == "spent" ? L.Grave : L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(haba, 1);
        if (branch == "spent")
        {
            f.Chain(haba, 2);
            f.duel.SolvingChainIndex = 1;
            f.Add(Ritual, L.Hand);
            f.Move(haba, L.MonsterZone, 1);
            f.Solve(1);
        }
        var boss = f.Add(Murakumo, L.MonsterZone);
        var king = f.Bot.ExtraDeck.First(c => c.IsCode(King));
        f.Move(king, L.MonsterZone, 3);
        foreach (var monster in new[] { boss, king })
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(monster, 1);
        ClientCard nauya = null;
        if (branch == "Nauya" || branch == "gone")
        {
            nauya = f.Add(Nauya, L.MonsterZone);
            f.Chain(nauya, 1);
            f.duel.SolvingChainIndex = 1;
            f.Add(Daybreak, L.Hand);
            f.Solve(1);
            if (branch == "gone") f.Move(nauya, L.Grave);
        }
        Assert(f.Accept(aron), "activate the offered grave Aron with two available tributes" + label);
        f.Chain(aron);
        var bodies = f.Bot.GetFaceupMonsters().ToList();
        if (reverse) bodies.Reverse();
        Assert(f.Pick(HintMsg.Release, bodies.ToArray()) == Murakumo
            && f.Pick(HintMsg.Release, bodies.Where(c => c != boss).ToArray()) == King,
            "Aron takes Murakumo and King before the opponent responds" + label);
        f.Move(boss, L.Grave);
        f.Move(king, L.Grave);
        f.BanishThreat(aron, false);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        if (branch == "spent")
        {
            Assert(reply == -1 && trap.Location == L.Grave && !f.ai.HaveSelectedCards(),
                "decline the legal trap when both remaining ritual returns are spent" + label);
            return;
        }
        Assert(reply == 0, "rescue Aron using a live Habakiri after paying Murakumo and King" + label);
        if (!reverse)
        {
            f.Chain(trap, 1);
            f.Move(trap, L.Removed);
        }
        var targets = f.Bot.Graveyard.Where(c => c.IsMonster()).ToList();
        if (reverse) targets.Reverse();
        Assert(f.ai.Executor.OnSelectCard(new[] { boss, king }, 1, 1, HintMsg.SpSummon, false) == null
            && f.ai.Executor.OnSelectCard(new[] { futsu, haba }, 1, 1, HintMsg.Release, false) == null,
            "no replacement target or advance release for the rescue" + label);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aron,
            "target the threatened Aron over the properly summoned Murakumo" + label);
        if (reverse)
        {
            f.Chain(trap, 1);
            f.Move(trap, L.Removed);
        }
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        if (branch == "Crow")
        {
            f.BanishThreat(aron, true);
            f.duel.SolvingChainIndex = 4;
            f.Move(aron, L.Removed);
            f.Solve(4);
        }
        var releases = f.Bot.GetFaceupMonsters().ToList();
        if (reverse) releases.Reverse();
        f.duel.SolvingChainIndex = 3;
        bool stopped = branch == "Crow" || branch == "negated";
        if (branch == "negated") f.duel.NegatedChainIndexList.Add(3);
        if (stopped)
        {
            Assert(f.ai.Executor.OnSelectCard(releases, 1, 1, HintMsg.Release, false) == null
                && !f.ai.HaveSelectedCards(), "failed revival requires no release" + label);
        }
        else
        {
            f.Move(aron, L.MonsterZone, 2);
            Assert(f.ai.Executor.OnSelectCard(releases, 1, 1, HintMsg.ToGrave, false) == null,
                "a resolving grave trap owns only the release" + label);
            var paid = f.ai.OnSelectCard(releases, 1, 1, HintMsg.Release, false).Single();
            Assert(paid == (branch == "Nauya" ? nauya : haba),
                "release an offered spent Nauya or the live Habakiri before spent Futsu" + label);
            f.Move(paid, L.Grave);
        }
        f.Solve(3);
        if (branch == "negated")
        {
            f.duel.SolvingChainIndex = 2;
            f.Move(aron, L.Removed);
        }
        f.Solve(2);
        f.Solve(1, branch == "negated");
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert(aron.Location == (stopped ? L.Removed : L.MonsterZone) && trap.Location == L.Removed
            && futsu.Location == L.MonsterZone && boss.Location == L.Grave && king.Location == L.Grave
            && !f.ai.HaveSelectedCards() && f.ai.Executor.OnSelectCard(releases, 1, 1, HintMsg.Release, false) == null,
            "retire the rescue and keep Aron's paid tributes" + label);
        if (stopped || branch == "Nauya") return;
        Assert(f.Accept(haba, 2), "take the released Habakiri trigger on its own chain" + label);
        f.Chain(haba, 2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Aramasa, Prayers, Ritual) == Ritual && f.ai.OnSelectYesNo(Habakiri * 16 + 3),
            "Habakiri searches Ritual and accepts the offered return" + label);
        f.Add(Ritual, L.Hand);
        f.Move(haba, L.MonsterZone, 1);
        f.Solve(1);
    }

    private static void ZohahForAron(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        string label = ", " + branch + ", reversed " + reverse;
        var kusa = f.Add(Kusanagi, L.MonsterZone);
        var trap = f.Add(Purification, L.Grave);
        var aron = f.Add(Aron, L.Hand);
        var zohah = f.Add(Zohah, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        f.Move(ritual, L.SpellZone);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        f.Move(aron, L.Grave);
        var boss = f.Add(branch == "Futsu" ? Futsu : Murakumo, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(zohah, L.MonsterZone, 3);
        var tribute = boss;
        if (branch == "Futsu")
        {
            // Prayers releases the properly summoned Futsu. It has already
            // used its tribute trigger when Aron pays Kusanagi and Saji.
            var prayer = f.Add(Prayers, L.Hand);
            f.Move(prayer, L.SpellZone);
            f.Chain(prayer);
            f.Move(boss, L.Grave);
            f.duel.SolvingChainIndex = 1;
            tribute = f.Add(Saji, L.Hand);
            f.Bot.LifePoints -= 800;
            f.Move(tribute, L.MonsterZone, 2);
            f.Solve(1);
            f.Move(prayer, L.Grave);
            f.Chain(boss, 1);
            f.duel.SolvingChainIndex = 1;
            f.Add(Habakiri, L.Hand);
            f.Move(boss, L.MonsterZone, 1);
            f.Solve(1);
        }
        ClientCard nauya = null;
        if (branch == "Nauya")
        {
            nauya = f.Add(Nauya, L.MonsterZone);
            f.Chain(nauya, 1);
            f.Add(Daybreak, L.Hand);
            f.Solve(1);
        }
        f.Chain(aron);
        f.Move(tribute, L.Grave);
        f.Move(kusa, L.Grave);
        f.BanishThreat(aron, false);
        Assert(f.Accept(trap, 1), "respond to Called after Aron's two tributes" + label);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var targets = new[] { kusa, tribute, aron };
        if (reverse) Array.Reverse(targets);
        Assert(f.Pick(HintMsg.SpSummon, targets) == Aron, "rescue the threatened Aron" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        f.duel.SolvingChainIndex = 3;
        f.Move(aron, L.MonsterZone);
        var costs = f.Bot.GetFaceupMonsters().Where(c => c != aron).ToList();
        if (reverse) costs.Reverse();
        var selection = branch == "sole" ? f.ai.Executor.OnSelectCard(costs, 1, 1, HintMsg.Release, false)
            : f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false);
        var paid = selection == null ? null : selection.Single();
        if (nauya != null)
        {
            Assert(paid == nauya, "keep the spent Nauya preference over Zohah" + label);
            return;
        }
        if (branch == "Futsu")
            Assert(paid == zohah && boss.Location == L.MonsterZone,
                "release Zohah after saving Aron and keep the returned Futsu" + label);
        else
            Assert(paid == zohah, "own the sole Zohah release" + label);
        f.Move(paid, L.Grave);
        f.Solve(3);
        f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        if (branch == "Futsu") return;

        // The native follow-up has Murakumo, Kusanagi targeting Ritual, then Zohah.
        f.Chain(boss, 2);
        f.Chain(kusa);
        Assert(f.Pick(HintMsg.AddToHand, boss, trap, ritual) == Ritual, "Kusanagi targets Ritual" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
        Assert(f.Accept(zohah), "Zohah can trigger after release with Aron on the field" + label);
        f.Chain(zohah);
        if (branch == "Ash")
        {
            f.Chain(f.Add(14558127, L.Grave, 1));
            f.Solve(4);
            f.Solve(3, true);
            Assert(f.Bot.Hand.Count == 0 && !f.ai.HaveSelectedCards(), "stopped Zohah has no search or send" + label);
        }
        else
        {
            f.duel.SolvingChainIndex = 3;
            f.Add(0, L.Hand, 1); // Observed opposing draw only.
            Assert(f.DeckPick(HintMsg.AddToHand, Keurse, Nunu, Nauya) == Nauya, "Zohah finds Nauya" + label);
            var found = f.Add(Nauya, L.Hand);
            Assert(f.Pick(HintMsg.ToGrave, found) == Nauya, "send the sole added Nauya by effect" + label);
            f.Move(found, L.Grave);
            f.Solve(3);
        }
        f.duel.SolvingChainIndex = 2;
        f.Move(ritual, L.Hand);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.Bot.Hand.Single() == ritual && f.DeckPick(HintMsg.AddToHand, Aramasa, Prayers, Ritual) == Prayers
            && f.ai.OnSelectYesNo(Murakumo * 16 + 4), "retain Ritual and the Murakumo follow-up" + label);
        f.Solve(1);
    }

    private void DragonLink(int id, ClientCard target, L source = L.Hand)
    {
        // The announced activation supplies the ID and location, with no description.
        Chain(Add(id, source, 1), -id * 16);
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.ChainTargets.Add(target);
        duel.LastChainTargets.Clear();
        duel.LastChainTargets.Add(target);
    }

    private static void BystialOverPrayers(int id, bool reverse, string branch)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var trap = f.Add(Purification, L.Grave);
        foreach (int snake in new[] { Nauya, Nunu, Zohah, Keurse }) f.Add(snake, L.Grave);
        var aron = f.Add(Aron, L.Grave);
        var tokens = Enumerable.Range(0, 4).Select(i => f.Add(Token, L.MonsterZone)).ToArray();
        if (id == 6637331) f.Add(33854624, L.MonsterZone, 1);
        f.Add(NightSword, L.Hand);
        var prayer = f.Add(Prayers, L.Hand);
        f.Move(prayer, L.SpellZone);
        f.Chain(prayer);
        f.DragonLink(id, branch == "foreign" ? f.Add(Aron, L.Grave, 1) : aron);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        if (branch == "foreign" || id == 0)
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "skip a foreign target or unidentified hand link, " + branch);
            return;
        }
        Assert(reply == 0, "save Aron from " + branch + " over Prayers");
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var targets = f.Bot.Graveyard.Where(c => c.IsMonster()).ToList();
        if (reverse) targets.Reverse();
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aron,
            "target the threatened Aron among five reptiles, " + branch);
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        if (branch == "Crow")
        {
            f.BanishThreat(aron, true);
            f.duel.SolvingChainIndex = 4;
            f.Move(aron, L.Removed);
            f.Solve(4);
            f.duel.SolvingChainIndex = 3;
            Assert(f.ai.Executor.OnSelectCard(tokens, 1, 1, HintMsg.Release, false) == null
                && f.Bot.GetMonsterCount() == 4, "Crow removing Aron prevents a token release");
        }
        else
        {
            f.duel.SolvingChainIndex = 3;
            f.Move(aron, L.MonsterZone, 4);
            var paid = f.ai.OnSelectCard(tokens, 1, 1, HintMsg.Release, false).Single();
            Assert(tokens.Contains(paid), "pay one offered token after Aron returns, " + branch);
            f.duel.RemoveCard(L.MonsterZone, paid, 0, paid.Sequence);
        }
        f.Solve(3);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Futsu, Habakiri, Aramasa) == Habakiri && !f.ai.HaveSelectedCards(),
            "retain the original Prayers search, " + branch);
        f.Add(Habakiri, L.Hand);
        f.Solve(1);
    }

    private static void BaldrakeAfterRitual(bool reverse, bool spare, bool grave)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var trap = f.Add(Purification, L.Grave);
        var sword = f.Add(NightSword, L.Hand);
        f.Add(Ritual, L.Grave);
        var aron = f.Add(Aron, L.Grave);
        var zohah = spare ? f.Add(Zohah, L.MonsterZone) : null;
        var boss = f.Add(Murakumo, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        if (grave) f.DragonLink(6637331, boss, L.Grave);
        else f.DragonLink(72656408, aron);
        var offers = reverse ? new[] { trap, boss } : new[] { boss, trap };
        int reply = f.ai.OnSelectChain(offers, offers.Select(c => c.Id * 16 + 1).ToArray(), new[] { false, false });
        if (!spare || grave)
        {
            Assert(reply >= 0 && offers[reply] == boss, "retain Murakumo against "
                + (grave ? "Druiswurm's field removal" : "Baldrake with no spare release"));
            return;
        }
        Assert(reply >= 0 && offers[reply] == trap, "save Aron from Baldrake before Murakumo, reversed " + reverse);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, aron) == Aron, "Baldrake's target is the sole revival");
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        f.duel.SolvingChainIndex = 2;
        f.Move(aron, L.MonsterZone, 2);
        Assert(f.Pick(HintMsg.Release, reverse ? new[] { zohah, boss } : new[] { boss, zohah }) == Zohah,
            "release Zohah and preserve Murakumo against Baldrake");
        f.Move(zohah, L.Grave);
        f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();

        // The yes/no trigger can have a generic description before the
        // announced link identifies the exchange at offset zero.
        Assert(f.ai.OnSelectEffectYn(zohah, -1), "take Zohah's generic trigger after saving Aron from Baldrake");
        Assert(f.ai.Executor.OnSelectCard(new[] { sword }, 1, 1, HintMsg.ToGrave, false) == null,
            "the exchange takes no recovery cost before chain notification");
        f.Chain(zohah);
        Assert(f.ai.Executor.OnSelectCard(new[] { sword }, 1, 1, HintMsg.ToGrave, false) == null,
            "the announced Zohah trigger takes no recovery cost");
        f.duel.SolvingChainIndex = 1;
        f.Add(0, L.Hand, 1); // Only the opposing draw is observed.
        Assert(f.DeckPick(HintMsg.AddToHand, Keurse, Nunu, Nauya) == Nauya, "the announced exchange finds Nauya");
        var nauya = f.Add(Nauya, L.Hand);
        var hand = reverse ? new[] { sword, nauya } : new[] { nauya, sword };
        Assert(f.Pick(HintMsg.ToGrave, hand) == NightSword, "send Night Sword by effect and keep Nauya");
        f.Move(sword, L.Grave);
        f.Solve(1);
        Assert(f.Bot.Hand.Single() == nauya && !f.ai.HaveSelectedCards()
            && f.ai.Executor.OnSelectCard(new[] { nauya }, 1, 1, HintMsg.ToGrave, false) == null,
            "the resolved exchange leaves no pending send");
    }

    private static void ZohahIgnitionControl()
    {
        var f = new OgdoadicChecks();
        var zohah = f.Add(Zohah, L.Grave);
        f.Add(Aron, L.MonsterZone);
        f.Add(NightSword, L.Hand);
        Assert(!f.Accept(zohah, 1), "decline explicit Zohah recovery when Night Sword can already be summoned");
        f = new OgdoadicChecks();
        zohah = f.Add(Zohah, L.MonsterZone);
        f.Add(Nauya, L.Hand);
        f.Move(zohah, L.Grave);
        Assert(!f.ai.OnSelectEffectYn(zohah, -1) && !f.ai.HaveSelectedCards(),
            "decline the exchange with Nauya in hand and no Aron on the field");
    }

    private static void MagnamhutAfterDaybreak(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var trap = f.Add(Purification, L.Grave);
        foreach (int snake in new[] { Nauya, Nunu, Zohah, Keurse, Aron }) f.Add(snake, L.Grave);
        var boss = f.Add(Murakumo, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        var tokens = Enumerable.Range(0, 4).Select(i => f.Add(Token, L.MonsterZone)).ToArray();
        f.Add(NightSword, L.Hand);
        if (branch == "unrelated")
        {
            var prayer = f.Add(Prayers, L.Hand);
            f.Move(prayer, L.SpellZone);
            f.Chain(prayer);
        }
        else f.Chain(boss, 2);
        f.DragonLink(33854624, boss);
        if (branch == "negated") f.duel.NegatedChainIndexList.Add(1);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        if (branch == "unrelated" || branch == "negated")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "skip a Murakumo rescue over a " + branch + " link");
            return;
        }
        Assert(reply == 0, "save the searching Murakumo from Magnamhut after Daybreak");
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var targets = f.Bot.Graveyard.Where(c => c.IsMonster()).ToList();
        if (reverse) targets.Reverse();
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == boss,
            "target the searching Murakumo over Aron, reversed " + reverse);
        f.duel.CurrentChainInfo.Last().Targets.Add(boss);
        if (branch == "Crow")
        {
            f.BanishThreat(boss, true);
            f.duel.SolvingChainIndex = 4;
            f.Move(boss, L.Removed);
            f.Solve(4);
            f.duel.SolvingChainIndex = 3;
            Assert(f.ai.Executor.OnSelectCard(tokens, 1, 1, HintMsg.Release, false) == null,
                "Crow leaves all four tokens after removing Murakumo");
        }
        else
        {
            f.duel.SolvingChainIndex = 3;
            f.Move(boss, L.MonsterZone, 4);
            var paid = f.ai.OnSelectCard(tokens, 1, 1, HintMsg.Release, false).Single();
            Assert(tokens.Contains(paid), "one token pays for the revived Murakumo");
            f.duel.RemoveCard(L.MonsterZone, paid, 0, paid.Sequence);
        }
        f.Solve(3);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers, Saji) == Prayers && !f.ai.HaveSelectedCards(),
            "the original Murakumo still searches Prayers, " + branch);
        f.Add(Prayers, L.Hand);
        f.Solve(1);
    }

    // After Purification and Prayers, Baldrake can tribute Druiswurm
    // for the hand Ritual. Saji cannot make a direct attack this turn.
    private static void RitualFacingBaldrake(bool held, bool reverse, string branch = "recover")
    {
        var f = new OgdoadicChecks();
        if (branch == "reset")
        {
            f.Chain(Card(72656408, L.MonsterZone, 1), 1);
            f.Solve(1);
        }
        f.duel.Turn = 7;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        if (branch == "spent" || branch == "spent Druiswurm" || branch == "hand")
        {
            if (branch == "spent") f.Chain(Card(72656408, L.MonsterZone, 1), 1);
            else f.Chain(Card(6637331, branch == "hand" ? L.Hand : L.Grave, 1), description: 0);
            f.Solve(1, branch == "spent");
        }
        f.Bot.LifePoints = 2000;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 5700;
        for (int i = 1; i <= 2; i++)
        {
            if (branch != "empty") f.Add(0, L.Hand, 1);
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        f.Add(18144506, L.Grave, 1);
        f.Add(14558127, L.Grave, 1);
        var baldrake = f.Add(72656408, L.MonsterZone, 1);
        f.Add(33854624, L.MonsterZone, 1);
        var druiswurm = branch == "no Druiswurm" ? null : f.Add(6637331, L.MonsterZone, 1);
        if (branch == "missing") f.Move(f.Add(Kusanagi, L.Grave), L.Removed);
        if (branch == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(baldrake, 1);
        f.Add(24224830, L.Grave);
        if (!held) f.Add(24224830, L.Grave);
        f.Add(NightSword, L.Grave);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == King), L.Grave);
        var haba = f.Add(Habakiri, L.Grave);
        var prayer = f.Add(Prayers, L.Grave);
        foreach (int id in new[] { Zohah, Aramasa, Nunu, Purification, Nunu })
            f.Move(f.Add(id, L.Grave), L.Removed);
        var aramasa = f.Add(Aramasa, L.Grave);
        var saji = f.Add(Saji, L.Grave);
        f.Move(aramasa, L.MonsterZone, 1);
        foreach (var source in new[] { Card(Nunu, L.Hand), Card(Nunu, L.Grave), Card(Purification, L.Grave),
            aramasa, Card(Habakiri, L.Hand), saji })
        {
            f.Chain(source);
            f.Solve(1);
        }
        f.Chain(Card(Prayers, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        f.Move(saji, L.MonsterZone, 2);
        f.Solve(1);
        f.Chain(haba, 2);
        f.Solve(1);
        foreach (var summoned in new[] { Card(Nunu, L.MonsterZone), aramasa, saji, saji })
        {
            f.duel.SummoningCards.Add(summoned);
            f.ai.OnSpSummoned();
            f.duel.SummoningCards.Clear();
        }
        var aron = f.Add(Aron, L.Hand);
        var boss = f.Add(Murakumo, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        var futsu = held ? f.Add(Futsu, L.Hand) : Card(Futsu, L.Deck);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(aron);
        menu.MonsterSetableCards.Add(aron);
        var extras = new[] { Knight, Knight, 8602351, Masquerena, Lizardose, Lizardose, King, King };
        if (reverse) Array.Reverse(extras);
        foreach (int id in extras)
        {
            if (id == King && branch == "unavailable") continue;
            var extra = f.Bot.ExtraDeck.First(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c));
            extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(extra);
        }
        Offer(menu, ritual, 0, Ritual * 16);
        menu.SpellSetableCards.Add(ritual);
        string label = ", " + branch + ", Futsu in " + futsu.Location + ", reversed " + reverse;
        var action = f.ai.OnSelectIdleCmd(menu);
        if (branch != "recover" && branch != "Crow" && branch != "Impulse" && branch != "hand" && branch != "reset")
        {
            Assert(action.Action == A.Activate && action.Index == 0 && !f.ai.HaveSelectedCards(),
                "keep Ritual first when the King line is unnecessary or unavailable" + label);
            return;
        }
        Assert(action.Action == A.SpSummon && action.Index >= 0 && action.Index < menu.SpecialSummonableCards.Count
            && menu.SpecialSummonableCards[action.Index].IsCode(King),
            "make King before exposing Murakumo to Baldrake and Druiswurm" + label);
        var king = menu.SpecialSummonableCards[action.Index];
        var pair = reverse ? new[] { saji, aramasa } : new[] { aramasa, saji };
        var chosen = f.ai.OnSelectCard(pair, 2, 2, HintMsg.XyzMaterial, true);
        Assert(chosen.Count == 2 && chosen.Contains(aramasa) && chosen.Contains(saji),
            "overlay only the two spent searchers" + label);
        f.ai.CleanSelectMaterials();
        foreach (var material in chosen)
        {
            f.Move(material, L.Overlay);
            king.RawOverlays.Add(material.RawId);
        }
        f.Move(king, L.MonsterZone, 2);
        f.duel.SummoningCards.Add(king);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        f.Chain(baldrake, 1);
        f.duel.RemoveCard(L.MonsterZone, druiswurm, 1, druiswurm.Sequence);
        f.duel.AddCard(L.Grave, druiswurm, 1, 0, druiswurm.Position, druiswurm.Id);
        f.duel.CurrentChainInfo.Last().Targets.Add(king);
        f.duel.SolvingChainIndex = 1;
        f.Move(king, L.Removed);
        king.RawOverlays.Clear();
        foreach (var material in chosen) f.Move(material, L.Grave);
        f.Solve(1);

        menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SpellSetableCards.Add(ritual);
        Offer(menu, ritual, 0, Ritual * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        var modes = new[] { Ritual * 16 + 1, Ritual * 16 + 2 };
        if (reverse) Array.Reverse(modes);
        Assert(action.Action == A.Activate && action.Index == 0
            && modes[f.ai.OnSelectOption(modes)] == Ritual * 16 + 2, "use the hand Ritual after losing King" + label);
        f.Move(ritual, L.SpellZone, 2);
        f.Chain(ritual);
        if (branch == "Impulse")
        {
            var impulse = enemy.SpellZone[1] = Card(40366667, L.SpellZone, 1);
            impulse.Sequence = 1;
            f.Chain(impulse);
            f.Solve(2);
            f.Solve(1, true);
            f.Move(ritual, L.Grave);
            Assert(f.Bot.HasInDeck(Kusanagi) && boss.Location == L.Hand && !f.ai.HaveSelectedCards(),
                "Dominus Impulse stops the hand Ritual before either material is taken" + label);
            return;
        }
        f.duel.SolvingChainIndex = 1;
        var summons = held ? new[] { boss, futsu } : new[] { boss };
        if (reverse) Array.Reverse(summons);
        Assert(f.ai.OnSelectCard(summons, 1, 1, HintMsg.SpSummon, false).Single() == boss,
            "summon Murakumo against the two remaining Bystials" + label);
        var kusa = Card(Kusanagi, L.Deck);
        var nunu = Card(Nunu, L.Deck);
        var materials = new List<ClientCard> { kusa, Card(Nauya, L.Deck), Card(Nauya, L.Deck), Card(Nauya, L.Deck),
            nunu, Card(Keurse, L.Deck), Card(Habakiri, L.Deck), Card(Habakiri, L.Deck), aron };
        materials.Insert(held ? 8 : 6, futsu);
        if (reverse) materials.Reverse();
        Assert(f.ai.OnSelectCard(materials, 1, 1, HintMsg.Release, false).Single() == kusa,
            "release the offered deck Kusanagi first" + label);
        var remaining = materials.Where(c => c != kusa && c.Level == 4).ToList();
        Assert(f.ai.OnSelectCard(remaining, 1, 1, HintMsg.Release, true).Single() == nunu,
            "complete the eight levels with deck Nunu" + label);
        kusa = f.Add(Kusanagi, L.Grave);
        f.Add(Nunu, L.Grave);
        f.Move(boss, L.MonsterZone, 2);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        var triggers = reverse ? new[] { boss, kusa } : new[] { kusa, boss };
        int reply = f.ai.OnSelectChain(triggers, triggers.Select(c => c.Id * 16).ToArray(), new[] { false, false });
        Assert(reply >= 0 && triggers[reply] == boss, "start with Murakumo's wipe" + label);
        f.Chain(boss);
        Assert(f.ai.OnSelectChain(new[] { kusa }, new[] { Kusanagi * 16 }, new[] { false }) == 0,
            "chain Kusanagi to Murakumo" + label);
        f.Chain(kusa);
        var targets = new[] { ritual, saji, aramasa, prayer, haba, f.Bot.Banished.Single(c => c.Id == Purification),
            f.Bot.Banished.Single(c => c.Id == Aramasa) };
        if (reverse) Array.Reverse(targets);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.AddToHand, false).Single() == ritual,
            "target Ritual before resolving Kusanagi" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
        if (branch == "Crow")
        {
            f.Chain(Card(24508238, L.Hand, 1));
            f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
            f.duel.SolvingChainIndex = 3;
            f.Move(ritual, L.Removed);
            f.Solve(3);
        }
        else
        {
            f.duel.SolvingChainIndex = 2;
            f.Move(ritual, L.Hand);
        }
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        foreach (var enemyCard in enemy.GetMonsters().ToArray())
        {
            f.duel.RemoveCard(L.MonsterZone, enemyCard, 1, enemyCard.Sequence);
            f.duel.AddCard(L.Grave, enemyCard, 1, 0, enemyCard.Position, enemyCard.Id);
        }
        f.Solve(1);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        if (branch == "Crow")
        {
            Assert(f.ai.OnSelectIdleCmd(menu).Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
                "do not expect a second Ritual after Crow removes the target" + label);
            return;
        }
        menu.SpellSetableCards.Add(ritual);
        Offer(menu, ritual, 0, Ritual * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 0, "use the recovered Ritual for a deck summon" + label);
        f.Move(ritual, L.SpellZone, 2);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        var deck = held ? new[] { Habakiri, Habakiri } : new[] { Futsu, Habakiri, Habakiri };
        if (reverse) Array.Reverse(deck);
        var payments = held ? new[] { aron, futsu, boss } : new[] { aron, boss };
        if (reverse) Array.Reverse(payments);
        Assert(f.DeckPick(HintMsg.SpSummon, deck) == (held ? Habakiri : Futsu)
            && f.ai.OnSelectCard(payments, 1, 1, HintMsg.Release, false).Single() == aron && !f.ai.HaveSelectedCards(),
            "pay Aron for the deck Ritual and preserve Murakumo" + label);
    }

    private static void KusanagiAgainstBaldrake(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var kusa = f.Add(Kusanagi, L.MonsterZone);
        var trap = f.Add(Purification, L.Grave);
        var ritual = branch == "missing" ? null : f.Add(Ritual, branch == "spent" ? L.Grave : L.Hand);
        var aron = f.Add(Aron, ritual == null ? L.Grave : L.Hand);
        f.Add(Zohah, L.Hand);
        if (branch == "spent")
        {
            f.Chain(kusa);
            f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
            f.duel.SolvingChainIndex = 1;
            f.Move(ritual, L.Hand);
            f.Solve(1);
        }
        if (ritual != null)
        {
            f.Move(ritual, L.SpellZone);
            f.Chain(ritual);
            f.duel.SolvingChainIndex = 1;
            f.Move(aron, L.Grave);
        }
        var boss = f.Add(Murakumo, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        if (ritual != null)
        {
            f.Solve(1);
            f.Move(ritual, L.Grave);
        }
        // Baldrake is still in hand. A last-card Crow leaves none to discard.
        if (branch == "Crow") f.BanishThreat(aron, true);
        else f.DragonLink(72656408, aron);
        var offers = reverse ? new[] { trap, boss } : new[] { boss, trap };
        int reply = f.ai.OnSelectChain(offers, offers.Select(c => c.Id * 16 + 1).ToArray(), new[] { false, false });
        if (branch != "live")
        {
            Assert(reply >= 0 && offers[reply] == boss, "keep Murakumo's response with " + branch + " Kusanagi line");
            return;
        }
        Assert(reply >= 0 && offers[reply] == trap, "save Aron from Baldrake using a live Kusanagi");
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, aron) == Aron, "revive Baldrake's target before paying Kusanagi");
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        f.duel.SolvingChainIndex = 2;
        f.Move(aron, L.MonsterZone, 2);
        var costs = reverse ? new[] { boss, kusa } : new[] { kusa, boss };
        Assert(f.ai.Executor.OnSelectCard(costs, 1, 1, HintMsg.ToGrave, false) == null
            && f.Pick(HintMsg.Release, costs) == Kusanagi, "release Kusanagi and keep Murakumo, reversed " + reverse);
        f.Move(kusa, L.Grave);
        f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert(f.Accept(kusa), "use Kusanagi after the rescue chain ends");
        f.Chain(kusa);
        Assert(f.Pick(HintMsg.AddToHand, trap, ritual) == Ritual, "recover Ritual ahead of banished Purification");
        f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
        f.duel.SolvingChainIndex = 1;
        f.Move(ritual, L.Hand);
        f.Solve(1);
    }

    private static void FutsuAgainstBaldrake(string branch)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var trap = f.Add(Purification, L.Grave);
        bool proper = branch != "unconfirmed";
        var aron = f.Add(Aron, proper ? L.Hand : L.Grave);
        ClientCard futsu;
        if (proper)
        {
            var ritual = f.Add(Ritual, L.Hand);
            f.Move(ritual, L.SpellZone);
            f.Chain(ritual);
            f.duel.SolvingChainIndex = 1;
            f.Move(aron, L.Grave);
            futsu = f.Add(Futsu, L.MonsterZone);
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
            f.Solve(1);
            f.Move(ritual, L.Grave);
        }
        else futsu = f.Add(Futsu, L.MonsterZone); // No proof of a proper summon in this snapshot.
        if (branch == "spent" || branch == "Droll")
        {
            var prayer = f.Add(Prayers, L.Hand);
            f.Move(prayer, L.SpellZone);
            f.Chain(prayer);
            if (branch == "spent") f.Move(futsu, L.Grave);
            f.duel.SolvingChainIndex = 1;
            f.Add(Habakiri, L.Hand);
            f.Solve(1);
            f.Move(prayer, L.Grave);
            if (branch == "Droll") f.Resolve(94145021);
            else
            {
                f.Chain(futsu, 1);
                f.duel.SolvingChainIndex = 1;
                f.Add(Ritual, L.Hand);
                f.Move(futsu, L.MonsterZone);
                f.Solve(1);
            }
        }
        f.DragonLink(72656408, aron);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        if (branch != "live")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "keep Futsu when it cannot return, " + branch);
            return;
        }
        Assert(reply == 0, "save Aron from Baldrake using a live Futsu");
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, aron) == Aron, "revive the sole offered Aron before releasing Futsu");
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        f.duel.SolvingChainIndex = 2;
        f.Move(aron, L.MonsterZone, 1);
        Assert(f.Pick(HintMsg.Release, futsu) == Futsu, "release the original Futsu");
        f.Move(futsu, L.Grave);
        f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert(f.Accept(futsu, 1), "released Futsu starts a new chain");
        f.Chain(futsu, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers, Saji) == Prayers, "Futsu finds Prayers");
        f.Add(Prayers, L.Hand);
        Assert(f.ai.OnSelectYesNo(Futsu * 16 + 2), "accept Futsu's return after the search");
        f.Move(futsu, L.MonsterZone);
        f.Solve(1);
        Assert(f.Bot.MonsterZone[0] == futsu && f.Bot.MonsterZone[1] == aron && !f.ai.HaveSelectedCards(),
            "Futsu returns beside the saved Aron");
    }

    // After Duster and an interrupted Ritual, King has already detached
    // Night Sword. Purification can revive it before releasing King.
    // After the first King falls in battle, Baldrake banishes Aron.
    // Its field effect then threatens the second King before ignition.
    // Baldrake's hand effect targets the Aramasa milled by the first
    // Nunu. Only the second, normally summoned Nunu is available to release.
    // The second Ritual gives enough direct damage before King's search
    // or the Aron revival. Prayers prevents only its own Saji from attacking directly.
    // Labrynth, turn two. The 8100 attack total is already available
    // without enabling a Keurse revival from the opponent's empty grave.
    // Kusanagi returned Ritual after the hand summon. The field is now
    // clear, but Murakumo and King alone are 200 short of direct damage.
    private static void HandFutsuAfterWipe(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7000;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = branch == "enough" ? 5500 : branch == "exact" ? 7900 : 5700;
        for (int i = 1; i <= 3; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        f.Add(33854624, L.Grave, 1);
        var dragon = f.Add(72656408, L.MonsterZone, 1);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        foreach (int id in new[] { 24224830, NightSword, Zohah, Nunu, Lily, Habakiri, Prayers })
            f.Add(id, L.Grave);
        foreach (int id in new[] { Aron, Purification })
            f.Move(f.Add(id, L.Grave), L.Removed);
        for (int i = 0; i < 2; i++)
            f.Move(f.Bot.ExtraDeck.First(c => c.Id == King), L.Grave);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        var nauya = f.Add(Nauya, L.Overlay);
        var aramasa = f.Add(Aramasa, L.Overlay);
        king.RawOverlays.Add(nauya.RawId);
        king.RawOverlays.Add(aramasa.RawId);
        f.Move(king, L.MonsterZone, 2);
        foreach (var source in new[] { Card(Nunu, L.Hand), Card(Nunu, L.Grave), Card(Nauya, L.MonsterZone),
            Card(Lily, L.SpellZone), Card(Aramasa, L.MonsterZone), Card(Habakiri, L.Hand), Card(Saji, L.Grave) })
        {
            f.Chain(source);
            f.Solve(1);
        }
        var saji = f.Add(Saji, L.Grave);
        f.Chain(Card(Prayers, L.SpellZone));
        f.duel.SolvingChainIndex = 1;
        f.Move(saji, L.MonsterZone, 0);
        f.Solve(1);
        f.Chain(Card(Habakiri, L.Grave), 2);
        f.Solve(1);
        var futsu = f.Add(Futsu, L.Hand);
        var boss = f.Add(Murakumo, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        string label = ", " + branch + ", reversed " + reverse;
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, ritual, 1, Ritual * 16);
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate
            && f.ai.OnSelectOption(new[] { Ritual * 16 + 1, Ritual * 16 + 2 }) == 1,
            "use Ritual from hand before the wipe" + label);
        f.Move(ritual, L.SpellZone);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        var kusanagi = f.Add(Kusanagi, L.Grave);
        f.Move(saji, L.Grave);
        f.Move(boss, L.MonsterZone, 1);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        f.Chain(boss);
        f.Chain(kusanagi);
        f.duel.SolvingChainIndex = 2;
        f.Move(ritual, L.Hand);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        f.duel.RemoveCard(L.MonsterZone, dragon, 1, dragon.Sequence);
        f.duel.AddCard(L.Grave, dragon, 1, 0, dragon.Position, dragon.Id);
        f.Solve(1);

        bool full = branch == "full";
        var payment = futsu;
        if (full)
        {
            payment = f.Add(Keurse, L.MonsterZone);
            foreach (var c in new[] { payment, f.Add(Token, L.MonsterZone), f.Add(Token, L.MonsterZone) })
                c.Position = (int)CardPosition.FaceUpDefence;
        }
        menu = f.Menu();
        menu.CanBattlePhase = true;
        if (!full)
        {
            foreach (int id in new[] { Knight, Knight, 8602351, Masquerena, Lizardose, Lizardose })
            {
                var extra = f.Bot.ExtraDeck.First(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c));
                extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(extra);
            }
            if (!reverse) Offer(menu, king, 0, King * 16);
        }
        menu.SpellSetableCards.Add(ritual);
        if (branch != "absent") Offer(menu, ritual, 1, Ritual * 16);
        if (reverse && !full) Offer(menu, king, 0, King * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        if (branch == "enough")
        {
            Assert(action.Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
                "keep Futsu and Ritual when existing attackers suffice" + label);
            return;
        }
        if (branch == "absent")
        {
            Assert(action.Action == A.Activate && action.Index == 0 && !f.ai.HaveSelectedCards(),
                "take King when Ritual is unavailable" + label);
            return;
        }
        Assert(action.Action == A.Activate && action.Index == 1 && !f.ai.HaveSelectedCards(),
            "use the recovered Ritual before an extension can return a blocker" + label);
        f.Move(ritual, L.SpellZone);
        f.Chain(ritual);
        if (branch == "Ash")
        {
            f.Chain(Card(14558127, L.Hand, 1));
            f.Solve(2);
            f.Solve(1, true);
            f.Move(ritual, L.Grave);
            menu = f.Menu();
            menu.CanBattlePhase = true;
            Offer(menu, king, 0, King * 16);
            action = f.ai.OnSelectIdleCmd(menu);
            Assert(futsu.Location == L.Hand && boss.Location == L.MonsterZone && f.Bot.GetMonsterCount() == 2
                && action.Action == A.Activate && action.Index == 0 && !f.ai.HaveSelectedCards()
                && f.Pick(HintMsg.RemoveXyz, aramasa, nauya) == Nauya,
                "Ash stops the deck summon before payment and King can still detach Nauya" + label);
            return;
        }
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Habakiri, Habakiri) == Habakiri,
            "choose Habakiri from the remaining deck summons" + label);
        var costs = reverse ? new[] { payment, boss } : new[] { boss, payment };
        Assert(f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, true).Single() == payment
            && !f.ai.HaveSelectedCards(), "release Futsu in hand or free a full zone with Keurse" + label);
        f.Move(payment, L.Grave);
        var summoned = f.Add(Habakiri, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(summoned, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        if (!full)
        {
            f.Chain(futsu, 1);
            f.duel.SolvingChainIndex = 1;
            Assert(f.DeckPick(HintMsg.AddToHand, Ritual, Prayers, Prayers, Aramasa, Habakiri) == Prayers,
                "Futsu finds Prayers after paying for Habakiri" + label);
            f.Add(Prayers, L.Hand);
            f.Solve(1);
        }
        menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, king, 0, King * 16);
        if (!full) menu.SpellSetableCards.Add(f.Bot.Hand.First(c => c.Id == Prayers));
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
            "enter battle only after Habakiri joins King and Murakumo" + label);
    }

    private static void KeepNunuBeforeLabrynth(bool trapsOnly)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7200;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 8000;
        for (int i = 0; i < 4; i++) f.Add(0, L.Hand, 1);
        if (trapsOnly)
        {
            f.Add(6351147, L.Grave, 1);
            f.Add(30748475, L.Grave, 1);
        }
        else
        {
            var set = enemy.SpellZone[4] = Card(0, L.SpellZone, 1);
            set.Sequence = 4;
            set.Position = (int)CardPosition.FaceDown;
        }
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        var ritual = f.Add(Ritual, L.Hand);
        var maxx = f.Add(23434538, L.Hand);
        f.Add(14558127, L.Hand);
        var prayers = f.Add(Prayers, L.Hand);
        f.Add(14558127, L.Hand);
        foreach (int id in new[] { Prayers, Saji, Kusanagi, Ritual, 14558127, Zohah, Aramasa, Keurse, Nauya })
            f.Add(id, L.Grave);
        foreach (int id in new[] { King, Spider, Lizardose })
            f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
        f.Move(f.Add(Daybreak, L.Grave), L.Removed);
        var nunu = f.Add(Nunu, L.Hand);
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        f.Solve(1);
        var nauya = f.Add(Nauya, L.MonsterZone);
        nauya.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Attack").SetValue(nauya, 500);
        f.Add(Murakumo, L.MonsterZone);
        f.Add(Aron, L.MonsterZone);
        f.Add(Habakiri, L.MonsterZone);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        foreach (int id in new[] { Knight, Knight, 8602351, Masquerena, Unicorn, Unicorn, Lizardose })
        {
            var extra = f.Bot.ExtraDeck.First(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c));
            extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(extra);
        }
        ritual.ActionIndex[4] = 0;
        prayers.ActionIndex[4] = 1;
        menu.SpellSetableCards.Add(ritual);
        menu.SpellSetableCards.Add(prayers);
        Offer(menu, maxx, 0, 23434538 * 16);
        Offer(menu, nunu, 1, Nunu * 16 + 1);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 1 && !f.ai.HaveSelectedCards(),
            "keep Nunu before Battle with no opposing revival target, traps only " + trapsOnly);
    }

    private static void MurakumoWithPartners(string branch, int life, bool battle, bool reverse = false)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7000;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = life;
        for (int i = 1; i <= 3; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        bool sajiLine = branch == "Saji" || branch == "before Aron";
        bool before = branch == "before Aron" || branch == "before King";
        bool full = sajiLine || before || branch == "King";
        f.Add(33854624, L.Grave, 1);
        if (!sajiLine) f.Add(72656408, L.Grave, 1);
        var boss = f.Add(Murakumo, L.Grave);
        var partner = branch == "before Aron" ? null : f.Add(branch == "Habakiri" ? Habakiri : Futsu, before ? L.Hand : L.Grave);
        var ritual = f.Add(Ritual, before ? L.Hand : L.Grave);
        var aron = f.Add(Aron, before ? L.Hand : L.Grave);
        var zohah = f.Add(Zohah, L.Grave);
        ClientCard king = null;
        ClientCard saji = null;
        if (sajiLine)
        {
            var aramasa = f.Add(Aramasa, L.Grave);
            f.Move(aramasa, L.MonsterZone, 1);
            saji = f.Add(Saji, L.Grave);
            f.Chain(Card(Prayers, L.SpellZone));
            f.duel.SolvingChainIndex = 1;
            f.Move(saji, L.MonsterZone, 2);
            f.Solve(1);
        }
        else
        {
            f.Move(aron, L.Removed);
            king = f.Bot.ExtraDeck.First(c => c.Id == King);
            king.RawOverlays.Add(f.Add(Nauya, L.Overlay).RawId);
            king.RawOverlays.Add(f.Add(Aramasa, L.Overlay).RawId);
            f.Move(king, L.MonsterZone, 2);
        }
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        if (branch == "boss restricted") f.Chain(Card(Prayers, L.SpellZone));
        else f.Chain(boss, 2);
        f.duel.SolvingChainIndex = 1;
        f.Move(boss, L.MonsterZone, branch == "before King" ? 1 : 3);
        f.Solve(1);
        if (!before)
        {
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(partner, 1);
            if (branch == "partner restricted")
            {
                f.Chain(Card(Prayers, L.SpellZone));
                f.duel.SolvingChainIndex = 1;
            }
            f.Move(partner, L.MonsterZone, sajiLine ? 0 : 1);
            if (branch == "partner restricted") f.Solve(1);
        }
        if (branch == "defense") partner.Position = (int)CardPosition.FaceUpDefence;
        if (branch == "spent") partner.Attacked = true;
        if (branch == "lowered") typeof(ClientCard).GetProperty("Attack").SetValue(partner, 199);
        if (branch == "blocker") f.Add(0, L.MonsterZone, 1).Position = (int)CardPosition.FaceDownDefence;
        if (branch == "backrow") enemy.SpellZone[0] = Card(82732705, L.SpellZone, 1);
        if (branch == "locked" || branch == "negated")
        {
            var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
            f.Move(sp, L.MonsterZone, 5);
            f.Chain(sp);
            f.Solve(1, branch == "negated");
        }
        var menu = f.Menu();
        menu.CanBattlePhase = branch != "closed";
        if (full)
        {
            var offers = new List<int> { Knight, Knight, 8602351, Masquerena };
            if (branch != "before King") offers.AddRange(new[] { Unicorn, Unicorn });
            offers.AddRange(new[] { Lizardose, Lizardose });
            if (sajiLine) offers.AddRange(new[] { King, King });
            if (reverse) offers.Reverse();
            foreach (int id in offers)
            {
                var extra = f.Bot.ExtraDeck.First(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c));
                extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
                menu.SpecialSummonableCards.Add(extra);
            }
            if (sajiLine && !before) Offer(menu, aron, 0, Aron * 16);
            else Offer(menu, sajiLine ? zohah : king, 0, sajiLine ? Zohah * 16 + 1 : King * 16);
            if (before) Offer(menu, ritual, 1, Ritual * 16);
        }
        if (!sajiLine || before)
        {
            var set = before ? ritual : f.Add(Prayers, L.Hand);
            set.ActionIndex[4] = 0;
            menu.SpellSetableCards.Add(set);
        }
        string label = ", " + branch + ", " + life + " LP, reversed " + reverse;
        if (sajiLine)
            Assert(!f.ai.Executor.OnSelectBattleDirectAttack(saji, true)
                && f.ai.Executor.OnSelectBattleDirectAttack(f.Bot.MonsterZone[1], true),
                "only Saji is restricted by Prayers" + label);
        Assert(!boss.CanDirectAttack && (partner == null || !partner.CanDirectAttack), "no attack flags in Main Phase" + label);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert((action.Action == A.ToBattlePhase) == battle && (!battle || !f.ai.HaveSelectedCards()),
            "choose Battle only with enough unrestricted direct damage before extending" + label);
        if (!battle) return;
        f.duel.Phase = DuelPhase.BattleStep;
        f.ai.OnNewPhase();
        var attacks = new BattlePhase { CanMainPhaseTwo = true };
        var available = f.Bot.GetFaceupMonsters().Where(c => c != saji && c.IsAttack() && !c.Attacked).ToList();
        if (reverse) available.Reverse();
        if (branch == "narrow") available.Remove(boss);
        foreach (var c in available)
        {
            c.CanDirectAttack = true;
            c.ActionIndex[1] = attacks.AttackableCards.Count;
            attacks.AttackableCards.Add(c);
        }
        var attack = f.ai.OnSelectBattleCmd(attacks);
        Assert(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index >= 0
            && attack.Index < available.Count && f.ai.Executor.OnSelectBattleDirectAttack(available[attack.Index], true),
            "recheck the direct attackers offered in Battle" + label);
    }

    // After Baldrake banishes Murakumo, the recovered Ritual and Aron
    // have returned Futsu. Extending through Nunu can return a blocker.
    // Druiswurm sent Murakumo to the grave after its wipe. The recovered
    // Ritual can supply the last attacker without spending King's search.
    private static void BattleAfterDruiswurm(string branch, bool reverse)
    {
        string label = ", " + branch + ", reversed " + reverse;
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7000;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 5700;
        for (int i = 1; i <= 2; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        var dragon = f.Add(6637331, L.Grave, 1);
        f.Add(33854624, L.Grave, 1);
        var aron = f.Add(Aron, L.Grave);
        f.Chain(aron);
        f.duel.SolvingChainIndex = 1;
        f.Move(aron, L.MonsterZone, 2);
        f.Solve(1);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(king, L.MonsterZone, 0);
        foreach (int id in new[] { Aramasa, Saji })
            king.RawOverlays.Add(f.Add(id, L.Overlay).RawId);
        var boss = f.Add(Murakumo, L.MonsterZone);
        if (branch != "no effect")
        {
            f.Chain(dragon, description: 0);
            f.duel.CurrentChainInfo.Last().Targets.Add(boss);
            f.duel.SolvingChainIndex = 1;
            f.Move(boss, L.Grave);
            f.Solve(1);
        }
        else f.Move(boss, L.Grave);
        var ritual = f.Add(Ritual, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        var nauya = f.Add(Nauya, L.Hand);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, ritual, 2, Ritual * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "4800 is short before the deck Ritual" + label);
        f.Move(ritual, L.SpellZone, 2);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        var deck = reverse ? new[] { Habakiri, Habakiri, Futsu } : new[] { Futsu, Habakiri, Habakiri };
        Assert(f.DeckPick(HintMsg.SpSummon, deck) == Futsu, "summon Futsu from the deck" + label);
        var costs = reverse ? new[] { aron, nauya, nunu } : new[] { nunu, nauya, aron };
        var first = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, false).Single();
        Assert(first == nunu || first == nauya, "preserve Aron for battle" + label);
        f.Move(first, L.Grave);
        var last = first == nunu ? nauya : nunu;
        Assert(f.Pick(HintMsg.Release, last) == last.Id, "pay the remaining Remnant" + label);
        f.Move(last, L.Grave);
        var futsu = f.Add(Futsu, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        if (branch == "exact") enemy.LifePoints = 6800;
        if (branch == "short") enemy.LifePoints = 6801;
        if (branch == "defense") futsu.Position = (int)CardPosition.FaceUpDefence;
        if (branch == "blocker") f.Add(15381421, L.MonsterZone, 1);
        if (branch == "locked")
        {
            f.Chain(Card(Knight, L.MonsterZone));
            f.Solve(1);
        }
        if (branch == "reset")
        {
            f.duel.Turn = 7;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        menu = f.Menu();
        menu.CanBattlePhase = branch != "closed";
        var links = f.Bot.ExtraDeck.Where(c => c.IsCode(Knight, 8602351, Masquerena, Unicorn, Lizardose)).ToList();
        if (reverse) links.Reverse();
        foreach (var card in links)
        {
            card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        Offer(menu, king, 0, King * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        if (branch == "direct" || branch == "exact")
            Assert(action.Action == A.ToBattlePhase && king.RawOverlays.Count == 2 && !f.ai.HaveSelectedCards(),
                "attack with King, Futsu and Aron before detaching after Druiswurm" + label);
        else
            Assert(action.Action == A.Activate && action.Index == 0 && !f.ai.HaveSelectedCards(),
                "retain King's search without the observed finish after Druiswurm" + label);
    }

    // With just 5500 ATK after the wipe, Kusanagi can recover Ritual
    // and leave Aron in hand to pay for Futsu.
    private static void RitualAgainstMagnamhut(string branch, bool reverse)
    {
        string label = ", " + branch + ", reversed " + reverse;
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7000;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = branch == "exact" || branch == "short" ? 7500 : 5700;
        var dragon = enemy.MonsterZone[2] = Card(33854624, L.MonsterZone, 1);
        dragon.Sequence = 2;
        for (int i = 1; i <= 3; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        f.Add(14558127, L.Grave, 1);
        f.Add(18144506, L.Grave, 1);
        foreach (int id in new[] { 24224830, NightSword, 23434538 }) f.Add(id, L.Grave);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == King), L.Grave);
        var zohah = f.Add(Zohah, L.Grave);
        var haba = f.Add(Habakiri, L.Grave);
        var prayer = f.Add(Prayers, L.Grave);
        var trap = f.Add(Purification, L.Grave);
        var first = f.Add(Nunu, L.Grave);
        foreach (var source in new[] { Card(Nunu, L.Hand), first, trap, Card(Aramasa, L.MonsterZone),
            Card(Habakiri, L.Hand), Card(Saji, L.Grave), Card(Prayers, L.SpellZone), haba })
        {
            f.Chain(source, source == first || source == trap ? 1 : source == haba ? 2 : 0);
            f.Solve(1);
        }
        f.Move(trap, L.Removed);
        f.Move(first, L.Removed);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(king, L.MonsterZone, 2);
        foreach (int id in new[] { Aramasa, Saji })
            king.RawOverlays.Add(f.Add(id, L.Overlay).RawId);
        var normal = f.Add(Nunu, L.Hand);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(normal, L.MonsterZone, 1);
        var ritual = f.Add(Ritual, L.Hand);
        var boss = f.Add(Murakumo, L.Hand);
        var aron = f.Add(Aron, L.Hand);
        if (branch == "missing") f.Move(f.Add(Kusanagi, L.Grave), L.Removed);

        var menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SpellSetableCards.Add(ritual);
        Offer(menu, zohah, 0, Zohah * 16 + 1);
        Offer(menu, ritual, 1, Ritual * 16);
        Offer(menu, king, 2, King * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        var modes = new[] { Ritual * 16 + 1, Ritual * 16 + 2 };
        if (reverse) Array.Reverse(modes);
        Assert(action.Action == A.Activate && action.Index == 1
            && modes[f.ai.OnSelectOption(modes)] == Ritual * 16 + 2, "keep the hand Ritual against Magnamhut" + label);
        f.Move(ritual, L.SpellZone, 2);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        Assert(f.Pick(HintMsg.SpSummon, boss) == Murakumo, "summon Murakumo from hand" + label);
        var kusa = Card(Kusanagi, L.Deck);
        var ara = Card(Aramasa, L.Deck);
        var nunu = Card(Nunu, L.Deck);
        var costs = new List<ClientCard> { kusa, Card(Nauya, L.Deck), Card(Nauya, L.Deck), Card(Nauya, L.Deck),
            ara, nunu, Card(Keurse, L.Deck), Card(Futsu, L.Deck), Card(Habakiri, L.Deck), Card(Habakiri, L.Deck),
            aron, normal };
        if (branch == "missing") costs.Remove(kusa);
        if (reverse) costs.Reverse();
        var payment = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Release, true).Single();
        bool recover = branch != "missing";
        Assert(payment == (recover ? kusa : ara), recover
            ? "pay deck Kusanagi for the second Ritual against Magnamhut" + label
            : "keep the original Aramasa payment without deck Kusanagi" + label);
        var rest = costs.Where(c => c != payment && c.Level == 4).ToList();
        Assert(f.ai.OnSelectCard(rest, 1, 1, HintMsg.Release, true).Single() == (recover ? ara : nunu),
            "complete the eight levels from deck and preserve normal Nunu" + label);
        if (!recover) return;
        kusa = f.Add(Kusanagi, L.Grave);
        ara = f.Add(Aramasa, L.Grave);
        f.Move(boss, L.MonsterZone, 3);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        var triggers = reverse ? new[] { boss, kusa } : new[] { kusa, boss };
        int reply = f.ai.OnSelectChain(triggers, triggers.Select(c => c.Id * 16).ToArray(), new bool[2]);
        Assert(reply >= 0 && triggers[reply] == boss, "start Murakumo's wipe before Kusanagi" + label);
        f.Chain(boss);
        Assert(f.ai.OnSelectChain(new[] { kusa }, new[] { Kusanagi * 16 }, new[] { false }) == 0,
            "chain the released Kusanagi to the wipe" + label);
        f.Chain(kusa);
        var targets = new[] { ritual, ara, prayer, haba, trap };
        if (reverse) Array.Reverse(targets);
        Assert(f.Pick(HintMsg.AddToHand, targets) == Ritual, "target the just-spent Ritual" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
        if (branch == "Crow")
        {
            f.Chain(Card(24508238, L.Hand, 1));
            f.duel.CurrentChainInfo.Last().Targets.Add(ritual);
            f.duel.SolvingChainIndex = 3;
            f.Move(ritual, L.Removed);
            f.Solve(3);
        }
        else
        {
            f.duel.SolvingChainIndex = 2;
            f.Move(ritual, L.Hand);
        }
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        f.duel.RemoveCard(L.MonsterZone, dragon, 1, dragon.Sequence);
        f.duel.AddCard(L.Grave, dragon, 1, 0, dragon.Position, dragon.Id);
        f.Solve(1);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, zohah, 0, Zohah * 16 + 1);
        Offer(menu, king, 1, King * 16);
        if (branch == "Crow")
        {
            action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Activate && action.Index == 1 && !f.ai.HaveSelectedCards(),
                "return to King after Crow takes the recovery target" + label);
            return;
        }
        Offer(menu, ritual, 2, Ritual * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 2, "use the recovered Ritual before King" + label);
        f.Move(ritual, L.SpellZone, 2);
        f.Chain(ritual);
        f.duel.SolvingChainIndex = 1;
        var summons = reverse ? new[] { Habakiri, Habakiri, Futsu } : new[] { Futsu, Habakiri, Habakiri };
        var payments = reverse ? new[] { boss, aron } : new[] { aron, boss };
        Assert(f.DeckPick(HintMsg.SpSummon, summons) == Futsu
            && f.ai.OnSelectCard(payments, 1, 1, HintMsg.Release, true).Single() == aron,
            "pay hand Aron for deck Futsu instead of releasing Murakumo" + label);
        f.Move(aron, L.Grave);
        var futsu = f.Add(Futsu, L.MonsterZone);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        f.Solve(1);
        f.Move(ritual, L.Grave);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, king, 0, King * 16);
        Offer(menu, aron, 1, Aron * 16);
        if (branch == "short")
        {
            // The offered attacks no longer cover the opponent's observed LP.
            enemy.LifePoints = 7501;
            Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate && !f.ai.HaveSelectedCards(),
                "recheck damage after Futsu when the finish is one point short" + label);
            return;
        }
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
            "attack with both Rituals and King before another search" + label);
    }

    private static void BattleAfterBaldrake(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Bot.LifePoints = 7000;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = branch == "short" ? 5701 : 5700;
        f.Add(0, L.Hand, 1);
        for (int i = 1; i <= 2; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        if (branch != "empty grave")
            foreach (int id in new[] { 18144506, 14558127, 33854624, 15381421, 72656408 })
                f.Add(id, L.Grave, 1);
        if (branch == "blocker") f.Add(33854624, L.MonsterZone, 1);
        f.Add(24224830, L.Grave);
        f.Add(NightSword, L.Grave);
        f.Add(23434538, L.Grave);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == King), L.Grave);
        var zohah = f.Add(Zohah, L.Grave);
        var nunu = f.Add(Nunu, L.Grave);
        foreach (int id in new[] { Habakiri, Prayers, Kusanagi, Aramasa, Ritual, Saji })
            f.Add(id, L.Grave);
        foreach (int id in new[] { Purification, Nunu, Murakumo })
            if (id != Murakumo || branch != "missing boss") f.Move(f.Add(id, L.Grave), L.Removed);
        var aramasa = f.Add(Aramasa, L.Grave);
        f.Chain(Card(branch == "restricted" ? Prayers : Purification, branch == "restricted" ? L.SpellZone : L.Grave));
        f.duel.SolvingChainIndex = 1;
        f.Move(aramasa, L.MonsterZone, 1);
        f.Solve(1);
        foreach (var source in new[] { Card(Nunu, L.Hand), aramasa, Card(Habakiri, L.Hand), Card(Saji, L.Grave),
            Card(Habakiri, L.Grave), Card(Kusanagi, L.Grave) })
        {
            f.Chain(source);
            f.Solve(1);
        }
        if (branch != "restricted")
        {
            f.Chain(Card(Prayers, L.SpellZone));
            f.Solve(1);
        }
        if (branch == "locked")
        {
            f.Chain(Card(Knight, L.MonsterZone));
            f.Solve(1);
        }
        var aron = f.Add(Aron, L.Grave);
        f.Chain(aron);
        f.duel.SolvingChainIndex = 1;
        f.Move(aron, L.MonsterZone, 2);
        f.Solve(1);
        var futsu = f.Add(Futsu, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(futsu, 1);
        f.Chain(futsu, 1);
        f.duel.SolvingChainIndex = 1;
        bool negated = branch == "negated";
        if (!negated) f.Move(futsu, L.MonsterZone, 3);
        f.Solve(1, negated);
        if (branch == "reset")
        {
            f.duel.Turn = 7;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        var menu = f.Menu();
        menu.CanBattlePhase = branch != "closed";
        var extras = new[] { Knight, Knight, 8602351, Masquerena, Unicorn, Unicorn, Lizardose, Lizardose };
        if (reverse) Array.Reverse(extras);
        foreach (int id in extras)
        {
            if (negated && id == Unicorn) continue;
            var extra = f.Bot.ExtraDeck.First(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c));
            extra.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(extra);
        }
        if (!negated)
        {
            menu.SpellSetableCards.Add(f.Add(Prayers, L.Hand));
            if (!reverse) Offer(menu, zohah, 0, Zohah * 16 + 1);
        }
        Offer(menu, nunu, 1, Nunu * 16 + 1);
        if (reverse && !negated) Offer(menu, zohah, 0, Zohah * 16 + 1);
        var action = f.ai.OnSelectIdleCmd(menu);
        string label = ", " + branch + ", reversed " + reverse;
        if (branch != "direct")
        {
            Assert(action.Action == A.Activate && action.Index == 1 && !f.ai.HaveSelectedCards(),
                "retain Nunu without the observed direct finish" + label);
            return;
        }
        Assert(action.Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
            "attack with Aramasa, Aron and returned Futsu before reviving Nunu" + label);
    }

    private static void SaveAramasaWithNunu(string branch, bool reverse, bool both = false)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7800;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 5700;
        var magnamhut = enemy.MonsterZone[2] = Card(33854624, L.MonsterZone, 1);
        magnamhut.Sequence = 2;
        for (int i = 1; i <= (both ? 2 : 3); i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        f.Add(Aron, L.Hand);
        f.Add(24224830, L.Grave);
        var trap = f.Add(Purification, L.Grave);
        var sword = f.Add(NightSword, L.Grave);
        f.Add(23434538, L.Grave);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(king, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(king, 1);
        var zohah = f.Add(Zohah, L.Grave);
        var first = f.Add(Nunu, L.Hand);
        f.Chain(first);
        f.Move(first, L.Grave);
        f.duel.SolvingChainIndex = 1;
        var aramasa = f.Add(Aramasa, L.Grave);
        f.Solve(1);
        var normal = f.Add(Nunu, L.Hand);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(normal, L.MonsterZone, 2);
        if (branch == "self")
        {
            f.Move(normal, L.Grave);
            f.Chain(normal, 1);
            f.duel.SolvingChainIndex = 1;
            f.Move(normal, L.MonsterZone, 2);
            f.Solve(1);
        }
        if (branch == "extra body") f.Add(Token, L.MonsterZone);
        if (branch == "Droll") f.Resolve(94145021);
        if (branch == "Maxx") f.Resolve(23434538);
        if (branch == "Drain") enemy.SpellZone[0] = Card(82732705, L.SpellZone, 1);
        if (branch == "no Saji") f.Add(Saji, L.Grave);
        if (branch == "no Habakiri")
            foreach (int id in MainDeck.Where(i => i == Habakiri)) f.Add(id, L.Grave);
        if (branch == "spent search" || branch == "spent Habakiri" || branch == "spent Saji")
        {
            bool hand = branch == "spent Habakiri";
            int id = hand ? Habakiri : branch == "spent Saji" ? Saji : Aramasa;
            f.Chain(Card(id, hand ? L.Hand : L.MonsterZone));
            f.Solve(1, true);
        }
        string label = (both ? ", chain link three" : "") + ", " + branch + ", reversed " + reverse;
        if (both)
        {
            f.Add(0, L.Hand, 1);
            f.DragonLink(6637331, branch == "other" ? zohah : aramasa);
            Assert(f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false }, 0) == -1
                && !f.ai.HaveSelectedCards(), "hold Purification on Druiswurm alone" + label);
            f.DragonLink(72656408, branch == "wrong Nunu" ? zohah : first);
            if (branch == "missing target") f.Move(first, L.Removed);
            if (branch == "negated first") f.duel.NegatedChainIndexList.Add(1);
            if (branch == "negated second") f.duel.NegatedChainIndexList.Add(2);
        }
        else f.DragonLink(72656408, branch == "other" ? zohah : aramasa);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false }, 0);
        if (branch != "save" && branch != "Crow" && branch != "Belle")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "hold Purification without the Aramasa search line" + label);
            return;
        }
        Assert(reply == 0 && !f.ai.HaveSelectedCards(), "rescue Aramasa over hand Baldrake with normal Nunu" + label);
        int link = both ? 3 : 2;
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        if (both)
            Assert(f.ai.Executor.OnSelectCard(new[] { first, zohah, king, sword }, 1, 1, HintMsg.SpSummon, false) == null,
                "do not replace an absent Aramasa target with Baldrake's Nunu" + label);
        var targets = new[] { aramasa, first, zohah, king, sword };
        if (reverse) Array.Reverse(targets);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aramasa
            && f.Bot.Banished.Contains(trap) && f.Bot.GetMonsters().Single() == normal,
            "pay the trap and target Aramasa while retaining normal Nunu" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(aramasa);
        if (branch == "Crow" || branch == "Belle")
        {
            bool crow = branch == "Crow";
            f.Chain(Card(crow ? 24508238 : 73642296, L.Hand, 1));
            if (crow)
            {
                f.duel.CurrentChainInfo.Last().Targets.Add(aramasa);
                f.duel.SolvingChainIndex = link + 1;
                f.Move(aramasa, L.Removed);
            }
            f.Solve(link + 1);
            f.Solve(link, !crow);
        }
        else
        {
            f.duel.SolvingChainIndex = link;
            f.Move(aramasa, L.MonsterZone, 1);
            Assert(f.ai.OnSelectCard(new[] { normal }, 1, 1, HintMsg.Release, false).Single() == normal
                && !f.ai.HaveSelectedCards(), "release the normal Nunu only after Aramasa arrives" + label);
            f.Move(normal, L.Grave);
            f.Solve(link);
        }
        if (both)
        {
            f.duel.SolvingChainIndex = 2;
            f.Move(first, L.Removed);
            var dragon = f.duel.CurrentChainInfo[1].RelatedCard;
            f.duel.RemoveCard(L.Hand, dragon, 1, dragon.Sequence);
            f.duel.AddCard(L.MonsterZone, dragon, 1, 1, dragon.Position, dragon.Id);
            f.Solve(2);
        }
        f.duel.SolvingChainIndex = 1;
        if (branch == "Belle") f.Move(aramasa, L.Removed);
        f.Solve(1);
        if (branch == "Crow" || branch == "Belle")
        {
            Assert(f.Bot.GetMonsters().Single() == normal && f.Bot.Banished.Contains(trap) && !f.ai.HaveSelectedCards(),
                "no Nunu release after interrupted Aramasa revival" + label);
            return;
        }
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert((both ? f.Bot.Banished.Contains(first) : f.Bot.Graveyard.Contains(first)) && f.Bot.Graveyard.Contains(normal)
            && f.Bot.GetMonsters().Single() == aramasa && f.Accept(aramasa),
            "distinguish the targeted Nunu from the released copy when Aramasa triggers" + label);
        f.Chain(aramasa);
        f.duel.SolvingChainIndex = 1;
        var monsters = new[] { Kusanagi, Saji, Futsu, Murakumo, Habakiri, Habakiri, Habakiri };
        if (reverse) Array.Reverse(monsters);
        Assert(f.DeckPick(HintMsg.AddToHand, monsters) == Habakiri && !f.ai.HaveSelectedCards(),
            "the saved Aramasa finds Habakiri" + label);
        var haba = f.Add(Habakiri, L.Hand);
        f.Solve(1);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, zohah, 0, Zohah * 16 + 1);
        Offer(menu, haba, 1, Habakiri * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 1, "use Habakiri before Zohah" + label);
        f.Chain(haba);
        f.duel.SolvingChainIndex = 1;
        var summons = reverse ? new[] { Saji, Aramasa, Kusanagi } : new[] { Kusanagi, Aramasa, Saji };
        Assert(f.DeckPick(HintMsg.SpSummon, summons) == Saji, "Habakiri brings out Saji" + label);
        var saji = f.Add(Saji, L.MonsterZone);
        var payments = reverse ? new[] { saji, aramasa } : new[] { aramasa, saji };
        Assert(f.Pick(HintMsg.Release, payments) == Saji, "release Saji and keep Aramasa" + label);
        f.Move(saji, L.Grave);
        f.Solve(1);
    }

    // With or without Nunu's mill, Zohah recovers by sending Aron,
    // and the same Nunu returns under its lock.
    private static void AronAfterNunu(string branch, bool futsu, bool reverse, string continuation = "search",
        string exchange = null)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7800;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 5700;
        var magnamhut = enemy.MonsterZone[2] = Card(33854624, L.MonsterZone, 1);
        magnamhut.Sequence = 2;
        for (int i = 1; i <= 2; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        var trap = f.Add(Purification, L.Grave);
        f.Add(24224830, L.Grave);
        if (!futsu) f.Add(24224830, L.Grave);
        var sword = f.Add(NightSword, L.Grave);
        var fallen = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(fallen, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(fallen, 1);
        var zohah = f.Add(Zohah, L.Grave);
        var aron = f.Add(Aron, L.Hand);
        var partner = futsu ? f.Add(Futsu, L.Hand) : null;
        var nunu = f.Add(Nunu, L.Hand);
        string label = ", " + branch + ", Futsu " + futsu + ", reversed " + reverse;
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        if (exchange == null)
        {
            var ash = Card(14558127, L.Hand, 1);
            f.Chain(ash);
            f.duel.AddCard(L.Grave, ash, 1, 0, (int)CardPosition.FaceUp, ash.Id);
            f.ai.OnMove(ash, 1, (int)L.Hand, 1, (int)L.Grave);
            f.Solve(2);
            f.Solve(1, true);
        }
        else
        {
            f.duel.SolvingChainIndex = 1;
            Assert(f.DeckPick(HintMsg.ToGrave, Nauya, Aramasa, Saji) == Nauya, "mill Nauya before recovering Zohah" + label);
            f.Add(Nauya, L.Grave);
            f.Solve(1);
        }
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, zohah, 0, Zohah * 16 + 1);
        Offer(menu, nunu, 1, Nunu * 16 + 1);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 0, "recover Zohah after Nunu" + label);
        f.Chain(zohah, 1);
        var payments = futsu ? new[] { aron, partner } : new[] { aron };
        if (reverse) Array.Reverse(payments);
        Assert(f.Pick(HintMsg.ToGrave, payments) == Aron, "pay Aron before reviving Nunu" + label);
        f.Move(aron, L.Grave);
        f.duel.SolvingChainIndex = 1;
        f.Move(zohah, L.Hand);
        f.Solve(1);
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nunu, L.MonsterZone, 2);
        nunu.Position = (int)CardPosition.FaceUpDefence;
        f.Solve(1);
        var offers = new[] { trap };
        var effects = new[] { Purification * 16 + 1 };
        Assert(f.ai.OnSelectChain(offers, effects, new[] { false }, 32896) == -1 && !f.ai.HaveSelectedCards(),
            "hold Purification on an empty chain" + label);
        if (branch == "no fodder") enemy.MonsterZone[2] = null;
        if (branch == "no Zohah") f.Move(zohah, L.Removed);
        if (branch == "normal spent")
        {
            f.duel.LastSummonPlayer = 0;
            f.ai.OnSummoning();
        }
        f.DragonLink(branch == "Druiswurm" ? 6637331 : 72656408, branch == "other" ? fallen : aron);
        if (branch == "negated") f.duel.NegatedChainIndexList.Add(1);
        int reply = f.ai.OnSelectChain(offers, effects, new[] { false }, 0);
        if (branch != "save" && branch != "Belle")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "keep Nunu without a live Baldrake rescue" + label);
            return;
        }
        Assert(reply == 0 && !f.ai.HaveSelectedCards(), "save Aron from hand Baldrake after Nunu" + label);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var targets = new[] { aron, fallen, sword };
        if (reverse) Array.Reverse(targets);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aron
            && f.Bot.Banished.Contains(trap) && f.Bot.GetMonsters().Single() == nunu,
            "banish Purification and target Aron over the fallen King and Night Sword" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(aron);
        if (branch == "Belle")
        {
            f.Chain(Card(73642296, L.Hand, 1));
            f.Solve(3);
            f.Solve(2, true);
            f.duel.SolvingChainIndex = 1;
            f.Move(aron, L.Removed);
            f.Solve(1);
            Assert(f.Bot.Banished.Contains(trap) && f.Bot.GetMonsters().Single() == nunu && !f.ai.HaveSelectedCards(),
                "no Nunu release when Belle stops the revival" + label);
            return;
        }
        f.duel.SolvingChainIndex = 2;
        f.Move(aron, L.MonsterZone, 1);
        Assert(f.Pick(HintMsg.Release, nunu) == Nunu && !f.ai.HaveSelectedCards(),
            "release the self-revived Nunu after Aron arrives" + label);
        f.Move(nunu, L.Removed);
        f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(zohah);
        menu.MonsterSetableCards.Add(zohah);
        Assert(f.Bot.Banished.Contains(nunu) && f.ai.Executor.OnSelectBattleDirectAttack(aron, true)
            && f.ai.OnSelectIdleCmd(menu).Action == A.Summon,
            "normal summon Zohah beside Aron with no Purification direct attack lock" + label);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(zohah, L.MonsterZone, 2);
        EchidnaAfterAron(f, aron, zohah, magnamhut, continuation, reverse, label, exchange);
    }

    private static void EchidnaAfterAron(OgdoadicChecks f, ClientCard aron, ClientCard zohah, ClientCard magnamhut,
        string branch, bool reverse, string label, string exchange)
    {
        const int Echidna = 8602351;
        label += ", Echidna " + branch;
        if (branch == "Maxx") f.Resolve(23434538);
        if (branch == "no target") f.duel.Fields[1].MonsterZone[2] = null;
        if (branch == "reset")
        {
            f.duel.Turn = 7;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        var links = f.Bot.ExtraDeck.Where(c => c.IsCode(Knight, Echidna, Masquerena, Lizardose))
            .OrderBy(c => c.IsCode(Knight) ? 0 : c.IsCode(Echidna) ? 1 : c.IsCode(Masquerena) ? 2 : 3).ToList();
        if (reverse) links.Reverse();
        foreach (var link in links)
        {
            link.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(link);
        }
        var echidna = links.Single(c => c.Id == Echidna);
        var action = f.ai.OnSelectIdleCmd(menu);
        if (branch == "Maxx" || branch == "no target" || branch == "reset")
        {
            Assert(action.Action == A.ToBattlePhase && !f.ai.HaveSelectedCards(),
                "keep Aron and Zohah outside the live Echidna recovery" + label);
            return;
        }
        Assert(action.Action == A.SpSummon && action.Index == echidna.ActionIndex[1],
            "link the rescued Aron and recovered Zohah into Echidna" + label);
        var pair = reverse ? new[] { zohah, aron } : new[] { aron, zohah };
        var first = f.ai.OnSelectCard(pair, 1, 1, HintMsg.LinkMaterial, true).Single();
        var last = pair.Single(c => c != first);
        Assert(f.ai.OnSelectCard(new[] { last }, 1, 1, HintMsg.LinkMaterial, true).Single() == last,
            "pay both Link materials on separate prompts" + label);
        f.ai.CleanSelectMaterials();
        f.Move(aron, L.Grave);
        f.Move(zohah, L.Grave);
        f.Move(echidna, L.MonsterZone, 5);
        f.duel.SummoningCards.Add(echidna);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        if (exchange == "spent")
        {
            f.Chain(Card(Nauya, L.MonsterZone), 1);
            f.Solve(1, true);
        }
        var triggers = reverse ? new[] { echidna, zohah } : new[] { zohah, echidna };
        int reply = f.ai.OnSelectChain(triggers, triggers.Select(c => c.Id * 16).ToArray(), new bool[2], 128);
        Assert(reply >= 0 && triggers[reply] == echidna, "target with Echidna before exchanging hands" + label);
        f.Chain(echidna);
        Assert(f.Pick(HintMsg.Faceup, magnamhut) == magnamhut.Id, "target Magnamhut for zero ATK" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(magnamhut);
        if (exchange != null)
        {
            ExchangeAfterEchidna(f, echidna, zohah, magnamhut, exchange, reverse, label);
            return;
        }
        Assert(f.ai.OnSelectChain(new[] { zohah }, new[] { Zohah * 16 }, new[] { false }, 0) == -1
            && !f.ai.HaveSelectedCards(), "skip Zohah's exchange with no expendable card" + label);
        f.duel.SolvingChainIndex = 1;
        typeof(ClientCard).GetProperty("Attack").SetValue(magnamhut, 0);
        f.Solve(1);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, echidna, 0, Echidna * 16 + 1);
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate, "search on the observed zero ATK monster" + label);
        f.Chain(echidna, 1);
        if (branch == "Veiler")
        {
            var veiler = Card(97268402, L.Hand, 1);
            f.Chain(veiler);
            f.duel.AddCard(L.Grave, veiler, 1, 0, (int)CardPosition.FaceUp, veiler.Id);
            f.ai.OnMove(veiler, 1, (int)L.Hand, 1, (int)L.Grave);
            f.duel.CurrentChainInfo.Last().Targets.Add(echidna);
            f.Solve(2);
            typeof(ClientCard).GetProperty("Disabled").SetValue(echidna, 1);
            f.Solve(1, true);
            Assert(f.CanProject(Masquerena, L.Extra) && !f.Bot.Hand.Any(c => c.Id == Habakiri)
                && !f.ai.HaveSelectedCards(), "Veiler leaves both materials spent and the Extra Deck free" + label);
            return;
        }
        f.duel.SolvingChainIndex = 1;
        var search = new[] { Kusanagi, Nauya, Aramasa, Nunu, Saji, Keurse, Murakumo, Habakiri };
        if (reverse) Array.Reverse(search);
        Assert(f.DeckPick(HintMsg.AddToHand, search) == Habakiri, "find Habakiri after the Aron rescue" + label);
        var haba = f.Add(Habakiri, L.Hand);
        f.Solve(1);
        Assert(!f.CanProject(Masquerena, L.Extra) && f.CanProject(King, L.Extra) && f.Accept(haba),
            "use Habakiri after the Reptile Extra Deck restriction" + label);
        f.Chain(haba);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.SpSummon, Kusanagi, Aramasa, Aramasa, Saji) == Saji, "summon Saji" + label);
        var saji = f.Add(Saji, L.MonsterZone);
        var costs = reverse ? new[] { echidna, saji } : new[] { saji, echidna };
        Assert(f.Pick(HintMsg.Release, costs) == Echidna && !f.ai.HaveSelectedCards(),
            "release spent Echidna and keep Saji" + label);
        f.Move(echidna, L.Grave);
        f.Solve(1);
    }

    // The opponent has not responded yet. Zohah can add and send the same
    // card even when the only other card is Futsu or the hand is empty.
    private static void ExchangeAfterEchidna(OgdoadicChecks f, ClientCard echidna, ClientCard zohah,
        ClientCard magnamhut, string branch, bool reverse, string label)
    {
        label += ", exchange " + branch;
        var enemy = f.duel.Fields[1];
        var nauya = f.Bot.Graveyard.Single(c => c.Id == Nauya);
        if (branch == "no Keurse") f.Move(f.Add(Keurse, L.Grave), L.Removed);
        if (branch == "lock") enemy.SpellZone[5] = Card(47355498, L.SpellZone, 1);
        int reply = f.ai.OnSelectChain(new[] { zohah }, new[] { Zohah * 16 }, new[] { false }, 0);
        if (branch == "no Keurse" || branch == "lock" || branch == "spent")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "skip exchange without live Keurse and Nauya" + label);
            return;
        }
        Assert(reply == 0 && !f.ai.HaveSelectedCards(), "chain Zohah to load Keurse after milling Nauya" + label);
        f.Chain(zohah);
        if (f.Bot.Hand.Count != 0)
            Assert(f.ai.Executor.OnSelectCard(f.Bot.Hand, 1, 1, HintMsg.ToGrave, false) == null,
                "Zohah's exchange has no activation cost" + label);
        if (branch == "Ash")
        {
            f.Chain(f.Add(14558127, L.Grave, 1));
            f.Solve(3);
            f.Solve(2, true);
            f.duel.SolvingChainIndex = 1;
            typeof(ClientCard).GetProperty("Attack").SetValue(magnamhut, 0);
            f.Solve(1);
            Assert(f.Bot.HasInDeck(Keurse) && f.Bot.Hand.Single().Id == Futsu && !f.ai.HaveSelectedCards(),
                "no search or send when Ash stops the exchange" + label);
            f.duel.Turn = 7;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
            f.Add(Nunu, L.Grave);
            Assert(f.Accept(zohah, 1) && f.Pick(HintMsg.ToGrave, f.Bot.Hand.Single()) == Futsu,
                "Zohah can pay its own recovery cost next turn" + label);
            return;
        }
        f.duel.SolvingChainIndex = 2;
        enemy.Deck.RemoveAt(0);
        var draw = f.Add(0, L.Hand, 1);
        var choices = new[] { Nauya, Nauya, Nunu, Nunu, Keurse };
        if (reverse) Array.Reverse(choices);
        Assert(f.DeckPick(HintMsg.AddToHand, choices) == Keurse, "add Keurse after the opposing draw" + label);
        var keurse = f.Add(Keurse, L.Hand);
        var hand = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(hand);
        Assert(f.ai.OnSelectCard(hand, 1, 1, HintMsg.ToGrave, false).Single() == keurse && !f.ai.HaveSelectedCards(),
            "send the searched Keurse by effect and keep any Futsu" + label);
        f.Move(keurse, L.Grave);
        enemy.Hand.Remove(draw);
        var sent = f.Add(15381421, L.Grave, 1);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        typeof(ClientCard).GetProperty("Attack").SetValue(magnamhut, 0);
        f.Solve(1);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, echidna, 0, echidna.Id * 16 + 1);
        Offer(menu, keurse, 1, Keurse * 16);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 0, "search on zero ATK before spending Echidna" + label);
        f.Chain(echidna, 1);
        bool veiler = branch == "Veiler";
        var negate = Card(veiler ? 97268402 : 10045474, veiler ? L.Hand : L.SpellZone, 1);
        if (!veiler) f.duel.AddCard(L.SpellZone, negate, 1, 3, (int)CardPosition.FaceUp, negate.Id);
        f.Chain(negate, description: veiler ? negate.Id * 16 : 0);
        if (veiler)
        {
            f.duel.AddCard(L.Grave, negate, 1, 0, (int)CardPosition.FaceUp, negate.Id);
            f.ai.OnMove(negate, 1, (int)L.Hand, 1, (int)L.Grave);
        }
        f.duel.CurrentChainInfo.Last().Targets.Add(echidna);
        f.Solve(2);
        typeof(ClientCard).GetProperty("Disabled").SetValue(echidna, 1);
        f.Solve(1, true);
        Assert(f.CanProject(Masquerena, L.Extra) && !f.Bot.Hand.Any(c => c.Id == Habakiri),
            "negating Echidna's search leaves the Extra Deck free" + label);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, keurse, 1, Keurse * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 1 && f.Pick(HintMsg.Release, echidna) == echidna.Id,
            "release the disabled Echidna to revive Keurse" + label);
        f.Move(echidna, L.Grave);
        f.Chain(keurse);
        f.duel.SolvingChainIndex = 1;
        f.Move(keurse, L.MonsterZone);
        if (branch != "Veiler")
        {
            f.duel.RemoveCard(L.Grave, sent, 1, sent.Sequence);
            f.duel.AddCard(L.MonsterZone, sent, 1, 0, (int)CardPosition.FaceUpDefence, sent.Id);
            f.ai.OnMove(sent, 1, (int)L.Grave, 1, (int)L.MonsterZone);
            typeof(ClientCard).GetProperty("Disabled").SetValue(sent, 1);
        }
        f.Solve(1);
        var targets = reverse ? new[] { nauya, zohah } : new[] { zohah, nauya };
        Assert(f.Accept(keurse, 1) && f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == nauya,
            "target Nauya over Zohah in Keurse's separate trigger" + label);
        f.Chain(keurse, 1);
        f.duel.CurrentChainInfo.Last().Targets.Add(nauya);
        if (branch == "Crow")
        {
            f.Chain(f.Add(24508238, L.Grave, 1));
            f.duel.CurrentChainInfo.Last().Targets.Add(nauya);
            f.duel.SolvingChainIndex = 2;
            f.Move(nauya, L.Removed);
            f.Solve(2);
            f.Solve(1);
            Assert(f.Bot.GetMonsters().Single() == keurse && f.Bot.Graveyard.Contains(zohah)
                && !f.ai.HaveSelectedCards(), "no retarget or spell search after Crow removes Nauya" + label);
            return;
        }
        f.duel.SolvingChainIndex = 1;
        nauya.LastLocation = L.Grave;
        f.Move(nauya, L.MonsterZone, 1);
        f.Solve(1);
        LilyAfterEchidna(f, nauya, branch, reverse, label);
    }

    // Continue from the revived Nauya. Count names again after a response,
    // including the name that Lily can actually send from the Deck.
    private static void LilyAfterEchidna(OgdoadicChecks f, ClientCard nauya, string branch, bool reverse, string label)
    {
        if (branch == "reset")
        {
            f.duel.Turn = 7;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
            f.duel.LastSummonPlayer = 0;
            f.ai.OnSummoning();
            nauya = f.Add(Nauya, L.MonsterZone);
        }
        if (branch == "short") f.Move(f.Bot.Graveyard.Single(c => c.Id == Zohah), L.Removed);
        if (branch == "full")
            foreach (int id in new[] { Nunu, Saji, Kusanagi }) f.Add(id, L.MonsterZone);
        if (branch == "no Lily")
            for (int i = 0; i < 2; i++) f.Move(f.Add(Lily, L.Grave), L.Removed);
        Assert(f.Accept(nauya, 1), "search after Keurse revives Nauya" + label);
        f.Chain(nauya, 1);
        if (branch == "four" || branch == "short")
        {
            var king = f.Bot.Graveyard.Single(c => c.Id == King);
            f.Chain(f.Add(24508238, L.Grave, 1));
            f.duel.CurrentChainInfo.Last().Targets.Add(king);
            f.duel.SolvingChainIndex = 2;
            f.Move(king, L.Removed);
            f.Solve(2);
        }
        f.duel.SolvingChainIndex = 1;
        var spells = branch == "no Lily" ? new[] { Daybreak, Daybreak } : new[] { Daybreak, Daybreak, Lily, Lily };
        if (reverse) Array.Reverse(spells);
        if (branch == "short" || branch == "full" || branch == "no Lily" || branch == "reset")
        {
            Assert(f.DeckPick(HintMsg.AddToHand, spells) == Daybreak && !f.ai.HaveSelectedCards(),
                "keep Daybreak outside the live Lily continuation" + label);
            f.Solve(1);
            return;
        }
        Assert(f.DeckPick(HintMsg.AddToHand, spells) == Lily && !f.ai.HaveSelectedCards(),
            "choose Water Lily after Keurse revives Nauya for the stopped Echidna search" + label);
        var lily = f.Add(Lily, L.Hand);
        f.Solve(1);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SpellSetableCards.Add(lily);
        Offer(menu, lily, 0);
        var action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Activate && action.Index == 0, "activate the searched Lily over setting it" + label);
        f.Move(lily, L.SpellZone, 2);
        f.Chain(lily, description: 0);
        if (branch == "Ash Lily")
        {
            f.Chain(f.Add(14558127, L.Grave, 1));
            f.Solve(2);
            f.Solve(1, true);
            f.Move(lily, L.Grave);
            Assert(f.Bot.HasInDeck(Aramasa) && !f.Bot.Graveyard.Any(c => c.Id == Aramasa)
                && f.Bot.GetMonsterCount() == 2 && !f.ai.HaveSelectedCards(),
                "Ash stops Lily before the send or revival" + label);
            return;
        }
        f.duel.SolvingChainIndex = 1;
        var mill = new[] { Nunu, Nauya, Aramasa, Aramasa, Saji, Kusanagi };
        if (reverse) Array.Reverse(mill);
        Assert(f.DeckPick(HintMsg.ToGrave, mill) == Aramasa, "send Aramasa by Lily's effect" + label);
        var aramasa = f.Add(Aramasa, L.Grave);
        var targets = f.Bot.Graveyard.Where(c => c.HasRace(CardRace.Reptile)).ToArray();
        if (reverse) Array.Reverse(targets);
        Assert(targets.Select(c => c.CurrentCode).Distinct().Count() == (branch == "four" ? 5 : 6)
            && f.ai.OnSelectYesNo(Lily * 16)
            && f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == aramasa,
            "revive Aramasa after the fifth distinct name is present" + label);
        f.Move(aramasa, L.MonsterZone, 2);
        f.Solve(1);
        f.Move(lily, L.Grave);
        Assert(f.Accept(aramasa), "activate the revived Aramasa" + label);
        f.Chain(aramasa);
        f.duel.SolvingChainIndex = 1;
        var monsters = new[] { Murakumo, Kusanagi, Habakiri, Saji };
        if (reverse) Array.Reverse(monsters);
        Assert(f.DeckPick(HintMsg.AddToHand, monsters) == Habakiri && !f.ai.HaveSelectedCards(),
            "find Habakiri through Lily and Aramasa" + label);
        f.Add(Habakiri, L.Hand);
        f.Solve(1);
    }

    // The first Nunu sent Aramasa. Preserve the other copy's Normal
    // Summon until we know which graveyard card Baldrake targets.
    private static void ReserveNunu(string branch, bool reverse)
    {
        const int Echidna = 8602351;
        string label = ", " + branch + ", reversed " + reverse;
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7800;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 5700;
        var magnamhut = enemy.MonsterZone[2] = Card(33854624, L.MonsterZone, 1);
        magnamhut.Sequence = 2;
        for (int i = branch == "Veiler" ? 2 : 1; i <= 2; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        f.Add(24224830, L.Grave);
        var trap = f.Add(Purification, L.Grave);
        var sword = f.Add(NightSword, L.Grave);
        f.Add(23434538, L.Grave);
        var fallen = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(fallen, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(fallen, 1);
        var zohah = f.Add(Zohah, L.Grave);
        var aron = f.Add(Aron, L.Hand);
        var first = f.Add(Nunu, L.Hand);
        var second = f.Add(Nunu, L.Hand);
        f.Chain(first);
        f.Move(first, L.Grave);
        f.duel.SolvingChainIndex = 1;
        var aramasa = f.Add(Aramasa, L.Grave);
        f.Solve(1);
        if (branch == "no trap") f.Move(trap, L.Removed);
        var menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(second);
        menu.MonsterSetableCards.Add(second);
        if (branch != "not offered")
        {
            if (!reverse) Offer(menu, zohah, 0, Zohah * 16 + 1);
            Offer(menu, first, 1, Nunu * 16 + 1);
            if (reverse) Offer(menu, zohah, 0, Zohah * 16 + 1);
        }
        var action = f.ai.OnSelectIdleCmd(menu);
        if (branch == "no trap")
        {
            Assert(action.Action == A.Activate && action.Index == 0, "recover Zohah without Purification" + label);
            return;
        }
        if (branch == "not offered")
        {
            Assert(action.Action == A.Summon && !f.ai.HaveSelectedCards(), "normal Nunu without a revival offer" + label);
            return;
        }
        Assert(action.Action == A.Activate && action.Index == 1, "revive Nunu to reserve the Normal Summon" + label);
        f.Chain(first, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(first, L.MonsterZone, 2);
        first.Position = (int)CardPosition.FaceUpDefence;
        f.Solve(1);
        bool single = branch == "single";
        var target = single ? aramasa : zohah;
        var desc = new[] { Purification * 16 + 1 };
        if (!single)
        {
            f.DragonLink(6637331, aramasa);
            Assert(f.ai.OnSelectChain(new[] { trap }, desc, new[] { false }, 0) == -1 && !f.ai.HaveSelectedCards(),
                "wait through Druiswurm on Aramasa" + label);
        }
        f.DragonLink(72656408, branch == "wrong target" ? fallen : target);
        if (branch == "negated first") f.duel.NegatedChainIndexList.Add(1);
        if (branch == "negated second") f.duel.NegatedChainIndexList.Add(2);
        if (branch == "no reserve") f.Move(second, L.Removed);
        int reply = f.ai.OnSelectChain(new[] { trap }, desc, new[] { false }, 0);
        if (branch == "wrong target" || branch == "no reserve" || branch.StartsWith("negated"))
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "keep Purification outside the two live threats" + label);
            return;
        }
        Assert(reply == 0 && !f.ai.HaveSelectedCards(), "answer Baldrake while keeping the other Nunu" + label);
        int link = single ? 2 : 3;
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var targets = new[] { aramasa, zohah, fallen, sword };
        if (reverse) Array.Reverse(targets);
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == target,
            "revive Baldrake's target from the offered graveyard cards" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(target);
        f.duel.SolvingChainIndex = link;
        f.Move(target, L.MonsterZone, 1);
        Assert(f.Pick(HintMsg.Release, first) == Nunu && !f.ai.HaveSelectedCards(),
            "release the self-revived copy as Purification resolves" + label);
        f.Move(first, L.Removed);
        f.Solve(link);
        if (!single)
        {
            f.Solve(2);
            f.duel.SolvingChainIndex = 1;
            f.Move(aramasa, L.Removed);
            var dragon = f.duel.CurrentChainInfo[0].RelatedCard;
            f.duel.RemoveCard(L.Hand, dragon, 1, dragon.Sequence);
            f.duel.AddCard(L.MonsterZone, dragon, 1, 1, dragon.Position, dragon.Id);
        }
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert(f.Bot.Banished.Contains(first) && f.Bot.Hand.Contains(second) && f.Accept(target),
            "trigger the revived monster with the Normal Summon intact" + label);
        f.Chain(target);
        if (branch == "clean")
        {
            f.duel.SolvingChainIndex = 1;
            Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Nunu, Keurse) == Nauya, "Zohah takes Nauya" + label);
            var nauya = f.Add(Nauya, L.Hand);
            Assert(f.Pick(HintMsg.ToGrave, second, nauya, aron) == Aron, "send Aron on the resolved exchange" + label);
            f.Move(aron, L.Grave);
            f.Solve(1);
            menu = f.Menu();
            menu.CanBattlePhase = true;
            menu.SummonableCards.Add(second);
            nauya.ActionIndex[0] = 1;
            menu.SummonableCards.Add(nauya);
            Offer(menu, nauya, 0, Nauya * 16);
            action = f.ai.OnSelectIdleCmd(menu);
            Assert(action.Action == A.Summon && action.Index == 1, "normal the searched Nauya over Nunu" + label);
            return;
        }
        bool imperm = branch == "Impermanence";
        var negate = Card(imperm ? 10045474 : 97268402, imperm ? L.SpellZone : L.Hand, 1);
        if (imperm) f.duel.AddCard(L.SpellZone, negate, 1, 1, (int)CardPosition.FaceUp, negate.Id);
        f.Chain(negate, description: imperm ? 0 : negate.Id * 16);
        if (!imperm)
        {
            f.duel.AddCard(L.Grave, negate, 1, 0, (int)CardPosition.FaceUp, negate.Id);
            f.ai.OnMove(negate, 1, (int)L.Hand, 1, (int)L.Grave);
        }
        f.duel.CurrentChainInfo.Last().Targets.Add(target);
        f.Solve(2);
        typeof(ClientCard).GetProperty("Disabled").SetValue(target, 1);
        f.Solve(1, true);
        if (imperm)
        {
            f.duel.RemoveCard(L.SpellZone, negate, 1, 1);
            f.duel.AddCard(L.Grave, negate, 1, 0, (int)CardPosition.FaceUp, negate.Id);
        }
        menu = f.Menu();
        menu.CanBattlePhase = true;
        menu.SummonableCards.Add(second);
        menu.MonsterSetableCards.Add(second);
        if (single)
        {
            Offer(menu, zohah, 0, Zohah * 16 + 1);
            Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate, "recover Zohah when Aramasa is stopped" + label);
            f.Chain(zohah, 1);
            Assert(f.Pick(HintMsg.ToGrave, aron, second) == Aron, "send Aron for Zohah" + label);
            f.Move(aron, L.Grave);
            f.duel.SolvingChainIndex = 1;
            f.Move(zohah, L.Hand);
            f.Solve(1);
            menu = f.Menu();
            menu.CanBattlePhase = true;
            menu.SummonableCards.Add(zohah);
            second.ActionIndex[0] = 1;
            menu.SummonableCards.Add(second);
        }
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.Summon && action.Index == 0 && !f.ai.HaveSelectedCards(),
            "normal the available partner after the targeted negate" + label);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        var partner = single ? zohah : second;
        f.Move(partner, L.MonsterZone, 2);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        var options = f.Bot.ExtraDeck.Where(c => c.IsCode(Knight, Echidna, Masquerena, Lizardose, King))
            .OrderBy(c => c.IsCode(King) ? 1 : 0).ToList();
        if (reverse) options.Reverse();
        foreach (var card in options)
        {
            card.ActionIndex[1] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        if (single) Offer(menu, aron, 0, Aron * 16);
        action = f.ai.OnSelectIdleCmd(menu);
        Assert(action.Action == A.SpSummon && options[action.Index].Id == King, "make King after the negate" + label);
        var king = options[action.Index];
        var pair = reverse ? new[] { partner, target } : new[] { target, partner };
        var materials = f.ai.OnSelectCard(pair, 2, 2, HintMsg.XyzMaterial, false);
        Assert(materials.Contains(partner) && materials.Contains(target), "overlay both offered monsters" + label);
        f.ai.CleanSelectMaterials();
        foreach (var material in new[] { target, partner })
        {
            f.Move(material, L.Overlay);
            king.RawOverlays.Add(material.RawId);
        }
        f.Move(king, L.MonsterZone, 2);
        menu = f.Menu();
        menu.CanBattlePhase = true;
        Offer(menu, king, 0, King * 16);
        Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate, "start the new King's search" + label);
        f.Chain(king);
        Assert(f.Pick(HintMsg.RemoveXyz, pair) == partner.Id, "detach the normal summon" + label);
        king.RawOverlays.Remove(partner.RawId);
        f.Move(partner, L.Grave);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Nauya, Saji, Keurse, Habakiri) == Habakiri && !f.ai.HaveSelectedCards(),
            "find Habakiri after losing the first search" + label);
        f.Add(Habakiri, L.Hand);
        f.Solve(1);
        f.duel.Turn = 7;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        Assert(f.ai.Executor.OnSelectCard(new[] { king }, 1, 1, HintMsg.Release, false) == null
            && !f.ai.HaveSelectedCards(), "retire the rescue and release after the turn" + label);
    }

    private static void KingAgainstFieldBaldrake(string branch, bool reverse)
    {
        const int baldrake = 72656408;
        var f = new OgdoadicChecks();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Bot.LifePoints = 7800;
        var enemy = f.duel.Fields[1];
        enemy.LifePoints = 5700;
        var trap = f.Add(Purification, L.Grave);
        f.Add(24224830, L.Grave);
        f.Add(24224830, L.Grave);
        var sword = f.Add(NightSword, L.Grave);
        if (branch == "three names") f.Move(sword, L.Removed);
        var fallen = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(fallen, L.Grave);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(fallen, 1);
        var zohah = f.Add(Zohah, L.Grave);
        var aron = f.Add(Aron, L.Hand);
        var nunu = f.Add(Nunu, L.Hand);
        f.Chain(nunu);
        f.Move(nunu, L.Grave);
        f.duel.SolvingChainIndex = 1;
        var nauya = f.Add(Nauya, L.Grave);
        f.Solve(1);
        f.Chain(zohah, 1);
        f.Move(aron, L.Grave);
        f.duel.SolvingChainIndex = 1;
        f.Move(zohah, L.Hand);
        f.Solve(1);
        f.Chain(nunu, 1);
        f.duel.SolvingChainIndex = 1;
        f.Move(nunu, L.MonsterZone, 2);
        nunu.Position = (int)CardPosition.FaceUpDefence;
        f.Solve(1);
        f.Move(aron, L.Removed);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(zohah, L.MonsterZone, 1);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        foreach (var material in new[] { nunu, zohah })
        {
            f.Move(material, L.Overlay);
            king.RawOverlays.Add(material.RawId);
        }
        f.Move(king, L.MonsterZone, 2);
        typeof(ClientCard).GetProperty("ProcCompleted").SetValue(king, 1);
        if (branch == "no Nauya") f.Move(nauya, L.Removed);
        if (branch == "no Lily")
            foreach (int id in MainDeck.Where(i => i == Lily)) f.Add(id, L.Grave);
        if (branch == "extra body") f.Add(Token, L.MonsterZone);
        if (branch == "Droll") f.Resolve(94145021);
        if (branch == "Maxx") f.Resolve(23434538);
        if (branch == "Drain") enemy.SpellZone[0] = Card(82732705, L.SpellZone, 1);
        if (branch == "spent search")
        {
            f.Chain(Card(Nauya, L.MonsterZone), 1);
            f.Solve(1, true);
        }
        if (branch == "spent trap")
        {
            f.Chain(Card(Purification, L.SpellZone), description: 0);
            f.Solve(1, true);
        }
        for (int i = 1; i <= 3; i++)
        {
            var set = enemy.SpellZone[i] = Card(0, L.SpellZone, 1);
            set.Sequence = i;
            set.Position = (int)CardPosition.FaceDown;
        }
        if (branch == "hand")
            f.DragonLink(baldrake, nauya);
        else
        {
            f.Add(33854624, L.Grave, 1);
            var dragon = enemy.MonsterZone[1] = Card(baldrake, L.MonsterZone, 1);
            dragon.Sequence = 1;
            f.Chain(dragon, 1);
            if (branch != "no target")
            {
                f.duel.CurrentChainInfo.Last().Targets.Add(king);
                f.duel.ChainTargets.Add(king);
                f.duel.LastChainTargets.Add(king);
            }
        }
        string label = ", " + branch + ", reversed " + reverse;
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false }, 0);
        bool interrupted = branch == "Crow" || branch == "Belle";
        if (branch != "recover" && !interrupted)
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "hold Purification without the King to Lily line" + label);
            return;
        }
        Assert(reply == 0 && !f.ai.HaveSelectedCards(), "recover Nauya against field Baldrake targeting King" + label);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var targets = reverse ? new[] { sword, fallen, nauya } : new[] { nauya, fallen, sword };
        Assert(f.ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == nauya
            && f.Bot.Banished.Contains(trap) && f.Bot.GetMonsters().Single() == king && king.RawOverlays.Count == 2,
            "banish Purification and target Nauya before releasing anything" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(nauya);
        if (interrupted)
        {
            bool crow = branch == "Crow";
            f.Chain(Card(crow ? 24508238 : 73642296, L.Hand, 1));
            if (crow)
            {
                f.duel.CurrentChainInfo.Last().Targets.Add(nauya);
                f.duel.SolvingChainIndex = 3;
                f.Move(nauya, L.Removed);
            }
            f.Solve(3);
            f.Solve(2, !crow);
            f.duel.SolvingChainIndex = 1;
        }
        else
        {
            f.duel.SolvingChainIndex = 2;
            f.Move(nauya, L.MonsterZone, 1);
            nauya.Position = (int)CardPosition.FaceUpDefence;
            Assert(f.Pick(HintMsg.Release, king) == King && !f.ai.HaveSelectedCards(),
                "release the targeted King after Nauya is summoned" + label);
        }
        king.RawOverlays.Clear();
        f.Move(nunu, L.Grave);
        f.Move(zohah, L.Grave);
        f.Move(king, interrupted ? L.Removed : L.Grave);
        if (!interrupted) f.Solve(2);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        if (interrupted)
        {
            Assert(f.Bot.Banished.Contains(king) && f.Bot.Banished.Contains(trap)
                && f.Bot.GetMonsterCount() == 0 && !f.ai.HaveSelectedCards(),
                "a failed revival leaves King for Baldrake with no release" + label);
            return;
        }
        Assert(f.Bot.Graveyard.Contains(king) && f.Bot.Graveyard.Contains(nunu) && f.Bot.Graveyard.Contains(zohah)
            && f.Bot.GetMonsters().Single() == nauya && f.Accept(nauya, 1),
            "Nauya triggers after the chain with four distinct Reptiles in grave" + label);
        f.Chain(nauya, 1);
        f.duel.SolvingChainIndex = 1;
        var spells = reverse ? new[] { Lily, Lily, Daybreak, Daybreak } : new[] { Daybreak, Daybreak, Lily, Lily };
        Assert(f.DeckPick(HintMsg.AddToHand, spells) == Lily && !f.ai.HaveSelectedCards(),
            "Nauya finds Water Lily after field Baldrake" + label);
        f.Add(Lily, L.Hand);
        f.Solve(1);
    }

    private static void KingUnderNegate(string branch, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.duel.Fields[1].LifePoints = branch == "direct" ? 2300 : 8000;
        f.Add(24224830, L.Grave);
        var trap = f.Add(Purification, L.Grave);
        f.Add(Ritual, L.Grave);
        f.Add(Aron, L.Hand);
        var king = f.Bot.ExtraDeck.First(c => c.Id == King);
        f.Move(king, L.MonsterZone, 2);
        var sword = f.Add(NightSword, L.Overlay);
        var zohah = f.Add(Zohah, L.Overlay);
        king.RawOverlays.Add(sword.RawId);
        king.RawOverlays.Add(zohah.RawId);
        string label = ", " + branch + ", reversed " + reverse;
        bool locked = branch == "Droll";
        if (locked)
        {
            // Droll prevents opening a search. The grave trap is still
            // live against a separate activation targeting this monster.
            f.Resolve(94145021);
            f.Add(Nunu, L.Grave);
        }
        else
        {
            var menu = f.Menu();
            menu.CanBattlePhase = true;
            Offer(menu, king, 0, King * 16);
            var detach = reverse ? new[] { zohah, sword } : new[] { sword, zohah };
            Assert(f.ai.OnSelectIdleCmd(menu).Action == A.Activate, "start King's search" + label);
            f.Chain(king);
            Assert(f.Pick(HintMsg.RemoveXyz, detach) == NightSword, "detach Night Sword before the answer" + label);
            king.RawOverlays.Remove(sword.RawId);
            f.Move(sword, L.Grave);
        }

        bool veiler = branch == "Veiler";
        var negate = Card(veiler ? 97268402 : 10045474, veiler ? L.Hand : L.SpellZone, 1);
        if (!veiler) f.duel.AddCard(L.SpellZone, negate, 1, 2, (int)CardPosition.FaceUp, negate.Id);
        f.Chain(negate, description: veiler ? negate.Id * 16 : 0);
        if (veiler)
        {
            f.duel.AddCard(L.Grave, negate, 1, 0, (int)CardPosition.FaceUp, negate.Id);
            f.ai.OnMove(negate, 1, (int)L.Hand, 1, (int)L.Grave);
        }
        var target = king;
        if (branch == "other")
        {
            target = f.Bot.ExtraDeck.First(c => c.Id == King);
            f.Move(target, L.MonsterZone, 3);
        }
        f.duel.CurrentChainInfo.Last().Targets.Add(target);
        f.duel.ChainTargets.Add(target);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false }, 0);
        if (locked || branch == "other" || branch == "direct")
        {
            Assert(reply == -1 && !f.ai.HaveSelectedCards(), "preserve Purification when saving the search is unnecessary" + label);
            return;
        }
        Assert(reply == 0 && !f.ai.HaveSelectedCards(), "save King's search with grave Purification" + label);
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        var revival = reverse ? new[] { f.Add(Nunu, L.Grave), sword } : new[] { sword };
        Assert(f.Pick(HintMsg.SpSummon, revival) == NightSword, "target the detached Night Sword" + label);
        f.duel.CurrentChainInfo.Last().Targets.Add(sword);
        if (branch == "Crow" || branch == "Belle")
        {
            bool crow = branch == "Crow";
            f.Chain(Card(crow ? 24508238 : 73642296, L.Hand, 1));
            if (crow)
            {
                f.duel.CurrentChainInfo.Last().Targets.Add(sword);
                f.duel.SolvingChainIndex = 4;
                f.Move(sword, L.Removed);
            }
            f.Solve(4);
            f.Solve(3, !crow);
            f.Solve(2);
            typeof(ClientCard).GetProperty("Disabled").SetValue(king, 1);
            f.Solve(1, true);
            Assert(f.Bot.Banished.Contains(trap) && f.Bot.GetMonsters().Single() == king
                && king.RawOverlays.SequenceEqual(new[] { Zohah }) && !f.ai.HaveSelectedCards(),
                "no release after an interrupted revival, with both costs spent" + label);
            return;
        }
        f.duel.SolvingChainIndex = 3;
        f.Move(sword, L.MonsterZone, 1);
        Assert(f.Pick(HintMsg.Release, king) == King && !f.ai.HaveSelectedCards(),
            "release King only after Night Sword arrives" + label);
        king.RawOverlays.Clear();
        f.Move(zohah, L.Grave);
        f.Move(king, L.Grave);
        f.Solve(3);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        var search = reverse ? new[] { Nauya, Habakiri, Keurse } : new[] { Keurse, Habakiri, Nauya };
        Assert(f.DeckPick(HintMsg.AddToHand, search) == Nauya && !f.ai.HaveSelectedCards(),
            "resolve the original King search after it left the field" + label);
        f.Add(Nauya, L.Hand);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.Turn = 5;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        Assert(f.ai.Executor.OnSelectCard(new[] { sword }, 1, 1, HintMsg.Release, false) == null
            && !f.ai.HaveSelectedCards(), "retire the Purification release after the chain and turn" + label);
    }

    private static void NauyaAgainstBaldrake(string branch)
    {
        var f = new OgdoadicChecks();
        f.duel.Turn = 3;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var trap = f.Add(Purification, L.Grave);
        f.Add(Aron, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        f.Move(ritual, L.SpellZone);
        f.Chain(ritual);
        f.Chain(Card(14558127, L.Hand, 1));
        f.Solve(2);
        f.Solve(1, true);
        f.Move(ritual, L.Grave);
        var zohah = f.Add(Zohah, L.MonsterZone);
        var sword = f.Add(NightSword, L.Hand);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(sword, L.MonsterZone, 1);
        var king = f.Bot.ExtraDeck.First(c => c.IsCode(King));
        if (branch != "absent")
        {
            foreach (var material in new[] { sword, zohah })
            {
                f.Move(material, L.Overlay);
                king.RawOverlays.Add(material.RawId);
            }
            f.Move(king, L.MonsterZone);
        }
        bool spent = branch == "spent";
        if (spent)
        {
            f.Chain(king);
            king.RawOverlays.Remove(sword.RawId);
            f.Move(sword, L.Grave);
            f.duel.SolvingChainIndex = 1;
        }
        var nauya = f.Add(Nauya, L.Hand);
        if (spent) f.Solve(1);
        Assert(f.Accept(nauya), "use Nauya's hand effect after Ash, King " + branch);
        f.Chain(nauya);
        f.Move(nauya, L.Grave);
        f.DragonLink(72656408, nauya);
        int reply = f.ai.OnSelectChain(new[] { trap }, new[] { Purification * 16 + 1 }, new[] { false });
        if (!spent)
        {
            Assert(reply == -1, "decline a Nauya rescue with King " + branch);
            return;
        }
        Assert(reply == 0, "save milling Nauya from Baldrake using the spent King");
        f.Chain(trap, 1);
        f.Move(trap, L.Removed);
        Assert(f.Pick(HintMsg.SpSummon, sword, nauya) == Nauya, "save the targeted Nauya over detached Night Sword");
        f.duel.CurrentChainInfo.Last().Targets.Add(nauya);
        f.duel.SolvingChainIndex = 3;
        f.Move(nauya, L.MonsterZone, 1);
        Assert(f.Pick(HintMsg.Release, king) == King, "release the spent King after reviving Nauya");
        king.RawOverlays.Clear();
        f.Move(zohah, L.Grave);
        f.Move(king, L.Grave);
        f.Solve(3);
        f.Solve(2);
        f.duel.SolvingChainIndex = 1;
        // With no opening plan attached, the hand effect prefers Keurse.
        Assert(f.DeckPick(HintMsg.ToGrave, Nunu, Keurse) == Keurse, "complete Nauya's tactical Keurse mill");
        f.Add(Keurse, L.Grave);
        f.Solve(1);
        f.duel.ChainTargets.Clear();
        f.duel.LastChainTargets.Clear();
        Assert(f.Accept(nauya, 1), "revived Nauya retains its summon trigger");
        f.Chain(nauya, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Daybreak, Lily) == Lily, "revived Nauya finds Water Lily");
        f.Add(Lily, L.Hand);
        f.Solve(1);
    }

    private static void BaoOrder(int[] order, bool reverse, bool direct = false, bool cheaper = false, bool full = false)
    {
        var f = new OgdoadicChecks();
        f.Chain(Card(Habakiri, L.Hand));
        f.Solve(1);
        f.duel.Turn = 3;
        f.Bot.LifePoints = 6400;
        f.duel.Fields[1].LifePoints = 8000;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        foreach (int id in order) f.Add(id, L.Hand);
        var ritual = f.Add(Ritual, L.Hand);
        var nauya = f.Bot.Hand.First(c => c.Id == Nauya);
        var aramasa = f.Bot.Hand.First(c => c.Id == Aramasa);
        foreach (var boss in new[] { f.Add(Murakumo, L.MonsterZone), f.Add(Futsu, L.Grave) })
            typeof(ClientCard).GetProperty("ProcCompleted").SetValue(boss, 1);
        foreach (int id in new[] { Nauya, NightSword, Saji, Habakiri, Prayers, Nunu, Aramasa,
            Ritual, 24224830, Purification, Zohah, Prayers, Lily }) f.Add(id, L.Grave);
        var keurse = f.Add(Keurse, cheaper ? L.Hand : L.Grave);
        f.Move(f.Add(Daybreak, L.Hand), L.Removed);
        f.Bot.SpellZone[2] = f.Add(24224830, L.SpellZone);
        f.Bot.SpellZone[2].Position = (int)CardPosition.FaceDownDefence;
        foreach (int id in new[] { King, Spider, Lizardose, Unicorn, Masquerena })
            f.Move(f.Bot.ExtraDeck.First(c => c.Id == id), L.Grave);
        var bao = f.Bot.ExtraDeck.First(c => c.Id == Bao);
        f.Move(bao, L.MonsterZone, 3);
        f.Move(f.Bot.ExtraDeck.First(c => c.Id == Knight), L.MonsterZone, 2);
        f.Add(Raviel, L.MonsterZone, 1).Position = (int)CardPosition.FaceUpDefence;
        f.Add(22734799, L.MonsterZone, 1).Position = (int)CardPosition.FaceUpDefence;
        f.duel.Fields[1].SpellZone[5] = Card(65861210, L.SpellZone, 1);
        string label = ", order " + String.Join(",", order) + ", reverse " + reverse + ", direct " + direct;
        if (direct)
            Assert(f.Accept(bao), "accept A Bao on the observed field" + label);
        else
        {
            var menu = f.Menu();
            menu.CanBattlePhase = true;
            Offer(menu, bao, 8, Bao * 16);
            if (full)
            {
                nauya.ActionIndex[0] = 1;
                aramasa.ActionIndex[0] = 3;
                menu.SummonableCards.Add(nauya);
                menu.SummonableCards.Add(aramasa);
                Offer(menu, nauya, 2, Nauya * 16);
                Offer(menu, f.Bot.Hand.First(c => c.Id == Lily), 4, Lily * 16);
                Offer(menu, ritual, 6, Ritual * 16);
                Offer(menu, keurse, 9, Keurse * 16);
                Offer(menu, f.Bot.Graveyard.First(c => c.Id == Purification), 7, Purification * 16 + 1);
                Offer(menu, f.Bot.Graveyard.First(c => c.Id == Zohah), 5, Zohah * 16 + 1);
                f.duel.Fields[1].SpellZone[1] = Card(0, L.SpellZone, 1);
                f.duel.Fields[1].SpellZone[1].Position = (int)CardPosition.FaceDownDefence;
                f.Add(0, L.Hand, 1);
                f.Add(0, L.Hand, 1);
            }
            var action = f.ai.OnSelectIdleCmd(menu);
            if (full && action.Action == A.Summon)
            {
                Assert(action.Index == 1, "Nauya may take the normal summon before A Bao" + label);
                return;
            }
            Assert(action.Action == A.Activate && action.Index == 8, "activate A Bao before payment" + label);
        }
        var costs = f.Bot.Hand.ToArray();
        if (reverse) Array.Reverse(costs);
        var paid = f.ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single();
        Assert(paid == (cheaper ? keurse : aramasa),
            (cheaper ? "load stranded Keurse" : "pay Aramasa and preserve Nauya for Daybreak") + label);
        if (!direct || cheaper) return;
        f.Chain(bao);
        f.Move(paid, L.Grave);
        f.Chain(f.Add(97268402, L.Grave, 1));
        f.Solve(2);
        f.Solve(1, true);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSummoning();
        f.Move(nauya, L.MonsterZone, 1);
        Assert(f.Accept(nauya, 1), "Nauya still searches after Veiler stops A Bao" + label);
        f.Chain(nauya, 1);
        f.duel.SolvingChainIndex = 1;
        Assert(f.DeckPick(HintMsg.AddToHand, Daybreak) == Daybreak && f.Bot.Hand.Any(c => c.Id == Lily),
            "find the remaining Daybreak while keeping Water Lily" + label);
    }

    private static void RavielResponse(bool discard, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Murakumo, L.MonsterZone);
        if (discard) f.Add(0, L.Hand, 1);
        // The two Sacred Beasts tributed as cost have already left the field.
        var raviel = f.Add(Raviel, L.MonsterZone, 1);
        f.Chain(raviel, 1);
        var offers = reverse ? new[] { sp, boss } : new[] { boss, sp };
        var descriptions = offers.Select(c => c.Id * 16 + 1).ToArray();
        var optional = new[] { false, false };
        int choice = f.ai.OnSelectChain(offers, descriptions, optional);
        Assert(choice == Array.IndexOf(offers, discard ? sp : boss),
            "Raviel wipe uses S:P only over a discardable negate, discard " + discard + ", reversed " + reverse);
        if (discard)
        {
            f.Chain(sp, 1);
            Assert(f.Pick(HintMsg.Remove, offers) == Murakumo && f.Pick(HintMsg.Remove, raviel, sp) == Knight,
                "save both allies from nonlethal Raviel, reversed " + reverse);
            return;
        }

        f.Chain(boss, 1);
        f.Solve(2);
        f.Solve(1, true);
        f.duel.Turn = 4;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        f.Add(0, L.Hand, 1);
        f.Chain(Card(Raviel, L.Hand, 1));
        Assert(f.ai.OnSelectChain(offers, descriptions, optional) == Array.IndexOf(offers, boss),
            "a revealed Raviel hand search after a negated wipe does not inherit wipe priority");
    }

    private static void RavielDamage(int life, DuelPhase phase, bool split, bool reverse, int expected)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.duel.Phase = phase;
        f.Bot.LifePoints = life;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Futsu, L.MonsterZone);
        var raviel = f.Add(Raviel, L.MonsterZone, 1);
        var first = new List<ClientCard> { sp, boss };
        var second = new List<ClientCard> { sp };
        if (split)
        {
            // Both attackers count towards 8000, but only Hamon is offered.
            second.Add(f.Add(Hamon, L.MonsterZone, 1));
        }
        else
        {
            // Saving two allies leaves King to be destroyed for +1000 ATK.
            var king = f.Add(King, L.MonsterZone);
            first.Add(king);
            second.Add(king);
            second.Add(raviel);
        }
        if (reverse)
        {
            first.Reverse();
            second.Reverse();
        }
        f.Chain(raviel, 1);
        string label = " at " + life + " LP in " + phase + ", split " + split + ", reversed " + reverse;
        Assert(f.Accept(sp, 1), "respond to Raviel" + label);
        if (reverse) f.Chain(sp, 1);
        Assert(f.Pick(HintMsg.Remove, first.ToArray()) == Futsu, "save Futsu before checking damage" + label);
        Assert(f.Pick(HintMsg.Remove, second.ToArray()) == expected,
            "stop lethal or save a second ally against Raviel" + label);
    }

    private static void MasquerenaPartner(bool restricted, bool reverse)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var ip = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        f.Move(ip, L.MonsterZone, 5);
        var offers = new List<ClientCard> { f.Add(Futsu, L.MonsterZone), ip, f.Add(Murakumo, L.MonsterZone) };
        if (!restricted)
        {
            var lizard = f.Bot.ExtraDeck.First(c => c.Id == Lizardose);
            f.Move(lizard, L.MonsterZone, 3);
            offers.Add(lizard);
        }
        if (reverse) offers.Reverse();
        f.Chain(f.Add(Raviel, L.MonsterZone, 1), 1);
        string label = ", restricted " + restricted + ", reversed " + reverse;
        Assert(f.Accept(ip), "link before Raviel destroys the field" + label);
        f.Chain(ip);
        f.duel.SolvingChainIndex = 2;
        Assert(f.Pick(HintMsg.SpSummon, f.Bot.ExtraDeck.First(c => c.Id == Knight)) == Knight,
            "select S:P before choosing its materials" + label);
        // SelectUnselect offers one material at a time during the Link Summon.
        Assert(f.Pick(HintMsg.LinkMaterial, offers.ToArray()) == Masquerena, "use the mandatory I:P first" + label);
        offers.Remove(ip);
        Assert(f.Pick(HintMsg.LinkMaterial, offers.ToArray()) == (restricted ? Futsu : Lizardose),
            "spend Lizardose before a ritual for S:P" + label);
    }

    private static void ProtectedKnightDamage(int life, bool reverse, bool returned, int expected,
        bool lateHamon = false, bool nextTurn = false, bool tokenOnly = false)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.Bot.LifePoints = life + (lateHamon ? 0 : 1000);
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var ip = f.Bot.ExtraDeck.First(c => c.Id == Masquerena);
        var lizard = f.Bot.ExtraDeck.First(c => c.Id == Lizardose);
        var sp = f.Bot.ExtraDeck.First(c => c.Id == Knight);
        f.Move(ip, L.MonsterZone, 5);
        f.Move(lizard, L.MonsterZone, 1);
        var boss = f.Add(Murakumo, L.MonsterZone);
        var futsu = tokenOnly ? null : f.Add(Futsu, L.MonsterZone);
        var token = f.Add(Token, L.MonsterZone);
        var raviel = f.Add(Raviel, L.MonsterZone, 1);
        var hamon = lateHamon ? null : f.Add(Hamon, L.MonsterZone, 1);
        string label = " at " + life + " LP, reversed " + reverse + ", returned " + returned
            + ", late Hamon " + lateHamon + ", next turn " + nextTurn + ", token only " + tokenOnly;

        // Observe an actual Link Summon during I:P's resolution. A copy
        // of I:P in the graveyard alone would not prove protection.
        Assert(f.Accept(ip), "use I:P with a Sacred Beast on the field" + label);
        f.Chain(ip);
        f.duel.SolvingChainIndex = 1;
        Assert(f.Pick(HintMsg.SpSummon, sp) == Knight, "choose S:P for I:P" + label);
        f.ai.OnSelectCard(new[] { ip, lizard }, 2, 2, HintMsg.LinkMaterial, false);
        lizard.LastLocation = ip.LastLocation = L.MonsterZone;
        f.Move(lizard, L.Grave);
        f.Move(ip, L.Grave);
        sp.LastLocation = L.Extra;
        f.Move(sp, L.MonsterZone, 5);
        f.ai.CleanSelectMaterials();
        f.duel.SummoningCards.Add(sp);
        f.duel.LastSummonPlayer = 0;
        f.ai.OnSpSummoning();
        sp.IsSpecialSummoned = true;
        f.duel.LastSummonedCards.Add(sp);
        f.ai.OnSpSummoned();
        f.duel.SummoningCards.Clear();
        f.Solve(1);
        if (lateHamon)
            hamon = f.Add(Hamon, L.MonsterZone, 1);
        else
        {
            // Hamon's once-per-turn damage has already triggered on the materials.
            f.Chain(hamon, 1);
            f.Bot.LifePoints -= 1000;
            f.Solve(1);
        }
        if (nextTurn)
        {
            f.duel.Player = 0;
            f.duel.Turn = 3;
            f.ai.OnNewTurn();
            f.duel.Player = 1;
            f.duel.Turn = 4;
            f.ai.OnNewTurn();
            f.ai.OnNewPhase();
        }
        if (returned)
        {
            f.Move(sp, L.Removed);
            f.Move(sp, L.MonsterZone, 1);
        }

        f.Chain(raviel, 1);
        Assert(f.Accept(sp, 1), "respond to Raviel after I:P resolved" + label);
        if (reverse) f.Chain(sp, 1);
        var first = tokenOnly ? new[] { sp, token, boss } : new[] { sp, token, futsu, boss };
        var second = tokenOnly ? new[] { hamon, sp, token } : new[] { hamon, sp, token, futsu };
        if (reverse)
        {
            Array.Reverse(first);
            Array.Reverse(second);
        }
        Assert(f.Pick(HintMsg.Remove, first) == Murakumo, "save Murakumo before Raviel" + label);
        // The token gives Raviel 1000 ATK without reaching the graveyard.
        // A protected S:P absorbs 1600, then goes to the graveyard in battle
        // for 1000 damage if Hamon is still live. Saving S:P leaves no blocker.
        Assert(f.Pick(HintMsg.Remove, second) == expected, "account for S:P and the Daybreak token" + label);
    }

    private static void SplitAttack(int life)
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.Bot.LifePoints = life;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Futsu, L.MonsterZone);
        var attacker = f.Add(46986414, L.MonsterZone, 1);
        f.Add(89631139, L.MonsterZone, 1); // visible but absent from the target list
        f.Chain(Card(12580477, L.SpellZone, 1));
        Assert(f.Accept(sp, 1), "Answer a wipe with two visible attackers");
        Assert(f.Pick(HintMsg.Remove, sp, boss) == Futsu, "Keep the first friendly target against split damage");
        Assert(f.Pick(HintMsg.Remove, sp, attacker) == (life == 5500 ? attacker.Id : Knight),
            "Count all visible attackers and choose only an offered attacker at " + life);
    }

    private static void KnightSurvival()
    {
        var f = new OgdoadicChecks();
        f.duel.Player = 1;
        f.duel.Turn = 2;
        f.Bot.LifePoints = 2000;
        f.ai.OnNewTurn();
        f.ai.OnNewPhase();
        var sp = f.Add(Knight, L.MonsterZone);
        var boss = f.Add(Futsu, L.MonsterZone);
        var attacker = f.Add(46986414, L.MonsterZone, 1);
        f.Chain(Card(12580477, L.SpellZone, 1));
        Assert(f.Accept(sp, 1), "Answer a one-sided wipe before lethal");
        Assert(f.Pick(HintMsg.Remove, sp, boss) == Futsu, "Keep the first friendly target");
        Assert(f.Pick(HintMsg.Remove, sp, attacker) == attacker.Id, "Remove the lethal attacker until the End Phase");
    }

    public static int Main(string[] args)
    {
        try
        {
            NamedCardsManager.Init(Path.GetFullPath(args[0]));
            typeof(GameAI).Assembly.GetType("WindBot.Program").GetProperty("Rand", Flags).SetValue(null, new Random(11));
            DecksManager.Init();
            bool extra = false;
            foreach (string line in File.ReadAllLines("Decks/AI_Ogdoadic.ydk"))
            {
                if (line == "#extra") extra = true;
                if (line == "!side") break;
                int id;
                if (Int32.TryParse(line, out id)) (extra ? Extra : MainDeck).Add(Card(id, L.Deck).Id);
            }
            Assert(MainDeck.Count == 40 && Extra.Count == 15 && MainDeck.Concat(Extra).All(id => NamedCard.Get(id) != null), "deck shape and metadata");
            Opening();
            Tokens();
            Mitsurugi();
            Interruptions();
            Recovery();
            Responses();
            PrayersAgainstDuster("save", false);
            PrayersAgainstDuster("save", true);
            PrayersAgainstDuster("low LP", false);
            PrayersAgainstDuster("no Habakiri", false);
            PrayersAgainstDuster("unused reveal", true);
            PrayersWithCalled("paired", false);
            PrayersWithCalled("paired", true);
            PrayersWithCalled("another Called", true);
            PrayersWithCalled("spent", true);
            PrayersWithCalled("other set", false);
            PrayersWithCalled("low LP", true);
            BaoAgainstDuster("Murakumo", true, true);
            BaoAgainstDuster("Purification", false, true);
            BaoAgainstSeventh("save", false);
            BaoAgainstSeventh("save", true);
            BaoAgainstSeventh("monster", false);
            BaoAgainstSeventh("other set", true);
            BaoAgainstSeventh("Murakumo", false);
            BaoAgainstSeventh("Murakumo", true);
            BaoAgainstSeventh("Crow", false);
            BaoAgainstSpiral("save", false);
            BaoAgainstSpiral("save", true);
            foreach (string branch in new[] { "Nauya", "Cloudragon", "destroy", "revive", "monster", "other set", "missing target" })
                BaoAgainstSpiral(branch, false);
            BaoAgainstDuster("prayers", false);
            BaoAgainstDuster("prayers", true);
            BaoAgainstDuster("alone", false);
            BaoAgainstDuster("monster", true);
            BaoAgainstDuster("Murakumo", false);
            BaoAgainstDuster("Purification", true);
            Extensions();
            RainAgainstAsh(false);
            RainAgainstAsh(true);
            KeepCalledBy();
            RainAfterCalled(true, false);
            RainAfterCalled(true, true);
            RainAfterCalled(false, false);
            RainAfterCalled(false, true);
            RainAfterCalled(true, false, expired: true);
            RainAfterCalled(true, true, cheaper: true);
            PayAfterNunu(SnakeRain, true);
            PayAfterNunu(Zohah, false);
            PayAfterNunu(Zohah, true);
            PayAfterNunu(Zohah, false, true);
            PayAfterNunu(Zohah, true, true);
            NegatedReveal();
            TwoRemnants();
            RedirectAfterSet(NightSword, "Daruma");
            RedirectAfterSet(NightSword, "defense");
            RedirectAfterSet(Nunu, "set");
            RedirectAfterSet(Nunu, "unchanged");
            RedirectAfterSet(Nunu, "ally");
            RedirectAfterSet(Nunu, "defense");
            RedirectAfterSet(Nunu, "Echidna");
            RedirectAfterSet(Nunu, "Keurse");
            NunuRestriction();
            OccupiedZones();
            RitualAndKeurse();
            BattleBeforeRitual(false, false);
            BattleBeforeRitual(true, false);
            BattleBeforeRitual(true, true);
            BattleBeforeSetting(1200, true, "open");
            BattleBeforeSetting(1201, false, "open");
            BattleBeforeSetting(1200, true, "locked");
            BattleBeforeSetting(1200, false, "defense");
            BattleBeforeSetting(1200, false, "unknown");
            BattleBeforeSetting(1200, false, "dangerous");
            BattleBeforeSetting(1200, false, "spent");
            BattleBeforeSetting(1200, false, "defending");
            BattleBeforeSetting(3201, false, "empty");
            BattleBeforeSetting(1200, false, "unavailable");
            DirectAfterWipe("observed", 1700, true);
            DirectAfterWipe("open", 3200, true);
            DirectAfterWipe("open", 3201, false);
            DirectAfterWipe("prayers", 3200, false);
            DirectAfterWipe("partner", 3200, true);
            DirectAfterWipe("locked", 3200, false);
            DirectAfterWipe("negated", 3200, true);
            DirectAfterWipe("previous", 3200, false);
            DirectAfterWipe("expired", 3200, true);
            PrayersAfterSet("Book");
            PrayersAfterSet("Daruma");
            PrayersAfterSet("negated");
            PrayersAfterSet("ally");
            PrayersAfterSet("defense");
            PrayersAfterSet("locked");
            RiseAfterDaruma("flip", false);
            RiseAfterDaruma("flip", true);
            RiseAfterDaruma("removed", true);
            RiseAfterDaruma("unoffered", false);
            RiseAfterDaruma("unavailable", true);
            RiseAfterDaruma("locked", false);
            RiseAfterDaruma("defense", true);
            RiseAfterDaruma("blocker", false);
            AronAfterDaruma("held", false);
            AronAfterDaruma("held", true);
            AronAfterDaruma("spent", false);
            AronAfterDaruma("spent", true);
            AronAfterDaruma("unoffered", false);
            AronAfterDaruma("empty", true);
            AronAfterDaruma("noFutsu", false);
            AronAfterDaruma("noTrap", true);
            AronAfterDaruma("short", true);
            AronAfterDaruma("exact", false);
            AronAfterDaruma("enough", true);
            AronAfterDaruma("removed", false);
            PrayersAfterFlip("flip");
            PrayersAfterFlip("search");
            PrayersAfterFlip("ritual");
            PrayersAfterFlip("room");
            PrayersAfterFlip("enemy");
            PrayersAfterFlip("unavailable");
            PrayersAfterFlip("ordinary");
            PrayersAfterFlip("response");
            PurificationAfterPrayers("spent", false);
            PurificationAfterPrayers("spent", true);
            PurificationAfterPrayers("early", true);
            PurificationAfterPrayers("held", false);
            PurificationAfterPrayers("held", true);
            PurificationAfterPrayers("heldEarly", true);
            PurificationAfterPrayers("heldAsh", false);
            PurificationAfterPrayers("heldNoProof", true);
            PurificationAfterPrayers("heldUsed", false);
            PurificationAfterPrayers("heldMaxx", true);
            PurificationAfterPrayers("heldDroll", false);
            PurificationAfterPrayers("heldMissing", true);
            PurificationAfterPrayers("heldSpell", false);
            PurificationAfterPrayers("heldLocked", true);
            PurificationAfterPrayers("ritual", true);
            PurificationAfterPrayers("exact", false);
            PurificationAfterPrayers("short", true);
            PurificationAfterPrayers("enough", false);
            PurificationAfterPrayers("unavailable", true);
            PurificationAfterPrayers("faceup", false);
            PurificationAfterPrayers("locked", true);
            PurificationAfterPrayers("blocker", false);
            PurificationAfterPrayers("backrow", true);
            PurificationAfterPrayers("opponent", true);
            PurificationAfterPrayers("main", false);
            FreePrayersAfterAron("revive", false);
            FreePrayersAfterAron("revive", true);
            FreePrayersAfterAron("early", false);
            FreePrayersAfterAron("exact", true);
            FreePrayersAfterAron("negated", false);
            FreePrayersAfterAron("search", false);
            FreePrayersAfterAron("trap", true);
            FreePrayersAfterAron("main", false);
            FreePrayersAfterAron("unsafe", false);
            FreePrayersAfterAron("full", false);
            FreePrayersAfterAron("improper", false);
            FreePrayersAfterAron("lock", false);
            LilyAfterAron("plan", false);
            LilyAfterAron("plan", true);
            LilyAfterAron("fallback", false);
            LilyAfterAron("droll", true);
            LilyAfterAron("crow", false);
            LilyAfterAron("absent", true);
            LilyAfterAron("live", false);
            LilyAfterAron("spent", true);
            LilyAfterAron("held", false);
            LilyAfterAron("reveal", true);
            LilyAfterAron("main", false);
            AttackReturnedTyphon("pair", 200, true);
            AttackReturnedTyphon("aron", 400, true);
            AttackReturnedTyphon("aron", 401, false);
            AttackReturnedTyphon("haba", 300, true);
            AttackReturnedTyphon("haba", 301, false);
            AttackReturnedTyphon("full", 200, false);
            AttackReturnedTyphon("defense", 200, false);
            AttackReturnedTyphon("unavailable", 200, false);
            AttackReturnedTyphon("empty", 200, false);
            AttackReturnedTyphon("spent", 200, false);
            AttackReturnedTyphon("material", 200, false);
            AttackReturnedTyphon("backrow", 200, false);
            FutsuAfterTyphon("recover", false);
            FutsuAfterTyphon("recover", true);
            FutsuAfterTyphon("early", false);
            FutsuAfterTyphon("negated", true);
            FutsuAfterTyphon("live", false);
            FutsuAfterTyphon("absent", true);
            FutsuAfterTyphon("spent", false);
            FutsuAfterTyphon("boss", true);
            FutsuAfterTyphon("aron", false);
            BattleOrder();
            DamageTarget(600, true, false, false, false);
            DamageTarget(700, true, false, false, false);
            DamageTarget(701, false, false, false, false);
            DamageTarget(1400, false, false, false, false);
            DamageTarget(600, false, true, false, false);
            DamageTarget(600, false, true, true, false);
            DamageTarget(600, true, false, false, true);
            RecheckDamage();
            ExpiredTree(false);
            ExpiredTree(true);
            BlockedNauya(false, false);
            BlockedNauya(false, true);
            BlockedNauya(true, false);
            PaidPrayers(801);
            PaidPrayers(1600);
            PrayersAccess(0, false);
            PrayersAccess(0, true);
            PrayersAccess(47355498, true);
            PrayersAccess(26586849, true);
            OptionalWipe(700, true);
            OptionalWipe(701, true);
            OptionalWipe(700, false);
            KnightLock(false, 700);
            KnightLock(false, 701);
            KnightLock(true, 700);
            KnightWipe(12580477, false, false);
            KnightWipe(53129443, false, true);
            KnightWipe(53129443, true, true);
            KnightWipe(Murakumo, false, true);
            KnightHold(false, true);
            KnightHold(true, true);
            KnightHold(false, false);
            KnightCombat(1200);
            KnightCombat(1201);
            JointResponse(0);
            JointResponse(1);
            ChainedWipe(12580477);
            ChainedWipe(53129443);
            InterveningReply();
            PurificationPriority(false, 0);
            PurificationPriority(false, 1);
            PurificationPriority(true, 0);
            PurificationPriority(true, 1);
            PurificationFallback(true);
            PurificationFallback(false);
            PurificationChained();
            KnightAgainstDraglubion("alone", false);
            KnightAgainstDraglubion("alone", true);
            KnightAgainstDraglubion("disabled", false);
            KnightAgainstDraglubion("partner", true);
            KnightAgainstDraglubion("targeted", true);
            KnightLinkTargets("sets", false);
            KnightLinkTargets("sets", true);
            KnightLinkTargets("Released", false);
            KnightLinkTargets("Released", true);
            KnightLinkTargets("monster", false);
            KnightLinkTargets("unoffered", true);
            KnightLinkTargets("rescue", true);
            KnightLinkTargets("Seventh", true);
            KnightAgainstSchwarzschild("pair", false);
            KnightAgainstSchwarzschild("pair", true);
            KnightAgainstSchwarzschild("absent", false);
            KnightAgainstSchwarzschild("live", true);
            KnightAgainstSchwarzschild("both", false);
            KnightAgainstSchwarzschild("temporary", true);
            KnightAgainstBaldrake("discard", false);
            KnightAgainstBaldrake("discard", true);
            KnightAgainstBaldrake("Seventh", false);
            KnightAgainstBaldrake("Seventh", true);
            KnightAgainstBaldrake("Lubellion", false);
            KnightAgainstBaldrake("Regained", false);
            KnightAgainstBaldrake("Released", false);
            KnightAgainstBaldrake("bare", false);
            KnightAgainstBaldrake("temporary", false);
            foreach (int discarded in new[] { 33854624, 6637331 })
            {
                KnightAgainstBaldrake("discard", false, discarded);
                KnightAgainstBaldrake("discard", true, discarded);
                KnightAgainstBaldrake("Lubellion", false, discarded);
            }
            KnightAgainstBaldrake("field", false, 6637331);
            KnightAgainstTyphon("pair", false);
            KnightAgainstTyphon("pair", true);
            KnightAgainstTyphon("lily", false);
            KnightAgainstTyphon("lily", true);
            foreach (string branch in new[] { "active", "edge", "low", "decoy", "absent", "negated", "disabled",
                "no overlay", "lost", "unknown", "permanent", "stopped permanent", "interrupt" })
                foreach (bool reverse in new[] { false, true })
                    KnightAgainstGradielle(branch, reverse);
            KnightAgainstTyphon("exact", false);
            KnightAgainstTyphon("short", true);
            KnightAgainstTyphon("unavailable", false);
            KnightAgainstTyphon("defense", true);
            KnightAgainstTyphon("material", false);
            KnightAgainstTyphon("backrow", true);
            KnightAgainstTyphon("late", false);
            KnightOverlap(false, true, false);
            KnightOverlap(true, true, false);
            KnightOverlap(true, false, false);
            KnightOverlap(true, true, true);
            KnightSurvival();
            SplitAttack(5500);
            SplitAttack(5501);
            RavielResponse(false, false);
            RavielResponse(true, false);
            RavielResponse(true, true);
            RavielDamage(8000, DuelPhase.Main1, true, false, Hamon);
            RavielDamage(8000, DuelPhase.Main1, true, true, Hamon);
            RavielDamage(8001, DuelPhase.Main1, true, true, Knight);
            RavielDamage(5000, DuelPhase.Main1, false, false, Raviel);
            RavielDamage(5001, DuelPhase.Main1, false, true, Knight);
            RavielDamage(5000, DuelPhase.BattleStart, false, true, Raviel);
            RavielDamage(5000, DuelPhase.BattleStep, false, false, Raviel);
            RavielDamage(5000, DuelPhase.Main2, false, true, Knight);
            DrawnSerpent(true, false);
            DrawnSerpent(false, false);
            DrawnSerpent(false, true);
            LizardoseAfterKing("Ash", false);
            LizardoseAfterKing("Ash", true);
            LizardoseAfterKing("Veiler", true);
            LizardoseAfterKing("Baldrake", false);
            LizardoseAfterKing("Baldrake", true);
            LizardoseAfterKing("missing", true);
            LizardoseAfterKing("unobserved", false);
            LizardoseAfterKing("Book", true);
            SerpentPayment(false, false, false);
            SerpentPayment(true, false, false);
            SerpentPayment(true, true, false);
            SerpentPayment(true, true, true);
            DrawnKeurse();
            EchidnaRecovery(8000);
            EchidnaRecovery(8000, negated: true);
            EchidnaRecovery(8000, reset: true);
            EchidnaRecovery(8000, restricted: true);
            EchidnaRecovery(800, direct: true);
            EchidnaRecovery(8000, direct: true);
            SaveZohah(true, false, false);
            ZohahAfterBao("keep", false);
            ZohahAfterBao("keep", true);
            foreach (string branch in new[] { "live mill", "live search", "live Nunu", "Aron", "no King",
                "no Saji", "no Habakiri", "Maxx", "Droll", "reset", "trap", "duplicate" })
                ZohahAfterBao(branch, true);
            SaveZohah(false, false, false);
            SaveZohah(false, true, false);
            SaveZohah(true, true, true);
            SaveZohah(false, false, true);
            RainBeforeSerpent(false);
            RainBeforeSerpent(true);
            MasquerenaAfterBattle(false, false);
            MasquerenaAfterBattle(false, true);
            MasquerenaAfterBattle(true, false);
            MasquerenaAfterBattle(true, true);
            MasquerenaAgainstSeventh("sets", false);
            MasquerenaAgainstSeventh("sets", true);
            MasquerenaAgainstSeventh("only", false);
            MasquerenaAgainstSeventh("monster", false);
            MasquerenaAgainstSeventh("targeted", true);
            MasquerenaAgainstSeventh("Schwarzschild", true);
            MasquerenaTiming(true, false);
            MasquerenaTiming(true, true);
            MasquerenaTiming(false, false);
            MasquerenaTiming(false, true);
            ReleasedAfterTribute("old grave", false);
            ReleasedAfterTribute("spent", true);
            ReleasedAfterTribute("Droll", false);
            ReleasedAfterTribute("no Knight", true);
            ReleasedAfterTribute("live", false);
            ReleasedAfterTribute("live", true);
            ReleasedAfterTribute("live", true, "other");
            ReleasedAfterTribute("live", false, "rescue");
            ReleasedAfterTribute("live", true, "rescue");
            ReleasedAfterTribute("live", false, "Crow");
            OrdinaryPurification();
            AronRecovery(false, false, false);
            AronRecovery(false, true, true);
            AronRecovery(true, true, false);
            AronRecovery(true, false, true);
            AronWithHabakiri("live", false);
            AronWithHabakiri("live", true);
            AronWithHabakiri("spent", false);
            AronWithHabakiri("Nauya", true);
            AronWithHabakiri("gone", false);
            AronWithHabakiri("Crow", true);
            AronWithHabakiri("negated", false);
            ZohahForAron("Futsu", false);
            ZohahForAron("Futsu", true);
            ZohahForAron("sole", false);
            ZohahForAron("Nauya", true);
            ZohahForAron("Ash", true);
            BystialOverPrayers(6637331, false, "Druiswurm");
            BystialOverPrayers(33854624, true, "Magnamhut");
            BystialOverPrayers(60242223, true, "Saronir");
            BystialOverPrayers(6637331, true, "Crow");
            BystialOverPrayers(60242223, false, "foreign");
            BystialOverPrayers(0, false, "unknown");
            BaldrakeAfterRitual(false, true, false);
            BaldrakeAfterRitual(true, true, false);
            BaldrakeAfterRitual(false, false, false);
            BaldrakeAfterRitual(true, true, true);
            ZohahIgnitionControl();
            MagnamhutAfterDaybreak("live", false);
            MagnamhutAfterDaybreak("live", true);
            MagnamhutAfterDaybreak("Crow", true);
            MagnamhutAfterDaybreak("unrelated", false);
            MagnamhutAfterDaybreak("negated", true);
            KusanagiAgainstBaldrake("live", false);
            KusanagiAgainstBaldrake("live", true);
            KusanagiAgainstBaldrake("missing", true);
            KusanagiAgainstBaldrake("spent", false);
            KusanagiAgainstBaldrake("Crow", true);
            FutsuAgainstBaldrake("live");
            FutsuAgainstBaldrake("spent");
            FutsuAgainstBaldrake("unconfirmed");
            FutsuAgainstBaldrake("Droll");
            RitualFacingBaldrake(true, false);
            RitualFacingBaldrake(true, true);
            RitualFacingBaldrake(false, false);
            RitualFacingBaldrake(false, true);
            foreach (string branch in new[] { "disabled", "empty", "no Druiswurm", "missing", "unavailable",
                "spent", "spent Druiswurm", "hand", "reset", "Crow", "Impulse" })
                RitualFacingBaldrake(true, false, branch);
            HandFutsuAfterWipe("open", false);
            HandFutsuAfterWipe("open", true);
            HandFutsuAfterWipe("exact", false);
            HandFutsuAfterWipe("enough", false);
            HandFutsuAfterWipe("absent", true);
            HandFutsuAfterWipe("full", true);
            HandFutsuAfterWipe("Ash", false);
            KeepNunuBeforeLabrynth(false);
            KeepNunuBeforeLabrynth(true);
            MurakumoWithPartners("King", 5700, true);
            MurakumoWithPartners("King", 7500, true, true);
            MurakumoWithPartners("King", 7501, false);
            MurakumoWithPartners("before King", 5700, false);
            MurakumoWithPartners("Saji", 5700, true);
            MurakumoWithPartners("Saji", 6400, true, true);
            MurakumoWithPartners("Saji", 6401, false);
            MurakumoWithPartners("before Aron", 5700, false);
            MurakumoWithPartners("Habakiri", 7900, true);
            MurakumoWithPartners("negated", 5700, true);
            MurakumoWithPartners("narrow", 5700, true);
            foreach (string branch in new[] { "defense", "spent", "lowered", "boss restricted", "partner restricted",
                "blocker", "backrow", "locked", "closed" })
                MurakumoWithPartners(branch, 5700, false);
            SaveAramasaWithNunu("save", false);
            SaveAramasaWithNunu("save", true);
            foreach (string branch in new[] { "other", "self", "extra body", "Droll", "Maxx", "Drain", "no Saji",
                "no Habakiri", "spent search", "spent Habakiri", "spent Saji", "Crow", "Belle" })
                SaveAramasaWithNunu(branch, false);
            SaveAramasaWithNunu("save", false, true);
            SaveAramasaWithNunu("save", true, true);
            foreach (string branch in new[] { "other", "wrong Nunu", "self", "Droll", "no Saji", "spent search",
                "missing target", "negated first", "negated second", "Crow", "Belle" })
                SaveAramasaWithNunu(branch, false, true);
            BattleAfterDruiswurm("direct", false);
            BattleAfterDruiswurm("direct", true);
            foreach (string branch in new[] { "exact", "short", "no effect", "defense", "blocker", "locked", "reset", "closed" })
                BattleAfterDruiswurm(branch, false);
            RitualAgainstMagnamhut("recover", false);
            RitualAgainstMagnamhut("recover", true);
            RitualAgainstMagnamhut("exact", false);
            RitualAgainstMagnamhut("short", false);
            RitualAgainstMagnamhut("missing", true);
            RitualAgainstMagnamhut("Crow", true);
            BattleAfterBaldrake("direct", false);
            BattleAfterBaldrake("direct", true);
            foreach (string branch in new[] { "short", "empty grave", "blocker", "missing boss", "restricted",
                "locked", "closed", "negated", "reset" })
                BattleAfterBaldrake(branch, false);
            AronAfterNunu("save", true, false);
            AronAfterNunu("save", true, true);
            AronAfterNunu("save", false, false);
            AronAfterNunu("save", false, true);
            foreach (string branch in new[] { "other", "Druiswurm", "negated", "no fodder", "no Zohah", "normal spent", "Belle" })
                AronAfterNunu(branch, false, false);
            foreach (string branch in new[] { "Veiler", "no target", "Maxx", "reset" })
                AronAfterNunu("save", true, false, branch);
            foreach (bool futsu in new[] { true, false })
                foreach (bool reverse in new[] { false, true })
                    AronAfterNunu("save", futsu, reverse, exchange: "Imperm");
            foreach (string branch in new[] { "Veiler", "no Keurse", "lock", "Ash", "Crow", "spent",
                "four", "short", "full", "no Lily", "reset", "Ash Lily" })
                AronAfterNunu("save", true, false, exchange: branch);
            ReserveNunu("Veiler", false);
            ReserveNunu("Veiler", true);
            ReserveNunu("Impermanence", false);
            ReserveNunu("Impermanence", true);
            ReserveNunu("single", false);
            ReserveNunu("single", true);
            foreach (string branch in new[] { "clean", "no trap", "not offered", "wrong target", "no reserve",
                "negated first", "negated second" })
                ReserveNunu(branch, false);
            KingAgainstFieldBaldrake("recover", false);
            KingAgainstFieldBaldrake("recover", true);
            foreach (string branch in new[] { "three names", "no Nauya", "no Lily", "extra body", "Droll", "Maxx",
                "Drain", "spent search", "spent trap", "hand", "no target", "Crow", "Belle" })
                KingAgainstFieldBaldrake(branch, false);
            KingUnderNegate("Impermanence", false);
            KingUnderNegate("Impermanence", true);
            KingUnderNegate("Veiler", false);
            KingUnderNegate("Veiler", true);
            KingUnderNegate("other", false);
            KingUnderNegate("direct", false);
            KingUnderNegate("Droll", false);
            KingUnderNegate("Crow", true);
            KingUnderNegate("Belle", false);
            NauyaAgainstBaldrake("spent");
            NauyaAgainstBaldrake("absent");
            NauyaAgainstBaldrake("unspent");
            BaoOrder(new[] { Aramasa, Nauya, Lily }, true);
            BaoOrder(new[] { Lily, Nauya, Aramasa }, false);
            BaoOrder(new[] { Nauya, Lily, Aramasa }, true);
            BaoOrder(new[] { Lily, Aramasa, Nauya }, true, direct: true);
            BaoOrder(new[] { Nauya, Aramasa, Lily }, false, direct: true, cheaper: true);
            BaoOrder(new[] { Aramasa, Lily, Nauya }, true, full: true);
            BaoOrder(new[] { Lily, Nauya, Aramasa }, false, full: true);
            ProtectedKnightDamage(8000, false, false, Futsu);
            ProtectedKnightDamage(8001, true, false, Futsu);
            ProtectedKnightDamage(7400, false, false, Hamon);
            ProtectedKnightDamage(7401, true, false, Futsu);
            ProtectedKnightDamage(8001, true, true, Hamon);
            MasquerenaPartner(true, false);
            MasquerenaPartner(false, false);
            MasquerenaPartner(false, true);
            ProtectedKnightDamage(8000, false, false, Hamon, lateHamon: true);
            ProtectedKnightDamage(8001, true, false, Hamon, lateHamon: true);
            ProtectedKnightDamage(8400, true, false, Hamon, lateHamon: true);
            ProtectedKnightDamage(8401, false, false, Futsu, lateHamon: true);
            ProtectedKnightDamage(8001, true, false, Hamon, nextTurn: true);
            ProtectedKnightDamage(9000, false, false, Hamon, lateHamon: true, tokenOnly: true);
            ProtectedKnightDamage(9001, true, false, Knight, lateHamon: true, tokenOnly: true);
            KeurseAfterKing(KingBranch.Search, false);
            KeurseAfterKing(KingBranch.Ash, false);
            KeurseAfterKing(KingBranch.Ash, true);
            KeurseAfterKing(KingBranch.Direct, true);
            KeurseAfterKing(KingBranch.Belle, false);
            KeurseAfterKing(KingBranch.Crow, true);
            KeurseAfterKing(KingBranch.Veiler, false);
            KeurseAfterKing(KingBranch.Veiler, true, AshRevival.Accepted);
            KeurseAfterKing(KingBranch.Ash, false, AshRevival.Accepted);
            KeurseAfterKing(KingBranch.Direct, true, AshRevival.Accepted);
            KeurseAfterKing(KingBranch.Ash, true, AshRevival.Droll);
            KeurseAfterKing(KingBranch.Ash, false, AshRevival.StopSearch);
            Console.WriteLine("Passed " + checkedCount + " synthetic checks.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return 1;
        }
    }
}
