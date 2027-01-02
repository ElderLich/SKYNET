using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using YGOSharp.Network;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;
using Id = WindBot.Game.AI.Decks.CyberDragonFusionExecutor.CardId;
using Action = WindBot.Game.MainPhaseAction.MainAction;

// Synthetic legal offers. Run against the Standard CDB and AI_CyberDragonFusion.ydk.
internal static class CyberDragonFusionChecks
{
    private static Deck deck;
    private static Duel duel;
    private static GameAI ai;
    private static ClientField bot;
    private static int checks;

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("FAIL " + message);
        Console.WriteLine("PASS " + message);
        checks++;
    }

    private static ClientCard Make(int id, CardLocation location)
    {
        return new ClientCard(id, location, 0, (int)CardPosition.FaceUpAttack) { Controller = 0 };
    }

    // Populate the same dynamic fields used by the dispatcher after a card update.
    private static void UpdateStats(ClientCard card, int? attack = null, int? level = null)
    {
        NamedCard data = card.Data;
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        using (var reader = new BinaryReader(stream))
        {
            writer.Write((int)(Query.Type | Query.Level | Query.Rank | Query.Race | Query.Attribute
                | Query.Attack | Query.Defence | Query.BaseAttack | Query.BaseDefence | Query.Link));
            writer.Write(data.Type);
            writer.Write(level ?? (data.HasType(CardType.Xyz) || data.HasType(CardType.Link) ? 0 : data.Level));
            writer.Write(data.HasType(CardType.Xyz) ? data.Level : 0);
            writer.Write(data.Attribute);
            writer.Write(data.Race);
            writer.Write(attack ?? data.Attack);
            writer.Write(data.Defense);
            writer.Write(data.Attack);
            writer.Write(data.Defense);
            writer.Write(data.HasType(CardType.Link) ? data.Level : 0);
            writer.Write(data.LinkMarker);
            stream.Position = 0;
            card.Update(reader, duel);
        }
    }

    private static ClientCard Body(int id, int slot)
    {
        ClientCard card = Make(id, CardLocation.MonsterZone);
        UpdateStats(card);
        card.Sequence = slot;
        bot.MonsterZone[slot] = card;
        return card;
    }

    private static void Start(int turn = 1, params int[] hand)
    {
        duel = new Duel { Turn = turn, Player = 0, Phase = DuelPhase.Main1, IsNewRule = true, IsNewRule2020 = true };
        bot = duel.Fields[0];
        bot.Init(deck.Cards.Count - hand.Length, 0, 0);
        var remaining = deck.Cards.ToList();
        foreach (int id in hand)
        {
            NamedCard printing = remaining.First(c => c.Id == id || NamedCard.IsAltartAlias(c.Id, c.Alias) && c.Alias == id);
            remaining.Remove(printing);
            ClientCard card = Make(printing.Id, CardLocation.Hand);
            UpdateStats(card);
            card.Sequence = bot.Hand.Count;
            bot.Hand.Add(card);
        }
        bot.SetInitialDeck(remaining);
        duel.Fields[1].Init(40, 0, 1);
        duel.Fields[1].LifePoints = bot.LifePoints = 8000;
        foreach (NamedCard card in deck.ExtraCards)
        {
            ClientCard extra = Make(card.Id, CardLocation.Extra);
            UpdateStats(extra);
            extra.Sequence = bot.ExtraDeck.Count;
            bot.ExtraDeck.Add(extra);
        }
        ai = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "CyberDragonFusion", Dialog = "default" }), duel);
        ai.Executor = DecksManager.Instantiate(ai, duel);
        ai.OnNewTurn();
        ai.OnNewPhase();
    }

    private static Action Offer(bool bond, bool little = false)
    {
        duel.MainPhase = new MainPhase { CanEndPhase = true };
        if (bond)
        {
            duel.MainPhase.ActivableCards.Add(Make(Id.Bond, CardLocation.Hand));
            duel.MainPhase.ActivableDescs.Add(0);
            duel.MainPhase.ActivableIndexes.Add(0);
        }
        if (little)
            duel.MainPhase.SpecialSummonableCards.Add(bot.ExtraDeck.First(c => c.Id == Id.Little));
        return ai.OnSelectIdleCmd(duel.MainPhase).Action;
    }

    private static void ResolveFusion(int spell, int fusion, bool negated = false)
    {
        BeginLink(Make(spell, CardLocation.SpellZone));
        duel.SolvingChainIndex = 1;
        if (negated)
            duel.NegatedChainIndexList.Add(1);
        else
        {
            bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == fusion));
            ai.OnMove(Body(fusion, 0), 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        }
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void BondChecks()
    {
        Start();
        Check(NamedCard.Get(Id.Eternity).Attack == 2800 && NamedCard.Get(Id.Rampage).Attack == 2100
            && NamedCard.Get(Id.Dawn).Attack == 0, "Printed Fusion attacks match the Standard deck");
        Check(Offer(true) == Action.Activate, "First Power Bond can resolve safely");
        ResolveFusion(Id.Bond, Id.Rampage);
        Check(Offer(true) == Action.ToEndPhase, "Do not stack two Rampage damage payments at 8000 LP");
        bot.MonsterZone[0] = null;
        Check(Offer(true) == Action.ToEndPhase, "Using Rampage as material does not clear End Phase damage");
        duel.Turn = 3;
        ai.OnNewTurn();
        ai.OnNewPhase();
        Check(Offer(true) == Action.Activate, "Damage does not carry over to another turn");
        Start();
        ResolveFusion(Id.Bond, Id.Rampage, true);
        Check(Offer(true) == Action.Activate, "A negated Bond leaves no pending damage");
        ResolveFusion(Id.Cyberload, Id.Rampage);
        Check(Offer(true) == Action.Activate, "Cyberload summoning Rampage does not incur Bond damage");
        Start();
        ResolveFusion(Id.Bond, Id.Dawn);
        Check(Offer(true) == Action.Activate, "Zero original ATK does not incur Bond damage");
        Start();
        bot.LifePoints = 2800;
        Check(Offer(true) == Action.ToEndPhase, "Avoid lethal damage when Eternity may be required");
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Eternity));
        Check(Offer(true) == Action.Activate, "Rampage is affordable with Eternity out of the Extra Deck");
        bot.LifePoints = 2100;
        Check(Offer(true) == Action.ToEndPhase, "Do not spend the last 2100 LP on Rampage");
    }

    private static void LittleKnightChecks()
    {
        Start();
        ClientCard wurm = Body(Id.Wurm, 0);
        ClientCard nachster = Body(Id.Nachster, 1);
        Check(Offer(false) == Action.ToEndPhase, "Never synthesize Little Knight through a Machine lock");
        Check(Offer(true, true) == Action.Activate, "Preserve the Fusion route before the fallback");
        Check(Offer(false, true) == Action.SpSummon, "Use stranded Wurm and Nachster on turn one");
        var selected = ai.OnSelectCard(new[] { nachster, wurm }, 2, 2, HintMsg.LinkMaterial, false);
        Check(selected.Count == 2 && selected.Contains(wurm) && selected.Contains(nachster),
            "Use the two offered effect monsters");
        ai.CleanSelectMaterials();
        duel.Turn = 3;
        Check(Offer(false, true) == Action.ToEndPhase, "Keep bodies before combat");
        duel.Phase = DuelPhase.Main2;
        Check(Offer(false, true) == Action.SpSummon, "Convert spent bodies in Main Phase 2");
        ai.CleanSelectMaterials();
        Body(Id.Rampage, 2);
        Check(Offer(false, true) == Action.ToEndPhase, "Preserve Wurm for Nova when Rampage is on the field");
    }

    private static void BeginLink(ClientCard card, int desc = 0)
    {
        duel.LastChainLocation = card.Location;
        ai.OnChaining(card, card.Controller);
        duel.CurrentChain.Add(card);
        duel.CurrentChainInfo.Add(new ChainInfo(card, card.Controller, desc));
        duel.LastChainPlayer = card.Controller;
    }

    private static void FinishChain()
    {
        ai.OnChainEnd();
        duel.LastChainPlayer = -1;
        duel.LastChainLocation = 0;
        duel.CurrentChain.Clear();
        duel.CurrentChainInfo.Clear();
        duel.SolvingChainIndex = 0;
        duel.NegatedChainIndexList.Clear();
    }

    private static void NegateWithAsh(ClientCard starter, int desc)
    {
        BeginLink(starter, desc);
        ClientCard ash = Make(Id.AshBlossomJoyousSpring, CardLocation.Grave);
        ash.Controller = 1;
        duel.Fields[1].Graveyard.Add(ash);
        BeginLink(ash);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static MainPhaseAction StarterOffer(int spell)
    {
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = duel.Turn > 1 };
        ClientCard core = bot.Hand.First(c => c.Id == Id.Core);
        menu.SummonableCards.Add(core);
        menu.ActivableCards.Add(bot.Hand.First(c => c.Id == spell));
        menu.ActivableDescs.Add(spell == Id.Future ? Id.Future * 16 : 0);
        menu.ActivableIndexes.Add(0);
        return ai.OnSelectIdleCmd(menu);
    }

    private static void FutureOrigin(bool set, bool crowded)
    {
        if (crowded)
            Start(3, Id.Future, Id.Dragon, Id.InfiniteImpermanence, Id.InfiniteImpermanence,
                Id.CalledByTheGrave, Id.HarpiesFeatherDuster);
        else
            Start(3, Id.Future, Id.Dragon);
        ClientCard future = bot.Hand.First(c => c.Id == Id.Future);
        int slot = 0;
        foreach (ClientCard card in bot.Hand.Where(c => c.Id != Id.Dragon && (set || c != future)).ToArray())
        {
            bot.Hand.Remove(card);
            card.Location = CardLocation.SpellZone;
            card.Position = (int)CardPosition.FaceDownDefence;
            card.Sequence = slot;
            bot.SpellZone[slot++] = card;
        }
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(future);
        menu.ActivableDescs.Add(Id.Future * 16);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        string origin = set ? "set Future" : "Future in hand";
        Check(action.Action == Action.Activate && action.Index == 0 && !ai.HaveSelectedCards(),
            "Use " + origin + " with Cyber Dragon on turn three and " + slot + " occupied spell zones");
        object step = ai.Executor.GetType().GetField("expected", BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(ai.Executor);
        object after = step == null ? null : step.GetType().GetField("After").GetValue(step);
        Check(after != null && (int)after.GetType().GetField("SpellSpace").GetValue(after) == (crowded ? 0 : 4),
            "Count the occupied slot exactly once when activating " + origin);
    }

    private static void StarterChecks()
    {
        Start(1, Id.Future, Id.Core, Id.Emergency, Id.InfiniteImpermanence, Id.EffectVeiler);
        ClientCard future = bot.Hand.First(c => c.Id == Id.Future);
        Check(future.RawId != future.Id && bot.GetCardCountInDeck(Id.Core) == 2,
            "The Overframe starter and remaining copies use effective identities");
        Check(StarterOffer(Id.Future).Action == Action.Activate && !ai.HaveSelectedCards(),
            "Choose Future over a normal Core on turn one without speculative selections");
        bot.Hand.Remove(future);
        bot.SpellZone[0] = future;
        future.Location = CardLocation.SpellZone;
        ai.OnMove(future, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        NegateWithAsh(future, Id.Future * 16);
        Check(StarterOffer(Id.Emergency).Action == Action.Summon && !ai.HaveSelectedCards(),
            "After Ash negates Future, summon Core instead of spending Emergency on a duplicate");

        Start(2, Id.Future, Id.Core, Id.InfiniteImpermanence, Id.EffectVeiler, Id.CalledByTheGrave, Id.Herz);
        ClientCard blocker = Make(69247929, CardLocation.MonsterZone); // Gene-Warped Warwolf
        blocker.Controller = 1;
        UpdateStats(blocker);
        duel.Fields[1].MonsterZone[0] = blocker;
        Check(StarterOffer(Id.Future).Action == Action.Summon && !ai.HaveSelectedCards(),
            "Against one 2000 ATK monster, choose Core over Future's attack lock");

        Start(2, Id.Future, Id.Core, Id.AshBlossomJoyousSpring);
        duel.Fields[1].LifePoints = 2000;
        Body(Id.Dragon, 0).CanDirectAttack = true;
        Action decision = StarterOffer(Id.Future).Action;
        Check(decision == Action.ToBattlePhase || decision == Action.Summon,
            "Do not replace a lethal direct attack with an attack restriction");
    }

    private static void LinkChoice(bool duplicate)
    {
        Start(1, Id.Bond, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence,
            duplicate ? Id.AshBlossomJoyousSpring : Id.EffectVeiler, Id.CalledByTheGrave);
        ClientCard knight = Body(Id.Knight, 5);
        ClientCard chimera = Body(Id.Chimera, 0);
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Knight));
        bot.Graveyard.Add(Make(Id.Night, CardLocation.Grave));
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        foreach (int id in new[] { Id.Genius, Id.Little })
        {
            ClientCard card = bot.ExtraDeck.First(c => c.Id == id);
            card.ActionIndex[(int)Action.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(card);
        }
        MainPhaseAction decision = ai.OnSelectIdleCmd(menu);
        Check(decision.Action == Action.SpSummon && decision.Index == (duplicate ? 0 : 1),
            duplicate ? "Spend redundant interaction to enable the rail line" : "Keep unique interaction on the compact line");
        var selected = ai.OnSelectCard(new[] { chimera, knight }, 2, 2, HintMsg.LinkMaterial, false);
        Check(selected.Count == 2 && selected.Contains(knight) && selected.Contains(chimera),
            "Only the accepted Link line owns the offered pair");
    }

    private static void CostRecovery()
    {
        Start(1, Id.Night, Id.Emergency, Id.InfiniteImpermanence);
        ClientCard chimera = Body(Id.Chimera, 0);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.ActivableCards.Add(chimera);
        menu.ActivableDescs.Add(Id.Chimera * 16);
        menu.ActivableIndexes.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Try Chimera with a live Bond search");
        ClientCard night = bot.Hand.First(c => c.Id == Id.Night);
        ClientCard emergency = bot.Hand.First(c => c.Id == Id.Emergency);
        var cost = ai.OnSelectCard(new[] { emergency, night }, 1, 1, HintMsg.Discard, false);
        Check(cost.Count == 1 && cost[0] == night, "Discard Clockwork Night before the chain is built");
        bot.Hand.Remove(night);
        night.Location = CardLocation.Grave;
        bot.Graveyard.Add(night);
        ai.OnMove(night, 0, (int)CardLocation.Hand, 0, (int)CardLocation.Grave);
        NegateWithAsh(chimera, Id.Chimera * 16);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.ActivableCards.Add(emergency);
        menu.ActivableDescs.Add(0);
        menu.ActivableIndexes.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && bot.Graveyard.Contains(night)
            && !bot.HasInHand(Id.Bond), "Replan with Emergency after paying Chimera's negated search cost");
        BeginLink(Make(Id.Emergency, CardLocation.SpellZone));
        duel.SolvingChainIndex = 1;
        ClientCard core = Make(Id.Core, CardLocation.Deck);
        var target = ai.OnSelectCard(new[] { Make(Id.Dragon, CardLocation.Deck), core }, 1, 1, HintMsg.AddToHand, false);
        Check(target.Count == 1 && target[0] == core && !ai.HaveSelectedCards(),
            "The next search has no leftover Chimera discard selection");
    }

    private static void AdditionalNormal()
    {
        Start(1, Id.Core, Id.EffectVeiler);
        // Realm's summon can be reported outside chain resolution. The next
        // main menu is authoritative even when a prior summon was observed.
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(Body(Id.Chimera, 0));
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        bot.MonsterZone[0] = null;
        Body(Id.Rampage, 0);
        Body(Id.Little, 5);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SummonableCards.Add(bot.Hand[1]);
        bot.Hand[0].ActionIndex[(int)Action.Summon] = 1;
        menu.SummonableCards.Add(bot.Hand[0]);
        MainPhaseAction decision = ai.OnSelectIdleCmd(menu);
        Check(decision.Action == Action.Summon && decision.Index == 1,
            "The server still offers Core after an additional normal summon from Realm");
    }

    private static void MaterialPrompts()
    {
        Start();
        ClientCard future = Make(Id.Future, CardLocation.SpellZone);
        BeginLink(future);
        ClientCard other = Make(23434538, CardLocation.Grave); // Maxx "C"
        other.Controller = 1;
        BeginLink(other);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ClientCard eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        var fusion = ai.OnSelectCard(new[] { dawn, eternity }, 1, 1, HintMsg.SpSummon, false);
        Check(fusion.Count == 1 && fusion[0] == eternity, "Resolve Future from its own link beneath an opposing response");
        ClientCard core = Make(Id.Core, CardLocation.Deck);
        ClientCard duplicate = Make(Id.Core, CardLocation.Deck);
        ClientCard herz = Make(Id.Herz, CardLocation.Deck);
        ClientCard dragon = Make(Id.Dragon, CardLocation.Deck);
        var first = ai.OnSelectCard(new[] { dragon, core, herz }, 1, 1, HintMsg.FusionMaterial, false);
        var second = ai.OnSelectCard(new[] { duplicate, dragon, herz }, 1, 1, HintMsg.FusionMaterial, false);
        var third = ai.OnSelectCard(new[] { dragon }, 1, 1, HintMsg.FusionMaterial, false);
        Check(first.Single() == core && second.Single() == herz && third.Single() == dragon,
            "Repeated Future prompts select distinct offered materials including Cyber Dragon");
        ai.OnChainSolved(1);
        FinishChain();
        Check(!ai.HaveSelectedCards(), "No material preference remains after resolution");
    }

    private static void ConvexChecks()
    {
        Start(2, Id.Disablaster, Id.Convex, Id.EffectVeiler, Id.InfiniteImpermanence);
        Body(Id.Nachster, 2);
        ClientCard fortress = bot.Hand.First(c => c.Id == Id.Disablaster);
        ClientCard convex = bot.Hand.First(c => c.Id == Id.Convex);
        ClientCard other = Make(Id.Core, CardLocation.MonsterZone);
        other.Controller = 1;
        UpdateStats(other);
        duel.Fields[1].MonsterZone[0] = other;
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(fortress);
        menu.ActivableCards.Add(convex);
        menu.ActivableDescs.Add(Id.Convex * 16);
        menu.ActivableIndexes.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon,
            "Offer Disablaster before activating Convex after the normal summon");
        bot.Hand.Remove(fortress);
        fortress.Location = CardLocation.MonsterZone;
        fortress.Sequence = 0;
        bot.MonsterZone[0] = fortress;
        ai.OnMove(fortress, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.ActivableCards.Add(convex);
        menu.ActivableDescs.Add(Id.Convex * 16);
        menu.ActivableIndexes.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate,
            "Activate the hand effect of Convex with a level five Machine available");
        BeginLink(convex, Id.Convex * 16);
        duel.SolvingChainIndex = 1;
        bot.Hand.Remove(convex);
        convex.Location = CardLocation.MonsterZone;
        convex.Position = (int)CardPosition.FaceUpDefence;
        convex.Sequence = 1;
        bot.MonsterZone[1] = convex;
        ai.OnMove(convex, 0, (int)CardLocation.Hand, 0, (int)CardLocation.MonsterZone);
        Check(ai.OnSelectYesNo(Id.Convex * 16 + 2), "Accept the optional level copy after Convex resolves its summon");
        var target = ai.OnSelectCard(new[] { other, fortress }, 1, 1, HintMsg.Faceup, false);
        Check(target.Single() == fortress, "Copy the offered level five Machine over an opposing level two Machine");
        UpdateStats(convex, level: fortress.Level);
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.SpecialSummonableCards.Add(bot.ExtraDeck.First(c => c.Id == Id.Nova));
        Check(convex.Data.Level == 4 && convex.Level == 5 && ai.OnSelectIdleCmd(menu).Action == Action.SpSummon,
            "Use the updated level of Convex for Cyber Dragon Nova");
        var pair = ai.OnSelectCard(new[] { convex, fortress }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(convex) && pair.Contains(fortress),
            "Use both offered level five Machines as Xyz material");

        Start();
        ClientCard changed = Body(Id.Disablaster, 0);
        UpdateStats(changed, level: 3);
        ClientCard current = Body(Id.Convex, 1);
        BeginLink(current, Id.Convex * 16);
        duel.SolvingChainIndex = 1;
        Check(!ai.OnSelectYesNo(Id.Convex * 16 + 2),
            "Decline the level copy when Disablaster is no longer level five");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void InterruptedSearch()
    {
        Start(1, Id.Core, Id.Nachster);
        ClientCard droll = Make(94145021, CardLocation.Grave); // Droll & Lock Bird
        droll.Controller = 1;
        BeginLink(droll);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        bot.Hand.Clear();
        ClientCard core = Body(Id.Core, 0);
        ClientCard nachster = Body(Id.Nachster, 1);
        Check(Offer(false, true) == Action.SpSummon, "Use Core and Nachster for interaction when Droll blocks searches");
        var selected = ai.OnSelectCard(new[] { nachster, core }, 2, 2, HintMsg.LinkMaterial, false);
        Check(selected.Count == 2 && selected.Contains(core) && selected.Contains(nachster),
            "Use the actual offered pair after Droll");
        duel.Turn = 3;
        ai.OnNewTurn();
        ai.OnNewPhase();
        Check(Offer(false, true) == Action.ToEndPhase, "Retire the search lock on the following turn");
    }

    private static void ContactMaterials()
    {
        Start(2, Id.AshBlossomJoyousSpring);
        duel.Player = 1;
        ClientCard infinity = Body(Id.Infinity, 0);
        infinity.RawOverlays.Add(Id.Nova);
        ClientCard core = Make(Id.Core, CardLocation.MonsterZone);
        core.Controller = 1;
        UpdateStats(core);
        duel.Fields[1].MonsterZone[0] = core;
        BeginLink(core, Id.Core * 16);
        var offers = new[] { bot.Hand[0], infinity };
        var effects = new[] { 0, 0 };
        var optional = new[] { false, false };
        Body(Id.Dragon, 1);
        Check(ai.OnSelectChain(offers, effects, optional) == 0,
            "Our own Cyber Dragon and Infinity can still make Fortress without Core");
        Body(Id.Nachster, 1);
        Check(ai.OnSelectChain(offers, effects, optional) == 0,
            "A live Nachster can still supply the Dragon name");
        Body(Id.Disablaster, 1);
        Check(ai.OnSelectChain(offers, effects, optional) == 0,
            "An on-field Pendulum cannot pay Fortress's graveyard cost");
        Body(Id.Regulus, 1);
        Check(ai.OnSelectChain(offers, effects, optional) == 1,
            "Two ordinary Machine materials justify using Infinity on Core");
        Body(Id.Nachster, 2);
        Check(ai.OnSelectChain(offers, effects, optional) == 1,
            "Two ordinary Machines remain exposed after another contact consumes Nachster");
        bot.MonsterZone[2] = null;
        ClientCard macro = Make(30241314, CardLocation.SpellZone); // Macro Cosmos
        macro.Controller = 1;
        duel.Fields[1].SpellZone[0] = macro;
        Check(ai.OnSelectChain(offers, effects, optional) == 0,
            "Preserve normal priority when Macro Cosmos redirects graveyard costs");
        Disable(macro);
        Check(ai.OnSelectChain(offers, effects, optional) == 1, "A disabled Macro Cosmos cannot stop Fortress");
        FinishChain();
    }

    private static void DawnCost()
    {
        Start(2, Id.Dragon, Id.Nachster, Id.Core);
        duel.Player = 1;
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard infinity = Body(Id.Infinity, 0);
        infinity.RawOverlays.Add(Id.Nova);
        ClientCard dawn = Body(Id.Dawn, 3);
        ClientCard spell = Make(Id.Rev, CardLocation.SpellZone);
        spell.Controller = 1;
        duel.Fields[1].SpellZone[0] = spell;
        BeginLink(spell);
        int negate = Id.Dawn * 16 + 1;
        Check(ai.OnSelectChain(new[] { dawn }, new[] { negate }, new[] { false }) == 0,
            "Offer Dawn against the opposing Revsystem");
        BeginLink(dawn, negate);
        var group = new[] { infinity, dawn, dragon, nachster };
        var first = ai.OnSelectCard(group, 1, 1, HintMsg.Remove, false);
        Check(first.Count == 1 && (first[0] == dragon || first[0] == nachster),
            "Start Dawn's two-card graveyard cost instead of banishing Infinity or Dawn");
        ClientCard remaining = first[0] == dragon ? nachster : dragon;
        var second = ai.OnSelectCard(new[] { remaining }, 1, 1, HintMsg.Remove, false);
        Check(second.Count == 1 && second[0] == remaining, "Complete Dawn's payment from the fresh forward offer");
        FinishChain();

        BeginLink(spell);
        BeginLink(dawn, negate);
        first = ai.OnSelectCard(new[] { dawn, core, dragon, nachster }, 1, 1, HintMsg.Remove, false);
        Check(first.Count == 1 && (first[0] == dragon || first[0] == nachster), "Keep Core available for a later recovery");
        remaining = first[0] == dragon ? nachster : dragon;
        second = ai.OnSelectCard(new[] { core, remaining }, 1, 1, HintMsg.Remove, false);
        Check(second.Count == 1 && second[0] == remaining, "Preserve Core when the second payment order changes");
        FinishChain();

        BeginLink(spell);
        BeginLink(dawn, negate);
        first = ai.OnSelectCard(new[] { dragon, dawn }, 1, 1, HintMsg.Remove, false);
        Check(first.Count == 1 && first[0] == dawn, "A single graveyard monster cannot pay Dawn's two-card cost");
        FinishChain();
        BeginLink(spell);
        BeginLink(dawn, Id.Dawn * 16);
        Check(ai.OnSelectCard(group, 1, 1, HintMsg.Remove, false).Single() == infinity,
            "Dawn's recovery effect does not select a banish cost");
        FinishChain();
        BeginLink(spell);
        BeginLink(dawn, negate);
        duel.SolvingChainIndex = 2;
        Check(ai.OnSelectCard(group, 1, 1, HintMsg.Remove, false).Single() == infinity,
            "Do not apply the cost policy during resolution");
        FinishChain();

        BeginLink(spell);
        BeginLink(dawn, negate);
        Check(ai.OnSelectCard(group, 1, 1, HintMsg.Remove, false).Single().Location == CardLocation.Grave,
            "Begin a graveyard payment before the chain is retired");
        FinishChain();
        BeginLink(spell);
        BeginLink(dawn, negate);
        Check(ai.OnSelectCard(group, 1, 1, 0, false).Single() == infinity,
            "A new link cannot inherit an unfinished payment without a banish hint");
        FinishChain();
        ClientCard enemyDawn = Make(Id.Dawn, CardLocation.MonsterZone);
        enemyDawn.Controller = 1;
        BeginLink(enemyDawn, negate);
        Check(ai.OnSelectCard(group, 1, 1, HintMsg.Remove, false).Single() == infinity,
            "Never apply our payment preference to the opponent's link");
        FinishChain();

        Start(2, Id.Dragon, Id.Dragon);
        duel.Player = 1;
        ClientCard a = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard b = LeaveHand(Id.Dragon, CardLocation.Grave);
        dawn = Body(Id.Dawn, 1);
        BeginLink(spell);
        BeginLink(dawn, negate);
        first = ai.OnSelectCard(new[] { dawn, a, b }, 1, 1, HintMsg.Remove, false);
        Check(first.Count == 1 && (first[0] == a || first[0] == b), "A pair of identical printings can pay Dawn's cost");
        remaining = first[0] == a ? b : a;
        second = ai.OnSelectCard(new[] { remaining }, 1, 1, HintMsg.Remove, false);
        Check(second.Count == 1 && second[0] == remaining && first[0] != second[0],
            "Pay with two distinct physical copies");
        FinishChain();
    }

    private static void ContactChecks()
    {
        Start(2, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence);
        duel.Player = 1;
        ClientCard ash = bot.Hand[0];
        ClientCard impermanence = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone);
        ClientCard infinity = Body(Id.Infinity, 1);
        infinity.RawOverlays.Add(Id.Nova);
        ClientCard rocket = Body(Id.Rocket, 2);
        rocket.RawOverlays.Add(Id.Gustav);
        ClientCard core = Make(Id.Core, CardLocation.MonsterZone);
        UpdateStats(core);
        core.Controller = 1;
        duel.Fields[1].MonsterZone[0] = core;
        BeginLink(core, Id.Core * 16);
        int negate = Id.Rocket * 16 + 1;
        var both = new[] { ash, infinity, rocket };
        var effects = new[] { 0, 0, negate };
        var optional = new[] { false, false, false };
        Check(ai.OnSelectChain(both, effects, optional) == 2,
            "Destroy the lone Core with Rocket and keep Infinity's material");
        Check(ai.OnSelectChain(new[] { ash, impermanence, infinity }, new[] { 0, 0, 0 }, optional) == 2,
            "Destroy Core with Infinity ahead of Ash and Impermanence when Rocket is unavailable");
        Check(ai.OnSelectChain(new[] { ash }, new[] { 0 }, new[] { false }) == 0,
            "Use the offered search negate when neither destruction is offered");
        duel.Player = 0;
        Check(ai.OnSelectChain(both, effects, optional) == 0, "Keep Ash priority during our turn");
        duel.Player = 1;
        duel.Phase = DuelPhase.Main2;
        Check(ai.OnSelectChain(both, effects, optional) == 2, "Prevent a contact Fusion in Main Phase 2");
        duel.Phase = DuelPhase.Main1;
        ClientCard second = Make(Id.Dragon, CardLocation.MonsterZone);
        second.Controller = 1;
        second.Sequence = 1;
        duel.Fields[1].MonsterZone[1] = second;
        Check(ai.OnSelectChain(both, effects, optional) == 0, "Another live Cyber Dragon can still enable Fortress");
        duel.Fields[1].MonsterZone[1] = null;
        bot.MonsterZone[2] = null;
        Check(ai.OnSelectChain(new[] { ash, infinity }, new[] { 0, 0 }, new[] { false, false }) == 0,
            "Keep the normal response priority with only one exposed Machine");
        bot.MonsterZone[2] = rocket;
        Disable(rocket);
        Check(ai.OnSelectChain(both, effects, optional) == 1, "Use Infinity if Rocket is disabled");
        infinity.RawOverlays.Clear();
        Check(ai.OnSelectChain(both, effects, optional) == 0, "No live destruction if Infinity cannot pay");
        infinity.RawOverlays.Add(Id.Nova);
        Disable(core);
        Check(ai.OnSelectChain(both, effects, optional) == 0, "Do not prioritize destruction for a disabled Core");
        FinishChain();
        ClientCard graveCore = Make(Id.Core, CardLocation.Grave);
        graveCore.Controller = 1;
        BeginLink(graveCore, Id.Core * 16 + 1);
        Check(ai.OnSelectChain(both, effects, optional) == 0, "Do not confuse Core's grave effect with a field search");
        FinishChain();
    }

    private static void OpposingTurn()
    {
        Start(2);
        duel.Player = 1;
        ClientCard infinity = Body(Id.Infinity, 0);
        infinity.RawOverlays.Add(Id.Nova);
        ClientCard removal = Make(12580477, CardLocation.SpellZone); // Raigeki
        removal.Controller = 1;
        duel.Fields[1].SpellZone[0] = removal;
        BeginLink(removal);
        Check(ai.OnSelectChain(new[] { infinity }, new[] { -1 }, new[] { false }) == 0,
            "Use Infinity against opposing removal when the chain offers its negate");
        FinishChain();
        BeginLink(Make(Id.InfiniteImpermanence, CardLocation.SpellZone));
        Check(ai.OnSelectChain(new[] { infinity }, new[] { -1 }, new[] { false }) == -1,
            "Preserve Infinity's material on a friendly chain");
    }

    private static void PreserveCombatAfterLink()
    {
        // Both normal-summon bodies have left. The paid Chimera line is still
        // live through Wurm and the graveyard, even with Future still in hand.
        Start(2, Id.InfiniteImpermanence, Id.Bond, Id.AshBlossomJoyousSpring, Id.Future,
            Id.AshBlossomJoyousSpring, Id.Herz);
        ClientCard chimera = Body(Id.Chimera, 0);
        BeginLink(chimera, Id.Chimera * 16);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        bot.MonsterZone[0] = null;
        Body(Id.Little, 6);
        foreach (int id in new[] { Id.Core, Id.Realm, Id.Night, Id.Chimera, Id.Knight, Id.Wurm })
            duel.AddCard(CardLocation.Grave, id, 0, -1, (int)CardPosition.FaceUpAttack);
        ClientCard warwolf = Make(69247929, CardLocation.MonsterZone); // Gene-Warped Warwolf
        warwolf.Controller = 1;
        UpdateStats(warwolf);
        duel.Fields[1].MonsterZone[0] = warwolf;
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (ClientCard card in new[] { bot.Hand[3], bot.Graveyard[2], bot.Hand[1], bot.Graveyard[5] })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableDescs.Add(card.Id == Id.Future ? Id.Future * 16 : card.Id == Id.Wurm ? Id.Wurm * 16 + 1 : 0);
            menu.ActivableCards.Add(card);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Wurm,
            "Extend with Wurm and keep battle damage after the compact Link summon");
    }

    private static void BattleChecks()
    {
        Start(2);
        duel.Phase = DuelPhase.BattleStep;
        duel.Fields[1].LifePoints = 1800;
        ai.OnNewPhase();
        ClientCard small = Body(Id.Core, 0);
        ClientCard finisher = Body(Id.Dragon, 1);
        small.CanDirectAttack = finisher.CanDirectAttack = true;
        finisher.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
        duel.BattlePhase.CanMainPhaseTwo = true;
        duel.BattlePhase.AttackableCards.Add(small);
        duel.BattlePhase.AttackableCards.Add(finisher);
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 1,
            "Lead with a lethal direct attacker at its offered battle index");

        ClientCard blocker = Make(Id.Dragon, CardLocation.MonsterZone);
        ClientCard lethal = Make(Id.Herz, CardLocation.MonsterZone);
        blocker.Controller = lethal.Controller = 1;
        lethal.Sequence = 1;
        UpdateStats(blocker);
        UpdateStats(lethal);
        duel.Fields[1].MonsterZone[0] = blocker;
        duel.Fields[1].MonsterZone[1] = lethal;
        finisher.CanDirectAttack = false;
        var replay = ai.OnSelectCard(new[] { blocker, lethal }, 1, 1, HintMsg.AttackTarget, true);
        Check(replay.Count == 1 && replay[0] == lethal, "Recompute lethal from the offered replay defenders");
    }

    private static void RemovalChecks()
    {
        Start(2, Id.Jizukiru);
        ClientCard small = Make(Id.Core, CardLocation.MonsterZone);
        ClientCard boss = Make(Id.Dragon, CardLocation.MonsterZone);
        small.Controller = boss.Controller = 1;
        boss.Sequence = 1;
        UpdateStats(small);
        UpdateStats(boss, 4000);
        duel.Fields[1].MonsterZone[0] = small;
        duel.Fields[1].MonsterZone[1] = boss;
        var menu = duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
        menu.SpecialSummonableCards.Add(bot.Hand.Single());
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon, "Use Jizukiru to answer a boosted attacker");
        var tribute = ai.OnSelectCard(new[] { small, boss }, 1, 1, HintMsg.Remove, false);
        Check(tribute.Count == 1 && tribute[0] == boss, "Release the boosted 4000 ATK body from the offered pair");
        Check(ai.OnSelectPlace(Id.Wurm, 1, 0x02u) == 0x02u, "Use the only preferred offered zone");
    }

    private enum DusterBoard
    {
        Equipped, Reordered, Disabled, OtherEquip, OneSet, TwoSets, NegatedColumn, Kaiju
    }

    private static void DusterBeforeLuminous(DusterBoard test)
    {
        // Union Carrier equipped Colossus. Duster removes the Sword without targeting the monster.
        bool column = test == DusterBoard.NegatedColumn;
        Start(2, Id.Luminous, Id.Core, Id.HarpiesFeatherDuster, Id.Cyberload, Id.Night,
            column ? Id.InfiniteImpermanence : test == DusterBoard.Kaiju ? Id.Jizukiru : Id.CalledByTheGrave);
        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, 41685633, 1, 1, (int)CardPosition.FaceUpAttack); // Titan
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack); // Colossus
        duel.AddCard(CardLocation.MonsterZone, 5206415, 1, 3, (int)CardPosition.FaceUpAttack); // Dragonlord
        duel.AddCard(CardLocation.MonsterZone, 83152482, 1, 6, (int)CardPosition.FaceUpAttack); // Union Carrier
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        ClientCard colossus = enemy.MonsterZone[2];
        if (test == DusterBoard.OneSet || test == DusterBoard.TwoSets)
        {
            duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
            if (test == DusterBoard.TwoSets)
                duel.AddCard(CardLocation.SpellZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        }
        else
        {
            // Thunder Dragonroar is another DARK monster Carrier can equip.
            duel.AddCard(CardLocation.SpellZone, test == DusterBoard.OtherEquip ? 29596581 : 76218313,
                1, 0, (int)CardPosition.FaceUpAttack);
            ClientCard equip = enemy.SpellZone[0];
            equip.SetEquipTarget(colossus);
            UpdateStats(colossus, 3600);
            if (test == DusterBoard.Disabled) Disable(equip);
        }
        if (column)
        {
            ClientCard trap = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 2);
            trap.Position = (int)CardPosition.FaceDownDefence;
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
            trap.Position = (int)CardPosition.FaceUpAttack;
            BeginLink(trap);
            duel.SolvingChainIndex = 1;
            Disable(enemy.MonsterZone[6]);
            ai.OnHintZone(0, 0x400);
            ai.OnChainSolved(1);
            duel.RemoveCard(CardLocation.SpellZone, trap, 0, 2);
            duel.AddCard(CardLocation.Grave, trap, 0, -1, trap.Position, trap.RawId);
            ai.OnMove(trap, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
            FinishChain();
        }

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(bot.Hand.Single(c => c.Id == Id.Luminous));
        if (test == DusterBoard.Kaiju)
        {
            ClientCard kaiju = bot.Hand.Single(c => c.Id == Id.Jizukiru);
            kaiju.ActionIndex[(int)Action.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(kaiju);
        }
        menu.SummonableCards.Add(bot.Hand.Single(c => c.Id == Id.Core));
        bool reversed = test == DusterBoard.Reordered;
        OfferHandEffect(menu, reversed ? Id.HarpiesFeatherDuster : Id.Night);
        OfferHandEffect(menu, reversed ? Id.Night : Id.HarpiesFeatherDuster);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test == DusterBoard.Kaiju)
        {
            Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Jizukiru
                && ai.OnSelectCard(enemy.GetMonsters(), 1, 1, HintMsg.Remove, true).Single() == colossus
                && !ai.HaveSelectedCards(), "Tribute the equipped Colossus with Jizukiru and keep Duster");
            return;
        }
        bool use = test == DusterBoard.Equipped || reversed || column || test == DusterBoard.TwoSets;
        bool duster = move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.HarpiesFeatherDuster;
        Check(duster == use && !ai.HaveSelectedCards(), (use ? "Use" : "Hold") + " Duster before Luminous for " + test);
        if (!use || test == DusterBoard.TwoSets) return;
        if (column)
        {
            uint place = ai.OnSelectPlace(0, 1, 0x1f00u);
            Check(place != 0 && (place & 0x1b00u) == place && (place & (place - 1)) == 0,
                "Keep Duster out of the known Impermanence column");
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
            Check(ai.OnSelectPlace(0, 1, 0x1f00u) == 0x400u, "Restore ordinary placement after the column expires");
            return;
        }

        ClientCard spell = LeaveHand(Id.HarpiesFeatherDuster, CardLocation.SpellZone);
        BeginLink(spell);
        duel.SolvingChainIndex = 1;
        foreach (ClientCard card in new[] { enemy.SpellZone[0], spell })
        {
            card.ClearEquipRelations();
            duel.RemoveCard(CardLocation.SpellZone, card, card.Controller, card.Sequence);
            duel.AddCard(CardLocation.Grave, card, card.Controller, -1, card.Position, card.RawId);
            ai.OnMove(card, card.Controller, (int)CardLocation.SpellZone, card.Controller, (int)CardLocation.Grave);
        }
        UpdateStats(colossus);
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(bot.Hand.Single(c => c.Id == Id.Luminous));
        menu.SummonableCards.Add(bot.Hand.Single(c => c.Id == Id.Core));
        OfferHandEffect(menu, Id.Night);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon, "Continue with Luminous after removing the Sword");
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        BeginLink(luminous, Id.Luminous * 16);
        // Dragonlord can protect Colossus for the turn. Use only the actual disable offer.
        var offers = reversed ? new[] { enemy.MonsterZone[6], enemy.MonsterZone[3], enemy.MonsterZone[1] }
            : enemy.GetMonsters().ToArray();
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single() == (reversed ? enemy.MonsterZone[1] : colossus)
            && !ai.HaveSelectedCards(), reversed ? "Disable the offered Titan when Colossus is protected"
                : "Disable the offered Colossus for Core after Duster");
        FinishChain();
    }

    private static ClientCard LeaveHand(int id, CardLocation destination, int slot = 0)
    {
        ClientCard card = bot.Hand.First(c => c.Id == id);
        bot.Hand.Remove(card);
        duel.AddCard(destination, card, 0, slot, (int)CardPosition.FaceUpAttack, card.RawId);
        ai.OnMove(card, 0, (int)CardLocation.Hand, 0, (int)destination);
        return card;
    }

    private static void OfferExtra(MainPhase menu, params int[] ids)
    {
        foreach (int id in ids)
        {
            ClientCard extra = bot.ExtraDeck.First(c => c.Id == id);
            extra.ActionIndex[(int)Action.SpSummon] = menu.SpecialSummonableCards.Count;
            menu.SpecialSummonableCards.Add(extra);
        }
    }

    private static void OfferHandEffect(MainPhase menu, int id, int desc = 0)
    {
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(bot.Hand.First(c => c.Id == id));
        menu.ActivableDescs.Add(desc);
    }

    private static void RegulusAfterKnight(ClientCard material)
    {
        // GameBehavior retires the multi-prompt material selector on SpSummoning.
        ai.CleanSelectMaterials();
        bot.MonsterZone[material.Sequence] = null;
        duel.AddCard(CardLocation.Grave, material, 0, 0, (int)CardPosition.FaceUpAttack, material.RawId);
        ai.OnMove(material, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Knight));
        ai.OnMove(Body(Id.Knight, 5), 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferHandEffect(menu, Id.Regulus, Id.Regulus * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Follow the Link summon with the Regulus equip");
        var target = ai.OnSelectCard(new[] { material }, 1, 1, HintMsg.Target, false);
        Check(target.Single() == material && !ai.HaveSelectedCards(), "Equip the spent Machine from the offered graveyard");
    }

    private static void KnightAfterRevival()
    {
        Start(1, Id.Chimera, Id.Regulus, Id.AshBlossomJoyousSpring, Id.Nachster, Id.Dragon);
        LeaveHand(Id.Chimera, CardLocation.MonsterZone, 1);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.MonsterZone);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        BeginLink(nachster, Id.Nachster * 16 + 1);
        duel.SolvingChainIndex = 1;
        bot.Graveyard.Remove(dragon);
        duel.AddCard(CardLocation.MonsterZone, dragon, 0, 2, (int)CardPosition.FaceUpAttack, dragon.RawId);
        ai.OnMove(dragon, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Camellia, Id.Genius, Id.Knuckle, Id.Knight);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.SpSummon && action.Index == 3,
            "Convert Nachster into Clockwork Knight after the Machine-only revival empties the graveyard");
        Check(ai.OnSelectCard(new[] { nachster }, 1, 1, HintMsg.LinkMaterial, false).Single() == nachster,
            "Use the offered low-ATK Nachster as Clockwork Knight material");
        RegulusAfterKnight(nachster);
    }

    private static void Disable(ClientCard card)
    {
        SetStatus(card, 1);
    }

    private static void SetStatus(ClientCard card, int status)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        using (var reader = new BinaryReader(stream))
        {
            writer.Write((int)Query.Status);
            writer.Write(status);
            stream.Position = 0;
            card.Update(reader, duel);
        }
    }

    private static void RepairColumn(bool closed)
    {
        Start(2, Id.Convex, Id.Repair, Id.Emergency, Id.Core, Id.Future, Id.Luminous, Id.Dragon, Id.Regulus, Id.Traveler);
        bot.LifePoints = 7000;
        duel.Fields[1].LifePoints = 8200;
        ClientCard future = LeaveHand(Id.Future, CardLocation.SpellZone, 2);
        BeginLink(future, Id.Future * 16);
        duel.SolvingChainIndex = 1;
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Eternity));
        ai.OnMove(Body(Id.Eternity, 1), 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        foreach (int id in new[] { Id.Luminous, Id.Dragon, Id.Regulus, Id.Traveler })
            LeaveHand(id, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, CardLocation.MonsterZone, 2);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(core);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        Disable(core);
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        // Only occupancy matters. Opposing zone zero mirrors our rightmost column.
        for (int i = 1; i < 5; i++)
            duel.AddCard(CardLocation.MonsterZone, 0, 1, i, (int)CardPosition.FaceDownDefence);
        duel.AddCard(CardLocation.SpellZone, 0, 1, closed ? 0 : 1, (int)CardPosition.FaceDownDefence);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Knight);
        OfferHandEffect(menu, Id.Convex, Id.Convex * 16);
        OfferHandEffect(menu, Id.Repair);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        if (closed)
        {
            Check(action.Action != Action.Activate || action.Index != 1,
                "Decline the Disablaster search when opposing back row closes the last column");
            return;
        }
        Check(action.Action == Action.Activate && action.Index == 1,
            "Use Repair Plant for Convex in Main Phase 2 with one mirrored column free");
        BeginLink(LeaveHand(Id.Repair, CardLocation.SpellZone));
        duel.SolvingChainIndex = 1;
        ClientCard fortress = Make(Id.Disablaster, CardLocation.Deck);
        var pick = ai.OnSelectCard(new[] { Make(Id.Core, CardLocation.Deck), fortress }, 1, 1, HintMsg.AddToHand, false);
        Check(pick.Single() == fortress, "Search Disablaster over a second Core after the normal summon");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void KnightAfterNegation()
    {
        Start(1, Id.Future, Id.EffectVeiler, Id.Regulus, Id.Convex, Id.Core);
        ClientCard future = LeaveHand(Id.Future, CardLocation.SpellZone);
        NegateWithAsh(future, Id.Future * 16);
        ClientCard core = LeaveHand(Id.Core, CardLocation.MonsterZone);
        BeginLink(core, Id.Core * 16);
        duel.SolvingChainIndex = 1;
        duel.NegatedChainIndexList.Add(1);
        Disable(core);
        ai.OnChainSolved(1);
        FinishChain();
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Knight);
        OfferHandEffect(menu, Id.Convex, Id.Convex * 16);
        Check(core.IsDisabled() && ai.OnSelectIdleCmd(menu).Action == Action.SpSummon,
            "Use disabled Core for Knight after Future and Core are negated");
        Check(ai.OnSelectCard(new[] { core }, 1, 1, HintMsg.LinkMaterial, false).Single() == core,
            "Commit only the offered Core to the recovery Link");
        RegulusAfterKnight(core);
    }

    private static void KnightLimits()
    {
        Start(1, Id.Nachster);
        LeaveHand(Id.Nachster, CardLocation.MonsterZone);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Knight);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToEndPhase, "Do not spend Nachster when Regulus is absent");

        Start(1, Id.Nachster, Id.Regulus, Id.Dragon);
        LeaveHand(Id.Nachster, CardLocation.MonsterZone);
        LeaveHand(Id.Dragon, CardLocation.Grave);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Knight);
        OfferHandEffect(menu, Id.Regulus, Id.Regulus * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use an existing equip instead of converting Nachster");

        Start(3, Id.Nachster, Id.Regulus);
        LeaveHand(Id.Nachster, CardLocation.MonsterZone).CanDirectAttack = true;
        duel.Fields[1].LifePoints = 100;
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, Id.Knight);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase, "Do not spend the direct attacker on a recovery Link");
    }

    private static void RepairForCore(int turn)
    {
        if (turn == 1)
        {
            Start(1, Id.Repair, Id.Bond, Id.AshBlossomJoyousSpring, Id.Nachster, Id.Jizukiru);
            LeaveHand(Id.Bond, CardLocation.Grave);
            ResolveFusion(Id.Bond, Id.Dawn);
        }
        else
            Start(3, Id.Repair, Id.Bond, Id.Traveler, Id.Nachster, Id.Jizukiru, Id.AshBlossomJoyousSpring);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.Grave);
        LeaveHand(Id.Jizukiru, CardLocation.Grave);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = turn == 3 };
        if (turn == 1)
        {
            OfferExtra(menu, Id.Knight);
            menu.SummonableCards.Add(bot.Hand.First(c => c.Id == Id.AshBlossomJoyousSpring));
        }
        else
        {
            LeaveHand(Id.AshBlossomJoyousSpring, CardLocation.Grave);
            OfferHandEffect(menu, Id.Traveler, Id.Traveler * 16);
        }
        OfferHandEffect(menu, Id.Repair);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        Check(nachster.CurrentCode == Id.Dragon && action.Action == Action.Activate && action.Index == menu.ActivableCards.Count - 1,
            "Use Repair Plant for an available normal summon on turn " + turn);
        BeginLink(LeaveHand(Id.Repair, CardLocation.SpellZone));
        Check(ai.OnSelectOption(new[] { Id.Repair * 16, Id.Repair * 16 + 1 }) == 0,
            "Choose the Repair Plant search before recycling");
        duel.SolvingChainIndex = 1;
        ClientCard core = Make(Id.Core, CardLocation.Deck);
        var pick = ai.OnSelectCard(new[] { Make(Id.Disablaster, CardLocation.Deck), core }, 1, 1, HintMsg.AddToHand, false);
        Check(pick.Single() == core, "Search Core before Disablaster when a normal summon remains");
        UpdateStats(core);
        duel.AddCard(CardLocation.Hand, core, 0, bot.Hand.Count, core.Position, core.Id);
        ai.OnMove(core, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = turn == 3 };
        menu.SummonableCards.Add(core);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Summon && !ai.HaveSelectedCards(),
            "Use the newly offered Core normal summon after Repair Plant");
    }

    private static ClientCard PayCore()
    {
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        if (duel.Fields[1].GetMonsterCount() == 0)
        {
            duel.AddCard(CardLocation.MonsterZone, 69247929, 1, 0, (int)CardPosition.FaceUpAttack); // Gene-Warped Warwolf
            UpdateStats(duel.Fields[1].MonsterZone[0]);
        }
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(core);
        menu.ActivableDescs.Add(Id.Core * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && !ai.HaveSelectedCards(),
            "Activate graveyard Core on an empty field without committing a summon target");
        return BanishCore(core);
    }

    private static ClientCard BanishCore(ClientCard core)
    {
        duel.RemoveCard(CardLocation.Grave, core, 0, core.Sequence);
        duel.AddCard(CardLocation.Removed, core, 0, 0, core.Position, core.RawId);
        ai.OnMove(core, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        return core;
    }

    private static ClientCard ResolveCore(int expected, string message, params int[] offered)
    {
        return ResolvePaidCore(PayCore(), expected, message, offered);
    }

    private static ClientCard ResolvePaidCore(ClientCard core, int expected, string message, params int[] offered)
    {
        BeginLink(core, Id.Core * 16 + 1);
        duel.SolvingChainIndex = 1;
        var cards = offered.Select(id => Make(id == Id.Luminous ? 66664204 : id, CardLocation.Deck)).ToArray();
        ClientCard pick = ai.OnSelectCard(cards, 1, 1, HintMsg.SpSummon, false).Single();
        Check(cards.Contains(pick) && pick.Id == expected && bot.Banished.Contains(core) && !ai.HaveSelectedCards(), message);
        UpdateStats(pick);
        duel.AddCard(CardLocation.MonsterZone, pick, 0, 0, pick.Position, pick.RawId);
        ai.OnMove(pick, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        return pick;
    }

    private static void CoreRecovery()
    {
        Start(4, Id.Core, Id.InfiniteImpermanence, Id.EffectVeiler);
        NegateWithAsh(PayCore(), Id.Core * 16 + 1);
        Check(bot.Banished.Single().Id == Id.Core && bot.GetMonsterCount() == 0 && !ai.HaveSelectedCards(),
            "Ash leaves Core banished and no speculative summon queued");
        duel.Turn = 6;
        ai.OnNewTurn();
        ai.OnNewPhase();
        BeginLink(Body(Id.Core, 0), Id.Core * 16);
        duel.SolvingChainIndex = 1;
        ClientCard realm = Make(Id.Realm, CardLocation.Deck);
        Check(ai.OnSelectCard(new[] { Make(Id.Emergency, CardLocation.Deck), realm }, 1, 1, HintMsg.AddToHand, false).Single() == realm,
            "The next mandatory field Core search still finds Realm");
        ai.OnChainSolved(1);
        FinishChain();

        Start(4, Id.Core, Id.InfiniteImpermanence, Id.EffectVeiler);
        ClientCard luminous = ResolveCore(Id.Luminous, "Choose Luminous over Nachster without a revival target",
            Id.Nachster, Id.Dragon, Id.Luminous);
        duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        Check(ai.OnSelectIdleCmd(duel.MainPhase).Action == Action.ToBattlePhase,
            "Enter battle with the recovered attacker");
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        duel.BattlePhase.AttackableCards.Add(luminous);
        Check(luminous.Attack == 2100 && ai.OnSelectBattleCmd(duel.BattlePhase).Action == BattlePhaseAction.BattleAction.Attack,
            "Attack OldSchool's 2000 ATK Warwolf with Luminous");

        Start(4, Id.Core, Id.InfiniteImpermanence, Id.EffectVeiler);
        ResolveCore(Id.Luminous, "Keep Luminous when the summon list is reversed", Id.Luminous, Id.Dragon, Id.Nachster);
        Start(4, Id.Core, Id.Luminous, Id.Luminous, Id.EffectVeiler);
        LeaveHand(Id.Luminous, CardLocation.Removed);
        LeaveHand(Id.Luminous, CardLocation.Removed);
        ResolveCore(Id.Dragon, "Use Cyber Dragon when both Luminous copies are banished", Id.Nachster, Id.Dragon);
    }

    private static void CoreAfterNachster(bool nextTurn)
    {
        Start(4, Id.Core, Id.Nachster, Id.Dragon, Id.EffectVeiler);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard spent = LeaveHand(Id.Nachster, CardLocation.MonsterZone);
        BeginLink(spent, Id.Nachster * 16 + 1);
        duel.SolvingChainIndex = 1;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.MonsterZone, spent, 0, spent.Sequence);
        duel.AddCard(CardLocation.Grave, spent, 0, 0, spent.Position, spent.RawId);
        ai.OnMove(spent, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        if (!nextTurn)
        {
            ResolveCore(Id.Luminous, "A negated Nachster revival is spent for the turn", Id.Nachster, Id.Luminous);
            return;
        }
        duel.Turn = 6;
        ai.OnNewTurn();
        ai.OnNewPhase();
        ClientCard nachster = ResolveCore(Id.Nachster, "Restore Nachster priority with a live target next turn",
            Id.Luminous, Id.Nachster, Id.Dragon);
        Check(ai.OnSelectEffectYn(nachster, Id.Nachster * 16 + 1)
            && ai.OnSelectCard(new[] { dragon }, 1, 1, HintMsg.SpSummon, false).Single() == dragon && !ai.HaveSelectedCards(),
            "Target the offered 2100 ATK Machine for the revived line");
    }

    private static void RampageTargets(bool chain)
    {
        Start(2, Id.Herz, Id.Luminous, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence,
            Id.EffectVeiler, Id.CalledByTheGrave);
        ClientCard rampage;
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Rampage));
        duel.AddCard(CardLocation.SpellZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        duel.AddCard(CardLocation.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        ClientCard left = duel.Fields[1].SpellZone[1];
        ClientCard right = duel.Fields[1].SpellZone[2];
        ClientCard[] offered;
        if (chain)
        {
            ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
            BeginLink(luminous, Id.Luminous * 16 + 1);
            duel.SolvingChainIndex = 1;
            ClientCard material = LeaveHand(Id.Herz, CardLocation.Grave);
            duel.RemoveCard(CardLocation.MonsterZone, luminous, 0, luminous.Sequence);
            duel.AddCard(CardLocation.Grave, luminous, 0, 0, luminous.Position, luminous.RawId);
            ai.OnMove(luminous, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
            rampage = Body(Id.Rampage, 2);
            ai.OnMove(rampage, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
            ai.OnChainSolved(1);
            FinishChain();
            // Both triggers are offered. Save Herz for the Core recovery after the mill.
            Check(ai.OnSelectChain(new[] { material, rampage }, new[] { Id.Herz * 16 + 2, 0 },
                new[] { false, false }, 32896) == 1, "Use Rampage first when Herz is also offered");
            offered = new[] { left, right };
        }
        else
        {
            Body(Id.Wurm, 0);
            Body(Id.Regulus, 1);
            rampage = Body(Id.Rampage, 2);
            ClientCard equip = LeaveHand(Id.Herz, CardLocation.SpellZone, 2);
            Check(ai.OnSelectEffectYn(rampage, -1), "Accept Rampage's optional back row removal");
            offered = new[] { equip, right, left };
        }
        BeginLink(rampage);
        var targets = ai.OnSelectCard(offered, 1, 2, HintMsg.Destroy, false);
        Check(targets.Count == 2 && targets.Contains(left) && targets.Contains(right) && !ai.HaveSelectedCards(),
            chain ? "Target both unidentified opposing sets after the Luminous Fusion"
                : "Select both reordered opposing sets and spare the equipped Herz");
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.SpellZone, left, 1, left.Sequence);
        duel.RemoveCard(CardLocation.SpellZone, right, 1, right.Sequence);
        ai.OnChainSolved(1);
        FinishChain();

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(rampage);
        menu.ActivableDescs.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Rampage's ignition after clearing the back row");
        BeginLink(rampage);
        duel.SolvingChainIndex = 1;
        ClientCard herz = Make(Id.Herz, CardLocation.Deck);
        ClientCard core = Make(Id.Core, CardLocation.Deck);
        ClientCard nachster = Make(Id.Nachster, CardLocation.Deck);
        ClientCard light = Make(66664204, CardLocation.Deck); // Luminous Overframe
        var sent = ai.OnSelectCard(new[] { nachster, core, light, herz }, 1, 2, HintMsg.ToGrave, false);
        Check(sent.Count == 2 && sent.Contains(chain ? herz : nachster) && sent.Contains(chain ? core : light),
            chain ? "Send Herz and Core for recovery" : "Send Luminous and Nachster for Nova");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void RampageLimits()
    {
        Start(2, Id.Realm);
        ClientCard rampage = Body(Id.Rampage, 2);
        ClientCard realm = LeaveHand(Id.Realm, CardLocation.SpellZone);
        Check(!ai.OnSelectEffectYn(rampage, -1)
            && ai.OnSelectChain(new[] { rampage }, new[] { 0 }, new[] { false }, 0) == -1 && !ai.HaveSelectedCards(),
            "Decline both trigger prompts when only our Realm could be destroyed");
        duel.AddCard(CardLocation.SpellZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        ClientCard set = duel.Fields[1].SpellZone[1];
        BeginLink(rampage);
        Check(ai.OnSelectCard(new[] { realm, set }, 1, 2, HintMsg.Destroy, false).Single() == set,
            "Leave the optional second target unused when it would be our Realm");
        FinishChain();
        duel.AddCard(CardLocation.SpellZone, 30241314, 1, 2, (int)CardPosition.FaceUpAttack); // Macro Cosmos
        ClientCard macro = duel.Fields[1].SpellZone[2];
        BeginLink(rampage);
        var offered = new[] { set, realm, macro };
        Check(ai.OnSelectCard(offered, 1, 1, HintMsg.Destroy, false).Single() == macro,
            "Respect a one-target cap and remove the public floodgate first");
        FinishChain();
        Check(ai.OnSelectCard(offered, 1, 2, HintMsg.Destroy, false).Single() == set,
            "A retired Rampage link cannot expand an unrelated destruction prompt");
        ClientCard enemy = Make(Id.Rampage, CardLocation.MonsterZone);
        enemy.Controller = 1;
        BeginLink(enemy);
        Check(ai.OnSelectCard(offered, 1, 2, HintMsg.Destroy, false).Single() == set,
            "Leave an opposing Rampage link to normal selection");
        FinishChain();
    }

    private static void LuminousMaterials(int sets)
    {
        Start(2, Id.Luminous, Id.Dragon, Id.Herz, Id.AshBlossomJoyousSpring,
            sets == 3 ? Id.Luminous : Id.InfiniteImpermanence, Id.EffectVeiler);
        for (int i = 0; i < sets; ++i)
            duel.AddCard(CardLocation.SpellZone, 0, 1, i, (int)CardPosition.FaceDownDefence);
        if (sets == 2)
            LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        ClientCard dragon = bot.Hand.Single(c => c.Id == Id.Dragon);
        ClientCard herz = bot.Hand.Single(c => c.Id == Id.Herz);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(luminous);
        menu.ActivableDescs.Add(Id.Luminous * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Luminous's Fusion effect with " + sets + " opposing sets");
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        var fusions = bot.ExtraDeck.Where(c => c.IsCode(Id.Dawn, Id.Eternity, Id.Rampage)).Reverse().ToArray();
        ClientCard fusion = ai.OnSelectCard(fusions, 1, 1, HintMsg.SpSummon, false).Single();
        Check(fusions.Contains(fusion) && fusion.Id == Id.Rampage, "Choose an offered Rampage over Dawn and Eternity");

        // The script fixes Luminous as material. Each forward offer supplies one more card.
        var materials = bot.Hand.Where(c => c.IsCode(Id.Dragon, Id.Herz, Id.Luminous)).ToArray();
        if (sets != 0) Array.Reverse(materials);
        Check(ai.OnSelectCard(materials, 1, 1, HintMsg.FusionMaterial, false).Single() == dragon,
            "Contribute the required Cyber Dragon regardless of offer order");
        var rest = materials.Where(c => c != dragon).ToArray();
        var extra = ai.OnSelectCard(rest, 0, 1, HintMsg.FusionMaterial, true);
        if (sets == 3)
        {
            Check(extra.Count == 1 && rest.Contains(extra[0]), "Use a third material to reach a third opposing set");
            var last = rest.Where(c => c != extra[0]).ToArray();
            Check(ai.OnSelectCard(last, 0, 1, HintMsg.FusionMaterial, true).Count == 0,
                "A fourth material would not clear another opposing card");
        }
        else
            Check(rest.Single() == herz && extra.Count == 0,
                "Keep Herz when two materials cover " + sets + " opposing sets");
        ai.OnChainSolved(1);
        FinishChain();
        Check(!ai.HaveSelectedCards() && ai.OnSelectCard(new[] { herz, dragon }, 1, 1, HintMsg.FusionMaterial, false).Single() == herz,
            "The completed Fusion leaves no material preference for an unrelated prompt");
    }

    private static ClientCard FusionOrDiscard(ClientCard luminous, bool reverse)
    {
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        if (!reverse) OfferHandEffect(menu, Id.Nachster, Id.Nachster * 16);
        if (luminous != null)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(luminous);
            menu.ActivableDescs.Add(Id.Luminous * 16 + 1);
        }
        if (reverse) OfferHandEffect(menu, Id.Nachster, Id.Nachster * 16);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        return action.Action == Action.Activate ? menu.ActivableCards[action.Index] : null;
    }

    private static void LuminousBeforeNachster(bool reverse)
    {
        Start(2, Id.Luminous, Id.Nachster, Id.Herz, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence, Id.EffectVeiler);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        ClientCard nachster = bot.Hand.Single(c => c.Id == Id.Nachster);
        ClientCard herz = bot.Hand.Single(c => c.Id == Id.Herz);
        Check(FusionOrDiscard(luminous, reverse) == luminous && !ai.HaveSelectedCards(),
            "Choose Luminous before a Nachster discard with no revival target" + (reverse ? " in reversed order" : ""));
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        if (reverse)
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(FusionOrDiscard(null, false) == nachster,
                "Use the remaining Nachster offer when the Luminous ignition was negated");
            Check(ai.OnSelectCard(new[] { bot.Hand.Last(), herz }, 1, 1, HintMsg.Discard, false).Single() == herz,
                "Commit the discard only after the Fusion failed");
            return;
        }
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        Check(ai.OnSelectCard(new[] { dawn, rampage }, 1, 1, HintMsg.SpSummon, false).Single() == rampage
            && ai.OnSelectCard(new[] { herz, nachster }, 1, 1, HintMsg.FusionMaterial, false).Single() == nachster
            && ai.OnSelectCard(new[] { herz }, 0, 1, HintMsg.FusionMaterial, true).Count == 0,
            "Fuse with Nachster and save Herz for the Core recovery");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void NachsterRevival(int discard)
    {
        Start(2, Id.Luminous, Id.Nachster, discard, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence,
            discard == Id.Herz ? Id.Dragon : Id.EffectVeiler);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        ClientCard target = discard == Id.Herz ? LeaveHand(Id.Dragon, CardLocation.Grave) : null;
        ClientCard nachster = bot.Hand.Single(c => c.Id == Id.Nachster);
        ClientCard cost = bot.Hand.Single(c => c.Id == discard);
        Check(FusionOrDiscard(luminous, true) == nachster
            && ai.OnSelectCard(new[] { bot.Hand.First(c => c.Id == Id.AshBlossomJoyousSpring), cost },
                1, 1, HintMsg.Discard, false).Single() == cost,
            "Keep Nachster's live revival when discarding " + cost.Name);
        LeaveHand(discard, CardLocation.Grave);
        BeginLink(nachster, Id.Nachster * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1);
        ai.OnChainSolved(1);
        FinishChain();
        target = target ?? cost;
        Check(ai.OnSelectEffectYn(nachster, Id.Nachster * 16 + 1)
            && ai.OnSelectCard(new[] { target }, 1, 1, HintMsg.SpSummon, false).Single() == target && !ai.HaveSelectedCards(),
            "Select the available 2100 ATK Machine after paying Nachster's cost");
    }

    private static void MirrorForceResponses(bool controls)
    {
        Start(2);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        ClientCard wurm = Body(Id.Wurm, 1);
        ClientCard rampage = Body(Id.Rampage, 2);
        ClientCard regulus = Body(Id.Regulus, 3);
        ClientCard little = Body(Id.Little, 6);
        duel.AddCard(CardLocation.MonsterZone, 69247929, 1, 2, (int)CardPosition.FaceUpAttack); // Gene-Warped Warwolf
        ClientCard warwolf = duel.Fields[1].MonsterZone[2];
        UpdateStats(warwolf);
        bot.BattlingMonster = rampage;
        duel.Fields[1].BattlingMonster = warwolf;
        int banish = Id.Little * 16 + 1;
        int negate = Id.Regulus * 16 + 1;
        var offers = new[] { little, regulus };
        var effects = new[] { banish, negate };
        var optional = new[] { false, false };
        duel.AddCard(CardLocation.SpellZone, 44095762, 1, 1, (int)CardPosition.FaceUpAttack); // Mirror Force
        ClientCard mirror = duel.Fields[1].SpellZone[1];
        BeginLink(mirror);
        if (controls)
        {
            ClientCard infinity = Body(Id.Infinity, 4);
            infinity.RawOverlays.Add(Id.Nova);
            Check(ai.OnSelectChain(new[] { little, regulus, infinity }, new[] { banish, negate, 0 },
                new[] { false, false, false }, 0) == 2, "Use Infinity's offered negate before spending Regulus");
            bot.MonsterZone[4] = null;
            Check(ai.OnSelectChain(new[] { little }, new[] { banish }, new[] { false }, 0) == 0,
                "Keep S:P available when no Regulus response is offered");
            FinishChain();
            wurm.Position = rampage.Position = (int)CardPosition.FaceUpDefence;
            bot.BattlingMonster = regulus;
            BeginLink(mirror);
            Check(ai.OnSelectChain(offers, effects, optional, 0) == 0,
                "Keep S:P priority when the other two Machines are in defense");
            FinishChain();
            return;
        }
        Check(ai.OnSelectChain(offers, effects, optional, 0) == 1 && !ai.HaveSelectedCards(),
            "Negate the revealed Mirror Force with Regulus before S:P can leave the other attackers exposed");
        Check(ai.OnSelectChain(new[] { regulus, little }, new[] { negate, banish }, optional, 0) == 0,
            "Use the reversed Regulus response index");
        Check(ai.OnSelectCard(new[] { regulus }, 1, 1, HintMsg.ToGrave, false).Single() == regulus
            && !ai.HaveSelectedCards(), "Pay with the only offered Therion without leftover S:P targets");
        duel.RemoveCard(CardLocation.MonsterZone, regulus, 0, regulus.Sequence);
        duel.AddCard(CardLocation.Grave, regulus, 0, 0, regulus.Position, regulus.RawId);
        ai.OnMove(regulus, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        BeginLink(regulus, negate);
        Check(ai.OnSelectChain(new[] { little }, new[] { banish }, new[] { false }, 0) == -1,
            "Do not respond to our own Regulus link with S:P");
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();

        duel.Turn = 4;
        ai.OnNewTurn();
        ai.OnNewPhase();
        duel.RemoveCard(CardLocation.Grave, regulus, 0, regulus.Sequence);
        duel.AddCard(CardLocation.MonsterZone, regulus, 0, 3, regulus.Position, regulus.RawId);
        duel.RemoveCard(CardLocation.SpellZone, mirror, 1, mirror.Sequence);
        duel.AddCard(CardLocation.SpellZone, 56120475, 1, 1, (int)CardPosition.FaceUpAttack); // Sakuretsu Armor
        BeginLink(duel.Fields[1].SpellZone[1]);
        duel.ChainTargetOnly.Add(rampage);
        Check(ai.OnSelectChain(offers, effects, optional, 0) == 0,
            "Sakuretsu Armor targets one attacker and leaves the normal response order intact");
        FinishChain();
    }

    private static Action OfferLuminous(ClientCard luminous, ClientCard normal = null)
    {
        var menu = duel.MainPhase = new MainPhase
        {
            CanEndPhase = true,
            CanBattlePhase = duel.Turn > 1 && duel.Phase == DuelPhase.Main1
        };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(luminous);
        menu.ActivableDescs.Add(Id.Luminous * 16 + 1);
        if (normal != null) menu.SummonableCards.Add(normal);
        return ai.OnSelectIdleCmd(menu).Action;
    }

    private static void BattleBeforeDawn(bool recovery)
    {
        ClientCard luminous;
        if (recovery)
        {
            Start(7, Id.Core, Id.Herz, Id.Realm, Id.AshBlossomJoyousSpring, Id.Night,
                Id.Cyberload, Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.CalledByTheGrave);
            bot.LifePoints = 3000;
            int slot = 0;
            foreach (int id in new[] { Id.Cyberload, Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.CalledByTheGrave })
                LeaveHand(id, CardLocation.SpellZone, slot++).Position = (int)CardPosition.FaceDownDefence;
            LeaveHand(Id.Night, CardLocation.SpellZone, 4);
            luminous = ResolveCore(Id.Luminous, "Recover Luminous with Clockwork Night and a full back row",
                Id.Nachster, Id.Luminous, Id.Dragon);
            UpdateStats(luminous, 2600);
            UpdateStats(duel.Fields[1].MonsterZone[0], 1500);
        }
        else
        {
            Start(2, Id.Luminous, Id.Herz, Id.Herz, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring, Id.EffectVeiler);
            luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
            duel.AddCard(CardLocation.MonsterZone, 69247929, 1, 0, (int)CardPosition.FaceUpAttack); // Gene-Warped Warwolf
            UpdateStats(duel.Fields[1].MonsterZone[0]);
        }
        ClientCard warwolf = duel.Fields[1].MonsterZone[0];
        ClientCard herz = bot.Hand.First(c => c.Id == Id.Herz);
        Check(OfferLuminous(luminous, herz) == Action.Summon && !ai.HaveSelectedCards(),
            "Preserve Luminous's attack instead of making Dawn before battle on turn " + duel.Turn);
        LeaveHand(Id.Herz, CardLocation.MonsterZone, 1);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(herz);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        Check(OfferLuminous(luminous) == Action.ToBattlePhase, "Retain the attack after normal summoning Herz");
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        duel.BattlePhase.AttackableCards.Add(herz);
        luminous.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = 1;
        duel.BattlePhase.AttackableCards.Add(luminous);
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 1
            && ai.OnSelectCard(new[] { warwolf }, 1, 1, HintMsg.AttackTarget, false).Single() == warwolf,
            "Attack Warwolf at " + warwolf.Attack + " ATK with " + luminous.Attack + " ATK Luminous");
        luminous.Attacked = true;
        duel.RemoveCard(CardLocation.MonsterZone, warwolf, 1, warwolf.Sequence);
        duel.AddCard(CardLocation.Grave, warwolf, 1, 0, warwolf.Position, warwolf.RawId);
        ai.OnMove(warwolf, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        Check(OfferLuminous(luminous) == Action.Activate, "Fuse after combat with Herz on the field");
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        // The extra Herz in hand is offered before the already exposed field copy.
        var partners = bot.Hand.Where(c => c.Id == Id.Herz).Concat(new[] { herz }).ToArray();
        Check(ai.OnSelectCard(new[] { rampage, dawn }, 1, 1, HintMsg.SpSummon, false).Single() == dawn
            && ai.OnSelectCard(new[] { luminous }, 1, 1, HintMsg.FusionMaterial, false).Single() == luminous
            && ai.OnSelectCard(partners, 1, 1, HintMsg.FusionMaterial, false).Single() == herz,
            "Complete the delayed Dawn material prompts with Luminous and the summoned Herz");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void DawnTimingLimits()
    {
        Start(1, Id.Luminous, Id.Herz, Id.Herz);
        Check(OfferLuminous(LeaveHand(Id.Luminous, CardLocation.MonsterZone)) == Action.Activate,
            "Use the available Fusion on turn one");
        Start(2, Id.Luminous, Id.Herz);
        duel.AddCard(CardLocation.MonsterZone, 69247929, 1, 0, (int)CardPosition.FaceUpAttack);
        UpdateStats(duel.Fields[1].MonsterZone[0]);
        Check(OfferLuminous(LeaveHand(Id.Luminous, CardLocation.MonsterZone)) == Action.Activate,
            "A live Rampage starter still takes priority over attacking Warwolf");
        Start(2, Id.Luminous, Id.Herz, Id.Herz);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        duel.AddCard(CardLocation.MonsterZone, 6631034, 1, 0, (int)CardPosition.FaceUpAttack); // Frostosaurus
        UpdateStats(duel.Fields[1].MonsterZone[0]);
        Check(OfferLuminous(luminous) == Action.Activate, "Make Dawn before combat against a stronger monster");
        duel.AddCard(CardLocation.MonsterZone, 69247929, 1, 0, (int)CardPosition.FaceUpAttack);
        UpdateStats(duel.Fields[1].MonsterZone[0]);
        duel.AddCard(CardLocation.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        Check(OfferLuminous(luminous) == Action.Activate, "Keep Dawn protection when the opponent has an unknown set");
    }

    private static void LuminousDisable(int starter, int other, bool reverse, bool unlock)
    {
        Start(2, Id.Luminous, starter, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence,
            Id.EffectVeiler, Id.CalledByTheGrave);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone, 2);
        duel.AddCard(CardLocation.MonsterZone, 83104731, 1, 0, (int)CardPosition.FaceUpAttack); // Ancient Gear Golem
        duel.AddCard(CardLocation.MonsterZone, other, 1, 1, (int)CardPosition.FaceUpAttack);
        ClientCard golem = duel.Fields[1].MonsterZone[0];
        ClientCard target = duel.Fields[1].MonsterZone[1];
        UpdateStats(golem);
        UpdateStats(target);
        var offers = reverse ? new[] { target, golem } : new[] { golem, target };
        int disable = Id.Luminous * 16;
        Check(ai.OnSelectEffectYn(luminous, disable) && !ai.HaveSelectedCards(),
            "Accept Luminous's summon trigger without guessing a target");
        BeginLink(luminous, disable);
        ClientCard chosen = ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single();
        Check(chosen == (unlock ? target : golem) && !ai.HaveSelectedCards(),
            unlock ? "Disable " + target.Name + " before searching with " + bot.Hand[0].Name
                : "Keep the higher ATK target when disabling " + target.Name + " would not enable a search");
        duel.SolvingChainIndex = 1;
        Disable(chosen);
        ai.OnChainSolved(1);
        FinishChain();
        if (starter != Id.Emergency || !unlock) return;

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferHandEffect(menu, Id.Emergency);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Cyber Emergency after the search lock is disabled");
        BeginLink(LeaveHand(Id.Emergency, CardLocation.SpellZone));
        duel.SolvingChainIndex = 1;
        ClientCard core = Make(Id.Core, CardLocation.Deck);
        Check(ai.OnSelectCard(new[] { Make(Id.Dragon, CardLocation.Deck), core }, 1, 1, HintMsg.AddToHand, false).Single() == core,
            "Resolve the newly available search for Core");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void LuminousDisableLimits()
    {
        const int raiOh = 71564252; // Thunder King Rai-Oh
        const int colossus = 15291624; // Thunder Dragon Colossus
        LuminousDisable(Id.Emergency, raiOh, false, true);
        LuminousDisable(Id.Emergency, raiOh, true, true);
        LuminousDisable(Id.Core, colossus, true, true);
        LuminousDisable(Id.Realm, raiOh, false, true);
        LuminousDisable(Id.Bond, raiOh, true, false);
        LuminousDisable(Id.Emergency, 30190809, true, false); // Gear Golem the Moving Fortress

        Start(2, Id.Luminous, Id.Emergency, Id.Herz);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        duel.AddCard(CardLocation.MonsterZone, 83104731, 1, 0, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, raiOh, 1, 1, (int)CardPosition.FaceUpAttack);
        ClientCard golem = duel.Fields[1].MonsterZone[0];
        ClientCard blocker = duel.Fields[1].MonsterZone[1];
        UpdateStats(golem);
        UpdateStats(blocker);
        var offers = new[] { golem, blocker };
        // Negative ownership checks. Only the trigger's targeting window may reprioritize the offer.
        BeginLink(luminous, Id.Luminous * 16 + 1);
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single() == golem,
            "Do not attach a disable preference to Luminous's Fusion ignition");
        FinishChain();
        BeginLink(luminous, Id.Luminous * 16);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single() == golem,
            "The activation target policy does not run during resolution");
        FinishChain();
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single() == golem && !ai.HaveSelectedCards(),
            "Leave unrelated targets alone after the Luminous chain ends");
    }

    private enum LockedCore
    {
        Protected, Reversed, Unlocked, NoRampage, Necrovalley, Heavens, Veiler, Ash, AshControls, Bystial
    }

    private static void MoveFusionCard(ClientCard card, CardLocation destination, int slot = -1)
    {
        CardLocation source = card.Location;
        if (source != CardLocation.Deck) duel.RemoveCard(source, card, 0, card.Sequence);
        duel.AddCard(destination, card, 0, slot, (int)CardPosition.FaceUpAttack, card.RawId);
        UpdateStats(card);
        ai.OnMove(card, 0, (int)source, 0, (int)destination);
    }

    private static void RampageBeforeCore(LockedCore test)
    {
        // Duster has cleared Dragon Buster, but Dragonlord protected Colossus before Luminous arrived.
        bool ash = test == LockedCore.Ash || test == LockedCore.AshControls;
        int support = ash ? Id.Switchyard : Id.CalledByTheGrave;
        Start(2, Id.Luminous, Id.Core, Id.HarpiesFeatherDuster, support, Id.Cyberload, Id.Night);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        duel.AddCard(CardLocation.Grave, 76218313, 1, -1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 5206415, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 83152482, 1, 6, (int)CardPosition.FaceUpAttack);
        // The LIGHT Dawn keeps the ignition legal, but Heavens excludes DARK Rampage.
        if (test == LockedCore.Heavens)
            duel.AddCard(CardLocation.MonsterZone, 46145256, 1, 4, (int)CardPosition.FaceUpAttack);
        ClientField enemy = duel.Fields[1];
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        ClientCard core = bot.Hand.Single(c => c.Id == Id.Core);
        BeginLink(luminous, Id.Luminous * 16);
        bool unlocked = test == LockedCore.Unlocked;
        var targets = enemy.GetMonsters().Where(c => unlocked || c != enemy.MonsterZone[2]).Reverse().ToArray();
        var chosen = ai.OnSelectCard(targets, 1, 1, HintMsg.Disable, false).Single();
        Check(chosen == enemy.MonsterZone[unlocked ? 2 : 1], "Disable only an offered monster before Core for " + test);
        duel.SolvingChainIndex = 1;
        Disable(chosen);
        ai.OnChainSolved(1);
        FinishChain();
        if (test == LockedCore.NoRampage)
            foreach (ClientCard copy in bot.ExtraDeck.Where(c => c.Id == Id.Rampage).ToArray())
                MoveFusionCard(copy, CardLocation.Removed);
        if (test == LockedCore.Necrovalley)
            duel.AddCard(CardLocation.SpellZone, 47355498, 1, 5, (int)CardPosition.FaceUpAttack);

        bool reverse = test == LockedCore.Reversed;
        int fusion = Id.Luminous * 16 + 1;
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SummonableCards.Add(core);
        if (!reverse && test != LockedCore.Necrovalley) OfferHandEffect(menu, support);
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(luminous);
        menu.ActivableDescs.Add(fusion);
        if (reverse) OfferHandEffect(menu, support);
        OfferHandEffect(menu, Id.Night);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (unlocked || test == LockedCore.NoRampage || test == LockedCore.Necrovalley || test == LockedCore.Heavens)
        {
            Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == core && !ai.HaveSelectedCards(),
                "Keep Core's normal summon for " + test);
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == luminous && !ai.HaveSelectedCards(),
            "Fuse with hand Core before spending the normal summon for " + test);
        BeginLink(luminous, fusion);
        if (test == LockedCore.Veiler)
        {
            duel.AddCard(CardLocation.Grave, Id.EffectVeiler, 1, -1, (int)CardPosition.FaceUpAttack);
            BeginLink(enemy.Graveyard.Last());
            duel.SolvingChainIndex = 2;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Hand.Contains(core) && !ai.HaveSelectedCards(), "A negated ignition consumes no Fusion material");
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
            Check(OfferLuminous(luminous, core) == Action.Activate, "Retry the unused pair after the turn resets");
            return;
        }

        duel.SolvingChainIndex = 1;
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        var fusions = reverse ? new[] { rampage, dawn } : new[] { dawn, rampage };
        Check(ai.OnSelectCard(fusions, 1, 1, HintMsg.SpSummon, false).Single() == rampage
            && ai.OnSelectCard(new[] { core }, 1, 1, HintMsg.FusionMaterial, false).Single() == core,
            "Use the offered Rampage and hand Core with fixed Luminous");
        MoveFusionCard(core, CardLocation.Grave);
        MoveFusionCard(luminous, CardLocation.Grave);
        MoveFusionCard(rampage, CardLocation.MonsterZone, ash ? 2 : 1);
        ai.OnChainSolved(1);
        FinishChain();
        BeginLink(LeaveHand(Id.Night, CardLocation.SpellZone, 2));
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.ActivableCards.Add(rampage);
        menu.ActivableDescs.Add(0);
        menu.ActivableIndexes.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Rampage's ignition under Colossus");
        ClientCard herz = Make(Id.Herz, CardLocation.Deck);
        ClientCard nachster = Make(Id.Nachster, CardLocation.Deck);
        var machines = new[] { Make(Id.Dragon, CardLocation.Deck), nachster, Make(66664204, CardLocation.Deck), herz };
        if (reverse) Array.Reverse(machines);
        if (ash)
        {
            NegateWithAsh(rampage, 0);
            Check(bot.Graveyard.Contains(core) && bot.Graveyard.Contains(luminous) && !ai.HaveSelectedCards()
                && ai.Executor.OnSelectCard(machines, 1, 2, HintMsg.ToGrave, false) == null,
                "Ash stops the mill without leaking its choices or returning spent materials");
            CarrierAfterAsh(rampage, test == LockedCore.AshControls);
            return;
        }
        BeginLink(rampage);
        duel.SolvingChainIndex = 1;
        var sent = ai.OnSelectCard(machines, 1, 2, HintMsg.ToGrave, false);
        Check(sent.Count == 2 && sent.Contains(herz) && sent.Contains(nachster), "Send Herz and Nachster under Colossus");
        foreach (ClientCard card in sent) MoveFusionCard(card, CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(herz, -1), "Use Herz with a graveyard recovery available");
        BeginLink(herz, Id.Herz * 16 + 2);
        bool removed = test == LockedCore.Bystial;
        if (removed)
        {
            ClientCard druiswurm = Make(6637331, CardLocation.Hand);
            druiswurm.Controller = 1;
            BeginLink(druiswurm);
            duel.CurrentChainInfo.Last().Targets.Add(nachster);
            duel.SolvingChainIndex = 2;
            MoveFusionCard(nachster, CardLocation.Removed);
            duel.AddCard(CardLocation.MonsterZone, druiswurm, 1, 3, druiswurm.Position, druiswurm.RawId);
            ai.OnMove(druiswurm, 1, (int)CardLocation.Hand, 1, (int)CardLocation.MonsterZone);
            ai.OnChainSolved(2);
        }
        duel.SolvingChainIndex = 1;
        var recover = removed ? new[] { core } : reverse ? new[] { nachster, core } : new[] { core, nachster };
        ClientCard picked = ai.OnSelectCard(recover, 1, 1, HintMsg.AddToHand, false).Single();
        Check(picked == (removed ? core : nachster) && !ai.HaveSelectedCards(),
            removed ? "Recover Core after Druiswurm banishes Nachster" : "Recover Nachster over Core while searches are blocked");
        MoveFusionCard(picked, CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        if (removed) return;
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SummonableCards.Add(nachster);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Summon, "Use the reserved normal summon on Nachster");
        MoveFusionCard(nachster, CardLocation.MonsterZone, 2);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(nachster);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        Check(ai.OnSelectEffectYn(nachster, Id.Nachster * 16 + 1)
            && ai.OnSelectCard(new[] { luminous }, 1, 1, HintMsg.SpSummon, false).Single() == luminous
            && !ai.HaveSelectedCards(), "Revive the spent 2100 ATK Luminous with Nachster");
        BeginLink(nachster, Id.Nachster * 16 + 1);
        duel.SolvingChainIndex = 1;
        MoveFusionCard(luminous, CardLocation.MonsterZone, 0);
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, Id.Nova);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
            "Keep Rampage and the revived Luminous for combat before Nova");
        BreakColossus(luminous, rampage, nachster, reverse);
    }

    private static void CarrierAfterAsh(ClientCard rampage, bool controls)
    {
        ClientField enemy = duel.Fields[1];
        ClientCard lord = enemy.MonsterZone[1];
        ClientCard colossus = enemy.MonsterZone[2];
        ClientCard carrier = enemy.MonsterZone[6];
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        UpdateStats(rampage, 2600);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card, card.Data.Attack - 500);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        var attackers = new[] { rampage };
        var targets = new[] { lord, colossus, carrier };
        if (controls)
        {
            Array.Reverse(targets);
            AttackOffer(attackers, targets, lord, "Keep Dragonlord priority with no Thunder to replace Colossus");
        }
        foreach (int id in new[] { 31786629, 31786629, 44586426, 95238394 })
        {
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        AttackOffer(attackers, targets, carrier, "Remove Union Carrier with the sole Rampage attack after Ash"
            + (controls ? " with reversed offers" : ""));
        if (!controls) return;

        // Alternate legal target prompts before confirming a declaration.
        AttackOffer(attackers, new[] { colossus, lord }, lord, "Respect the offer without Union Carrier");
        Disable(carrier);
        AttackOffer(attackers, targets, lord, "Do not prioritize a disabled Union Carrier");
        SetStatus(carrier, 0);
        SetStatus(lord, 0);
        AttackOffer(attackers, targets, lord, "Keep the original attack on an active Dragonlord");
        Disable(lord);
        Disable(colossus);
        AttackOffer(attackers, targets, lord, "Keep the original attack with Colossus disabled");
        SetStatus(colossus, 0);
        UpdateStats(colossus, 0);
        enemy.LifePoints = 2200;
        AttackOffer(attackers, targets, colossus, "Take lethal through a weakened Colossus before removing Carrier");
        UpdateStats(colossus, 2100);
        enemy.LifePoints = 8000;
        duel.Turn += 2;
        ai.OnNewTurn();
        ai.OnNewPhase();
        AttackOffer(attackers, targets, lord, "Retire the stopped Rampage mill before the next turn");
    }

    private static void AttackOffer(ClientCard[] attackers, ClientCard[] targets, ClientCard expected, string message)
    {
        var battle = duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true };
        foreach (ClientCard card in attackers)
        {
            card.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(card);
        }
        foreach (ClientCard card in bot.GetMonsters()) card.Attacked = !battle.AttackableCards.Contains(card);
        BattlePhaseAction move = ai.OnSelectBattleCmd(battle);
        Check(move.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[move.Index] == attackers.First(c => c.Attack == attackers.Max(a => a.Attack))
            && ai.OnSelectCard(targets, 1, 1, HintMsg.AttackTarget, true).Single() == expected
            && !ai.HaveSelectedCards(), message);
    }

    private static void BreakColossus(ClientCard luminous, ClientCard rampage, ClientCard nachster, bool controls)
    {
        // Night puts both Level 5 attackers over Dragonlord and Colossus. Each Thunder in the
        // opponent's GY can replace one destruction. Defeating Dragonlord first adds another.
        ClientField enemy = duel.Fields[1];
        ClientCard lord = enemy.MonsterZone[1];
        ClientCard colossus = enemy.MonsterZone[2];
        ClientCard carrier = enemy.MonsterZone[6];
        foreach (ClientCard card in bot.GetMonsters()) UpdateStats(card, card.Data.Attack + 500);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card, card.Data.Attack - 500);
        foreach (int id in new[] { 31786629, 31786629, 44586426, 95238394 })
        {
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        // Match the native menu's Luminous-first attack at the 2600 ATK tie.
        var opening = new[] { nachster, luminous, rampage };
        var follow = new[] { nachster, rampage };
        var targets = new[] { lord, colossus, carrier };
        if (controls)
        {
            // Independent alternatives to the same declaration, before any attack is confirmed.
            enemy.LifePoints = 2100;
            AttackOffer(opening, targets, carrier, "Take lethal through Carrier before trying to exhaust Colossus");
            enemy.LifePoints = 8000;
            AttackOffer(opening, new[] { carrier, lord }, lord, "Respect a target offer without Colossus");
            ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
            bot.ExtraDeck.Remove(infinity);
            AttackOffer(opening, targets, lord, "Remove Dragonlord in battle when Infinity is unavailable");
            bot.ExtraDeck.Add(infinity);
            Array.Reverse(targets);
        }
        AttackOffer(opening, targets, colossus, "Attack Colossus before Dragonlord with four attacks against three replacements");
        ai.OnAttack();
        for (int i = 0; i < 3; ++i)
        {
            enemy.LifePoints -= 500;
            ClientCard paid = enemy.Graveyard.Last(c => c.HasRace(CardRace.Thunder));
            duel.RemoveCard(CardLocation.Grave, paid, 1, paid.Sequence);
            duel.AddCard(CardLocation.Removed, paid, 1, -1, paid.Position, paid.RawId);
            ai.OnMove(paid, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
            if (controls)
            {
                // A fresh Thunder makes the remaining three attacks insufficient.
                duel.AddCard(CardLocation.Grave, 31786629, 1, -1, (int)CardPosition.FaceUpAttack);
                UpdateStats(enemy.Graveyard.Last());
                AttackOffer(follow, targets, lord, "Return to Dragonlord after the opponent replenishes the graveyard");
                duel.Turn += 2;
                ai.OnNewTurn();
                ai.OnNewPhase();
                AttackOffer(opening, targets, lord, "Do not reuse Rampage's extra attacks next turn");
                return;
            }
            Array.Reverse(targets);
            AttackOffer(follow, targets, colossus, "Keep attacking Colossus after replacement " + (i + 1));
            ai.OnAttack();
        }
        enemy.LifePoints -= 500;
        duel.RemoveCard(CardLocation.MonsterZone, colossus, 1, colossus.Sequence);
        duel.AddCard(CardLocation.Grave, colossus, 1, -1, colossus.Position, colossus.RawId);
        ai.OnMove(colossus, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        AttackOffer(new[] { nachster }, new[] { lord, carrier }, carrier, "Use Nachster against Carrier after Colossus falls");
        ai.OnAttack();
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Nova);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon
            && ai.OnSelectCard(new[] { luminous, rampage }, 2, 2, HintMsg.XyzMaterial, true).Count == 2,
            "Preserve the two Level 5 Machines for Nova after breaking Colossus");
        ai.CleanSelectMaterials();
    }

    private static void ProtectThunder(ClientCard target)
    {
        // Dragonlord can protect a face-up Thunder before Night resolves.
        duel.AddCard(CardLocation.MonsterZone, 5206415, 1, 1, (int)CardPosition.FaceUpDefence);
        ClientCard lord = duel.Fields[1].MonsterZone[1];
        UpdateStats(lord);
        duel.AddCard(CardLocation.Removed, 31786629, 1, -1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Removed, 95238394, 1, -1, (int)CardPosition.FaceUpAttack);
        BeginLink(lord, 5206415 * 16);
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum TitanLink
    {
        Native, Reversed, MissingKnight, MissingLittle, MissingTitan, Protected, Locked
    }

    private static void KnightBeforeLittle(TitanLink test)
    {
        Start(4, Id.AshBlossomJoyousSpring, Id.Night, Id.Cyberload, Id.Core, Id.Realm, Id.Chimera);
        ClientField enemy = duel.Fields[1];
        bot.LifePoints = 3000;
        enemy.LifePoints = 4800;
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard titan = enemy.MonsterZone[2];
        UpdateStats(titan);
        if (test == TitanLink.Protected)
            ProtectThunder(titan);
        if (test == TitanLink.MissingTitan)
            duel.RemoveCard(CardLocation.MonsterZone, titan, 1, titan.Sequence);
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 3);
        ClientCard core = LeaveHand(Id.Core, CardLocation.MonsterZone, 2);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.MonsterZone, 1);
        UpdateStats(core, 900);
        UpdateStats(chimera, 1300);
        UpdateStats(titan, 2700);
        bool reverse = test == TitanLink.Reversed;
        int[] links = { Id.Camellia, Id.Genius, Id.Knuckle, Id.Little, Id.Knight };
        if (reverse) Array.Reverse(links);
        if (test == TitanLink.Native || reverse)
        {
            enemy.LifePoints = 5800;
            duel.AddCard(CardLocation.MonsterZone, 65741786, 1, 6, (int)CardPosition.FaceUpAttack);
            ClientCard ip = enemy.MonsterZone[6];
            UpdateStats(ip, 300);
            var first = duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
            OfferExtra(first, links);
            Check(ai.OnSelectIdleCmd(first).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
                "Keep Chimera for combat before committing the Link materials for " + test);
            duel.Phase = DuelPhase.BattleStep;
            ai.OnNewPhase();
            AttackOffer(reverse ? new[] { core, chimera } : new[] { chimera, core },
                reverse ? new[] { ip, titan } : new[] { titan, ip }, ip, "Attack I:P with Chimera for " + test);
            chimera.Attacked = true;
            enemy.LifePoints -= 1000;
            duel.RemoveCard(CardLocation.MonsterZone, ip, 1, ip.Sequence);
            duel.AddCard(CardLocation.Grave, ip, 1, -1, ip.Position, ip.RawId);
            ai.OnMove(ip, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        }
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        if (test == TitanLink.Locked)
        {
            ClientCard herz = Body(Id.Herz, 0);
            BeginLink(herz, Id.Herz * 16);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            MoveFusionCard(herz, CardLocation.Grave);
        }
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        bool noLittle = test == TitanLink.MissingLittle || test == TitanLink.Locked;
        OfferExtra(menu, links.Where(id => !(noLittle && id == Id.Little)
            && !(test == TitanLink.MissingKnight && id == Id.Knight)).ToArray());
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (noLittle)
        {
            Check(move.Action == Action.ToEndPhase && !ai.HaveSelectedCards(),
                "Skip the extra Link without an S:P offer for " + test);
            if (test != TitanLink.Locked) return;
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
            menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
            OfferExtra(menu, links);
            move = ai.OnSelectIdleCmd(menu);
        }
        if (test == TitanLink.MissingKnight || test == TitanLink.Protected || test == TitanLink.MissingTitan)
        {
            Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Little,
                "Keep the direct S:P fallback for " + test);
            return;
        }
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Knight,
            "Use Clockwork Knight before S:P to banish Titan after battle for " + test);
        var bodies = reverse ? new[] { core, chimera } : new[] { chimera, core };
        Check(ai.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, false).Single() == core,
            "Commit only Core to Clockwork Knight and preserve Chimera for " + test);
        ai.CleanSelectMaterials();
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(core, CardLocation.Grave);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        UpdateStats(knight, knight.Data.Attack + 500);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, links.Where(id => id != Id.Knight).ToArray());
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(knight);
        menu.ActivableDescs.Add(Id.Knight * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Little,
            "Take the new S:P offer over Knight's revival for " + test);
        bodies = reverse ? new[] { knight, chimera } : new[] { chimera, knight };
        ClientCard firstPick = ai.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, false).Single();
        ClientCard remaining = bodies.Single(c => c != firstPick);
        Check(ai.OnSelectCard(new[] { remaining }, 1, 1, HintMsg.LinkMaterial, true).Single() == remaining,
            "Supply Chimera and Knight in separate Link prompts for " + test);
        ai.CleanSelectMaterials();
        MoveFusionCard(chimera, CardLocation.Grave);
        MoveFusionCard(knight, CardLocation.Grave);
        ClientCard little = bot.ExtraDeck.Single(c => c.Id == Id.Little);
        MoveFusionCard(little, CardLocation.MonsterZone, 6);
        UpdateStats(little, 2100);
        var triggers = reverse ? new[] { little, chimera } : new[] { chimera, little };
        var descs = triggers.Select(c => c.Id * 16 + (c == little ? 0 : 1)).ToArray();
        Check(ai.OnSelectChain(triggers, descs, new bool[2], 128) == Array.IndexOf(triggers, little),
            "Activate the S:P banish before Chimera for " + test);
        // GameBehavior auto-cancels field-first 575 without consuming the target.
        var targets = new[] { little, bot.SpellZone[1], knight, chimera, core, titan };
        if (reverse) Array.Reverse(targets);
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single() == titan && !ai.HaveSelectedCards(),
            "Banish Titan with S:P's single target for " + test);
        BeginLink(little, Id.Little * 16);
        duel.CurrentChainInfo.Last().Targets.Add(titan);
        int send = Id.Chimera * 16 + 1;
        Check(ai.OnSelectChain(new[] { chimera }, new[] { send }, new bool[1], 0) == 0,
            "Chain Chimera after targeting Titan for " + test);
        BeginLink(chimera, send);
        duel.SolvingChainIndex = 2;
        ClientCard wurm = Make(Id.Wurm, CardLocation.Deck);
        Check(ai.OnSelectCard(new[] { wurm }, 1, 1, HintMsg.ToGrave, false).Single() == wurm
            && !ai.HaveSelectedCards(), "Keep Chimera's Wurm send separate for " + test);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum TitanRecovery
    {
        Native, Reversed, MissingNachster, MissingInfinity, Unqualified, MissingTitan, Defense, DisabledNight, NoCore, Blocked, Protected
    }

    private static void HerzAfterTitan(TitanRecovery test)
    {
        Start(3, Id.Core, Id.Herz, Id.Nachster, Id.Night, Id.Cyberload, Id.Luminous, Id.HarpiesFeatherDuster, Id.CalledByTheGrave);
        duel.Player = 1;
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        bot.LifePoints = 5900;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 5800;
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, test == TitanRecovery.NoCore ? CardLocation.Removed : CardLocation.Grave);
        LeaveHand(Id.CalledByTheGrave, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, test == TitanRecovery.MissingInfinity ? CardLocation.Removed : CardLocation.Grave);
        if (test != TitanRecovery.Unqualified) SetStatus(infinity, 8); // STATUS_PROC_COMPLETE
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Nova), CardLocation.Grave);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.Grave);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard titan = enemy.MonsterZone[2];
        UpdateStats(titan);
        if (test == TitanRecovery.Protected) ProtectThunder(titan);
        if (test == TitanRecovery.MissingTitan) duel.RemoveCard(CardLocation.MonsterZone, titan, 1, titan.Sequence);
        if (test == TitanRecovery.Defense) titan.Position = (int)CardPosition.FaceUpDefence;
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        if (test == TitanRecovery.DisabledNight) Disable(night);
        if (test == TitanRecovery.Blocked)
            duel.AddCard(CardLocation.SpellZone, 82732705, 1, 1, (int)CardPosition.FaceUpAttack);
        if (test != TitanRecovery.Protected)
            duel.AddCard(CardLocation.MonsterZone, 90488465, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 31786629, 1, 3, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetMonsters())
            UpdateStats(card, card.Data.Attack - (night.IsDisabled() ? 0 : 500));
        int desc = Id.Herz * 16 + 2;
        bool reverse = test == TitanRecovery.Reversed;
        Check(ai.OnSelectEffectYn(herz, reverse ? desc : -1) && !ai.HaveSelectedCards(),
            "Wait for the opposing-turn Herz recovery offers for " + test);
        BeginLink(herz, desc);
        duel.SolvingChainIndex = 1;
        var choices = new[] { Make(Id.Dragon, CardLocation.Deck), Make(Id.Dragon, CardLocation.Deck), nachster, core }.ToList();
        if (reverse) choices.Reverse();
        if (test == TitanRecovery.MissingNachster) choices.Remove(nachster);
        if (test == TitanRecovery.NoCore) choices.Remove(core);
        ClientCard picked = ai.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single();
        bool keepCore = test == TitanRecovery.Native || reverse;
        Check(!ai.HaveSelectedCards() && choices.Contains(picked) && (keepCore ? picked == nachster
            : test == TitanRecovery.NoCore ? picked.Id == Id.Dragon : picked == core),
            (keepCore ? "Recover Nachster and preserve the grave Core against Titan for "
                : "Keep the original Herz recovery for ") + test);
        MoveFusionCard(picked, CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        if (keepCore)
            Check(bot.Hand.Single() == nachster && bot.Graveyard.Contains(core) && !ai.HaveSelectedCards(),
                "Keep Core available for its own next-turn offer for " + test);
    }

    private enum RevsystemFinish
    {
        Native, Reversed, Exact, NeedOneMore, AlreadyLethal, OutOfReach, NoRev, NoNachster, NoRampage,
        Unqualified, UsedNachster, NoSpace, DisabledNight, FundedRealm, Backrow, NoBattle, Interrupted
    }

    private static void RevsystemFromCore(RevsystemFinish test)
    {
        // With Night, Realm and Chimera deal 4300 through Thunder Dragon. One swing each with
        // Nachster and a revived Rampage reaches 6300 without assuming any additional attacks.
        Start(4, Id.Core, test == RevsystemFinish.FundedRealm ? Id.Switchyard : Id.AshBlossomJoyousSpring,
            Id.Cyberload, Id.Night, Id.HarpiesFeatherDuster, Id.CalledByTheGrave, Id.Luminous, Id.Nachster, Id.Herz);
        bot.LifePoints = 6400;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = test == RevsystemFinish.Exact ? 6300 : test == RevsystemFinish.NeedOneMore ? 4301
            : test == RevsystemFinish.AlreadyLethal ? 4300 : test == RevsystemFinish.OutOfReach ? 6301 : 6200;
        for (int i = 0; i < 2; i++) duel.AddCard(CardLocation.Hand, 0, 1, i, (int)CardPosition.FaceDownDefence);
        if (test == RevsystemFinish.Backrow)
            duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        duel.AddCard(CardLocation.MonsterZone, 31786629, 1, 1, (int)CardPosition.FaceUpAttack);
        int boost = test == RevsystemFinish.DisabledNight ? 0 : 500;
        UpdateStats(enemy.MonsterZone[1], 1600 - boost);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        if (boost == 0) Disable(night);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        LeaveHand(Id.CalledByTheGrave, CardLocation.Grave);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        MoveFusionCard(rampage, CardLocation.Grave);
        if (test != RevsystemFinish.Unqualified) SetStatus(rampage, 8);
        if (test == RevsystemFinish.NoRampage) MoveFusionCard(rampage, CardLocation.Removed);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.Grave);
        if (test == RevsystemFinish.NoNachster) MoveFusionCard(nachster, CardLocation.Removed);
        if (test == RevsystemFinish.UsedNachster)
        {
            MoveFusionCard(nachster, CardLocation.MonsterZone, 3);
            BeginLink(nachster, Id.Nachster * 16 + 1);
            duel.CurrentChainInfo.Last().Targets.Add(rampage);
            duel.SolvingChainIndex = 1;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            MoveFusionCard(nachster, CardLocation.Grave);
        }
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Nova));
        infinity.RawOverlays.AddRange(new[] { Id.Nova, Id.ThunderDragonTitan, 90488465 });
        UpdateStats(infinity, 2700 + boost);
        if (test == RevsystemFinish.NoSpace)
        {
            Body(Id.Herz, 0).Position = (int)CardPosition.FaceDownDefence;
            Body(Id.Nachster, 4).Position = (int)CardPosition.FaceDownDefence;
        }
        ClientCard core = LeaveHand(Id.Core, CardLocation.MonsterZone, 1);
        UpdateStats(core, 400 + boost);
        duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = test != RevsystemFinish.NoBattle };
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(core);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        BeginLink(core, Id.Core * 16);
        duel.SolvingChainIndex = 1;
        var offers = new[] { Id.Repair, Id.Realm, Id.Realm, Id.Realm, Id.Emergency, Id.Emergency, Id.Emergency, Id.Rev }
            .Where(id => id != Id.Rev || test != RevsystemFinish.NoRev).Select(id => Make(id, CardLocation.Deck)).ToArray();
        bool reverse = test == RevsystemFinish.Reversed;
        if (reverse) Array.Reverse(offers);
        bool finish = test == RevsystemFinish.Native || reverse || test == RevsystemFinish.Exact
            || test == RevsystemFinish.NeedOneMore || test == RevsystemFinish.Interrupted;
        ClientCard picked = ai.OnSelectCard(offers, 1, 1, HintMsg.AddToHand, false).Single();
        Check(offers.Contains(picked) && picked.Id == (finish ? Id.Rev : Id.Realm) && !ai.HaveSelectedCards(),
            (finish ? "Search Revsystem for the Rampage finish for " : "Preserve the Realm search for ") + test);
        if (!finish) return;
        MoveFusionCard(picked, CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, Id.Camellia, Id.Genius, Id.Knuckle, Id.Little, Id.Knight);
        if (reverse) OfferHandEffect(menu, Id.Rev);
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(cyberload);
        menu.ActivableDescs.Add(0);
        if (!reverse) OfferHandEffect(menu, Id.Rev);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == picked && !ai.HaveSelectedCards(),
            "Use the searched Revsystem before Cyberload for " + test);
        MoveFusionCard(picked, CardLocation.SpellZone, 3);
        BeginLink(picked);
        duel.SolvingChainIndex = 1;
        var bodies = reverse ? new[] { nachster, herz } : new[] { herz, nachster };
        Check(ai.OnSelectCard(bodies, 1, 1, HintMsg.SpSummon, false).Single() == nachster && !ai.HaveSelectedCards(),
            "Revive the offered Nachster over Herz for " + test);
        MoveFusionCard(nachster, CardLocation.MonsterZone, 3);
        UpdateStats(nachster, 700);
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(picked, CardLocation.Grave);
        int revive = Id.Nachster * 16 + 1;
        Check(ai.OnSelectEffectYn(nachster, reverse ? revive : -1), "Accept Nachster's revival for " + test);
        BeginLink(nachster, revive);
        var targets = reverse ? new[] { rampage, luminous } : new[] { luminous, rampage };
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == rampage && !ai.HaveSelectedCards(),
            "Revive the properly summoned Rampage over Luminous for " + test);
        duel.CurrentChainInfo.Last().Targets.Add(rampage);
        bool lost = test == RevsystemFinish.Interrupted;
        if (lost) MoveFusionCard(rampage, CardLocation.Removed);
        duel.SolvingChainIndex = 1;
        if (!lost) MoveFusionCard(rampage, CardLocation.MonsterZone, 0);
        ai.OnChainSolved(1);
        FinishChain();
        Check(bot.GetMonsterCount() == (lost ? 3 : 4) && bot.Graveyard.Contains(luminous)
            && bot.Hand.Single().Id == Id.AshBlossomJoyousSpring && !ai.HaveSelectedCards(),
            "Keep Ash and leave Luminous in grave after the revival for " + test);
    }

    private enum DragonFinish
    {
        Native, Reversed, AlreadyLethal, NeedOneMore, OutOfReach, NoDragon, NoNormal, UnknownHand, LostInfinity, Interrupted
    }

    private static void DragonFromCore(DragonFinish test)
    {
        // With Night active and Titan attached, two Nachsters can deal 3900 through I:P.
        // Using the recovered Nachster as the normal summon leaves room for 5800 with Dragon.
        Start(4, Id.Nachster, Id.AshBlossomJoyousSpring, Id.Core, Id.Night, Id.Cyberload, Id.Luminous);
        bot.LifePoints = 3000;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = test == DragonFinish.AlreadyLethal ? 3900 : test == DragonFinish.NeedOneMore ? 3901
            : test == DragonFinish.OutOfReach ? 5801 : 5800;
        if (test == DragonFinish.UnknownHand)
            duel.AddCard(CardLocation.Hand, 0, 1, -1, (int)CardPosition.FaceDownDefence);
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 65741786, 1, 6, (int)CardPosition.FaceUpAttack);
        UpdateStats(enemy.MonsterZone[2], 2700);
        UpdateStats(enemy.MonsterZone[6], 300);
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        MoveFusionCard(rampage, CardLocation.Grave);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, CardLocation.Grave);
        SetStatus(infinity, 8);
        MoveFusionCard(nova, CardLocation.Grave);
        ClientCard nachster = bot.Hand.Single(c => c.Id == Id.Nachster);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        if (test != DragonFinish.NoNormal) menu.SummonableCards.Add(nachster);
        menu.ActivableCards.Add(core);
        menu.ActivableIndexes.Add(0);
        menu.ActivableDescs.Add(Id.Core * 16 + 1);
        OfferHandEffect(menu, Id.Nachster, Id.Nachster * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == core && !ai.HaveSelectedCards(),
            "Use the retained grave Core before spending Nachster for " + test);
        BeginLink(core, Id.Core * 16 + 1);
        BanishCore(core);
        if (test == DragonFinish.LostInfinity) MoveFusionCard(infinity, CardLocation.Removed);
        duel.SolvingChainIndex = 1;
        var offers = new[] { Id.Herz, Id.Nachster, Id.Core, Id.Core, Id.Dragon, Id.Dragon, 66664204 }
            .Where(id => id != Id.Dragon || test != DragonFinish.NoDragon)
            .Select(id => Make(id, CardLocation.Deck)).ToArray();
        if (test == DragonFinish.Reversed) Array.Reverse(offers);
        bool finish = test == DragonFinish.Native || test == DragonFinish.Reversed
            || test == DragonFinish.NeedOneMore || test == DragonFinish.Interrupted;
        ClientCard picked = ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
        Check(offers.Contains(picked) && picked.Id == (finish ? Id.Dragon : Id.Nachster)
            && picked != nachster && bot.Hand.Contains(nachster) && bot.Banished.Contains(core) && !ai.HaveSelectedCards(),
            (finish ? "Summon Cyber Dragon over a second Nachster for " : "Keep the deck Nachster for ") + test);
        if (!finish || test == DragonFinish.NeedOneMore) return;
        MoveFusionCard(picked, CardLocation.MonsterZone, 2);
        UpdateStats(picked, 2600);
        ai.OnChainSolved(1);
        FinishChain();

        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        ClientCard ash = bot.Hand.Single(c => c.Id == Id.AshBlossomJoyousSpring);
        menu.SummonableCards.Add(ash);
        nachster.ActionIndex[(int)Action.Summon] = 1;
        menu.SummonableCards.Add(nachster);
        OfferHandEffect(menu, Id.Nachster, Id.Nachster * 16);
        menu.ActivableCards.Add(cyberload);
        menu.ActivableIndexes.Add(1);
        menu.ActivableDescs.Add(0);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == nachster && !ai.HaveSelectedCards(),
            "Normal summon the recovered Nachster and retain Ash for " + test);
        MoveFusionCard(nachster, CardLocation.MonsterZone, 1);
        UpdateStats(nachster, 700);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(nachster);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        Check(ai.OnSelectEffectYn(nachster, -1), "Accept the recovered Nachster's revival for " + test);
        BeginLink(nachster, Id.Nachster * 16 + 1);
        var targets = new[] { nova, infinity, luminous, rampage };
        if (test == DragonFinish.Reversed) Array.Reverse(targets);
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == infinity && !ai.HaveSelectedCards(),
            "Target Infinity over Luminous after the Dragon summon for " + test);
        if (test != DragonFinish.Interrupted) return;
        duel.CurrentChainInfo.Last().Targets.Add(infinity);
        MoveFusionCard(infinity, CardLocation.Removed);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, Id.Camellia, Id.Genius, Id.Knuckle, Id.Knight);
        menu.ActivableCards.Add(cyberload);
        menu.ActivableIndexes.Add(0);
        menu.ActivableDescs.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase && !ai.HaveSelectedCards()
            && bot.Graveyard.Contains(luminous) && bot.GetMonsterCount() == 2 && bot.Hand.Single() == ash,
            "Do not replace a lost Infinity target or spend Ash on a failed revival");
    }

    private enum ColossusRevival
    {
        Native, Reversed, NoWurm, Unprotected, Expired, MissingInfinity, Unqualified, Defense, Disabled, LiveDark,
        DefendingNachster, MissingRampage, StrongRampage, NoBattle, Called, SkillDrain, Interrupted, LostNachster, TurnedNachster
    }

    private static void NachsterAgainstColossus(ColossusRevival test)
    {
        // YT01D 210 and MDM9ED 215. The Luminous Fusion precedes the normal summon.
        Start(3, Id.EffectVeiler, Id.Realm, Id.CalledByTheGrave, Id.Chimera, Id.Wurm, Id.Luminous, Id.Core, Id.Nachster);
        bot.LifePoints = 5800;
        var enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2,
            (int)(test == ColossusRevival.Defense ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack));
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus);
        bool direct = test == ColossusRevival.Unprotected || test == ColossusRevival.Expired;
        if (test != ColossusRevival.Unprotected)
        {
            ProtectThunder(colossus);
            // S:P removed Dragonlord until the End Phase, but its protection resolved.
            ClientCard lord = enemy.MonsterZone[1];
            duel.RemoveCard(CardLocation.MonsterZone, lord, 1, 1);
            duel.AddCard(CardLocation.Removed, lord, 1, -1, lord.Position, lord.RawId);
            ai.OnMove(lord, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Removed);
            if (test == ColossusRevival.Expired)
            {
                duel.Turn += 2;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        duel.AddCard(CardLocation.MonsterZone, 56713174, 1, 1, (int)CardPosition.FaceUpDefence);
        ClientCard dark = enemy.MonsterZone[1];
        UpdateStats(dark);
        if (test != ColossusRevival.LiveDark) Disable(dark);
        if (test == ColossusRevival.Disabled) Disable(colossus);
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 3);
        if (test == ColossusRevival.Called)
        {
            // Called removed a different, opposing Infinity. Our own copy is still in the graveyard.
            duel.AddCard(CardLocation.Grave, Id.Infinity, 1, -1, (int)CardPosition.FaceUpAttack);
            ClientCard other = enemy.Graveyard.Last();
            BeginLink(called);
            duel.CurrentChainInfo.Last().Targets.Add(other);
            duel.SolvingChainIndex = 1;
            duel.RemoveCard(CardLocation.Grave, other, 1, other.Sequence);
            duel.AddCard(CardLocation.Removed, other, 1, -1, other.Position, other.RawId);
            ai.OnMove(other, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
            ai.OnChainSolved(1);
            FinishChain();
            MoveFusionCard(called, CardLocation.Grave);
        }
        else called.Position = (int)CardPosition.FaceDownDefence;
        ClientCard spent = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        foreach (ClientCard card in new[] { spent, nova, infinity })
        {
            MoveFusionCard(card, CardLocation.Grave);
            SetStatus(card, 8); // STATUS_PROC_COMPLETE
        }
        if (test == ColossusRevival.Unqualified) SetStatus(infinity, 0);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.Grave);
        ClientCard wurm = LeaveHand(Id.Wurm, test == ColossusRevival.NoWurm ? CardLocation.Removed : CardLocation.Grave);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
        ClientCard rampage = bot.ExtraDeck.Single(c => c.Id == Id.Rampage);
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.Core, CardLocation.Grave);
        MoveFusionCard(luminous, CardLocation.Grave);
        MoveFusionCard(rampage, CardLocation.MonsterZone, 2);
        ai.OnChainSolved(1);
        FinishChain();
        if (test == ColossusRevival.MissingRampage) MoveFusionCard(rampage, CardLocation.Removed);
        if (test == ColossusRevival.StrongRampage) UpdateStats(rampage, 2700);
        duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = test != ColossusRevival.NoBattle };
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1);
        if (test == ColossusRevival.DefendingNachster) nachster.Position = (int)CardPosition.FaceUpDefence;
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(nachster);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        if (test == ColossusRevival.SkillDrain)
        {
            duel.AddCard(CardLocation.SpellZone, 82732705, 1, 0, (int)CardPosition.FaceUpAttack);
            Disable(nachster);
            Check(!ai.OnSelectEffectYn(nachster, -1) && !ai.HaveSelectedCards(), "Decline disabled Nachster under Skill Drain");
            return;
        }

        bool reverse = test == ColossusRevival.Reversed;
        int desc = Id.Nachster * 16 + 1;
        Check(ai.OnSelectEffectYn(nachster, reverse ? desc : -1), "Accept Nachster after Luminous for " + test);
        BeginLink(nachster, desc);
        var choices = new[] { luminous, nova, wurm, infinity, spent, chimera }.ToList();
        if (reverse) choices.Reverse();
        if (test == ColossusRevival.NoWurm) choices.Remove(wurm);
        if (test == ColossusRevival.MissingInfinity || test == ColossusRevival.Unqualified) choices.Remove(infinity);
        bool attach = direct || test == ColossusRevival.Native || reverse || test == ColossusRevival.NoWurm
            || test == ColossusRevival.Interrupted || test == ColossusRevival.LostNachster || test == ColossusRevival.TurnedNachster;
        Check(ai.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == (attach ? infinity : spent)
            && !ai.HaveSelectedCards(), (attach ? "Revive Infinity over a second Rampage against Colossus for "
                : "Keep the spent Rampage as Nachster's target for ") + test);
        if (!attach) return;

        duel.CurrentChainInfo.Last().Targets.Add(infinity);
        bool lost = test == ColossusRevival.Interrupted;
        if (lost) MoveFusionCard(infinity, CardLocation.Removed);
        duel.SolvingChainIndex = 1;
        if (!lost) MoveFusionCard(infinity, CardLocation.MonsterZone, 3);
        ai.OnChainSolved(1);
        FinishChain();
        if (lost)
        {
            Check(bot.Graveyard.Contains(spent) && bot.GetMonsterCount() == 2 && !ai.HaveSelectedCards(),
                "Do not replace an interrupted Infinity target with the other Rampage");
            return;
        }
        var menu = duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
        menu.ActivableCards.Add(infinity);
        menu.ActivableIndexes.Add(0);
        menu.ActivableDescs.Add(0);
        if (direct)
        {
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Infinity on unprotected Colossus for " + test);
            BeginLink(infinity);
            Check(ai.OnSelectCard(new[] { nachster, rampage, colossus }, 1, 1, HintMsg.XyzMaterial, false).Single() == colossus
                && !ai.HaveSelectedCards(), "Take the offered Colossus before battle for " + test);
            FinishChain();
            return;
        }

        // YT01D 215, 218 and 225. No material yet to answer Dragondark in the graveyard.
        Check(infinity.OverlayCount == 0 && ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
            "Keep both attackers while Colossus is protected for " + test);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        AttackOffer(new[] { nachster, rampage, infinity }, reverse ? new[] { colossus, dark } : new[] { dark, colossus },
            dark, "Attack the disabled defending Dragondark for " + test);
        duel.RemoveCard(CardLocation.MonsterZone, dark, 1, 1);
        duel.AddCard(CardLocation.Grave, dark, 1, -1, (int)CardPosition.FaceUpAttack, dark.RawId);
        ai.OnMove(dark, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        BeginLink(dark, dark.Id * 16 + 1);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        if (test == ColossusRevival.LostNachster) MoveFusionCard(nachster, CardLocation.Grave);
        if (test == ColossusRevival.TurnedNachster) nachster.Position = (int)CardPosition.FaceUpDefence;
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        menu.ActivableCards.Add(infinity);
        menu.ActivableIndexes.Add(0);
        menu.ActivableDescs.Add(0);
        if (test == ColossusRevival.LostNachster || test == ColossusRevival.TurnedNachster)
        {
            Check(ai.OnSelectIdleCmd(menu).Action == Action.ToEndPhase && !ai.HaveSelectedCards(),
                "Do not attach Rampage instead of an unavailable Nachster for " + test);
            return;
        }
        // 229 and 230. Only Nachster and Rampage are offered. The protected Colossus is absent.
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use the empty Infinity after battle for " + test);
        BeginLink(infinity);
        var targets = reverse ? new[] { rampage, nachster } : new[] { nachster, rampage };
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.XyzMaterial, false).Single() == nachster && !ai.HaveSelectedCards(),
            "Attach Nachster instead of Rampage for " + test);
        duel.CurrentChainInfo.Last().Targets.Add(nachster);
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.MonsterZone, nachster, 0, 1);
        infinity.RawOverlays.Add(nachster.RawId);
        UpdateStats(infinity, 2300);
        ai.OnChainSolved(1);
        FinishChain();
        if (test != ColossusRevival.Native) return;

        // 237 and 238. Dragonlord and S:P return. Pay the single material for the negate.
        duel.Phase = DuelPhase.End;
        ai.OnNewPhase();
        ClientCard returned = enemy.Banished.Single(c => c.Id == Id.ThunderDragonlord);
        duel.RemoveCard(CardLocation.Removed, returned, 1, returned.Sequence);
        duel.AddCard(CardLocation.MonsterZone, returned, 1, 1, (int)CardPosition.FaceUpAttack, returned.RawId);
        ai.OnMove(returned, 1, (int)CardLocation.Removed, 1, (int)CardLocation.MonsterZone);
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Little), CardLocation.MonsterZone, 1);
        BeginLink(returned, Id.ThunderDragonlord * 16);
        Check(ai.OnSelectChain(new[] { infinity }, new[] { 0 }, new bool[1], 0) == 0,
            "Negate the returning Dragonlord with Infinity");
        BeginLink(infinity);
        ClientCard cost = Make(nachster.RawId, CardLocation.Overlay);
        Check(ai.OnSelectCard(new[] { cost }, 1, 1, HintMsg.RemoveXyz, false).Single() == cost
            && infinity.RawOverlays.Remove(cost.RawId) && infinity.OverlayCount == 0 && !ai.HaveSelectedCards(),
            "Detach the single offered Nachster");
        FinishChain();
    }

    private enum TitanRevival
    {
        Native, Reversed, MissingInfinity, Defense, DisabledNight, Protected, Expired
    }

    private static void NachsterAgainstTitan(TitanRevival test)
    {
        Start(4, Id.AshBlossomJoyousSpring, Id.Night, Id.Luminous, Id.Cyberload);
        bot.LifePoints = 3600;
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        MoveFusionCard(rampage, CardLocation.Grave);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.Grave);
        MoveFusionCard(infinity, CardLocation.Grave);
        MoveFusionCard(nova, CardLocation.Grave);
        duel.AddCard(CardLocation.MonsterZone, 41685633, 1, 2,
            (int)(test == TitanRevival.Defense ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack));
        duel.AddCard(CardLocation.MonsterZone, 38342335, 1, 6, (int)CardPosition.FaceUpAttack);
        ClientCard titan = duel.Fields[1].MonsterZone[2];
        ClientCard unicorn = duel.Fields[1].MonsterZone[6];
        UpdateStats(titan);
        if (test == TitanRevival.Protected || test == TitanRevival.Expired)
        {
            ProtectThunder(titan);
            if (test == TitanRevival.Expired)
            {
                duel.Turn += 2;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        bool disabled = test == TitanRevival.DisabledNight;
        if (disabled) Disable(night);
        foreach (ClientCard card in duel.Fields[1].GetMonsters())
            UpdateStats(card, card.Data.Attack - (disabled ? 0 : 500));
        ClientCard nachster = Body(Id.Nachster, 2);
        UpdateStats(nachster, disabled ? 200 : 700);
        int desc = Id.Nachster * 16 + 1;
        // The native yes/no prompt uses -1 before Nachster's actual chain description arrives.
        Check(ai.OnSelectEffectYn(nachster, test == TitanRevival.Reversed ? desc : -1),
            "Accept Nachster's revival against Titan for " + test);
        BeginLink(nachster, desc);
        var choices = new[] { nova, infinity, luminous, rampage };
        if (test == TitanRevival.Reversed) Array.Reverse(choices);
        if (test == TitanRevival.MissingInfinity) choices = new[] { nova, rampage, luminous };
        bool attach = test == TitanRevival.Native || test == TitanRevival.Reversed || test == TitanRevival.Expired;
        Check(ai.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == (attach ? infinity : luminous)
            && !ai.HaveSelectedCards(), (attach ? "Revive Infinity over Luminous to attach Titan for "
                : "Keep Luminous as Nachster's revival for ") + test);
        if (!attach) return;
        duel.CurrentChainInfo.Last().Targets.Add(infinity);
        duel.SolvingChainIndex = 1;
        MoveFusionCard(infinity, CardLocation.MonsterZone, 1);
        UpdateStats(infinity, 2600);
        ai.OnChainSolved(1);
        FinishChain();
        var menu = duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
        menu.ActivableCards.Add(infinity);
        menu.ActivableIndexes.Add(0);
        menu.ActivableDescs.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Activate the revived Infinity for " + test);
        BeginLink(infinity);
        var targets = new[] { nachster, titan, unicorn };
        if (test == TitanRevival.Reversed) targets = new[] { titan, unicorn, nachster };
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.XyzMaterial, false).Single() == titan
            && !ai.HaveSelectedCards(), "Attach Titan ahead of Unicorn and Nachster for " + test);
        FinishChain();
    }

    private static void BondRampageMaterials(bool attacker, int sets)
    {
        Start(2, Id.Bond, Id.Luminous, Id.Luminous, Id.Wurm, Id.Night, attacker ? Id.AshBlossomJoyousSpring : Id.Core);
        for (int i = 0; i < sets; ++i)
            duel.AddCard(CardLocation.SpellZone, 0, 1, i, (int)CardPosition.FaceDownDefence);
        ClientCard chimera = Body(Id.Chimera, 0);
        LeaveHand(Id.Night, CardLocation.Grave);
        BeginLink(chimera, Id.Chimera * 16);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.Grave);
        ClientCard light = LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard spare = LeaveHand(Id.Luminous, attacker ? CardLocation.MonsterZone : CardLocation.Grave, 1);
        var pool = attacker ? new[] { spare, wurm, light }
            : new[] { wurm, light, LeaveHand(Id.Core, CardLocation.Grave), spare };
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferHandEffect(menu, Id.Bond);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Power Bond after Chimera resolves");
        BeginLink(LeaveHand(Id.Bond, CardLocation.SpellZone, 1));
        duel.SolvingChainIndex = 1;
        var fusions = bot.ExtraDeck.Where(c => c.IsCode(Id.Rampage, Id.Dawn, Id.Eternity)).ToArray();
        Check(ai.OnSelectCard(fusions, 1, 1, HintMsg.SpSummon, false).Single().Id == Id.Rampage,
            "Choose Rampage for Power Bond before selecting materials");
        // Unlike the Luminous ignition, Power Bond starts with no fixed material.
        var remaining = pool.ToList();
        for (int i = 0; i < 2; ++i)
        {
            ClientCard pick = ai.OnSelectCard(remaining, 1, 1, HintMsg.FusionMaterial, false).Single();
            Check(remaining.Remove(pick) && pick.Location == CardLocation.Grave,
                "Use a distinct offered graveyard card for required material " + (i + 1));
        }
        if (attacker)
            Check(remaining.Single() == spare, "Keep the attacking Luminous by using the graveyard Luminous and Wurm");
        if (sets == 3)
        {
            ClientCard third = ai.OnSelectCard(remaining, 0, 1, HintMsg.FusionMaterial, true).Single();
            Check(remaining.Remove(third), "Use a third Power Bond material to clear a third opposing set");
        }
        Check(ai.OnSelectCard(remaining, 0, 1, HintMsg.FusionMaterial, true).Count == 0 && !ai.HaveSelectedCards(),
            "Finish Power Bond without spending further materials against " + sets + " opposing sets");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum BondEquip
    {
        Native, Emergency, Reversed, NoKnight, NoAlternative, StoppedChimera, Core, NoBond, NoNova, Negated
    }

    private static void RegulusBeforeBond(BondEquip test)
    {
        // YT01D 62 and MDM9ED 67. Preserve both grave Dragons after losing Core to Druiswurm.
        var cards = new[] { Id.Realm, Id.CalledByTheGrave, Id.Regulus, Id.Bond, Id.EffectVeiler, Id.InfiniteImpermanence,
            Id.AshBlossomJoyousSpring, Id.Chimera, Id.Wurm, Id.Herz, Id.Dragon, Id.Core, Id.Night }.ToList();
        if (test == BondEquip.Emergency) cards.Add(Id.Emergency);
        Start(1, cards.ToArray());
        if (test == BondEquip.Emergency) LeaveHand(Id.Emergency, CardLocation.Grave);
        LeaveHand(Id.Core, test == BondEquip.Core ? CardLocation.Grave : CardLocation.Removed);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.MonsterZone, 0);
        BeginLink(chimera, Id.Chimera * 16);
        ClientCard night = LeaveHand(Id.Night, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        if (test == BondEquip.StoppedChimera) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(night, CardLocation.Removed);
        MoveFusionCard(chimera, CardLocation.Grave);
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(knight, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Little), CardLocation.MonsterZone, 6);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.MonsterZone, 1);
        if (test == BondEquip.NoNova) MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Nova), CardLocation.Removed);
        if (test == BondEquip.NoBond) LeaveHand(Id.Bond, CardLocation.Grave);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Camellia);
        if (test != BondEquip.NoBond) OfferHandEffect(menu, Id.Bond);
        OfferHandEffect(menu, Id.Regulus, Id.Regulus * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard regulus = bot.Hand.Single(c => c.Id == Id.Regulus);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == regulus, "Activate Regulus first for " + test);
        BeginLink(regulus, Id.Regulus * 16);
        var targets = new[] { dragon, herz, knight, chimera }.ToList();
        if (test == BondEquip.Reversed) targets.Reverse();
        if (test == BondEquip.NoKnight || test == BondEquip.NoAlternative) targets.Remove(knight);
        if (test == BondEquip.NoAlternative) targets.Remove(chimera);
        ClientCard expected = test == BondEquip.Native || test == BondEquip.Emergency || test == BondEquip.Reversed
            || test == BondEquip.Negated ? knight : test == BondEquip.NoKnight ? chimera : herz;
        ClientCard chosen = ai.OnSelectCard(targets, 1, 1, HintMsg.Equip, false).Single();
        Check(chosen == expected && !ai.HaveSelectedCards(), "Equip " + expected.Name + " before Power Bond for " + test);
        if (expected == herz) return;
        duel.CurrentChainInfo.Single().Targets.Add(chosen);
        duel.SolvingChainIndex = 1;
        if (test == BondEquip.Negated) duel.NegatedChainIndexList.Add(1);
        else
        {
            MoveFusionCard(regulus, CardLocation.MonsterZone, 2);
            MoveFusionCard(chosen, CardLocation.SpellZone, 2);
            chosen.SetEquipTarget(regulus);
        }
        ai.OnChainSolved(1);
        FinishChain();
        Check(!ai.HaveSelectedCards() && bot.Graveyard.Contains(herz) && bot.Graveyard.Contains(dragon),
            "Leave both grave materials after Regulus for " + test);
        if (test == BondEquip.Negated) return;
        BeginLink(LeaveHand(Id.Bond, CardLocation.SpellZone, 1));
        duel.SolvingChainIndex = 1;
        var extra = bot.ExtraDeck.Where(c => c.IsCode(Id.Rampage, Id.Eternity)).ToList();
        Check(ai.OnSelectCard(extra, 1, 1, HintMsg.SpSummon, false).Single().Id == Id.Rampage
            && ai.OnSelectCard(new[] { wurm, dragon, herz }, 1, 1, HintMsg.FusionMaterial, false).Single() == dragon
            && ai.OnSelectCard(new[] { wurm, herz }, 1, 1, HintMsg.FusionMaterial, false).Single() == herz
            && ai.OnSelectCard(new[] { wurm }, 0, 1, HintMsg.FusionMaterial, true).Count == 0,
            "Keep Wurm for Nova after equipping " + chosen.Name + " for " + test);
        FinishChain();
    }

    private enum BondWurm
    {
        Native, Reversed, OnlyWurm, Hand, NoNova, WrongLevel, NoSelection, Negated, OtherTurn, Core
    }

    private static void LeaveWurmForNova(BondWurm test)
    {
        // YT02D 99–102. Druiswurm took Core. Chimera makes Dragon and Herz available in the GY.
        Start(test == BondWurm.OtherTurn ? 3 : 1, Id.Wurm, Id.Herz, Id.Dragon, Id.Bond, Id.Chimera, Id.Core, Id.Night,
            Id.Convex, Id.Switchyard, Id.Traveler, Id.CalledByTheGrave, Id.InfiniteImpermanence, Id.Realm, Id.Regulus,
            Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.MonsterZone, 0);
        BeginLink(chimera, Id.Chimera * 16);
        ClientCard night = LeaveHand(Id.Night, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(chimera, CardLocation.Grave);
        MoveFusionCard(night, CardLocation.Removed);
        ClientCard core = LeaveHand(Id.Core, test == BondWurm.Core ? CardLocation.Grave : CardLocation.Removed);
        ClientCard herz = test == BondWurm.Hand ? bot.Hand.Single(c => c.Id == Id.Herz) : LeaveHand(Id.Herz, CardLocation.Grave);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.MonsterZone, 1);
        if (test == BondWurm.WrongLevel) UpdateStats(wurm, null, 4);
        LeaveHand(Id.Convex, CardLocation.Grave);
        LeaveHand(Id.AshBlossomJoyousSpring, CardLocation.Grave);
        LeaveHand(Id.Switchyard, CardLocation.SpellZone, 5);
        bot.Hand.Remove(bot.Hand.Single(c => c.Id == Id.Traveler));
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Gustav));
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Rocket), CardLocation.MonsterZone, 2);
        bot.MonsterZone[2].RawOverlays.AddRange(new[] { Id.Traveler, Id.Gustav });
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Knight), CardLocation.MonsterZone, 4);
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Genius), CardLocation.MonsterZone, 6);
        if (test == BondWurm.NoNova) MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Nova), CardLocation.Grave);
        duel.Fields[1].LifePoints = 6000;
        duel.AddCard(CardLocation.MonsterZone, 6637331, 1, 2, (int)CardPosition.FaceUpAttack);
        BeginLink(LeaveHand(Id.Bond, CardLocation.SpellZone, 2));
        duel.SolvingChainIndex = 1;
        bool reverse = test == BondWurm.Reversed;
        var fusions = bot.ExtraDeck.Where(c => c.IsCode(Id.Rampage, Id.Dawn, Id.Eternity)).ToList();
        if (!reverse) fusions.Reverse();
        if (test != BondWurm.NoSelection)
            Check(ai.OnSelectCard(fusions, 1, 1, HintMsg.SpSummon, false).Single() == fusions.First(c => c.Id == Id.Rampage),
                "Select the offered Rampage from Power Bond for " + test);
        var pair = reverse ? new[] { herz, wurm } : new[] { wurm, herz };
        if (test == BondWurm.OnlyWurm)
        {
            Check(ai.OnSelectCard(new[] { wurm }, 1, 1, HintMsg.FusionMaterial, false).Single() == wurm,
                "Use Wurm when it is the sole required offer");
            return;
        }
        if (test == BondWurm.Negated) duel.NegatedChainIndexList.Add(1);
        if (test != BondWurm.Native && !reverse && test != BondWurm.Core)
        {
            Check(ai.Executor.OnSelectCard(pair, 1, 1, HintMsg.FusionMaterial, false) == null && !ai.HaveSelectedCards(),
                "Leave the material choice to the existing fallback for " + test);
            return;
        }
        ClientCard first = test == BondWurm.Core ? core : dragon;
        ClientCard second = test == BondWurm.Core ? dragon : herz;
        var pool = new[] { wurm, dragon, herz }.ToList();
        if (test == BondWurm.Core) pool.Add(core);
        if (reverse) pool.Reverse();
        Check(ai.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single() == first && pool.Remove(first),
            "Keep Core and Dragon ahead of Herz for " + test);
        Check(ai.OnSelectCard(pool, 1, 1, HintMsg.FusionMaterial, false).Single() == second && pool.Remove(second),
            "Use the offered grave material instead of field Wurm for " + test);
        Check(ai.OnSelectCard(pool, 0, 1, HintMsg.FusionMaterial, true).Count == 0 && !ai.HaveSelectedCards(),
            "End the optional materials before Wurm for " + test);
        MoveFusionCard(first, CardLocation.Removed);
        MoveFusionCard(second, CardLocation.Removed);
        ClientCard rampage = fusions.First(c => c.Id == Id.Rampage);
        MoveFusionCard(rampage, CardLocation.MonsterZone, 0);
        ai.OnChainSolved(1);
        FinishChain();
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        OfferExtra(menu, Id.Nova);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon
            && ai.OnSelectCard(new[] { rampage, wurm }, 2, 2, HintMsg.XyzMaterial, true).Distinct().Count() == 2,
            "Use both level five Machines for the subsequent Nova offer for " + test);
        ai.CleanSelectMaterials();
    }

    private static void CoreUnderWinda(bool present, bool disabled)
    {
        Start(4, Id.Core, Id.Dragon, Id.InfiniteImpermanence, Id.EffectVeiler);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard winda = null;
        if (present)
        {
            duel.AddCard(CardLocation.MonsterZone, 94977269, 1, 1, (int)CardPosition.FaceUpAttack); // El Shaddoll Winda
            winda = duel.Fields[1].MonsterZone[1];
            UpdateStats(winda);
            if (disabled) Disable(winda);
        }
        bool limited = present && !disabled;
        ClientCard summoned = ResolveCore(limited ? Id.Luminous : Id.Nachster,
            limited ? "Use Core's one allowed summon for Luminous against Winda"
                : present ? "A disabled Winda leaves Nachster's revival live" : "Choose Nachster without a summon limit",
            Id.Herz, Id.Nachster, Id.Luminous, Id.Dragon, Id.Core);
        Check(bot.Graveyard.Contains(dragon) && bot.Banished.Single().Id == Id.Core,
            "Core's cost leaves the 2100 ATK Dragon in the graveyard");
        if (!limited)
        {
            Check(ai.OnSelectEffectYn(summoned, Id.Nachster * 16 + 1)
                && ai.OnSelectCard(new[] { dragon }, 1, 1, HintMsg.SpSummon, false).Single() == dragon
                && !ai.HaveSelectedCards(), "Target Dragon for the unrestricted follow-up summon");
            return;
        }
        int disable = Id.Luminous * 16;
        Check(ai.OnSelectEffectYn(summoned, disable), "Use Luminous's disable trigger after Core consumes the summon allowance");
        BeginLink(summoned, disable);
        Check(ai.OnSelectCard(new[] { winda }, 1, 1, HintMsg.Disable, false).Single() == winda
            && !ai.HaveSelectedCards(), "Target the sole active Winda without requiring another Special Summon");
        duel.SolvingChainIndex = 1;
        Disable(winda);
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void WindaBeforeFusion(bool partner, bool fusion, bool reverse)
    {
        Start(4, Id.Core, Id.Dragon, partner ? Id.Herz : Id.InfiniteImpermanence, Id.EffectVeiler);
        LeaveHand(Id.Dragon, CardLocation.Grave);
        if (!fusion)
            foreach (ClientCard card in bot.ExtraDeck.Where(c => c.IsCode(Id.Dawn, Id.Rampage)).ToArray())
                bot.ExtraDeck.Remove(card);
        duel.AddCard(CardLocation.MonsterZone, 94977269, 1, 1, (int)CardPosition.FaceUpAttack); // El Shaddoll Winda
        duel.AddCard(CardLocation.MonsterZone, 83104731, 1, 2, (int)CardPosition.FaceUpAttack); // Ancient Gear Golem
        ClientCard winda = duel.Fields[1].MonsterZone[1];
        ClientCard golem = duel.Fields[1].MonsterZone[2];
        UpdateStats(winda);
        UpdateStats(golem);
        ClientCard luminous = ResolveCore(Id.Luminous, "Summon Luminous with Winda and Ancient Gear Golem present",
            Id.Herz, Id.Nachster, Id.Luminous, Id.Dragon, Id.Core);
        int disable = Id.Luminous * 16;
        Check(ai.OnSelectEffectYn(luminous, disable), "Use Luminous's trigger after Core consumes the allowed summon");
        BeginLink(luminous, disable);
        var offers = reverse ? new[] { winda, golem } : new[] { golem, winda };
        ClientCard chosen = ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single();
        bool live = partner && fusion;
        Check(chosen == (live ? winda : golem) && !ai.HaveSelectedCards(),
            live ? "Disable Winda over the 3000 ATK Golem to enable a Fusion with Herz"
                : partner ? "Keep Golem priority without an available two-material Fusion"
                : "Keep Golem priority without a Fusion partner");
        duel.SolvingChainIndex = 1;
        Disable(chosen);
        ai.OnChainSolved(1);
        FinishChain();
        if (!live) return;

        Check(OfferLuminous(luminous) == Action.Activate, "Activate the newly available Luminous Fusion");
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        ClientCard herz = bot.Hand.Single(c => c.Id == Id.Herz);
        Check(ai.OnSelectCard(new[] { rampage, dawn }, 1, 1, HintMsg.SpSummon, false).Single() == dawn
            && ai.OnSelectCard(new[] { luminous }, 1, 1, HintMsg.FusionMaterial, false).Single() == luminous
            && ai.OnSelectCard(new[] { herz }, 1, 1, HintMsg.FusionMaterial, false).Single() == herz,
            "Choose Dawn with Luminous and the offered Herz after Winda is disabled");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void WindaBeforeWurm(bool fromHand, bool macro)
    {
        // Turn eight, end-two 02. Core uses the summon allowance and neither
        // Power Bond, Veiler nor Ash can partner Luminous for its Fusion.
        Start(8, Id.Core, Id.Dragon, Id.Realm, Id.Night, Id.Wurm, Id.Bond, Id.EffectVeiler, Id.Bond, Id.AshBlossomJoyousSpring);
        LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard realm = LeaveHand(Id.Realm, CardLocation.Grave);
        ClientCard night = LeaveHand(Id.Night, CardLocation.Grave);
        ClientCard wurm = fromHand ? bot.Hand.Single(c => c.Id == Id.Wurm) : LeaveHand(Id.Wurm, CardLocation.Grave);
        duel.AddCard(CardLocation.MonsterZone, 20366274, 1, 1, (int)CardPosition.FaceUpAttack); // El Shaddoll Construct
        duel.AddCard(CardLocation.MonsterZone, 94977269, 1, 2, (int)CardPosition.FaceUpAttack); // El Shaddoll Winda
        ClientCard construct = duel.Fields[1].MonsterZone[1];
        ClientCard winda = duel.Fields[1].MonsterZone[2];
        UpdateStats(construct);
        UpdateStats(winda);
        if (macro)
            duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack); // Macro Cosmos
        ClientCard luminous = ResolveCore(Id.Luminous, "Recover Luminous against Construct and Winda without a Fusion partner",
            Id.Herz, Id.Nachster, Id.Luminous, Id.Dragon, Id.Core);
        int disable = Id.Luminous * 16;
        Check(ai.OnSelectEffectYn(luminous, disable), "Use Luminous's disable trigger without a Fusion partner");
        BeginLink(luminous, disable);
        var offers = fromHand ? new[] { winda, construct } : new[] { construct, winda };
        ClientCard chosen = ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single();
        Check(chosen == (macro ? construct : winda) && !ai.HaveSelectedCards(),
            macro ? "Keep Construct priority when Macro Cosmos prevents Wurm's graveyard payment"
                : "Disable Winda for a live Wurm in " + wurm.Location);
        duel.SolvingChainIndex = 1;
        Disable(chosen);
        ai.OnChainSolved(1);
        FinishChain();
        if (macro) return;

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (ClientCard card in new[] { night, wurm })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableDescs.Add(card == wurm ? Id.Wurm * 16 + 1 : 0);
            menu.ActivableCards.Add(card);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == wurm,
            "Activate Wurm before spending a discard on Clockwork Night");
        ClientCard herz = Make(Id.Herz, CardLocation.Deck);
        Check(ai.OnSelectCard(new[] { Make(Id.Dragon, CardLocation.Deck), herz, Make(Id.Nachster, CardLocation.Deck) },
            1, 1, HintMsg.ToGrave, false).Single() == herz && !ai.HaveSelectedCards(), "Pay for Wurm with the offered deck Herz");
        duel.AddCard(CardLocation.Grave, herz, 0, -1, herz.Position, herz.RawId);
        ai.OnMove(herz, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        BeginLink(wurm, Id.Wurm * 16 + 1);
        duel.SolvingChainIndex = 1;
        CardLocation source = wurm.Location;
        duel.RemoveCard(source, wurm, 0, wurm.Sequence);
        duel.AddCard(CardLocation.MonsterZone, wurm, 0, 1, wurm.Position, wurm.RawId);
        ai.OnMove(wurm, 0, (int)source, 0, (int)CardLocation.MonsterZone);
        Check(ai.OnSelectYesNo(Id.Wurm * 16 + 2)
            && ai.OnSelectCard(new[] { realm }, 1, 1, HintMsg.AddToHand, false).Single() == realm
            && !ai.HaveSelectedCards(), "Recover Realm after Wurm summons alongside Luminous");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum DragonChoice
    {
        Recovery, Reversed, NoWurm, NoCore, Disabled, NoLuminous, SpentDisable, NoFusion
    }

    private static void CoreBeforeDragon(DragonChoice test)
    {
        // Turn eight, end-two 03. The second Dragon is still in hand. Its
        // inherent summon would both consume Winda's allowance and shut off Core.
        var cards = new[] { Id.Dragon, Id.Core, Id.Realm, Id.Night, Id.Chimera, Id.Wurm,
            Id.Bond, Id.Bond, Id.EffectVeiler, Id.Dragon }.ToList();
        if (test == DragonChoice.NoLuminous) cards.AddRange(new[] { Id.Luminous, Id.Luminous });
        if (test == DragonChoice.SpentDisable) cards.Add(Id.Luminous);
        Start(8, cards.ToArray());
        bot.LifePoints = 2000;
        LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, test == DragonChoice.NoCore ? CardLocation.Removed : CardLocation.Grave);
        LeaveHand(Id.Realm, CardLocation.Grave);
        ClientCard night = LeaveHand(Id.Night, CardLocation.Grave);
        LeaveHand(Id.Chimera, CardLocation.Grave);
        ClientCard wurm = LeaveHand(Id.Wurm, test == DragonChoice.NoWurm ? CardLocation.Removed : CardLocation.Grave);
        ClientCard dragon = bot.Hand.Single(c => c.Id == Id.Dragon);
        if (test == DragonChoice.NoLuminous)
        {
            LeaveHand(Id.Luminous, CardLocation.Removed);
            LeaveHand(Id.Luminous, CardLocation.Removed);
        }
        if (test == DragonChoice.SpentDisable)
        {
            ClientCard earlier = LeaveHand(Id.Luminous, CardLocation.MonsterZone);
            BeginLink(earlier, Id.Luminous * 16);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            duel.RemoveCard(CardLocation.MonsterZone, earlier, 0, earlier.Sequence);
            duel.AddCard(CardLocation.Grave, earlier, 0, -1, earlier.Position, earlier.RawId);
            ai.OnMove(earlier, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        if (test == DragonChoice.NoFusion)
            foreach (ClientCard card in bot.ExtraDeck.Where(c => c.IsCode(Id.Dawn, Id.Rampage)).ToArray())
                bot.ExtraDeck.Remove(card);
        duel.AddCard(CardLocation.MonsterZone, 20366274, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 94977269, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard construct = duel.Fields[1].MonsterZone[1];
        ClientCard winda = duel.Fields[1].MonsterZone[2];
        UpdateStats(construct);
        UpdateStats(winda);
        if (test == DragonChoice.Disabled) Disable(winda);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(dragon);
        var activations = test == DragonChoice.Reversed ? new[] { wurm, night, core } : new[] { core, night, wurm };
        foreach (ClientCard card in activations.Where(c => c.Location == CardLocation.Grave))
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableDescs.Add(card == night ? 0 : card.Id * 16 + 1);
            menu.ActivableCards.Add(card);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test != DragonChoice.Recovery && test != DragonChoice.Reversed && test != DragonChoice.NoWurm)
        {
            Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == dragon
                && !ai.HaveSelectedCards(), "Keep Dragon's self-summon with " + test);
            if (test == DragonChoice.SpentDisable)
            {
                duel.Turn += 2;
                ai.OnNewTurn();
                ai.OnNewPhase();
                move = ai.OnSelectIdleCmd(menu);
                Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == core,
                    "Restore the Core route when the second Luminous can disable Winda next turn");
            }
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == core && !ai.HaveSelectedCards(),
            "Activate graveyard Core before Dragon's self-summon with " + test);
        ClientCard luminous = ResolvePaidCore(BanishCore(core), Id.Luminous, "Use Core's summon for Luminous and retain Dragon",
            Id.Nachster, Id.Herz, Id.Core, Id.Luminous);
        int disable = Id.Luminous * 16;
        Check(ai.OnSelectEffectYn(luminous, disable), "Use Luminous's trigger while Dragon is still in hand");
        BeginLink(luminous, disable);
        Check(ai.OnSelectCard(new[] { construct, winda }, 1, 1, HintMsg.Disable, false).Single() == winda
            && bot.Hand.Contains(dragon) && !ai.HaveSelectedCards(), "Lift Winda's limit and keep the Dragon partner");
        duel.SolvingChainIndex = 1;
        Disable(winda);
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        foreach (ClientCard card in new[] { luminous, bot.Hand.First(c => c.Id == Id.Bond), wurm }
            .Where(c => c.Location != CardLocation.Removed))
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(card.Id == Id.Bond ? 0 : card.Id * 16 + 1);
        }
        move = ai.OnSelectIdleCmd(menu);
        if (test != DragonChoice.NoWurm)
        {
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == wurm,
                "After disabling Winda extend with Wurm before committing to a Fusion");
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == luminous,
            "Fuse with the saved Dragon without risking Power Bond at 2000 LP");
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        Check(ai.OnSelectCard(new[] { rampage, dawn }, 1, 1, HintMsg.SpSummon, false).Single() == dawn
            && ai.OnSelectCard(new[] { luminous }, 1, 1, HintMsg.FusionMaterial, false).Single() == luminous
            && ai.OnSelectCard(new[] { dragon }, 1, 1, HintMsg.FusionMaterial, false).Single() == dragon,
            "Make Dawn with Luminous and the offered hand Dragon after disabling Winda");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum LinkuribohBattle
    {
        Tribute, Reversed, MissingTarget, Disabled, DisabledLittle, NoLittle, NoRampage, Lethal
    }

    private static void LittleBeforeRampage(LinkuribohBattle test)
    {
        // end-lock 05, prompts 108-111. A Linkuriboh tribute zeros the
        // declared attacker for the whole turn, including subsequent attacks.
        Start(2);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        ClientField enemy = duel.Fields[1];
        ClientCard rampage = Body(Id.Rampage, 2);
        UpdateStats(rampage, 4200);
        ClientCard little = Body(Id.Little, 6);
        duel.AddCard(CardLocation.MonsterZone, 41685633, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 41999284, 1, 6, (int)CardPosition.FaceUpAttack);
        ClientCard titan = enemy.MonsterZone[1];
        ClientCard colossus = enemy.MonsterZone[2];
        ClientCard link = enemy.MonsterZone[6];
        UpdateStats(titan);
        UpdateStats(colossus, 3100);
        Disable(colossus);
        UpdateStats(link);
        if (test == LinkuribohBattle.Disabled) Disable(link);
        if (test == LinkuribohBattle.DisabledLittle) Disable(little);
        if (test == LinkuribohBattle.Lethal) enemy.LifePoints = 3800;

        BattlePhase battle = duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        ClientCard first = test == LinkuribohBattle.NoRampage ? Body(Id.Dragon, 0) : rampage;
        ClientCard second = test == LinkuribohBattle.NoLittle ? Body(Id.Dragon, 0) : little;
        bool reverse = test == LinkuribohBattle.Reversed;
        foreach (ClientCard card in reverse ? new[] { second, first } : new[] { first, second })
        {
            card.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(card);
        }
        bool leadLittle = reverse || test == LinkuribohBattle.Tribute || test == LinkuribohBattle.MissingTarget;
        BattlePhaseAction attack = ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack
            && battle.AttackableCards[attack.Index] == (leadLittle ? little : first),
            "Choose the offered " + (leadLittle ? "S:P" : first.Name) + " attacker with " + test);
        if (test == LinkuribohBattle.MissingTarget)
        {
            Check(ai.OnSelectCard(new[] { titan, colossus }, 1, 1, HintMsg.AttackTarget, true).Count == 0,
                "Cancel S:P's attack when only the stronger defenders are legal");
            attack = ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == rampage,
                "Use Rampage instead of repeating the canceled S:P attack");
            return;
        }
        var offers = reverse ? new[] { link, colossus, titan } : new[] { titan, colossus, link };
        ClientCard target = ai.OnSelectCard(offers, 1, 1, HintMsg.AttackTarget, true).Single();
        if (!leadLittle)
        {
            Check(offers.Contains(target) && (test != LinkuribohBattle.Lethal || target == link),
                "Keep legal battle targets and the available 3900 damage line with " + test);
            return;
        }
        Check(target == link && !ai.HaveSelectedCards(), "Attack the offered 300 ATK Linkuriboh with S:P");
        if (reverse) return;

        bot.BattlingMonster = little;
        enemy.BattlingMonster = link;
        ai.OnAttack();
        BeginLink(link);
        duel.RemoveCard(CardLocation.MonsterZone, link, 1, link.Sequence);
        duel.AddCard(CardLocation.Grave, link, 1, -1, link.Position, link.RawId);
        ai.OnMove(link, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        int dodge = Id.Little * 16 + 1;
        Check(ai.OnSelectChain(new[] { little }, new[] { dodge }, new[] { false }, 0) == 0,
            "Chain S:P after Linkuriboh tributes itself");
        BeginLink(little, dodge);
        Check(ai.OnSelectCard(new[] { rampage, little }, 1, 1, HintMsg.Remove, false).Single() == little
            && ai.OnSelectCard(new[] { rampage, titan, colossus }, 1, 1, HintMsg.Remove, false).Single() == titan
            && !ai.HaveSelectedCards(), "Temporarily banish S:P and Titan, preserving Rampage");
        duel.SolvingChainIndex = 2;
        foreach (ClientCard card in new[] { little, titan })
        {
            duel.RemoveCard(CardLocation.MonsterZone, card, card.Controller, card.Sequence);
            duel.AddCard(CardLocation.Removed, card, card.Controller, 0, card.Position, card.RawId);
            ai.OnMove(card, card.Controller, (int)CardLocation.MonsterZone, card.Controller, (int)CardLocation.Removed);
        }
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        bot.BattlingMonster = enemy.BattlingMonster = null;
        battle.AttackableCards.Remove(little);
        attack = ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == rampage
            && ai.OnSelectCard(new[] { colossus }, 1, 1, HintMsg.AttackTarget, true).Single() == colossus,
            "Continue with the offered 4200 ATK Rampage against disabled Colossus");
    }

    private enum WindaTrap
    {
        Center, Left, Disabled, Ash, FullBackRow, NoRampage
    }

    private static void ImpermanenceAfterChimera(WindaTrap test)
    {
        // before-two 02, turn six. Knight took Winda's summon, Chimera
        // discarded Night and only column 4 is free for a hand spell.
        var cards = new[] { Id.Dragon, Id.Core, Id.Realm, Id.Night, Id.Chimera, Id.Bond, Id.EffectVeiler,
            Id.Cyberload, Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.CalledByTheGrave }.ToList();
        if (test == WindaTrap.FullBackRow) cards.Add(Id.HarpiesFeatherDuster);
        Start(6, cards.ToArray());
        bot.LifePoints = 5700;
        LeaveHand(Id.Dragon, CardLocation.Grave);
        LeaveHand(Id.Core, CardLocation.Grave);
        LeaveHand(Id.Realm, CardLocation.Grave);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.MonsterZone, 1);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Knight));
        ClientCard knight = Body(Id.Knight, 6);
        int slot = 0;
        foreach (int id in new[] { Id.Cyberload, Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.CalledByTheGrave })
            LeaveHand(id, CardLocation.SpellZone, slot++).Position = (int)CardPosition.FaceDownDefence;
        if (test == WindaTrap.FullBackRow)
            LeaveHand(Id.HarpiesFeatherDuster, CardLocation.SpellZone, 4).Position = (int)CardPosition.FaceDownDefence;
        if (test == WindaTrap.NoRampage)
            foreach (ClientCard card in bot.ExtraDeck.Where(c => c.Id == Id.Rampage).ToArray())
                bot.ExtraDeck.Remove(card);
        duel.AddCard(CardLocation.MonsterZone, 94977269, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard winda = duel.Fields[1].MonsterZone[2];
        UpdateStats(winda);
        if (test == WindaTrap.Disabled)
        {
            Disable(winda);
            // A second effect monster keeps the set trap legally activatable.
            duel.AddCard(CardLocation.MonsterZone, 20366274, 1, 1, (int)CardPosition.FaceUpAttack);
            UpdateStats(duel.Fields[1].MonsterZone[1]);
        }
        ClientCard night = LeaveHand(Id.Night, CardLocation.Grave);
        if (test == WindaTrap.Ash)
            NegateWithAsh(chimera, Id.Chimera * 16);
        else
        {
            BeginLink(chimera, Id.Chimera * 16);
            duel.SolvingChainIndex = 1;
            duel.AddCard(CardLocation.Hand, Id.Bond, 0, -1, (int)CardPosition.FaceUpAttack);
            ai.OnMove(bot.Hand.Last(), 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            ai.OnChainSolved(1);
            FinishChain();
        }

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        int column = test == WindaTrap.Left ? 1 : 2;
        ClientCard trap = bot.SpellZone[column];
        foreach (ClientCard card in new[] { trap, bot.SpellZone[3 - column], bot.SpellZone[3], night })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableDescs.Add(0);
            menu.ActivableCards.Add(card);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test != WindaTrap.Center && test != WindaTrap.Left)
        {
            Check((move.Action != Action.Activate || menu.ActivableCards[move.Index].Id != Id.InfiniteImpermanence)
                && !ai.HaveSelectedCards(), "Preserve set Impermanence with " + test);
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == trap,
            "Activate the offered set Impermanence in column " + column + " before leaving Main Phase 1");
        trap.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(trap);
        Check(ai.OnSelectCard(new[] { winda }, 1, 1, HintMsg.Disable, false).Single() == winda
            && !ai.HaveSelectedCards(), "Target Winda once to reopen the Link and Fusion summons");
        duel.SolvingChainIndex = 1;
        Disable(winda);
        ai.OnHintZone(0, 0x100 << column);
        ai.OnChainSolved(1);
        duel.RemoveCard(CardLocation.SpellZone, trap, 0, column);
        duel.AddCard(CardLocation.Grave, trap, 0, -1, trap.Position, trap.RawId);
        ai.OnMove(trap, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        FinishChain();

        ClientCard little = bot.ExtraDeck.Single(c => c.Id == Id.Little);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(little);
        OfferHandEffect(menu, Id.Bond);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon, "Use S:P before Power Bond once Winda is disabled");
        var materials = ai.OnSelectCard(new[] { chimera, knight }, 2, 2, HintMsg.LinkMaterial, false);
        Check(materials.Count == 2 && materials.Contains(knight) && materials.Contains(chimera),
            "Link with both offered effect monsters");
        ai.CleanSelectMaterials();
        foreach (ClientCard card in materials)
        {
            duel.RemoveCard(CardLocation.MonsterZone, card, 0, card.Sequence);
            duel.AddCard(CardLocation.Grave, card, 0, -1, card.Position, card.RawId);
            ai.OnMove(card, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        bot.ExtraDeck.Remove(little);
        duel.AddCard(CardLocation.MonsterZone, little, 0, 6, little.Position, little.RawId);
        ai.OnMove(little, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferHandEffect(menu, Id.Bond);
        uint released = 0x100u << column;
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate
            && ai.OnSelectPlace(Id.Bond, 1, released | 0x1000u) == 0x1000u,
            "Place Power Bond in safe column 4 instead of the just-negated column " + column);
        duel.Turn += 2;
        ai.OnNewTurn();
        ai.OnNewPhase();
        Check(ai.OnSelectPlace(Id.Bond, 1, released | 0x1000u) == released,
            "Restore the ordinary spell placement order next turn");
    }

    private enum HerzRecovery
    {
        SaveDragon, DeckDragon, AnotherTarget, MissingNova, WrongLevel, SkillDrain
    }

    private static void HerzBeforeNova(HerzRecovery test, int spare, bool reverse)
    {
        // end-no 01-06, turn eight. Wurm just sent Herz and recovered Realm.
        // Only the Ash hands have an original Cyber Dragon left in the deck.
        bool deckDragon = test == HerzRecovery.DeckDragon;
        Start(8, Id.Dragon, Id.Core, Id.Herz, Id.Wurm, Id.Luminous, Id.Night, Id.Bond, Id.Bond, Id.Realm,
            spare, deckDragon ? Id.AshBlossomJoyousSpring : Id.Dragon);
        bot.LifePoints = 2000;
        duel.MainPhase.CanBattlePhase = true;
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, test == HerzRecovery.AnotherTarget ? CardLocation.Grave : CardLocation.Removed);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone, 2);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.Grave);
        BeginLink(wurm, Id.Wurm * 16 + 1);
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.Grave, wurm, 0, wurm.Sequence);
        duel.AddCard(CardLocation.MonsterZone, wurm, 0, 1, wurm.Position, wurm.RawId);
        ai.OnMove(wurm, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        duel.AddCard(CardLocation.MonsterZone, 20366274, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 94977269, 1, 2, (int)CardPosition.FaceUpAttack);
        UpdateStats(duel.Fields[1].MonsterZone[1]);
        UpdateStats(duel.Fields[1].MonsterZone[2]);
        Disable(duel.Fields[1].MonsterZone[2]);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        if (test == HerzRecovery.MissingNova) bot.ExtraDeck.Remove(nova);
        if (test == HerzRecovery.WrongLevel) UpdateStats(luminous, null, 4);
        if (test == HerzRecovery.SkillDrain)
            duel.AddCard(CardLocation.SpellZone, 82732705, 1, 0, (int)CardPosition.FaceUpAttack);

        int recover = Id.Herz * 16 + 2;
        // The native optional trigger arrives with -1. Its chain link still
        // carries offset 2. Also exercise clients giving the explicit effect.
        bool accepted = ai.OnSelectEffectYn(herz, reverse ? recover : -1);
        Check(accepted == (test != HerzRecovery.SaveDragon) && !ai.HaveSelectedCards(),
            "Choose whether to use Herz before Nova with " + test + " and spare " + spare);
        if (accepted)
        {
            BeginLink(herz, recover);
            duel.SolvingChainIndex = 1;
            ClientCard wanted = deckDragon ? Make(Id.Dragon, CardLocation.Deck)
                : test == HerzRecovery.AnotherTarget ? core : dragon;
            var cards = wanted == dragon ? new[] { dragon }
                : deckDragon && !reverse ? new[] { wanted, dragon } : new[] { dragon, wanted };
            Check(ai.OnSelectCard(cards, 1, 1, HintMsg.AddToHand, false).Single() == wanted,
                "Recover the offered " + wanted.Name + " from " + wanted.Location + " with " + test);
            if (deckDragon)
            {
                duel.AddCard(CardLocation.Hand, wanted, 0, -1, wanted.Position, wanted.RawId);
                ai.OnMove(wanted, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            }
            ai.OnChainSolved(1);
            FinishChain();
        }
        if (!deckDragon && test != HerzRecovery.SaveDragon) return;

        Check(bot.Graveyard.Contains(dragon) && bot.Hand.Count(c => c.Id == Id.Dragon) == 1,
            "Leave a Dragon in each zone before the Xyz summon");
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferHandEffect(menu, Id.Night);
        menu.SpecialSummonableCards.Add(nova);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Clockwork Night before Nova");
        BeginLink(LeaveHand(Id.Night, CardLocation.SpellZone, 3));
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(nova);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon, "Use the offered Nova with two Level 5 Machines");
        var bodies = reverse ? new[] { luminous, wurm } : new[] { wurm, luminous };
        var pair = ai.OnSelectCard(bodies, 2, 2, HintMsg.XyzMaterial, true);
        Check(pair.Count == 2 && pair.Contains(luminous) && pair.Contains(wurm), "Overlay Luminous and Wurm for Nova");
        ai.CleanSelectMaterials();
        foreach (ClientCard body in bodies)
        {
            duel.RemoveCard(CardLocation.MonsterZone, body, 0, body.Sequence);
            nova.RawOverlays.Add(body.RawId);
        }
        bot.ExtraDeck.Remove(nova);
        duel.AddCard(CardLocation.MonsterZone, nova, 0, 2, nova.Position, nova.RawId);
        ai.OnMove(nova, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        menu.SpecialSummonableCards.Add(bot.ExtraDeck.Single(c => c.Id == Id.Infinity));
        foreach (int effect in reverse ? new[] { 1, 0 } : new[] { 0, 1 })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(nova);
            menu.ActivableDescs.Add(Id.Nova * 16 + effect);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableDescs[move.Index] == Id.Nova * 16,
            "Use Nova's revival before its ATK boost or Infinity");
        BeginLink(nova, Id.Nova * 16);
        var overlays = nova.RawOverlays.Select(id => Make(id, CardLocation.Overlay)).ToArray();
        ClientCard cost = ai.OnSelectCard(overlays, 1, 1, HintMsg.RemoveXyz, false).Single();
        Check(cost.Id == Id.Wurm && nova.RawOverlays.Remove(cost.RawId), "Detach the offered Wurm for Nova");
        duel.AddCard(CardLocation.Grave, wurm, 0, -1, wurm.Position, wurm.RawId);
        var targets = reverse ? new[] { dragon, herz, wurm } : new[] { wurm, herz, dragon };
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single() == dragon && !ai.HaveSelectedCards(),
            "Target the saved graveyard Dragon over Herz and the detached Wurm");
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.Grave, dragon, 0, dragon.Sequence);
        duel.AddCard(CardLocation.MonsterZone, dragon, 0, 1, dragon.Position, dragon.RawId);
        ai.OnMove(dragon, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void EternityGraveTrigger()
    {
        Start(5);
        duel.Player = 1;
        duel.Phase = DuelPhase.Damage;
        ai.OnNewPhase();
        ClientCard eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        MoveFusionCard(eternity, CardLocation.MonsterZone, 2);
        Check(!ai.OnSelectEffectYn(eternity, -1), "Do not infer a grave trigger on the field");
        MoveFusionCard(eternity, CardLocation.Grave);
        Check(ai.OnSelectEffectYn(eternity, -1) && !ai.HaveSelectedCards() && !ai.HaveSelectedPosition(),
            "Accept Eternity's optional grave summon with an unknown description");
        Check(ai.OnSelectChain(new[] { eternity }, new[] { -1 }, new bool[1], 0) == -1,
            "Do not infer Eternity's summon from an unknown chain offer");
        Check(ai.OnSelectChain(new[] { eternity }, new[] { Id.Eternity * 16 }, new bool[1], 0) == 0,
            "Keep the explicit Eternity summon in a chain offer");
        Check(!ai.OnSelectEffectYn(eternity, Id.Eternity * 16 + 1)
            && !ai.HaveSelectedCards() && !ai.HaveSelectedPosition(),
            "Keep Eternity's protection separate from the optional summon");

        Start(6);
        eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        MoveFusionCard(eternity, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.MonsterZone, 2);
        var menu = duel.MainPhase = new MainPhase { CanBattlePhase = true, CanEndPhase = true };
        menu.ActivableCards.Add(eternity);
        menu.ActivableDescs.Add(Id.Eternity * 16 + 1);
        menu.ActivableIndexes.Add(0);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && !ai.HaveSelectedCards() && !ai.HaveSelectedPosition(),
            "Keep the grave ignition to protect Rampage before battle");
    }

    private static void EternityDragonPosition()
    {
        Start(5, Id.Core);
        duel.Player = 1;
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        bot.LifePoints = 5500;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 6900;
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 86066372, 1, 5, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        ClientCard accesscode = enemy.MonsterZone[5];
        UpdateStats(colossus, 3600);
        UpdateStats(accesscode, 5300);
        enemy.BattlingMonster = accesscode;
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        MoveFusionCard(eternity, CardLocation.MonsterZone, 1);
        MoveFusionCard(eternity, CardLocation.Grave);
        BeginLink(eternity, Id.Eternity * 16);
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        Func<CardPosition> choose = () => ai.Executor.OnSelectPosition(Id.Dragon, positions);
        Check(choose() == 0, "Wait for Eternity's summon to resolve");
        duel.SolvingChainIndex = 1;
        ClientCard first = Make(Id.Dragon, CardLocation.Deck);
        ClientCard second = Make(Id.Dragon, CardLocation.Deck);
        var cards = new[] { first, second, core };
        Check(ai.OnSelectCard(cards, 1, 1, HintMsg.SpSummon, false).Single() == first && !ai.HaveSelectedCards(),
            "Use the offered deck Dragon and preserve the grave Core");
        Check(ai.OnSelectPosition(Id.Dragon, positions) == CardPosition.FaceUpDefence,
            "Defend with Eternity's Dragon against the remaining Colossus");
        Array.Reverse(cards);
        Array.Reverse(positions);
        Check(ai.OnSelectCard(cards, 1, 1, HintMsg.SpSummon, false).Single() == second
            && choose() == CardPosition.FaceUpDefence && !ai.HaveSelectedPosition(),
            "Keep a deck Dragon in defense with both offers reversed");
        Check(ai.Executor.OnSelectPosition(Id.Dragon, new[] { CardPosition.FaceUpAttack }) == 0,
            "Respect an attack-only Dragon position offer");
        Check(ai.Executor.OnSelectPosition(Id.Core, positions) == 0,
            "Do not apply Dragon's position to Core");
        duel.NegatedChainIndexList.Add(1);
        Check(choose() == 0, "Ignore a negated Eternity summon");
        duel.NegatedChainIndexList.Clear();
        UpdateStats(colossus, 2100);
        Check(choose() == 0, "Ignore the current attacker when the other attacker ties Dragon");
        UpdateStats(colossus, 2099);
        Check(choose() == 0, "Keep Dragon in attack against a weaker follow-up");
        UpdateStats(colossus, 2101);
        Check(choose() == CardPosition.FaceUpDefence, "Defend against one more point of attack");
        colossus.Position = (int)CardPosition.FaceUpDefence;
        Check(choose() == 0, "Do not defend against the current attacker alone");
        colossus.Position = (int)CardPosition.FaceUpAttack;
        colossus.Attacked = true;
        Check(choose() == 0, "Exclude a spent follow-up attacker");
        colossus.Attacked = false;
        duel.Player = 0;
        Check(choose() == 0, "Keep the original Dragon position on our turn");
        duel.Player = 1;
        ai.OnChainSolved(1);
        FinishChain();
        Check(choose() == 0 && !ai.HaveSelectedCards() && !ai.HaveSelectedPosition(),
            "Drop the Dragon position after Eternity's chain");
        BeginLink(eternity, Id.Eternity * 16 + 1);
        duel.SolvingChainIndex = 1;
        Check(choose() == 0, "Ignore Eternity's protection effect");
        FinishChain();
        BeginLink(core, Id.Core * 16 + 1);
        duel.SolvingChainIndex = 1;
        Check(choose() == 0, "Do not carry Eternity's position into Core's summon");
        FinishChain();
    }

    private enum RevLoad
    {
        Native, Reversed, NoBattle, HiddenCore, DisabledNight, NoNova, NoInfinity, TwoThunder, Backrow,
        ActiveTitan, DisabledColossus, NoUnicorn, Negated, LostNight, SuppressedNight
    }

    private static void CyberloadAfterRevsystem(RevLoad test)
    {
        // RevAsh 136. Two copies of Luminous have the same ID in different zones.
        Start(4, Id.AshBlossomJoyousSpring, Id.Luminous, Id.Luminous, Id.Core, Id.Cyberload, Id.Night,
            Id.Rev, Id.HarpiesFeatherDuster);
        bot.LifePoints = 2400;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 7500;
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        LeaveHand(Id.Rev, CardLocation.Grave);
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        if (test == RevLoad.DisabledNight) Disable(night);
        ClientCard load = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        load.Position = (int)CardPosition.FaceDownDefence;
        ClientCard field = LeaveHand(Id.Luminous, CardLocation.MonsterZone, 2);
        UpdateStats(field, 2600);
        ClientCard removed = LeaveHand(Id.Luminous, CardLocation.Removed);
        ClientCard core = LeaveHand(Id.Core, CardLocation.Removed);
        if (test == RevLoad.HiddenCore) core.Position = (int)CardPosition.FaceDownDefence;
        if (test == RevLoad.NoNova || test == RevLoad.NoInfinity)
            MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == (test == RevLoad.NoNova ? Id.Nova : Id.Infinity)), CardLocation.Grave);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 3, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2], titan = enemy.MonsterZone[3];
        UpdateStats(colossus, 2100);
        UpdateStats(titan, 2700);
        if (test != RevLoad.ActiveTitan) Disable(titan);
        if (test == RevLoad.DisabledColossus) Disable(colossus);
        if (test != RevLoad.NoUnicorn)
        {
            duel.AddCard(CardLocation.MonsterZone, 38342335, 1, 6, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.MonsterZone[6], 1700);
        }
        if (test == RevLoad.Backrow) duel.AddCard(CardLocation.SpellZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        foreach (int id in new[] { 31786629, Id.BatterymanSolar, Id.ThunderDragonFusion, 31786629, 31786629 })
        {
            if (test == RevLoad.TwoThunder && enemy.Graveyard.Count >= 3) break;
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = test != RevLoad.NoBattle };
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(load);
        menu.ActivableDescs.Add(0);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool reverse = test == RevLoad.Reversed;
        bool changed = test == RevLoad.LostNight || test == RevLoad.SuppressedNight;
        if (test != RevLoad.Native && !reverse && test != RevLoad.Negated && !changed)
        {
            Check(move.Action != Action.Activate && !ai.HaveSelectedCards(), "Hold set Cyberload for " + test);
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == load && !ai.HaveSelectedCards(),
            "Use Cyberload before battle without spending field Luminous for " + test);
        load.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(load);
        duel.SolvingChainIndex = 1;
        ClientCard[] pair = reverse ? new[] { removed, core, field } : new[] { field, core, removed };
        if (changed)
        {
            if (test == RevLoad.LostNight) MoveFusionCard(night, CardLocation.Grave);
            else Disable(night);
            foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
            UpdateStats(field);
        }
        if (test == RevLoad.Negated)
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(ai.Executor.OnSelectCard(pair, 1, 1, HintMsg.FusionMaterial, false) == null
                && !ai.HaveSelectedCards(), "Retire a negated Cyberload without reserving either Luminous");
            return;
        }
        var fusions = bot.ExtraDeck.Where(c => c.IsCode(Id.Rampage, Id.Eternity)).ToList();
        if (!reverse) fusions.Reverse();
        ClientCard rampage = ai.OnSelectCard(fusions, 1, 1, HintMsg.SpSummon, false).Single();
        Check(rampage.Id == Id.Rampage && fusions.Contains(rampage), "Take an offered Rampage over Eternity for " + test);
        var second = reverse ? new[] { removed, field } : new[] { field, removed };
        Check(ai.OnSelectCard(pair, 1, 1, HintMsg.FusionMaterial, false).Single() == core
            && ai.OnSelectCard(second, 1, 1, HintMsg.FusionMaterial, false).Single() == removed
            && ai.OnSelectCard(new[] { field }, 0, 1, HintMsg.FusionMaterial, true).Count == 0 && !ai.HaveSelectedCards(),
            "Return Core and banished Luminous, then stop before field Luminous for " + test);
        if (changed) return;
        MoveFusionCard(core, CardLocation.Deck);
        MoveFusionCard(removed, CardLocation.Deck);
        MoveFusionCard(rampage, CardLocation.MonsterZone, 1);
        UpdateStats(rampage, 2600);
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(load, CardLocation.Grave);

        // At 159 Herz has recovered the milled Core and Druiswurm has banished Herz.
        BeginLink(rampage);
        duel.SolvingChainIndex = 1;
        ClientCard herz = Make(Id.Herz, CardLocation.Deck);
        var mills = new[] { core, Make(Id.Nachster, CardLocation.Deck), herz };
        var sent = ai.OnSelectCard(mills, 1, 2, HintMsg.ToGrave, false);
        Check(sent.Count == 2 && sent.Contains(herz) && sent.Contains(core), "Send Herz and Core from Rampage for " + test);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.Deck, core, 0, core.Sequence);
        MoveFusionCard(core, CardLocation.MonsterZone, 3);
        UpdateStats(core, 900);
        MoveFusionCard(herz, CardLocation.Removed);
        duel.AddCard(CardLocation.MonsterZone, 6637331, 1, 1, (int)CardPosition.FaceUpAttack);
        ClientCard druiswurm = enemy.MonsterZone[1], unicorn = enemy.MonsterZone[6];
        UpdateStats(druiswurm, 2000);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        var attackers = new[] { rampage };
        var targets = new[] { druiswurm, colossus, titan, unicorn };
        if (reverse) Array.Reverse(targets);
        AttackOffer(attackers, targets, unicorn, "Remove Unicorn before exhausting Colossus replacements for " + test);
        if (reverse) return;
        AttackOffer(attackers, new[] { colossus }, colossus, "Respect the offer without Unicorn");
        UpdateStats(unicorn, 2600);
        Check(ai.Executor.OnSelectLegalAttackTarget(rampage, colossus, targets, true) == null,
            "Do not switch to a Unicorn Rampage cannot defeat");
        UpdateStats(unicorn, 1700);
        UpdateStats(druiswurm, 1000);
        enemy.LifePoints = 1500;
        AttackOffer(attackers, targets, druiswurm, "Take lethal before removing Unicorn");
        enemy.LifePoints = 7500;
        UpdateStats(druiswurm, 2000);
        Disable(colossus);
        AttackOffer(attackers, targets, colossus, "Keep the original attack when Colossus is disabled");
        SetStatus(colossus, 0);
        SetStatus(titan, 0);
        AttackOffer(attackers, targets, colossus, "Keep the original attack with an active Titan");
        Disable(titan);
        enemy.Graveyard.RemoveAt(4);
        enemy.Graveyard.RemoveAt(3);
        AttackOffer(attackers, targets, colossus, "Keep attacking Colossus when two replacements remain");
    }

    private static void EternityAgainstUnicorn()
    {
        Start(4, Id.Switchyard, Id.AshBlossomJoyousSpring);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 6900;
        ClientCard eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        MoveFusionCard(eternity, CardLocation.MonsterZone, 1);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpDefence);
        duel.AddCard(CardLocation.MonsterZone, 38342335, 1, 6, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.SpellZone, 76218313, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        ClientCard unicorn = enemy.MonsterZone[6];
        enemy.SpellZone[2].SetEquipTarget(colossus);
        UpdateStats(colossus, 3600);
        UpdateStats(unicorn);
        foreach (int id in new[] { 31786629, 44586426, 44586426, 95238394, 31786629, 5206415, 83152482, 90488465, 31786629 })
        {
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }

        // Alternatives to the same declaration, before the attack is confirmed.
        var attackers = new[] { eternity };
        var targets = new[] { colossus, unicorn };
        AttackOffer(attackers, targets, unicorn, "Remove Unicorn instead of spending Eternity's attack on protected Colossus");
        Array.Reverse(targets);
        AttackOffer(attackers, targets, unicorn, "Remove Unicorn with the target offer reversed");
        AttackOffer(attackers, new[] { colossus }, colossus, "Respect an offer without Unicorn");
        UpdateStats(unicorn, 2800);
        Check(ai.Executor.OnSelectLegalAttackTarget(eternity, colossus, targets, true) == null,
            "Do not redirect Eternity into an equal-power Unicorn");
        UpdateStats(unicorn);
        Disable(colossus);
        AttackOffer(attackers, targets, colossus, "Defeat a disabled Colossus");
        SetStatus(colossus, 0);
        ClientCard dragon = Body(Id.Dragon, 3);
        AttackOffer(new[] { eternity, dragon }, targets, colossus, "Keep normal targets with another attacker available");
        bot.MonsterZone[3] = null;
        duel.AddCard(CardLocation.SpellZone, 47355498, 1, 5, (int)CardPosition.FaceUpAttack);
        AttackOffer(attackers, targets, colossus, "Defeat Colossus under Necrovalley");
        Disable(enemy.SpellZone[5]);
        AttackOffer(attackers, targets, unicorn, "A disabled Necrovalley permits the replacement");
        duel.AddCard(CardLocation.MonsterZone, Id.BatterymanSolar, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard solar = enemy.MonsterZone[0];
        UpdateStats(solar);
        enemy.LifePoints = 1300;
        AttackOffer(attackers, new[] { colossus, unicorn, solar }, solar, "Take lethal through Solar before removing Unicorn");
        enemy.LifePoints = 6900;
        enemy.MonsterZone[0] = null;
        foreach (ClientCard card in enemy.Graveyard.Where(c => c.HasRace(CardRace.Thunder)).ToList())
            enemy.Graveyard.Remove(card);
        AttackOffer(attackers, targets, colossus, "Defeat Colossus when only non-Thunders remain in the graveyard");
    }

    private static ClientCard NovaRecoveryBoard(bool accesscode)
    {
        Start(6, Id.Switchyard, Id.InfiniteImpermanence, Id.Core, Id.Luminous, Id.Dragon);
        ClientField enemy = duel.Fields[1];
        bot.LifePoints = accesscode ? 5500 : 7200;
        enemy.LifePoints = accesscode ? 6900 : 6300;
        LeaveHand(Id.Core, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        MoveFusionCard(nova, CardLocation.Grave);
        SetStatus(nova, 8);
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Eternity), CardLocation.Grave);
        LeaveHand(Id.Dragon, CardLocation.Grave);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.SpellZone, 76218313, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus, 3600);
        enemy.SpellZone[2].SetEquipTarget(colossus);
        duel.AddCard(CardLocation.Grave, 31786629, 1, -1, (int)CardPosition.FaceUpAttack);
        UpdateStats(enemy.Graveyard.Last());
        if (accesscode)
        {
            duel.AddCard(CardLocation.MonsterZone, 86066372, 1, 5, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.MonsterZone[5], 5300);
        }
        else
        {
            duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.MonsterZone[1]);
            duel.AddCard(CardLocation.Removed, 29596581, 1, -1, (int)CardPosition.FaceUpAttack);
            duel.AddCard(CardLocation.Removed, Id.UnionCarrier, 1, -1, (int)CardPosition.FaceUpAttack);
        }
        return colossus;
    }

    private enum NovaDisable
    {
        Standby, Reversed, OtherTarget, NoCore, Unqualified, Missing, Main, NoBattle, DisabledEquip
    }

    private static void ImpermanenceForNova(NovaDisable test)
    {
        bool main = test == NovaDisable.Main || test == NovaDisable.NoBattle || test == NovaDisable.DisabledEquip;
        ClientCard colossus = NovaRecoveryBoard(main);
        ClientCard other = duel.Fields[1].MonsterZone[main ? 5 : 1];
        ClientCard imperm = bot.Hand.Single(c => c.Id == Id.InfiniteImpermanence);
        ClientCard core = bot.Graveyard.Single(c => c.Id == Id.Core);
        if (main)
        {
            if (test == NovaDisable.DisabledEquip) Disable(duel.Fields[1].SpellZone[2]);
            var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = test != NovaDisable.NoBattle };
            OfferHandEffect(menu, Id.Switchyard);
            foreach (ClientCard card in new[] { core, bot.Graveyard.Single(c => c.Id == Id.Eternity) })
            {
                menu.ActivableIndexes.Add(menu.ActivableCards.Count);
                menu.ActivableCards.Add(card);
                menu.ActivableDescs.Add(card.Id * 16 + 1);
            }
            OfferHandEffect(menu, Id.InfiniteImpermanence);
            MainPhaseAction move = ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == (test == NovaDisable.Main ? imperm : core),
                "Use hand Impermanence before grave Core only for the Nova attack for " + test);
            if (test != NovaDisable.Main) return;
        }
        else
        {
            duel.Phase = DuelPhase.Standby;
            ai.OnNewPhase();
            if (test == NovaDisable.NoCore) MoveFusionCard(core, CardLocation.Removed);
            if (test == NovaDisable.Unqualified) SetStatus(bot.Graveyard.Single(c => c.Id == Id.Nova), 0);
            Check(ai.OnSelectChain(new[] { imperm }, new[] { 0 }, new bool[1], 2) == -1 && !ai.HaveSelectedCards(),
                "Wait for Dragonlord before using Impermanence for " + test);
            BeginLink(other, Id.ThunderDragonlord * 16);
            duel.CurrentChainInfo.Single().Targets.Add(test == NovaDisable.OtherTarget ? other : colossus);
            Check(ai.OnSelectChain(new[] { imperm }, new[] { 0 }, new bool[1], 0) == 0,
                "Chain hand Impermanence to Dragonlord for " + test);
        }
        LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 2);
        BeginLink(imperm);
        bool reverse = main || test == NovaDisable.Reversed;
        var targets = reverse ? new[] { colossus, other } : new[] { other, colossus };
        if (test == NovaDisable.Missing) targets = new[] { other };
        bool disable = main || test == NovaDisable.Standby || test == NovaDisable.Reversed;
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.Disable, false).Single() == (disable ? colossus : other)
            && !ai.HaveSelectedCards(), "Disable equipped Colossus before Dragonlord protects it for " + test);
        FinishChain();
    }

    private enum NovaRevival
    {
        Native, Reversed, Accesscode, LiveColossus, OtherEquip, Missing, TooStrong, Negated
    }

    private static void NachsterForNova(NovaRevival test)
    {
        bool accesscode = test == NovaRevival.Accesscode;
        ClientCard colossus = NovaRecoveryBoard(accesscode);
        if (test != NovaRevival.LiveColossus) Disable(colossus);
        if (test == NovaRevival.TooStrong) UpdateStats(colossus, 4200);
        ClientField enemy = duel.Fields[1];
        if (!accesscode)
        {
            if (test == NovaRevival.LiveColossus) Disable(enemy.MonsterZone[1]);
            if (test == NovaRevival.OtherEquip) enemy.SpellZone[2].SetEquipTarget(enemy.MonsterZone[1]);
            duel.AddCard(CardLocation.MonsterZone, 56713174, 1, 3, (int)CardPosition.FaceUpDefence);
            UpdateStats(enemy.MonsterZone[3]);
        }
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        ClientCard nova = bot.Graveyard.Single(c => c.Id == Id.Nova);
        ClientCard core = bot.Graveyard.Single(c => c.Id == Id.Core);
        ClientCard luminous = bot.Graveyard.Single(c => c.Id == Id.Luminous);
        ClientCard dragon = bot.Graveyard.Single(c => c.Id == Id.Dragon);
        ClientCard rampage = bot.Graveyard.Single(c => c.Id == Id.Rampage);
        BeginLink(core, Id.Core * 16 + 1);
        MoveFusionCard(core, CardLocation.Removed);
        duel.SolvingChainIndex = 1;
        ClientCard nachster = Make(Id.Nachster, CardLocation.Deck);
        MoveFusionCard(nachster, CardLocation.MonsterZone, 2);
        ai.OnChainSolved(1);
        FinishChain();

        int desc = Id.Nachster * 16 + 1;
        bool reverse = test == NovaRevival.Reversed;
        Check(ai.OnSelectEffectYn(nachster, reverse ? desc : -1), "Accept Nachster after Core for " + test);
        BeginLink(nachster, desc);
        var targets = new[] { dragon, nova, luminous, rampage };
        if (reverse) Array.Reverse(targets);
        if (test == NovaRevival.Missing) targets = new[] { dragon, luminous, rampage };
        bool revive = test == NovaRevival.Native || reverse || accesscode || test == NovaRevival.Negated;
        ClientCard chosen = ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single();
        Check(chosen == (revive ? nova : luminous) && !ai.HaveSelectedCards(),
            "Revive Nova only against the disabled equipped Colossus for " + test);
        if (test != NovaRevival.Negated) return;
        duel.CurrentChainInfo.Single().Targets.Add(chosen);
        duel.SolvingChainIndex = 1;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        Check(bot.Graveyard.Contains(nova) && bot.Banished.Contains(core) && !ai.HaveSelectedCards(),
            "Do not retain a Nova selection after Nachster is negated");
    }

    private enum NovaBoost
    {
        Native, OtherCost, ActiveColossus, DisabledNova, NoBattle, Defense, TooStrong, WrongDescription, Negated
    }

    private static void RevivedNovaBoost(NovaBoost test)
    {
        bool extraCost = test == NovaBoost.OtherCost;
        Start(6, extraCost ? new[] { Id.Switchyard, Id.Dragon } : new[] { Id.Switchyard });
        bot.LifePoints = 7200;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 6300;
        duel.MainPhase = new MainPhase { CanBattlePhase = test != NovaBoost.NoBattle };
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 56713174, 1, 3, (int)CardPosition.FaceUpDefence);
        duel.AddCard(CardLocation.SpellZone, 76218313, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        enemy.SpellZone[2].SetEquipTarget(colossus);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        UpdateStats(colossus, test == NovaBoost.TooStrong ? 4200 : 3600);
        if (test != NovaBoost.ActiveColossus) Disable(colossus);

        ClientCard nachster = Body(Id.Nachster, 2);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        MoveFusionCard(nova, CardLocation.Grave);
        SetStatus(nova, 8);
        BeginLink(nachster, Id.Nachster * 16 + 1);
        duel.CurrentChainInfo[0].Targets.Add(nova);
        duel.SolvingChainIndex = 1;
        MoveFusionCard(nova, CardLocation.MonsterZone, 1);
        ai.OnChainSolved(1);
        FinishChain();
        if (test == NovaBoost.DisabledNova) SetStatus(nova, 9);
        if (test == NovaBoost.Defense) nova.Position = (int)CardPosition.FaceUpDefence;
        int desc = test == NovaBoost.WrongDescription ? -1 : Id.Nova * 16 + 1;
        bool boost = test == NovaBoost.Native || extraCost || test == NovaBoost.Negated;
        Check(ai.OnSelectChain(new[] { nova }, new[] { desc }, new bool[1], 32896) == (boost ? 0 : -1),
            "Use the post-revival Nova boost only to beat disabled Colossus for " + test);
        if (boost)
        {
            BeginLink(nova, desc);
            var costs = extraCost ? new[] { bot.Hand.Single(c => c.Id == Id.Dragon), nachster } : new[] { nachster };
            Check(ai.OnSelectCard(costs, 1, 1, HintMsg.Remove, false).Single() == nachster && !ai.HaveSelectedCards(),
                "Pay the face-up Nachster for Nova for " + test);
            MoveFusionCard(nachster, CardLocation.Removed);
            duel.SolvingChainIndex = 1;
            if (test == NovaBoost.Negated) duel.NegatedChainIndexList.Add(1);
            else UpdateStats(nova, 4200);
            ai.OnChainSolved(1);
            FinishChain();
            if (test == NovaBoost.Native)
            {
                duel.Phase = DuelPhase.BattleStart;
                ai.OnNewPhase();
                AttackOffer(new[] { nova }, enemy.GetMonsters().ToArray(), colossus, "Attack the disabled equip bearer with Nova");
            }
        }
        Check(!ai.HaveSelectedCards() && !ai.HaveSelectedPosition(), "Leave no stale Nova selections for " + test);
    }

    private enum LittleRemoval
    {
        Native, Reversed, Colossus, NoFusion, MissingFusion, Blocked
    }

    private static void LittleAfterKnight(LittleRemoval test)
    {
        Start(2, Id.HarpiesFeatherDuster, Id.Core, Id.Luminous, Id.Cyberload, Id.Night);
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 7500;
        ClientCard duster = LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(knight, CardLocation.Grave);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        ClientCard little = bot.ExtraDeck.Single(c => c.Id == Id.Little);
        MoveFusionCard(little, CardLocation.MonsterZone, 6);
        UpdateStats(little, 2100);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus, 2100);
        foreach (int id in new[] { 31786629, 31786629, Id.BatterymanSolar, Id.ThunderDragonFusion,
            76218313, Id.AshBlossomJoyousSpring, Id.ThunderDragonlord, Id.UnionCarrier })
        {
            if (test == LittleRemoval.NoFusion && id == Id.ThunderDragonFusion) continue;
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        int desc = Id.Little * 16;
        Check(ai.OnSelectEffectYn(little, test == LittleRemoval.Reversed ? desc : -1),
            "Use the S:P summon trigger after Knight for " + test);
        BeginLink(little, desc);
        // GameBehavior automatically cancels field-first 575 without consuming a selector.
        var targets = new[] { little, cyberload, night, knight, luminous, core, duster }.ToList();
        if (test == LittleRemoval.Colossus) targets.Add(colossus);
        if (test != LittleRemoval.Blocked)
            targets.AddRange(enemy.Graveyard.Reverse().Where(c => test != LittleRemoval.MissingFusion
                || c.Id == Id.UnionCarrier));
        if (test == LittleRemoval.Reversed || test == LittleRemoval.Colossus) targets.Reverse();
        ClientCard chosen = ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single();
        bool correct = test == LittleRemoval.Colossus ? chosen == colossus
            : test == LittleRemoval.Blocked ? chosen == duster
            : test == LittleRemoval.NoFusion || test == LittleRemoval.MissingFusion ? enemy.Graveyard.Contains(chosen)
            : chosen == enemy.Graveyard.Single(c => c.Id == Id.ThunderDragonFusion);
        Check(correct && targets.Contains(chosen) && !ai.HaveSelectedCards(),
            "Use the offered S:P target without banishing our field for " + test);
        duel.CurrentChainInfo.Single().Targets.Add(chosen);
        FinishChain();
        Check(!ai.HaveSelectedCards(), "Leave no S:P target after the chain for " + test);
    }

    private enum RealmPair
    {
        Native, Reversed, Dragon, NoOffer, LiveBond, NoPair
    }

    private static void RealmNovaBeforeKnight(RealmPair test)
    {
        bool dragon = test == RealmPair.Dragon;
        bool reverse = test == RealmPair.Reversed;
        int partner = dragon ? Id.Dragon : Id.Luminous;
        Start(2, partner, Id.Realm, Id.Chimera, Id.Night, Id.HarpiesFeatherDuster, Id.Cyberload, Id.Wurm, Id.Luminous);
        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.UnionCarrier, 1, 6, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        if (!dragon) Disable(enemy.MonsterZone[1]);
        if (test == RealmPair.LiveBond) Disable(enemy.MonsterZone[2]);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard body = LeaveHand(partner, CardLocation.MonsterZone, 2);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 2);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.Grave);
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.Grave);
        BeginLink(wurm, Id.Wurm * 16 + 1);
        LeaveHand(Id.Luminous, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        MoveFusionCard(wurm, CardLocation.MonsterZone, 1);
        ai.OnChainSolved(1);
        FinishChain();
        if (test == RealmPair.NoPair) UpdateStats(body, 2100, 4);

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        int[] extra = { Id.Camellia, Id.Genius, Id.Knuckle, Id.Nova, Id.Little };
        if (reverse) Array.Reverse(extra);
        if (test == RealmPair.NoOffer || test == RealmPair.NoPair) extra = extra.Where(id => id != Id.Nova).ToArray();
        OfferExtra(menu, extra);
        foreach (ClientCard card in bot.Hand) menu.SpellSetableCards.Add(card);
        OfferHandEffect(menu, Id.Night);
        OfferHandEffect(menu, Id.Cyberload);
        var effects = dragon ? new[] { knight } : reverse ? new[] { knight, body } : new[] { body, knight };
        foreach (ClientCard card in effects)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(card.Id * 16 + 1);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test == RealmPair.Native || reverse || dragon)
        {
            Check(move.Action == Action.SpSummon && move.Index == Array.IndexOf(extra, Id.Nova),
                "Keep Wurm for the offered Nova instead of reviving a blocked Chimera for " + test);
            var pair = ai.OnSelectCard(reverse ? new[] { body, wurm } : new[] { wurm, body }, 2, 2, HintMsg.XyzMaterial, true);
            Check(pair.Count == 2 && pair.Contains(wurm) && pair.Contains(body), "Overlay both Level 5 Machines for " + test);
            ai.CleanSelectMaterials();
            Check(!ai.HaveSelectedCards(), "Do not retain Knight's target after Nova for " + test);
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == knight,
            "Keep Knight's Chimera revival for " + test);
        BeginLink(knight, Id.Knight * 16 + 1);
        Check(ai.OnSelectCard(new[] { chimera }, 1, 1, HintMsg.SpSummon, false).Single() == chimera,
            "Target the offered Chimera for " + test);
        duel.CurrentChainInfo.Single().Targets.Add(chimera);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(new[] { body, wurm }, 1, 1, 0, false).Single() == wurm && !ai.HaveSelectedCards(),
            "Use the offered Wurm at resolution for " + test);
        FinishChain();
    }

    private enum RealmNight
    {
        Native, Reversed, AfterSet, TiedNow, AlreadyWins, JustEnough, TiedAfter, Missing, NoBattle, Order, Negated
    }

    private static void NightAfterInfinity(RealmNight test)
    {
        Start(2, Id.Night, Id.Cyberload, Id.Realm, Id.Chimera, Id.Luminous, Id.HarpiesFeatherDuster);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 2);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        LeaveHand(Id.Chimera, CardLocation.Grave);
        LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard night = bot.Hand.Single(c => c.Id == Id.Night);
        if (test != RealmNight.Native) LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Nova));
        foreach (int id in new[] { Id.Wurm, 66664204, Id.Nova, Id.ThunderDragonlord }) infinity.RawOverlays.Add(id);
        UpdateStats(infinity, 2900);
        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus);
        if (test != RealmNight.Missing)
            duel.AddCard(CardLocation.MonsterZone, Id.UnionCarrier, 1, 6, (int)CardPosition.FaceUpAttack);
        ClientCard carrier = enemy.MonsterZone[6];
        if (carrier != null) UpdateStats(carrier, test == RealmNight.TiedNow ? 500 : test == RealmNight.AlreadyWins ? 499
            : test == RealmNight.JustEnough ? 1499 : test == RealmNight.TiedAfter ? 1500 : 1000);
        if (test == RealmNight.Order) duel.AddCard(CardLocation.SpellZone, 61740673, 1, 0, (int)CardPosition.FaceUpAttack);

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = test != RealmNight.NoBattle };
        OfferExtra(menu, Id.Camellia, Id.Genius, Id.Knuckle, Id.Little);
        foreach (ClientCard card in bot.Hand)
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        if (test != RealmNight.Reversed) OfferHandEffect(menu, Id.Night);
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(knight);
        menu.ActivableDescs.Add(Id.Knight * 16 + 1);
        if (test == RealmNight.Reversed) OfferHandEffect(menu, Id.Night);
        bool use = test == RealmNight.Native || test == RealmNight.AfterSet || test == RealmNight.Reversed
            || test == RealmNight.TiedNow || test == RealmNight.JustEnough || test == RealmNight.Negated;
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check((move.Action == Action.Activate && menu.ActivableCards[move.Index] == night) == use && !ai.HaveSelectedCards(),
            "Use Night to let Knight defeat Carrier after Infinity attaches Dragonlord for " + test);
        if (test != RealmNight.Native && test != RealmNight.Negated) return;
        BeginLink(LeaveHand(Id.Night, CardLocation.SpellZone, 3));
        duel.SolvingChainIndex = 1;
        if (test == RealmNight.Negated) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        bool negated = test == RealmNight.Negated;
        if (negated) MoveFusionCard(night, CardLocation.Grave);
        else
        {
            UpdateStats(infinity, 3400);
            UpdateStats(knight, 1000);
            UpdateStats(colossus, 2100);
            UpdateStats(carrier, 500);
        }
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        AttackOffer(new[] { infinity, knight }, new[] { carrier, colossus }, colossus, "Attack Colossus with Infinity for " + test);
        ai.OnAttack();
        if (!negated)
            AttackOffer(new[] { knight }, new[] { colossus, carrier }, carrier, "Use Knight's boosted attack on Carrier");
        else
        {
            var battle = duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true };
            battle.AttackableCards.Add(knight);
            Check(ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                "Do not assume Knight's boost after Night is negated");
        }
    }

    private enum CoreNight
    {
        Native, Reversed, TiedNow, AlreadyWins, JustEnough, TiedAfter, Missing, LiveBond, NoBattle, Order, UsedChimera, Negated
    }

    private static void NightWithChimera(CoreNight test)
    {
        // RealmCore 54 offers hand Night and Knight. Colossus prevents the discard for Bond.
        Start(2, Id.Core, Id.Realm, Id.Chimera, Id.Night, Id.HarpiesFeatherDuster, Id.Cyberload);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        LeaveHand(Id.Core, CardLocation.Grave);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 2);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.MonsterZone, 1);
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        ClientCard night = bot.Hand.Single(c => c.Id == Id.Night);
        if (test == CoreNight.UsedChimera)
        {
            BeginLink(chimera, Id.Chimera * 16);
            LeaveHand(Id.Cyberload, CardLocation.Grave);
            duel.SolvingChainIndex = 1;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
        }
        else LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;

        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        if (test != CoreNight.Missing)
            duel.AddCard(CardLocation.MonsterZone, Id.UnionCarrier, 1, 6, (int)CardPosition.FaceUpAttack);
        ClientCard lord = enemy.MonsterZone[1];
        ClientCard colossus = enemy.MonsterZone[2];
        ClientCard carrier = enemy.MonsterZone[6];
        UpdateStats(lord);
        UpdateStats(colossus);
        if (test == CoreNight.LiveBond) Disable(colossus);
        if (carrier != null) UpdateStats(carrier, test == CoreNight.TiedNow ? 800 : test == CoreNight.AlreadyWins ? 799
            : test == CoreNight.JustEnough ? 1799 : test == CoreNight.TiedAfter ? 1800 : 1000);
        if (test == CoreNight.Order) duel.AddCard(CardLocation.SpellZone, 61740673, 1, 0, (int)CardPosition.FaceUpAttack);

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = test != CoreNight.NoBattle };
        int[] extra = { Id.Camellia, Id.Genius, Id.Knuckle, Id.Little };
        if (test == CoreNight.Reversed) Array.Reverse(extra);
        OfferExtra(menu, extra);
        menu.SpellSetableCards.Add(night);
        if (test != CoreNight.Reversed) OfferHandEffect(menu, Id.Night);
        if (test == CoreNight.LiveBond)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(chimera);
            menu.ActivableDescs.Add(Id.Chimera * 16);
        }
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(knight);
        menu.ActivableDescs.Add(Id.Knight * 16 + 1);
        if (test == CoreNight.Reversed) OfferHandEffect(menu, Id.Night);
        bool use = test == CoreNight.Native || test == CoreNight.Reversed || test == CoreNight.TiedNow
            || test == CoreNight.JustEnough || test == CoreNight.Negated;
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test == CoreNight.LiveBond)
        {
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == chimera,
                "Preserve the live Chimera search with Colossus disabled");
            BeginLink(chimera, Id.Chimera * 16);
            Check(ai.OnSelectCard(new[] { night }, 1, 1, HintMsg.Discard, false).Single() == night
                && !ai.HaveSelectedCards(), "Pay Night for the offered Power Bond search");
            FinishChain();
            return;
        }
        Check((move.Action == Action.Activate && menu.ActivableCards[move.Index] == night) == use && !ai.HaveSelectedCards(),
            "Use Night before battle while Colossus blocks Chimera for " + test);
        if (test != CoreNight.Native && test != CoreNight.Negated) return;

        BeginLink(LeaveHand(Id.Night, CardLocation.SpellZone, 3));
        duel.SolvingChainIndex = 1;
        if (test == CoreNight.Negated) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        if (test == CoreNight.Negated)
        {
            MoveFusionCard(night, CardLocation.Grave);
            var battle = duel.BattlePhase = new BattlePhase { CanMainPhaseTwo = true };
            battle.AttackableCards.Add(chimera);
            battle.AttackableCards.Add(knight);
            Check(ai.OnSelectBattleCmd(battle).Action == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                "Keep both unboosted bodies after Night is negated");
            return;
        }
        UpdateStats(chimera, 1300);
        UpdateStats(knight, 1000);
        UpdateStats(lord, 2500);
        UpdateStats(colossus, 2100);
        UpdateStats(carrier, 500);
        AttackOffer(new[] { knight, chimera }, new[] { lord, colossus, carrier }, carrier,
            "Defeat Carrier with boosted Chimera");
    }

    private enum RealmLittle
    {
        Native, Reversed, Ash, DragonStarter, MainOne, NoOffer, NoFusion, Disabled, Wall, Lancea, NoDragon, Negated
    }

    private static void LittleAfterInfinity(RealmLittle test)
    {
        // RealmL 122 and RealmD 119. Knight and the original Dragon have attacked.
        bool reverse = test == RealmLittle.Reversed;
        bool dragonStarter = test == RealmLittle.DragonStarter;
        int body = test == RealmLittle.NoDragon ? Id.Core : Id.Dragon;
        int detached = dragonStarter ? Id.Dragon : Id.Wurm;
        Start(2, body, Id.Realm, Id.Chimera, Id.Night, Id.HarpiesFeatherDuster, Id.Cyberload, detached);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        LeaveHand(Id.Chimera, CardLocation.Grave);
        LeaveHand(detached, CardLocation.Grave);
        LeaveHand(Id.Night, CardLocation.SpellZone, 1);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 2);
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        ClientCard dragon = LeaveHand(body, CardLocation.MonsterZone, 1);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Nova));
        foreach (int id in new[] { dragonStarter ? Id.Wurm : 66664204, Id.Nova, Id.ThunderDragonlord })
            infinity.RawOverlays.Add(id);
        UpdateStats(dragon, dragon.Data.Attack + 500);
        UpdateStats(infinity, 3200);
        UpdateStats(knight, 1000);

        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus, 2100);
        if (test == RealmLittle.Disabled) Disable(colossus);
        foreach (int id in new[] { 31786629, Id.ThunderDragonFusion, 76218313, Id.AshBlossomJoyousSpring, Id.UnionCarrier })
        {
            if (id == Id.ThunderDragonFusion && test == RealmLittle.NoFusion
                || id == Id.AshBlossomJoyousSpring && !dragonStarter && test != RealmLittle.Ash) continue;
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        if (test == RealmLittle.Wall) duel.AddCard(CardLocation.SpellZone, 30459350, 1, 0, (int)CardPosition.FaceUpAttack);
        if (test == RealmLittle.Lancea)
        {
            duel.AddCard(CardLocation.Grave, 34267821, 1, -1, (int)CardPosition.FaceUpAttack);
            BeginLink(enemy.Graveyard.Last(), 34267821 * 16 + 1);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
        }
        bool before = test == RealmLittle.MainOne;
        if (!before)
        {
            enemy.LifePoints = 5900;
            dragon.Attacked = infinity.Attacked = knight.Attacked = true;
            duel.Phase = DuelPhase.Main2;
            ai.OnNewPhase();
        }
        int[] links = { Id.Camellia, Id.Genius, Id.Knuckle, Id.Little };
        if (reverse) Array.Reverse(links);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = before };
        OfferExtra(menu, links.Where(id => id != Id.Little || test != RealmLittle.NoOffer).ToArray());
        menu.ActivableIndexes.Add(0);
        menu.ActivableCards.Add(knight);
        menu.ActivableDescs.Add(Id.Knight * 16 + 1);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test == RealmLittle.Lancea)
        {
            Check(move.Action == Action.ToEndPhase && !ai.HaveSelectedCards(), "Keep the Dragon while Lancea prevents banishing");
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
            move = ai.OnSelectIdleCmd(menu);
        }
        else if (test != RealmLittle.Native && !reverse && !dragonStarter && test != RealmLittle.Ash && test != RealmLittle.Negated)
        {
            Check(move.Action == (before ? Action.ToBattlePhase : Action.ToEndPhase) && !ai.HaveSelectedCards(),
                "Preserve the Infinity board for " + test);
            return;
        }

        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Little,
            "Use S:P after battle without spending Infinity for " + test);
        // The second 533 offers only Knight after choosing Dragon from all three.
        var bodies = reverse ? new[] { knight, infinity, dragon } : new[] { dragon, infinity, knight };
        Check(ai.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, false).Single() == dragon
            && ai.OnSelectCard(new[] { knight }, 1, 1, HintMsg.LinkMaterial, true).Single() == knight,
            "Use Dragon and Knight on separate Link prompts for " + test);
        ai.CleanSelectMaterials();
        MoveFusionCard(dragon, CardLocation.Grave);
        MoveFusionCard(knight, CardLocation.Grave);
        ClientCard little = bot.ExtraDeck.Single(c => c.Id == Id.Little);
        MoveFusionCard(little, CardLocation.MonsterZone, 6);
        UpdateStats(little, 2100);
        Check(ai.OnSelectEffectYn(little, reverse ? Id.Little * 16 : -1), "Accept the S:P banish after battle for " + test);
        BeginLink(little, Id.Little * 16);
        // Dragonlord protection omits Colossus from the combined field and grave offer.
        var targets = new[] { infinity, little, bot.SpellZone[1], bot.SpellZone[2], bot.SpellZone[3] }
            .Concat(bot.Graveyard.Reverse()).Concat(enemy.Graveyard.Reverse()).ToList();
        if (reverse) targets.Reverse();
        ClientCard chosen = ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single();
        Check(chosen == enemy.Graveyard.Single(c => c.Id == Id.ThunderDragonFusion) && !ai.HaveSelectedCards(),
            "Banish the offered grave Fusion instead of Infinity for " + test);
        duel.CurrentChainInfo.Single().Targets.Add(chosen);
        Check(ai.OnSelectChain(new[] { infinity }, new[] { 0 }, new bool[1], 0) == -1 && !ai.HaveSelectedCards(),
            "Keep Infinity's negate after targeting Fusion for " + test);
        duel.SolvingChainIndex = 1;
        if (test == RealmLittle.Negated) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        Check(!ai.HaveSelectedCards(), "Leave no stale S:P selection for " + test);
    }

    private enum LinkLoad
    {
        Dust, Reversed, MainOne, NoLink, NoLoad, NoZone, Disabled, Column, Hidden, Backrow,
        Negated, NoFreshLink, MissingTarget, Lancea
    }

    private static MainPhase LinkLoadMenu(ClientCard knight, ClientCard called, ClientCard spell, bool reverse, bool little)
    {
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = duel.Phase == DuelPhase.Main1 };
        var links = new[] { Id.Spectra, Id.Camellia, Id.Genius, Id.Knuckle, Id.Little };
        if (reverse) Array.Reverse(links);
        OfferExtra(menu, links.Where(id => id != Id.Little || little).ToArray());
        foreach (ClientCard card in bot.Hand.Where(c => c.IsSpell() || c.IsTrap()))
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        foreach (ClientCard card in (reverse ? new[] { spell, called, knight } : new[] { knight, called, spell }))
        {
            if (card == null) continue;
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(card == knight ? Id.Knight * 16 + 1 : 0);
        }
        return menu;
    }

    private static void CyberloadForLittle(LinkLoad test)
    {
        // MDMDust and MDM2D 195. Both attackers have failed to remove Colossus.
        bool reverse = test == LinkLoad.Reversed;
        Start(3, Id.Luminous, test == LinkLoad.Dust ? Id.HarpiesFeatherDuster : Id.EffectVeiler, Id.InfiniteImpermanence,
            Id.Cyberload, Id.CalledByTheGrave, Id.Chimera, Id.Future, Id.Regulus, Id.Dragon, Id.Realm, Id.Core, Id.Bond,
            Id.Nachster, Id.AshBlossomJoyousSpring, Id.Wurm, Id.Herz, Id.Night, Id.Dragon);
        foreach (int id in new[] { Id.Dragon, Id.Realm, Id.Core, Id.Bond }) LeaveHand(id, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        foreach (int id in new[] { Id.Nachster, Id.AshBlossomJoyousSpring, Id.Wurm }) LeaveHand(id, CardLocation.Grave);
        foreach (int id in new[] { Id.Infinity, Id.Nova }) MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == id), CardLocation.Grave);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Removed);
        if (test == LinkLoad.Hidden) herz.Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.Night, CardLocation.Removed);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Removed);
        ClientCard regulus = LeaveHand(Id.Regulus, CardLocation.MonsterZone, 0);
        LeaveHand(Id.Chimera, CardLocation.SpellZone, 1).SetEquipTarget(regulus);
        LeaveHand(Id.Future, CardLocation.SpellZone, 2);
        ClientCard load = LeaveHand(Id.Cyberload, CardLocation.SpellZone, reverse ? 3 : 0);
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, reverse ? 0 : 3);
        load.Position = called.Position = (int)CardPosition.FaceDownDefence;
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        ClientCard rampage = bot.ExtraDeck.Single(c => c.Id == Id.Rampage);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Eternity), CardLocation.MonsterZone, 1);
        MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Dawn), CardLocation.MonsterZone, 3);
        bot.MonsterZone[3].Position = (int)CardPosition.FaceUpDefence;
        if (test == LinkLoad.NoZone)
        {
            LeaveHand(Id.Luminous, CardLocation.MonsterZone, 2);
            LeaveHand(Id.EffectVeiler, CardLocation.MonsterZone, 4);
        }
        bot.LifePoints = 5800;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 7600;
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus);
        if (test == LinkLoad.Disabled) Disable(colossus);
        if (test == LinkLoad.Backrow) duel.AddCard(CardLocation.SpellZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        foreach (int id in new[] { Id.ThunderDragonlord, 6637331 })
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
        foreach (int id in new[] { Id.BatterymanSolar, Id.BatterymanSolar, 31786629 })
            duel.AddCard(CardLocation.Removed, id, 1, -1, (int)CardPosition.FaceUpAttack);
        if (test != LinkLoad.MainOne)
        {
            duel.Phase = DuelPhase.Main2;
            regulus.Attacked = bot.MonsterZone[1].Attacked = true;
            ai.OnNewPhase();
        }
        if (test == LinkLoad.Column || test == LinkLoad.Lancea)
        {
            bool trap = test == LinkLoad.Column;
            ClientCard block = Make(trap ? Id.InfiniteImpermanence : 34267821, trap ? CardLocation.SpellZone : CardLocation.Grave);
            block.Controller = 1;
            block.Sequence = 4;
            BeginLink(block, trap ? 0 : 34267821 * 16 + 1);
            duel.SolvingChainIndex = 1;
            if (trap) ai.OnHintZone(1, 0x100 << block.Sequence);
            ai.OnChainSolved(1);
            FinishChain();
        }
        MainPhase menu = LinkLoadMenu(knight, called, test == LinkLoad.NoLoad ? null : load, reverse, test != LinkLoad.NoLink);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test != LinkLoad.Dust && !reverse && test != LinkLoad.Negated && test != LinkLoad.NoFreshLink && test != LinkLoad.MissingTarget)
        {
            Check(move.Action == (test == LinkLoad.MainOne ? Action.ToBattlePhase : Action.ToEndPhase) && !ai.HaveSelectedCards(),
                "Preserve the current field without a safe Cyberload line for " + test);
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == load && !ai.HaveSelectedCards(),
            "Use set Cyberload after battle to make S:P beside the three defenders for " + test);
        load.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(load);
        duel.SolvingChainIndex = 1;
        if (test == LinkLoad.Negated) duel.NegatedChainIndexList.Add(1);
        else
        {
            Check(ai.OnSelectCard(new[] { rampage }, 1, 1, HintMsg.SpSummon, false).Single() == rampage,
                "Use the last offered Rampage for " + test);
            var pair = reverse ? new[] { herz, dragon } : new[] { dragon, herz };
            ClientCard first = ai.OnSelectCard(pair, 1, 1, HintMsg.FusionMaterial, false).Single();
            ClientCard second = pair.Single(c => c != first);
            Check(ai.OnSelectCard(new[] { second }, 1, 1, HintMsg.FusionMaterial, false).Single() == second
                && !ai.HaveSelectedCards(), "Return both banished Dragons without a field cost for " + test);
            MoveFusionCard(first, CardLocation.Deck);
            MoveFusionCard(second, CardLocation.Deck);
            MoveFusionCard(rampage, CardLocation.MonsterZone, 2);
        }
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(load, CardLocation.Grave);
        if (test == LinkLoad.Negated)
        {
            menu = LinkLoadMenu(knight, called, null, reverse, true);
            Check(ai.OnSelectIdleCmd(menu).Action != Action.SpSummon && !ai.HaveSelectedCards(),
                "Do not link away a defender after a negated Cyberload");
            return;
        }

        menu = LinkLoadMenu(knight, called, rampage, reverse, true);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == rampage,
            "Mill before linking off Rampage for " + test);
        BeginLink(rampage);
        duel.SolvingChainIndex = 1;
        var mills = new[] { Id.Herz, Id.Nachster, Id.Core, Id.Dragon, Id.Luminous }.Select(id => Make(id, CardLocation.Deck)).ToList();
        if (reverse) mills.Reverse();
        var sent = ai.OnSelectCard(mills, 1, 2, HintMsg.ToGrave, false);
        Check(sent.Count == 2 && sent.All(mills.Contains) && sent.Any(c => c.Id == Id.Luminous) && sent.Any(c => c.Id == Id.Nachster),
            "Send the offered Luminous and Nachster for " + test);
        foreach (ClientCard card in sent) MoveFusionCard(card, CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        menu = LinkLoadMenu(knight, called, null, reverse, test != LinkLoad.NoFreshLink);
        move = ai.OnSelectIdleCmd(menu);
        if (test == LinkLoad.NoFreshLink)
        {
            Check(move.Action != Action.SpSummon && !ai.HaveSelectedCards(), "Wait for a fresh S:P offer after Rampage");
            return;
        }
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Little,
            "Use the new S:P offer after Rampage for " + test);
        var bodies = bot.GetFaceupMonsters().ToList();
        if (reverse) bodies.Reverse();
        Check(ai.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, true).Single() == knight && bodies.Remove(knight)
            && ai.OnSelectCard(bodies, 1, 1, HintMsg.LinkMaterial, true).Single() == rampage,
            "Use Knight and Rampage on distinct Link prompts for " + test);
        ai.CleanSelectMaterials();
        MoveFusionCard(rampage, CardLocation.Grave);
        MoveFusionCard(knight, CardLocation.Grave);
        ClientCard little = bot.ExtraDeck.Single(c => c.Id == Id.Little);
        MoveFusionCard(little, CardLocation.MonsterZone, 6);
        Check(ai.OnSelectEffectYn(little, reverse ? Id.Little * 16 : -1), "Accept the S:P banish for " + test);
        BeginLink(little, Id.Little * 16);
        // GameBehavior auto-cancels field-first 575 without consuming S:P's selector. The combined 503 follows.
        var targets = bot.GetFaceupMonsters().Concat(bot.GetSpells()).Concat(bot.Graveyard.Reverse()).ToList();
        if (test != LinkLoad.MissingTarget) targets.Add(colossus);
        targets.AddRange(enemy.Graveyard.Reverse());
        if (reverse) targets.Reverse();
        ClientCard chosen = ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single();
        Check((test == LinkLoad.MissingTarget ? enemy.Graveyard.Contains(chosen) : chosen == colossus)
            && !ai.HaveSelectedCards(), "Banish the offered Colossus or opposing fallback for " + test);
        FinishChain();
    }

    private enum RevMill
    {
        Native, Reversed, Successful, NoCore, AnotherDragon, DisabledNight, ActiveLord, MissingCarrier, NoBattle, Negated, Reset
    }

    private static MainPhase RevMillMenu(ClientCard rampage, bool reverse, bool battle = true)
    {
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = battle };
        var hand = bot.Hand.Where(c => c.IsSpell()).ToList();
        if (reverse) hand.Reverse();
        foreach (ClientCard card in hand)
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        if (!reverse) OfferHandEffect(menu, Id.Rev);
        if (hand.Any(c => c.Id == Id.Night)) OfferHandEffect(menu, Id.Night);
        if (rampage != null)
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(rampage);
            menu.ActivableDescs.Add(0);
        }
        if (reverse) OfferHandEffect(menu, Id.Rev);
        return menu;
    }

    private static void RevAfterStoppedMill(RevMill test)
    {
        // RevAsh and RevD have the same menu until Rampage tries to send from Deck.
        Start(2, Id.Luminous, Id.Core, Id.HarpiesFeatherDuster, Id.Rev, Id.Cyberload, Id.Night);
        bool reverse = test == RevMill.Reversed;
        ClientField enemy = duel.Fields[1];
        foreach (int id in new[] { 31786629, 31786629, Id.BatterymanSolar, Id.ThunderDragonFusion, 76218313 })
        {
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.UnionCarrier, 1, 6, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        ClientCard lord = enemy.MonsterZone[1];
        ClientCard carrier = enemy.MonsterZone[6];
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone, 2);
        ClientCard core = bot.Hand.Single(c => c.Id == Id.Core);
        ClientCard rev = bot.Hand.Single(c => c.Id == Id.Rev);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        BeginLink(luminous, Id.Luminous * 16);
        duel.CurrentChainInfo.Single().Targets.Add(lord);
        duel.SolvingChainIndex = 1;
        Disable(lord);
        ai.OnChainSolved(1);
        FinishChain();
        BeginLink(luminous, Id.Luminous * 16 + 1);
        duel.SolvingChainIndex = 1;
        MoveFusionCard(core, CardLocation.Grave);
        MoveFusionCard(luminous, CardLocation.Grave);
        MoveFusionCard(rampage, CardLocation.MonsterZone, 2);
        ai.OnChainSolved(1);
        FinishChain();

        var menu = RevMillMenu(rampage, reverse);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Night && !ai.HaveSelectedCards(),
            "Use Night before Revsystem or Rampage for " + test);
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        BeginLink(night);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        UpdateStats(rampage, 2600);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card, card.Data.Attack - 500);
        menu = RevMillMenu(rampage, reverse);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == rampage && !ai.HaveSelectedCards(),
            "Use the offered Rampage mill before Revsystem for " + test);
        if (test == RevMill.Successful)
        {
            BeginLink(rampage);
            duel.SolvingChainIndex = 1;
            ClientCard herz = Make(Id.Herz, CardLocation.Deck);
            ClientCard nachster = Make(Id.Nachster, CardLocation.Deck);
            MoveFusionCard(herz, CardLocation.Grave);
            MoveFusionCard(nachster, CardLocation.Grave);
            ai.OnChainSolved(1);
            FinishChain();
            BeginLink(herz, Id.Herz * 16 + 2);
            duel.SolvingChainIndex = 1;
            MoveFusionCard(nachster, CardLocation.Hand);
            ai.OnChainSolved(1);
            FinishChain();
            menu = RevMillMenu(null, false);
            menu.SummonableCards.Add(nachster);
            menu.MonsterSetableCards.Add(nachster);
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Summon && !ai.HaveSelectedCards(),
                "Preserve the normal summon of Nachster after the successful mill");
            return;
        }

        NegateWithAsh(rampage, 0);
        if (test == RevMill.NoCore || test == RevMill.AnotherDragon)
        {
            // Keep a legal Revsystem offer through a different Dragon.
            if (test == RevMill.NoCore) MoveFusionCard(core, CardLocation.Removed);
            MoveFusionCard(Make(Id.Dragon, CardLocation.Deck), CardLocation.Grave);
        }
        if (test == RevMill.DisabledNight)
        {
            Disable(night);
            UpdateStats(rampage);
            foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        }
        if (test == RevMill.ActiveLord) SetStatus(lord, 0);
        if (test == RevMill.MissingCarrier) duel.RemoveCard(CardLocation.MonsterZone, carrier, 1, 6);
        if (test == RevMill.Reset)
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        menu = RevMillMenu(null, reverse, test != RevMill.NoBattle);
        move = ai.OnSelectIdleCmd(menu);
        bool revive = test == RevMill.Native || reverse || test == RevMill.Negated;
        Check((move.Action == Action.Activate && menu.ActivableCards[move.Index] == rev) == revive && !ai.HaveSelectedCards(),
            "Use Revsystem after Rampage loses its extra attacks for " + test);
        if (!revive) return;

        BeginLink(LeaveHand(Id.Rev, CardLocation.SpellZone, 1));
        duel.SolvingChainIndex = 1;
        if (test == RevMill.Negated) duel.NegatedChainIndexList.Add(1);
        else
        {
            Check(ai.OnSelectCard(new[] { core }, 1, 1, HintMsg.SpSummon, false).Single() == core && !ai.HaveSelectedCards(),
                "Revive the offered grave Core for " + test);
            Check(ai.OnSelectPosition(Id.Core, new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence }) == CardPosition.FaceUpAttack,
                "Put the revived Core in attack for " + test);
            MoveFusionCard(core, CardLocation.MonsterZone, 1);
            UpdateStats(core, 900);
        }
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(rev, CardLocation.Grave);
        if (test == RevMill.Negated)
        {
            Check(bot.Graveyard.Contains(core) && !ai.HaveSelectedCards(), "No Core summon after Revsystem is negated");
            LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
            duel.Phase = DuelPhase.BattleStart;
            ai.OnNewPhase();
            AttackOffer(new[] { rampage }, new[] { lord, enemy.MonsterZone[2], carrier }, carrier,
                "Preserve the lone Rampage attack on Carrier after Revsystem is negated");
            return;
        }

        // RevAsh 60, 63, 65 and 74. No Cyberload activation was offered until the next turn.
        int[] links = { Id.Camellia, Id.Genius, Id.Knuckle, Id.Little, Id.Knight };
        if (reverse) Array.Reverse(links);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, links);
        menu.SpellSetableCards.Add(bot.Hand.Single(c => c.Id == Id.Cyberload));
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SetSpell && !ai.HaveSelectedCards(),
            "Set Cyberload before using either attacker for " + test);
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, links);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
            "Keep Rampage and Core through battle for " + test);
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        ClientCard colossus = enemy.MonsterZone[2];
        AttackOffer(new[] { core, rampage }, reverse ? new[] { carrier, colossus, lord } : new[] { lord, colossus, carrier },
            lord, "Defeat disabled Dragonlord with Rampage for " + test);
        ai.OnAttack();
        enemy.LifePoints -= 100;
        duel.RemoveCard(CardLocation.MonsterZone, lord, 1, lord.Sequence);
        duel.AddCard(CardLocation.Grave, lord, 1, -1, (int)CardPosition.FaceUpAttack, lord.RawId);
        ai.OnMove(lord, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        AttackOffer(new[] { core }, reverse ? new[] { carrier, colossus } : new[] { colossus, carrier },
            carrier, "Defeat Carrier with the revived Core for " + test);
    }

    private enum HoldRev
    {
        Native, Reversed, Three, Two, BackupSpell, BackupTrap, NoCore, NoFusion, DisabledNight,
        NoCyberload, NoRampage, DisabledInfinity, Backrow, Interrupted
    }

    private static void KeepRevForChimera(HoldRev test)
    {
        // RevD 139. Preserve the only discard while Infinity can stop the field Fusion
        // and set Cyberload can use Nachster and Herz in the next Battle Phase.
        int target = test == HoldRev.NoCore ? Id.Dragon : Id.Core;
        var cards = new[] { Id.Rev, Id.Cyberload, Id.Night, Id.Nachster, Id.Herz, target, Id.HarpiesFeatherDuster }.ToList();
        if (test == HoldRev.BackupSpell) cards.Add(Id.Repair);
        if (test == HoldRev.BackupTrap) cards.Add(Id.InfiniteImpermanence);
        Start(2, cards.ToArray());
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 5800;
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard grave = LeaveHand(target, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        if (test == HoldRev.NoRampage)
            MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Rampage), CardLocation.Removed);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        if (test == HoldRev.NoCyberload) MoveFusionCard(cyberload, CardLocation.Grave);
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        if (test == HoldRev.DisabledNight) Disable(night);
        int boost = night.IsDisabled() ? 0 : 500;
        UpdateStats(LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1), 200 + boost);
        UpdateStats(LeaveHand(Id.Herz, CardLocation.MonsterZone, 3), 100 + boost);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Nova));
        infinity.RawOverlays.AddRange(new[] { 66664204, Id.Nova, Id.ThunderDragonlord });
        UpdateStats(infinity, 2700 + boost);
        if (test == HoldRev.DisabledInfinity) Disable(infinity);
        if (test == HoldRev.Backrow)
            duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);

        if (test != HoldRev.NoFusion)
            duel.AddCard(CardLocation.Grave, Id.ThunderDragonFusion, 1, -1, (int)CardPosition.FaceUpAttack);
        foreach (int id in new[] { 76218313, 15291624, Id.UnionCarrier })
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
        // Colossus in the graveyard counts. Neither the Fusion Spell nor hidden cards count.
        if (test != HoldRev.Three && test != HoldRev.Two)
            foreach (int id in new[] { 29596581, Id.BatterymanSolar, 56713174, 6637331 })
                duel.AddCard(CardLocation.Removed, id, 1, -1, (int)CardPosition.FaceUpAttack);
        foreach (int id in new[] { Id.BatterymanSolar, 31786629 })
            duel.AddCard(CardLocation.Removed, id, 1, -1, (int)CardPosition.FaceUpAttack);
        if (test == HoldRev.Two)
            duel.AddCard(CardLocation.Removed, 0, 1, -1, (int)CardPosition.FaceDownDefence);
        else duel.AddCard(CardLocation.Removed, 31786629, 1, -1, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.Graveyard.Concat(enemy.Banished).Where(c => c.Id != 0)) UpdateStats(card);

        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
        int[] links = { Id.Camellia, Id.Genius, Id.Knuckle, Id.Knight };
        bool reverse = test == HoldRev.Reversed;
        if (reverse) Array.Reverse(links);
        OfferExtra(menu, links);
        foreach (ClientCard card in bot.Hand)
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        if (test == HoldRev.BackupSpell) OfferHandEffect(menu, Id.Repair);
        OfferHandEffect(menu, Id.Rev);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (test == HoldRev.Native || reverse || test == HoldRev.Three || test == HoldRev.Interrupted)
        {
            Check(move.Action == Action.ToEndPhase && bot.HasInHand(Id.Rev) && !ai.HaveSelectedCards(),
                "Keep Revsystem as Chimera's only discard against Thunder Dragon Fusion for " + test);
            if (test != HoldRev.Interrupted) return;
            // Re-evaluate the same offer after a disruption removes the set Fusion.
            MoveFusionCard(cyberload, CardLocation.Removed);
            move = ai.OnSelectIdleCmd(menu);
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Rev && !ai.HaveSelectedCards(),
            "Use the offered Revsystem when the reserve is unnecessary for " + test);
        BeginLink(LeaveHand(Id.Rev, CardLocation.SpellZone, 3));
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(new[] { grave }, 1, 1, HintMsg.SpSummon, false).Single() == grave && !ai.HaveSelectedCards(),
            "Use the available grave Dragon for " + test);
        FinishChain();
    }

    private enum ThunderReply
    {
        Native, Realm, Reversed, First, Rocket, LowerAttack, HigherAttack, NoCalled, NoInfinity, DisabledInfinity, Field, Unpaid,
        NegatedColumn, Missing, Interrupted, Negated, Reset
    }

    private static ClientCard PayFromHand(int id)
    {
        // The hand link is masked. The cost reveals this particular instance in the graveyard.
        duel.AddCard(CardLocation.Hand, 0, 1, 0, 0);
        ClientCard active = duel.Fields[1].Hand.Last();
        BeginLink(active, -1);
        duel.RemoveCard(CardLocation.Hand, active, 1, active.Sequence);
        duel.AddCard(CardLocation.Grave, active, 1, -1, (int)CardPosition.FaceUpAttack, id);
        UpdateStats(active);
        ai.OnMove(active, 1, (int)CardLocation.Hand, 1, (int)CardLocation.Grave);
        return active;
    }

    private static void CalledForThunderDragon(ThunderReply test)
    {
        // MDM2 and MDM8 keep Dawn, Regulus and a three-material Infinity.
        bool realm = test == ThunderReply.Realm;
        bool reverse = test == ThunderReply.Reversed;
        Start(2, Id.Luminous, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence, Id.Cyberload, Id.CalledByTheGrave,
            Id.Regulus, Id.Chimera);
        duel.Player = 1;
        bot.LifePoints = 5900;
        ClientField enemy = duel.Fields[1];
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 0);
        called.Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, realm ? 1 : 3).Position = (int)CardPosition.FaceDownDefence;
        ClientCard regulus = LeaveHand(Id.Regulus, CardLocation.MonsterZone, realm ? 1 : 0);
        ClientCard chimera = LeaveHand(Id.Chimera, CardLocation.SpellZone, realm ? 2 : 1);
        chimera.SetEquipTarget(regulus);
        ClientCard infinity = Body(Id.Infinity, 2);
        infinity.RawOverlays.AddRange(new[] { realm ? Id.Dragon : Id.Wurm, Id.Nova, Id.Knight });
        UpdateStats(infinity, 2700);
        if (test == ThunderReply.LowerAttack || test == ThunderReply.HigherAttack)
        {
            if (test == ThunderReply.LowerAttack) infinity.RawOverlays.Remove(Id.Knight);
            else infinity.RawOverlays.Add(Id.Herz);
            UpdateStats(infinity, 2100 + 200 * infinity.OverlayCount);
        }
        if (test == ThunderReply.DisabledInfinity) Disable(infinity);
        Body(Id.Dawn, 3).Position = (int)CardPosition.FaceUpDefence;
        var offers = new[] { called, regulus, infinity }.ToList();
        if (realm)
        {
            ClientCard load = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 3);
            load.Position = (int)CardPosition.FaceDownDefence;
            offers.Add(load);
        }
        else Body(Id.Eternity, 1);
        if (test == ThunderReply.Rocket)
        {
            ClientCard rocket = Body(Id.Rocket, 4);
            rocket.RawOverlays.Add(Id.Gustav);
            offers.Add(rocket);
        }
        if (test == ThunderReply.NegatedColumn)
        {
            ClientCard trap = Make(Id.InfiniteImpermanence, CardLocation.SpellZone);
            trap.Controller = 1;
            trap.Sequence = 4;
            BeginLink(trap);
            duel.SolvingChainIndex = 1;
            ai.OnHintZone(1, 0x100 << trap.Sequence);
            ai.OnChainSolved(1);
            FinishChain();
        }
        if (test == ThunderReply.NoCalled) offers.Remove(called);
        if (test == ThunderReply.NoInfinity) offers.Remove(infinity);
        if (reverse) offers.Reverse();
        Func<ClientCard> reply = () =>
        {
            int[] descs = offers.Select(c => c.Id == Id.Regulus || c.Id == Id.Rocket ? c.Id * 16 + 1 : 0).ToArray();
            int choice = ai.OnSelectChain(offers, descs, new bool[offers.Count], 0);
            return choice < 0 ? null : offers[choice];
        };

        ClientCard earlier = PayFromHand(31786629);
        if (test == ThunderReply.First)
        {
            Check(reply() == infinity && !ai.HaveSelectedCards(), "Keep Infinity's original response to a lone paid Dragon");
            return;
        }
        ClientCard ash = bot.Hand.Single(c => c.Id == Id.AshBlossomJoyousSpring);
        offers.Add(ash);
        Check(reply() == ash && !ai.HaveSelectedCards(), "Keep Ash first on the initial Thunder Dragon for " + test);
        offers.Remove(ash);
        BeginLink(ash);
        MoveFusionCard(ash, CardLocation.Grave);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();

        if (test == ThunderReply.Unpaid || test == ThunderReply.Field)
        {
            // An unrelated activation with two copies already in grave is not a paid Dragon.
            duel.AddCard(CardLocation.Grave, 31786629, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
            if (test == ThunderReply.Unpaid)
            {
                duel.AddCard(CardLocation.Hand, 0, 1, 0, 0);
                BeginLink(enemy.Hand.Single(), -1);
            }
            else
            {
                duel.AddCard(CardLocation.MonsterZone, Id.BatterymanSolar, 1, 2, (int)CardPosition.FaceUpAttack);
                UpdateStats(enemy.MonsterZone[2]);
                BeginLink(enemy.MonsterZone[2], Id.BatterymanSolar * 16);
            }
            Check(reply() == infinity && !ai.HaveSelectedCards(), "Do not infer a hand payment from grave names for " + test);
            return;
        }
        ClientCard paid = PayFromHand(31786629);
        bool useCalled = test != ThunderReply.Rocket && test != ThunderReply.NoCalled && test != ThunderReply.NoInfinity
            && test != ThunderReply.LowerAttack && test != ThunderReply.HigherAttack
            && test != ThunderReply.DisabledInfinity && test != ThunderReply.NegatedColumn;
        ClientCard expected = useCalled ? called
            : test == ThunderReply.NoInfinity || test == ThunderReply.DisabledInfinity ? regulus : infinity;
        Check(reply() == expected && !ai.HaveSelectedCards(), "Answer the second paid Thunder Dragon with " + expected.Name + " for " + test);
        if (!useCalled) return;

        if (test == ThunderReply.Reset)
        {
            FinishChain();
            duel.Turn++;
            ai.OnNewTurn();
            ai.OnNewPhase();
            Check(ai.Executor.OnSelectCard(new[] { earlier, paid }, 1, 1, HintMsg.Remove, false) == null
                && !ai.HaveSelectedCards(), "Retire the pending Thunder Dragon at chain and turn end");
            return;
        }

        called.Position = (int)CardPosition.FaceUpAttack;
        if (!reverse) BeginLink(called);
        if (test == ThunderReply.Missing)
        {
            Check(ai.OnSelectCard(new[] { earlier }, 1, 1, HintMsg.Remove, true).Count == 0,
                "Cancel a stale optional offer without the second paid Dragon");
            FinishChain();
            return;
        }
        var targets = reverse ? new[] { earlier, paid } : new[] { paid, earlier };
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single() == paid && !ai.HaveSelectedCards(),
            "Select the second paid Dragon by instance for " + test);
        if (reverse) BeginLink(called);
        duel.CurrentChainInfo.Last().Targets.Add(paid);
        if (test == ThunderReply.Interrupted)
        {
            ClientCard bystial = Make(0, CardLocation.Hand);
            bystial.Controller = 1;
            BeginLink(bystial, -1);
            duel.CurrentChainInfo.Last().Targets.Add(paid);
            duel.SolvingChainIndex = 3;
        }
        else duel.SolvingChainIndex = 2;
        if (test == ThunderReply.Negated) duel.NegatedChainIndexList.Add(2);
        else
        {
            duel.RemoveCard(CardLocation.Grave, paid, 1, paid.Sequence);
            duel.AddCard(CardLocation.Removed, paid, 1, -1, paid.Position, paid.RawId);
            ai.OnMove(paid, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
        }
        if (test == ThunderReply.Interrupted)
        {
            ClientCard bystial = duel.GetCurrentSolvingChainCard();
            duel.AddCard(CardLocation.MonsterZone, bystial, 1, 3, (int)CardPosition.FaceUpAttack, 6637331);
            ai.OnMove(bystial, 1, (int)CardLocation.Hand, 1, (int)CardLocation.MonsterZone);
            ai.OnChainSolved(3);
            duel.SolvingChainIndex = 2;
        }
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        if (test != ThunderReply.Negated && test != ThunderReply.Interrupted) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        Check(enemy.Graveyard.Contains(earlier) && infinity.OverlayCount == 3 && !ai.HaveSelectedCards()
            && ai.Executor.OnSelectCard(targets, 1, 1, HintMsg.Remove, false) == null,
            "Keep the earlier copy and Infinity's materials after " + test);
    }

    private enum AshPayment
    {
        Future, Realm, Reversed, MissingInfinity, DisabledInfinity, DisabledRegulus, LowerAttack, HigherAttack,
        Defence, NoDawn, NoTrap, Rocket, EnemyField, OtherCost, Repeat, MainTwo, Reset
    }

    private static void KeepInfinityAfterCalled(AshPayment test)
    {
        // MDM2Ash 145 and MDM8Ash 132. Our Ash is offered, but the prior Called still applies.
        bool realm = test == AshPayment.Realm;
        Start(1, new[] { Id.AshBlossomJoyousSpring, Id.Luminous, Id.InfiniteImpermanence, Id.CalledByTheGrave,
            Id.Regulus, Id.Chimera, Id.Cyberload, Id.Realm, Id.Bond, Id.Nachster, Id.Night, Id.Wurm, Id.Herz, Id.Dragon }
            .Concat(realm ? new int[0] : new[] { Id.Future, Id.Core, Id.Dragon }).ToArray());
        ClientField enemy = duel.Fields[1];
        ClientCard starter = LeaveHand(realm ? Id.Realm : Id.Future, CardLocation.SpellZone, 2);
        BeginLink(starter, realm ? 0 : Id.Future * 16);
        ClientCard paidAsh = PayFromHand(Id.AshBlossomJoyousSpring);
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 0);
        BeginLink(called);
        duel.CurrentChainInfo.Last().Targets.Add(paidAsh);
        duel.SolvingChainIndex = 3;
        duel.RemoveCard(CardLocation.Grave, paidAsh, 1, paidAsh.Sequence);
        duel.AddCard(CardLocation.Removed, paidAsh, 1, -1, paidAsh.Position, paidAsh.RawId);
        ai.OnMove(paidAsh, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
        ai.OnChainSolved(3);
        duel.NegatedChainIndexList.Add(2);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        MoveFusionCard(called, CardLocation.Grave);
        if (realm) MoveFusionCard(starter, CardLocation.Grave);
        else
        {
            foreach (int id in new[] { Id.Dragon, Id.Realm, Id.Core }) LeaveHand(id, CardLocation.Grave);
            MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Eternity), CardLocation.MonsterZone, 1);
        }
        LeaveHand(Id.Herz, realm ? CardLocation.Removed : CardLocation.Grave);
        LeaveHand(Id.Night, CardLocation.Removed);
        LeaveHand(realm ? Id.Wurm : Id.Dragon, CardLocation.Removed);
        LeaveHand(Id.Bond, CardLocation.Grave);
        LeaveHand(Id.Nachster, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        ClientCard regulus = LeaveHand(Id.Regulus, CardLocation.MonsterZone, realm ? 1 : 0);
        LeaveHand(Id.Chimera, CardLocation.SpellZone, realm ? 2 : 1).SetEquipTarget(regulus);
        ClientCard load = LeaveHand(Id.Cyberload, CardLocation.SpellZone, realm ? 1 : 0);
        ClientCard trap = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 3);
        load.Position = trap.Position = (int)CardPosition.FaceDownDefence;
        if (test == AshPayment.NoTrap) MoveFusionCard(trap, CardLocation.Grave);
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        MoveFusionCard(dawn, test == AshPayment.NoDawn ? CardLocation.Grave : CardLocation.MonsterZone, 3);
        dawn.Position = (int)CardPosition.FaceUpDefence;
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        ClientCard material = bot.Hand.Single(c => c.Id == (realm ? Id.Dragon : Id.Wurm));
        bot.Hand.Remove(material);
        infinity.RawOverlays.Add(material.RawId);
        foreach (int id in new[] { Id.Nova, Id.Knight })
        {
            bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == id));
            infinity.RawOverlays.Add(id);
        }
        UpdateStats(infinity, test == AshPayment.LowerAttack ? 2600 : test == AshPayment.HigherAttack ? 2800 : 2700);
        if (test == AshPayment.Defence) infinity.Position = (int)CardPosition.FaceUpDefence;
        if (test == AshPayment.DisabledInfinity) Disable(infinity);
        if (test == AshPayment.DisabledRegulus) Disable(regulus);
        if (test == AshPayment.Rocket) MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Rocket), CardLocation.MonsterZone, 4);
        if (test == AshPayment.EnemyField) duel.AddCard(CardLocation.MonsterZone, Id.BatterymanSolar, 1, 2, (int)CardPosition.FaceUpAttack);
        if (test == AshPayment.Repeat) duel.AddCard(CardLocation.Grave, 31786629, 1, -1, (int)CardPosition.FaceUpAttack);
        duel.Turn = 2;
        duel.Player = 1;
        bot.LifePoints = 5900;
        ai.OnNewTurn();
        duel.Phase = test == AshPayment.MainTwo ? DuelPhase.Main2 : DuelPhase.Main1;
        ai.OnNewPhase();
        ClientCard ash = bot.Hand.Single(c => c.Id == Id.AshBlossomJoyousSpring);
        var offers = new[] { ash, regulus, infinity, load }.ToList();
        if (test == AshPayment.MissingInfinity) offers.Remove(infinity);
        if (test == AshPayment.Reversed) offers.Reverse();
        Func<ClientCard> reply = () =>
        {
            int[] descs = offers.Select(c => c == regulus ? Id.Regulus * 16 + 1 : 0).ToArray();
            int choice = ai.OnSelectChain(offers, descs, new bool[offers.Count], 0);
            return choice < 0 ? null : offers[choice];
        };
        PayFromHand(test == AshPayment.OtherCost ? Id.TheBystialLubellion : 31786629);
        bool save = test == AshPayment.Future || realm || test == AshPayment.Reversed || test == AshPayment.Reset;
        ClientCard expected = save ? null : test == AshPayment.MissingInfinity || test == AshPayment.DisabledInfinity ? regulus : infinity;
        Check(reply() == expected && !ai.HaveSelectedCards(), "Keep the appropriate reply after Called for " + test);
        if (!save) return;
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        if (test == AshPayment.Reset)
        {
            duel.Turn++;
            duel.Player = 0;
            ai.OnNewTurn();
            duel.Turn++;
            duel.Player = 1;
            ai.OnNewTurn();
            ai.OnNewPhase();
            PayFromHand(31786629);
            Check(reply() == ash && !ai.HaveSelectedCards(), "Offer Ash again after Called expires");
            return;
        }
        duel.AddCard(CardLocation.MonsterZone, Id.BatterymanSolar, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard solar = enemy.MonsterZone[2];
        UpdateStats(solar);
        BeginLink(solar, Id.BatterymanSolar * 16);
        offers.Insert(1, trap);
        Check(reply() == trap && infinity.OverlayCount == 3, "Use Impermanence on the subsequent Solar for " + test);
        trap.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(trap);
        Check(ai.OnSelectCard(new[] { solar }, 1, 1, HintMsg.Disable, false).Single() == solar
            && !ai.HaveSelectedCards(), "Retain Infinity and target the offered Solar for " + test);
    }

    private enum SetReply
    {
        Native, CalledOne, CalledTwo, CalledFirst, LoadFirst, LoadReversed, HiddenSpare,
        Pair, NoCalled, NoImperm, NoLoad, FreeSlot, EmptyInfinity, DisabledInfinity, NoDawn, ExtraEternity,
        FieldWurm, BanishedWurm, DisabledWurm
    }

    private static void SetDisruption(SetReply test, bool druiswurm = false)
    {
        // MDM2 128. Only the banished Dragon and live Infinity can make the last Rampage.
        // MDM2D 131. Druiswurm banished Herz, then Infinity attached Druiswurm instead of Knight.
        string scenario = (druiswurm ? "MDM2D " : "MDM2 ") + test;
        const int called = Id.CalledByTheGrave, imperm = Id.InfiniteImpermanence, load = Id.Cyberload;
        int[] order = test == SetReply.Native ? new[] { called, imperm, load }
            : test == SetReply.CalledOne ? new[] { imperm, load, called }
            : test == SetReply.CalledTwo ? new[] { imperm, called, load }
            : test == SetReply.CalledFirst ? new[] { called, load, imperm }
            : test == SetReply.LoadReversed ? new[] { load, imperm, called }
            : new[] { load, called, imperm };
        int absent = test == SetReply.NoCalled ? called : test == SetReply.NoImperm ? imperm : test == SetReply.NoLoad ? load : 0;
        var held = new[] { Id.AshBlossomJoyousSpring }.Concat(order.Where(id => id != absent));
        Start(1, held.Concat(new[] { Id.Herz, Id.Dragon, Id.Realm, Id.Core, Id.Bond, Id.Nachster, Id.Luminous, Id.Night,
            Id.Dragon, Id.Regulus, Id.Chimera, Id.Future, Id.Wurm }).ToArray());
        LeaveHand(Id.Herz, druiswurm ? CardLocation.Removed : CardLocation.Grave);
        foreach (int id in new[] { Id.Dragon, Id.Realm, Id.Core, Id.Bond }) LeaveHand(id, CardLocation.Grave);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        LeaveHand(Id.Nachster, CardLocation.Grave);
        bool spare = !druiswurm && (test == SetReply.Pair || test == SetReply.HiddenSpare);
        ClientCard luminous = LeaveHand(Id.Luminous, spare ? CardLocation.Removed : CardLocation.Grave);
        if (test == SetReply.HiddenSpare) luminous.Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.Night, CardLocation.Removed);
        LeaveHand(Id.Dragon, CardLocation.Removed);
        ClientCard regulus = LeaveHand(Id.Regulus, CardLocation.MonsterZone, 0);
        LeaveHand(Id.Chimera, CardLocation.SpellZone, 1).SetEquipTarget(regulus);
        LeaveHand(Id.Future, test == SetReply.FreeSlot ? CardLocation.Grave : CardLocation.SpellZone,
            test == SetReply.FreeSlot ? -1 : 2);
        if (test != SetReply.ExtraEternity)
            MoveFusionCard(bot.ExtraDeck.Single(c => c.Id == Id.Eternity), CardLocation.MonsterZone, 1);
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Nova));
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        if (druiswurm) MoveFusionCard(knight, test == SetReply.Pair ? CardLocation.Grave : CardLocation.MonsterZone, 6);
        else bot.ExtraDeck.Remove(knight);
        bool fieldWurm = test == SetReply.FieldWurm || test == SetReply.DisabledWurm;
        if (fieldWurm || test == SetReply.BanishedWurm)
        {
            // The one Wurm is outside Infinity. Only its live field name adds a second spare Dragon.
            ClientCard wurm = LeaveHand(Id.Wurm, fieldWurm ? CardLocation.MonsterZone : CardLocation.Removed, 4);
            if (test == SetReply.DisabledWurm) Disable(wurm);
            if (test == SetReply.FieldWurm)
            {
                using (var stream = new MemoryStream())
                using (var writer = new BinaryWriter(stream))
                using (var reader = new BinaryReader(stream))
                {
                    writer.Write((int)Query.Alias);
                    writer.Write(Id.Dragon);
                    stream.Position = 0;
                    wurm.Update(reader, duel);
                }
            }
            Check(wurm.Id == Id.Wurm && wurm.HasSetcode(0x4093) && !wurm.HasSetcode(0x1093)
                && wurm.CurrentCode == (test == SetReply.FieldWurm ? Id.Dragon : Id.Wurm),
                "Distinguish Wurm's printed archetype from its current name for " + test);
        }
        else if (test == SetReply.EmptyInfinity) LeaveHand(Id.Wurm, CardLocation.Grave);
        else
        {
            ClientCard material = bot.Hand.Single(c => c.Id == Id.Wurm);
            bot.Hand.Remove(material);
            infinity.RawOverlays.Add(material.RawId);
        }
        if (test != SetReply.EmptyInfinity) infinity.RawOverlays.AddRange(new[] { Id.Nova, druiswurm ? 6637331 : Id.Knight });
        UpdateStats(infinity, 2100 + 200 * infinity.OverlayCount);
        if (test == SetReply.DisabledInfinity) Disable(infinity);
        ClientCard dawn = bot.ExtraDeck.Single(c => c.Id == Id.Dawn);
        if (test == SetReply.NoDawn) MoveFusionCard(dawn, CardLocation.Grave);
        else
        {
            MoveFusionCard(dawn, CardLocation.MonsterZone, 3);
            dawn.Position = (int)CardPosition.FaceUpDefence;
        }

        // With Wurm banished Infinity has only two materials and cannot beat Colossus.
        bool priority = test == SetReply.Native || test == SetReply.CalledOne || test == SetReply.CalledTwo
            || test == SetReply.CalledFirst || test == SetReply.LoadFirst || test == SetReply.LoadReversed
            || !druiswurm && (test == SetReply.HiddenSpare || test == SetReply.BanishedWurm || test == SetReply.DisabledWurm);
        int sets = 0;
        while (true)
        {
            var menu = duel.MainPhase = new MainPhase { CanEndPhase = true };
            if (druiswurm && bot.GetMonsterCount() == 5) OfferExtra(menu, Id.Spectra);
            OfferExtra(menu, Id.Camellia, Id.Genius, Id.Knuckle);
            foreach (ClientCard card in bot.Hand.Where(c => c.IsCode(called, imperm, load)))
            {
                card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
                menu.SpellSetableCards.Add(card);
            }
            ClientCard fusion = bot.Hand.SingleOrDefault(c => c.Id == load);
            if (fusion != null) OfferHandEffect(menu, load);
            MainPhaseAction move = ai.OnSelectIdleCmd(menu);
            if (bot.GetSpellCountWithoutField() == 4 || menu.SpellSetableCards.Count == 0)
            {
                Check(move.Action == Action.ToEndPhase && !ai.HaveSelectedCards() && sets == (test == SetReply.FreeSlot ? 3 : 2)
                    && (!priority || fusion != null && bot.SpellZone.Any(c => c != null && c.Id == called)
                        && bot.SpellZone.Any(c => c != null && c.Id == imperm)),
                    "Respect the four-card back row for " + scenario);
                return;
            }
            Check(move.Action == Action.SetSpell && !ai.HaveSelectedCards(), "Set a legal response for " + scenario);
            ClientCard chosen = menu.SpellSetableCards[move.Index];
            Check(priority ? chosen.IsCode(called, imperm) : chosen == menu.SpellSetableCards[0],
                "Reserve both responses over Cyberload only while protecting Infinity for " + scenario);
            int slot = Enumerable.Range(0, 5).First(i => bot.SpellZone[i] == null);
            LeaveHand(chosen.Id, CardLocation.SpellZone, slot).Position = (int)CardPosition.FaceDownDefence;
            sets++;
            if (fusion != null && fusion != chosen)
                Check(ai.OnSelectChain(new[] { fusion }, new[] { 0 }, new bool[1], 1024) == -1 && !ai.HaveSelectedCards(),
                    "Pass the Cyberload chain window for " + scenario);
        }
    }

    private enum CoreSearchReply
    {
        Native, Reversed, Missing, Disabled, NegatedCore, NoRealm, OtherLink, TwoLocks, Arrest, Expired
    }

    private static void LittleForCore(CoreSearchReply test)
    {
        // YT01 311 and MDM9E 316. Regained chains to the mandatory normal summon search.
        const int regainedId = 34090915, colossusId = 15291624;
        bool reverse = test == CoreSearchReply.Reversed;
        Start(5, test == CoreSearchReply.NoRealm
            ? new[] { Id.Core, Id.CalledByTheGrave, Id.Realm, Id.Realm, Id.Realm }
            : new[] { Id.Core, Id.CalledByTheGrave });
        ClientField enemy = duel.Fields[1];
        if (test == CoreSearchReply.Arrest || test == CoreSearchReply.Expired)
        {
            duel.AddCard(CardLocation.SpellZone, 4227096, 1, 0, (int)CardPosition.FaceUpAttack);
            ClientCard arrest = enemy.SpellZone[0];
            UpdateStats(arrest);
            BeginLink(arrest);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            duel.RemoveCard(CardLocation.SpellZone, arrest, 1, arrest.Sequence);
            duel.AddCard(CardLocation.Grave, arrest, 1, -1, arrest.Position, arrest.RawId);
            if (test == CoreSearchReply.Expired)
            {
                duel.Turn++;
                duel.Player = 1;
                ai.OnNewTurn();
                duel.Turn++;
                duel.Player = 0;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        ClientCard core = LeaveHand(Id.Core, CardLocation.MonsterZone, 1);
        ClientCard little = bot.ExtraDeck.Single(c => c.Id == Id.Little);
        MoveFusionCard(little, CardLocation.MonsterZone, 6);
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 2);
        called.Position = (int)CardPosition.FaceDownDefence;
        duel.AddCard(CardLocation.MonsterZone, colossusId, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 70369116, 1, 3, (int)CardPosition.FaceUpAttack);
        if (test == CoreSearchReply.TwoLocks)
            duel.AddCard(CardLocation.MonsterZone, 71564252, 1, 4, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetFaceupMonsters()) UpdateStats(card);
        ClientCard colossus = enemy.MonsterZone[1], titan = enemy.MonsterZone[2];
        if (test == CoreSearchReply.Disabled) Disable(colossus);
        duel.AddCard(CardLocation.Grave, Id.BystialMagnamhut, 1, -1, (int)CardPosition.FaceUpAttack);
        ClientCard target = enemy.Graveyard.Last();
        UpdateStats(target);
        duel.AddCard(CardLocation.SpellZone, regainedId, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard regained = enemy.SpellZone[2];
        UpdateStats(regained);
        BeginLink(core, Id.Core * 16);
        if (test == CoreSearchReply.NegatedCore) duel.NegatedChainIndexList.Add(1);
        BeginLink(regained, regainedId * 16 + (test == CoreSearchReply.OtherLink ? 0 : 1));
        duel.CurrentChainInfo.Last().Targets.Add(target);
        int desc = Id.Little * 16 + 1;
        var offers = reverse ? new[] { called, little } : new[] { little, called };
        int reply = ai.OnSelectChain(offers, offers.Select(c => c == little ? desc : 0).ToArray(), new bool[2], 0);
        Check(reply == Array.IndexOf(offers, little), "Use S:P in response to Regained for " + test);
        if (!reverse) BeginLink(little, desc);
        var first = reverse ? new[] { little, core } : new[] { core, little };
        var second = new[] { core }.Concat(enemy.GetFaceupMonsters()).ToList();
        if (reverse) second.Reverse();
        if (test == CoreSearchReply.Missing) second.Remove(colossus);
        ClientCard self = ai.OnSelectCard(first, 1, 1, HintMsg.Remove, false).Single();
        ClientCard other = ai.OnSelectCard(second, 1, 1, HintMsg.Remove, false).Single();
        bool unlock = test == CoreSearchReply.Native || reverse || test == CoreSearchReply.Expired;
        Check(self == little && other == (unlock ? colossus : titan) && !ai.HaveSelectedCards(),
            (unlock ? "Free Core's search by banishing Colossus for " : "Keep Titan as the S:P target for ") + test);
        if (reverse) BeginLink(little, desc);
        FinishChain();
    }

    private enum SolarReply
    {
        Native, Reversed, Negated, RealmAsh, RealmD, Three, Two, Hidden, EmptyHand, OneCard, NoFollow,
        DisabledSolar, DisabledInfinity, NoNight, OtherSpell, OtherTarget
    }

    private static void LittleForTitan(SolarReply test)
    {
        // RealmL 139. Infinity already detached, leaving only S:P offered.
        bool lone = test == SolarReply.RealmAsh || test == SolarReply.RealmD;
        bool reverse = test == SolarReply.Reversed;
        Start(3, Id.Night, Id.Realm, Id.Cyberload);
        duel.Player = 1;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 5900;
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 1);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 2);
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        ClientCard infinity = Body(Id.Infinity, 2);
        infinity.RawOverlays.AddRange(new[] { Id.Nova, Id.ThunderDragonlord });
        UpdateStats(infinity, 3000);
        ClientCard little = Body(Id.Little, 6);
        UpdateStats(little, 2100);
        if (test == SolarReply.DisabledInfinity) Disable(infinity);
        if (test == SolarReply.NoNight) Disable(night);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard colossus = enemy.MonsterZone[2];
        UpdateStats(colossus, 2100);
        foreach (int id in new[] { 31786629, 76218313, Id.AshBlossomJoyousSpring, Id.UnionCarrier, 32731036 })
        {
            if (id == Id.AshBlossomJoyousSpring && !lone) continue;
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        // Count public monsters, including both Dragons but excluding the banished Fusion.
        foreach (int id in new[] { 29596581, Id.BatterymanSolar, 56713174, 6637331, Id.BatterymanSolar, 31786629, Id.ThunderDragonFusion })
        {
            if (id == 29596581 && (test == SolarReply.Three || test == SolarReply.Two || test == SolarReply.Hidden)
                || id == 56713174 && test == SolarReply.Two) continue;
            bool hidden = id == 56713174 && test == SolarReply.Hidden;
            duel.AddCard(CardLocation.Removed, hidden ? 0 : id, 1, -1,
                (int)(hidden ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack));
            if (!hidden) UpdateStats(enemy.Banished.Last());
        }
        if (test != SolarReply.EmptyHand) duel.AddCard(CardLocation.Hand, 0, 1, 0, 0);
        if (!lone && test != SolarReply.EmptyHand && test != SolarReply.OneCard) duel.AddCard(CardLocation.Hand, 0, 1, 1, 0);
        int desc = Id.Little * 16 + 1;
        Func<int> reply = () => ai.OnSelectChain(new[] { little }, new[] { desc }, new bool[1], 0);
        if (!lone)
        {
            duel.AddCard(CardLocation.MonsterZone, Id.BatterymanSolar, 1, 1, (int)CardPosition.FaceUpAttack);
            ClientCard solar = enemy.MonsterZone[1];
            UpdateStats(solar, 1000);
            if (test == SolarReply.DisabledSolar) Disable(solar);
            BeginLink(solar, Id.BatterymanSolar * 16);
            if (test == SolarReply.Two || test == SolarReply.Hidden || test == SolarReply.EmptyHand || test == SolarReply.OneCard
                || test == SolarReply.DisabledSolar || test == SolarReply.DisabledInfinity || test == SolarReply.NoNight)
            {
                Check(reply() == 0, "Keep the original S:P response to Solar for " + test);
                return;
            }
            Check(reply() == -1 && !ai.HaveSelectedCards(), "Wait through Solar's mill for " + test);
            if (test == SolarReply.Three) return;
            duel.SolvingChainIndex = 1;
            duel.AddCard(CardLocation.Grave, 29596581, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
            ai.OnChainSolved(1);
            FinishChain();
        }

        // RealmL 141, or the lone Colossus at RealmAsh 138 and RealmD 135.
        if (test == SolarReply.NoFollow) enemy.Hand.RemoveAt(1);
        ClientCard spell = enemy.Hand.First();
        duel.RemoveCard(CardLocation.Hand, spell, 1, spell.Sequence);
        duel.AddCard(CardLocation.SpellZone, spell, 1, 2, (int)CardPosition.FaceUpAttack,
            test == SolarReply.OtherSpell ? Id.HarpiesFeatherDuster : Id.ThunderDragonFusion);
        UpdateStats(spell);
        BeginLink(spell);
        if (test == SolarReply.OtherSpell || test == SolarReply.NoFollow)
        {
            Check(reply() == 0, "Do not wait through this Spell for " + test);
            return;
        }
        ClientCard target = colossus;
        if (!lone)
        {
            Check(reply() == -1 && !ai.HaveSelectedCards(), "Wait for Titan while Solar remains for " + test);
            duel.SolvingChainIndex = 1;
            foreach (int id in new[] { 29596581, 56713174, 31786629 })
            {
                ClientCard cost = enemy.Banished.Single(c => c.Id == id);
                duel.RemoveCard(CardLocation.Removed, cost, 1, cost.Sequence);
            }
            duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 3, (int)CardPosition.FaceUpAttack);
            target = enemy.MonsterZone[3];
            UpdateStats(target, 2700);
            ai.OnChainSolved(1);
            duel.RemoveCard(CardLocation.SpellZone, spell, 1, spell.Sequence);
            duel.AddCard(CardLocation.Grave, spell, 1, -1, (int)CardPosition.FaceUpAttack, spell.RawId);
            FinishChain();
            ClientCard active = enemy.Hand.Single();
            BeginLink(active, -1);
            duel.RemoveCard(CardLocation.Hand, active, 1, active.Sequence);
            duel.AddCard(CardLocation.Grave, active, 1, -1, (int)CardPosition.FaceUpAttack, 31786629);
            UpdateStats(active);
            ai.OnMove(active, 1, (int)CardLocation.Hand, 1, (int)CardLocation.Grave);
        }
        Check(reply() == 0, "Use S:P on the live response window for " + test);
        BeginLink(little, desc);
        var first = reverse ? new[] { little, infinity } : new[] { infinity, little };
        var second = enemy.GetFaceupMonsters().Concat(new[] { infinity }).ToList();
        if (reverse) second.Reverse();
        if (test == SolarReply.OtherTarget) second = new[] { colossus }.ToList();
        ClientCard self = ai.OnSelectCard(first, 1, 1, HintMsg.Remove, false).Single();
        duel.CurrentChainInfo.Last().Targets.Add(self);
        ClientCard other = ai.OnSelectCard(second, 1, 1, HintMsg.Remove, false).Single();
        duel.CurrentChainInfo.Last().Targets.Add(other);
        Check(self == little && other == (test == SolarReply.OtherTarget ? colossus : target)
            && !ai.HaveSelectedCards(), "Select S:P then the offered threat, preserving Infinity for " + test);
        duel.SolvingChainIndex = 2;
        if (test == SolarReply.Negated) duel.NegatedChainIndexList.Add(2);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        Check(!ai.HaveSelectedCards() && ai.Executor.OnSelectCard(first, 1, 1, HintMsg.Remove, false) == null,
            "Retire both S:P selections for " + test);
    }

    private enum RealmCost
    {
        Native, Reversed, DragonStarter, ExistingTarget, HandDragon, NoDragon, NoNova, Necrovalley, Banished
    }

    private static void RealmWurmCost(RealmCost test)
    {
        bool starter = test == RealmCost.DragonStarter;
        int partner = starter ? Id.Dragon : Id.Luminous;
        var cards = new[] { partner, Id.Realm, Id.Chimera, Id.Night, Id.HarpiesFeatherDuster, Id.Cyberload, Id.Wurm }.ToList();
        if (test == RealmCost.NoDragon) cards.AddRange(new[] { Id.Dragon, Id.Dragon });
        if (test == RealmCost.ExistingTarget) cards.Add(Id.Core);
        if (test == RealmCost.HandDragon) cards.Add(Id.Dragon);
        Start(2, cards.ToArray());
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.UnionCarrier, 1, 6, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in duel.Fields[1].GetMonsters()) UpdateStats(card);
        if (!starter) Disable(duel.Fields[1].MonsterZone[1]);
        if (test == RealmCost.Necrovalley)
            duel.AddCard(CardLocation.SpellZone, 47355498, 1, 5, (int)CardPosition.FaceUpAttack);
        if (test == RealmCost.NoDragon)
            for (int i = 0; i < 2; i++) LeaveHand(Id.Dragon, CardLocation.Removed);
        if (test == RealmCost.ExistingTarget) LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        if (test == RealmCost.NoNova) MoveFusionCard(nova, CardLocation.Removed);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard body = LeaveHand(partner, CardLocation.MonsterZone, 2);
        LeaveHand(Id.Realm, CardLocation.SpellZone, 2);
        LeaveHand(Id.Chimera, CardLocation.Grave);
        ClientCard knight = bot.ExtraDeck.Single(c => c.Id == Id.Knight);
        MoveFusionCard(knight, CardLocation.MonsterZone, 6);
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.Grave);
        var menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferHandEffect(menu, Id.Night);
        foreach (ClientCard card in new[] { knight, wurm })
        {
            menu.ActivableIndexes.Add(menu.ActivableCards.Count);
            menu.ActivableCards.Add(card);
            menu.ActivableDescs.Add(card.Id * 16 + 1);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == wurm,
            "Activate Wurm before forming the Level 5 pair for " + test);

        // RealmL 58 and RealmD 55 offer only Deck cards, including the alternate printing.
        BeginLink(wurm, Id.Wurm * 16 + 1);
        var pool = new[] { Id.Herz, Id.Herz, Id.Nachster, Id.Nachster, Id.Core, Id.Core, Id.Core,
            Id.Dragon, starter ? 66664204 : Id.Dragon, 66664204 }.ToList();
        if (test == RealmCost.NoDragon) pool.RemoveAll(id => id == Id.Dragon);
        if (test == RealmCost.ExistingTarget) pool.Remove(Id.Core);
        if (test == RealmCost.Reversed) pool.Reverse();
        var offer = pool.Select(id => Make(id, CardLocation.Deck)).ToArray();
        if (test == RealmCost.HandDragon) offer[7] = bot.Hand.Single(c => c.Id == Id.Dragon);
        ClientCard paid = ai.OnSelectCard(offer, 1, 1, HintMsg.ToGrave, false).Single();
        bool fund = test == RealmCost.Native || starter || test == RealmCost.Reversed || test == RealmCost.Banished;
        // The hand Dragon keeps the existing tribute route and Herz payment.
        int wanted = test == RealmCost.HandDragon ? Id.Herz : fund ? Id.Dragon : Id.Luminous;
        Check(offer.Contains(paid) && paid.Location == CardLocation.Deck && paid.Id == wanted && !ai.HaveSelectedCards(),
            "Choose Wurm's Deck payment for " + test);
        if (test != RealmCost.Banished) return;

        // Once the only grave target is banished, Nova cannot detach to start its revival.
        MoveFusionCard(paid, CardLocation.Grave);
        MoveFusionCard(paid, CardLocation.Removed);
        duel.SolvingChainIndex = 1;
        MoveFusionCard(wurm, CardLocation.MonsterZone, 1);
        ai.OnChainSolved(1);
        FinishChain();
        foreach (ClientCard material in new[] { wurm, body })
        {
            duel.RemoveCard(CardLocation.MonsterZone, material, 0, material.Sequence);
            nova.RawOverlays.Add(material.RawId);
        }
        MoveFusionCard(nova, CardLocation.MonsterZone, 2);
        menu = duel.MainPhase = new MainPhase { CanEndPhase = true, CanBattlePhase = true };
        OfferExtra(menu, Id.Genius, Id.Infinity, Id.Little);
        OfferHandEffect(menu, Id.Night);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Infinity,
            "Rank up after the Dragon was banished and Nova's revival was absent");
        Check(ai.OnSelectCard(new[] { nova }, 1, 1, HintMsg.XyzMaterial, true).Single() == nova,
            "Use the offered Nova after interruption");
        ai.CleanSelectMaterials();
        Check(!ai.HaveSelectedCards(), "No stale Dragon selection after interruption");
    }

    private static void NovaHerzPosition()
    {
        Start(2, Id.Switchyard, Id.CalledByTheGrave, Id.Cyberload, Id.HarpiesFeatherDuster, Id.Core, Id.Herz, Id.Nachster);
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 6900;
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        Disable(enemy.MonsterZone[1]);
        ClientCard colossus = enemy.MonsterZone[2];
        LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.Cyberload, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1);
        ClientCard nova = bot.ExtraDeck.Single(c => c.Id == Id.Nova);
        MoveFusionCard(nova, CardLocation.MonsterZone, 2);
        nova.RawOverlays.Add(66664204);
        BeginLink(nova, Id.Nova * 16);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        ChainInfo link = duel.CurrentChainInfo.Single();
        link.Targets.Add(herz);
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        Func<CardPosition> choose = () => ai.Executor.OnSelectPosition(Id.Herz, positions);
        Check(choose() == 0, "Wait for Nova to resolve before choosing Herz's position");
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectPosition(Id.Herz, positions) == CardPosition.FaceUpDefence,
            "Revive Herz in defense against Colossus in Main Phase 2");
        Array.Reverse(positions);
        Check(choose() == CardPosition.FaceUpDefence && !ai.HaveSelectedPosition(),
            "Choose defense independent of the position order");
        Check(ai.Executor.OnSelectPosition(Id.Herz, new[] { CardPosition.FaceUpAttack }) == 0,
            "Do not request defense if it is absent");
        link.Targets[0] = core;
        Check(choose() == 0 && ai.Executor.OnSelectPosition(Id.Core, positions) == 0,
            "Do not apply the Herz position to another Nova target");
        link.Targets[0] = herz;
        duel.NegatedChainIndexList.Add(1);
        Check(choose() == 0, "Ignore a negated Nova revival");
        duel.NegatedChainIndexList.Clear();
        duel.Phase = DuelPhase.Main1;
        Check(choose() == 0, "Keep the original Herz position before battle");
        duel.Phase = DuelPhase.Main2;
        colossus.Position = (int)CardPosition.FaceUpDefence;
        Check(choose() == 0, "Do not change position for a defending Colossus");
        colossus.Position = (int)CardPosition.FaceUpAttack;
        Disable(colossus);
        Check(choose() == 0, "Do not change position for a disabled Colossus");
        SetStatus(colossus, 0);
        ClientCard night = Make(Id.Night, CardLocation.Deck);
        MoveFusionCard(night, CardLocation.SpellZone, 3);
        Check(choose() == 0, "Keep the existing revival position with Clockwork Night");
        MoveFusionCard(night, CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        Check(choose() == 0 && !ai.HaveSelectedPosition(), "Do not retain a position after Nova's chain");
    }

    private static void HerzMain2(int blocker, bool disabled, bool recover)
    {
        Start(6, Id.Luminous, Id.Wurm, Id.Dragon, Id.Dragon, Id.Herz);
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        LeaveHand(Id.Luminous, CardLocation.MonsterZone, 3);
        LeaveHand(Id.Wurm, CardLocation.MonsterZone, 4);
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        CardLocation zone = blocker == 82732705 ? CardLocation.SpellZone : CardLocation.MonsterZone;
        duel.AddCard(zone, blocker, 1, 1, (int)(blocker == 0 ? CardPosition.FaceDownDefence : CardPosition.FaceUpAttack));
        ClientCard card = duel.GetCard(1, zone, 1);
        if (blocker != 0) UpdateStats(card);
        if (disabled) Disable(card);
        Check(ai.OnSelectEffectYn(herz, -1) == recover && !ai.HaveSelectedCards(),
            (recover ? "Recover Dragon in Main Phase 2 against " : "Reserve Dragon for Nova in Main Phase 2 against ")
            + (disabled ? "disabled " : "") + (blocker == 0 ? "an unknown set monster" : card.Name));
        if (!recover) return;
        BeginLink(herz, Id.Herz * 16 + 2);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(new[] { dragon }, 1, 1, HintMsg.AddToHand, false).Single() == dragon,
            "Take the only offered Dragon while " + card.Name + " prevents the Nova line");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void HerzAfterNight(int blocker, bool disabled, bool material, bool recover,
        bool defense = false, bool summoned = false, bool equipped = false)
    {
        Start(6, Id.Luminous, Id.Wurm, Id.Dragon, Id.Dragon, Id.Herz, Id.Night);
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone, 3);
        ClientCard wurm = LeaveHand(Id.Wurm, CardLocation.MonsterZone, 4);
        if (summoned)
        {
            duel.LastSummonPlayer = 0;
            duel.LastSummonedCards.Add(wurm);
            ai.OnSpSummoned();
            duel.LastSummonedCards.Clear();
        }
        ClientCard dragon = LeaveHand(Id.Dragon, CardLocation.Grave);
        ClientCard night = LeaveHand(Id.Night, CardLocation.Grave);
        var backRow = new[] { 23516703, 76218313, 26586849, 5255013, 15462014, 48716527, 24348804 };
        CardLocation zone = backRow.Contains(blocker) ? CardLocation.SpellZone : CardLocation.MonsterZone;
        duel.AddCard(zone, blocker, 1, 1, (int)(defense ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack));
        ClientCard enemy = duel.GetCard(1, zone, 1);
        if (defense) luminous.Position = wurm.Position = (int)CardPosition.FaceUpDefence;
        UpdateStats(enemy);
        if (material) enemy.RawOverlays.Add(79785958); // Evilswarm Castor
        if (blocker == 76218313)
        {
            duel.AddCard(CardLocation.MonsterZone, 78193831, 1, 2, (int)CardPosition.FaceUpAttack); // Buster Blader
            ClientCard wielder = duel.Fields[1].MonsterZone[2];
            UpdateStats(wielder);
            if (equipped) enemy.SetEquipTarget(wielder);
        }
        if (disabled) Disable(enemy);

        // Night banishes itself and discards Herz before searching for an EARTH Machine.
        duel.RemoveCard(CardLocation.Grave, night, 0, night.Sequence);
        duel.AddCard(CardLocation.Removed, night, 0, 0, night.Position, night.RawId);
        ai.OnMove(night, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.Grave);
        BeginLink(night);
        duel.SolvingChainIndex = 1;
        var offers = deck.Cards.Where(c => c.HasType(CardType.Monster) && c.Attribute == (int)CardAttribute.Earth
            && c.Race == (int)CardRace.Machine).Select(c => Make(c.Id, CardLocation.Deck)).ToArray();
        ClientCard reward = ai.OnSelectCard(offers, 1, 1, HintMsg.AddToHand, false).Single();
        duel.AddCard(CardLocation.Hand, reward, 0, -1, reward.Position, reward.RawId);
        ai.OnMove(reward, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(herz, -1) == recover && !ai.HaveSelectedCards(),
            (recover ? "Recover Dragon" : "Reserve Dragon") + " after Night against "
            + (disabled ? "disabled " : "") + enemy.Name + (material ? " with material" : "")
            + (defense ? " in defense" : "") + (summoned ? " after one summon" : "") + (equipped ? " equipped" : ""));
        if (!recover) return;
        BeginLink(herz, Id.Herz * 16 + 2);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(new[] { dragon }, 1, 1, HintMsg.AddToHand, false).Single() == dragon,
            "Retrieve the sole Dragon when " + enemy.Name + " prevents Nova's revival");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum AvariceReply
    {
        Native, Reversed, Ash, NoCalled, MovedTarget, IronWall, NegatedColumn, MissingTargets
    }

    private static void CalledBeforeInfinity(AvariceReply test)
    {
        // end-no 02, turn nine. Pot needs all five targeted monsters to
        // remain in the graveyard. Save Infinity for the next activation.
        Start(9, Id.CalledByTheGrave, Id.Cyberload, Id.Core, Id.Dragon,
            test == AvariceReply.Ash ? Id.AshBlossomJoyousSpring : Id.Dragon);
        duel.Player = 1;
        bot.LifePoints = 2000;
        ClientField enemy = duel.Fields[1];
        LeaveHand(Id.Core, CardLocation.Removed);
        LeaveHand(Id.Dragon, CardLocation.MonsterZone, 1);
        ClientCard infinity = Body(Id.Infinity, 2);
        infinity.RawOverlays.AddRange(new[] { Id.Nova, 20366274 });
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 2);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        called.Position = cyberload.Position = (int)CardPosition.FaceDownDefence;
        if (test == AvariceReply.NegatedColumn)
        {
            ClientCard impermanence = Make(Id.InfiniteImpermanence, CardLocation.SpellZone);
            impermanence.Controller = 1;
            impermanence.Sequence = 2;
            BeginLink(impermanence);
            duel.SolvingChainIndex = 1;
            ai.OnHintZone(1, 0x400);
            ai.OnChainSolved(1);
            FinishChain();
        }
        if (test == AvariceReply.IronWall)
            duel.AddCard(CardLocation.SpellZone, 30459350, 1, 0, (int)CardPosition.FaceUpAttack);
        // Two separate Beast targets and an untargeted copy of Winda.
        foreach (int id in new[] { 3717252, 3717252, 95503687, 30328508, 94977269, 94977269 })
        {
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
            UpdateStats(enemy.Graveyard.Last());
        }
        var grave = enemy.Graveyard.ToArray();
        ClientCard winda = grave[5];
        ClientCard other = grave[4];
        duel.AddCard(CardLocation.SpellZone, 67169062, 1, 1, (int)CardPosition.FaceUpAttack);
        ClientCard pot = enemy.SpellZone[1];
        BeginLink(pot);
        ChainInfo link = duel.CurrentChainInfo.Single();
        foreach (ClientCard target in new[] { winda, grave[3], grave[2], grave[1], grave[0] })
        {
            if (test != AvariceReply.MissingTargets) link.Targets.Add(target);
            duel.ChainTargets.Add(target);
            duel.LastChainTargets.Add(target);
        }
        if (test == AvariceReply.MovedTarget)
        {
            duel.RemoveCard(CardLocation.Grave, winda, 1, winda.Sequence);
            duel.AddCard(CardLocation.Removed, winda, 1, 0, winda.Position, winda.RawId);
        }
        var offers = new[] { infinity, called, cyberload }.ToList();
        if (test == AvariceReply.NoCalled) offers.Remove(called);
        if (test == AvariceReply.Ash) offers.Add(bot.Hand.Single());
        bool reverse = test == AvariceReply.Reversed;
        if (reverse) offers.Reverse();
        int choice = ai.OnSelectChain(offers, new int[offers.Count], new bool[offers.Count], 0);
        bool useCalled = test == AvariceReply.Native || reverse;
        ClientCard expected = useCalled ? called : test == AvariceReply.Ash ? bot.Hand.Single() : infinity;
        Check(choice >= 0 && offers[choice] == expected && !ai.HaveSelectedCards(),
            "Answer Pot of Avarice with " + expected.Name + " for " + test);
        if (!useCalled) return;

        called.Position = (int)CardPosition.FaceUpAttack;
        if (!reverse) BeginLink(called);
        var targets = reverse ? grave.Reverse().ToArray() : grave;
        ClientCard selected = ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single();
        Check(selected == winda && selected != other && link.Targets.Contains(selected) && !ai.HaveSelectedCards(),
            "Remove the targeted Winda and leave the other copy in the graveyard");
        if (reverse) BeginLink(called);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.Grave, selected, 1, selected.Sequence);
        duel.AddCard(CardLocation.Removed, selected, 1, 0, selected.Position, selected.RawId);
        ai.OnMove(selected, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
        ai.OnChainSolved(2);
        Check(link.Targets.Count(c => enemy.Graveyard.Contains(c)) == 4 && infinity.OverlayCount == 2,
            "Leave Pot with four targets and both Infinity materials intact");
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        duel.ChainTargets.Clear();
        duel.LastChainTargets.Clear();
        duel.RemoveCard(CardLocation.SpellZone, pot, 1, pot.Sequence);
        duel.RemoveCard(CardLocation.SpellZone, called, 0, called.Sequence);
        duel.AddCard(CardLocation.Grave, pot, 1, -1, pot.Position, pot.RawId);
        duel.AddCard(CardLocation.Grave, called, 0, -1, called.Position, called.RawId);
        duel.AddCard(CardLocation.SpellZone, 44394295, 1, 2, (int)CardPosition.FaceUpAttack); // Shaddoll Fusion
        BeginLink(enemy.SpellZone[2]);
        Check(ai.OnSelectChain(new[] { cyberload, infinity }, new[] { 0, 0 }, new[] { false, false }, 0) == 1
            && !ai.HaveSelectedCards(), "Use Infinity on the next Shaddoll Fusion without a stale banish target");
        BeginLink(infinity);
        var overlays = infinity.RawOverlays.Select(id => Make(id, CardLocation.Overlay)).ToArray();
        ClientCard cost = ai.OnSelectCard(overlays, 1, 1, HintMsg.RemoveXyz, false).Single();
        Check(overlays.Contains(cost) && infinity.RawOverlays.Remove(cost.RawId) && infinity.OverlayCount == 1,
            "Detach a single offered material for Infinity's response");
        FinishChain();
    }

    private enum FusionReply
    {
        Native, Reversed, Called, NoDiscard, NoFusion, TwoMaterials, DisabledNight, OtherTarget, HiddenCore, OtherSpell,
        NegatedColumn, AdjacentColumn
    }

    private static void InfinityForFusion(FusionReply test)
    {
        const int fusionId = 95238394, magnamhutId = 33854624, solarId = 44586426;
        Start(3, Id.Switchyard, Id.Cyberload, Id.Night, Id.Nachster, Id.Herz, Id.Core);
        duel.Player = 1;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 5800;
        ClientCard core = LeaveHand(Id.Core, CardLocation.Grave);
        ClientCard rampage = bot.ExtraDeck.First(c => c.Id == Id.Rampage);
        MoveFusionCard(rampage, CardLocation.Grave);
        int column = test == FusionReply.AdjacentColumn ? 0 : 1;
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, column);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        if (test == FusionReply.DisabledNight) Disable(night);
        LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1);
        LeaveHand(Id.Herz, CardLocation.MonsterZone, 3);
        ClientCard infinity = Body(Id.Infinity, 2);
        infinity.RawOverlays.AddRange(new[] { 66664204, Id.Nova, Id.ThunderDragonlord });
        UpdateStats(infinity, 3200);
        if (test == FusionReply.NoDiscard) LeaveHand(Id.Switchyard, CardLocation.Grave);
        if (test != FusionReply.NoFusion)
            duel.AddCard(CardLocation.Grave, fusionId, 1, -1, (int)CardPosition.FaceUpAttack);
        // Two face-up banished Dragons plus Colossus in the graveyard. A face-down card is unknown.
        duel.AddCard(CardLocation.Grave, 15291624, 1, -1, (int)CardPosition.FaceUpAttack);
        foreach (int id in new[] { 31786629, 31786629, solarId })
            duel.AddCard(CardLocation.Removed, id, 1, -1, (int)CardPosition.FaceUpAttack);
        if (test == FusionReply.TwoMaterials)
        {
            enemy.Banished[1].SetId(0);
            enemy.Banished[1].Position = (int)CardPosition.FaceDownDefence;
        }
        foreach (ClientCard card in enemy.Graveyard.Concat(enemy.Banished).Where(c => c.Id != 0)) UpdateStats(card);

        if (test == FusionReply.NegatedColumn || test == FusionReply.AdjacentColumn)
        {
            // A resolved set Impermanence in opposing slot 3 negates our slot 1 for the turn.
            duel.AddCard(CardLocation.SpellZone, Id.InfiniteImpermanence, 1, 3, (int)CardPosition.FaceUpAttack);
            ClientCard trap = enemy.SpellZone[3];
            UpdateStats(trap);
            BeginLink(trap);
            duel.CurrentChainInfo.Last().Targets.Add(bot.MonsterZone[1]);
            duel.SolvingChainIndex = 1;
            Disable(bot.MonsterZone[1]);
            ai.OnHintZone(1, 0x100 << trap.Sequence);
            ai.OnChainSolved(1);
            FinishChain();
            duel.RemoveCard(CardLocation.SpellZone, trap, 1, trap.Sequence);
            duel.AddCard(CardLocation.Grave, trap, 1, -1, trap.Position, trap.RawId);
            ai.OnMove(trap, 1, (int)CardLocation.SpellZone, 1, (int)CardLocation.Grave);
        }
        var offers = new[] { infinity, cyberload }.ToList();
        if (test == FusionReply.Reversed) offers.Reverse();
        if (test == FusionReply.Called)
        {
            duel.AddCard(CardLocation.SpellZone, Id.CalledByTheGrave, 0, 3, (int)CardPosition.FaceDownDefence);
            offers.Add(bot.SpellZone[3]);
        }
        Func<ClientCard> reply = () =>
        {
            int index = ai.OnSelectChain(offers, new int[offers.Count], new bool[offers.Count], 0);
            return index < 0 ? null : offers[index];
        };
        duel.AddCard(CardLocation.Hand, Id.TheBystialLubellion, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard paid = enemy.Hand.Single();
        UpdateStats(paid);
        BeginLink(paid);
        duel.RemoveCard(CardLocation.Hand, paid, 1, paid.Sequence);
        duel.AddCard(CardLocation.Grave, paid, 1, -1, paid.Position, paid.RawId);
        ai.OnMove(paid, 1, (int)CardLocation.Hand, 1, (int)CardLocation.Grave);
        bool save = test != FusionReply.NoDiscard && test != FusionReply.NoFusion
            && test != FusionReply.TwoMaterials && test != FusionReply.DisabledNight
            && test != FusionReply.NegatedColumn;
        ClientCard expected = test == FusionReply.Called ? bot.SpellZone[3] : save ? null : infinity;
        Check(reply() == expected && !ai.HaveSelectedCards(),
            (save && expected == null ? "Reserve Infinity through the paid Lubellion for "
                : "Keep the original Lubellion response for ") + test);
        if (expected != null) return;
        FinishChain();

        duel.AddCard(CardLocation.Hand, magnamhutId, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard magnamhut = enemy.Hand.Single();
        UpdateStats(magnamhut);
        BeginLink(magnamhut);
        bool other = test == FusionReply.OtherTarget;
        duel.CurrentChainInfo.Last().Targets.Add(other ? rampage : core);
        Check(reply() == (other ? infinity : null), "Distinguish Magnamhut's actual grave target for " + test);
        if (other) return;
        MoveFusionCard(core, CardLocation.Removed);
        duel.RemoveCard(CardLocation.Hand, magnamhut, 1, magnamhut.Sequence);
        duel.AddCard(CardLocation.MonsterZone, magnamhut, 1, 2, magnamhut.Position, magnamhut.RawId);
        UpdateStats(magnamhut, 2000);
        FinishChain();
        bool hidden = test == FusionReply.HiddenCore;
        if (hidden) core.Position = (int)CardPosition.FaceDownDefence;
        BeginLink(magnamhut);
        Check(reply() == (hidden ? infinity : null), "Recheck the banished Core before Magnamhut's field trigger for " + test);
        if (hidden) return;
        FinishChain();
        duel.AddCard(CardLocation.MonsterZone, solarId, 1, 1, (int)CardPosition.FaceUpAttack);
        ClientCard solar = enemy.MonsterZone[1];
        UpdateStats(solar, 1000);
        BeginLink(solar, solarId * 16);
        Check(reply() == null && !ai.HaveSelectedCards(), "Pass the Solar mill without paying Infinity for " + test);
        FinishChain();
        if (test == FusionReply.OtherSpell)
        {
            duel.AddCard(CardLocation.SpellZone, 12580477, 1, 2, (int)CardPosition.FaceUpAttack); // Raigeki
            BeginLink(enemy.SpellZone[2]);
            Check(reply() == infinity, "Keep Infinity available for unrelated removal");
            return;
        }
        foreach (ClientCard body in new[] { solar, magnamhut })
        {
            duel.RemoveCard(CardLocation.MonsterZone, body, 1, body.Sequence);
            duel.AddCard(CardLocation.Grave, body, 1, -1, body.Position, body.RawId);
            ai.OnMove(body, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        }
        duel.AddCard(CardLocation.MonsterZone, 50277355, 1, 5, (int)CardPosition.FaceUpAttack); // Cross-Sheep
        UpdateStats(enemy.MonsterZone[5], 200);
        ClientCard search = enemy.Graveyard.Single(c => c.Id == fusionId);
        BeginLink(search);
        duel.RemoveCard(CardLocation.Grave, search, 1, search.Sequence);
        duel.AddCard(CardLocation.Removed, search, 1, -1, search.Position, search.RawId);
        ai.OnMove(search, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
        Check(reply() == null && infinity.OverlayCount == 3 && !ai.HaveSelectedCards(),
            "Wait through Thunder Dragon Fusion's paid grave search for " + test);
        FinishChain();
        duel.AddCard(CardLocation.SpellZone, fusionId, 1, 2, (int)CardPosition.FaceUpAttack);
        BeginLink(enemy.SpellZone[2]);
        Check(reply() == infinity, "Negate the Spell Zone Fusion with the same description for " + test);
        BeginLink(infinity);
        var materials = infinity.RawOverlays.Select(id => Make(id, CardLocation.Overlay)).ToArray();
        ClientCard cost = ai.OnSelectCard(materials, 1, 1, HintMsg.RemoveXyz, false).Single();
        Check(materials.Contains(cost) && infinity.RawOverlays.Remove(cost.RawId)
            && infinity.OverlayCount == 2 && !ai.HaveSelectedCards(), "Detach exactly one offered material for " + test);
        FinishChain();
    }

    private enum TitanCyberload
    {
        Native, Reversed, Night, MissingFusion, MissingEternity, BanishedCore, DisabledTitan,
        DisabledColossus, Late, WrongCost, Unpaid, WrongPhase, Negated
    }

    private static void CyberloadBeforeTitan(TitanCyberload test)
    {
        const int thunderDragon = 31786629;
        Start(3, Id.Switchyard, Id.Cyberload, Id.Nachster, Id.Herz, Id.Core,
            Id.HarpiesFeatherDuster, Id.CalledByTheGrave, Id.Luminous);
        duel.Player = 1;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 6900;
        bool reverse = test == TitanCyberload.Reversed;
        if (test == TitanCyberload.WrongPhase) duel.Phase = DuelPhase.Main2;
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        LeaveHand(Id.Core, test == TitanCyberload.BanishedCore ? CardLocation.Removed : CardLocation.Grave);
        if (test != TitanCyberload.MissingFusion)
            MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        LeaveHand(Id.CalledByTheGrave, CardLocation.Grave);
        LeaveHand(Id.Luminous, CardLocation.Grave);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        if (test == TitanCyberload.Night) MoveFusionCard(Make(Id.Night, CardLocation.Deck), CardLocation.SpellZone, 2);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.MonsterZone, 3);
        if (reverse) herz.Position = (int)CardPosition.FaceUpDefence;
        ClientCard infinity = bot.ExtraDeck.Single(c => c.Id == Id.Infinity);
        MoveFusionCard(infinity, CardLocation.MonsterZone, 2);
        infinity.RawOverlays.AddRange(new[] { Id.Nova, Id.ThunderDragonlord });
        UpdateStats(infinity, 2500);
        ClientCard eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        if (test == TitanCyberload.MissingEternity) MoveFusionCard(eternity, CardLocation.Removed);
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        if (test == TitanCyberload.DisabledTitan) Disable(enemy.MonsterZone[1]);
        if (test == TitanCyberload.DisabledColossus) Disable(enemy.MonsterZone[2]);

        // The hand effect has already paid its own card when Cyberload is offered.
        if (test == TitanCyberload.Unpaid) duel.AddCard(CardLocation.Grave, thunderDragon, 1, -1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Hand, test == TitanCyberload.WrongCost ? 20318029 : thunderDragon,
            1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard paid = enemy.Hand.Single();
        UpdateStats(paid);
        BeginLink(paid, reverse ? -1 : 0);
        duel.RemoveCard(CardLocation.Hand, paid, 1, paid.Sequence);
        CardLocation cost = test == TitanCyberload.Unpaid ? CardLocation.Removed : CardLocation.Grave;
        duel.AddCard(cost, paid, 1, -1, paid.Position, paid.RawId);
        ai.OnMove(paid, 1, (int)CardLocation.Hand, 1, (int)cost);
        if (test == TitanCyberload.Late) BeginLink(enemy.MonsterZone[1], Id.ThunderDragonTitan * 16);
        bool respond = test == TitanCyberload.Native || reverse || test == TitanCyberload.Negated;
        Check(ai.OnSelectChain(new[] { cyberload }, new[] { 0 }, new bool[1], 0) == (respond ? 0 : -1)
            && !ai.HaveSelectedCards(), "Take the link before Titan only for the paid Thunder Dragon for " + test);
        if (!respond) return;

        cyberload.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(cyberload);
        duel.SolvingChainIndex = 2;
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (test == TitanCyberload.Negated) duel.NegatedChainIndexList.Add(2);
        else
        {
            ClientCard rampage = bot.ExtraDeck.Single(c => c.Id == Id.Rampage);
            var choices = reverse ? new[] { eternity, rampage } : new[] { rampage, eternity };
            Check(ai.OnSelectCard(choices, 1, 1, HintMsg.SpSummon, false).Single() == eternity,
                "Choose the offered Eternity before Titan for " + test);
            var bodies = new[] { nachster, infinity, herz }.ToList();
            if (reverse) bodies.Reverse();
            foreach (ClientCard body in new[] { nachster, herz, infinity })
            {
                Check(ai.OnSelectCard(bodies.ToArray(), 1, 1, HintMsg.FusionMaterial, false).Single() == body,
                    "Use the offered " + body.Name + " for Eternity for " + test);
                bodies.Remove(body);
            }
            if (reverse) Array.Reverse(positions);
            Check(ai.OnSelectPosition(Id.Eternity, positions) == CardPosition.FaceUpDefence && !ai.HaveSelectedCards(),
                "Place Eternity in defense before Titan for " + test);
        }
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        Check(ai.Executor.OnSelectPosition(Id.Eternity, positions) == 0 && !ai.HaveSelectedPosition(),
            "End the Eternity position choice before Thunder Dragon resolves for " + test);
        ai.OnChainSolved(1);
        FinishChain();
    }

    private enum BattleLoad
    {
        Native, Reversed, OneThreat, EqualPower, LiveHerz, DisabledNight, NoRampage, Chained, LostHerz, LostNight, Negated,
        BanishNight, BanishCyberload, ReturnNachster, Judgment
    }

    private static void InterruptedCyberload(BattleLoad test, ClientCard cyberload, ClientCard night,
        ClientCard nachster, ClientCard herz, ClientCard core, ClientCard rampage, ClientCard eternity)
    {
        bool banishNight = test == BattleLoad.BanishNight;
        bool bounce = test == BattleLoad.ReturnNachster;
        bool negate = test == BattleLoad.Judgment;
        // CL2 is Cosmic Cyclone, Compulsory Evacuation Device or Solemn Judgment.
        int response = negate ? 41420027 : bounce ? 94192409 : 8267140;
        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.SpellZone, response, 1, 0, (int)CardPosition.FaceUpAttack);
        BeginLink(enemy.SpellZone[0]);
        if (!negate) duel.CurrentChainInfo.Last().Targets.Add(bounce ? nachster : banishNight ? night : cyberload);
        if (negate) enemy.LifePoints /= 2;
        else if (!bounce) enemy.LifePoints -= 1000;
        duel.SolvingChainIndex = 2;
        if (negate)
        {
            duel.NegatedChainIndexList.Add(1);
            MoveFusionCard(cyberload, CardLocation.Grave);
        }
        else if (bounce) MoveFusionCard(nachster, CardLocation.Hand);
        else MoveFusionCard(banishNight ? night : cyberload, CardLocation.Removed);
        if (banishNight)
            foreach (ClientCard card in enemy.GetMonsters().Concat(bot.GetMonsters())) UpdateStats(card);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (!negate)
        {
            // With Night banished, 4000 DEF covers the restored 2400/2400/3000 attackers.
            var extra = bounce ? new[] { rampage } : new[] { rampage, eternity };
            ClientCard fusion = banishNight ? eternity : rampage;
            Check(ai.OnSelectCard(extra, 1, 1, HintMsg.SpSummon, false).Single() == fusion,
                "Recheck the offered Fusion after Cyberload is interrupted by " + test);
            var bodies = (bounce ? new[] { core, herz } : new[] { core, herz, nachster }).ToList();
            int required = banishNight ? 3 : 2;
            for (int i = 0; i < required; i++)
            {
                ClientCard picked = ai.OnSelectCard(bodies.ToArray(), 1, 1, HintMsg.FusionMaterial, false).Single();
                Check(bodies.Remove(picked) && (banishNight || bounce || picked != core),
                    "Use a distinct offered Cyberload material " + (i + 1) + " for " + test);
            }
            if (bodies.Count != 0)
                Check(ai.OnSelectCard(bodies, 0, 1, HintMsg.FusionMaterial, true).Count == 0,
                    "Do not spend banished Core after Cyberload itself leaves the field");
            CardPosition expected = banishNight ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack;
            Check(ai.OnSelectPosition(fusion.Id, positions) == expected && !ai.HaveSelectedPosition(),
                "Place the surviving Cyberload Fusion for " + test);
        }
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.Executor.OnSelectPosition(Id.Eternity, positions) == 0
            && ai.Executor.OnSelectPosition(Id.Rampage, positions) == 0 && !ai.HaveSelectedPosition()
            && !ai.HaveSelectedCards(), "Retire all interrupted Cyberload choices for " + test);
    }

    private static void CyberloadAtBattleStart(BattleLoad test)
    {
        Start(3, Id.Switchyard, Id.Cyberload, Id.Night, Id.Nachster, Id.Herz, Id.Core);
        duel.Player = 1;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = 5800;
        ClientCard core = LeaveHand(Id.Core, CardLocation.Removed);
        ClientCard cyberload = LeaveHand(Id.Cyberload, CardLocation.SpellZone, 1);
        cyberload.Position = (int)CardPosition.FaceDownDefence;
        ClientCard night = LeaveHand(Id.Night, CardLocation.SpellZone, 2);
        if (test == BattleLoad.DisabledNight) Disable(night);
        ClientCard nachster = LeaveHand(Id.Nachster, CardLocation.MonsterZone, 1);
        ClientCard herz = LeaveHand(Id.Herz, CardLocation.MonsterZone, 3);
        Disable(nachster);
        if (test != BattleLoad.LiveHerz) Disable(herz);
        MoveFusionCard(bot.ExtraDeck.First(c => c.Id == Id.Rampage), CardLocation.Grave);
        ClientCard rampage = bot.ExtraDeck.Single(c => c.Id == Id.Rampage);
        ClientCard eternity = bot.ExtraDeck.Single(c => c.Id == Id.Eternity);
        if (test == BattleLoad.NoRampage) MoveFusionCard(rampage, CardLocation.Grave);
        if (test == BattleLoad.LostNight) MoveFusionCard(eternity, CardLocation.Grave);
        CardPosition roar = test == BattleLoad.OneThreat ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack;
        duel.AddCard(CardLocation.MonsterZone, 29596581, 1, 2, (int)roar);
        duel.AddCard(CardLocation.MonsterZone, 29596581, 1, 3, (int)roar);
        duel.AddCard(CardLocation.MonsterZone, 98127546, 1, 5, (int)CardPosition.FaceUpAttack);
        int boost = night.IsDisabled() ? 0 : 500;
        foreach (ClientCard card in bot.GetMonsters()) UpdateStats(card, card.Data.Attack + boost);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card, card.Data.Attack - boost);
        if (test == BattleLoad.EqualPower) UpdateStats(enemy.MonsterZone[5], 2600);

        Func<int, int> offer = timing => ai.OnSelectChain(new[] { cyberload }, new[] { 0 }, new bool[1], timing);
        if (test == BattleLoad.Native)
            Check(offer(4) == -1 && !ai.HaveSelectedCards(), "Keep set Cyberload until the opposing Battle Phase");
        duel.Phase = DuelPhase.BattleStart;
        ai.OnNewPhase();
        if (test == BattleLoad.Chained)
        {
            duel.AddCard(CardLocation.SpellZone, 14087893, 1, 0, (int)CardPosition.FaceUpAttack); // Book of Moon
            BeginLink(enemy.SpellZone[0]);
            duel.CurrentChainInfo.Last().Targets.Add(herz);
        }
        bool lost = test == BattleLoad.LostHerz;
        bool reverse = test == BattleLoad.Reversed;
        bool interrupted = test == BattleLoad.BanishNight || test == BattleLoad.BanishCyberload
            || test == BattleLoad.ReturnNachster || test == BattleLoad.Judgment;
        bool activate = test == BattleLoad.Native || reverse || lost || interrupted
            || test == BattleLoad.LostNight || test == BattleLoad.Negated;
        Check(offer(8) == (activate ? 0 : -1) && !ai.HaveSelectedCards(),
            (activate ? "Protect the two disabled Machines with Battle Start Cyberload for "
                : "Keep Cyberload set at Battle Start for ") + test);
        if (!activate) return;

        cyberload.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(cyberload);
        if (interrupted)
        {
            InterruptedCyberload(test, cyberload, night, nachster, herz, core, rampage, eternity);
            return;
        }
        if (lost)
        {
            duel.AddCard(CardLocation.SpellZone, 94192409, 1, 0, (int)CardPosition.FaceUpAttack); // Compulsory Evacuation Device
            BeginLink(enemy.SpellZone[0]);
            duel.CurrentChainInfo.Last().Targets.Add(herz);
            duel.SolvingChainIndex = 2;
            MoveFusionCard(herz, CardLocation.Hand);
            ai.OnChainSolved(2);
        }
        duel.SolvingChainIndex = 1;
        if (test == BattleLoad.LostNight)
        {
            MoveFusionCard(night, CardLocation.Grave);
            foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        }
        var extra = lost || test == BattleLoad.LostNight ? new[] { rampage }
            : reverse ? new[] { eternity, rampage } : new[] { rampage, eternity };
        if (test == BattleLoad.Negated)
        {
            duel.NegatedChainIndexList.Add(1);
            Check(ai.Executor.OnSelectCard(extra, 1, 1, HintMsg.SpSummon, false) == null && !ai.HaveSelectedCards(),
                "A negated Cyberload owns no Fusion choices");
            ai.OnChainSolved(1);
            FinishChain();
            return;
        }
        Check(ai.OnSelectCard(extra, 1, 1, HintMsg.SpSummon, false).Single() == rampage,
            "Select the offered Rampage at resolution for " + test);
        var bodies = lost ? new[] { core, nachster } : reverse ? new[] { core, herz, nachster } : new[] { nachster, herz, core };
        var rest = bodies.Where(c => c != nachster).ToArray();
        Check(ai.OnSelectCard(bodies, 1, 1, HintMsg.FusionMaterial, false).Single() == nachster
            && ai.OnSelectCard(rest, 1, 1, HintMsg.FusionMaterial, false).Single() == (lost ? core : herz),
            "Use the disabled pair or replace the missing Herz with banished Core for " + test);
        if (!lost)
            Check(ai.OnSelectCard(new[] { core }, 0, 1, HintMsg.FusionMaterial, true).Count == 0,
                "Finish the Fusion without shuffling an unnecessary third card for " + test);
        var positions = new[] { CardPosition.FaceUpDefence, CardPosition.FaceUpAttack };
        CardPosition expected = test == BattleLoad.LostNight ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack;
        Check(ai.Executor.OnSelectPosition(Id.Rampage, positions) == expected && !ai.HaveSelectedCards(),
            "Recheck the attack values before placing Rampage for " + test);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.Executor.OnSelectPosition(Id.Rampage, positions) == 0
            && ai.Executor.OnSelectCard(rest, 1, 1, HintMsg.FusionMaterial, false) == null,
            "Retire the Cyberload material and position choices after resolution for " + test);
    }

    private enum MatrixReply
    {
        Paid, Reversed, Unknown, Missing, Banished, Night, OtherTarget, DisabledTitan, Late, Necrovalley,
        NoCore, HiddenLuminous, NegatedLuminous, NegatedMatrix
    }

    private static void CalledForMatrix(MatrixReply test)
    {
        // Titan must chain directly to the hand effect. Called can take that link before Titan does.
        const int matrix = 20318029;
        Start(2, Id.Luminous, test == MatrixReply.NoCore ? Id.Switchyard : Id.Core,
            Id.HarpiesFeatherDuster, Id.CalledByTheGrave, Id.Cyberload, Id.Night);
        LeaveHand(Id.HarpiesFeatherDuster, CardLocation.Grave);
        ClientField enemy = duel.Fields[1];
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonlord, 1, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, 15291624, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.ThunderDragonTitan, 1, 3, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.MonsterZone, Id.UnionCarrier, 1, 6, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.GetMonsters()) UpdateStats(card);
        ClientCard titan = enemy.MonsterZone[3];
        if (test == MatrixReply.Necrovalley)
            duel.AddCard(CardLocation.SpellZone, 47355498, 1, 5, (int)CardPosition.FaceUpAttack);
        if (test == MatrixReply.Night)
            BeginLink(LeaveHand(Id.Night, CardLocation.SpellZone, 2));
        else
        {
            ClientCard luminous = LeaveHand(Id.Luminous, CardLocation.MonsterZone, 2);
            BeginLink(luminous, Id.Luminous * 16);
            if (test == MatrixReply.HiddenLuminous)
            {
                luminous.Position = (int)CardPosition.FaceDownDefence;
                Body(Id.Luminous, 4);
            }
            if (test == MatrixReply.DisabledTitan) Disable(titan);
            var targets = new[] { enemy.MonsterZone[1], titan, enemy.MonsterZone[6] };
            if (test == MatrixReply.Reversed) Array.Reverse(targets);
            ClientCard target = test == MatrixReply.OtherTarget ? targets[0] : titan;
            if (test == MatrixReply.Paid || test == MatrixReply.Reversed)
                Check(ai.OnSelectCard(targets, 1, 1, HintMsg.Disable, false).Single() == titan,
                    "Disable the offered Titan before Matrix for " + test);
            duel.CurrentChainInfo.Last().Targets.Add(target);
        }

        // Snapshot the hand activation before the same physical card moves for cost.
        foreach (int id in new[] { Id.BatterymanSolar, Id.ThunderDragonFusion, 31786629, Id.ThunderDragonFusion, 76218313 })
            duel.AddCard(CardLocation.Grave, id, 1, -1, (int)CardPosition.FaceUpAttack);
        if (test != MatrixReply.Paid) duel.AddCard(CardLocation.Grave, matrix, 1, -1, (int)CardPosition.FaceUpAttack);
        foreach (ClientCard card in enemy.Graveyard) UpdateStats(card);
        duel.AddCard(CardLocation.Hand, matrix, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard paid = enemy.Hand.Single();
        UpdateStats(paid);
        BeginLink(paid, test == MatrixReply.Unknown ? -1 : matrix * 16);
        CardLocation cost = test == MatrixReply.Banished ? CardLocation.Removed : CardLocation.Grave;
        duel.RemoveCard(CardLocation.Hand, paid, 1, paid.Sequence);
        duel.AddCard(cost, paid, 1, -1, paid.Position, paid.RawId);
        ai.OnMove(paid, 1, (int)CardLocation.Hand, 1, (int)cost);
        duel.CurrentChainInfo.Last().Targets.Add(enemy.MonsterZone[2]);
        if (test == MatrixReply.NegatedLuminous) duel.NegatedChainIndexList.Add(1);
        if (test == MatrixReply.NegatedMatrix) duel.NegatedChainIndexList.Add(2);
        if (test == MatrixReply.Late) BeginLink(titan, Id.ThunderDragonTitan * 16);
        ClientCard called = bot.Hand.Single(c => c.Id == Id.CalledByTheGrave);
        bool respond = test == MatrixReply.Paid || test == MatrixReply.Reversed
            || test == MatrixReply.Unknown || test == MatrixReply.Missing;
        Check(ai.OnSelectChain(new[] { called }, new[] { 0 }, new bool[1], 0) == (respond ? 0 : -1)
            && !ai.HaveSelectedCards(), "Use hand Called only before Titan can chain to Matrix for " + test);
        if (!respond) return;

        MoveFusionCard(called, CardLocation.SpellZone, 2);
        if (test != MatrixReply.Reversed) BeginLink(called);
        var offers = enemy.Graveyard.Where(c => c.IsMonster()).ToList();
        if (test == MatrixReply.Missing)
        {
            offers.Remove(paid);
            Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, true).Count == 0,
                "Cancel an optional prompt without the paid Matrix even with another copy present");
            return;
        }
        if (test != MatrixReply.Reversed) offers.Reverse();
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single() == paid && !ai.HaveSelectedCards(),
            "Banish the paid Matrix with Called for " + test);
        if (test == MatrixReply.Reversed) BeginLink(called);
        duel.CurrentChainInfo.Last().Targets.Add(paid);
        FinishChain();
        Check(ai.Executor.OnSelectCard(offers, 1, 1, HintMsg.Remove, false) == null,
            "Do not retain a Matrix target after the chain for " + test);
    }

    private enum LubellionReply
    {
        Paid, Reversed, Unknown, Ash, Field, NoCalled, NoInfinity, DisabledInfinity, NegatedColumn, Missing, Interrupted
    }

    private static void CalledForLubellion(LubellionReply test)
    {
        // The hand ignition sends its own card as cost. The field ignition has the same description.
        const int lubellion = 32731036;
        Start(3, Id.CalledByTheGrave, test == LubellionReply.Ash ? Id.AshBlossomJoyousSpring : Id.Core);
        duel.Player = 1;
        ClientField enemy = duel.Fields[1];
        ClientCard infinity = Body(Id.Infinity, 2);
        if (test != LubellionReply.NoInfinity) infinity.RawOverlays.AddRange(new[] { Id.Nova, Id.Rampage });
        if (test == LubellionReply.DisabledInfinity) Disable(infinity);
        ClientCard called = LeaveHand(Id.CalledByTheGrave, CardLocation.SpellZone, 2);
        called.Position = (int)CardPosition.FaceDownDefence;
        if (test == LubellionReply.NegatedColumn)
        {
            ClientCard trap = Make(Id.InfiniteImpermanence, CardLocation.SpellZone);
            trap.Controller = 1;
            trap.Sequence = 2;
            BeginLink(trap);
            duel.SolvingChainIndex = 1;
            ai.OnHintZone(1, 0x400);
            ai.OnChainSolved(1);
            FinishChain();
        }

        duel.AddCard(CardLocation.Grave, lubellion, 1, -1, (int)CardPosition.FaceUpAttack);
        ClientCard other = enemy.Graveyard.Single();
        UpdateStats(other);
        bool field = test == LubellionReply.Field;
        CardLocation source = field ? CardLocation.MonsterZone : CardLocation.Hand;
        duel.AddCard(source, lubellion, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard active = duel.GetCard(1, source, 0);
        UpdateStats(active);
        BeginLink(active, test == LubellionReply.Unknown ? -1 : 0);
        if (!field)
        {
            duel.RemoveCard(CardLocation.Hand, active, 1, active.Sequence);
            duel.AddCard(CardLocation.Grave, active, 1, -1, active.Position, active.RawId);
            ai.OnMove(active, 1, (int)CardLocation.Hand, 1, (int)CardLocation.Grave);
        }
        bool reverse = test == LubellionReply.Reversed;
        var offers = new[] { infinity, called }.ToList();
        if (test == LubellionReply.NoCalled) offers.Remove(called);
        if (test == LubellionReply.NoInfinity) offers.Remove(infinity);
        if (test == LubellionReply.Ash) offers.Add(bot.Hand.Single());
        if (reverse) offers.Reverse();
        int answer = ai.OnSelectChain(offers, new int[offers.Count], new bool[offers.Count], 0);
        if (test == LubellionReply.NoInfinity || test == LubellionReply.DisabledInfinity)
        {
            Check(answer == -1 && !ai.HaveSelectedCards(), "Do not replace an unavailable Infinity for " + test);
            return;
        }
        bool useCalled = !field && test != LubellionReply.Ash && test != LubellionReply.NoCalled
            && test != LubellionReply.NegatedColumn;
        ClientCard expected = useCalled ? called : test == LubellionReply.Ash ? bot.Hand.Single() : infinity;
        Check(answer >= 0 && offers[answer] == expected && !ai.HaveSelectedCards(),
            "Answer The Bystial Lubellion with " + expected.Name + " for " + test);
        if (!useCalled) return;

        called.Position = (int)CardPosition.FaceUpAttack;
        if (!reverse) BeginLink(called);
        if (test == LubellionReply.Missing)
        {
            Check(ai.OnSelectCard(new[] { other }, 1, 1, HintMsg.Remove, true).Count == 0,
                "Cancel a stale optional offer that omits the paid Lubellion");
            FinishChain();
            return;
        }
        var targets = reverse ? new[] { active, other } : new[] { other, active };
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.Remove, false).Single() == active && !ai.HaveSelectedCards(),
            "Banish the paid instance instead of the earlier Lubellion for " + test);
        if (reverse) BeginLink(called);
        duel.CurrentChainInfo.Last().Targets.Add(active);
        bool interrupted = test == LubellionReply.Interrupted;
        if (interrupted)
        {
            ClientCard druiswurm = Make(6637331, CardLocation.Hand);
            druiswurm.Controller = 1;
            BeginLink(druiswurm);
            duel.CurrentChainInfo.Last().Targets.Add(active);
            duel.SolvingChainIndex = 3;
        }
        else duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.Grave, active, 1, active.Sequence);
        duel.AddCard(CardLocation.Removed, active, 1, -1, active.Position, active.RawId);
        ai.OnMove(active, 1, (int)CardLocation.Grave, 1, (int)CardLocation.Removed);
        if (interrupted)
        {
            ClientCard druiswurm = duel.GetCurrentSolvingChainCard();
            duel.AddCard(CardLocation.MonsterZone, druiswurm, 1, 3, druiswurm.Position, druiswurm.RawId);
            ai.OnMove(druiswurm, 1, (int)CardLocation.Hand, 1, (int)CardLocation.MonsterZone);
            ai.OnChainSolved(3);
            duel.SolvingChainIndex = 2;
        }
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        if (!interrupted) duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, called, 0, called.Sequence);
        duel.AddCard(CardLocation.Grave, called, 0, -1, called.Position, called.RawId);
        ai.OnMove(called, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        Check(enemy.Graveyard.Contains(other) && infinity.OverlayCount == 2 && !ai.HaveSelectedCards()
            && ai.Executor.OnSelectCard(new[] { other }, 1, 1, HintMsg.Remove, false) == null,
            "Leave the other Lubellion and both Infinity materials after " + test);
        duel.AddCard(CardLocation.SpellZone, 1475311, 1, 1, (int)CardPosition.FaceUpAttack); // Allure of Darkness
        BeginLink(enemy.SpellZone[1]);
        Check(ai.OnSelectChain(new[] { infinity }, new[] { 0 }, new[] { false }, 0) == 0,
            "Keep Infinity available for the next opposing effect after " + test);
        FinishChain();
    }

    private static void BudgetChecks()
    {
        Start(1, Id.Future, Id.Core);
        Type type = ai.Executor.GetType();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var gate = (SemaphoreSlim)type.GetField("SearchSlots", flags).GetValue(null);
        int limit = (int)type.GetField("DeadlineMs", flags).GetRawConstantValue();
        int permits = gate.CurrentCount;
        int held = 0;
        try
        {
            while (gate.Wait(0)) held++;
            var watch = Stopwatch.StartNew();
            Action fallback = StarterOffer(Id.Future).Action;
            watch.Stop();
            Check(held > 0 && watch.ElapsedMilliseconds >= limit / 2 && watch.ElapsedMilliseconds < limit + 500
                && type.GetField("choice", flags).GetValue(ai.Executor) == null && fallback == Action.Activate,
                "Saturated search returns a tactical fallback within the queue budget (" + watch.ElapsedMilliseconds + " ms)");
            Check(gate.CurrentCount == 0, "A timed out waiter releases no foreign permit");
        }
        finally
        {
            if (held > 0) gate.Release(held);
        }
        Check(StarterOffer(Id.Future).Action == Action.Activate && gate.CurrentCount == permits
            && type.GetField("choice", flags).GetValue(ai.Executor) != null,
            "An admitted search returns its permit and a real plan");
        var original = Stopwatch.StartNew();
        var offers = type.GetField("observedOffers", flags).GetValue(ai.Executor);
        var position = type.GetMethod("Observe", flags).Invoke(ai.Executor, null);
        Thread.Sleep(limit + 15);
        object expired = type.GetMethod("Search", flags).Invoke(null,
            new object[] { position, offers, false, original, CancellationToken.None });
        Check(expired == null, "Later search phases honor the original elapsed budget");

        // Install a real but unconnected client before the executor subscribes.
        var connection = new YGOClient();
        typeof(GameClient).GetProperty("Connection").SetValue(ai.Game, connection, null);
        ai.Executor = DecksManager.Instantiate(ai, duel);
        ai.OnNewTurn();
        Check(StarterOffer(Id.Future).Action == Action.Activate, "Plan before the connection retires");
        connection.Close();
        connection.Update();
        var cancellation = (CancellationTokenSource)type.GetField("disconnected", flags).GetValue(ai.Executor);
        Check(cancellation.IsCancellationRequested && ai.OnSelectIdleCmd(duel.MainPhase).Action == Action.ToEndPhase
            && !ai.HaveSelectedCards() && gate.CurrentCount == permits,
            "Disconnect cancels replay of the cached menu without leaking selections or permits");
        Start(1, Id.Future, Id.Core);
        Check(StarterOffer(Id.Future).Action == Action.Activate && gate.CurrentCount == permits,
            "A new duel plans independently of the disconnected one");
    }

    private static int Main(string[] args)
    {
        if (args.Length != 2) return 2;
        Config.Load(new string[0]);
        NamedCardsManager.Init(args[0]);
        DecksManager.Init();
        deck = Deck.Load(args[1]);
        Check(DecksManager.HasDeck("CyberDragonFusion") && deck != null && deck.Cards.Count == 43
            && deck.ExtraCards.Count == 15, "CyberDragonFusion registration and 43/15 list");
        BondChecks();
        LittleKnightChecks();
        LinkChoice(false);
        LinkChoice(true);
        CostRecovery();
        MaterialPrompts();
        AdditionalNormal();
        ConvexChecks();
        InterruptedSearch();
        OpposingTurn();
        ContactChecks();
        ContactMaterials();
        DawnCost();
        BattleChecks();
        StarterChecks();
        FutureOrigin(false, false);
        FutureOrigin(true, false);
        FutureOrigin(false, true);
        FutureOrigin(true, true);
        RemovalChecks();
        foreach (DusterBoard test in Enum.GetValues(typeof(DusterBoard)))
            DusterBeforeLuminous(test);
        PreserveCombatAfterLink();
        KnightAfterRevival();
        KnightAfterNegation();
        KnightLimits();
        RepairForCore(1);
        RepairForCore(3);
        RepairColumn(false);
        RepairColumn(true);
        CoreRecovery();
        CoreAfterNachster(false);
        CoreAfterNachster(true);
        RampageTargets(true);
        RampageTargets(false);
        RampageLimits();
        LuminousMaterials(0);
        LuminousMaterials(2);
        LuminousMaterials(3);
        LuminousBeforeNachster(false);
        LuminousBeforeNachster(true);
        NachsterRevival(Id.Dragon);
        NachsterRevival(Id.Luminous);
        NachsterRevival(Id.Herz);
        MirrorForceResponses(false);
        MirrorForceResponses(true);
        BattleBeforeDawn(false);
        BattleBeforeDawn(true);
        DawnTimingLimits();
        LuminousDisableLimits();
        foreach (LockedCore test in Enum.GetValues(typeof(LockedCore)))
            RampageBeforeCore(test);
        foreach (ColossusRevival test in Enum.GetValues(typeof(ColossusRevival)))
            NachsterAgainstColossus(test);
        foreach (TitanRevival test in Enum.GetValues(typeof(TitanRevival)))
            NachsterAgainstTitan(test);
        foreach (TitanLink test in Enum.GetValues(typeof(TitanLink)))
            KnightBeforeLittle(test);
        foreach (TitanRecovery test in Enum.GetValues(typeof(TitanRecovery)))
            HerzAfterTitan(test);
        foreach (RevsystemFinish test in Enum.GetValues(typeof(RevsystemFinish)))
            RevsystemFromCore(test);
        foreach (DragonFinish test in Enum.GetValues(typeof(DragonFinish)))
            DragonFromCore(test);
        BondRampageMaterials(false, 0);
        BondRampageMaterials(true, 0);
        BondRampageMaterials(false, 3);
        foreach (BondEquip test in Enum.GetValues(typeof(BondEquip))) RegulusBeforeBond(test);
        foreach (BondWurm test in Enum.GetValues(typeof(BondWurm))) LeaveWurmForNova(test);
        CoreUnderWinda(false, false);
        CoreUnderWinda(true, true);
        CoreUnderWinda(true, false);
        WindaBeforeFusion(false, true, true);
        WindaBeforeFusion(true, false, false);
        WindaBeforeFusion(true, true, false);
        WindaBeforeFusion(true, true, true);
        WindaBeforeWurm(false, true);
        WindaBeforeWurm(false, false);
        WindaBeforeWurm(true, false);
        foreach (DragonChoice test in Enum.GetValues(typeof(DragonChoice)))
            CoreBeforeDragon(test);
        foreach (LinkuribohBattle test in Enum.GetValues(typeof(LinkuribohBattle)))
            LittleBeforeRampage(test);
        foreach (WindaTrap test in Enum.GetValues(typeof(WindaTrap)))
            ImpermanenceAfterChimera(test);
        foreach (int spare in new[] { Id.HarpiesFeatherDuster, Id.Switchyard, Id.Disablaster })
        {
            HerzBeforeNova(HerzRecovery.SaveDragon, spare, spare == Id.Switchyard);
            HerzBeforeNova(HerzRecovery.DeckDragon, spare, spare == Id.Disablaster);
        }
        HerzBeforeNova(HerzRecovery.AnotherTarget, Id.HarpiesFeatherDuster, false);
        HerzBeforeNova(HerzRecovery.MissingNova, Id.HarpiesFeatherDuster, false);
        HerzBeforeNova(HerzRecovery.WrongLevel, Id.HarpiesFeatherDuster, false);
        HerzBeforeNova(HerzRecovery.SkillDrain, Id.HarpiesFeatherDuster, false);
        EternityGraveTrigger();
        EternityDragonPosition();
        foreach (RevLoad test in Enum.GetValues(typeof(RevLoad))) CyberloadAfterRevsystem(test);
        EternityAgainstUnicorn();
        foreach (NovaDisable test in Enum.GetValues(typeof(NovaDisable))) ImpermanenceForNova(test);
        foreach (NovaRevival test in Enum.GetValues(typeof(NovaRevival))) NachsterForNova(test);
        foreach (NovaBoost test in Enum.GetValues(typeof(NovaBoost))) RevivedNovaBoost(test);
        foreach (LittleRemoval test in Enum.GetValues(typeof(LittleRemoval))) LittleAfterKnight(test);
        foreach (RealmPair test in Enum.GetValues(typeof(RealmPair))) RealmNovaBeforeKnight(test);
        foreach (RealmNight test in Enum.GetValues(typeof(RealmNight))) NightAfterInfinity(test);
        foreach (CoreNight test in Enum.GetValues(typeof(CoreNight))) NightWithChimera(test);
        foreach (RealmLittle test in Enum.GetValues(typeof(RealmLittle))) LittleAfterInfinity(test);
        foreach (LinkLoad test in Enum.GetValues(typeof(LinkLoad))) CyberloadForLittle(test);
        foreach (RevMill test in Enum.GetValues(typeof(RevMill))) RevAfterStoppedMill(test);
        foreach (HoldRev test in Enum.GetValues(typeof(HoldRev))) KeepRevForChimera(test);
        foreach (ThunderReply test in Enum.GetValues(typeof(ThunderReply))) CalledForThunderDragon(test);
        foreach (AshPayment test in Enum.GetValues(typeof(AshPayment))) KeepInfinityAfterCalled(test);
        foreach (SetReply test in Enum.GetValues(typeof(SetReply)))
        {
            SetDisruption(test);
            if (test != SetReply.HiddenSpare && test != SetReply.FieldWurm && test != SetReply.DisabledWurm)
                SetDisruption(test, true);
        }
        foreach (CoreSearchReply test in Enum.GetValues(typeof(CoreSearchReply))) LittleForCore(test);
        foreach (SolarReply test in Enum.GetValues(typeof(SolarReply))) LittleForTitan(test);
        foreach (RealmCost test in Enum.GetValues(typeof(RealmCost))) RealmWurmCost(test);
        NovaHerzPosition();
        HerzMain2(42009836, false, true); // Fossil Dyna Pachycephalo
        HerzMain2(47084486, false, true); // Vanity's Fiend
        HerzMain2(59509952, false, true); // Archlord Kristya
        HerzMain2(72634965, false, true); // Vanity's Ruler
        HerzMain2(41855169, false, true); // Jowgen the Spiritualist
        HerzMain2(86099788, false, true); // The Last Warrior from Another Planet
        HerzMain2(12435193, false, true); // Koa'ki Meiru Drago
        // Nova and Cyber Dragon are both LIGHT, so Heavens permits both summons.
        HerzMain2(10963799, false, true); // Barrier Statue of the Torrent
        HerzMain2(19740112, false, true); // Barrier Statue of the Drought
        HerzMain2(47961808, false, true); // Barrier Statue of the Inferno
        HerzMain2(73356503, false, true); // Barrier Statue of the Stormwinds
        HerzMain2(84478195, false, true); // Barrier Statue of the Abyss
        HerzMain2(46145256, false, false); // Barrier Statue of the Heavens
        HerzMain2(94977269, false, true); // El Shaddoll Winda
        HerzMain2(94977269, true, false);
        HerzMain2(42009836, true, false);
        HerzMain2(72634965, true, false);
        HerzMain2(82732705, true, false); // Skill Drain
        HerzMain2(0, false, false);
        // Amorphage Sloth, Amorphage Goliath, Nekroz of Unicore, Evilswarm Ophion and Ally of Justice Quarantine.
        foreach (int blocker in new[] { 32687071, 69072185, 89463537, 91279700, 72845813 })
        {
            HerzAfterNight(blocker, false, blocker == 91279700, true);
            HerzAfterNight(blocker, true, blocker == 91279700, false);
        }
        HerzAfterNight(91279700, false, false, false);
        HerzAfterNight(46145256, false, false, false); // Barrier Statue of the Heavens
        HerzAfterNight(90590303, false, false, true, defense: true); // Number 41: Bagooska
        HerzAfterNight(90590303, false, false, false);
        HerzAfterNight(90590303, true, false, false, defense: true);
        // Summon Limit must leave room for both Nova and the revived Dragon.
        HerzAfterNight(23516703, false, false, true, summoned: true);
        HerzAfterNight(23516703, false, false, false);
        HerzAfterNight(23516703, true, false, false, summoned: true);
        HerzAfterNight(76218313, false, false, true, equipped: true); // Dragon Buster Destruction Sword
        HerzAfterNight(76218313, false, false, false);
        HerzAfterNight(76218313, true, false, false, equipped: true);
        // Royal Prison, Zefra Path, Hollow Giants, The Monarchs Erupt, Lose 1 Turn and Ursarctic Septentrion.
        foreach (int blocker in new[] { 26586849, 5255013, 15462014, 48716527, 24348804, 53087962 })
        {
            HerzAfterNight(blocker, false, false, true);
            HerzAfterNight(blocker, true, false, false);
        }
        foreach (AvariceReply test in Enum.GetValues(typeof(AvariceReply)))
            CalledBeforeInfinity(test);
        foreach (FusionReply test in Enum.GetValues(typeof(FusionReply)))
            InfinityForFusion(test);
        foreach (TitanCyberload test in Enum.GetValues(typeof(TitanCyberload)))
            CyberloadBeforeTitan(test);
        foreach (BattleLoad test in Enum.GetValues(typeof(BattleLoad)))
            CyberloadAtBattleStart(test);
        foreach (MatrixReply test in Enum.GetValues(typeof(MatrixReply)))
            CalledForMatrix(test);
        foreach (LubellionReply test in Enum.GetValues(typeof(LubellionReply)))
            CalledForLubellion(test);
        BudgetChecks();
        Console.WriteLine("Passed {0} CyberDragonFusion checks.", checks);
        return 0;
    }
}
