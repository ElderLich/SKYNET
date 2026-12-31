using System;
using System.Collections.Generic;
using System.Linq;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI.Decks
{
    [Deck("DarkTimeWizard", "AI_DarkTimeWizard", "NotFinished")]
    public sealed class DarkTimeWizardExecutor : RouteExecutor
    {
        internal override string DefaultDeckFile
        {
            get
            {
                return NamedCard.Get(CardId.LastTimeMagic) != null
                    ? Deck : Deck + "_Standard";
            }
        }

        public static class CardId
        {
            // Monsters
            public const int Wizard = 71625222; // Time Wizard
            public const int Rocket = 4040906; // Invincible Rocket Warrior
            public const int Panther = 77482666; // Swiftwind Panther Warrior
            public const int Knight = 4881365; // Alligator's Dragon Knight
            public const int Fisherman = 76660178; // Fisherman of Legend
            public const int Jinzo = 40275470; // Jinzo - Energy Shocker
            public const int RedEyes = 74677422; // Red-Eyes Black Dragon
            public const int AshBlossomJoyousSpring = 14558127; // Ash Blossom & Joyous Spring

            // Spell Cards
            public const int Deployment = 6498706; // Fusion Deployment
            public const int Instant = 1845204; // Instant Fusion
            public const int Dark = 40235813; // Dark Time Wizard
            public const int Sleepy = 3129527; // Sleepy Scapegoats
            public const int Dice = 76630812; // Graceful & Skull Dice
            public const int LastTimeMagic = 101308066; // Last Time Magic
            public const int CalledByTheGrave = 24224830; // Called by the Grave
            public const int HarpiesFeatherDuster = 18144506; // Harpie's Feather Duster

            // Trap Cards
            public const int Robber = 65118318; // Foolish Graverobber
            public const int Box = 2606417; // Reversal Box
            public const int InfiniteImpermanence = 10045474; // Infinite Impermanence

            // Extra Deck
            public const int Tomorrow = 26273196; // Time Wizard of Tomorrow
            public const int Exceed = 17242022; // Red-Eyes Black Dragon Exceed (Overframe 17242023)
            public const int Queen = 26311506; // The Legendary Insect Queen

            // Other card references
            public const int Sheep = 3129528; // Sacrificial Sheep Token
            public const int SoulOfRage = 67680512; // Unchained Soul of Rage
            public const int LovelyLabrynth = 2347656; // Lovely Labrynth of the Silver Castle
            public const int NightmarePain = 65261141; // Nightmare Pain
            public const int Linkuriboh = 41999284; // Linkuriboh
            public const int PhantomOfYubel = 80453041; // Phantom of Yubel
            public const int Yubel = 78371393; // Yubel
            public const int SpiritOfYubel = 90829280; // Spirit of Yubel
            public const int KingsSarcophagus = 16528181; // King's Sarcophagus
            public const int WallsOfTheImperialTomb = 26984177; // Walls of the Imperial Tomb
            public const int Apollousa = 4280258; // Apollousa, Bow of the Goddess
            public const int DominusImpulse = 40366667; // Dominus Impulse
            public const int MalissInUnderground = 68337209; // Maliss in Underground
            public const int ThreateningRoar = 36361633; // Threatening Roar
            public const int Waboku = 12607053; // Waboku
            public const int PrayersOfTheVoicelessVoice = 52472775; // Prayers of the Voiceless Voice
            public const int FirewallDragon = 5043010; // Firewall Dragon
            public const int HeartsCrypter = 21848500; // Maliss ＜Q＞ Hearts Crypter
        }

        // Dark Time Wizard registers each mode separately when its option is selected.
        private bool _searched;
        private bool _returnDark;
        private bool _flipped;
        private bool _knightHandUsed;
        private bool _knightSearch;
        private bool _rolledPanther;
        private bool _pantherReleased;
        private bool _rocketUsed;
        private bool _robberSetUsed;
        private bool _lastGraveUsed;
        private bool _deploymentUsed;
        private bool _fishermanHandUsed;
        private bool _fishermanUsed;
        private bool _normalUsed;
        private bool _queenSummoned;
        private bool _guardianNegateUsed;
        private ClientCard _returningFisherman;
        private ChainInfo _fusionLink;
        private int _fusionId;
        private ClientCard _queenHandKnight;

        public DarkTimeWizardExecutor(GameAI ai, Duel duel) : base(ai, duel)
        {
            AddExecutor(ExecutorType.Activate, _CardId.HarpiesFeatherDuster, () => Ready() && Enemy.GetSpellCount() > 0);
            AddExecutor(ExecutorType.Activate, CardId.Box, OpenBox);
            AddExecutor(ExecutorType.Activate, CardId.Sheep, ReplaceWithSheep);
            AddExecutor(ExecutorType.Activate, CardId.Dice, UseDice);
            AddExecutor(ExecutorType.Activate, CardId.LastTimeMagic, () => (Duel.Player == 1 ||
                Card.Location == CardLocation.Grave || Respond()) && UseLastTimeMagic());
            AddExecutor(ExecutorType.Activate, CardId.Fisherman, () => Ready() && Enemy.GetMonsterCount() > 0
                && (Card.Location != CardLocation.MonsterZone || !_fishermanUsed));
            AddExecutor(ExecutorType.Activate, CardId.Jinzo, () => Ready() && Enemy.GetSpellCount() > 0);
            // Chain Sleepy first so Robber can revive Knight before we fill the remaining zones.
            AddExecutor(ExecutorType.Activate, CardId.Sleepy, () => Duel.CurrentChain.Count != 0
                && FreeMainZones() > 1 && UseSleepy(afterRobber: false));
            AddExecutor(ExecutorType.Activate, CardId.DominusImpulse, () => Card.Location == CardLocation.SpellZone
                && Card.Controller == 0 && Card.IsFacedown() && Ready() && Respond());
            AddExecutor(ExecutorType.Activate, CardId.Waboku, () => Card.Location == CardLocation.SpellZone
                && Card.Controller == 0 && Card.IsFacedown() && Ready() && Duel.Player == 1 && InBattle()
                && Bot.UnderAttack && Bot.BattlingMonster == null && Enemy.BattlingMonster != null
                && Enemy.BattlingMonster.Attack > 0);
            AddExecutor(ExecutorType.Activate, CardId.Robber, UseRobber);
            AddExecutor(ExecutorType.Activate, CardId.Exceed, ReviveWithExceed);
            AddExecutor(ExecutorType.Activate, CardId.Queen, () => Ready() &&
                RecoverQueen(Bot.Graveyard.Concat(Bot.Banished).ToList(), 1, 2) != null);
            AddExecutor(ExecutorType.SpSummon, CardId.Exceed, TributeForExceed);

            // Reveal the partner before it leaves the hand. Dark is often
            // Knight's only legal reveal, and can still be activated afterwards.
            AddExecutor(ExecutorType.Activate, CardId.Knight, () => Ready() && Card.Location == CardLocation.Hand
                && (Hand(CardId.Dark) || Hand(CardId.Rocket) || Hand(CardId.Sleepy) || Hand(CardId.LastTimeMagic)));
            AddExecutor(ExecutorType.Activate, CardId.Deployment, () => Ready() && DeployRedEyes());
            AddExecutor(ExecutorType.Summon, CardId.Panther, () => FreeMainZones() == 5 && LeadWithPanther());
            AddExecutor(ExecutorType.Activate, CardId.Sleepy, () => UseSleepy(afterRobber: true));
            // Rocket normally survives each wipe and can be tributed for Exceed afterwards.
            AddExecutor(ExecutorType.Activate, CardId.Rocket, () => Ready() &&
                (Card.Location == CardLocation.Hand || DefaultCheckWhetherBotCanSearch()));
            AddExecutor(ExecutorType.Activate, CardId.Panther, PantherRecruit);
            AddExecutor(ExecutorType.Activate, CardId.LastTimeMagic, UseLastTimeMagic);
            // Take the cheap, one-sided gamble before risking the whole board.
            AddExecutor(ExecutorType.Activate, CardId.Wizard, () => Ready() && Observe().TryWizard(false));
            AddExecutor(ExecutorType.Activate, CardId.Tomorrow, () => Ready() && Observe().TryTomorrow(false));
            AddExecutor(ExecutorType.Activate, CardId.Deployment, () => Ready() && Bot.HasInExtra(CardId.Tomorrow)
                && Live(CardId.Wizard) && !Field(CardId.Wizard) && Observe().TryWizard(true));
            AddExecutor(ExecutorType.Summon, CardId.Panther, () => _rolledPanther && Ready() && RecoverKnightWithPanther());
            AddExecutor(ExecutorType.Summon, CardId.Rocket, NormalRocketBeforeWizard);
            AddExecutor(ExecutorType.Summon, CardId.Panther, PantherBeforeWizard);
            AddExecutor(ExecutorType.MonsterSet, CardId.Wizard, SetWizardAgainstGuardian);
            AddExecutor(ExecutorType.Summon, CardId.Wizard, () => !Field(CardId.Wizard) && Observe().TryWizard(true));
            AddExecutor(ExecutorType.Activate, CardId.Dark, UseDark);
            AddExecutor(ExecutorType.Activate, CardId.Instant, () => Ready() && Bot.HasInExtra(CardId.Tomorrow)
                && Observe().TryTomorrow(true));
            AddExecutor(ExecutorType.Activate, CardId.LastTimeMagic, QueenBeforePanther);

            AddExecutor(ExecutorType.Activate, CardId.Knight, () => Ready() &&
                (Card.Location == CardLocation.Hand || DefaultCheckWhetherBotCanSearch()));
            AddExecutor(ExecutorType.Summon, CardId.Panther, () => Bot.Hand.Any(c => c != Card && c.IsMonster())
                || Bot.GetMonsterCount() != 0);
            AddExecutor(ExecutorType.SpSummon, CardId.Queen, ContactQueen);
            AddExecutor(ExecutorType.Summon, CardId.Rocket, () => !Field(CardId.Rocket) && !KeepRocketInHand());
            AddExecutor(ExecutorType.Summon, CardId.Fisherman, () => (!Field(CardId.Panther) && !Field(CardId.Rocket)
                && !Field(CardId.Knight) && !ForcedFishermanAttack()) || (Field(CardId.Rocket) && !_queenSummoned
                    && CanRecoverBattleLast() && Bot.HasInExtra(CardId.Queen)
                    && !DefaultCheckWhetherCardIdIsNegated(CardId.Queen)));
            AddExecutor(ExecutorType.Summon, CardId.Knight, () => Field(CardId.Wizard) && !_knightSearch);
            AddExecutor(ExecutorType.Summon, CardId.Wizard, () => Duel.Player == 0 && Duel.Phase == DuelPhase.Main1
                && Duel.Turn > 1 && Duel.MainPhase.CanBattlePhase && Enemy.GetMonsterCount() == 0
                && Bot.GetFaceupMonsters().Where(c => c.IsAttack()).Sum(c => c.Attack) + Card.Attack >= Enemy.LifePoints);
            AddExecutor(ExecutorType.SpellSet, CardId.LastTimeMagic, DefaultSpellSet);
            AddExecutor(ExecutorType.SpellSet, CardId.Box, DefaultSpellSet);
            // With no open monster zone, a second Sleepy or Robber can wait.
            AddExecutor(ExecutorType.SpellSet, CardId.CalledByTheGrave, () => FreeMainZones() == 0
                && Bot.HasInSpellZone(CardId.Robber) && Bot.HasInSpellZone(CardId.Sleepy)
                && Duel.MainPhase.SpellSetableCards.Any(c => c.IsCode(CardId.Robber, CardId.Sleepy)) && DefaultSpellSet());
            AddExecutor(ExecutorType.SpellSet, CardId.Robber, DefaultSpellSet);
            AddExecutor(ExecutorType.SpellSet, CardId.Sleepy, DefaultSpellSet);
            // In the last slot prefer graveyard interaction over a second Impermanence.
            AddExecutor(ExecutorType.SpellSet, CardId.CalledByTheGrave, () =>
                Bot.HasInSpellZone(CardId.InfiniteImpermanence) && CanSetFifthDefense());
            AddExecutor(ExecutorType.SpellSet, () =>
                Card.IsCode(CardId.CalledByTheGrave, CardId.InfiniteImpermanence) && CanSetFifthDefense());
            // Keep the recovered Robber set before committing the last normal summon.
            AddExecutor(ExecutorType.Summon, CardId.Fisherman, FishermanAfterQueen);
            FinishRoutes();
        }

        public override bool OnSelectHand()
        {
            return false;
        }

        public override CardPosition OnSelectPosition(int cardId, IList<CardPosition> positions)
        {
            if (cardId == CardId.Fisherman && Duel.Player == 1
                && !AI.HaveSelectedPosition() && positions.Contains(CardPosition.FaceUpDefence))
            {
                var link = Duel.GetCurrentSolvingChainInfo();
                if (link != null && link.ActivatePlayer == 0 && !Duel.IsCurrentSolvingChainNegated())
                {
                    bool revive = InBattle() && link.ActivateLocation == CardLocation.MonsterZone
                        && link.IsActivateCode(CardId.Exceed) && Bot.GetFaceupMonsters().Any(c =>
                            c == link.RelatedCard && c.IsCode(CardId.Exceed) && !c.IsDisabled());
                    bool fromHand = link.ActivateLocation == CardLocation.Hand && link.IsActivateCode(CardId.Fisherman)
                        && link.ActivateDescription == Util.GetStringId(CardId.Fisherman, 0);

                    // Prayers can summon a stronger LIGHT Ritual before Fisherman's trigger.
                    if (fromHand && Duel.Phase == DuelPhase.Main1 && Enemy.GetMonstersInMainZone().Count < 5
                        && PendingEnemyLinks().Any(c => c.ActivateLocation == CardLocation.Grave
                            && c.IsActivateCode(CardId.PrayersOfTheVoicelessVoice)) && BarrierWithLo())
                        return CardPosition.FaceUpDefence;

                    // Barrier keeps Fisherman from targeting the stronger LIGHT Ritual.
                    // Even a disabled Ritual can still attack.
                    bool drawSummon = fromHand && Duel.Phase == DuelPhase.Draw;
                    if ((revive || drawSummon) && Enemy.GetFaceupMonsters().Any(ritual => ritual.IsAttack()
                        && !ritual.Attacked && ritual.Attack > NamedCard.Get(CardId.Fisherman).Attack
                        && (revive || ritual.IsCode((int)Enums.Floodgate.SkullGuardianProtectorOfTheVoicelessVoice))
                        && BarrierProtects(ritual))) return CardPosition.FaceUpDefence;
                }
            }
            return base.OnSelectPosition(cardId, positions);
        }

        public override int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            if (player == 0 && location == CardLocation.SpellZone)
            {
                // GameAI supplies the five local bits, sometimes without a card
                // hint. Only a resolved Impermanence zone hint marks a column.
                int safe = available & Zones.SpellZones;
                foreach (int column in infiniteImpermanenceNegatedColumns)
                    safe &= ~(1 << column);
                if (safe != 0 && safe != available) return safe;
            }
            return base.OnSelectPlace(cardId, player, location, available);
        }

        private bool CanSetFifthDefense()
        {
            return Bot.GetSpellCountWithoutField() == 4 && Field(CardId.Panther) && Field(CardId.Knight) && Field(CardId.Queen)
                && Bot.HasInSpellZone(CardId.LastTimeMagic) && Bot.HasInSpellZone(CardId.Sleepy)
                && (Bot.HasInSpellZone(CardId.Robber) || Bot.HasInSpellZone(CardId.Dark));
        }

        private bool ActiveSpellLock()
        {
            return Bot.SpellZone.Concat(Enemy.SpellZone).Any(c => c != null && c.IsFaceup() && !c.IsDisabled()
                && c.IsCode(_CardId.ImperialOrder, _CardId.AntiSpellFragrance));
        }

        public override bool OnPreActivate(ClientCard card)
        {
            if (base.OnPreActivate(card)) return true;
            // A previously revealed Imperial Order can still be set. Recheck
            // only the hand spells in Knight's Main Phase Fusion route.
            return Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && card.Controller == 0 && card.Location == CardLocation.Hand
                && card.IsCode(CardId.Dark, CardId.Deployment, CardId.LastTimeMagic)
                && DefaultSpellWillBeNegated(card) && !DefaultCheckWhetherCardIsNegated(card) && !ActiveSpellLock();
        }

        public override void OnNewTurn()
        {
            base.OnNewTurn();
            _searched = _returnDark = _flipped = _knightSearch = _rocketUsed = _robberSetUsed = _deploymentUsed = false;
            _knightHandUsed = _rolledPanther = _pantherReleased = _normalUsed = _queenSummoned = false;
            _lastGraveUsed = false;
            _guardianNegateUsed = false;
            _fishermanHandUsed = _fishermanUsed = false;
            _returningFisherman = null;
            _fusionLink = null;
        }

        public override void OnSummoning()
        {
            base.OnSummoning();
            if (Duel.Player == 0 && Duel.LastSummonPlayer == 0) _normalUsed = true;
        }

        public override void OnSpSummoned()
        {
            base.OnSpSummoned();
            // A successful contact or Fusion spends Queen even if its recovery is negated.
            if (Duel.LastSummonedCards.Any(c => c != null && c.Controller == 0 && c.Location == CardLocation.MonsterZone
                && c.LastLocation == CardLocation.Extra && c.IsCode(CardId.Queen)))
                _queenSummoned = true;
        }

        public override void OnChaining(int player, ClientCard card)
        {
            base.OnChaining(player, card);
            if (player != 0 || card == null) return;
            if (card.IsCode(CardId.Knight) && card.Location == CardLocation.Hand)
                _knightHandUsed = true;
            if (card.IsCode(CardId.Knight) && card.Location == CardLocation.MonsterZone)
                _knightSearch = true;
            if (card.IsCode(CardId.Rocket) && card.Location == CardLocation.Hand)
                _rocketUsed = true;
            if (card.IsCode(CardId.LastTimeMagic) && card.Location == CardLocation.Grave)
                _lastGraveUsed = true;
            if (card.IsCode(CardId.Robber) && card.Location == CardLocation.Grave)
                _robberSetUsed = true;
            if (card.IsCode(CardId.Deployment))
                _deploymentUsed = true;
            if (card.IsCode(CardId.Fisherman) && card.Location == CardLocation.Hand)
                _fishermanHandUsed = true;
            if (card.IsCode(CardId.Fisherman) && card.Location == CardLocation.MonsterZone)
                _fishermanUsed = true;
            // With only one legal mode, the core need not send SELECT_OPTION.
            // A negated search still spends that mode, but does not book the return.
            if (card.IsCode(CardId.Dark))
            {
                if (_searched) _flipped = true;
                else if (_flipped || Bot.GetMonsterCount() + Enemy.GetMonsterCount() == 0) _searched = true;
            }
        }

        public override void OnMove(ClientCard card, int previousControler, int previousLocation, int currentControler, int currentLocation)
        {
            base.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
            if (card == _returningFisherman && (currentControler != 0 || currentLocation != (int)CardLocation.MonsterZone))
                _returningFisherman = null;
        }

        public override void OnChainEnd()
        {
            _fusionLink = null;
            _queenHandKnight = null;
            base.OnChainEnd();
        }

        private int FreeMainZones()
        {
            return 5 - Bot.GetMonstersInMainZone().Count;
        }

        private bool InBattle()
        {
            return Duel.Phase >= DuelPhase.BattleStart && Duel.Phase <= DuelPhase.Battle;
        }

        private static bool MentionsDark(ClientCard card)
        {
            return card.IsCode(CardId.Rocket, CardId.Panther, CardId.Knight, CardId.Fisherman,
                CardId.Jinzo, CardId.Queen, CardId.Exceed);
        }

        private static bool QueenMaterial(ClientCard card)
        {
            return MentionsDark(card) || (card.HasType(CardType.Token) && card.Level == 1
                && card.HasAttribute(CardAttribute.Earth));
        }

        private bool SpendForQueen(ClientCard card)
        {
            return QueenMaterial(card) && (!card.IsCode(CardId.Exceed, CardId.Queen)
                || card.IsDisabled() || ThreatenedMaterial(card));
        }

        private bool IsBackrowWipe(ChainInfo link)
        {
            return link.IsActivateCode(_CardId.HarpiesFeatherDuster, _CardId.DarkMagicAttack)
                || (link.IsActivateCode(_CardId.LightningStorm) && link.HasAnnounce(Util.GetStringId(_CardId.LightningStorm, 1)));
        }

        private bool BackrowWipe()
        {
            return PendingEnemyLinks().Any(IsBackrowWipe);
        }

        private bool ReplaceWithSheep()
        {
            if (ActivateDescription != 96) return false;
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 1) return true;
            // Typhoon can still hit the Quick-Play that just summoned these
            // Sheep. Saving that copy will not keep it after the chain ends.
            if (link.IsActivateCode(_CardId.MysticalSpaceTyphoon) && link.ActivateLocation == CardLocation.SpellZone
                && !Duel.IsCurrentSolvingChainNegated() && link.Targets.Count == 1)
            {
                ClientCard target = link.Targets[0];
                if (target.Controller == 0 && target.Location == CardLocation.SpellZone && target.IsFaceup()
                    && target.IsCode(CardId.Sleepy) && Duel.CurrentChainInfo
                        .Where((c, i) => i >= Duel.SolvingChainIndex && !Duel.NegatedChainIndexList.Contains(i + 1))
                        .Any(c => c.ActivatePlayer == 0 && c.ActivateLocation == CardLocation.SpellZone
                            && c.IsActivateCode(CardId.Sleepy) && c.RelatedCard == target)) return false;
            }
            // Box keeps its counters. Spent Quick-Plays and normal Traps leave anyway.
            return !IsBackrowWipe(link) || Bot.HasInSpellZone(CardId.Box, faceUp: true);
        }

        private bool ThreatenedMaterial(ClientCard card)
        {
            if (Duel.ChainTargets.Contains(card)) return true;
            if (card.Location != CardLocation.MonsterZone || card.Controller != 0) return false;
            // Ogre destroys the preceding effect's handler without targeting it.
            foreach (ChainInfo ogre in PendingEnemyLinks().Where(c => c.IsActivateCode(_CardId.GhostOgreAndSnowRabbit)))
            {
                int index = Duel.CurrentChainInfo.IndexOf(ogre);
                if (index == 0) continue;
                ChainInfo prior = Duel.CurrentChainInfo[index - 1];
                if (prior.ActivatePlayer == 0 && prior.ActivateLocation == CardLocation.MonsterZone
                    && prior.RelatedCard == card) return true;
            }
            return false;
        }

        private bool DeployRedEyes()
        {
            return Hand(CardId.LastTimeMagic) && Bot.HasInExtra(CardId.Exceed) && Bot.HasInDeck(CardId.RedEyes)
                && !Hand(CardId.RedEyes) && !Field(CardId.RedEyes) && Bot.Hand.Concat(Bot.GetMonsters()).Any(MentionsDark);
        }

        private bool SaveLastForGuardian()
        {
            // Let S:P banish Queen if two other partners remain. Last can
            // take Guardian itself once the opponent enters battle.
            if (!_guardianNegateUsed || Duel.Player != 1 || Duel.Phase != DuelPhase.Main1
                || Duel.CurrentChainInfo.Count != 1 || Duel.SolvingChainIndex != 0 || Duel.NegatedChainIndexList.Contains(1)
                || Card.Location != CardLocation.SpellZone || !Card.IsFacedown() || !Bot.SpellZone.Contains(Card)
                || Bot.SpellZone.Any(c => c != null && c != Card && c.IsFacedown() && c.IsCode(CardId.LastTimeMagic))
                || !Bot.HasInExtra(CardId.Exceed) || DefaultCheckWhetherCardIdIsNegated(CardId.Exceed)) return false;

            var banish = Duel.CurrentChainInfo[0];
            if (banish.ActivatePlayer != 1 || banish.ActivateLocation != CardLocation.MonsterZone
                || !banish.IsActivateCode((int)Enums.Floodgate.SPLittleKnight)
                || banish.ActivateDescription != Util.GetStringId(banish.ActivateId, 0)
                || banish.Targets.Count != 1) return false;

            var queen = banish.Targets[0];
            var allies = Bot.GetFaceupMonsters();
            return allies.Contains(queen) && queen.IsCode(CardId.Queen) && !queen.IsDisabled()
                && allies.Where(c => c != queen && !c.IsDisabled() && MentionsDark(c)
                    && !c.IsCode(CardId.Queen, CardId.Exceed) && !ThreatenedMaterial(c)).Distinct().Count() >= 2
                && Enemy.GetFaceupMonsters().Any(c => c.IsCode((int)Enums.Floodgate.SkullGuardianProtectorOfTheVoicelessVoice)
                    && c.IsAttack() && !c.IsDisabled() && c.Attack > NamedCard.Get(CardId.Exceed).Attack);
        }

        private bool UseLastTimeMagic()
        {
            if (!Ready()) return false;
            bool main = Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2);
            if (Card.Location == CardLocation.Grave)
            {
                // Banishment is the cost. The script asks for a card only on a total of six or more.
                if (KnightSleepyLine()) return false;
                return ActivateDescription != Util.GetStringId(CardId.LastTimeMagic, 0)
                    && main && Duel.CurrentChain.Count == 0 && DefaultCheckWhetherBotCanSearch()
                    && Bot.HasInDeck(CardId.Rocket, CardId.Panther, CardId.Knight, CardId.Fisherman, CardId.Jinzo, CardId.RedEyes);
            }
            if (ActivateDescription == Util.GetStringId(CardId.LastTimeMagic, 1)
                || (Card.Location != CardLocation.Hand && Card.Location != CardLocation.SpellZone)
                || Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.LastTimeMagic)))
                return false;

            var own = Bot.Hand.Concat(Bot.GetMonsters()).ToList();
            bool opposingBattle = Duel.Player == 1 && InBattle();
            bool saveSpell = Card.Location == CardLocation.SpellZone
                && ((Respond() && Duel.ChainTargets.Contains(Card)) || BackrowWipe());
            if (Bot.HasInExtra(CardId.Exceed))
            {
                var dragons = own.Where(c => c.CurrentCode == CardId.RedEyes).ToList();
                if (opposingBattle && ((own.Any(MentionsDark) && Enemy.GetFaceupMonsters().Any())
                    || (dragons.Any() && Enemy.GetFaceupMonsters().Any(MentionsDark)))) return true;
                // Our own face-down materials remain usable. A targeted Red-Eyes
                // can escape via Exceed, but cannot justify an unrelated Queen.
                foreach (ClientCard dragon in dragons)
                {
                    bool useDragon = saveSpell || (main && Duel.CurrentChain.Count == 0)
                        || (Respond() && ThreatenedMaterial(dragon));
                    if (own.Any(c => c != dragon && MentionsDark(c)
                        && (useDragon || (Respond() && ThreatenedMaterial(c))))) return true;
                }
            }
            if (!Bot.HasInExtra(CardId.Queen)) return false;
            int count = own.Count(SpendForQueen);
            if (opposingBattle && count > 0 && Enemy.GetFaceupMonsters().Any(QueenMaterial)) return true;
            // With two field materials Queen has a free contact procedure. Keep the
            // Quick-Play for a later Exceed or to save a targeted material.
            bool saveMaterial = Respond() && Bot.GetMonsters().Any(c => SpendForQueen(c) && ThreatenedMaterial(c));
            if (count < 2) return false;
            if (saveSpell) return true;
            if (saveMaterial) return !SaveLastForGuardian();
            // With a spare Last, fuse two Sheep now and roll the spent copy.
            // A low roll still leaves the other copy for their Battle Phase.
            if (main && CurrentTiming == -1 && Duel.CurrentChain.Count == 0 && Card.Location == CardLocation.Hand
                && KeepLastCopy(1) && Grave(CardId.Sleepy)
                && SheepCount() == 4 && CanRollPanther()) return true;
            // Wait for the idle menu before spending two cards for Queen. Panther
            // can instead turn a tribute into Knight's search and leave Last set.
            return main && Duel.CurrentChain.Count == 0 && CurrentTiming == -1
                && Bot.GetMonsters().Count(SpendForQueen) < 2 && !CanStartPanther() && !SaveLastForContact()
                && !CanFinishUnderMaxxC();
        }

        private bool QueenBeforePanther()
        {
            // With a spare Last, Queen can recover Fisherman without risking
            // both monsters on Panther's release. Let Instant try first.
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && CurrentTiming == -1
                && Duel.CurrentChain.Count == 0 && !_normalUsed && !_queenSummoned && Bot.GetMonsterCount() == 0
                && Card.Location == CardLocation.Hand && Ready() && !ActiveSpellLock()
                && Bot.Hand.Count(c => c.IsCode(CardId.LastTimeMagic)) == 2
                && Bot.Hand.Count(c => c.IsMonster()) == 2 && Hand(CardId.Fisherman) && Hand(CardId.Panther)
                && Bot.HasInExtra(CardId.Queen) && Bot.HasInExtra(CardId.Exceed)
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Queen) && CanStartPanther()
                && Enemy.GetFaceupMonsters().Count(c => c.HasType(CardType.Effect) && !c.IsDisabled()) >= 2;
        }

        private bool SaveLastForContact()
        {
            // A disabled Knight and the last Panther can contact Queen without
            // spending Last. Keep both until the core offers that summon.
            if (Duel.Player != 0 || (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2)
                || !_knightSearch || !Bot.HasInExtra(CardId.Queen) || Bot.HasInSpellZone(CardId.LastTimeMagic)
                || Bot.Hand.Count(c => c.IsCode(CardId.LastTimeMagic)) != 1
                || Bot.GetMonsterCount() + Bot.Hand.Count(c => c.IsMonster()) != 2
                || !Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Knight) && c.IsDisabled())) return false;
            if (Hand(CardId.Panther))
                return Duel.MainPhase.SummonableCards.Any(c => c.IsCode(CardId.Panther) && Bot.Hand.Contains(c));
            if (!Field(CardId.Panther) || Bot.GetMonsters().Any(ThreatenedMaterial)) return false;
            return Duel.CurrentChain.Count != 0 || CurrentTiming != -1
                || Duel.MainPhase.SpecialSummonableCards.Any(c => c.IsCode(CardId.Queen));
        }

        private bool CanStartPanther()
        {
            bool releaseRocket = _rocketUsed && Field(CardId.Rocket);
            if (_knightSearch || FreeMainZones() < (releaseRocket ? 1 : 2) || !Searchable(CardId.Knight)
                || DefaultCheckWhetherCardIdIsNegated(CardId.Knight)) return false;
            return Duel.MainPhase.SummonableCards.Any(c => c.IsCode(CardId.Panther)
                && Bot.Hand.Contains(c) && !DefaultCheckWhetherCardIsNegated(c)
                && (releaseRocket || Bot.Hand.Any(other => other != c && other.IsMonster())));
        }

        private bool PostBattleExceed()
        {
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main2 && _rocketUsed
                && Bot.GetMonsterCount() == 1 && Enemy.GetMonsterCount() == 0
                && Hand(CardId.RedEyes) && Hand(CardId.Jinzo) && Bot.HasInExtra(CardId.Exceed)
                && !ActiveSpellLock() && !DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic);
        }

        private bool OpeningLastRecovery()
        {
            // A missed or stopped roll still leaves Last face-up in banishment.
            // Queen can recover it and Fisherman for the opponent's turn.
            if (Duel.Player != 0 || Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1
                || !_rocketUsed || !_lastGraveUsed || Bot.GetMonsterCount() != 1 || EnemyBoard()
                || !Bot.HasInExtra(CardId.Exceed) || ActiveSpellLock()
                || DefaultCheckWhetherCardIdIsNegated(CardId.Exceed)
                || DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic)) return false;

            if (_queenSummoned)
                return _normalUsed && Bot.HasInMonstersZone(CardId.Queen, notDisabled: true, faceUp: true);

            var main = Duel.MainPhase;
            return !_normalUsed && Duel.CurrentChain.Count == 0 && !main.CanBattlePhase
                && main.ActivableCards.Count == 0 && main.SpecialSummonableCards.Count == 0
                && main.SummonableCards.Count == 1 && main.SummonableCards[0].IsCode(CardId.Fisherman)
                && Bot.HasInMonstersZone(CardId.Rocket, notDisabled: true, faceUp: true)
                && !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone)
                && !enemyResolvedEffectIdList.Contains(_CardId.MaxxC)
                && !enemyResolvedEffectIdList.Contains(_CardId.MulcharmyPurulia)
                && !enemyResolvedEffectIdList.Contains(_CardId.MulcharmyFuwalos);
        }

        private bool CanRecoverBattleLast()
        {
            return (PostBattleExceed() || OpeningLastRecovery()) && Bot.GetSpellCountWithoutField() < 5
                && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic)
                && Bot.Banished.Any(c => c.IsFaceup() && c.IsCode(CardId.LastTimeMagic));
        }

        private IList<ClientCard> SelectFusion(IList<ClientCard> cards, int min, int max)
        {
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link != _fusionLink || max < 1) return null;
            bool exceed = _fusionId == CardId.Exceed;
            var own = cards.Where(c => c.Controller == 0 && (c.Location == CardLocation.Hand ||
                c.Location == CardLocation.MonsterZone)).Distinct().ToList();
            var choices = new List<ClientCard>();
            if (Duel.Player == 1 && InBattle())
            {
                // The script temporarily gives every eligible face-up foe the
                // Red-Eyes name. Queen still needs a listed monster or EARTH token.
                bool havePartner = Bot.Hand.Concat(Bot.GetMonsters()).Any(MentionsDark);
                choices.AddRange(cards.Where(c => c.Controller == 1 && c.Location == CardLocation.MonsterZone
                    && c.IsFaceup() && (exceed ? havePartner || MentionsDark(c) : QueenMaterial(c)))
                    .OrderByDescending(c => c.Attack).Take(1));
            }
            if (exceed)
            {
                // A Joey on the opponent's side still mentions Dark even after
                // the temporary rename, so our real Red-Eyes can finish the pair.
                if (choices.Count == 0 || (MentionsDark(choices[0]) && !own.Any(MentionsDark)))
                    choices.AddRange(own.Where(c => c.CurrentCode == CardId.RedEyes).Take(1));
                if (choices.Count < 2)
                {
                    // Exceed can revive Jinzo. Keep Fisherman for their turn.
                    bool keepFisherman = PostBattleExceed() && Field(CardId.Queen) && Grave(CardId.Rocket)
                        && own.Any(c => c.Location == CardLocation.Hand && c.IsCode(CardId.Jinzo));
                    choices.AddRange(own.Where(MentionsDark).Except(choices)
                        .OrderBy(c => keepFisherman && c.Location == CardLocation.Hand && c.IsCode(CardId.Fisherman)
                            && !ThreatenedMaterial(c) ? 4 : MaterialCost(c))
                        .ThenBy(c => c == _returningFisherman && c.IsFaceup())
                        .ThenByDescending(c => c.Location == CardLocation.Hand).Take(1));
                }
            }
            else if (min == 1 && max == 1 && KeepFishermanForAttack(own))
            {
                // Both prompts are independent. If the second hand offer
                // disappears, the normal material priority applies again.
                _queenHandKnight = own.FirstOrDefault(c => c.Location == CardLocation.Hand && c.IsCode(CardId.Knight));
                choices.Add(_queenHandKnight ?? own.First(c => c.Location == CardLocation.Hand && c.IsCode(CardId.Rocket)));
            }
            else
                choices.AddRange(own.Where(QueenMaterial).OrderBy(MaterialCost));
            return choices.Count >= min ? choices.Take(Math.Min(max, Math.Max(1, min))).ToList() : null;
        }

        private bool KeepFishermanForAttack(IList<ClientCard> offered)
        {
            bool pickedKnight = _queenHandKnight != null && Bot.Hand.Contains(_queenHandKnight);
            if (Duel.CurrentChain.Count != 1 || !_knightHandUsed || !_rocketUsed
                || (!pickedKnight && !offered.Any(c => c.Location == CardLocation.Hand && c.IsCode(CardId.Knight)))
                || !offered.Any(c => c.Location == CardLocation.Hand && c.IsCode(CardId.Rocket))
                || !ClearForDirectAttacks()) return false;
            var attackers = Bot.GetMonsters();
            if (attackers.Count != 2 || !attackers.All(ReadyAtPrintedAttack)
                || !attackers.Any(c => c.IsCode(CardId.Fisherman)) || !attackers.Any(c => c.IsCode(CardId.Exceed))) return false;

            // Hand Knight and Rocket let Queen join both attackers. Spending
            // Fisherman here would leave only Queen and Exceed for 6000.
            int queen = NamedCard.Get(CardId.Queen).Attack;
            return attackers.Any(c => c.IsCode(CardId.Exceed) && c.Attack + queen < Enemy.LifePoints)
                && attackers.Sum(c => c.Attack) + queen >= Enemy.LifePoints;
        }

        private int MaterialCost(ClientCard card)
        {
            if (ThreatenedMaterial(card)) return -1;
            if (card.HasType(CardType.Token)) return 0;
            if (card.IsDisabled()) return 1;
            if (card.IsCode(CardId.Exceed, CardId.Queen)) return 5;
            if (card.IsCode(CardId.Knight, CardId.Fisherman)) return 2;
            return card.Location == CardLocation.Hand ? 3 : 4;
        }

        private bool PantherCanFinishBeforeContact(IList<ClientCard> materials)
        {
            if (!_pantherReleased || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase
                || Enemy.GetMonsterCount() != 0 || materials.Count != 2 || !materials.Any(c => c.IsCode(CardId.Panther)))
                return false;
            var attackers = Bot.GetMonsters();
            if (attackers.Any(c => !c.IsFaceup() || !c.IsAttack() || c.Attacked || c.IsDisabled() || c.EquipCards.Count != 0)
                || attackers.Sum(c => c.Attack) < Enemy.LifePoints) return false;

            // Fisherman stays until the End Phase. With no Yubel left, Pain
            // cannot reflect either direct attack. Use the current Dice boosts.
            if (attackers.Count == 2)
                return materials.Contains(_returningFisherman)
                    && Enemy.SpellZone.All(c => c == null || (c.IsFaceup() && c.IsCode(CardId.NightmarePain)));

            // Keep Knight and Panther only if Exceed and Queen would fall short.
            // Compare printed ATK only when no boost would carry over to Queen.
            return attackers.Count == 3 && materials.Any(c => c.IsCode(CardId.Knight))
                && Enemy.GetSpellCount() <= 1 && Enemy.SpellZone.All(c => c == null || c.IsFacedown())
                && attackers.All(c => c.Data != null && c.Attack == c.Data.Attack)
                && attackers.Any(c => c.IsCode(CardId.Exceed) && c.Attack + NamedCard.Get(CardId.Queen).Attack < Enemy.LifePoints);
        }

        private bool BattleAgainstLinkuriboh()
        {
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase
                && !enemyResolvedEffectIdList.Contains(CardId.ThreateningRoar)
                && !enemyResolvedEffectIdList.Contains(CardId.Waboku)
                && Enemy.GetMonsterCount() == 1 && Enemy.GetSpellCount() == 0
                && Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.Linkuriboh) && c.IsAttack() && !c.IsDisabled());
        }

        private ClientCard ReviveKnightBeforeRocket(IList<ClientCard> cards)
        {
            // After Dark missed, Rocket can still summon itself and weaken
            // Linkuriboh. Revive the spent Knight for Panther's tribute.
            if (!_searched || !_flipped || !_knightHandUsed || !_knightSearch || !_robberSetUsed
                || _rocketUsed || _normalUsed || _pantherReleased || _queenSummoned || cards.Count != 3
                || Duel.CurrentChainInfo.Count != 1 || Duel.SolvingChainIndex != 1 || Duel.IsCurrentSolvingChainNegated()
                || Bot.GetMonsterCount() != 1 || FreeMainZones() < 3 || !BattleAgainstLinkuriboh()
                || !Enemy.GetFaceupMonsters().Any(c => c.Attack > 0 && c.Attack <= 1500)
                || !Bot.HasInDeck(CardId.Dice) || !Bot.HasInDeck(CardId.Jinzo)
                || DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck)
                || DefaultCheckWhetherCardIdIsNegated(CardId.Rocket)
                || DefaultCheckWhetherCardIdIsNegated(CardId.Panther)) return null;

            ChainInfo revive = Duel.GetCurrentSolvingChainInfo();
            if (revive == null || revive.ActivatePlayer != 0 || !revive.IsActivateCode(CardId.Exceed)
                || revive.ActivateLocation != CardLocation.MonsterZone || !Bot.GetMonsters().Any(c =>
                    c == revive.RelatedCard && c.IsCode(CardId.Exceed) && ReadyAtPrintedAttack(c))) return null;

            var hand = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand && Bot.Hand.Contains(c));
            if (!hand.Any(c => c.IsCode(CardId.Rocket)) || !hand.Any(c => c.IsCode(CardId.Panther))) return null;
            return cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave
                && c.IsCode(CardId.Knight) && Bot.Graveyard.Contains(c));
        }

        private bool FinishThroughLinkuriboh(IList<ClientCard> choices)
        {
            // Exceed leads into the weakened Linkuriboh and ignores its
            // activated effect. Keep four attacks if contact would fall short.
            if (!_pantherReleased || !_rocketUsed || !_normalUsed || Duel.CurrentChain.Count != 0
                || !BattleAgainstLinkuriboh() || !Enemy.GetFaceupMonsters().Any(c => c.Attack == 0)) return false;
            var attackers = Bot.GetMonsters();
            if (attackers.Count != 4 || !attackers.All(ReadyAtPrintedAttack)
                || !attackers.Any(c => c.IsCode(CardId.Exceed)) || !attackers.Any(c => c.IsCode(CardId.Panther))
                || !attackers.Any(c => c.IsCode(CardId.Jinzo)) || !attackers.Any(c => c.IsCode(CardId.Rocket))) return false;
            int total = attackers.Sum(c => c.Attack);
            int afterContact = total - choices.Take(2).Sum(c => c.Attack) + NamedCard.Get(CardId.Queen).Attack;
            return total >= Enemy.LifePoints && afterContact < Enemy.LifePoints;
        }

        private bool FinishWithJinzo(IList<ClientCard> materials)
        {
            // After Knight paid for Panther, keep three attacks if the actual
            // contact pair would lose the finish. Queen inherits Dice, but
            // Jinzo's bonus for traps it destroyed stays with Jinzo.
            if (!_pantherReleased || !_rocketUsed || !_normalUsed || !resolvedEffectIdList.Contains(CardId.Dice)
                || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase
                || Duel.CurrentChain.Count != 0 || enemyResolvedEffectIdList.Contains(CardId.ThreateningRoar)
                || enemyResolvedEffectIdList.Contains(CardId.Waboku) || Enemy.GetSpellCount() != 0
                || Enemy.GetMonsterCount() != 2 || Bot.GetMonsterCount() != 3 || materials.Count != 3) return false;

            var defenders = Enemy.GetFaceupMonsters().Where(c => c.IsAttack() && c.EquipCards.Count == 0).ToList();
            if (!defenders.Any(c => c.IsCode(CardId.LovelyLabrynth))
                || !defenders.Any(c => c.IsCode(CardId.SoulOfRage))) return false;
            int strongest = defenders.Max(c => c.Attack);
            if (materials.Any(c => !c.IsFaceup() || !c.IsAttack() || c.IsDisabled() || c.Attacked
                || c.EquipCards.Count != 0 || c.Data == null || c.Attack <= strongest)) return false;
            var rocket = materials.FirstOrDefault(c => c.IsCode(CardId.Rocket));
            if (rocket == null || !materials.Any(c => c.IsCode(CardId.Jinzo))) return false;
            int gain = rocket.Attack - rocket.Data.Attack;
            if (gain < 400 || gain > 2400 || gain % 200 != 0
                || !materials.Any(c => c.IsCode(CardId.Panther) && c.Attack - c.Data.Attack == gain)) return false;

            int total = materials.Sum(c => c.Attack);
            int needed = Enemy.LifePoints + defenders.Sum(c => c.Attack);
            int afterContact = total - materials.Take(2).Sum(c => c.Attack) + NamedCard.Get(CardId.Queen).Attack + gain;
            return total >= needed && afterContact < needed;
        }

        private bool ContactQueen()
        {
            var choices = Bot.GetMonsters().Where(SpendForQueen).OrderBy(MaterialCost).ToList();
            if (choices.Count < 2 || PantherCanFinishBeforeContact(choices)
                || RocketCanFinishBeforeContact(choices) || FinishThroughLinkuriboh(choices)
                || FinishWithJinzo(choices)) return false;
            if (Field(CardId.Panther) && Field(CardId.Knight) && Field(CardId.Rocket)
                && choices.Count(c => c.HasType(CardType.Token)) < 2) return false;
            AI.SelectMaterials(choices, HintMsg.FusionMaterial);
            return true;
        }

        private IList<ClientCard> RecoverQueen(IList<ClientCard> cards, int min, int max)
        {
            // Dice is already live in the GY for the next opposing summon.
            var offered = cards.Where(c => c.Controller == 0 && ((c.Location == CardLocation.Grave && !c.IsCode(CardId.Dice)) ||
                (c.Location == CardLocation.Removed && c.IsFaceup()))).Distinct().ToList();
            // Reserve exactly one Dark in the GY for the delayed search return.
            if (_returnDark)
                offered.Remove(offered.FirstOrDefault(c => c.Location == CardLocation.Grave && c.IsCode(CardId.Dark)));
            if (min <= 1 && offered.Any(c => c.Location == CardLocation.Grave && c.IsCode(CardId.Sleepy))
                && QueenWithSpareLast() && CanRollPanther())
                offered.Remove(offered.FirstOrDefault(c => c.Location == CardLocation.Grave && c.IsCode(CardId.LastTimeMagic)));
            // When Rocket paid for the only Last, recover the banished copy
            // for their Battle Phase instead of a second summon already spent.
            bool needLast = ReleasedRocket() && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic)
                && offered.Any(c => c.Location == CardLocation.Removed && c.IsCode(CardId.LastTimeMagic));
            int[] order = { CardId.Dark, CardId.Robber, needLast ? CardId.LastTimeMagic : CardId.Rocket,
                needLast ? CardId.Rocket : CardId.LastTimeMagic,
                CardId.Sleepy, CardId.Box, CardId.Fisherman, CardId.Dice, CardId.Knight, CardId.Panther, CardId.Jinzo };
            // After fusing with Last, a spare Rocket already covers the next
            // turn. Recover Last for battle and keep a distinct interruption.
            if (Duel.Player == 0 && Field(CardId.Queen) && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic)
                && (Hand(CardId.Rocket) || Bot.HasInMonstersZone(CardId.Rocket, notDisabled: true, faceUp: true))
                && offered.Any(c => c.Location == CardLocation.Grave && c.IsCode(CardId.LastTimeMagic))
                && offered.Any(c => c.Location == CardLocation.Grave && c.IsCode(CardId.Rocket)))
            {
                int defense = Bot.HasInHandOrInSpellZone(CardId.Robber) ? CardId.Fisherman : CardId.Robber;
                order = new[] { CardId.Dark, CardId.LastTimeMagic, defense }.Concat(order).Distinct().ToArray();
            }
            // After contact, recover both the interruption and the banished
            // spell only if the two cards are still offered together.
            if (CanRecoverBattleLast() && Field(CardId.Queen) && Grave(CardId.Rocket)
                && offered.Any(c => c.Location == CardLocation.Removed && c.IsCode(CardId.LastTimeMagic))
                && offered.Any(c => c.Location == CardLocation.Grave && c.IsCode(CardId.Fisherman)))
                order = new[] { CardId.LastTimeMagic, CardId.Fisherman }.Concat(order).Distinct().ToArray();
            var picks = offered.Where(c => order.Contains(c.Id)).OrderBy(c => Array.IndexOf(order, c.Id))
                .ThenByDescending(c => c.Location == CardLocation.Removed).GroupBy(c => c.Id).Select(g => g.First())
                .Take(Math.Min(2, max)).ToList();
            return picks.Count >= min ? picks : null;
        }

        private bool PendingSetCard(int id, int lowerLinks = int.MaxValue)
        {
            return Duel.CurrentChainInfo.Take(lowerLinks).Where((link, i) => !Duel.NegatedChainIndexList.Contains(i + 1))
                .Any(c => c.ActivatePlayer == 0 && c.ActivateLocation == CardLocation.SpellZone && c.IsActivateCode(id));
        }

        private bool LeadWithPanther()
        {
            return Duel.Player == 0 && !EnemyBoard() && !_searched && !_knightSearch
                && !Hand(CardId.Knight) && !Hand(CardId.Dark) && !Hand(CardId.LastTimeMagic)
                && Hand(CardId.Sleepy) && Bot.GetSpellCountWithoutField() < 5 && !ActiveSpellLock()
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Sleepy) && !DefaultCheckWhetherCardIdIsNegated(CardId.Panther)
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Knight) && !DefaultCheckWhetherCardIdIsNegated(CardId.Dark)
                && Searchable(CardId.Knight) && Bot.HasInDeck(CardId.Dark) && Bot.HasInDeck(CardId.Robber)
                && Bot.HasInDeck(CardId.LastTimeMagic) && Bot.HasInExtra(CardId.Queen);
        }

        private int SheepCount()
        {
            return Bot.GetFaceupMonsters().Count(c => c.HasType(CardType.Token) && QueenMaterial(c));
        }

        private bool CanRollPanther()
        {
            return Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && !_searched && !_knightSearch && !EnemyBoard() && !ActiveSpellLock()
                && !Hand(CardId.Dark) && !Hand(CardId.Panther) && !Hand(CardId.Knight) && !Hand(CardId.Rocket)
                && Searchable(CardId.Panther) && Bot.HasInDeck(CardId.Knight)
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Panther) && !DefaultCheckWhetherCardIdIsNegated(CardId.Knight)
                && !DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic);
        }

        private bool KeepLastCopy(int committed = 0)
        {
            return Bot.Hand.Count(c => c.IsCode(CardId.LastTimeMagic)) > committed;
        }

        private bool QueenWithSpareLast()
        {
            return KeepLastCopy() && SheepCount() == 2
                && Bot.HasInMonstersZone(CardId.Queen, notDisabled: true, faceUp: true);
        }

        private bool QueenAfterRoll()
        {
            return Duel.Player == 0 && Field(CardId.Queen) && Field(CardId.Panther) && Field(CardId.Knight)
                && KeepLastCopy() && Hand(CardId.Sleepy) && SheepCount() == 1;
        }

        private bool PantherSheepBoard()
        {
            // After a four-Sheep opening one release leaves three, so Queen
            // can still keep a token to protect the listed cards.
            return Duel.Player == 0 && Field(CardId.Panther) && Field(CardId.Knight) && Grave(CardId.Sleepy)
                && SheepCount() >= 3;
        }

        private bool LastAfterRoll()
        {
            return Hand(CardId.LastTimeMagic) || Bot.Banished.Any(c => c.IsFaceup() && c.IsCode(CardId.LastTimeMagic));
        }

        private bool ReleasedRocket()
        {
            return Duel.Player == 0 && _rocketUsed && _knightSearch && Grave(CardId.Rocket)
                && Field(CardId.Panther) && Field(CardId.Knight);
        }

        private bool RocketForKnight()
        {
            return ReleasedRocket() && LastAfterRoll() && Bot.HasInExtra(CardId.Queen) && !Field(CardId.Queen);
        }

        private bool KnightSleepyLine()
        {
            // Knight discarded Last. Save that copy for Robber while Panther
            // and the Sheep can still provide the send and contact materials.
            return Duel.Player == 0 && _knightSearch && !_rocketUsed && Field(CardId.Knight)
                && !Field(CardId.Queen) && Bot.HasInExtra(CardId.Queen) && Grave(CardId.LastTimeMagic)
                && (Hand(CardId.Sleepy) || Grave(CardId.Sleepy))
                && (_returnDark || (Hand(CardId.Dark) && CanSearchDark() && Bot.HasInDeck(CardId.Panther)));
        }

        private bool DisabledKnightNeedsLast()
        {
            return Duel.Player == 0 && _knightSearch && !ActiveSpellLock()
                && Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Knight) && c.IsDisabled())
                && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic) && Searchable(CardId.LastTimeMagic)
                && !DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic) && !DefaultCheckWhetherCardIdIsNegated(CardId.Dark)
                && ((!_searched && Hand(CardId.Dark))
                    || Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Dark)));
        }

        private bool FuseInsteadOfRocket()
        {
            // Rocket cannot pay its Deck-to-GY cost under a banish replacement.
            // Fuse the spent Knight with Red-Eyes and leave two bodies for Queen.
            return Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && _knightSearch && Field(CardId.Knight) && Hand(CardId.RedEyes)
                && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic) && !ActiveSpellLock()
                && !DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic)
                && Bot.HasInExtra(CardId.Exceed) && Bot.HasInExtra(CardId.Queen)
                && Bot.GetMonsters().Count(SpendForQueen) >= 3
                && DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck);
        }

        private bool SaveLoneSleepy()
        {
            if (Duel.Player != 1 || Duel.Phase != DuelPhase.Draw || !Card.IsFacedown()
                || Bot.GetFieldHandCount() != 1 || !Bot.SpellZone.Contains(Card)
                || !Enemy.GetFaceupMonsters().Any() || enemyResolvedEffectIdList.Contains(_CardId.MaxxC)
                || enemyResolvedEffectIdList.Contains(_CardId.MulcharmyFuwalos)) return false;

            // Dice banishes itself from the GY to attempt destruction. It needs
            // no monster zone, and destroying Lovely will not negate her link.
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0
                && (!link.IsActivateCode(CardId.Dice) || link.ActivateLocation != CardLocation.Grave
                    || link.ActivateDescription != Util.GetStringId(CardId.Dice, 1)))) return false;

            // Lovely chooses on resolution. With no other cards in hand or on
            // our field, the covered Sleepy is the only card she can destroy.
            return PendingEnemyLinks().Any(link =>
                (link.IsActivateCode(_CardId.MysticalSpaceTyphoon) && link.ActivateLocation == CardLocation.SpellZone
                    && link.Targets.Contains(Card))
                || (link.IsActivateCode(CardId.LovelyLabrynth) && link.ActivateLocation == CardLocation.MonsterZone
                    && link.ActivateDescription == Util.GetStringId(CardId.LovelyLabrynth, 1)));
        }

        private bool UseSleepy(bool afterRobber)
        {
            if (!Ready() || FreeMainZones() < 1) return false;
            if (Duel.CurrentChain.Count != 0)
            {
                if (Card.Location != CardLocation.SpellZone || PendingSetCard(CardId.Sleepy)
                    || (FreeMainZones() == 1 && PendingSetCard(CardId.Robber))
                    || (!BackrowWipe() && (!afterRobber || !SaveLoneSleepy()))) return false;
            }
            else if (Duel.Player == 0)
            {
                if (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2) return false;
                bool afterKnight = FreeMainZones() == 3 && (RocketForKnight() || (KnightSleepyLine() && Field(CardId.Panther)));
                bool recover = Card.Location == CardLocation.Hand && FreeMainZones() == 4 && Bot.GetMonsterCount() == 1
                    && Enemy.GetMonsterCount() > 0 && Bot.HasInDeck(CardId.Panther)
                    && !DefaultCheckWhetherCardIdIsNegated(CardId.Panther) && DisabledKnightNeedsLast();
                if (Field(CardId.Sheep) || (!recover && ((_knightSearch && !afterKnight) || Hand(CardId.Knight)))) return false;
                if (CurrentTiming != -1 && Hand(CardId.Panther) && FreeMainZones() == 5 && LeadWithPanther()) return false;
            }
            else if (Enemy.GetMonsterCount() == 0 && Duel.Phase != DuelPhase.End) return false;
            // With one zone Sleepy must fill it. Let Impermanence answer a
            // monster effect and leave room for Fisherman's delayed summon.
            else if ((Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && FreeMainZones() == 1 && !_fishermanHandUsed && !_fishermanUsed
                && Hand(CardId.Fisherman) && !DefaultCheckWhetherCardIdIsNegated(CardId.Fisherman)
                && Bot.HasInMonstersZone(CardId.Queen, notDisabled: true, faceUp: true)
                && Bot.HasInMonstersZone(CardId.Exceed, notDisabled: true, faceUp: true)
                && Bot.SpellZone.Any(c => c != null && c.IsFacedown() && c.IsCode(CardId.InfiniteImpermanence)
                    && !DefaultCheckWhetherCardIsNegated(c))
                && Enemy.GetFaceupMonsters().Any(c => c.HasType(CardType.Effect) && !c.IsDisabled())) return false;
            SelectSheepCount();
            return true;
        }

        private void SelectSheepCount(int lowerLinks = int.MaxValue)
        {
            // Three leave one to release for Knight and two for contact Queen.
            int reserve = Enemy.GetMonsterCount() > 0 && Bot.HasInDeck(CardId.Panther) && !RocketForKnight() ? 1 : 0;
            if (PendingSetCard(CardId.Robber, lowerLinks)) reserve++;
            int free = FreeMainZones();
            // With Sleepy alone Queen uses two Sheep and keeps two replacements.
            // Keep space for the three-Sheep Dark and Rocket openings.
            bool solo = Bot.GetMonsterCount() == 0 && Bot.HasInExtra(CardId.Queen)
                && !Hand(CardId.Rocket) && !Hand(CardId.Panther) && !DeployRedEyes();
            int limit = Duel.Player == 0 && !_searched && !_knightSearch && !EnemyBoard() && reserve == 0
                && !Hand(CardId.Dark) && !Hand(CardId.Knight)
                && (solo || (Field(CardId.Panther) && !Hand(CardId.LastTimeMagic))) ? 4 : 3;
            // At one free zone the script summons directly without asking for a number.
            AI.SelectNumber(free > 1 ? Math.Max(1, Math.Min(limit, free - reserve)) : -1);
        }

        public override void OnChainSolved(int chainIndex)
        {
            base.OnChainSolved(chainIndex);
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            // The once-per-turn negate is spent on use, independently of the search.
            if (link != null && chainIndex == Duel.SolvingChainIndex && link.ActivatePlayer == 1
                && link.ActivateLocation == CardLocation.MonsterZone
                && link.IsActivateCode((int)Enums.Floodgate.SkullGuardianProtectorOfTheVoicelessVoice)
                && link.ActivateDescription == Util.GetStringId(link.ActivateId, 1))
                _guardianNegateUsed = true;
            if (link != null && link.ActivatePlayer == 1 && link.ActivateLocation == CardLocation.SpellZone
                && link.IsActivateCode(CardId.ThreateningRoar, CardId.Waboku) && !Duel.IsCurrentSolvingChainNegated())
                enemyResolvedEffectIdList.Add(link.ActivateId);
            if (link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Dice)
                && (link.ActivateLocation == CardLocation.Hand || link.ActivateLocation == CardLocation.SpellZone)
                && !Duel.IsCurrentSolvingChainNegated())
                resolvedEffectIdList.Add(CardId.Dice);
            if (link != null && link.ActivatePlayer == 0 && link.ActivateLocation == CardLocation.MonsterZone
                && !Duel.IsCurrentSolvingChainNegated())
            {
                // Both Panther modes require a release, enabling its attack this turn.
                if (link.IsActivateCode(CardId.Panther)) _pantherReleased = true;
                // Only a resolved destruction effect registers the End Phase return.
                if (link.IsActivateCode(CardId.Fisherman) && link.RelatedCard.Location == CardLocation.MonsterZone
                    && link.RelatedCard.IsFaceup() && !link.RelatedCard.IsDisabled())
                    _returningFisherman = link.RelatedCard;
            }
            // A higher link may have changed the number of open monster zones.
            if (chainIndex > 1 && chainIndex <= Duel.CurrentChainInfo.Count)
            {
                ChainInfo next = Duel.CurrentChainInfo[chainIndex - 2];
                if (next.ActivatePlayer == 0 && next.IsActivateCode(CardId.Sleepy)) SelectSheepCount(chainIndex - 2);
            }
        }

        private bool EnemyPain()
        {
            return Enemy.SpellZone.Any(c => c != null && c.IsFaceup() && !c.IsDisabled() && c.IsCode(CardId.NightmarePain));
        }

        private static bool ActivePhantom(ClientCard card)
        {
            return card != null && card.Controller == 1 && card.Location == CardLocation.MonsterZone
                && card.IsFaceup() && !card.IsDisabled() && card.IsCode(CardId.PhantomOfYubel);
        }

        private ClientCard ForcedPhantom()
        {
            if (!EnemyPain()) return null;

            // Pain restricts attacks to face-up Yubel monsters, even on a mixed field.
            var defenders = Enemy.GetFaceupMonsters().Where(c => c.HasSetcode(0x1a5)).ToList();
            if (defenders.Count != 1) return null;
            ClientCard phantom = defenders[0];
            return ActivePhantom(phantom) && phantom.IsAttack() ? phantom : null;
        }

        private bool FishermanAfterQueen()
        {
            if (!_queenSummoned || _normalUsed || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1
                || !Duel.MainPhase.CanBattlePhase || Card.Location != CardLocation.Hand || !Bot.Hand.Contains(Card)
                || !Duel.MainPhase.SummonableCards.Contains(Card) || !Ready() || Card.Data == null
                || Enemy.GetMonsterCount() != 0) return false;

            // King's Sarcophagus needs a battling Horus. Walls cannot stop a direct attack.
            var spells = Enemy.GetSpells();
            if (spells.Count != 0 && (spells.Count != 2 || spells.Any(c => !c.IsFaceup())
                || !spells.Any(c => c.IsCode(CardId.KingsSarcophagus))
                || !spells.Any(c => c.IsCode(CardId.WallsOfTheImperialTomb)))) return false;

            var attackers = Bot.GetMonsters();
            if (attackers.Count < 2 || attackers.Count > 3 || attackers.Count(c => c.IsCode(CardId.Queen)) != 1
                || attackers.Any(c => !c.IsCode(CardId.Queen, CardId.Rocket) || c.Data == null || !c.IsFaceup()
                    || !c.IsAttack() || c.Attacked || c.IsDisabled() || c.EquipCards.Count != 0)) return false;
            int shortfall = Enemy.LifePoints - attackers.Sum(c => c.Attack);
            if (shortfall <= 0) return false;
            if (shortfall <= Card.Data.Attack) return true;

            // Resolved Dice also boosts later summons. Require the same visible gain on every attacker.
            int rolls = resolvedEffectIdList.Count(id => id == CardId.Dice);
            int gain = attackers[0].Attack - attackers[0].Data.Attack;
            return rolls > 0 && gain >= 400 * rolls && gain <= 2400 * rolls && gain % 200 == 0
                && attackers.All(c => c.Attack - c.Data.Attack == gain) && shortfall <= Card.Data.Attack + gain;
        }

        private bool ForcedFishermanAttack()
        {
            // With no partner or other play, summoning Fisherman forces a
            // losing attack. Pain reflects the damage and Phantom survives.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase
                || Bot.GetMonsterCount() != 0 || Enemy.GetMonsterCount() != 1) return false;
            ClientCard phantom = ForcedPhantom();
            return phantom != null && phantom.Attack < Card.Attack
                && !Bot.Hand.Any(c => c != Card && c.IsMonster())
                && !Duel.MainPhase.SpecialSummonableCards.Any()
                && Duel.MainPhase.ActivableCards.All(c => c.IsCode(CardId.Dice));
        }

        private bool PantherBeforeWizard()
        {
            // Crypter can banish Wizard before its ignition. Panther can still
            // recruit Knight if removed after releasing Wizard.
            if (Duel.Phase != DuelPhase.Main1 || CurrentTiming != -1 || Duel.CurrentChain.Count != 0
                || Bot.GetMonsterCount() != 0 || !Ready() || !RecoverKnightWithPanther() || ActiveSpellLock()
                || !Bot.Hand.Contains(Card) || !Duel.MainPhase.SummonableCards.Contains(Card)
                || !Duel.MainPhase.SummonableCards.Any(c => c.IsCode(CardId.Wizard) && Bot.Hand.Contains(c)))
                return false;

            var visible = Enemy.GetFaceupMonsters();
            if (!visible.Any(c => c.IsCode(CardId.HeartsCrypter) && !DefaultCheckWhetherCardIsNegated(c))
                || !Enemy.Banished.Any(c => c.IsFaceup() && c.HasSetcode(0x1bf))) return false;

            if (Duel.MainPhase.ActivableCards.Count > 0)
                return _rocketUsed && Hand(CardId.Rocket) && Hand(CardId.Knight)
                    && !_fishermanHandUsed && !_fishermanUsed && Hand(CardId.Fisherman)
                    && !DefaultCheckWhetherCardIdIsNegated(CardId.Fisherman)
                    && Duel.MainPhase.ActivableCards.Any(c => c.Location == CardLocation.Hand
                        && c.IsCode(CardId.LastTimeMagic) && Bot.Hand.Contains(c) && !DefaultCheckWhetherCardIsNegated(c))
                    && visible.Any(c => c.IsCode(CardId.Apollousa) && c.Attack == 0 && !DefaultCheckWhetherCardIsNegated(c));

            // After Deployment, Last is only settable. A co-linked Firewall
            // can return Wizard immediately, before it gets a chance to roll.
            return _deploymentUsed && Bot.Hand.Count(c => c.IsMonster()) == 2
                && Duel.MainPhase.SpellSetableCards.Any(c => c.Location == CardLocation.Hand
                    && c.IsCode(CardId.LastTimeMagic) && Bot.Hand.Contains(c))
                && visible.Any(wall => wall.IsCode(CardId.FirewallDragon) && !DefaultCheckWhetherCardIsNegated(wall)
                    && visible.Any(c => c != wall && (wall.GetLinkedZones() & (1 << c.Sequence)) != 0
                        && (c.GetLinkedZones() & (1 << wall.Sequence)) != 0));
        }

        private bool KeepRocketInHand()
        {
            // After Queen recovers Rocket, Last can still fuse it from hand.
            // If that play is stopped, Rocket can start again next turn.
            var main = Duel.MainPhase;
            if (Duel.Player != 0 || Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1 || main.CanBattlePhase
                || !main.CanEndPhase || Duel.CurrentChain.Count != 0 || !_rocketUsed || !_lastGraveUsed
                || !_queenSummoned || _normalUsed || _knightSearch || EnemyBoard() || Bot.GetMonsterCount() != 1
                || !Bot.HasInMonstersZone(CardId.Queen, notDisabled: true, faceUp: true) || !Grave(CardId.Fisherman)
                || Card.Location != CardLocation.Hand || !Bot.Hand.Contains(Card) || Bot.Hand.Any(c => c != Card && c.IsMonster())
                || main.ActivableCards.Count != 0 || main.SpecialSummonableCards.Count != 0
                || !Bot.Banished.Any(c => c.IsFaceup() && c.IsCode(CardId.LastTimeMagic))
                || !Bot.HasInExtra(CardId.Exceed) || ActiveSpellLock()
                || DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic)) return false;

            // Match DefaultSpellSet's four-slot limit until the spell is set.
            return Bot.SpellZone.Any(c => c != null && c.IsFacedown() && !c.IsDisabled() && c.IsCode(CardId.LastTimeMagic))
                || (Bot.GetSpellCountWithoutField() < 4 && main.SpellSetableCards.Any(c => c.Location == CardLocation.Hand
                    && Bot.Hand.Contains(c) && c.IsCode(CardId.LastTimeMagic)));
        }

        private bool NormalRocketBeforeWizard()
        {
            // After a failed hand summon, a normal Rocket still gains the Dice
            // boost, survives Tomorrow and can search when it declares an attack.
            if (!_rocketUsed || _normalUsed || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1
                || !Duel.MainPhase.CanBattlePhase || Bot.GetMonsterCount() != 0 || !Ready()
                || !Duel.MainPhase.SummonableCards.Any(c => c.IsCode(CardId.Wizard))
                || !DefaultCheckWhetherBotCanSearch() || !Bot.HasInDeck(CardId.Rocket, CardId.Fisherman)
                || ActiveSpellLock() || !Bot.HasInExtra(CardId.Tomorrow)
                || DefaultCheckWhetherCardIdIsNegated(CardId.Tomorrow)) return false;
            var spells = Duel.MainPhase.ActivableCards.Where(c => c.Location == CardLocation.Hand
                && c.Controller == 0 && !DefaultCheckWhetherCardIsNegated(c));
            return spells.Any(c => c.IsCode(CardId.Dice)) && spells.Any(c => c.IsCode(CardId.Instant))
                && Observe().TryTomorrow(true);
        }

        private bool SetWizardAgainstGuardian()
        {
            // With no other play to draw Guardian's negate, keep Wizard as a blocker.
            var main = Duel.MainPhase;
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || Duel.CurrentChain.Count != 0
                || _normalUsed || _guardianNegateUsed || Bot.GetFieldCount() != 0
                || Card.Controller != 0 || Card.Location != CardLocation.Hand || !Bot.Hand.Contains(Card)
                || main.SummonableCards.Count != 1 || main.SummonableCards[0] != Card
                || main.MonsterSetableCards.Count != 1 || main.MonsterSetableCards[0] != Card
                || main.ActivableCards.Count != 0 || main.SpecialSummonableCards.Count != 0
                || main.SpellSetableCards.Count != 0 || main.ReposableCards.Count != 0) return false;

            return EnemyHasFaceupLo() && Enemy.GetFaceupMonsters().Any(c => c.IsAttack() && c.Attack > Card.Attack
                && c.IsCode((int)Enums.Floodgate.SkullGuardianProtectorOfTheVoicelessVoice)
                && !DefaultCheckWhetherCardIsNegated(c)) && Observe().TryWizard(true);
        }

        private bool EnemyHasFaceupLo(ClientCard except = null)
        {
            return Enemy.MonsterZone.Concat(Enemy.SpellZone).Any(lo => lo != null && lo != except
                && lo.IsFaceup() && lo.CurrentCode == _CardId.LoThePrayersOfTheVoicelessVoice);
        }

        private bool BarrierProtects(ClientCard ritual)
        {
            return ritual.HasType(CardType.Ritual) && ritual.HasAttribute(CardAttribute.Light) && BarrierWithLo(ritual);
        }

        private bool BarrierWithLo(ClientCard ritual = null)
        {
            return Enemy.SpellZone.Any(c => c != null && c.IsFaceup() && !c.IsDisabled()
                    && c.IsCode(_CardId.BarrierOfTheVoicelessVoice))
                && EnemyHasFaceupLo(ritual);
        }

        private IList<ClientCard> RocketBattleTarget(IList<ClientCard> reducible, ClientCard threat)
        {
            // Barrier permits attacks only on Rituals. Rocket's reduction does not target,
            // so it can open a winning attack and a search even under that protection.
            var link = Duel.GetCurrentSolvingChainInfo();
            if (!_guardianNegateUsed || !_rocketUsed || !CanBattleForDamage() || Bot.GetMonsterCount() != 1
                || link == null || link.ActivatePlayer != 0 || link.ActivateLocation != CardLocation.Hand
                || !link.IsActivateCode(CardId.Rocket) || link.ActivateDescription != Util.GetStringId(CardId.Rocket, 0)
                || Duel.IsCurrentSolvingChainNegated() || DefaultCheckWhetherCardIdIsNegated(CardId.Rocket)
                || !DefaultCheckWhetherBotCanSearch() || !Bot.HasInDeck(CardId.Rocket, CardId.Fisherman)) return null;

            const int reduction = 1500;
            var rocket = link.RelatedCard;
            if (rocket == null || !Bot.MonsterZone.Contains(rocket) || !rocket.IsCode(CardId.Rocket)
                || !ReadyAtPrintedAttack(rocket) || !Enemy.MonsterZone.Contains(threat)
                || !threat.IsCode((int)Enums.Floodgate.SkullGuardianProtectorOfTheVoicelessVoice)
                || !threat.IsAttack() || threat.IsDisabled() || threat.Attack - reduction <= rocket.Attack
                || !BarrierProtects(threat) || Enemy.GetFaceupMonsters().Any(c => c.HasType(CardType.Ritual)
                    && c.GetDefensePower() < rocket.Attack)) return null;

            return Threat(reducible.Where(c => Enemy.MonsterZone.Contains(c) && c.HasType(CardType.Ritual)
                && c.IsAttack() && c.Attack - reduction < rocket.Attack).ToList(), 1, 1);
        }

        private static bool PotentialDestructionTarget(ClientCard card)
        {
            // Exceed ignores opposing activated monster and spell effects,
            // and Rocket survives effect destruction. Both can be targeted.
            return card != null && card.Controller == 1 && card.Location == CardLocation.MonsterZone
                && (!card.IsFaceup() || card.IsDisabled() || !card.IsCode(CardId.Exceed, CardId.Rocket));
        }

        private bool UseDice()
        {
            if (!Ready()) return false;
            // The delayed trigger can combine several summons. Save the GY
            // cost only when every opposing monster is already protected.
            if (Card.Location == CardLocation.Grave) return Enemy.GetMonsters().Any(PotentialDestructionTarget);
            if (Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Dice))) return false;
            // On a lone Panther facing Phantom and Pain, use one of two set
            // copies before a summon. Keep the second copy for battle.
            if (Duel.Player == 1 && Duel.Phase == DuelPhase.Draw && Duel.CurrentChain.Count == 0
                && Card.Controller == 0 && Card.Location == CardLocation.SpellZone && Bot.SpellZone.Contains(Card)
                && Card.IsFacedown() && !Card.IsDisabled() && !Grave(CardId.Dice) && !ActiveSpellLock()
                && !DefaultCheckWhetherBotWillBeBanished(Card) && !resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                && Bot.Hand.Count == 0 && Bot.GetMonsterCount() == 1 && Enemy.GetMonsterCount() == 1
                && Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Panther) && c.IsAttack() && !c.IsDisabled())
                && Enemy.GetSpellCount() == 1 && ForcedPhantom() != null && Bot.GetSpellCount() == 4
                && Bot.SpellZone.Count(c => c != null && c.IsFacedown() && c.IsCode(CardId.LastTimeMagic)) == 2
                && Bot.SpellZone.Count(c => c != null && c.IsFacedown() && c.IsCode(CardId.Dice) && !c.IsDisabled()) == 2)
                return true;
            if (Duel.Player == 1) return InBattle() && Enemy.GetFaceupMonsters().Any(c => c.IsAttack() && c.Attack > 0);
            if (!InBattle() && (Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase)) return false;

            // Boosting an attacker already beating Phantom only adds reflected damage.
            var attackers = Bot.GetFaceupMonsters().Where(c => c.IsAttack());
            ClientCard phantom = ForcedPhantom();
            if (phantom != null && attackers.Any(c => MentionsDark(c) && c.Attack > phantom.Attack)) return false;
            return attackers.Any(c => MentionsDark(c) || Enemy.GetMonsterCount() > 0);
        }

        // Recompute the downside from public information after every response. Today's
        // Wizard uses the previous on-field ATK. Tomorrow burns for printed ATK and
        // clears both sides regardless of the call. Rocket normally survives both.
        private sealed class Board
        {
            public int Life, EnemyCount, EnemyPower, RiskCount, RiskPower, BurnPower;

            public bool TryWizard(bool summon)
            {
                int risk = RiskPower + (summon ? 500 : 0);
                return EnemyCount > 0 && Life > risk / 2 &&
                    (RiskCount + (summon ? 1 : 0) <= EnemyCount || EnemyPower > risk);
            }

            public bool TryTomorrow(bool instant)
            {
                int burn = (BurnPower + (instant ? 2000 : 0) + 1) / 2;
                return EnemyCount > 0 && Life > burn + (instant ? 1000 : 0)
                    && (EnemyCount >= RiskCount + (instant ? 1 : 0) || EnemyPower > RiskPower);
            }

            public bool TryDark()
            {
                return EnemyCount > 0 && (RiskCount <= 1 || EnemyCount >= RiskCount || EnemyPower >= RiskPower);
            }
        }

        private Board Observe()
        {
            var board = new Board { Life = Bot.LifePoints, EnemyCount = Enemy.GetMonsterCount() };
            foreach (ClientCard monster in Bot.GetMonsters())
            {
                if (monster.IsFaceup() && monster.IsCode(CardId.Rocket) && !monster.IsDisabled())
                    continue;
                board.RiskCount++;
                if (!monster.IsFaceup()) continue;
                board.RiskPower += Math.Max(0, monster.Attack);
                board.BurnPower += Math.Max(0, monster.Data == null ? monster.BaseAttack : monster.Data.Attack);
            }
            foreach (ClientCard monster in Enemy.GetFaceupMonsters())
            {
                board.EnemyPower += Math.Max(0, monster.Attack);
                board.BurnPower += Math.Max(0, monster.Data == null ? monster.BaseAttack : monster.Data.Attack);
            }
            return board;
        }

        private IEnumerable<ChainInfo> PendingEnemyLinks()
        {
            return Duel.CurrentChainInfo.Where((link, index) => link.ActivatePlayer == 1
                && (Duel.SolvingChainIndex == 0 || index < Duel.SolvingChainIndex)
                && !Duel.NegatedChainIndexList.Contains(index + 1));
        }

        private bool CanSearchDark()
        {
            return !_searched && Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && DefaultCheckWhetherBotCanSearch() && Bot.HasInDeck(CardId.Knight, CardId.Panther, CardId.Rocket,
                    CardId.Fisherman, CardId.Box, CardId.Robber, CardId.Jinzo, CardId.Sleepy, CardId.Dice, CardId.LastTimeMagic);
        }

        private bool SearchBeforeDroll()
        {
            // The lock begins on resolution. Dark can still get Rocket above Droll.
            return PendingEnemyLinks().Any(c => c.IsActivateCode(_CardId.LockBird)) && CanSearchDark();
        }

        private bool PreserveExceed(Board board)
        {
            if (Duel.Player != 0) return false;
            var boss = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Exceed) && !c.IsDisabled());
            if (boss == null) return false;
            // Exceed resists opposing spells, but our own missed toss destroys it.
            // Let its summon and Fisherman's removal resolve before reassessing.
            if (Duel.CurrentChainInfo.Where((c, i) => !Duel.NegatedChainIndexList.Contains(i + 1))
                .Any(c => c.ActivatePlayer == 0 && c.ActivateLocation == CardLocation.MonsterZone
                    && c.IsActivateCode(CardId.Exceed, CardId.Fisherman))) return true;
            return (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && board.EnemyCount == Enemy.GetFaceupMonsters().Count && board.EnemyPower < boss.Attack;
        }

        private bool WantFlip(bool answering = false)
        {
            var board = Observe();
            if (_flipped || !board.TryDark() || PreserveExceed(board)) return false;
            if (!_searched && RocketForKnight() && Searchable(CardId.Sleepy)) return false;
            if (Duel.Player == 0 && !_searched && _rocketUsed && Hand(CardId.Rocket) && Field(CardId.Queen)
                && Searchable(CardId.LastTimeMagic) && Bot.HasInExtra(CardId.Exceed)) return false;
            if (Duel.Player == 0 && !_searched && Field(CardId.Sheep)
                && (Field(CardId.Panther) || (!_knightSearch && Searchable(CardId.Panther)))) return false;
            if (Duel.Player == 0 && !_searched && !_knightSearch && Hand(CardId.Panther) && !Hand(CardId.Knight)
                && Searchable(CardId.Knight) && Bot.HasInDeck(CardId.Box) && Bot.HasInDeck(CardId.Robber)) return false;
            if (Duel.Player == 0 && !_searched && Field(CardId.Knight) && Grave(CardId.Robber) &&
                !Field(CardId.Rocket) && !Hand(CardId.Rocket) && Searchable(CardId.Rocket)) return false;
            return Duel.Player == 0 || Enemy.GetMonsterCount() >= 2 || answering || Respond() ||
                Duel.Phase >= DuelPhase.BattleStart;
        }

        private bool UseDark()
        {
            if (!Ready() || Duel.CurrentChain.Any(c => c.Controller == 0 && c.IsCode(CardId.Dark))) return false;
            // Either coin outcome can erase a material before our Fusion resolves.
            // Sleepy also needs the opposing monster to recruit Panther.
            if (Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 &&
                (c.IsActivateCode(CardId.LastTimeMagic) || (Duel.Player == 0 &&
                    c.IsActivateCode(CardId.Sleepy, CardId.Panther, CardId.Knight))))) return false;
            if (Duel.Player == 0 && !_knightSearch && Field(CardId.Sheep) && Field(CardId.Panther)
                && !Respond() && CurrentTiming != -1) return false;
            if (Duel.Player == 0 && Duel.Phase < DuelPhase.Main1 && !Respond()) return false;
            if (Duel.Player == 0 && Duel.Phase == DuelPhase.End && _returnDark && !Respond()) return false;
            // After Knight adds Dark, let a possible Droll start the chain.
            if (CurrentTiming != -1 && Duel.CurrentChain.Count == 0 && _knightSearch && !_searched
                && Card.Location == CardLocation.Hand && (PantherSheepBoard() || RocketForKnight())) return false;
            if (Duel.Player == 0 && (Hand(CardId.Knight) || Hand(CardId.Sleepy)) && Card.Location == CardLocation.Hand && CurrentTiming != -1 &&
                Duel.CurrentChain.Count == 0 && Duel.Phase == DuelPhase.Main1) return false;
            return SearchBeforeDroll() || WantFlip() || (Duel.CurrentChain.Count == 0 && CanSearchDark());
        }

        private bool OpenBox()
        {
            if (!Ready()) return false;
            if (ActivateDescription == Util.GetStringId(CardId.Box, 1))
                return Enemy.GetMonsterCount() > 0;
            return Card.IsFacedown() || Duel.Phase == DuelPhase.Standby || Duel.Phase == DuelPhase.Draw;
        }

        private bool PreservePantherPartner()
        {
            if (Duel.Player != 0 || (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2)
                || Duel.CurrentChain.Count != 0 || Bot.GetMonsterCount() != 2 || Bot.Hand.Any(c => c.IsMonster()))
                return false;
            var boss = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Exceed) && !c.IsDisabled());
            if (boss == null || ThreatenedMaterial(boss) || DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic))
                return false;

            // Releasing enables Panther's attack. Knight can also finish directly.
            if (Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase && !_knightSearch
                && Searchable(CardId.Knight) && !DefaultCheckWhetherCardIdIsNegated(CardId.Knight))
            {
                int damage = NamedCard.Get(CardId.Knight).Attack;
                if (Enemy.GetMonsterCount() == 0 && Card.IsAttack()) damage += Card.Attack;
                if (damage >= Enemy.LifePoints) return false;
            }

            // Keep the only release for a live Last, or let its GY roll supply
            // a cheaper monster. Recheck the actual ignition offer at idle.
            if (Hand(CardId.LastTimeMagic) || Bot.SpellZone.Any(c => c != null && c.IsFacedown()
                && c.IsCode(CardId.LastTimeMagic) && !c.IsDisabled())) return true;
            return Grave(CardId.LastTimeMagic) && DefaultCheckWhetherBotCanSearch()
                && Bot.HasInDeck(CardId.Rocket, CardId.Panther, CardId.Knight, CardId.Fisherman, CardId.Jinzo, CardId.RedEyes)
                && (CurrentTiming != -1 || Duel.MainPhase.ActivableCards.Any(c => c.IsCode(CardId.LastTimeMagic)
                    && c.Location == CardLocation.Grave && c.Controller == 0));
        }

        private ClientCard SparePanther(IList<ClientCard> cards)
        {
            // A hand tribute also enables Panther to attack. Keep Knight and
            // Rocket through the opponent's response if the recruit has room.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase
                || !_normalUsed || !_knightSearch || !_rocketUsed || FreeMainZones() < 1
                || !resolvedEffectIdList.Contains(CardId.Dice) || Enemy.GetMonsterCount() == 0
                || enemyResolvedEffectIdList.Contains(CardId.ThreateningRoar)
                || enemyResolvedEffectIdList.Contains(CardId.Waboku) || cards.Count != 3) return null;

            var spare = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand
                && c.IsCode(CardId.Panther) && Bot.Hand.Contains(c));
            if (spare == null) return null;
            var allies = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone
                && c.IsFaceup() && c.IsAttack() && !c.IsDisabled() && !c.Attacked && c.Data != null
                && Bot.GetMonsters().Contains(c)).ToList();
            if (!allies.Any(c => c.IsCode(CardId.Knight)) || !allies.Any(c => c.IsCode(CardId.Rocket))) return null;
            int gain = allies[0].Attack - allies[0].Data.Attack;
            return gain >= 400 && gain <= 2400 && gain % 200 == 0
                && allies.All(c => c.Attack - c.Data.Attack == gain) ? spare : null;
        }

        private bool PantherRecruit()
        {
            if (!Ready() || Duel.LastChainPlayer == 0 || SaveLastForContact() || PreservePantherPartner()) return false;
            // Hold the Sheep for Dark unless Panther itself is targeted above it.
            if (PantherSheepBoard() && DisabledKnightNeedsLast()
                && !(Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Dark))
                    && PendingEnemyLinks().Any(c => c.Targets.Contains(Card)))) return false;
            if (FreeMainZones() == 4 && LeadWithPanther()) return false;
            if (FreeMainZones() == 3 && Hand(CardId.Sleepy) && KnightSleepyLine() && !ActiveSpellLock()
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Sleepy)) return false;
            if (Duel.Player == 1 && Enemy.GetMonsterCount() == 0 && !Respond()) return false;
            return Live(CardId.Knight) || Live(CardId.Rocket) || Live(CardId.Jinzo) || Live(CardId.Fisherman);
        }

        private bool RobberCanReviveKnight()
        {
            // A lower hand link can still summon Fisherman for the destruction.
            // Leave its zone free and use Robber for Knight's separate search.
            if (Duel.Player != 1 || Duel.SolvingChainIndex < 2 || _fishermanUsed || _knightSearch
                || FreeMainZones() < 2 || Enemy.GetMonsterCount() == 0
                || DefaultCheckWhetherCardIdIsNegated(CardId.Fisherman) || DefaultCheckWhetherCardIdIsNegated(CardId.Knight)
                || !DefaultCheckWhetherBotCanSearch() || PendingEnemyLinks().Any(c => c.IsActivateCode(_CardId.LockBird))
                || !Bot.HasInDeck(CardId.Dark, CardId.Sleepy, CardId.LastTimeMagic, CardId.Robber, CardId.Box, CardId.Dice))
                return false;
            return Duel.CurrentChainInfo.Take(Duel.SolvingChainIndex - 1)
                .Where((c, i) => !Duel.NegatedChainIndexList.Contains(i + 1))
                .Any(c => c.ActivatePlayer == 0 && c.ActivateLocation == CardLocation.Hand
                    && c.IsActivateCode(CardId.Fisherman) && c.RelatedCard != null && c.RelatedCard.Controller == 0
                    && c.RelatedCard.Location == CardLocation.Hand && Bot.Hand.Contains(c.RelatedCard));
        }

        private static bool RecoverableBackrow(ClientCard c)
        {
            return c.Location == CardLocation.Grave && c.Controller == 1 &&
                c.IsCode(_CardId.HarpiesFeatherDuster, _CardId.Raigeki, _CardId.InfiniteImpermanence,
                    _CardId.CalledByTheGrave, _CardId.MonsterReborn, _CardId.SolemnJudgment);
        }

        private static bool OpposingImpulse(ClientCard card)
        {
            return card.Controller == 1 && card.Location == CardLocation.Grave && card.IsCode(CardId.DominusImpulse);
        }

        private static bool OpposingWaboku(ClientCard card)
        {
            return card.Controller == 1 && card.Location == CardLocation.Grave && card.IsCode(CardId.Waboku);
        }

        private bool CanSetFallbackTrap()
        {
            // Let Last roll and use the normal summon first. If neither left a
            // play, Graverobber can set an opposing trap for the next turn.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || CurrentTiming != -1 || Duel.CurrentChain.Count != 0
                || !_normalUsed || !_lastGraveUsed || Bot.GetMonsterCount() != 0 || Bot.GetSpellCountWithoutField() != 0
                || Hand(CardId.LastTimeMagic) || Grave(CardId.LastTimeMagic)
                || !Bot.Banished.Any(c => c.IsFaceup() && c.IsCode(CardId.LastTimeMagic))) return false;

            var main = Duel.MainPhase;
            return main.ActivableCards.Count == 1 && main.ActivableCards[0] == Card
                && main.SummonableCards.Count == 0 && main.SpecialSummonableCards.Count == 0
                && main.SpellSetableCards.Count == 0 && Enemy.Graveyard.Any(c => OpposingImpulse(c) || OpposingWaboku(c));
        }

        private bool UseRobber()
        {
            if (!Ready()) return false;
            if (Card.Location == CardLocation.Grave)
            {
                if (PantherSheepBoard() && !Hand(CardId.LastTimeMagic) && Searchable(CardId.LastTimeMagic)
                    && ((Hand(CardId.Dark) && CanSearchDark())
                        || Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Dark)))) return false;
                return !_robberSetUsed && !BackrowWipe() && Bot.GetSpellCountWithoutField() < 5 &&
                    (CanSetDark() || (Grave(CardId.Box) && !Field(CardId.Box)) || Grave(CardId.Sleepy)
                        || (Grave(CardId.LastTimeMagic) && Duel.Player == 1)
                        || Enemy.Graveyard.Any(RecoverableBackrow) || CanSetFallbackTrap());
            }
            if (Card.Location == CardLocation.SpellZone && BackrowWipe())
                return FreeMainZones() > 0 && !PendingSetCard(CardId.Robber);
            return Enemy.GetMonsterCount() > 0 || (Duel.Player == 1 && Duel.Phase == DuelPhase.End);
        }

        private bool CanSetDark()
        {
            if (_returnDark && QueenAfterRoll() && Grave(CardId.Dark)) return true;
            if (_returnDark && PantherSheepBoard() && !RocketForKnight() && Hand(CardId.LastTimeMagic) && Grave(CardId.Dark))
            {
                // Reset Dark only when Last, Robber, Sleepy and the other
                // defensive cards still fit. Otherwise keep its End Phase return.
                int others = Bot.Hand.Count(c => !c.IsCode(CardId.LastTimeMagic, CardId.Robber, CardId.Sleepy)
                    && (c.IsTrap() || c.HasType(CardType.QuickPlay)));
                if (Bot.GetSpellCountWithoutField() + others <= 1) return true;
            }
            // The search returns a copy in the End Phase. Leave it in the
            // grave so Rocket can send Reversal Box for Graverobber instead.
            return Bot.Graveyard.Count(c => c.IsCode(CardId.Dark)) > (_returnDark ? 1 : 0);
        }

        private bool TributeForExceed()
        {
            var choices = Enemy.GetFaceupMonsters().OrderByDescending(c => c.Attack)
                .Concat(Bot.GetFaceupMonsters().OrderBy(c => c.Attack)).ToList();
            if (choices.Count == 0) return false;
            AI.SelectMaterials(choices, HintMsg.Release);
            return true;
        }

        private bool CanBattleForDamage()
        {
            return Duel.Player == 0 && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase
                && !enemyResolvedEffectIdList.Contains(CardId.ThreateningRoar) && !enemyResolvedEffectIdList.Contains(CardId.Waboku);
        }

        private bool ClearForDirectAttacks()
        {
            // Underground restricts direct attacks only while its controller has a Maliss Link.
            return CanBattleForDamage() && Enemy.GetMonsterCount() == 0
                && Enemy.SpellZone.All(c => c == null || (c.IsFaceup() && c.IsCode(CardId.MalissInUnderground)));
        }

        private static bool ReadyAtPrintedAttack(ClientCard card)
        {
            return card.IsFaceup() && card.IsAttack() && !card.Attacked && !card.IsDisabled()
                && card.EquipCards.Count == 0 && card.Data != null && card.Attack == card.Data.Attack;
        }

        private bool CanFinishUnderMaxxC()
        {
            // Fisherman returns at End. If both attacks already finish, avoid
            // giving the opponent extra draws for a revival and a Fusion.
            if (Duel.CurrentChain.Count != 0 || _returningFisherman == null
                || !enemyResolvedEffectIdList.Contains(_CardId.MaxxC) || !DefaultCheckWhetherEnemyCanDraw()
                || Enemy.Deck.Count <= 2 || !ClearForDirectAttacks()) return false;
            var attackers = Bot.GetMonsters();
            return attackers.Count == 2 && attackers.Contains(_returningFisherman)
                && attackers.Any(c => c.IsCode(CardId.Exceed))
                && attackers.All(ReadyAtPrintedAttack) && attackers.Sum(c => c.Attack) >= Enemy.LifePoints;
        }

        private bool RocketCanFinishBeforeContact(IList<ClientCard> materials)
        {
            // Exceed needed Rocket for damage. Trading it and Fisherman for
            // Queen would drop the three direct attacks from 6750 to 6000.
            if (materials.Count != 2 || !materials.Contains(_returningFisherman)
                || !materials.Any(c => c.IsCode(CardId.Rocket)) || !ClearForDirectAttacks()) return false;
            var attackers = Bot.GetMonsters();
            return attackers.Count == 3 && attackers.All(ReadyAtPrintedAttack)
                && attackers.Any(c => c.IsCode(CardId.Exceed) && c.Attack + NamedCard.Get(CardId.Queen).Attack < Enemy.LifePoints)
                && attackers.Sum(c => c.Attack) >= Enemy.LifePoints;
        }

        private bool ReviveWithExceed()
        {
            if (CanFinishUnderMaxxC()) return false;
            // Keeping Ash in hand is worth more than a zero-ATK body.
            return Ready() && FreeMainZones() > 0 && Bot.Hand.Concat(Bot.Graveyard).Any(c =>
                c.IsMonster() && c.Level <= 8 && !c.IsCode(CardId.Exceed, CardId.Queen)
                && !(c.Location == CardLocation.Hand && c.IsCode(CardId.AshBlossomJoyousSpring)));
        }

        public override int OnSelectOption(IList<int> options)
        {
            ChainInfo link = RouteLink();
            if (link != null && link.IsActivateCode(CardId.Dark))
            {
                int flip = options.IndexOf(Util.GetStringId(CardId.Dark, 2));
                int search = options.IndexOf(Util.GetStringId(CardId.Dark, 1));
                // Our link is already on the chain when the script asks which mode to use.
                int index = Duel.CurrentChainInfo.IndexOf(link);
                bool answering = index > 0 && Duel.CurrentChainInfo[index - 1].ActivatePlayer == 1;
                if (flip >= 0 && (search < 0 || (!SearchBeforeDroll() && WantFlip(answering))))
                {
                    _flipped = true;
                    return flip;
                }
                if (search >= 0)
                {
                    _searched = true;
                    return search;
                }
            }
            if (link != null && link.IsActivateCode(CardId.Panther))
            {
                int send = options.IndexOf(Util.GetStringId(CardId.Panther, 3));
                if (send >= 0 && KnightSleepyLine() && Grave(CardId.Sleepy) && SheepCount() >= 2
                    && Bot.HasInDeck(CardId.Robber)) return send;
                int summon = options.IndexOf(Util.GetStringId(CardId.Panther, 2));
                if (summon >= 0) return summon;
            }
            // AnnounceCoin has no knowable outcome. Use the first offered side.
            if (link != null && link.IsActivateCode(CardId.Wizard, CardId.Tomorrow, CardId.Dark, CardId.Box) &&
                Duel.GetCurrentSolvingChainInfo() != null && options.Count == 2)
                return 0;
            return base.OnSelectOption(options);
        }

        public override bool OnSelectYesNo(int desc)
        {
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.ActivatePlayer == 0)
            {
                if (link.IsActivateCode(CardId.Rocket) && desc == Util.GetStringId(CardId.Rocket, 3))
                    return Enemy.GetFaceupMonsters().Any(c => c.Attack > 0);
                if (link.IsActivateCode(CardId.Robber) && desc == Util.GetStringId(CardId.Robber, 2))
                    return FreeMainZones() > 0;
                if (link.IsActivateCode(CardId.Sleepy) && desc == Util.GetStringId(CardId.Sleepy, 2))
                    return FreeMainZones() > (PendingSetCard(CardId.Robber, Duel.SolvingChainIndex - 1) ? 1 : 0)
                        && Enemy.GetMonsterCount() != 0 && Bot.HasInDeck(CardId.Panther);
            }
            return base.OnSelectYesNo(desc);
        }

        private bool KnightShouldBypassDefenders()
        {
            var defenders = Enemy.GetFaceupMonsters();
            if (defenders.Count != Enemy.GetMonsterCount()) return false;
            if (defenders.Count == 1) return ActivePhantom(defenders[0]);
            return defenders.Count == 2 && defenders.All(c => c.Controller == 1 && c.IsAttack()
                    && c.Attack == 0 && !DefaultCheckWhetherCardIsNegated(c))
                && defenders.Any(c => c.IsCode(CardId.Yubel)) && defenders.Any(c => c.IsCode(CardId.SpiritOfYubel));
        }

        public override bool OnSelectBattleDirectAttack(ClientCard attacker, bool preselectedAnswer)
        {
            // The direct option can arrive after choosing a defender. These
            // monsters survive battle and prevent damage even against a boosted Knight.
            if (Duel.Player == 0 && InBattle() && attacker != null && attacker.Controller == 0
                && attacker.Location == CardLocation.MonsterZone && attacker.IsFaceup() && attacker.IsAttack()
                && attacker.IsCode(CardId.Knight) && attacker.CanDirectAttack && attacker.Attack > 0
                && !DefaultCheckWhetherCardIsNegated(attacker) && Enemy.GetSpellCount() == 0
                && KnightShouldBypassDefenders()) return true;
            return base.OnSelectBattleDirectAttack(attacker, preselectedAnswer);
        }

        public override BattlePhaseAction OnSelectAttackTarget(ClientCard attacker, IList<ClientCard> defenders)
        {
            if (attacker.IsCode(CardId.Knight) && attacker.CanDirectAttack && attacker.Attack >= Enemy.LifePoints)
                return AI.Attack(attacker, null);
            return base.OnSelectAttackTarget(attacker, defenders);
        }

        public override IList<ClientCard> OnSelectLegalAttackTarget(ClientCard attacker,
            ClientCard preferred, IList<ClientCard> legalTargets, bool cancelable)
        {
            // Neither Phantom dies. Our unequipped Dark Time Wizard attackers
            // do not pierce, so the defense target avoids Pain's reflected damage.
            if (Duel.Player != 0 || !InBattle() || cancelable || legalTargets.Count != 2
                || attacker == null || attacker.Controller != 0 || attacker.Location != CardLocation.MonsterZone
                || !attacker.IsFaceup() || !attacker.IsAttack() || !MentionsDark(attacker) || attacker.EquipCards.Count != 0
                || !ActivePhantom(preferred) || !legalTargets.Contains(preferred) || !preferred.IsAttack()
                || preferred.Attack >= attacker.Attack || !EnemyPain()) return null;

            var safe = legalTargets.FirstOrDefault(c => c != preferred && ActivePhantom(c)
                && c.IsDefense() && c.Defense <= attacker.Attack);
            return safe == null ? null : new[] { safe };
        }

        private bool KnightAfterFisherman()
        {
            // A negated destruction still spends Fisherman's field effect.
            return Duel.Player == 1 && _fishermanUsed && !_knightSearch
                && DefaultCheckWhetherBotCanSearch() && !DefaultCheckWhetherCardIdIsNegated(CardId.Knight)
                && !PendingEnemyLinks().Any(c => c.IsActivateCode(_CardId.LockBird))
                && Bot.HasInDeck(CardId.Dark, CardId.Sleepy, CardId.LastTimeMagic, CardId.Robber, CardId.Box, CardId.Dice);
        }

        private int[] Recruits()
        {
            if (Duel.Player == 1 && Enemy.GetMonsterCount() > 0)
                return new[] { CardId.Fisherman, CardId.Knight, CardId.Jinzo, CardId.Rocket, CardId.Panther };
            if (!_knightSearch && DefaultCheckWhetherBotCanSearch())
                return new[] { CardId.Knight, CardId.Jinzo, CardId.Rocket, CardId.Fisherman, CardId.Panther };
            return new[] { CardId.Jinzo, CardId.Fisherman, CardId.Rocket, CardId.Knight, CardId.Panther };
        }

        private bool KnightTraps()
        {
            return _returnDark && !Hand(CardId.Rocket) && !Field(CardId.Rocket)
                && ((Hand(CardId.Panther) && !Field(CardId.Panther)) || (Field(CardId.Panther) && Grave(CardId.Sleepy)));
        }

        private bool KnightCanFuseAfterSearch()
        {
            if (!_searched || !Field(CardId.Knight) || !Bot.HasInExtra(CardId.Exceed)) return false;
            if (Bot.Hand.Concat(Bot.GetMonsters()).Any(c => c.CurrentCode == CardId.RedEyes && !c.IsCode(CardId.Knight)))
                return true;
            return CanDeployForLast();
        }

        private bool CanDeployForLast()
        {
            // Deployment can reveal Exceed to summon the named material from the Deck.
            return !_deploymentUsed && Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && FreeMainZones() > 0 && Bot.GetSpellCountWithoutField() < 5 && Bot.HasInDeck(CardId.RedEyes)
                && !ActiveSpellLock() && !DefaultCheckWhetherCardIdIsNegated(CardId.LastTimeMagic)
                && Bot.Hand.Any(c => c.IsCode(CardId.Deployment) && !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool SleepyCanRecruitKnight()
        {
            // Three Sheep and Panther leave the fifth zone for Deployment.
            return !Hand(CardId.Sleepy) && !Hand(CardId.Knight)
                && Bot.HasInExtra(CardId.Queen) && DefaultCheckWhetherBotCanSearch()
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Sleepy)
                && new[] { CardId.Panther, CardId.Knight, CardId.Dice }
                    .All(id => Bot.HasInDeck(id) && !DefaultCheckWhetherCardIdIsNegated(id));
        }

        private bool KnightRevealedLast()
        {
            return Duel.Player == 0 && !_searched && !_rocketUsed && !EnemyBoard() && Field(CardId.Knight)
                && Bot.GetMonsterCount() == 1 && Bot.HasInExtra(CardId.Queen)
                && Bot.Hand.Count(c => c.IsCode(CardId.LastTimeMagic)) == 1
                && !Hand(CardId.RedEyes) && !Hand(CardId.Deployment) && !ActiveSpellLock()
                && !Bot.Hand.Any(c => MentionsDark(c) || c.IsCode(CardId.Box, CardId.Robber, CardId.Dice));
        }

        private int[] KnightSearchOrder()
        {
            if (KnightRevealedLast() && !Hand(CardId.Dark) && !Hand(CardId.Sleepy)
                && new[] { CardId.Dark, CardId.Sleepy, CardId.Panther, CardId.Robber }
                    .All(id => Bot.HasInDeck(id) && !DefaultCheckWhetherCardIdIsNegated(id)))
                return new[] { CardId.Dark, CardId.Sleepy, CardId.Robber, CardId.Box };
            // Once Dark has found Knight, use a real Red-Eyes for Exceed and
            // put Dice in the GY for the next opposing summon.
            if (KnightCanFuseAfterSearch() && !Hand(CardId.LastTimeMagic) && Bot.HasInDeck(CardId.LastTimeMagic))
                return new[] { CardId.LastTimeMagic, CardId.Dice, CardId.Robber, CardId.Box, CardId.Sleepy, CardId.Dark };
            if (KnightTraps())
                return new[] { CardId.Robber, CardId.Box, CardId.LastTimeMagic, CardId.Sleepy, CardId.Dark, CardId.Dice };
            if (Hand(CardId.Dark) && !_searched)
            {
                if (Hand(CardId.Sleepy) || Grave(CardId.Sleepy) || Field(CardId.Panther))
                    return new[] { CardId.Robber, CardId.Box, CardId.LastTimeMagic, CardId.Dice, CardId.Dark };
                return new[] { CardId.Robber, CardId.Sleepy, CardId.Box, CardId.LastTimeMagic, CardId.Dice, CardId.Dark };
            }
            return new[] { CardId.Dark, CardId.Robber, CardId.Box, CardId.Sleepy, CardId.LastTimeMagic, CardId.Dice };
        }

        private bool CanReveal()
        {
            return Bot.Hand.Any(c => MentionsDark(c) || c.IsCode(CardId.Dark, CardId.Box, CardId.Robber,
                CardId.Sleepy, CardId.LastTimeMagic, CardId.Dice));
        }

        private bool RecoverKnightWithPanther()
        {
            // Even a negated hand effect spends Knight's self-summon. Panther
            // can still recruit another copy for its separate field search.
            return _knightHandUsed && !_knightSearch && !_normalUsed && Duel.Player == 0
                && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && FreeMainZones() >= 2 && !Field(CardId.Panther)
                && Bot.Hand.Any(c => c.IsMonster() && !c.IsCode(CardId.Panther))
                && !DefaultCheckWhetherCardIdIsNegated(CardId.Panther)
                && Searchable(CardId.Knight) && !DefaultCheckWhetherCardIdIsNegated(CardId.Knight)
                && Bot.HasInDeck(CardId.Dark, CardId.Sleepy, CardId.LastTimeMagic, CardId.Robber, CardId.Box, CardId.Dice);
        }

        private int[] DiceSearchOrder(IList<ClientCard> cards)
        {
            if (!Hand(CardId.Panther) && RecoverKnightWithPanther()
                && cards.Any(c => c.Controller == 0 && c.IsCode(CardId.Panther)))
            {
                _rolledPanther = true;
                return new[] { CardId.Panther };
            }
            // After a normal summon, Knight can still reveal the spare Last
            // or recovered Sleepy and summon itself. Panther would stay in hand.
            if (_normalUsed && Duel.Player == 0 && !_knightHandUsed && !_knightSearch && !Hand(CardId.Knight)
                && (QueenWithSpareLast() || Field(CardId.Rocket)) && FreeMainZones() > 0 && CanReveal()
                && DefaultCheckWhetherBotCanSearch() && !DefaultCheckWhetherCardIdIsNegated(CardId.Knight)
                && cards.Any(c => c.Controller == 0 && c.IsCode(CardId.Knight)))
                return new[] { CardId.Knight };
            bool canNormalPanther = !_knightHandUsed || (!_normalUsed && !DefaultCheckWhetherCardIdIsNegated(CardId.Panther));
            if (canNormalPanther && QueenWithSpareLast() && CanRollPanther())
                return new[] { CardId.Panther, CardId.Knight, CardId.Rocket, CardId.Fisherman };
            if (canNormalPanther && Field(CardId.Rocket) && !_knightSearch && !Hand(CardId.Panther) && !Field(CardId.Panther))
                return new[] { CardId.Panther, CardId.Knight, CardId.Fisherman, CardId.RedEyes, CardId.Jinzo, CardId.Rocket };
            if (!_knightHandUsed && !_knightSearch && !Hand(CardId.Knight) && CanReveal())
                return new[] { CardId.Knight, CardId.Rocket, CardId.Panther, CardId.Fisherman, CardId.RedEyes, CardId.Jinzo };
            if (Hand(CardId.LastTimeMagic) && Bot.Hand.Concat(Bot.GetMonsters()).Any(MentionsDark)
                && !Hand(CardId.RedEyes) && !Field(CardId.RedEyes) && Bot.HasInExtra(CardId.Exceed))
                return new[] { CardId.RedEyes, CardId.Rocket, CardId.Panther, CardId.Fisherman, CardId.Knight, CardId.Jinzo };
            if (_rocketUsed || Field(CardId.Rocket))
                return new[] { CardId.Fisherman, CardId.Panther, CardId.Knight, CardId.Jinzo, CardId.RedEyes, CardId.Rocket };
            return new[] { CardId.Rocket, CardId.Panther, CardId.Fisherman, CardId.Knight, CardId.Jinzo, CardId.RedEyes };
        }

        protected override IList<ClientCard> SelectRoute(int source, IList<ClientCard> cards,
            int min, int max, int hint, bool cancelable)
        {
            switch (source)
            {
                case CardId.LastTimeMagic:
                    ChainInfo link = Duel.GetCurrentSolvingChainInfo();
                    if (link == null) break;
                    if (hint == HintMsg.AddToHand && link.ActivateLocation == CardLocation.Grave)
                    {
                        int[] order = DiceSearchOrder(cards);
                        if (_knightHandUsed)
                            order = order.OrderBy(id => id == CardId.Knight).ToArray();
                        return Prefer(cards, min, max, order);
                    }
                    if (link.ActivateLocation != CardLocation.Hand && link.ActivateLocation != CardLocation.SpellZone) break;
                    if (hint == HintMsg.SpSummon)
                    {
                        var fusion = Prefer(cards.Where(c => c.Location == CardLocation.Extra).ToList(),
                            min, max, CardId.Exceed, CardId.Queen);
                        if (fusion == null) break;
                        _fusionLink = link;
                        _queenHandKnight = null;
                        _fusionId = fusion[0].Id;
                        return fusion;
                    }
                    if (hint == HintMsg.FusionMaterial) return SelectFusion(cards, min, max);
                    break;
                case CardId.Queen:
                    if (hint == HintMsg.AddToHand) return RecoverQueen(cards, min, max);
                    break;
                case CardId.Sleepy:
                    if (hint == HintMsg.SpSummon) return Prefer(cards, min, max, CardId.Panther);
                    break;
                case CardId.Dice:
                    if (hint == HintMsg.Destroy) return Threat(cards, min, max);
                    break;
                case CardId.Deployment:
                    if (hint == HintMsg.Confirm)
                        return DeployRedEyes() ? Prefer(cards, min, max, CardId.Exceed, CardId.Tomorrow)
                            : Prefer(cards, min, max, CardId.Tomorrow, CardId.Exceed);
                    if (hint == HintMsg.SpSummon)
                        return Prefer(cards.OrderByDescending(c => c.Location == CardLocation.Deck).ToList(),
                            min, max, CardId.Wizard, CardId.RedEyes);
                    break;
                case CardId.Instant:
                    if (hint == HintMsg.SpSummon) return Prefer(cards, min, max, CardId.Tomorrow);
                    break;
                case CardId.Panther:
                    if (hint == HintMsg.Release && _rocketUsed && !_knightSearch && LastAfterRoll()
                        && cards.Any(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone && c.IsCode(CardId.Rocket)))
                        return Prefer(cards.Where(c => c.Location == CardLocation.MonsterZone).ToList(),
                            min, max, CardId.Sheep, CardId.Rocket);
                    if (hint == HintMsg.Release && min == 1 && max == 1 && !cancelable)
                    {
                        ClientCard spare = SparePanther(cards);
                        if (spare != null) return new[] { spare };
                    }
                    if (hint == HintMsg.Release)
                        return Prefer(cards, min, max, CardId.Sheep, CardId.Wizard, CardId.Jinzo, _CardId.AshBlossom,
                            CardId.Fisherman, CardId.Knight, CardId.Rocket, CardId.RedEyes);
                    if (hint == HintMsg.ToGrave) return Prefer(cards, min, max, CardId.Robber, CardId.Box, CardId.Dark);
                    // Clear Phantom before Pain forces Panther and its recruits to attack.
                    if (hint == HintMsg.SpSummon && min == 1 && max == 1 && !cancelable
                        && Duel.GetCurrentSolvingChainInfo() != null && Duel.Player == 0
                        && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase
                        && !_fishermanUsed && !DefaultCheckWhetherCardIdIsNegated(CardId.Fisherman)
                        && Enemy.GetMonsterCount() == 1 && ForcedPhantom() != null)
                    {
                        var fisherman = cards.FirstOrDefault(c => c.Controller == 0 && c.IsCode(CardId.Fisherman)
                            && (c.Location == CardLocation.Hand || c.Location == CardLocation.Deck) && !c.IsDisabled());
                        if (fisherman != null) return new[] { fisherman };
                    }
                    if (hint == HintMsg.SpSummon && KnightAfterFisherman()
                        && cards.Any(c => c.Controller == 0 && c.IsCode(CardId.Knight)))
                        return Prefer(cards, min, max, CardId.Knight);
                    if (hint == HintMsg.SpSummon) return Prefer(cards, min, max, Recruits());
                    break;
                case CardId.Knight:
                    if (hint == HintMsg.Confirm) return Prefer(cards, min, max, CardId.Rocket, CardId.Robber, CardId.Panther,
                        CardId.Dark, CardId.Fisherman, CardId.Box, CardId.Knight, CardId.Jinzo, CardId.Sleepy, CardId.LastTimeMagic, CardId.Dice);
                    if (hint == HintMsg.AddToHand)
                    {
                        // SelectSubGroup can ask one card at a time. Take a second distinct name.
                        var picks = KnightSearchOrder().Select(id => cards.FirstOrDefault(c => c.Controller == 0 && c.IsCode(id)))
                            .Where(c => c != null).Take(Math.Min(max, 2)).ToList();
                        if (picks.Count > 0 && picks.Count >= min) return picks;
                    }
                    if (hint == HintMsg.Discard)
                    {
                        if (KnightRevealedLast() && Hand(CardId.Dark) && Hand(CardId.Sleepy)
                            && cards.Any(c => c.IsCode(CardId.LastTimeMagic)))
                            return Prefer(cards, min, max, CardId.LastTimeMagic);
                        if (KnightCanFuseAfterSearch() && Hand(CardId.LastTimeMagic) && Hand(CardId.Dice))
                            return Prefer(cards, min, max, CardId.Dice);
                        if (KnightTraps() && Hand(CardId.Panther) && Hand(CardId.Robber) && Hand(CardId.Box))
                            return Prefer(cards, min, max, CardId.Panther);
                        var duplicate = cards.FirstOrDefault(c => c.Controller == 0 && Bot.Hand.Count(h => h.IsCode(c.Id)) > 1);
                        return Prefer(cards, min, max, CardId.Robber, duplicate == null ? CardId.Jinzo : duplicate.Id,
                            CardId.Jinzo, CardId.Box, CardId.Instant, CardId.Wizard, CardId.Fisherman, CardId.Panther, CardId.Rocket);
                    }
                    break;
                case CardId.Dark:
                    if (hint == HintMsg.AddToHand)
                    {
                        // The core can skip SELECT_OPTION when only search is legal.
                        _searched = _returnDark = true;
                        if (KnightSleepyLine() && Hand(CardId.Sleepy) && !Field(CardId.Panther) && !Hand(CardId.Panther)
                            && cards.Any(c => c.IsCode(CardId.Panther)))
                            return Prefer(cards, min, max, CardId.Panther);
                        if (RocketForKnight() && FreeMainZones() == 3 && !Hand(CardId.Sleepy)
                            && cards.Any(c => c.IsCode(CardId.Sleepy)))
                            return Prefer(cards, min, max, CardId.Sleepy);
                        if (QueenAfterRoll())
                            return Prefer(cards, min, max, CardId.Fisherman, CardId.Rocket, CardId.Box);
                        // The hand summon failed. Recruit Knight through Sleepy to
                        // find Last, or take Last directly for the Joey in hand.
                        if (_knightHandUsed && !_knightSearch && Bot.GetMonsterCount() == 0 && Enemy.GetMonsterCount() > 0
                            && Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2))
                        {
                            if (Bot.Hand.Any(MentionsDark) && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic)
                                && Bot.HasInExtra(CardId.Exceed) && CanDeployForLast()
                                && cards.Any(c => c.IsCode(CardId.LastTimeMagic)))
                            {
                                if (SleepyCanRecruitKnight() && cards.Any(c => c.IsCode(CardId.Sleepy)))
                                    return Prefer(cards, min, max, CardId.Sleepy);
                                return Prefer(cards, min, max, CardId.LastTimeMagic);
                            }
                            if (!_rocketUsed && !Hand(CardId.Rocket) && cards.Any(c => c.IsCode(CardId.Rocket))
                                && !DefaultCheckWhetherCardIdIsNegated(CardId.Rocket)
                                && !DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck)
                                && Bot.HasInDeck(CardId.Dark, CardId.Sleepy, CardId.LastTimeMagic, CardId.Robber, CardId.Box, CardId.Dice))
                                return Prefer(cards, min, max, CardId.Rocket);
                        }
                        // Panther may already have released one Sheep in response
                        // to a threat above Dark. Two still suffice for Queen.
                        bool recruited = Field(CardId.Panther) && Grave(CardId.Sleepy) && SheepCount() == 2
                            && DisabledKnightNeedsLast()
                            && Duel.CurrentChainInfo.Any(c => c.ActivatePlayer == 0 && c.IsActivateCode(CardId.Panther));
                        if ((PantherSheepBoard() || recruited || FuseInsteadOfRocket()) && !Hand(CardId.LastTimeMagic)
                            && cards.Any(c => c.IsCode(CardId.LastTimeMagic)))
                            return Prefer(cards, min, max, CardId.LastTimeMagic);
                        // After an interrupted Knight, Queen can return the Dark
                        // sent for Rocket and Rocket itself. Keep that normal
                        // summon and set up Exceed on the opposing Battle Phase.
                        if (_rocketUsed && Hand(CardId.Rocket) && Field(CardId.Queen))
                        {
                            if (Bot.HasInExtra(CardId.Exceed) && !Bot.HasInHandOrInSpellZone(CardId.LastTimeMagic))
                                return Prefer(cards, min, max, CardId.LastTimeMagic, CardId.Fisherman, CardId.Sleepy, CardId.Box);
                            return Prefer(cards, min, max, CardId.Fisherman, CardId.Sleepy, CardId.Box, CardId.Dice);
                        }
                        if (Field(CardId.Sheep) && !_knightSearch && !Field(CardId.Panther) && !Hand(CardId.Panther))
                            return Prefer(cards, min, max, CardId.Panther, CardId.Rocket, CardId.Fisherman);
                        if (Field(CardId.Rocket) && !Field(CardId.Panther) && !Hand(CardId.Panther))
                            return Prefer(cards, min, max, CardId.Panther, CardId.Fisherman, CardId.Knight);
                        if (Field(CardId.Rocket)) return Prefer(cards, min, max, CardId.Fisherman, CardId.Box, CardId.Jinzo);
                        if (Hand(CardId.Knight) && !Hand(CardId.Rocket)) return Prefer(cards, min, max, CardId.Rocket, CardId.Panther, CardId.Fisherman);
                        if (!Hand(CardId.Knight) && !_knightSearch && CanReveal())
                            return Prefer(cards, min, max, CardId.Knight, CardId.Rocket, CardId.Panther, CardId.Fisherman);
                        return Prefer(cards, min, max, CardId.Rocket, CardId.Panther, CardId.Fisherman, CardId.Box, CardId.Robber, CardId.Knight);
                    }
                    break;
                case CardId.Rocket:
                    if (hint == HintMsg.ToGrave)
                    {
                        if (_robberSetUsed && !Grave(CardId.Dice) && cards.Any(c => c.IsCode(CardId.Dice)))
                            return Prefer(cards, min, max, CardId.Dice);
                        if (!Grave(CardId.Robber) && !Grave(CardId.Box) && !Grave(CardId.Dark))
                        {
                            if (_knightSearch && Field(CardId.Knight) && !_searched && !Hand(CardId.Dark))
                                return Prefer(cards, min, max, CardId.Dark, CardId.LastTimeMagic, CardId.Robber);
                            if (!Hand(CardId.Knight) && !Field(CardId.Knight) && !Hand(CardId.Dark) &&
                                !Hand(CardId.Panther) && DefaultCheckWhetherBotCanSearch())
                                return Prefer(cards, min, max, CardId.LastTimeMagic, CardId.Robber, CardId.Box);
                        }
                        if (Grave(CardId.Robber) && (Hand(CardId.Box) || Field(CardId.Box))) return Prefer(cards, min, max, CardId.Dark, CardId.Box, CardId.Robber);
                        return Grave(CardId.Robber) ? Prefer(cards, min, max, CardId.Box, CardId.Dark, CardId.Robber)
                            : Prefer(cards, min, max, CardId.Robber, CardId.Box, CardId.Dark);
                    }
                    if (hint == HintMsg.Faceup)
                    {
                        // Rocket can lose ATK even though it resists destruction.
                        var reducible = cards.Where(c => c != null && c.Controller == 1
                            && c.Location == CardLocation.MonsterZone && c.IsFaceup() && c.Attack > 0
                            && (c.IsDisabled() || !c.IsCode(CardId.Exceed))).ToList();
                        var threat = Threat(reducible, min, max);
                        if (!cancelable && min == 1 && max == 1 && threat != null)
                            return RocketBattleTarget(reducible, threat[0]) ?? threat;
                        return threat ?? Threat(cards, min, max);
                    }
                    if (hint == HintMsg.AddToHand) return Prefer(cards, min, max, CardId.Fisherman, CardId.Panther, CardId.Rocket);
                    break;
                case CardId.Fisherman:
                    if (hint == HintMsg.Destroy)
                    {
                        var vulnerable = cards.Where(PotentialDestructionTarget).ToList();
                        return Threat(vulnerable, min, max) ?? Threat(cards, min, max);
                    }
                    break;
                case CardId.Robber:
                    if (hint == HintMsg.ToGrave)
                    {
                        if (RobberCanReviveKnight())
                        {
                            var deck = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Deck).ToList();
                            if (Grave(CardId.Knight) && deck.Any(c => c.IsCode(CardId.Dice))
                                && !DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.Deck)
                                && Bot.GetCardCountInDeck(new[] { CardId.Dark, CardId.Sleepy, CardId.LastTimeMagic,
                                    CardId.Robber, CardId.Box, CardId.Dice }) > 1)
                                return Prefer(deck, min, max, CardId.Dice);
                            if (deck.Any(c => c.IsCode(CardId.Knight))
                                && !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck))
                                return Prefer(deck, min, max, CardId.Knight);
                        }
                        return Prefer(cards, min, max, Recruits());
                    }
                    if (hint == HintMsg.Set)
                    {
                        if (KnightSleepyLine() && cards.Any(c => c.Controller == 0 && c.IsCode(CardId.LastTimeMagic)))
                            return Prefer(cards, min, max, CardId.LastTimeMagic);
                        var own = _returnDark && !CanSetDark() ? Prefer(cards, min, max, CardId.Box, CardId.Sleepy, CardId.LastTimeMagic)
                            : Prefer(cards, min, max, CardId.Dark, CardId.Box, CardId.Sleepy, CardId.LastTimeMagic);
                        if (own != null) return own;
                        return Threat(cards.Where(RecoverableBackrow).ToList(), min, max)
                            ?? Threat(cards.Where(OpposingImpulse).ToList(), min, max)
                            ?? Threat(cards.Where(OpposingWaboku).ToList(), min, max);
                    }
                    if (hint == HintMsg.SpSummon)
                    {
                        if (RobberCanReviveKnight()
                            && cards.Any(c => c.Controller == 0 && c.Location == CardLocation.Grave && c.IsCode(CardId.Knight)))
                            return Prefer(cards, min, max, CardId.Knight);
                        var pick = Prefer(cards, min, max, Recruits());
                        if (pick != null) return pick;
                        if (min == 1 && max >= 1 && cards.Count > 0)
                            return cards.OrderByDescending(c => c.Data == null ? 0 : c.Data.Attack).Take(1).ToList();
                    }
                    break;
                case CardId.Exceed:
                    if (hint == HintMsg.SpSummon && Duel.Player == 0 && Observe().TryWizard(true) && Grave(CardId.Wizard))
                        return Prefer(cards, min, max, CardId.Wizard, CardId.Jinzo, CardId.Fisherman);
                    // The spent Knight can still contact Queen with Rocket. Hold
                    // Fisherman and Jinzo until the opponent gives them a target.
                    if (hint == HintMsg.SpSummon && _knightSearch && !EnemyBoard() && Duel.Player == 0
                        && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                        && cards.Any(c => c.Controller == 0 && c.Location == CardLocation.Hand && c.IsCode(CardId.Fisherman, CardId.Jinzo))
                        && cards.Any(c => c.Controller == 0 && c.Location == CardLocation.Grave && c.IsCode(CardId.Knight)))
                        return Prefer(cards.Where(c => c.Location == CardLocation.Grave).ToList(), min, max, Recruits());
                    if (hint == HintMsg.SpSummon)
                    {
                        var choice = Prefer(cards, min, max, Recruits().Concat(new[] { CardId.RedEyes, CardId.Tomorrow, CardId.Wizard }).ToArray());
                        if (min == 1 && max == 1 && !cancelable && choice != null && choice.Count == 1
                            && choice[0].IsCode(CardId.Rocket) && choice[0].Location == CardLocation.Hand)
                        {
                            var spent = ReviveKnightBeforeRocket(cards);
                            if (spent != null) return new[] { spent };
                        }
                        // An offered graveyard copy gives the same removal while
                        // leaving Fisherman's hand response available.
                        if (choice != null && choice.Count == 1 && choice[0].Location == CardLocation.Hand
                            && choice[0].IsCode(CardId.Fisherman))
                            return Prefer(cards.Where(c => c.Location == CardLocation.Grave).ToList(), min, max, CardId.Fisherman) ?? choice;
                        return choice;
                    }
                    break;
                case CardId.Box:
                    if (hint == HintMsg.SpSummon && min == 1 && max == 1 && !cancelable
                        && Duel.GetCurrentSolvingChainInfo() != null && !Duel.IsCurrentSolvingChainNegated()
                        && Enemy.GetMonsterCount() > 0 && KnightAfterFisherman())
                    {
                        var knight = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Deck
                            && c.IsCode(CardId.Knight));
                        if (knight != null) return new[] { knight };
                    }
                    if (hint == HintMsg.SpSummon) return Prefer(cards, min, max, Recruits());
                    break;
            }
            return null;
        }
    }
}
