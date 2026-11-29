using System;
using System.Collections.Generic;
using System.Linq;
using WindBot;
using WindBot.Game;
using WindBot.Game.AI;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI.Decks
{
    // User-supplied AI_Toon.ydk; YgoCombo Toon FTK #318-324.
    // Script reference: ProjectIgnis/CardScripts 5890be8c9e5cc8571d25daecdce690c3e504dc0c.
    // The supplied list has three Table/Bookmark copies, not the guide's Limited list.
    // Test registration until matching CDB/Lua and native fixtures establish correctness.
    [Deck("Toon", "AI_Toon", "Test")]
    public sealed class ToonExecutor : DefaultExecutor
    {
        public static class CardId
        {
            public const int Blue = 53183600, Magician = 21296502, Warlock = 29436665;
            public const int Box = 8915275, Cannon = 79875176, Rabbit = 45536531;
            public const int Cat = 72921536, Eyes = 34314989, World = 7293697;
            public const int Table = 89997728, Bookmark = 91500017, Terror = 53094821;
            public const int Mind = 34298391, Bifrost = 32236916, Terraforming = 73628505;
            public const int OneForOne = 2295440, Ultimate = 71808988, Destruction = 59400890;
            public const int Odin = 93483212, ChaosAngel = 22850702;
            public const int Fuwalos = 42141493, Ash = 14558127, Ogre = 59438930;
            public const int Maxx = 23434538, Droll = 94145021, Imperm = 10045474;
        }

        private const int ToonSet = 0x62;
        private const int OriginalWorld = 15259703;
        private bool _routeChosen, _ftk, _interrupted, _bookmarkUsed, _normalUsed;
        private int _acceptedSource, _summonSource, _resetTarget, _magicianMode, _eyesMode;
        private bool _awaitingChain;
        private readonly HashSet<string> _loggedOffers = new HashSet<string>();
        private readonly HashSet<int> _resetNames = new HashSet<int>();
        private readonly HashSet<ClientCard> _materialPicks = new HashSet<ClientCard>();
        private int _rabbitPlacements, _worldSearches, _magicianUses, _ultimateRecoveries;
        private int _mindName;
        private int _ultimateSummons;
        private bool _ftkReported;
        private int _burnStartLp;
        private int _guideRoute;
        private bool _boxSummoned;
        private bool _catLethal;
        private bool _magicianSearched, _magicianPending, _myCardScripts;
        private int _magicianFuelBefore;

        // MyCard and legacy YGOPro use two distinct ignition offers.
        // Project Ignis uses one ignition offer and an option prompt.
        private bool IsSplitMagician()
        {
            if (_myCardScripts) return true;
            MainPhase main = Duel.MainPhase;
            return main != null && Enumerable.Range(0, main.ActivableCards.Count).Any(i =>
                main.ActivableCards[i].IsCode(CardId.Magician) &&
                main.ActivableDescs[i] == Util.GetStringId(CardId.Magician, 1));
        }

        private bool StarterReachable()
        {
            return HasHand(CardId.Rabbit) || HasMonster(CardId.Rabbit) ||
                !_normalUsed && DeckCount(CardId.Rabbit) > 0 && DefaultCheckWhetherBotCanSearch() &&
                (HasHand(CardId.Bookmark) && !_bookmarkUsed || HasHand(CardId.Table) ||
                 HasHand(CardId.World) || WorldUp() || HasHand(CardId.Terraforming) || HasHand(CardId.Bifrost));
        }

        private bool PreserveOpening()
        {
            return !Live(CardId.Warlock) && !_interrupted && StarterReachable() &&
                (HasHand(CardId.Blue) || HasHand(CardId.Cat) || HasHand(CardId.OneForOne) ||
                 HasHand(CardId.Terror) && (HasHand(CardId.Table) || HasHand(CardId.Bookmark) || HasHand(CardId.Box)));
        }
        private string _lastStage;
        private bool OnBurnRoute() { return OwnMain() && (_ftk || Live(CardId.Warlock)); }

        // Shared deterministic route checkpoints. These describe the observed
        // board, not hypothetical successful resolutions.
        private string GuideStage()
        {
            if (Live(CardId.Warlock))
            {
                if (HasMonster(CardId.Cannon) && Enemy.LifePoints <= 500 * Bot.GetMonsterCount())
                    return "Cannon lethal";
                if (Enemy.LifePoints <= 2500 && !HasMonster(CardId.Cat) &&
                    (HasHand(CardId.Eyes) || HasHand(CardId.World) || _worldSearches < 3))
                    return "restore final tribute body";
                if (!_bookmarkUsed && HasHand(CardId.Bookmark)) return "resolve Bookmark";
                if (HasHand(CardId.Box) && !HasMonster(CardId.Box) && !_boxSummoned) return "summon Box";
                if (HasHand(CardId.Table)) return "resolve Table";
                if (HasMonster(CardId.Ultimate) && GraveCount(CardId.Table) > 0) return "recover Table or replace Ultimate";
                return "contact fusion";
            }
            if (HasMonster(CardId.Destruction)) return "establish Warlock";
            if (HasMonster(CardId.Cannon) && HasMonster(CardId.Magician) && _magicianSearched) return "summon Destruction";
            if (HasMonster(CardId.Magician))
                return _rabbitPlacements < 2 ? "second Rabbit placement" :
                    _worldSearches < 2 ? "second World search" :
                    !_magicianSearched ? "Magician search" : "Magician summon Cannon";
            if (HasMonster(CardId.Cat) && HasMonster(CardId.Rabbit) && WorldUp()) return "Cat resets Rabbit";
            if (!HasMonster(CardId.Rabbit)) return "summon Rabbit";
            return _worldSearches == 0 ? "first World placement/search" : "summon Cat";
        }

        private void TraceGuideStage()
        {
            if (!_ftk && !Live(CardId.Warlock)) return;
            string stage = GuideStage();
            if (stage == _lastStage) return;
            _lastStage = stage;
            Logger.DebugWriteLine("Toon guide #" + _guideRoute + " stage=" + stage +
                " LP=" + Enemy.LifePoints + " Blue=" + BlueMaterials() +
                " Table hand=" + HandCount(CardId.Table) + " GY=" + GraveCount(CardId.Table));
        }
        private int BlueMaterials()
        {
            return HandCount(CardId.Blue) + GraveCount(CardId.Blue) +
                Bot.GetMonsters().Count(c => c.IsCode(CardId.Blue));
        }

        // A description encodes the card ID in its high bits. String indexes
        // differ between the reference Lua and the user's live card scripts.
        private static bool DescriptionOf(int desc, int id)
        {
            return desc > 0 && desc / 16 == id;
        }

        public ToonExecutor(GameAI ai, Duel duel) : base(ai, duel)
        {
            // Interruptions first; never accept our own chain as a negate target.
            AddExecutor(ExecutorType.Activate, CardId.Terror, () => Duel.LastChainPlayer == 1 && DefaultTrap());
            AddExecutor(ExecutorType.Activate, CardId.Ash, DefaultAshBlossomAndJoyousSpring);
            AddExecutor(ExecutorType.Activate, CardId.Ogre, DefaultGhostOgreAndSnowRabbit);
            AddExecutor(ExecutorType.Activate, CardId.Imperm, DefaultInfiniteImpermanence);
            AddExecutor(ExecutorType.Activate, CardId.Maxx, () => Duel.Player == 1 && DefaultMaxxC());
            AddExecutor(ExecutorType.Activate, CardId.Fuwalos, () => Duel.Player == 1 && Bot.GetMonsterCount() == 0 && Usable());
            AddExecutor(ExecutorType.Activate, CardId.Droll, () => Duel.Player == 1 && Usable());
            AddExecutor(ExecutorType.Activate, CardId.World, ProtectWorld);
            AddExecutor(ExecutorType.Activate, OriginalWorld, ProtectWorld);
            AddExecutor(ExecutorType.Activate, CardId.Bookmark, ProtectBookmark);
            AddExecutor(ExecutorType.Activate, CardId.Mind, MindEffect);
            AddExecutor(ExecutorType.Activate, CardId.Box, BoxGraveEffect);
            AddExecutor(ExecutorType.Activate, CardId.Ultimate, UltimateBattleEffect);
            AddExecutor(ExecutorType.Activate, CardId.Cat, OpponentCat);
            AddExecutor(ExecutorType.Activate, CardId.Destruction, () => Usable() && WantWarlock() &&
                DefaultCheckWhetherBotCanSearch() && DeckCount(CardId.Warlock) > 0 && Accept(CardId.Destruction));

            // The observed route is re-evaluated at each legal offer.
            AddExecutor(ExecutorType.Activate, CardId.Cannon, CannonLethal);
            AddExecutor(ExecutorType.Summon, CardId.Cannon, SummonCannonLethal);
            AddExecutor(ExecutorType.Activate, CardId.Cat, CatCannonLethal);
            AddExecutor(ExecutorType.SpSummon, CardId.Warlock, SummonWarlock);
            AddExecutor(ExecutorType.SpSummon, CardId.Destruction, SummonDestruction);
            AddExecutor(ExecutorType.Activate, CardId.Bookmark, BurnSpell);
            AddExecutor(ExecutorType.Activate, CardId.Table, BurnSpell);
            AddExecutor(ExecutorType.Activate, CardId.Terraforming, BurnSpell);
            AddExecutor(ExecutorType.Activate, CardId.Bifrost, BurnFieldSpell);
            AddExecutor(ExecutorType.Activate, CardId.OneForOne, OneForOne);
            AddExecutor(ExecutorType.Activate, CardId.World, WorldEffect);
            AddExecutor(ExecutorType.Activate, OriginalWorld, WorldEffect);
            AddExecutor(ExecutorType.Activate, CardId.Eyes, EyesEffect);
            AddExecutor(ExecutorType.Activate, CardId.Rabbit, RabbitEffect);
            AddExecutor(ExecutorType.Summon, CardId.Rabbit, SummonRabbit);
            AddExecutor(ExecutorType.Activate, CardId.Cat, CatEffect);
            AddExecutor(ExecutorType.Summon, CardId.Cat, () => OwnMain() && !HasMonster(CardId.Cat));
            AddExecutor(ExecutorType.Activate, CardId.Magician, MagicianEffect);
            AddExecutor(ExecutorType.Activate, CardId.Box, BoxSummon);
            AddExecutor(ExecutorType.Activate, CardId.Ultimate, RecoverUltimate);
            AddExecutor(ExecutorType.SpSummon, CardId.Ultimate, SummonUltimate);
            AddExecutor(ExecutorType.Activate, CardId.Table, StarterSearch);
            AddExecutor(ExecutorType.Activate, CardId.Bookmark, StarterSearch);
            AddExecutor(ExecutorType.Activate, CardId.Terraforming, FieldSearch);
            AddExecutor(ExecutorType.Activate, CardId.Bifrost, FieldSearch);
            AddExecutor(ExecutorType.SpSummon, CardId.Blue, BlueFallback);
            AddExecutor(ExecutorType.Summon, CardId.Box, () => OwnMain() && !HasMonster(CardId.Box) && Bot.GetMonsterCount() == 0);
            AddExecutor(ExecutorType.Activate, CardId.Mind, MindActivation);
            AddExecutor(ExecutorType.SpellSet, CardId.Terror, DefaultSpellSet);
            AddExecutor(ExecutorType.SpellSet, CardId.Imperm, DefaultSpellSet);
            AddExecutor(ExecutorType.MonsterSet, CardId.Eyes, () => OwnMain() && Bot.GetMonsterCount() == 0);
            AddExecutor(ExecutorType.Repos, () => Duel.Turn > 1 && DefaultMonsterRepos());
        }

        public override bool OnSelectHand() { return true; }

        private int DeckCount(int id) { return Bot.GetCardCountInDeck(id); }
        private int HandCount(int id) { return Bot.Hand.Count(c => c.IsCode(id)); }
        private int GraveCount(int id) { return Bot.Graveyard.Count(c => c.IsCode(id)); }
        private bool HasHand(int id) { return HandCount(id) > 0; }
        private bool HasMonster(int id) { return Bot.GetMonsters().Any(c => c.IsCode(id) && c.IsFaceup()); }
        private bool Live(int id) { return Bot.GetMonsters().Any(c => c.IsCode(id) && c.IsFaceup() && !DefaultCheckWhetherCardIsNegated(c)); }
        private bool HasSpell(int id) { return Bot.GetSpells().Any(c => c.IsCode(id) && c.IsFaceup()); }
        private bool WorldUp() { return HasSpell(CardId.World) || HasSpell(OriginalWorld); }
        private bool Available(int id) { return HasHand(id) || DeckCount(id) > 0; }
        private bool IsToon(ClientCard c)
        {
            return c.HasType(CardType.Toon) || (c.Location == CardLocation.MonsterZone && c.IsFaceup() && WorldUp()
                && c.IsCode(CardId.Rabbit, CardId.Cat, CardId.Box));
        }

        private bool Usable()
        {
            if (DefaultCheckWhetherCardIsNegated(Card)) return false;
            if (Card.IsSpell() && Card.Location != CardLocation.Grave &&
                Card.Location != CardLocation.Removed)
            {
                if (DefaultSpellWillBeNegated(Card)) return false;
                // Field spells do not occupy an Impermanence column.
                if (!Card.HasType(CardType.Field) &&
                    DefaultCheckWhetherSpellActivateWillBeNegated(Card)) return false;
            }
            return true;
        }
        private bool OwnMain()
        {
            return Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2);
        }

        // Small immutable resource projection. An upper bound, not simulated Lua legality.
        // Actual tribute commitment uses only observed LP and current legal board.
        private sealed class BurnState
        {
            public readonly int Life, Bodies, Tables, Bookmark, Recoveries;
            public BurnState(int life, int bodies, int tables, int bookmark, int recoveries)
            { Life = life; Bodies = bodies; Tables = tables; Bookmark = bookmark; Recoveries = recoveries; }

            public int MinimumSpells()
            {
                return Math.Max(0, (Life - Bodies * 500 + 999) / 1000);
            }

            public bool PotentialLethal()
            {
                // Bounded resource search: each recovered Table needs a real future prompt.
                // We never use this optimistic bound to authorize tribute payments.
                for (int used = 0; used <= Tables + Bookmark + Recoveries; used++)
                    if (Life - used * 1000 <= Bodies * 500) return true;
                return false;
            }
        }

        private BurnState ObserveBurn(int bodyLimit, int recoveryLimit)
        {
            int tables = HandCount(CardId.Table) + DeckCount(CardId.Table);
            int bookmark = !_bookmarkUsed && Available(CardId.Bookmark) ? 1 : 0;
            int recovery = Math.Max(0, recoveryLimit);
            return new BurnState(Enemy.LifePoints, bodyLimit, tables, bookmark, recovery);
        }

        // Route selection is based on actual guide-compatible starters, not
        // an optimistic count of arbitrary Toon cards. The exact supplied
        // deck has extra Tables/Bookmarks; they are burn resources, not proof of lethal.
        private bool Ftk()
        {
            // Going second is not a literal FTK, but the same Main Phase burn
            // plan remains available. Do not gate the engine on duel turn 1.
            if (!OwnMain() || _interrupted) return false;
            if (_routeChosen) return _ftk && (Live(CardId.Warlock) || DefaultCheckWhetherBotCanSearch());
            bool rabbit = HasHand(CardId.Rabbit) || HasMonster(CardId.Rabbit);
            if (!rabbit) return false; // a search can still reveal a starter
            bool discard = HasHand(CardId.Terror) || HandCount(CardId.Table) > 1 ||
                HandCount(CardId.Bookmark) > 1;
            bool one = HasHand(CardId.OneForOne) && Bot.Hand.Any(c =>
                c.IsCode(CardId.Ash, CardId.Ogre, CardId.Fuwalos, CardId.Maxx, CardId.Droll));
            _guideRoute = HasHand(CardId.Cat) || HasMonster(CardId.Cat) ? 319 :
                HasHand(CardId.Blue) ? 318 :
                discard && HasHand(CardId.Table) ? 320 :
                discard && HasHand(CardId.Bookmark) ? 321 :
                discard && HasHand(CardId.Box) ? 322 : one ? 324 : 0;
            _ftk = _guideRoute != 0 && Available(CardId.Warlock) && Available(CardId.Magician) &&
                DeckCount(CardId.Cannon) > 0 && DeckCount(CardId.World) >= (WorldUp() ? 1 : 2) &&
                DefaultCheckWhetherBotCanSearch();
            _routeChosen = true;
            Logger.DebugWriteLine("Toon route: " + (_ftk ? "guide #" + _guideRoute +
                (Duel.Turn == 1 ? " FTK" : " burn OTK") : "control; guide=" + _guideRoute +
                " Cannon deck=" + DeckCount(CardId.Cannon) + " hand=" + HandCount(CardId.Cannon)));
            return _ftk;
        }

        private bool SummonRabbit()
        {
            if (!OwnMain() || HasMonster(CardId.Rabbit)) return false;
            Ftk();
            return true;
        }

        private bool WantWarlock()
        {
            return Ftk() && Available(CardId.Warlock) &&
                ObserveBurn(4, Math.Max(0, 4 - _ultimateRecoveries)).PotentialLethal();
        }

        private bool Accept(int id)
        {
            _acceptedSource = id;
            _awaitingChain = true;
            _summonSource = 0;
            return true;
        }

        private bool AcceptSummon(int id)
        {
            _summonSource = id;
            _acceptedSource = 0;
            _awaitingChain = false;
            _materialPicks.Clear();
            return true;
        }

        public override bool OnPreActivate(ClientCard card)
        {
            bool allowed = base.OnPreActivate(card);
            // MyCard World search=1/reset=3; Rabbit ignition=2.
            if (card.IsCode(CardId.World) &&
                (ActivateDescription == Util.GetStringId(CardId.World, 1) && !AI.SelectingEffectYn ||
                 ActivateDescription == Util.GetStringId(CardId.World, 3) && AI.SelectingEffectYn) ||
                card.IsCode(CardId.Rabbit) && ActivateDescription == Util.GetStringId(CardId.Rabbit, 2))
                _myCardScripts = true;
            if (OwnMain()) TraceGuideStage();
            if (card.IsCode(CardId.World, OriginalWorld, CardId.Rabbit, CardId.Cat,
                CardId.Magician, CardId.Destruction, CardId.Ultimate, CardId.Eyes, CardId.Box, CardId.Cannon))
            {
                string offer = card.Id + " desc=" + ActivateDescription + " loc=" + card.Location +
                    " pos=" + card.Position + " yn=" + AI.SelectingEffectYn + " pre=" + allowed;
                if (_loggedOffers.Add(offer)) Logger.DebugWriteLine("Toon engine offer: " + offer);
            }
            return allowed;
        }

        private bool RabbitEffect()
        {
            if (!OwnMain() || !Usable() || AI.SelectingEffectYn || Card.Location != CardLocation.MonsterZone)
                return false;
            Ftk();
            if (DeckCount(CardId.World) == 0) return false;
            if (Ftk() && _rabbitPlacements >= 2) return false;
            // After the control board is complete, keep the recycled field spells
            // for next turn rather than replacing them for no additional search.
            if (!Ftk() && _rabbitPlacements >= 2 && HasSpell(CardId.Mind) &&
                (HasMonster(CardId.Box) || HasHand(CardId.Box))) return false;
            _rabbitPlacements++;
            return Accept(CardId.Rabbit);
        }

        private bool WorldEffect()
        {
            if (!OwnMain() || !Usable() || AI.SelectingEffectYn) return false;
            Ftk();
            if (Card.Location == CardLocation.Hand || Card.IsFacedown())
            {
                bool finish = Live(CardId.Warlock) && !HasHand(CardId.Eyes) &&
                    GraveCount(CardId.Cat) > 0 && !HasMonster(CardId.Cat) && _worldSearches < 3 &&
                    Enemy.LifePoints <= 3500;
                return (!WorldUp() && !HasHand(CardId.Rabbit) || finish) ?
                    Accept(CardId.World) : false;
            }
            // The original field spell has only one idle ignition effect.
            // The banish effect is a separate optional resolution prompt.
            if (Card.Location != CardLocation.SpellZone || !Card.IsFaceup() ||
                !DefaultCheckWhetherBotCanSearch() || Duel.CurrentChain.Count != 0) return false;
            if (!Card.IsCode(CardId.World) && !DescriptionOf(ActivateDescription, CardId.World)) return false;
            _worldSearches++;
            Logger.DebugWriteLine("Toon: Perfect World search #" + _worldSearches);
            return Accept(CardId.World);
        }

        private int ResetForCurrentChain()
        {
            ChainInfo info = Duel.GetCurrentSolvingChainInfo();
            if (info == null) return 0;
            if (info.ActivatePlayer == 0 && Ftk())
            {
                if (info.IsActivateCode(CardId.Cat) && Live(CardId.Rabbit) &&
                    !HasMonster(CardId.Magician) && DeckCount(CardId.World) > 0 &&
                    !_resetNames.Contains(CardId.Rabbit)) return CardId.Rabbit;
                if (info.IsActivateCode(CardId.Magician) && _magicianUses == 1 &&
                    !_resetNames.Contains(CardId.Magician) && Live(CardId.Magician))
                    return CardId.Magician;
                if (info.IsActivateCode(CardId.Ultimate) && !_resetNames.Contains(CardId.Ultimate) &&
                    Live(CardId.Ultimate) && Enemy.LifePoints > Bot.GetMonsterCount() * 500)
                    return CardId.Ultimate;
                // On the final Eyes activation free a zone, if the field is
                // full. Otherwise retain Cannon on field through the recovery.
                if (info.IsActivateCode(CardId.Eyes) && Bot.GetMonstersInMainZone().Count >= 5 &&
                    Live(CardId.Cannon) && !_resetNames.Contains(CardId.Cannon))
                    return CardId.Cannon;
                // Especially do not reset Rabbit on Rabbit's second placement.
                return 0;
            }
            if (info.ActivatePlayer == 0 && !Ftk())
            {
                // #254: reset Rabbit while replacing an already active World.
                // #256: reset Rabbit while Dark-Eyes places Mind Scan.
                if (info.IsActivateCode(CardId.Rabbit, CardId.Eyes) &&
                    Live(CardId.Rabbit) && DeckCount(CardId.World) > 0 &&
                    !_resetNames.Contains(CardId.Rabbit) &&
                    (!HasSpell(CardId.Mind) || _rabbitPlacements < 2))
                    return CardId.Rabbit;
                if (info.IsActivateCode(CardId.Box) && Live(CardId.Box) &&
                    !_resetNames.Contains(CardId.Box) && GraveCount(CardId.World) > 1)
                    return CardId.Box;
            }
            if (info.ActivatePlayer == 1)
            {
                ClientCard target = Bot.GetMonsters().Where(c => IsToon(c) && c.IsFaceup() &&
                    !_resetNames.Contains(c.Id) && Util.IsChainTarget(c))
                    .OrderByDescending(c => c.Attack).FirstOrDefault();
                return target == null ? 0 : target.Id;
            }
            return 0;
        }

        private bool ProtectWorld()
        {
            // Perfect World's only optional effect-confirmation prompt is
            // its temporary banish. Live replay: 116699155 (index 3);
            // reference Lua: index 1. Do not confuse these with idle search.
            if (!AI.SelectingEffectYn || !Card.IsFaceup() ||
                !DescriptionOf(ActivateDescription, CardId.World)) return false;
            int target = ResetForCurrentChain();
            Logger.DebugWriteLine("Toon World reset offer: desc=" + ActivateDescription + " target=" + target);
            if (target == 0) return false;
            _resetTarget = target;
            return true;
        }

        private bool ProtectBookmark()
        {
            return AI.SelectingEffectYn && Card.Location == CardLocation.Grave &&
                (ActivateDescription == 96 || ActivateDescription == Util.GetStringId(CardId.Bookmark, 1));
        }

        private bool CatEffect()
        {
            if (!OwnMain() || !Usable() || Card.Location != CardLocation.MonsterZone) return false;
            if (Ftk())
            {
                // #324 can put Cat on the board before Rabbit. Wait until
                // Rabbit and the first World are in place before tributing.
                if (!WorldUp() || !HasMonster(CardId.Rabbit) || _worldSearches < 1 ||
                    Live(CardId.Warlock) || HasMonster(CardId.Destruction) ||
                    HasMonster(CardId.Magician) || !Available(CardId.Magician)) return false;
                return Accept(CardId.Cat);
            }
            if (!WorldUp() && Available(CardId.Rabbit)) return Accept(CardId.Cat);
            if (WorldUp() && Enemy.GetMonsterCount() > 0 &&
                (Available(CardId.Box) || Available(CardId.Blue) || Available(CardId.Rabbit)))
                return Accept(CardId.Cat);
            // #256: trade a spent Rabbit for a fresh copy, keeping Cat as an
            // interruption. Do not sacrifice Cat to build a worse control board.
            if (WorldUp() && HasMonster(CardId.Rabbit) && _rabbitPlacements >= 2 &&
                DeckCount(CardId.World) > 0 && DeckCount(CardId.Rabbit) > 0 &&
                !HasMonster(CardId.Box) && !HasHand(CardId.Box))
                return Accept(CardId.Cat);
            return false;
        }

        private bool OpponentCat()
        {
            return Duel.Player == 1 && WorldUp() && Enemy.GetMonsterCount() > 0 &&
                Usable() && Card.Location == CardLocation.MonsterZone &&
                (Available(CardId.Box) || Available(CardId.Blue) || Available(CardId.Rabbit))
                && Accept(CardId.Cat);
        }

        private bool MagicianEffect()
        {
            if (!OwnMain() || !Usable() || Card.Location != CardLocation.MonsterZone ||
                !Bot.Hand.Any(c => c.HasSetcode(ToonSet))) return false;
            int mode;
            if (Ftk())
            {
                if (_rabbitPlacements < 2 || _worldSearches < 2 || _magicianUses >= 2) return false;
                if (!_magicianSearched && DefaultCheckWhetherBotCanSearch() &&
                    (DeckCount(CardId.Table) > 0 || (!_bookmarkUsed && DeckCount(CardId.Bookmark) > 0)))
                    mode = 2;
                else if (!HasMonster(CardId.Cannon) && DeckCount(CardId.Cannon) > 0)
                    mode = 1;
                else return false;
            }
            else
            {
                if (!HasMonster(CardId.Blue) && DeckCount(CardId.Blue) > 0) mode = 1;
                else if (DefaultCheckWhetherBotCanSearch() && !HasHand(CardId.Terror) &&
                    !HasSpell(CardId.Terror) && DeckCount(CardId.Terror) > 0) mode = 2;
                else return false;
            }
            // MyCard c21296502.lua: e5 index 0 summon; e6 index 1 search.
            // Select the correct actual offer before cost or activation.
            bool split = IsSplitMagician();
            if (split && ActivateDescription != Util.GetStringId(CardId.Magician, mode == 2 ? 1 : 0))
                return false;
            _magicianMode = mode;
            _magicianPending = true;
            _magicianFuelBefore = HandCount(CardId.Table) + HandCount(CardId.Bookmark);
            _magicianUses++;
            Logger.DebugWriteLine("Toon Magician accepted: desc=" + ActivateDescription +
                " mode=" + (mode == 2 ? "search" : "summon") + " split=" + split);
            return Accept(CardId.Magician);
        }

        private bool SummonDestruction()
        {
            return OwnMain() && WantWarlock() && Live(CardId.Magician) && HasMonster(CardId.Cannon) &&
                _magicianSearched && (HasHand(CardId.Table) || HasHand(CardId.Bookmark)) &&
                AcceptSummon(CardId.Destruction);
        }

        private bool SummonWarlock()
        {
            return OwnMain() && WantWarlock() && HasMonster(CardId.Destruction) &&
                AcceptSummon(CardId.Warlock);
        }

        private bool BurnSpell()
        {
            if (!OwnMain() || !Live(CardId.Warlock) || !Usable() || !DefaultCheckWhetherBotCanSearch() ||
                Card.Location == CardLocation.Grave) return false;
            if (Card.IsCode(CardId.Bookmark))
            {
                if (_bookmarkUsed) return false;
                // #320/#321: Table must obtain the missing second Blue
                // before Bookmark obtains Box.
                if (BlueMaterials() < 2 && HasHand(CardId.Table) &&
                    !HasHand(CardId.Box) && !HasMonster(CardId.Box)) return false;
                _bookmarkUsed = true;
            }
            if (Card.IsCode(CardId.Table))
            {
                if (HasHand(CardId.Box) && !HasMonster(CardId.Box) && !_boxSummoned &&
                    BlueMaterials() >= 2) return false;
                // Do not spend extra Tables before the first fusion if its
                // required material and a spent Table are already available.
                if (Ftk() && Enemy.LifePoints > 3500 && _ultimateSummons == 0 &&
                    GraveCount(CardId.Table) > 0 && BlueMaterials() >= 2 &&
                    HasMonster(CardId.Box) && HasMonster(CardId.Rabbit)) return false;
            }
            if (Card.IsCode(CardId.Terraforming) && DeckCount(CardId.World) == 0) return false;
            if (_burnStartLp == 0) _burnStartLp = Enemy.LifePoints;
            return Accept(Card.Id);
        }

        private bool BurnFieldSpell()
        {
            if (!OwnMain() || !Live(CardId.Warlock) || !Usable() ||
                !DefaultCheckWhetherBotCanSearch() || DeckCount(CardId.World) == 0) return false;
            // Bifrost is a Normal Spell but must leave two Ultimates available.
            if (!Bot.ExtraDeck.Any(c => c.IsCode(CardId.Odin)) ||
                !Bot.ExtraDeck.Any(c => c.IsCode(CardId.ChaosAngel)) ||
                Bot.ExtraDeck.Count(c => c.IsCode(CardId.Ultimate)) < 3) return false;
            return Accept(CardId.Bifrost);
        }

        private bool SummonCannonLethal()
        {
            // The core supplies the legal summon offer, including remaining
            // Normal Summons. Cannon can tribute itself for the last 500.
            return OwnMain() && !HasMonster(CardId.Cannon) &&
                Enemy.LifePoints > 0 && Enemy.LifePoints <= 500 * (Bot.GetMonsterCount() + 1);
        }

        private bool CatCannonLethal()
        {
            if (!OwnMain() || !WorldUp() || !Usable() ||
                Card.Location != CardLocation.MonsterZone || HasMonster(CardId.Cannon) ||
                !Available(CardId.Cannon) || Enemy.LifePoints <= 0 ||
                Enemy.LifePoints > 500 * Bot.GetMonsterCount()) return false;
            // Conservatively assume one of our monsters must be tributed.
            _catLethal = true;
            return Accept(CardId.Cat);
        }

        private bool CannonLethal()
        {
            // Never commit on a model's future damage or an expected resurrection.
            return OwnMain() && Duel.CurrentChain.Count == 0 && Usable() &&
                Enemy.LifePoints > 0 && Enemy.LifePoints <= 500 * Bot.GetMonsterCount() &&
                Accept(CardId.Cannon);
        }

        private bool StarterSearch()
        {
            if (!OwnMain() || !Usable() || !DefaultCheckWhetherBotCanSearch() || Card.Location == CardLocation.Grave) return false;
            if (Ftk() && !Live(CardId.Warlock) && (HasHand(CardId.Rabbit) || HasMonster(CardId.Rabbit))) return false;
            bool book = Card.IsCode(CardId.Bookmark);
            if (book && _bookmarkUsed) return false;
            bool needRabbit = !HasHand(CardId.Rabbit) && !HasMonster(CardId.Rabbit) &&
                DeckCount(CardId.Rabbit) > 0 && !_normalUsed;
            bool needCat = !HasHand(CardId.Cat) && !HasMonster(CardId.Cat) &&
                !HasMonster(CardId.Magician) && !Live(CardId.Warlock) && DeckCount(CardId.Cat) > 0;
            bool needWorld = !WorldUp() && !HasHand(CardId.World) && DeckCount(CardId.World) > 0;
            // Reserve Normal Spells for Warlock if the route already has access.
            if (Ftk() && (HasMonster(CardId.Magician) || HasMonster(CardId.Destruction) ||
                HasMonster(CardId.Cannon))) return false;
            if (book && !(needRabbit || needCat || needWorld || !Ftk())) return false;
            if (!book && Ftk() && !needWorld && !needRabbit && !(needCat && !WorldUp())) return false;
            if (!book && Ftk() && HasHand(CardId.Bookmark) && needRabbit) return false;
            if (book) _bookmarkUsed = true;
            return Accept(Card.Id);
        }

        private bool FieldSearch()
        {
            if (!OwnMain() || !Usable() || !DefaultCheckWhetherBotCanSearch() || WorldUp() || HasHand(CardId.World) ||
                DeckCount(CardId.World) == 0 || HasHand(CardId.Rabbit)) return false;
            if (Card.IsCode(CardId.Bifrost) && (!Bot.ExtraDeck.Any(c => c.IsCode(CardId.Odin)) ||
                !Bot.ExtraDeck.Any(c => c.IsCode(CardId.ChaosAngel)) ||
                Bot.ExtraDeck.Count(c => c.IsCode(CardId.Ultimate)) < 3)) return false;
            return Accept(Card.Id);
        }

        private bool OneForOne()
        {
            if (!OwnMain() || !Usable() || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand) ||
                HasMonster(CardId.Cat) || HasHand(CardId.Cat) ||
                DeckCount(CardId.Cat) == 0 || !Bot.Hand.Any(c => c.IsCode(CardId.Ash, CardId.Ogre,
                    CardId.Fuwalos, CardId.Maxx, CardId.Droll))) return false;
            Ftk(); // classify before paying the cost or losing the starter spell
            return Accept(CardId.OneForOne);
        }

        private bool BoxSummon()
        {
            if (!OwnMain() || Card.Location != CardLocation.Hand || !Usable() || !WorldUp() ||
                (Ftk() && !Live(CardId.Warlock))) return false;
            _boxSummoned = true;
            return Accept(CardId.Box);
        }

        private bool BoxGraveEffect()
        {
            if (Card.Location != CardLocation.MonsterZone || !Usable() ||
                AI.SelectingEffectYn || !DescriptionOf(ActivateDescription, CardId.Box)) return false;
            // On our turn only recycle a spent Table when none remains accessible.
            if (OwnMain() && Live(CardId.Warlock) && HandCount(CardId.Table) == 0 &&
                DeckCount(CardId.Table) == 0 && GraveCount(CardId.Table) > 0 &&
                (HasHand(CardId.Bookmark) && !_bookmarkUsed || Live(CardId.Ultimate)))
                return false; // recovery is preferable; do not remove its target.
            if (OwnMain() && !OnBurnRoute() && GraveCount(CardId.World) > 0 &&
                DeckCount(CardId.World) == 0 && HasMonster(CardId.Rabbit) && _worldSearches < 3)
                return Accept(CardId.Box);
            ClientCard last = Duel.GetCurrentChainCard();
            return Duel.LastChainPlayer == 1 && last != null && last.Controller == 1 &&
                Enemy.Graveyard.Any(c => c.IsCode(last.Id) && c.Id != 0) && Accept(CardId.Box);
        }

        private bool RecoverUltimate()
        {
            // On our idle menu, Ultimate's ignition recovery is its only
            // activatable effect; its battle protection is not an idle action.
            if (!OwnMain() || !Usable() || AI.SelectingEffectYn ||
                Card.Location != CardLocation.MonsterZone || Duel.CurrentChain.Count != 0 ||
                !DescriptionOf(ActivateDescription, CardId.Ultimate)) return false;
            if (Live(CardId.Warlock) && GraveCount(CardId.Table) > 0 &&
                Enemy.LifePoints > 500 * Bot.GetMonsterCount())
            {
                _ultimateRecoveries++;
                return Accept(CardId.Ultimate);
            }
            return !Ftk() && Bot.Graveyard.Any(c => c.IsCode(CardId.Bookmark, CardId.Table,
                CardId.World, CardId.Rabbit, CardId.Cat, CardId.Box, CardId.Eyes, CardId.Terror)) &&
                Accept(CardId.Ultimate);
        }

        private bool UltimateBattleEffect()
        {
            return Duel.Player == 1 && DescriptionOf(ActivateDescription, CardId.Ultimate) && Usable();
        }

        private bool SummonUltimate()
        {
            if (!OwnMain() || !Usable()) return false;
            if (Ftk() && !Live(CardId.Warlock)) return false;
            if (Live(CardId.Warlock))
            {
                if (GraveCount(CardId.Table) == 0 || Enemy.LifePoints <= Bot.GetMonsterCount() * 500)
                    return false;
                // The guide's loop: 2 Blue + Rabbit, 2 Blue + old Ultimate,
                // then Blue + old Ultimate + Box. Never fuse away Cannon,
                // Warlock or the Cat reserved for the four-tribute finish.
                if (BlueMaterials() < 1) return false;
                bool oldUltimate = HasMonster(CardId.Ultimate);
                // First Ultimate must preserve Box to be the third fusion's
                // material. Don't contact fuse before Box is actually summoned.
                if (Ftk() && !oldUltimate && _ultimateSummons == 0 &&
                    (!HasMonster(CardId.Box) || BlueMaterials() < 2 || !HasMonster(CardId.Rabbit)))
                    return false;
                if (Ftk() && oldUltimate && _ultimateRecoveries < 2) return false;
                if (!oldUltimate && !(BlueMaterials() >= 2 && HasMonster(CardId.Rabbit)) &&
                    !(BlueMaterials() >= 1 && HasMonster(CardId.Rabbit) && HasMonster(CardId.Box))) return false;
                if (oldUltimate && BlueMaterials() < 2 && !HasMonster(CardId.Box)) return false;
                // Preserve an available second recovery before replacing it;
                // the recovery handler is earlier in the executor list.
                if (_ultimateSummons >= 6) return false;
                _ultimateSummons++;
                Logger.DebugWriteLine("Toon FTK contact fusion #" + _ultimateSummons +
                    " LP=" + Enemy.LifePoints + " blue=" + BlueMaterials());
                return AcceptSummon(CardId.Ultimate);
            }
            if (HasMonster(CardId.Ultimate) || BlueMaterials() == 0) return false;
            // Control is not an unconditional fusion route. Only contact
            // fuse with expendable resources, never consume the established
            // Rabbit/Cat/Box interaction engine just to produce a 4500 body.
            var safe = Bot.Hand.Concat(Bot.Graveyard).Concat(Bot.GetMonsters())
                .Where(ControlFusionMaterial).ToList();
            if (safe.Count < 3 || !safe.Any(c => c.IsCode(CardId.Blue))) return false;
            return AcceptSummon(CardId.Ultimate);
        }

        private bool EyesEffect()
        {
            if (!OwnMain() || !Usable() || Card.Location != CardLocation.Hand) return false;
            if (Live(CardId.Warlock) && GraveCount(CardId.Cat) > 0 && !HasMonster(CardId.Cat) &&
                (Enemy.LifePoints <= 2500 || _ultimateSummons >= 3))
                _eyesMode = 2;
            else if (Ftk() || PreserveOpening() || Live(CardId.Warlock)) return false;
            else if (!HasSpell(CardId.Mind) && Available(CardId.Mind) && !Ftk()) _eyesMode = 1;
            else if (!Ftk() && Bot.Graveyard.Any(c => c.IsCode(CardId.Rabbit, CardId.Cat, CardId.Box, CardId.Blue, CardId.Magician)))
                _eyesMode = 2;
            else return false;
            return Accept(CardId.Eyes);
        }

        private bool BlueFallback()
        {
            return OwnMain() && !Ftk() && WorldUp() && Bot.LifePoints > 500 &&
                Bot.GetMonsterCount() >= 3 && !HasMonster(CardId.Blue) &&
                !HasMonster(CardId.Ultimate) && !HasMonster(CardId.Cat) &&
                !HasMonster(CardId.Box) && AcceptSummon(CardId.Blue);
        }

        private bool MindActivation()
        {
            return OwnMain() && Usable() && Card.Location == CardLocation.Hand && !HasSpell(CardId.Mind);
        }

        private int RevealedThreat()
        {
            // Only actual revealed IDs in the protocol observation, never hidden slots.
            int[] priorities = { CardId.Droll, 27204311, CardId.Imperm, 97268402,
                CardId.Ash, CardId.Ogre, 10000000, CardId.Maxx, CardId.Fuwalos };
            foreach (int id in priorities)
                if (Enemy.Hand.Any(c => c.Id != 0 && c.IsCode(id)) &&
                    !Duel.CurrentChain.Any(c => c.IsCode(id))) return id;
            if (Duel.Player == 1)
            {
                ClientCard known = Enemy.GetMonsters().Where(c => c.IsFaceup() && c.Id != 0 &&
                    !c.IsDisabled() && c.HasType(CardType.Effect) && !Duel.CurrentChain.Any(x => x.IsCode(c.Id)))
                    .OrderByDescending(c => c.Attack).FirstOrDefault();
                if (known != null) return known.Id;
            }
            return 0;
        }

        private bool MindEffect()
        {
            if (Card.Location == CardLocation.Hand || !Card.IsFaceup() || !Usable() ||
                ActivateDescription != Util.GetStringId(CardId.Mind, _myCardScripts ? 1 : 0)) return false;
            int id = RevealedThreat();
            if (id == 0) return false;
            _mindName = id;
            return Accept(CardId.Mind);
        }

        public override int OnAnnounceCard(IList<int> avail)
        {
            if (_mindName != 0 && avail.Contains(_mindName)) return _mindName;
            return base.OnAnnounceCard(avail);
        }

        // Resolution uses the active ChainInfo snapshot; activation prompts use the
        // current chain card. The accepted-action fallback is only for pre-chain
        // costs/procedures where the protocol has not created a link yet.
        private int PromptSource()
        {
            // Cost/target prompts may precede MSG_CHAINING, even when another
            // player already has a link on the chain. Never use that older link.
            if (_awaitingChain) return _acceptedSource;
            ChainInfo info = Duel.GetCurrentSolvingChainInfo();
            if (info != null)
            {
                if (info.ActivatePlayer != 0) return 0;
                if (DescriptionOf(info.ActivateDescription, CardId.World)) return CardId.World;
                return info.ActivateId;
            }
            ClientCard current = Duel.GetCurrentChainCard();
            if (current != null) return current.Controller == 0 ? current.Id : 0;
            return 0;
        }

        public override void OnChaining(int player, ClientCard card)
        {
            // The current main core calls this before appending ChainInfo.
            _awaitingChain = false;
            _acceptedSource = 0;
            _summonSource = 0;
            _materialPicks.Clear();
            base.OnChaining(player, card);
        }

        private int SearchScore(ClientCard c, int source)
        {
            int id = c.Id;
            bool ftk = Ftk(), warlock = Live(CardId.Warlock);
            if (source == CardId.Destruction) return id == CardId.Warlock ? 1000 : 0;
            if (source == CardId.Terraforming || source == CardId.Bifrost || source == CardId.Rabbit)
                return id == CardId.World ? 1000 : 0;
            // Replay opening: using Table for World rather than Bookmark
            // preserves the Bookmark for Box, and Eyes for the final Cat.
            if (!warlock && !HasHand(CardId.Rabbit) && !HasMonster(CardId.Rabbit) && !_normalUsed &&
                source == CardId.Table && HasHand(CardId.Bookmark) && !_bookmarkUsed &&
                HasHand(CardId.Blue) && HasHand(CardId.Eyes) && !WorldUp() && !HasHand(CardId.World) &&
                DeckCount(CardId.Rabbit) > 0 && id == CardId.World) return 20000;
            if (!warlock && !HasHand(CardId.Rabbit) && !HasMonster(CardId.Rabbit) && !_normalUsed &&
                source == CardId.Bookmark && id == CardId.Rabbit) return 20000;
            if (source == CardId.Ultimate && warlock && id == CardId.Table) return 10000;
            if (warlock)
            {
                // Remaining LP is observed before the current Normal Spell's
                // damage. At <=3000, the last Table can fetch the third World;
                // Eyes then restores Cat as the final tribute body.
                if (source == CardId.World && id == CardId.Eyes && !HasMonster(CardId.Cat) &&
                    GraveCount(CardId.Cat) > 0 && !HasHand(id)) return 10000;
                if (source == CardId.Bookmark)
                {
                    if (id == CardId.Blue && BlueMaterials() < 2 &&
                        (HasHand(CardId.Box) || HasMonster(CardId.Box))) return 11000;
                    if (id == CardId.Box && !HasHand(id) && !HasMonster(id)) return 10000;
                    if (id == CardId.Blue && BlueMaterials() < 2) return 9800;
                }
                if (source == CardId.Table)
                {
                    if (Enemy.LifePoints <= 3000 && _worldSearches < 3 &&
                        !HasMonster(CardId.Cat) && GraveCount(CardId.Cat) > 0 &&
                        !HasHand(CardId.Eyes) && !HasHand(CardId.World) && id == CardId.World)
                        return 10000;
                    if (id == CardId.Blue && BlueMaterials() < 2 &&
                        (HasHand(CardId.Bookmark) || _bookmarkUsed) && _ultimateSummons == 0) return 11000;
                    if (id == CardId.Bookmark && !_bookmarkUsed && !HasHand(id) &&
                        (!HasHand(CardId.Box) || BlueMaterials() < 2 || Enemy.LifePoints > 4000))
                        return 9900;
                    if (id == CardId.Blue && BlueMaterials() < 2) return 9800;
                    // This deck has three Tables. Extra copies are valid
                    // additional fuel, but don't replace the first Box/Blue search.
                    if (id == CardId.Table) return 9700;
                    if (id == CardId.Box && !HasHand(id) && !HasMonster(id)) return 9600;
                }
                if (id == CardId.Blue && BlueMaterials() < 2) return 9000;
                if (id == CardId.Box && !HasHand(id) && !HasMonster(id)) return 8900;
                if (id == CardId.Bookmark && !_bookmarkUsed && !HasHand(id)) return 8800;
                if (id == CardId.Table) return 8700;
                if (id == CardId.Eyes && !HasHand(id) && GraveCount(CardId.Cat) > 0) return 8600;
                if (id == CardId.World && _worldSearches < 3 && !HasHand(id)) return 8500;
            }
            if (ftk)
            {
                if (source == CardId.Magician)
                {
                    // First magician activation searches, never consumes the
                    // final Normal Spell as discard. Both branches are mandatory.
                    if (id == CardId.Bookmark && HasHand(CardId.Table) && !HasHand(id) && !_bookmarkUsed)
                        return 11000;
                    if (id == CardId.Table && !HasHand(id)) return 10000;
                    if (id == CardId.Bookmark && !HasHand(id) && !_bookmarkUsed) return 9900;
                    if (id == CardId.Table) return 9800;
                }
                if (source == CardId.World)
                {
                    if (id == CardId.Cat && !HasHand(id) && !HasMonster(id) &&
                        !HasMonster(CardId.Magician) && !HasMonster(CardId.Destruction) &&
                        !HasMonster(CardId.Cannon)) return 10000;
                    if (id == CardId.Blue && BlueMaterials() < 2) return 9900;
                }
                if (id == CardId.Table && !HasHand(id)) return 9700;
            }
            // Standard field line #254 and Rabbit line #256. Table cannot add
            // Rabbit/Cat directly; Bookmark bridges the archetype restriction.
            bool rabbit = HasHand(CardId.Rabbit) || HasMonster(CardId.Rabbit);
            bool cat = HasHand(CardId.Cat) || HasMonster(CardId.Cat);
            bool box = HasHand(CardId.Box) || HasMonster(CardId.Box);
            bool mind = HasSpell(CardId.Mind) || HasHand(CardId.Mind) || HasHand(CardId.Eyes);
            if (!rabbit && !_normalUsed)
            {
                if (id == CardId.Rabbit) return 1600;
                if (id == CardId.Bookmark && !_bookmarkUsed && !HasHand(id) && DeckCount(CardId.Rabbit) > 0) return 1550;
            }
            if (id == CardId.World && !WorldUp() && !HasHand(id)) return 1500;
            if (rabbit && !mind && id == CardId.Eyes) return 1480;
            if (rabbit && !mind && id == CardId.Mind) return 1470;
            if (rabbit && mind && !cat && !box && _worldSearches < 3 &&
                DeckCount(CardId.World) > 0 && id == CardId.Cat) return 1450;
            if (!box && WorldUp() && id == CardId.Box) return 1430;
            if (!cat && rabbit && id == CardId.Cat && DeckCount(CardId.World) > 0) return 1420;
            if (id == CardId.Bookmark && !_bookmarkUsed && !HasHand(id) &&
                (!cat || !rabbit || !box)) return 1410;
            if (id == CardId.Eyes && !mind) return 1350;
            if (id == CardId.Mind && !mind) return 1340;
            if (id == CardId.Cat && !cat) return 1300;
            if (id == CardId.Box && !box) return 1250;
            if (id == CardId.Terror && !HasHand(id) && !Bot.GetSpells().Any(x => x.IsCode(id)) &&
                (box || Bot.GetMonsters().Any(x => x.IsFaceup() && IsToon(x)))) return 1200;
            if (id == CardId.Blue) return 400 - HandCount(id) * 50;
            if (id == CardId.Table) return 300;
            if (id == CardId.Warlock || id == CardId.Cannon || id == CardId.Terror) return -100;
            return 10;
        }

        private int DiscardScore(ClientCard c)
        {
            if (c.IsCode(CardId.Terror) && Ftk() && _magicianUses <= 1 &&
                HandCount(CardId.Blue) < 2) return 1100;
            if (Ftk() && _magicianUses <= 1 && c.IsCode(CardId.Table, CardId.Bookmark) &&
                HandCount(c.Id) > 1 && HandCount(CardId.Blue) < 2) return 1050;
            if (c.IsCode(CardId.Blue)) return 1000;
            if (Ftk() && c.IsCode(CardId.Table, CardId.Bookmark) && HandCount(c.Id) == 1) return -2000;
            if (c.IsCode(CardId.Bookmark) && (_bookmarkUsed || HandCount(c.Id) > 1)) return 800;
            if (c.IsCode(CardId.Table) && HandCount(c.Id) > 1) return 600;
            if (c.IsCode(CardId.World) && (WorldUp() || HandCount(c.Id) > 1)) return 500;
            if (c.IsCode(CardId.Terror)) return Ftk() ? 400 : 0;
            if (c.IsCode(CardId.Cannon, CardId.Warlock, CardId.Magician)) return -1000;
            return 100;
        }

        private int CannonTributeScore(ClientCard c)
        {
            if (c.IsCode(CardId.Cannon)) return -10000;
            if (c.IsCode(CardId.Warlock)) return -1000;
            if (c.IsCode(CardId.Cat)) return 10000;
            if (c.IsCode(CardId.Ultimate)) return 9000;
            return 1000 - c.Attack;
        }

        private bool ControlFusionMaterial(ClientCard c)
        {
            if (c.IsCode(CardId.Cannon, CardId.Warlock, CardId.Cat)) return false;
            if (c.Location == CardLocation.MonsterZone &&
                c.IsCode(CardId.Rabbit, CardId.Box, CardId.Magician, CardId.Ultimate)) return false;
            // Rabbit/Box/Cat are Toon monsters only while face-up on field.
            return c.HasType(CardType.Toon);
        }

        private int MaterialScore(ClientCard c)
        {
            if (!Live(CardId.Warlock) && !ControlFusionMaterial(c)) return -10000;
            if (c.IsCode(CardId.Cannon, CardId.Warlock, CardId.Cat)) return -10000;
            if (!Live(CardId.Warlock) && c.Location != CardLocation.MonsterZone)
                return c.IsCode(CardId.Blue) ? 10000 : 9500;
            if (c.IsCode(CardId.Blue))
                return !_materialPicks.Any(x => x.IsCode(CardId.Blue)) ? 10000 : 9000;
            if (c.IsCode(CardId.Ultimate)) return 9500;
            if (c.IsCode(CardId.Rabbit)) return 8500;
            if (c.IsCode(CardId.Box)) return 8000;
            return c.Location == CardLocation.Grave ? 1000 : 100;
        }

        private IList<ClientCard> ContactMaterials(IList<ClientCard> cards, int min, int max, bool cancelable)
        {
            if (min == 0 && cancelable && _materialPicks.Count >= 3) return new List<ClientCard>();
            var ordered = cards.Where(c => c.Controller == 0 && !_materialPicks.Contains(c) &&
                (Live(CardId.Warlock) ? !c.IsCode(CardId.Cannon, CardId.Warlock, CardId.Cat) :
                    ControlFusionMaterial(c)))
                .OrderByDescending(MaterialScore).ToList();
            if (ordered.Count < min) return null;
            int remaining = Math.Max(0, 3 - _materialPicks.Count);
            int count = Math.Min(max, Math.Min(ordered.Count, Math.Max(min, remaining)));
            if (count == 0) return min == 0 && cancelable ? new List<ClientCard>() : null;
            var picked = ordered.Take(count).ToList();
            foreach (ClientCard c in picked) _materialPicks.Add(c);
            Logger.DebugWriteLine("Toon contact material: " + string.Join(", ", picked.Select(c => c.Name)));
            return picked;
        }

        private IList<ClientCard> Pick(IList<ClientCard> cards, int min, int max, Func<ClientCard, int> score)
        {
            if (cards.Count < min) return null;
            int count = Math.Min(max, Math.Max(min, 1));
            var picked = cards.OrderByDescending(score).Take(count).ToList();
            if (picked.Count > 0)
                Logger.DebugWriteLine("Toon selection: " + string.Join(", ", picked.Select(c => c.Name + " (" + c.Id + ")")));
            return picked;
        }

        public override IList<ClientCard> OnSelectCard(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            if (cards.Count == 0) return base.OnSelectCard(cards, min, max, hint, cancelable);
            if (_resetTarget != 0 && hint == HintMsg.Remove)
            {
                ClientCard target = cards.FirstOrDefault(c => c.Controller == 0 && c.IsCode(_resetTarget));
                int id = _resetTarget;
                _resetTarget = 0;
                if (target != null && min <= 1 && max >= 1)
                {
                    _resetNames.Add(id);
                    Logger.DebugWriteLine("Toon World reset: " + id);
                    return new List<ClientCard> { target };
                }
                if (min == 0 && cancelable) return new List<ClientCard>();
            }

            int source = PromptSource();
            if (Duel.GetCurrentSolvingChainInfo() == null && Duel.CurrentChain.Count == 0)
            {
                if (_summonSource == CardId.Ultimate && cards.All(c => c.Controller == 0) &&
                    (hint == HintMsg.FusionMaterial || hint == HintMsg.ToDeck || hint == HintMsg.Select ||
                     cards.All(c => c.IsMonster() && (c.Location == CardLocation.Hand ||
                         c.Location == CardLocation.Grave || c.Location == CardLocation.MonsterZone))))
                    return ContactMaterials(cards, min, max, cancelable);
                if (_summonSource == CardId.Destruction && hint == HintMsg.Remove)
                    return Pick(cards, min, max, c => c.IsCode(CardId.Magician) ? 1000 : 0);
                if (_summonSource == CardId.Warlock && (hint == HintMsg.Release || hint == HintMsg.Tribute))
                    return Pick(cards, min, max, c => c.IsCode(CardId.Destruction) ? 1000 : 0);
            }

            if (source == CardId.Cannon && (hint == HintMsg.Release || hint == HintMsg.Tribute))
                return Pick(cards, min, max, CannonTributeScore);
            if (source == CardId.Magician && hint == HintMsg.Discard)
                return Pick(cards, min, max, DiscardScore);
            if (source == CardId.Cat && hint == HintMsg.Release && _catLethal)
                return Pick(cards, min, max, c => c.Controller == 1 ? 30000 + c.Attack :
                    c.IsCode(CardId.Cat) ? 1000 : 2000 - c.Attack);
            if (source == CardId.Cat && hint == HintMsg.Release)
                return Pick(cards, min, max, c => Ftk() && c.Controller == 0 && c.IsCode(CardId.Cat) ? 30000 :
                    c.Controller == 1 ? 20000 + c.Attack :
                    !Ftk() && WorldUp() && c.IsCode(CardId.Rabbit) ? 1500 :
                    c.IsCode(CardId.Cat) ? 1000 : -c.Attack);
            if (source == CardId.Cat && hint == HintMsg.SpSummon && _catLethal)
                return Pick(cards, min, max, c => c.IsCode(CardId.Cannon) ? 10000 : 0);
            if (source == CardId.Cat && hint == HintMsg.SpSummon)
                return Pick(cards, min, max, c => Ftk() && !HasMonster(CardId.Magician) && c.IsCode(CardId.Magician) ? 1000 :
                    !HasMonster(CardId.Rabbit) && c.IsCode(CardId.Rabbit) ? 900 :
                    c.IsCode(CardId.Box) && !HasMonster(CardId.Box) ? 800 :
                    c.IsCode(CardId.Blue) ? 700 : 0);
            if (source == CardId.Magician && hint == HintMsg.SpSummon)
                return Pick(cards, min, max, c => Ftk() && c.IsCode(CardId.Cannon) ? 1000 : c.IsCode(CardId.Blue) ? 800 : 0);
            if (source == CardId.OneForOne && hint == HintMsg.ToGrave)
                return Pick(cards, min, max, c => c.IsCode(CardId.Fuwalos, CardId.Maxx, CardId.Droll, CardId.Ogre, CardId.Ash) ? 1000 : -1000);
            if (source == CardId.OneForOne && hint == HintMsg.SpSummon)
                return Pick(cards, min, max, c => c.IsCode(CardId.Cat) ? 1000 : 0);
            if (source == CardId.Bifrost && hint == HintMsg.Remove)
            {
                if (min == 0 && cancelable) return new List<ClientCard>();
                return Pick(cards, min, max, c => c.IsCode(CardId.Odin) ? 1000 :
                    c.IsCode(CardId.ChaosAngel) ? 900 : c.IsCode(CardId.Ultimate) ? 800 : -1000);
            }
            if (source == CardId.Box && hint == HintMsg.ToDeck)
                return Pick(cards, min, max, c => OwnMain() && !Ftk() && c.Controller == 0 && c.IsCode(CardId.World) ? 10000 :
                    c.Controller == 1 ? 1000 + c.Attack : -1000);
            if (source == CardId.Box && (DescriptionOf(hint, CardId.Box) || hint == HintMsg.AddToHand || hint == HintMsg.Set))
                return Pick(cards, min, max, c => c.IsCode(CardId.Terror) ? 1000 : 0);
            if (source == CardId.Eyes && hint == HintMsg.ToField)
                return Pick(cards, min, max, c => c.IsCode(CardId.Mind) ? 1000 : 0);
            if (source == CardId.Eyes && hint == HintMsg.AddToHand)
                return Pick(cards, min, max, c => c.IsCode(CardId.Cat) ? 1000 :
                    c.IsCode(CardId.Rabbit) ? 900 : c.IsCode(CardId.Box) ? 800 : c.Attack / 10);
            if (source == CardId.Rabbit && (DescriptionOf(hint, CardId.Rabbit) || hint == HintMsg.AddToHand ||
                cards.All(c => c.Controller == 0 && c.Location == CardLocation.Deck && c.IsSpell())))
                return Pick(cards, min, max, c => SearchScore(c, source));
            if (hint == HintMsg.AddToHand && (source == CardId.World || source == CardId.Table ||
                source == CardId.Bookmark || source == CardId.Magician || source == CardId.Ultimate ||
                source == CardId.Destruction || source == CardId.Terraforming || source == CardId.Bifrost))
                return Pick(cards, min, max, c => SearchScore(c, source));
            // Some server builds report the changed World code or omit its
            // source description. The actual offered own-deck search targets
            // remain authoritative; never choose an arbitrary first candidate.
            if (OwnMain() && hint == HintMsg.AddToHand &&
                cards.All(c => c.Controller == 0 && c.Location == CardLocation.Deck) &&
                cards.Any(c => c.IsCode(CardId.Rabbit, CardId.World, CardId.Bookmark, CardId.Box,
                    CardId.Eyes, CardId.Cat, CardId.Table)))
            {
                Logger.DebugWriteLine("Toon search prompt fallback: source=" + source);
                return Pick(cards, min, max, c => SearchScore(c, source));
            }
            return base.OnSelectCard(cards, min, max, hint, cancelable);
        }

        public override IList<ClientCard> OnSelectTribute(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            if (_summonSource == CardId.Warlock || PromptSource() == CardId.Cannon)
            {
                bool warlock = _summonSource == CardId.Warlock;
                var ordered = cards.OrderByDescending(c => warlock
                    ? (c.IsCode(CardId.Destruction) ? 10000 : 0)
                    : CannonTributeScore(c)).ToList();
                // Tribute prompts use tribute-value sums, not ordinary card counts.
                return AI.FindTributeSelection(ordered, min, max);
            }
            return base.OnSelectTribute(cards, min, max, hint, cancelable);
        }

        public override IList<ClientCard> OnSelectFusionMaterial(IList<ClientCard> cards, int min, int max)
        {
            if (_summonSource == CardId.Ultimate) return ContactMaterials(cards, min, max, false);
            return base.OnSelectFusionMaterial(cards, min, max);
        }

        public override int OnSelectOption(IList<int> options)
        {
            int source = PromptSource();
            int choice = -1;
            if (options.Count == 1) choice = 0;
            else if (source == CardId.Rabbit || options.Any(x => DescriptionOf(x, CardId.Rabbit)))
                // aux.ToHandOrElse offers [add, place]; the literal add label
                // in reference Lua is 573, not 1190.
                choice = 1;
            else if (source == CardId.Box || options.Any(x => DescriptionOf(x, CardId.Box)))
                choice = Ftk() ? 0 : 1;
            else if (_magicianMode != 0 &&
                (source == CardId.Magician || options.Any(x => DescriptionOf(x, CardId.Magician))))
            {
                choice = options.IndexOf(Util.GetStringId(CardId.Magician, _magicianMode));
                if (choice < 0) choice = _magicianMode == 2 ? 1 : 0;
            }
            else if (_eyesMode != 0 &&
                (source == CardId.Eyes || options.Any(x => DescriptionOf(x, CardId.Eyes))))
            {
                choice = options.IndexOf(Util.GetStringId(CardId.Eyes, _eyesMode));
                if (choice < 0) choice = _eyesMode == 2 ? 1 : 0;
            }
            Logger.DebugWriteLine("Toon option: source=" + source + " options=" +
                string.Join(",", options) + " index=" + choice +
                " magicianMode=" + _magicianMode + " eyesMode=" + _eyesMode);
            return choice >= 0 && choice < options.Count ? choice : base.OnSelectOption(options);
        }

        public override bool OnSelectYesNo(int desc)
        {
            int source = PromptSource();
            if (DescriptionOf(desc, CardId.World))
            {
                _resetTarget = ResetForCurrentChain();
                return _resetTarget != 0;
            }
            if (source == CardId.Box && DescriptionOf(desc, CardId.Box) ||
                source == CardId.Eyes && DescriptionOf(desc, CardId.Eyes))
                return true;
            return base.OnSelectYesNo(desc);
        }

        public override CardPosition OnSelectPosition(int cardId, IList<CardPosition> positions)
        {
            if ((Duel.Turn == 1 || Duel.Player == 1) &&
                (cardId == CardId.Rabbit || cardId == CardId.Cat || cardId == CardId.Box) &&
                positions.Contains(CardPosition.FaceUpDefence))
                return CardPosition.FaceUpDefence;
            return base.OnSelectPosition(cardId, positions);
        }

        public override BattlePhaseAction OnSelectAttackTarget(ClientCard attacker, IList<ClientCard> defenders)
        {
            if (attacker.CanDirectAttack && IsToon(attacker) && attacker.Attack > 0)
                return AI.Attack(attacker, null);
            return base.OnSelectAttackTarget(attacker, defenders);
        }

        public override int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            if (player == 0 && location == CardLocation.SpellZone)
            {
                for (int i = 0; i < 5; i++)
                    if ((available & (1 << i)) != 0 && !infiniteImpermanenceNegatedColumns.Contains(i))
                        return 1 << i;
            }
            return base.OnSelectPlace(cardId, player, location, available);
        }

        public override void OnSummoning()
        {
            if (Duel.LastSummonPlayer == 0) _normalUsed = true;
            base.OnSummoning();
        }

        public override void OnSpSummoned()
        {
            _summonSource = 0;
            _materialPicks.Clear();
            base.OnSpSummoned();
        }

        public override void OnMove(ClientCard card, int previousControler, int previousLocation,
            int currentControler, int currentLocation)
        {
            if (_magicianPending && PromptSource() == CardId.Magician &&
                previousControler == 0 && currentControler == 0 &&
                previousLocation == (int)CardLocation.Deck && currentLocation == (int)CardLocation.Hand &&
                card.IsCode(CardId.Table, CardId.Bookmark))
            {
                _magicianSearched = true;
                Logger.DebugWriteLine("Toon Magician confirmed Spell search: " + card.Id);
            }
            base.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
        }

        public override void OnChainSolved(int chainIndex)
        {
            ChainInfo info = Duel.GetCurrentSolvingChainInfo();
            if (info != null && Duel.Player == 0 && _ftk)
            {
                if (info.ActivatePlayer == 0 && Duel.IsCurrentSolvingChainNegated() &&
                    info.IsActivateCode(CardId.Rabbit, CardId.Cat, CardId.Magician, CardId.Destruction, CardId.World))
                {
                    _interrupted = true;
                    Logger.DebugWriteLine("Toon FTK interrupted: " + info.ActivateId + "; falling back to control");
                }
            }
            base.OnChainSolved(chainIndex);
        }

        public override void OnChainEnd()
        {
            _awaitingChain = false;
            if (_magicianPending && HandCount(CardId.Table) + HandCount(CardId.Bookmark) > _magicianFuelBefore)
                _magicianSearched = true;
            _magicianPending = false;
            _catLethal = false;
            _acceptedSource = _resetTarget = _magicianMode = _eyesMode = _mindName = 0;
            base.OnChainEnd();
        }

        public override void OnNewPhase()
        {
            if (_ftk && Duel.Player == 0 && Enemy.LifePoints > 0 &&
                (Duel.Phase == DuelPhase.End || Duel.Phase == DuelPhase.BattleStart) && !_ftkReported)
            {
                _ftkReported = true;
                Logger.DebugWriteLine("Toon FTK INCOMPLETE: enemy LP=" + Enemy.LifePoints +
                    " world searches=" + _worldSearches + " magician uses=" + _magicianUses +
                    " ultimate summons=" + _ultimateSummons + " recoveries=" + _ultimateRecoveries +
                    " hand Table=" + HandCount(CardId.Table) + " grave Table=" + GraveCount(CardId.Table));
            }
            _awaitingChain = false;
            _acceptedSource = _summonSource = _resetTarget = 0;
            _materialPicks.Clear();
            base.OnNewPhase();
        }

        public override void OnNewTurn()
        {
            _routeChosen = _ftk = _interrupted = _bookmarkUsed = _normalUsed = _awaitingChain = false;
            _acceptedSource = _summonSource = _resetTarget = _magicianMode = _eyesMode = _mindName = 0;
            _rabbitPlacements = _worldSearches = _magicianUses = _ultimateRecoveries = _ultimateSummons = 0;
            _ftkReported = _boxSummoned = _magicianSearched = _magicianPending = _catLethal = false;
            _magicianFuelBefore = 0;
            _guideRoute = _burnStartLp = 0;
            _lastStage = null;
            _resetNames.Clear();
            _loggedOffers.Clear();
            _materialPicks.Clear();
            base.OnNewTurn();
        }
    }
}
