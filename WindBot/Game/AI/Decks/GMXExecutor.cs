using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI.Decks
{
    [Deck("GMX", "AI_GMX")]
    public class GMXExecutor : RouteExecutor
    {
        public static class CardId
        {
            // Monsters
            public const int Selande = 20049870; // GMX Researcher Selande
            public const int AshBlossomJoyousSpring = 14558127; // Ash Blossom & Joyous Spring
            public const int EffectVeiler = 97268402; // Effect Veiler
            public const int Daneen = 29927283; // Returned Dino Daneen
            public const int Squad = 39706423; // GMX Suppression Squad
            public const int Partner = 2618725; // GMX Partner Selandea
            public const int Chairman = 56034579; // GMX Chairman Kimridge
            public const int Misc = 38572779; // Miscellaneousaurus
            public const int Raptor = 44335251; // Souleating Oviraptor

            // Spell Cards
            public const int CalledByTheGrave = 24224830; // Called by the Grave
            public const int Applied = 18795635; // GMX Applied Experiment #55
            public const int Report = 38984832; // GMX 55th Experiment Report
            public const int Dig = 47325505; // Fossil Dig
            public const int HarpiesFeatherDuster = 18144506; // Harpie's Feather Duster
            public const int Raigeki = 12580477; // Raigeki

            // Trap Cards
            public const int InfiniteImpermanence = 10045474; // Infinite Impermanence

            // Extra Deck
            public const int Evolved = 1595137; // Evolved Daneen
            public const int Allos = 56311997; // GMX - ALLOS
            public const int Velox = 82706696; // GMX - VELOX
            public const int Comprex = 75191028; // GMX - COMPREX
            public const int Sheep = 50277355; // Cross-Sheep
            public const int Princess = 2772337; // Promethean Princess, Bestower of Flames
            public const int Wolf = 87871125; // Salamangreat Sunlight Wolf
            public const int Dolkka = 42752141; // Evolzar Dolkka
            public const int Masquerena = 65741786; // I:P Masquerena
            public const int LittleKnight = 29301450; // S:P Little Knight

            // Other card references
            public const int PrayersOfTheVoicelessVoice = 52472775; // Prayers of the Voiceless Voice
            public const int DynaMondo = 73898890; // Dyna Mondo
            public const int Qixing = 47710198; // Swordsoul Sinister Sovereign - Qixing Longyuan
            public const int Chengying = 96633955; // Swordsoul Supreme Sovereign - Chengying
            public const int Chixiao = 69248256; // Swordsoul Grandmaster - Chixiao
            public const int Baronne = 84815190; // Baronne de Fleur
            public const int BystialDruiswurm = 6637331; // Bystial Druiswurm
            public const int Fullmetal = 80870883; // Red-Eyes Black Fullmetal Dragon
            public const int MaxMetalmorph = 89812483; // Max Metalmorph
            public const int HeavenlySpheres = 24361622; // Hieratic Seal of the Heavenly Spheres
            public const int HopeHarbinger = 63767246; // Number 38: Hope Harbinger Dragon Titanic Galaxy
        }

        private enum TargetPrompt { None, Squad, Allos, Destroy, Banish, Protect, Opponent, PrincessAlly, PrincessEnemy, Chairman }
        private TargetPrompt pendingTarget;
        private ClientCard pendingMasquerena;
        private int pendingSheepZones;
        private ClientCard fourDinoComprex;
        private bool fullmetalSpent;
        private bool allosBattleUsed;
        private bool chixiaoSpent;
        private bool normalSpent;
        private bool daneenFieldUsed;
        private bool daneenSearchUsed;
        private bool daneenFusionUsed;
        private bool daneenBoostUsed;
        private bool raptorSearchUsed;
        private bool squadConversionUsed;
        private bool chairmanRecycleUsed;
        private bool appliedActivated;
        private bool reportActivated;
        private bool partnerActivated;
        private bool selandeSearchUsed;
        private bool veloxUsed;
        private bool miscBanishUsed;
        private bool savedNormalWithMisc;
        private bool recoveredWithDaneen;
        private bool directAttackBlocked;
        private ClientCard usedComprex;
        private ClientCard allosWithoutAttack;
        private readonly HashSet<ClientCard> spentSpellNegates = new HashSet<ClientCard>();
        private ClientCard squadForComprex;
        private ClientCard miscForRaptor;
        private ClientCard finishingReport;
        private ChainInfo fusionLink;
        private bool finishWithSecondAllos;
        private int fusionId;
        private readonly List<ClientCard> selectedMaterials = new List<ClientCard>();

        public GMXExecutor(GameAI ai, Duel duel)
            : base(ai, duel)
        {
            AddExecutor(ExecutorType.Activate, CardId.Dolkka, () => Ready() && Respond());
            AddExecutor(ExecutorType.Activate, CardId.CalledByTheGrave, CalledOnPublicCost);
            AddExecutor(ExecutorType.Activate, CardId.LittleKnight, LittleKnightEffect);
            // VELOX may excavate a second Link Material for I:P.
            AddExecutor(ExecutorType.Activate, CardId.Velox, VeloxEffect);
            AddExecutor(ExecutorType.Repos, CardId.Allos, DefendBeforeReport);
            AddExecutor(ExecutorType.Activate, CardId.Report, ReportBeforeLink);
            AddExecutor(ExecutorType.Activate, CardId.Masquerena, MasquerenaEffect);
            AddExecutor(ExecutorType.Activate, CardId.Chairman, ChairmanBeforeSelande);
            AddExecutor(ExecutorType.Activate, CardId.Partner, BringBackFourthDinosaur);
            AddExecutor(ExecutorType.Activate, CardId.InfiniteImpermanence, ImpermBeforeBattle);
            AddExecutor(ExecutorType.GoToBattlePhase, () => PreserveAttackers(false));
            // Keep the Normal Summon for after COMPREX clears the board.
            AddExecutor(ExecutorType.Activate, CardId.Daneen, () => IdleMain() && !daneenFusionUsed &&
                Card.Location == CardLocation.MonsterZone && ActivateDescription == Util.GetStringId(CardId.Daneen, 1) &&
                Ready() && CanFuseBeforeGraveReport());
            AddExecutor(ExecutorType.Activate, CardId.Report, () => IdleMain() && Card.Location == CardLocation.Grave &&
                ActivateDescription == Util.GetStringId(CardId.Report, 1) && Ready() && LiveComprexClear() &&
                CanSweepWithGraveReport());
            AddExecutor(ExecutorType.Activate, CardId.Report, ReportForProtection);
            AddExecutor(ExecutorType.Activate, CardId.Report, ReportForSecondAllos);
            AddExecutor(ExecutorType.Summon, CardId.Chairman, () => reportActivated && ChairmanFinishes(Card, 0));
            AddExecutor(ExecutorType.Activate, CardId.HarpiesFeatherDuster, DusterBeforeStarter);
            AddExecutor(ExecutorType.Activate, CardId.Selande, SelandeEffect);
            // Chain Evolved or Partner to Sheep so the revival resolves first.
            AddExecutor(ExecutorType.Activate, CardId.Sheep, Ready);
            AddExecutor(ExecutorType.Activate, CardId.Evolved, () => Ready() &&
                (ActivateDescription != Util.GetStringId(CardId.Evolved, 0) || DefaultCheckWhetherBotCanSearch()));
            // Resolve the wipe before reviving Evolved from the same excavation.
            AddExecutor(ExecutorType.Activate, CardId.Comprex, () => Ready() && CanClearWithComprex(Card));
            AddExecutor(ExecutorType.Activate, CardId.Wolf, WolfEffect);
            AddExecutor(ExecutorType.Activate, CardId.Princess, PrincessEffect);
            AddExecutor(ExecutorType.Summon, CardId.Selande, () => !normalSpent &&
                Bot.GetMonsterCount() == 3 && Bot.HasInDeck(CardId.Daneen) && FuseAgainstFullmetal() &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Selande));
            AddExecutor(ExecutorType.Activate, CardId.Daneen, () => IdleMain() &&
                Card.Location == CardLocation.MonsterZone && ActivateDescription == Util.GetStringId(CardId.Daneen, 1) &&
                Ready() && FuseAgainstFullmetal());
            AddExecutor(ExecutorType.Summon, CardId.Selande);
            AddExecutor(ExecutorType.Summon, CardId.Daneen, () => Ready() && CanPrepareComprex(false));
            AddExecutor(ExecutorType.Activate, CardId.Daneen, FuseBeforeSquad);
            AddExecutor(ExecutorType.Activate, CardId.Daneen, () => Card.Location == CardLocation.MonsterZone &&
                ActivateDescription == Util.GetStringId(CardId.Daneen, 1) && IdleMain() && Hand(CardId.Squad) &&
                Ready() && CanSearchForSweep());
            AddExecutor(ExecutorType.Activate, CardId.Report, () => Card.Location == CardLocation.Hand &&
                IdleMain() && CanUseSweepSpell() && !DefaultSpellWillBeNegated(Card) && CanFuseForSweep());
            AddExecutor(ExecutorType.Summon, CardId.Squad, NormalSquadUnderMaxxC);
            AddExecutor(ExecutorType.Activate, CardId.Squad, SquadEffect);
            AddExecutor(ExecutorType.SpSummon, CardId.LittleKnight, KnightUnderDroll);
            AddExecutor(ExecutorType.Summon, CardId.Raptor, () => RecruitedBeforeNormal() && Hand(CardId.Partner));
            AddExecutor(ExecutorType.Activate, CardId.Daneen, () => Ready() && !SaveDaneenBoost() &&
                (ActivateDescription != Util.GetStringId(CardId.Daneen, 0) || DefaultCheckWhetherBotCanSearch()));
            AddExecutor(ExecutorType.Activate, CardId.Dig, DigEffect);
            AddExecutor(ExecutorType.Activate, CardId.Misc, SpareMiscBeforeNormal);
            AddExecutor(ExecutorType.Summon, CardId.Daneen, () => savedNormalWithMisc && miscBanishUsed &&
                !normalSpent && !daneenFieldUsed && !daneenFusionUsed && Bot.GetMonsterCount() == 0 &&
                Hand(CardId.Raptor) && Bot.HasInExtra(CardId.Evolved) && Ready());
            AddExecutor(ExecutorType.Summon, CardId.Raptor);
            AddExecutor(ExecutorType.Activate, CardId.Raptor, () => Ready() && (AI.SelectingEffectYn
                || ActivateDescription == Util.GetStringId(CardId.Raptor, 0)));
            AddExecutor(ExecutorType.Activate, CardId.Chairman, ChairmanEffect);
            AddExecutor(ExecutorType.SpSummon, CardId.Sheep, MakeSheep);
            // Oviraptor has already used the Normal Summon. Recover Daneen for
            // Sheep before using Applied, leaving Partner for Princess.
            AddExecutor(ExecutorType.Activate, CardId.Partner, () => Card.Location == CardLocation.Hand &&
                Ready() && Field(CardId.Evolved) && !Field(CardId.Selande) && Grave(CardId.Daneen) &&
                HaveBackrow(CardId.Applied) && !appliedActivated && CanExcavate() && Bot.HasInExtra(CardId.Sheep));
            AddExecutor(ExecutorType.Activate, CardId.Report, () => Card.Location != CardLocation.Grave &&
                Ready() && IdleMain() && CanPrepareComprex(true));
            AddExecutor(ExecutorType.Activate, CardId.Misc, MiscBeforeApplied);
            AddExecutor(ExecutorType.SpSummon, CardId.Dolkka, DolkkaBeforeApplied);
            AddExecutor(ExecutorType.Activate, CardId.Applied, AppliedEffect);
            AddExecutor(ExecutorType.SpSummon, CardId.Princess, MakePrincess);
            AddExecutor(ExecutorType.SpSummon, CardId.Wolf, () => LinkPair(CardId.Princess, CardId.Partner)
                || LinkPair(CardId.Princess, CardId.Selande));
            AddExecutor(ExecutorType.Activate, CardId.Misc, MiscEffect);
            AddExecutor(ExecutorType.Activate, CardId.Partner, PartnerEffect);
            AddExecutor(ExecutorType.Activate, CardId.Allos, AllosEffect);
            AddExecutor(ExecutorType.SpSummon, CardId.Dolkka, MakeDolkka);
            AddExecutor(ExecutorType.SpSummon, CardId.Masquerena, MakeMasquerena);
            AddExecutor(ExecutorType.Activate, CardId.Report, ReportEffect);
            // A Normal Summoned Daneen cannot search. Only commit it if its
            // ignition effect can fuse with a second body, otherwise keep it
            // in hand as Report's Dinosaur on the opponent's turn.
            AddExecutor(ExecutorType.Summon, CardId.Daneen, () => Ready() &&
                Bot.Hand.Concat(Bot.GetFaceupMonsters()).Any(c => c != Card &&
                    c.IsCode(CardId.Daneen, CardId.Misc, CardId.Raptor, CardId.Squad, CardId.Chairman, CardId.Partner)));
            AddExecutor(ExecutorType.Summon, CardId.Squad);
            AddExecutor(ExecutorType.SpSummon, CardId.LittleKnight, MakeLittleKnight);
            AddExecutor(ExecutorType.Summon, CardId.Misc, NormalMiscForDolkka);
            FinishRoutes();
            AddExecutor(ExecutorType.MonsterSet, CardId.Chairman, SetSpareChairman);
        }

        private bool CalledOnPublicCost()
        {
            // The shared handler already covers common hand traps.
            if (Duel.SolvingChainIndex != 0 || !Respond() || !Ready() ||
                !UniqueFaceupSpell() || DefaultCheckWhetherSpellActivateWillBeNegated(Card) ||
                Duel.CurrentChainInfo.Count == 0 || Duel.NegatedChainIndexList.Contains(Duel.CurrentChainInfo.Count))
                return false;
            var link = Duel.CurrentChainInfo.Last();
            var source = link.RelatedCard;
            if (link.ActivatePlayer != 1 || link.ActivateController != 1 ||
                source == null || source.Controller != 1 || source.Owner == 0 || source.Location != CardLocation.Grave ||
                source.LastLocation != link.ActivateLocation || !Enemy.Graveyard.Contains(source) ||
                ((CardType)link.ActivateType & CardType.Monster) == 0 || !source.IsMonster() || link.ActivateOriginalCodeRule <= 0 ||
                source.OriginalCodeRule != link.ActivateOriginalCodeRule || DefaultCheckWhetherCardIsNegated(source))
                return false;
            ClientCard target;
            if (Duel.Player == 0)
            {
                // Dyna Mondo Tributes itself. Removing its exact Ritual
                // target stops both the revival and the add-to-hand option.
                if (Card.Location != CardLocation.Hand || link.ActivateLocation != CardLocation.MonsterZone ||
                    !link.IsActivateCode(CardId.DynaMondo) || link.ActivateDescription != Util.GetStringId(CardId.DynaMondo, 1) ||
                    link.Targets.Count != 1) return false;
                target = link.Targets[0];
                if (target == null || target.Controller != 1 || target.Owner == 0 || target.Location != CardLocation.Grave ||
                    !Enemy.Graveyard.Contains(target) || !target.IsMonster() || !target.HasType(CardType.Ritual) ||
                    Duel.CurrentChainInfo.Any(other => other.ActivatePlayer == 0 && other.Targets.Contains(target)))
                    return false;
            }
            else
            {
                // A discarded starter can also have a Graveyard effect.
                if (Card.Location != CardLocation.SpellZone || link.ActivateLocation != CardLocation.Hand ||
                    Util.IsChainTarget(source)) return false;
                target = source;
            }
            // Called also disables our own copies through the next turn.
            int code = target.OriginalCodeRule;
            if (code <= 0 || target.IsShouldNotBeTarget() || target.IsShouldNotBeSpellTrapTarget() ||
                Bot.HasInDeckByOriginalCodeRule(code) ||
                Bot.Hand.Concat(Bot.GetMonsters()).Concat(Bot.Graveyard).Any(c => c.OriginalCodeRule == code))
                return false;
            AI.SelectCard(target);
            return true;
        }

        private static bool ShieldedFullmetal(ClientCard monster)
        {
            return EquippedFullmetal(monster, true);
        }

        private static bool EquippedFullmetal(ClientCard monster, bool requireActive)
        {
            return monster.IsCode(CardId.Fullmetal) && monster.IsAttack() && monster.Attack < 4100 &&
                monster.EquipCards.Any(equip => equip.IsCode(CardId.MaxMetalmorph) &&
                    equip.Location == CardLocation.SpellZone && equip.IsFaceup() &&
                    (!requireActive || !equip.IsDisabled()) && equip.EquipTarget == monster);
        }

        private bool SetSpareChairman()
        {
            // With Applied spent and Partner back in hand, the fallen Chairman
            // can still be revived. Set the spare to block without exposing burn.
            return IdleMain() && Duel.Phase == DuelPhase.Main1 && !normalSpent &&
                appliedActivated && partnerActivated && !fullmetalSpent && Bot.GetMonsterCount() == 0 &&
                Card.Location == CardLocation.Hand && Hand(CardId.Partner) && !Bot.Hand.Any(IsDinosaur) &&
                Grave(CardId.Applied) && Grave(CardId.Chairman) &&
                Bot.GetSpells().Any(c => c.IsCode(CardId.Report) && c.IsFacedown()) &&
                Enemy.GetFaceupMonsters().Any(c => ShieldedFullmetal(c) && !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool ChairmanBeforeSelande()
        {
            // Search before committing a monster to Fullmetal's negate and
            // burn. Keep the original Applied and the normal summon available.
            var menu = Duel.MainPhase;
            if (Duel.Turn != 2 || !IdleMain() || Duel.Phase != DuelPhase.Main1 || menu == null ||
                !menu.CanBattlePhase || fullmetalSpent || normalSpent || appliedActivated || partnerActivated ||
                Card.Location != CardLocation.Hand || ActivateDescription != Util.GetStringId(CardId.Chairman, 0) ||
                Bot.GetMonsterCount() != 0 || Bot.GetSpellCount() != 0 || Enemy.GetMonsterCount() != 2 ||
                !Hand(CardId.Raptor) || !Hand(CardId.Partner) || !Ready() || !DefaultCheckWhetherBotCanSearch() ||
                Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) ||
                !Bot.HasInDeck(CardId.Applied) || !Bot.HasInDeck(CardId.Daneen) || !Bot.HasInDeck(CardId.Squad) ||
                !Bot.HasInExtra(CardId.Comprex) || !Bot.HasInExtra(CardId.Allos) || DefaultSpellMustSetFirst() ||
                !menu.SummonableCards.Any(c => c.IsCode(CardId.Selande) && !DefaultCheckWhetherCardIsNegated(c)) ||
                !menu.ActivableCards.Any(c => c.IsCode(CardId.Partner) && c.Location == CardLocation.Hand) ||
                !menu.ActivableCards.Any(c => c.IsCode(CardId.Applied) && c.Location == CardLocation.Hand &&
                    !DefaultSpellWillBeNegated(c) && CanAttemptApplied(c))) return false;
            var monsters = Enemy.GetFaceupMonsters();
            return monsters.Any(c => c.IsCode(CardId.HeavenlySpheres) && c.Sequence >= 5 &&
                    !DefaultCheckWhetherCardIsNegated(c)) &&
                monsters.Any(c => ShieldedFullmetal(c) && !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool FinishWithComprex()
        {
            if (fourDinoComprex == null || !IdleMain() || Duel.MainPhase == null ||
                !Duel.MainPhase.CanBattlePhase || !BothDragonsProtected() || Bot.GetMonsterCount() != 3 ||
                DefaultCheckWhetherCardIsNegated(fourDinoComprex)) return false;
            var attackers = Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked &&
                c != allosWithoutAttack).ToList();
            var dragons = Enemy.GetFaceupMonsters();
            return attackers.Contains(fourDinoComprex) && attackers.Any(c => c.IsCode(CardId.Allos)) &&
                attackers.Any(c => c.IsCode(CardId.Partner)) &&
                dragons.All(c => c.Attack < fourDinoComprex.Attack) &&
                attackers.Sum(c => c.Attack) + 2 * fourDinoComprex.Attack - dragons.Sum(c => c.Attack) >= Enemy.LifePoints;
        }

        private bool BothDragonsProtected(bool allowDruiswurm = false)
        {
            return Duel.Turn == 2 && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && fullmetalSpent &&
                !directAttackBlocked && Enemy.GetFaceupMonsters().Count(ShieldedFullmetal) == 2 &&
                (Enemy.GetMonsterCount() == 2 || allowDruiswurm && Enemy.GetMonsterCount() == 3 &&
                    Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.BystialDruiswurm) &&
                        c.IsSpecialSummoned && c.LastLocation == CardLocation.Hand && c.IsAttack() && c.Attack < 4100));
        }

        private bool CanExtendComprex()
        {
            // Wait for a public level 4 Dinosaur to revive. Conversion
            // makes it both the GMX material and one of the four Dinosaurs.
            return BothDragonsProtected() && normalSpent && !daneenFusionUsed && !appliedActivated && squadConversionUsed &&
                Hand(CardId.Raptor) && (Grave(CardId.Raptor) || Grave(CardId.Misc)) && Hand(CardId.Applied) &&
                !Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true) &&
                !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone) &&
                Bot.HasInExtra(CardId.Allos) && !DefaultCheckWhetherCardIdIsNegated(CardId.Comprex) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Squad) && IsDinosaur(c)) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Daneen) && IsDinosaur(c) &&
                    !DefaultCheckWhetherCardIsNegated(c)) && CanPrepareComprex(false);
        }

        private bool BringBackFourthDinosaur()
        {
            var menu = Duel.MainPhase;
            return IdleMain() && menu != null && menu.CanBattlePhase && !partnerActivated &&
                Card.Location == CardLocation.Hand && ActivateDescription == Util.GetStringId(CardId.Partner, 0) &&
                Bot.GetMonsterCount() == 2 && menu.ActivableCards.Any(c => c.IsCode(CardId.Daneen) &&
                    c.Location == CardLocation.MonsterZone) &&
                menu.ActivableCards.Any(c => c.IsCode(CardId.Applied) && c.Location == CardLocation.Hand &&
                    !DefaultSpellWillBeNegated(c) && CanAttemptApplied(c)) &&
                CanExtendComprex() && PartnerEffect();
        }

        private bool ImpermBeforeBattle()
        {
            // A blocker that Tributes itself on attack announcement will no
            // longer be a legal target then. Act before declaring the attack.
            if (!Ready() || Card.Location != CardLocation.SpellZone || Duel.CurrentChain.Count != 0 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || Enemy.GetMonsterCount() != 1 ||
                !Field(CardId.Allos) || !Field(CardId.Velox) || DefaultCheckWhetherSpellActivateWillBeNegated(Card) ||
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Dolkka) && c.HasXyzMaterial() &&
                    !DefaultCheckWhetherCardIsNegated(c))) return false;
            var target = Enemy.GetFaceupMonsters().FirstOrDefault();
            if (target == null || !target.HasType(CardType.Effect) || DefaultCheckWhetherCardIsNegated(target) ||
                target.IsShouldNotBeTarget() || target.IsShouldNotBeSpellTrapTarget() || !PreserveAttackers(true)) return false;
            AI.SelectCard(target);
            return true;
        }

        private bool KeepPartnerForMax()
        {
            // If Seal returned Selande, use it for ALLOS. Partner can then
            // revive it to disable Max even if hand order changed.
            return fullmetalSpent && !partnerActivated && !allosBattleUsed && Hand(CardId.Partner) &&
                Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase != null &&
                Duel.MainPhase.CanBattlePhase && Bot.GetMonsterCount() == 1 && Field(CardId.Daneen) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Partner) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Selande) &&
                !Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true) &&
                !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) &&
                Enemy.GetFaceupMonsters().Count(c => c.Attack == 3800 && ShieldedFullmetal(c)) == 2;
        }

        private bool CanBreakFullmetal(ClientCard allos)
        {
            return Duel.Player == 0 && partnerActivated && fullmetalSpent && !allosBattleUsed &&
                allos.IsCode(CardId.Allos) && allos.IsFaceup() && allos.IsAttack() && !allos.Attacked &&
                allos != allosWithoutAttack && !DefaultCheckWhetherCardIsNegated(allos) &&
                !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) &&
                !Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.Baronne) &&
                    !spentSpellNegates.Contains(c) && !DefaultCheckWhetherCardIsNegated(c));
        }

        private ClientCard MaxForAllos(IEnumerable<ClientCard> choices)
        {
            // Negating the dragon leaves Max's protection intact. Strip both
            // the 400 ATK and the protection before using ALLOS in battle.
            if (Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase ||
                RouteLink().ActivateDescription != Util.GetStringId(CardId.Selande, 2) ||
                Duel.IsCurrentSolvingChainNegated()) return null;
            return choices.FirstOrDefault(e => e.IsCode(CardId.MaxMetalmorph) && e.Location == CardLocation.SpellZone &&
                e.EquipTarget != null && Enemy.GetFaceupMonsters().Contains(e.EquipTarget) &&
                e.EquipTarget.EquipCards.Contains(e) && ShieldedFullmetal(e.EquipTarget) &&
                Bot.GetFaceupMonsters().Any(c => CanBreakFullmetal(c) && c.Attack == e.EquipTarget.Attack - 400));
        }

        public override bool OnPreBattleBetween(ClientCard attacker, ClientCard defender)
        {
            if (!base.OnPreBattleBetween(attacker, defender)) return false;
            // Only break an actual tie after observing the disabled equip.
            // ALLOS destroys the opponent at the start of the Damage Step.
            if (Duel.Phase >= DuelPhase.BattleStart && Duel.Phase <= DuelPhase.Battle &&
                attacker.RealPower == defender.RealPower && attacker.Attack == defender.Attack &&
                defender.IsCode(CardId.Fullmetal) && defender.IsFaceup() && defender.IsAttack() &&
                CanBreakFullmetal(attacker) && !ShieldedFullmetal(defender) &&
                defender.EquipCards.Any(e => e.IsCode(CardId.MaxMetalmorph) && e.EquipTarget == defender &&
                    e.Location == CardLocation.SpellZone && e.IsFaceup() && e.IsDisabled()))
                attacker.RealPower++;
            return true;
        }

        public override BattlePhaseAction OnSelectAttackTarget(ClientCard attacker, IList<ClientCard> defenders)
        {
            // Time Engine can revive a Machine for lethal burn. Test the
            // back row on a weaker non-Machine before risking Fullmetal.
            if (attacker.IsCode(CardId.Comprex) && fullmetalSpent && reportActivated && partnerActivated &&
                squadConversionUsed && Bot.GetMonsterCount() == 1 && Bot.LifePoints <= 3400 &&
                Enemy.GetSpells().Any(c => c.IsFacedown()) && defenders.Any(c => c.IsFaceup() &&
                    ShieldedFullmetal(c) && c.Attack < attacker.Attack))
            {
                var preferred = defenders.Where(c => c.IsFaceup() && c.IsAttack() && c.Attack < attacker.Attack &&
                    !c.HasRace(CardRace.Machine) && !c.IsCode(CardId.BystialDruiswurm)).ToList();
                if (preferred.Count > 0) defenders = preferred.Concat(defenders.Except(preferred)).ToList();
            }
            return base.OnSelectAttackTarget(attacker, defenders);
        }

        public override ClientCard OnSelectAttacker(IList<ClientCard> attackers, IList<ClientCard> defenders)
        {
            // Partner locks Evolved out of direct attacks. After Chairman
            // clears the larger threat, use Evolved on the last blocker and
            // leave ALLOS available for the next legal attack.
            if (Duel.Player == 0 && Duel.Turn == 2 && partnerActivated && chairmanRecycleUsed &&
                !directAttackBlocked && Field(CardId.Partner) && Field(CardId.Chairman) &&
                defenders.Count == 1 && Enemy.GetMonsterCount() == 1)
            {
                var blocker = defenders[0];
                var evolved = attackers.FirstOrDefault(c => c.IsCode(CardId.Evolved) && c.IsFaceup() &&
                    c.IsAttack() && !c.Attacked);
                if (evolved != null && blocker.Data != null && blocker.IsFaceup() && blocker.IsAttack() &&
                    blocker.Attack >= 0 &&
                    blocker.Attack < evolved.Attack && !blocker.IsMonsterInvincible() && !blocker.IsMonsterDangerous() &&
                    attackers.Any(c => c.IsCode(CardId.Allos) && c.IsFaceup() && c.IsAttack() &&
                        !c.Attacked && c != allosWithoutAttack && c.Attack > evolved.Attack))
                    return evolved;
            }
            return base.OnSelectAttacker(attackers, defenders);
        }

        private bool PreserveAttackers(bool beforeImperm)
        {
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || partnerActivated || directAttackBlocked ||
                Enemy.GetMonsterCount() > 1) return false;
            if (!Field(CardId.Comprex) && !Field(CardId.Allos) &&
                (!Field(CardId.Velox) || Enemy.GetMonsterCount() != 0)) return false;
            var attacks = Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked &&
                c != allosWithoutAttack && c.Attack > 0).Select(c => c.Attack).ToList();
            int pressure = attacks.Sum();
            var blocker = Enemy.GetMonsters().FirstOrDefault();
            if (blocker != null)
            {
                int largest = attacks.DefaultIfEmpty().Max();
                // Reserve the largest attack for an unknown blocker. Count
                // damage against a weaker Normal Monster or after negation.
                if (blocker.IsFacedown()) pressure -= largest;
                else if (CanAttackOver(blocker, largest, beforeImperm)) pressure -= blocker.Attack;
                else return false;
            }
            return Enemy.LifePoints > 0 && pressure >= Enemy.LifePoints;
        }

        private bool CanAttackOver(ClientCard blocker, int attack, bool beforeImperm = false)
        {
            if (blocker == null || !blocker.IsFaceup() || !blocker.IsAttack() ||
                blocker.Attack < 0 || blocker.Attack >= attack) return false;
            if (!blocker.HasType(CardType.Effect)) return blocker.HasType(CardType.Normal);
            return (beforeImperm || blocker.IsDisabled()) && Field(CardId.Allos) && Field(CardId.Velox);
        }

        private bool KeepEvolvedForBattle(ClientCard evolved)
        {
            // With Daneen exhausted, Applied has fewer Dinosaur hits. Keep
            // Evolved to clear the blocker and supply Report on the next turn
            // instead of linking both attackers away before an uncertain dig.
            if (Duel.Player != 0 || Duel.Turn < 3 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || Enemy.GetMonsterCount() != 1 ||
                Bot.HasInDeck(CardId.Daneen) || HaveBackrow(CardId.Report) || !Bot.HasInExtra(CardId.Velox) ||
                Field(CardId.Allos) || Field(CardId.Sheep) || Field(CardId.Velox) ||
                !Bot.HasInMonstersZone(CardId.Selande, notDisabled: true, faceUp: true) ||
                !Bot.GetFaceupMonsters().Contains(evolved) || !evolved.IsAttack() || evolved.Attacked ||
                DefaultCheckWhetherCardIsNegated(evolved)) return false;
            var blocker = Enemy.GetFaceupMonsters().FirstOrDefault();
            return blocker != null && blocker.IsAttack() && blocker.Attack >= 0 && blocker.Attack < evolved.Attack &&
                !blocker.IsMonsterInvincible() && !blocker.IsMonsterDangerous();
        }

        private static bool CanDisable(ClientCard card)
        {
            // aux.NegateAnyFilter excludes ordinary Normal Monsters. With no
            // opposing choice the mandatory prompt could disable our own boss.
            return card.Controller == 1 && card.IsFaceup() && (card.HasType(CardType.TrapMonster) ||
                !card.IsDisabled() && (card.HasType(CardType.Spell | CardType.Trap | CardType.Effect) ||
                    card.HasOriginalType(CardType.Effect)));
        }

        private bool SelandeEffect()
        {
            if (!Ready()) return false;
            if (ActivateDescription == Util.GetStringId(CardId.Selande, 1)) return DefaultCheckWhetherBotCanSearch();
            if (ActivateDescription != Util.GetStringId(CardId.Selande, 2)) return true;
            // Do not shuffle our FIRE material away before the link sequence.
            if (Field(CardId.Princess) || Field(CardId.Evolved) && CanLinkWithApplied()) return false;
            return Enemy.GetFaceupMonsters().Concat(Enemy.GetSpells()).Any(CanDisable);
        }

        private bool HaveBackrow(int id)
        {
            return Bot.HasInHandOrInSpellZone(id);
        }

        private bool NeedDaneen()
        {
            if (Field(CardId.Daneen))
            {
                // A disabled first copy has spent its search, but its name
                // and race still qualify it as material for a fresh copy.
                return StoppedPair() && !daneenFusionUsed && !DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) &&
                    CanBanishForDaneen() && Bot.HasInExtra(CardId.Evolved) && DefaultCheckWhetherBotCanSearch() &&
                    !(Hand(CardId.Chairman) && CanFetchApplied());
            }
            if (DrollRecovery() && (Field(CardId.Allos) || Field(CardId.Velox)))
            {
                // ALLOS revives the fusion material itself. Spend Misc only
                // when the summoned Daneen can help make I:P before End Phase.
                if (Field(CardId.Allos) && Grave(CardId.Daneen) || !Field(CardId.Selande) ||
                    !Bot.HasInExtra(CardId.Masquerena) || !Bot.HasInExtra(CardId.LittleKnight)) return false;
            }
            return !miscBanishUsed && !Field(CardId.Evolved) && !Field(CardId.Sheep) &&
                !Field(CardId.Wolf) && !Field(CardId.Masquerena) && Bot.HasInDeck(CardId.Daneen);
        }

        private bool StoppedPair()
        {
            if (Duel.Player != 0 || Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1 || !normalSpent ||
                Bot.GetMonsterCount() != 3 || HaveBackrow(CardId.Applied) || HaveBackrow(CardId.Report) ||
                Hand(CardId.Partner)) return false;
            var monsters = Bot.GetFaceupMonsters();
            return monsters.Any(c => c.IsCode(CardId.Selande) && !DefaultCheckWhetherCardIsNegated(c)) &&
                monsters.Any(c => c.IsCode(CardId.Daneen) && c.IsDisabled() && IsDinosaur(c)) &&
                monsters.Any(c => c.IsCode(CardId.Squad) && c.IsDisabled() && !IsDinosaur(c));
        }

        private bool DrollRecovery()
        {
            return Duel.Player == 0 && Util.IsTurn1OrMain2() && resolvedEffectIdList.Contains(_CardId.LockBird);
        }

        private bool CanRecruitWithMisc(bool fromHand = false)
        {
            return (fromHand ? Hand(CardId.Misc) : Grave(CardId.Misc)) && CanBanishForDaneen();
        }

        private bool CanBanishForDaneen()
        {
            return Bot.HasInDeck(CardId.Daneen) && CanBanishWithMisc();
        }

        private bool CanBanishWithMisc()
        {
            return !miscBanishUsed &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Misc) && CanBanishCards();
        }

        private bool CanBanishCards()
        {
            return !resolvedEffectIdList.Contains(_CardId.ArtifactLancea) &&
                !Bot.HasInSpellZone(_CardId.ImperialIronWall, true, true) &&
                !Enemy.HasInSpellZone(_CardId.ImperialIronWall, true, true);
        }

        private bool IdleMain()
        {
            // Chain prompts can have zero links before an ignition effect.
            // The idle menu has no timing mask and offers all starter actions.
            return Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2) &&
                CurrentTiming == -1 && Duel.CurrentChain.Count == 0;
        }

        private bool DusterBeforeStarter()
        {
            // Against a single unknown set, clear it or draw out a negate
            // before putting the first monster on the board.
            var menu = Duel.MainPhase;
            if (Duel.Turn != 2 || Duel.Phase != DuelPhase.Main1 || !IdleMain() || menu == null ||
                normalSpent || Bot.GetMonsterCount() != 0 || Enemy.GetSpellCount() != 1 ||
                !Enemy.GetSpells().Any(c => c.IsFacedown()) || !Ready() || DefaultCheckWhetherSpellActivateWillBeNegated(Card))
                return false;
            if (menu.SummonableCards.Any(c => c.IsCode(CardId.Raptor, CardId.Selande) && !DefaultCheckWhetherCardIsNegated(c)))
                return true;
            if (menu.ActivableCards.Any(c => c.IsCode(CardId.Misc) && c.Location == CardLocation.Hand) &&
                CanRecruitWithMisc(true) && Searchable(CardId.Selande) && Bot.HasInDeck(CardId.Squad)) return true;
            // Chairman can fetch Applied while keeping a separate Report
            // Fusion available if the first summon is interrupted.
            return Hand(CardId.Report) && Hand(CardId.Daneen) && CanFetchApplied() &&
                menu.ActivableCards.Any(c => c.Location == CardLocation.Hand && c.IsCode(CardId.Chairman) &&
                    !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool DigEffect()
        {
            if (!Ready() || !DefaultCheckWhetherBotCanSearch()) return false;
            if (normalSpent || Field(CardId.Selande) || Field(CardId.Raptor))
                return NeedDaneen() && !Bot.HasInHandOrInGraveyard(CardId.Misc) && Bot.HasInDeck(CardId.Misc);
            return !Hand(CardId.Raptor) && !Field(CardId.Daneen) && Bot.HasInDeck(CardId.Raptor, CardId.Misc);
        }

        private bool CanSaveNormalWithMisc()
        {
            // With a spare Misc, keep the Normal Summon for either Oviraptor
            // after a successful recruitment or a held Daneen if it fails.
            return Duel.Player == 0 && Duel.Turn == 1 && Duel.Phase == DuelPhase.Main1 && !normalSpent &&
                Bot.GetMonsterCount() == 0 && Bot.GetSpellCount() == 0 && Hand(CardId.Raptor) && Hand(CardId.Daneen) &&
                !Bot.HasInHand(new[] { CardId.Selande, CardId.Squad, CardId.Partner, CardId.Chairman,
                    CardId.Applied, CardId.Report, CardId.Dig }) &&
                !daneenFieldUsed && !daneenFusionUsed && !partnerActivated && !appliedActivated &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) && !DefaultCheckWhetherCardIdIsNegated(CardId.Partner) &&
                Searchable(CardId.Partner) && Bot.HasInDeck(CardId.Applied) && Bot.HasInDeck(CardId.Squad) &&
                Bot.HasInExtra(CardId.Evolved) && Bot.HasInExtra(CardId.Sheep) && CanExcavate();
        }

        private bool SpareMiscBeforeNormal()
        {
            if (!IdleMain() || !CanSaveNormalWithMisc()) return false;
            if (Card.Location == CardLocation.Hand)
                return Bot.Hand.Count(c => c.IsCode(CardId.Misc)) > 1 && CanRecruitWithMisc(true) && MiscEffect();
            return Card.Location == CardLocation.Grave && savedNormalWithMisc && CanRecruitWithMisc() && MiscEffect();
        }

        private bool RecruitedBeforeNormal()
        {
            return savedNormalWithMisc && miscBanishUsed && !normalSpent && !daneenFusionUsed &&
                Hand(CardId.Raptor) && Field(CardId.Daneen) && Bot.GetMonsterCount() == 1;
        }

        private bool MiscBeforeApplied()
        {
            // Save Applied for a zone pointed to by Cross-Sheep. Oviraptor
            // supplies the other Dinosaur and Partner revives Daneen. A
            // stopped Selande can still link with Evolved after Squad.
            if (Card.Location != CardLocation.Grave || !IdleMain() || Bot.GetMonsterCount() != 1 ||
                daneenFieldUsed || !Bot.HasInExtra(CardId.Evolved) || DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) ||
                !DefaultCheckWhetherBotCanSearch() || !CanRecruitWithMisc() || !CanLinkWithApplied() ||
                CanPrepareComprex(false)) return false;
            bool raptor = !partnerActivated && Live(CardId.Partner) && !DefaultCheckWhetherCardIdIsNegated(CardId.Partner) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Raptor) && IsDinosaur(c));
            // Going first, Applied can supply ALLOS before Evolved searches
            // Partner for I:P. Going second, Sheep can add attackers instead.
            bool selande = Duel.Turn == 2 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase != null &&
                Duel.MainPhase.CanBattlePhase && normalSpent && Live(CardId.Squad) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Squad) && Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Selande));
            return (raptor || selande) && MiscEffect();
        }

        private bool ChairmanFinishes(ClientCard chairman, int incomingAttack)
        {
            // Partner only allows GMX direct attacks. Recount after the Fusion
            // before committing the Normal Summon to the last points of damage.
            if (!partnerActivated || normalSpent || directAttackBlocked || !IdleMain() ||
                Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase ||
                Enemy.GetMonsterCount() != 0 || Bot.GetMonsterCount() != 3 ||
                chairman.Location != CardLocation.Hand || !chairman.IsCode(CardId.Chairman)) return false;
            var attackers = Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked &&
                c != allosWithoutAttack && c.HasSetcode(0x1dd)).ToList();
            if (!attackers.Any(c => c.IsCode(CardId.Partner)) ||
                attackers.Count(c => c.IsCode(CardId.Allos)) != (incomingAttack > 0 ? 1 : 2)) return false;
            int pressure = attackers.Sum(c => c.Attack) + incomingAttack;
            return Enemy.LifePoints > pressure && Enemy.LifePoints <= pressure + chairman.Attack;
        }

        private bool ReportForSecondAllos()
        {
            // Both Report effects share a limit. Fuse the defending Selande
            // with hand Daneen instead of excavating an unknown GMX card.
            if (!partnerActivated || reportActivated || Card.Location != CardLocation.Hand ||
                ActivateDescription != Util.GetStringId(CardId.Report, 0) || !IdleMain() || Duel.MainPhase == null ||
                !Hand(CardId.Daneen) || !Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Selande) && c.IsDefense()) ||
                DefaultSpellMustSetFirst() || DefaultSpellWillBeNegated(Card) ||
                DefaultCheckWhetherSpellActivateWillBeNegated(Card)) return false;
            var allos = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(CardId.Allos));
            if (allos == null || allos.Data == null ||
                !Duel.MainPhase.SummonableCards.Any(c => ChairmanFinishes(c, allos.Data.Attack))) return false;
            finishingReport = Card;
            return true;
        }

        private bool CanFinishAfterClear(ClientCard report, int raptorAttack)
        {
            // COMPREX has opened direct attacks. Spend Report only if ALLOS
            // supplies the missing damage alongside both existing attackers.
            if (Duel.Turn != 2 || !IdleMain() || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || Enemy.GetMonsterCount() != 0 ||
                partnerActivated || directAttackBlocked || reportActivated || !daneenSearchUsed || !daneenFusionUsed ||
                usedComprex == null || !Bot.GetFaceupMonsters().Contains(usedComprex) ||
                !usedComprex.IsAttack() || usedComprex.Attacked || !Hand(CardId.Chairman) ||
                report.Location != CardLocation.Hand || DefaultSpellMustSetFirst() ||
                DefaultSpellWillBeNegated(report) || DefaultCheckWhetherSpellActivateWillBeNegated(report)) return false;
            var allos = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(CardId.Allos));
            int attacks = usedComprex.Attack + raptorAttack;
            return allos != null && allos.Data != null && Enemy.LifePoints > attacks &&
                Enemy.LifePoints <= attacks + allos.Data.Attack;
        }

        private bool RecruitRaptorForBattle()
        {
            if (Card.Location != CardLocation.Grave || ActivateDescription != Util.GetStringId(CardId.Misc, 1) ||
                usedComprex == null || Bot.GetMonsterCount() != 1 || raptorSearchUsed ||
                !CanBanishWithMisc() || !Bot.HasInDeck(CardId.Raptor) || !Searchable(CardId.Misc) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Raptor)) return false;
            var raptor = YGOSharp.OCGWrapper.NamedCard.Get(CardId.Raptor);
            if (raptor == null || Bot.Graveyard.Count(c => c.IsMonster() && IsDinosaur(c)) != raptor.Level ||
                !Bot.Hand.Any(c => c.IsCode(CardId.Report) && CanFinishAfterClear(c, raptor.Attack))) return false;
            // The core removes this copy and requires all other Dinosaurs as
            // cost. Wait for the actual Deck choices before picking Oviraptor.
            miscForRaptor = Card;
            AI.SelectNumber(raptor.Level);
            return true;
        }

        private bool MiscEffect()
        {
            if (!Ready()) return false;
            if (Card.Location == CardLocation.Hand)
            {
                bool restart = !normalSpent && Bot.GetMonsterCount() == 1 && Field(CardId.LittleKnight);
                bool starter = (Bot.GetMonsterCount() == 0 || restart) && !Hand(CardId.Selande) &&
                    Searchable(CardId.Selande) && Bot.HasInDeck(CardId.Squad);
                if (Respond())
                {
                    // Droll affects the players. When it responds directly
                    // to the first payment, a second discard protects no
                    // additional Dinosaur. Keep responses to other threats.
                    if (Duel.CurrentChainInfo.Count == 2 && Duel.CurrentChainInfo[1].IsActivateCode(_CardId.LockBird))
                    {
                        var first = Duel.CurrentChainInfo[0];
                        if (first.ActivatePlayer == 0 && first.IsActivateCode(CardId.Misc) &&
                            first.ActivateLocation == CardLocation.Hand && first.RelatedCard != Card &&
                            Bot.Graveyard.Contains(first.RelatedCard) && !Duel.NegatedChainIndexList.Contains(1))
                            return false;
                    }
                    return Bot.GetFaceupMonsters().Any(IsDinosaur);
                }
                // A stopped Selande leaves a body, not a Daneen. Preserve the
                // hand copy when an already-paid Misc can do the same job.
                return Duel.Player == 0 && Duel.CurrentChain.Count == 0 && NeedDaneen() && !Grave(CardId.Misc)
                    && (starter || Field(CardId.Selande) || Field(CardId.Raptor) || Field(CardId.Squad) || Hand(CardId.Squad));
            }
            // Keep the winning attacks instead of giving another Maxx C draw.
            if (Card.Location == CardLocation.Grave && FinishWithComprex()) return false;
            if (RecruitRaptorForBattle()) return true;
            // Keep Evolved available to revive when VELOX excavates on the next turn.
            if (!NeedDaneen())
                return false;
            AI.SelectNumber(1);
            return true;
        }

        private bool CanExcavate()
        {
            // The core stops at the first GMX + Dinosaur. Count on two
            // materials only and leave a buffer against a long excavation.
            if (Bot.LifePoints <= 3200 || !Bot.HasInExtra(CardId.Allos) && !Bot.HasInExtra(CardId.Velox)) return false;
            int dinosaurs = Bot.GetCardCountInDeck(new[] { CardId.Daneen, CardId.Raptor, CardId.Misc });
            int gmx = Bot.GetCardCountInDeck(new[] { CardId.Selande, CardId.Squad, CardId.Partner, CardId.Chairman });
            int scarcer = Math.Min(dinosaurs, gmx);
            if (scarcer == 0) return false;
            // With bodies already in play, avoid risking the duel when the
            // affordable flips cover less than one hit at the remaining density.
            int safeFlips = (Bot.LifePoints - 1) / 400;
            if (Bot.GetMonsterCount() >= 2 && safeFlips * scarcer < Bot.Deck.Count) return false;
            // Evolved and ALLOS already have a clear attack and a set
            // Report can turn either into VELOX on the opponent's turn.
            bool defended = Duel.Player == 0 && Duel.Turn >= 3 && !EnemyBoard() && !Bot.HasInDeck(CardId.Daneen) &&
                Field(CardId.Evolved) && Field(CardId.Allos) && !reportActivated && CanSetUpVelox(true);
            if (defended || Field(CardId.Comprex) && Bot.GetMonsterCount() >= 2 && Enemy.GetMonsterCount() <= 1)
            {
                // When already ahead, keep our board unless even the latest
                // possible first hit for the scarcer group leaves us alive.
                int longest = Bot.Deck.Count - scarcer + 1;
                if (Bot.LifePoints <= 400 * longest) return false;
            }
            return true;
        }

        private bool CanAttemptApplied(ClientCard spell)
        {
            // Lua checks the deck at activation but charges LP before checking
            // whether a Fusion can actually occupy a zone. Link off bodies first.
            return CanExcavate() && Util.GetBotAvailZonesFromExtraDeck(CardType.Fusion) != 0 &&
                !Bot.HasInMonstersZone(CardId.Princess, notDisabled: true, faceUp: true) &&
                !DefaultCheckWhetherSpellActivateWillBeNegated(spell);
        }

        private bool AppliedEffect()
        {
            return Ready() && CanAttemptApplied(Card);
        }

        private bool CanLinkWithApplied()
        {
            return !appliedActivated && HaveBackrow(CardId.Applied) && CanExcavate() && Bot.HasInExtra(CardId.Sheep);
        }

        private bool MakeSheep()
        {
            if (Field(CardId.Sheep) || !Field(CardId.Evolved)) return false;
            if (CanLinkWithApplied())
                return LinkPair(CardId.Selande, CardId.Evolved) ||
                    Field(CardId.Partner) && LinkPair(CardId.Daneen, CardId.Evolved);
            // With Applied already spent, the existing Fusion must be in a
            // diagonal zone and Partner must be able to trigger the second arrow.
            return Field(CardId.Allos) && !partnerActivated && Hand(CardId.Partner) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Allos) && c.Sequence == 2) &&
                LinkPair(CardId.Selande, CardId.Evolved);
        }

        private bool MakePrincess()
        {
            if (!Bot.HasInExtra(CardId.Wolf)) return false;
            return LinkPair(CardId.Sheep, CardId.Partner) ||
                Grave(CardId.Selande) && LinkPair(CardId.Sheep, CardId.Evolved);
        }

        private bool LinkPair(int first, int second)
        {
            ClientCard a = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(first));
            ClientCard b = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(second) && c != a);
            if (a == null || b == null) return false;
            var pair = new List<ClientCard> { a, b };
            AI.SelectMaterials(pair);
            if (Card.IsCode(CardId.Sheep))
            {
                // The native placement hint may omit the Link's ID. Remember
                // which diagonals will be open after these two materials leave.
                int free = Util.GetBotAvailZonesFromExtraDeck(pair, CardType.Fusion);
                pendingSheepZones = ((free & (Zones.z0 | Zones.z2)) != 0 ? Zones.z5 : 0) |
                    ((free & (Zones.z2 | Zones.z4)) != 0 ? Zones.z6 : 0);
                if (pendingSheepZones == 0) pendingSheepZones = Zones.ExtraMonsterZones;
            }
            return true;
        }

        private bool CanExtendDolkka()
        {
            return Hand(CardId.Raptor) && !Field(CardId.Dolkka) && Bot.HasInExtra(CardId.Dolkka) &&
                Bot.GetFaceupMonsters().Any(c => c.Level == 4 && c.HasRace(CardRace.Dinosaur));
        }

        private bool CanCompleteDolkkaPair(int turn = 2)
        {
            return Duel.Player == 0 && Duel.Turn == turn &&
                Bot.HasInMonstersZone(CardId.Allos, faceUp: true) && !Field(CardId.Wolf) &&
                !Field(CardId.Dolkka) && Bot.HasInExtra(CardId.Dolkka) &&
                Bot.GetFaceupMonsters().Count(c => c.Level == 4 && c.HasRace(CardRace.Dinosaur)) == 1;
        }

        private bool CanPairWithAllos()
        {
            return CanCompleteDolkkaPair() && Bot.HasInMonstersZone(CardId.Evolved, faceUp: true) &&
                HaveBackrow(CardId.Report);
        }

        private bool CanPairAfterMasquerena()
        {
            // I:P is already established. Turn the disabled Oviraptor into
            // Dolkka without spending either Fusion or Report's hand material.
            return Duel.Phase == DuelPhase.Main1 && CanCompleteDolkkaPair(1) && Bot.GetMonsterCount() == 4 &&
                Bot.HasInMonstersZone(CardId.Masquerena, faceUp: true) && Bot.HasInMonstersZone(CardId.Evolved, faceUp: true) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Raptor) && c.IsDisabled() &&
                    c.Level == 4 && c.HasRace(CardRace.Dinosaur)) &&
                !reportActivated && Bot.Hand.Any(IsDinosaur) && CanSetUpVelox(false) &&
                Bot.HasInDeck(CardId.Selande, CardId.Squad, CardId.Partner, CardId.Chairman);
        }

        private static bool IsBanishedMisc(ClientCard c)
        {
            return c.Controller == 0 && c.Location == CardLocation.Removed && c.IsFaceup() &&
                c.IsCode(CardId.Misc) && IsDinosaur(c) && (c.Level == 4 || c.Level == 0 && c.Data?.Level == 4);
        }

        private bool ReserveZoneForAllos()
        {
            // Partner needs a second free zone for its revival. If ALLOS
            // cannot beat the blocker, save the last zone for Misc in Main 2.
            if (!IdleMain() || Duel.MainPhase == null || reportActivated ||
                Duel.Phase == DuelPhase.Main1 && !Duel.MainPhase.CanBattlePhase ||
                Bot.GetMonstersInMainZone().Count != 4 || Enemy.GetMonsterCount() != 1 ||
                !CanPairWithAllos() || !Bot.Banished.Any(IsBanishedMisc)) return false;
            var blocker = Enemy.GetFaceupMonsters().FirstOrDefault();
            return blocker != null && Duel.MainPhase.ActivableCards.Any(c => c.IsCode(CardId.Allos) &&
                c.Location == CardLocation.MonsterZone && !c.Attacked && c != allosWithoutAttack &&
                !DefaultCheckWhetherCardIsNegated(c) && blocker.GetDefensePower() >= c.Attack);
        }

        private bool HasPartnerFollowUp()
        {
            return Hand(CardId.Daneen) || Grave(CardId.Selande) || Grave(CardId.Chairman);
        }

        private bool PartnerEffect()
        {
            if (!Ready()) return false;
            if (Card.Location != CardLocation.Hand) return true;
            if (reportActivated && !partnerActivated && !squadConversionUsed && Field(CardId.Allos) &&
                Grave(CardId.Squad) && Grave(CardId.Daneen) && NeedProtectedComprex()) return true;
            return !ReserveZoneForAllos() && (HasPartnerFollowUp() || !Field(CardId.Allos) ||
                Duel.Phase == DuelPhase.Main2 && CanExtendDolkka());
        }

        private bool NormalMiscForDolkka()
        {
            // Called by can stop Misc's effects, but its Normal Summon still
            // supplies the second Level 4 beside a converted Squad.
            return !normalSpent && Card.Location == CardLocation.Hand && Duel.Phase == DuelPhase.Main2 &&
                CanCompleteDolkkaPair() &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Squad) && c.Level == 4 && c.HasRace(CardRace.Dinosaur));
        }

        private bool DolkkaBeforeApplied()
        {
            // A stopped Oviraptor and a converted Squad can protect the
            // excavation. Keep this pair for Daneen unless both starters remain.
            var menu = Duel.MainPhase;
            if (Duel.Turn != 2 || Duel.Phase != DuelPhase.Main1 || !IdleMain() || menu == null ||
                !normalSpent || Bot.GetMonsterCount() != 2 || appliedActivated || !CanRecruitWithMisc() ||
                !CanExcavate() || DefaultCheckWhetherCardIdIsNegated(CardId.Dolkka)) return false;
            var pair = Bot.GetFaceupMonsters();
            return pair.Any(c => c.IsCode(CardId.Raptor) && c.IsDisabled()) && pair.Any(c => c.IsCode(CardId.Squad)) &&
                Enemy.GetFaceupMonsters().Count(c => c.HasType(CardType.Effect) && !DefaultCheckWhetherCardIsNegated(c)) >= 2 &&
                menu.ActivableCards.Any(c => c.IsCode(CardId.Misc) && c.Location == CardLocation.Grave) &&
                menu.ActivableCards.Any(c => c.IsCode(CardId.Applied) && c.Location == CardLocation.Hand &&
                    !DefaultCheckWhetherCardIsNegated(c) && !DefaultCheckWhetherSpellActivateWillBeNegated(c)) &&
                MakeDolkka();
        }

        private bool MakeDolkka()
        {
            List<ClientCard> dinosaurs = Bot.GetFaceupMonsters().Where(c => c.Level == 4 && c.HasRace(CardRace.Dinosaur))
                .OrderBy(c => c.Attack).Take(2).ToList();
            if (dinosaurs.Count != 2 || Field(CardId.Dolkka)) return false;
            AI.SelectMaterials(dinosaurs);
            return true;
        }

        private bool CanFetchApplied()
        {
            return !appliedActivated && !HaveBackrow(CardId.Applied) && CanExcavate() && DefaultCheckWhetherBotCanSearch();
        }

        private bool CanRecoverThroughChairman()
        {
            return recoveredWithDaneen && daneenFusionUsed && !daneenSearchUsed && Field(CardId.Evolved) &&
                Grave(CardId.Raptor) && Bot.HasInExtra(CardId.Sheep) && CanFetchApplied() &&
                Bot.HasInDeck(CardId.Chairman) && Bot.HasInDeck(CardId.Applied) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) && !DefaultCheckWhetherCardIdIsNegated(CardId.Chairman);
        }

        private bool ChairmanEffect()
        {
            if (Card.Location == CardLocation.Hand) return CanFetchApplied();
            if (!Ready() || Card.Location != CardLocation.MonsterZone || Bot.Graveyard.Count(CanRecycle) < 2)
                return false;
            pendingTarget = TargetPrompt.Chairman;
            return true;
        }

        private bool CanSetUpChairman(int source, int effect)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(source) ||
                link.ActivateLocation != CardLocation.MonsterZone || Duel.IsCurrentSolvingChainNegated() ||
                link.ActivateDescription != Util.GetStringId(source, effect) ||
                !Bot.GetFaceupMonsters().Contains(link.RelatedCard) || DefaultCheckWhetherCardIsNegated(link.RelatedCard) ||
                Duel.Player != 0 || Duel.Turn != 2 || Duel.Phase != DuelPhase.Main1 ||
                !normalSpent || !miscBanishUsed || !appliedActivated || !squadConversionUsed ||
                chairmanRecycleUsed || reportActivated || Bot.GetMonsterCount() != 3 ||
                !Bot.HasInMonstersZone(CardId.Allos, faceUp: true) || DefaultCheckWhetherNumber41IsActive() ||
                Enemy.HasInSpellZone(_CardId.SkillDrain, true, true)) return false;
            // Daneen can still add 400 to ALLOS during the Fusion line.
            // Re-evaluate the actual attack when Partner resolves.
            int best = Bot.GetFaceupMonsters().Max(c => c.Attack +
                (source == CardId.Daneen && c.IsCode(CardId.Allos) ? 400 : 0));
            return Enemy.GetFaceupMonsters().Any(c => c.IsAttack() && c.Attack >= Bot.LifePoints &&
                c.Attack > best && !PendingRemoval(c));
        }

        private bool SeekChairman()
        {
            // Daneen can supply Chairman instead of a third Partner.
            if (partnerActivated || daneenFusionUsed ||
                Hand(CardId.Chairman) || Grave(CardId.Chairman) || !Grave(CardId.Selande) ||
                Bot.Hand.Count(c => c.IsCode(CardId.Partner)) < 2 || !Bot.HasInExtra(CardId.Evolved) ||
                !Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Squad) && IsDinosaur(c)) ||
                !Searchable(CardId.Report) ||
                Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Partner) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Chairman) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Evolved)) return false;
            return CanSetUpChairman(CardId.Daneen, 0);
        }

        private bool CanReviveChairman(ClientCard chairman)
        {
            // Daneen has spent both effects. Partner can instead bring back
            // Chairman to remove a lethal attacker before the Battle Phase.
            if (!daneenSearchUsed || !daneenFusionUsed || !partnerActivated || !Hand(CardId.Report) ||
                !Bot.HasInMonstersZone(CardId.Evolved, faceUp: true) || DefaultCheckWhetherCardIsNegated(chairman) ||
                !CanSetUpChairman(CardId.Partner, 1)) return false;
            // Applied may have sent Selande instead. Use the offered hand
            // option only with a spare Partner and no Chairman in the Graveyard.
            if (chairman.Location == CardLocation.Hand)
            {
                if (!Bot.Hand.Contains(chairman) || Grave(CardId.Chairman) ||
                    !Grave(CardId.Selande) || !Hand(CardId.Partner) ||
                    Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true)) return false;
            }
            else if (!Bot.Graveyard.Contains(chairman)) return false;
            return Bot.Graveyard.Count(c => c != chairman && CanRecycle(c)) >= 2;
        }

        private ClientCard ChairmanForSheep(IList<ClientCard> cards)
        {
            // Qixing can burn for 1200 on each of a summon and a spell.
            // Remove it before Report and I:P become next turn's responses.
            var link = Duel.GetCurrentSolvingChainInfo();
            if (Duel.Player != 0 || Duel.Turn != 2 || Duel.Phase != DuelPhase.Main1 || Bot.LifePoints > 2400 ||
                link == null || link.ActivatePlayer != 0 || link.ActivateLocation != CardLocation.MonsterZone ||
                !link.IsActivateCode(CardId.Sheep) || Duel.IsCurrentSolvingChainNegated() ||
                !Bot.GetFaceupMonsters().Contains(link.RelatedCard) || DefaultCheckWhetherCardIsNegated(link.RelatedCard) ||
                !raptorSearchUsed || !appliedActivated || !partnerActivated || chairmanRecycleUsed || reportActivated ||
                !Hand(CardId.Report) || Bot.GetMonsterCount() != 4 ||
                !Bot.HasInMonstersZone(CardId.Evolved, faceUp: true) || !Bot.HasInMonstersZone(CardId.Allos, faceUp: true) ||
                !Bot.HasInMonstersZone(CardId.Partner, faceUp: true) || DefaultCheckWhetherNumber41IsActive() ||
                Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) ||
                Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true)) return null;
            var threat = Enemy.GetFaceupMonsters().OrderByDescending(c => c.Attack).FirstOrDefault();
            if (threat == null || !threat.IsAttack() || !threat.IsCode(CardId.Qixing) || DefaultCheckWhetherCardIsNegated(threat) ||
                PendingRemoval(threat)) return null;
            return cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                c.IsCode(CardId.Chairman) && Bot.Graveyard.Contains(c) && !DefaultCheckWhetherCardIsNegated(c) &&
                Bot.Graveyard.Count(other => other != c && CanRecycle(other)) >= 2);
        }

        private bool CanRecycle(ClientCard card)
        {
            // VELOX can trigger both Chairman and Evolved. Returning the
            // pending Grave copy to the Extra Deck stops its own revival.
            return card.Controller == 0 && card.Location == CardLocation.Grave &&
                (card.HasSetcode(0x1dd) || IsDinosaur(card)) &&
                !Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 &&
                    link.ActivateLocation == CardLocation.Grave && link.RelatedCard == card);
        }

        private bool CanSweepWithGraveReport()
        {
            // Chixiao may still be on the chain when Partner resolves.
            // Report's Graveyard excavation triggers COMPREX even after Applied.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || normalSpent ||
                !partnerActivated || !appliedActivated || reportActivated || !Grave(CardId.Report) ||
                !CanBanishCards() || !DefaultCheckWhetherBotCanSearch() ||
                !Bot.HasInDeck(CardId.Chairman, CardId.Partner, CardId.Selande, CardId.Squad, CardId.Report, CardId.Applied) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Report) || DefaultCheckWhetherCardIdIsNegated(CardId.Comprex) ||
                Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true) ||
                Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) || DefaultCheckWhetherNumber41IsActive() ||
                Enemy.GetMonsterCount() < 3) return false;
            var threats = Enemy.GetFaceupMonsters();
            return threats.Any(c => c.IsAttack() && c.Attack >= Bot.LifePoints) &&
                threats.Any(c => c.IsCode(CardId.Baronne) && spentSpellNegates.Contains(c)) &&
                threats.Any(c => c.IsCode(CardId.Chixiao)) &&
                (chixiaoSpent || Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 1 &&
                    link.IsActivateCode(CardId.Chixiao) && link.ActivateLocation == CardLocation.MonsterZone &&
                    link.ActivateDescription == Util.GetStringId(CardId.Chixiao, 1)));
        }

        private bool CanFuseBeforeGraveReport()
        {
            return Bot.GetMonsterCount() == 1 && Bot.GetFaceupMonsters().Any(c =>
                c.IsCode(CardId.Daneen) && IsDinosaur(c) && !DefaultCheckWhetherCardIsNegated(c)) &&
                Hand(CardId.Daneen) && Hand(CardId.Chairman) && Bot.HasInExtra(CardId.Comprex) &&
                CanSweepWithGraveReport();
        }

        private bool NeedReportSweep()
        {
            return Duel.Turn == 2 && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 &&
                normalSpent && miscBanishUsed && !partnerActivated && !appliedActivated &&
                Enemy.GetMonsterCount() >= 2 && Enemy.GetFaceupMonsters().Any(c => c.IsAttack() && c.Attack >= Bot.LifePoints) &&
                Bot.HasInExtra(CardId.Comprex) && !DefaultCheckWhetherCardIdIsNegated(CardId.Comprex) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Squad) && !DefaultCheckWhetherCardIdIsNegated(CardId.Evolved);
        }

        // A spare Dinosaur and two field Dinosaurs can supply Evolved,
        // then COMPREX. Save Squad for the excavation after both Fusions.
        private bool CanSweepWithReport()
        {
            return !squadConversionUsed && !HaveBackrow(CardId.Applied) && (Hand(CardId.Daneen) || Hand(CardId.Raptor)) &&
                Bot.HasInDeck(CardId.Daneen, CardId.Raptor, CardId.Misc) && Bot.HasInDeck(CardId.Squad) && NeedReportSweep();
        }

        private bool CanUseSweepSpell()
        {
            return !reportActivated && !DefaultSpellMustSetFirst() && !DefaultCheckAllAvailableSpellColumnNegated() &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Report) &&
                !Bot.HasInSpellZone(_CardId.ImperialOrder, true, true) &&
                !Enemy.HasInSpellZone(_CardId.ImperialOrder, true, true) &&
                !Enemy.GetFaceupMonsters().Any(CanAbsorbSpell);
        }

        private bool CanSearchForSweep()
        {
            return !daneenFusionUsed && !HaveBackrow(CardId.Report) &&
                Bot.GetMonsterCount() == 2 && Field(CardId.Raptor) && Field(CardId.Daneen) &&
                Bot.Hand.Count == (Hand(CardId.Squad) ? 2 : 1) && Bot.HasInExtra(CardId.Evolved) &&
                Bot.GetCardCountInDeck(new[] { CardId.Squad }) >= (Hand(CardId.Squad) ? 1 : 2) &&
                Searchable(CardId.Report) && Bot.GetFaceupMonsters().All(IsDinosaur) &&
                CanUseSweepSpell() && CanSweepWithReport();
        }

        private bool CanConvertForSweep()
        {
            // With Report already drawn, convert Squad before fusing. Leave
            // another deck GMX for Report and both kinds of hits for Applied.
            return Bot.Hand.Count == 1 && Hand(CardId.Report) && !squadConversionUsed && !daneenFusionUsed &&
                Bot.GetMonsterCount() == 2 && Field(CardId.Raptor) && Field(CardId.Daneen) &&
                Bot.GetFaceupMonsters().All(IsDinosaur) && Bot.HasInExtra(CardId.Evolved) &&
                Bot.GetCardCountInDeck(new[] { CardId.Squad }) >= 2 &&
                Bot.GetCardCountInDeck(new[] { CardId.Daneen, CardId.Raptor, CardId.Misc }) >= 2 &&
                Bot.GetCardCountInDeck(new[] { CardId.Squad, CardId.Selande, CardId.Chairman, CardId.Partner }) >= 3 &&
                !HaveBackrow(CardId.Applied) && Searchable(CardId.Applied) && !DefaultCheckWhetherCardIdIsNegated(CardId.Applied) &&
                NeedReportSweep() && CanUseSweepSpell() && CanExcavate();
        }

        private bool CanFuseForSweep()
        {
            // Evolved can use either converted Squad or Oviraptor. Require
            // the other Dinosaur to remain and Applied to be live in hand.
            if (squadConversionUsed)
                return daneenFusionUsed && Bot.GetMonsterCount() == 2 && Field(CardId.Evolved) &&
                    (Field(CardId.Squad) || Field(CardId.Raptor)) && Bot.GetFaceupMonsters().All(IsDinosaur) &&
                    Bot.Hand.Count == (Hand(CardId.Report) ? 2 : 1) && Bot.HasInDeck(CardId.Squad) &&
                    Bot.GetCardCountInDeck(new[] { CardId.Squad, CardId.Selande, CardId.Chairman, CardId.Partner }) >= 2 &&
                    NeedReportSweep() && !Enemy.GetFaceupMonsters().Any(CanAbsorbSpell) &&
                    Bot.Hand.Any(c => c.IsCode(CardId.Applied) && !DefaultSpellWillBeNegated(c) && CanAttemptApplied(c));
            return daneenFusionUsed && Bot.GetMonsterCount() == 1 &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Evolved) && IsDinosaur(c)) &&
                Hand(CardId.Squad) && Bot.Hand.Count == (Hand(CardId.Report) ? 3 : 2) && CanSweepWithReport();
        }

        private bool CanRecoverWithSquad()
        {
            // Daneen lost its search, but can still fuse. With a second
            // Dinosaur in hand, Partner can be the GMX material and Squad
            // can excavate after COMPREX arrives, without using a spell.
            return Duel.Turn == 2 && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 &&
                normalSpent && partnerActivated && daneenSearchUsed && !daneenFusionUsed && !squadConversionUsed &&
                !appliedActivated && !reportActivated && !HaveBackrow(CardId.Applied) && !HaveBackrow(CardId.Report) &&
                Enemy.GetMonsterCount() >= 2 && Enemy.GetFaceupMonsters().Any(c => c.IsAttack() && c.Attack >= Bot.LifePoints) &&
                Bot.HasInMonstersZone(CardId.Partner, faceUp: true) && Bot.Hand.Any(IsDinosaur) &&
                Bot.HasInDeck(CardId.Daneen, CardId.Raptor, CardId.Misc) && Bot.HasInExtra(CardId.Comprex) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Comprex) && !DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Squad);
        }

        private bool CanLeaveSquad(ClientCard daneen, ClientCard squad)
        {
            var bodies = Bot.GetFaceupMonsters();
            return Bot.GetMonsterCount() == 3 && bodies.Contains(daneen) && IsDinosaur(daneen) &&
                !DefaultCheckWhetherCardIsNegated(daneen) && bodies.Contains(squad) && !IsDinosaur(squad) &&
                !DefaultCheckWhetherCardIsNegated(squad) && CanRecoverWithSquad();
        }

        private bool FuseBeforeSquad()
        {
            var menu = Duel.MainPhase;
            if (Card.Location != CardLocation.MonsterZone || ActivateDescription != Util.GetStringId(CardId.Daneen, 1) ||
                !IdleMain() || menu == null) return false;
            for (int i = 0; i < menu.ActivableCards.Count; i++)
            {
                var squad = menu.ActivableCards[i];
                if (!squad.IsCode(CardId.Squad) || menu.ActivableDescs[i] != Util.GetStringId(CardId.Squad, 1) ||
                    !CanLeaveSquad(Card, squad)) continue;
                squadForComprex = squad;
                return true;
            }
            return false;
        }

        private bool NormalSquadUnderMaxxC()
        {
            // After Partner brings out Chairman, Squad can still convert itself
            // after a Normal Summon. Avoid granting a third draw for the same field.
            var menu = Duel.MainPhase;
            if (Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1 || !IdleMain() || EnemyBoard() ||
                normalSpent || squadConversionUsed || !partnerActivated || reportActivated ||
                !enemyResolvedEffectIdList.Contains(_CardId.MaxxC) || !DefaultCheckWhetherEnemyCanDraw() ||
                menu == null || Card.Location != CardLocation.Hand || Bot.GetMonsterCount() != 2 ||
                !Bot.HasInMonstersZone(CardId.Partner, faceUp: true) ||
                !Bot.HasInMonstersZone(CardId.Chairman, faceUp: true) || !HaveBackrow(CardId.Report) ||
                HaveBackrow(CardId.Applied) || CanRecruitWithMisc() ||
                Bot.Hand.Count(c => c.IsCode(CardId.Squad)) != 1 ||
                Bot.HasInHand(new[] { CardId.Selande, CardId.Chairman, CardId.Partner, CardId.Dig }) ||
                Bot.Hand.Concat(Bot.GetFaceupMonsters()).Any(IsDinosaur)) return false;
            int index = menu.ActivableCards.IndexOf(Card);
            return index >= 0 && menu.ActivableDescs[index] == Util.GetStringId(CardId.Squad, 0);
        }

        private bool SquadEffect()
        {
            if (!Ready()) return false;
            if (Card.Location == CardLocation.MonsterZone)
                pendingTarget = TargetPrompt.Squad;
            return true;
        }

        private bool NeedSecondDaneen()
        {
            // A second Squad cannot repeat a spent conversion. A second
            // Daneen supplies the missing Dinosaur without consuming ALLOS.
            if (Duel.Player != 0 || Duel.Turn != 1 || !squadConversionUsed || daneenFusionUsed ||
                !Bot.HasInExtra(CardId.Evolved) || Bot.Hand.Any(IsDinosaur)) return false;
            var bodies = Bot.GetFaceupMonsters();
            return bodies.Any(c => c.IsCode(CardId.Squad) && !IsDinosaur(c)) &&
                bodies.Count(IsDinosaur) == 2 && bodies.Any(c => c.IsCode(CardId.Allos) && IsDinosaur(c)) &&
                bodies.Any(c => c.IsCode(CardId.Daneen) && IsDinosaur(c) && !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool CanRebuildWithDaneen()
        {
            // Applied may leave only ALLOS and its two materials. Reviving
            // Daneen with a monster effect unlocks Selande's Normal Summon
            // and Squad, while reviving Selande directly gets just a spell.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || !appliedActivated || normalSpent ||
                daneenFieldUsed || Bot.GetMonsterCount() != 1 || !Field(CardId.Allos) ||
                !Grave(CardId.Daneen) || !Grave(CardId.Selande) || Hand(CardId.Raptor) || Hand(CardId.Selande) ||
                CanRecruitWithMisc() || CanRecruitWithMisc(true) || !Searchable(CardId.Selande) ||
                !Bot.HasInDeck(CardId.Squad) || DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Selande) || DefaultCheckWhetherCardIdIsNegated(CardId.Squad))
                return false;
            return CanBattleWithEvolved();
        }

        private bool CanBattleWithEvolved()
        {
            // The revival costs ALLOS its attack even if negated.
            var evolved = Bot.ExtraDeck.FirstOrDefault(c => c.IsCode(CardId.Evolved));
            return evolved != null && evolved.Data != null &&
                Enemy.GetMonsters().All(c => c.IsFaceup() && c.GetDefensePower() >= 0 && c.GetDefensePower() < evolved.Data.Attack);
        }

        private ClientCard RaptorForRecovery(IEnumerable<ClientCard> targets)
        {
            // With Selande exhausted, Oviraptor can find Misc to recruit
            // Daneen. Keep the attack if ALLOS could finish the duel itself.
            if (Duel.Player != 0 || Duel.Turn < 3 || Duel.Phase != DuelPhase.Main1 || !appliedActivated ||
                normalSpent || raptorSearchUsed || daneenFieldUsed || partnerActivated || reportActivated ||
                Bot.GetMonsterCount() != 1 || Enemy.GetMonsterCount() < 2 || Live(CardId.Selande) || Grave(CardId.Evolved) ||
                Bot.HasInHand(new[] { CardId.Raptor, CardId.Misc, CardId.Dig, CardId.Daneen, CardId.Partner,
                    CardId.Squad, CardId.Chairman }) || Grave(CardId.Misc) || HaveBackrow(CardId.Report) ||
                !Searchable(CardId.Misc) || !CanBanishForDaneen() || !Bot.HasInDeck(CardId.Partner) ||
                !Bot.HasInDeck(CardId.Report) || DefaultCheckWhetherCardIdIsNegated(CardId.Raptor) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) || DefaultCheckWhetherCardIdIsNegated(CardId.Partner) ||
                !CanBattleWithEvolved()) return null;
            var allos = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Allos));
            if (allos == null || allos.Attack >= Enemy.LifePoints) return null;
            return targets.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Removed &&
                c.IsFaceup() && c.IsCode(CardId.Raptor) && Bot.Banished.Contains(c));
        }

        private bool CanBanishChengying()
        {
            // Chengying can replace effect destruction. Take Chixiao off
            // the field with Chairman, then use S:P on the defender.
            return Duel.Turn == 2 && Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 &&
                chixiaoSpent && raptorSearchUsed && normalSpent && appliedActivated && !reportActivated &&
                !Field(CardId.Dolkka) && CanBanishCards() &&
                Bot.Banished.Any(c => c.IsCode(CardId.Raptor) && c.IsFaceup()) &&
                Bot.HasInMonstersZone(CardId.Evolved, faceUp: true) && HaveBackrow(CardId.Report) &&
                Bot.HasInExtra(CardId.LittleKnight) && !DefaultCheckWhetherCardIdIsNegated(CardId.LittleKnight) &&
                !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) &&
                Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.Chengying) && c.IsDefense() &&
                    !DefaultCheckWhetherCardIsNegated(c) && CanTarget(c) && !PendingRemoval(c));
        }

        private bool PrepareChairman()
        {
            if (chairmanRecycleUsed || !CanBanishChengying() || DefaultCheckWhetherNumber41IsActive() ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Chairman) ||
                Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true)) return false;
            var target = Enemy.GetFaceupMonsters().Where(c => c.IsAttack()).OrderByDescending(c => c.Attack).FirstOrDefault();
            return target != null && target.IsCode(CardId.Chixiao) && !PendingRemoval(target);
        }

        private ClientCard ChairmanForChixiao(IEnumerable<ClientCard> cards)
        {
            if (Bot.GetMonsterCount() != 2 || !Bot.HasInMonstersZone(CardId.Allos, faceUp: true) ||
                !Bot.GetSpells().Any(c => c.IsCode(CardId.Report) && c.IsFacedown()) || !PrepareChairman()) return null;
            return cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                c.IsCode(CardId.Chairman) && Bot.Graveyard.Contains(c) &&
                Bot.Graveyard.Count(other => other != c && CanRecycle(other)) >= 2);
        }

        private bool DefendBeforeReport()
        {
            // Fullmetal can burn only from an Attack Position monster.
            // Turn our only target to defense before offering the excavation.
            return IdleMain() && Duel.Phase == DuelPhase.Main1 && !fullmetalSpent && !reportActivated &&
                Card.IsFaceup() && Card.IsAttack() && Bot.GetMonsterCount() == 1 && Bot.LifePoints <= Card.Data.Attack &&
                Enemy.GetMonsterCount() == 1 && Enemy.GetFaceupMonsters().Any(c => ShieldedFullmetal(c) &&
                    c.Attack > Card.Attack && !DefaultCheckWhetherCardIsNegated(c)) &&
                CanBanishCards() && DefaultCheckWhetherBotCanSearch() &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Report) && Duel.MainPhase != null &&
                Duel.MainPhase.ActivableCards.Any(c => c.IsCode(CardId.Report) && c.Location == CardLocation.Grave);
        }

        private bool CanRemoveLastFullmetal()
        {
            // Report drew the negate with no Attack Position monster.
            // Partner can revive Selande to strip Max before S:P targets.
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && fullmetalSpent && reportActivated &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Allos) && c.IsDefense()) &&
                Enemy.GetMonsterCount() == 1 && Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.Fullmetal)) &&
                Bot.HasInExtra(CardId.LittleKnight) && CanBanishCards() &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.LittleKnight) &&
                !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true);
        }

        private bool NeedProtectedComprex()
        {
            // ALLOS with a single boost still loses to Max. Druiswurm can
            // send an unprotected Fusion away even without attacking it.
            if (!fullmetalSpent || !daneenSearchUsed || daneenFusionUsed || daneenBoostUsed ||
                Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null ||
                !Duel.MainPhase.CanBattlePhase || !Bot.HasInExtra(CardId.Comprex) ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) || DefaultCheckWhetherCardIdIsNegated(CardId.Comprex) ||
                DefaultCheckWhetherNumber41IsActive() || Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) ||
                Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true) ||
                DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone)) return false;
            var threats = Enemy.GetFaceupMonsters();
            return threats.Count(c => c.IsCode(CardId.Fullmetal)) == 1 &&
                threats.Any(c => ShieldedFullmetal(c) && c.Attack > 3700) &&
                threats.Any(c => c.IsCode(CardId.BystialDruiswurm) && c.IsAttack() && c.Attack >= Bot.LifePoints);
        }

        private bool ReportForProtection()
        {
            return IdleMain() && Card.Location == CardLocation.SpellZone && Card.IsFacedown() && !reportActivated &&
                !squadConversionUsed && !partnerActivated && Hand(CardId.Partner) && Bot.GetMonsterCount() == 1 &&
                !Bot.Hand.Any(c => c.IsMonster() && !c.IsCode(CardId.Partner) && (c.HasSetcode(0x1dd) || IsDinosaur(c))) &&
                Bot.HasInExtra(CardId.Allos) && Bot.HasInDeck(CardId.Squad) &&
                Bot.HasInDeck(CardId.Daneen, CardId.Misc, CardId.Raptor) && Ready() &&
                !DefaultCheckWhetherSpellActivateWillBeNegated(Card) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Partner) && !DefaultCheckWhetherCardIdIsNegated(CardId.Squad) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Allos) &&
                !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Daneen) && IsDinosaur(c) &&
                    !DefaultCheckWhetherCardIsNegated(c)) && NeedProtectedComprex();
        }

        private bool SaveDaneenBoost()
        {
            // Keep the once-per-turn boost for COMPREX, including when
            // Squad excavates another Daneen before the final Fusion.
            return Card.Location == CardLocation.Grave && reportActivated && Grave(CardId.Daneen) &&
                Bot.HasInMonstersZone(CardId.Allos, notDisabled: true, faceUp: true) &&
                (Hand(CardId.Partner) && Grave(CardId.Squad) ||
                    Field(CardId.Partner) && Field(CardId.Squad)) && NeedProtectedComprex();
        }

        private bool ReviveForProtection()
        {
            return reportActivated && partnerActivated && squadConversionUsed && Bot.GetMonsterCount() == 3 &&
                Field(CardId.Partner) && Field(CardId.Allos) && Grave(CardId.Daneen) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Squad) && IsDinosaur(c)) && NeedProtectedComprex();
        }

        private bool ProtectFromDruiswurm()
        {
            return reportActivated && partnerActivated && squadConversionUsed && Bot.GetMonsterCount() == 4 &&
                Field(CardId.Partner) && Field(CardId.Allos) && Field(CardId.Daneen) && Field(CardId.Squad) &&
                Bot.GetFaceupMonsters().Count(IsDinosaur) == 3 &&
                Bot.HasInMonstersZone(CardId.Daneen, notDisabled: true, faceUp: true) && NeedProtectedComprex();
        }

        private bool CanBattleLastFullmetal()
        {
            // Selande can recruit the second Daneen and leave ALLOS in
            // defense. If interrupted, ALLOS supplies the other Dinosaur.
            // Max can stay equipped after Selande disables it.
            return !daneenBoostUsed && !daneenFusionUsed && CanRemoveLastFullmetal() &&
                !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone) &&
                Bot.HasInExtra(CardId.Comprex) && Field(CardId.Partner) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) &&
                Duel.MainPhase != null && Duel.MainPhase.CanBattlePhase &&
                Enemy.GetFaceupMonsters().Any(c => EquippedFullmetal(c, false));
        }

        private bool FuseAgainstFullmetal()
        {
            return Bot.GetMonsterCount() >= 3 && CanBattleLastFullmetal() &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Daneen) && IsDinosaur(c) &&
                    !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool PartnerAgainstFullmetal()
        {
            return Bot.GetMonsterCount() == 1 && CanRemoveLastFullmetal() && Grave(CardId.Partner) &&
                Grave(CardId.Selande) && Enemy.GetFaceupMonsters().Any(ShieldedFullmetal) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Partner) &&
                !DefaultCheckWhetherCardIdIsNegated(CardId.Selande) &&
                !Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true);
        }

        private bool DefendAfterFullmetal()
        {
            return Duel.Player == 0 && Duel.Phase == DuelPhase.Main2 && fullmetalSpent && allosBattleUsed &&
                appliedActivated && partnerActivated && Bot.LifePoints > 0 && Bot.LifePoints <= 2000 &&
                Enemy.GetMonsterCount() == 2 && Enemy.GetFaceupMonsters().Any(ShieldedFullmetal) &&
                Bot.GetFaceupMonsters().Count(c => c.IsCode(CardId.Allos) && c.IsAttack()) == 2;
        }

        private bool CoverPartnerWithReport()
        {
            // Partner would take lethal damage. Replacing it and the weaker
            // ALLOS with a fresh ALLOS leaves both visible attacks survivable.
            if (!DefendAfterFullmetal() || Bot.GetMonsterCount() != 3 || !Bot.HasInExtra(CardId.Allos)) return false;
            var partner = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Partner) && c.IsAttack());
            var allos = Bot.GetFaceupMonsters().Where(c => c.IsCode(CardId.Allos)).OrderBy(c => c.Attack).ToList();
            var attacks = Enemy.GetFaceupMonsters().Where(c => c.IsAttack()).OrderByDescending(c => c.Attack).ToList();
            return partner != null && attacks.Count == 2 && ShieldedFullmetal(attacks[0]) &&
                allos[0].Attack == allos[0].Data.Attack && allos[1].Attack > allos[0].Attack &&
                attacks[1].Attack - partner.Attack >= Bot.LifePoints && attacks[1].Attack <= allos[0].Attack &&
                attacks[0].Attack - allos[0].Attack < Bot.LifePoints;
        }

        private bool AllosEffect()
        {
            if (!Ready()) return false;
            if (ActivateDescription == Util.GetStringId(CardId.Allos, 2) ||
                (AI.SelectingEffectYn && ActivateDescription != Util.GetStringId(CardId.Allos, 1)))
            {
                // Fullmetal can negate in the Damage Step even when its
                // partner attacks. Take a survivable hit or trade instead of
                // offering a lethal burn based on ALLOS's original ATK.
                var attacker = Enemy.BattlingMonster;
                if (Duel.Player == 1 && Bot.BattlingMonster == Card && Card.IsAttack() && !fullmetalSpent &&
                    attacker != null && attacker.Attack - Card.Attack < Bot.LifePoints &&
                    Bot.LifePoints <= Card.Data.Attack && Enemy.GetFaceupMonsters().Any(c =>
                        c.IsCode(CardId.Fullmetal) && !DefaultCheckWhetherCardIsNegated(c))) return false;
                return Bot.BattlingMonster != Card || !Card.IsAttack() || !CanAttackOver(attacker, Card.Attack);
            }
            if (IdleMain() && ActivateDescription == Util.GetStringId(CardId.Allos, 1) &&
                (PartnerAgainstFullmetal() || ReviveForProtection()))
            {
                pendingTarget = TargetPrompt.Allos;
                return true;
            }
            if (reportActivated && Bot.GetMonsterCount() == 2 && DefendAfterFullmetal() &&
                (!Grave(CardId.Allos) || Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true))) return false;
            if (!Util.IsTurn1OrMain2() && !Grave(CardId.Evolved) && !CanRebuildWithDaneen() &&
                RaptorForRecovery(Bot.Banished) == null &&
                !(IdleMain() && ActivateDescription == Util.GetStringId(CardId.Allos, 1) &&
                    Duel.MainPhase != null && Duel.MainPhase.CanBattlePhase &&
                    Duel.MainPhase.SpecialSummonableCards.Any(c => c.IsCode(CardId.LittleKnight)) &&
                    !Card.Attacked && Card != allosWithoutAttack && Card.Attack < Enemy.LifePoints &&
                    ChairmanForChixiao(Bot.Graveyard) != null)) return false;
            pendingTarget = TargetPrompt.Allos;
            return true;
        }

        private IList<ClientCard> ReviveWithAllos(IList<ClientCard> cards, int min, int max)
        {
            var link = Duel.CurrentChainInfo.LastOrDefault();
            if (min == 1 && max == 1 && link != null && link.ActivatePlayer == 0 &&
                link.IsActivateCode(CardId.Allos) && link.ActivateLocation == CardLocation.MonsterZone &&
                link.ActivateDescription == Util.GetStringId(CardId.Allos, 1))
            {
                if (ReviveForProtection())
                {
                    var revived = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                        c.IsCode(CardId.Daneen) && Bot.Graveyard.Contains(c));
                    if (revived != null) return new[] { revived };
                }
                var chairman = ChairmanForChixiao(cards);
                if (chairman != null) return new[] { chairman };
            }
            if (min == 1 && max == 1 && PartnerAgainstFullmetal())
            {
                var partner = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                    c.IsCode(CardId.Partner) && Bot.Graveyard.Contains(c));
                if (partner != null) return new[] { partner };
            }
            // The new Fusion has not attacked. Revive its spent material,
            // not a smaller monster that would give up lethal battle damage.
            if (min == 1 && max == 1 && reportActivated && Bot.GetMonsterCount() == 2 && DefendAfterFullmetal())
            {
                var spent = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                    c.IsCode(CardId.Allos) && Bot.Graveyard.Contains(c));
                if (spent != null) return new[] { spent };
            }
            if (min <= 1 && max == 1 && CanRebuildWithDaneen())
            {
                var daneen = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave && c.IsCode(CardId.Daneen));
                if (daneen != null) return new[] { daneen };
            }
            if (min <= 1 && max == 1)
            {
                var raptor = RaptorForRecovery(cards);
                if (raptor != null) return new[] { raptor };
            }
            // Keep both Fusions for Report while the banished Misc completes
            // the Rank 4 pair without needing Wolf.
            if (min <= 1 && max == 1 && (Duel.Phase == DuelPhase.Main2 && CanPairWithAllos() || CanPairAfterMasquerena()))
            {
                var misc = cards.FirstOrDefault(IsBanishedMisc);
                if (misc != null) return new[] { misc };
            }
            if (Field(CardId.Wolf) && Bot.HasInExtra(CardId.Dolkka) && !Field(CardId.Dolkka) &&
                Bot.GetFaceupMonsters().Count(c => c.Level == 4 && IsDinosaur(c)) == 1 && min <= 1 && max >= 1)
            {
                var match = cards.Where(c => c.Controller == 0 && IsDinosaur(c) &&
                    (c.Level == 4 || c.Level == 0 && c.Data?.Level == 4) &&
                    (c.Location == CardLocation.Grave || c.Location == CardLocation.Removed && !c.IsFacedown()))
                    .OrderByDescending(c => c.Location == CardLocation.Removed)
                    .ThenByDescending(c => c.IsCode(CardId.Misc)).FirstOrDefault();
                if (match != null) return new[] { match };
            }
            if (!Field(CardId.Wolf) && !HaveBackrow(CardId.Report) && !Field(CardId.Selande))
                return Prefer(cards, min, max, CardId.Selande, CardId.Evolved, CardId.Daneen, CardId.Raptor, CardId.Misc);
            return Prefer(cards, min, max, CardId.Evolved, CardId.Selande, CardId.Daneen, CardId.Raptor, CardId.Misc);
        }

        private bool ReportBeforeLink()
        {
            // I:P would spend the only Dinosaur. Fuse Evolved into VELOX
            // first so its excavation can bring Evolved back for the Link.
            return Duel.Player == 1 && Duel.LastChainPlayer != 0 && Card.Location == CardLocation.SpellZone &&
                Field(CardId.Masquerena) && Field(CardId.Evolved) && Bot.GetMonsterCount() == 2 &&
                !Bot.Hand.Any(IsDinosaur) && !Bot.GetFaceupMonsters().Any(c => Util.IsChainTarget(c)) &&
                Bot.HasInExtra(CardId.Velox) && Bot.LifePoints > 2000 && ReportEffect();
        }

        private bool ReportEffect()
        {
            if (!Ready()) return false;
            if (Card.Location == CardLocation.Grave) return DefaultCheckWhetherBotCanSearch();
            if (Card.Location == CardLocation.SpellZone && Card.IsFacedown() && !reportActivated && IdleMain() &&
                !DefaultCheckWhetherSpellActivateWillBeNegated(Card) && CoverPartnerWithReport()) return true;
            // A fresh Fullmetal can negate Report before the Fusion removes
            // our attacker. The burn uses base ATK, not Daneen's bonus.
            if (Duel.Player == 1 && !fullmetalSpent && Card.Location == CardLocation.SpellZone &&
                Bot.GetFaceupMonsters().Any(c => c.IsAttack() && c.Data != null &&
                    (c.BaseAttack > 0 ? c.BaseAttack : c.Data.Attack) >= Bot.LifePoints) &&
                Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.Fullmetal) && !DefaultCheckWhetherCardIsNegated(c)) &&
                !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) &&
                !Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 1 && link.IsActivateCode(CardId.Fullmetal) &&
                    link.ActivateLocation == CardLocation.MonsterZone &&
                    link.ActivateDescription == Util.GetStringId(CardId.Fullmetal, 1))) return false;
            if (DefaultOnBecomeTarget()) return true;
            if (miscBanishUsed && raptorSearchUsed && Bot.GetMonsterCount() == 2 && Hand(CardId.Misc) &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Raptor) && c.IsAttack() && !c.Attacked &&
                    CanFinishAfterClear(Card, c.Attack)))
            {
                finishingReport = Card;
                return true;
            }
            if (Enemy.GetMonsterCount() == 0) return false;
            if (Duel.Player == 1) return !Field(CardId.Velox) && Bot.LifePoints > 2000;
            // A free-chain offer in Draw or while resolving the opening can
            // spend our only Oviraptor or Misc. Let the starter go first.
            // With only Chairman and Daneen, Report can draw a negate
            // before Chairman searches Applied.
            if ((Duel.Phase == DuelPhase.Draw || Duel.Phase == DuelPhase.Standby) &&
                (Hand(CardId.Raptor) || Hand(CardId.Selande) || Hand(CardId.Misc) || Hand(CardId.Dig) ||
                    Hand(CardId.Applied) || Hand(CardId.Partner) && Bot.Hand.Any(IsDinosaur) ||
                    Hand(CardId.HarpiesFeatherDuster) || Hand(CardId.Raigeki))) return false;
            if ((Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2) && !IdleMain()) return false;
            // Save the Quick-Play for VELOX unless we need to extend now.
            return !Field(CardId.Allos) && !Field(CardId.Velox) && !Field(CardId.Princess) &&
                !Field(CardId.Comprex) && !Field(CardId.Evolved);
        }

        private bool CanPrepareComprex(bool report)
        {
            // Establish COMPREX *before* a second, live excavation. Do not
            // count an unknown hit, or trade the established interruptions.
            if (Duel.Player != 0 || Enemy.GetMonsterCount() < 2 || !Bot.HasInExtra(CardId.Comprex) ||
                appliedActivated || !HaveBackrow(CardId.Applied) || !CanExcavate() ||
                Field(CardId.Dolkka) || Field(CardId.Masquerena) || Field(CardId.Velox) ||
                Bot.HasInMonstersZone(CardId.Princess, notDisabled: true, faceUp: true)) return false;
            var bodies = Bot.GetFaceupMonsters().Concat(Bot.Hand).Where(c => c.IsMonster() && !c.IsExtraCard()).ToList();
            int dinosaurs = bodies.Count(IsDinosaur);
            if (dinosaurs < 2) return false;
            return report && Bot.HasInDeck(CardId.Squad, CardId.Selande, CardId.Partner, CardId.Chairman) ||
                bodies.Any(c => c.HasSetcode(0x1dd) && (!IsDinosaur(c) || dinosaurs >= 3));
        }

        private bool CanClearWithComprex(ClientCard boss)
        {
            // The two active Max Metalmorph equips shield both dragons.
            // With a fourth Dinosaur, COMPREX can also battle the incoming
            // Druiswurm. Keep Partner and let Applied supply another attacker.
            if (partnerActivated && Field(CardId.Partner) &&
                BothDragonsProtected(allowDruiswurm: boss == fourDinoComprex)) return false;
            // Every other monster is destroyed, even our own unused negates.
            return Enemy.GetMonsterCount() > 0 && Enemy.GetMonsterCount() > Bot.GetMonsterCount() - 1 &&
                !Bot.GetFaceupMonsters().Any(c => c != boss && !c.IsDisabled() && (c.IsCode(CardId.Dolkka) && c.HasXyzMaterial()
                    || c.IsCode(CardId.Velox, CardId.Masquerena)));
        }

        private bool LiveComprexClear()
        {
            return Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Comprex) && c != usedComprex &&
                !DefaultCheckWhetherCardIsNegated(c) && CanClearWithComprex(c));
        }

        private bool CanAbsorbSpell(ClientCard monster)
        {
            return monster.Location == CardLocation.MonsterZone && monster.IsCode(CardId.HopeHarbinger) &&
                !DefaultCheckWhetherCardIsNegated(monster) && !spentSpellNegates.Contains(monster);
        }

        private ClientCard SpellNegateBeforeClear(IList<ClientCard> choices)
        {
            // Selande has returned to the Deck. Protect the excavation that
            // triggers COMPREX instead of choosing by attack alone.
            if (Duel.Turn != 2 || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || appliedActivated ||
                !LiveComprexClear() || DefaultSpellMustSetFirst() ||
                !Bot.Hand.Concat(Bot.GetSpells()).Any(c => c.IsCode(CardId.Applied) &&
                    (c.Location == CardLocation.Hand || c.IsFacedown()) && !DefaultSpellWillBeNegated(c) &&
                    CanAttemptApplied(c))) return null;
            return choices.FirstOrDefault(CanAbsorbSpell);
        }

        private bool VeloxTarget(ClientCard c)
        {
            if (!CanTarget(c) || Util.IsChainTarget(c)) return false;
            // Destroying a resolving one-shot Spell does not stop its effect.
            return c.Location != CardLocation.SpellZone || c.IsFacedown() || !Duel.CurrentChain.Contains(c) ||
                c.HasType(CardType.Continuous) || c.HasType(CardType.Field) || c.HasType(CardType.Equip) ||
                c.HasType(CardType.Pendulum) || Util.IsChainTarget(Card);
        }

        private bool VeloxEffect()
        {
            if (!Ready() || Duel.Player != 1 || Bot.LifePoints <= 2000 ||
                !Enemy.GetMonsters().Concat(Enemy.GetSpells()).Any(VeloxTarget))
                return false;
            pendingTarget = TargetPrompt.Destroy;
            return true;
        }

        private bool CanReviveForReport()
        {
            if (!partnerActivated || selandeSearchUsed || DefaultCheckWhetherCardIdIsNegated(CardId.Selande) ||
                HaveBackrow(CardId.Report) || !Searchable(CardId.Report) || Field(CardId.Velox) ||
                !Bot.HasInExtra(CardId.Velox) || Bot.LifePoints <= 2000 || !Bot.Hand.Any(IsDinosaur)) return false;
            // Report can use one GMX from the Deck while the opponent controls
            // a monster. Do not rely on Wolf resolving to supply a material.
            int[] gmx = { CardId.Selande, CardId.Squad, CardId.Partner, CardId.Chairman };
            return Bot.HasInHand(gmx) || Bot.HasInDeck(gmx);
        }

        private bool WolfEffect()
        {
            if (!Ready()) return false;
            // Wolf's optional recovery is offered before the Quick Effect
            // window. Dolkka can only negate the immediately preceding link.
            if (Card.Location != CardLocation.MonsterZone || ActivateDescription != Util.GetStringId(CardId.Wolf, 0) ||
                !Respond() || Duel.CurrentChainInfo.Count == 0 || Duel.NegatedChainIndexList.Contains(Duel.CurrentChainInfo.Count))
                return true;
            var link = Duel.CurrentChainInfo.Last();
            var source = link.RelatedCard;
            if (link.ActivatePlayer != 1 || link.ActivateLocation != CardLocation.MonsterZone ||
                ((CardType)link.ActivateType & CardType.Monster) == 0 || !link.HasPosition(CardPosition.FaceUp) ||
                source != Duel.GetCurrentChainCard() || !Enemy.GetFaceupMonsters().Contains(source) ||
                DefaultCheckWhetherCardIsNegated(source)) return true;
            return !Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Dolkka) && c.HasXyzMaterial() &&
                !DefaultCheckWhetherCardIsNegated(c));
        }

        private bool PrincessEffect()
        {
            if (!Ready()) return false;
            if (Card.Location != CardLocation.Grave) return Grave(CardId.Selande) || Grave(CardId.Partner);
            // Once Princess returns, only FIRE monsters can be Special Summoned.
            if (Bot.HasInMonstersZone(CardId.Masquerena, notDisabled: true, faceUp: true) && Bot.HasInExtra(CardId.LittleKnight) ||
                Bot.HasInSpellZone(CardId.Report) && Bot.HasInExtra(CardId.Velox) &&
                Bot.GetFaceupMonsters().Concat(Bot.Hand).Any(IsDinosaur))
                return false;
            if (!Bot.GetFaceupMonsters().Any(PrincessAlly) || !Enemy.GetMonsters().Any(PrincessEnemy))
                return false;
            pendingTarget = TargetPrompt.PrincessAlly;
            return true;
        }

        private bool PendingRemoval(ClientCard target)
        {
            // ChainTargets also includes opposing buffs and unrelated targets.
            // Keep each removal tied to the exact instance on its own link.
            for (int i = 0; i < Duel.CurrentChainInfo.Count; ++i)
            {
                var link = Duel.CurrentChainInfo[i];
                if (link.ActivatePlayer == 0 && link.IsActivateCode(CardId.LittleKnight, CardId.Velox) &&
                    link.Targets.Contains(target) && !Duel.NegatedChainIndexList.Contains(i + 1))
                    return true;
            }
            return false;
        }

        private bool PrincessAlly(ClientCard card)
        {
            if (card.Controller != 0 || card.Location != CardLocation.MonsterZone || !card.IsFaceup() ||
                !card.HasAttribute(CardAttribute.Fire) || PendingRemoval(card)) return false;
            // Destroying a FIRE in the Extra Monster Zone cannot open a main
            // zone for Princess. Keep an unused monster negate on the field.
            if (card.Sequence >= 5 && Bot.GetMonstersInMainZone().Count == 5) return false;
            return !card.IsCode(CardId.Dolkka) || !card.HasXyzMaterial() || DefaultCheckWhetherCardIsNegated(card);
        }

        private bool PrincessEnemy(ClientCard card)
        {
            return card.Location == CardLocation.MonsterZone && CanTarget(card) && !PendingRemoval(card);
        }

        private bool MakeMasquerena()
        {
            if (Field(CardId.Masquerena) || !Bot.HasInExtra(CardId.LittleKnight) || Field(CardId.Princess))
                return false;
            if (!Field(CardId.Wolf))
            {
                // After Partner revives Chairman, spend the two used effects
                // on I:P in Main 2. Keep both Fusions and the set Report.
                if (Duel.Player == 0 && Duel.Phase == DuelPhase.Main2 && partnerActivated && chairmanRecycleUsed &&
                    daneenFusionUsed && !reportActivated && Bot.GetMonsterCount() == 4 &&
                    Bot.HasInMonstersZone(CardId.Evolved, faceUp: true) && Bot.HasInMonstersZone(CardId.Allos, faceUp: true) &&
                    Bot.GetSpells().Any(c => c.IsCode(CardId.Report) && c.IsFacedown()) &&
                    !DefaultCheckWhetherCardIdIsNegated(CardId.Masquerena) &&
                    !DefaultCheckWhetherCardIdIsNegated(CardId.LittleKnight) &&
                    !Enemy.HasInSpellZone(_CardId.SkillDrain, true, true) && LinkPair(CardId.Partner, CardId.Chairman))
                    return true;
                // After a stopped recruitment, keep ALLOS and the hand
                // Dinosaur for Report. VELOX can bring Evolved back.
                if (recoveredWithDaneen && appliedActivated && selandeSearchUsed && !reportActivated &&
                    !partnerActivated && !Hand(CardId.Partner) && Bot.GetMonsterCount() == 3 && Field(CardId.Allos) &&
                    Bot.Hand.Any(IsDinosaur) && CanSetUpVelox(false) && LinkPair(CardId.Evolved, CardId.Selande))
                    return true;
                // Dig and both Misc activations have higher priority. If
                // they fail, keep Selande as the second material for S:P.
                if (StoppedPair()) return LinkPair(CardId.Squad, CardId.Daneen);
                // Leave the Fusion in play for the opponent's turn. The
                // replacement Daneen has no search under Droll.
                if (DrollRecovery() && (Field(CardId.Velox) || Field(CardId.Allos)) &&
                    LinkPair(CardId.Selande, CardId.Daneen)) return true;
                // A stopped starter or a crowded Raptor line can leave three
                // spare bodies but no Wolf. Preserve a partner for S:P.
                return Util.IsTurn1OrMain2() && Field(CardId.Partner) && !Field(CardId.Sheep) &&
                    Bot.GetFaceupMonsters().Count(c => c.HasType(CardType.Effect)) >= 3 &&
                    (LinkPair(CardId.Partner, CardId.Daneen) || LinkPair(CardId.Partner, CardId.Selande));
            }
            if (!Field(CardId.Evolved))
            {
                // A drawn Partner can bring back Selande after Wolf. Once
                // Dolkka has its materials, release the linked zone for I:P
                // while keeping ALLOS for Report and Dolkka for a negate.
                if (Duel.Player != 0 || !Util.IsTurn1OrMain2() || !Field(CardId.Dolkka) || !Field(CardId.Allos))
                    return false;
                var wolf = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Wolf));
                if (wolf == null) return false;
                int arrow = wolf.GetLinkedZones() & Zones.MainMonsterZones;
                var spare = Bot.GetFaceupMonsters().Where(c => !c.HasType(CardType.Link))
                    .OrderByDescending(c => (arrow & (1 << c.Sequence)) != 0).ToList();
                var partner = spare.FirstOrDefault(c => c.IsCode(CardId.Partner));
                var selande = spare.FirstOrDefault(c => c.IsCode(CardId.Selande));
                if (partner == null || selande == null) return false;
                var pair = new List<ClientCard> { partner, selande };
                if ((Util.GetBotAvailZonesFromExtraDeck(pair, CardType.Link) & arrow) == 0) return false;
                AI.SelectMaterials(pair);
                return true;
            }
            // Keep ALLOS and the set Report live. If the excavation found
            // another Dinosaur, use that body in place of Miscellaneousaurus.
            if (Field(CardId.Allos))
            {
                foreach (int id in new[] { CardId.Misc, CardId.Raptor, CardId.Daneen, CardId.Squad, CardId.Selande, CardId.Chairman, CardId.Partner })
                    if (LinkPair(CardId.Evolved, id)) return true;
            }
            return Field(CardId.Dolkka) && !KeepFusionPair() && LinkPair(CardId.Evolved, CardId.Allos);
        }

        private bool CanSetUpVelox(bool requireSet)
        {
            if (Bot.LifePoints <= 2000 || !Bot.HasInExtra(CardId.Velox) || Field(CardId.Velox) ||
                Bot.HasInMonstersZone(CardId.Princess, notDisabled: true, faceUp: true)) return false;
            int[] gmx = { CardId.Selande, CardId.Squad, CardId.Partner, CardId.Chairman };
            if (!Bot.HasInHand(gmx) && !Bot.HasInDeck(gmx)) return false;
            return Bot.GetSpells().Any(c => c.IsCode(CardId.Report) && c.IsFacedown() && !DefaultSpellWillBeNegated(c)) ||
                !requireSet && Bot.GetSpellCountWithoutField() < 5 &&
                Bot.Hand.Any(c => c.IsCode(CardId.Report) && !DefaultSpellWillBeNegated(c));
        }

        private bool KeepFusionPair()
        {
            if (Duel.Player != 0 || Duel.Turn < 2 ||
                !Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Dolkka) && c.HasXyzMaterial() &&
                    !DefaultCheckWhetherCardIsNegated(c))) return false;
            var allos = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Allos));
            var evolved = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Evolved));
            if (allos == null || evolved == null) return false;
            if (Duel.Phase == DuelPhase.Main1 && Duel.MainPhase != null && Duel.MainPhase.CanBattlePhase &&
                allos.IsAttack() && !allos.Attacked && allos != allosWithoutAttack &&
                Enemy.GetFaceupMonsters().Any(c => c.GetDefensePower() >= 0 && c.GetDefensePower() < allos.Attack))
                return true;
            // Dolkka is a Dragon. Trading both Fusions for I:P can strand
            // Report even after battle, with no remaining Dinosaur to fuse.
            return CanSetUpVelox(false) && !Bot.GetFaceupMonsters().Concat(Bot.Hand)
                .Any(c => c != allos && c != evolved && !c.IsCode(CardId.Dolkka) && IsDinosaur(c));
        }

        private bool MasquerenaEffect()
        {
            if (!Ready() || Duel.Player != 1 || (Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2) ||
                !Bot.HasInExtra(CardId.LittleKnight) || Duel.LastChainPlayer == 0 || Field(CardId.Princess))
                return false;
            if (!Bot.GetFaceupMonsters().Any(c => c != Card && c.HasType(CardType.Effect)))
                return false;
            return DefaultOnBecomeTarget() || Enemy.GetMonsters().Concat(Enemy.GetSpells()).Any(CanTarget);
        }

        private static bool CanTarget(ClientCard card)
        {
            return card.Controller == 1 && (card.IsFacedown() ||
                (!card.IsShouldNotBeTarget() && !card.IsShouldNotBeMonsterTarget()));
        }

        private ClientCard PendingLoRevival(IList<ClientCard> cards)
        {
            // Removing a LIGHT Ritual lets Prayers replace it. With Dolkka
            // still live and no Report, stop Lo's revival at its source.
            if (Duel.Player != 1 || Bot.HasInSpellZone(CardId.Report) ||
                !Enemy.HasInGraveyard(CardId.PrayersOfTheVoicelessVoice) ||
                !Enemy.GetFaceupMonsters().Any(c => c.HasType(CardType.Ritual) && c.HasAttribute(CardAttribute.Light)) ||
                !Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Dolkka) && c.HasXyzMaterial() &&
                    !DefaultCheckWhetherCardIsNegated(c))) return null;
            for (int i = 0; i < Duel.CurrentChainInfo.Count; ++i)
            {
                var link = Duel.CurrentChainInfo[i];
                if (link.ActivatePlayer != 1 || link.ActivateLocation != CardLocation.Grave ||
                    !link.IsActivateCode(_CardId.LoThePrayersOfTheVoicelessVoice) ||
                    Duel.NegatedChainIndexList.Contains(i + 1)) continue;
                var lo = link.RelatedCard;
                if (cards.Contains(lo) && lo.Location == CardLocation.Grave && CanTarget(lo) && !PendingRemoval(lo))
                    return lo;
            }
            return null;
        }

        private bool KnightUnderDroll()
        {
            // After Oviraptor and Misc have both committed, Droll stops
            // Evolved's search. Without a GMX material there is no VELOX
            // or ALLOS line, but S:P still has its temporary banish.
            if (Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1 || !DrollRecovery() ||
                !normalSpent || !miscBanishUsed || Bot.GetMonsterCount() != 2 ||
                HaveBackrow(CardId.Applied) || HaveBackrow(CardId.Report) ||
                Bot.Hand.Any(c => c.IsMonster() && (IsDinosaur(c) || c.HasSetcode(0x1dd)))) return false;
            return Bot.GetFaceupMonsters().Count(c => c.HasType(CardType.Effect)) == 2 &&
                LinkPair(CardId.Raptor, CardId.Daneen);
        }

        private bool MakeLittleKnight()
        {
            if (Bot.GetMonsterCount() == 2 && CanRemoveLastFullmetal() &&
                Enemy.GetFaceupMonsters().Any(c => c.IsCode(CardId.Fullmetal) && !ShieldedFullmetal(c) &&
                    CanTarget(c) && c.EquipCards.Any(e => e.IsCode(CardId.MaxMetalmorph) && e.IsFaceup() &&
                        e.IsDisabled() && e.EquipTarget == c)) && LinkPair(CardId.Allos, CardId.Partner)) return true;
            if (chairmanRecycleUsed && allosWithoutAttack != null && Bot.GetMonsterCount() == 3 &&
                Bot.GetFaceupMonsters().Contains(allosWithoutAttack) && CanBanishChengying() &&
                !Enemy.HasInMonstersZone(CardId.Chixiao, faceUp: true) && LinkPair(CardId.Evolved, CardId.Chairman))
                return true;
            // After a stopped starter, I:P alone has no second material.
            // Two Main Deck bodies give S:P only its temporary banish.
            if (Duel.Player != 0 || !Util.IsTurn1OrMain2() || !partnerActivated || !Field(CardId.Partner) ||
                Bot.GetMonsterCount() != 2 || HaveBackrow(CardId.Report) || HaveBackrow(CardId.Applied) ||
                Bot.Hand.Any(c => c.IsMonster() && (IsDinosaur(c) || c.HasSetcode(0x1dd))) || CanRecruitWithMisc())
                return false;
            var pair = Bot.GetFaceupMonsters();
            if (pair.Any(c => !c.HasType(CardType.Effect)) ||
                Bot.HasInExtra(CardId.Dolkka) && pair.All(c => c.Level == 4 && IsDinosaur(c))) return false;
            return normalSpent && LinkPair(CardId.Partner, CardId.Raptor) ||
                miscBanishUsed && LinkPair(CardId.Partner, CardId.Misc);
        }

        private bool LittleKnightEffect()
        {
            if (!Ready()) return false;
            if (ActivateDescription == Util.GetStringId(CardId.LittleKnight, 1) ||
                (ActivateDescription == -1 && Respond()))
            {
                if (!Respond() || !Enemy.GetFaceupMonsters().Any(CanTarget)) return false;
                pendingTarget = TargetPrompt.Protect;
                return true;
            }
            if (!Enemy.GetMonsters().Concat(Enemy.GetSpells()).Any(CanTarget) && Enemy.Graveyard.Count == 0)
                return false;
            if (Duel.Player == 0 && Duel.Phase == DuelPhase.Main1 && Enemy.GetMonsterCount() == 0)
                return false;
            pendingTarget = TargetPrompt.Banish;
            return true;
        }

        public override int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            if (player == 0 && location == CardLocation.SpellZone)
            {
                // OnHintZone already mirrors resolved Impermanence columns
                // to our side. Keep the usual order among the legal choices.
                int offered = available & Zones.SpellZones;
                int safe = offered;
                foreach (int column in infiniteImpermanenceNegatedColumns)
                    safe &= ~(1 << column);
                if (safe != 0 && safe != offered) return safe;
            }
            if (player == 0 && location == CardLocation.MonsterZone)
            {
                int sheep = pendingSheepZones;
                pendingSheepZones = 0;
                int extra = available & Zones.ExtraMonsterZones;
                if (sheep != 0 && (cardId == 0 || cardId == CardId.Sheep) && extra != 0 &&
                    (available & Zones.MainMonsterZones) != 0)
                {
                    // A side arrow from S:P can also offer a Main Zone. Keep
                    // it free for Evolved even when no diagonal is available.
                    return (extra & sheep) != 0 ? extra & sheep : extra;
                }
                var resolving = Duel.GetCurrentSolvingChainInfo();
                bool applied = resolving != null && resolving.ActivatePlayer == 0 && resolving.IsActivateCode(CardId.Applied);
                // Cross-Sheep needs a Fusion in a diagonal zone. Leave the
                // straight path below the Extra Monster Zone for Wolf later.
                var link = Bot.GetFaceupMonsters().FirstOrDefault(c => c.IsCode(CardId.Sheep, CardId.Wolf));
                if (link != null)
                {
                    int linked = available & link.GetLinkedZones() & Zones.MainMonsterZones;
                    if (link.IsCode(CardId.Wolf))
                    {
                        // Dolkka can occupy an ordinary zone. I:P needs the arrow.
                        int ordinary = available & Zones.MainMonsterZones & ~linked;
                        if (ordinary != 0 && (cardId == CardId.Dolkka ||
                            resolving == null && Field(CardId.Evolved) && Field(CardId.Allos) && !Field(CardId.Dolkka)))
                            return ordinary;
                        if (linked != 0) return linked;
                    }
                    if (linked != 0 && (applied || cardId == CardId.Allos || cardId == CardId.Velox ||
                        cardId == CardId.Partner || resolving != null && resolving.IsActivateCode(CardId.Partner)))
                        return linked;
                    int outer = available & (Zones.z0 | Zones.z2 | Zones.z4);
                    if (outer != 0 && link.IsCode(CardId.Sheep)) return outer;
                    int spare = available & Zones.MainMonsterZones & ~(link.Sequence == 6 ? Zones.z3 : Zones.z1);
                    if (spare != 0) return spare;
                }
                if ((cardId == CardId.Allos || applied) && (available & Zones.z2) != 0) return Zones.z2;
            }
            return base.OnSelectPlace(cardId, player, location, available);
        }

        public override void OnSummoning()
        {
            if (Duel.LastSummonPlayer == 0)
            {
                recoveredWithDaneen = savedNormalWithMisc && miscBanishUsed && !daneenFieldUsed &&
                    Duel.SummoningCards.Any(c => c != null && c.IsCode(CardId.Daneen));
                normalSpent = true;
            }
            base.OnSummoning();
        }

        public override void OnChaining(int player, ClientCard card)
        {
            if (player == 0 && card != null)
            {
                if (card.IsCode(CardId.Daneen) && card.Location == CardLocation.MonsterZone) daneenFieldUsed = true;
                if (card.IsCode(CardId.Applied)) appliedActivated = true;
                if (card.IsCode(CardId.Chairman) && card.Location == CardLocation.MonsterZone) chairmanRecycleUsed = true;
                if (card.IsCode(CardId.Report)) reportActivated = true;
                if (card.IsCode(CardId.Partner) && card.Location == CardLocation.Hand) partnerActivated = true;
                if (card.IsCode(CardId.Velox)) veloxUsed = true;
                if (card.IsCode(CardId.Comprex)) usedComprex = card;
                // ALLOS pays its attack for the Main Phase revival even if
                // negated. The oath belongs only to the copy that activated.
                if (card.IsCode(CardId.Allos) && Duel.Phase == DuelPhase.Main1) allosWithoutAttack = card;
            }
            base.OnChaining(player, card);
        }

        public override void OnChainSolved(int chainIndex)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            // Track only this turn's observed negate, not Number 38's attack
            // redirect or Baronne's destruction effect.
            if (link != null && link.ActivatePlayer == 1 && link.ActivateLocation == CardLocation.MonsterZone &&
                (link.IsActivateCode(CardId.HopeHarbinger) && link.ActivateDescription == Util.GetStringId(CardId.HopeHarbinger, 0) ||
                 link.IsActivateCode(CardId.Baronne) && link.ActivateDescription == Util.GetStringId(CardId.Baronne, 1)) &&
                Enemy.GetFaceupMonsters().Contains(link.RelatedCard))
                spentSpellNegates.Add(link.RelatedCard);
            if (link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Misc) &&
                link.ActivateLocation == CardLocation.Hand && !Duel.IsCurrentSolvingChainNegated() &&
                Hand(CardId.Misc) && CanSaveNormalWithMisc()) savedNormalWithMisc = true;
            if (link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.LittleKnight) &&
                link.ActivateDescription == Util.GetStringId(CardId.LittleKnight, 0) && !Duel.IsCurrentSolvingChainNegated())
                directAttackBlocked = true;
            base.OnChainSolved(chainIndex);
        }

        public override void OnNewTurn()
        {
            fourDinoComprex = null;
            fullmetalSpent = false;
            allosBattleUsed = false;
            chixiaoSpent = false;
            normalSpent = daneenFieldUsed = daneenSearchUsed = daneenFusionUsed = daneenBoostUsed = raptorSearchUsed = false;
            squadConversionUsed = chairmanRecycleUsed = appliedActivated = reportActivated = partnerActivated = false;
            selandeSearchUsed = veloxUsed = miscBanishUsed = savedNormalWithMisc = recoveredWithDaneen = false;
            directAttackBlocked = false;
            usedComprex = null;
            allosWithoutAttack = null;
            spentSpellNegates.Clear();
            pendingMasquerena = null;
            ClearPrompts();
            base.OnNewTurn();
        }

        private void ClearPrompts()
        {
            pendingSheepZones = 0;
            pendingTarget = TargetPrompt.None;
            squadForComprex = null;
            miscForRaptor = null;
            finishingReport = null;
            fusionLink = null;
            finishWithSecondAllos = false;
            fusionId = 0;
            selectedMaterials.Clear();
        }

        public override void OnNewPhase()
        {
            pendingMasquerena = null;
            ClearPrompts();
            base.OnNewPhase();
        }

        public override void OnChainEnd()
        {
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 1 && link.IsActivateCode(CardId.Chixiao) &&
                link.ActivateLocation == CardLocation.MonsterZone &&
                link.ActivateDescription == Util.GetStringId(CardId.Chixiao, 1))) chixiaoSpent = true;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Allos) &&
                link.ActivateLocation == CardLocation.MonsterZone &&
                link.ActivateDescription == Util.GetStringId(CardId.Allos, 2))) allosBattleUsed = true;
            // Fullmetal's activation negate is shared by name across copies.
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 1 && link.IsActivateCode(CardId.Fullmetal) &&
                link.ActivateLocation == CardLocation.MonsterZone &&
                link.ActivateDescription == Util.GetStringId(CardId.Fullmetal, 1))) fullmetalSpent = true;
            // The native chain snapshot precedes the cost move. A negated
            // Grave effect still used Misc's once-per-turn and paid the banish.
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Misc) &&
                (link.ActivateDescription == Util.GetStringId(CardId.Misc, 1) ||
                    link.ActivateDescription == -1 && link.ActivateLocation == CardLocation.Grave)))
                miscBanishUsed = true;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Selande) &&
                link.ActivateDescription == Util.GetStringId(CardId.Selande, 1)))
                selandeSearchUsed = true;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Raptor) &&
                link.ActivateDescription == Util.GetStringId(CardId.Raptor, 0)))
                raptorSearchUsed = true;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Squad) &&
                link.ActivateDescription == Util.GetStringId(CardId.Squad, 1)))
                squadConversionUsed = true;
            // Daneen's search and Fusion Summon have independent limits.
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Daneen) &&
                link.ActivateDescription == Util.GetStringId(CardId.Daneen, 0)))
                daneenSearchUsed = true;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Daneen) &&
                link.ActivateDescription == Util.GetStringId(CardId.Daneen, 1)))
                daneenFusionUsed = true;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Daneen) &&
                link.ActivateLocation == CardLocation.Grave && link.ActivateDescription == Util.GetStringId(CardId.Daneen, 2)))
                daneenBoostUsed = true;
            ClearPrompts();
            base.OnChainEnd();
        }

        public override void OnPosChange(ClientCard card, int previousPosition, int currentPosition)
        {
            if ((currentPosition & (int)CardPosition.FaceDown) != 0) spentSpellNegates.Remove(card);
            if (card == fourDinoComprex && (currentPosition & (int)CardPosition.FaceDown) != 0)
                fourDinoComprex = null;
            base.OnPosChange(card, previousPosition, currentPosition);
        }

        public override void OnMove(ClientCard card, int previousControler, int previousLocation, int currentControler, int currentLocation)
        {
            if (card == fourDinoComprex && (currentControler != 0 || currentLocation != (int)CardLocation.MonsterZone))
                fourDinoComprex = null;
            if (currentControler == 0 && previousLocation == (int)CardLocation.Extra &&
                currentLocation == (int)CardLocation.MonsterZone && card.IsCode(CardId.Comprex) &&
                fusionId == CardId.Comprex && selectedMaterials.Count == 4 && fusionLink != null &&
                fusionLink == Duel.GetCurrentSolvingChainInfo()) fourDinoComprex = card;
            if (card == usedComprex && currentLocation != (int)CardLocation.MonsterZone) usedComprex = null;
            if (card == allosWithoutAttack && currentLocation != (int)CardLocation.MonsterZone) allosWithoutAttack = null;
            if (currentLocation != (int)CardLocation.MonsterZone) spentSpellNegates.Remove(card);
            base.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
        }

        public override void OnSpSummoning()
        {
            pendingSheepZones = 0;
            pendingMasquerena = null;
            base.OnSpSummoning();
        }

        public override IList<ClientCard> OnSelectCard(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            // At chain link one the material prompts may arrive after chain end.
            if (pendingMasquerena != null)
            {
                if (hint == HintMsg.LinkMaterial && Duel.Player == 1 && min <= 2 && max >= 1 &&
                    Bot.GetFaceupMonsters().Contains(pendingMasquerena))
                {
                    var materials = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone &&
                        c.IsFaceup() && c.HasType(CardType.Effect)).Distinct()
                        .OrderByDescending(c => c == pendingMasquerena)
                        .ThenByDescending(c => Util.IsChainTarget(c))
                        .ThenByDescending(c => c.IsCode(CardId.Evolved, CardId.Squad, CardId.Selande, CardId.Daneen, CardId.Misc, CardId.Raptor, CardId.Chairman, CardId.Partner))
                        .ThenByDescending(c => c.IsCode(CardId.Wolf))
                        .ThenBy(c => c.IsCode(CardId.Dolkka) && c.HasXyzMaterial())
                        .ThenBy(c => c.Attack).Take(System.Math.Max(1, min)).ToList();
                    if (materials.Count >= min && materials.Count > 0) return materials;
                }
                pendingMasquerena = null;
            }

            // These are activation targets. The chain may still show the previous link.
            if (pendingTarget == TargetPrompt.Chairman)
            {
                pendingTarget = TargetPrompt.None;
                if (Duel.SolvingChainIndex == 0 && hint == HintMsg.ToDeck && min == 2 && max == 2)
                {
                    var pair = cards.Where(CanRecycle).Distinct()
                        .OrderBy(c => c.IsCode(CardId.Report, CardId.Misc))
                        .ThenBy(c => c.IsExtraCard() || !c.IsMonster()).Take(2).ToList();
                    if (pair.Count == 2) return pair;
                }
            }
            if (pendingTarget != TargetPrompt.None && Duel.SolvingChainIndex == 0 && min <= 1 && max == 1)
            {
                var stage = pendingTarget;
                pendingTarget = TargetPrompt.None;
                // Princess targets a FIRE ally, then an enemy monster. Both
                // selections are made at activation, before either is destroyed.
                if (stage == TargetPrompt.PrincessAlly && hint == HintMsg.Destroy && min == 1)
                {
                    var ally = cards.Where(PrincessAlly).OrderByDescending(c => c.IsDisabled())
                        .ThenByDescending(c => c.IsCode(CardId.Dolkka) && !c.HasXyzMaterial())
                        .ThenBy(c => c.Attack).FirstOrDefault();
                    if (ally == null) return null;
                    pendingTarget = TargetPrompt.PrincessEnemy;
                    return new[] { ally };
                }
                if (stage == TargetPrompt.PrincessEnemy && hint == HintMsg.Destroy && min == 1)
                {
                    var targets = cards.Where(PrincessEnemy).ToList();
                    // When VELOX can still answer the largest monster, clear
                    // an active opposing body first. Destruction alone does
                    // not negate its effect.
                    if (Duel.Player == 1 && !veloxUsed && Bot.LifePoints > 2000 &&
                        Bot.HasInMonstersZone(CardId.Velox, notDisabled: true, faceUp: true))
                    {
                        var active = targets.Where(c => Duel.CurrentChainInfo.Any(link =>
                            link.ActivatePlayer == 1 && link.ActivateLocation == CardLocation.MonsterZone &&
                            link.RelatedCard == c)).ToList();
                        if (active.Count > 0) return Threat(active, min, max);
                    }
                    return Threat(targets, min, max);
                }
                if (stage == TargetPrompt.Squad && hint == HintMsg.Target)
                    return Prefer(cards, min, max, CardId.Squad);
                if (stage == TargetPrompt.Allos && hint == HintMsg.SpSummon)
                    return ReviveWithAllos(cards, min, max);
                if (stage == TargetPrompt.Destroy && hint == HintMsg.Destroy)
                {
                    var free = cards.Where(c => c.Controller == 1 && !Util.IsChainTarget(c)).ToList();
                    return Threat(free, min, max) ?? Threat(cards, min, max);
                }
                if (hint == HintMsg.Remove)
                {
                    if (stage == TargetPrompt.Protect)
                    {
                        ClientCard ally = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone &&
                            c.IsFaceup()).OrderByDescending(c => Util.IsChainTarget(c))
                            .ThenByDescending(c => c.IsCode(CardId.LittleKnight)).FirstOrDefault();
                        if (ally != null)
                        {
                            pendingTarget = TargetPrompt.Opponent;
                            return new[] { ally };
                        }
                    }
                    if (stage == TargetPrompt.Banish || stage == TargetPrompt.Opponent)
                    {
                        if (stage == TargetPrompt.Banish)
                        {
                            var revive = PendingLoRevival(cards);
                            if (revive != null) return new[] { revive };
                        }
                        ClientCard target = cards.Where(c => c.Controller == 1 &&
                            (c.IsOnField() || (stage == TargetPrompt.Banish && c.Location == CardLocation.Grave)))
                            .OrderByDescending(c => c.IsOnField()).ThenByDescending(c => c.IsFaceup() && c.IsFloodgate())
                            .ThenByDescending(c => c.IsFaceup() && c.Location == CardLocation.MonsterZone)
                            .ThenByDescending(c => c.IsFaceup() ? c.Attack : 0).FirstOrDefault();
                        if (target != null) return new[] { target };
                    }
                }
            }
            return base.OnSelectCard(cards, min, max, hint, cancelable);
        }

        public override bool OnSelectYesNo(int desc)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Applied) &&
                desc == Util.GetStringId(CardId.Applied, 1))
            {
                // The event has already been raised. Do not feed the planned
                // wipe a new Fusion, but take it if the wipe is no longer live.
                return !LiveComprexClear();
            }
            return base.OnSelectYesNo(desc);
        }

        public override int OnSelectOption(IList<int> options)
        {
            var link = Duel.GetCurrentSolvingChainInfo();
            if (link != null && link.ActivatePlayer == 0 && options.Contains(1190))
            {
                if (link.IsActivateCode(CardId.Raptor) && options.Contains(1191))
                    return options.IndexOf(DefaultCheckWhetherBotCanSearch() ? 1190 : 1191);
                if (link.IsActivateCode(CardId.Velox) && options.Contains(1152))
                {
                    // Leave room for Evolved to return after the excavation.
                    bool crowded = Bot.MonsterZone.Take(5).Count(c => c != null) >= 4;
                    return options.IndexOf(crowded ? 1190 : 1152);
                }
            }
            return base.OnSelectOption(options);
        }

        private static bool IsDinosaur(ClientCard card)
        {
            // Deck material offers may supply identity only. On the field the
            // observed race takes precedence, especially after Squad resolves.
            int race = card.Race != 0 ? card.Race : (card.Data?.Race ?? 0);
            return (race & (int)CardRace.Dinosaur) != 0;
        }

        private bool HasVeloxHit()
        {
            return Bot.HasInDeck(CardId.Daneen, CardId.Misc, CardId.Raptor, CardId.Selande,
                CardId.Squad, CardId.Partner, CardId.Chairman);
        }

        private bool VeloxAfterHandLoss(IList<ClientCard> offered)
        {
            if (Duel.Player != 0 || Duel.Turn != 2 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || !resolvedEffectIdList.Contains(_CardId.LockBird) ||
                Bot.Hand.Count != 0 || Bot.GetSpellCount() != 0 || Bot.GetMonsterCount() != 2 ||
                !Field(CardId.Selande) || !Field(CardId.Daneen) || Enemy.GetMonsterCount() != 1 ||
                offered.Any(c => c.IsCode(CardId.Evolved)) || Bot.LifePoints <= 2000 ||
                DefaultCheckWhetherCardIdIsNegated(CardId.Velox) || !HasVeloxHit()) return false;
            var velox = offered.FirstOrDefault(c => c.IsCode(CardId.Velox));
            var allos = offered.FirstOrDefault(c => c.IsCode(CardId.Allos));
            var blocker = Enemy.GetFaceupMonsters().FirstOrDefault();
            // VELOX must win the battle on its own and leave us a response
            // next turn. Keep a possible lethal ALLOS attack with Daneen's boost.
            return velox?.Data != null && allos?.Data != null && blocker != null && blocker.IsAttack() &&
                blocker.Attack >= 0 && blocker.Attack < velox.Data.Attack &&
                !blocker.IsMonsterInvincible() && !blocker.IsMonsterDangerous() &&
                Enemy.LifePoints > allos.Data.Attack + 400 - blocker.Attack;
        }

        private bool CanFinishWithSecondAllos(IList<ClientCard> offered)
        {
            // Daneen plus a spare Partner leaves Squad attacking. Count the
            // new ALLOS at printed ATK, even if the Graveyard boost fails.
            var link = Duel.GetCurrentSolvingChainInfo();
            if (Duel.Player != 0 || Duel.Turn != 2 || Duel.Phase != DuelPhase.Main1 ||
                Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || partnerActivated || directAttackBlocked ||
                Enemy.GetMonsterCount() != 0 || Enemy.GetSpellCount() != 0 || Bot.GetMonsterCount() != 4 ||
                link == null || link.ActivatePlayer != 0 || link.ActivateLocation != CardLocation.MonsterZone ||
                link.ActivateDescription != Util.GetStringId(CardId.Daneen, 1) || Duel.IsCurrentSolvingChainNegated() ||
                Bot.Hand.Count(c => c.IsCode(CardId.Partner)) < 2 || Bot.Hand.Any(IsDinosaur)) return false;
            var attackers = Bot.GetFaceupMonsters().Where(c => c.IsAttack() && !c.Attacked &&
                c != allosWithoutAttack && c.Attack > 0).ToList();
            var daneen = link.RelatedCard;
            var squad = attackers.FirstOrDefault(c => c.IsCode(CardId.Squad) && IsDinosaur(c));
            var allos = offered.FirstOrDefault(c => c.IsCode(CardId.Allos));
            var evolved = offered.FirstOrDefault(c => c.IsCode(CardId.Evolved));
            if (attackers.Count != 4 || !attackers.Contains(daneen) || !IsDinosaur(daneen) ||
                !attackers.Any(c => c.IsCode(CardId.Allos)) || !attackers.Any(c => c.IsCode(CardId.Selande)) ||
                squad == null || allos == null || allos.Data == null || evolved == null || evolved.Data == null) return false;
            int current = attackers.Sum(c => c.Attack);
            // Evolved can already finish if the two remaining Dinosaurs
            // gain 400 each. Preserve its Report search in that case.
            int regular = current - daneen.Attack - squad.Attack + evolved.Data.Attack + 800;
            return Enemy.LifePoints > Math.Max(current, regular) &&
                Enemy.LifePoints <= current - daneen.Attack + allos.Data.Attack;
        }

        private IList<ClientCard> SelectFusion(int source, IList<ClientCard> cards)
        {
            var offered = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Extra).ToList();
            bool interruption = Duel.Player == 1 && Bot.LifePoints > 2000 && !Field(CardId.Velox);
            // The Applied excavation happens before its Fusion hits the field.
            // COMPREX needs a later excavation to clear a board.
            bool sweep = source != CardId.Applied && CanPrepareComprex(source == CardId.Report);
            if (source == CardId.Report && CanFuseForSweep()) sweep = true;
            if (source == CardId.Daneen && !Duel.IsCurrentSolvingChainNegated() &&
                (FuseAgainstFullmetal() || ProtectFromDruiswurm() || CanFuseBeforeGraveReport()) &&
                Duel.GetCurrentSolvingChainInfo().ActivateDescription == Util.GetStringId(CardId.Daneen, 1)) sweep = true;
            if (source == CardId.Daneen && squadForComprex != null &&
                CanLeaveSquad(Duel.GetCurrentSolvingChainInfo().RelatedCard, squadForComprex)) sweep = true;
            finishWithSecondAllos = false;
            int primary = CardId.Allos;
            if (sweep) primary = CardId.Comprex;
            else if (interruption) primary = CardId.Velox;
            else if (source == CardId.Daneen && VeloxAfterHandLoss(offered)) primary = CardId.Velox;
            else if (source == CardId.Daneen && DrollRecovery() && !CanLinkWithApplied())
            {
                // No Evolved search. A milled Misc supplies the third body
                // alongside VELOX. Otherwise ALLOS can revive Daneen for I:P.
                bool velox = Bot.LifePoints > 2000 && !Field(CardId.Velox) && offered.Any(c => c.IsCode(CardId.Velox));
                // Applied may already have supplied ALLOS. A second copy
                // shares its battle effect, while VELOX can interrupt next turn.
                bool second = appliedActivated && Bot.HasInMonstersZone(CardId.Allos, faceUp: true) &&
                    !DefaultCheckWhetherCardIdIsNegated(CardId.Velox) && HasVeloxHit();
                primary = velox && (second || CanRecruitWithMisc() || !offered.Any(c => c.IsCode(CardId.Allos)))
                    ? CardId.Velox : CardId.Allos;
            }
            else if (source == CardId.Daneen)
            {
                finishWithSecondAllos = CanFinishWithSecondAllos(offered);
                primary = finishWithSecondAllos ? CardId.Allos : CardId.Evolved;
            }
            else if (source == CardId.Report && finishingReport != null &&
                Duel.GetCurrentSolvingChainInfo().RelatedCard == finishingReport) primary = CardId.Allos;
            else if (Field(CardId.Allos) && !Field(CardId.Velox) && Bot.LifePoints > 2000) primary = CardId.Velox;
            var result = Prefer(offered, 1, 1, primary, source == CardId.Daneen ? CardId.Evolved : CardId.Allos,
                CardId.Allos, CardId.Evolved, CardId.Velox, CardId.Comprex);
            if (result != null)
            {
                fusionLink = Duel.GetCurrentSolvingChainInfo();
                fusionId = result[0].Id;
                selectedMaterials.Clear();
            }
            return result;
        }

        // A single, synchronous search per material prompt. The model contains
        // only observed material properties. The engine can narrow the offer at
        // each SelectUnselect, so never queue a predicted second or third card.
        private struct Material
        {
            public bool Dinosaur;
            public bool Gmx;
            public bool Daneen;
            public bool FromDeck;
            public int Cost;
        }

        private Material ObserveMaterial(ClientCard card, int source)
        {
            bool deck = card.Location == CardLocation.Deck;
            bool field = card.Location == CardLocation.MonsterZone;
            int cost = 8;
            if (source == CardId.Applied)
            {
                // Misc starts the engine. With Partner established, a FIRE
                // revival target is already supplied by the link materials.
                if (card.IsCode(CardId.Misc)) cost = 0;
                else if (fusionId == CardId.Allos && Bot.GetMonsterCount() == 1 &&
                    card.IsCode(CardId.Chairman, CardId.Selande) && PrepareChairman())
                    cost = card.IsCode(CardId.Chairman) ? 1 : 2;
                else if (card.IsCode(Field(CardId.Partner) ? CardId.Chairman : CardId.Selande)) cost = 1;
                else if (card.IsCode(CardId.Raptor)) cost = 2;
                else if (card.IsCode(CardId.Daneen)) cost = 3;
            }
            else if (finishWithSecondAllos && source == CardId.Daneen && fusionId == CardId.Allos &&
                card == fusionLink.RelatedCard && field) cost = 0;
            else if (finishWithSecondAllos && source == CardId.Daneen && fusionId == CardId.Allos &&
                card.Location == CardLocation.Hand && card.IsCode(CardId.Partner, CardId.Chairman))
                cost = card.IsCode(CardId.Partner) ? 1 : 2;
            else if (finishWithSecondAllos && field && card.IsCode(CardId.Squad)) cost = 3;
            else if (source == CardId.Report && fusionId == CardId.Allos &&
                fusionLink.ActivateLocation == CardLocation.SpellZone && CoverPartnerWithReport())
                cost = field && (card.IsCode(CardId.Partner) ||
                    card.IsCode(CardId.Allos) && card.Attack == card.Data.Attack) ? 0 : 30;
            else if (source == CardId.Report && fusionId == CardId.Allos && finishingReport != null &&
                fusionLink.RelatedCard == finishingReport && (partnerActivated
                    ? field && card.IsCode(CardId.Selande) && card.IsDefense() ||
                        card.Location == CardLocation.Hand && card.IsCode(CardId.Daneen)
                    : card.Location == CardLocation.Hand && card.IsCode(CardId.Misc, CardId.Chairman))) cost = 0;
            else if (source == CardId.Daneen && fusionId == CardId.Comprex && ProtectFromDruiswurm())
                cost = field && card.IsCode(CardId.Partner) ? 0 : field && IsDinosaur(card) ? 8 : 30;
            // Saving ALLOS is worth more than the non-Dinosaur cost for Partner.
            else if (source == CardId.Daneen && fusionId == CardId.Comprex && FuseAgainstFullmetal())
                cost = field && card.IsCode(CardId.Daneen, CardId.Partner) ? 0 :
                    field && card.IsCode(CardId.Allos) ? 12 : 30;
            else if (field && card.IsCode(CardId.Misc) && source == CardId.Daneen &&
                fusionId == CardId.Comprex && partnerActivated && Hand(CardId.Raptor) && BothDragonsProtected())
                cost = 2;
            else if (card == squadForComprex && source == CardId.Daneen && fusionId == CardId.Comprex) cost = 30;
            else if (deck) cost = card.IsCode(CardId.Squad) ? 0 : 1;
            else if (card.IsExtraCard()) cost = Util.IsChainTarget(card) ? 3 : 30;
            // Spend the temporary Daneen before the permanent Oviraptor.
            else if (field && card.IsCode(CardId.Daneen) && source == CardId.Daneen &&
                fusionId == CardId.Velox && appliedActivated && miscBanishUsed && DrollRecovery()) cost = 1;
            else if (field && card.IsCode(CardId.Squad, CardId.Daneen, CardId.Raptor)) cost = 2;
            else if (savedNormalWithMisc && source == CardId.Daneen && fusionId == CardId.Evolved &&
                card.IsCode(CardId.Raptor)) cost = 4;
            else if (card.IsCode(CardId.Daneen, CardId.Raptor, CardId.Misc)) cost = 5;
            else if (fusionId == CardId.Allos && source == CardId.Daneen &&
                card.Location == CardLocation.Hand && card.IsCode(CardId.Selande) && KeepPartnerForMax()) cost = 11;
            else if (card.IsCode(CardId.Partner, CardId.Selande)) cost = 12;
            bool dinosaur = IsDinosaur(card);
            // Three actual Dinosaurs grant targeting protection. Prefer the
            // changed Squad over an ordinary one without spending a fourth card.
            if (fusionId == CardId.Comprex && !dinosaur) cost += 6;
            return new Material
            {
                Dinosaur = dinosaur,
                Gmx = card.HasSetcode(0x1dd),
                Daneen = card.CurrentCode == CardId.Daneen,
                FromDeck = deck,
                Cost = cost
            };
        }

        private static bool MatchesFusion(Material[] group, int target)
        {
            // A changed Squad or an existing GMX Fusion may serve either
            // role, but the other Dinosaur must be a different instance.
            for (int i = 0; i < group.Length; i++)
            {
                if (!(target == CardId.Evolved ? group[i].Daneen : group[i].Gmx)) continue;
                bool valid = true;
                for (int j = 0; j < group.Length; j++)
                    if (i != j && !group[j].Dinosaur) valid = false;
                if (valid) return true;
            }
            return false;
        }

        private sealed class MaterialSearch
        {
            private readonly Material[] offers;
            private readonly Material[] group;
            private readonly int[] picks;
            private readonly int target;
            private readonly int deckLimit;
            private readonly CancellationToken cancellation;
            private readonly long deadline;
            private int bestCost = int.MaxValue;
            private int remaining = 512;
            public int[] Best;

            public MaterialSearch(Material[] offers, Material[] fixedCards, int target, int deckLimit,
                CancellationToken cancellation, long deadline)
            {
                this.offers = offers;
                this.target = target;
                this.deckLimit = deckLimit;
                this.cancellation = cancellation;
                this.deadline = deadline;
                group = new Material[target == CardId.Comprex ? 3 : 2];
                fixedCards.CopyTo(group, 0);
                picks = new int[group.Length - fixedCards.Length];
                Visit(0, 0, fixedCards.Count(c => c.FromDeck), 0);
            }

            private void Visit(int start, int depth, int deck, int cost)
            {
                if (deck > deckLimit || cost >= bestCost) return;
                if (depth == picks.Length)
                {
                    if (!MatchesFusion(group, target)) return;
                    bestCost = cost;
                    Best = (int[])picks.Clone();
                    return;
                }
                for (int i = start; i < offers.Length; i++)
                {
                    if (remaining-- <= 0 || cancellation.IsCancellationRequested || Stopwatch.GetTimestamp() >= deadline) return;
                    picks[depth] = i;
                    var next = offers[i];
                    group[group.Length - picks.Length + depth] = next;
                    Visit(i + 1, depth + 1, deck + (next.FromDeck ? 1 : 0), cost + next.Cost);
                }
            }
        }

        private IList<ClientCard> SelectMaterials(int source, IList<ClientCard> cards, int min, int max, bool cancelable)
        {
            if (fusionLink == null || fusionLink != Duel.GetCurrentSolvingChainInfo()) return null;
            // Partner fills the GMX role. Include the third Dinosaur for
            // protection and leave no weaker attacker exposed.
            if (min == 0 && max == 1 && cancelable && source == CardId.Daneen &&
                fusionId == CardId.Comprex && fusionLink.ActivatePlayer == 0 &&
                fusionLink.ActivateLocation == CardLocation.MonsterZone &&
                fusionLink.ActivateDescription == Util.GetStringId(CardId.Daneen, 1) &&
                selectedMaterials.Count == 3 && ProtectFromDruiswurm() &&
                selectedMaterials.Any(c => c.IsCode(CardId.Partner)) && selectedMaterials.Count(IsDinosaur) == 2)
            {
                var third = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone &&
                    Bot.GetFaceupMonsters().Contains(c) && IsDinosaur(c) && !selectedMaterials.Contains(c));
                if (third != null)
                {
                    selectedMaterials.Add(third);
                    return new[] { third };
                }
            }
            // Only a fourth Dinosaur grants COMPREX its two extra attacks.
            // Keep Misc in hand even when it precedes the spare Raptor.
            if (min == 0 && max == 1 && cancelable && source == CardId.Daneen &&
                fusionId == CardId.Comprex && fusionLink.ActivatePlayer == 0 &&
                fusionLink.ActivateLocation == CardLocation.MonsterZone &&
                fusionLink.ActivateDescription == Util.GetStringId(CardId.Daneen, 1) &&
                selectedMaterials.Count == 3 && partnerActivated && Duel.MainPhase != null && Duel.MainPhase.CanBattlePhase &&
                Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Partner) && c.IsAttack() && !c.Attacked) &&
                !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone) &&
                selectedMaterials.All(c => c.Controller == 0 && c.Location == CardLocation.MonsterZone && IsDinosaur(c)) &&
                selectedMaterials.Any(c => c.IsCode(CardId.Raptor, CardId.Misc)) &&
                selectedMaterials.Any(c => c.IsCode(CardId.Squad)) &&
                selectedMaterials.Any(c => c.IsCode(CardId.Daneen)) &&
                BothDragonsProtected(allowDruiswurm: true))
            {
                var fourth = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand &&
                    c.IsCode(CardId.Raptor) && IsDinosaur(c) && !selectedMaterials.Contains(c));
                if (fourth != null)
                {
                    selectedMaterials.Add(fourth);
                    return new[] { fourth };
                }
            }
            if (min == 0 && cancelable) return new List<ClientCard>();
            if (min < 1 || min > max) return null;
            int count = fusionId == CardId.Comprex ? 3 : 2;
            if (selectedMaterials.Count + min > count) return null;
            const int milliseconds = 30;
            long deadline = Stopwatch.GetTimestamp() + milliseconds * Stopwatch.Frequency / 1000;
            using (var budget = new CancellationTokenSource(milliseconds))
            {
                int limit = source == CardId.Applied ? count : source == CardId.Report && Enemy.GetMonsterCount() > 0 ? 1 : 0;
                var fixedCards = selectedMaterials.Select(c => ObserveMaterial(c, source)).ToArray();
                bool allowDeck = fixedCards.Count(c => c.FromDeck) < limit;
                var offers = cards.Where(c => c.Controller == 0 && !selectedMaterials.Contains(c) &&
                    (source == CardId.Applied ? c.Location == CardLocation.Deck :
                        c.Location == CardLocation.Hand || c.Location == CardLocation.MonsterZone ||
                        allowDeck && c.Location == CardLocation.Deck && c.HasSetcode(0x1dd)))
                    .Distinct().Take(40).Select(c => new { Card = c, State = ObserveMaterial(c, source) })
                    .OrderBy(o => o.State.Cost).ToList();
                var search = new MaterialSearch(offers.Select(o => o.State).ToArray(),
                    fixedCards, fusionId, limit, budget.Token, deadline);
                // Some scripts offer only one role at a time. Never manufacture
                // a missing card. The next prompt will supply its own choices.
                if (search.Best == null && min > 1) return null;
                var result = search.Best == null ? offers.Take(1).Select(o => o.Card).ToList()
                    : search.Best.Take(min).Select(i => offers[i].Card).ToList();
                if (result.Count != min) return null;
                selectedMaterials.AddRange(result);
                return result;
            }
        }

        protected override IList<ClientCard> SelectRoute(int source, IList<ClientCard> cards,
            int min, int max, int hint, bool cancelable)
        {
            if (source == CardId.Masquerena && hint == HintMsg.SpSummon)
            {
                var summon = Prefer(cards, min, max, CardId.LittleKnight);
                if (summon != null) pendingMasquerena = RouteLink().RelatedCard;
                return summon;
            }
            // Only own the resolution prompts of this link. Cost/target
            // selections may arrive with an earlier card still on the chain.
            if (Duel.GetCurrentSolvingChainInfo() == null) return null;
            if (source == CardId.Selande)
            {
                if (hint == HintMsg.Disable)
                {
                    var choices = cards.Where(CanDisable).ToList();
                    if (min == 1 && max == 1 && RouteLink().ActivateDescription == Util.GetStringId(CardId.Selande, 2) &&
                        !Duel.IsCurrentSolvingChainNegated() && Field(CardId.Partner) && CanRemoveLastFullmetal())
                    {
                        var maxTrap = choices.FirstOrDefault(c => c.IsCode(CardId.MaxMetalmorph) &&
                            c.Location == CardLocation.SpellZone && c.EquipTarget != null &&
                            Enemy.GetFaceupMonsters().Contains(c.EquipTarget) && ShieldedFullmetal(c.EquipTarget));
                        if (maxTrap != null) return new[] { maxTrap };
                    }
                    var equip = min == 1 && max == 1 ? MaxForAllos(choices) : null;
                    if (equip != null) return new[] { equip };
                    var blocker = min == 1 && max == 1 ? SpellNegateBeforeClear(choices) : null;
                    if (blocker != null) return new[] { blocker };
                    return Threat(choices, min, max);
                }
                if (hint == HintMsg.SpSummon)
                {
                    if (min <= 1 && max == 1 && (NeedSecondDaneen() || FuseAgainstFullmetal()))
                    {
                        var daneen = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Deck &&
                            c.IsCode(CardId.Daneen));
                        if (daneen != null) return new[] { daneen };
                    }
                    return Prefer(cards, min, max, Field(CardId.Daneen) ? CardId.Squad : CardId.Daneen,
                        CardId.Squad, CardId.Chairman);
                }
            }
            if (source == CardId.Daneen && hint == HintMsg.AddToHand)
            {
                if (!Hand(CardId.Squad) && (CanSearchForSweep() || CanConvertForSweep()))
                    return Prefer(cards, min, max, CardId.Squad, CardId.Partner);
                if (partnerActivated && Field(CardId.Partner) && CanRecoverThroughChairman())
                    return Prefer(cards, min, max, CardId.Chairman, CardId.Squad, CardId.Partner);
                if (min == 1 && max == 1 && SeekChairman())
                {
                    var chairman = cards.FirstOrDefault(c => c.Controller == 0 &&
                        c.Location == CardLocation.Deck && c.IsCode(CardId.Chairman));
                    if (chairman != null) return new[] { chairman };
                }
                if (RecruitedBeforeNormal())
                    return Prefer(cards, min, max, CardId.Partner, CardId.Selande, CardId.Squad);
                // Both Partner and ALLOS can recruit Daneen without using
                // the Normal Summon. Selande can then recruit Squad.
                if (!normalSpent && !Field(CardId.Selande) && !Field(CardId.Raptor) && !Hand(CardId.Selande)
                    && (Bot.Banished.Any(c => c.IsCode(CardId.Misc)) ||
                        (Field(CardId.Partner) || appliedActivated && allosWithoutAttack != null && Bot.GetMonsterCount() == 2) &&
                        !Hand(CardId.Raptor) && Bot.HasInDeck(CardId.Squad) && !DefaultCheckWhetherCardIdIsNegated(CardId.Selande)))
                    return Prefer(cards, min, max, CardId.Selande, CardId.Squad, CardId.Partner);
                if (Field(CardId.Raptor) && !Field(CardId.Selande) && !Hand(CardId.Partner) && !partnerActivated)
                    return Prefer(cards, min, max, CardId.Partner, CardId.Squad, CardId.Chairman);
                return Prefer(cards, min, max, Hand(CardId.Squad) || Field(CardId.Squad) ? CardId.Partner : CardId.Squad,
                    CardId.Chairman, CardId.Partner);
            }
            if ((source == CardId.Evolved || source == CardId.Selande) && hint == HintMsg.AddToHand)
            {
                if (source == CardId.Evolved && !HaveBackrow(CardId.Report) && CanUseSweepSpell() && CanFuseForSweep())
                    return Prefer(cards, min, max, CardId.Report, CardId.Applied, CardId.Partner);
                if (!appliedActivated && !HaveBackrow(CardId.Applied) && CanExcavate())
                {
                    // Partner revives the Normal Summoned Daneen for its unused
                    // search. Chairman supplies Applied for the Sheep summon.
                    if (source == CardId.Evolved && !partnerActivated && Grave(CardId.Daneen) &&
                        !DefaultCheckWhetherCardIdIsNegated(CardId.Partner) && CanRecoverThroughChairman())
                        return Prefer(cards, min, max, CardId.Partner, CardId.Applied, CardId.Report);
                    if (source == CardId.Evolved && KeepEvolvedForBattle(RouteLink().RelatedCard))
                        return Prefer(cards, min, max, CardId.Report, CardId.Applied, CardId.Partner);
                    return Prefer(cards, min, max, CardId.Applied, CardId.Report, CardId.Partner);
                }
                if (source == CardId.Evolved && Field(CardId.Allos) && Field(CardId.Selande)
                    && !partnerActivated && !Hand(CardId.Partner) && Bot.HasInExtra(CardId.Sheep))
                {
                    // Neither diagonal of a Sheep in the Extra Monster Zone
                    // reaches zone 1 or 3. Keep Report if Partner would stall.
                    if (Duel.Player == 0 && Duel.Turn == 1 && appliedActivated && Bot.GetMonsterCount() == 3 &&
                        !HaveBackrow(CardId.Report) && !HasPartnerFollowUp() &&
                        Bot.GetFaceupMonsters().Any(c => c.IsCode(CardId.Allos) && (c.Sequence == 1 || c.Sequence == 3)))
                        return Prefer(cards, min, max, CardId.Report, CardId.Partner);
                    return Prefer(cards, min, max, CardId.Partner, CardId.Report);
                }
                return Prefer(cards, min, max, HaveBackrow(CardId.Report) ? CardId.Partner : CardId.Report,
                    CardId.Partner, CardId.Applied, CardId.Report);
            }
            if (source == CardId.Applied || source == CardId.Report || source == CardId.Daneen)
            {
                if (hint == HintMsg.SpSummon && min <= 1 && max == 1) return SelectFusion(source, cards);
                if (hint == HintMsg.FusionMaterial) return SelectMaterials(source, cards, min, max, cancelable);
                return null;
            }
            if (hint == HintMsg.Destroy || hint == HintMsg.Disable)
                return Threat(cards, min, max) ?? Prefer(cards, min, max, CardId.Wolf, CardId.Selande, CardId.Evolved);
            if (source == CardId.Dig && hint == HintMsg.AddToHand)
                return Prefer(cards, min, max, normalSpent || Field(CardId.Selande) || Field(CardId.Raptor)
                    ? CardId.Misc : CardId.Raptor, CardId.Misc, CardId.Daneen);
            if (source == CardId.Raptor && hint == HintMsg.OperateCard) return Prefer(cards, min, max, CardId.Misc, CardId.Daneen);
            if (source == CardId.Misc && hint == HintMsg.SpSummon && min == 1 && max == 1 &&
                miscForRaptor != null && RouteLink().RelatedCard == miscForRaptor)
            {
                var deck = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Deck).ToList();
                return Prefer(deck, min, max, CardId.Raptor, CardId.Misc, CardId.Daneen);
            }
            if (source == CardId.Misc) return Prefer(cards, min, max, hint == HintMsg.Remove ? CardId.Misc : CardId.Daneen);
            if (source == CardId.Sheep && hint == HintMsg.SpSummon)
            {
                var chairman = min == 1 && max == 1 ? ChairmanForSheep(cards) : null;
                if (chairman != null) return new[] { chairman };
                return Prefer(cards, min, max, Field(CardId.Partner) && Field(CardId.Evolved) ? CardId.Raptor : CardId.Misc,
                    CardId.Misc, CardId.Raptor, CardId.Daneen, CardId.Squad, CardId.Selande);
            }
            if (source == CardId.Partner && hint == HintMsg.SpSummon)
            {
                if (RouteLink().ActivateLocation == CardLocation.Hand)
                    return Prefer(cards, min, max, CardId.Partner, CardId.Daneen, CardId.Selande, CardId.Raptor);
                if (min == 1 && max == 1 && RouteLink().ActivateLocation == CardLocation.MonsterZone &&
                    RouteLink().ActivateDescription == Util.GetStringId(CardId.Partner, 1) &&
                    !Duel.IsCurrentSolvingChainNegated() && reportActivated && !squadConversionUsed &&
                    Bot.GetMonsterCount() == 2 && Field(CardId.Partner) && Field(CardId.Allos) &&
                    Grave(CardId.Daneen) && NeedProtectedComprex())
                {
                    var squad = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                        c.IsCode(CardId.Squad) && Bot.Graveyard.Contains(c));
                    if (squad != null) return new[] { squad };
                }
                if (min == 1 && max == 1 && RouteLink().ActivateLocation == CardLocation.MonsterZone &&
                    RouteLink().ActivateDescription == Util.GetStringId(CardId.Partner, 1) &&
                    !Duel.IsCurrentSolvingChainNegated() && Field(CardId.Partner) && CanRemoveLastFullmetal())
                {
                    if (Bot.GetMonsterCount() == 2 && CanBattleLastFullmetal())
                    {
                        var fusion = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                            c.IsCode(CardId.Daneen) && Bot.Graveyard.Contains(c));
                        if (fusion != null) return new[] { fusion };
                    }
                    var researcher = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                        c.IsCode(CardId.Selande) && Bot.Graveyard.Contains(c));
                    if (researcher != null) return new[] { researcher };
                }
                // Blackout removed Partner and ALLOS before the revival.
                // Keep the hand Dinosaur and revive a second one for COMPREX.
                if (min == 1 && max == 1 && RouteLink().ActivateLocation == CardLocation.MonsterZone &&
                    RouteLink().ActivateDescription == Util.GetStringId(CardId.Partner, 1) &&
                    !Duel.IsCurrentSolvingChainNegated() && Bot.Graveyard.Contains(RouteLink().RelatedCard) &&
                    Bot.GetMonsterCount() == 0 && !daneenFusionUsed && !DefaultCheckWhetherCardIdIsNegated(CardId.Daneen) &&
                    Hand(CardId.Daneen) && Hand(CardId.Chairman) && Bot.HasInExtra(CardId.Comprex) && CanSweepWithGraveReport())
                {
                    var revived = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                        c.IsCode(CardId.Daneen) && Bot.Graveyard.Contains(c));
                    if (revived != null) return new[] { revived };
                }
                if (min == 1 && max == 1 && RouteLink().ActivateLocation == CardLocation.MonsterZone &&
                    RouteLink().ActivateDescription == Util.GetStringId(CardId.Partner, 1) &&
                    partnerActivated && Field(CardId.Partner) && Bot.GetMonsterCount() == 3 && CanExtendComprex())
                {
                    var raptor = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                        c.IsCode(CardId.Raptor, CardId.Misc)).OrderByDescending(c => c.IsCode(CardId.Raptor)).FirstOrDefault();
                    if (raptor != null) return new[] { raptor };
                }
                if (min == 1 && max == 1 && RouteLink().ActivateLocation == CardLocation.MonsterZone &&
                    Bot.GetMonsterCount() == 1 && Hand(CardId.Squad) && CanRecoverWithSquad())
                {
                    var daneen = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Removed &&
                        c.IsFaceup() && c.IsCode(CardId.Daneen));
                    if (daneen != null) return new[] { daneen };
                }
                if (Field(CardId.Evolved) && !Field(CardId.Selande) && !Field(CardId.Sheep) && Grave(CardId.Daneen))
                {
                    var spent = cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Grave).ToList();
                    var chairman = spent.FirstOrDefault(c => c.IsCode(CardId.Chairman)) ??
                        cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Hand && c.IsCode(CardId.Chairman));
                    if (min == 1 && max == 1 && chairman != null && CanReviveChairman(chairman))
                        return new[] { chairman };
                    var revived = Prefer(spent, min, max, CardId.Daneen);
                    if (revived != null) return revived;
                }
                if (Field(CardId.Sheep) && Field(CardId.Allos))
                    return Prefer(cards, min, max, CardId.Selande, CardId.Raptor, CardId.Misc, CardId.Daneen);
                // After a board clear, Oviraptor supplies Report's missing
                // Dinosaur even if its own search is negated.
                if (min <= 1 && max == 1 && Duel.Player == 0 && Duel.Turn == 1 && appliedActivated &&
                    !reportActivated && RouteLink().ActivateLocation == CardLocation.MonsterZone &&
                    Bot.HasInMonstersZone(CardId.Partner, faceUp: true) && CanSetUpVelox(false) &&
                    !Bot.Hand.Concat(Bot.GetFaceupMonsters()).Any(IsDinosaur))
                {
                    var raptor = cards.FirstOrDefault(c => c.Controller == 0 && c.Location == CardLocation.Grave &&
                        c.IsCode(CardId.Raptor));
                    if (raptor != null) return new[] { raptor };
                }
            }
            // After a stopped Selande, Partner can bring out Oviraptor
            // instead of a duplicate Selande and restart through Misc.
            if (source == CardId.Partner && Field(CardId.Partner) &&
                (CanExtendDolkka() || Field(CardId.Selande) && !Field(CardId.Evolved) && !Field(CardId.Allos) &&
                    !Field(CardId.Daneen) && Searchable(CardId.Misc) && Bot.HasInDeck(CardId.Daneen)) &&
                cards.Any(c => c.Controller == 0 && c.IsCode(CardId.Raptor)))
                return Prefer(cards, min, max, CardId.Raptor);
            // Applied may have sent Selande to the Grave after Partner's
            // revival. With a Dinosaur in hand, Report stays live even after
            // I:P consumes both Fusions. Wolf can still recover Partner.
            if (source == CardId.Princess && hint == HintMsg.SpSummon && CanReviveForReport())
                return Prefer(cards, min, max, CardId.Selande, CardId.Partner, CardId.Misc, CardId.AshBlossomJoyousSpring);
            if (source == CardId.Princess || source == CardId.Wolf)
                return Prefer(cards, min, max, partnerActivated ? CardId.Partner : CardId.Selande,
                    CardId.Selande, CardId.Partner, CardId.Misc, CardId.AshBlossomJoyousSpring);
            if (source == CardId.Partner && hint == HintMsg.SpSummon)
                return Prefer(cards, min, max, CardId.Selande, CardId.Daneen, CardId.Raptor, CardId.Misc, CardId.Chairman);
            if (source == CardId.Allos && hint == HintMsg.SpSummon) return ReviveWithAllos(cards, min, max);
            return null;
        }
    }
}
