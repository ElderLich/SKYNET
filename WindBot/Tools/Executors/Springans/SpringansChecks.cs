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
using YGOSharp.Network;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;
using Id = WindBot.Game.AI.Decks.SpringansExecutor.CardId;
using Action = WindBot.Game.MainPhaseAction.MainAction;

// Synthetic legal offers. Run against the Standard CDB and AI_Springans.ydk.
internal static class SpringansChecks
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
    private static void UpdateStats(ClientCard card)
    {
        NamedCard data = card.Data;
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        using (var reader = new BinaryReader(stream))
        {
            writer.Write((int)(Query.Type | Query.Level | Query.Rank | Query.Race | Query.Attribute
                | Query.Attack | Query.Defence | Query.BaseAttack | Query.BaseDefence | Query.Link));
            writer.Write(data.Type);
            writer.Write(data.HasType(CardType.Xyz) || data.HasType(CardType.Link) ? 0 : data.Level);
            writer.Write(data.HasType(CardType.Xyz) ? data.Level : 0);
            writer.Write(data.Attribute);
            writer.Write(data.Race);
            writer.Write(data.Attack);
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
        ai = new GameAI(new GameClient(new WindBotInfo { Chat = false, Deck = "Springans", Dialog = "default" }), duel);
        ai.Executor = DecksManager.Instantiate(ai, duel);
        ai.OnNewTurn();
        ai.OnNewPhase();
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

    private static ClientCard LeaveHand(int id, CardLocation destination, int slot = 0)
    {
        ClientCard card = bot.Hand.First(c => c.Id == id);
        bot.Hand.Remove(card);
        duel.AddCard(destination, card, 0, slot, (int)CardPosition.FaceUpAttack, card.RawId);
        ai.OnMove(card, 0, (int)CardLocation.Hand, 0, (int)destination);
        return card;
    }

    private static void OfferHandEffect(MainPhase menu, int id, int desc = 0)
    {
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(bot.Hand.First(c => c.Id == id));
        menu.ActivableDescs.Add(desc);
    }

    private static ClientCard DeckCard(int id)
    {
        ClientCard card = Make(id, CardLocation.Deck);
        UpdateStats(card);
        return card;
    }

    private static ClientCard Opponent(int id, int slot, bool defense = false)
    {
        ClientCard card = Make(id, CardLocation.MonsterZone);
        UpdateStats(card);
        card.Controller = 1;
        card.Sequence = slot;
        card.Position = (int)(defense ? CardPosition.FaceUpDefence : CardPosition.FaceUpAttack);
        duel.Fields[1].MonsterZone[slot] = card;
        return card;
    }

    private static MainPhase Menu()
    {
        return duel.MainPhase = new MainPhase
        {
            CanEndPhase = true,
            CanBattlePhase = duel.Turn > 1 && duel.Phase == DuelPhase.Main1
        };
    }

    private static void OfferEffect(MainPhase menu, ClientCard source, int desc)
    {
        menu.ActivableIndexes.Add(menu.ActivableCards.Count);
        menu.ActivableCards.Add(source);
        menu.ActivableDescs.Add(desc);
    }

    private static void Normal(MainPhase menu, params int[] ids)
    {
        foreach (int id in ids)
        {
            ClientCard card = bot.Hand.First(c => c.Id == id && !menu.SummonableCards.Contains(c));
            card.ActionIndex[(int)Action.Summon] = menu.SummonableCards.Count;
            menu.SummonableCards.Add(card);
        }
    }

    private static void StartWatch()
    {
        Start(1, Id.Watch, Id.Booty, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring);
    }

    private static MainPhaseAction WatchMenu()
    {
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Booty);
        OfferHandEffect(menu, Id.Watch);
        return ai.OnSelectIdleCmd(menu);
    }

    private static void FieldAccess()
    {
        StartWatch();
        MainPhaseAction action = WatchMenu();
        Check(action.Action == Action.Activate && action.Index == 1 && !ai.HaveSelectedCards(),
            "Use Watch before Booty with no field spell");
        BeginLink(LeaveHand(Id.Watch, CardLocation.SpellZone));
        duel.SolvingChainIndex = 1;
        ClientCard field = DeckCard(Id.Golgonda);
        var selected = ai.OnSelectCard(new[] { field }, 1, 1, HintMsg.AddToHand, false);
        Check(selected.Single() == field, "Take the offered Golgonda");
        duel.AddCard(CardLocation.Hand, field, 0, bot.Hand.Count, field.Position, field.RawId);
        ai.OnMove(field, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Booty);
        OfferHandEffect(menu, Id.Golgonda);
        action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.Activate && action.Index == 1, "Preserve Booty as the Golgonda discard");

        StartWatch();
        ClientCard droll = Make(94145021, CardLocation.Grave);
        droll.Controller = 1;
        BeginLink(droll);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        // Droll removes the search from the menu. Booty can still place the field directly.
        menu = Menu();
        OfferHandEffect(menu, Id.Booty);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Play Booty when Droll prevents Watch");
        ClientCard booty = LeaveHand(Id.Booty, CardLocation.SpellZone);
        menu = Menu();
        OfferEffect(menu, booty, Id.Booty * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Resolve the face-up Booty effect under Droll");
        BeginLink(booty, Id.Booty * 16 + 1);
        duel.SolvingChainIndex = 1;
        field = DeckCard(Id.Golgonda);
        Check(ai.OnSelectCard(new[] { field }, 1, 1, HintMsg.ToField, false).Single() == field,
            "Place Golgonda from the Deck without adding to hand");
    }

    private static void WatchAfterGolgonda(string scenario)
    {
        // A previous line used Champion, Gung-Ho and one Merrymaker.
        var grave = new[] { Id.Brothers, Id.SpringKitt, Id.Captain }.ToList();
        if (scenario == "last monster") grave.AddRange(new[] { Id.SpringKitt, Id.Rockey });
        Start(4, new[] { Id.Watch, Id.Booty, Id.Golgonda }.Concat(grave).ToArray());
        foreach (int id in grave) LeaveHand(id, CardLocation.Grave);
        ExtraGrave(Id.Merrymaker);
        ExtraGrave(Id.Champion);
        ExtraGrave(Id.GungHo);
        bot.LifePoints = 7300;
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 1);
        Opponent(Id.Sifr, 3);
        ClientCard blazar = scenario == "Blazar" ? Opponent(21123811, 2) : null;
        bool reversed = scenario == "reversed";
        MainPhase menu = Menu();
        if (reversed) OfferEffect(menu, field, Id.Golgonda * 16);
        OfferHandEffect(menu, Id.Booty);
        OfferHandEffect(menu, Id.Watch);
        if (!reversed) OfferEffect(menu, field, Id.Golgonda * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field && !ai.HaveSelectedCards(),
            "Keep the live Golgonda ignition ahead of Watch, " + scenario);
        if (!reversed) BeginLink(field, Id.Golgonda * 16);
        var costs = bot.Hand.ToArray();
        if (reversed) Array.Reverse(costs);
        ClientCard booty = bot.Hand.Single(c => c.Id == Id.Booty);
        Check(ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single() == booty && !ai.HaveSelectedCards(),
            "Pay Booty and preserve Watch for the surviving field, " + scenario);
        LeaveHand(Id.Booty, CardLocation.Grave);
        if (reversed) BeginLink(field, Id.Golgonda * 16);
        BeginLink(ultimate, Id.UltimateSpirit * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        // A negated activation can end without a solved callback for link one.
        FinishChain();
        if (scenario == "reset")
        {
            duel.Turn = 6;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        menu = Menu();
        OfferHandEffect(menu, Id.Watch);
        if (scenario == "reset") OfferEffect(menu, field, Id.Golgonda * 16);
        move = ai.OnSelectIdleCmd(menu);
        if (scenario == "reset")
        {
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field && !ai.HaveSelectedCards(),
                "Use the refreshed field with Watch as its sole discard");
            return;
        }
        if (scenario == "last monster")
        {
            // Watch could search a spare Golgonda but cannot add and send two monsters.
            Check(move.Action != Action.Activate && !ai.HaveSelectedCards(),
                "Save Watch when only its redundant field search is available");
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Watch && !ai.HaveSelectedCards(),
            "Use Watch after Ultimate Spirit stopped the paid Golgonda, " + scenario);
        ClientCard watch = LeaveHand(Id.Watch, CardLocation.SpellZone);
        BeginLink(watch);
        if (blazar != null)
        {
            BeginLink(blazar, blazar.Id * 16);
            duel.RemoveCard(CardLocation.MonsterZone, blazar, 1, blazar.Sequence);
            duel.AddCard(CardLocation.Removed, blazar, 1, 0, blazar.Position, blazar.Id);
            duel.SolvingChainIndex = 2;
            duel.NegatedChainIndexList.Add(1);
            duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
            duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
            ai.OnChainSolved(2);
            FinishChain();
            Check(bot.Hand.Count == 0 && bot.Graveyard.Contains(booty) && bot.GetFieldSpellCard() == field
                && !ai.HaveSelectedCards(), "Blazar stops Watch without returning the payment or queuing a search");
            return;
        }
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Choose Watch's monster search on the surviving field, " + scenario);
        var options = new[] { DeckCard(Id.SpringKitt), DeckCard(Id.Rockey), DeckCard(Id.Rockey) };
        if (reversed) Array.Reverse(options);
        ClientCard found = ai.OnSelectCard(options, 1, 1, HintMsg.AddToHand, false).Single();
        Check(options.Contains(found) && found.Id == Id.Rockey && !ai.HaveSelectedCards(),
            "Add an offered Rockey with Watch, " + scenario);
        duel.AddCard(CardLocation.Hand, found, 0, 0, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        var remaining = options.Where(c => c != found).ToArray();
        ClientCard sent = ai.OnSelectCard(remaining, 1, 1, HintMsg.ToGrave, false).Single();
        Check(sent == remaining.Single(c => c.Id == Id.Rockey) && !ai.HaveSelectedCards(),
            "Send the other offered Rockey without reusing the search, " + scenario);
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        Normal(menu, Id.Rockey);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == found && !ai.HaveSelectedCards(),
            "Normal Summon Watch's Rockey with Springans Kitt in the graveyard, " + scenario);
    }

    private static void WatchBeforeRockey(string scenario)
    {
        bool reversed = scenario == "reversed";
        var hand = new[] { Id.Golgonda, Id.Watch, Id.Fraktall, Id.Watch, Id.Rockey, Id.InfiniteImpermanence }.ToList();
        if (scenario == "Kitt") hand.Add(Id.SpringKitt);
        Start(scenario == "Kitt" ? 4 : 2, hand.ToArray());
        if (scenario == "Kitt") LeaveHand(Id.SpringKitt, CardLocation.Grave);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        ClientCard magia = Opponent(Id.Magia, 4);
        Opponent(Id.Sifr, 1);
        Opponent(Id.UltimateSpirit, 3);
        ClientCard first = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        BeginLink(first);
        BeginLink(magia, Id.Magia * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        duel.RemoveCard(CardLocation.SpellZone, first, 0, 5);
        duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
        ai.OnChainSolved(2);
        FinishChain();
        if (scenario == "Droll") ResolveSetup(new ClientCard(94145021, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        MainPhase menu = Menu();
        Normal(menu, Id.Rockey);
        ClientCard rockey = menu.SummonableCards.Single();
        menu.MonsterSetableCards.Add(rockey);
        var watches = bot.Hand.Where(c => c.Id == Id.Watch).ToArray();
        if (reversed) Array.Reverse(watches);
        foreach (ClientCard copy in watches)
        {
            copy.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(copy);
            if (scenario != "Droll") OfferEffect(menu, copy, 0);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (scenario == "Droll" || scenario == "Kitt")
        {
            Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == rockey && !ai.HaveSelectedCards(),
                "Keep Rockey's normal summon after the first field falls, " + scenario);
            return;
        }
        Check(move.Action == Action.Activate && watches.Contains(menu.ActivableCards[move.Index]) && !ai.HaveSelectedCards(),
            "Use Watch before exposing Rockey to Magia, " + scenario);
        ClientCard watch = menu.ActivableCards[move.Index];
        ClientCard spare = watches.Single(c => c != watch);
        duel.RemoveCard(CardLocation.Hand, watch, 0, watch.Sequence);
        duel.AddCard(CardLocation.SpellZone, watch, 0, 0, (int)CardPosition.FaceUpAttack, watch.Id);
        ai.OnMove(watch, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        if (scenario == "Ash")
        {
            NegateWithAsh(watch, 0);
            duel.RemoveCard(CardLocation.SpellZone, watch, 0, 0);
            duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
            menu = Menu();
            Normal(menu, Id.Rockey);
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Summon && bot.Hand.Contains(spare) && !ai.HaveSelectedCards(),
                "Use the preserved normal summon after Ash stops Watch");
            return;
        }
        // Majesty destroys Watch but does not negate its replacement search.
        BeginLink(watch);
        duel.AddCard(CardLocation.Grave, Id.BlueEyes, 1, 0, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.SpellZone, Id.Majesty, 1, 0, (int)CardPosition.FaceUpAttack);
        BeginLink(duel.Fields[1].SpellZone[0], Id.Majesty * 16);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, 0);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        var fields = new[] { DeckCard(Id.Golgonda), DeckCard(Id.Golgonda) };
        ClientCard field = ai.OnSelectCard(fields, 1, 1, HintMsg.AddToHand, false).Single();
        Check(fields.Contains(field) && !ai.HaveSelectedCards(), "Resolve the destroyed Watch's field search, " + scenario);
        duel.AddCard(CardLocation.Hand, field, 0, bot.Hand.Count, field.Position, field.Id);
        ai.OnMove(field, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        Normal(menu, Id.Rockey);
        OfferHandEffect(menu, Id.Golgonda);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Play the replacement field before Rockey, " + scenario);
        LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        menu = Menu();
        Normal(menu, Id.Rockey);
        OfferEffect(menu, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use the replacement field's ignition, " + scenario);
        if (!reversed) BeginLink(field, Id.Golgonda * 16);
        var costs = reversed ? new[] { rockey, spare } : new[] { spare, rockey };
        Check(ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single() == rockey && !ai.HaveSelectedCards(),
            "Pay Rockey to protect Merrymaker and keep the unused Watch, " + scenario);
    }

    private static void LoseFirstGolgonda(string scenario, int spare, int body, bool exposed = false)
    {
        int[] hand = { Id.Golgonda, Id.Booty, Id.Fraktall, spare, body, Id.InfiniteImpermanence };
        if (spare != Id.Watch && scenario == "reversed") Array.Reverse(hand);
        if (scenario == "grave Kitt" || scenario == "one Kitt") hand = hand.Concat(new[] { Id.SpringKitt }).ToArray();
        Start(2, hand);
        if (scenario == "grave Kitt") LeaveHand(Id.SpringKitt, CardLocation.Grave);
        if (scenario == "one Kitt") LeaveHand(Id.SpringKitt, CardLocation.Removed);
        Opponent(Id.BlueEyes, 0, true);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        Opponent(Id.Tyrant, 2);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 3, true);
        ClientCard magia = Opponent(Id.Magia, 4);
        if (spare != Id.Watch) duel.AddCard(CardLocation.SpellZone, Id.TrueLight, 1, 2, (int)CardPosition.FaceUpAttack);
        if (scenario != "no set")
        {
            int slot = spare == Id.Hammer ? 4 : spare == Id.Tally ? 0 : 3;
            duel.AddCard(CardLocation.SpellZone, 0, 1, spare == Id.Watch ? 0 : 1, (int)CardPosition.FaceDownDefence);
            duel.AddCard(CardLocation.SpellZone, 0, 1, slot, (int)CardPosition.FaceDownDefence);
        }
        // Fraktall and Impermanence have drawn the two Synchro responses.
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        if (scenario != "live Ultimate") ResolveSetup(ultimate, 1);
        BeginLink(sifr, Id.Sifr * 16);
        duel.SolvingChainIndex = 1;
        if (exposed) duel.CurrentChainInfo.Last().Targets.Add(sifr);
        ai.OnChainSolved(1);
        FinishChain();
        ClientCard first = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        BeginLink(first);
        BeginLink(magia, scenario == "unknown response" ? -1 : Id.Magia * 16 + 1);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.SpellZone, first, 0, 5);
        duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
        ai.OnChainSolved(2);
        FinishChain();
        if (scenario == "spent") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
    }

    private static void TwinBooty(string scenario, int body = Id.Brothers)
    {
        LoseFirstGolgonda(scenario, Id.Booty, body);
        bool reverse = scenario == "reversed";
        MainPhase menu = FraktallOpeningMenu(reverse);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Booty
            && !ai.HaveSelectedCards(), "Place Booty before summoning " + NamedCard.Get(body).Name + ", " + scenario);
        ClientCard first = menu.ActivableCards[move.Index];
        duel.RemoveCard(CardLocation.Hand, first, 0, first.Sequence);
        duel.AddCard(CardLocation.SpellZone, first, 0, 0, first.Position, first.Id);
        ai.OnMove(first, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        BeginLink(first);
        bool fallback = scenario.EndsWith("fallback");
        bool live = scenario == "live" || scenario == "live fallback";
        bool ignition = live || scenario == "negated" || scenario == "spent fallback";
        if (ignition)
        {
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            menu = FraktallOpeningMenu(false);
            OfferEffect(menu, first, Id.Booty * 16 + 1);
            move = fallback ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == first,
                "Ignite face-up Booty instead of placing its twin");
            if (live) return;
            BeginLink(first, Id.Booty * 16 + 1);
        }
        else
        {
            ClientCard majesty = duel.Fields[1].SpellZone[3];
            majesty.SetId(Id.Majesty);
            majesty.Position = (int)CardPosition.FaceUpAttack;
            BeginLink(majesty, Id.Majesty * 16);
            duel.SolvingChainIndex = 2;
        }
        // The card leaves either as ignition cost or during Majesty's resolution.
        duel.RemoveCard(CardLocation.SpellZone, first, 0, 0);
        duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
        ai.OnMove(first, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        if (ignition) duel.NegatedChainIndexList.Add(1);
        else
        {
            ai.OnChainSolved(2);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            ClientCard majesty = duel.Fields[1].SpellZone[3];
            duel.RemoveCard(CardLocation.SpellZone, majesty, 1, 3);
            duel.AddCard(CardLocation.Grave, majesty, 1, 0, majesty.Position, majesty.Id);
        }
        FinishChain();
        menu = FraktallOpeningMenu(false);
        if (scenario == "unoffered")
        {
            menu.ActivableCards.Clear();
            menu.ActivableIndexes.Clear();
            menu.ActivableDescs.Clear();
        }
        move = fallback ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool retry = move.Action == Action.Activate && menu.ActivableCards[move.Index] == bot.Hand.Single(c => c.Id == Id.Booty);
        Check(retry == (!ignition && scenario != "unoffered"), "Retry Booty after lost placement only, " + scenario);
        if (!retry || body != Id.Rockey) return;

        ClientCard field = RestoreWithBooty(bot.Graveyard.Single(c => c.Id == Id.Golgonda), scenario);
        menu = FraktallOpeningMenu(reverse);
        OfferEffect(menu, field, Id.Golgonda * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field,
            "Activate the restored field before summoning Rockey");
        BeginLink(field, Id.Golgonda * 16);
        ClientCard rockey = bot.Hand.Single();
        Check(rockey.Id == Id.Rockey && BullPick(reverse, HintMsg.Discard, rockey) == rockey
            && !ai.HaveSelectedCards(), "Pay the saved Rockey after Majesty and Booty");
    }

    private static void BootyOrRockey(string scenario)
    {
        LoseFirstGolgonda(scenario, Id.Booty, Id.Rockey);
        if (scenario == "single") LeaveHand(Id.Booty, CardLocation.Grave);
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = FraktallOpeningMenu(false);
        if (scenario == "one offer" || scenario == "no offer")
        {
            menu.ActivableCards.Clear();
            menu.ActivableIndexes.Clear();
            menu.ActivableDescs.Clear();
            if (scenario == "one offer") OfferHandEffect(menu, Id.Booty);
        }
        MainPhaseAction move = scenario == "no offer" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        if (scenario == "single")
        {
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Booty,
                "Preserve the single Booty line when another copy is already in the graveyard");
            return;
        }
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index].Id == Id.Rockey
            && !ai.HaveSelectedCards(), "Keep the normal Rockey opening, " + scenario);
        if (scenario != "grave Kitt") return;
        ClientCard rockey = LeaveHand(Id.Rockey, CardLocation.MonsterZone);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        Check(ai.OnSelectEffectYn(rockey, Id.Rockey * 16), "Use Rockey with a public Kitt to recover");
        BeginLink(rockey, Id.Rockey * 16);
        ClientCard kitt = bot.Graveyard.Single(c => c.Id == Id.SpringKitt);
        ClientCard field = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        Check(BullPick(false, HintMsg.AddToHand, field, kitt) == kitt, "Recover Kitt ahead of Golgonda");
    }

    private static void SetBeforeBooty(int spare, string scenario)
    {
        LoseFirstGolgonda(scenario, spare, Id.Brothers);
        MainPhase menu = FraktallOpeningMenu(false);
        if (scenario == "unoffered") menu.SpellSetableCards.Remove(bot.Hand.Single(c => c.Id == spare));
        MainPhaseAction move = scenario == "stock" ? ai.OnSelectIdleCmd(menu) : WithoutPlanner(menu);
        bool set = move.Action == Action.SetSpell && menu.SpellSetableCards[move.Index].Id == spare;
        Check(set == (scenario == "stock" || scenario == "reversed"),
            "Check the offered " + NamedCard.Get(spare).Name + " set before spending Booty, " + scenario);
        if (!set) return;
        ClientCard card = LeaveHand(spare, CardLocation.SpellZone);
        card.Position = (int)CardPosition.FaceDownDefence;
        // The unknown back row only becomes Majesty on activation.
        ClientCard majesty = duel.Fields[1].SpellZone[spare == Id.Tally ? 0 : 4];
        majesty.SetId(Id.Majesty);
        majesty.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(majesty, Id.Majesty * 16);
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.SpellZone, card, 0, card.Sequence);
        duel.AddCard(CardLocation.Grave, card, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack, card.Id);
        ai.OnMove(card, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, majesty, 1, majesty.Sequence);
        duel.AddCard(CardLocation.Grave, majesty, 1, 0, majesty.Position, majesty.Id);
        menu = FraktallOpeningMenu(false);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Booty
            && bot.HasInHand(Id.Brothers), "Use Booty with Brothers still in hand after Majesty clears the set card");
    }

    private static void RatpierAfterMagia(string scenario)
    {
        LoseFirstGolgonda(scenario, Id.Ratpier, Id.Brothers);
        ClientCard first = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        if (scenario == "no Booty") LeaveHand(Id.Booty, CardLocation.Grave);
        if (scenario == "no attachment") LeaveHand(Id.Brothers, CardLocation.Removed);
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        bool reverse = scenario == "reversed";
        bool hold = scenario == "stock" || scenario == "unknown" || reverse;
        if (hold)
        {
            MainPhase menu = FraktallOpeningMenu(reverse);
            MainPhaseAction move = reverse ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Summon && menu.SummonableCards[move.Index].Id == Id.Ratpier
                && bot.GetCardCountInDeck(Id.Ratpier) == 2 && !ai.HaveSelectedCards(),
                "Normal Summon Ratpier before Booty with two copies left in deck, " + scenario);
        }
        ClientCard rat = LeaveHand(Id.Ratpier, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(rat);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        bool mill = reverse ? ChainOffer(rat, 0) : ai.OnSelectEffectYn(rat, scenario == "unknown" ? -1 : Id.Ratpier * 16);
        Check(mill != hold && !ai.HaveSelectedCards(), "Check Magia before attempting Ratpier's optional send, " + scenario);
        if (!hold) return;

        ClientCard field = RestoreAfterMajesty(rat, first, scenario);
        MainPhase restored = Menu();
        OfferEffect(restored, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(restored).Action == Action.Activate, "Activate the restored field");
        BeginLink(field, Id.Golgonda * 16);
        ClientCard brothers = bot.Hand.Single();
        Check(brothers.Id == Id.Brothers && BullPick(reverse, HintMsg.Discard, brothers) == brothers && !ai.HaveSelectedCards(),
            "Use Brothers to pay the recovered Golgonda after losing Ratpier");
        LeaveHand(Id.Brothers, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        var offers = bot.ExtraDeck.Where(c => c.IsCode(Id.Merrymaker, Id.GungHo)).ToArray();
        Check(BullPick(reverse, HintMsg.SpSummon, offers).Id == Id.Merrymaker, "Keep Gung-Ho for the follow-up");
    }

    private static void BrothersAfterField(string scenario)
    {
        bool reversed = scenario == "reversed";
        int body = scenario == "Rockey" ? Id.Rockey : Id.Brothers;
        LoseFirstGolgonda(scenario, Id.Watch, body);
        ClientCard first = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        MainPhase menu = FraktallOpeningMenu(reversed);
        if (scenario == "no summon") menu.SummonableCards.Clear();
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (scenario == "Rockey" || scenario == "spent" || scenario == "no summon")
        {
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Watch
                && !ai.HaveSelectedCards(), "Keep the original Watch search after losing Golgonda, " + scenario);
            return;
        }
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index].Id == Id.Brothers
            && !ai.HaveSelectedCards(), "Normal Summon Brothers before Watch and Booty after Magia stops Golgonda, " + scenario);
        ClientCard brothers = LeaveHand(Id.Brothers, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(brothers);
        ai.OnSummoning();
        duel.SummoningCards.Clear();

        ClientCard field = RestoreAfterMajesty(brothers, first, scenario);
        WatchAfterBrothers(field, scenario);
    }

    private static ClientCard RestoreAfterMajesty(ClientCard monster, ClientCard first, string scenario)
    {
        bool reversed = scenario == "reversed";
        // Only identify the set card on activation. Majesty chooses on resolution.
        ClientCard majesty = duel.Fields[1].SpellZone[3];
        majesty.SetId(Id.Majesty);
        majesty.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(majesty, Id.Majesty * 16);
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.MonsterZone, monster, 0, monster.Sequence);
        duel.AddCard(CardLocation.Grave, monster, 0, bot.Graveyard.Count, monster.Position, monster.Id);
        ai.OnMove(monster, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, majesty, 1, majesty.Sequence);
        duel.AddCard(CardLocation.Grave, majesty, 1, 0, majesty.Position, majesty.Id);
        MainPhase menu = FraktallOpeningMenu(reversed, normalAvailable: false);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Booty
            && !ai.HaveSelectedCards(), "Place Booty after Majesty destroys " + monster.Name + ", " + scenario);
        return RestoreWithBooty(first, scenario);
    }

    private static ClientCard RestoreWithBooty(ClientCard first, string scenario, ClientCard tally = null)
    {
        bool reversed = scenario == "reversed";
        ClientCard booty = LeaveHand(Id.Booty, CardLocation.SpellZone, 2);
        BeginLink(booty);
        if (tally != null) Check(!HandTallyWindow(tally, 0), "Wait for Booty placement");
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        if (tally != null) Check(!HandTallyWindow(tally, 0x8000), "Placement alone does not restore Golgonda");
        MainPhase menu = Menu();
        if (tally != null) OfferEffect(menu, tally, Id.Tally * 16);
        if (bot.HasInHand(Id.Rockey)) Normal(menu, Id.Rockey);
        if (reversed) OfferEffect(menu, booty, Id.Booty * 16 + 1);
        if (bot.HasInHand(Id.Watch)) OfferHandEffect(menu, Id.Watch);
        if (!reversed) OfferEffect(menu, booty, Id.Booty * 16 + 1);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == booty
            && !ai.HaveSelectedCards(), "Ignite face-up Booty after Majesty, " + scenario);
        BeginLink(booty, Id.Booty * 16 + 1);
        duel.RemoveCard(CardLocation.SpellZone, booty, 0, booty.Sequence);
        duel.AddCard(CardLocation.Grave, booty, 0, bot.Graveyard.Count, booty.Position, booty.Id);
        if (tally != null) Check(!HandTallyWindow(tally, 0), "Wait for Booty's paid effect to resolve");
        if (scenario == "no field")
        {
            duel.NegatedChainIndexList.Add(1);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.HasInGraveyard(Id.Booty) && bot.GetFieldSpellCard() == null && !HandTallyWindow(tally, 0x8000)
                && !ai.HaveSelectedCards(), "A stopped Booty stays paid and supplies no field for Tally");
            return null;
        }
        duel.SolvingChainIndex = 1;
        var fields = new[] { DeckCard(Id.Golgonda), DeckCard(Id.Golgonda), first };
        if (reversed) Array.Reverse(fields);
        ClientCard field = ai.OnSelectCard(fields, 1, 1, HintMsg.ToField, false).Single();
        Check(fields.Contains(field) && !ai.HaveSelectedCards(), "Replace the field from the offered copies, " + scenario);
        CardLocation source = field.Location;
        if (source == CardLocation.Grave) duel.RemoveCard(source, field, 0, field.Sequence);
        duel.AddCard(CardLocation.SpellZone, field, 0, 5, (int)CardPosition.FaceUpAttack, field.Id);
        ai.OnMove(field, 0, (int)source, 0, (int)CardLocation.SpellZone);
        ai.OnChainSolved(1);
        FinishChain();
        return field;
    }

    private static void WatchAfterBrothers(ClientCard field, string scenario)
    {
        bool reversed = scenario == "reversed";
        MainPhase menu = Menu();
        if (reversed) OfferEffect(menu, field, Id.Golgonda * 16);
        OfferHandEffect(menu, Id.Watch);
        if (!reversed) OfferEffect(menu, field, Id.Golgonda * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Watch
            && !ai.HaveSelectedCards(), "Use Watch before spending the last card on Golgonda, " + scenario);
        ClientCard watch = LeaveHand(Id.Watch, CardLocation.SpellZone, 2);
        if (scenario == "Ash")
        {
            NegateWithAsh(watch, 0);
            duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
            duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
            Check(ai.OnSelectIdleCmd(Menu()).Action == Action.ToEndPhase && bot.Hand.Count == 0
                && bot.HasInGraveyard(Id.Booty) && bot.GetFieldSpellCard() == field && !ai.HaveSelectedCards(),
                "Keep Booty's cost spent and stop without a discard after Ash");
            return;
        }
        BeginLink(watch);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Use the monster search on the replaced field, " + scenario);
        var cards = new[] { DeckCard(Id.Rockey), DeckCard(Id.Rockey), DeckCard(Id.SpringKitt),
            DeckCard(Id.SpringKitt), DeckCard(Id.Captain) };
        if (reversed) Array.Reverse(cards);
        ClientCard rockey = ai.OnSelectCard(cards, 1, 1, HintMsg.AddToHand, false).Single();
        Check(cards.Contains(rockey) && rockey.Id == Id.Rockey && !ai.HaveSelectedCards(),
            "Add one offered Rockey for Golgonda, " + scenario);
        duel.AddCard(CardLocation.Hand, rockey, 0, 0, rockey.Position, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        var remaining = cards.Where(c => c != rockey).ToArray();
        ClientCard captain = ai.OnSelectCard(remaining, 1, 1, HintMsg.ToGrave, false).Single();
        Check(captain == remaining.Single(c => c.Id == Id.Captain) && !ai.HaveSelectedCards(),
            "Send Captain for a separate attachment, " + scenario);
        duel.AddCard(CardLocation.Grave, captain, 0, bot.Graveyard.Count, captain.Position, captain.Id);
        ai.OnMove(captain, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
        menu = Menu();
        OfferEffect(menu, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Golgonda with Rockey in hand, " + scenario);
        if (!reversed) BeginLink(field, Id.Golgonda * 16);
        Check(ai.OnSelectCard(new[] { rockey }, 1, 1, HintMsg.Discard, false).Single() == rockey
            && !ai.HaveSelectedCards(), "Pay only the offered Rockey after Watch, " + scenario);
        LeaveHand(Id.Rockey, CardLocation.Grave);
        if (reversed) BeginLink(field, Id.Golgonda * 16);
        duel.SolvingChainIndex = 1;
        var hosts = bot.ExtraDeck.Where(c => c.IsCode(Id.Merrymaker, Id.GungHo)).ToArray();
        if (reversed) Array.Reverse(hosts);
        Check(ai.OnSelectCard(hosts, 1, 1, HintMsg.SpSummon, false).Single().Id == Id.Merrymaker
            && bot.Hand.Count == 0 && !ai.HaveSelectedCards(), "Keep Gung-Ho for the revived monsters, " + scenario);
    }

    private static void WatchAfterTorrential(string scenario)
    {
        // Torrential cleared the Golgonda summon. Merrymaker still sent one
        // Rockey, and Watch can add the other before choosing what to send.
        Start(2, Id.Golgonda, Id.Booty, Id.Watch, Id.Rockey);
        if (scenario == "reset" || scenario == "spent")
        {
            ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
            if (scenario == "reset")
            {
                duel.Turn = 4;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        LeaveHand(Id.Booty, CardLocation.Grave);
        ResolveSetup(field, 0);
        ClientCard merry = ExtraGrave(Id.Merrymaker);
        ClientCard rockey = LeaveHand(Id.Rockey, CardLocation.Grave);
        if (scenario == "locked")
            duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "Maxx C")
        {
            ClientCard tax = Make(23434538, CardLocation.Grave);
            tax.Controller = 1;
            duel.Fields[1].Graveyard.Add(tax);
            ResolveSetup(tax, 0);
        }
        ClientCard watch = LeaveHand(Id.Watch, CardLocation.SpellZone);
        BeginLink(watch);
        duel.SolvingChainIndex = 1;
        ClientCard captain = DeckCard(Id.Captain);
        ClientCard found = DeckCard(Id.Rockey);
        var offers = new[] { captain, DeckCard(Id.SpringKitt), DeckCard(Id.Brothers), DeckCard(Id.SpringKitt) };
        if (scenario == "reversed") Array.Reverse(offers);
        Check(ai.OnSelectCard(offers.Concat(new[] { found }).ToArray(), 1, 1, HintMsg.AddToHand, false).Single() == found
            && !ai.HaveSelectedCards(), "Search the remaining Rockey after Torrential, " + scenario);
        duel.AddCard(CardLocation.Hand, found, 0, 0, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        if (scenario == "queued") ai.SelectCard(captain);
        ClientCard sent = ai.OnSelectCard(offers, 1, 1, HintMsg.ToGrave, false).Single();
        if (scenario == "spent" || scenario == "locked" || scenario == "Maxx C" || scenario == "queued")
        {
            Check(sent == captain && !ai.HaveSelectedCards(), "Keep the Captain choice for Watch, " + scenario);
            return;
        }
        Check(offers.Contains(sent) && sent.Id == Id.SpringKitt && !ai.HaveSelectedCards(),
            "Send Springans Kitt with Watch to revive Rockey after Torrential, " + scenario);
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
        Check(ChainOffer(sent, 1), "Accept the graveyard trigger of the sent Kitt, " + scenario);
        BeginLink(sent, Id.SpringKitt * 16 + 1);
        if (scenario == "Crow")
        {
            ClientCard crow = Make(24508238, CardLocation.Grave);
            crow.Controller = 1;
            duel.Fields[1].Graveyard.Add(crow);
            BeginLink(crow);
            duel.SolvingChainIndex = 2;
            duel.RemoveCard(CardLocation.Grave, rockey, 0, rockey.Sequence);
            duel.AddCard(CardLocation.Removed, rockey, 0, 0, rockey.Position, rockey.Id);
            ai.OnChainSolved(2);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            MainPhase menu = Menu();
            Normal(menu, Id.Rockey);
            MainPhaseAction move = ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == found && !ai.HaveSelectedCards(),
                "Normal Summon the searched copy after Crow removes Kitt's only revival");
            return;
        }
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(new[] { rockey }, 1, 1, HintMsg.SpSummon, false).Single() == rockey
            && bot.Hand.Contains(found) && !ai.HaveSelectedCards(), "Revive the graveyard copy of Rockey, " + scenario);
        duel.RemoveCard(CardLocation.Grave, rockey, 0, rockey.Sequence);
        duel.AddCard(CardLocation.MonsterZone, rockey, 0, 0, (int)CardPosition.FaceUpDefence, rockey.Id);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(rockey, Id.Rockey * 16), "Use the revived Rockey trigger, " + scenario);
        BeginLink(rockey, Id.Rockey * 16);
        Check(ai.OnSelectCard(new[] { merry, sent }, 1, 1, HintMsg.AddToHand, false).Single() == sent
            && !ai.HaveSelectedCards(), "Recover Kitt instead of the cleared Merrymaker, " + scenario);
    }

    private static void WatchForNormalRockey(string scenario)
    {
        bool reversed = scenario == "reversed";
        bool strike = scenario == "Strike";
        bool prior = scenario == "Rockey used" || scenario == "reset" || scenario == "hand used";
        var hand = new[] { Id.Golgonda, Id.Booty, Id.Watch }.ToList();
        if (prior) hand.Add(Id.Rockey);
        if (scenario == "hand used") hand.Add(Id.SpringKitt);
        Start(2, hand.ToArray());
        ClientCard first = null;
        if (prior)
        {
            // A previously Special Summoned Rockey was cleared before the field play.
            first = LeaveHand(Id.Rockey, CardLocation.MonsterZone);
            if (scenario == "hand used")
            {
                ResolveSetup(bot.Hand.Single(c => c.Id == Id.SpringKitt), 0);
                LeaveHand(Id.SpringKitt, CardLocation.Removed);
            }
            else
            {
                ClientCard old = LeaveHand(Id.Golgonda, CardLocation.Grave);
                BeginLink(first, Id.Rockey * 16);
                duel.CurrentChainInfo.Last().Targets.Add(old);
                duel.SolvingChainIndex = 1;
                duel.RemoveCard(CardLocation.Grave, old, 0, old.Sequence);
                duel.AddCard(CardLocation.Hand, old, 0, bot.Hand.Count, old.Position, old.Id);
                ai.OnChainSolved(1);
                FinishChain();
            }
            duel.RemoveCard(CardLocation.MonsterZone, first, 0, first.Sequence);
            duel.AddCard(CardLocation.Grave, first, 0, 0, first.Position, first.Id);
            if (scenario == "reset")
            {
                duel.Turn = 4;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        if (scenario == "Maxx C")
        {
            ClientCard tax = Make(23434538, CardLocation.Grave);
            tax.Controller = 1;
            duel.Fields[1].Graveyard.Add(tax);
            ResolveSetup(tax, 0);
        }
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        LeaveHand(Id.Booty, CardLocation.Grave);
        BeginLink(field, Id.Golgonda * 16);
        duel.SolvingChainIndex = 1;
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        duel.RemoveCard(CardLocation.Extra, merry, 0, merry.Sequence);
        duel.AddCard(CardLocation.MonsterZone, merry, 0, 0, (int)CardPosition.FaceUpDefence, merry.Id);
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(merry);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ai.OnChainSolved(1);
        FinishChain();
        BeginLink(merry, Id.Merrymaker * 16);
        bool negate = strike || prior;
        ClientCard trap = Make(negate ? 40605147 : 53582587, CardLocation.SpellZone); // Solemn Strike or Torrential Tribute
        duel.AddCard(CardLocation.SpellZone, trap, 1, 0, trap.Position, trap.Id);
        BeginLink(trap);
        if (negate) duel.Fields[1].LifePoints -= 1500;
        duel.SolvingChainIndex = 2;
        if (negate) duel.NegatedChainIndexList.Add(1);
        duel.RemoveCard(CardLocation.MonsterZone, merry, 0, merry.Sequence);
        duel.AddCard(CardLocation.Grave, merry, 0, bot.Graveyard.Count, merry.Position, merry.Id);
        ai.OnMove(merry, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(2);
        if (!negate)
        {
            duel.SolvingChainIndex = 1;
            first = DeckCard(Id.Rockey);
            duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
            ai.OnMove(first, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
            ai.OnChainSolved(1);
        }
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, trap, 1, 0);
        duel.AddCard(CardLocation.Grave, trap, 1, duel.Fields[1].Graveyard.Count, trap.Position, trap.Id);
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Watch);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && !ai.HaveSelectedCards(),
            "Use Watch after the field summon is cleared, " + scenario);
        ClientCard watch = LeaveHand(Id.Watch, CardLocation.SpellZone);
        BeginLink(watch);
        if (!strike)
        {
            ClientCard crow = Make(24508238, CardLocation.Hand);
            crow.Controller = 1;
            BeginLink(crow, crow.Id * 16);
            duel.AddCard(CardLocation.Grave, crow, 1, duel.Fields[1].Graveyard.Count, crow.Position, crow.Id);
            duel.CurrentChainInfo.Last().Targets.Add(first);
            duel.SolvingChainIndex = 2;
            duel.RemoveCard(CardLocation.Grave, first, 0, first.Sequence);
            duel.AddCard(CardLocation.Removed, first, 0, bot.Banished.Count, (int)CardPosition.FaceUpAttack, first.Id);
            ai.OnMove(first, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
            ai.OnChainSolved(2);
        }
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Choose Watch's alternate effect without a graveyard Rockey, " + scenario);
        ClientCard captain = DeckCard(Id.Captain);
        var offers = new[] { captain, DeckCard(Id.SpringKitt), DeckCard(Id.Brothers), DeckCard(Id.Rockey) }.ToList();
        if (scenario != "hand used") offers.Add(DeckCard(Id.SpringKitt));
        if (strike) offers.Add(DeckCard(Id.Rockey));
        if (reversed) offers.Reverse();
        ClientCard found = ai.OnSelectCard(offers, 1, 1, HintMsg.AddToHand, false).Single();
        Check(offers.Remove(found) && found.Id == Id.Rockey && !ai.HaveSelectedCards(),
            "Add an offered Rockey on the resolving Watch link, " + scenario);
        duel.AddCard(CardLocation.Hand, found, 0, 0, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ClientCard sent = ai.OnSelectCard(offers, 1, 1, HintMsg.ToGrave, false).Single();
        if (scenario == "Maxx C" || scenario == "hand used" || scenario == "Rockey used")
        {
            Check(sent == captain && !ai.HaveSelectedCards(), "Keep Captain after the early Crow, " + scenario);
            return;
        }
        Check(offers.Contains(sent) && sent.Id == Id.SpringKitt && !ai.HaveSelectedCards(),
            "Send Kitt for the normal Rockey after " + (strike ? "Strike stops Merrymaker" : "Crow resolves over Watch") + ", " + scenario);
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);

        // Golgonda did not Xyz Summon Merry. Kitt has no legal revival here.
        RecoverWatchKitt(scenario, found, sent, null, merry, sent);
        menu = Menu();
        OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Merrymaker));
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && move.Index == 0
            && ai.OnSelectCard(new[] { found, sent }, 2, 2, HintMsg.XyzMaterial, false).Distinct().Count() == 2,
            "Use Rockey and Kitt for the second Merrymaker, " + scenario);
    }

    private static void RecoverWatchKitt(string scenario, ClientCard found, ClientCard sent,
        ClientCard tally, params ClientCard[] targets)
    {
        MainPhase menu = Menu();
        Normal(menu, Id.Rockey);
        if (tally != null) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == found && !ai.HaveSelectedCards(),
            "Normal Summon the searched Rockey without a revival, " + scenario);
        LeaveHand(Id.Rockey, CardLocation.MonsterZone);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(found);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        Check(ai.OnSelectEffectYn(found, Id.Rockey * 16), "Use the normal Rockey's recovery, " + scenario);
        BeginLink(found, Id.Rockey * 16);
        if (scenario == "reversed") Array.Reverse(targets);
        Check(ai.OnSelectCard(targets, 1, 1, HintMsg.AddToHand, false).Single() == sent && !ai.HaveSelectedCards(),
            "Target the Kitt just sent by Watch, " + scenario);
        duel.CurrentChainInfo.Last().Targets.Add(sent);
        if (scenario == "Crow")
        {
            BanishWithCrow(sent);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Hand.Count == 0 && !ai.HaveSelectedCards(), "No hand Kitt after Crow");
            return;
        }
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.Grave, sent, 0, sent.Sequence);
        duel.AddCard(CardLocation.Hand, sent, 0, 0, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        if (tally != null) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == sent && !ai.HaveSelectedCards(),
            "Special Summon the recovered Kitt from hand, " + scenario);
        BeginLink(sent, Id.SpringKitt * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 1);
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void TallyAfterVeiler(string scenario)
    {
        bool watch = scenario.StartsWith("Watch");
        bool last = scenario == "last" || scenario == "last with spare" || scenario == "Watch last";
        bool used = scenario == "spent" || scenario == "reset" || scenario == "Watch spent" || scenario == "Watch reset";
        int starter = watch ? Id.Watch : Id.Golgonda;
        int partner = scenario == "Brothers" || watch ? Id.Brothers : Id.Captain;
        var hand = new[] { starter, Id.Tally, Id.Fraktall, Id.Booty, partner }.ToList();
        if (last || used) hand.Add(last ? Id.Tally : starter);
        Start(2, hand.ToArray());
        duel.AddCard(CardLocation.Grave, Id.InfiniteImpermanence, 0, 0, (int)CardPosition.FaceUpAttack);
        if (last) LeaveHand(Id.Tally, CardLocation.Grave);
        if (used)
        {
            int slot = watch ? 0 : 5;
            ClientCard first = LeaveHand(starter, CardLocation.SpellZone, slot);
            BeginLink(first, watch ? 0 : Id.Golgonda * 16);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            duel.RemoveCard(CardLocation.SpellZone, first, 0, slot);
            duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
            if (scenario == "reset" || scenario == "Watch reset")
            {
                duel.Turn = 4;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        if (scenario == "Watch empty") bot.SetInitialDeck(new[] { NamedCard.Get(Id.SpringKitt), NamedCard.Get(Id.Tally) });
        if (scenario == "Watch last") LeaveHand(partner, CardLocation.Grave);
        if (scenario == "no field" || scenario == "last" || watch && scenario != "Watch with Booty")
            LeaveHand(Id.Booty, CardLocation.Grave);
        if (scenario == "no field") LeaveHand(Id.Golgonda, CardLocation.Grave);
        if (scenario == "last") LeaveHand(partner, CardLocation.Grave);
        if (scenario == "no host" || scenario == "no Champion")
            foreach (ClientCard extra in bot.ExtraDeck.Where(c => c.Id == (scenario == "no host" ? Id.Merrymaker : Id.Champion)).ToList())
                bot.ExtraDeck.Remove(extra);
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        Opponent(42097666, 2);
        duel.AddCard(CardLocation.SpellZone, Id.TrueLight, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        duel.AddCard(CardLocation.Grave, Id.Kitt, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack);
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        duel.AddCard(CardLocation.Removed, Id.Nervall, 0, 0, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Removed, Id.Fraktall, 0, 1, (int)CardPosition.FaceUpAttack);
        ClientCard veiler = Make(97268402, CardLocation.Hand);
        veiler.Controller = 1;
        BeginLink(veiler);
        duel.AddCard(CardLocation.Grave, veiler, 1, 0, veiler.Position, veiler.Id);
        duel.CurrentChainInfo.Last().Targets.Add(fraktall);
        ClientCard tally = bot.Hand.Single(c => c.Id == Id.Tally);
        Func<int, int> offer = timing => ai.OnSelectChain(new[] { tally }, new[] { Id.Tally * 16 }, new[] { false }, timing);
        Check(offer(0) == -1, "Do not chain Tally to Veiler, " + scenario);
        duel.SolvingChainIndex = 2;
        typeof(ClientCard).GetProperty("Disabled").SetValue(fraktall, 1, null);
        ai.OnChainSolved(2);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        bool hold = scenario == "Brothers" || scenario == "Captain" || scenario == "reset" || scenario == "last with spare"
            || scenario == "Watch" || scenario == "Watch reset" || scenario == "Watch with Booty" || scenario == "Watch Ash";
        Check(offer(32768) == (hold ? -1 : 0) && !ai.HaveSelectedCards(),
            (hold ? "Save the Tally revival after Veiler" : "Take the immediate Tally search") + ", " + scenario);
        if (!hold || last) return;
        if (watch)
        {
            WatchAfterVeiler(scenario, offer);
            return;
        }
        MainPhase menu = Menu();
        if (scenario == "Captain") OfferHandEffect(menu, Id.Golgonda);
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        OfferHandEffect(menu, Id.Booty);
        if (scenario != "Captain") OfferHandEffect(menu, Id.Golgonda);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Golgonda,
            "Play the offered field after Veiler, " + scenario);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        BeginLink(field);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        Check(offer(32768) == -1, "Keep Tally available for the discard on field activation, " + scenario);

        // At the later post-search window it is a different copy.
        LeaveHand(Id.Tally, CardLocation.Grave);
        ClientCard champion = Body(Id.Champion, 1);
        champion.RawOverlays.AddRange(new[] { Id.Merrymaker, Id.Rockey });
        BeginLink(champion, Id.Champion * 16 + 1);
        duel.SolvingChainIndex = 1;
        tally = DeckCard(Id.Tally);
        Check(ai.OnSelectCard(new[] { DeckCard(Id.SpringKitt), tally }, 1, 1, HintMsg.AddToHand, false).Single() == tally,
            "Search the second Tally with Champion, " + scenario);
        duel.AddCard(CardLocation.Hand, tally, 0, bot.Hand.Count, tally.Position, tally.Id);
        ai.OnChainSolved(1);
        FinishChain();
        Check(offer(2129920) == 0 && !ai.HaveSelectedCards(), "Use Tally when Champion has materials, " + scenario);
    }

    private static void WatchAfterVeiler(string scenario, Func<int, int> offer)
    {
        MainPhase search = Menu();
        if (scenario == "Watch with Booty") OfferHandEffect(search, Id.Booty);
        OfferHandEffect(search, Id.Tally, Id.Tally * 16);
        OfferHandEffect(search, Id.Watch);
        MainPhaseAction moveToWatch = ai.OnSelectIdleCmd(search);
        Check(moveToWatch.Action == Action.Activate && search.ActivableCards[moveToWatch.Index].Id == Id.Watch,
            "Use Watch for the field after passing Tally, " + scenario);
        ClientCard spell = LeaveHand(Id.Watch, CardLocation.SpellZone);
        if (scenario == "Watch Ash")
        {
            NegateWithAsh(spell, 0);
            duel.RemoveCard(CardLocation.SpellZone, spell, 0, 0);
            duel.AddCard(CardLocation.Grave, spell, 0, bot.Graveyard.Count, spell.Position, spell.Id);
            Check(offer(32768) == 0 && !ai.HaveSelectedCards(), "Search immediately with Tally after Ash stops Watch");
            return;
        }
        BeginLink(spell);
        duel.SolvingChainIndex = 1;
        ClientCard found = DeckCard(Id.Golgonda);
        Check(ai.OnSelectCard(new[] { found }, 1, 1, HintMsg.AddToHand, false).Single() == found,
            "Search the offered Golgonda, " + scenario);
        duel.AddCard(CardLocation.Hand, found, 0, bot.Hand.Count, found.Position, found.Id);
        ai.OnChainSolved(1);
        FinishChain();
        Check(offer(32768) == -1 && !ai.HaveSelectedCards(), "Keep Tally through Watch resolution, " + scenario);
    }

    private static void BootyAfterVeiler(string scenario)
    {
        bool last = scenario == "last" || scenario == "spare";
        bool used = scenario == "negated" || scenario == "reset";
        var hand = new[] { Id.Booty, Id.Brothers, Id.Tally, Id.Captain }.ToList();
        if (last || used) hand.Add(last ? Id.Tally : Id.Booty);
        Start(2, hand.ToArray());
        if (last) LeaveHand(Id.Tally, CardLocation.Grave);
        if (scenario == "last")
        {
            LeaveHand(Id.Brothers, CardLocation.Grave);
            LeaveHand(Id.Captain, CardLocation.Grave);
        }
        if (used)
        {
            ClientCard first = LeaveHand(Id.Booty, CardLocation.SpellZone, 1);
            BeginLink(first, Id.Booty * 16 + 1);
            duel.RemoveCard(CardLocation.SpellZone, first, 0, 1);
            duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
            duel.NegatedChainIndexList.Add(1);
            FinishChain();
            if (scenario == "reset")
            {
                duel.Turn = 4;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        if (scenario == "empty" || scenario == "grave")
            bot.SetInitialDeck(new[] { NamedCard.Get(Id.SpringKitt), NamedCard.Get(Id.Tally) });
        if (scenario == "grave") duel.AddCard(CardLocation.Grave, Id.Golgonda, 0, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "Macro") duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard fraktall = Body(Id.Fraktall, 3);
        typeof(ClientCard).GetProperty("Disabled").SetValue(fraktall, 1, null);
        duel.AddCard(CardLocation.Grave, Id.Kitt, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Removed, Id.Nervall, 0, 0, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Removed, Id.Fraktall, 0, 1, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Grave, 97268402, 1, 0, (int)CardPosition.FaceUpAttack);
        Opponent(42097666, 2);
        ClientCard tally = bot.Hand.Single(c => c.Id == Id.Tally);
        Func<int> offer = () => ai.OnSelectChain(new[] { tally }, new[] { Id.Tally * 16 }, new[] { false }, 32768);
        bool save = scenario != "negated" && scenario != "Macro" && scenario != "empty" && scenario != "last";
        if (scenario != "placed")
        {
            Check(offer() == (save ? -1 : 0) && !ai.HaveSelectedCards(), "Tally before Booty placement, " + scenario);
            if (!save) return;
        }
        if (scenario == "stock" || scenario == "reversed")
        {
            MainPhase place = Menu();
            if (scenario == "stock") OfferHandEffect(place, Id.Tally, Id.Tally * 16);
            OfferHandEffect(place, Id.Booty);
            if (scenario == "reversed") OfferHandEffect(place, Id.Tally, Id.Tally * 16);
            MainPhaseAction move = ai.OnSelectIdleCmd(place);
            Check(move.Action == Action.Activate && place.ActivableCards[move.Index].Id == Id.Booty,
                "Place Booty before Tally, " + scenario);
        }
        ClientCard booty = LeaveHand(Id.Booty, CardLocation.SpellZone, 2);
        BeginLink(booty);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        if (scenario == "lock") ResolveSetup(booty, 0);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(booty, 1, null);
        if (scenario == "removed")
        {
            duel.RemoveCard(CardLocation.SpellZone, booty, 0, 2);
            duel.AddCard(CardLocation.Grave, booty, 0, bot.Graveyard.Count, booty.Position, booty.Id);
        }
        bool live = scenario != "removed" && scenario != "disabled";
        Check(offer() == (live ? -1 : 0) && !ai.HaveSelectedCards(), "Tally before Booty ignition, " + scenario);
        if (!live || last) return;
        MainPhase ignite = Menu();
        if (scenario == "reversed") OfferEffect(ignite, booty, Id.Booty * 16 + 1);
        OfferHandEffect(ignite, Id.Tally, Id.Tally * 16);
        if (scenario == "missing")
        {
            MainPhaseAction move = ai.OnSelectIdleCmd(ignite);
            Check(move.Action == Action.Activate && ignite.ActivableCards[move.Index] == tally,
                "Use the offered Tally when face-up Booty lacks an ignition prompt");
            return;
        }
        if (scenario != "reversed") OfferEffect(ignite, booty, Id.Booty * 16 + 1);
        MainPhaseAction action = ai.OnSelectIdleCmd(ignite);
        Check(action.Action == Action.Activate && ignite.ActivableCards[action.Index] == booty,
            "Ignite the placed Booty before Tally, " + scenario);
        BeginLink(booty, Id.Booty * 16 + 1);
        duel.RemoveCard(CardLocation.SpellZone, booty, 0, 2);
        duel.AddCard(CardLocation.Grave, booty, 0, bot.Graveyard.Count, booty.Position, booty.Id);
        duel.SolvingChainIndex = 1;
        ClientCard field = scenario == "grave" ? bot.Graveyard.Single(c => c.Id == Id.Golgonda) : DeckCard(Id.Golgonda);
        Check(ai.OnSelectCard(new[] { field }, 1, 1, HintMsg.ToField, false).Single() == field
            && !ai.HaveSelectedCards(), "Use the offered field after Booty paid its cost, " + scenario);
    }

    private static void GolgondaDiscard(bool spare)
    {
        Start(1, Id.Golgonda, Id.Tally, spare ? Id.AshBlossomJoyousSpring : Id.Tally);
        if (!spare) LeaveHand(Id.Tally, CardLocation.Grave);
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        OfferHandEffect(menu, Id.Golgonda);
        MainPhaseAction opening = ai.OnSelectIdleCmd(menu);
        if (!spare && opening.Action == Action.Activate && opening.Index == 0)
        {
            Check(!bot.HasInDeck(Id.Tally), "Search with the last Tally before Golgonda");
            return;
        }
        Check(opening.Action == Action.Activate && opening.Index == 1,
            "Activate the field before spending any cards on its effect");
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        menu = Menu();
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        OfferEffect(menu, field, Id.Golgonda * 16);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.Activate && action.Index == (spare ? 1 : 0),
            spare ? "Discard Tally for a second searchable copy" : "Retain the last Tally for its own effect");
        if (!spare) return;
        BeginLink(field, Id.Golgonda * 16);
        ClientCard tally = bot.Hand.First(c => c.Id == Id.Tally);
        Check(ai.OnSelectCard(new[] { tally }, 1, 1, HintMsg.Discard, false).Single() == tally,
            "Accept only the offered Springans discard");
        duel.SolvingChainIndex = 1;
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        ClientCard gung = bot.ExtraDeck.First(c => c.Id == Id.GungHo);
        Check(ai.OnSelectCard(new[] { gung, merry }, 1, 1, HintMsg.SpSummon, false).Single() == merry,
            "Choose Merrymaker for the Golgonda route");
    }

    private static void ZooChecks()
    {
        Start(1, Id.Ratpier, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence);
        MainPhase menu = Menu();
        Normal(menu, Id.AshBlossomJoyousSpring, Id.Ratpier);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.Summon && action.Index == 1, "Choose Ratpier at its offered normal index");
        ClientCard rat = LeaveHand(Id.Ratpier, CardLocation.MonsterZone);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        Check(ai.OnSelectEffectYn(rat, Id.Ratpier * 16), "Keep Ratpier's optional send on the ordinary opening");
        BeginLink(rat, Id.Ratpier * 16);
        duel.SolvingChainIndex = 1;
        ClientCard barrage = DeckCard(Id.Barrage);
        Check(ai.OnSelectCard(new[] { DeckCard(Id.Ratpier), barrage }, 1, 1, HintMsg.ToGrave, false).Single() == barrage,
            "Preserve both remaining Ratpier copies");
        ai.OnChainSolved(1);
        FinishChain();
        bot.MonsterZone[0] = null;
        ClientCard drident = Body(Id.Drident, 0);
        drident.RawOverlays.Add(Id.Ratpier);
        Opponent(Id.Fraktall, 1);
        menu = Menu();
        OfferEffect(menu, drident, Id.Drident * 16);
        OfferEffect(menu, drident, Id.Ratpier * 16 + 1);
        action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.Activate && action.Index == 1,
            "Prefer inherited Ratpier over a Drident pop using the same material");
    }

    private static void InterruptedDrident(string scenario)
    {
        bool drawn = scenario == "drawn" || scenario == "exhausted";
        bool onlyRat = scenario == "one material" || scenario == "reversed single" || scenario == "summon only";
        bool early = scenario == "drawn" || scenario == "Ash";
        if (drawn) Start(1, Id.Ratpier, Id.Ratpier, Id.Ratpier, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring);
        else Start(1, Id.Ratpier, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence,
            Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring);
        ClientCard rat = LeaveHand(Id.Ratpier, CardLocation.Overlay);
        if (scenario == "exhausted")
        {
            LeaveHand(Id.Ratpier, CardLocation.Grave);
            LeaveHand(Id.Ratpier, CardLocation.Grave);
        }
        if (scenario == "full")
            for (int i = 1; i < 5; i++) Body(i <= 2 ? Id.Nervall : Id.Kitt, i);
        ClientCard drident = bot.ExtraDeck.Single(c => c.Id == Id.Drident);
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        if (!onlyRat)
        {
            // A disabled Drident could not use its inherited ignition before the rank change.
            bot.ExtraDeck.Remove(drident);
            duel.AddCard(CardLocation.MonsterZone, drident, 0, 0, (int)CardPosition.FaceUpAttack, drident.Id);
            drident.RawOverlays.Add(Id.Ratpier);
            typeof(ClientCard).GetProperty("Disabled").SetValue(drident, 1, null);
            MainPhase rank = Menu();
            OfferExtra(rank, bull);
            if (scenario != "exhausted" && scenario != "full") OfferEffect(rank, drident, Id.Ratpier * 16 + 1);
            Check(ai.OnSelectIdleCmd(rank).Action == Action.SpSummon
                && ai.OnSelectCard(new[] { drident }, 1, 1, HintMsg.XyzMaterial, false).Single() == drident,
                "Carry the unused Ratpier through the disabled Drident, " + scenario);
            drident.RawOverlays.Clear();
            drident.Location = CardLocation.Overlay;
            ai.OnMove(drident, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
            bull.RawOverlays.Add(Id.Drident);
        }
        bot.ExtraDeck.Remove(bull);
        duel.AddCard(CardLocation.MonsterZone, bull, 0, 0, (int)CardPosition.FaceUpAttack, bull.Id);
        bull.RawOverlays.Add(Id.Ratpier);
        ai.OnMove(bull, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        // GameBehavior retires the material selector when MSG_SPSUMMONING arrives.
        ai.CleanSelectMaterials();
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(bull);
        ai.OnSpSummoning();
        duel.LastSummonedCards.Add(bull);
        ai.OnSpSummoned();
        duel.SummoningCards.Clear();
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(bull, 1, null);
        if (scenario == "summon only")
        {
            ClientCard droll = Make(94145021, CardLocation.Grave);
            droll.Controller = 1;
            duel.Fields[1].Graveyard.Add(droll);
            ResolveSetup(droll, 0);
        }
        int inherited = Id.Ratpier * 16 + 1, native = Id.Broadbull * 16 + 1;
        bool nativeOnly = scenario == "exhausted" || scenario == "full";
        bool nativeLast = scenario == "drawn" || scenario == "reversed single";
        MainPhase menu = Menu();
        if (nativeLast) OfferEffect(menu, bull, inherited);
        if (scenario != "summon only") OfferEffect(menu, bull, native);
        if (!nativeOnly && !nativeLast) OfferEffect(menu, bull, inherited);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (scenario == "disabled")
        {
            Check(move.Action == Action.ToEndPhase && !ai.HaveSelectedCards(), "Both effects wait on a disabled Broadbull");
            return;
        }
        int wanted = nativeOnly || onlyRat && scenario != "summon only" ? native : inherited;
        Check(move.Action == Action.Activate && menu.ActivableDescs[move.Index] == wanted,
            "Choose " + (wanted == native ? "Broadbull search" : "inherited Ratpier") + " on Broadbull, " + scenario);
        if (nativeOnly || onlyRat) return;
        if (!early) BeginLink(bull, inherited);
        var costs = early ? new[] { drident, rat } : new[] { rat, drident };
        var paid = ai.OnSelectCard(costs, 1, 1, HintMsg.RemoveXyz, false).Single();
        Check(costs.Contains(paid) && bull.RawOverlays.Remove(paid.Id) && bull.OverlayCount == 1,
            "Spend exactly one offered material for Ratpier, " + scenario);
        duel.AddCard(CardLocation.Grave, paid, 0, bot.Graveyard.Count, paid.Position, paid.Id);
        if (scenario == "Ash") NegateWithAsh(bull, inherited);
        else
        {
            if (early) BeginLink(bull, inherited);
            duel.SolvingChainIndex = 1;
            var targets = drawn ? bot.Hand.Where(c => c.Id == Id.Ratpier).ToArray()
                : new[] { DeckCard(Id.Ratpier), DeckCard(Id.Ratpier) };
            ClientCard summoned = ai.OnSelectCard(targets, 1, 1, HintMsg.SpSummon, false).Single();
            Check(targets.Contains(summoned), "Summon an offered Ratpier from the " + (drawn ? "hand" : "Deck"));
            if (drawn) bot.Hand.Remove(summoned);
            duel.AddCard(CardLocation.MonsterZone, summoned, 0, 1, (int)CardPosition.FaceUpAttack, summoned.Id);
            ai.OnChainSolved(1);
            FinishChain();
        }
        menu = Menu();
        OfferEffect(menu, bull, native);
        ClientCard last = paid == rat ? drident : rat;
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && bull.Overlays.Single() == last.Id
            && ai.OnSelectCard(new[] { last }, 1, 1, HintMsg.RemoveXyz, false).Single() == last,
            "Retain the native search with the other material, " + scenario);
        bull.RawOverlays.Clear();
        duel.AddCard(CardLocation.Grave, last, 0, bot.Graveyard.Count, last.Position, last.Id);
        BeginLink(bull, native);
        duel.SolvingChainIndex = 1;
        ClientCard fraktall = DeckCard(Id.Fraktall);
        var choices = drawn ? new[] { fraktall } : new[] { DeckCard(Id.Ratpier), fraktall };
        Check(ai.OnSelectCard(choices, 1, 1, HintMsg.AddToHand, false).Single() == fraktall
            && !ai.HaveSelectedCards(), "Search Fraktall after the independent Ratpier effect, " + scenario);
    }

    private static MainPhase OpeningMenu(bool trapsFirst)
    {
        MainPhase menu = Menu();
        if (bot.HasInHand(Id.Ratpier)) Normal(menu, Id.Ratpier);
        foreach (ClientCard card in bot.Hand.OrderBy(c => c.Id == Id.InfiniteImpermanence ? (trapsFirst ? -1 : 1) : 0))
            if (card.IsCode(Id.Golgonda, Id.Booty, Id.InfiniteImpermanence)) OfferEffect(menu, card, 0);
        return menu;
    }

    private static void ProtectOpening(string scenario)
    {
        const int chixiao = 69248256, chengying = 96633955, dragite = 9464441, moYe = 20001443, taia = 56495147;
        bool rat = scenario == "Ratpier" || scenario == "reset";
        bool reverse = rat || scenario == "Spirit";
        bool use = scenario == "Golgonda" || scenario == "Spirit" || scenario == "Dragite" || rat;
        if (scenario == "Golgonda")
            Start(2, Id.Golgonda, Id.Booty, Id.Hammer, Id.Hammer, Id.Captain, Id.InfiniteImpermanence);
        else if (scenario == "no starter")
            Start(2, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring,
                Id.Hammer, Id.Hammer, Id.InfiniteImpermanence);
        else if (rat)
            Start(2, Id.Ratpier, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring,
                Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence);
        else Start(2, Id.Golgonda, Id.Booty, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring,
            Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence);

        int targetId = scenario == "Spirit" ? Id.SpiritDragon
            : scenario == "Dragite" || scenario == "no WATER" ? dragite : chixiao;
        ClientCard target = Opponent(targetId, reverse ? 1 : 0);
        ClientCard other = Opponent(chengying, reverse ? 0 : 1);
        ClientField enemy = duel.Fields[1];
        if (scenario == "unknown hand") enemy.Hand.Add(new ClientCard(0, CardLocation.Hand, 0, 0) { Controller = 1 });
        else
        {
            foreach (int id in scenario == "no WATER" ? new[] { taia } : new[] { taia, moYe })
            {
                ClientCard fuel = Make(id, CardLocation.Grave);
                UpdateStats(fuel);
                fuel.Controller = 1;
                enemy.Graveyard.Add(fuel);
            }
        }
        if (scenario == "Necrovalley")
            duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(target, 1, null);
        if (scenario == "shared search" || scenario == "reset") ResolveSetup(target, 0);
        if (scenario == "spent negate")
        {
            ClientCard cost = enemy.Graveyard.First();
            enemy.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 1, 0, cost.Position, cost.Id);
            BeginLink(target, chixiao * 16 + 1);
            duel.CurrentChainInfo.Last().Targets.Add(other);
            duel.SolvingChainIndex = 1;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
        }
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = OpeningMenu(reverse);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool trap = move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.InfiniteImpermanence;
        Check(trap == use && (use || !ai.HaveSelectedCards()),
            (use ? "Spend" : "Keep") + " hand Impermanence before committing to the board, " + scenario);
        if (!use) return;

        ClientCard imperm = menu.ActivableCards[move.Index];
        duel.RemoveCard(CardLocation.Hand, imperm, 0, imperm.Sequence);
        duel.AddCard(CardLocation.SpellZone, imperm, 0, 2, (int)CardPosition.FaceUpAttack, imperm.Id);
        ai.OnMove(imperm, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        var offers = reverse ? new[] { target, other } : new[] { other, target };
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single() == target && !ai.HaveSelectedCards(),
            "Target the live interruption exactly once over Chengying, " + scenario);
        BeginLink(imperm);
        duel.CurrentChainInfo.Last().Targets.Add(target);
        if (targetId == dragite)
        {
            BeginLink(target, dragite * 16 + 1);
            duel.SolvingChainIndex = 2;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
        }
        else typeof(ClientCard).GetProperty("Disabled").SetValue(target, 1, null);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, imperm, 0, imperm.Sequence);
        duel.AddCard(CardLocation.Grave, imperm, 0, bot.Graveyard.Count, imperm.Position, imperm.Id);
        ai.OnMove(imperm, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        menu = OpeningMenu(!reverse);
        move = ai.OnSelectIdleCmd(menu);
        Check(rat ? move.Action == Action.Summon && menu.SummonableCards[move.Index].Id == Id.Ratpier
            : move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Golgonda,
            "Continue the actual starter without spending a second trap, " + scenario);
    }

    private static void QixingWindow(string scenario, int expected)
    {
        bool rat = scenario == "no lasting spell" || scenario == "lethal burn" || scenario == "spent spell";
        Start(2, rat ? Id.Ratpier : Id.Golgonda, rat ? Id.AshBlossomJoyousSpring : Id.Booty,
            Id.Hammer, Id.Hammer, Id.Captain, Id.InfiniteImpermanence);
        ClientCard qixing = Opponent(47710198, rat ? 0 : 1);
        ClientCard chixiao = Opponent(69248256, rat ? 1 : 0);
        if (scenario != "both spent" && scenario != "spell only" && scenario != "no lasting spell")
        {
            ClientCard moYe = Make(20001443, CardLocation.Grave);
            moYe.Controller = 1;
            UpdateStats(moYe);
            duel.Fields[1].Graveyard.Add(moYe);
        }
        if (scenario == "Lancea")
        {
            ClientCard lancea = Make(34267821, CardLocation.Grave);
            lancea.Controller = 1;
            duel.Fields[1].Graveyard.Add(lancea);
            ResolveSetup(lancea, 1);
        }
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(qixing, 1, null);
        if (scenario == "draw") ResolveSetup(qixing, 0);
        if (scenario == "spent summon" || scenario == "both spent" || scenario == "spell only"
            || scenario == "no lasting spell" || scenario == "new turn") ResolveSetup(qixing, 1);
        if (scenario == "spent spell" || scenario == "both spent") ResolveSetup(qixing, 2);
        if (scenario == "lethal burn" || scenario == "spent spell") bot.LifePoints = 1200;
        if (scenario == "survive burn") bot.LifePoints = 1201;
        if (scenario == "new turn")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = OpeningMenu(rat);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool trap = move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.InfiniteImpermanence;
        if (expected == 0)
        {
            Check(!trap && !ai.HaveSelectedCards(), "Hold Impermanence against Qixing, " + scenario);
            return;
        }
        var offers = rat ? new[] { qixing, chixiao } : new[] { chixiao, qixing };
        Check(trap && ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single().Id == expected
            && !ai.HaveSelectedCards(), "Target " + NamedCard.Get(expected).Name + " before opening, " + scenario);
    }

    private static void QixingPriority()
    {
        const int qixing = 47710198, chixiao = 69248256;
        QixingWindow("disabled", chixiao);
        QixingWindow("spent summon", chixiao);
        QixingWindow("Lancea", 0);
        QixingWindow("both spent", 0);
        QixingWindow("no lasting spell", 0);
        QixingWindow("fresh", qixing);
        QixingWindow("draw", qixing);
        QixingWindow("spell only", qixing);
        QixingWindow("lethal burn", 0);
        QixingWindow("survive burn", qixing);
        QixingWindow("spent spell", qixing);
        QixingWindow("new turn", qixing);
    }

    private static void InterruptFraktall(bool ash, ClientCard fraktall = null)
    {
        if (fraktall == null)
        {
            fraktall = DeckCard(Id.Fraktall);
            duel.AddCard(CardLocation.Hand, fraktall, 0, bot.Hand.Count, fraktall.Position, fraktall.Id);
        }
        BeginLink(fraktall, Id.Fraktall * 16);
        LeaveHand(fraktall.Id, CardLocation.Grave);
        ClientCard response = ash ? Make(Id.AshBlossomJoyousSpring, CardLocation.Grave) : Make(24224830, CardLocation.SpellZone);
        duel.AddCard(response.Location, response, 1, 0, response.Position, response.Id);
        BeginLink(response);
        duel.SolvingChainIndex = 2;
        if (!ash)
        {
            duel.CurrentChainInfo.Last().Targets.Add(fraktall);
            duel.RemoveCard(CardLocation.Grave, fraktall, 0, fraktall.Sequence);
            duel.AddCard(CardLocation.Removed, fraktall, 0, 0, fraktall.Position, fraktall.Id);
            ai.OnMove(fraktall, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
            duel.RemoveCard(CardLocation.SpellZone, response, 1, 0);
            duel.AddCard(CardLocation.Grave, response, 1, 0, response.Position, response.Id);
        }
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void RatpierBackup(string scenario)
    {
        // Turn two, after the last Ratpier and both spent Zoodiac Xyz.
        int starter = scenario == "direct" ? Id.Golgonda : scenario == "Watch" ? Id.Watch : Id.Booty;
        Start(2, Id.Ratpier, starter, Id.Hammer, scenario == "live Kitt" ? Id.Kitt : Id.Hammer,
            scenario == "no discard" ? Id.AshBlossomJoyousSpring : Id.Captain, Id.InfiniteImpermanence);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        LeaveHand(Id.Ratpier, CardLocation.Grave);
        ExtraGrave(Id.Drident);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        ClientCard bull = Body(Id.Broadbull, 0), tiger = Body(Id.Tigermortar, 1);
        foreach (ClientCard host in new[] { bull, tiger })
        {
            bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == host.Id));
            duel.LastSummonedCards.Add(host);
            ai.OnSpSummoned();
            duel.LastSummonedCards.Clear();
        }
        ClientCard rat = Body(Id.Ratpier, 4);
        Opponent(69248256, 0); // Chixiao
        Opponent(84815190, 1); // Baronne
        if (scenario == "loaded") tiger.RawOverlays.Add(Id.Ratpier);
        if (scenario == "no Champion") ExtraGrave(Id.Champion);
        if (scenario != "unspent") InterruptFraktall(scenario == "Ash");
        if (scenario == "Maxx C")
        {
            ClientCard tax = Make(23434538, CardLocation.Grave);
            tax.Controller = 1;
            duel.Fields[1].Graveyard.Add(tax);
            ResolveSetup(tax, 0);
        }
        MainPhase menu = Menu();
        int[] extra = { Id.Zexal, Id.Twins, Id.Ferrijit };
        if (scenario == "Ash") Array.Reverse(extra);
        foreach (int id in extra) OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == id));
        foreach (ClientCard card in bot.Hand.Where(c => c.IsSpell()))
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        if (scenario != "not offered") OfferHandEffect(menu, starter);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool recover = scenario == "Called By" || scenario == "Ash" || scenario == "direct" || scenario == "Watch";
        Check(move.Action == Action.SpSummon && extra[move.Index] == (recover ? Id.Zexal : Id.Ferrijit),
            "Choose " + (recover ? "Zexal" : "Ferrijit") + " on the Ratpier board, " + scenario);
        if (!recover) return;
        var pair = ai.OnSelectCard(new[] { tiger, bull }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Contains(bull) && pair.Contains(tiger) && bot.MonsterZone[4] == rat,
            "Retain the third Ratpier and use both spent Rank 4 monsters");
        ai.CleanSelectMaterials();
        bot.MonsterZone[0] = bot.MonsterZone[1] = null;
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Zexal));
        ClientCard zexal = Body(Id.Zexal, 0);
        zexal.RawOverlays.AddRange(new[] { Id.Broadbull, Id.Tigermortar });
        duel.LastSummonedCards.Add(zexal);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        FieldAfterFraktall(starter, scenario, zexal);
    }

    private static void FieldAfterFraktall(int starter, string scenario, ClientCard zexal)
    {
        MainPhase menu = Menu();
        OfferHandEffect(menu, starter);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Resume the field line after Fraktall, " + scenario);
        ClientCard field;
        if (starter == Id.Booty)
        {
            ClientCard booty = LeaveHand(Id.Booty, CardLocation.SpellZone);
            BeginLink(booty);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            menu = Menu();
            OfferEffect(menu, booty, Id.Booty * 16 + 1);
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Spend Booty to place Golgonda");
            BeginLink(booty, Id.Booty * 16 + 1);
            duel.RemoveCard(CardLocation.SpellZone, booty, 0, 0);
            duel.AddCard(CardLocation.Grave, booty, 0, bot.Graveyard.Count, booty.Position, booty.Id);
            duel.SolvingChainIndex = 1;
            field = ai.OnSelectCard(new[] { DeckCard(Id.Golgonda) }, 1, 1, HintMsg.ToField, false).Single();
            duel.AddCard(CardLocation.SpellZone, field, 0, 5, (int)CardPosition.FaceUpAttack, field.Id);
            ai.OnChainSolved(1);
            FinishChain();
        }
        else
        {
            if (starter == Id.Watch)
            {
                BeginLink(LeaveHand(Id.Watch, CardLocation.SpellZone));
                duel.SolvingChainIndex = 1;
                field = ai.OnSelectCard(new[] { DeckCard(Id.Golgonda) }, 1, 1, HintMsg.AddToHand, false).Single();
                duel.AddCard(CardLocation.Hand, field, 0, bot.Hand.Count, field.Position, field.Id);
                ai.OnChainSolved(1);
                FinishChain();
                menu = Menu();
                OfferHandEffect(menu, Id.Golgonda);
                Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Activate the field searched by Watch");
            }
            field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
            BeginLink(field);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
        }
        menu = Menu();
        OfferEffect(menu, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Take the available Golgonda summon, " + scenario);
        BeginLink(field, Id.Golgonda * 16);
        ClientCard captain = bot.Hand.Single(c => c.Id == Id.Captain);
        Check(ai.OnSelectCard(new[] { captain }, 1, 1, HintMsg.Discard, false).Single() == captain,
            "Use the reserved Captain as the only Springans discard");
        LeaveHand(Id.Captain, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        var offers = bot.ExtraDeck.Where(c => c.IsCode(Id.GungHo, Id.Merrymaker)).Reverse().ToArray();
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single().Id == Id.Merrymaker
            && (zexal == null || bot.MonsterZone[0] == zexal && zexal.OverlayCount == 2),
            zexal == null ? "Reach Merrymaker after the paid interruption" : "Reach Merrymaker with Zexal still armed");
    }

    private static MainPhaseAction WithoutPlanner(MainPhase menu)
    {
        var gate = (SemaphoreSlim)ai.Executor.GetType().GetField("SearchSlots",
            BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        int held = 0;
        try
        {
            while (gate.Wait(0)) held++;
            return ai.OnSelectIdleCmd(menu);
        }
        finally
        {
            if (held > 0) gate.Release(held);
        }
    }

    private static MainPhase FraktallOpeningMenu(bool reverse, bool trapOffered = true, bool normalAvailable = true,
        bool tallySpent = false)
    {
        MainPhase menu = Menu();
        foreach (ClientCard card in bot.Hand.Where(c => normalAvailable && c.IsCode(Id.Fraktall, Id.Rockey, Id.Brothers, Id.Ratpier)))
        {
            Normal(menu, card.Id);
            card.ActionIndex[(int)Action.SetMonster] = menu.MonsterSetableCards.Count;
            menu.MonsterSetableCards.Add(card);
        }
        foreach (ClientCard card in bot.Hand.Where(c => c.IsSpell() || c.IsTrap()))
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
        }
        foreach (ClientCard card in reverse ? bot.Hand.Reverse() : bot.Hand)
        {
            if (card.IsCode(Id.Fraktall)) OfferEffect(menu, card, Id.Fraktall * 16);
            if (!tallySpent && card.IsCode(Id.Tally)) OfferEffect(menu, card, Id.Tally * 16);
            if (card.IsCode(Id.Golgonda, Id.Booty, Id.Watch, Id.Barrage, Id.Tenki)
                || trapOffered && card.IsCode(Id.InfiniteImpermanence)) OfferEffect(menu, card, 0);
        }
        return menu;
    }

    private static void FraktallBeforeTenki(string scenario)
    {
        Start(2, Id.Golgonda, Id.Booty, Id.Fraktall, Id.Tenki, Id.Brothers, Id.InfiniteImpermanence);
        Opponent(Id.BlueEyes, 0, true);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        Opponent(Id.Tyrant, 2);
        Opponent(Id.UltimateSpirit, 3, true);
        Opponent(Id.Magia, 4);
        duel.AddCard(CardLocation.SpellZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        duel.AddCard(CardLocation.SpellZone, Id.TrueLight, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.SpellZone, 0, 1, 4, (int)CardPosition.FaceDownDefence);
        if (scenario == "spent") ResolveSetup(sifr, 0);
        if (scenario == "no field")
        {
            LeaveHand(Id.Golgonda, CardLocation.Grave);
            LeaveHand(Id.Booty, CardLocation.Grave);
        }
        bool protect = scenario == "stock" || scenario == "reversed";
        MainPhase menu = FraktallOpeningMenu(scenario == "reversed", scenario != "no trap offer");
        MainPhaseAction move = scenario == "stock" ? ai.OnSelectIdleCmd(menu) : WithoutPlanner(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == (protect ? Id.Fraktall : Id.Tenki)
            && !ai.HaveSelectedCards(), "Keep Impermanence available before Tenki only for a live Sifr line, " + scenario);
    }

    private static void SifrOpening(string scenario, bool ratpier = false)
    {
        // Blue-Eyes turn two. Fraktall pays from hand before Sifr can respond.
        bool barrage = scenario == "Barrage" || scenario == "no field";
        int body = scenario == "Watch" ? Id.Rockey : ratpier || scenario == "Barrage" ? Id.Brothers : Id.Captain;
        Start(2, Id.Golgonda, Id.Booty, Id.Fraktall, ratpier ? Id.Ratpier : barrage ? Id.Barrage : Id.Watch, body,
            scenario == "no trap" ? Id.Hammer : Id.InfiniteImpermanence);
        ClientCard sifr = Opponent(scenario == "absent" ? 89631139 : Id.Sifr, 0, true);
        ClientCard ultimate = Opponent(89604813, 1, true);
        ClientCard magia = Opponent(Id.Magia, 2);
        ClientCard tyrant = Opponent(Id.Tyrant, 3);
        ClientCard white = Opponent(Id.BlueEyes, 4, true);
        if (scenario != "no set") duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(sifr, 1, null);
        if (scenario == "spent" || scenario == "reset") ResolveSetup(sifr, 0);
        if (scenario == "other copy") ResolveSetup(Opponent(Id.Sifr, 5), 0);
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "no Fraktall") LeaveHand(Id.Fraktall, CardLocation.Grave);
        if (scenario == "no field" || scenario == "no discard") LeaveHand(Id.Booty, CardLocation.Grave);
        if (scenario == "no field") LeaveHand(Id.Golgonda, CardLocation.Removed);
        if (scenario == "no discard")
        {
            LeaveHand(Id.Watch, CardLocation.Grave);
            LeaveHand(body, CardLocation.Removed);
        }
        bool protect = scenario == "Watch" || scenario == "Barrage" || scenario == "reversed"
            || scenario == "admitted" || scenario == "reset" || scenario == "other copy";
        MainPhase menu = FraktallOpeningMenu(scenario == "reversed", scenario != "unoffered");
        MainPhaseAction move = scenario == "admitted" ? ai.OnSelectIdleCmd(menu) : WithoutPlanner(menu);
        if (ratpier && !protect)
        {
            Check(move.Action == Action.Summon && menu.SummonableCards[move.Index].Id == Id.Ratpier
                && !ai.HaveSelectedCards(), "Keep the normal Ratpier opening, " + scenario);
            return;
        }
        int spell = barrage ? Id.Barrage : Id.Golgonda;
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == (protect ? Id.Fraktall : spell)
            && !ai.HaveSelectedCards(), (protect ? "Keep Impermanence live against Sifr" : "Keep the usual spell order")
                + (ratpier ? " before Ratpier, " : ", ") + scenario);
        if (!ratpier && scenario != "Watch" && scenario != "Barrage" && scenario != "reversed") return;
        ClientCard fraktall = menu.ActivableCards[move.Index];
        BeginLink(fraktall, Id.Fraktall * 16);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        BeginLink(sifr, Id.Sifr * 16);
        ClientCard trap = bot.Hand.Single(c => c.Id == Id.InfiniteImpermanence);
        Check(bot.IsFieldEmpty() && ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }) == 0,
            "Chain hand Impermanence after paying Fraktall, " + scenario);
        LeaveHand(trap.Id, CardLocation.SpellZone);
        var offers = ratpier ? new[] { sifr, tyrant, ultimate, magia } : new[] { white, magia, tyrant, sifr, ultimate };
        if (scenario == "reversed") Array.Reverse(offers);
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Disable, false).Single() == sifr && !ai.HaveSelectedCards(),
            "Target Sifr exactly once, " + scenario);
        BeginLink(trap);
        duel.CurrentChainInfo.Last().Targets.Add(sifr);
        BeginLink(ultimate, ultimate.Id * 16 + 1);
        duel.SolvingChainIndex = 4;
        duel.NegatedChainIndexList.Add(3);
        ai.OnChainSolved(4);
        duel.SolvingChainIndex = 2;
        if (ratpier) duel.CurrentChainInfo[1].Targets.Add(sifr);
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        duel.RemoveCard(CardLocation.SpellZone, trap, 0, 0);
        duel.AddCard(CardLocation.Grave, trap, 0, bot.Graveyard.Count, trap.Position, trap.Id);
        FinishChain();
        menu = FraktallOpeningMenu(ratpier && scenario == "reversed");
        move = ratpier && scenario == "reversed" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == spell
            && bot.Graveyard.Contains(fraktall) && bot.Graveyard.Contains(trap) && !ai.HaveSelectedCards(),
            "Use " + NamedCard.Get(spell).Name + " after Ultimate stops Impermanence and Sifr stops Fraktall");
    }

    private static void ProtectGolgonda(string scenario)
    {
        // The hand and simultaneous offers come from the second-turn Swordsoul opening.
        int starter = scenario == "direct" ? Id.Golgonda : Id.Booty;
        bool reverse = scenario == "Ash";
        Start(2, Id.Fraktall, starter, Id.Hammer, Id.Hammer, Id.Captain, Id.InfiniteImpermanence);
        bot.LifePoints = 6800;
        ClientCard chixiao = Opponent(Id.Chixiao, 0);
        ClientCard chengying = Opponent(scenario == "absent" ? 84815190 : 96633955, 1);
        foreach (int id in new[] { 20001443, 56495147, 93490856 })
        {
            ClientCard fuel = Make(id, CardLocation.Grave);
            UpdateStats(fuel);
            fuel.Controller = 1;
            duel.Fields[1].Graveyard.Add(fuel);
        }
        if (!reverse) duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        MainPhase menu = FraktallOpeningMenu(reverse);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard imperm = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.InfiniteImpermanence
            && ai.OnSelectCard(new[] { chengying, chixiao }, 1, 1, HintMsg.Disable, false).Single() == chixiao,
            "Keep the hand Impermanence window ahead of Fraktall, " + scenario);
        ResolveSetup(imperm, 0);
        duel.RemoveCard(CardLocation.SpellZone, imperm, 0, 0);
        duel.AddCard(CardLocation.Grave, imperm, 0, bot.Graveyard.Count, imperm.Position, imperm.Id);
        typeof(ClientCard).GetProperty("Disabled").SetValue(chixiao, 1, null);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(chengying, 1, null);
        if (scenario == "spent" || scenario == "reset")
        {
            ClientCard hammer = LeaveHand(Id.Hammer, CardLocation.SpellZone);
            hammer.Position = (int)CardPosition.FaceDownDefence;
            ResolveSetup(chengying, 0);
            duel.RemoveCard(CardLocation.SpellZone, hammer, 0, 0);
            duel.AddCard(CardLocation.Removed, hammer, 0, 0, hammer.Position, hammer.Id);
            duel.RemoveCard(CardLocation.Grave, imperm, 0, 0);
            duel.AddCard(CardLocation.Removed, imperm, 0, 1, imperm.Position, imperm.Id);
        }
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "no discard") LeaveHand(Id.Captain, CardLocation.Removed);
        if (scenario == "no Merry")
        {
            ExtraGrave(Id.Merrymaker);
            ExtraGrave(Id.Merrymaker);
        }
        menu = FraktallOpeningMenu(reverse);
        move = scenario == "admitted" ? ai.OnSelectIdleCmd(menu) : WithoutPlanner(menu);
        bool protect = scenario == "Called By" || reverse || scenario == "direct" || scenario == "reset" || scenario == "admitted";
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == (protect ? Id.Fraktall : starter)
            && !ai.HaveSelectedCards(), (protect ? "Pay Fraktall before exposing Golgonda" : "Keep the usual field fallback")
                + ", " + scenario);
        if (!protect || scenario == "reset" || scenario == "admitted") return;
        ClientCard fraktall = menu.ActivableCards[move.Index];
        InterruptFraktall(reverse, fraktall);
        Check(fraktall.Location == (reverse ? CardLocation.Grave : CardLocation.Removed)
            && bot.IsFieldEmpty() && bot.HasInHand(starter) && bot.HasInHand(Id.Captain),
            "No field card for Chengying after the paid interruption, " + scenario);
        FieldAfterFraktall(starter, scenario, null);
    }

    private static void FraktallLine(bool interrupted)
    {
        Start(1, Id.Fraktall, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring,
            interrupted ? Id.Tenki : Id.AshBlossomJoyousSpring);
        if (interrupted)
        {
            MainPhase first = Menu();
            Normal(first, Id.Fraktall);
            OfferHandEffect(first, Id.Fraktall, Id.Fraktall * 16);
            OfferHandEffect(first, Id.Tenki);
            MainPhaseAction opening = ai.OnSelectIdleCmd(first);
            Check(opening.Action == Action.Activate && opening.Index == 1, "Try Tenki before paying Fraktall");
            NegateWithAsh(LeaveHand(Id.Tenki, CardLocation.SpellZone), 0);
        }
        MainPhase menu = Menu();
        Normal(menu, Id.Fraktall);
        OfferHandEffect(menu, Id.Fraktall, Id.Fraktall * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && !ai.HaveSelectedCards(),
            interrupted ? "Replan through Fraktall after Tenki loses its search" : "Start the Fraktall line from hand");
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.Grave);
        BeginLink(fraktall, Id.Fraktall * 16);
        duel.SolvingChainIndex = 1;
        ClientCard kitt = DeckCard(Id.Kitt);
        var pick = ai.OnSelectCard(new[] { DeckCard(Id.Nervall), kitt }, 1, 1, HintMsg.ToGrave, false);
        Check(pick.Single() == kitt, "Send Kitt before Nervall");
    }

    private static void KerassOpening()
    {
        Start(1, Id.Tally, Id.Nervall, Id.AshBlossomJoyousSpring, Id.Kerass, Id.Tally);
        MainPhase menu = Menu();
        Normal(menu, Id.Nervall, Id.AshBlossomJoyousSpring, Id.Kerass);
        foreach (ClientCard card in bot.Hand.Where(c => c.Id == Id.Tally))
        {
            card.ActionIndex[(int)Action.SetSpell] = menu.SpellSetableCards.Count;
            menu.SpellSetableCards.Add(card);
            OfferEffect(menu, card, Id.Tally * 16);
        }
        OfferHandEffect(menu, Id.Kerass, Id.Kerass * 16);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.Activate && action.Index == 2, "Use Kerass before setting both copies of Tally");
        ClientCard nervall = bot.Hand.First(c => c.Id == Id.Nervall);
        BeginLink(bot.Hand.First(c => c.Id == Id.Kerass), Id.Kerass * 16);
        Check(ai.OnSelectCard(new[] { nervall }, 1, 1, HintMsg.Discard, false).Single() == nervall,
            "Pay Kerass with the offered Nervall");
        LeaveHand(Id.Nervall, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.Kerass, CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(nervall, -1), "Use the discarded Nervall trigger");
        BeginLink(nervall);
        duel.SolvingChainIndex = 1;
        ClientCard fraktall = DeckCard(Id.Fraktall);
        var search = ai.OnSelectCard(new[] { DeckCard(Id.Kitt), fraktall, DeckCard(Id.SpringKitt) },
            1, 1, HintMsg.AddToHand, false);
        Check(search.Single() == fraktall, "Search Fraktall to extend the empty-grave opener");
    }

    private static void LastSpringKitt(string scenario)
    {
        Start(4, Id.SpringKitt, Id.Golgonda, Id.Booty, Id.Fraktall);
        bot.LifePoints = 7300;
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        ClientCard ultimate = Opponent(89604813, 1, scenario == "defense");
        Opponent(Id.Sifr, 3);
        if (scenario != "live")
        {
            BeginLink(field, Id.Golgonda * 16);
            LeaveHand(Id.Booty, CardLocation.Grave);
            BeginLink(ultimate, ultimate.Id * 16 + 1);
            duel.NegatedChainIndexList.Add(1);
            FinishChain();
        }
        else LeaveHand(Id.Booty, CardLocation.Grave);
        if (scenario == "reset")
        {
            duel.Turn = 6;
            ai.OnNewTurn();
            ai.OnNewPhase();
            bot.LifePoints = 8000;
        }
        MainPhase menu = Menu();
        Normal(menu, Id.SpringKitt);
        if (scenario != "missing") menu.MonsterSetableCards.Add(menu.SummonableCards.Single());
        if (scenario == "live") OfferEffect(menu, field, Id.Golgonda * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (scenario == "live")
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field,
                "Preserve the live Golgonda discard before setting Springans Kitt");
        else
            Check((move.Action == Action.SetMonster) == (scenario == "blocked") && !ai.HaveSelectedCards(),
                "Set the last Springans Kitt against visible lethal after a stopped field, " + scenario);
    }

    private static MainPhase RatpierMenu(ClientCard field, bool reversed, bool allowSet)
    {
        MainPhase menu = Menu();
        Normal(menu, Id.Ratpier);
        if (allowSet) menu.MonsterSetableCards.Add(menu.SummonableCards.Single());
        if (bot.HasInHand(Id.Booty))
        {
            menu.SpellSetableCards.Add(bot.Hand.Single(c => c.Id == Id.Booty));
            if (reversed) OfferEffect(menu, field, Id.Golgonda * 16);
            OfferHandEffect(menu, Id.Booty);
            if (!reversed) OfferEffect(menu, field, Id.Golgonda * 16);
        }
        return menu;
    }

    private static void RatpierAgainstBlazar(string scenario)
    {
        const int cosmicBlazar = 21123811;
        bool alone = scenario == "B05" || scenario == "disabled" || scenario == "no Blazar" || scenario == "defense"
            || scenario == "Lancea" || scenario == "Iron Wall";
        bool reversed = scenario == "reversed";
        var grave = new[] { Id.InfiniteImpermanence, Id.Golgonda, Id.Tally, Id.Brothers, Id.SpringKitt,
            Id.Regulus, Id.Captain, Id.Fraktall, alone ? Id.Barrage : Id.Watch };
        var hand = new[] { Id.Booty, Id.Ratpier, Id.Golgonda };
        if (reversed) Array.Reverse(hand);
        Start(4, grave.Concat(hand).ToArray());
        foreach (int id in grave) LeaveHand(id, CardLocation.Grave);
        if (alone) LeaveHand(Id.Booty, CardLocation.Grave);
        ExtraGrave(Id.Merrymaker);
        ExtraGrave(Id.Champion);
        ExtraGrave(Id.GungHo);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard rat = bot.Hand.Single(c => c.Id == Id.Ratpier);
        bot.LifePoints = 7300;
        ClientCard blazar = scenario == "no Blazar" ? null : Opponent(cosmicBlazar, 0);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(blazar, 1, null);
        bool defense = scenario == "defense";
        Opponent(Id.Sifr, 1, defense);
        Opponent(Id.Tyrant, 2, defense);
        ClientCard ultimate = scenario == "bait" ? null : Opponent(Id.UltimateSpirit, 3, defense);
        Opponent(Id.BlueEyes, 4, defense);
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "Iron Wall") duel.AddCard(CardLocation.SpellZone, 30459350, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "spent" || scenario == "reset") ResolveSetup(ultimate, 1);
        if (scenario == "reset")
        {
            duel.Turn = 6;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = RatpierMenu(field, reversed, scenario != "no set");
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (alone)
        {
            Check(move.Action == (scenario == "B05" ? Action.SetMonster : Action.Summon)
                && move.Index == 0 && !ai.HaveSelectedCards(), scenario == "B05"
                ? "Set the last Ratpier against lethal Cosmic Blazar, B05"
                : "Keep Ratpier as the starter without a live lethal threat, " + scenario);
            return;
        }
        if (scenario == "bait" || scenario == "spent" || scenario == "no set")
        {
            Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == rat && !ai.HaveSelectedCards(),
                "Keep the Ratpier summon before the payable field, " + scenario);
            if (scenario != "bait") return;
            // With no Ultimate Spirit, drawing Blazar leaves the field free to summon.
            LeaveHand(Id.Ratpier, CardLocation.MonsterZone);
            duel.LastSummonPlayer = 0;
            duel.SummoningCards.Add(rat);
            ai.OnSummoning();
            BeginLink(blazar, cosmicBlazar * 16 + 1);
            duel.RemoveCard(CardLocation.MonsterZone, blazar, 1, blazar.Sequence);
            duel.AddCard(CardLocation.Removed, blazar, 1, 0, blazar.Position, blazar.Id);
            duel.SolvingChainIndex = 1;
            duel.RemoveCard(CardLocation.MonsterZone, rat, 0, rat.Sequence);
            duel.AddCard(CardLocation.Grave, rat, 0, bot.Graveyard.Count, rat.Position, rat.Id);
            duel.SummoningCards.Clear();
            ai.OnChainSolved(1);
            FinishChain();
            menu = Menu();
            OfferHandEffect(menu, Id.Booty);
            OfferEffect(menu, field, Id.Golgonda * 16);
            move = ai.OnSelectIdleCmd(menu);
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field && !ai.HaveSelectedCards(),
            "Use the offered Golgonda ignition with Booty in hand, " + scenario);
        ClientCard booty = bot.Hand.Single(c => c.Id == Id.Booty);
        if (!reversed) BeginLink(field, Id.Golgonda * 16);
        Check(ai.OnSelectCard(new[] { booty }, 1, 1, HintMsg.Discard, false).Single() == booty && !ai.HaveSelectedCards(),
            "Pay only the offered Booty, " + scenario);
        LeaveHand(Id.Booty, CardLocation.Grave);
        if (reversed) BeginLink(field, Id.Golgonda * 16);
        if (scenario == "bait")
        {
            duel.SolvingChainIndex = 1;
            ClientCard merry = bot.ExtraDeck.Single(c => c.Id == Id.Merrymaker);
            Check(ai.OnSelectCard(new[] { merry }, 1, 1, HintMsg.SpSummon, false).Single() == merry
                && !ai.HaveSelectedCards(), "Keep the Merrymaker summon after Blazar stopped Ratpier");
            return;
        }
        bool fieldLost = scenario == "Blazar answers";
        if (fieldLost)
        {
            BeginLink(blazar, cosmicBlazar * 16);
            duel.RemoveCard(CardLocation.MonsterZone, blazar, 1, blazar.Sequence);
            duel.AddCard(CardLocation.Removed, blazar, 1, 0, blazar.Position, blazar.Id);
        }
        else BeginLink(ultimate, Id.UltimateSpirit * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        if (fieldLost)
        {
            duel.RemoveCard(CardLocation.SpellZone, field, 0, 5);
            duel.AddCard(CardLocation.Grave, field, 0, bot.Graveyard.Count, field.Position, field.Id);
        }
        ai.OnChainSolved(2);
        FinishChain();
        menu = RatpierMenu(field, reversed, true);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == (fieldLost ? Action.Summon : Action.SetMonster) && move.Index == 0
            && bot.Hand.Single() == rat && bot.Graveyard.Contains(booty) && !ai.HaveSelectedCards(),
            (fieldLost ? "Summon Ratpier after Blazar left" : "Set Ratpier after Ultimate Spirit stopped the field")
            + ", " + scenario);
    }

    private static void KittSet()
    {
        Start(1, Id.Nervall, Id.Kitt, Id.Nervall, Id.Watch, Id.Hammer);
        // Watch already searched the field. There is still no Springans discard.
        LeaveHand(Id.Watch, CardLocation.Grave);
        ClientCard field = DeckCard(Id.Golgonda);
        duel.AddCard(CardLocation.SpellZone, field, 0, 5, (int)CardPosition.FaceUpAttack, field.RawId);
        ai.OnMove(field, 0, (int)CardLocation.Deck, 0, (int)CardLocation.SpellZone);
        LeaveHand(Id.Hammer, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
        MainPhase menu = Menu();
        Normal(menu, Id.Nervall, Id.Kitt, Id.Nervall);
        foreach (ClientCard card in bot.Hand)
        {
            card.ActionIndex[(int)Action.SetMonster] = menu.MonsterSetableCards.Count;
            menu.MonsterSetableCards.Add(card);
        }
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        Check(action.Action == Action.SetMonster && action.Index == 1, "Set Kitt with Hammer when no discard remains");
    }

    private static void TallyGroup(bool proper, int spaces)
    {
        Start(1, Id.Tally, Id.SpringKitt);
        ClientCard champion = Body(Id.Champion, 0);
        champion.RawOverlays.AddRange(new[] { Id.Merrymaker, Id.Rockey });
        if (proper) champion.RawOverlays.AddRange(new[] { Id.Ratpier, Id.Fraktall });
        for (int i = 1; i < 5 - spaces; i++) Body(i == 1 ? Id.Regulus : Id.Kerass, i);
        BeginLink(LeaveHand(Id.Tally, CardLocation.SpellZone), Id.Tally * 16);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 1), "Pay materials from the Champion stack");
        ClientCard[] offered = champion.Overlays.Reverse().Select(id => Make(id, CardLocation.Overlay)).ToArray();
        int count = Math.Min(proper ? 3 : 2, spaces);
        var detached = ai.OnSelectCard(offered, 1, Math.Min(offered.Length, 3), HintMsg.RemoveXyz, false);
        Check(detached.Count == count && detached.All(offered.Contains) && detached.Any(c => c.Id == Id.Rockey)
            && detached.Any(c => c.Id == Id.Merrymaker) && (count < 3 || detached.Any(c => c.Id == Id.Fraktall)),
            "Detach exactly " + count + " from " + offered.Length + " offered materials for " + spaces + " open zones");
        foreach (ClientCard material in detached)
        {
            champion.RawOverlays.Remove(material.Id);
            material.Location = CardLocation.Grave;
            bot.Graveyard.Add(material);
        }
        duel.SolvingChainIndex = 1;
        ClientCard brothers = DeckCard(Id.Brothers);
        var target = ai.OnSelectCard(new[] { DeckCard(Id.SpringKitt), brothers }, 1, 1, HintMsg.AddToHand, false);
        Check(target.Single() == brothers, "Avoid searching a second Springans Kitt when one is already in hand");
        duel.AddCard(CardLocation.Hand, brothers, 0, bot.Hand.Count, brothers.Position, brothers.Id);
        ai.OnMove(brothers, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 2), "Use the paid Tally revival");
        var choices = bot.Hand.Concat(bot.Graveyard.Where(c => c.Id == Id.Rockey || proper && c.Id == Id.Merrymaker)).ToList();
        var group = ai.OnSelectCard(choices, count, count, 0, false);
        Check(group.Count == count && group.All(choices.Contains) && group.Any(c => c.Id == Id.SpringKitt)
            && group.Any(c => c.Id == Id.Rockey) && (count < 3 || group.Any(c => c.Id == Id.Merrymaker)),
            "Preserve the distinct Gung-Ho pair and revive a properly summoned Merrymaker only when room permits");
    }

    private static void TallyPayment(string label, int need, int flood = 0, bool disabled = false,
        bool rockey = true, int hand = 0, int zones = 4, int min = 1, int max = 3,
        bool early = false, bool proper = true)
    {
        Start(2, new[] { Id.Tally }.Concat(Enumerable.Repeat(Id.SpringKitt, hand)).ToArray());
        duel.LastSummonPlayer = 0;
        if (!proper)
        {
            BeginLink(Make(Id.Golgonda, CardLocation.SpellZone));
            duel.SolvingChainIndex = 1;
        }
        ClientCard merry = Body(Id.Merrymaker, 0);
        duel.LastSummonedCards.Add(merry);
        ai.OnSpSummoned();
        if (!proper) FinishChain();
        merry.Location = CardLocation.Overlay;
        ai.OnMove(merry, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
        ClientCard champion = Body(Id.Champion, 0);
        if (proper)
            champion.RawOverlays.AddRange(new[] { Id.Ratpier, Id.Fraktall });
        else
            champion.RawOverlays.Add(Id.Fraktall);
        champion.RawOverlays.Add(Id.Merrymaker);
        if (rockey) champion.RawOverlays.Add(Id.Rockey);
        duel.LastSummonedCards.Clear();
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        for (int i = 1; i < 5 - zones; ++i) Body(i == 1 ? Id.Regulus : Id.Kitt, i);
        ClientCard blocker = null;
        if (flood == 59822133) blocker = Opponent(flood, 0);
        if (flood == 47355498)
        {
            blocker = Make(flood, CardLocation.SpellZone);
            UpdateStats(blocker);
            blocker.Controller = 1;
            blocker.Sequence = 5;
            duel.Fields[1].SpellZone[5] = blocker;
        }
        if (disabled)
            typeof(ClientCard).GetProperty("Disabled").SetValue(blocker, 1, null);

        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        ClientCard spell = LeaveHand(Id.Tally, CardLocation.SpellZone);
        if (!early) BeginLink(spell, Id.Tally * 16);
        bool pay = ai.OnSelectYesNo(Id.Tally * 16 + 1);
        if (need == 0)
        {
            Check(!pay && !ai.HaveSelectedCards(), label + " declines the optional detach");
            return;
        }
        Check(action.Action == Action.Activate && pay, label + " accepts Tally and its payable cost");
        var offered = champion.Overlays.Select(id => Make(id, CardLocation.Overlay)).ToList();
        var chosen = ai.OnSelectCard(offered, min, Math.Min(offered.Count, max), HintMsg.RemoveXyz, false);
        Check(chosen.Count == need && chosen.Distinct().Count() == need && chosen.All(offered.Contains),
            label + " detaches exactly " + need + " offered materials");
        if (need == 2 && proper && !rockey && (flood == 0 || disabled))
            Check(chosen.Any(c => c.Id == Id.Merrymaker), "Revive the properly summoned Merrymaker alongside the search");
    }

    private static void TallyLimits()
    {
        const int spirit = 59822133, valley = 47355498;
        TallyPayment("Unrestricted Champion", 3);
        TallyPayment("Spirit Dragon", 1, spirit);
        TallyPayment("Negated Spirit Dragon", 3, spirit, disabled: true);
        TallyPayment("Necrovalley with only the search", 1, valley);
        TallyPayment("Necrovalley and a held Kitt", 2, valley, hand: 1);
        TallyPayment("Necrovalley and two held Kitts", 3, valley, hand: 2);
        TallyPayment("Negated Necrovalley", 3, valley, disabled: true);
        TallyPayment("No Rockey among the original materials", 2, rockey: false);
        TallyPayment("Golgonda Merrymaker cannot return", 1, rockey: false, proper: false);
        TallyPayment("Only one open main zone", 1, zones: 1);
        TallyPayment("No open main zone", 0, zones: 0);
        TallyPayment("Server maximum below available bodies", 2, max: 2);
        TallyPayment("Server minimum above preferred cost", 2, spirit, min: 2);
        TallyPayment("Pre-chain unrestricted activation", 3, early: true);
        TallyPayment("Pre-chain Spirit Dragon", 1, spirit, early: true);
    }

    private static void GungHo(bool graveMachine)
    {
        Start();
        Body(Id.Champion, 0);
        ClientCard gung = Body(Id.GungHo, 1);
        gung.RawOverlays.AddRange(new[] { Id.Rockey, Id.SpringKitt });
        if (graveMachine) bot.Graveyard.Add(Make(Id.Merrymaker, CardLocation.Grave));
        else Body(Id.Merrymaker, 2);
        Check(!ai.OnSelectEffectYn(gung, Id.GungHo * 16), "Reserve Gung-Ho's shared effect instead of taking Captain");
        MainPhase menu = Menu();
        OfferEffect(menu, gung, Id.GungHo * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Commit Gung-Ho's two materials for Regulus");
        BeginLink(gung, Id.GungHo * 16 + 1);
        gung.RawOverlays.Clear();
        duel.SolvingChainIndex = 1;
        ClientCard regulus = DeckCard(Id.Regulus);
        var target = ai.OnSelectCard(new[] { DeckCard(Id.Captain), regulus }, 1, 1, HintMsg.OperateCard, false);
        Check(target.Single() == regulus, "Select Regulus from the actual deck prompt");
        int expected = graveMachine ? 1190 : 1152;
        Check(ai.OnSelectOption(new[] { 1190, 1152 }) == (expected == 1190 ? 0 : 1)
            && ai.OnSelectOption(new[] { 1152, 1190 }) == (expected == 1190 ? 1 : 0),
            graveMachine ? "Add Regulus when Merrymaker is an equip" : "Summon Regulus directly without a graveyard equip");
    }

    private static void RegulusFollowUp(string scenario)
    {
        // After the one-material Tally, Merrymaker may still be under Champion.
        // Gung-Ho pays both materials before the Deck and option prompts.
        Start(2, Id.Rockey, Id.SpringKitt, Id.Captain, Id.Rockey);
        ClientCard champion = Body(Id.Champion, 0);
        ClientCard gung = Body(Id.GungHo, 1);
        if (scenario == "negated attach") ExtraGrave(Id.Merrymaker);
        else champion.RawOverlays.Add(Id.Merrymaker);
        if (scenario == "spent Kitt") ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
        if (scenario == "one zone")
        {
            Body(Id.Fraktall, 2);
            Body(Id.Kitt, 3);
        }
        if (scenario == "Necrovalley")
            duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "Captain") LeaveHand(Id.Captain, CardLocation.Grave);
        if (scenario == "two Rockeys") LeaveHand(Id.Rockey, CardLocation.Grave);
        ClientCard rockey = LeaveHand(Id.Rockey, CardLocation.Overlay);
        ClientCard kitt = LeaveHand(Id.SpringKitt, CardLocation.Overlay);
        gung.RawOverlays.AddRange(new[] { rockey.Id, kitt.Id });
        BeginLink(gung, Id.GungHo * 16 + 1);
        gung.RawOverlays.Clear();
        foreach (ClientCard material in new[] { rockey, kitt })
        {
            duel.AddCard(CardLocation.Grave, material, 0, bot.Graveyard.Count, material.Position, material.Id);
            ai.OnMove(material, 0, (int)CardLocation.Overlay, 0, (int)CardLocation.Grave);
        }
        if (scenario == "Crow") BanishWithCrow(rockey);
        duel.SolvingChainIndex = 1;
        ClientCard take = DeckCard(scenario == "other monster" ? Id.SpringKitt : Id.Regulus);
        var choices = new[] { DeckCard(Id.Brothers), take };
        Check(ai.OnSelectCard(choices, 1, 1, HintMsg.OperateCard, false).Single() == take,
            "Use the actual Gung-Ho Deck selection, " + scenario);
        bool direct = scenario == "revive Rockey" || scenario == "Crow" || scenario == "Necrovalley";
        int[] options = scenario == "Crow" || scenario == "Captain" ? new[] { 1152, 1190 } : new[] { 1190, 1152 };
        Check(options[ai.OnSelectOption(options)] == (direct ? 1152 : 1190),
            (direct ? "Summon directly" : "Add to hand") + " after both detachments, " + scenario);
        if (scenario != "revive Rockey") return;
        duel.AddCard(CardLocation.MonsterZone, take, 0, 2, (int)CardPosition.FaceUpAttack, take.Id);
        ai.OnMove(take, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ChainOffer(kitt, 1), "Kitt can still revive the only Machine after Regulus arrives");
        BeginLink(kitt, Id.SpringKitt * 16 + 1);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(new[] { rockey }, 1, 1, HintMsg.SpSummon, false).Single() == rockey
            && bot.MonsterZone[2] == take, "Keep Regulus and revive Rockey separately");
    }

    private static void HammerResponse(int count)
    {
        Start(2, Id.Hammer, Id.Nervall, Id.Kitt, Id.SpringKitt, Id.Fraktall);
        duel.Player = 1;
        ai.OnNewTurn();
        ai.OnNewPhase();
        ClientCard hammer = LeaveHand(Id.Hammer, CardLocation.SpellZone);
        hammer.Position = (int)CardPosition.FaceDownDefence;
        foreach (int id in new[] { Id.Nervall, Id.Kitt, Id.SpringKitt, Id.Fraktall }.Take(count))
            LeaveHand(id, CardLocation.Grave);
        Opponent(Id.Fraktall, 1);
        int action = ai.OnSelectChain(new[] { hammer }, new[] { Id.Hammer * 16 }, new[] { false });
        Check(action == (count == 4 ? 0 : -1), count == 4 ? "Use Hammer with four Tri-Brigades for Shuraig"
            : "Save Hammer instead of summoning a Link-2 on the first opposing body");
        if (count != 4) return;
        BeginLink(hammer, Id.Hammer * 16);
        var remaining = bot.Graveyard.ToList();
        for (int i = 0; i < count; i++)
        {
            bool finishable = i == 2;
            var next = ai.OnSelectCard(remaining, finishable ? 0 : 1, 1, HintMsg.Remove, finishable);
            Check(next != null && next.Count == 1 && remaining.Remove(next.Single()),
                "Pay a distinct offered Hammer card at selection " + (i + 1));
        }
        duel.SolvingChainIndex = 1;
        ClientCard shuraig = bot.ExtraDeck.First(c => c.Id == Id.Shuraig);
        Check(ai.OnSelectCard(new[] { shuraig }, 1, 1, HintMsg.SpSummon, false).Single() == shuraig,
            "Use the Link-4 after spending all four materials");
    }

    private static ClientCard ShuraigBoard(string scenario, bool kitt)
    {
        // The previous turn left Elf and Shuraig. The second Tenki has
        // no search target and the first already boosts the normal summon.
        Start(3, kitt ? Id.SpringKitt : Id.Rockey, Id.Tenki, Id.Tenki, Id.Fraktall, Id.Fraktall,
            Id.Fraktall, Id.Ratpier, Id.Ratpier, Id.Ratpier);
        LeaveHand(Id.Tenki, CardLocation.SpellZone, 2);
        foreach (int id in new[] { Id.Fraktall, Id.Ratpier, Id.Ratpier }) LeaveHand(id, CardLocation.Removed);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        LeaveHand(Id.Ratpier, CardLocation.Grave);
        foreach (int id in new[] { Id.Drident, Id.Shuraig, Id.Ferrijit, Id.Merrymaker, Id.Bearbrumm, Id.Champion })
            ExtraGrave(id);
        foreach (int id in new[] { Id.Broadbull, Id.Tigermortar, Id.Elf, Id.Shuraig })
            bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == id));
        Body(Id.Elf, 5);
        Body(Id.Shuraig, 2);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        if (scenario == "lost Tenki" || scenario == "short without Tenki")
        {
            ClientCard tenki = bot.SpellZone[2];
            duel.RemoveCard(CardLocation.SpellZone, tenki, 0, 2);
            duel.AddCard(CardLocation.Grave, tenki, 0, bot.Graveyard.Count, tenki.Position, tenki.Id);
            ai.OnMove(tenki, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        }
        else typeof(ClientCard).GetProperty("Attack").SetValue(fraktall, 2000, null);
        if (scenario == "short without Tenki") duel.Fields[1].LifePoints = 8001;
        if (scenario == "exact" || scenario == "short") duel.Fields[1].LifePoints = scenario == "exact" ? 8100 : 8101;
        if (scenario == "lethal" || scenario == "one more") duel.Fields[1].LifePoints = scenario == "lethal" ? 6400 : 6401;
        if (scenario == "spent") bot.MonsterZone[2].Attacked = true;
        if (scenario == "defense") fraktall.Position = (int)CardPosition.FaceUpDefence;
        if (scenario == "hidden") duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        if (scenario == "blocked") Opponent(Id.BlueEyes, 0, true);
        if (scenario == "full" || scenario == "both arrows")
        {
            Body(Id.Kitt, 0).Position = (int)CardPosition.FaceUpDefence;
            Body(Id.Nervall, 1).Position = (int)CardPosition.FaceUpDefence;
            if (scenario == "full") Body(Id.Captain, 4).Position = (int)CardPosition.FaceUpDefence;
        }
        return fraktall;
    }

    private static MainPhase ShuraigMenu(string scenario, ClientCard fraktall, ClientCard spring)
    {
        MainPhase menu = Menu();
        if (scenario == "no battle") menu.CanBattlePhase = false;
        bool reverse = scenario == "reversed";
        ClientCard bear = bot.ExtraDeck.FirstOrDefault(c => c.Id == Id.Bearbrumm);
        if (bear != null) OfferExtra(menu, bear);
        ClientCard tenki = bot.Hand.Single(c => c.Id == Id.Tenki);
        menu.SpellSetableCards.Add(tenki);
        if (spring != null && !reverse && scenario != "unoffered")
            OfferEffect(menu, spring, Id.SpringKitt * 16 + (scenario == "wrong effect" ? 1 : 0));
        OfferEffect(menu, tenki, 0);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + (reverse ? 1 : 0));
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + (reverse ? 0 : 1));
        if (spring != null && reverse) OfferEffect(menu, spring, Id.SpringKitt * 16);
        return menu;
    }

    private static void KittWithShuraig(string scenario)
    {
        ClientCard fraktall = ShuraigBoard(scenario, true);
        ClientCard spring = bot.Hand.Single(c => c.Id == Id.SpringKitt);
        MainPhase menu = ShuraigMenu(scenario, fraktall, spring);
        bool attempt = scenario == "stock" || scenario == "reversed" || scenario == "timeout" || scenario == "exact" || scenario == "one more"
            || scenario == "lost Tenki" || scenario == "both arrows" || scenario == "negated";
        MainPhaseAction move = scenario == "timeout" || !attempt && scenario != "lethal" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index] == spring;
        Check(use == attempt && !ai.HaveSelectedCards(), "Use hand Springans Kitt before banishing with Fraktall, " + scenario);
        if (scenario == "lethal") Check(move.Action == Action.ToBattlePhase, "Take 6400 without using Kitt");
        if (!use) return;

        BeginLink(spring, Id.SpringKitt * 16);
        if (scenario == "negated")
        {
            duel.NegatedChainIndexList.Add(1);
            FinishChain();
            menu = ShuraigMenu(scenario, fraktall, spring);
            move = ai.OnSelectIdleCmd(menu);
            Check((move.Action != Action.Activate || menu.ActivableCards[move.Index] != spring)
                && bot.Hand.Contains(spring) && !ai.HaveSelectedCards(), "No Kitt summon or retry after negation");
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
            menu = ShuraigMenu(scenario, fraktall, spring);
            move = ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == spring, "Restore hand Kitt next turn");
            return;
        }
        duel.SolvingChainIndex = 1;
        var positions = new[] { CardPosition.FaceUpDefence, CardPosition.FaceUpAttack };
        Check(ai.OnSelectPosition(Id.SpringKitt, positions) == CardPosition.FaceUpAttack, "Bring Kitt out in attack");
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        ai.OnChainSolved(1);
        FinishChain();
        menu = ShuraigMenu(scenario, fraktall, null);
        move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.ToBattlePhase && bot.Banished.Count == 3
            && bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) == (scenario == "lost Tenki" ? 8000 : 8100),
            "Preserve both graveyard costs and finish with Springans Kitt, " + scenario);
    }

    private static void FraktallWithShuraig(string scenario)
    {
        bool reverse = scenario == "reversed";
        ClientCard fraktall = ShuraigBoard(scenario, false);
        if (scenario == "Elf arrow") Body(Id.Kitt, 1).Position = (int)CardPosition.FaceUpDefence;
        if (scenario == "Shuraig arrow") Body(Id.Kitt, 0).Position = (int)CardPosition.FaceUpDefence;
        if (scenario == "no Bearbrumm") ExtraGrave(Id.Bearbrumm);
        if (scenario == "one cost")
            foreach (ClientCard card in bot.Graveyard.Where(c => !c.IsCode(Id.Fraktall, Id.Champion, Id.Merrymaker)).ToArray())
                bot.Graveyard.Remove(card);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(fraktall, 1, null);
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 0, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "sent first") ResolveSetup(Make(Id.Fraktall, CardLocation.Hand), 0);
        MainPhase menu = ShuraigMenu(scenario, fraktall, null);
        if (scenario == "send only")
        {
            menu.ActivableIndexes.RemoveAt(2);
            menu.ActivableCards.RemoveAt(2);
            menu.ActivableDescs.RemoveAt(2);
        }
        MainPhaseAction move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || scenario == "timeout" || scenario == "exact" || scenario == "one more"
            || scenario == "lost Tenki" || scenario == "Elf arrow" || scenario == "Shuraig arrow"
            || scenario == "sent first" || scenario == "negated";
        bool activate = move.Action == Action.Activate && menu.ActivableCards[move.Index] == fraktall;
        Check(activate == attempt && (!activate || menu.ActivableDescs[move.Index] == Id.Fraktall * 16 + 1)
            && !ai.HaveSelectedCards(), "Use Fraktall's field ignition for the remaining Bearbrumm, " + scenario);
        if (scenario == "lethal") Check(move.Action == Action.ToBattlePhase, "Take 6400 without banishing");
        if (!activate) return;

        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        ClientCard[] offered = bot.Graveyard.Where(c => c.IsCode(Id.Ratpier, Id.Fraktall, Id.Drident,
            Id.Bearbrumm, Id.Ferrijit, Id.Shuraig)).ToArray();
        ClientCard first = BullPick(reverse, HintMsg.Remove, offered);
        ClientCard second = BullPick(false, HintMsg.Remove, offered.Where(c => c != first).ToArray());
        Check(first.Id == Id.Fraktall && second.Id == Id.Ratpier, "Pay the graveyard Fraktall and Ratpier");
        foreach (ClientCard cost in new[] { first, second })
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        if (scenario == "negated")
        {
            duel.NegatedChainIndexList.Add(1);
            FinishChain();
            menu = ShuraigMenu(scenario, fraktall, null);
            move = ai.OnSelectIdleCmd(menu);
            Check((move.Action != Action.Activate || menu.ActivableCards[move.Index] != fraktall)
                && bot.Banished.Contains(first) && bot.Banished.Contains(second) && !ai.HaveSelectedCards(),
                "Keep both costs spent and do not retry the stopped ignition");
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
            menu = ShuraigMenu(scenario, fraktall, null);
            move = ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == fraktall
                && menu.ActivableDescs[move.Index] == Id.Fraktall * 16 + 1, "Restore the field ignition next turn");
            return;
        }

        duel.SolvingChainIndex = 1;
        ClientCard bear = bot.ExtraDeck.Single(c => c.Id == Id.Bearbrumm);
        uint available = scenario == "Elf arrow" ? 1u : scenario == "Shuraig arrow" ? 2u : 3u;
        Check(BullPick(reverse, HintMsg.SpSummon, bear) == bear, "Summon the last offered Bearbrumm");
        uint place = ai.OnSelectPlace(Id.Bearbrumm, 1, available);
        Check((place == 1 || place == 2) && (place & available) != 0, "Take an unoccupied linked main zone");
        BullSummon(bear, place == 1 ? 0 : 1);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        OfferEffect(menu, fraktall, Id.Fraktall * 16);
        OfferHandEffect(menu, Id.Tenki);
        move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.ToBattlePhase && bot.MonsterZone[3] == fraktall
            && bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) == (scenario == "lost Tenki" ? 8000 : 8100),
            "Keep Fraktall and Shuraig to attack alongside Bearbrumm, " + scenario);
    }

    private static void BearbrummAfterOgre(string scenario)
    {
        bool reverse = scenario == "reversed";
        int spare = scenario == "Brothers" ? Id.Brothers : scenario == "one Kitt" ? Id.AshBlossomJoyousSpring : Id.Kitt;
        Start(1, Id.AshBlossomJoyousSpring, Id.Kitt, Id.InfiniteImpermanence, spare,
            Id.Fraktall, Id.Nervall, Id.Fraktall);
        ResolveSetup(bot.Hand.First(c => c.Id == Id.Fraktall), 0);
        ClientCard banished = LeaveHand(Id.Fraktall, CardLocation.Grave);
        ClientCard nervall = LeaveHand(Id.Nervall, CardLocation.Grave);
        ResolveSetup(nervall, 1);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        if (scenario == "stock" || reverse)
            Check(BullPick(reverse, HintMsg.Remove, nervall, banished) == banished
                && BullPick(reverse, HintMsg.Remove, nervall) == nervall, "Pay both costs before Ogre");
        foreach (ClientCard cost in new[] { nervall, banished })
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        // Opposing hand link is unknown, but Ogre is visible in the graveyard.
        ClientCard response = Make(0, CardLocation.Hand);
        response.Controller = 1;
        BeginLink(response, -1);
        duel.AddCard(CardLocation.Grave, 59438930, 1, 0, (int)CardPosition.FaceUpAttack);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.MonsterZone, fraktall, 0, 3);
        duel.AddCard(CardLocation.Grave, fraktall, 0, 0, fraktall.Position, fraktall.Id);
        ai.OnMove(fraktall, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ClientCard bear = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Bearbrumm, Id.Ferrijit)).ToArray());
        if (scenario == "stock" || reverse)
            Check(bear.Id == Id.Bearbrumm, "Resolve the destroyed Fraktall for Bearbrumm");
        BullSummon(bear, 5);
        ai.OnChainSolved(1);
        FinishChain();

        if (scenario == "face down") banished.Position = (int)CardPosition.FaceDownDefence;
        if (scenario == "no grave Fraktall") bot.Graveyard.Remove(fraktall);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(bear, 1, null);
        if (scenario == "no Springans Kitt") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.SpringKitt));
        if (scenario == "no Merry") while (bot.HasInExtra(Id.Merrymaker)) ExtraGrave(Id.Merrymaker);
        if (scenario == "used Kitt") ResolveSetup(Make(Id.Kitt, CardLocation.Grave), 1);
        if (scenario == "used Springans Kitt") ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
        if (scenario == "used Bearbrumm") ResolveSetup(bear, 0);
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = Menu();
        ClientCard trap = bot.Hand.First(c => c.Id == Id.InfiniteImpermanence);
        menu.SpellSetableCards.Add(trap);
        if (scenario != "unoffered") OfferEffect(menu, bear, Id.Bearbrumm * 16 + (scenario == "wrong effect" ? 1 : 0));
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || scenario == "Brothers" || scenario == "negated"
            || scenario == "Ash" || scenario == "Crow";
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index] == bear;
        Check(use == attempt && !ai.HaveSelectedCards(), "Use Bearbrumm to restore the Fraktalls after Ogre, " + scenario);
        if (!use) return;

        BeginLink(bear, Id.Bearbrumm * 16);
        ClientCard[] offered = bot.Hand.ToArray();
        if (reverse) Array.Reverse(offered);
        var paid = ai.OnSelectCard(offered, 2, 2, HintMsg.Discard, false);
        Check(paid.Count == 2 && paid.Distinct().Count() == 2 && paid.All(offered.Contains)
            && paid.Select(c => c.Id).OrderBy(id => id).SequenceEqual(new[] { Id.Kitt, spare }.OrderBy(id => id)),
            "Pay two distinct cards while preserving Ash and Impermanence");
        foreach (ClientCard card in paid) LeaveHand(card.Id, CardLocation.Grave);
        Check(BullPick(reverse, HintMsg.SpSummon, nervall, banished) == banished && !ai.HaveSelectedCards(),
            "Target the banished Fraktall after discarding Kitt");
        duel.SolvingChainIndex = 1;
        if (scenario == "negated")
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(paid.All(bot.Graveyard.Contains) && bot.Banished.Contains(banished) && bot.GetMonsterCount() == 1
                && !ai.HaveSelectedCards(), "Keep both discarded cards spent if Bearbrumm is stopped");
            return;
        }
        bot.Banished.Remove(banished);
        duel.AddCard(CardLocation.MonsterZone, banished, 0, 3, (int)CardPosition.FaceUpAttack, banished.Id);
        ai.OnMove(banished, 0, (int)CardLocation.Removed, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        var triggers = paid.Where(c => c.Id == Id.Kitt).ToArray();
        if (reverse) Array.Reverse(triggers);
        int index = ai.OnSelectChain(triggers, triggers.Select(c => c.Id * 16 + 1).ToArray(), new bool[triggers.Length], 32896);
        Check(index >= 0 && index < triggers.Length, "Use an offered discarded Kitt");
        ClientCard kitt = triggers[index];
        if (scenario == "Ash")
        {
            NegateWithAsh(kitt, Id.Kitt * 16 + 1);
            Check(paid.All(bot.Graveyard.Contains) && bot.Graveyard.Contains(fraktall)
                && bot.MonsterZone[3] == banished && !ai.HaveSelectedCards(), "Keep the first revival if Ash stops Kitt");
            return;
        }
        BeginLink(kitt, Id.Kitt * 16 + 1);
        duel.SolvingChainIndex = 1;
        ClientCard spring = DeckCard(Id.SpringKitt);
        Check(BullPick(reverse, HintMsg.ToGrave, DeckCard(Id.Nervall), DeckCard(Id.Kerass), spring) == spring,
            "Send Springans Kitt after Nervall's search");
        duel.AddCard(CardLocation.Grave, spring, 0, bot.Graveyard.Count, spring.Position, spring.Id);
        ai.OnMove(spring, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(spring, Id.SpringKitt * 16 + 1), "Use Springans Kitt's graveyard revival");
        BeginLink(spring, Id.SpringKitt * 16 + 1);
        if (scenario == "Crow") BanishWithCrow(fraktall);
        duel.SolvingChainIndex = 1;
        ClientCard revived = BullPick(reverse, HintMsg.SpSummon, bot.Graveyard.Where(c => c.IsCode(Id.Fraktall, Id.Kitt, Id.Brothers)).ToArray());
        if (scenario == "Crow")
        {
            Check(triggers.Contains(revived) && !ai.HaveSelectedCards(), "Choose a remaining Kitt after Crow takes Fraktall");
            return;
        }
        Check(revived == fraktall, "Revive the Fraktall destroyed by Ogre");
        bot.Graveyard.Remove(fraktall);
        duel.AddCard(CardLocation.MonsterZone, fraktall, 0, 1, (int)CardPosition.FaceUpDefence, fraktall.Id);
        ai.OnMove(fraktall, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Merrymaker, Id.Elf, Id.Shuraig, Id.Shuraig,
            Id.Bearbrumm, Id.Ferrijit, Id.Broadbull);
        menu.SpellSetableCards.Add(trap);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Merrymaker,
            "Make Merrymaker with the two restored Level 4s");
        var pair = ai.OnSelectCard(reverse ? new[] { fraktall, banished } : new[] { banished, fraktall },
            2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(fraktall) && pair.Contains(banished) && bot.MonsterZone[5] == bear,
            "Use both Fraktalls and preserve Bearbrumm");
    }

    private static void SecondKittAfterOgre(string scenario)
    {
        bool reverse = scenario == "reversed";
        Start(1, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence, Id.Kitt, Id.Kitt, Id.Nervall,
            Id.SpringKitt, Id.Fraktall, Id.Fraktall, Id.Rockey, Id.Tally);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        ResolveSetup(Make(Id.Nervall, CardLocation.Grave), 1);
        LeaveHand(Id.Nervall, CardLocation.Removed);
        ClientCard bear = bot.ExtraDeck.First(c => c.Id == Id.Bearbrumm);
        BullSummon(bear, 5);
        ResolveSetup(bear, 0);
        ClientCard kitt = LeaveHand(Id.Kitt, CardLocation.Grave);
        LeaveHand(Id.Kitt, CardLocation.Grave);
        ResolveSetup(kitt, 1);
        ClientCard spring = LeaveHand(Id.SpringKitt, CardLocation.Grave);
        ResolveSetup(spring, 1);
        ClientCard first = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 3);
        ClientCard other = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 1);
        ResolveSetup(other, 1);
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        BullSummon(merry, 3, first, other);
        ClientCard rockey = LeaveHand(Id.Rockey, CardLocation.Overlay);
        merry.RawOverlays.Add(rockey.Id);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, 3, merry);
        if (scenario == "spent hand") ResolveSetup(Make(Id.SpringKitt, CardLocation.Hand), 0);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone, 2);
        BeginLink(tally, Id.Tally * 16);
        if (scenario == "stock" || reverse)
        {
            var offered = new[] { first, other, rockey, merry };
            if (reverse) Array.Reverse(offered);
            Check(ai.OnSelectYesNo(Id.Tally * 16 + 1), "Fund Tally with the restored pair under Champion");
            var paid = ai.OnSelectCard(offered, 1, 3, HintMsg.RemoveXyz, false);
            Check(paid.Count == 3 && paid.Contains(rockey) && paid.Contains(merry) && paid.Any(c => c.Id == Id.Fraktall),
                "Detach Rockey, Merrymaker and one Fraktall");
        }
        foreach (ClientCard cost in new[] { first, rockey, merry }) BullDetach(champion, cost);
        if (scenario == "Crow") BanishWithCrow(merry);
        if (scenario == "no Elf") ExtraGrave(Id.Elf);
        if (scenario == "no Gung-Ho") ExtraGrave(Id.GungHo);
        if (scenario == "no Hammer") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Hammer));
        if (scenario == "negated") duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = scenario == "not resolving" ? 0 : 1;
        ClientCard second = DeckCard(Id.SpringKitt);
        ClientCard brothers = DeckCard(Id.Brothers);
        var choices = new[] { brothers, DeckCard(Id.Rockey), second, DeckCard(Id.Captain) };
        if (scenario == "unoffered") choices = choices.Where(c => c != second).ToArray();
        ClientCard pick = BullPick(reverse, HintMsg.AddToHand, choices);
        bool extend = scenario == "stock" || reverse;
        Check(pick == (extend ? second : brothers) && !ai.HaveSelectedCards(),
            "Use Tally to find the second Springans Kitt for Elf after Ogre, " + scenario);
        if (!extend) return;
        duel.AddCard(CardLocation.Hand, second, 0, bot.Hand.Count, second.Position, second.Id);
        ai.OnMove(second, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 2), "Take Tally's paid three-body revival");
        var bodies = new[] { second, merry, rockey, spring };
        if (reverse) Array.Reverse(bodies);
        var revived = ai.OnSelectCard(bodies, 3, 3, 0, false);
        Check(revived.Count == 3 && revived.Contains(merry) && revived.Contains(rockey) && revived.Contains(spring),
            "Revive the graveyard copy and keep the searched Kitt in hand");
    }

    private static void ElfAfterBelle(string scenario)
    {
        bool reverse = scenario == "reversed";
        // Ogre destroyed the normal summon. Bearbrumm revived the other
        // Fraktall, then the discarded Kitt sent Springans Kitt.
        Start(1, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring, Id.Fraktall, Id.Fraktall,
            Id.Nervall, Id.Kitt, Id.Kitt, Id.SpringKitt);
        LeaveHand(Id.Nervall, CardLocation.Removed);
        ClientCard lost = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        if (scenario != "unused Fraktall") ResolveSetup(lost, 1);
        duel.RemoveCard(CardLocation.MonsterZone, lost, 0, 3);
        duel.AddCard(CardLocation.Grave, lost, 0, 0, lost.Position, lost.Id);
        ai.OnMove(lost, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        ClientCard bear = bot.ExtraDeck.First(c => c.Id == Id.Bearbrumm);
        BullSummon(bear, reverse ? 6 : 5);
        ClientCard kitt = LeaveHand(Id.Kitt, CardLocation.Grave);
        LeaveHand(Id.Kitt, CardLocation.Grave);
        if (scenario != "unused Bearbrumm") ResolveSetup(bear, 0);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, reverse ? 1 : 3);
        if (scenario != "unused Kitt") ResolveSetup(kitt, 1);
        ClientCard spring = LeaveHand(Id.SpringKitt, CardLocation.Grave);
        BeginLink(spring, Id.SpringKitt * 16 + 1);
        BeginLink(new ClientCard(0, CardLocation.Hand, 0, 1) { Controller = 1 }, -1);
        duel.AddCard(CardLocation.Grave, 73642296, 1, 0, (int)CardPosition.FaceUpAttack);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        // Belle negates the activation. The client can skip link one's resolution.
        FinishChain();

        ClientCard trap = bot.Hand.Single(c => c.Id == Id.InfiniteImpermanence);
        if (scenario == "no Hammer") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Hammer));
        if (scenario == "no Shuraig") while (bot.HasInExtra(Id.Shuraig)) ExtraGrave(Id.Shuraig);
        if (scenario == "no Fraktall") bot.Graveyard.Remove(lost);
        if (scenario == "no Springans Kitt") bot.Graveyard.Remove(spring);
        if (scenario == "extra body") Body(Id.Rockey, 2);
        if (scenario == "face down") fraktall.Position = (int)CardPosition.FaceDownDefence;
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "no return") bot.Hand.Clear();
        if (scenario == "full")
            for (int i = 0; i < 5; i++) duel.AddCard(CardLocation.SpellZone, i < 3 ? Id.Watch : Id.Tally, 0, i, (int)CardPosition.FaceDownDefence);
        if (scenario == "Hammer") bot.Hand.Add(Make(Id.Hammer, CardLocation.Hand));
        if (scenario == "Regulus") bot.Hand.Add(Make(Id.Regulus, CardLocation.Hand));
        if (scenario == "set Hammer") duel.AddCard(CardLocation.SpellZone, Id.Hammer, 0, 2, (int)CardPosition.FaceDownDefence);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "Droll") ResolveSetup(new ClientCard(94145021, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "Macro Cosmos") duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "reset") ai.OnNewTurn();
        MainPhase menu = scenario == "unoffered" ? BullMenu(reverse, Id.Ferrijit, Id.Bearbrumm)
            : BullMenu(reverse, Id.Elf, Id.Ferrijit, Id.Bearbrumm);
        if (scenario != "no return" && scenario != "full") menu.SpellSetableCards.Add(trap);
        MainPhaseAction move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || scenario == "timeout" || scenario == "Ash";
        bool link = move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Elf;
        Check(link == attempt && (link || !ai.HaveSelectedCards()),
            "Link Bearbrumm and the surviving Fraktall after Belle, " + scenario);
        if (link) ElfForHammer(scenario, menu.SpecialSummonableCards[move.Index], bear, fraktall, trap,
            Id.SpringKitt, Id.Kitt, Id.Kitt, Id.Fraktall);
    }

    private static void ElfAfterOgre(string scenario)
    {
        bool reverse = scenario == "reversed";
        Start(1, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence,
            Id.Kerass, Id.Fraktall, Id.Kitt, Id.SpringKitt, Id.Nervall);
        ResolveSetup(bot.Hand.Single(c => c.Id == Id.Kerass), 0);
        ClientCard kerass = LeaveHand(Id.Kerass, CardLocation.MonsterZone, 3);
        ClientCard nervall = LeaveHand(Id.Nervall, CardLocation.Grave);
        ResolveSetup(nervall, 1);
        ResolveSetup(bot.Hand.Single(c => c.Id == Id.Fraktall), 0);
        ClientCard kitt = LeaveHand(Id.Kitt, CardLocation.Grave);
        ResolveSetup(kitt, 1);
        ClientCard spring = LeaveHand(Id.SpringKitt, CardLocation.Grave);
        ResolveSetup(spring, 1);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 1);
        fraktall.Position = (int)CardPosition.FaceUpDefence;
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        if (scenario == "stock" || reverse)
            Check(BullPick(reverse, HintMsg.Remove, spring, kitt, nervall) == spring
                && BullPick(reverse, HintMsg.Remove, kitt, nervall) == nervall, "Keep Kitt as Hammer fuel");
        foreach (ClientCard cost in new[] { spring, nervall })
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        duel.RemoveCard(CardLocation.MonsterZone, fraktall, 0, 1);
        duel.AddCard(CardLocation.Grave, fraktall, 0, bot.Graveyard.Count, fraktall.Position, fraktall.Id);
        ai.OnMove(fraktall, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard bear = bot.ExtraDeck.First(c => c.Id == Id.Bearbrumm);
        BullSummon(bear, 5);
        ai.OnChainSolved(1);
        FinishChain();

        if (scenario == "face down") spring.Position = (int)CardPosition.FaceDownDefence;
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "no Kitt") bot.Graveyard.Remove(kitt);
        if (scenario == "no Hammer") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Hammer));
        if (scenario == "no Shuraig") while (bot.HasInExtra(Id.Shuraig)) ExtraGrave(Id.Shuraig);
        if (scenario == "Macro Cosmos") duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = scenario == "unoffered" ? BullMenu(reverse, Id.Bearbrumm, Id.Ferrijit)
            : BullMenu(reverse, Id.Elf, Id.Bearbrumm, Id.Ferrijit);
        Normal(menu, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring);
        ClientCard trap = bot.Hand.Single(c => c.Id == Id.InfiniteImpermanence);
        menu.SpellSetableCards.Add(trap);
        if (!reverse) OfferEffect(menu, kerass, Id.Kerass * 16 + 1);
        if (scenario != "no discard offer") OfferEffect(menu, bear, Id.Bearbrumm * 16);
        if (reverse) OfferEffect(menu, kerass, Id.Kerass * 16 + 1);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || scenario == "Ash";
        bool link = move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Elf;
        Check(link == attempt && (link || !ai.HaveSelectedCards()), "Link Kerass and Bearbrumm before discarding after Ogre, " + scenario);
        if (!link) return;
        ElfForHammer(scenario, menu.SpecialSummonableCards[move.Index], bear, kerass, trap,
            Id.Kitt, Id.Fraktall, Id.Kerass, Id.Bearbrumm);
    }

    private static void ElfForHammer(string scenario, ClientCard elf, ClientCard bear, ClientCard partner,
        ClientCard trap, params int[] expectedCosts)
    {
        bool reverse = scenario == "reversed";
        int handCount = bot.Hand.Count;
        int banished = bot.Banished.Count;
        int zone = bear.Sequence;
        ClientCard first = BullPick(reverse, HintMsg.LinkMaterial, bear, partner);
        ClientCard other = first == bear ? partner : bear;
        Check((first == bear || first == partner) && BullPick(reverse, HintMsg.LinkMaterial, other) == other,
            "Spend only Bearbrumm and its partner for Elf");
        ai.CleanSelectMaterials();
        foreach (ClientCard material in new[] { bear, partner })
        {
            duel.RemoveCard(CardLocation.MonsterZone, material, 0, material.Sequence);
            duel.AddCard(CardLocation.Grave, material, 0, bot.Graveyard.Count, material.Position, material.Id);
            ai.OnMove(material, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        BullSummon(elf, zone);
        Check(ai.OnSelectEffectYn(bear, Id.Bearbrumm * 16 + 1), "Use Bearbrumm's graveyard search");
        if (scenario == "Ash")
        {
            NegateWithAsh(bear, Id.Bearbrumm * 16 + 1);
            Check(bot.Hand.Count == handCount && bot.Hand.Contains(trap) && !bot.HasInHand(Id.Hammer) && !ai.HaveSelectedCards(),
                "Keep the original hand after the search is negated");
            return;
        }
        BeginLink(bear, Id.Bearbrumm * 16 + 1);
        duel.SolvingChainIndex = 1;
        ClientCard hammer = BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Hammer), DeckCard(Id.Hammer));
        duel.AddCard(CardLocation.Hand, hammer, 0, bot.Hand.Count, hammer.Position, hammer.Id);
        ai.OnMove(hammer, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        Check(BullPick(reverse, HintMsg.ToDeck, bot.Hand.ToArray()) == trap, "Preserve Hammer and the remaining Ash copies");
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Deck);
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = Menu();
        menu.SpellSetableCards.Add(hammer);
        OfferEffect(menu, elf, 0);
        OfferEffect(menu, hammer, Id.Hammer * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SetSpell, "Set Hammer with at least four Tri-Brigades in the graveyard");
        LeaveHand(Id.Hammer, CardLocation.SpellZone, 2).Position = (int)CardPosition.FaceDownDefence;
        duel.Turn++;
        OpposingMain();
        ClientCard regulus = Opponent(Id.Regulus, 1);
        Check(ChainOffer(hammer, 0), "Use Hammer after Regulus arrives");
        BeginLink(hammer, Id.Hammer * 16);
        var remaining = bot.Graveyard.ToList();
        if (reverse) remaining.Reverse();
        var costs = new List<ClientCard>();
        foreach (int id in expectedCosts)
        {
            bool optional = costs.Count == 2;
            var pick = ai.OnSelectCard(remaining, optional ? 0 : 1, 1, HintMsg.Remove, optional);
            Check(pick.Count == 1 && pick[0].Id == id && remaining.Remove(pick[0]),
                "Pay a distinct Hammer cost after Elf, " + id);
            costs.Add(pick[0]);
        }
        foreach (ClientCard cost in costs)
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        BeginLink(regulus, Id.Regulus * 16 + 1);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        FinishChain();
        Check(bot.Banished.Count == banished + 4 && costs.All(bot.Banished.Contains)
            && bot.MonsterZone[zone] == elf && bot.HasInExtra(Id.Shuraig) && !ai.HaveSelectedCards(),
            "Keep all four cards banished after Regulus stops Hammer");
    }

    private static void ImpermanenceBeforeRegulus(string scenario)
    {
        bool reverse = scenario == "reversed";
        bool barrage = scenario == "Barrage" || scenario == "both" || scenario == "Barrage Droll";
        bool search = !barrage || scenario == "both";
        Start(3, Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring,
            Id.Tenki, barrage ? Id.Barrage : Id.Tenki);
        ClientCard preset = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 1);
        ClientCard other = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 3);
        preset.Position = other.Position = (int)CardPosition.FaceDownDefence;
        ClientCard field = LeaveHand(barrage ? Id.Barrage : Id.Tenki, CardLocation.SpellZone, 2);
        ClientCard tenki = bot.Hand.Single(c => c.Id == Id.Tenki);
        ClientCard regulus = Opponent(Id.Regulus, 3);
        duel.AddCard(CardLocation.SpellZone, 83334932, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard equip = duel.Fields[1].SpellZone[2];
        equip.SetEquipTarget(regulus);
        if (scenario == "spent" || scenario == "reset") ResolveSetup(regulus, 1);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "hand effect") ResolveSetup(new ClientCard(Id.Regulus, CardLocation.Hand, 0, 1) { Controller = 1 }, 0);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(regulus, 1, null);
        if (scenario == "face down") regulus.Position = (int)CardPosition.FaceDownDefence;
        if (scenario == "own body") Body(Id.Kitt, 0);
        if (scenario == "another monster") Opponent(Id.BlueEyes, 0);
        if (scenario == "normal used")
        {
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        if (scenario == "Droll" || scenario == "Barrage Droll")
            ResolveSetup(new ClientCard(94145021, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "Decree") duel.AddCard(CardLocation.SpellZone, 51452091, 1, 1, (int)CardPosition.FaceUpAttack);
        if (scenario == "used Tenki") ResolveSetup(field, 0);
        if (scenario == "no targets") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Ratpier && c.Id != Id.Fraktall));
        MainPhase menu = Menu();
        if (scenario == "no battle") menu.CanBattlePhase = false;
        Normal(menu, Id.AshBlossomJoyousSpring);
        if (reverse) OfferEffect(menu, other, 0);
        if (barrage) OfferEffect(menu, field, Id.Barrage * 16);
        if (search && scenario != "unoffered") OfferEffect(menu, tenki, 0);
        if (scenario != "no trap")
        {
            OfferEffect(menu, preset, 0);
            if (!reverse) OfferEffect(menu, other, 0);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || barrage || scenario == "hand effect"
            || scenario == "reset" || scenario == "resolved";
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.InfiniteImpermanence;
        Check(use == attempt && ai.HaveSelectedCards() == use, "Use a set Impermanence before committing to Regulus, " + scenario);
        if (!use) return;
        ClientCard trap = menu.ActivableCards[move.Index];
        int slot = trap.Sequence;
        ClientCard reserve = trap == preset ? other : preset;
        StopRegulus(trap, regulus, equip, scenario == "resolved");
        menu = Menu();
        if (barrage) OfferEffect(menu, field, Id.Barrage * 16);
        if (search) OfferEffect(menu, tenki, 0);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == (search ? tenki : field)
            && reserve.IsFacedown() && !ai.HaveSelectedCards(), "Keep the spare trap and resume the offered starter");
        if (scenario == "both")
        {
            LeaveHand(Id.Tenki, CardLocation.SpellZone, slot);
            NegateWithAsh(tenki, 0);
            menu = Menu();
            OfferEffect(menu, field, Id.Barrage * 16);
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Follow the negated Tenki with Barrage");
            BeginLink(field, Id.Barrage * 16);
            Check(BullPick(reverse, HintMsg.Destroy, reserve, field, tenki) == tenki, "Destroy the spent Tenki");
            duel.SolvingChainIndex = 1;
            Check(BullPick(reverse, HintMsg.SpSummon, DeckCard(Id.Ratpier)).Id == Id.Ratpier,
                "Take the offered Ratpier after Ash");
        }
        else if (search)
        {
            LeaveHand(Id.Tenki, CardLocation.SpellZone, 0);
            BeginLink(tenki);
            duel.SolvingChainIndex = 1;
            Check(BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Fraktall), DeckCard(Id.Ratpier)).Id == Id.Ratpier,
                "Find Ratpier after the Regulus response");
        }
    }

    private static void StopRegulus(ClientCard trap, ClientCard regulus, ClientCard equip, bool resolved)
    {
        trap.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(trap);
        Check(BullPick(false, HintMsg.Disable, regulus) == regulus && !ai.HaveSelectedCards(),
            "Use the offered Regulus without leaking a second target");
        duel.CurrentChainInfo.Last().Targets.Add(regulus);
        if (resolved) typeof(ClientCard).GetProperty("Disabled").SetValue(regulus, 1, null);
        else
        {
            BeginLink(regulus, Id.Regulus * 16 + 1);
            regulus.ClearEquipRelations();
            foreach (ClientCard card in new[] { regulus, equip })
            {
                CardLocation from = card.Location;
                duel.RemoveCard(from, card, 1, card.Sequence);
                duel.AddCard(CardLocation.Grave, card, 1, duel.Fields[1].Graveyard.Count, card.Position, card.Id);
                ai.OnMove(card, 1, (int)from, 1, (int)CardLocation.Grave);
            }
            duel.SolvingChainIndex = 2;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
        }
        duel.SolvingChainIndex = 1;
        if (resolved) ai.OnHintZone(0, 0x100 << trap.Sequence);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, trap, 0, trap.Sequence);
        duel.AddCard(CardLocation.Grave, trap, 0, bot.Graveyard.Count, trap.Position, trap.Id);
        ai.OnMove(trap, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
    }

    private static void HammerAfterRegulus(string scenario)
    {
        bool reverse = scenario == "reversed";
        bool resolved = scenario == "resolved";
        Start(3, Id.InfiniteImpermanence, Id.Hammer, Id.InfiniteImpermanence, Id.Kitt, Id.SpringKitt, Id.Kerass,
            Id.AshBlossomJoyousSpring, Id.Fraktall, Id.Nervall);
        bot.LifePoints = 6900;
        ClientCard trap = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 2);
        trap.Position = (int)CardPosition.FaceDownDefence;
        ClientCard hammer = bot.Hand.Single(c => c.Id == Id.Hammer);
        ClientCard reserve = bot.Hand.Single(c => c.Id == Id.InfiniteImpermanence);
        ClientCard kitt = LeaveHand(Id.Kitt, CardLocation.Grave);
        ClientCard spring = LeaveHand(Id.SpringKitt, CardLocation.Grave);
        ClientCard kerass = LeaveHand(Id.Kerass, CardLocation.Grave);
        LeaveHand(Id.AshBlossomJoyousSpring, CardLocation.Grave);
        ClientCard bear = ExtraGrave(Id.Bearbrumm);
        LeaveHand(Id.Fraktall, CardLocation.Removed);
        LeaveHand(Id.Nervall, CardLocation.Removed);
        ClientCard regulus = Opponent(Id.Regulus, 3);
        duel.AddCard(CardLocation.SpellZone, 83334932, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard equip = duel.Fields[1].SpellZone[2];
        equip.SetEquipTarget(regulus);
        if (scenario == "spent" || scenario == "reset") ResolveSetup(regulus, 1);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(regulus, 1, null);
        if (scenario == "own body") Body(Id.Rockey, 0);
        if (scenario == "second body") Opponent(Id.Fraktall, 1);
        if (scenario == "already set") duel.AddCard(CardLocation.SpellZone, Id.Hammer, 0, 0, (int)CardPosition.FaceDownDefence);
        if (scenario == "no Shuraig") while (bot.HasInExtra(Id.Shuraig)) ExtraGrave(Id.Shuraig);
        if (scenario == "short") bot.Graveyard.Remove(kerass);
        if (scenario == "used Hammer") ResolveSetup(Make(Id.Hammer, CardLocation.SpellZone), 0);
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "Order") duel.AddCard(CardLocation.SpellZone, 61740673, 1, 1, (int)CardPosition.FaceUpAttack);
        if (scenario == "Decree") duel.AddCard(CardLocation.SpellZone, 51452091, 1, 1, (int)CardPosition.FaceUpAttack);

        MainPhase menu = Menu();
        if (scenario == "no battle") menu.CanBattlePhase = false;
        if (reverse) menu.SpellSetableCards.Add(reserve);
        if (scenario != "no set") menu.SpellSetableCards.Add(hammer);
        if (!reverse) menu.SpellSetableCards.Add(reserve);
        if (!reverse && scenario != "no trap") OfferEffect(menu, trap, 0);
        if (scenario != "unoffered")
            OfferEffect(menu, hammer, scenario == "wrong effect" || scenario == "split copies" ? -1 : Id.Hammer * 16);
        if (scenario == "split copies")
        {
            ClientCard second = Make(Id.Hammer, CardLocation.Hand);
            bot.Hand.Add(second);
            OfferEffect(menu, second, Id.Hammer * 16);
        }
        if (reverse) OfferEffect(menu, trap, 0);
        MainPhaseAction move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || scenario == "timeout" || scenario == "reset" || resolved;
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index] == trap;
        Check(use == attempt && ai.HaveSelectedCards() == use && bot.Banished.Count == 2,
            "Use the set Impermanence against Regulus before setting Hammer, " + scenario);
        if (!use) return;
        StopRegulus(trap, regulus, equip, resolved);
        menu = Menu();
        menu.SpellSetableCards.Add(reverse ? reserve : hammer);
        menu.SpellSetableCards.Add(reverse ? hammer : reserve);
        hammer.ActionIndex[(int)Action.SetSpell] = reverse ? 1 : 0;
        reserve.ActionIndex[(int)Action.SetSpell] = reverse ? 0 : 1;
        OfferEffect(menu, hammer, Id.Hammer * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SetSpell && menu.SpellSetableCards[move.Index] == hammer && bot.Hand.Contains(reserve)
            && bot.Banished.Count == 2 && !ai.HaveSelectedCards(), "Set Hammer without paying after Impermanence, " + scenario);
        if (!resolved) return;

        // If Regulus declined the trap, its negation wears off on the next turn.
        LeaveHand(Id.Hammer, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        typeof(ClientCard).GetProperty("Disabled").SetValue(regulus, 0, null);
        duel.Turn++;
        OpposingMain();
        Check(ChainOffer(hammer, 0), "Allow the set Hammer when Regulus is live again");
        hammer.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(hammer, Id.Hammer * 16);
        var remaining = new List<ClientCard> { bear, kerass, spring, kitt };
        var costs = new[] { spring, kitt, kerass, bear };
        foreach (ClientCard cost in costs)
        {
            bool optional = remaining.Count == 2;
            var pick = ai.OnSelectCard(remaining, optional ? 0 : 1, 1, HintMsg.Remove, optional);
            Check(pick.Count == 1 && pick[0] == cost && remaining.Remove(cost), "Pay Hammer from the offered graveyard cards");
        }
        foreach (ClientCard cost in costs)
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        BeginLink(regulus, Id.Regulus * 16 + 1);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        Check(costs.All(bot.Banished.Contains) && bot.GetMonsterCount() == 0 && bot.HasInExtra(Id.Shuraig)
            && !ai.HaveSelectedCards(), "The negated Hammer still spent all four materials");
    }

    private static void FraktallAfterDrident(string scenario)
    {
        bool reverse = scenario == "reversed";
        bool live = scenario == "live Ratpier";
        Start(3, Id.Fraktall, Id.Ratpier, Id.Ratpier, live ? Id.Kerass : Id.Ratpier, Id.Tenki);
        LeaveHand(Id.Tenki, CardLocation.SpellZone, 2);
        foreach (int id in new[] { Id.Ratpier, Id.Ratpier, live ? Id.Kerass : Id.Ratpier })
            LeaveHand(id, CardLocation.Grave);
        ClientCard drident = ExtraGrave(Id.Drident);
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        BullSummon(bull, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        if (scenario == "depleted") bot.Graveyard.Remove(drident);
        if (scenario == "loaded Bull") bull.RawOverlays.Add(Id.Barrage);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "spent revival" || scenario == "reset") ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = Menu();
        ClientCard fraktall = bot.Hand.Single();
        BeginLink(fraktall, Id.Fraktall * 16);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard kitt = DeckCard(Id.Kitt);
        Check(BullPick(reverse, HintMsg.ToGrave, DeckCard(Id.Nervall), kitt, DeckCard(Id.Kerass)) == kitt,
            "Fraktall sends ordinary Kitt after Drident falls");
        duel.AddCard(CardLocation.Grave, kitt, 0, bot.Graveyard.Count, kitt.Position, kitt.Id);
        ai.OnMove(kitt, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        BeginLink(kitt, Id.Kitt * 16 + 1);
        duel.SolvingChainIndex = 1;
        if (scenario == "negated Kitt") duel.NegatedChainIndexList.Add(1);
        if (scenario == "not resolving") duel.SolvingChainIndex = 0;
        ClientCard nervall = DeckCard(Id.Nervall);
        ClientCard spring = DeckCard(Id.SpringKitt);
        var offers = new List<ClientCard> { nervall, DeckCard(Id.Kerass) };
        if (scenario != "missing offer") offers.Add(spring);
        bool revive = scenario == "stock" || reverse || scenario == "reset" || scenario == "Crow" || scenario == "negated";
        Check(BullPick(reverse, HintMsg.ToGrave, offers.ToArray()) == (revive ? spring : nervall) && !ai.HaveSelectedCards(),
            "Choose Springans Kitt for the empty Broadbull recovery only when live, " + scenario);
        if (!revive) return;
        duel.AddCard(CardLocation.Grave, spring, 0, bot.Graveyard.Count, spring.Position, spring.Id);
        ai.OnMove(spring, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(spring, Id.SpringKitt * 16 + 1), "Accept the offered revival");
        BeginLink(spring, Id.SpringKitt * 16 + 1);
        if (scenario == "Crow") BanishWithCrow(fraktall);
        duel.SolvingChainIndex = 1;
        if (scenario == "Crow")
        {
            Check(BullPick(reverse, HintMsg.SpSummon, kitt) == kitt && !ai.HaveSelectedCards(), "Fall back to Kitt after Crow");
            return;
        }
        Check(BullPick(reverse, HintMsg.SpSummon, kitt, fraktall) == fraktall, "Revive Fraktall beside Broadbull");
        bot.Graveyard.Remove(fraktall);
        duel.AddCard(CardLocation.MonsterZone, fraktall, 0, 1, (int)CardPosition.FaceUpDefence, fraktall.Id);
        ai.OnMove(fraktall, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Tigermortar);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == fraktall, "Use Fraktall before battle");
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        var candidates = bot.Graveyard.ToList();
        if (!reverse) candidates.Reverse();
        var paid = new List<ClientCard>();
        foreach (int id in new[] { Id.Ratpier, Id.Ratpier, Id.Ratpier, Id.Drident })
        {
            bool optional = paid.Count == 2;
            var pick = ai.OnSelectCard(candidates, optional ? 0 : 1, 1, HintMsg.Remove, optional);
            Check(pick.Count == 1 && pick[0].Id == id && candidates.Remove(pick[0]), "Extend past Link 2 without spending either Kitt");
            paid.Add(pick[0]);
        }
        foreach (ClientCard cost in paid)
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        duel.SolvingChainIndex = 1;
        if (scenario == "negated") duel.NegatedChainIndexList.Add(1);
        else
        {
            ClientCard shuraig = BullPick(reverse, HintMsg.SpSummon, bot.ExtraDeck.Where(c => c.Id == Id.Shuraig).ToArray());
            Check(shuraig.Id == Id.Shuraig, "Summon the offered Shuraig on an empty opposing board");
            BullSummon(shuraig, 5);
        }
        ai.OnChainSolved(1);
        FinishChain();
        Check(paid.All(bot.Banished.Contains) && bot.Graveyard.Contains(kitt) && bot.Graveyard.Contains(spring)
            && (bot.MonsterZone[5] == null) == (scenario == "negated") && !ai.HaveSelectedCards(),
            "Keep both Kitts and account for all paid cards, " + scenario);
    }
    private static void FraktallUnderBearbrumm(string scenario)
    {
        bool reverse = scenario == "reversed";
        int fuel = scenario == "live Ratpier" ? Id.Kerass : Id.Ratpier;
        // Hammer left Bearbrumm in the Extra Monster Zone. The last Ratpier
        // is on the field and Broadbull just detached Drident for Fraktall.
        Start(7, Id.Fraktall, Id.Fraktall, Id.Fraktall, Id.Ratpier, Id.Ratpier, fuel, Id.Barrage,
            Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring, Id.InfiniteImpermanence, Id.InfiniteImpermanence,
            Id.Hammer, Id.Nervall, Id.Kitt);
        bot.LifePoints = 5900;
        var remaining = deck.Cards.ToList();
        foreach (ClientCard card in bot.Hand) remaining.Remove(remaining.First(c => c.Id == card.Id));
        if (scenario == "no Kitt") remaining.RemoveAll(c => c.Id == Id.Kitt);
        if (scenario == "no Springans Kitt") remaining.RemoveAll(c => c.Id == Id.SpringKitt);
        bot.SetInitialDeck(remaining);
        foreach (int id in new[] { Id.Nervall, Id.Fraktall, Id.Fraktall, Id.Kitt }) LeaveHand(id, CardLocation.Removed);
        LeaveHand(Id.AshBlossomJoyousSpring, CardLocation.Grave);
        ExtraGrave(Id.Bearbrumm);
        foreach (int id in new[] { Id.AshBlossomJoyousSpring, Id.Ratpier, Id.Barrage, Id.InfiniteImpermanence, Id.Hammer, fuel })
            LeaveHand(id, CardLocation.Grave);
        ExtraGrave(Id.Drident);
        ClientCard trap = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 3);
        trap.Position = (int)CardPosition.FaceDownDefence;
        ClientCard bear = bot.ExtraDeck.Single(c => c.Id == Id.Bearbrumm);
        BullSummon(bear, scenario == "right" ? 6 : 5);
        ClientCard rat = LeaveHand(Id.Ratpier, CardLocation.MonsterZone, scenario == "blocked" ? 2 : 1);
        rat.Position = (int)CardPosition.FaceUpDefence;
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        BullSummon(bull, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        ClientCard fraktall = bot.Hand.Single();
        if (scenario != "empty")
        {
            Opponent(82112494, 1);
            duel.AddCard(CardLocation.SpellZone, 19510093, 1, 4, (int)CardPosition.FaceUpAttack);
        }
        if (scenario == "loaded Bull") bull.RawOverlays.Add(Id.Drident);
        if (scenario == "no Shuraig") while (bot.HasInExtra(Id.Shuraig)) ExtraGrave(Id.Shuraig);
        if (scenario == "spent hand" || scenario == "reset") ResolveSetup(fraktall, 0);
        if (scenario == "spent link") ResolveSetup(Make(Id.Fraktall, CardLocation.MonsterZone), 1);
        if (scenario == "spent Kitt") ResolveSetup(Make(Id.Kitt, CardLocation.Grave), 1);
        if (scenario == "spent revival") ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "Macro Cosmos") duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "Skill Drain") duel.AddCard(CardLocation.SpellZone, 82732705, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "short")
            foreach (ClientCard cost in bot.Graveyard.Where(c => c.IsCode(Id.Ratpier, Id.Drident)).ToList())
                bot.Graveyard.Remove(cost);
        MainPhase menu = scenario == "no Shuraig" || scenario == "blocked" || scenario == "live Ratpier"
            ? BullMenu(reverse, Id.Twins, Id.Elf, Id.Ferrijit, Id.Tigermortar)
            : BullMenu(reverse, Id.Twins, Id.Elf, Id.Shuraig, Id.Shuraig, Id.Ferrijit, Id.Tigermortar);
        if (scenario == "no battle") menu.CanBattlePhase = false;
        if (!reverse && scenario != "empty") OfferEffect(menu, trap, 0);
        if (scenario != "unoffered") OfferEffect(menu, fraktall, scenario == "wrong effect" ? -1 : Id.Fraktall * 16);
        if (reverse) OfferEffect(menu, trap, 0);
        MainPhaseAction move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        if (scenario == "live Ratpier")
        {
            Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Tigermortar
                && ai.OnSelectCard(new[] { bull, rat }, 1, 1, HintMsg.XyzMaterial, false).Single() == rat,
                "Preserve the live Ratpier route through Tigermortar instead of using Fraktall");
            return;
        }
        bool attempt = scenario == "stock" || reverse || scenario == "timeout" || scenario == "reset"
            || scenario == "Ash" || scenario == "right" || scenario == "missing offer" || scenario == "not resolving" || scenario == "negated Kitt"
            || scenario == "Crow" || scenario == "negated" || scenario == "lost arrow";
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index] == fraktall;
        Check(use == attempt && !ai.HaveSelectedCards(), "Use the searched Fraktall under Bearbrumm before battle, " + scenario);
        if (!use) return;
        if (scenario == "Ash")
        {
            BeginLink(fraktall, Id.Fraktall * 16);
            LeaveHand(Id.Fraktall, CardLocation.Grave);
            duel.NegatedChainIndexList.Add(1);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Graveyard.Contains(fraktall) && !bot.HasInHand(Id.Fraktall) && bot.MonsterZone[5] == bear
                && !ai.HaveSelectedCards(), "Keep the discarded Fraktall spent when Ash stops the send");
            return;
        }
        BeginLink(fraktall, Id.Fraktall * 16);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard kitt = DeckCard(Id.Kitt);
        Check(BullPick(reverse, HintMsg.ToGrave, DeckCard(Id.Nervall), kitt, DeckCard(Id.Kerass)) == kitt,
            "Mill the remaining Kitt after Broadbull's search");
        duel.AddCard(CardLocation.Grave, kitt, 0, bot.Graveyard.Count, kitt.Position, kitt.Id);
        ai.OnMove(kitt, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(kitt, Id.Kitt * 16 + 1), "Use Kitt from the graveyard");
        BeginLink(kitt, Id.Kitt * 16 + 1);
        duel.SolvingChainIndex = 1;
        ClientCard nervall = DeckCard(Id.Nervall);
        var offers = new List<ClientCard> { DeckCard(Id.Hammer), nervall, DeckCard(Id.Kerass) };
        if (scenario != "missing offer") offers.AddRange(new[] { DeckCard(Id.SpringKitt), DeckCard(Id.SpringKitt) });
        if (scenario == "not resolving") duel.SolvingChainIndex = 0;
        if (scenario == "negated Kitt") duel.NegatedChainIndexList.Add(1);
        ClientCard spring = BullPick(reverse, HintMsg.ToGrave, offers.ToArray());
        if (scenario == "missing offer" || scenario == "not resolving" || scenario == "negated Kitt")
        {
            Check(spring == nervall && !ai.HaveSelectedCards(), "Keep the normal Kitt selection, " + scenario);
            return;
        }
        Check(offers.Contains(spring) && spring.Id == Id.SpringKitt, "Send Springans Kitt instead of Nervall under Bearbrumm");
        duel.AddCard(CardLocation.Grave, spring, 0, bot.Graveyard.Count, spring.Position, spring.Id);
        ai.OnMove(spring, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(spring, Id.SpringKitt * 16 + 1), "Use the Springans Kitt revival under Bearbrumm");
        BeginLink(spring, Id.SpringKitt * 16 + 1);
        if (scenario == "Crow")
        {
            BanishWithCrow(fraktall);
            duel.SolvingChainIndex = 1;
            Check(BullPick(reverse, HintMsg.SpSummon, kitt) == kitt && !ai.HaveSelectedCards(),
                "Use the remaining Kitt when Crow removes Fraktall");
            return;
        }
        duel.SolvingChainIndex = 1;
        Check(BullPick(reverse, HintMsg.SpSummon, kitt, fraktall) == fraktall, "Revive Fraktall to use its field effect");
        int arrow = bear.Sequence == 5 ? 2 : 4;
        uint available = scenario == "lost arrow" ? 1u << arrow : 0x15u;
        uint place = ai.OnSelectPlace(Id.Fraktall, 1, available);
        Check((place & available) != 0 && (scenario == "lost arrow" || place != (1u << arrow)),
            "Leave Bearbrumm's arrow open when a spare zone is offered, " + scenario);
        int zone = Enumerable.Range(0, 5).Single(i => place == (1u << i));
        bot.Graveyard.Remove(fraktall);
        duel.AddCard(CardLocation.MonsterZone, fraktall, 0, zone, (int)CardPosition.FaceUpDefence, fraktall.Id);
        ai.OnMove(fraktall, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Merrymaker, Id.Elf, Id.Shuraig, Id.Shuraig, Id.Ferrijit, Id.Tigermortar);
        if (!reverse) OfferEffect(menu, trap, 0);
        if (scenario != "lost arrow") OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        if (reverse) OfferEffect(menu, trap, 0);
        move = scenario == "timeout" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        if (scenario == "lost arrow")
        {
            Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Merrymaker,
                "Use the remaining Xyz line after losing the arrow");
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == fraktall,
            "Take Fraktall's field offer before consuming the two Level 4s");
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        var candidates = bot.Graveyard.Where(c => c.IsCode(Id.SpringKitt, Id.Kitt, Id.Drident, Id.Ratpier, Id.Bearbrumm)).ToList();
        if (!reverse) candidates.Reverse();
        var paid = new List<ClientCard>();
        foreach (int id in new[] { Id.Ratpier, Id.Ratpier, Id.Drident, Id.SpringKitt })
        {
            bool optional = paid.Count == 2;
            var pick = ai.OnSelectCard(candidates, optional ? 0 : 1, 1, HintMsg.Remove, optional);
            Check(pick.Count == 1 && pick[0].Id == id && candidates.Remove(pick[0]), "Pay a distinct Fraktall cost for Shuraig");
            paid.Add(pick[0]);
        }
        foreach (ClientCard cost in paid)
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        duel.SolvingChainIndex = 1;
        if (scenario == "negated")
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(paid.All(bot.Banished.Contains) && bot.MonsterZone[arrow] == null && !ai.HaveSelectedCards(),
                "A negated field ignition still paid all four cards");
            return;
        }
        ClientCard shuraig = BullPick(reverse, HintMsg.SpSummon, bot.ExtraDeck.Where(c => c.Id == Id.Shuraig).ToArray());
        Check(shuraig.Id == Id.Shuraig && ai.OnSelectPlace(Id.Shuraig, 1, 1u << arrow) == (1u << arrow),
            "Use the offered Shuraig in Bearbrumm's arrow");
        BullSummon(shuraig, arrow);
        ai.OnChainSolved(1);
        FinishChain();
        BeginLink(shuraig, Id.Shuraig * 16);
        duel.SolvingChainIndex = 1;
        ClientCard wakaushi = duel.Fields[1].MonsterZone[1];
        Check(BullPick(reverse, HintMsg.Remove, trap, bear, rat, bull, shuraig, fraktall, wakaushi,
            duel.Fields[1].SpellZone[4]) == wakaushi, "Banish the face-up Wakaushi with Shuraig");
        duel.RemoveCard(CardLocation.MonsterZone, wakaushi, 1, 1);
        duel.AddCard(CardLocation.Removed, wakaushi, 1, 0, wakaushi.Position, wakaushi.Id);
        ai.OnMove(wakaushi, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Removed);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Merrymaker, Id.Elf, Id.Shuraig, Id.Ferrijit, Id.Tigermortar);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Merrymaker,
            "Continue into Merrymaker after Shuraig removes the blocker");
        var pair = ai.OnSelectCard(reverse ? new[] { fraktall, rat } : new[] { rat, fraktall }, 2, 2, HintMsg.XyzMaterial, true);
        Check(pair.Count == 2 && pair.Contains(rat) && pair.Contains(fraktall) && bot.MonsterZone[arrow] == shuraig,
            "Keep Shuraig and use the surviving Level 4s for Merrymaker");
    }

    private static void KittAfterRegulus(string scenario)
    {
        bool reverse = scenario == "reversed";
        Start(3, Id.Kitt, Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.Fraktall, Id.Kitt, Id.Nervall, Id.Fraktall);
        ClientCard trap = LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 2);
        trap.Position = (int)CardPosition.FaceDownDefence;
        ClientCard kitt = LeaveHand(Id.Kitt, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        foreach (int id in new[] { Id.Fraktall, Id.Kitt, Id.Nervall, Id.Fraktall }) LeaveHand(id, CardLocation.Grave);
        ClientCard regulus = Opponent(Id.Regulus, 3);
        duel.AddCard(CardLocation.SpellZone, 83334932, 1, 2, (int)CardPosition.FaceUpAttack);
        ClientCard equip = duel.Fields[1].SpellZone[2];
        equip.SetEquipTarget(regulus);
        if (scenario == "spent") ResolveSetup(kitt, 0);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(kitt, 1, null);
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "no link")
            foreach (int id in new[] { Id.Bearbrumm, Id.Bearbrumm, Id.Ferrijit }) ExtraGrave(id);
        if (scenario == "one cost") while (bot.Graveyard.Count > 1) bot.Graveyard.RemoveAt(0);
        MainPhase menu = Menu();
        menu.SpellSetableCards.Add(bot.Hand.Single());
        if (!reverse) OfferEffect(menu, trap, 0);
        OfferEffect(menu, kitt, Id.Kitt * 16 + (scenario == "wrong effect" ? 1 : 0));
        if (reverse) OfferEffect(menu, trap, 0);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse;
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index] == trap;
        Check(use == attempt && ai.HaveSelectedCards() == use && bot.Banished.Count == 0,
            "Use the set trap before Kitt pays to summon a Link, " + scenario);
        if (!use) return;
        StopRegulus(trap, regulus, equip, false);
        menu = Menu();
        menu.SpellSetableCards.Add(bot.Hand.Single());
        OfferEffect(menu, kitt, Id.Kitt * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == kitt,
            "Resume Kitt after Regulus leaves");
        BeginLink(kitt, Id.Kitt * 16);
        var remaining = bot.Graveyard.Where(c => c.IsCode(Id.Fraktall, Id.Nervall, Id.Kitt)).ToList();
        if (reverse) remaining.Reverse();
        for (int i = 0; i < 2; i++)
        {
            ClientCard cost = BullPick(false, HintMsg.Remove, remaining.ToArray());
            Check(cost.Id == Id.Fraktall && remaining.Remove(cost), "Pay a distinct Fraktall for Kitt");
        }
        Check(ai.OnSelectCard(remaining, 0, 1, HintMsg.Remove, true).Count == 0,
            "Stop at two costs after Regulus leaves the field empty");
        duel.SolvingChainIndex = 1;
        Check(BullPick(reverse, HintMsg.SpSummon, bot.ExtraDeck.Where(c => c.IsCode(Id.Bearbrumm, Id.Ferrijit)).ToArray())
            .Id == Id.Bearbrumm, "Take an offered Bearbrumm without paying four for Shuraig");
    }

    private static ClientCard RatpierAfterOgre(bool remaining, bool reverse)
    {
        // The first Ratpier or Barrage was stopped on turn one. Tenki
        // found a fresh Ratpier after Regulus answered the set trap.
        var cards = new List<int> { Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring,
            Id.InfiniteImpermanence, Id.InfiniteImpermanence, Id.Tenki, Id.Barrage, Id.Ratpier };
        if (!remaining) cards.AddRange(new[] { Id.Tenki, Id.Ratpier });
        Start(3, cards.ToArray());
        if (!remaining) LeaveHand(Id.Ratpier, CardLocation.Grave);
        LeaveHand(Id.Barrage, CardLocation.Grave);
        LeaveHand(Id.AshBlossomJoyousSpring, CardLocation.Grave);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, remaining ? 1 : 3).Position = (int)CardPosition.FaceDownDefence;
        if (!remaining) LeaveHand(Id.Tenki, CardLocation.SpellZone, 2);
        ResolveSetup(LeaveHand(Id.Tenki, CardLocation.SpellZone, remaining ? 2 : 1), 0);
        ClientCard normal = LeaveHand(Id.Ratpier, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        ClientCard drident = bot.ExtraDeck.Single(c => c.Id == Id.Drident);
        BullSummon(drident, 3, normal);
        BeginLink(drident, Id.Ratpier * 16 + 1);
        BullDetach(drident, normal);
        ClientCard response = Make(0, CardLocation.Hand);
        response.Controller = 1;
        BeginLink(response, -1);
        duel.AddCard(CardLocation.Grave, 59438930, 1, 0, (int)CardPosition.FaceUpAttack);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.MonsterZone, drident, 0, 3);
        duel.AddCard(CardLocation.Grave, drident, 0, bot.Graveyard.Count, drident.Position, drident.Id);
        ai.OnMove(drident, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ClientCard rat = SummonNextRatpier(reverse, 3);
        ai.OnChainSolved(1);
        FinishChain();
        return rat;
    }

    private static ClientCard SummonNextRatpier(bool reverse, int slot)
    {
        int count = bot.GetCardCountInDeck(Id.Ratpier);
        ClientCard rat = BullPick(reverse, HintMsg.SpSummon, Enumerable.Range(0, count).Select(i => DeckCard(Id.Ratpier)).ToArray());
        var left = deck.Cards.ToList();
        foreach (ClientCard used in bot.Hand.Concat(bot.GetSpells()).Concat(bot.Graveyard).Concat(new[] { rat }))
        {
            NamedCard copy = left.FirstOrDefault(c => c.Id == used.Id);
            if (copy != null) left.Remove(copy);
        }
        bot.SetInitialDeck(left);
        duel.AddCard(CardLocation.MonsterZone, rat, 0, slot, (int)CardPosition.FaceUpDefence, rat.Id);
        ai.OnMove(rat, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        typeof(ClientCard).GetProperty("Attack").SetValue(rat, 100 * bot.GetSpells().Count(c => c.Id == Id.Tenki), null);
        return rat;
    }

    private static void ReplaceDrident(string scenario)
    {
        bool reverse = scenario == "reversed" || scenario == "reverse Tiger";
        bool tiger = scenario == "Tiger" || scenario == "reverse Tiger" || scenario == "stopped Tiger";
        bool more = tiger || scenario == "missing Tiger" || scenario == "Rat in hand";
        ClientCard rat = RatpierAfterOgre(more, reverse);
        Check(bot.GetCardCountInDeck(Id.Ratpier) == (more ? 1 : 0)
            && bot.Graveyard.Count(c => c.Id == Id.Ratpier) == (more ? 1 : 2), "Track the paid Ratpier before replacing Drident");
        if (scenario == "Rat in hand")
        {
            bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Ratpier));
            bot.Hand.Add(Make(Id.Ratpier, CardLocation.Hand));
        }
        if (scenario == "enemy") Opponent(Id.BlueEyes, 0);
        if (scenario == "no Drident") bot.Graveyard.Remove(bot.Graveyard.Single(c => c.Id == Id.Drident));
        if (scenario == "no Fraktall") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Fraktall && c.Id != Id.Ratpier));
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "Droll") ResolveSetup(new ClientCard(94145021, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "other body") Body(Id.Kitt, 0);
        if (scenario == "reset")
        {
            duel.Turn += 2;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        MainPhase menu = scenario == "unoffered" ? BullMenu(reverse, Id.Tigermortar)
            : scenario == "missing Tiger" ? BullMenu(reverse, Id.Broadbull)
            : BullMenu(reverse, Id.Broadbull, Id.Tigermortar);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || tiger || scenario == "stopped Bull";
        bool rank = move.Action == Action.SpSummon;
        Check(rank == attempt && (!rank || menu.SpecialSummonableCards[move.Index].Id == (tiger ? Id.Tigermortar : Id.Broadbull)),
            "Rank the Ratpier summoned by the destroyed Drident, " + scenario);
        if (!rank) return;

        if (tiger)
        {
            ClientCard host = menu.SpecialSummonableCards[move.Index];
            Check(BullPick(reverse, HintMsg.XyzMaterial, rat) == rat, "Use the replacement Ratpier under Tigermortar");
            BullSummon(host, 3, rat);
            menu = BullMenu(reverse, Id.Broadbull);
            if (reverse) OfferEffect(menu, host, Id.Tigermortar * 16 + 1);
            OfferEffect(menu, host, Id.Ratpier * 16 + 1);
            if (!reverse) OfferEffect(menu, host, Id.Tigermortar * 16 + 1);
            move = ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.Activate && menu.ActivableDescs[move.Index] == Id.Ratpier * 16 + 1,
                "Use the new inherited effect before Tigermortar's attachment");
            BeginLink(host, Id.Ratpier * 16 + 1);
            Check(BullPick(reverse, HintMsg.RemoveXyz, rat) == rat, "Detach the second Ratpier");
            BullDetach(host, rat);
            if (scenario == "stopped Tiger")
            {
                duel.NegatedChainIndexList.Add(1);
                duel.SolvingChainIndex = 1;
                ai.OnChainSolved(1);
                FinishChain();
                Check(bot.HasInDeck(Id.Ratpier) && bot.Graveyard.Contains(rat) && !ai.HaveSelectedCards(),
                    "No extra Ratpier after the stopped inherited summon");
                return;
            }
            duel.SolvingChainIndex = 1;
            rat = SummonNextRatpier(reverse, 1);
            ai.OnChainSolved(1);
            FinishChain();
            menu = BullMenu(reverse, Id.Twins, Id.Ferrijit, Id.Broadbull);
            move = ai.OnSelectIdleCmd(menu);
            Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Broadbull,
                "Rank the last Ratpier with Tigermortar still on the field");
        }

        ClientCard bull = menu.SpecialSummonableCards[move.Index];
        ClientCard[] offered = tiger ? new[] { rat, bot.MonsterZone[3] } : new[] { rat };
        Check(BullPick(reverse, HintMsg.XyzMaterial, offered) == rat, "Keep Tigermortar out of the Broadbull stack");
        BullSummon(bull, rat.Sequence, rat);
        menu = tiger ? BullMenu(reverse, Id.Zexal, Id.Twins, Id.Ferrijit) : BullMenu(reverse, Id.Tigermortar);
        OfferEffect(menu, bull, Id.Broadbull * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == bull, "Use Broadbull before linking");
        BeginLink(bull, Id.Broadbull * 16 + 1);
        Check(BullPick(reverse, HintMsg.RemoveXyz, rat) == rat, "Pay Broadbull's sole material");
        BullDetach(bull, rat);
        duel.SolvingChainIndex = 1;
        if (scenario == "stopped Bull")
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Graveyard.Contains(rat) && !bot.HasInHand(Id.Fraktall) && !ai.HaveSelectedCards(),
                "Keep the cost spent after the interrupted search");
            return;
        }
        ClientCard found = BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Fraktall), DeckCard(Id.Fraktall), DeckCard(Id.Fraktall));
        Check(found.Id == Id.Fraktall && !ai.HaveSelectedCards(), "Search Fraktall before continuing");
        duel.AddCard(CardLocation.Hand, found, 0, bot.Hand.Count, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = tiger ? BullMenu(reverse, Id.Zexal, Id.Twins, Id.Ferrijit) : BullMenu(reverse, Id.Tigermortar);
        OfferEffect(menu, found, Id.Fraktall * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == found,
            "Use the searched Fraktall before committing the surviving ranks");
    }

    private static void DirectLethal()
    {
        Start(3, Id.Fraktall, Id.Watch, Id.Booty);
        ClientCard attacker = Body(Id.Champion, 0);
        attacker.CanDirectAttack = true;
        duel.Fields[1].LifePoints = attacker.Attack;
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Watch);
        OfferHandEffect(menu, Id.Fraktall, Id.Fraktall * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase,
            "Prioritize a lethal Champion attack over optional searches on turn three");
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        duel.BattlePhase.AttackableCards.Add(attacker);
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0,
            "Use the offered direct attacker");
    }

    private static void DrawPressure(int id)
    {
        Start(1, Id.Ratpier);
        ClientCard drident = Body(Id.Drident, 0);
        drident.RawOverlays.Add(Id.Ratpier);
        ClientCard pressure = Make(id, CardLocation.Grave);
        pressure.Controller = 1;
        duel.Fields[1].Graveyard.Add(pressure);
        BeginLink(pressure);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = Menu();
        OfferEffect(menu, drident, Id.Ratpier * 16 + 1);
        menu.SpecialSummonableCards.Add(bot.ExtraDeck.First(c => c.Id == Id.Broadbull));
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToEndPhase && !ai.HaveSelectedCards(),
            "Keep Drident interaction after a resolved hand trap " + id);
        duel.Turn = 3;
        ai.OnNewTurn();
        ai.OnNewPhase();
        menu = Menu();
        OfferEffect(menu, drident, Id.Ratpier * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Resume the inherited Ratpier effect on a fresh turn");
    }

    private static void BearbrummAfterTally(string scenario)
    {
        // Both Impermanences resolved. Champion returned Golgonda after
        // Tally detached Merry and summoned Springans Kitt.
        bool reverse = scenario == "reversed";
        Start(2, Id.InfiniteImpermanence, Id.Hammer, Id.Golgonda, Id.Booty, Id.Kitt, Id.Nervall,
            Id.Fraktall, Id.Fraktall, Id.Tally, Id.Tally, Id.SpringKitt);
        ClientCard kitt = LeaveHand(Id.Kitt, CardLocation.Grave);
        ResolveSetup(kitt, 1);
        ClientCard nervall = LeaveHand(Id.Nervall, CardLocation.Removed);
        ClientCard banished = LeaveHand(Id.Fraktall, CardLocation.Removed);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 3);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        typeof(ClientCard).GetProperty("Disabled").SetValue(fraktall, 1, null);
        LeaveHand(Id.Tally, CardLocation.Grave);
        ExtraGrave(Id.Merrymaker);
        ResolveSetup(Make(Id.Golgonda, CardLocation.SpellZone), 0);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, scenario == "center" ? 2 : 1);
        ResolveSetup(Make(Id.Tally, CardLocation.SpellZone), 0);
        LeaveHand(Id.Tally, CardLocation.Grave);
        ClientCard spring = LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        for (int i = 0; i < 2; i++)
            duel.AddCard(CardLocation.Grave, Id.InfiniteImpermanence, 1, i, (int)CardPosition.FaceUpAttack);

        ClientField enemy = duel.Fields[1];
        bool ferrijit = scenario == "Ferrijit" || scenario == "short Ferrijit";
        if (ferrijit || scenario == "no second link") bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Bearbrumm));
        if (scenario == "exact" || scenario == "short") enemy.LifePoints = scenario == "exact" ? 8100 : 8101;
        if (scenario == "short Ferrijit") enemy.LifePoints = 8001;
        if (scenario == "already lethal") enemy.LifePoints = 6400;
        if (scenario == "no Kitt") bot.Graveyard.Remove(kitt);
        if (scenario == "grave lock") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "no second link") bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Ferrijit));
        if (scenario == "used Kitt") ResolveSetup(Make(Id.Kitt, CardLocation.MonsterZone), 0);
        if (scenario == "used Bearbrumm") ResolveSetup(Make(Id.Bearbrumm, CardLocation.MonsterZone), 0);
        if (scenario == "used revival") ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "Lancea") ResolveSetup(new ClientCard(34267821, CardLocation.Grave, 0, 1) { Controller = 1 }, 1);
        if (scenario == "hidden") duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        if (scenario == "face down") banished.Position = (int)CardPosition.FaceDownDefence;
        if (scenario == "spent") champion.Attacked = true;
        if (scenario == "one discard")
            foreach (int id in new[] { Id.Hammer, Id.Golgonda, Id.Booty }) LeaveHand(id, CardLocation.Grave);
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }

        MainPhase menu = FraktallOpeningMenu(reverse);
        var links = new[] { Id.Twins, Id.Merrymaker, Id.Bearbrumm, Id.Bearbrumm, Id.Ferrijit, Id.Broadbull };
        foreach (int id in reverse ? links.Reverse() : links)
        {
            ClientCard offer = bot.ExtraDeck.FirstOrDefault(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c));
            if (offer != null && !(scenario == "unoffered" && id == Id.Bearbrumm)) OfferExtra(menu, offer);
        }
        if (scenario == "no battle") menu.CanBattlePhase = false;
        MainPhaseAction move = reverse ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool attempt = scenario == "stock" || reverse || scenario == "exact" || scenario == "Ferrijit"
            || scenario == "Crow" || scenario == "negated Bearbrumm" || scenario == "negated Kitt"
            || scenario == "no Kitt offer" || scenario == "no Fraktall offer";
        bool link = move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Bearbrumm;
        Check(link == attempt && (link || !ai.HaveSelectedCards()), "Use Bearbrumm for lethal after both Impermanences, " + scenario);
        if (scenario == "already lethal") Check(move.Action == Action.ToBattlePhase, "Take 6400 without linking");
        if (!link) return;

        ClientCard bear = menu.SpecialSummonableCards[move.Index];
        ClientCard first = BullPick(reverse, HintMsg.LinkMaterial, spring, fraktall);
        ClientCard other = first == spring ? fraktall : spring;
        Check((first == spring || first == fraktall) && BullPick(reverse, HintMsg.LinkMaterial, other) == other,
            "Use the disabled Fraktall and Springans Kitt for Bearbrumm");
        ai.CleanSelectMaterials();
        foreach (ClientCard material in new[] { spring, fraktall })
        {
            duel.RemoveCard(CardLocation.MonsterZone, material, 0, material.Sequence);
            duel.AddCard(CardLocation.Grave, material, 0, bot.Graveyard.Count, material.Position, material.Id);
            ai.OnMove(material, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        Check(ai.OnSelectPlace(Id.Bearbrumm, 1, 0x60u) == 0x20u, "Keep Bearbrumm's diagonal open");
        BullSummon(bear, 5);
        Check(ai.OnSelectEffectYn(spring, Id.SpringKitt * 16 + 1), "Use Springans Kitt to revive the other Kitt");
        BeginLink(spring, Id.SpringKitt * 16 + 1);
        if (scenario == "Crow") BanishWithCrow(kitt);
        duel.SolvingChainIndex = 1;
        if (scenario == "Crow")
        {
            Check(BullPick(reverse, HintMsg.SpSummon, fraktall) == fraktall && !ai.HaveSelectedCards(),
                "Take the remaining Fraktall after Crow removes Kitt");
            return;
        }
        Check(BullPick(reverse, HintMsg.SpSummon, fraktall, kitt) == kitt && ai.OnSelectPlace(Id.Kitt, 1, 0x1du) == 8,
            "Revive Kitt in defense beside Champion");
        bot.Graveyard.Remove(kitt);
        duel.AddCard(CardLocation.MonsterZone, kitt, 0, 3, (int)CardPosition.FaceUpDefence, kitt.Id);
        ai.OnMove(kitt, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        FinishBearbrummAttack(scenario, bear, kitt, nervall, banished, spring, fraktall);
    }

    private static MainPhase BearbrummMenu(bool reverse, bool returned, bool hammer)
    {
        MainPhase menu = FraktallOpeningMenu(reverse);
        if (hammer) OfferHandEffect(menu, Id.Hammer, Id.Hammer * 16);
        foreach (ClientCard offer in bot.ExtraDeck.Where(c => c.IsCode(Id.Elf, Id.Bearbrumm, Id.Ferrijit)
            || returned && c.IsCode(Id.Shuraig)))
            OfferExtra(menu, offer);
        return menu;
    }

    private static void FinishBearbrummAttack(string scenario, ClientCard bear, ClientCard kitt,
        ClientCard nervall, ClientCard banished, ClientCard spring, ClientCard fraktall)
    {
        bool reverse = scenario == "reversed";
        MainPhase menu = BearbrummMenu(reverse, false, true);
        if (!reverse) OfferEffect(menu, bear, Id.Bearbrumm * 16);
        if (scenario != "no Kitt offer") OfferEffect(menu, kitt, Id.Kitt * 16);
        if (reverse) OfferEffect(menu, bear, Id.Bearbrumm * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (scenario == "no Kitt offer")
        {
            Check((move.Action != Action.Activate || menu.ActivableCards[move.Index] != bear) && bot.Hand.Count == 4,
                "Keep both discards when Kitt has no ignition offer");
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == bear,
            "Recover Fraktall before spending the two remaining banish costs");
        BeginLink(bear, Id.Bearbrumm * 16);
        var costs = ai.OnSelectCard(reverse ? bot.Hand.ToArray() : bot.Hand.Reverse().ToArray(), 2, 2, HintMsg.Discard, false);
        Check(costs.Count == 2 && costs.Any(c => c.Id == Id.Golgonda) && costs.Any(c => c.Id == Id.Booty),
            "Pay the returned field and Booty to keep Hammer and Impermanence");
        foreach (ClientCard cost in costs) LeaveHand(cost.Id, CardLocation.Grave);
        if (scenario == "no Fraktall offer")
        {
            Check(BullPick(reverse, HintMsg.SpSummon, nervall) == nervall && !ai.HaveSelectedCards(),
                "Select the remaining target if Fraktall cannot be summoned");
            return;
        }
        Check(BullPick(reverse, HintMsg.SpSummon, nervall, banished) == banished,
            "Target the face-up banished Fraktall over Nervall");
        duel.CurrentChainInfo.Last().Targets.Add(banished);
        duel.SolvingChainIndex = 1;
        if (scenario == "negated Bearbrumm")
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Hand.Count == 2 && bot.Banished.Contains(banished) && !ai.HaveSelectedCards(),
                "Leave both discards spent after Bearbrumm is stopped");
            return;
        }
        var positions = new[] { CardPosition.FaceUpDefence, CardPosition.FaceUpAttack };
        Check(ai.OnSelectPlace(Id.Fraktall, 1, 0x15u) == 16 && ai.OnSelectPosition(Id.Fraktall, positions) == CardPosition.FaceUpAttack,
            "Return Fraktall in attack and leave the linked zone free");
        bot.Banished.Remove(banished);
        duel.AddCard(CardLocation.MonsterZone, banished, 0, 4, (int)CardPosition.FaceUpAttack, banished.Id);
        ai.OnMove(banished, 0, (int)CardLocation.Removed, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BearbrummMenu(reverse, true, true);
        OfferEffect(menu, kitt, Id.Kitt * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == kitt,
            "Use Kitt's field effect separately from the earlier graveyard send");
        BeginLink(kitt, Id.Kitt * 16);
        ClientCard first = BullPick(reverse, HintMsg.Remove, spring, fraktall);
        ClientCard other = first == spring ? fraktall : spring;
        Check(first == fraktall && BullPick(reverse, HintMsg.Remove, other) == spring,
            "Banish both former Link materials for Kitt");
        foreach (ClientCard cost in new[] { spring, fraktall })
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        duel.SolvingChainIndex = 1;
        if (scenario == "negated Kitt")
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Banished.Contains(spring) && bot.Banished.Contains(fraktall) && !ai.HaveSelectedCards(),
                "Keep both Kitt costs banished after interruption");
            return;
        }
        ClientCard link = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Bearbrumm, Id.Ferrijit)).ToArray());
        Check(link.Id == (scenario == "Ferrijit" ? Id.Ferrijit : Id.Bearbrumm)
            && ai.OnSelectPlace(link.Id, 1, 4) == 4, "Use the available Link in Bearbrumm's diagonal");
        BullSummon(link, 2);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BearbrummMenu(reverse, true, false);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase
            && bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) == (scenario == "Ferrijit" ? 8000 : 8100),
            "Enter battle with enough attack and Kitt in defense, " + scenario);
    }

    private static void BattleBeforeBearbrumm(string scenario)
    {
        bool reverse = scenario == "reversed";
        Start(4, Id.Golgonda, Id.Ratpier, Id.Fraktall, Id.Captain);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard zexal = Body(Id.Zexal, 1);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 2);
        ClientCard champion = Body(Id.Champion, 3);
        ClientCard captain = LeaveHand(Id.Captain, CardLocation.MonsterZone, 4);
        ClientCard shuraig = Body(Id.Shuraig, 5);
        zexal.Position = captain.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Attack").SetValue(zexal, 4500, null);
        typeof(ClientCard).GetProperty("Defense").SetValue(zexal, 4500, null);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        ClientField enemy = duel.Fields[1];
        if (scenario != "no White")
        {
            ClientCard white = Make(Id.BlueEyes, CardLocation.Grave);
            UpdateStats(white);
            duel.AddCard(CardLocation.Grave, white, 1, 0, (int)CardPosition.FaceUpAttack, white.Id);
        }
        duel.AddCard(CardLocation.SpellZone, Id.TrueLight, 1, 2, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.SpellZone, 0, 1, reverse ? 0 : 4, (int)CardPosition.FaceDownDefence);
        duel.AddCard(CardLocation.SpellZone, 24382602, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "hidden")
            duel.AddCard(CardLocation.MonsterZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        else Opponent(scenario == "danger" ? 78371393 : Id.Maiden, 1, scenario != "lethal");
        ClientCard maiden = enemy.MonsterZone[1];
        if (scenario == "stock" || reverse)
        {
            ClientCard white = Opponent(Id.BlueEyes, 2);
            BeginLink(shuraig, Id.Shuraig * 16);
            duel.SolvingChainIndex = 1;
            var offers = new[] { zexal, fraktall, champion, captain, shuraig, field, maiden, white }
                .Concat(enemy.SpellZone.Where(c => c != null)).ToArray();
            Check(BullPick(reverse, HintMsg.Remove, offers) == white, "Keep Shuraig's removal on the attacking White Dragon");
            duel.RemoveCard(CardLocation.MonsterZone, white, 1, 2);
            duel.AddCard(CardLocation.Removed, white, 1, 0, white.Position, white.Id);
            ai.OnMove(white, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Removed);
            ai.OnChainSolved(1);
            FinishChain();
        }

        // Reserve Captain for Maiden and 3000 damage for an attacking
        // White Dragon revived by Maiden. The other four supply 12200.
        if (scenario == "exact" || scenario == "short") enemy.LifePoints = scenario == "exact" ? 9200 : 9201;
        if (scenario == "lethal") enemy.LifePoints = 1500;
        if (scenario == "second") Opponent(Id.BlueEyes, 2);
        if (scenario == "stronger") typeof(ClientCard).GetProperty("Defense").SetValue(maiden, 1600, null);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(zexal, 1, null);
        if (scenario == "spent") champion.Attacked = true;
        if (scenario == "Main 2")
        {
            duel.Phase = DuelPhase.Main2;
            ai.OnNewPhase();
        }
        var available = reverse ? new[] { captain, champion, zexal } : new[] { zexal, champion, captain };
        bool keep = scenario == "stock" || reverse || scenario == "exact" || scenario == "fallback";
        for (int step = 0; step < 3; step++)
        {
            MainPhase menu = BullMenu(reverse, Id.Bearbrumm, Id.Bearbrumm, Id.Ferrijit);
            if (scenario == "no battle") menu.CanBattlePhase = false;
            foreach (ClientCard card in available)
            {
                if (card != champion && card.IsAttack() || scenario == "no Zexal" && card == zexal
                    || scenario == "no Captain" && card == captain || scenario == "revoked" && step > 0 && card != champion)
                    continue;
                card.ActionIndex[(int)Action.Repos] = menu.ReposableCards.Count;
                menu.ReposableCards.Add(card);
            }
            bool inspect = scenario == "stock" || scenario == "stronger";
            if (inspect)
            {
                captain.RealPower = 137;
                maiden.RealPower = 281;
            }
            MainPhaseAction move = scenario == "fallback" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
            if (inspect)
                Check(captain.RealPower == 137 && maiden.RealPower == 281,
                    "Leave both battle estimates intact after considering Bearbrumm, " + scenario);
            if (scenario == "lethal")
            {
                Check(move.Action == Action.ToBattlePhase, "Keep a winning attack with no need to change position");
                return;
            }
            if (!keep && (scenario != "revoked" || step > 0))
            {
                Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Bearbrumm,
                    "Retain the Bearbrumm line when the battle is unavailable or unsafe, " + scenario);
                return;
            }
            if (step == 2)
            {
                Check(move.Action == Action.ToBattlePhase && zexal.IsAttack() && captain.IsAttack() && champion.IsAttack()
                    && !ai.HaveSelectedCards(), "Keep Shuraig and Fraktall for battle, " + scenario);
                break;
            }
            Check(move.Action == Action.Repos && menu.ReposableCards[move.Index].IsDefense() && !ai.HaveSelectedCards(),
                "Turn an offered defender to attack before committing to Bearbrumm, " + scenario);
            ClientCard chosen = menu.ReposableCards[move.Index];
            int old = chosen.Position;
            chosen.Position = (int)CardPosition.FaceUpAttack;
            ai.OnPosChange(chosen, old, chosen.Position);
        }
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        BattlePhase battle = duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        var attackers = new[] { zexal, fraktall, champion, captain, shuraig };
        if (reverse) Array.Reverse(attackers);
        foreach (ClientCard card in attackers)
        {
            card.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(card);
        }
        BattlePhaseAction attack = ai.OnSelectBattleCmd(battle);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == captain
            && BullPick(reverse, HintMsg.AttackTarget, maiden) == maiden, "Attack Maiden with Captain and retain Zexal");
    }

    private static void LastDefenseBlocker(string scenario)
    {
        // After Zexal and the stolen Ultimate Spirit attacked, only Crimson
        // Dragon remained. Clearing it with Champion left 1000 LP.
        const int crimsonDragon = 63436931, yubel = 78371393;
        Start(4, Id.Golgonda);
        LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard merry = Body(Id.Merrymaker, 0);
        ClientCard zexal = Body(Id.Zexal, 1);
        ClientCard ultimate = Body(Id.UltimateSpirit, 2);
        ClientCard champion = Body(Id.Champion, 3);
        ClientCard brothers = Body(Id.Brothers, 4);
        typeof(ClientCard).GetProperty("Attack").SetValue(merry, 2100, null);
        typeof(ClientCard).GetProperty("Attack").SetValue(zexal, 6500, null);
        typeof(ClientCard).GetProperty("Attack").SetValue(ultimate, 4500, null);
        zexal.Attacked = ultimate.Attacked = true;
        ClientField enemy = duel.Fields[1];
        enemy.LifePoints = scenario == "exact" ? 4900 : scenario == "short" ? 4901 : scenario == "next" ? 3100 : 3400;
        if (scenario == "hidden")
            duel.AddCard(CardLocation.MonsterZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        else Opponent(scenario == "danger" ? yubel : scenario == "blocked" ? Id.SpiritDragon : crimsonDragon,
            0, scenario != "attack");
        ClientCard blocker = enemy.MonsterZone[0];
        if (scenario == "equal" || scenario == "next")
            typeof(ClientCard).GetProperty("Defense").SetValue(blocker, brothers.Attack, null);
        if (scenario == "second") Opponent(Id.BlueEyes, 1, true);
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        BattlePhase battle = duel.BattlePhase;
        battle.CanMainPhaseTwo = true;
        var offered = new[] { merry, champion, brothers };
        if (scenario == "reversed") Array.Reverse(offered);
        foreach (ClientCard attacker in offered)
        {
            if (scenario == "unoffered" && attacker == brothers || scenario == "missing damage" && attacker == merry) continue;
            attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = battle.AttackableCards.Count;
            battle.AttackableCards.Add(attacker);
        }
        BattlePhaseAction attack = ai.OnSelectBattleCmd(battle);
        if (scenario == "danger" || scenario == "blocked")
        {
            Check(attack.Action == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                "Pass instead of claiming lethal through an unsafe defender, " + scenario);
            return;
        }
        bool finish = scenario == "stock" || scenario == "reversed" || scenario == "exact" || scenario == "next";
        ClientCard expected = !finish ? champion : scenario == "next" ? merry : brothers;
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && battle.AttackableCards[attack.Index] == expected,
            (finish ? "Preserve lethal direct damage through the last defender, " : "Keep the usual attack order, ") + scenario);
        if (!finish) return;
        Check(ai.OnSelectCard(new[] { blocker }, 1, 1, HintMsg.AttackTarget, true).Single() == blocker
            && expected.Attack > blocker.Defense && !ai.HaveSelectedCards(), "Clear the offered defender, " + scenario);
        duel.RemoveCard(CardLocation.MonsterZone, blocker, 1, blocker.Sequence);
        battle.AttackableCards.Remove(expected);
        expected.Attacked = true;
        while (battle.AttackableCards.Count > 0 && enemy.LifePoints > 0)
        {
            for (int i = 0; i < battle.AttackableCards.Count; ++i)
            {
                ClientCard direct = battle.AttackableCards[i];
                direct.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = i;
                direct.CanDirectAttack = true;
            }
            attack = ai.OnSelectBattleCmd(battle);
            Check(attack.Action == BattlePhaseAction.BattleAction.Attack && !battle.AttackableCards[attack.Index].Attacked,
                "Spend one remaining direct attack, " + scenario);
            ClientCard selected = battle.AttackableCards[attack.Index];
            enemy.LifePoints -= selected.Attack;
            selected.Attacked = true;
            battle.AttackableCards.Remove(selected);
        }
        Check(enemy.LifePoints <= 0, "Finish with only the remaining offered attacks, " + scenario);
    }

    private static void SifrProtection(string scenario)
    {
        Start(2);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 3, true);
        typeof(ClientCard).GetProperty("Attack").SetValue(ultimate, 4500, null);
        // Both Impermanence and Sifr can select Sifr in this chain.
        // Only Sifr's own successful destruction attempt consumes its protection.
        BeginLink(Make(Id.Fraktall, CardLocation.Hand), Id.Fraktall * 16);
        BeginLink(sifr, Id.Sifr * 16);
        ChainInfo response = duel.CurrentChainInfo.Last();
        BeginLink(Make(Id.InfiniteImpermanence, CardLocation.SpellZone));
        duel.CurrentChainInfo.Last().Targets.Add(sifr);
        BeginLink(ultimate, Id.UltimateSpirit * 16 + 1);
        duel.NegatedChainIndexList.Add(3);
        if (scenario == "negated") duel.NegatedChainIndexList.Add(2);
        for (int i = 4; i > 0; i--)
        {
            duel.SolvingChainIndex = i;
            if (i == 2 && scenario != "trap only") response.Targets.Add(scenario == "other" ? ultimate : sifr);
            ai.OnChainSolved(i);
        }
        FinishChain();
        if (scenario == "next turn")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
            ResolveSetup(sifr, 0);
        }
        if (scenario == "flipped")
        {
            int before = sifr.Position;
            sifr.Position = (int)CardPosition.FaceDownDefence;
            ai.OnPosChange(sifr, before, sifr.Position);
            sifr.Position = before;
            ai.OnPosChange(sifr, (int)CardPosition.FaceDownDefence, before);
            ResolveSetup(sifr, 0);
        }
        if (scenario == "another Sifr") Opponent(Id.Sifr, 4);
        ClientCard drident = Body(Id.Drident, 1);
        drident.RawOverlays.Add(Id.Brothers);
        BeginLink(drident, Id.Drident * 16 + 1);
        ClientCard target = scenario == "unoffered" ? BullPick(false, HintMsg.Destroy, drident, ultimate)
            : BullPick(false, HintMsg.Destroy, drident, sifr, ultimate);
        Check(target == (scenario == "self" ? sifr : ultimate), "Drident checks Sifr's own protection, " + scenario);
        FinishChain();
    }

    private static void ZexalAfterShuraig(string scenario)
    {
        Start(2);
        ResolveSetup(Make(Id.Tally, CardLocation.SpellZone), 0);
        Body(Id.Ratpier, 0);
        Body(Id.Champion, 3);
        Body(Id.Fraktall, 4);
        if (scenario != "missing Shuraig") Body(Id.Shuraig, 5);
        Opponent(Id.BlueEyes, 0, true);
        ClientCard tyrant = Opponent(Id.Tyrant, 2, scenario == "defense");
        if (scenario == "equal") typeof(ClientCard).GetProperty("Attack").SetValue(tyrant, 4500, null);
        if (scenario == "stronger") typeof(ClientCard).GetProperty("Attack").SetValue(tyrant, 4600, null);
        if (scenario == "hidden") duel.AddCard(CardLocation.MonsterZone, 0, 1, 1, (int)CardPosition.FaceDownDefence);
        if (scenario == "reset")
        {
            Opponent(Id.Sifr, 1, true);
            duel.AddCard(CardLocation.Grave, Id.Majesty, 1, 0, (int)CardPosition.FaceUpAttack);
        }
        MainPhase menu = Menu();
        if (scenario == "no battle") menu.CanBattlePhase = false;
        if (scenario == "queued") ai.SelectPosition(CardPosition.FaceUpDefence);
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (scenario == "forced") positions = new[] { CardPosition.FaceUpDefence };
        if (scenario == "reversed") Array.Reverse(positions);
        bool attack = scenario == "clear" || scenario == "reversed";
        CardPosition chosen = ai.OnSelectPosition(Id.Zexal, positions);
        Check(chosen == (attack ? CardPosition.FaceUpAttack : CardPosition.FaceUpDefence) && !ai.HaveSelectedPosition(),
            "Choose Zexal's position from current ranks and visible defenders, " + scenario);
    }

    private static MainPhase BullMenu(bool reverse, params int[] ids)
    {
        MainPhase menu = Menu();
        if (reverse) Array.Reverse(ids);
        foreach (int id in ids)
            OfferExtra(menu, bot.ExtraDeck.First(c => c.Id == id && !menu.SpecialSummonableCards.Contains(c)));
        return menu;
    }

    private static ClientCard BullPick(bool reverse, int hint, params ClientCard[] cards)
    {
        if (reverse) Array.Reverse(cards);
        return ai.OnSelectCard(cards, 1, 1, hint, false).Single();
    }

    private static void BullSummon(ClientCard host, int slot, params ClientCard[] materials)
    {
        ai.CleanSelectMaterials();
        foreach (ClientCard card in materials)
        {
            bot.MonsterZone[card.Sequence] = null;
            host.RawOverlays.AddRange(card.RawOverlays);
            card.RawOverlays.Clear();
            card.Location = CardLocation.Overlay;
            host.RawOverlays.Add(card.Id);
            ai.OnMove(card, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
        }
        bot.ExtraDeck.Remove(host);
        duel.AddCard(CardLocation.MonsterZone, host, 0, slot, (int)CardPosition.FaceUpAttack, host.Id);
        ai.OnMove(host, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(host);
        ai.OnSpSummoning();
        duel.LastSummonedCards.Add(host);
        ai.OnSpSummoned();
        duel.SummoningCards.Clear();
        duel.LastSummonedCards.Clear();
    }

    private static void BullDetach(ClientCard host, ClientCard material)
    {
        host.RawOverlays.Remove(material.Id);
        duel.AddCard(CardLocation.Grave, material, 0, bot.Graveyard.Count, material.Position, material.Id);
        ai.OnMove(material, 0, (int)CardLocation.Overlay, 0, (int)CardLocation.Grave);
    }

    private static void BroadbullAfterTally(string scenario)
    {
        // Turn two after Champion returned Magia. Tally revived Brothers,
        // Kitt summoned itself and Fraktall's hand effect was negated.
        bool reverse = scenario == "reversed";
        bool enter = reverse || scenario == "full" || scenario == "Ash" || scenario == "lost Fraktall";
        int[] used = { Id.Fraktall, Id.Barrage, Id.Booty, Id.Golgonda, Id.Golgonda, Id.Tally, Id.SpringKitt,
            Id.Brothers, scenario == "two Rats" ? Id.Ratpier : Id.InfiniteImpermanence };
        Start(2, used);
        var remaining = deck.Cards.ToList();
        foreach (int id in used) remaining.Remove(remaining.First(c => c.Id == id));
        ClientCard white = Opponent(Id.BlueEyes, 0, true);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        ClientCard tyrant = Opponent(Id.Tyrant, 2);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 3, true);
        typeof(ClientCard).GetProperty("Attack").SetValue(ultimate, 4500, null);
        if (scenario != "live Sifr")
        {
            BeginLink(sifr, Id.Sifr * 16);
            duel.SolvingChainIndex = 1;
            duel.CurrentChainInfo.Last().Targets.Add(sifr);
            ai.OnChainSolved(1);
            FinishChain();
        }
        if (scenario != "live Ultimate") ResolveSetup(ultimate, 1);
        if (scenario == "other Sifr") Opponent(Id.Sifr, 4);
        BeginLink(bot.Hand.First(c => c.Id == Id.Fraktall), Id.Fraktall * 16);
        ClientCard fraktall = LeaveHand(Id.Fraktall, scenario == "banished" ? CardLocation.Removed : CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(1);
        FinishChain();
        LeaveHand(used.Last(), CardLocation.Grave);
        LeaveHand(Id.Barrage, CardLocation.Grave);
        LeaveHand(Id.Golgonda, CardLocation.Grave);
        LeaveHand(Id.Booty, CardLocation.Grave);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ResolveSetup(field, 0);
        ExtraGrave(Id.Merrymaker);
        ClientCard brothers = LeaveHand(Id.Brothers, CardLocation.MonsterZone, 1);
        ResolveSetup(brothers, 1);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, 3);
        ResolveSetup(champion, 1);
        ResolveSetup(LeaveHand(Id.Tally, CardLocation.SpellZone), 0);
        ClientCard tally = bot.SpellZone[0];
        bot.SpellZone[0] = null;
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
        ResolveSetup(champion, 2);
        ResolveSetup(bot.Hand.Single(), 0);
        ClientCard kitt = LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        if (scenario == "normal used")
        {
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        if (scenario == "no Tiger") ExtraGrave(Id.Tigermortar);
        if (scenario == "no Shuraig")
            while (bot.HasInExtra(Id.Shuraig)) ExtraGrave(Id.Shuraig);
        if (scenario == "Rockey") bot.Graveyard.Add(Make(Id.Rockey, CardLocation.Grave));
        MainPhase menu = BullMenu(reverse, Id.Twins, Id.GungHo, Id.Merrymaker, Id.Broadbull);
        if (scenario == "no battle") menu.CanBattlePhase = false;
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        Check((move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == bull) == enter,
            "Check the three-Ratpier route before committing the pair, " + scenario);
        if (!enter) return;
        var pair = ai.OnSelectCard(reverse ? new[] { kitt, brothers } : new[] { brothers, kitt },
            2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(kitt) && pair.Contains(brothers), "Use both offered Level 4s for Broadbull");
        BullSummon(bull, 1, brothers, kitt);
        menu = BullMenu(reverse, Id.Tigermortar, Id.Drident);
        OfferEffect(menu, bull, Id.Broadbull * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Search with Broadbull before using it as material");
        BeginLink(bull, Id.Broadbull * 16 + 1);
        Check(BullPick(reverse, HintMsg.RemoveXyz, brothers, kitt) == kitt, "Detach Kitt so it can revive Fraktall");
        BullDetach(bull, kitt);
        if (scenario == "Ash")
        {
            ClientCard ash = Make(Id.AshBlossomJoyousSpring, CardLocation.Grave);
            ash.Controller = 1;
            duel.Fields[1].Graveyard.Add(ash);
            BeginLink(ash);
            duel.NegatedChainIndexList.Add(1);
            duel.SolvingChainIndex = 2;
            ai.OnChainSolved(2);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Hand.Count == 0 && bot.Graveyard.Contains(kitt) && bull.OverlayCount == 1
                && !ai.HaveSelectedCards(), "Keep the cost spent without a Ratpier after Ash negates Broadbull");
            return;
        }
        duel.SolvingChainIndex = 1;
        ClientCard rat = BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Fraktall), DeckCard(Id.Fraktall),
            DeckCard(Id.Ratpier), DeckCard(Id.Ratpier), DeckCard(Id.Ratpier));
        Check(rat.Id == Id.Ratpier, "Search Ratpier while Fraktall is already in the graveyard");
        remaining.Remove(remaining.First(c => c.Id == rat.Id));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, rat, 0, 0, rat.Position, rat.Id);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(kitt, Id.SpringKitt * 16 + 1), "After the search, use Kitt from the graveyard");
        BeginLink(kitt, Id.SpringKitt * 16 + 1);
        duel.SolvingChainIndex = 1;
        Check(BullPick(reverse, HintMsg.SpSummon, fraktall) == fraktall, "Revive the original Fraktall");
        bot.Graveyard.Remove(fraktall);
        duel.AddCard(CardLocation.MonsterZone, fraktall, 0, 4, (int)CardPosition.FaceUpDefence, fraktall.Id);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Ferrijit, Id.Tigermortar, Id.Drident);
        Normal(menu, Id.Ratpier);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Summon, "Use the normal summon on Ratpier");
        LeaveHand(Id.Ratpier, CardLocation.MonsterZone, 2);
        duel.LastSummonPlayer = 0;
        duel.SummoningCards.Add(rat);
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        if (scenario == "lost Fraktall") bot.MonsterZone[4] = null;
        bool mill = ai.OnSelectEffectYn(rat, Id.Ratpier * 16);
        Check(mill == (scenario != "lost Fraktall"), "Send a Ratpier only while Fraktall can use it, " + scenario);
        if (!mill) return;
        BeginLink(rat, Id.Ratpier * 16);
        duel.SolvingChainIndex = 1;
        ClientCard sent = BullPick(reverse, HintMsg.ToGrave, DeckCard(Id.Ratpier), DeckCard(Id.Ratpier));
        remaining.Remove(remaining.First(c => c.Id == sent.Id));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Ferrijit, Id.Tigermortar, Id.Drident);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        ClientCard drident = bot.ExtraDeck.Single(c => c.Id == Id.Drident);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == drident
            && BullPick(reverse, HintMsg.XyzMaterial, bull, rat) == bull, "Use Broadbull for Drident and save Ratpier");
        BullSummon(drident, 1, bull);
        Check(ChainOffer(drident, 1), "Use Drident before building Tigermortar");
        BeginLink(drident, Id.Drident * 16 + 1);
        Check(BullPick(reverse, HintMsg.RemoveXyz, brothers, bull) == bull, "Detach Broadbull for Fraktall's fourth card");
        BullDetach(drident, bull);
        ClientCard target = BullPick(reverse, HintMsg.Destroy, drident, rat, champion, fraktall, field, white, sifr, tyrant, ultimate);
        Check(target == sifr, "Destroy the Sifr that already used its own protection");
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.SolvingChainIndex = 1;
        duel.Fields[1].MonsterZone[sifr.Sequence] = null;
        duel.AddCard(CardLocation.Grave, sifr, 1, 0, sifr.Position, sifr.Id);
        ai.OnMove(sifr, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Ferrijit, Id.Tigermortar);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        ClientCard tiger = bot.ExtraDeck.Single(c => c.Id == Id.Tigermortar);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == tiger
            && BullPick(reverse, HintMsg.XyzMaterial, drident, rat) == rat, "Use Ratpier for Tigermortar and keep Drident");
        BullSummon(tiger, 2, rat);
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Ferrijit);
        int inherited = Id.Ratpier * 16 + 1, attach = Id.Tigermortar * 16 + 1;
        OfferEffect(menu, tiger, reverse ? attach : inherited);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        OfferEffect(menu, tiger, reverse ? inherited : attach);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableDescs[move.Index] == inherited,
            "Tigermortar uses the inherited Ratpier effect before Zexal or Fraktall");
        BeginLink(tiger, inherited);
        Check(BullPick(reverse, HintMsg.RemoveXyz, rat) == rat, "Detach Ratpier for the last copy");
        BullDetach(tiger, rat);
        duel.SolvingChainIndex = 1;
        ClientCard last = BullPick(reverse, HintMsg.SpSummon, DeckCard(Id.Ratpier));
        remaining.Remove(remaining.First(c => c.Id == last.Id));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.MonsterZone, last, 0, 0, (int)CardPosition.FaceUpDefence, last.Id);
        ai.OnChainSolved(1);
        FinishChain();

        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Merrymaker, Id.Shuraig, Id.Shuraig, Id.Ferrijit);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Fraktall before Zexal and Merrymaker");
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        var fuel = new[] { rat, bull, sent, kitt }.ToList();
        if (reverse) fuel.Reverse();
        for (int i = 0; i < 4; i++)
        {
            bool finishable = i == 2;
            var next = ai.OnSelectCard(fuel, finishable ? 0 : 1, 1, HintMsg.Remove, finishable);
            Check(next != null && next.Count == 1 && fuel.Remove(next.Single()),
                "Fraktall continues to four distinct cards, selection " + (i + 1));
        }
        foreach (ClientCard cost in new[] { rat, bull, sent, kitt })
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
        }
        duel.SolvingChainIndex = 1;
        var links = bot.ExtraDeck.Where(c => c.Id == Id.Shuraig).ToArray();
        ClientCard shuraig = BullPick(reverse, HintMsg.SpSummon, links);
        Check(links.Contains(shuraig), "Use an offered Shuraig with all five main zones occupied");
        BullSummon(shuraig, 5);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ai.OnSelectEffectYn(shuraig, Id.Shuraig * 16), "Use Shuraig's removal before the next rank change");
        BeginLink(shuraig, Id.Shuraig * 16);
        duel.SolvingChainIndex = 1;
        var threats = duel.Fields[1].MonsterZone.Where(c => c != null).ToArray();
        ClientCard banish = BullPick(reverse, HintMsg.Remove, threats);
        Check(banish == ultimate, "Banish Ultimate Spirit after Drident removes Sifr");
        duel.Fields[1].MonsterZone[banish.Sequence] = null;
        duel.AddCard(CardLocation.Removed, banish, 1, 0, banish.Position, banish.Id);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Merrymaker, Id.Shuraig, Id.Bearbrumm, Id.Bearbrumm, Id.Ferrijit);
        move = ai.OnSelectIdleCmd(menu);
        ClientCard zexal = bot.ExtraDeck.Single(c => c.Id == Id.Zexal);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == zexal,
            "Convert the two Zoodiacs to Future Zexal after Shuraig");
        ClientCard first = BullPick(reverse, HintMsg.XyzMaterial, drident, tiger);
        ClientCard second = first == tiger ? drident : tiger;
        Check((first == drident || first == tiger) && BullPick(reverse, HintMsg.XyzMaterial, second) == second,
            "Use the two separately offered Xyz materials");
        BullDetach(drident, brothers);
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (reverse) Array.Reverse(positions);
        Check(ai.OnSelectPosition(Id.Zexal, positions) == CardPosition.FaceUpAttack,
            "Zexal already beats Tyrant before Merrymaker is summoned");
        BullSummon(zexal, 1, drident, tiger);
        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Bearbrumm, Id.Bearbrumm, Id.Ferrijit);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Merrymaker,
            "Keep Shuraig and make Merrymaker after Zexal");
        pair = ai.OnSelectCard(reverse ? new[] { fraktall, last } : new[] { last, fraktall }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(fraktall) && pair.Contains(last), "Use Fraktall and the final Ratpier");
    }

    private static void LethalTarget()
    {
        Start(3, Id.Fraktall);
        ClientCard champion = Body(Id.Champion, 0);
        ClientCard blocker = Opponent(Id.Regulus, 1);
        ClientCard victim = Opponent(Id.Nervall, 2);
        duel.Fields[1].LifePoints = 2000;
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Fraktall, Id.Fraktall * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase,
            "Take lethal through the weaker opposing monster before extending");
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        duel.BattlePhase.AttackableCards.Add(champion);
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        var selected = ai.OnSelectCard(new[] { blocker, victim }, 1, 1, HintMsg.AttackTarget, true);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && selected.Single() == victim,
            "Recheck the offered attack targets for lethal");
    }

    private static void LaterElf(bool kerass)
    {
        if (kerass)
            Start(1, Id.Nervall, Id.Kerass, Id.Tally, Id.Tally, Id.AshBlossomJoyousSpring);
        else
            Start(1, Id.Fraktall, Id.Tenki, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring);
        // Elf survived the opponent's turn. Its earlier Link line has finished.
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Elf));
        ClientCard elf = Body(Id.Elf, 5);
        ai.OnMove(elf, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        duel.Turn = 3;
        ai.OnNewTurn();
        ai.OnNewPhase();
        MainPhase menu = Menu();
        if (kerass)
        {
            Normal(menu, Id.Nervall, Id.Kerass);
            OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
            OfferHandEffect(menu, Id.Kerass, Id.Kerass * 16);
        }
        else
        {
            Normal(menu, Id.Fraktall);
            OfferHandEffect(menu, Id.Fraktall, Id.Fraktall * 16);
            OfferHandEffect(menu, Id.Tenki);
        }
        MainPhaseAction action = ai.OnSelectIdleCmd(menu);
        object plan = ai.Executor.GetType().GetField("choice", BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(ai.Executor);
        Check(plan != null && action.Action == Action.Activate && action.Index == 1 && !ai.HaveSelectedCards(),
            kerass ? "Replan Kerass with a surviving Elf on turn three" : "Plan Tenki before Fraktall with a surviving Elf");
        if (kerass)
        {
            ClientCard nervall = bot.Hand.First(c => c.Id == Id.Nervall);
            Check(ai.OnSelectCard(new[] { nervall }, 1, 1, HintMsg.Discard, false).Single() == nervall,
                "Pay the new Kerass cost before the chain link arrives");
        }
    }

    private static void DrawnRockey()
    {
        Start(1, Id.Golgonda, Id.Rockey, Id.Rockey, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        MainPhase menu = Menu();
        Normal(menu, Id.Rockey, Id.Rockey, Id.AshBlossomJoyousSpring);
        OfferEffect(menu, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate,
            "Keep the normal summon for Fraktall when both Rockey copies are in hand");
        var offered = bot.Hand.Where(c => c.Id == Id.Rockey).ToArray();
        var payment = ai.OnSelectCard(offered, 1, 1, HintMsg.Discard, false);
        Check(payment.Count == 1 && offered.Contains(payment.Single()) && !ai.HaveSelectedCards(),
            "Use one offered Rockey for Golgonda before its chain starts");
    }

    private static void BudgetChecks()
    {
        StartWatch();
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
            Action fallback = WatchMenu().Action;
            watch.Stop();
            Check(held > 0 && watch.ElapsedMilliseconds >= limit / 2 && watch.ElapsedMilliseconds < limit + 500
                && type.GetField("choice", flags).GetValue(ai.Executor) == null && (fallback == Action.Activate || fallback == Action.Summon),
                "Saturated search returns a tactical fallback within the queue budget (" + watch.ElapsedMilliseconds + " ms)");
            Check(gate.CurrentCount == 0, "A timed out waiter releases no foreign permit");
        }
        finally
        {
            if (held > 0) gate.Release(held);
        }
        Check(WatchMenu().Action == Action.Activate && gate.CurrentCount == permits
            && type.GetField("choice", flags).GetValue(ai.Executor) != null,
            "An admitted search returns its permit and a real plan");

        var original = Stopwatch.StartNew();
        var offers = type.GetField("observedOffers", flags).GetValue(ai.Executor);
        var position = type.GetMethod("Observe", flags).Invoke(ai.Executor, null);
        Thread.Sleep(limit + 15);
        object expired = type.GetMethod("Search", flags).Invoke(null,
            new object[] { position, offers, original, CancellationToken.None });
        Check(expired == null, "Later search phases honor the original elapsed budget");

        // Install a real but unconnected client before the executor subscribes.
        var connection = new YGOClient();
        typeof(GameClient).GetProperty("Connection").SetValue(ai.Game, connection, null);
        ai.Executor = DecksManager.Instantiate(ai, duel);
        ai.OnNewTurn();
        Check(WatchMenu().Action == Action.Activate, "Plan before the connection retires");
        connection.Close();
        connection.Update();
        var cancellation = (CancellationTokenSource)type.GetField("disconnected", flags).GetValue(ai.Executor);
        Check(cancellation.IsCancellationRequested && ai.OnSelectIdleCmd(duel.MainPhase).Action == Action.ToEndPhase
            && !ai.HaveSelectedCards() && gate.CurrentCount == permits,
            "Disconnect cancels replay of the cached menu without leaking selections or permits");
        StartWatch();
        Check(WatchMenu().Action == Action.Activate && gate.CurrentCount == permits,
            "A new duel plans independently of the disconnected one");
    }

    private static bool ChainOffer(ClientCard card, int offset)
    {
        return ai.OnSelectChain(new[] { card }, new[] { card.Id * 16 + offset }, new[] { false }) == 0;
    }

    private static void SecondKittAfterGungHo(string scenario, bool ratpier, bool rockey = false)
    {
        // With the normal summon spent, the detached Kitt revives either
        // Rockey or Fraktall to pair with the second Kitt from the deck.
        bool reverse = scenario == "reversed";
        if (rockey)
        {
            Start(2, Id.Golgonda, Id.Golgonda, Id.Tally, Id.Rockey, Id.Ratpier, Id.Booty, Id.Fraktall, Id.SpringKitt);
            LeaveHand(Id.Golgonda, CardLocation.Grave);
        }
        else if (ratpier)
            Start(2, Id.Golgonda, Id.Tally, Id.Brothers, Id.Ratpier, Id.Booty, Id.Fraktall, Id.SpringKitt);
        else
            Start(2, Id.Golgonda, Id.Tally, Id.Brothers, Id.Rockey, Id.Fraktall, Id.SpringKitt);
        Opponent(Id.BlueEyes, 0, true);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        Opponent(Id.Tyrant, 2);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 3, true);
        typeof(ClientCard).GetProperty("Attack").SetValue(ultimate, 4500, null);
        if (scenario != "live Ultimate") ResolveSetup(ultimate, 1);
        BeginLink(sifr, Id.Sifr * 16);
        duel.SolvingChainIndex = 1;
        if (scenario != "protected") duel.CurrentChainInfo.Last().Targets.Add(sifr);
        ai.OnChainSolved(1);
        FinishChain();
        ResolveSetup(bot.Hand.Single(c => c.Id == Id.Fraktall), 0);
        LeaveHand(Id.Fraktall, scenario == "lost Fraktall" ? CardLocation.Removed : CardLocation.Grave);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        if (ratpier)
        {
            LeaveHand(Id.Ratpier, scenario == "lost Ratpier" ? CardLocation.Removed : CardLocation.Grave);
            ClientCard booty = LeaveHand(Id.Booty, CardLocation.SpellZone);
            BeginLink(booty, scenario == "placement only" ? 0 : Id.Booty * 16 + 1);
            duel.RemoveCard(CardLocation.SpellZone, booty, 0, 0);
            duel.AddCard(CardLocation.Grave, booty, 0, bot.Graveyard.Count, booty.Position, booty.Id);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
        }
        ClientCard discarded = LeaveHand(rockey ? Id.Rockey : Id.Brothers, CardLocation.Grave);
        if (!rockey) ResolveSetup(discarded, 1);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        if (rockey)
        {
            BeginLink(field, Id.Golgonda * 16);
            duel.SolvingChainIndex = 1;
            SummonFromField(merry);
            // Magia negated Rockey's attachment. Tally can still revive
            // Rockey, whose separate recovery is unused.
            if (scenario != "missing hint") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
            if (scenario != "no attachment")
            {
                ClientCard magia = Opponent(Id.Magia, 4);
                BeginLink(discarded, Id.Rockey * 16 + 1);
                duel.CurrentChainInfo.Last().Targets.Add(merry);
                BeginLink(magia, Id.Magia * 16 + 1);
                duel.NegatedChainIndexList.Add(1);
                duel.SolvingChainIndex = 2;
                ai.OnChainSolved(2);
                FinishChain();
            }
        }
        else ResolveSetup(field, 0);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        if (rockey)
        {
            BullSummon(champion, 3, merry);
            BullDetach(champion, merry);
        }
        else
        {
            BullSummon(champion, 3);
            ExtraGrave(Id.Merrymaker);
        }
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone);
        ResolveSetup(tally, 0);
        duel.RemoveCard(CardLocation.SpellZone, tally, 0, 0);
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
        ClientCard partner;
        if (ratpier)
        {
            partner = discarded;
            bot.Graveyard.Remove(partner);
            duel.AddCard(CardLocation.MonsterZone, partner, 0, 2, (int)CardPosition.FaceUpDefence, partner.Id);
            ai.OnMove(partner, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        }
        else
        {
            partner = LeaveHand(Id.Rockey, CardLocation.MonsterZone, 2);
            if (scenario != "unused recovery") ResolveSetup(partner, 0);
        }
        ResolveSetup(champion, 2);
        if (rockey && scenario != "no attachment")
        {
            ClientCard magia = duel.Fields[1].MonsterZone[4];
            duel.RemoveCard(CardLocation.MonsterZone, magia, 1, 4);
            duel.AddCard(CardLocation.Extra, magia, 1, 0, (int)CardPosition.FaceDownDefence, magia.Id);
            ai.OnMove(magia, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Extra);
        }
        ResolveSetup(bot.Hand.Single(), 0);
        ClientCard kitt = LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        ClientCard gung = bot.ExtraDeck.Single(c => c.Id == Id.GungHo);
        if (ratpier)
        {
            MainPhase rank = BullMenu(reverse, Id.Twins, Id.GungHo, Id.Merrymaker, Id.Broadbull);
            MainPhaseAction summon = ai.OnSelectIdleCmd(rank);
            Check(summon.Action == Action.SpSummon && rank.SpecialSummonableCards[summon.Index] == gung,
                "Keep Gung-Ho before Broadbull with two Ratpiers in deck");
            var pair = ai.OnSelectCard(reverse ? new[] { kitt, partner } : new[] { partner, kitt },
                2, 2, HintMsg.XyzMaterial, false);
            Check(pair.Count == 2 && pair.Contains(kitt) && pair.Contains(partner), "Use both offered monsters for Gung-Ho");
        }
        BullSummon(gung, 1, partner, kitt);
        if (scenario == "no Drident") ExtraGrave(Id.Drident);
        if (scenario == "no Zexal") ExtraGrave(Id.Zexal);
        if (scenario == "no Broadbull") ExtraGrave(Id.Broadbull);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        ResolveSecondKitt(scenario, gung, partner, kitt, ratpier);
    }

    private static void ResolveSecondKitt(string scenario, ClientCard gung, ClientCard partner, ClientCard kitt, bool ratpier)
    {
        bool reverse = scenario == "reversed";
        bool attachRockey = ratpier && partner.Id == Id.Rockey;
        bool extend = reverse || scenario == "stock" || scenario == "Crow" || scenario == "Crow Rockey"
            || scenario == "Crow Kitt" || scenario == "wrong material";
        ClientCard champion = bot.MonsterZone[3];
        ClientCard field = bot.SpellZone[5];
        ClientCard sifr = duel.Fields[1].MonsterZone[1];
        ClientCard tyrant = duel.Fields[1].MonsterZone[2];
        ClientCard ultimate = duel.Fields[1].MonsterZone[3];
        ClientCard magia = duel.Fields[1].MonsterZone[4];
        ClientCard captain = bot.Graveyard.FirstOrDefault(c => c.Id == Id.Captain);
        BeginLink(gung, Id.GungHo * 16 + 1);
        BullDetach(gung, partner);
        BullDetach(gung, kitt);
        duel.SolvingChainIndex = 1;
        ClientCard regulus = DeckCard(Id.Regulus);
        ClientCard second = DeckCard(Id.SpringKitt);
        var deckOffers = ratpier
            ? new[] { DeckCard(Id.Rockey), DeckCard(Id.Rockey), second, DeckCard(Id.Captain), regulus }
            : new[] { DeckCard(Id.Rockey), second, DeckCard(Id.Captain), regulus };
        if (attachRockey)
            deckOffers = new[] { DeckCard(Id.Brothers), DeckCard(Id.Rockey), second, DeckCard(Id.Captain), regulus };
        if (captain != null) deckOffers = new[] { DeckCard(Id.Brothers), DeckCard(Id.Rockey), second, regulus };
        if (scenario == "unoffered" || scenario == "missing Kitt") deckOffers = deckOffers.Where(c => c != second).ToArray();
        Check(BullPick(reverse, HintMsg.OperateCard, deckOffers) == (extend ? second : regulus),
            "Check the second Kitt before passing up Regulus, "
            + (attachRockey ? "Ratpier and Rockey, " : ratpier ? "Ratpier, " : "Rockey, ") + scenario);
        int[] options = reverse ? new[] { 1152, 1190 } : new[] { 1190, 1152 };
        // With both Machines still under Champion, Rockey is the sole
        // Machine for Kitt to revive. Regulus must then be summoned directly.
        bool direct = extend || champion.Overlays.Contains(Id.Brothers);
        Check(options[ai.OnSelectOption(options)] == (direct ? 1152 : 1190),
            "Choose direct Kitt or the available Regulus fallback, " + scenario);
        if (!extend) return;
        duel.AddCard(CardLocation.MonsterZone, second, 0, 4, second.Position, second.Id);
        ai.OnMove(second, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        if (magia != null)
        {
            var triggers = reverse ? new[] { champion, kitt } : new[] { kitt, champion };
            int[] descriptions = triggers.Select(c => c.Id * 16 + (c == champion ? 2 : 1)).ToArray();
            Check(ai.OnSelectChain(triggers, descriptions, new[] { false, false }, 32896) == (reverse ? 0 : 1),
                "Trigger Champion first after Gung-Ho detaches Kitt");
            BeginLink(champion, Id.Champion * 16 + 2);
            var targets = new[] { gung, champion, second, field, sifr, tyrant, ultimate, magia }
                .Concat(duel.Fields[1].GetSpells()).ToArray();
            Check(BullPick(reverse, HintMsg.Target, targets) == magia && ChainOffer(kitt, 1),
                "Target Magia and chain the detached Kitt");
            duel.CurrentChainInfo.Last().Targets.Add(magia);
        }
        else Check(ai.OnSelectEffectYn(kitt, Id.SpringKitt * 16 + 1), "Use the detached Kitt's grave effect");
        BeginLink(kitt, Id.SpringKitt * 16 + 1);
        ClientCard fraktall = bot.Graveyard.Single(c => c.Id == Id.Fraktall);
        if (scenario == "Crow") BanishWithCrow(fraktall);
        if (scenario == "Crow Rockey") BanishWithCrow(partner);
        duel.SolvingChainIndex = magia == null ? 1 : 2;
        if (scenario == "Crow")
        {
            ClientCard brothers = bot.Graveyard.Single(c => c.Id == Id.Brothers);
            Check(BullPick(reverse, HintMsg.SpSummon, brothers) == brothers && !ai.HaveSelectedCards(),
                "Revive the offered Brothers after Crow banishes Fraktall");
            return;
        }
        ClientCard revived = ratpier && (!attachRockey || scenario == "Crow Rockey") ? fraktall : partner;
        var choices = bot.Graveyard.Where(c => c.IsCode(Id.Rockey, Id.Captain, Id.Brothers, Id.Fraktall)).Reverse().ToArray();
        Check(BullPick(reverse, HintMsg.SpSummon, choices) == revived, "Revive " + revived.Name + " for Broadbull");
        bot.Graveyard.Remove(revived);
        duel.AddCard(CardLocation.MonsterZone, revived, 0, 2, (int)CardPosition.FaceUpDefence, revived.Id);
        ai.OnMove(revived, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        if (magia != null)
        {
            ai.OnChainSolved(2);
            duel.SolvingChainIndex = 1;
            int[] removal = { Id.Champion * 16 + 3, Id.Champion * 16 + 4 };
            Check(ai.OnSelectOption(removal) == 1, "Return Magia after reviving Rockey");
            duel.RemoveCard(CardLocation.MonsterZone, magia, 1, magia.Sequence);
            duel.AddCard(CardLocation.Extra, magia, 1, 0, (int)CardPosition.FaceDownDefence, magia.Id);
            ai.OnMove(magia, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Extra);
        }
        ai.OnChainSolved(1);
        FinishChain();
        if (attachRockey && revived == partner) RecoverDetachedKitt(scenario, revived, kitt);
        MainPhase menu = revived == fraktall
            ? BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Bearbrumm, Id.Bearbrumm, Id.Ferrijit, Id.Broadbull)
            : BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Broadbull);
        if (!attachRockey || revived == fraktall) OfferEffect(menu, revived, revived.Id * 16 + 1);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == bull,
            "Use the revived pair for Broadbull");
        var materials = ai.OnSelectCard(reverse ? new[] { second, revived } : new[] { revived, second },
            2, 2, HintMsg.XyzMaterial, false);
        Check(materials.Count == 2 && materials.Contains(second) && materials.Contains(revived),
            "Use the second Kitt with the revived monster before committing graveyard cards");
        BullSummon(bull, 4, revived, second);
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Tigermortar, Id.Drident);
        OfferEffect(menu, bull, Id.Broadbull * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Keep Broadbull's search before Drident");
        BeginLink(bull, Id.Broadbull * 16 + 1);
        Check(BullPick(reverse, HintMsg.RemoveXyz, revived, second) == second, "Detach the second Kitt");
        // An alternate cost can leave Kitt on Broadbull instead of Rockey.
        BullDetach(bull, scenario == "wrong material" ? revived : second);
        duel.SolvingChainIndex = 1;
        var search = new[] { DeckCard(Id.Fraktall), DeckCard(Id.Fraktall), DeckCard(Id.Ratpier), DeckCard(Id.Ratpier) };
        if (!ratpier) search = search.Concat(new[] { DeckCard(Id.Ratpier) }).ToArray();
        ClientCard found = BullPick(reverse, HintMsg.AddToHand, search);
        Check(found.Id == Id.Fraktall, "Keep Fraktall after spending the normal summon");
        duel.AddCard(CardLocation.Hand, found, 0, 0, found.Position, found.Id);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Tigermortar, Id.Drident);
        move = ai.OnSelectIdleCmd(menu);
        if (scenario == "wrong material")
        {
            Check(move.Action != Action.SpSummon || menu.SpecialSummonableCards[move.Index].Id != Id.Drident,
                "Do not promote Broadbull on a stale Rockey attachment");
            return;
        }
        ClientCard drident = bot.ExtraDeck.Single(c => c.Id == Id.Drident);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == drident
            && BullPick(reverse, HintMsg.XyzMaterial, bull) == bull, "Use Broadbull for Drident before Zexal");
        BullSummon(drident, 4, bull);
        Check(ChainOffer(drident, 1), "Use Drident while Sifr is exposed");
        BeginLink(drident, Id.Drident * 16 + 1);
        ClientCard paid = BullPick(reverse, HintMsg.RemoveXyz, revived, bull);
        BullDetach(drident, paid);
        Check(BullPick(reverse, HintMsg.Destroy, gung, champion, drident, field, sifr, tyrant, ultimate) == sifr,
            "Target Sifr on the Gung-Ho line");
        duel.CurrentChainInfo.Last().Targets.Add(sifr);
        duel.SolvingChainIndex = 1;
        duel.Fields[1].MonsterZone[sifr.Sequence] = null;
        duel.AddCard(CardLocation.Grave, sifr, 1, 0, sifr.Position, sifr.Id);
        ai.OnMove(sifr, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Tigermortar);
        if (!ratpier && paid == revived) OfferEffect(menu, revived, Id.Rockey * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Zexal,
            "Use Zexal after Sifr reaches the graveyard");
        ClientCard first = BullPick(reverse, HintMsg.XyzMaterial, gung, drident);
        ClientCard last = first == gung ? drident : gung;
        Check((first == gung || first == drident) && BullPick(reverse, HintMsg.XyzMaterial, last) == last,
            "Use Gung-Ho and Drident for Zexal");
    }

    private static void RecoverDetachedKitt(string scenario, ClientCard rockey, ClientCard kitt)
    {
        Check(ai.OnSelectEffectYn(rockey, Id.Rockey * 16), "Use Rockey recovery after the spent attachment");
        BeginLink(rockey, Id.Rockey * 16);
        ClientCard merry = bot.Graveyard.Single(c => c.Id == Id.Merrymaker);
        ClientCard lost = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        Check(BullPick(scenario == "reversed", HintMsg.AddToHand, kitt, merry, lost) == kitt,
            "Recover the detached Kitt over Merry and the lost field");
        duel.CurrentChainInfo.Last().Targets.Add(kitt);
        if (scenario == "Crow Kitt") BanishWithCrow(kitt);
        duel.SolvingChainIndex = 1;
        if (scenario != "Crow Kitt")
        {
            bot.Graveyard.Remove(kitt);
            duel.AddCard(CardLocation.Hand, kitt, 0, 0, kitt.Position, kitt.Id);
            ai.OnMove(kitt, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Hand);
        }
        ai.OnChainSolved(1);
        FinishChain();
        Check(bot.Hand.Contains(kitt) == (scenario != "Crow Kitt") && !ai.HaveSelectedCards(),
            "Keep only the Kitt actually recovered, " + scenario);
    }

    private static void TallyReturnsKitt(string scenario)
    {
        // Brothers was the normal summon, Kitt paid for the recovered field.
        // Champion's only material, Merry, paid for one Tally summon.
        Start(2, Id.Tally, Id.Brothers, Id.SpringKitt, Id.Golgonda, Id.Fraktall);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        ClientCard brothers = LeaveHand(Id.Brothers, CardLocation.Grave);
        if (scenario != "normal free")
        {
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        ResolveSetup(brothers, 1);
        if (scenario == "spent Kitt") ResolveSetup(bot.Hand.Single(c => c.Id == Id.SpringKitt), 0);
        ClientCard kitt = LeaveHand(Id.SpringKitt, CardLocation.Grave);
        ResolveSetup(LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5), 0);
        ClientCard champion = Body(Id.Champion, 3);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == champion.Id));
        if (scenario == "spent Rockey")
        {
            ClientCard old = Body(Id.Rockey, 0);
            ResolveSetup(old, 0);
            bot.MonsterZone[0] = null;
            duel.AddCard(CardLocation.Removed, old, 0, 0, old.Position, old.Id);
        }
        if (scenario == "no Gung-Ho") ExtraGrave(Id.GungHo);
        if (scenario == "Maxx C")
        {
            ClientCard tax = Make(23434538, CardLocation.Grave);
            tax.Controller = 1;
            duel.Fields[1].Graveyard.Add(tax);
            ResolveSetup(tax, 0);
        }
        if (scenario == "one zone")
            for (int i = 0; i < 3; i++) Body(Id.Ratpier, i);
        BeginLink(LeaveHand(Id.Tally, CardLocation.SpellZone), Id.Tally * 16);
        ExtraGrave(Id.Merrymaker);
        duel.SolvingChainIndex = 1;
        bool reverse = scenario == "reversed";
        var search = new[] { DeckCard(Id.Rockey), DeckCard(Id.Rockey), DeckCard(Id.SpringKitt), DeckCard(Id.Captain) };
        if (scenario == "spent Rockey") search = search.Skip(1).ToArray();
        if (reverse) Array.Reverse(search);
        ClientCard rockey = ai.OnSelectCard(search, 1, 1, HintMsg.AddToHand, false).Single();
        Check(rockey.Id == Id.Rockey, "Find Rockey with Kitt and Brothers in the graveyard");
        duel.AddCard(CardLocation.Hand, rockey, 0, 0, rockey.Position, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        var offers = scenario == "unoffered" ? new[] { kitt, brothers } : new[] { rockey, kitt, brothers };
        bool recover = scenario == "stock" || reverse;
        if (reverse) Array.Reverse(offers);
        Check(ai.OnSelectCard(offers, 1, 1, 0, false).Single() == (recover ? rockey : kitt) && !ai.HaveSelectedCards(),
            "Use Tally's one summon to recover Kitt only with a live Rockey follow-up, " + scenario);
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void TallySingleRevival()
    {
        Start(2, Id.Tally, Id.SpringKitt, Id.SpringKitt);
        ClientCard grave = LeaveHand(Id.SpringKitt, CardLocation.Grave);
        ClientCard hand = bot.Hand.Single(c => c.Id == Id.SpringKitt);
        ClientCard champion = Body(Id.Champion, 0);
        champion.RawOverlays.Add(Id.Ratpier);
        BeginLink(LeaveHand(Id.Tally, CardLocation.SpellZone), Id.Tally * 16);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 1), "Accept a one-material Tally payment");
        ClientCard material = Make(Id.Ratpier, CardLocation.Overlay);
        Check(ai.OnSelectCard(new[] { material }, 1, 1, HintMsg.RemoveXyz, false).Single() == material,
            "Pay exactly one material on the one-body line");
        champion.RawOverlays.Clear();
        material.Location = CardLocation.Grave;
        bot.Graveyard.Add(material);
        duel.SolvingChainIndex = 1;
        ClientCard search = ai.OnSelectCard(new[] { DeckCard(Id.Rockey), DeckCard(Id.Brothers) },
            1, 1, HintMsg.AddToHand, false).Single();
        duel.AddCard(CardLocation.Hand, search, 0, bot.Hand.Count, search.Position, search.Id);
        ai.OnMove(search, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 2), "Take the paid one-body revival");
        Check(ai.OnSelectCard(new[] { hand, grave, search }, 1, 1, 0, false).Single() == grave,
            "Keep the hand Springans Kitt when Tally can revive its graveyard copy");
    }

    private static void BanishWithCrow(ClientCard target)
    {
        ClientCard crow = Make(24508238, CardLocation.Grave);
        crow.Controller = 1;
        duel.Fields[1].Graveyard.Add(crow);
        BeginLink(crow, crow.Id * 16);
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.SolvingChainIndex = 2;
        bot.Graveyard.Remove(target);
        duel.AddCard(CardLocation.Removed, target, 0, bot.Banished.Count, target.Position, target.Id);
        ai.OnMove(target, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        ai.OnChainSolved(2);
    }

    private static void SpiritDragonLine(string scenario)
    {
        // Route 02 after Golgonda, the Rockey attach and Champion's search.
        // The two stock discards are Booty and Springans Kitt.
        bool held = scenario == "held";
        bool spent = scenario == "spent" || scenario == "reset";
        int discard = scenario == "grave" ? Id.SpringKitt : Id.Booty;
        Start(2, Id.Golgonda, discard, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring,
            Id.AshBlossomJoyousSpring, held || spent ? Id.SpringKitt : Id.InfiniteImpermanence);
        if (spent)
        {
            ResolveSetup(bot.Hand.Single(c => c.Id == Id.SpringKitt), 0);
            LeaveHand(Id.SpringKitt, CardLocation.Removed);
            if (scenario == "reset")
            {
                duel.Turn = 4;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        ClientCard spirit = Opponent(Id.SpiritDragon, 0, true);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        LeaveHand(discard, CardLocation.Grave);
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Merrymaker));
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Champion));
        ClientCard champion = Body(Id.Champion, 0);
        champion.RawOverlays.AddRange(new[] { Id.Merrymaker, Id.Rockey });
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        if (scenario == "one zone")
        {
            Body(Id.Fraktall, 1);
            Body(Id.Kitt, 2);
            Body(Id.Nervall, 3);
        }
        if (scenario == "no Gung-Ho") bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.GungHo));
        if (scenario == "Hammer") ResolveSetup(Make(Id.Hammer, CardLocation.SpellZone), 0);
        ClientCard tally = DeckCard(Id.Tally);
        duel.AddCard(CardLocation.Hand, tally, 0, bot.Hand.Count, tally.Position, tally.Id);
        ai.OnMove(tally, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && ai.OnSelectYesNo(Id.Tally * 16 + 1),
            "Accept Tally's optional payment under Spirit Dragon, " + scenario);
        ClientCard rockey = Make(Id.Rockey, CardLocation.Overlay);
        UpdateStats(rockey);
        ClientCard merry = Make(Id.Merrymaker, CardLocation.Overlay);
        var costs = held ? new[] { rockey, merry } : new[] { merry, rockey };
        Check(ai.OnSelectCard(costs, 1, 2, HintMsg.RemoveXyz, false).Single() == rockey,
            "Detach only Rockey and keep the Golgonda Merrymaker, " + scenario);
        champion.RawOverlays.Remove(Id.Rockey);
        duel.AddCard(CardLocation.Grave, rockey, 0, bot.Graveyard.Count, rockey.Position, rockey.Id);
        BeginLink(LeaveHand(Id.Tally, CardLocation.SpellZone), Id.Tally * 16);
        if (scenario == "Crow") BanishWithCrow(rockey);
        duel.SolvingChainIndex = 1;
        ClientCard search = ai.OnSelectCard(new[] { DeckCard(Id.Brothers), DeckCard(Id.SpringKitt), DeckCard(Id.Rockey) },
            1, 1, HintMsg.AddToHand, false).Single();
        Check(search.Id == (held ? Id.Brothers : Id.SpringKitt), "Choose the missing hand extender, " + scenario);
        duel.AddCard(CardLocation.Hand, search, 0, bot.Hand.Count, search.Position, search.Id);
        ai.OnMove(search, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        var bodies = bot.Hand.Concat(bot.Graveyard).Where(c => c.Id == Id.Rockey
            || c.Id == Id.SpringKitt || c.Id == Id.Brothers).ToList();
        if (held) bodies.Reverse();
        bool extend = scenario == "stock" || scenario == "grave" || held || scenario == "reset";
        ClientCard kitt = bot.Hand.Single(c => c.Id == Id.SpringKitt);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 2)
            && ai.OnSelectCard(bodies, 1, 1, 0, false).Single() == (extend ? rockey : kitt)
            && !ai.HaveSelectedCards(), "Use the single revival for " + (extend ? "Rockey" : "Kitt") + ", " + scenario);
        if (!extend) return;
        bot.Graveyard.Remove(rockey);
        duel.AddCard(CardLocation.MonsterZone, rockey, 0, 1, rockey.Position, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ChainOffer(champion, 2), "Use Champion's detach trigger against Spirit Dragon");
        BeginLink(champion, Id.Champion * 16 + 2);
        Check(ai.OnSelectCard(new[] { field, rockey, spirit, champion }, 1, 1, HintMsg.Target, false).Single() == spirit,
            "Keep both Springans bodies when removing Spirit Dragon");
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.MonsterZone, spirit, 1, 0);
        duel.AddCard(CardLocation.Extra, spirit, 1, 0, (int)CardPosition.FaceDownDefence, spirit.Id);
        ai.OnMove(spirit, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Extra);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        Normal(menu, Id.SpringKitt);
        OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Special Summon Kitt and keep the normal summon, " + scenario);
        BeginLink(kitt, Id.SpringKitt * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 2);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        OfferExtra(menu, bot.ExtraDeck.First(c => c.Id == Id.Merrymaker));
        OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.GungHo));
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && move.Index == 1
            && ai.OnSelectCard(new[] { kitt, rockey }, 2, 2, HintMsg.XyzMaterial, false).Distinct().Count() == 2,
            "Make Gung-Ho from the two separate summons, " + scenario);
    }

    private static void CaptainPayment(string scenario)
    {
        // Chixiao stopped Merry's send. Captain attached from hand instead.
        int spare = scenario == "Regulus" ? Id.Regulus : scenario == "spent" ? Id.SpringKitt
            : scenario == "Rockey" ? Id.Rockey : Id.Hammer;
        Start(2, Id.Golgonda, Id.Booty, Id.Captain, Id.Hammer, spare, Id.InfiniteImpermanence);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Removed);
        if (scenario == "spent")
        {
            ResolveSetup(bot.Hand.Single(c => c.Id == Id.SpringKitt), 0);
            LeaveHand(Id.SpringKitt, CardLocation.Removed);
        }
        if (scenario == "Rockey") LeaveHand(Id.Rockey, CardLocation.Grave);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        ClientCard chixiao = Opponent(Id.Chixiao, 0);
        ClientCard qixing = Opponent(Id.Qixing, 1);
        typeof(ClientCard).GetProperty("Disabled").SetValue(qixing, 1, null);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        LeaveHand(Id.Booty, CardLocation.Grave);
        if (scenario != "proper")
        {
            BeginLink(field, Id.Golgonda * 16);
            duel.SolvingChainIndex = 1;
        }
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Merrymaker));
        ClientCard merry = Body(Id.Merrymaker, 0);
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(merry);
        ai.OnSpSummoned();
        if (scenario != "proper") FinishChain();
        typeof(ClientCard).GetProperty("Disabled").SetValue(merry, 1, null);
        ClientCard captain = LeaveHand(Id.Captain, CardLocation.Overlay);
        merry.Location = CardLocation.Overlay;
        ai.OnMove(merry, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Champion));
        ClientCard champion = Body(Id.Champion, 0);
        champion.RawOverlays.AddRange(new[] { Id.Captain, Id.Merrymaker });
        captain.OwnTargets.Add(scenario == "other host" ? Make(Id.GungHo, CardLocation.MonsterZone) : champion);
        merry.OwnTargets.Add(champion);
        duel.LastSummonedCards.Clear();
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ClientCard tally = DeckCard(Id.Tally);
        duel.AddCard(CardLocation.Hand, tally, 0, bot.Hand.Count, tally.Position, tally.Id);
        ai.OnMove(tally, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        MainPhase menu = Menu();
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && ai.OnSelectYesNo(Id.Tally * 16 + 1),
            "Use Tally after the interrupted send, " + scenario);
        var costs = scenario == "stock" ? new[] { captain, merry } : new[] { merry, captain };
        var paid = ai.OnSelectCard(costs, scenario == "minimum" ? 2 : 1, 2, HintMsg.RemoveXyz, false);
        if (scenario != "stock" && scenario != "Crow")
        {
            Check(paid.Count == 2 && paid.Contains(merry) && paid.Contains(captain),
                "Keep Tally's normal two-body payment, " + scenario);
            return;
        }
        Check(paid.Count == 1 && paid[0] == captain, "Detach only Captain and reserve Merry for the opponent's turn");
        champion.RawOverlays.Remove(Id.Captain);
        captain.OwnTargets.Clear();
        duel.AddCard(CardLocation.Grave, captain, 0, bot.Graveyard.Count, captain.Position, captain.Id);
        ClientCard kitt = ReviveSpringans(scenario, captain, champion, qixing);
        if (kitt == null) return;
        duel.Turn = 3;
        OpposingMain();
        ClientCard threat = Opponent(Id.Dragite, 1);
        Check(ChainOffer(captain, 1), "Use Captain on the opponent's turn");
        BeginLink(captain, Id.Captain * 16 + 1);
        Check(ai.OnSelectCard(new[] { merry }, 1, 1, HintMsg.RemoveXyz, false).Single() == merry
            && ai.OnSelectCard(new[] { captain, champion, field, kitt, chixiao, threat }, 1, 1, HintMsg.Destroy, false).Single() == threat,
            "Pay with the reserved Merry and destroy the stronger opposing monster");
        champion.RawOverlays.Clear();
        duel.AddCard(CardLocation.Grave, merry, 0, bot.Graveyard.Count, merry.Position, merry.Id);
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.MonsterZone, threat, 1, 1);
        duel.AddCard(CardLocation.Grave, threat, 1, 0, threat.Position, threat.Id);
        ai.OnChainSolved(1);
        FinishChain();
        Check(ChainOffer(champion, 2), "Captain's payment triggers Champion again on the next turn");
        BeginLink(champion, Id.Champion * 16 + 2);
        Check(ai.OnSelectCard(new[] { field, champion, captain, kitt, chixiao }, 1, 1, HintMsg.Target, false).Single() == chixiao
            && ai.OnSelectOption(new[] { Id.Champion * 16 + 3, Id.Champion * 16 + 4 }) == 1,
            "Return the remaining Chixiao to the Extra Deck");
    }

    private static ClientCard ReviveSpringans(string scenario, ClientCard body, ClientCard champion, ClientCard target)
    {
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone);
        BeginLink(tally, Id.Tally * 16);
        if (scenario == "Crow") BanishWithCrow(body);
        duel.SolvingChainIndex = 1;
        int other = body.Id == Id.Brothers ? Id.Captain : Id.Brothers;
        ClientCard kitt = ai.OnSelectCard(new[] { DeckCard(Id.Rockey), DeckCard(Id.SpringKitt), DeckCard(other) },
            1, 1, HintMsg.AddToHand, false).Single();
        Check(kitt.Id == Id.SpringKitt, "Search Kitt for the separate hand summon");
        duel.AddCard(CardLocation.Hand, kitt, 0, bot.Hand.Count, kitt.Position, kitt.Id);
        ai.OnMove(kitt, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        var bodies = scenario == "Crow" ? new[] { kitt } : new[] { kitt, body };
        if (scenario == "reported") Array.Reverse(bodies);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 2)
            && ai.OnSelectCard(bodies, 1, 1, 0, false).Single() == (scenario == "Crow" ? kitt : body),
            "Use the single revival for " + body.Name + " unless banished, " + scenario);
        if (scenario == "Crow") return null;
        bot.Graveyard.Remove(body);
        duel.AddCard(CardLocation.MonsterZone, body, 0, 1, body.Position, body.Id);
        ai.OnMove(body, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        duel.RemoveCard(CardLocation.SpellZone, tally, 0, 0);
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
        FinishChain();
        Check(ChainOffer(champion, 2), "Trigger Champion after paying for Tally");
        BeginLink(champion, Id.Champion * 16 + 2);
        var offers = new[] { bot.SpellZone[5], body, champion }.Concat(duel.Fields[1].GetFaceupMonsters()).ToList();
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.Target, false).Single() == target,
            "Remove the strongest opposing monster while retaining both bodies");
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.MonsterZone, target, 1, target.Sequence);
        duel.AddCard(CardLocation.Extra, target, 1, 0, (int)CardPosition.FaceDownDefence, target.Id);
        ai.OnMove(target, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Extra);
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = Menu();
        Normal(menu, Id.SpringKitt);
        OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Kitt joins " + body.Name + " without spending the normal summon");
        BeginLink(kitt, Id.SpringKitt * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 2);
        ai.OnChainSolved(1);
        FinishChain();
        return kitt;
    }

    private static void GolgondaAttachment(string scenario)
    {
        // A live attachment is worth putting in the GY only when Merry needs protection.
        int spell = scenario == "early" ? Id.Watch : Id.Booty;
        Start(2, Id.Golgonda, spell, Id.Captain, Id.Rockey);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard magia = Opponent(scenario == "absent" ? 89604813 : Id.Magia, 0);
        LeaveHand(Id.Rockey, scenario == "prior" ? CardLocation.Grave : CardLocation.Removed);
        if (scenario == "spent") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(magia, 1, null);
        if (scenario == "no Champion") ExtraGrave(Id.Champion);
        if (scenario == "Macro") duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "Necrovalley") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "unavailable") LeaveHand(Id.Captain, CardLocation.Removed);
        MainPhase menu = Menu();
        OfferEffect(menu, field, Id.Golgonda * 16);
        MainPhaseAction move = scenario == "fallback" ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate, "Commit to Golgonda's ignition, " + scenario);
        if (scenario != "early") BeginLink(field, Id.Golgonda * 16);
        int expected = scenario == "early" || scenario == "fallback" ? Id.Captain : spell;
        var offers = bot.Hand.Reverse().ToArray();
        ClientCard selected = ai.OnSelectCard(offers, 1, 1, HintMsg.Discard, false).Single();
        Check(offers.Contains(selected) && selected.Id == expected && !ai.HaveSelectedCards(),
            "Choose " + NamedCard.Get(expected).Name + " as the offered discard, " + scenario);
    }

    private static void KeepTallyAgainstMagia(string scenario)
    {
        // Watch replaced the negated field. After paying Brothers we can
        // still use Tally if Champion is stopped, or search Regulus instead.
        Start(2, Id.Golgonda, Id.Tally, Id.Fraktall, Id.Watch, Id.Brothers, Id.InfiniteImpermanence);
        ClientCard magia = Opponent(Id.Magia, 0);
        Opponent(Id.Sifr, 1);
        Opponent(Id.Tyrant, 2);
        Opponent(89604813, 3, true);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        LeaveHand(Id.Golgonda, CardLocation.Grave);
        LeaveHand(Id.Watch, CardLocation.Grave);
        ClientCard field = DeckCard(Id.Golgonda);
        duel.AddCard(CardLocation.SpellZone, field, 0, 5, (int)CardPosition.FaceUpAttack, field.Id);
        if (scenario == "spent" || scenario == "reset")
            ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
        if (scenario == "reset")
        {
            ai.OnPlayerHint(1, (int)PlayerHintType.DescRemove, Id.Magia * 16 + 3);
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(magia, 1, null);
        MainPhase menu = Menu();
        Normal(menu, Id.Brothers);
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        OfferEffect(menu, field, Id.Golgonda * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field,
            "Commit to the payable replacement field with Tally in hand, " + scenario);
        if (scenario != "early") BeginLink(field, Id.Golgonda * 16);
        var offers = bot.Hand.Where(c => scenario != "unoffered" || c.Id == Id.Tally).ToList();
        if (scenario == "reversed") offers.Reverse();
        bool keep = scenario != "spent" && scenario != "unoffered" && scenario != "disabled";
        ClientCard selected = ai.OnSelectCard(offers, 1, 1, HintMsg.Discard, false).Single();
        Check(offers.Contains(selected) && selected.Id == (keep ? Id.Brothers : Id.Tally) && !ai.HaveSelectedCards(),
            (keep ? "Keep Tally and pay Brothers for the Magia attachment" : "Keep the original Tally payment") + ", " + scenario);
        if (!keep) return;
        LeaveHand(Id.Brothers, CardLocation.Grave);
        if (scenario == "early") BeginLink(field, Id.Golgonda * 16);
        if (scenario == "interrupted")
        {
            duel.NegatedChainIndexList.Add(1);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.HasInHand(Id.Tally) && bot.HasInGraveyard(Id.Brothers) && !ai.HaveSelectedCards(),
                "Keep the paid cost and no stale selection after interruption");
            return;
        }
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectCard(bot.ExtraDeck.Where(c => c.Id == Id.Merrymaker || c.Id == Id.GungHo).ToList(),
            1, 1, HintMsg.SpSummon, false).Single().Id == Id.Merrymaker, "Keep Gung-Ho for Brothers and Kitt");
    }

    private static void MagiaWindow(string scenario, int material = Id.Captain)
    {
        const int magiaId = 12381100, monsterHint = magiaId * 16 + 3;
        bool discard = scenario == "discard";
        int spare = discard || material != Id.Captain && scenario == "reported" ? Id.Watch : Id.Barrage;
        int offset = material == Id.Captain ? 0 : 1;
        Start(2, Id.Golgonda, Id.Booty, Id.Fraktall, spare, material, Id.InfiniteImpermanence);
        ClientCard magia = Opponent(magiaId, 0);
        Opponent(89604813, 1); // Blue-Eyes Ultimate Spirit Dragon
        Opponent(26268488, 2); // Stardust Sifr Divine Dragon
        duel.AddCard(CardLocation.Removed, 21123811, 1, 0, (int)CardPosition.FaceUpAttack);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Grave);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        LeaveHand(spare, CardLocation.Grave);
        // Magia negated the first field spell. Its monster response has a separate player hint.
        ClientCard first = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        BeginLink(first);
        BeginLink(magia, magiaId * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        duel.RemoveCard(CardLocation.SpellZone, first, 0, 5);
        duel.AddCard(CardLocation.Grave, first, 0, bot.Graveyard.Count, first.Position, first.Id);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        if (scenario == "spent" || scenario == "reset" || scenario == "our hint")
            ai.OnPlayerHint(scenario == "our hint" ? 0 : 1, (int)PlayerHintType.DescAdd, monsterHint);
        if (scenario == "reset")
        {
            ai.OnPlayerHint(1, (int)PlayerHintType.DescRemove, monsterHint);
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(magia, 1, null);
        if (scenario == "no Champion") ExtraGrave(Id.Champion);
        if (scenario == "Necrovalley") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (!discard) LeaveHand(Id.Booty, CardLocation.Grave);
        ClientCard field = DeckCard(Id.Golgonda);
        duel.AddCard(CardLocation.SpellZone, field, 0, 5, (int)CardPosition.FaceUpAttack, field.Id);
        if (discard)
        {
            // Watch replaced the negated Golgonda. Booty and the monster are both legal costs.
            MainPhase opening = Menu();
            if (material != Id.Captain)
            {
                Normal(opening, material);
                opening.MonsterSetableCards.Add(opening.SummonableCards.Single());
            }
            ClientCard booty = bot.Hand.Single(c => c.Id == Id.Booty);
            opening.SpellSetableCards.Add(booty);
            OfferHandEffect(opening, Id.Booty);
            OfferEffect(opening, field, Id.Golgonda * 16);
            MainPhaseAction use = ai.OnSelectIdleCmd(opening);
            Check(use.Action == Action.Activate && opening.ActivableCards[use.Index] == field,
                "Use the replacement field before spending Booty or normal summoning");
            BeginLink(field, Id.Golgonda * 16);
            var costs = material == Id.Brothers ? bot.Hand.Reverse().ToArray() : bot.Hand.ToArray();
            Check(ai.OnSelectCard(costs, 1, 1, HintMsg.Discard, false).Single() == bot.Hand.Single(c => c.Id == material)
                && !ai.HaveSelectedCards(), "Keep Booty and discard " + NamedCard.Get(material).Name + " against Magia");
        }
        ClientCard body = LeaveHand(material, scenario == "banished" ? CardLocation.Removed : CardLocation.Grave);
        if (scenario == "spent attach") ResolveSetup(body, offset);
        if (scenario == "other effect") ResolveSetup(body, 0);
        if (scenario != "proper")
        {
            if (!discard) BeginLink(field, Id.Golgonda * 16);
            duel.SolvingChainIndex = 1;
        }
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Merrymaker));
        ClientCard merry = Body(Id.Merrymaker, 0);
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(merry);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        if (scenario != "proper")
        {
            ai.OnChainSolved(1);
            FinishChain();
        }
        bool skip = discard || scenario == "Veiler" || scenario == "negated" || scenario == "reported" || scenario == "attach"
            || scenario == "reset" || scenario == "our hint" || scenario == "other effect";
        bool mill = scenario == "attach" ? ChainOffer(merry, 0)
            : ai.OnSelectEffectYn(merry, scenario == "Veiler" ? -1 : Id.Merrymaker * 16);
        Check(mill != skip && !ai.HaveSelectedCards(), (skip ? "Preserve Merry against Magia" : "Take Merry's send")
            + ", " + body.Name + ", " + scenario);
        if (!skip || scenario == "reset" || scenario == "our hint" || scenario == "other effect") return;
        MainPhase menu = Menu();
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        OfferExtra(menu, champion);
        OfferEffect(menu, body, material * 16 + offset);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Try " + body.Name + " from the GY before ranking up");
        BeginLink(body, material * 16 + offset);
        Check(ai.OnSelectCard(new[] { merry }, 1, 1, HintMsg.Target, false).Single() == merry, "Offer the attachment to Merry");
        if (scenario == "attach")
        {
            bot.Graveyard.Remove(body);
            body.Location = CardLocation.Overlay;
            merry.RawOverlays.Add(material);
        }
        else
        {
            ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, monsterHint);
            BeginLink(magia, magiaId * 16 + 1);
            duel.SolvingChainIndex = 2;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
        }
        // An activation negated by Magia can end the chain without a
        // separate solved message for the original attachment.
        if (scenario == "attach" || scenario == "reported")
        {
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
        }
        FinishChain();
        menu = Menu();
        OfferExtra(menu, champion);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon
            && ai.OnSelectCard(new[] { merry }, 1, 1, HintMsg.XyzMaterial, false).Single() == merry,
            "Rank up the surviving Merry, " + scenario);
        ai.CleanSelectMaterials();
        merry.Location = CardLocation.Overlay;
        ai.OnMove(merry, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
        bot.ExtraDeck.Remove(champion);
        duel.AddCard(CardLocation.MonsterZone, champion, 0, 0, (int)CardPosition.FaceUpAttack, champion.Id);
        if (scenario == "attach") champion.RawOverlays.Add(material);
        champion.RawOverlays.Add(Id.Merrymaker);
        merry.OwnTargets.Add(champion);
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        menu = Menu();
        OfferEffect(menu, champion, Id.Champion * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Champion's search, " + scenario);
        BeginLink(champion, Id.Champion * 16 + 1);
        if (scenario == "Veiler")
        {
            ClientCard veiler = Make(97268402, CardLocation.Hand);
            veiler.Controller = 1;
            BeginLink(veiler);
            duel.AddCard(CardLocation.Grave, veiler, 1, 0, veiler.Position, veiler.Id);
            duel.CurrentChainInfo.Last().Targets.Add(champion);
            duel.SolvingChainIndex = 2;
            typeof(ClientCard).GetProperty("Disabled").SetValue(champion, 1, null);
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(ai.OnSelectIdleCmd(Menu()).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
                "Do not retain a search choice after Veiler stops Champion");
            return;
        }
        duel.SolvingChainIndex = 1;
        ClientCard tally = ai.OnSelectCard(new[] { DeckCard(Id.Regulus), DeckCard(Id.Tally), DeckCard(Id.SpringKitt) },
            1, 1, HintMsg.AddToHand, false).Single();
        Check(tally.Id == Id.Tally, "Find Tally after Magia's response");
        duel.AddCard(CardLocation.Hand, tally, 0, bot.Hand.Count, tally.Position, tally.Id);
        ai.OnMove(tally, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        if (scenario == "attach") return;
        menu = Menu();
        OfferHandEffect(menu, Id.Tally, Id.Tally * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate && ai.OnSelectYesNo(Id.Tally * 16 + 1)
            && ai.OnSelectCard(new[] { merry }, 1, 1, HintMsg.RemoveXyz, false).Single() == merry,
            "Pay Tally with the lone Merry after Magia stopped the attachment");
        champion.RawOverlays.Clear();
        duel.AddCard(CardLocation.Grave, merry, 0, bot.Graveyard.Count, merry.Position, merry.Id);
        ClientCard kitt = ReviveSpringans(scenario, body, champion, magia);
        if (discard) Check(bot.HasInHand(Id.Booty), "Retain Booty through the interrupted attachment and both summons");
        if (material == Id.Captain) return;
        menu = Menu();
        OfferExtra(menu, bot.ExtraDeck.First(c => c.Id == Id.Merrymaker));
        OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.GungHo));
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && move.Index == 1
            && ai.OnSelectCard(new[] { kitt, body }, 2, 2, HintMsg.XyzMaterial, false).Distinct().Count() == 2,
            "Use Kitt and the revived " + body.Name + " for Gung-Ho after Magia");
    }

    private static void SummonFromField(ClientCard host)
    {
        bot.ExtraDeck.Remove(host);
        duel.AddCard(CardLocation.MonsterZone, host, 0, 3, (int)CardPosition.FaceUpDefence, host.Id);
        ai.OnMove(host, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(host);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static bool HandTallyWindow(ClientCard tally, int timing)
    {
        return ai.OnSelectChain(new[] { tally }, new[] { Id.Tally * 16 }, new[] { false }, timing) == 0;
    }

    private static void HammerBeforeBooty(string scenario)
    {
        bool reverse = scenario == "reversed";
        LoseFirstGolgonda(scenario, Id.Hammer, Id.Tally, scenario != "protected");
        ClientCard tally = bot.Hand.Single(c => c.Id == Id.Tally);
        ClientCard first = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        MainPhase menu = FraktallOpeningMenu(false, tallySpent: scenario == "no Tally offer");
        if (scenario == "normal used")
        {
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
            ResolveSetup(duel.Fields[1].MonsterZone[3], 1);
            ClientCard sifr = duel.Fields[1].MonsterZone[1];
            BeginLink(sifr, Id.Sifr * 16);
            duel.CurrentChainInfo.Last().Targets.Add(sifr);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
        }
        bool ordinary = scenario == "protected" || scenario == "live Ultimate" || scenario == "spent"
            || scenario == "no set" || scenario == "one Kitt" || scenario == "no Tally offer"
            || scenario == "normal used" || scenario == "unknown response" || scenario == "reset";
        MainPhaseAction move = reverse || ordinary ? WithoutPlanner(menu) : ai.OnSelectIdleCmd(menu);
        bool set = move.Action == Action.SetSpell && menu.SpellSetableCards[move.Index].Id == Id.Hammer;
        Check(set == !ordinary && !ai.HaveSelectedCards(), "Set Hammer while Tally can supply Brothers, " + scenario);
        if (ordinary) return;

        ClientCard hammer = LeaveHand(Id.Hammer, CardLocation.SpellZone);
        hammer.Position = (int)CardPosition.FaceDownDefence;
        Check(!HandTallyWindow(tally, 1024), "Hold Tally after setting Hammer");
        ClientCard majesty = duel.Fields[1].SpellZone[4];
        majesty.SetId(Id.Majesty);
        majesty.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(majesty, Id.Majesty * 16);
        Check(!HandTallyWindow(tally, 0), "Hold Tally while Majesty is pending");
        duel.SolvingChainIndex = 1;
        duel.RemoveCard(CardLocation.SpellZone, hammer, 0, hammer.Sequence);
        CardLocation destination = scenario == "banished" ? CardLocation.Removed : CardLocation.Grave;
        duel.AddCard(destination, hammer, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack, hammer.Id);
        ai.OnMove(hammer, 0, (int)CardLocation.SpellZone, 0, (int)destination);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, majesty, 1, majesty.Sequence);
        duel.AddCard(CardLocation.Grave, majesty, 1, 0, majesty.Position, majesty.Id);
        Check(!HandTallyWindow(tally, 8945664), "Hold Tally after Majesty resolves");
        menu = FraktallOpeningMenu(reverse);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Booty,
            "Place Booty after Majesty removes Hammer");
        ClientCard field = RestoreWithBooty(first, scenario, tally);
        if (scenario == "no field") return;
        if (scenario == "field spent") ResolveSetup(field, 0);
        var remaining = deck.Cards.ToList();
        foreach (int id in new[] { Id.Golgonda, Id.Booty, Id.Fraktall, Id.Hammer, Id.Tally, Id.InfiniteImpermanence })
            remaining.Remove(remaining.First(c => c.Id == id));
        if (field != first) remaining.Remove(remaining.First(c => c.Id == Id.Golgonda));
        if (scenario == "no reserve") remaining.RemoveAll(c => c.Id == Id.Tally);
        bot.SetInitialDeck(remaining);
        bool hold = scenario == "banished" || scenario == "field spent" || scenario == "wrong timing";
        Check(HandTallyWindow(tally, scenario == "wrong timing" ? 0 : 0x8000) == !hold && !ai.HaveSelectedCards(),
            "Use hand Tally at chain end only with the restored field ready, " + scenario);
        if (hold) return;
        LeaveHand(Id.Tally, CardLocation.SpellZone);
        if (scenario == "Ash Tally")
        {
            NegateWithAsh(tally, Id.Tally * 16);
            duel.RemoveCard(CardLocation.SpellZone, tally, 0, tally.Sequence);
            duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
            Check(bot.Hand.Count == 0 && bot.HasInGraveyard(Id.Booty) && bot.GetFieldSpellCard() == field
                && !ai.HaveSelectedCards() && ai.OnSelectIdleCmd(Menu()).Action == Action.ToEndPhase,
                "Stop without a discard after Ash negates the zero-material search");
            return;
        }

        // Without any Xyz materials Tally goes straight to the search.
        BeginLink(tally, Id.Tally * 16);
        if (scenario == "lost field")
        {
            duel.RemoveCard(CardLocation.SpellZone, field, 0, 5);
            duel.AddCard(CardLocation.Grave, field, 0, bot.Graveyard.Count, field.Position, field.Id);
            ai.OnMove(field, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        }
        duel.SolvingChainIndex = 1;
        var pool = new[] { Id.Brothers, Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt, Id.Captain }
            .Select(DeckCard).ToList();
        if (scenario == "missing Brothers") pool.RemoveAll(c => c.Id == Id.Brothers);
        ClientCard brothers = BullPick(reverse, HintMsg.AddToHand, pool.ToArray());
        bool keepKitt = scenario == "no reserve" || scenario == "missing Brothers" || scenario == "lost field";
        Check(brothers.Id == (keepKitt ? Id.SpringKitt : Id.Brothers) && !ai.HaveSelectedCards(),
            "Search Brothers over Kitt only with a spare Tally in the deck, " + scenario);
        if (keepKitt) return;
        remaining.RemoveAll(c => c.Id == Id.Brothers);
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, brothers, 0, 0, brothers.Position, brothers.Id);
        ai.OnMove(brothers, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, tally, 0, tally.Sequence);
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
        menu = FraktallOpeningMenu(reverse);
        OfferEffect(menu, field, Id.Golgonda * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == field,
            "Keep the normal summon for Rockey after finding Brothers");
        BeginLink(field, Id.Golgonda * 16);
        Check(BullPick(reverse, HintMsg.Discard, brothers) == brothers, "Pay the offered Brothers");
        LeaveHand(Id.Brothers, CardLocation.Grave);
        if (scenario == "interrupted")
        {
            duel.NegatedChainIndexList.Add(1);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
            Check(bot.Hand.Count == 0 && bot.HasInGraveyard(Id.Brothers) && bot.HasInGraveyard(Id.Tally)
                && !ai.HaveSelectedCards() && ai.OnSelectIdleCmd(Menu()).Action == Action.ToEndPhase,
                "Keep Brothers spent when Golgonda is stopped after the discard");
            return;
        }
        duel.SolvingChainIndex = 1;
        ClientCard host = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Merrymaker, Id.GungHo)).ToArray());
        Check(host.Id == Id.Merrymaker, "Keep Gung-Ho for the Watch pair after paying Brothers");
        SummonFromField(host);
        WatchAfterAttachment(scenario, host, brothers, first, null);
    }

    private static void TallyBeforeBooty(string scenario)
    {
        bool reverse = scenario == "reversed";
        LoseFirstGolgonda(scenario, Id.Tally, Id.Tally, scenario != "protected");
        MainPhase menu = FraktallOpeningMenu(false);
        MainPhaseAction move = scenario == "stock" ? ai.OnSelectIdleCmd(menu) : WithoutPlanner(menu);
        bool ordinary = scenario == "protected" || scenario == "live Ultimate" || scenario == "spent"
            || scenario == "no set" || scenario == "one Kitt";
        bool activate = move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Tally;
        Check(activate == !ordinary && !ai.HaveSelectedCards(), "Search with the spare Tally before Booty, " + scenario);
        if (ordinary) return;
        ClientCard tally = menu.ActivableCards[move.Index];
        bot.Hand.Remove(tally);
        duel.AddCard(CardLocation.SpellZone, tally, 0, 0, (int)CardPosition.FaceUpAttack, tally.Id);
        ai.OnMove(tally, 0, (int)CardLocation.Hand, 0, (int)CardLocation.SpellZone);
        if (scenario == "Ash")
        {
            NegateWithAsh(tally, Id.Tally * 16);
            Check(!bot.HasInHand(Id.Rockey) && bot.HasInHand(Id.Tally) && !ai.HaveSelectedCards(),
                "Keep the other Tally without a pending Rockey after Ash");
            return;
        }

        // Majesty destroys Tally before the search resolves.
        BeginLink(tally, Id.Tally * 16);
        ClientCard majesty = duel.Fields[1].SpellZone[0];
        majesty.SetId(Id.Majesty);
        majesty.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(majesty, Id.Majesty * 16);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.SpellZone, tally, 0, 0);
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
        ai.OnMove(tally, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        var pool = new[] { Id.Brothers, Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt, Id.Captain }
            .Select(DeckCard).ToList();
        if (scenario == "missing Rockey") pool.RemoveAll(c => c.Id == Id.Rockey);
        if (reverse) pool.Reverse();
        ClientCard rockey = ai.OnSelectCard(pool, 1, 1, HintMsg.AddToHand, false).Single();
        Check(pool.Remove(rockey) && rockey.Id == (scenario == "missing Rockey" ? Id.SpringKitt : Id.Rockey),
            "Resolve the destroyed Tally using offered cards, " + scenario);
        if (scenario == "missing Rockey") return;
        duel.AddCard(CardLocation.Hand, rockey, 0, bot.Hand.Count, rockey.Position, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, majesty, 1, 0);
        duel.AddCard(CardLocation.Grave, majesty, 1, 0, majesty.Position, majesty.Id);

        menu = FraktallOpeningMenu(false, tallySpent: true);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == rockey, "Normal Rockey before Booty");
        LeaveHand(Id.Rockey, CardLocation.MonsterZone, 2);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        Check(ai.OnSelectEffectYn(rockey, Id.Rockey * 16), "Try to recover Golgonda");
        BeginLink(rockey, Id.Rockey * 16);
        ClientCard first = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        Check(BullPick(reverse, HintMsg.AddToHand, first) == first, "Target the lost field");
        duel.CurrentChainInfo.Last().Targets.Add(first);
        if (scenario != "missing hint") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
        BeginLink(duel.Fields[1].MonsterZone[4], Id.Magia * 16 + 1);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 2;
        duel.RemoveCard(CardLocation.MonsterZone, rockey, 0, 2);
        duel.AddCard(CardLocation.Grave, rockey, 0, bot.Graveyard.Count, rockey.Position, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(2);
        FinishChain();

        menu = FraktallOpeningMenu(false, tallySpent: true);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index].Id == Id.Booty,
            "Place Booty after Magia destroys Rockey");
        ClientCard field = RestoreWithBooty(first, scenario);
        menu = FraktallOpeningMenu(false, tallySpent: true);
        OfferEffect(menu, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Activate Golgonda with one Tally left");
        BeginLink(field, Id.Golgonda * 16);
        ClientCard spare = bot.Hand.Single();
        Check(spare.Id == Id.Tally && BullPick(reverse, HintMsg.Discard, spare) == spare, "Discard the spare Tally");
        LeaveHand(Id.Tally, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard merry = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Merrymaker, Id.GungHo)).ToArray());
        Check(merry.Id == Id.Merrymaker, "Use Merry after Magia stops Rockey");
        SummonFromField(merry);
        Check(ai.OnSelectEffectYn(merry, Id.Merrymaker * 16), "Use Merry to send a monster");
        BeginLink(merry, Id.Merrymaker * 16);
        duel.SolvingChainIndex = 1;
        if (scenario == "missing Brothers") pool.RemoveAll(c => c.Id == Id.Brothers);
        ClientCard brothers = ai.OnSelectCard(pool, 1, 1, HintMsg.ToGrave, false).Single();
        bool fallback = scenario == "missing Brothers" || scenario == "missing hint";
        Check(pool.Contains(brothers) && brothers.Id == (fallback ? Id.Rockey : Id.Brothers),
            "Send Brothers only with a live Rockey revival, " + scenario);
        if (fallback) return;
        duel.AddCard(CardLocation.Grave, brothers, 0, bot.Graveyard.Count, brothers.Position, brothers.Id);
        ai.OnMove(brothers, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        ReviveTallyRockey(scenario, merry, brothers, rockey);
    }

    private static void ReviveTallyRockey(string scenario, ClientCard merry, ClientCard brothers, ClientCard rockey)
    {
        bool reverse = scenario == "reversed";
        Check(ai.OnSelectEffectYn(brothers, Id.Brothers * 16), "Trigger Brothers while Merry remains on the field");
        BeginLink(brothers, Id.Brothers * 16);
        Check(BullPick(reverse, HintMsg.SpSummon, rockey) == rockey, "Revive the Rockey stopped by Magia");
        duel.CurrentChainInfo.Last().Targets.Add(rockey);
        if (scenario == "Crow") BanishWithCrow(rockey);
        duel.SolvingChainIndex = 1;
        if (scenario == "Crow")
        {
            ai.OnChainSolved(1);
            FinishChain();
            Check(!bot.HasInMonstersZone(Id.Rockey) && !ai.HaveSelectedCards(), "No revived Rockey after Crow");
            return;
        }
        bot.Graveyard.Remove(rockey);
        duel.AddCard(CardLocation.MonsterZone, rockey, 0, 2, (int)CardPosition.FaceUpDefence, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = BullMenu(reverse, Id.Twins, Id.Champion);
        if (reverse) OfferEffect(menu, rockey, Id.Rockey * 16 + 1);
        OfferEffect(menu, brothers, Id.Brothers * 16 + 1);
        if (!reverse) OfferEffect(menu, rockey, Id.Rockey * 16 + 1);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == brothers,
            "Attach Brothers and keep Rockey as a Level 4");
        BeginLink(brothers, Id.Brothers * 16 + 1);
        Check(BullPick(reverse, HintMsg.Target, merry) == merry, "Attach to Merry before ranking");
        duel.SolvingChainIndex = 1;
        bot.Graveyard.Remove(brothers);
        brothers.Location = CardLocation.Overlay;
        merry.RawOverlays.Add(Id.Brothers);
        ai.OnMove(brothers, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Overlay);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Champion);
        OfferEffect(menu, rockey, Id.Rockey * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == champion
            && BullPick(reverse, HintMsg.XyzMaterial, merry) == merry, "Rank Merry with Brothers underneath");
        BullSummon(champion, 3, merry);
        menu = Menu();
        OfferEffect(menu, champion, Id.Champion * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use Champion with two materials");
        BeginLink(champion, Id.Champion * 16 + 1);
        duel.SolvingChainIndex = 1;
        var choices = new[] { Id.Watch, Id.Watch, Id.Watch, Id.Booty, Id.Booty, Id.Rockey, Id.SpringKitt,
            Id.SpringKitt, Id.Captain, Id.Regulus }.Select(DeckCard).ToArray();
        ClientCard kitt = BullPick(reverse, HintMsg.AddToHand, choices);
        Check(kitt.Id == Id.SpringKitt && !ai.HaveSelectedCards(), "Find Kitt over Regulus for the revived Rockey");
        duel.AddCard(CardLocation.Hand, kitt, 0, 0, kitt.Position, kitt.Id);
        ai.OnMove(kitt, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Pair Kitt from hand with Rockey");
        BeginLink(kitt, Id.SpringKitt * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        ai.OnChainSolved(1);
        FinishChain();
        RankRecoveredPair(scenario, rockey, kitt);
    }

    private static void WatchAfterRatpier(string scenario)
    {
        bool reverse = scenario == "reversed";
        LoseFirstGolgonda(scenario, Id.Ratpier, Id.Captain, scenario != "protected");
        ClientCard first = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        ClientCard rat = LeaveHand(Id.Ratpier, CardLocation.Grave);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        ClientCard field = RestoreWithBooty(first, scenario);
        BeginLink(field, Id.Golgonda * 16);
        ClientCard captain = LeaveHand(Id.Captain, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard host = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Merrymaker, Id.GungHo)).ToArray());
        Check(host.Id == Id.GungHo, "Keep Gung-Ho when Ratpier spent the normal summon");
        SummonFromField(host);
        BeginLink(captain, Id.Captain * 16);
        duel.CurrentChainInfo.Last().Targets.Add(host);
        if (scenario != "missing hint") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
        BeginLink(duel.Fields[1].MonsterZone[4], Id.Magia * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        FinishChain();
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, 3, host);

        var remaining = deck.Cards.ToList();
        foreach (int id in new[] { Id.Golgonda, Id.Booty, Id.Fraktall, Id.Ratpier, Id.Captain, Id.InfiniteImpermanence })
            remaining.Remove(remaining.First(c => c.Id == id));
        if (field != first) remaining.Remove(remaining.First(c => c.Id == Id.Golgonda));
        if (scenario == "one Kitt") remaining.Remove(remaining.First(c => c.Id == Id.SpringKitt));
        if (scenario == "one Ratpier") remaining.Remove(remaining.First(c => c.Id == Id.Ratpier));
        bot.SetInitialDeck(remaining);
        if (scenario == "no Tiger") ExtraGrave(Id.Tigermortar);
        if (scenario == "no Ferrijit") ExtraGrave(Id.Ferrijit);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        MainPhase menu = Menu();
        OfferEffect(menu, champion, Id.Champion * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Search with Champion after Captain failed");
        BeginLink(champion, Id.Champion * 16 + 1);
        duel.SolvingChainIndex = 1;
        var choices = new[] { Id.Watch, Id.Watch, Id.Watch, Id.Tally, Id.Tally, Id.Booty, Id.Booty, Id.Brothers,
            Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt, Id.Regulus }.Select(DeckCard).ToList();
        if (scenario == "one Kitt") choices.Remove(choices.First(c => c.Id == Id.SpringKitt));
        ClientCard watch = BullPick(reverse, HintMsg.AddToHand, choices.ToArray());
        bool extend = reverse || scenario == "stock" || scenario == "Ash" || scenario == "Crow" || scenario == "missing Ratpier";
        Check(watch.Id == (extend ? Id.Watch : Id.Tally) && !ai.HaveSelectedCards(),
            "Choose Watch with Gung-Ho under Champion and two Ratpiers left, " + scenario);
        if (!extend) return;
        remaining.Remove(remaining.First(c => c.Id == Id.Watch));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, watch, 0, 0, watch.Position, watch.Id);
        ai.OnMove(watch, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();

        menu = FraktallOpeningMenu(reverse);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Activate Watch after the normal summon");
        LeaveHand(Id.Watch, CardLocation.SpellZone);
        if (scenario == "Ash")
        {
            NegateWithAsh(watch, 0);
            Check(bot.Hand.Count == 0 && !ai.HaveSelectedCards(), "No reserved Kitt after Ash stops Watch");
            return;
        }
        BeginLink(watch);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Use both parts of Watch with Golgonda");
        var bodies = new[] { Id.Brothers, Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt }.Select(DeckCard).ToList();
        if (reverse) bodies.Reverse();
        ClientCard kitt = ai.OnSelectCard(bodies, 1, 1, HintMsg.AddToHand, false).Single();
        Check(bodies.Remove(kitt) && kitt.Id == Id.SpringKitt, "Take one Kitt for the field");
        remaining.Remove(remaining.First(c => c.Id == Id.SpringKitt));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, kitt, 0, 0, kitt.Position, kitt.Id);
        ai.OnMove(kitt, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ClientCard sent = ai.OnSelectCard(bodies, 1, 1, HintMsg.ToGrave, false).Single();
        Check(bodies.Contains(sent) && sent.Id == Id.SpringKitt, "Send the other Kitt for Fraktall");
        remaining.Remove(remaining.First(c => c.Id == Id.SpringKitt));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, 0);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
        Check(ai.OnSelectEffectYn(sent, Id.SpringKitt * 16 + 1), "Use Kitt from the grave before the hand copy");
        BeginLink(sent, Id.SpringKitt * 16 + 1);
        ClientCard fraktall = bot.Graveyard.Single(c => c.Id == Id.Fraktall);
        if (scenario == "Crow") BanishWithCrow(fraktall);
        duel.SolvingChainIndex = 1;
        if (scenario == "Crow")
        {
            Check(BullPick(reverse, HintMsg.SpSummon, captain) == captain && !ai.HaveSelectedCards(),
                "Use the remaining Captain if Crow banishes Fraktall");
            return;
        }
        Check(BullPick(reverse, HintMsg.SpSummon, captain, fraktall) == fraktall, "Revive Fraktall over Captain");
        bot.Graveyard.Remove(fraktall);
        duel.AddCard(CardLocation.MonsterZone, fraktall, 0, 1, (int)CardPosition.FaceUpDefence, fraktall.Id);
        ai.OnMove(fraktall, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        FerrijitBeforeKitt(scenario, fraktall, sent, rat, kitt, remaining);
    }

    private static void FerrijitBeforeKitt(string scenario, ClientCard fraktall, ClientCard sent,
        ClientCard rat, ClientCard kitt, List<NamedCard> remaining)
    {
        bool reverse = scenario == "reversed";
        MainPhase menu = Menu();
        if (!reverse) OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        OfferEffect(menu, fraktall, Id.Fraktall * 16 + 1);
        if (reverse) OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == fraktall,
            "Use the revived Fraktall before the hand Kitt");
        BeginLink(fraktall, Id.Fraktall * 16 + 1);
        Check(BullPick(reverse, HintMsg.Remove, sent, rat) == sent && BullPick(reverse, HintMsg.Remove, rat) == rat,
            "Banish the spent Kitt and the first Ratpier");
        foreach (ClientCard cost in new[] { sent, rat })
        {
            bot.Graveyard.Remove(cost);
            duel.AddCard(CardLocation.Removed, cost, 0, bot.Banished.Count, cost.Position, cost.Id);
            ai.OnMove(cost, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        duel.SolvingChainIndex = 1;
        ClientCard link = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Ferrijit, Id.Bearbrumm)).ToArray());
        Check(link.Id == Id.Ferrijit, "Summon Ferrijit over either Bearbrumm");
        bot.ExtraDeck.Remove(link);
        duel.AddCard(CardLocation.MonsterZone, link, 0, 5, (int)CardPosition.FaceUpAttack, link.Id);
        ai.OnMove(link, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Elf, Id.Bearbrumm, Id.Bearbrumm);
        if (reverse) OfferEffect(menu, link, Id.Ferrijit * 16);
        OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        if (!reverse) OfferEffect(menu, link, Id.Ferrijit * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == kitt,
            "Save Ferrijit's hand summon for Ratpier");
        BeginLink(kitt, Id.SpringKitt * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        ai.OnChainSolved(1);
        FinishChain();

        menu = BullMenu(reverse, Id.Twins, Id.Merrymaker, Id.Merrymaker, Id.Elf, Id.Shuraig, Id.Shuraig,
            Id.Bearbrumm, Id.Bearbrumm, Id.Broadbull);
        move = ai.OnSelectIdleCmd(menu);
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == bull,
            "Rank the two Level 4s before using Ferrijit");
        var pair = ai.OnSelectCard(reverse ? new[] { kitt, fraktall } : new[] { fraktall, kitt },
            2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(fraktall) && pair.Contains(kitt), "Use Fraktall and Kitt for Broadbull");
        BullSummon(bull, 1, fraktall, kitt);
        menu = BullMenu(reverse, Id.Elf, Id.Tigermortar, Id.Drident);
        OfferEffect(menu, bull, Id.Broadbull * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Search before changing Broadbull's rank");
        BeginLink(bull, Id.Broadbull * 16 + 1);
        Check(BullPick(reverse, HintMsg.RemoveXyz, fraktall, kitt) == kitt, "Leave Fraktall under Broadbull");
        BullDetach(bull, kitt);
        duel.SolvingChainIndex = 1;
        var pool = new[] { Id.Fraktall, Id.Fraktall, Id.Ratpier, Id.Ratpier }.Select(DeckCard).ToList();
        if (scenario == "missing Ratpier") pool.RemoveAll(c => c.Id == Id.Ratpier);
        ClientCard found = BullPick(reverse, HintMsg.AddToHand, pool.ToArray());
        Check(found.Id == (scenario == "missing Ratpier" ? Id.Fraktall : Id.Ratpier) && !ai.HaveSelectedCards(),
            "Choose Ratpier only from Broadbull's search offers, " + scenario);
        if (scenario == "missing Ratpier") return;
        remaining.Remove(remaining.First(c => c.Id == Id.Ratpier));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, found, 0, 0, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        TigerAfterFerrijit(reverse, bull, fraktall, link, found, remaining);
    }

    private static void TigerAfterFerrijit(bool reverse, ClientCard bull, ClientCard fraktall, ClientCard link,
        ClientCard rat, List<NamedCard> remaining)
    {
        ClientCard champion = bot.MonsterZone[3];
        ClientCard sifr = duel.Fields[1].MonsterZone[1];
        ClientCard tyrant = duel.Fields[1].MonsterZone[2];
        ClientCard ultimate = duel.Fields[1].MonsterZone[3];
        ClientCard magia = duel.Fields[1].MonsterZone[4];
        ClientCard field = bot.SpellZone[5];
        Check(ai.OnSelectEffectYn(champion, Id.Champion * 16 + 2), "Trigger Champion after Broadbull's detach");
        BeginLink(champion, Id.Champion * 16 + 2);
        var targets = new[] { bull, champion, link, field, sifr, tyrant, ultimate, magia }
            .Concat(duel.Fields[1].GetSpells()).ToArray();
        Check(BullPick(reverse, HintMsg.Target, targets) == magia, "Return Magia before using Ferrijit");
        duel.CurrentChainInfo.Last().Targets.Add(magia);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectOption(new[] { Id.Champion * 16 + 3, Id.Champion * 16 + 4 }) == 1, "Return Magia to Extra");
        duel.RemoveCard(CardLocation.MonsterZone, magia, 1, 4);
        duel.AddCard(CardLocation.Extra, magia, 1, 0, (int)CardPosition.FaceDownDefence, magia.Id);
        ai.OnMove(magia, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Extra);
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = BullMenu(reverse, Id.Elf, Id.Tigermortar, Id.Drident);
        OfferEffect(menu, link, Id.Ferrijit * 16);
        Check(bot.GetCardCountInDeck(Id.Ratpier) == 1 && ai.OnSelectIdleCmd(menu).Action == Action.Activate,
            "Use Ferrijit with the searched Ratpier and one remaining in deck");
        BeginLink(link, Id.Ferrijit * 16);
        duel.SolvingChainIndex = 1;
        Check(BullPick(reverse, HintMsg.SpSummon, rat) == rat, "Special Summon Ratpier from the hand");
        LeaveHand(Id.Ratpier, CardLocation.MonsterZone, 4);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Elf, Id.Shuraig, Id.Shuraig, Id.Tigermortar, Id.Drident);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard drident = bot.ExtraDeck.Single(c => c.Id == Id.Drident);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == drident
            && BullPick(reverse, HintMsg.XyzMaterial, bull, rat) == bull, "Use Broadbull over Ratpier for Drident");
        BullSummon(drident, 1, bull);
        Check(ChainOffer(drident, 1), "Use Drident before the other Ratpier becomes material");
        BeginLink(drident, Id.Drident * 16 + 1);
        BullDetach(drident, BullPick(reverse, HintMsg.RemoveXyz, fraktall, bull));
        Check(BullPick(reverse, HintMsg.Destroy, drident, champion, rat, link, field, sifr, tyrant, ultimate) == sifr,
            "Use Drident against the exposed Sifr");
        duel.CurrentChainInfo.Last().Targets.Add(sifr);
        duel.SolvingChainIndex = 1;
        duel.Fields[1].MonsterZone[1] = null;
        duel.AddCard(CardLocation.Grave, sifr, 1, 0, sifr.Position, sifr.Id);
        ai.OnMove(sifr, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Twins, Id.Elf, Id.Shuraig, Id.Shuraig, Id.Tigermortar);
        move = ai.OnSelectIdleCmd(menu);
        ClientCard tiger = bot.ExtraDeck.Single(c => c.Id == Id.Tigermortar);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == tiger
            && BullPick(reverse, HintMsg.XyzMaterial, drident, rat) == rat, "Keep Drident and rank Ratpier into Tiger");
        BullSummon(tiger, 4, rat);
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Elf, Id.Shuraig, Id.Shuraig);
        OfferEffect(menu, tiger, Id.Ratpier * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use inherited Ratpier before Zexal");
        BeginLink(tiger, Id.Ratpier * 16 + 1);
        Check(BullPick(reverse, HintMsg.RemoveXyz, rat) == rat, "Pay the inherited effect with Ratpier");
        BullDetach(tiger, rat);
        duel.SolvingChainIndex = 1;
        ClientCard last = BullPick(reverse, HintMsg.SpSummon, DeckCard(Id.Ratpier));
        remaining.Remove(remaining.First(c => c.Id == last.Id));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.MonsterZone, last, 0, 0, (int)CardPosition.FaceUpDefence, last.Id);
        ai.OnMove(last, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();
        menu = BullMenu(reverse, Id.Zexal, Id.Twins, Id.Elf, Id.Shuraig, Id.Shuraig);
        move = ai.OnSelectIdleCmd(menu);
        Check(!bot.HasInDeck(Id.Ratpier) && move.Action == Action.SpSummon
            && menu.SpecialSummonableCards[move.Index].Id == Id.Zexal, "Rank after the last Ratpier arrives");
        ClientCard first = BullPick(reverse, HintMsg.XyzMaterial, drident, tiger);
        ClientCard other = first == drident ? tiger : drident;
        Check((first == drident || first == tiger) && BullPick(reverse, HintMsg.XyzMaterial, other) == other,
            "Use Drident and Tiger for Zexal after Ferrijit");
    }

    private static void KittAfterBelle(string scenario)
    {
        bool reverse = scenario == "reversed";
        bool ordinary = scenario == "resolved";
        int spare = scenario == "Regulus" ? Id.Regulus : scenario == "Hammer" ? Id.Hammer : Id.AshBlossomJoyousSpring;
        Start(1, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring, Id.AshBlossomJoyousSpring, Id.SpringKitt, spare,
            Id.Barrage, Id.Fraktall, Id.Kitt, Id.Nervall, Id.Tally, Id.Rockey, Id.Fraktall, Id.Ratpier);
        ClientCard imperm = bot.Hand.First(c => c.Id == Id.InfiniteImpermanence);
        ClientCard spring = bot.Hand.First(c => c.Id == Id.SpringKitt);
        duel.LastSummonPlayer = 0;
        if (scenario != "normal free") ai.OnSummoning();
        LeaveHand(Id.Barrage, CardLocation.Grave);
        ExtraGrave(Id.Drident);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        LeaveHand(Id.Kitt, CardLocation.Grave);
        LeaveHand(Id.Nervall, CardLocation.Grave);
        ExtraGrave(Id.Shuraig);
        ExtraGrave(Id.Ferrijit);
        ClientCard bear = bot.ExtraDeck.First(c => c.Id == Id.Bearbrumm);
        BullSummon(bear, 5);
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        BullSummon(merry, 3);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, 3, merry);
        ClientCard rockey = LeaveHand(Id.Rockey, CardLocation.Overlay);
        ClientCard fraktall = LeaveHand(Id.Fraktall, CardLocation.Overlay);
        LeaveHand(Id.Ratpier, CardLocation.Overlay);
        champion.RawOverlays.Clear();
        champion.RawOverlays.AddRange(new[] { Id.Fraktall, Id.Ratpier, Id.Rockey, Id.Merrymaker });
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone, 2);
        BeginLink(tally, Id.Tally * 16);
        if (scenario == "stock" || reverse || ordinary)
        {
            var offered = champion.Overlays.Select(id => Make(id, CardLocation.Overlay)).ToList();
            if (reverse) offered.Reverse();
            Check(ai.OnSelectYesNo(Id.Tally * 16 + 1), "Accept Tally's detach before the response, " + scenario);
            var paid = ai.OnSelectCard(offered, 1, 3, HintMsg.RemoveXyz, false);
            Check(paid.Count == 3 && paid.Distinct().Count() == 3 && paid.All(c => offered.Contains(c) && c.Id != Id.Ratpier),
                "Detach Fraktall, Rockey and Merry before the response, " + scenario);
        }
        foreach (ClientCard card in new[] { fraktall, rockey, merry })
        {
            champion.RawOverlays.Remove(card.Id);
            duel.AddCard(CardLocation.Grave, card, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack, card.Id);
            ai.OnMove(card, 0, (int)CardLocation.Overlay, 0, (int)CardLocation.Grave);
        }
        if (ordinary)
        {
            duel.SolvingChainIndex = 1;
            ClientCard found = BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Brothers), DeckCard(Id.Rockey),
                DeckCard(Id.SpringKitt), DeckCard(Id.Captain));
            Check(found.Id == Id.Brothers, "Keep the Brothers search when Tally resolves");
            duel.AddCard(CardLocation.Hand, found, 0, bot.Hand.Count, found.Position, found.Id);
            ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
            Check(ai.OnSelectYesNo(Id.Tally * 16 + 2), "Take the paid Tally revival when unopposed");
            var trio = ai.OnSelectCard(new[] { spring, found, merry, rockey }, 3, 3, 0, false);
            Check(trio.Contains(spring) && trio.Contains(merry) && trio.Contains(rockey), "Keep Brothers in hand");
            return;
        }
        ClientCard belle = Make(73642296, CardLocation.Grave);
        belle.Controller = 1;
        duel.Fields[1].Graveyard.Add(belle);
        BeginLink(belle);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(scenario == "other link" ? 2 : 1);
        ai.OnChainSolved(2);
        // Negated activation skips OnChainSolved for Tally.
        duel.RemoveCard(CardLocation.SpellZone, tally, 0, 2);
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack, tally.Id);
        ai.OnMove(tally, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        FinishChain();
        if (scenario == "no Elf") ExtraGrave(Id.Elf);
        if (scenario == "no Shuraig") ExtraGrave(Id.Shuraig);
        if (scenario == "no Hammer") bot.SetInitialDeck(deck.Cards.Where(c => c.Id != Id.Hammer));
        if (scenario == "no fuel")
            foreach (ClientCard card in bot.Graveyard.Where(c => !c.IsCode(Id.Rockey, Id.Merrymaker, Id.Tally)).ToArray())
                bot.Graveyard.Remove(card);
        if (scenario == "no Rockey") bot.Graveyard.Remove(rockey);
        if (scenario == "no Merry") bot.Graveyard.Remove(merry);
        if (scenario == "reset")
        {
            ai.OnNewTurn();
            ai.OnNewPhase();
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        MainPhase menu = Menu();
        menu.SpellSetableCards.Add(imperm);
        if (!reverse) OfferEffect(menu, bear, Id.Bearbrumm * 16);
        if (scenario != "unoffered") OfferEffect(menu, spring, Id.SpringKitt * 16);
        if (reverse) OfferEffect(menu, bear, Id.Bearbrumm * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        bool tryKitt = scenario == "stock" || reverse || scenario == "Ash on Bear";
        bool use = move.Action == Action.Activate && menu.ActivableCards[move.Index] == spring;
        Check(use == tryKitt && !ai.HaveSelectedCards(), "Use Springans Kitt to reach Elf after Belle stopped Tally, " + scenario);
        if (!use) return;
        ResolveSetup(spring, 0);
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 1);
        menu = BullMenu(reverse, Id.Elf, Id.Bearbrumm);
        menu.SpellSetableCards.Add(imperm);
        OfferEffect(menu, bear, Id.Bearbrumm * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index].Id == Id.Elf,
            "Link Bearbrumm and Springans Kitt for Elf");
        ClientCard elf = menu.SpecialSummonableCards[move.Index];
        ClientCard first = BullPick(reverse, HintMsg.LinkMaterial, spring, bear);
        ClientCard other = first == spring ? bear : spring;
        Check((first == spring || first == bear) && BullPick(reverse, HintMsg.LinkMaterial, other) == other,
            "Use both offered materials and leave Champion");
        ai.CleanSelectMaterials();
        foreach (ClientCard material in new[] { spring, bear })
        {
            duel.RemoveCard(CardLocation.MonsterZone, material, 0, material.Sequence);
            duel.AddCard(CardLocation.Grave, material, 0, bot.Graveyard.Count, material.Position, material.Id);
            ai.OnMove(material, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        }
        BullSummon(elf, 5);
        var triggers = reverse ? new[] { bear, spring } : new[] { spring, bear };
        int index = ai.OnSelectChain(triggers, triggers.Select(c => c.Id * 16 + 1).ToArray(), new bool[2], 128);
        Check(index == (reverse ? 0 : 1), "Trigger Bearbrumm ahead of Springans Kitt");
        if (scenario == "Ash on Bear")
        {
            NegateWithAsh(bear, Id.Bearbrumm * 16 + 1);
            menu = Menu();
            menu.SpellSetableCards.Add(imperm);
            OfferEffect(menu, elf, -1);
            move = ai.OnSelectIdleCmd(menu);
            Check(!ai.HaveSelectedCards() && (move.Action != Action.SetSpell || menu.SpellSetableCards[move.Index] == imperm),
                "No pending Hammer choice after Ash stops Bearbrumm");
            return;
        }
        BeginLink(bear, Id.Bearbrumm * 16 + 1);
        Check(!ChainOffer(spring, 1), "Keep the graveyard for Hammer");
        duel.SolvingChainIndex = 1;
        ClientCard hammer = BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Hammer), DeckCard(Id.Hammer));
        duel.AddCard(CardLocation.Hand, hammer, 0, bot.Hand.Count, (int)CardPosition.FaceUpAttack, hammer.Id);
        ai.OnMove(hammer, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        Check(BullPick(reverse, HintMsg.ToDeck, bot.Hand.ToArray()) == imperm, "Retain the searched Hammer");
        LeaveHand(Id.InfiniteImpermanence, CardLocation.Deck);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        menu.SpellSetableCards.Add(hammer);
        OfferEffect(menu, elf, -1);
        OfferEffect(menu, hammer, Id.Hammer * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SetSpell, "Set Hammer for the opponent's turn");
    }

    private static void ReturnCaptain(string scenario)
    {
        // Bearbrumm added Hammer. Regulus can pay itself on the next turn,
        // sending the equipped Gung-Ho to the grave with Captain back in deck.
        bool reverse = scenario == "reversed";
        bool rockey = scenario == "Rockey";
        int partner = rockey ? Id.Rockey : Id.Brothers;
        int[] hand = { Id.Captain, partner, Id.SpringKitt, Id.Fraktall, Id.Regulus, Id.Tenki };
        Start(1, hand);
        ClientCard regulus = LeaveHand(Id.Regulus, CardLocation.MonsterZone, 4);
        LeaveHand(Id.Tenki, CardLocation.SpellZone, 2);
        foreach (int id in new[] { Id.Zexal, Id.Champion, Id.Elf, Id.Merrymaker, Id.Twins })
            bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == id));
        ClientCard zexal = Body(Id.Zexal, 1);
        zexal.Position = (int)CardPosition.FaceUpDefence;
        ClientCard champion = Body(Id.Champion, 3);
        Body(Id.Elf, 5);
        if (scenario != "no material")
        {
            champion.RawOverlays.Add(Id.Ratpier);
            zexal.RawOverlays.AddRange(new[] { Id.Twins, Id.Merrymaker });
        }
        ClientCard gung = bot.ExtraDeck.Single(c => c.Id == Id.GungHo);
        bot.ExtraDeck.Remove(gung);
        gung.Location = CardLocation.MonsterZone;
        ResolveSetup(gung, 1);
        duel.AddCard(CardLocation.SpellZone, gung, 0, 1, (int)CardPosition.FaceUpAttack, gung.Id);
        if (scenario != "unequipped" && scenario != "stale") gung.SetEquipTarget(scenario == "other target" ? champion : regulus);
        if (scenario == "stale") regulus.EquipCards.Add(gung);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(regulus, 1, null);
        if (scenario == "Macro Cosmos") duel.AddCard(CardLocation.SpellZone, 30241314, 1, 0, (int)CardPosition.FaceUpAttack);
        ClientCard bear = ExtraGrave(Id.Bearbrumm);
        BeginLink(bear, Id.Bearbrumm * 16 + 1);
        if (scenario == "lost equip" || scenario == "lost Tenki")
        {
            ClientCard cyclone = Make(8267140, CardLocation.SpellZone);
            cyclone.Controller = 1;
            BeginLink(cyclone);
            duel.SolvingChainIndex = 2;
            ClientCard target = scenario == "lost Tenki" ? bot.SpellZone[2] : gung;
            target.ClearEquipRelations();
            duel.RemoveCard(CardLocation.SpellZone, target, 0, target.Sequence);
            duel.AddCard(CardLocation.Removed, target, 0, 0, (int)CardPosition.FaceUpAttack, target.Id);
            ai.OnMove(target, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Removed);
            ai.OnChainSolved(2);
        }
        duel.SolvingChainIndex = 1;
        ClientCard hammer = BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Hammer), DeckCard(Id.Hammer));
        Check(hammer.Id == Id.Hammer, "Take Hammer with Bearbrumm, " + scenario);
        duel.AddCard(CardLocation.Hand, hammer, 0, bot.Hand.Count, (int)CardPosition.FaceUpAttack, hammer.Id);
        ai.OnMove(hammer, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ClientCard pick = BullPick(reverse, HintMsg.ToDeck, bot.Hand.ToArray());
        bool captain = scenario == "stock" || reverse || rockey || scenario == "lost Tenki";
        Check(pick == bot.Hand.Single(c => c.Id == (captain ? Id.Captain : partner)),
            "Return Captain with Gung-Ho equipped to live Regulus, " + scenario);
        LeaveHand(pick.Id, CardLocation.Deck);
        ai.OnChainSolved(1);
        FinishChain();
        if (!captain) return;

        LeaveHand(Id.Hammer, CardLocation.SpellZone, 3).Position = (int)CardPosition.FaceDownDefence;
        var remaining = deck.Cards.ToList();
        foreach (int id in hand.Skip(1).Concat(new[] { Id.Hammer, Id.Ratpier }))
            remaining.Remove(remaining.First(c => c.Id == id));
        bot.SetInitialDeck(remaining);
        duel.Turn++;
        OpposingMain();
        ClientCard hidden = Make(0, CardLocation.Hand);
        hidden.Controller = 1;
        BeginLink(hidden, -1);
        Check(ChainOffer(regulus, 1) && BullPick(reverse, HintMsg.ToGrave, regulus) == regulus,
            "Pay Regulus for its negate, " + scenario);
        BeginLink(regulus, Id.Regulus * 16 + 1);
        gung.ClearEquipRelations();
        foreach (ClientCard card in new[] { regulus, gung })
        {
            CardLocation from = card.Location;
            duel.RemoveCard(from, card, 0, card.Sequence);
            duel.AddCard(CardLocation.Grave, card, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack, card.Id);
            ai.OnMove(card, 0, (int)from, 0, (int)CardLocation.Grave);
        }
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        Check(bot.HasInDeck(Id.Captain) && ai.OnSelectEffectYn(gung, Id.GungHo * 16),
            "Use Gung-Ho again on the opponent's turn, " + scenario);
        BeginLink(gung, Id.GungHo * 16);
        duel.SolvingChainIndex = 1;
        ClientCard offered = DeckCard(Id.Captain);
        Check(BullPick(reverse, HintMsg.SpSummon, offered) == offered, "Summon the returned Captain, " + scenario);
    }

    private static void WatchAfterImpermanence(string scenario)
    {
        bool reverse = scenario == "reversed";
        bool attached = scenario == "attached" || scenario == "Blue-Eyes";
        Start(2, Id.Golgonda, Id.Booty, Id.Fraktall, reverse ? Id.Tally : Id.Hammer,
            reverse ? Id.Hammer : Id.Tally, Id.InfiniteImpermanence);
        ClientCard fraktall = bot.Hand.Single(c => c.Id == Id.Fraktall);
        BeginLink(fraktall, Id.Fraktall * 16);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        duel.AddCard(CardLocation.Grave, Id.AshBlossomJoyousSpring, 1, 0, (int)CardPosition.FaceUpAttack);
        BeginLink(duel.Fields[1].Graveyard.Single());
        duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = 2;
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        BeginLink(field, Id.Golgonda * 16);
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        SummonFromField(merry);
        BeginLink(merry, Id.Merrymaker * 16);
        if (attached)
        {
            // With a successful mill, two detachments still supply a pair.
            duel.SolvingChainIndex = 1;
            ClientCard rockey = DeckCard(Id.Rockey);
            duel.AddCard(CardLocation.Grave, rockey, 0, bot.Graveyard.Count, rockey.Position, rockey.Id);
            ai.OnChainSolved(1);
            FinishChain();
            BeginLink(rockey, Id.Rockey * 16 + 1);
            bot.Graveyard.Remove(rockey);
            rockey.Location = CardLocation.Overlay;
            merry.RawOverlays.Add(rockey.Id);
            if (scenario == "Blue-Eyes")
            {
                Opponent(Id.BlueEyes, 2);
                duel.AddCard(CardLocation.SpellZone, 24382602, 1, 5, (int)CardPosition.FaceUpAttack);
            }
        }
        else
        {
            duel.AddCard(CardLocation.SpellZone, Id.InfiniteImpermanence, 1, 2, (int)CardPosition.FaceUpAttack);
            ClientCard trap = duel.Fields[1].SpellZone[2];
            BeginLink(trap);
            duel.CurrentChainInfo.Last().Targets.Add(merry);
            duel.SolvingChainIndex = 2;
            typeof(ClientCard).GetProperty("Disabled").SetValue(merry, 1, null);
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
            duel.RemoveCard(CardLocation.SpellZone, trap, 1, 2);
            duel.AddCard(CardLocation.Grave, trap, 1, 1, trap.Position, trap.Id);
        }
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, 3, merry);
        if (scenario == "normal used")
        {
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        if (scenario == "reset")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        if (scenario == "defense") champion.Position = (int)CardPosition.FaceUpDefence;
        if (scenario == "spent") champion.Attacked = true;
        if (scenario == "hidden") duel.AddCard(CardLocation.SpellZone, 0, 1, 0, (int)CardPosition.FaceDownDefence);
        if (scenario == "no Gung-Ho") ExtraGrave(Id.GungHo);
        if (scenario == "Maxx C") ResolveSetup(new ClientCard(23434538, CardLocation.Grave, 0, 1) { Controller = 1 }, 0);
        if (scenario == "no field")
        {
            duel.RemoveCard(CardLocation.SpellZone, field, 0, 5);
            duel.AddCard(CardLocation.Grave, field, 0, bot.Graveyard.Count, field.Position, field.Id);
        }
        var remaining = deck.Cards.ToList();
        foreach (int id in new[] { Id.Golgonda, Id.Booty, Id.Fraktall, Id.Hammer, Id.Tally, Id.InfiniteImpermanence })
            remaining.Remove(remaining.First(c => c.Id == id));
        if (attached) remaining.Remove(remaining.First(c => c.Id == Id.Rockey));
        if (scenario == "one Kitt") remaining.Remove(remaining.First(c => c.Id == Id.SpringKitt));
        if (scenario == "no Kitt") remaining.RemoveAll(c => c.Id == Id.SpringKitt);
        if (scenario == "no Regulus") remaining.RemoveAll(c => c.Id == Id.Regulus);
        if (scenario == "no Rockey") remaining.RemoveAll(c => c.Id == Id.Rockey);
        bot.SetInitialDeck(remaining);
        if (scenario == "lethal" || scenario == "one short") duel.Fields[1].LifePoints = scenario == "lethal" ? 4500 : 4501;
        if (scenario == "exact" || scenario == "short") duel.Fields[1].LifePoints = scenario == "exact" ? 8100 : 8101;
        MainPhase menu = FraktallOpeningMenu(reverse);
        if (scenario == "no battle") menu.CanBattlePhase = false;
        if (!reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferEffect(menu, champion, Id.Champion * 16 + 1);
        if (reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == champion,
            "Search before recovering Tally from the grave, " + scenario);
        BeginLink(champion, Id.Champion * 16 + 1);
        duel.SolvingChainIndex = 1;
        var choices = new[] { Id.Watch, Id.Watch, Id.Watch, Id.Tally, Id.Booty, Id.Booty, Id.Brothers,
            Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt, Id.Captain, Id.Regulus }.Select(DeckCard).ToList();
        choices.RemoveAll(c => !bot.HasInDeck(c.Id));
        if (scenario == "one Kitt") choices.Remove(choices.First(c => c.Id == Id.SpringKitt));
        if (attached) choices.Remove(choices.First(c => c.Id == Id.Rockey));
        if (scenario == "unoffered") choices.RemoveAll(c => c.Id == Id.Watch);
        ClientCard watch = BullPick(reverse, HintMsg.AddToHand, choices.ToArray());
        bool extend = scenario == "stock" || reverse || scenario == "one short" || scenario == "exact"
            || scenario == "one Kitt" || scenario == "Crow"
            || scenario == "lost field" || scenario == "stopped Gung-Ho";
        Check(watch.Id == (extend ? Id.Watch : Id.Tally) && !ai.HaveSelectedCards(),
            "Choose Watch with only Merry under Champion and the normal summon available, " + scenario);
        if (!extend || scenario == "one short") return;
        ResolveWatchForDamage(scenario, watch, tally, field, remaining);
    }

    private static void ResolveWatchForDamage(string scenario, ClientCard watch, ClientCard tally,
        ClientCard field, List<NamedCard> remaining)
    {
        bool reverse = scenario == "reversed";
        remaining.Remove(remaining.First(c => c.Id == Id.Watch));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, watch, 0, bot.Hand.Count, watch.Position, watch.Id);
        ai.OnMove(watch, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        MainPhase menu = FraktallOpeningMenu(reverse);
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == watch,
            "Use Watch before setting Hammer or detaching Merry");
        LeaveHand(Id.Watch, CardLocation.SpellZone);
        BeginLink(watch);
        duel.SolvingChainIndex = 1;
        if (scenario == "lost field")
        {
            duel.RemoveCard(CardLocation.SpellZone, field, 0, 5);
            duel.AddCard(CardLocation.Grave, field, 0, bot.Graveyard.Count, field.Position, field.Id);
            Check(BullPick(reverse, HintMsg.AddToHand, DeckCard(Id.Golgonda), DeckCard(Id.Golgonda)).Id == Id.Golgonda
                && !ai.HaveSelectedCards(), "Use Watch's field search if Golgonda leaves before resolution");
            return;
        }
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Use the monster search while Golgonda remains");
        var bodies = new[] { Id.Brothers, Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt, Id.Captain }
            .Select(DeckCard).ToList();
        if (scenario == "one Kitt") bodies.Remove(bodies.First(c => c.Id == Id.SpringKitt));
        ClientCard found = BullPick(reverse, HintMsg.AddToHand, bodies.ToArray());
        Check(found.Id == Id.Rockey && bodies.Remove(found), "Find Rockey with the normal summon free");
        remaining.Remove(remaining.First(c => c.Id == Id.Rockey));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Hand, found, 0, bot.Hand.Count, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ClientCard sent = BullPick(reverse, HintMsg.ToGrave, bodies.ToArray());
        Check(sent.Id == Id.SpringKitt && bodies.Remove(sent), "Send Springans Kitt for the new Rockey");
        remaining.Remove(remaining.First(c => c.Id == Id.SpringKitt));
        bot.SetInitialDeck(remaining);
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
        Check(!ai.OnSelectEffectYn(sent, Id.SpringKitt * 16 + 1), "Keep Kitt's revival for the Gung-Ho detach");
        menu = FraktallOpeningMenu(reverse);
        OfferHandEffect(menu, Id.Hammer, Id.Hammer * 16);
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index] == found,
            "Normal Rockey before using a Quick-Play");
        LeaveHand(Id.Rockey, CardLocation.MonsterZone, 1);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        Check(ai.OnSelectEffectYn(found, Id.Rockey * 16), "Use Rockey to recover the Kitt sent by Watch");
        BeginLink(found, Id.Rockey * 16);
        Check(BullPick(reverse, HintMsg.AddToHand, sent) == sent, "Target the offered Kitt");
        duel.CurrentChainInfo.Last().Targets.Add(sent);
        if (scenario == "Crow") BanishWithCrow(sent);
        duel.SolvingChainIndex = 1;
        if (scenario == "Crow")
        {
            ai.OnChainSolved(1);
            FinishChain();
            Check(!bot.HasInHand(Id.SpringKitt) && bot.Banished.Contains(sent) && !ai.HaveSelectedCards(),
                "Keep no pending Kitt when Crow removes the target");
            return;
        }
        duel.RemoveCard(CardLocation.Grave, sent, 0, sent.Sequence);
        duel.AddCard(CardLocation.Hand, sent, 0, bot.Hand.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = FraktallOpeningMenu(reverse);
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == sent,
            "Summon the recovered Kitt while Merry remains attached");
        BeginLink(sent, Id.SpringKitt * 16);
        duel.SolvingChainIndex = 1;
        LeaveHand(Id.SpringKitt, CardLocation.MonsterZone, 4);
        ai.OnChainSolved(1);
        FinishChain();
        RegulusForDamage(scenario, found, sent, tally, bodies);
    }

    private static void RegulusForDamage(string scenario, ClientCard rockey, ClientCard kitt, ClientCard tally,
        List<ClientCard> bodies)
    {
        bool reverse = scenario == "reversed";
        MainPhase menu = FraktallOpeningMenu(reverse);
        int[] ranks = { Id.Twins, Id.GungHo, Id.Merrymaker, Id.Broadbull };
        foreach (int id in reverse ? ranks.Reverse() : ranks)
            OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == id));
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard gung = bot.ExtraDeck.Single(c => c.Id == Id.GungHo);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == gung,
            "Make Gung-Ho with the recovered pair");
        var pair = ai.OnSelectCard(new[] { rockey, kitt }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(rockey) && pair.Contains(kitt), "Use both Watch monsters");
        BullSummon(gung, 1, rockey, kitt);
        typeof(ClientCard).GetProperty("Attack").SetValue(gung, 3500, null);
        Check(!ai.OnSelectEffectYn(gung, Id.GungHo * 16), "Keep the ignition for Regulus");
        menu = FraktallOpeningMenu(reverse);
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferEffect(menu, gung, Id.GungHo * 16 + 1);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == gung, "Activate Gung-Ho for Regulus");
        BeginLink(gung, Id.GungHo * 16 + 1);
        var payment = ai.OnSelectCard(new[] { kitt, rockey }, 2, 2, HintMsg.RemoveXyz, false);
        Check(payment.Count == 2 && payment.Contains(rockey) && payment.Contains(kitt), "Detach Rockey and Kitt");
        BullDetach(gung, rockey);
        BullDetach(gung, kitt);
        duel.SolvingChainIndex = 1;
        if (scenario == "stopped Gung-Ho")
        {
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(1);
            FinishChain();
            Check(gung.OverlayCount == 0 && bot.Graveyard.Contains(kitt) && bot.Graveyard.Contains(rockey)
                && !ai.HaveSelectedCards(), "Keep both materials paid after Gung-Ho is negated");
            return;
        }
        ClientCard regulus = DeckCard(Id.Regulus);
        bodies.Add(regulus);
        Check(BullPick(reverse, HintMsg.OperateCard, bodies.ToArray()) == regulus, "Choose Regulus from the actual offer");
        int[] options = reverse ? new[] { 1152, 1190 } : new[] { 1190, 1152 };
        Check(options[ai.OnSelectOption(options)] == 1152, "Summon Regulus directly with Rockey available to Kitt");
        duel.AddCard(CardLocation.MonsterZone, regulus, 0, 4, (int)CardPosition.FaceUpAttack, regulus.Id);
        ai.OnMove(regulus, 0, (int)CardLocation.Deck, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(1);
        FinishChain();

        ClientCard champion = bot.MonsterZone[3];
        ClientCard field = bot.SpellZone[5];
        ClientCard fraktall = bot.Graveyard.Single(c => c.Id == Id.Fraktall);
        var triggers = reverse ? new[] { champion, kitt } : new[] { kitt, champion };
        int[] descriptions = triggers.Select(c => c.Id * 16 + (c == champion ? 2 : 1)).ToArray();
        Check(ai.OnSelectChain(triggers, descriptions, new[] { false, false }, 32896) == (reverse ? 0 : 1),
            "Use Champion before Kitt after Regulus arrives");
        BeginLink(champion, Id.Champion * 16 + 2);
        Check(BullPick(reverse, HintMsg.Target, gung, champion, regulus, field) == field && ChainOffer(kitt, 1),
            "Target Golgonda and chain Kitt's revival");
        duel.CurrentChainInfo.Last().Targets.Add(field);
        BeginLink(kitt, Id.SpringKitt * 16 + 1);
        duel.SolvingChainIndex = 2;
        Check(BullPick(reverse, HintMsg.SpSummon, rockey, fraktall) == rockey, "Revive Rockey in defense");
        bot.Graveyard.Remove(rockey);
        duel.AddCard(CardLocation.MonsterZone, rockey, 0, 2, (int)CardPosition.FaceUpDefence, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Grave, 0, (int)CardLocation.MonsterZone);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectOption(new[] { Id.Champion * 16 + 3, Id.Champion * 16 + 4 }) == 1,
            "Return the field before battle");
        duel.RemoveCard(CardLocation.SpellZone, field, 0, 5);
        duel.AddCard(CardLocation.Hand, field, 0, bot.Hand.Count, field.Position, field.Id);
        ai.OnMove(field, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Hand);
        typeof(ClientCard).GetProperty("Attack").SetValue(gung, 2500, null);
        ai.OnChainSolved(1);
        FinishChain();
        menu = FraktallOpeningMenu(reverse);
        OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Twins));
        OfferHandEffect(menu, Id.Hammer, Id.Hammer * 16);
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferEffect(menu, rockey, Id.Rockey * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase && champion.OverlayCount == 1
            && bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) == 8100,
            "Take 8100 without counting the field boost or the defender");
    }

    private static void WatchAfterCaptain(string scenario, bool graveTally = false)
    {
        bool reverse = scenario == "reversed";
        int spare = graveTally ? Id.Tally : Id.Booty;
        LoseFirstGolgonda(scenario, spare, Id.Captain, scenario != "protected");
        ClientCard first = bot.Graveyard.Single(c => c.Id == Id.Golgonda);
        ClientCard lost = LeaveHand(spare, CardLocation.Grave);
        ClientCard tally = graveTally ? lost : null;
        ClientCard field = RestoreWithBooty(first, scenario);
        MainPhase menu = Menu();
        OfferEffect(menu, field, Id.Golgonda * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Activate Golgonda after losing one Booty");
        if (scenario == "normal used")
        {
            duel.LastSummonPlayer = 0;
            ai.OnSummoning();
        }
        if (scenario == "no Drident") ExtraGrave(Id.Drident);
        BeginLink(field, Id.Golgonda * 16);
        ClientCard captain = bot.Hand.Single();
        Check(BullPick(reverse, HintMsg.Discard, captain) == captain, "Spend the only offered Captain");
        LeaveHand(Id.Captain, CardLocation.Grave);
        duel.SolvingChainIndex = 1;
        ClientCard host = BullPick(reverse, HintMsg.SpSummon,
            bot.ExtraDeck.Where(c => c.IsCode(Id.Merrymaker, Id.GungHo)).ToArray());
        bool keep = scenario == "protected" || scenario == "one Kitt" || scenario == "normal used"
            || scenario == "live Ultimate" || scenario == "no Drident";
        Check(host.Id == (keep ? Id.GungHo : Id.Merrymaker) && !ai.HaveSelectedCards(),
            "Reserve Gung-Ho only for a live Watch pair, " + scenario);
        if (keep) return;
        SummonFromField(host);
        WatchAfterAttachment(scenario, host, captain, first, tally);
    }

    private static void WatchAfterAttachment(string scenario, ClientCard host, ClientCard material,
        ClientCard first, ClientCard tally)
    {
        bool reverse = scenario == "reversed";
        bool graveTally = tally != null;
        bool brothers = material.Id == Id.Brothers;
        int description = material.Id * 16 + (brothers ? 1 : 0);
        Check(!ai.OnSelectEffectYn(host, Id.Merrymaker * 16), "Keep Merry out of Magia's monster response");
        MainPhase menu = BullMenu(reverse, Id.Champion);
        OfferEffect(menu, material, description);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Use " + material.Name + " before ranking");
        BeginLink(material, description);
        Check(BullPick(reverse, HintMsg.Target, host) == host, "Target Merry from the grave");
        ClientCard magia = duel.Fields[1].MonsterZone[4];
        if (scenario != "missing hint") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
        BeginLink(magia, Id.Magia * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        FinishChain();
        Check(ai.OnSelectIdleCmd(BullMenu(reverse, Id.Champion)).Action == Action.SpSummon
            && BullPick(reverse, HintMsg.XyzMaterial, host) == host, "Rank Merry after Magia stops " + material.Name);
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        BullSummon(champion, 3, host);
        menu = Menu();
        if (graveTally && !reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferEffect(menu, champion, Id.Champion * 16 + 1);
        if (graveTally && reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == champion,
            "Search with Champion after losing the attachment");
        BeginLink(champion, Id.Champion * 16 + 1);
        duel.SolvingChainIndex = 1;
        var choices = new[] { Id.Watch, Id.Watch, Id.Watch, Id.Tally, graveTally || brothers ? Id.Booty : Id.Tally,
            Id.Booty, brothers ? Id.Captain : Id.Brothers,
            Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt, Id.Regulus }.Select(DeckCard).ToArray();
        if (scenario == "unoffered") choices = choices.Where(c => c.Id != Id.Watch).ToArray();
        ClientCard watch = BullPick(reverse, HintMsg.AddToHand, choices);
        bool ordinary = scenario == "unoffered" || scenario == "missing hint";
        Check(watch.Id == (ordinary ? Id.Tally : Id.Watch) && !ai.HaveSelectedCards(),
            "Choose Watch only after Magia stops the attachment, " + scenario);
        if (ordinary) return;
        duel.AddCard(CardLocation.Hand, watch, 0, 0, watch.Position, watch.Id);
        ai.OnMove(watch, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        menu.SpellSetableCards.Add(watch);
        if (graveTally && !reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        if (scenario != "missing Watch") OfferEffect(menu, watch, 0);
        if (graveTally && reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        move = ai.OnSelectIdleCmd(menu);
        if (scenario == "missing Watch")
        {
            Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == tally,
                "Recover Tally if Watch has no activation offer");
            return;
        }
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == watch,
            "Activate the searched Watch before detaching Merry for Tally");
        LeaveHand(Id.Watch, CardLocation.SpellZone);
        if (scenario == "Ash")
        {
            NegateWithAsh(watch, 0);
            duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
            duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
            if (graveTally) RecoverInterruptedTally(tally, scenario);
            Check(bot.Hand.Count == 0 && !ai.HaveSelectedCards(), "No pending Rockey or Kitt after Ash");
            return;
        }
        BeginLink(watch);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Use Watch's second effect with the restored field");
        var bodies = new[] { brothers ? Id.Captain : Id.Brothers, Id.Rockey, Id.Rockey, Id.SpringKitt, Id.SpringKitt }
            .Select(DeckCard).ToList();
        if (reverse) bodies.Reverse();
        ClientCard found = ai.OnSelectCard(bodies, 1, 1, HintMsg.AddToHand, false).Single();
        Check(bodies.Remove(found) && found.Id == Id.Rockey, "Find the normal summon before sending Kitt");
        duel.AddCard(CardLocation.Hand, found, 0, 0, found.Position, found.Id);
        ai.OnMove(found, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ClientCard sent = ai.OnSelectCard(bodies, 1, 1, HintMsg.ToGrave, false).Single();
        Check(bodies.Contains(sent) && sent.Id == Id.SpringKitt, "Send Kitt for the new Rockey");
        duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
        ai.OnMove(sent, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.SpellZone, watch, 0, watch.Sequence);
        duel.AddCard(CardLocation.Grave, watch, 0, bot.Graveyard.Count, watch.Position, watch.Id);
        Check(!ai.OnSelectEffectYn(sent, Id.SpringKitt * 16 + 1), "Keep Kitt's revival for the later detachment");
        var targets = new[] { sent, material, first }.Where(c => c.Location == CardLocation.Grave).ToArray();
        RecoverWatchKitt(scenario, found, sent, tally, targets);
        if (scenario == "Crow")
        {
            if (graveTally) RecoverInterruptedTally(tally, scenario);
            return;
        }
        RankRecoveredPair(scenario, found, sent, tally);
    }

    private static void RecoverInterruptedTally(ClientCard tally, string scenario)
    {
        MainPhase menu = Menu();
        OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == tally && !ai.HaveSelectedCards(),
            "Recover Tally after the Watch pair is interrupted by " + scenario);
    }

    private static void RankRecoveredPair(string scenario, ClientCard found, ClientCard sent, ClientCard tally = null)
    {
        bool reverse = scenario == "reversed";
        MainPhase menu = BullMenu(reverse, Id.Twins, Id.GungHo, Id.Merrymaker, Id.Broadbull);
        if (tally != null) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        ClientCard gung = bot.ExtraDeck.Single(c => c.Id == Id.GungHo);
        Check(move.Action == Action.SpSummon && menu.SpecialSummonableCards[move.Index] == gung,
            "Make Gung-Ho with Rockey and Kitt while Champion retains Merry");
        var pair = ai.OnSelectCard(reverse ? new[] { sent, found } : new[] { found, sent }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(found) && pair.Contains(sent), "Use both offered Level 4s");
        BullSummon(gung, 1, found, sent);
        menu = Menu();
        if (tally != null && !reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        OfferEffect(menu, gung, Id.GungHo * 16 + 1);
        if (tally != null && reverse) OfferEffect(menu, tally, Id.Tally * 16 + 3);
        Check(!ai.OnSelectEffectYn(gung, Id.GungHo * 16), "Save Gung-Ho for its two-material effect");
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && menu.ActivableCards[move.Index] == gung,
            "Use Gung-Ho before recovering Tally");
        ResolveSecondKitt(scenario, gung, found, sent, false);
    }

    private static void CaptainUnderChampion(string scenario)
    {
        // Golgonda has been paid. Magia still has its monster response.
        Start(2, Id.Golgonda, Id.Captain, Id.Booty);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        if (scenario != "spare") LeaveHand(Id.Booty, CardLocation.Grave);
        ClientCard captain = LeaveHand(Id.Captain, scenario == "banished" ? CardLocation.Removed : CardLocation.Grave);
        ClientCard magia = Opponent(Id.Magia, 0);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        if (scenario == "spent") ai.OnPlayerHint(1, (int)PlayerHintType.DescAdd, Id.Magia * 16 + 3);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(magia, 1, null);
        if (scenario == "partner") duel.AddCard(CardLocation.Grave, Id.Brothers, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack);
        if (scenario == "no Champion") ExtraGrave(Id.Champion);
        if (scenario == "Necrovalley") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        BeginLink(field, Id.Golgonda * 16);
        duel.SolvingChainIndex = 1;
        ClientCard gung = bot.ExtraDeck.Single(c => c.Id == Id.GungHo);
        var offers = bot.ExtraDeck.Where(c => c.Id == Id.Merrymaker || c == gung && scenario != "unoffered").ToList();
        if (scenario == "reversed") offers.Reverse();
        bool use = scenario == "Veiler" || scenario == "reversed" || scenario == "reset" || scenario == "removed";
        ClientCard pick = ai.OnSelectCard(offers, 1, 1, HintMsg.SpSummon, false).Single();
        Check(offers.Contains(pick) && (use ? pick == gung : pick.Id == Id.Merrymaker) && !ai.HaveSelectedCards(),
            (use ? "Keep Gung-Ho under Champion for Captain" : "Keep Merry for the regular line") + ", " + scenario);
        if (!use) return;
        bot.ExtraDeck.Remove(gung);
        duel.AddCard(CardLocation.MonsterZone, gung, 0, 0, (int)CardPosition.FaceUpAttack, gung.Id);
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(gung);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ai.OnChainSolved(1);
        FinishChain();
        ClientCard champion = bot.ExtraDeck.Single(c => c.Id == Id.Champion);
        if (scenario == "reset" || scenario == "removed")
        {
            if (scenario == "reset")
            {
                duel.Turn = 4;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
            else
            {
                ai.OnMove(gung, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Removed);
                Body(Id.GungHo, 0);
            }
            MainPhase later = Menu();
            OfferExtra(later, champion);
            Check(ai.OnSelectIdleCmd(later).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
                "Do not rank an unrelated or previous turn's Gung-Ho, " + scenario);
            return;
        }
        MainPhase menu = Menu();
        OfferExtra(menu, champion);
        OfferEffect(menu, captain, Id.Captain * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Try Captain before ranking Gung-Ho");
        BeginLink(captain, Id.Captain * 16);
        Check(ai.OnSelectCard(new[] { gung }, 1, 1, HintMsg.Target, false).Single() == gung,
            "Target the actual Gung-Ho with Captain");
        BeginLink(magia, Id.Magia * 16 + 1);
        duel.SolvingChainIndex = 2;
        duel.NegatedChainIndexList.Add(1);
        ai.OnChainSolved(2);
        FinishChain();
        menu = Menu();
        OfferExtra(menu, champion);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon
            && ai.OnSelectCard(new[] { gung }, 1, 1, HintMsg.XyzMaterial, false).Single() == gung,
            "Rank Gung-Ho after Magia stops Captain");
        ai.CleanSelectMaterials();
        gung.Location = CardLocation.Overlay;
        ai.OnMove(gung, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
        bot.ExtraDeck.Remove(champion);
        duel.AddCard(CardLocation.MonsterZone, champion, 0, 0, (int)CardPosition.FaceUpAttack, champion.Id);
        champion.RawOverlays.Add(Id.GungHo);
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        menu = Menu();
        OfferEffect(menu, champion, Id.Champion * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Try Champion with Gung-Ho underneath");
        BeginLink(champion, Id.Champion * 16 + 1);
        ClientCard veiler = Make(97268402, CardLocation.Hand);
        veiler.Controller = 1;
        BeginLink(veiler, veiler.Id * 16);
        duel.AddCard(CardLocation.Grave, veiler, 1, 0, veiler.Position, veiler.Id);
        duel.CurrentChainInfo.Last().Targets.Add(champion);
        duel.SolvingChainIndex = 2;
        typeof(ClientCard).GetProperty("Disabled").SetValue(champion, 1, null);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        Check(!ai.HaveSelectedCards() && bot.HasInGraveyard(Id.Captain) && champion.Overlays.Contains(Id.GungHo),
            "Veiler leaves the grave trigger and Captain available");
        duel.Turn = 3;
        duel.Phase = DuelPhase.Draw;
        OpposingMain();
        duel.RemoveCard(CardLocation.MonsterZone, champion, 0, 0);
        ai.OnMove(champion, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Grave);
        champion.RawOverlays.Clear();
        duel.AddCard(CardLocation.Grave, champion, 0, bot.Graveyard.Count, champion.Position, champion.Id);
        duel.AddCard(CardLocation.Grave, gung, 0, bot.Graveyard.Count, gung.Position, gung.Id);
        Check(ChainOffer(gung, 0), "Trigger Gung-Ho after Champion leaves the field");
        BeginLink(gung, Id.GungHo * 16);
        if (scenario == "Veiler")
        {
            BeginLink(sifr, Id.Sifr * 16);
            duel.SolvingChainIndex = 2;
            duel.NegatedChainIndexList.Add(1);
            ai.OnChainSolved(2);
            FinishChain();
            Check(bot.HasInGraveyard(Id.Captain) && !ai.HaveSelectedCards(), "No phantom Captain after Sifr");
        }
        else
        {
            duel.SolvingChainIndex = 1;
            Check(ai.OnSelectCard(new[] { captain }, 1, 1, HintMsg.SpSummon, false).Single() == captain,
                "Revive the offered Captain if Gung-Ho resolves");
            ai.OnChainSolved(1);
            FinishChain();
        }
    }

    private static void TyrantBattle(string scenario)
    {
        const int tyrantId = 11443677, whiteDragon = 89631139, sifrId = 26268488, majestyId = 43219114;
        Start(2);
        ClientField enemy = duel.Fields[1];
        ClientCard tyrant = Opponent(tyrantId, 0);
        ClientCard sifr = scenario == "no Sifr" ? null : Opponent(sifrId, 1, true);
        ClientCard ultimate = Opponent(89604813, 2, true);
        bool grave = scenario == "grave" || scenario == "pass";
        ClientCard safer = scenario == "pass" ? null
            : Opponent(grave || scenario == "unknown" ? Id.Dragite : whiteDragon, 3, true);
        if (grave) duel.AddCard(CardLocation.Grave, whiteDragon, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "unknown") duel.AddCard(CardLocation.Hand, 0, 1, 0, 0);
        if (scenario != "no trap" && scenario != "replay")
            duel.AddCard(CardLocation.Grave, majestyId, 1, enemy.Graveyard.Count, (int)CardPosition.FaceUpAttack);
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(tyrant, 1, null);
        if (scenario == "disabled Sifr") typeof(ClientCard).GetProperty("Disabled").SetValue(sifr, 1, null);
        if (scenario == "Necrovalley") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "full")
            for (int i = 0; i < 5; i++) duel.AddCard(CardLocation.SpellZone, 0, 1, i, (int)CardPosition.FaceDownDefence);
        if (scenario == "lethal") enemy.LifePoints = 100;
        if (scenario == "survives") enemy.LifePoints = 101;
        if (scenario == "spent" || scenario == "other copy" || scenario == "flip" || scenario == "new turn")
            ResolveSetup(scenario == "other copy" ? Opponent(tyrantId, 4) : tyrant, 0);
        if (scenario == "other copy")
        {
            ClientCard other = enemy.MonsterZone[4];
            duel.RemoveCard(CardLocation.MonsterZone, other, 1, 4);
            duel.AddCard(CardLocation.Grave, other, 1, enemy.Graveyard.Count, other.Position, other.Id);
            ai.OnMove(other, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        }
        if (scenario == "flip")
        {
            int before = tyrant.Position;
            tyrant.Position = (int)CardPosition.FaceDownDefence;
            ai.OnPosChange(tyrant, before, tyrant.Position);
            tyrant.Position = before;
            ai.OnPosChange(tyrant, (int)CardPosition.FaceDownDefence, before);
        }
        if (scenario == "new turn")
        {
            duel.Turn = 4;
            ai.OnNewTurn();
        }
        duel.AddCard(CardLocation.SpellZone, Id.Golgonda, 0, 5, (int)CardPosition.FaceUpAttack);
        ClientCard gung = Body(Id.GungHo, 1);
        typeof(ClientCard).GetProperty("Attack").SetValue(gung, gung.Attack + 1000, null);
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        if (scenario == "stock" || scenario == "reversed")
        {
            duel.BattlePhase.AttackableCards.Add(Body(Id.Champion, 0));
            duel.BattlePhase.AttackableCards.Add(Body(Id.Regulus, 2));
        }
        duel.BattlePhase.AttackableCards.Add(gung);
        for (int i = 0; i < duel.BattlePhase.AttackableCards.Count; i++)
            duel.BattlePhase.AttackableCards[i].ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = i;
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        if (scenario == "pass")
        {
            Check(attack.Action == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                "Pass when the only winning attack would let Tyrant set Majesty");
            return;
        }
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && duel.BattlePhase.AttackableCards[attack.Index] == gung,
            "Lead with Golgonda's 3500 ATK Gung-Ho, " + scenario);
        if (scenario == "replay") duel.AddCard(CardLocation.Grave, majestyId, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "cancel" || scenario == "mandatory")
        {
            var forced = ai.OnSelectCard(new[] { tyrant }, 1, 1, HintMsg.AttackTarget, scenario == "cancel");
            if (scenario == "mandatory") Check(forced.Single() == tyrant, "Respect the only mandatory attack target");
            else Check(forced.Count == 0 && ai.OnSelectBattleCmd(duel.BattlePhase).Action == BattlePhaseAction.BattleAction.ToMainPhaseTwo,
                "Cancel the newly restricted attack once without retrying it");
            return;
        }
        bool avoid = scenario == "stock" || scenario == "reversed" || scenario == "survives" || scenario == "grave"
            || scenario == "other copy" || scenario == "flip" || scenario == "new turn" || scenario == "replay";
        var offers = new[] { tyrant, ultimate, sifr, safer }.Where(c => c != null).ToList();
        if (scenario == "reversed") offers.Reverse();
        Check(ai.OnSelectCard(offers, 1, 1, HintMsg.AttackTarget, true).Single() == (avoid ? safer : tyrant),
            (avoid ? "Avoid resetting Majesty" : "Keep the winning attack on Tyrant") + ", " + scenario);
        if (scenario != "stock") return;
        duel.BattlePhase.AttackableCards.Remove(gung);
        gung.Attacked = true;
        Check(ai.OnSelectBattleCmd(duel.BattlePhase).Action == BattlePhaseAction.BattleAction.Attack
            && ai.OnSelectCard(offers, 1, 1, HintMsg.AttackTarget, true).Single() == safer,
            "Follow up on the same 2500 DEF Blue-Eyes after Sifr protected it once");
    }

    private static void GolgondaAfterZexal(string scenario)
    {
        // Zexal detached Gung-Ho, then left by effect. Champion, Gung-Ho
        // and Golgonda can all trigger on the following Draw Phase chain.
        Start(3, Id.Golgonda, Id.Fraktall);
        duel.Phase = DuelPhase.Draw;
        OpposingMain();
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard champion = Body(Id.Champion, 0);
        ClientCard gung = ExtraGrave(Id.GungHo);
        ExtraGrave(Id.Zexal);
        ExtraGrave(Id.Broadbull);
        ClientCard ultimate = Opponent(89604813, 3);
        typeof(ClientCard).GetProperty("Attack").SetValue(ultimate, 4500, null);
        ClientCard sifr = scenario == "sole" ? null : Opponent(Id.Sifr, 1);
        ClientCard tyrant = scenario == "sole" || scenario == "no Tyrant" ? null : Opponent(Id.Tyrant, 2);
        if (scenario != "no trap") duel.AddCard(CardLocation.Grave, Id.Majesty, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "unknown") duel.AddCard(CardLocation.Hand, 0, 1, 0, 0);
        else duel.AddCard(CardLocation.Grave, Id.BlueEyes, 1, duel.Fields[1].Graveyard.Count, (int)CardPosition.FaceUpAttack);
        if (scenario == "spent") ResolveSetup(tyrant, 0);
        var offers = new[] { sifr, tyrant, ultimate }.Where(c => c != null).ToList();
        if (scenario == "reversed") offers.Reverse();
        if (scenario != "no removal")
        {
            Check(ChainOffer(champion, 2), "Accept Champion's pending removal, " + scenario);
            BeginLink(champion, Id.Champion * 16 + 2);
            Check(ai.OnSelectCard(offers.Concat(new[] { champion, field }).ToList(), 1, 1, HintMsg.Target, false).Single() == ultimate,
                "Reserve Champion for the boosted Ultimate Spirit Dragon");
            duel.CurrentChainInfo.Last().Targets.Add(ultimate);
            duel.ChainTargets.Add(ultimate);
        }
        Check(ChainOffer(gung, 0), "Retain the intervening Gung-Ho trigger");
        BeginLink(gung, Id.GungHo * 16);
        Check(ChainOffer(field, 1), "Accept Golgonda's attack restriction, " + scenario);
        BeginLink(field, Id.Golgonda * 16 + 1);
        ClientCard expected = scenario == "sole" || scenario == "no removal" ? ultimate
            : scenario == "stock" || scenario == "reversed" ? tyrant : sifr;
        ClientCard target = ai.OnSelectCard(offers, 1, 1, HintMsg.Faceup, false).Single();
        Check(target == expected && !ai.HaveSelectedCards(), "Use Golgonda on " + expected.Name + ", " + scenario);
        if (scenario != "stock") return;
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.SolvingChainIndex = 3;
        ai.OnChainSolved(3);
        duel.SolvingChainIndex = 2;
        ClientCard captain = DeckCard(Id.Captain);
        Check(ai.OnSelectCard(new[] { captain }, 1, 1, HintMsg.SpSummon, false).Single() == captain,
            "Resolve Gung-Ho's Captain summon independently of both targets");
        duel.AddCard(CardLocation.MonsterZone, captain, 0, 1, captain.Position, captain.Id);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectOption(new[] { Id.Champion * 16 + 3, Id.Champion * 16 + 4 }) == 1
            && duel.CurrentChainInfo[0].Targets.Single() == ultimate && !ai.HaveSelectedCards(),
            "Keep Champion's original return-to-hand option on Ultimate");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void HoldZexal(string scenario, bool hold)
    {
        const int deepEyes = 67886895, spiritLink = 42097666, bingo = 93437091;
        bool own = scenario == "our draw" || scenario == "tag" || scenario == "pending";
        Start(own ? 4 : 3);
        duel.Player = own ? 0 : 1;
        duel.Phase = scenario == "tag" ? DuelPhase.Standby : scenario == "draw" || scenario == "our draw"
            ? DuelPhase.Draw : DuelPhase.Main1;
        ai.OnNewPhase();
        ClientCard zexal = Body(Id.Zexal, 1);
        zexal.Position = (int)CardPosition.FaceUpDefence;
        typeof(ClientCard).GetProperty("Defense").SetValue(zexal, 4500, null);
        zexal.RawOverlays.Add(Id.Broadbull);
        if (scenario != "pending") zexal.RawOverlays.Add(Id.GungHo);
        ClientCard regulus = Body(Id.Regulus, 2);
        ClientCard champion = scenario == "no Champion" ? ExtraGrave(Id.Champion) : Body(Id.Champion, 3);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        Opponent(Id.Tyrant, 2);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 3, !own);
        if (scenario == "tie") typeof(ClientCard).GetProperty("Attack").SetValue(sifr, 4500, null);
        if (scenario == "disabled Sifr" || scenario == "disabled Ultimate" || scenario == "disabled Zexal")
            typeof(ClientCard).GetProperty("Disabled").SetValue(scenario == "disabled Sifr" ? sifr
                : scenario == "disabled Ultimate" ? ultimate : zexal, 1, null);
        if (scenario == "spent Sifr" || scenario == "spent Ultimate" || scenario == "reset")
        {
            // The dragon attempted to stop Champion. A negated response
            // spends its use without giving Ultimate Spirit an ATK boost.
            BeginLink(champion, Id.Champion * 16 + 2);
            duel.CurrentChainInfo.Last().Targets.Add(Opponent(Id.BlueEyes, 4));
            BeginLink(scenario == "spent Sifr" ? sifr : ultimate,
                scenario == "spent Sifr" ? Id.Sifr * 16 : Id.UltimateSpirit * 16 + 1);
            duel.NegatedChainIndexList.Add(2);
            duel.SolvingChainIndex = 1;
            duel.RemoveCard(CardLocation.MonsterZone, duel.Fields[1].MonsterZone[4], 1, 4);
            ai.OnChainSolved(1);
            FinishChain();
            if (scenario == "reset")
            {
                duel.Turn++;
                duel.Player = 0;
                ai.OnNewTurn();
                ai.OnNewPhase();
            }
        }
        if (scenario == "pending")
        {
            // Tally detached Gung-Ho. Sifr answered its trigger on link three.
            BeginLink(champion, Id.Champion * 16 + 2);
            duel.CurrentChainInfo.Last().Targets.Add(sifr);
            BeginLink(ExtraGrave(Id.GungHo), Id.GungHo * 16);
            BeginLink(sifr, Id.Sifr * 16);
        }
        else if (scenario == "Sage") BeginLink(Opponent(Id.Sage, 0));
        else if (scenario == "tag" || scenario == "link")
        {
            ClientCard spirit = scenario == "tag" ? Opponent(Id.SpiritDragon, 0) : Opponent(spiritLink, 6);
            BeginLink(spirit, spirit.Id * 16 + (scenario == "tag" ? 1 : 2));
            duel.RemoveCard(CardLocation.MonsterZone, spirit, 1, spirit.Sequence);
            duel.AddCard(CardLocation.Grave, spirit, 1, 0, spirit.Position, spirit.Id);
        }
        else if (scenario == "Maiden")
        {
            Opponent(Id.BlueEyes, 4);
            duel.AddCard(CardLocation.Grave, Id.Maiden, 1, 0, (int)CardPosition.FaceUpAttack);
            BeginLink(duel.Fields[1].Graveyard.Single(), Id.Maiden * 16 + 1);
        }
        else if (scenario == "paid" || scenario == "unknown")
        {
            // The announced search pays this exact card. An unrelated public copy is insufficient.
            bool paid = scenario == "paid";
            ClientCard source = Make(paid ? deepEyes : 0, CardLocation.Hand);
            source.Controller = 1;
            BeginLink(source, paid ? deepEyes * 16 : -1);
            duel.AddCard(CardLocation.Grave, paid ? source : Make(deepEyes, CardLocation.Grave),
                1, 0, (int)CardPosition.FaceUpAttack, deepEyes);
        }
        else
        {
            int id = scenario == "target" ? Id.InfiniteImpermanence : scenario == "Majesty" ? Id.Majesty
                : scenario == "Bingo" ? bingo : Id.TrueLight;
            duel.AddCard(CardLocation.Grave, Id.BlueEyes, 1, 0, (int)CardPosition.FaceUpAttack);
            duel.AddCard(CardLocation.SpellZone, id, 1, 2, (int)CardPosition.FaceUpAttack);
            // True Light's card activation has no description. Its separate
            // face-up effect uses string offset zero.
            int desc = id == Id.Majesty || id == Id.TrueLight && scenario != "card activation" ? id * 16 : 0;
            BeginLink(duel.Fields[1].SpellZone[2], desc);
            if (scenario == "target") duel.CurrentChainInfo.Last().Targets.Add(zexal);
        }
        bool single = scenario == "paid" || scenario == "unknown" || scenario == "Maiden";
        var offers = single ? new[] { regulus } : new[] { regulus, zexal };
        if (scenario == "reversed" || scenario == "pending") Array.Reverse(offers);
        int index = ai.OnSelectChain(offers, offers.Select(c => c.Id * 16 + 1).ToArray(), new bool[offers.Length]);
        Check(index == (hold ? -1 : Array.IndexOf(offers, regulus)) && !ai.HaveSelectedCards(),
            (hold ? "Save Regulus and Zexal against Blue-Eyes setup, " : "Keep the Regulus response, ") + scenario);
        if (scenario != "pending") return;
        BeginLink(regulus, Id.Regulus * 16 + 1);
        Check(ai.OnSelectCard(new[] { regulus }, 1, 1, HintMsg.ToGrave, false).Single() == regulus,
            "Pay Regulus against the pending Sifr");
        duel.RemoveCard(CardLocation.MonsterZone, regulus, 0, regulus.Sequence);
        duel.AddCard(CardLocation.Grave, regulus, 0, bot.Graveyard.Count, regulus.Position, regulus.Id);
        BeginLink(ultimate, Id.UltimateSpirit * 16 + 1);
        Check(ChainOffer(zexal, 1) && !ai.HaveSelectedCards(), "Use Zexal on link six over Ultimate Spirit");
    }

    private static void ZexalControl(string scenario)
    {
        Start(4);
        ClientCard zexal = Body(Id.Zexal, 1);
        zexal.RawOverlays.Add(Id.Broadbull);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        ClientCard tyrant = Opponent(Id.Tyrant, 2);
        ClientCard ultimate = Opponent(Id.UltimateSpirit, 3);
        ClientCard other = Opponent(scenario == "same name" ? Id.Sifr : Id.BlueEyes, 4);
        ClientCard first = Opponent(63436931, 0, true);
        BeginLink(Body(Id.Champion, 3), Id.Champion * 16 + 2);
        duel.CurrentChainInfo.Last().Targets.Add(sifr);
        BeginLink(ExtraGrave(Id.GungHo), Id.GungHo * 16);
        BeginLink(sifr, Id.Sifr * 16);
        ClientCard regulus = Body(Id.Regulus, 2);
        BeginLink(regulus, Id.Regulus * 16 + 1);
        duel.RemoveCard(CardLocation.MonsterZone, regulus, 0, regulus.Sequence);
        duel.AddCard(CardLocation.Grave, regulus, 0, bot.Graveyard.Count, regulus.Position, regulus.Id);
        BeginLink(ultimate, Id.UltimateSpirit * 16 + 1);
        BeginLink(zexal, Id.Zexal * 16 + 1);
        int control = duel.CurrentChainInfo.Count;
        ClientCard material = Make(Id.Broadbull, CardLocation.Overlay);
        Check(ai.OnSelectCard(new[] { material }, 1, 1, HintMsg.RemoveXyz, false).Single() == material
            && !ai.HaveSelectedCards(), "Pay Zexal's last material before choosing control, " + scenario);
        zexal.RawOverlays.Clear();
        if (scenario == "negated") duel.NegatedChainIndexList.Add(1);
        if (scenario == "resolved")
        {
            // Sifr protected Ultimate from Drident on the higher link.
            ClientCard drident = Body(Id.Drident, 4);
            drident.RawOverlays.Add(Id.Ratpier);
            BeginLink(drident, Id.Drident * 16 + 1);
            drident.RawOverlays.Clear();
            duel.AddCard(CardLocation.Grave, Id.Ratpier, 0, bot.Graveyard.Count, (int)CardPosition.FaceUpAttack);
            duel.CurrentChainInfo.Last().Targets.Add(ultimate);
            duel.SolvingChainIndex = control + 1;
            ai.OnChainSolved(control + 1);
        }
        duel.SolvingChainIndex = control;
        var offers = scenario == "only" ? new[] { sifr } : new[] { first, sifr, tyrant, ultimate, other };
        if (scenario == "reversed") Array.Reverse(offers);
        if (scenario == "queued") ai.SelectCard(tyrant);
        int hint = scenario == "different hint" ? HintMsg.Target : HintMsg.Control;
        ClientCard expected = scenario == "same name" ? other : scenario == "queued" ? tyrant
            : scenario == "stock" || scenario == "reversed" || scenario == "resolved" ? ultimate : sifr;
        ClientCard selected = ai.OnSelectCard(offers, 1, 1, hint, false).Single();
        Check(selected == expected && !ai.HaveSelectedCards() && duel.CurrentChainInfo[0].Targets.Single() == sifr,
            "Take " + expected.Name + " with Zexal and preserve the lower target, " + scenario);
    }

    private static void ShieldGolgonda(string scenario)
    {
        // Sifr stopped Regulus and destroyed Gung-Ho. Ultimate Spirit can
        // answer a field activation, but not a Gung-Ho trigger from the GY.
        Start(2, Id.Golgonda, Id.Fraktall);
        bot.LifePoints = 8000;
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard champion = Body(Id.Champion, 3);
        ClientCard sifr = Opponent(Id.Sifr, 1);
        ClientCard tyrant = Opponent(Id.Tyrant, 2);
        ClientCard ultimate = Opponent(89604813, 3, true);
        duel.AddCard(CardLocation.Grave, Id.Majesty, 1, 0, (int)CardPosition.FaceUpAttack);
        duel.AddCard(CardLocation.Grave, Id.BlueEyes, 1, 1, (int)CardPosition.FaceUpAttack);
        if (scenario == "reset") ResolveSetup(ultimate, 1);
        duel.Turn = 3;
        duel.Phase = DuelPhase.Draw;
        OpposingMain();
        if (scenario != "live Sifr") ResolveSetup(sifr, 0);
        bool pending = scenario == "pending";
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(ultimate, 1, null);
        if (scenario == "spent" || pending)
        {
            ResolveSetup(ultimate, 1);
            typeof(ClientCard).GetProperty("Attack").SetValue(ultimate, 4500, null);
        }
        if (!pending) LeaveHand(Id.Fraktall, CardLocation.MonsterZone, 4).Position = (int)CardPosition.FaceUpDefence;
        ClientCard gung = ExtraGrave(Id.GungHo);
        var targets = new[] { sifr, tyrant, ultimate };
        if (pending)
        {
            Check(ai.OnSelectChain(new[] { gung, field, champion },
                new[] { Id.GungHo * 16, Id.Golgonda * 16 + 1, Id.Champion * 16 + 2 },
                new[] { false, false, false }, 32768) == 2, "Keep Champion first when all three triggers are offered");
            BeginLink(champion, Id.Champion * 16 + 2);
            Check(ai.OnSelectCard(targets, 1, 1, HintMsg.Target, false).Single() == ultimate,
                "Champion still claims the boosted Ultimate Spirit");
            duel.CurrentChainInfo.Last().Targets.Add(ultimate);
            duel.ChainTargets.Add(ultimate);
        }
        var cards = new[] { gung, field };
        var descs = new[] { Id.GungHo * 16, Id.Golgonda * 16 + 1 };
        if (scenario == "reversed")
        {
            Array.Reverse(cards);
            Array.Reverse(descs);
            Array.Reverse(targets);
        }
        bool protect = scenario == "stock" || scenario == "reversed" || scenario == "reset";
        int index = ai.OnSelectChain(cards, descs, new[] { false, false }, pending ? 0 : 32768);
        Check(index == Array.IndexOf(cards, protect ? field : gung) && !ai.HaveSelectedCards(),
            (protect ? "Protect Golgonda with Gung-Ho's grave trigger" : "Keep Gung-Ho first") + ", " + scenario);
        if (!protect) return;
        BeginLink(field, Id.Golgonda * 16 + 1);
        ClientCard target = ai.OnSelectCard(targets, 1, 1, HintMsg.Faceup, false).Single();
        Check(target == tyrant && !ai.HaveSelectedCards(), "Keep Tyrant from resetting Majesty, " + scenario);
        duel.CurrentChainInfo.Last().Targets.Add(target);
        Check(ai.OnSelectChain(new[] { gung }, new[] { Id.GungHo * 16 }, new[] { false }, 0) == 0,
            "Chain Gung-Ho from the GY over Golgonda");
        BeginLink(gung, Id.GungHo * 16);
        duel.SolvingChainIndex = 2;
        ClientCard captain = DeckCard(Id.Captain);
        Check(ai.OnSelectCard(new[] { captain }, 1, 1, HintMsg.SpSummon, false).Single() == captain,
            "Keep Captain's summon on Gung-Ho's own link");
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (scenario == "reversed") Array.Reverse(positions);
        CardPosition position = ai.OnSelectPosition(Id.Captain, positions);
        Check(position == CardPosition.FaceUpDefence && !ai.HaveSelectedPosition(),
            "Defend Captain summoned by Gung-Ho on the opponent's turn, " + scenario);
        duel.AddCard(CardLocation.MonsterZone, captain, 0, 1, (int)position, captain.Id);
        ai.OnChainSolved(2);
        duel.SolvingChainIndex = 1;
        Check(duel.CurrentChainInfo[0].Targets.Single() == target && !ai.HaveSelectedCards(),
            "Preserve the field target after resolving Gung-Ho");
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void CaptainPosition(string scenario)
    {
        Start(2);
        if (scenario != "own turn") OpposingMain();
        ClientCard gung = ExtraGrave(Id.GungHo);
        BeginLink(gung, Id.GungHo * 16);
        duel.SolvingChainIndex = 1;
        var positions = new[] { CardPosition.FaceUpAttack, CardPosition.FaceUpDefence };
        if (scenario == "forced") positions = new[] { CardPosition.FaceUpAttack };
        if (scenario == "queued") ai.SelectPosition(CardPosition.FaceUpAttack);
        if (scenario == "reset")
        {
            Check(ai.OnSelectPosition(Id.Captain, positions) == CardPosition.FaceUpDefence,
                "Gung-Ho can defend Captain before the turn changes");
            ai.OnChainSolved(1);
            FinishChain();
            duel.Player = 0;
            duel.Turn++;
            ai.OnNewTurn();
            ai.OnNewPhase();
        }
        Check(ai.OnSelectPosition(Id.Captain, positions) == CardPosition.FaceUpAttack && !ai.HaveSelectedPosition(),
            "Keep Captain's attack choice, " + scenario);
    }

    private static void GolgondaWithoutChampion(string scenario)
    {
        // A face-up Xyz left by effect. There is no lower Champion return.
        Start(2, Id.Golgonda);
        bot.LifePoints = 8000;
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ExtraGrave(Id.GungHo);
        ClientField enemy = duel.Fields[1];
        ClientCard sifr = Opponent(Id.Sifr, 1, scenario != "lethal" && scenario != "attack");
        ClientCard tyrant = Opponent(Id.Tyrant, 2, scenario == "defense");
        if (scenario == "reset") ResolveSetup(tyrant, 0);
        if (scenario != "own turn")
        {
            duel.Turn = 3;
            duel.Phase = DuelPhase.Draw;
            OpposingMain();
        }
        if (scenario == "lethal") bot.LifePoints = sifr.Attack;
        if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(tyrant, 1, null);
        if (scenario == "spent") ResolveSetup(tyrant, 0);
        if (scenario != "no trap") duel.AddCard(CardLocation.Grave, Id.Majesty, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "unknown") duel.AddCard(CardLocation.Hand, 0, 1, 0, 0);
        else duel.AddCard(CardLocation.Grave, Id.BlueEyes, 1, enemy.Graveyard.Count, (int)CardPosition.FaceUpAttack);
        if (scenario == "full")
            for (int i = 0; i < 5; i++) duel.AddCard(CardLocation.SpellZone, 0, 1, i, (int)CardPosition.FaceDownDefence);
        if (scenario == "Necrovalley") duel.AddCard(CardLocation.SpellZone, Id.Necrovalley, 1, 5, (int)CardPosition.FaceUpAttack);
        Check(ChainOffer(field, 1), "Accept the separate Golgonda restriction, " + scenario);
        BeginLink(field, Id.Golgonda * 16 + 1);
        var offers = scenario == "unoffered" ? new[] { sifr } : new[] { sifr, tyrant };
        if (scenario == "reversed") Array.Reverse(offers);
        bool restrict = scenario == "stock" || scenario == "reversed" || scenario == "reset" || scenario == "attack";
        ClientCard expected = restrict ? tyrant : sifr;
        ClientCard target = ai.OnSelectCard(offers, 1, 1, HintMsg.Faceup, false).Single();
        Check(target == expected && !ai.HaveSelectedCards(), "Use Golgonda without Champion on " + expected.Name + ", " + scenario);
        duel.CurrentChainInfo.Last().Targets.Add(target);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void TallyRecovery()
    {
        foreach (int loaded in new[] { 1, 2, 0 })
        {
            Start(3, Id.Tally);
            ClientCard spell = LeaveHand(Id.Tally, CardLocation.Grave);
            ClientCard champion = Body(Id.Champion, 0);
            ClientCard enemy = Opponent(loaded == 2 ? Id.Drident : Id.Fraktall, 1);
            if (loaded == 1) champion.RawOverlays.Add(Id.Merrymaker);
            if (loaded == 2) enemy.RawOverlays.Add(Id.Ratpier);
            if (loaded == 0)
            {
                // No legal activation in this state. Check the predicate without offering a packet.
                ai.Executor.SetCard(ExecutorType.Activate, spell, Id.Tally * 16 + 3);
                MethodInfo predicate = ai.Executor.GetType().GetMethod("TallyEffect", BindingFlags.NonPublic | BindingFlags.Instance);
                Check(!(bool)predicate.Invoke(ai.Executor, null), "Do not count a spent Champion as a Tally recovery target");
                continue;
            }
            MainPhase menu = Menu();
            OfferEffect(menu, spell, Id.Tally * 16 + 3);
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, loaded == 2
                ? "Recover Tally by detaching an opposing Xyz material"
                : "Recover Tally and enable the Champion detach trigger");
        }
    }

    private static void OpposingMain()
    {
        duel.Player = 1;
        ai.OnNewTurn();
        ai.OnNewPhase();
    }

    private static void PreserveZexal(int count, bool targeted)
    {
        Start(2, Id.Hammer, Id.Nervall, Id.Kitt, Id.SpringKitt, Id.Fraktall);
        OpposingMain();
        ClientCard hammer = LeaveHand(Id.Hammer, CardLocation.SpellZone);
        hammer.Position = (int)CardPosition.FaceDownDefence;
        foreach (int id in new[] { Id.Nervall, Id.Kitt, Id.SpringKitt, Id.Fraktall })
            LeaveHand(id, CardLocation.Grave);
        ClientCard zexal = Body(Id.Zexal, 0);
        zexal.RawOverlays.Add(Id.Twins);
        ClientCard captain = Body(Id.Captain, 1);
        ClientCard drident = Body(Id.Drident, 2);
        drident.RawOverlays.Add(Id.Ratpier);
        ClientCard martyr = Opponent(59138498, 0);
        if (count > 1) Opponent(Id.Fraktall, 1);
        BeginLink(martyr, martyr.Id * 16);
        zexal.RawOverlays.Clear();
        BeginLink(zexal, Id.Zexal * 16 + 1);
        if (targeted)
        {
            ClientCard removal = Make(5318639, CardLocation.SpellZone);
            UpdateStats(removal);
            removal.Controller = 1;
            duel.Fields[1].SpellZone[0] = removal;
            BeginLink(removal, 0);
            duel.ChainTargets.Add(hammer);
            duel.LastChainTargets.Add(hammer);
        }
        Check(ChainOffer(hammer, 0) == (targeted || count > 1),
            "Preserve Hammer during a Zexal steal unless targeted or another enemy remains");
        if (targeted) return;
        Check(ChainOffer(captain, 1) == (count > 1), "Captain leaves the last monster for Zexal");
        Check(ChainOffer(drident, 0) == (count > 1), "Drident leaves the last monster for Zexal");
    }

    private static void PreserveRemoval(bool championFirst, int count)
    {
        Start(2);
        OpposingMain();
        ClientCard champion = Body(Id.Champion, 0);
        ClientCard shuraig = Body(Id.Shuraig, 1);
        ClientCard backrow = Make(Id.Tenki, CardLocation.SpellZone);
        UpdateStats(backrow);
        backrow.Controller = 1;
        duel.Fields[1].SpellZone[0] = backrow;
        if (count > 1) Opponent(Id.Fraktall, 0);
        if (championFirst)
        {
            BeginLink(champion, Id.Champion * 16 + 2);
            duel.ChainTargets.Add(backrow);
            Check(ChainOffer(shuraig, 0) == (count > 1), "Shuraig avoids competing with Champion for the last opposing card");
        }
        else
        {
            BeginLink(shuraig, Id.Shuraig * 16);
            Check(ChainOffer(champion, 2) == (count > 1), "Champion leaves the last opposing card for Shuraig");
        }
    }

    private static void DridentTiming(int id, bool worthwhile)
    {
        Start(2);
        OpposingMain();
        ClientCard drident = Body(Id.Drident, 0);
        drident.RawOverlays.Add(Id.Ratpier);
        if (id == 0)
            Opponent(Id.Fraktall, 0);
        else
        {
            ClientCard spell = Make(id, CardLocation.SpellZone);
            UpdateStats(spell);
            spell.Controller = 1;
            duel.Fields[1].SpellZone[0] = spell;
            BeginLink(spell);
        }
        Check(ChainOffer(drident, 0) == worthwhile, "Drident checks whether the face-up card will stay on the field " + id);
    }

    private static void InterruptionTiming()
    {
        PreserveZexal(1, false);
        PreserveZexal(1, true);
        PreserveZexal(2, false);
        PreserveRemoval(false, 1);
        PreserveRemoval(false, 2);
        PreserveRemoval(true, 1);
        PreserveRemoval(true, 2);
        DridentTiming(56465981, false);
        DridentTiming(Id.Tenki, true);
        DridentTiming(0, true);
    }

    private static void ElfRoom(int empty, bool stealing, bool reserveHammer)
    {
        Start(2, Id.Hammer, Id.Nervall, Id.Kitt, Id.SpringKitt);
        OpposingMain();
        ClientCard elf = Body(Id.Elf, 5);
        ClientCard zexal = Body(Id.Zexal, 1);
        Body(Id.Champion, 2);
        Body(Id.Regulus, 3);
        if (empty == 1) Body(Id.Captain, 4);
        ClientCard ferrijit = Make(Id.Ferrijit, CardLocation.Grave);
        UpdateStats(ferrijit);
        bot.Graveyard.Add(ferrijit);
        if (reserveHammer)
        {
            LeaveHand(Id.Hammer, CardLocation.SpellZone).Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { Id.Nervall, Id.Kitt, Id.SpringKitt })
                LeaveHand(id, CardLocation.Grave);
        }
        ClientCard martyr = Opponent(59138498, 0);
        BeginLink(martyr, martyr.Id * 16);
        if (stealing) BeginLink(zexal, Id.Zexal * 16 + 1);
        bool room = empty > (stealing ? 1 : 0) + (reserveHammer ? 1 : 0);
        Check(ChainOffer(elf, 0) == room,
            "Elf reserves main zones for pending Zexal and a live Hammer, empty " + empty
            + ", stealing " + stealing + ", Hammer " + reserveHammer);
    }

    private static void DistinctRemoval(int pending, int monsters)
    {
        Start(2);
        OpposingMain();
        ClientCard champion = Body(Id.Champion, 0);
        champion.RawOverlays.Add(Id.Merrymaker);
        ClientCard shuraig = Body(Id.Shuraig, 1);
        ClientCard captain = Body(Id.Captain, 2);
        ClientCard drident = Body(Id.Drident, 3);
        drident.RawOverlays.Add(Id.Ratpier);
        ClientCard high = Opponent(Id.Regulus, 0);
        ClientCard low = monsters == 2 ? Opponent(Id.Kitt, 1) : null;
        if (pending != Id.Champion)
            BeginLink(shuraig, Id.Shuraig * 16);
        if (pending != Id.Shuraig)
        {
            BeginLink(champion, Id.Champion * 16 + 2);
            duel.CurrentChainInfo.Last().Targets.Add(high);
            duel.ChainTargets.Add(high);
            duel.LastChainTargets.Add(high);
        }
        bool spare = monsters == 2 && pending != 0;
        Check(ChainOffer(drident, 0) == spare, "Drident counts removal already committed " + pending + " vs " + monsters);
        Check(ChainOffer(captain, 1) == spare, "Captain counts removal already committed " + pending + " vs " + monsters);
        if (!spare || pending != Id.Champion) return;
        BeginLink(captain, Id.Captain * 16 + 1);
        Check(ai.OnSelectCard(new[] { high, low }, 1, 1, HintMsg.Destroy, false).Single() == low,
            "Captain takes the other face-up monster instead of Champion's stronger target");
    }

    private static void ZexalAndBackrow()
    {
        Start(2);
        OpposingMain();
        ClientCard zexal = Body(Id.Zexal, 0);
        ClientCard drident = Body(Id.Drident, 1);
        drident.RawOverlays.Add(Id.Ratpier);
        ClientCard enemy = Opponent(59138498, 0);
        ClientCard spell = Make(Id.Tenki, CardLocation.SpellZone);
        UpdateStats(spell);
        spell.Controller = 1;
        duel.Fields[1].SpellZone[0] = spell;
        BeginLink(enemy, enemy.Id * 16);
        BeginLink(zexal, Id.Zexal * 16 + 1);
        Check(ChainOffer(drident, 0), "Allow destruction of a persistent spell during Zexal");
        BeginLink(drident, Id.Drident * 16);
        Check(ai.OnSelectCard(new[] { enemy, spell }, 1, 1, HintMsg.Destroy, false).Single() == spell,
            "Destroy the continuous spell and leave the lone monster for Zexal");
    }

    private static void ReserveInteractions()
    {
        ElfRoom(1, true, false);
        ElfRoom(1, false, false);
        ElfRoom(2, true, false);
        ElfRoom(2, true, true);
        DistinctRemoval(Id.Champion, 1);
        DistinctRemoval(Id.Shuraig, 1);
        DistinctRemoval(Id.Champion, 2);
        DistinctRemoval(0, 2);
        ZexalAndBackrow();
        BearbrummDiscard(true, false);
        BearbrummDiscard(false, true);
        BearbrummDiscard(false, false);
        BearbrummDiscard(true, true);
    }


    private static void BearbrummDiscard(bool tally, bool hammer)
    {
        int first = tally ? Id.Tally : Id.Hammer;
        int second = hammer ? Id.Hammer : Id.Tally;
        int[] hand = tally && hammer
            ? new[] { first, second, first, second, Id.AshBlossomJoyousSpring }
            : new[] { first, second, Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring };
        Start(1, hand);
        ClientCard bear = Body(Id.Bearbrumm, 5);
        bot.Banished.Add(Make(Id.Fraktall, CardLocation.Removed));
        BeginLink(bear, Id.Bearbrumm * 16);
        var offered = bot.Hand.AsEnumerable().Reverse().ToArray();
        var picks = ai.OnSelectCard(offered, 2, 2, HintMsg.Discard, false);
        var expected = new[] { tally ? Id.Tally : hammer ? Id.Hammer : Id.AshBlossomJoyousSpring,
            tally && hammer ? Id.Hammer : Id.InfiniteImpermanence };
        Check(picks.Count == 2 && picks.Distinct().Count() == 2 && picks.All(offered.Contains)
            && picks.Select(c => c.Id).OrderBy(id => id).SequenceEqual(expected.OrderBy(id => id)),
            "Bearbrumm retains singletons and spends duplicate Tally " + tally + " and Hammer " + hammer);
    }

    private static void ResolveShuraig(bool lowerChampion, bool onlyTarget, bool negated = false)
    {
        Start(2);
        OpposingMain();
        ClientCard champion = Body(Id.Champion, 0);
        ClientCard shuraig = Body(Id.Shuraig, 1);
        ClientCard high = Opponent(Id.Regulus, 0);
        ClientCard low = Opponent(Id.Kitt, 1);
        if (!lowerChampion) BeginLink(shuraig, Id.Shuraig * 16);
        BeginLink(champion, Id.Champion * 16 + 2);
        duel.CurrentChainInfo.Last().Targets.Add(high);
        duel.ChainTargets.Add(high);
        if (lowerChampion) BeginLink(shuraig, Id.Shuraig * 16);
        if (!lowerChampion) duel.NegatedChainIndexList.Add(2);
        if (negated) duel.NegatedChainIndexList.Add(1);
        duel.SolvingChainIndex = lowerChampion ? 2 : 1;
        if (onlyTarget) duel.Fields[1].MonsterZone[1] = null;
        var offers = onlyTarget ? new[] { high, champion, shuraig } : new[] { high, low, champion, shuraig };
        var chosen = ai.OnSelectCard(offers, 1, 1, HintMsg.Remove, false).Single();
        Check(chosen == (lowerChampion && !negated && !onlyTarget ? low : high),
            negated ? "Shuraig can banish the stronger target when the lower Champion link is negated"
                : "Shuraig avoids only unresolved lower links and can still banish the last opposing card");
    }

    private static ClientCard ExtraGrave(int id)
    {
        ClientCard card = bot.ExtraDeck.First(c => c.Id == id);
        bot.ExtraDeck.Remove(card);
        card.Location = CardLocation.Grave;
        bot.Graveyard.Add(card);
        return card;
    }

    private static void FollowUpRoom(bool testElf, bool hammer, bool gung)
    {
        Start(2, Id.Hammer, Id.Nervall, Id.Kitt, Id.SpringKitt);
        OpposingMain();
        ClientCard elf = Body(Id.Elf, 5);
        ClientCard zexal = Body(Id.Zexal, 1);
        ClientCard champion = Body(Id.Champion, 2);
        ClientCard enemy = Opponent(59138498, 0);
        ClientCard twins = ExtraGrave(Id.Twins);
        ExtraGrave(Id.Ferrijit);
        ExtraGrave(Id.Merrymaker);
        ClientCard rank = ExtraGrave(Id.GungHo);
        ClientCard trap = null;
        if (hammer)
        {
            trap = LeaveHand(Id.Hammer, CardLocation.SpellZone);
            trap.Position = (int)CardPosition.FaceDownDefence;
            foreach (int id in new[] { Id.Nervall, Id.Kitt, Id.SpringKitt })
                LeaveHand(id, CardLocation.Grave);
        }
        if (testElf)
        {
            BeginLink(enemy, enemy.Id * 16);
            BeginLink(zexal, Id.Zexal * 16 + 1);
            Check(ChainOffer(elf, 0) == !hammer, "Elf accounts for Zexal and the detached Twins before taking Hammer's space");
            return;
        }
        Body(Id.Regulus, 3);
        Body(Id.Ratpier, 4);
        if (gung) BeginLink(rank, Id.GungHo * 16);
        Check(ChainOffer(twins, 1) == (!hammer && !gung), "Twins leaves one zone for Gung-Ho or a live Hammer");
        if (hammer)
        {
            FinishChain();
            BeginLink(champion, Id.Champion * 16 + 2);
            duel.CurrentChainInfo.Last().Targets.Add(enemy);
            duel.ChainTargets.Add(enemy);
            Check(!ChainOffer(trap, 0), "Hammer waits when Champion claims the only opposing card");
        }
    }

    private static void WatchBattle(string condition, int life)
    {
        Start(7, Id.Kitt, Id.Watch, Id.Golgonda, Id.Tally, Id.Hammer);
        ClientCard field = LeaveHand(Id.Golgonda, CardLocation.SpellZone, 5);
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone);
        tally.Position = (int)CardPosition.FaceDownDefence;
        LeaveHand(Id.Hammer, CardLocation.SpellZone, 1).Position = (int)CardPosition.FaceDownDefence;
        ClientCard champion = Body(Id.Champion, 0);
        ClientCard enemy = Opponent(20001443, 0, condition == "defense");
        if (condition == "hidden")
        {
            enemy = new ClientCard(0, CardLocation.MonsterZone, 0, (int)CardPosition.FaceDownDefence) { Controller = 1 };
            duel.Fields[1].MonsterZone[0] = enemy;
        }
        if (condition == "Droll")
        {
            ClientCard droll = Make(94145021, CardLocation.Grave);
            droll.Controller = 1;
            duel.Fields[1].Graveyard.Add(droll);
            BeginLink(droll);
            duel.SolvingChainIndex = 1;
            ai.OnChainSolved(1);
            FinishChain();
        }
        if (condition == "last Rockey")
        {
            bot.SetInitialDeck(new[] { NamedCard.Get(Id.Rockey), NamedCard.Get(Id.Golgonda) });
            while (bot.Deck.Count > 2) bot.Deck.RemoveAt(bot.Deck.Count - 1);
        }
        duel.Fields[1].LifePoints = life;
        var menu = Menu();
        OfferEffect(menu, field, Id.Golgonda * 16);
        OfferHandEffect(menu, Id.Watch);
        OfferEffect(menu, tally, Id.Tally * 16);
        if (condition != "spent normal") Normal(menu, Id.Kitt);
        if (condition != "lethal")
        {
            // A different nonlethal search may still be useful. Isolate the finish predicate.
            ai.Executor.SetCard(ExecutorType.Activate, bot.Hand.Single(c => c.Id == Id.Watch), 0);
            var predicate = ai.Executor.GetType().GetMethod("WatchFinish", BindingFlags.NonPublic | BindingFlags.Instance);
            Check(predicate != null && !(bool)predicate.Invoke(ai.Executor, null), "Watch does not claim lethal with " + condition);
            return;
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Activate && move.Index == 1, "Use Watch before spending the normal summon on Kitt");
        ClientCard watch = LeaveHand(Id.Watch, CardLocation.SpellZone, 2);
        BeginLink(watch);
        duel.SolvingChainIndex = 1;
        Check(ai.OnSelectYesNo(Id.Watch * 16), "Use Watch's alternate effect with Golgonda");
        ClientCard rockey = DeckCard(Id.Rockey);
        Check(ai.OnSelectCard(new[] { DeckCard(Id.Captain), rockey }, 1, 1, HintMsg.AddToHand, false).Single() == rockey,
            "Watch finds Rockey for its 1800 attack");
        duel.AddCard(CardLocation.Hand, rockey, 0, bot.Hand.Count, rockey.Position, rockey.Id);
        ai.OnMove(rockey, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Hand);
        ClientCard captain = DeckCard(Id.Captain);
        Check(ai.OnSelectCard(new[] { DeckCard(Id.Brothers), captain }, 1, 1, HintMsg.ToGrave, false).Single() == captain,
            "Send Captain after adding Rockey");
        duel.AddCard(CardLocation.Grave, captain, 0, bot.Graveyard.Count, captain.Position, captain.Id);
        ai.OnMove(captain, 0, (int)CardLocation.Deck, 0, (int)CardLocation.Grave);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        Normal(menu, Id.Kitt, Id.Rockey);
        OfferEffect(menu, tally, Id.Tally * 16);
        move = ai.OnSelectIdleCmd(menu);
        Check(move.Action == Action.Summon && move.Index == 1, "Spend the normal summon on Rockey");
        rockey = LeaveHand(Id.Rockey, CardLocation.MonsterZone, 1);
        duel.SummoningCards.Add(rockey);
        duel.LastSummonPlayer = 0;
        ai.OnSummoning();
        duel.SummoningCards.Clear();
        menu = Menu();
        OfferEffect(menu, tally, Id.Tally * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase, "Enter battle through a lone attack-position Mo Ye");
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        champion.ActionIndex[1] = 0;
        rockey.ActionIndex[1] = 1;
        duel.BattlePhase.AttackableCards.Add(champion);
        duel.BattlePhase.AttackableCards.Add(rockey);
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        var target = ai.OnSelectCard(new[] { enemy }, 1, 1, HintMsg.AttackTarget, true);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && target.Single() == enemy,
            "Use the offered blocker as the first attack target");
        ClientCard attacker = attack.Index == 0 ? champion : rockey;
        ClientCard direct = attack.Index == 0 ? rockey : champion;
        Check(attacker.Attack > enemy.Attack, "First attacker clears Mo Ye");
        duel.Fields[1].LifePoints -= attacker.Attack - enemy.Attack;
        duel.Fields[1].MonsterZone[0] = null;
        duel.BattlePhase.AttackableCards.Remove(attacker);
        direct.CanDirectAttack = true;
        direct.ActionIndex[1] = 0;
        attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && attack.Index == 0
            && direct.Attack >= duel.Fields[1].LifePoints, "Finish with the remaining direct attacker");
    }

    private static void LateDecisions()
    {
        ResolveShuraig(true, false);
        ResolveShuraig(true, true);
        ResolveShuraig(false, false);
        FollowUpRoom(true, true, false);
        FollowUpRoom(true, false, false);
        FollowUpRoom(false, true, false);
        FollowUpRoom(false, false, true);
        FollowUpRoom(false, false, false);
        WatchBattle("lethal", 1900);
        WatchBattle("lethal", 2900);
        WatchBattle("insufficient damage", 2901);
        foreach (string condition in new[] { "defense", "hidden", "Droll", "spent normal", "last Rockey" })
            WatchBattle(condition, 1900);
    }

    private static void ChampionDuringBanish(bool search)
    {
        Start(3);
        ClientCard champion = Body(Id.Champion, 0);
        champion.RawOverlays.Add(Id.Merrymaker);
        ClientCard drident = Body(Id.Drident, 1);
        drident.RawOverlays.Add(Id.Broadbull);
        ClientCard arise = Opponent(48626373, 0);
        BeginLink(champion, Id.Champion * 16 + (search ? 1 : 2));
        if (!search)
        {
            duel.CurrentChainInfo.Last().Targets.Add(arise);
            duel.ChainTargets.Add(arise);
        }
        BeginLink(arise, arise.Id * 16 + 2);
        duel.CurrentChainInfo.Last().Targets.Add(drident);
        duel.ChainTargets.Add(drident);
        duel.LastChainTargets.Add(drident);
        Check(ChainOffer(drident, 0) == search, search
            ? "Drident can destroy Arise-Heart while Champion is only searching"
            : "Champion's removal already targets the sole Arise-Heart");
        if (!search) return;
        BeginLink(drident, Id.Drident * 16);
        Check(ai.OnSelectCard(new[] { champion, drident, arise }, 1, 1, HintMsg.Destroy, false).Single() == arise,
            "Drident spends its intervention on the opposing chain link");
    }

    private static void HammerReservation(int count, int enemies)
    {
        Start(2, Id.Hammer, Id.Nervall, Id.Kitt, Id.SpringKitt, Id.Fraktall);
        OpposingMain();
        ClientCard hammer = LeaveHand(Id.Hammer, CardLocation.SpellZone);
        hammer.Position = (int)CardPosition.FaceDownDefence;
        foreach (int id in new[] { Id.Nervall, Id.Kitt, Id.SpringKitt, Id.Fraktall }.Take(count))
            LeaveHand(id, CardLocation.Grave);
        ClientCard captain = Body(Id.Captain, 0);
        ClientCard drident = Body(Id.Drident, 1);
        drident.RawOverlays.Add(Id.Ratpier);
        Opponent(Id.Fraktall, 1);
        if (enemies == 2) Opponent(Id.Nervall, 0);
        if (count < 4)
        {
            duel.Phase = DuelPhase.End;
            ai.OnNewPhase();
        }
        Check(ChainOffer(hammer, 0), "Hammer commits with the required Tri-Brigade fuel " + count);
        hammer.Position = (int)CardPosition.FaceUpAttack;
        BeginLink(hammer, Id.Hammer * 16);
        foreach (ClientCard material in bot.Graveyard.ToList())
        {
            bot.Graveyard.Remove(material);
            material.Location = CardLocation.Removed;
            bot.Banished.Add(material);
            ai.OnMove(material, 0, (int)CardLocation.Grave, 0, (int)CardLocation.Removed);
        }
        bool spare = count < 4 || enemies > 1;
        Check(ChainOffer(captain, 1) == spare, "Captain checks the paid Hammer link for a pending Shuraig");
        Check(ChainOffer(drident, 0) == spare, "Drident checks the paid Hammer link for a pending Shuraig");
        FinishChain();
        Check(ChainOffer(captain, 1), "Captain is available again after the Hammer chain ends");
    }

    private static void PendingResponses()
    {
        ChampionDuringBanish(true);
        ChampionDuringBanish(false);
        HammerReservation(4, 1);
        HammerReservation(4, 2);
        HammerReservation(2, 1);
    }

    private static void ImpermanenceAfterMaiden(string scenario)
    {
        const int sageId = 8240199, maidenId = 17947697, lightId = 62089826, spiritId = 42097666;
        Start(1, scenario == "Ash" ? new[] { Id.InfiniteImpermanence, Id.AshBlossomJoyousSpring }
            : new[] { Id.InfiniteImpermanence });
        OpposingMain();
        ClientField enemy = duel.Fields[1];
        if (scenario != "no Maiden")
            duel.AddCard(CardLocation.Grave, maidenId, 1, 0, (int)CardPosition.FaceUpAttack);
        if (scenario == "unknown")
            duel.AddCard(CardLocation.SpellZone, 0, 1, 2, (int)CardPosition.FaceDownDefence);
        else if (scenario != "no Light")
        {
            duel.AddCard(CardLocation.SpellZone, lightId, 1, 2, (int)CardPosition.FaceUpAttack);
            if (scenario == "disabled") typeof(ClientCard).GetProperty("Disabled").SetValue(enemy.SpellZone[2], 1, null);
        }
        if (scenario == "revival") duel.AddCard(CardLocation.Grave, Id.BlueEyes, 1, 1, (int)CardPosition.FaceUpAttack);
        if (scenario == "field") duel.AddCard(CardLocation.SpellZone, 24382602, 1, 5, (int)CardPosition.FaceUpAttack);
        if (scenario == "second body") Opponent(Id.BlueEyes, 3);
        ClientCard trap = bot.Hand[0];
        ClientCard sage = Opponent(sageId, 2);
        BeginLink(sage);
        if (scenario == "Ash")
        {
            Check(ai.OnSelectChain(new[] { trap, bot.Hand[1] }, new[] { 0, 0 }, new[] { false, false }) == 1
                && !ai.HaveSelectedCards(), "Keep Ash on Sage when both responses are offered");
            return;
        }
        bool hold = scenario == "Spirit" || scenario == "reset" || scenario == "interrupted";
        bool accept = ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }) == 0;
        Check(accept != hold && ai.HaveSelectedCards() == accept,
            (hold ? "Reserve Impermanence after Maiden" : "Keep the normal Impermanence response") + ", " + scenario);
        if (!hold)
        {
            Check(ai.OnSelectCard(enemy.GetFaceupMonsters(), 1, 1, HintMsg.Target, false).Single() == sage,
                "Negate the offered Sage, " + scenario);
            return;
        }
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
        duel.RemoveCard(CardLocation.MonsterZone, sage, 1, 2);
        duel.AddCard(CardLocation.Grave, sage, 1, enemy.Graveyard.Count, sage.Position, sage.Id);
        ai.OnMove(sage, 1, (int)CardLocation.MonsterZone, 1, (int)CardLocation.Grave);
        if (scenario == "reset")
        {
            duel.Turn = 3;
            OpposingMain();
        }
        ClientCard target = scenario == "reset" ? Opponent(sageId, 2) : Opponent(spiritId, 5);
        BeginLink(target, target.Id == sageId ? 0 : spiritId * 16);
        Check(ai.OnSelectChain(new[] { trap }, new[] { 0 }, new[] { false }) == 0,
            "Release Impermanence for the next eligible effect, " + scenario);
        LeaveHand(Id.InfiniteImpermanence, CardLocation.SpellZone, 0);
        BeginLink(trap);
        Check(ai.OnSelectCard(new[] { target }, 1, 1, HintMsg.Target, false).Single() == target,
            "Target the live monster without a stale selection, " + scenario);
        if (scenario == "interrupted")
        {
            duel.NegatedChainIndexList.Add(2);
            duel.SolvingChainIndex = 2;
            ai.OnChainSolved(2);
            FinishChain();
            Check(!ai.HaveSelectedCards(), "No pending target after interrupted Impermanence");
        }
    }

    private static void ResolveImperm(int player, int slot, bool hint, bool negated)
    {
        ClientCard spell = Make(Id.InfiniteImpermanence, CardLocation.SpellZone);
        UpdateStats(spell);
        spell.Sequence = slot;
        spell.Controller = player;
        duel.Fields[player].SpellZone[slot] = spell;
        BeginLink(spell);
        duel.CurrentChainInfo.Last().Targets.Add(duel.Fields[1 - player].MonsterZone[0]);
        duel.SolvingChainIndex = 1;
        if (negated) duel.NegatedChainIndexList.Add(1);
        if (hint) ai.OnHintZone(player, 0x100 << slot);
        ai.OnChainSolved(1);
        FinishChain();
        duel.Fields[player].SpellZone[slot] = null;
        spell.Location = CardLocation.Grave;
        duel.Fields[player].Graveyard.Add(spell);
        ai.OnMove(spell, player, (int)CardLocation.SpellZone, player, (int)CardLocation.Grave);
    }

    private static void ColumnChoices()
    {
        foreach (int side in new[] { 0, 1 })
        {
            for (int i = 0; i < 5; i++)
            {
                Start(3);
                Body(Id.Fraktall, 0);
                Opponent(Id.Fraktall, 0);
                ResolveImperm(side, i, true, false);
                int local = side == 0 ? i : 4 - i;
                int unsafeBit = 1 << local;
                int other = 1 << ((local + 1) % 5);
                uint mask = (uint)((unsafeBit | other) << 8);
                Check(ai.Executor.OnSelectPlace(Id.Tally, 0, CardLocation.SpellZone, 31) == (31 & ~unsafeBit),
                    "Translate resolved Impermanence to our spell columns " + side + " slot " + i);
                ai.SelectPlace(unsafeBit);
                Check(ai.OnSelectPlace(Id.Tally, 1, mask) == (uint)(other << 8),
                    "GameAI intersects the Tally offer with a safe spell column before a queued placement");
                Check(ai.OnSelectPlace(Id.Watch, 1, mask) == (uint)(other << 8),
                    "The same turn's second spell avoids the same blocked column");
                Check(ai.OnSelectPlace(Id.Tally, 1, (uint)(unsafeBit << 8)) == (uint)(unsafeBit << 8),
                    "A mandatory singleton placement stays inside the offered mask");
                Check(ai.OnSelectPlace(Id.Golgonda, 1, 0x2000u) == 0x2000u
                    && ai.OnSelectPlace(Id.Elf, 1, 0x60u) == 0x20u
                    && ai.OnSelectPlace(Id.Watch, 1, 0x1f000000u) == 0x04000000u,
                    "Do not change field, monster or opposing spell placements");
                duel.Turn++;
                ai.OnNewTurn();
                ai.OnNewPhase();
                Check(ai.OnSelectPlace(Id.Watch, 1, 0x1f00u) == 0x400u
                    && ai.Executor.OnSelectPlace(Id.Watch, 0, CardLocation.SpellZone, 31) == 0,
                    "Turn reset restores normal center preference without stale selection");
            }
        }
        foreach (bool negated in new[] { true, false })
        {
            Start(3);
            Body(Id.Fraktall, 0);
            Opponent(Id.Fraktall, 0);
            ResolveImperm(1, 2, false, negated);
            Check(ai.OnSelectPlace(Id.Watch, 1, 0x1f00u) == 0x400u,
                "Without a zone hint, a negated or hand-activated Impermanence marks no column");
        }
        Start(3);
        Body(Id.Fraktall, 0);
        Opponent(Id.Fraktall, 0);
        ResolveImperm(0, 2, true, false);
        ResolveImperm(1, 3, true, false);
        Check(ai.OnSelectPlace(Id.Tally, 1, 0x1f00u) == 0x800u,
            "Avoid own center and mirrored opposing slot three on the same turn");
        Check(ai.OnSelectPlace(Id.Tally, 1, 0x400u) == 0x400u
            && ai.OnSelectPlace(Id.Tally, 1, 0x1f00u) == 0x800u,
            "Forced placement consumes no later safe choice");
    }

    private static void TallyColumn(string placement)
    {
        Start(3, Id.Tally, Id.Watch, Id.Booty, Id.InfiniteImpermanence, Id.Hammer);
        Body(Id.Fraktall, 0);
        ClientCard champion = Body(Id.Champion, 1);
        champion.RawOverlays.Add(Id.Merrymaker);
        champion.RawOverlays.Add(Id.Rockey);
        ClientCard enemy = Opponent(Id.Drident, 0);
        enemy.RawOverlays.Add(Id.Ratpier);
        ClientCard tally = bot.Hand.First(c => c.Id == Id.Tally);
        if (placement == "grave") tally = LeaveHand(Id.Tally, CardLocation.Grave);
        if (placement == "set" || placement == "safe")
        {
            tally = LeaveHand(Id.Tally, CardLocation.SpellZone, placement == "set" ? 2 : 1);
            tally.Position = (int)CardPosition.FaceDownDefence;
        }
        if (placement == "trapped")
        {
            int[] slots = { 0, 1, 3, 4 };
            int i = 0;
            foreach (int id in new[] { Id.Watch, Id.Booty, Id.InfiniteImpermanence, Id.Hammer })
                LeaveHand(id, CardLocation.SpellZone, slots[i++]).Position = (int)CardPosition.FaceDownDefence;
        }
        ResolveImperm(1, 2, true, false);
        MainPhase menu = Menu();
        OfferEffect(menu, tally, Id.Tally * 16 + (placement == "grave" ? 3 : 0));
        bool expected = placement != "set" && placement != "trapped";
        Check((ai.OnSelectIdleCmd(menu).Action == Action.Activate) == expected,
            "Tally activation checks its actual location and free columns " + placement);
        if (placement == "set")
        {
            BeginLink(tally, Id.Tally * 16);
            Check(!ai.OnSelectYesNo(Id.Tally * 16 + 1), "Avoid optional Tally payment in the blocked column");
        }
    }

    private static void ColumnTiming()
    {
        ColumnChoices();
        foreach (string placement in new[] { "set", "safe", "trapped", "grave" })
            TallyColumn(placement);
    }

    private static void TallyPromptContext(bool blocked, bool chained, bool moved)
    {
        Start(3, Id.Tally, Id.Tally);
        Body(Id.Fraktall, 0);
        ClientCard champion = Body(Id.Champion, 1);
        champion.RawOverlays.Add(Id.Merrymaker);
        champion.RawOverlays.Add(Id.Rockey);
        Opponent(Id.Fraktall, 0);
        ClientCard stale = LeaveHand(Id.Tally, CardLocation.SpellZone, blocked ? 1 : 2);
        stale.Position = (int)CardPosition.FaceDownDefence;
        ResolveImperm(1, 2, true, false);
        ClientCard active = LeaveHand(Id.Tally, CardLocation.SpellZone, blocked ? 2 : 1);
        if (chained) BeginLink(active, Id.Tally * 16);
        if (moved)
        {
            // Isolate snapshot ownership when a live reference no longer has its activation sequence.
            bot.SpellZone[active.Sequence] = null;
            active.Location = CardLocation.Grave;
            active.Sequence = bot.Graveyard.Count;
            bot.Graveyard.Add(active);
        }
        ai.Executor.SetCard(ExecutorType.Activate, stale, Id.Tally * 16);
        bool pay = ai.OnSelectYesNo(Id.Tally * 16 + 1);
        Check(pay == !blocked && !ai.HaveSelectedCards(), "Tally uses its own prompt column despite a stale opposite copy"
            + ", blocked " + blocked + ", chained " + chained + ", moved " + moved);
    }

    private static void TallyPromptOwnership()
    {
        foreach (bool blocked in new[] { true, false })
        {
            TallyPromptContext(blocked, false, false);
            TallyPromptContext(blocked, true, false);
            TallyPromptContext(blocked, true, true);
        }
        Start(3, Id.Tally, Id.Tally);
        Body(Id.Fraktall, 0);
        Body(Id.Champion, 1).RawOverlays.Add(Id.Rockey);
        Opponent(Id.Fraktall, 0);
        ClientCard stale = LeaveHand(Id.Tally, CardLocation.SpellZone, 2);
        stale.Position = (int)CardPosition.FaceDownDefence;
        ResolveImperm(1, 2, true, false);
        ai.Executor.SetCard(ExecutorType.Activate, stale, Id.Tally * 16);
        Check(ai.OnSelectYesNo(Id.Tally * 16 + 1),
            "An early cost without a visible activation does not inherit a stale set Tally's column");
    }

    private static void ResolveSetup(ClientCard card, int offset)
    {
        BeginLink(card, card.Id * 16 + offset);
        duel.SolvingChainIndex = 1;
        ai.OnChainSolved(1);
        FinishChain();
    }

    private static void OfferExtra(MainPhase menu, ClientCard extra)
    {
        extra.ActionIndex[(int)Action.SpSummon] = menu.SpecialSummonableCards.Count;
        menu.SpecialSummonableCards.Add(extra);
    }

    private static void LostBroadbull(string condition, string secondTurn = null)
    {
        bool full = condition == "full";
        bool firstRegulus = condition == "Regulus first";
        bool allowed = full || firstRegulus || condition == "equipped" || condition == "deployed";
        bool defense = secondTurn == "defense";
        bool blocked = secondTurn == "attack" || defense;
        bool lethal = secondTurn == "direct lethal" || secondTurn == "battle lethal";
        if (condition == "no Regulus") Start(1, Id.Tally);
        else Start(secondTurn == null ? 1 : 2, Id.Tally, Id.Regulus);
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone);
        ResolveSetup(tally, 0);
        bot.SpellZone[0] = null;
        tally.Location = CardLocation.Grave;
        bot.Graveyard.Add(tally);
        ai.OnMove(tally, 0, (int)CardLocation.SpellZone, 0, (int)CardLocation.Grave);
        ExtraGrave(Id.Drident);
        if (condition != "live Broadbull") ExtraGrave(Id.Broadbull);
        if (condition == "no Zexal") ExtraGrave(Id.Zexal);
        ClientCard firstMerry = ExtraGrave(Id.Merrymaker);
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.Champion));
        bot.ExtraDeck.Remove(bot.ExtraDeck.First(c => c.Id == Id.GungHo));
        ClientCard champion = Body(Id.Champion, full ? 1 : 3);
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ClientCard gung = Body(Id.GungHo, full ? 4 : 1);
        duel.LastSummonedCards.Add(gung);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ResolveSetup(gung, 1);
        if (condition == "loaded Gung-Ho") gung.RawOverlays.Add(Id.Brothers);
        ClientCard rockey = Body(condition == "no Rockey" ? Id.Brothers : Id.Rockey, full ? 2 : 4);
        ClientCard kitt = Body(Id.SpringKitt, full ? 0 : 2);
        if (full) Body(Id.Ratpier, 3);
        else if (condition == "first Merry on field")
        {
            bot.Graveyard.Remove(firstMerry);
            Body(Id.Merrymaker, 0);
        }
        else if (!firstRegulus && condition != "no Regulus")
        {
            LeaveHand(Id.Regulus, CardLocation.MonsterZone, 0);
            if (condition == "equipped")
            {
                bot.Graveyard.Remove(firstMerry);
                firstMerry.Location = CardLocation.SpellZone;
                firstMerry.Sequence = 0;
                bot.SpellZone[0] = firstMerry;
            }
        }
        if (condition == "Maxx C" || condition == "Fuwalos")
        {
            ClientCard tax = Make(condition == "Maxx C" ? 23434538 : 42141493, CardLocation.Grave);
            tax.Controller = 1;
            duel.Fields[1].Graveyard.Add(tax);
            ResolveSetup(tax, 0);
        }
        if (condition == "Bear lock") ResolveSetup(ExtraGrave(Id.Bearbrumm), 1);
        if (condition == "Hammer lock") ResolveSetup(Make(Id.Hammer, CardLocation.SpellZone), 0);
        if (secondTurn != null)
        {
            allowed &= blocked || secondTurn == "Main 2";
            if (secondTurn == "Main 2")
            {
                duel.Phase = DuelPhase.Main2;
                ai.OnNewPhase();
            }
            if (blocked || secondTurn == "battle lethal")
                Opponent(defense ? Id.SpiritDragon : 89631139, 0, defense); // Blue-Eyes White Dragon
            if (secondTurn == "weak" || secondTurn == "battle lethal") Opponent(Id.Fraktall, 1);
            if (lethal) duel.Fields[1].LifePoints = 900;
        }
        ClientCard extra = bot.ExtraDeck.Single(c => c.Id == Id.Merrymaker);
        MainPhase menu = Menu();
        if (defense) OfferExtra(menu, extra);
        OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Twins));
        if (!defense) OfferExtra(menu, extra);
        if (full)
        {
            OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Ferrijit));
            OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Tigermortar));
        }
        if (condition == "Bear lock" || condition == "Hammer lock" || condition == "first Merry on field")
        {
            // Isolate the helper for locked summons or an existing Rank 4 that enables Twins instead.
            ai.Executor.SetCard(ExecutorType.SpSummon, extra, 0);
            var predicate = ai.Executor.GetType().GetMethod("RecoveryMerry", BindingFlags.NonPublic | BindingFlags.Instance);
            Check(predicate != null && !(bool)predicate.Invoke(ai.Executor, null), "Reject a second Merrymaker under " + condition);
            return;
        }
        if (firstRegulus)
        {
            OfferHandEffect(menu, Id.Regulus);
            Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Keep Regulus first when a main zone is available");
            ClientCard regulus = bot.Hand.Single(c => c.Id == Id.Regulus);
            ResolveSetup(regulus, 0);
            LeaveHand(Id.Regulus, CardLocation.MonsterZone, 0);
            bot.Graveyard.Remove(firstMerry);
            firstMerry.Location = CardLocation.SpellZone;
            firstMerry.Sequence = 0;
            bot.SpellZone[0] = firstMerry;
            menu = Menu();
            OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Twins));
            OfferExtra(menu, extra);
        }
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        Check((move.Action == Action.SpSummon && move.Index == extra.ActionIndex[(int)Action.SpSummon]) == allowed
            && (!lethal || move.Action == Action.ToBattlePhase),
            "Second Merrymaker after the interrupted Broadbull line with " + condition
            + (secondTurn == null ? "" : " on turn two, " + secondTurn));
        if (!allowed || move.Action != Action.SpSummon) return;
        var level4 = bot.GetFaceupMonsters().Where(c => c.Level == 4).Reverse().ToArray();
        var pair = ai.OnSelectCard(level4, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(rockey) && pair.Contains(kitt), "Spare Merrymaker takes Rockey and Springans Kitt");
        foreach (var material in pair)
        {
            bot.MonsterZone[material.Sequence] = null;
            material.Location = CardLocation.Overlay;
            ai.OnMove(material, 0, (int)CardLocation.MonsterZone, 0, (int)CardLocation.Overlay);
        }
        bot.ExtraDeck.Remove(extra);
        ClientCard merry = Body(Id.Merrymaker, 2);
        merry.RawOverlays.AddRange(new[] { Id.Rockey, Id.SpringKitt });
        ai.OnMove(merry, 0, (int)CardLocation.Extra, 0, (int)CardLocation.MonsterZone);
        menu = Menu();
        ClientCard zexal = bot.ExtraDeck.Single(c => c.Id == Id.Zexal);
        OfferExtra(menu, zexal);
        if (full) OfferHandEffect(menu, Id.Regulus);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon, "Use both Rank 4 monsters for Future Zexal");
        pair = ai.OnSelectCard(new[] { merry, gung }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(gung) && pair.Contains(merry), "Keep Champion outside the Zexal stack");
        if (!full) return;
        bot.MonsterZone[gung.Sequence] = bot.MonsterZone[merry.Sequence] = null;
        bot.ExtraDeck.Remove(zexal);
        Body(Id.Zexal, 2).RawOverlays.AddRange(new[] { Id.GungHo, Id.Merrymaker });
        menu = Menu();
        OfferHandEffect(menu, Id.Regulus);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "The freed zone permits Regulus after Zexal");
        BeginLink(bot.Hand.Single(c => c.Id == Id.Regulus));
        Check(ai.OnSelectCard(new[] { firstMerry }, 1, 1, HintMsg.Equip, false).Single() == firstMerry,
            "Use the first Merrymaker from the grave for Regulus");
    }

    private static void EquippedMerrymaker(string scenario)
    {
        // After Spirit Dragon negated Rockey's attach and left for Azure-Eyes,
        // Gung-Ho supplied Regulus. Kitt revived Rockey and returned to hand.
        Start(2, Id.Hammer, Id.Regulus, Id.Rockey, Id.SpringKitt, Id.Brothers, Id.Tally);
        ClientCard azure = Opponent(40908371, 0, true);
        ClientCard champion = Body(Id.Champion, 3);
        ClientCard gung = Body(Id.GungHo, 1);
        duel.AddCard(CardLocation.SpellZone, Id.Golgonda, 0, 5, (int)CardPosition.FaceUpAttack);
        typeof(ClientCard).GetProperty("Attack").SetValue(gung, gung.Attack + 1000, null);
        ClientCard rockey = LeaveHand(Id.Rockey, CardLocation.MonsterZone, 4);
        rockey.Position = (int)CardPosition.FaceUpDefence;
        ClientCard regulus = LeaveHand(Id.Regulus, CardLocation.MonsterZone, 2);
        ClientCard merry = bot.ExtraDeck.First(c => c.Id == Id.Merrymaker);
        bot.ExtraDeck.Remove(merry);
        duel.AddCard(CardLocation.SpellZone, merry, 0, 2, (int)CardPosition.FaceUpAttack, merry.Id);
        merry.SetEquipTarget(regulus);
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.Champion));
        bot.ExtraDeck.Remove(bot.ExtraDeck.Single(c => c.Id == Id.GungHo));
        duel.LastSummonPlayer = 0;
        duel.LastSummonedCards.Add(champion);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        duel.LastSummonedCards.Add(gung);
        ai.OnSpSummoned();
        duel.LastSummonedCards.Clear();
        ClientCard tally = LeaveHand(Id.Tally, CardLocation.SpellZone);
        ResolveSetup(tally, 0);
        duel.RemoveCard(CardLocation.SpellZone, tally, 0, 0);
        duel.AddCard(CardLocation.Grave, tally, 0, bot.Graveyard.Count, tally.Position, tally.Id);
        ClientCard kitt = bot.Hand.Single(c => c.Id == Id.SpringKitt);
        if (scenario != "unspent") ResolveSetup(kitt, 0);
        ResolveSetup(gung, 1);
        ResolveSetup(Make(Id.SpringKitt, CardLocation.Grave), 1);
        if (scenario == "only Kitt") LeaveHand(Id.Brothers, CardLocation.Removed);
        if (scenario == "only Brothers") LeaveHand(Id.SpringKitt, CardLocation.Removed);
        if (scenario == "no Zexal") ExtraGrave(Id.Zexal);
        if (scenario == "lost Gung-Ho") bot.MonsterZone[1] = null;
        if (scenario == "live Merry") Body(Id.Merrymaker, 5);
        if (scenario == "Bear lock") ResolveSetup(ExtraGrave(Id.Bearbrumm), 1);
        if (scenario == "Hammer lock") ResolveSetup(Make(Id.Hammer, CardLocation.SpellZone), 0);
        if (scenario == "Maxx C" || scenario == "Fuwalos")
        {
            ClientCard tax = Make(scenario == "Maxx C" ? 23434538 : 42141493, CardLocation.Grave);
            tax.Controller = 1;
            duel.Fields[1].Graveyard.Add(tax);
            ResolveSetup(tax, 0);
        }
        bool recover = scenario == "only Kitt" || scenario == "only Brothers" || scenario == "both";
        MainPhase menu = Menu();
        if (bot.HasInHand(Id.Brothers)) Normal(menu, Id.Brothers);
        if (bot.HasInHand(Id.SpringKitt)) Normal(menu, Id.SpringKitt);
        if (scenario == "unspent") OfferHandEffect(menu, Id.SpringKitt, Id.SpringKitt * 16);
        MainPhaseAction move = ai.OnSelectIdleCmd(menu);
        if (scenario == "unspent")
        {
            Check(move.Action == Action.Activate, "Keep Kitt's unused hand summon ahead of either normal summon");
            return;
        }
        int normal = recover && scenario != "only Brothers" ? Id.SpringKitt : Id.Brothers;
        Check(move.Action == Action.Summon && menu.SummonableCards[move.Index].Id == normal,
            "Choose the normal summon with Merrymaker equipped, " + scenario);
        if (!recover && scenario != "no Zexal" && scenario != "Fuwalos" && scenario != "Maxx C") return;
        ClientCard body = LeaveHand(normal, CardLocation.MonsterZone, 0);
        ai.OnSummoning();
        ClientCard hammer = LeaveHand(Id.Hammer, CardLocation.SpellZone, 1);
        hammer.Position = (int)CardPosition.FaceDownDefence;
        ClientCard bull = bot.ExtraDeck.Single(c => c.Id == Id.Broadbull);
        menu = Menu();
        OfferExtra(menu, bull);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.ToBattlePhase && !ai.HaveSelectedCards(),
            "Keep the normal summon available to attack before Broadbull, " + scenario);
        duel.Phase = DuelPhase.BattleStep;
        ai.OnNewPhase();
        duel.BattlePhase.CanMainPhaseTwo = true;
        foreach (ClientCard attacker in new[] { body, champion, gung, regulus })
        {
            attacker.ActionIndex[(int)BattlePhaseAction.BattleAction.Attack] = duel.BattlePhase.AttackableCards.Count;
            duel.BattlePhase.AttackableCards.Add(attacker);
        }
        BattlePhaseAction attack = ai.OnSelectBattleCmd(duel.BattlePhase);
        Check(attack.Action == BattlePhaseAction.BattleAction.Attack && duel.BattlePhase.AttackableCards[attack.Index] == gung
            && ai.OnSelectCard(new[] { azure }, 1, 1, HintMsg.AttackTarget, true).Single() == azure,
            "Use Golgonda's boosted Gung-Ho to clear Azure-Eyes, " + scenario);
        // Replay the remaining direct attacks before offering the same Xyz in Main 2.
        duel.RemoveCard(CardLocation.MonsterZone, azure, 1, 0);
        body.Attacked = gung.Attacked = regulus.Attacked = champion.Attacked = true;
        duel.Fields[1].LifePoints = 8000 - body.Attack - regulus.Attack - champion.Attack;
        duel.Phase = DuelPhase.Main2;
        ai.OnNewPhase();
        menu = Menu();
        if (scenario != "only Brothers") OfferExtra(menu, bot.ExtraDeck.Single(c => c.Id == Id.Twins));
        OfferExtra(menu, bull);
        move = ai.OnSelectIdleCmd(menu);
        Check((move.Action == Action.SpSummon && move.Index == bull.ActionIndex[(int)Action.SpSummon]) == recover,
            "Recheck the equipped Merrymaker line in Main 2, " + scenario);
        if (!recover) return;
        var pair = ai.OnSelectCard(new[] { body, rockey }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Count == 2 && pair.Contains(body) && pair.Contains(rockey), "Use both Level 4 bodies for Broadbull");
        ai.CleanSelectMaterials();
        foreach (ClientCard card in pair)
        {
            bot.MonsterZone[card.Sequence] = null;
            card.Location = CardLocation.Overlay;
            bull.RawOverlays.Add(card.Id);
        }
        bot.ExtraDeck.Remove(bull);
        duel.AddCard(CardLocation.MonsterZone, bull, 0, 0, (int)CardPosition.FaceUpAttack, bull.Id);
        ClientCard zexal = bot.ExtraDeck.Single(c => c.Id == Id.Zexal);
        menu = Menu();
        OfferExtra(menu, zexal);
        OfferEffect(menu, bull, Id.Broadbull * 16 + 1);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Take Broadbull's search before Future Zexal");
        BeginLink(bull, Id.Broadbull * 16 + 1);
        ClientCard paid = ai.OnSelectCard(new[] { rockey, body }, 1, 1, HintMsg.RemoveXyz, false).Single();
        Check((normal != Id.SpringKitt || paid == kitt) && bull.RawOverlays.Remove(paid.Id),
            "Detach Springans Kitt for Hammer when available, " + scenario);
        duel.AddCard(CardLocation.Grave, paid, 0, bot.Graveyard.Count, paid.Position, paid.Id);
        duel.SolvingChainIndex = 1;
        ClientCard fraktall = DeckCard(Id.Fraktall);
        Check(ai.OnSelectCard(new[] { DeckCard(Id.Ratpier), fraktall }, 1, 1, HintMsg.AddToHand, false).Single() == fraktall,
            "Find Fraktall to load the remaining Hammer cost");
        duel.AddCard(CardLocation.Hand, fraktall, 0, bot.Hand.Count, fraktall.Position, fraktall.Id);
        ai.OnChainSolved(1);
        FinishChain();
        menu = Menu();
        OfferExtra(menu, zexal);
        OfferHandEffect(menu, Id.Fraktall, Id.Fraktall * 16);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.Activate, "Send Fraktall while Broadbull is still available");
        BeginLink(fraktall, Id.Fraktall * 16);
        LeaveHand(Id.Fraktall, CardLocation.Grave);
        foreach (int id in new[] { Id.Kitt, Id.Nervall })
        {
            duel.SolvingChainIndex = 1;
            ClientCard sent = DeckCard(id);
            Check(ai.OnSelectCard(new[] { DeckCard(Id.Kerass), sent }, 1, 1, HintMsg.ToGrave, false).Single() == sent,
                "Send " + sent.Name + " for Hammer");
            duel.AddCard(CardLocation.Grave, sent, 0, bot.Graveyard.Count, sent.Position, sent.Id);
            ai.OnChainSolved(1);
            FinishChain();
            if (id == Id.Kitt) BeginLink(sent, Id.Kitt * 16 + 1);
        }
        menu = Menu();
        OfferExtra(menu, zexal);
        Check(ai.OnSelectIdleCmd(menu).Action == Action.SpSummon, "Use both spent Rank 4 monsters in Main 2");
        pair = ai.OnSelectCard(new[] { bull, gung }, 2, 2, HintMsg.XyzMaterial, false);
        Check(pair.Contains(bull) && pair.Contains(gung) && merry.EquipTarget == regulus,
            "Leave Champion and Regulus with its equip outside the Zexal stack");
        ai.CleanSelectMaterials();
        bot.MonsterZone[0] = bot.MonsterZone[1] = null;
        bot.ExtraDeck.Remove(zexal);
        Body(Id.Zexal, 0).RawOverlays.AddRange(new[] { Id.Broadbull, Id.GungHo });
        duel.Turn = 3;
        OpposingMain();
        Opponent(Id.Fraktall, 0);
        Check(ChainOffer(hammer, 0) == (normal == Id.SpringKitt),
            "Only a detached Kitt supplies the fourth Tri-Brigade for Hammer, " + scenario);
    }

    private static void SpareMerrymaker()
    {
        foreach (string condition in new[] { "full", "Regulus first", "equipped", "deployed",
            "first Merry on field", "live Broadbull",
            "no Zexal", "Maxx C", "Fuwalos", "Bear lock", "Hammer lock", "no Rockey", "no Regulus", "loaded Gung-Ho" })
            LostBroadbull(condition);
        LostBroadbull("deployed", "direct lethal");
        LostBroadbull("deployed", "battle lethal");
        LostBroadbull("deployed", "weak");
        LostBroadbull("Maxx C", "attack");
        LostBroadbull("Fuwalos", "defense");
        LostBroadbull("deployed", "attack");
        LostBroadbull("full", "defense");
        LostBroadbull("equipped", "Main 2");
    }

    private static int Main(string[] args)
    {
        if (args.Length != 2) return 2;
        Config.Load(new string[0]);
        NamedCardsManager.Init(args[0]);
        DecksManager.Init();
        deck = Deck.Load(args[1]);
        Check(DecksManager.HasDeck("Springans") && deck != null && deck.Cards.Count == 40
            && deck.ExtraCards.Count == 15, "Springans registration and 40/15 list");
        foreach (string scenario in new[] { "timeout", "stock", "reversed", "exact", "short", "lethal", "one more", "lost Tenki",
            "short without Tenki", "defense", "spent", "no battle", "full", "both arrows", "hidden", "blocked",
            "unoffered", "wrong effect", "negated" })
            KittWithShuraig(scenario);
        foreach (string scenario in new[] { "timeout", "stock", "reversed", "exact", "short", "lethal", "one more", "lost Tenki",
            "short without Tenki", "defense", "spent", "no battle", "Elf arrow", "Shuraig arrow", "both arrows",
            "hidden", "blocked", "send only", "no Bearbrumm", "one cost", "disabled", "Lancea", "grave lock",
            "sent first", "negated" })
            FraktallWithShuraig(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Brothers", "Ash", "Crow", "negated", "disabled",
            "one Kitt", "face down", "no grave Fraktall", "no Springans Kitt", "no Merry", "used Kitt", "used Springans Kitt",
            "used Bearbrumm", "grave lock", "Maxx C", "unoffered", "wrong effect", "reset" })
            BearbrummAfterOgre(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "unoffered", "Crow", "no Elf", "no Gung-Ho", "no Hammer",
            "spent hand", "negated", "not resolving", "reset" })
            SecondKittAfterOgre(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Ash", "face down", "Maxx C", "no Kitt", "no Hammer",
            "no Shuraig", "Macro Cosmos", "reset", "no discard offer", "unoffered" })
            ElfAfterOgre(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "timeout", "Ash", "unused Fraktall", "unused Bearbrumm",
            "unused Kitt", "no Hammer", "no Shuraig", "no Fraktall", "no Springans Kitt", "extra body", "Hammer", "Regulus",
            "set Hammer", "face down", "grave lock", "no return", "full", "Maxx C", "Droll", "Macro Cosmos", "unoffered", "reset" })
            ElfAfterBelle(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "both", "Barrage", "Barrage Droll", "Droll", "Decree",
            "spent", "reset", "hand effect", "disabled", "face down", "own body", "another monster", "normal used", "used Tenki", "no targets",
            "no battle", "unoffered", "no trap", "resolved" })
            ImpermanenceBeforeRegulus(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "spent", "disabled", "Lancea", "no link", "one cost", "wrong effect" })
            KittAfterRegulus(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "timeout", "resolved", "spent", "reset", "disabled",
            "own body", "second body", "already set", "no Shuraig", "short", "used Hammer", "Lancea", "grave lock", "Order",
            "Decree", "no battle", "no set", "no trap", "unoffered", "wrong effect", "split copies" })
            HammerAfterRegulus(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "timeout", "reset", "Ash", "Crow", "negated", "lost arrow",
            "right", "missing offer", "not resolving", "negated Kitt",
            "live Ratpier", "no Kitt", "no Springans Kitt", "blocked", "loaded Bull", "no Shuraig", "spent hand", "spent link",
            "spent Kitt", "spent revival", "Lancea", "Maxx C", "grave lock", "Macro Cosmos", "Skill Drain", "short",
            "empty", "no battle", "unoffered", "wrong effect" })
            FraktallUnderBearbrumm(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "reset", "Crow", "negated", "depleted", "live Ratpier",
            "loaded Bull", "Maxx C", "Lancea", "spent revival", "negated Kitt", "not resolving", "missing offer" })
            FraktallAfterDrident(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Tiger", "reverse Tiger", "stopped Bull", "stopped Tiger",
            "no Drident", "no Fraktall", "Maxx C", "Droll", "other body", "reset", "unoffered",
            "missing Tiger", "Rat in hand", "enemy" })
            ReplaceDrident(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "resolved", "Ash on Bear", "other link", "normal free",
            "no Elf", "no Shuraig", "no Hammer", "no fuel", "no Rockey", "no Merry", "Regulus", "Hammer", "unoffered", "reset" })
            KittAfterBelle(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Rockey", "unequipped", "other target",
            "stale", "disabled", "Macro Cosmos", "no material", "lost equip", "lost Tenki" })
            ReturnCaptain(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Crow", "stopped Gung-Ho", "lost field", "one Kitt",
            "exact", "short", "lethal", "one short", "attached", "Blue-Eyes", "hidden", "unoffered", "normal used",
            "no field", "no Kitt", "no Regulus", "no Rockey", "no Gung-Ho", "Maxx C", "defense", "spent", "no battle", "reset" })
            WatchAfterImpermanence(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "exact", "Ferrijit", "Crow", "negated Bearbrumm",
            "negated Kitt", "short", "short Ferrijit", "already lethal", "used Kitt", "used Bearbrumm", "used revival",
            "no second link", "no Kitt", "grave lock", "no Kitt offer", "no Fraktall offer", "Maxx C", "Lancea",
            "hidden", "face down", "spent", "center", "one discard", "unoffered", "no battle", "reset" })
            BearbrummAfterTally(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Ash Tally", "interrupted", "no field", "Ash", "Crow",
            "unoffered", "missing Brothers", "missing hint", "missing Kitt", "no reserve", "banished", "field spent",
            "wrong timing", "lost field", "unknown response", "protected", "live Ultimate", "spent", "no set",
            "one Kitt", "no Tally offer", "normal used", "reset" })
            HammerBeforeBooty(scenario);
        ZooChecks();
        FraktallLine(false);
        FraktallLine(true);
        FieldAccess();
        foreach (string scenario in new[] { "stock", "reversed", "last monster", "Blazar", "reset" })
            WatchAfterGolgonda(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Droll", "Kitt", "Ash" })
            WatchBeforeRockey(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Ash", "Rockey", "spent", "no summon" })
            BrothersAfterField(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "locked", "spent", "Maxx C", "queued", "Crow", "reset" })
            WatchAfterTorrential(scenario);
        foreach (string scenario in new[] { "early Crow", "reversed", "Strike", "Maxx C", "hand used", "Rockey used", "reset" })
            WatchForNormalRockey(scenario);
        GolgondaDiscard(true);
        GolgondaDiscard(false);
        KerassOpening();
        KittSet();
        foreach (string scenario in new[] { "blocked", "defense", "missing", "live", "reset" })
            LastSpringKitt(scenario);
        foreach (string scenario in new[] { "B05", "B07", "reversed", "disabled", "no Blazar", "defense",
            "Lancea", "Iron Wall", "no set", "bait", "spent", "reset", "Blazar answers" })
            RatpierAgainstBlazar(scenario);
        TallyGroup(true, 3);
        TallyGroup(false, 4);
        TallyGroup(true, 2);
        TallyLimits();
        GungHo(true);
        GungHo(false);
        HammerResponse(3);
        HammerResponse(4);
        DirectLethal();
        DrawPressure(23434538); // Maxx "C"
        DrawPressure(94145021); // Droll & Lock Bird
        LethalTarget();
        foreach (string scenario in new[] { "full", "reversed", "Ash", "lost Fraktall", "two Rats", "live Sifr",
            "other Sifr", "live Ultimate", "banished", "normal used", "no Tiger", "no Shuraig", "Rockey", "no battle" })
            BroadbullAfterTally(scenario);
        foreach (string scenario in new[] { "self", "trap only", "negated", "other", "next turn", "flipped",
            "another Sifr", "unoffered" })
            SifrProtection(scenario);
        foreach (string scenario in new[] { "clear", "reversed", "equal", "stronger", "hidden", "reset", "defense",
            "forced", "queued", "no battle", "missing Shuraig" })
            ZexalAfterShuraig(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "exact", "short", "equal", "next", "attack",
            "hidden", "blocked", "danger", "second", "unoffered", "missing damage" })
            LastDefenseBlocker(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "exact", "short", "no Zexal", "no Captain",
            "revoked", "lethal", "fallback", "Main 2", "no battle", "no White", "stronger", "hidden", "danger",
            "second", "disabled", "spent" })
            BattleBeforeBearbrumm(scenario);
        LaterElf(false);
        LaterElf(true);
        DrawnRockey();
        BudgetChecks();
        TallySingleRevival();
        foreach (string scenario in new[] { "stock", "reversed", "normal free", "spent Kitt", "spent Rockey",
            "no Gung-Ho", "one zone", "Maxx C", "unoffered" })
            TallyReturnsKitt(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "protected", "unused recovery", "unoffered" })
            SecondKittAfterGungHo(scenario, false);
        foreach (string scenario in new[] { "stock", "reversed", "Crow", "placement only", "lost Fraktall", "lost Ratpier",
            "protected", "live Ultimate", "unoffered", "no Broadbull", "no Drident", "no Zexal", "Maxx C", "reset" })
            SecondKittAfterGungHo(scenario, true);
        foreach (string scenario in new[] { "stock", "reversed", "Crow Rockey", "Crow Kitt", "wrong material",
            "no attachment", "missing hint", "lost Ratpier", "placement only", "no Drident", "unoffered" })
            SecondKittAfterGungHo(scenario, true, true);
        foreach (string scenario in new[] { "stock", "reversed", "Ash", "Crow", "protected", "normal used", "one Kitt",
            "no Drident", "live Ultimate", "unoffered", "missing hint", "missing Kitt" })
            WatchAfterCaptain(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Ash", "Crow", "missing Watch" })
            WatchAfterCaptain(scenario, true);
        foreach (string scenario in new[] { "stock", "reversed", "Ash", "Crow", "missing Rockey", "missing Brothers",
            "missing hint", "missing Kitt", "protected", "live Ultimate", "spent", "no set", "one Kitt" })
            TallyBeforeBooty(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "Ash", "Crow", "missing Ratpier", "protected",
            "live Ultimate", "one Kitt", "one Ratpier", "missing hint", "Maxx C", "no Tiger", "no Ferrijit" })
            WatchAfterRatpier(scenario);
        TallyRecovery();
        InterruptionTiming();
        ReserveInteractions();
        LateDecisions();
        PendingResponses();
        ColumnTiming();
        TallyPromptOwnership();
        SpareMerrymaker();
        foreach (string scenario in new[] { "one zone", "spent", "Hammer", "no Gung-Ho", "Crow",
            "stock", "held", "grave", "reset" })
            SpiritDragonLine(scenario);
        foreach (string scenario in new[] { "exhausted", "full", "disabled", "one material", "summon only",
            "drawn", "search first", "Ash", "reversed single" })
            InterruptedDrident(scenario);
        foreach (string scenario in new[] { "unknown hand", "no WATER", "Necrovalley", "disabled",
            "shared search", "spent negate", "no starter", "Golgonda", "Ratpier", "Spirit", "Dragite", "reset" })
            ProtectOpening(scenario);
        foreach (string scenario in new[] { "negated attach", "Captain", "two Rockeys", "spent Kitt", "one zone",
            "other monster", "revive Rockey", "Crow", "Necrovalley" })
            RegulusFollowUp(scenario);
        foreach (string scenario in new[] { "Maxx C", "Fuwalos", "lost Gung-Ho", "live Merry", "no Zexal",
            "Bear lock", "Hammer lock", "unspent", "only Kitt", "both", "only Brothers" })
            EquippedMerrymaker(scenario);
        QixingPriority();
        foreach (string scenario in new[] { "unspent", "live Kitt", "not offered", "no discard", "no Champion",
            "loaded", "Maxx C", "Called By", "Ash", "direct", "Watch" })
            RatpierBackup(scenario);
        foreach (string scenario in new[] { "proper", "Rockey", "spent", "Regulus", "Maxx C", "other host",
            "minimum", "stock", "Crow" })
            CaptainPayment(scenario);
        foreach (string scenario in new[] { "absent", "disabled", "spent", "Lancea", "no discard", "no Merry",
            "admitted", "Called By", "Ash", "direct", "reset" })
            ProtectGolgonda(scenario);
        foreach (string scenario in new[] { "spent", "disabled", "no Champion", "Necrovalley", "proper", "banished",
            "spent attach", "Veiler", "negated", "reported", "attach", "reset", "our hint" })
            MagiaWindow(scenario);
        foreach (int material in new[] { Id.Rockey, Id.Brothers })
            foreach (string scenario in new[] { "spent", "disabled", "banished", "spent attach", "other effect",
                "Veiler", "negated", "reported", "attach" })
                MagiaWindow(scenario, material);
        foreach (string scenario in new[] { "absent", "spent", "disabled", "prior", "Macro", "Necrovalley",
            "no Champion", "unavailable" })
            GolgondaAttachment(scenario);
        foreach (int material in new[] { Id.Captain, Id.Rockey, Id.Brothers }) MagiaWindow("discard", material);
        GolgondaAttachment("early");
        GolgondaAttachment("fallback");
        foreach (string scenario in new[] { "no Sifr", "no trap", "disabled", "disabled Sifr", "unknown", "spent", "full",
            "Necrovalley", "lethal", "stock", "reversed", "survives", "grave", "other copy", "flip", "new turn",
            "replay", "cancel", "mandatory", "pass" })
            TyrantBattle(scenario);
        foreach (string scenario in new[] { "absent", "disabled", "spent", "no trap", "unoffered", "no discard",
            "no field", "no Fraktall", "admitted", "Watch", "Barrage", "reversed", "reset", "other copy" })
            SifrOpening(scenario);
        foreach (string scenario in new[] { "admitted", "reversed", "spent", "unoffered", "no set", "disabled", "reset" })
            SifrOpening(scenario, true);
        foreach (string scenario in new[] { "stock", "reversed", "unknown", "spent", "no set", "no Booty",
            "no attachment", "live Ultimate", "reset" })
            RatpierAfterMagia(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "spent", "no trap offer", "no field" })
            FraktallBeforeTenki(scenario);
        foreach (int spare in new[] { Id.Hammer, Id.Tally })
            foreach (string scenario in new[] { "stock", "reversed", "unoffered", "no set", "spent", "live Ultimate" })
                SetBeforeBooty(spare, scenario);
        foreach (string scenario in new[] { "stock", "reversed", "live", "negated", "unoffered",
            "retry fallback", "live fallback", "spent fallback" })
            TwinBooty(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "live", "negated", "unoffered", "retry fallback" })
            TwinBooty(scenario, Id.Rockey);
        foreach (string scenario in new[] { "grave Kitt", "single", "one offer", "no offer", "spent", "no set",
            "live Ultimate", "reset" })
            BootyOrRockey(scenario);
        foreach (string scenario in new[] { "no removal", "sole", "stock", "reversed", "no trap", "unknown", "spent", "no Tyrant" })
            GolgondaAfterZexal(scenario);
        foreach (string scenario in new[] { "draw", "reversed", "paid", "Sage", "link", "Maiden", "Bingo", "our draw", "tag", "reset" })
            HoldZexal(scenario, true);
        foreach (string scenario in new[] { "pending", "card activation", "unknown", "tie", "Majesty", "target", "no Champion",
            "disabled Zexal", "disabled Sifr", "disabled Ultimate", "spent Sifr", "spent Ultimate" })
            HoldZexal(scenario, false);
        foreach (string scenario in new[] { "stock", "reversed", "same name", "only", "negated", "resolved",
            "queued", "different hint" })
            ZexalControl(scenario);
        ResolveShuraig(true, false, true);
        foreach (string scenario in new[] { "pending", "disabled", "spent", "live Sifr", "stock", "reversed", "reset" })
            ShieldGolgonda(scenario);
        foreach (string scenario in new[] { "own turn", "forced", "queued", "reset" })
            CaptainPosition(scenario);
        foreach (string scenario in new[] { "no trap", "unknown", "spent", "disabled", "defense", "full",
            "Necrovalley", "unoffered", "own turn", "lethal", "stock", "reversed", "attack", "reset" })
            GolgondaWithoutChampion(scenario);
        foreach (string scenario in new[] { "spent", "disabled", "partner", "banished", "spare", "unoffered",
            "Necrovalley", "no Champion", "Veiler", "reversed", "reset", "removed" })
            CaptainUnderChampion(scenario);
        foreach (string scenario in new[] { "stock", "reversed", "early", "spent", "disabled", "unoffered", "interrupted", "reset" })
            KeepTallyAgainstMagia(scenario);
        foreach (string scenario in new[] { "Spirit", "no Maiden", "no Light", "disabled", "unknown", "field",
            "revival", "second body", "Ash", "interrupted", "reset" })
            ImpermanenceAfterMaiden(scenario);
        foreach (string scenario in new[] { "Captain", "Brothers", "no field", "spent", "no host", "no Champion",
            "grave lock", "last", "last with spare", "reset", "Watch", "Watch with Booty", "Watch empty",
            "Watch last", "Watch spent", "Watch reset", "Watch Ash" })
            TallyAfterVeiler(scenario);
        foreach (string scenario in new[] { "stock", "placed", "reversed", "last", "spare", "grave", "empty",
            "Macro", "removed", "disabled", "lock", "negated", "reset", "missing" })
            BootyAfterVeiler(scenario);
        Console.WriteLine("Passed {0} Springans checks.", checks);
        return 0;
    }
}
