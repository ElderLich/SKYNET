using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI.Decks
{
    // RDA-first boundaries: Capture observes, FindMaterialPlan predicts a bounded
    // immediate transition, and handlers accept only the server's current offer.
    // Plans never modify Duel and are recomputed after every response/interrupt.
    [Deck("DestinyBoard", "AI_DestinyBoard")]
    public class DestinyBoardExecutor : DefaultExecutor
    {
        internal override string DefaultDeckFile
        {
            get
            {
                return NamedCard.Get(CardId.KaDiabound) != null
                    && NamedCard.Get(CardId.SpiralWave) != null
                    && NamedCard.Get(CardId.ShadowCamouflage) != null
                    ? Deck : Deck + "_Standard";
            }
        }

        public static class CardId
        {
            // Monsters
            public const int TourGuide = 10802915; // Tour Guide From the Underworld
            public const int Rhino = 81035362; // Fiendish Rhino Warrior
            public const int Octhros = 58616392; // Doomdog Octhros
            public const int Ruler = 90249148; // Dark Necrofear, the Ruler of Demise (Overframe 90249149)
            public const int Zorc = 73320394; // Dark Lord Zorc
            public const int KaDiabound = 100280001; // Ka Diabound
            public const int Necrofear = 31829185; // Dark Necrofear
            public const int Curse = 14509651; // Curse Necrofear
            public const int Banishment = 51993760; // Dark Spirit of Banishment
            public const int Malice = 87988305; // Dark Spirit of Malice

            // Spell Cards
            public const int Mastery = 14386013; // Dark Spirit's Mastery
            public const int Sanctuary = 16625614; // Dark Sanctuary
            public const int I = 31893528; // Spirit Message "I"
            public const int N = 67287533; // Spirit Message "N"
            public const int A = 94772232; // Spirit Message "A"
            public const int L = 30170981; // Spirit Message "L"
            public const int Charity = 79571449; // Graceful Charity
            public const int Pot = 55144522; // Pot of Greed
            public const int Reborn = 83764718; // Monster Reborn

            // Trap Cards
            public const int Board = 94212438; // Destiny Board
            public const int Sentence = 40771118; // Sentence of Doom
            public const int Shield = 8324284; // Spirit Shield
            public const int SpiralWave = 100280007; // Spiral Wave
            public const int ShadowCamouflage = 100280008; // Shadow Camouflage
            public const int Judgment = 41420027; // Solemn Judgment

            // Extra Deck
            public const int Cherubini = 58699500; // Cherubini, Ebon Angel of the Burning Abyss
            public const int Muckraker = 71607202; // Muckraker From the Underworld
            public const int Dharc = 8264361; // Dharc the Dark Charmer, Gloomy
            public const int Phoenix = 2857636; // Knightmare Phoenix
            public const int Unicorn = 38342335; // Knightmare Unicorn
            public const int Rage = 21419436; // Unchained Soul of Abominable Rage
            public const int Abomination = 29479265; // Unchained Abomination (Overframe 29479266)
            public const int Goddess = 98127546; // Underworld Goddess of the Closed World (Overframe 98127547)
            public const int Darius = 51497409; // D/D/D Stone King Darius
            public const int Machinex = 46593546; // D/D/D Deviser King Deus Machinex
            public const int Dingirsu = 93854893; // Dingirsu, the Orcust of the Evening Star
            public const int Hope = 63767246; // Number 38: Hope Harbinger Dragon Titanic Galaxy
            public const int LittleKnight = 29301450; // S:P Little Knight

            // Other card references
            public const int Crow = 24508238; // D.D. Crow
            public const int Foolish = 81439173; // Foolish Burial
            public const int MagicCylinder = 62279055; // Magic Cylinder
            public const int Swords = 72302403; // Swords of Revealing Light
            public const int Terraforming = 73628505; // Terraforming
            public const int AltergeistProtocol = 27541563; // Altergeist Protocol
            public const int Hexstia = 1508649; // Altergeist Hexstia
            public const int Kycoo = 88240808; // Kycoo the Ghost Destroyer
            public const int VanitysEmptiness = 5851097; // Vanity's Emptiness
            public const int SoulDrain = 73599290; // Soul Drain
            public const int GravityBind = 85742772; // Gravity Bind
            public const int MaskOfTheAccursed = 56948373; // Mask of the Accursed
            public const int ElectromagneticTurtle = 34710660; // Electromagnetic Turtle
            public const int SpiritualSwords = 78625592; // Spiritual Swords of Revealing Light
            public const int TasukeKnight = 86039057; // Tasuke Knight
            public const int NecroGardna = 4906301; // Necro Gardna
            public const int TriEyedDice = 27660735; // Speedroid Tri-Eyed Dice
            public const int BaconSaver = 82593786; // Bacon Saver
            public const int RainbowKuriboh = 2830693; // Rainbow Kuriboh
            public const int ShadowVeil = 77462146; // The Phantom Knights of Shadow Veil
            public const int Waboku = 12607053; // Waboku
            public const int ThreateningRoar = 36361633; // Threatening Roar
            public const int MessengerOfPeace = 44656491; // Messenger of Peace
            public const int TheDarkDoor = 30606547; // The Dark Door
            public const int GhostrickMansion = 99795159; // Ghostrick Mansion
        }

        private static readonly int[] Letters = { CardId.I, CardId.N, CardId.A, CardId.L };
        private static readonly int[] ExtraIds = { CardId.Cherubini, CardId.Darius, CardId.Machinex, CardId.Dingirsu,
            CardId.Hope, CardId.Goddess, CardId.Dharc, CardId.LittleKnight, CardId.Phoenix, CardId.Unicorn,
            CardId.Rage, CardId.Abomination, CardId.Muckraker };
        private readonly HashSet<long> _used = new HashSet<long>();
        private readonly Dictionary<ClientCard, int> _boardProgress = new Dictionary<ClientCard, int>();
        private readonly HashSet<ClientCard> _muckrakerSummoned = new HashSet<ClientCard>();
        private readonly HashSet<ClientCard> _temporaryControl = new HashSet<ClientCard>();
        private readonly HashSet<ClientCard> _camouflageUsed = new HashSet<ClientCard>();
        private readonly HashSet<ClientCard> _attackOrders = new HashSet<ClientCard>();
        private readonly List<ClientCard> _materials = new List<ClientCard>();
        private readonly HashSet<int> _failedExtraSummons = new HashSet<int>();
        private int _acceptedId;
        private int _acceptedDescription;
        private int _pendingSummon;
        private int _replacementId;
        private bool _fiendLock;
        private bool _kaLock;
        private bool _noDirectAttack;
        private bool _normalUsed;
        private bool _battleFinishBlocked;
        private int _reservedAttackNegates;
        private bool _intentionalRulerDestruction;
        private ClientCard _zorcSelected;
        private ChainInfo _waveRevival;

        public DestinyBoardExecutor(GameAI ai, Duel duel) : base(ai, duel)
        {
            AddExecutor(ExecutorType.Activate, CardId.Malice, RescueWaveTarget);
            AddExecutor(ExecutorType.Activate, CardId.Shield, ProtectSecondAttack);
            AddExecutor(ExecutorType.Activate, CardId.Judgment, ProtectSecondAttack);
            AddExecutor(ExecutorType.Activate, CardId.ShadowCamouflage, CamouflageEffect);
            AddExecutor(ExecutorType.Activate, CardId.Judgment, JudgmentEffect);
            AddExecutor(ExecutorType.Activate, CardId.Sentence, SentenceEffect);
            AddExecutor(ExecutorType.Activate, CardId.Shield, FreeLastShieldSlot);
            AddExecutor(ExecutorType.Activate, CardId.Board, BoardEffect);
            AddExecutor(ExecutorType.Activate, CardId.Shield, ShieldEffect);
            AddExecutor(ExecutorType.Activate, CardId.Banishment, SpiritEffect);
            AddExecutor(ExecutorType.Activate, CardId.Malice, SpiritEffect);
            foreach (int id in ExtraIds) AddExecutor(ExecutorType.Activate, id, ExtraEffect);
            AddExecutor(ExecutorType.Activate, CardId.Pot, DrawEffect);
            AddExecutor(ExecutorType.Activate, CardId.Charity, DrawEffect);
            AddExecutor(ExecutorType.Activate, CardId.Sanctuary, SanctuaryEffect);
            AddExecutor(ExecutorType.Activate, CardId.Mastery, MasteryEffect);
            AddExecutor(ExecutorType.Activate, CardId.Octhros, AlwaysEffect);
            AddExecutor(ExecutorType.Activate, CardId.Rhino, RhinoEffect);
            AddExecutor(ExecutorType.Activate, CardId.TourGuide, () => MonsterRoom && AlwaysEffect());
            AddExecutor(ExecutorType.Activate, CardId.Zorc, ZorcEffect);
            AddExecutor(ExecutorType.Activate, CardId.Foolish, FoolishEffect);
            AddExecutor(ExecutorType.Activate, CardId.SpiralWave, SpiralWaveEffect);
            AddExecutor(ExecutorType.Activate, CardId.KaDiabound, KaEffect);
            AddExecutor(ExecutorType.GoToBattlePhase, BattleBeforeRuler);
            AddExecutor(ExecutorType.Activate, CardId.Ruler, RulerEffect);
            AddExecutor(ExecutorType.Activate, CardId.Curse, CurseEffect);
            AddExecutor(ExecutorType.Activate, CardId.Necrofear, AlwaysEffect);
            AddExecutor(ExecutorType.Summon, CardId.TourGuide, NormalSummon);
            AddExecutor(ExecutorType.Activate, CardId.Reborn, RebornEffect);
            AddExecutor(ExecutorType.Summon, CardId.Rhino, NormalSummon);
            AddExecutor(ExecutorType.Summon, CardId.Octhros, NormalSummon);
            AddExecutor(ExecutorType.Summon, CardId.Banishment, NormalSummon);
            AddExecutor(ExecutorType.Summon, CardId.Malice, NormalSummon);
            foreach (int id in ExtraIds) AddExecutor(ExecutorType.SpSummon, id, ExtraSummon);
            AddExecutor(ExecutorType.SpSummon, CardId.Necrofear, NecrofearSummon);
            AddExecutor(ExecutorType.SpellSet, SetBackrow);
            AddExecutor(ExecutorType.Repos, Reposition);
        }

        private static bool IsLetter(ClientCard c) { return c != null && Letters.Contains(c.Id); }
        private static bool IsBoardPiece(ClientCard c) { return c != null && (c.Id == CardId.Board || IsLetter(c)); }
        private static bool IsFiend(ClientCard c) { return c != null && (c.Race != 0 ? c.HasRace(CardRace.Fiend) : c.Data != null && c.Data.Race == (int)CardRace.Fiend); }
        private static bool IsEffect(ClientCard c) { return c != null && (c.Type != 0 ? c.HasType(CardType.Effect) : c.Data != null && (c.Data.Type & (int)CardType.Effect) != 0); }
        private static int Level(ClientCard c) { return c.Level != 0 ? c.Level : c.Data != null ? c.Data.Level : 0; }
        private bool HasHand(int id) { return Bot.Hand.Any(c => c.IsCode(id)); }
        private bool HasMonster(int id) { return Bot.MonsterZone.Any(c => c != null && c.IsCode(id) && c.IsFaceup()); }
        private bool HasBackrow(int id) { return Bot.SpellZone.Any(c => c != null && c.IsCode(id) && c.IsFaceup() && !c.IsDisabled()); }
        private bool HasBoard { get { return HasBackrow(CardId.Board); } }
        private int FreeMonsters { get { return Bot.MonsterZone.Take(5).Count(c => c == null); } }
        private int FreeBackrow { get { return Bot.SpellZone.Take(5).Count(c => c == null); } }
        private int GraveFiends { get { return Bot.Graveyard.Count(IsFiend); } }
        private int LetterCount { get { return Bot.GetMonsters().Concat(Bot.GetSpells()).Where(c => IsLetter(c) && c.IsFaceup()).Select(c => c.Id).Distinct().Count(); } }
        private bool OnFieldLetter(int id) { return Bot.GetMonsters().Concat(Bot.GetSpells()).Any(c => c.IsCode(id) && c.IsFaceup()); }
        private bool IsNaturallyDue(int id)
        {
            foreach (ClientCard board in Bot.GetSpells().Where(c => c.Id == CardId.Board && c.IsFaceup()))
            {
                int progress;
                _boardProgress.TryGetValue(board, out progress);
                if (progress < Letters.Length && Letters[progress] == id) return true;
            }
            return false;
        }
        private bool CanAccelerate()
        {
            return HasBoard && Letters.Any(id => !OnFieldLetter(id) && (LetterCount == 3 || !IsNaturallyDue(id))
                && (HasHand(id) || Bot.HasInDeck(id) || Bot.Graveyard.Any(c => c.Id == id)));
        }
        private bool Used(int id, int effect) { return _used.Contains(((long)id << 4) | (uint)effect); }
        private int EffectIndex(int id, int desc)
        {
            for (int i = 0; i < 8; i++) if (desc == Util.GetStringId(id, i)) return i;
            return -1;
        }
        private bool Accept(int effect)
        {
            _acceptedId = Card.Id;
            _acceptedDescription = ActivateDescription;
            if (effect >= 0) _used.Add(((long)Card.Id << 4) | (uint)effect);
            Logger.DebugWriteLine("[DestinyBoard] accept " + Card.Id + " effect=" + effect + " location=" + Card.Location);
            return true;
        }
        private int PromptSource()
        {
            if (_replacementId != 0) return _replacementId;
            ChainInfo solving = Duel.GetCurrentSolvingChainInfo();
            if (solving != null) return solving.ActivatePlayer == 0 ? solving.ActivateId : 0;
            if (_acceptedId != 0) return _acceptedId;
            ClientCard chain = Duel.GetCurrentChainCard();
            if (chain != null) return chain.Controller == 0 ? chain.Id : 0;
            return _pendingSummon;
        }
        private int PromptDescription()
        {
            ChainInfo solving = Duel.GetCurrentSolvingChainInfo();
            if (solving != null) return solving.ActivateDescription;
            if (_acceptedId != 0) return _acceptedDescription;
            ChainInfo chain = Duel.CurrentChainInfo.LastOrDefault();
            return chain == null ? -1 : chain.ActivateDescription;
        }

        public override bool OnSelectHand() { return true; }
        private bool AlwaysEffect() { return Accept(EffectIndex(Card.Id, ActivateDescription)); }
        private static bool AttackTrap(ChainInfo link)
        {
            return link.ActivatePlayer == 1 && link.IsActivateCode(_CardId.DimensionalPrison, _CardId.SakuretsuArmor, CardId.MagicCylinder);
        }
        private bool ProtectSecondAttack()
        {
            // Dodging with Camouflage cancels the current attack. Preserve
            // both hits only when the second one is needed to finish now.
            ClientCard attacker = Bot.BattlingMonster;
            ChainInfo trap = Duel.CurrentChainInfo.LastOrDefault();
            if (!BattleWindow || Duel.Player != 0 || attacker == null || !_attackOrders.Contains(attacker)
                || trap == null || !AttackTrap(trap) || !trap.Targets.Contains(attacker)
                || Duel.NegatedChainIndexList.Contains(Duel.CurrentChainInfo.Count)
                || Card.Location != CardLocation.SpellZone || DefaultTrapWillBeNegated(Card)
                || !CamouflageBody(attacker) || DefaultCheckWhetherCardIsNegated(attacker)
                || HasDirectLethal(0, true) || !HasDirectLethal(attacker.Data.Attack, true) || !CamouflageLethal()) return false;
            if (Card.Id == CardId.Shield)
                return Card.IsFaceup() && trap.IsActivateCode(_CardId.SakuretsuArmor)
                    && ActivateDescription == Util.GetStringId(CardId.Shield, 1)
                    && Bot.Graveyard.Any(c => IsFiend(c) || c.HasRace(CardRace.Zombie)) && ShieldEffect();
            return JudgmentEffect();
        }
        private bool JudgmentEffect()
        {
            if (Duel.CurrentChain.Count > 0) return Duel.LastChainPlayer == 1 && Accept(-1);
            return (Duel.SummoningCards.Any(c => c.Controller == 1) || Duel.Player == 1) && Accept(-1);
        }
        private bool DrawEffect()
        {
            int draw = Card.Id == CardId.Pot ? 2 : 3;
            return Bot.Deck.Count >= draw && DefaultCheckWhetherBotCanDraw() && !Card.IsDisabled() && Accept(-1);
        }
        private bool SanctuaryEffect()
        {
            if (Card.Location == CardLocation.SpellZone && Card.IsFaceup()) return Accept(-1);
            return !HasBackrow(CardId.Sanctuary) && Accept(-1);
        }
        private bool BoardEffect()
        {
            if (Card.IsFacedown() || Card.Location == CardLocation.Hand)
                return !HasBoard && Accept(-1);
            return Accept(-1);
        }
        private bool SentenceEffect()
        {
            if (Card.IsFacedown()) return HasBoard && Accept(-1);
            if (Used(CardId.Sentence, 0)) return false;
            int effect = EffectIndex(Card.Id, ActivateDescription);
            if (effect == 1)
                return CanAccelerate() && Accept(0);
            if (effect == 0)
            {
                // Placement is normally more valuable; recovery is for a spent or
                // currently unavailable letter package, and never with zero names.
                if (!HasBoard && LetterCount == 0) return false;
                bool canAdvance = CanAccelerate();
                return !canAdvance && Bot.Graveyard.Concat(Bot.Banished).Any(IsFiend) && Accept(0);
            }
            return false;
        }
        private bool TrapSuppressed(ClientCard trap = null)
        {
            return DefaultCheckWhetherCardIsNegated(trap ?? Card)
                || Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && c.Id == _CardId.RoyalDecreel && !c.IsDisabled())
                || Bot.GetMonsters().Concat(Enemy.GetMonsters()).Any(c => c.IsFaceup() && c.Id == (int)Enums.Floodgate.Jinzo && !c.IsDisabled());
        }
        private int DirectDamage(ClientCard attacker, int life)
        {
            if (life < Enemy.LifePoints && (Bot.HasInSpellZone(_CardId.ChickenGame, true, true)
                || Enemy.HasInSpellZone(_CardId.ChickenGame, true, true))) return 0;
            if (!attacker.HasSetcode(0x8d) && (Bot.HasInSpellZone(CardId.GhostrickMansion, true, true)
                || Enemy.HasInSpellZone(CardId.GhostrickMansion, true, true)))
                return attacker.Attack / 2;
            return attacker.Attack;
        }
        private bool LethalDirectAttack(ClientCard attacker)
        {
            return Bot.LifePoints > 0 && DirectDamage(attacker, Bot.LifePoints) >= Bot.LifePoints;
        }
        private bool LastMessageInDanger()
        {
            var threats = Enemy.GetFaceupMonsters().Where(c => c.Id != 0 && c.IsAttack() && c.Attack > 0).ToList();
            if (threats.Any(LethalDirectAttack)) return true;
            if (threats.Count != 2 || Bot.LifePoints <= 0
                || Bot.HasInSpellZone(CardId.TheDarkDoor, true, true)
                || Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true)) return false;
            // Either order is possible. Recheck damage prevention after the
            // first hit. Shield still waits for an actual attack to pay.
            for (int i = 0; i < 2; i++)
            {
                int remaining = Bot.LifePoints - DirectDamage(threats[i], Bot.LifePoints);
                if (DirectDamage(threats[1 - i], remaining) >= remaining) return true;
            }
            return false;
        }
        private bool PrepareShield()
        {
            if (Card.Location != CardLocation.SpellZone || Duel.Player != 1 || Duel.CurrentChain.Count != 0) return false;
            // Shield must be face-up before destruction or attack declaration.
            // The phase can still be BattleStart after the first attack.
            const int battleStart = 0x8, attackDeclaration = 0x1000;
            bool beforeAttack = Duel.Phase == DuelPhase.BattleStart && CurrentTiming != -1
                && (CurrentTiming & battleStart) != 0 && (CurrentTiming & attackDeclaration) == 0
                && !Bot.UnderAttack && Enemy.BattlingMonster == null && Bot.GetMonsterCount() == 0
                && Enemy.GetFaceupMonsters().Any(c => c.Id != 0 && c.IsAttack() && c.Attack > 0);
            bool beforeRemoval = (Duel.Phase == DuelPhase.Draw || Duel.Phase == DuelPhase.Standby)
                && Bot.GetMonsters().Any(c => c.IsFaceup() && LevelEightFiend(c) && !_temporaryControl.Contains(c));
            if (beforeRemoval) return CanPayShield(false);
            if (!beforeAttack) return false;
            // Keep revival targets unless a visible direct hit could end the duel.
            bool lethal = Enemy.GetFaceupMonsters().Any(c => c.Id != 0 && c.IsAttack() && LethalDirectAttack(c));
            return CanPayShield(!lethal);
        }
        private bool CanPayShield(bool cheapOnly)
        {
            return Bot.Graveyard.Any(c => ShieldCost(c) && (!cheapOnly || BanishCost(c) <= 5))
                && !TrapSuppressed() && !GraveLocked() && !resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                && !Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && c.Id == _CardId.ImperialIronWall && !c.IsDisabled());
        }
        private bool ShieldCost(ClientCard c)
        {
            return c.IsMonster() && (IsFiend(c) || c.HasRace(CardRace.Zombie));
        }
        private bool PayForDirectAttack(ClientCard attacker)
        {
            if (LethalDirectAttack(attacker)) return CanPayShield(false);
            if (!CanPayShield(true)) return false;
            // Spend the cheap cost unless it is the only one and the other
            // exposed attacker can end the duel on its own. By this point
            // Messenger's upkeep has already been decided.
            if (Used(CardId.Shield, 0) || Bot.Graveyard.Count(ShieldCost) > 1
                || Bot.HasInSpellZone(CardId.TheDarkDoor, true, true)
                || Enemy.HasInSpellZone(CardId.TheDarkDoor, true, true)) return true;
            var others = Enemy.GetFaceupMonsters().Where(c => c != attacker && c.Id != 0 && c.IsAttack() && c.Attack > 0).ToList();
            if (others.Count != 1 || !LethalDirectAttack(others[0])) return true;
            ClientCard other = others[0];
            if (other.EquipCards.Any(e => e.IsFaceup() && e.Id == CardId.MaskOfTheAccursed && !e.IsDisabled())) return true;
            if (Level(other) >= 4 && !other.HasType(CardType.Xyz) && !other.HasType(CardType.Link)
                && (Bot.HasInSpellZone(CardId.GravityBind, true, true)
                    || Enemy.HasInSpellZone(CardId.GravityBind, true, true))) return true;
            return other.Attack >= 1500 && (Bot.HasInSpellZone(CardId.MessengerOfPeace, true, true)
                || Enemy.HasInSpellZone(CardId.MessengerOfPeace, true, true));
        }
        private bool ProtocolProtectsHexstia()
        {
            // Check the destruction link being answered. An unresolved
            // Protocol activation has no continuous protection yet.
            ChainInfo link = Duel.CurrentChainInfo.LastOrDefault();
            return link != null && link.ActivatePlayer == 1 && link.IsActivateCode(CardId.Hexstia)
                && link.ActivateLocation == CardLocation.MonsterZone
                && link.ActivateDescription == Util.GetStringId(CardId.Hexstia, 0)
                && Enemy.GetSpells().Any(c => c.IsFaceup() && c.Id == CardId.AltergeistProtocol && !c.IsDisabled()
                    && !Duel.CurrentChainInfo.Any(p => p.RelatedCard == c));
        }
        private bool ShieldEffect()
        {
            // SelectEffectYn can omit the attack trigger's description. Check
            // the actual declaration and the remaining payment on every attack.
            if (AI.SelectingEffectYn && ActivateDescription == -1)
            {
                ClientCard direct = Enemy.BattlingMonster;
                return Card.Controller == 0 && Card.Location == CardLocation.SpellZone && Card.IsFaceup()
                    && Duel.Player == 1 && BattleWindow && Duel.CurrentChain.Count == 0 && Bot.UnderAttack
                    && Bot.BattlingMonster == null && Bot.GetMonsterCount() == 0
                    && direct != null && direct.Controller == 1 && direct.Location == CardLocation.MonsterZone
                    && direct.IsFaceup() && direct.Id != 0 && direct.IsAttack() && direct.Attack > 0
                    && PayForDirectAttack(direct) && Accept(0);
            }
            if (Card.IsFacedown()) return (HasBoard || Bot.UnderAttack || Duel.LastChainPlayer == 1 || PrepareShield()) && Accept(-1);
            int effect = EffectIndex(Card.Id, ActivateDescription);
            if (effect == 2) return Accept(-1); // Mandatory End Phase maintenance.
            if (effect == 1) return Duel.LastChainPlayer == 1 && !ProtocolProtectsHexstia() && Accept(-1);
            if (effect == 0)
            {
                ClientCard attacker = Enemy.BattlingMonster;
                ClientCard defender = Bot.BattlingMonster;
                bool needed = defender == null || attacker == null || attacker.Attack >= (defender.IsDefense() ? defender.Defense : defender.Attack);
                return needed && Accept(-1);
            }
            return false;
        }
        private ClientCard StrandedBoard()
        {
            // Keep a GY Board available for any remaining Mastery search.
            // With no search left, recycling it buys one draw before committing.
            if (Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2
                || !Bot.DeckTrackingActive || Bot.Deck.Count < 2 || Bot.HasInDeck(CardId.Mastery)
                || !DefaultCheckWhetherBotCanDraw() || DefaultCheckWhetherCardIdIsNegated(CardId.Mastery) || GraveLocked()
                || Bot.Hand.Concat(Bot.GetSpells()).Any(c => c.Id == CardId.Mastery || IsBoardPiece(c))
                || Bot.GetMonsters().Any(IsLetter) || Bot.Graveyard.Any(IsLetter)) return null;
            var boards = Bot.Graveyard.Where(c => c.Id == CardId.Board).ToList();
            return boards.Count == 1 ? boards[0] : null;
        }
        private bool CanRecycleStrandedBoard()
        {
            return MatchesEffect(1) && Bot.Graveyard.Contains(Card) && StrandedBoard() != null
                && !resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                && !Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && c.Id == _CardId.ImperialIronWall && !c.IsDisabled());
        }
        private bool KeepMasteryPaymentForBattle()
        {
            if (Card.Location != CardLocation.Hand || Bot.Hand.Count != 2 || !HasBoard || Duel.Player != 0
                || Duel.Phase != DuelPhase.Main1 || !Duel.MainPhase.CanBattlePhase || Enemy.GetFieldCount() != 0
                || Used(CardId.Ruler, 0) || DefaultCheckWhetherCardIdIsNegated(CardId.Ruler)) return false;
            ClientCard payment = Bot.Hand.FirstOrDefault(c => c != Card);
            if (payment == null || payment.Data == null) return false;
            // After Octhros searches, recheck the real boost and hand offer.
            if (payment.Id == CardId.Ruler)
                return MonsterRoom && Duel.MainPhase.ActivableCards.Contains(payment) && HasDirectLethal(payment.Data.Attack);

            // Guide and Octhros make Cherubini. Its Rhino cost supplies the
            // third Fiend for Ruler and the ATK boost for the last attack.
            if (payment.Id != CardId.TourGuide || _normalUsed || !Duel.MainPhase.SummonableCards.Contains(payment)
                || LetterCount >= 3 || FreeMonsters < 2 || LastMessageZoneNeeded(1) || HasMonster(CardId.Ruler)
                || !Bot.DeckTrackingActive || !Bot.HasInDeck(CardId.Octhros) || !Bot.HasInDeck(CardId.Rhino)
                || !Bot.HasInDeck(CardId.Ruler) || !DefaultCheckWhetherBotCanSearch() || SkillDrainActive()
                || DefaultCheckWhetherNumber41IsActive() || DefaultCheckWhetherCardIsNegated(payment)
                || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone)
                || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck)
                || Bot.GetMonsters().Any(c => KaTargetScore(c) > 0)
                || new[] { CardId.Octhros, CardId.Cherubini, CardId.Rhino }.Any(id => Used(id, 0)
                    || DefaultCheckWhetherCardIdIsNegated(id))) return false;
            ClientCard link = Bot.ExtraDeck.FirstOrDefault(c => c.Id == CardId.Cherubini);
            if (link == null || link.Data == null || !SummonAllowed(link) || _failedExtraSummons.Contains(link.Id)
                || !HasExtraDestination(link.Id, new ClientCard[0])) return false;
            NamedCard ruler = NamedCard.Get(CardId.Ruler), rhino = NamedCard.Get(CardId.Rhino);
            if (ruler == null || rhino == null || HasDirectLethal(ruler.Attack)) return false;
            // A live Curse can outrank Ruler for Octhros or finish directly
            // through Mastery without committing the Normal Summon.
            if (Bot.Banished.Count(IsFiend) >= 3 && (Bot.HasInDeck(CardId.Curse)
                || Bot.Graveyard.Any(c => c.Id == CardId.Curse && c.Data != null && HasDirectLethal(c.Data.Attack)))) return false;
            return HasDirectLethal(link.Data.Attack + rhino.Attack + ruler.Attack);
        }
        private bool MasteryEffect()
        {
            if (Card.Location == CardLocation.Grave)
                return DefaultCheckWhetherBotCanDraw() && !Used(CardId.Mastery, 1)
                    && (Bot.Graveyard.Concat(Bot.Hand).Any(c => IsBoardPiece(c)
                        && (c.Id != CardId.Board || HasBoard || Bot.Hand.Count(x => x.Id == CardId.Board) > 1))
                        || CanRecycleStrandedBoard()) && Accept(1);
            if (Used(CardId.Mastery, 0) || Bot.Hand.Count < 2 || KeepMasteryPaymentForBattle()) return false;
            if (!DefaultCheckWhetherBotCanSearch() && !Bot.Graveyard.Any(c => c.Id == CardId.Board || IsFiend(c) && Level(c) == 8)) return false;
            return Accept(0);
        }
        private bool RhinoEffect() { return !Used(CardId.Rhino, 0) && Accept(0); }
        private bool FoolishEffect()
        {
            return Bot.Deck.Count > 0 && !DefaultSpellWillBeNegated(Card)
                && !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck) && Accept(-1);
        }
        private bool MatchesEffect(int offset)
        {
            // Some trigger offers carry no description. Each of these cards
            // has only one activated effect at the location being checked.
            return ActivateDescription == -1 || ActivateDescription == 0 || ActivateDescription == Util.GetStringId(Card.Id, offset);
        }
        private bool SummonAllowed(ClientCard c)
        {
            if (IsFiend(c)) return true;
            if (_fiendLock) return false;
            return !_kaLock || (c.Race != 0 ? c.HasRace(CardRace.Zombie) : c.Data != null && c.Data.Race == (int)CardRace.Zombie);
        }
        private static bool LevelEightFiend(ClientCard c)
        {
            return IsFiend(c) && Level(c) == 8 && !c.HasType(CardType.Xyz) && !c.HasType(CardType.Link) && !IsLetter(c);
        }
        private static bool RevivableFiend(ClientCard c)
        {
            return LevelEightFiend(c) && (c.Id != CardId.Necrofear || c.ProcCompleted != 0);
        }
        private bool GraveLocked()
        {
            return Enemy.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true)
                || Bot.HasInSpellZone((int)Enums.Floodgate.Necrovalley, true, true);
        }
        private bool KaSearchAvailable()
        {
            return !Used(CardId.KaDiabound, 1) && !DefaultCheckWhetherCardIdIsNegated(CardId.KaDiabound)
                && DefaultCheckWhetherBotCanSearch()
                && (Bot.HasInDeck(CardId.SpiralWave) || Bot.HasInDeck(CardId.ShadowCamouflage));
        }
        private bool ProtectedFromDestruction(ClientCard c)
        {
            ClientField field = Duel.Fields[c.Controller];
            var protectors = field.GetMonsters().Where(x => x.IsFaceup() && !x.IsDisabled());
            return c.IsFaceup() && IsFiend(c) && c.CurrentCode != CardId.Rhino && protectors.Any(x => x.Id == CardId.Rhino)
                || protectors.Any(x => x.Id == CardId.Cherubini
                    && (x.GetLinkedZones() & (1 << c.Sequence)) != 0);
        }
        private bool CanSpendDarkSpirit()
        {
            return !Bot.Graveyard.Any(RevivableFiend)
                && !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone);
        }
        private bool LastMessageZoneNeeded(int reserved = 0)
        {
            return FreeMonsters == reserved + 1 && FreeBackrow == 0 && HasBoard && HasBackrow(CardId.Sanctuary) && LetterCount == 3;
        }
        private bool FinalMessagePending()
        {
            // Board checks space only on resolution. Only its own pending
            // natural tick counts; Sentence never advances that counter.
            if (Duel.Player != 1 || Duel.Phase != DuelPhase.End || FreeBackrow != 0
                || !HasBackrow(CardId.Sanctuary) || LetterCount != 3) return false;
            int pending = Duel.SolvingChainIndex > 0 ? Duel.SolvingChainIndex - 1 : Duel.CurrentChainInfo.Count;
            for (int i = 0; i < pending; i++)
            {
                ChainInfo link = Duel.CurrentChainInfo[i];
                if (link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.Board) || Duel.NegatedChainIndexList.Contains(i + 1)) continue;
                ClientCard board = link.RelatedCard;
                int progress;
                if (board == null || !Bot.GetSpells().Contains(board) || !board.IsFaceup() || DefaultTrapWillBeNegated(board)
                    || !_boardProgress.TryGetValue(board, out progress) || progress >= Letters.Length) continue;
                int next = Letters[progress];
                if (!OnFieldLetter(next) && (HasHand(next) || Bot.HasInDeck(next))) return true;
            }
            return false;
        }
        private bool MonsterRoom { get { return FreeMonsters > 0 && !LastMessageZoneNeeded(); } }
        private bool SpiritRoom
        {
            // A Spirit paying from a Main Monster Zone vacates it before revival.
            get { return Card.Location == CardLocation.MonsterZone && Card.Sequence < 5 || MonsterRoom; }
        }
        private static long RulerBurn(ClientCard c)
        {
            return c.IsFaceup() && c.Attack > 0 ? (c.Attack + 1L) / 2 : 0;
        }
        private static bool ActiveSwords(ClientCard c)
        {
            return c.Controller == 1 && c.IsFaceup() && c.Id == CardId.Swords && !c.IsDisabled()
                && (c.Type == 0 || c.Type == (int)CardType.Spell);
        }
        private bool LiveWaveDiscard()
        {
            return !Used(CardId.SpiralWave, 0) && !DefaultCheckWhetherCardIdIsNegated(CardId.SpiralWave)
                && !resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                && !Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && c.Id == _CardId.ImperialIronWall && !c.IsDisabled())
                && !GraveLocked() && !DefaultCheckWhetherBotWillBeBanished(CardType.Trap, CardLocation.Hand)
                && !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone);
        }
        private bool SkillDrainActive()
        {
            return Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && c.Id == _CardId.SkillDrain && !c.IsDisabled());
        }
        private int KaRevivalBonus(ClientCard departing, ClientCard other = null)
        {
            // Count only public monsters still in either GY. At the Reborn
            // decision Ruler will leave, at Wave's target prompt Ka will leave.
            if (DefaultCheckWhetherCardIdIsNegated(CardId.KaDiabound) || SkillDrainActive()) return 0;
            return 100 * Bot.Graveyard.Concat(Enemy.Graveyard).Count(c => c != departing && c != other && c.IsMonster());
        }
        private bool CurseAndKaLethal(ClientCard curse)
        {
            // Muckraker targets first and discards on resolution. Recheck both
            // bodies at that later prompt before spending Wave over another cost.
            if (curse.Id != CardId.Curse || !Bot.Graveyard.Contains(curse) || !RevivableFiend(curse)
                || FreeMonsters < 2 || LastMessageZoneNeeded(1) || !HasHand(CardId.SpiralWave) || !LiveWaveDiscard()
                || SkillDrainActive() || DefaultCheckWhetherNumber41IsActive() || DefaultCheckWhetherCardIdIsNegated(CardId.Muckraker)
                || DefaultCheckWhetherCardIdIsNegated(CardId.KaDiabound)) return false;
            ClientCard ka = Bot.Graveyard.FirstOrDefault(c => c.Id == CardId.KaDiabound && RevivableFiend(c));
            ClientCard ruler = Bot.Graveyard.FirstOrDefault(c => c.Id == CardId.Ruler && RevivableFiend(c));
            if (ka == null || ruler == null) return false;
            int attack = ka.Data.Attack + KaRevivalBonus(ka, curse);
            return !HasDirectLethal(ruler.Data.Attack + attack) && HasDirectLethal(curse.Data.Attack + attack);
        }
        private bool PhoenixWaveAvailable()
        {
            return !Used(CardId.Phoenix, 0) && !DefaultCheckWhetherCardIdIsNegated(CardId.Phoenix)
                && !SkillDrainActive() && LiveWaveDiscard();
        }
        private int RulerAttack(ClientCard enemy, ClientCard departing = null)
        {
            if (_noDirectAttack || Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1
                || !enemy.IsFaceup() || !enemy.IsAttack() || enemy.Attack <= 0 || DefaultCheckWhetherNumber41IsActive()) return 0;
            int blockers = Enemy.GetSpells().Count(ActiveSwords);
            if (blockers == 0) return enemy.Attack;
            // Only Phoenix's different-name pair puts Ka in the GY before
            // discarding Wave to remove Swords. No future GY cards are counted.
            if (blockers != 1 || Enemy.GetMonsterCount() != 1 || enemy.CurrentCode == CardId.KaDiabound || !PhoenixWaveAvailable()
                || !HasHand(CardId.SpiralWave) && !(KaSearchAvailable() && Bot.HasInDeck(CardId.SpiralWave))) return 0;
            ClientCard phoenix = Bot.ExtraDeck.FirstOrDefault(c => c.Id == CardId.Phoenix);
            return phoenix != null && SummonAllowed(phoenix) && HasExtraDestination(CardId.Phoenix, new ClientCard[0])
                ? phoenix.Data.Attack + KaRevivalBonus(departing) : 0;
        }
        private bool CanReturnRuler()
        {
            return !Used(CardId.Ruler, 1) && !DefaultCheckWhetherCardIdIsNegated(CardId.Ruler) && !GraveLocked();
        }
        private bool LethalRulerBurn()
        {
            return Enemy.LifePoints > 0 && CanReturnRuler() && Enemy.GetMonsters().Any(c => RulerBurn(c) >= Enemy.LifePoints);
        }
        private bool PreferRulerTrade(ClientCard enemy, int rulerAttack)
        {
            long burn = RulerBurn(enemy);
            if (burn == 0) return false;
            if (burn >= Enemy.LifePoints) return true;
            int attack = RulerAttack(enemy);
            return attack > 0 && burn + attack > rulerAttack;
        }
        private bool RulerFinisher(ClientCard ruler)
        {
            // Reborn -> Ka destroys Ruler -> take the last defender -> resummon
            // Ruler. Its own trip back to the hand leaves three OTHER GY bodies.
            if (ruler.Controller != 0 || ruler.Id != CardId.Ruler || ruler.Location != CardLocation.Grave
                || Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1 || Enemy.LifePoints <= 0
                || Enemy.GetMonsterCount() != 1 || FreeMonsters < 3 || Used(CardId.Ruler, 0) || !CanReturnRuler()
                || Used(CardId.KaDiabound, 0) || Bot.GetMonsters().Any(c => c.Id == CardId.Rhino && c.IsFaceup() && !c.IsDisabled())) return false;
            ClientCard ka = Bot.Hand.FirstOrDefault(c => c.Id == CardId.KaDiabound && !DefaultCheckWhetherCardIsNegated(c));
            ClientCard enemy = Enemy.GetMonsters().First();
            int attack = RulerAttack(enemy, ruler);
            if (ka == null || attack == 0 || RulerBurn(enemy) + attack + ka.Data.Attack + ruler.Data.Attack < Enemy.LifePoints) return false;
            return Bot.Graveyard.Count(c => c != ruler && (IsFiend(c) || c.HasRace(CardRace.Zombie))) >= 3;
        }
        private double KaTargetScore(ClientCard c)
        {
            if (c.Location != CardLocation.MonsterZone || ProtectedFromDestruction(c)) return 0;
            if (c.Controller == 1)
            {
                if (!MonsterRoom) return 0;
                if (!c.IsFaceup()) return 220;
                if (IsLetter(c) || c.IsShouldNotBeTarget() || c.IsShouldNotBeMonsterTarget()) return 0;
                return 200 + Threat(c);
            }
            // Only a Main Monster Zone vacated by this destruction can make
            // room for the hand summon. Leave the Tour Guide link pair intact.
            if (!MonsterRoom && c.Sequence >= 5 || !c.IsFaceup() || IsLetter(c)) return 0;
            if (_temporaryControl.Contains(c)) return 140;
            if (c.Id == CardId.Ruler && c.Owner != 1 && MonsterRoom
                && Enemy.GetMonsterCount() > 0 && CanReturnRuler())
            {
                // Ruler takes control without targeting. Preserve Ka's ordinary
                // removal unless the burn ends the duel or stealing improves damage.
                if (Enemy.GetMonsters().Any(x => PreferRulerTrade(x, c.Attack))) return double.MaxValue;
                return 130;
            }
            // Cherubini's boost expires this turn. After milling, trade the
            // lone Link for Ka and its Trap only when no extender is offered.
            if (c.Id == CardId.Cherubini && c.Owner != 1 && Duel.Player == 0 && Duel.Turn == 1
                && Duel.Phase == DuelPhase.Main1 && _normalUsed && Used(CardId.Cherubini, 0)
                && MonsterRoom && LetterCount == 0 && Bot.GetMonsterCount() == 1 && Enemy.GetMonsterCount() == 0
                && HasHand(CardId.KaDiabound) && KaSearchAvailable() && !SkillDrainActive() && !HasHand(CardId.Ruler)
                && !Duel.MainPhase.SpecialSummonableCards.Any()
                && !Duel.MainPhase.ActivableCards.Any(x => x.Id != CardId.KaDiabound)) return 50;
            if (c.Id == CardId.Octhros && !Used(c.Id, 0)) return 120;
            if (c.Id == CardId.Rhino && !Used(c.Id, 0)) return 110;
            if (c.Id == CardId.Banishment || c.Id == CardId.Malice) return CanSpendDarkSpirit() ? 50 : 0;
            return c.Id == CardId.TourGuide || c.Id == CardId.Octhros || c.Id == CardId.Rhino ? 60 : 0;
        }
        private bool KaEffect()
        {
            if (DefaultCheckWhetherCardIsNegated(Card)) return false;
            if (Card.Location == CardLocation.MonsterZone)
                return MatchesEffect(1) && KaSearchAvailable() && Accept(1);
            if (Card.Location != CardLocation.Hand || !MatchesEffect(0) || Used(CardId.KaDiabound, 0)) return false;
            if (Duel.MainPhase.ActivableCards.Any(c => c.Id == CardId.Reborn && !DefaultSpellWillBeNegated(c))
                && !Duel.MainPhase.ActivableCards.Any(c => c.Id == CardId.Ruler && c.Location == CardLocation.Hand)
                && Bot.Graveyard.Any(RulerFinisher)) return false;
            if (Enemy.GetMonsters().Any(c => KaTargetScore(c) > 0)) return Accept(0);
            if (Duel.MainPhase.SpecialSummonableCards.Any(c => c.Id == CardId.Cherubini && !_failedExtraSummons.Contains(c.Id))
                && Capture().Mill) return false;
            return Bot.GetMonsters().Any(c => KaTargetScore(c) > 0) && Accept(0);
        }
        private bool CanSetSupport()
        {
            bool board = Bot.GetSpells().Any(c => c.Id == CardId.Board);
            if (!board && !HasHand(CardId.Board)) return FreeBackrow > 1;
            int space = HasBackrow(CardId.Sanctuary) ? FreeMonsters : 0;
            // Camouflage can set itself one link before Wave occupies a zone.
            if (space > 0 && Duel.CurrentChainInfo.Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.SpiralWave)
                && (link.ActivateLocation == CardLocation.Grave || link.ActivateDescription == Util.GetStringId(CardId.SpiralWave, 1)))) space--;
            int messages = Math.Max(0, 4 - LetterCount - space);
            return FreeBackrow > messages + (board ? 0 : 1);
        }
        private bool LastMessageReady()
        {
            return HasBoard && LetterCount == 3 && Bot.GetMonsterCount() == 0
                && Letters.Any(id => IsNaturallyDue(id) && !OnFieldLetter(id) && (HasHand(id) || Bot.HasInDeck(id)));
        }
        private bool CanSetLastShield()
        {
            // With no monsters, Shield will have to leave in the opponent's
            // End Phase. Risk the last slot only to survive direct attacks.
            return FreeBackrow == 1 && LastMessageReady()
                && LastMessageInDanger() && CanPayShield(false)
                && !Duel.MainPhase.SpellSetableCards.Any(c => c.Id == CardId.Sentence && CanSetLastSentence(c));
        }
        private bool CanSetLastSentence(ClientCard sentence)
        {
            return FreeBackrow == 1 && LetterCount == 3 && CanAccelerate()
                && !DefaultTrapWillBeNegated(sentence) && !DefaultCheckWhetherBotWillBeBanished(CardType.Trap, CardLocation.SpellZone);
        }
        private bool FreeLastShieldSlot()
        {
            // These are separate mandatory offers. Let Shield vacate its slot
            // before Board checks for room, even if the opponent never attacked.
            return Duel.Player == 1 && Duel.Phase == DuelPhase.End && Duel.CurrentChain.Count == 0
                && Card.Location == CardLocation.SpellZone && Card.IsFaceup()
                && ActivateDescription == Util.GetStringId(CardId.Shield, 2)
                && FreeBackrow == 0 && LastMessageReady() && ShieldEffect();
        }
        private bool CanSetOpeningWave()
        {
            // With Board alone, Wave can clear a surviving field next turn
            // and vacate its slot before the first natural message.
            if (Duel.Player != 0 || !(Duel.Phase == DuelPhase.Main2
                || Duel.Phase == DuelPhase.Main1 && Enemy.GetSpells().Any(ActiveSwords))
                || FreeBackrow != 4 || LetterCount != 0 || !Bot.GetSpells().Any(c => c.Id == CardId.Board)
                || TrapSuppressed()
                || !Bot.GetMonsters().Any(c => c.IsFaceup() && LevelEightFiend(c) && !_temporaryControl.Contains(c))) return false;
            int monsters = Enemy.GetFaceupMonsters().Count;
            return monsters > 1 || monsters == 1 && Enemy.GetSpells().Any(c => c.IsFaceup());
        }
        private bool WaveTarget(ClientCard c)
        {
            if (!c.IsFaceup()) return false;
            bool attackTrap = Duel.Player == 0 && BattleWindow && Duel.CurrentChainInfo.Any(link => link.RelatedCard == c && AttackTrap(link));
            bool covered = c.Location == CardLocation.SpellZone && (c.IsSpell() || c.IsTrap())
                && !c.HasType(CardType.Field | CardType.Continuous | CardType.Equip | CardType.Pendulum)
                && Duel.CurrentChainInfo.Where((link, index) => link.RelatedCard == c && ShieldCounterPending(index)).Any();
            // Destroying either Spell leaves the search or draw intact.
            // Keep checking the rest of the field for a lasting target.
            ChainInfo first = Duel.CurrentChainInfo.Count == 1 ? Duel.CurrentChainInfo[0] : null;
            bool searchOrDraw = first != null && Duel.SolvingChainIndex == 0 && !Duel.NegatedChainIndexList.Contains(1)
                && first.ActivatePlayer == 1 && first.ActivateLocation == CardLocation.SpellZone && first.Targets.Count == 0
                && first.RelatedCard == c && first.ActivateId == c.Id && c.Controller == 1
                && c.Location == CardLocation.SpellZone && c.Type == (int)CardType.Spell
                && (c.Id == CardId.Terraforming || c.Id == CardId.Pot);
            if (!attackTrap && !covered && !searchOrDraw) return true;
            // Wave does not negate an attack Trap or improve Shield's counter.
            // Clearing our own slot can still place the final letter.
            return FreeBackrow == 0 && HasBoard && LetterCount == 3 && (!HasBackrow(CardId.Sanctuary) || FreeMonsters == 0)
                && Letters.Any(id => IsNaturallyDue(id) && !OnFieldLetter(id) && (HasHand(id) || Bot.HasInDeck(id)));
        }
        private bool SpiralWaveEffect()
        {
            // Both effects spend the same use, including a negated activation.
            if (Used(CardId.SpiralWave, 0) || DefaultCheckWhetherCardIsNegated(Card)) return false;
            if (Card.Location == CardLocation.Grave)
            {
                if (!MatchesEffect(1) || !MonsterRoom || GraveLocked() || !Bot.Graveyard.Any(RevivableFiend)) return false;
                // Allow the discard/search to resolve first. Camouflage can then
                // chain to Wave and put the banished cost back before Ka triggers.
                if (Duel.LastChainPlayer == 0) return false;
                // This window may precede the next idle command. Its menu still
                // describes the hand before Charity drew and discarded.
                if (Duel.CurrentChain.Count == 0 && FreeBackrow > 0 && HasHand(CardId.ShadowCamouflage)
                    && Bot.Graveyard.Any(c => c.Id == CardId.KaDiabound) && DefaultCheckWhetherBotCanSearch()
                    && !DefaultSpellMustSetFirst() && RetainedMasterySearch(new ClientCard[0])) return false;
                return Accept(0);
            }
            return Card.Location == CardLocation.SpellZone && MatchesEffect(0) && Bot.GetMonsters().Any(c => c.IsFaceup() && LevelEightFiend(c))
                && Enemy.GetMonsters().Concat(Enemy.GetSpells()).Any(WaveTarget) && Accept(0);
        }
        private static bool RecyclableTrap(ClientCard c)
        {
            return c.Controller == 0 && c.Location == CardLocation.Removed && c.IsFaceup() && c.IsTrap();
        }
        private bool BattleWindow
        {
            get { return Duel.Phase == DuelPhase.BattleStart || Duel.Phase == DuelPhase.BattleStep || Duel.Phase == DuelPhase.Battle; }
        }
        private bool CamouflageBody(ClientCard c)
        {
            return c.Controller == 0 && c.Location == CardLocation.MonsterZone && c.IsFaceup() && RevivableFiend(c)
                && c.Owner != 1 && (c.Sequence < 5 || FreeMonsters > 0) && !DefaultCheckWhetherBotWillBeBanished(c);
        }
        private bool CamouflageLethal()
        {
            // Hold one live field copy for an extra attack. Use only printed
            // ATK after the refresh; boosts on the current instance may expire.
            if (Duel.Player != 0 || Duel.Turn <= 1 || !(BattleWindow || Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase)
                || GraveLocked() || DefaultCheckWhetherNumber41IsActive() || SkillDrainActive()
                || !Bot.GetSpells().Any(c => c.Id == CardId.ShadowCamouflage && c.IsFaceup()
                    && !_camouflageUsed.Contains(c) && !DefaultTrapWillBeNegated(c))) return false;
            return Bot.GetMonsters().Any(c => !c.Attacked && c.IsAttack() && c.Attack > 0 && CamouflageBody(c)
                && !DefaultCheckWhetherCardIsNegated(c) && HasDirectLethal(c.Data.Attack, true));
        }
        private bool CanRefreshAttack(ClientCard c)
        {
            // This host can stay in BattleStart between commands. Attacked is
            // also set for every unavailable monster, so require our own order
            // for this field instance and a later menu where it is now spent.
            return Duel.Player == 0 && BattleWindow
                && _attackOrders.Contains(c) && c.Attacked && c.IsAttack() && c.Attack > 0 && Bot.BattlingMonster == null
                && (!_noDirectAttack || Enemy.GetMonsterCount() != 0) && !Enemy.GetSpells().Any(ActiveSwords)
                && !DefaultCheckWhetherNumber41IsActive();
        }
        private bool ShieldCounterPending(int index)
        {
            if (Duel.CurrentChainInfo[index].ActivatePlayer != 1 || Duel.NegatedChainIndexList.Contains(index + 1)
                || index + 1 >= Duel.CurrentChainInfo.Count || Duel.NegatedChainIndexList.Contains(index + 2)) return false;
            ChainInfo response = Duel.CurrentChainInfo[index + 1];
            return response.ActivatePlayer == 0 && response.IsActivateCode(CardId.Shield)
                && response.ActivateDescription == Util.GetStringId(CardId.Shield, 1);
        }
        private int CamouflageScore(ClientCard c)
        {
            if (!CamouflageBody(c)) return 0;
            if (c.Sequence < 5 && FreeMonsters == 0 && FinalMessagePending()) return 110;
            if (Duel.CurrentChainInfo.Where((link, index) => !Duel.NegatedChainIndexList.Contains(index + 1)
                && !(link.IsActivateCode(_CardId.SakuretsuArmor) && ShieldCounterPending(index)))
                .Any(link => link.ActivatePlayer == 1 && link.Targets.Contains(c))) return 100;
            if (Duel.CurrentChainInfo.Any(link => link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.ShadowCamouflage))) return 0;
            // A new field instance clears Malice or Impermanence, but not a
            // name still suppressed by Called by the Grave or Crossout.
            if (c.IsDisabled() && !DefaultCheckWhetherCardIdIsNegated(c.Id)) return 80;
            if (CanRefreshAttack(c)) return 70;
            if (CamouflageLethal()) return 0;
            if (c.Id == CardId.KaDiabound && KaSearchAvailable()) return 60;
            return Bot.Graveyard.Any(x => (x.Id == CardId.Banishment || x.Id == CardId.Malice) && !Used(x.Id, 1)) ? 40 : 0;
        }
        private bool CamouflageEffect()
        {
            // The replacement sends this Trap directly, with no payment prompt.
            if (AI.SelectingEffectYn && ActivateDescription == 96)
                return Card.Location == CardLocation.SpellZone && Card.IsFaceup() && !DefaultTrapWillBeNegated(Card);
            if (Card.Location == CardLocation.Grave)
                return MatchesEffect(2) && !Used(CardId.ShadowCamouflage, 2) && !GraveLocked() && CanSetSupport()
                    && !DefaultCheckWhetherCardIsNegated(Card) && Bot.Banished.Any(RecyclableTrap) && Accept(2);
            if (Card.Location != CardLocation.SpellZone || !MatchesEffect(0) || DefaultTrapWillBeNegated(Card)) return false;
            if (Card.IsFacedown() && ActivateDescription != Util.GetStringId(CardId.ShadowCamouflage, 0))
                return Bot.GetMonsters().Any(c => c.IsFaceup() && IsFiend(c) && !IsLetter(c)) && Accept(-1);
            if (_camouflageUsed.Contains(Card) || GraveLocked() || !Bot.GetMonsters().Any(c => CamouflageScore(c) > 0)) return false;
            _camouflageUsed.Add(Card);
            return Accept(-1);
        }
        private bool BattleBeforeRuler()
        {
            if (_battleFinishBlocked || _noDirectAttack || Duel.Player != 0 || Duel.Turn <= 1
                || Duel.Phase != DuelPhase.Main1 || Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase
                || Enemy.LifePoints <= 0 || Enemy.GetFieldCount() != 0 || LetterCount != 0 || HasBoard
                || Bot.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled())
                || !MonsterRoom || Used(CardId.Ruler, 0)
                || !Duel.MainPhase.ActivableCards.Any(c => c.Location == CardLocation.Hand && c.Id == CardId.Ruler))
                return false;
            if (Enemy.HasInGraveyard(CardId.ElectromagneticTurtle) || Enemy.HasInGraveyard(CardId.SpiritualSwords)
                || Enemy.GetHandCount() == 0 && Enemy.HasInGraveyard(CardId.TasukeKnight)) return false;
            // Each public negate or defender can cost one direct hit.
            // Bacon Saver and Rainbow Kuriboh have limits by name.
            int stops = _reservedAttackNegates + Enemy.Graveyard.Count(c =>
                c.IsCode(CardId.NecroGardna, CardId.TriEyedDice, CardId.ShadowVeil));
            if (Enemy.HasInGraveyard(CardId.BaconSaver)) stops++;
            if (Enemy.HasInGraveyard(CardId.RainbowKuriboh)) stops++;
            // The Main Phase menu cannot promise individual attack offers.
            // Require two independent finishes from our own Extra Deck bodies,
            // without a temporary ATK boost. OnBattle uses only offered attackers.
            int hits = Bot.GetMonsters().Count(c => c.IsFaceup() && c.IsAttack() && !c.Attacked && !c.IsDisabled()
                && c.Owner != 1 && !_temporaryControl.Contains(c) && ExtraIds.Contains(c.Id)
                && c.Data != null && Math.Min(c.Attack, c.Data.Attack) >= Enemy.LifePoints);
            return hits >= 2 && hits > stops;
        }
        private bool RulerEffect()
        {
            if (Card.Location == CardLocation.Hand)
                return MonsterRoom && !Used(CardId.Ruler, 0) && Accept(0);
            return (!LastMessageZoneNeeded() || LethalRulerBurn()) && !Used(CardId.Ruler, 1) && Accept(1);
        }
        private bool CurseEffect() { return Card.Location == CardLocation.Hand ? MonsterRoom && Accept(0) : Accept(1); }
        private IEnumerable<ChainInfo> PendingLinks()
        {
            return Duel.CurrentChainInfo.Where((link, index) => !Duel.NegatedChainIndexList.Contains(index + 1));
        }
        private bool WaveTargets(ClientCard c)
        {
            return PendingLinks().Any(link => link.ActivatePlayer == 0 && link.IsActivateCode(CardId.SpiralWave)
                && link.Targets.Contains(c));
        }
        private bool FacingBanish(ClientCard c)
        {
            return PendingLinks().Any(link => link.ActivatePlayer == 1
                && link.IsActivateCode(_CardId.CalledByTheGrave, CardId.Crow) && link.Targets.Contains(c));
        }
        private bool RescueWaveTarget()
        {
            // Malice must respond to the opponent. Camouflage can still chain
            // afterward, return Wave as cost and refresh the disabled Fiend later.
            if (Card.Location != CardLocation.Hand && Card.Location != CardLocation.MonsterZone
                || Duel.LastChainPlayer != 1 || GraveLocked() || DefaultCheckWhetherCardIsNegated(Card)
                || DefaultCheckWhetherBotWillBeBanished(Card)) return false;
            return SpiritRoom && !Used(CardId.Malice, 0)
                && Bot.Graveyard.Any(c => RevivableFiend(c) && WaveTargets(c) && FacingBanish(c)) && Accept(0);
        }
        private bool SpiritEffect()
        {
            if (Card.Location == CardLocation.Grave) return Accept(1);
            if (!SpiritRoom || Used(Card.Id, 0)) return false;
            if (Card.Id == CardId.Malice && Bot.Graveyard.Any(WaveTargets)) return false;
            return Bot.Graveyard.Any(RevivableFiend) && Accept(0);
        }
        private bool ZorcEffect()
        {
            if (Card.Location == CardLocation.Hand)
            {
                if (Used(CardId.Zorc, 0) || !DefaultCheckWhetherBotCanSearch()) return false;
                return Bot.Hand.Any(c => c != Card && !IsBoardPiece(c) && DiscardScore(c) < 70) && Accept(0);
            }
            if (Card.Location == CardLocation.Grave) return MonsterRoom && Accept(1);
            if (Card.IsDisabled() || Used(CardId.Zorc, 2) || Enemy.GetMonsterCount() == 0) return false;
            return Bot.GetMonsters().Concat(Bot.GetSpells()).Any(c => !IsBoardPiece(c) || IsLetter(c) && c.Location == CardLocation.MonsterZone)
                && Accept(2);
        }
        private bool NormalSummon()
        {
            if (_normalUsed || !MonsterRoom) return false;
            if (Card.Id != CardId.TourGuide && HasHand(CardId.TourGuide)) return false;
            if ((Card.Id == CardId.Banishment || Card.Id == CardId.Malice) && Bot.GetMonsterCount() == 0 && !HasBoard)
            {
                // Ka can destroy an idle Spirit, which may then recover when
                // a Level 8 Fiend reaches the GY. Keep a live revival instead.
                if (!HasHand(CardId.KaDiabound) || Used(CardId.KaDiabound, 0)
                    || DefaultCheckWhetherCardIdIsNegated(CardId.KaDiabound) || !CanSpendDarkSpirit()) return false;
            }
            _normalUsed = true;
            return true;
        }
        private bool RebornEffect()
        {
            // A set Reborn will clear its own backrow slot after resolution.
            if (FreeMonsters == 0 || Card.Location == CardLocation.Hand && LastMessageZoneNeeded()) return false;
            return Bot.Graveyard.Concat(Enemy.Graveyard).Any(c => c.IsMonster() && !IsLetter(c)
                && SummonAllowed(c) && (c.Id != CardId.Necrofear || c.ProcCompleted != 0)) && Accept(-1);
        }
        private bool NecrofearSummon()
        {
            // Do not turn off a live Ruler hand summon or consume our revival target.
            if (!MonsterRoom || GraveFiends < 3 || HasHand(CardId.Ruler) && GraveFiends < 6) return false;
            if (HasMonster(CardId.Necrofear) && HasBoard) return false;
            _pendingSummon = CardId.Necrofear;
            return true;
        }
        private bool SetBackrow()
        {
            if (IsLetter(Card)) return false;
            if (Card.Id == CardId.Board)
            {
                if (HasBoard || Bot.GetSpells().Any(c => c.Id == CardId.Board)) return false;
                // Keep Board out of battle-triggered removal. Recheck every
                // idle offer in case the last attacker leaves or repositions.
                bool battlePending = Duel.Player == 0 && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1
                    && Duel.MainPhase.CanBattlePhase && Enemy.GetMonsterCount() > 0 && !Enemy.GetSpells().Any(ActiveSwords)
                    && Bot.GetMonsters().Any(c => c.IsFaceup() && c.IsAttack() && !c.Attacked && c.Attack > 0 && !IsLetter(c));
                return !battlePending;
            }
            if (Bot.GetSpells().Any(c => c.Id == Card.Id)) return false;
            // Sentence sends itself as cost before placing the final message.
            if (Card.Id == CardId.Sentence)
                return FreeBackrow > 1 || CanSetLastSentence(Card);
            if (Card.Id == CardId.SpiralWave) return CanSetSupport() || CanSetOpeningWave();
            if (Card.Id == CardId.ShadowCamouflage) return CanSetSupport();
            if (Card.Id == CardId.Shield && CanSetLastShield()) return true;
            if (Card.Id != CardId.Judgment && Card.Id != CardId.Shield) return false;
            if (HasHand(CardId.Board) || Bot.GetSpells().Any(c => c.Id == CardId.Board)) return CanSetSupport();
            return FreeBackrow > (HasBackrow(CardId.Sanctuary) ? 1 : Math.Max(1, 4 - LetterCount));
        }
        private bool Reposition() { return !IsLetter(Card) && DefaultMonsterRepos(); }

        // PART 1/2: immutable scalar observation used only by the bounded one-step
        // Extra Deck model. No enemy hand/deck identities enter this snapshot.
        private sealed class Observation
        {
            public readonly int Enemies, EnemyBackrow, EnemyPower, Letters, Fuel, Free, Turn;
            public readonly bool Board, Ruler, FiendLock, Mill, HasDiscard, DarkGrave, Main2;
            public Observation(int enemies, int backrow, int power, int letters, int fuel, int free, int turn,
                bool board, bool ruler, bool fiendLock, bool mill, bool discard, bool darkGrave, bool main2)
            {
                Enemies = enemies; EnemyBackrow = backrow; EnemyPower = power; Letters = letters;
                Fuel = fuel; Free = free; Turn = turn; Board = board; Ruler = ruler;
                FiendLock = fiendLock; Mill = mill; HasDiscard = discard; DarkGrave = darkGrave; Main2 = main2;
            }
        }
        private Observation Capture()
        {
            return new Observation(Enemy.GetMonsterCount(), Enemy.GetSpellCountWithoutField(),
                Enemy.GetFaceupMonsters().Select(c => Math.Max(c.Attack, c.Defense)).DefaultIfEmpty(0).Max(),
                LetterCount, GraveFiends, FreeMonsters, Duel.Turn, HasBoard, HasMonster(CardId.Ruler), _fiendLock,
                !Used(CardId.Cherubini, 0) && Bot.HasInDeck(CardId.Rhino)
                    && (DefaultCheckWhetherBotCanSearch() || HasHand(CardId.Ruler)), Bot.Hand.Any(c => !IsBoardPiece(c)),
                Enemy.Graveyard.Any(c => c.HasAttribute(CardAttribute.Dark) && c.IsMonster()), Duel.Phase == DuelPhase.Main2);
        }
        private sealed class MaterialPlan
        {
            public readonly int Id;
            public readonly List<ClientCard> Cards;
            public readonly double Score;
            public MaterialPlan(int id, List<ClientCard> cards, double score) { Id = id; Cards = cards; Score = score; }
        }
        private static int LinkRating(int id)
        {
            if (id == CardId.Goddess) return 5;
            if (id == CardId.Abomination) return 4;
            if (id == CardId.Unicorn || id == CardId.Rage) return 3;
            if (id == CardId.Darius || id == CardId.Machinex || id == CardId.Dingirsu || id == CardId.Hope) return 0;
            return 2;
        }
        private static bool LinkSum(IList<ClientCard> cards, int index, int sum)
        {
            if (index == cards.Count) return sum == 0;
            if (sum <= 0) return false;
            ClientCard card = cards[index];
            return LinkSum(cards, index + 1, sum - 1)
                || card.HasType(CardType.Link) && card.LinkCount > 1 && LinkSum(cards, index + 1, sum - card.LinkCount);
        }
        private bool HasExtraDestination(int id, IList<ClientCard> materials)
        {
            var own = Bot.GetMonsters().Where(c => !materials.Contains(c)).ToList();
            var enemy = Enemy.GetMonsters().Where(c => !materials.Contains(c)).ToList();
            bool linkedPlacement = LinkRating(id) > 0 || Duel.IsNewRule && !Duel.IsNewRule2020;
            if (!linkedPlacement || !Duel.IsNewRule && !Duel.IsNewRule2020)
                return own.Count(c => c.Sequence < 5) < 5;
            if (!own.Any(c => c.Sequence >= 5)
                && (!enemy.Any(c => c.Sequence == 5) || !enemy.Any(c => c.Sequence == 6))) return true;
            int linked = 0;
            foreach (ClientCard c in own) linked |= c.GetLinkedZones() & 0x1f;
            foreach (ClientCard c in enemy.Where(c => c.IsFaceup())) linked |= (c.GetLinkedZones() >> 16) & 0x1f;
            foreach (ClientCard c in own.Where(c => c.Sequence < 5)) linked &= ~(1 << c.Sequence);
            return linked != 0;
        }
        private bool SuitableMaterials(int id, List<ClientCard> cards)
        {
            if (cards.Any(IsLetter)) return false;
            if (id == CardId.Machinex) return cards.Count == 1 && cards[0].Id == CardId.Darius;
            if (id == CardId.Darius) return cards.Count == 2 && cards.All(c => Level(c) == 3 && IsFiend(c) && !c.HasType(CardType.Xyz) && !c.HasType(CardType.Link));
            if (id == CardId.Dingirsu || id == CardId.Hope) return cards.Count == 2 && cards.All(c => Level(c) == 8 && !c.HasType(CardType.Xyz) && !c.HasType(CardType.Link));
            if (cards.Any(c => _muckrakerSummoned.Contains(c))) return false;
            int min = id == CardId.Goddess ? 4 : 2;
            if (cards.Count < min || !LinkSum(cards, 0, LinkRating(id))) return false;
            if ((id == CardId.Cherubini || id == CardId.Muckraker || id == CardId.Dharc || id == CardId.Phoenix || id == CardId.LittleKnight) && cards.Count != 2) return false;
            if (id == CardId.Cherubini && !cards.All(c => Level(c) == 3 && !c.HasType(CardType.Xyz) && !c.HasType(CardType.Link))) return false;
            if ((id == CardId.Muckraker || id == CardId.LittleKnight || id == CardId.Goddess) && !cards.All(IsEffect)) return false;
            if (id == CardId.Dharc && !cards.Any(c => c.HasAttribute(CardAttribute.Dark))) return false;
            if ((id == CardId.Phoenix || id == CardId.Unicorn) && cards.Select(c => c.Id).Distinct().Count() != cards.Count) return false;
            if (id == CardId.Rage && !cards.Any(IsFiend)) return false;
            if (id == CardId.Abomination && !cards.Any(c => c.HasType(CardType.Link))) return false;
            return cards.Count(c => c.Controller == 1) <= (id == CardId.Goddess ? 1 : 0);
        }
        private double MaterialCost(ClientCard c)
        {
            if (c.Controller == 1) return -Math.Max(35, Threat(c));
            if (IsBoardPiece(c)) return 10000;
            if (_temporaryControl.Contains(c)) return -15;
            if (c.IsDisabled()) return 6;
            if (c.Id == CardId.Octhros && !Used(CardId.Octhros, 0)) return -15;
            if (c.Id == CardId.Rhino && !Used(CardId.Rhino, 0)) return -10;
            if (c.Id == CardId.TourGuide) return 8;
            if (c.Id == CardId.Cherubini) return !Used(CardId.Cherubini, 0) && Bot.HasInDeck(CardId.Rhino) ? 110 : 16;
            if (c.Id == CardId.Zorc && !Used(CardId.Zorc, 2) && Enemy.GetMonsterCount() > 0) return 95;
            if (c.Id == CardId.Muckraker && !Used(CardId.Muckraker, 0) && Bot.Hand.Count > 0) return 100;
            if (c.Id == CardId.Ruler) return 45;
            if (c.Id == CardId.Necrofear || c.Id == CardId.Curse) return 38;
            if (c.Id == CardId.Darius) return 12;
            if (c.Id == CardId.Hope || c.Id == CardId.Dingirsu || c.Id == CardId.Goddess || c.Id == CardId.Machinex) return 110;
            return Math.Max(12, c.Attack / 100.0);
        }
        private static double SummonValue(int id, Observation s, IList<ClientCard> materials)
        {
            if (s.Letters >= 3 && s.Board && s.Enemies == 0) return -100;
            if (id == CardId.Cherubini) return s.Mill ? 125 : -100;
            if (id == CardId.Darius) return 70;
            if (id == CardId.Machinex) return 100;
            if (id == CardId.Dingirsu) return s.Enemies + s.EnemyBackrow > 0 ? 160 : s.Board ? 110 : -100;
            if (id == CardId.Hope) return s.Enemies == 0 ? 120 : 90;
            if (id == CardId.Goddess) return materials.Any(c => c.Controller == 1) ? 130 : -100;
            if (id == CardId.Dharc) return s.DarkGrave ? 80 : -100;
            if (id == CardId.Phoenix) return s.EnemyBackrow > 0 && s.HasDiscard ? 95 : -100;
            if (id == CardId.Unicorn) return s.Enemies + s.EnemyBackrow > 0 && s.HasDiscard ? 120 : -100;
            if (id == CardId.LittleKnight) return s.Enemies > 0 && materials.Any(c => c.HasType(CardType.Link) || c.HasType(CardType.Xyz)) ? 110 : -100;
            if (id == CardId.Rage) return s.Ruler && !materials.Any(c => c.Id == CardId.Ruler) ? 125 : 60;
            if (id == CardId.Abomination) return s.Enemies + s.EnemyBackrow > 0 ? 135 : -100;
            if (id == CardId.Muckraker) return s.HasDiscard && s.Fuel > 0 ? 90 : -100;
            return -100;
        }
        private bool CanKaDealDamage(ClientCard attacker, ClientCard defender, int damage)
        {
            if (attacker.Id != CardId.KaDiabound || attacker.Attacked || !attacker.IsAttack()
                || !defender.IsFaceup() || !defender.IsAttack() || defender.Id == 0
                || attacker.Attack - defender.Attack < damage || defender.IsMonsterInvincible()) return false;
            int attackerPower = attacker.RealPower, defenderPower = defender.RealPower;
            try
            {
                attacker.RealPower = attacker.GetAttackPower();
                defender.RealPower = GetBattleTargetPower(defender);
                return base.OnPreBattleBetween(attacker, defender) && attacker.RealPower - defender.RealPower >= damage;
            }
            finally
            {
                attacker.RealPower = attackerPower;
                defender.RealPower = defenderPower;
            }
        }
        private ClientCard KaFinishTarget(ClientCard ka, IEnumerable<ClientCard> defenders)
        {
            // Recheck the field after each set and on the actual battle offer.
            // A Normal monster can give Ka the finish before Zorc needs a roll.
            if (ka == null || ka.Id != CardId.KaDiabound || !ka.IsFaceup() || ka.Attacked || ka.Owner == 1
                || _temporaryControl.Contains(ka) || !Used(CardId.KaDiabound, 1) || Bot.GetMonsterCount() != 2
                || Duel.Player != 0 || Duel.Turn <= 1 || Enemy.LifePoints <= 0 || ka.Attack < Enemy.LifePoints
                || Enemy.GetSpells().Any(ActiveSwords)) return null;
            // GameAI orders attackers by current power. Ka must go first.
            if (!Bot.GetMonsters().Any(c => c.Id == CardId.Zorc && c.IsFaceup() && c.IsAttack() && c.IsDisabled()
                && c.Owner != 1 && !_temporaryControl.Contains(c) && c.Attack < ka.Attack)
                || !Enemy.GetFaceupMonsters().Any(c => c.Id != 0 && c.IsAttack() && c.Attack > ka.Attack)) return null;
            return defenders.FirstOrDefault(c => c.Controller == 1 && c.IsFaceup() && c.Attack >= 0
                && c.HasType(CardType.Normal) && CanKaDealDamage(ka, c, Enemy.LifePoints));
        }
        private bool MuckrakerOpensSummon(List<ClientCard> pair, int lostAttack)
        {
            // Reserve a Main Monster Zone for the Link if we already own an EMZ.
            int occupied = Bot.GetMonsters().Any(c => c.Sequence >= 5 && !pair.Contains(c)) ? 1 : 0;
            int net = occupied - pair.Count(c => c.Sequence < 5);
            if (FreeMonsters <= net || LastMessageZoneNeeded(net)) return false;
            if (Bot.Graveyard.Any(c => c.Id == CardId.SpiralWave) && LiveWaveDiscard()) return true;
            ClientCard ruler = Bot.Hand.FirstOrDefault(c => c.Id == CardId.Ruler && c.Data != null);
            ClientCard original = Bot.Hand.FirstOrDefault(c => c.Id == CardId.Necrofear && c.Data != null);
            if (ruler == null && original == null) return false;
            int fuel = pair.Count(c => !DefaultCheckWhetherBotWillBeBanished(c));
            // Ruler only counts monsters. Its Main Phase 1 summon can wait
            // unless the new attackers make up for the pair we give up.
            int gain = 0;
            if (ruler != null && !Used(CardId.Ruler, 0) && !DefaultCheckWhetherCardIsNegated(ruler))
            {
                int count = Bot.Graveyard.Count(c => c.IsMonster() && (IsFiend(c) || c.HasRace(CardRace.Zombie)));
                if ((count < 3 || !MonsterRoom) && count + fuel >= 3)
                {
                    gain = ruler.Data.Attack;
                    if (gain >= lostAttack) return true;
                    net++;
                    if (FreeMonsters <= net || LastMessageZoneNeeded(net)) return false;
                }
            }
            // Original Necrofear pays three Fiends, enabling a held Curse.
            // Keep the reserve from NecrofearSummon while Ruler stays in hand.
            int need = ruler != null && gain == 0 ? 6 : 3;
            if (original == null || GraveFiends + fuel < need || GraveFiends >= need && MonsterRoom && gain == 0
                || HasMonster(CardId.Necrofear) && HasBoard || GraveLocked()
                || resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                || Bot.GetSpells().Any(c => c.IsFaceup() && c.Id == _CardId.ImperialIronWall && !c.IsDisabled())) return false;
            gain += original.Data.Attack;
            if (gain >= lostAttack) return true;
            return FreeMonsters > net + 1 && !LastMessageZoneNeeded(net + 1) && !Used(CardId.Curse, 0)
                && Bot.Banished.Count(c => c.IsFaceup() && IsFiend(c)) < 3
                && Bot.Hand.Any(c => c.Id == CardId.Curse && !DefaultCheckWhetherCardIsNegated(c)
                    && c.Data != null && gain + c.Data.Attack >= lostAttack);
        }
        private bool KeepSpentMuckrakerPair(ClientCard extra, List<ClientCard> pair)
        {
            // Revival is once per name. Keep the two attackers for battle,
            // then keep Camouflage's last bodies if the Link opens no summon.
            if (!Used(CardId.Muckraker, 0) || Duel.Player != 0 || Duel.Turn <= 1 || Enemy.GetFieldCount() != 0
                || !pair.Any(c => c.Id == CardId.KaDiabound) || !pair.Any(c => c.Id == CardId.Ruler)
                || pair.Any(c => c.Owner == 1 || _temporaryControl.Contains(c) || !LevelEightFiend(c))) return false;
            int lostAttack = 0;
            if (Duel.Phase == DuelPhase.Main1)
            {
                if (!Duel.MainPhase.CanBattlePhase || _noDirectAttack || extra.Data == null
                    || !pair.All(c => c.IsAttack() && !c.Attacked && c.Attack > 0)) return false;
                lostAttack = pair.Sum(c => c.Attack) - extra.Data.Attack;
                if (lostAttack <= 0) return false;
            }
            else if (Duel.Phase != DuelPhase.Main2 || GraveLocked() || !pair.All(CamouflageBody)
                || !Bot.GetSpells().Any(c => c.Id == CardId.ShadowCamouflage && c.IsFacedown() && !DefaultTrapWillBeNegated(c))
                || Bot.GetMonsters().Any(c => !pair.Contains(c) && !_temporaryControl.Contains(c) && CamouflageBody(c))
                || Bot.GetMonsters().Any(c => c.Id == (int)Enums.Floodgate.Jinzo && c.IsFaceup() && !c.IsDisabled())) return false;
            return !MuckrakerOpensSummon(pair, lostAttack);
        }
        private bool KeepOpeningRage(List<ClientCard> pair)
        {
            // Rage can destroy Ruler to negate the opponent's next Special
            // Summoned monster and trigger Ruler's recovery and control change.
            if (Duel.Player != 0 || Duel.Turn != 1 || Duel.Phase != DuelPhase.Main1 || Enemy.GetFieldCount() != 0
                || Bot.GetMonsterCount() != 2 || !pair.Any(c => c.Id == CardId.Rage) || !pair.Any(c => c.Id == CardId.Ruler)
                || Used(CardId.Rage, 0) || !CanReturnRuler() || SkillDrainActive()
                || pair.Any(c => c.Owner == 1 || _temporaryControl.Contains(c) || DefaultCheckWhetherCardIsNegated(c)
                    || DefaultCheckWhetherBotWillBeBanished(c))) return false;

            // Muckraker would bring back the same Ruler. Its discard cannot
            // recycle Wave while Board needs all four remaining message zones.
            ClientCard board = Bot.GetSpells().Concat(Bot.Hand).FirstOrDefault(c => c.Id == CardId.Board);
            ClientCard camo = Bot.Hand.FirstOrDefault(c => c.Id == CardId.ShadowCamouflage);
            if (board == null || camo == null || HasHand(CardId.Sanctuary) || CanSetSupport()
                || Bot.GetSpells().Any(c => c != board || !c.IsFacedown())
                || !Used(CardId.KaDiabound, 1) || !Used(CardId.SpiralWave, 0)
                || !Bot.Banished.Any(c => c.Id == CardId.SpiralWave && RecyclableTrap(c))) return false;
            double cost = DiscardScore(camo);
            return !Bot.Hand.Any(c => c != camo && DiscardScore(c) <= cost)
                && !Bot.Graveyard.Any(c => (c.Id == CardId.Malice || c.Id == CardId.Banishment) && !Used(c.Id, 1))
                && !MuckrakerOpensSummon(pair, 0);
        }
        private bool CanRefreshZorc(Observation observed, List<ClientCard> pair, double materialCost)
        {
            // The Link materials will reach the empty Fiend pool before
            // Muckraker targets. Zorc loses its field negation on that move.
            if (observed.Fuel != 0 || observed.Enemies < 2 || Bot.GetMonsterCount() != 2
                || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || observed.Letters != 0
                || HasHand(CardId.Board) || Bot.GetSpells().Any(c => c.Id == CardId.Board)
                || !pair.Any(c => c.Id == CardId.Zorc && c.IsDisabled())
                || !pair.Any(c => c.Id == CardId.KaDiabound) || !Used(CardId.KaDiabound, 1)
                || pair.Any(c => !c.IsAttack() || _temporaryControl.Contains(c) || !CamouflageBody(c))
                || Used(CardId.Muckraker, 0) || Used(CardId.Zorc, 2) || GraveLocked()
                || SkillDrainActive() || DefaultCheckWhetherNumber41IsActive()
                || DefaultCheckWhetherCardIdIsNegated(CardId.Muckraker) || DefaultCheckWhetherCardIdIsNegated(CardId.Zorc)
                || Enemy.GetSpells().Any(ActiveSwords)) return false;
            // Keep both bodies unless Phoenix would take this pair. The two
            // different names share a Link-2 destination. Phoenix's normal
            // score already requires a discard and non-field backrow.
            if (_failedExtraSummons.Contains(CardId.Phoenix) || Used(CardId.Phoenix, 0)
                || DefaultCheckWhetherCardIdIsNegated(CardId.Phoenix) || SummonValue(CardId.Phoenix, observed, pair) <= materialCost
                || !Duel.MainPhase.SpecialSummonableCards.Any(c => c.Id == CardId.Phoenix && c.Location == CardLocation.Extra
                    && Bot.ExtraDeck.Contains(c) && SummonAllowed(c))) return false;
            var enemies = Enemy.GetFaceupMonsters().Where(c => c.Id != 0).ToList();
            int power = pair.Max(c => c.Attack);
            if (enemies.Count < 2 || !enemies.Any(c => c.IsAttack() && c.Attack > power)) return false;

            // Prefer a fresh die roll to a backrow probe only when the
            // resolution discard can still reset Camouflage and return Wave.
            ClientCard camo = Bot.Hand.FirstOrDefault(c => c.Id == CardId.ShadowCamouflage);
            if (camo == null || Used(CardId.ShadowCamouflage, 2) || TrapSuppressed(camo)
                || !CanSetSupport() || DefaultCheckWhetherBotWillBeBanished(camo)
                || !Used(CardId.SpiralWave, 0) || HasHand(CardId.SpiralWave)
                || !Bot.Banished.Any(c => c.Id == CardId.SpiralWave && RecyclableTrap(c))) return false;
            double cost = DiscardScore(camo);
            return !Bot.Hand.Any(c => c != camo && (c.Id == CardId.Pot || c.Id == CardId.Charity || DiscardScore(c) <= cost));
        }
        private MaterialPlan FindMaterialPlan(int id, Observation observed, Stopwatch watch)
        {
            ClientCard extra = Bot.ExtraDeck.FirstOrDefault(c => c.Id == id);
            if (extra == null || !SummonAllowed(extra)) return null;
            bool clearSwords = id == CardId.Phoenix && Duel.Player == 0 && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1
                && !_noDirectAttack && observed.Enemies == 0 && Enemy.GetSpells().Count(ActiveSwords) == 1
                && HasHand(CardId.SpiralWave) && PhoenixWaveAvailable();
            var pool = Bot.GetMonsters().Where(c => c.IsFaceup() && !IsLetter(c)).ToList();
            if ((id == CardId.Phoenix || id == CardId.Muckraker) && observed.Enemies == 1
                && Duel.Player == 0 && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase
                && !Enemy.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled())
                && !(HasHand(CardId.SpiralWave) && LiveWaveDiscard()))
            {
                // Negated Ka can still clear an attacker that neither Phoenix
                // nor Muckraker beats. Reconsider those Links after combat.
                ClientCard defender = Enemy.GetMonsters().First();
                if (defender.IsFaceup() && defender.Attack >= 1900)
                    pool.RemoveAll(c => CanKaDealDamage(c, defender, 1));
            }
            if ((id == CardId.Phoenix || id == CardId.Muckraker) && observed.Enemies >= 2 && pool.Count == 2
                && Duel.Phase == DuelPhase.Main1 && Duel.MainPhase.CanBattlePhase
                && KaFinishTarget(pool.FirstOrDefault(c => c.Id == CardId.KaDiabound), Enemy.GetMonsters()) != null) return null;
            // With an open attack and no follow-up, Rage and Abomination
            // can use the same bodies in Main Phase 2 after they attack.
            bool keepDamage = (id == CardId.Rage || id == CardId.Abomination) && extra.Data != null
                && observed.Enemies == 0 && Duel.Player == 0 && Duel.Turn > 1 && Duel.Phase == DuelPhase.Main1
                && Duel.MainPhase.CanBattlePhase && !_noDirectAttack && Bot.Hand.Count == 0
                && (Used(CardId.SpiralWave, 0) || !Bot.Graveyard.Any(c => c.Id == CardId.SpiralWave))
                && !Enemy.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled())
                && pool.Any(c => c.Id == CardId.KaDiabound && c.IsAttack() && !c.Attacked && c.Attack > 0);
            if (id == CardId.Goddess) pool.AddRange(Enemy.GetMonsters().Where(c => c.IsFaceup() && c.Id != 0));
            // With two bodies a Link-2 has just one possible pair. Check it
            // directly, including every restriction used when comparing subsets.
            if (pool.Count == 2 && LinkRating(id) == 2)
                return ConsiderMaterials(extra, observed, pool, keepDamage, clearSwords, null);
            // At most 14 public field monsters, 16383 subsets. One deadline starts
            // before enumeration; no persistent worker/queue can outlive the offer.
            MaterialPlan best = null;
            int limit = Math.Min(1 << pool.Count, 16384);
            for (int mask = 1; mask < limit && watch.ElapsedMilliseconds < 25; mask++)
            {
                var chosen = new List<ClientCard>();
                for (int i = 0; i < pool.Count; i++) if ((mask & (1 << i)) != 0) chosen.Add(pool[i]);
                best = ConsiderMaterials(extra, observed, chosen, keepDamage, clearSwords, best);
            }
            return best;
        }
        private MaterialPlan ConsiderMaterials(ClientCard extra, Observation observed, List<ClientCard> chosen,
            bool keepDamage, bool clearSwords, MaterialPlan best)
        {
            int id = extra.Id;
            if (!SuitableMaterials(id, chosen)) return best;
            if (chosen.Count(c => c.Controller == 0) == 0) return best;
            if (keepDamage && chosen.Where(c => c.IsAttack() && !c.Attacked)
                .Sum(c => Math.Max(0, c.Attack)) > extra.Data.Attack) return best;
            if (!HasExtraDestination(id, chosen)) return best;
            if (id == CardId.Muckraker && (KeepSpentMuckrakerPair(extra, chosen) || KeepOpeningRage(chosen))) return best;
            if (id == CardId.Rage && !Bot.GetMonsters().Any(c => !chosen.Contains(c) && !IsLetter(c) && IsFiend(c))) return best;
            if (id == CardId.Muckraker && !Bot.Graveyard.Concat(chosen).Any(c => c.Id != CardId.Muckraker && IsFiend(c)
                && (c.Id != CardId.Necrofear || c.ProcCompleted != 0))) return best;
            // A speculative backrow probe is not worth our live recovery boss.
            // Visible active backrow or an expendable pair still permits Phoenix.
            if (id == CardId.Phoenix && chosen.Any(c => c.Id == CardId.Ruler && !c.IsDisabled())
                && !Used(CardId.Ruler, 1) && Enemy.GetMonsters().Any(c => c.IsFaceup() && c.Id != 0 && c.Attack > 0)
                && !Enemy.GetSpells().Any(c => c.IsFaceup() && c.Id != 0 && !c.IsDisabled())) return best;
            double materialCost = chosen.Sum(c => MaterialCost(c));
            double value = id == CardId.Muckraker && CanRefreshZorc(observed, chosen, materialCost) ? 100 : SummonValue(id, observed, chosen);
            double score = value - materialCost;
            if (clearSwords && chosen.Any(c => c.Id == CardId.KaDiabound && !_temporaryControl.Contains(c))
                && chosen.Any(_temporaryControl.Contains)) score += 200;
            // Preserve the imminent Board win and don't turn all our attackers
            // into a weaker body just because an Extra Deck summon is legal.
            if (observed.Board && observed.Letters >= 2) score -= 20;
            return score > 0 && (best == null || score > best.Score) ? new MaterialPlan(id, chosen, score) : best;
        }
        // With Ruler in attack position, Octhros can supply Curse after
        // Ka destroys it. Count the two Necrofears only if both are needed.
        // Recompute on the search and summon offers after each interruption.
        private bool NecrofearPairLethal(bool beforeKa)
        {
            if (_battleFinishBlocked || Duel.Player != 0 || Duel.Turn <= 1 || Duel.Phase != DuelPhase.Main1
                || Duel.MainPhase == null || !Duel.MainPhase.CanBattlePhase || LetterCount != 0 || HasBoard
                || FreeMonsters < (beforeKa ? 3 : 2) || Bot.GetMonsterCount() != (beforeKa ? 1 : 2)
                || !HasMonster(CardId.Ruler) || HasHand(CardId.Ruler)
                || Bot.GetMonsters().Any(c => !c.IsFaceup() || !c.IsAttack() || c.Attacked)
                || Enemy.GetSpells().Any(c => c.IsFaceup() && !c.IsDisabled())
                || Used(CardId.Curse, 0) || DefaultCheckWhetherCardIdIsNegated(CardId.Curse)
                || GraveLocked() || SkillDrainActive() || DefaultCheckWhetherNumber41IsActive()
                || Bot.HasInSpellZone(_CardId.ImperialIronWall, true, true)
                || resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                || Bot.Banished.Count(c => c.IsFaceup() && IsFiend(c)) >= 3
                || HasHand(CardId.SpiralWave) && LiveWaveDiscard()) return false;
            // Do not count a Spirit that could recover after Zorc's cost.
            if (Bot.Graveyard.Count(c => IsFiend(c) && (!beforeKa
                || c.Id != CardId.Malice && c.Id != CardId.Banishment)) < 3) return false;
            NamedCard original = NamedCard.Get(CardId.Necrofear), curse = NamedCard.Get(CardId.Curse);
            if (original == null || curse == null) return false;
            int extra = original.Attack;
            if (beforeKa)
            {
                ClientCard ka = Bot.Hand.FirstOrDefault(c => c.Id == CardId.KaDiabound);
                if (ka == null || ka.Data == null || DefaultCheckWhetherCardIsNegated(ka)
                    || _normalUsed || !HasHand(CardId.Octhros) || HasHand(CardId.TourGuide) || HasHand(CardId.Rhino)
                    || HasHand(CardId.Necrofear) || HasHand(CardId.Curse)
                    || Used(CardId.KaDiabound, 0) || Used(CardId.Octhros, 0)
                    || DefaultCheckWhetherCardIdIsNegated(CardId.Octhros)
                    || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone)) return false;
                extra += ka.Data.Attack;
            }
            else
            {
                // A revived Ka can lose ATK when Necrofear banishes its cost.
                ClientCard ka = Bot.GetMonsters().FirstOrDefault(c => c.Id == CardId.KaDiabound);
                if (ka == null || ka.Data == null || ka.LastLocation == CardLocation.Grave
                    || ka.Attack != ka.Data.Attack || !HasHand(CardId.Necrofear)) return false;
            }
            return !HasDirectLethal(extra) && HasDirectLethal(extra + curse.Attack);
        }
        private ClientCard NecrofearPairSearch(IList<ClientCard> cards, int source)
        {
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(source)
                || Duel.IsCurrentSolvingChainNegated() || !DefaultCheckWhetherBotCanSearch()
                || cards.Any(c => c.Controller != 0 || c.Location != CardLocation.Deck)) return null;
            if (source == CardId.Zorc && link.ActivateLocation == CardLocation.Hand
                && link.ActivateDescription == Util.GetStringId(CardId.Zorc, 0)
                && cards.Any(c => c.Id == CardId.Curse) && NecrofearPairLethal(true))
                return cards.FirstOrDefault(c => c.Id == CardId.Necrofear);
            if (source == CardId.Octhros && link.ActivateLocation == CardLocation.Grave
                && !HasHand(CardId.Curse) && NecrofearPairLethal(false))
                return cards.FirstOrDefault(c => c.Id == CardId.Curse);
            return null;
        }
        private bool ExtraSummon()
        {
            if (Card.Location != CardLocation.Extra || HasDirectLethal() || CamouflageLethal()) return false;
            if ((Card.Id == CardId.Phoenix || Card.Id == CardId.Muckraker) && HasHand(CardId.Curse)
                && Duel.MainPhase.SpecialSummonableCards.Any(c => c.Id == CardId.Necrofear && c.Location == CardLocation.Hand)
                && NecrofearPairLethal(false)) return false;
            if (_failedExtraSummons.Contains(Card.Id)) return false;
            if (Card.Id == CardId.Machinex && Duel.Phase == DuelPhase.Main1 && Duel.Turn > 1
                && Bot.GetMonsters().Any(c => c.Id == CardId.Darius && !c.Attacked && Enemy.GetMonsters().Any(d => CanUseDariusBattle(c, d)))) return false;
            var watch = Stopwatch.StartNew();
            Observation observed = Capture();
            MaterialPlan candidate = FindMaterialPlan(Card.Id, observed, watch);
            if (candidate == null) return false;
            // Choosing amongst offered legal summons avoids assuming an engine
            // will offer every modelled material set or ignore a current lock.
            foreach (ClientCard offered in Duel.MainPhase.SpecialSummonableCards)
            {
                if (offered == Card || !ExtraIds.Contains(offered.Id) || _failedExtraSummons.Contains(offered.Id)) continue;
                bool expired = watch.ElapsedMilliseconds >= 25;
                if (expired)
                {
                    // A cold Phoenix score can use the whole search budget.
                    // Compare the same two bodies once for the offered revival.
                    // FindMaterialPlan checks this pair without enumerating subsets.
                    if (Card.Id != CardId.Phoenix || observed.Fuel != 0 || observed.Enemies < 2
                        || Bot.GetMonsterCount() != 2) break;
                    if (offered.Id != CardId.Muckraker) continue;
                }
                MaterialPlan alternative = FindMaterialPlan(offered.Id, observed, watch);
                if (alternative != null && alternative.Score > candidate.Score + 1) return false;
                if (expired) break;
            }
            _pendingSummon = Card.Id;
            _materials.Clear();
            _materials.AddRange(candidate.Cards);
            Logger.DebugWriteLine("[DestinyBoard] summon " + Card.Id + " score=" + candidate.Score + " materials=" + string.Join(",", candidate.Cards.Select(c => c.Id)));
            return true;
        }

        private bool ExtraEffect()
        {
            int effect = EffectIndex(Card.Id, ActivateDescription);
            // Continuous replacement prompts have no activation chain of their
            // own. Capture their source only after agreeing to the actual prompt.
            if (AI.SelectingEffectYn && ActivateDescription == 96
                && (Card.Id == CardId.Cherubini || Card.Id == CardId.Muckraker || Card.Id == CardId.Dingirsu))
            {
                ChainInfo resolving = Duel.GetCurrentSolvingChainInfo();
                if (_intentionalRulerDestruction || resolving != null && resolving.ActivatePlayer == 0
                    && (resolving.IsActivateCode(CardId.KaDiabound) && resolving.ActivateLocation == CardLocation.Hand
                        || resolving.IsActivateCode(CardId.Abomination) && resolving.Targets.Any(c => c.Controller == 0 && c.Id == CardId.Ruler))) return false;
                // DESTROY_CONFIRMED is not exposed by ClientCard. A prospective
                // ordinary cost may therefore disappear from the actual replacement
                // offer. Declining here guarantees mandatory later selection cannot
                // consume a message/Board; Dingirsu's overlay protection stays live.
                if (Card.Id == CardId.Muckraker && Bot.GetMonsters().Any(IsLetter)) return false;
                if (Card.Id == CardId.Cherubini && Bot.GetMonsters().Concat(Bot.GetSpells()).Any(IsBoardPiece)) return false;
                if (Card.Id == CardId.Muckraker && !Bot.GetMonsters().Any(c => c != Card && IsFiend(c)
                    && !IsBoardPiece(c) && MaterialCost(c) < 25)) return false;
                if (Card.Id == CardId.Cherubini && !Bot.GetMonsters().Concat(Bot.GetSpells())
                    .Any(c => c != Card && !IsBoardPiece(c) && MaterialCost(c) < 25)) return false;
                _replacementId = Card.Id;
                return true;
            }
            if (Card.IsDisabled() && Card.Location == CardLocation.MonsterZone) return false;
            switch (Card.Id)
            {
                case CardId.Cherubini: return !Used(Card.Id, 0) && Accept(0);
                case CardId.Muckraker:
                    // Resolve offered removal before discarding its only enabler.
                    if (!Used(CardId.KaDiabound, 0) && Duel.MainPhase.ActivableCards.Any(c => c.Id == CardId.KaDiabound
                        && c.Location == CardLocation.Hand && !DefaultCheckWhetherCardIsNegated(c))
                        && Enemy.GetMonsters().Any(c => KaTargetScore(c) > 0)) return false;
                    if (LastMessageZoneNeeded()) return false;
                    if (HasHand(CardId.SpiralWave) && !Bot.Hand.Any(c => c.Id != CardId.SpiralWave && !IsBoardPiece(c))
                        && Bot.GetMonsters().Any(c => c.IsFaceup() && LevelEightFiend(c)) && !Bot.Graveyard.Any(RevivableFiend)) return false;
                    return !Used(Card.Id, 0) && Bot.Hand.Any(c => !IsBoardPiece(c))
                        && !Duel.MainPhase.ActivableCards.Any(c => (c.Id == CardId.Pot || c.Id == CardId.Charity) && c.Location == CardLocation.Hand)
                        && FreeMonsters > 0 && Accept(0);
                case CardId.Dharc: return Card.Location == CardLocation.MonsterZone ? MonsterRoom && Accept(0) : DefaultCheckWhetherBotCanSearch() && Accept(1);
                case CardId.Darius:
                    ClientCard battling = Enemy.BattlingMonster;
                    return effect == 1 && battling != null
                        && (battling.GetDefensePower() >= Card.GetDefensePower() || battling.IsMonsterInvincible()) && Accept(1);
                case CardId.Machinex: return effect == 2 && Duel.LastChainPlayer == 1 && Accept(-1);
                case CardId.Dingirsu: return Accept(0);
                case CardId.Hope:
                    if (effect == 0) return Duel.LastChainPlayer == 1 && Accept(-1);
                    if (effect == 1) return Enemy.BattlingMonster != null && Enemy.BattlingMonster.Attack <= Card.Attack && Accept(-1);
                    return effect == 2 && Accept(-1);
                case CardId.Goddess: return effect == 0 || Duel.LastChainPlayer == 1 ? Accept(effect) : false;
                case CardId.Phoenix:
                case CardId.Unicorn: return Enemy.GetFieldCount() > 0 && Bot.Hand.Count > 0 && Accept(0);
                case CardId.Rage:
                    if (Card.Location == CardLocation.Grave) return Duel.LastChainPlayer == 1 && Accept(1);
                    return Bot.GetMonsters().Any(c => IsFiend(c) && !IsLetter(c)) && Accept(0);
                case CardId.Abomination:
                    // Effect destruction, battle destruction and End Phase each
                    // have their own once-per-turn limit and the same target prompt.
                    return Enemy.GetFieldCount() > 0 && !DefaultCheckWhetherCardIsNegated(Card)
                        && (effect >= 0 && effect <= 2 && !Used(Card.Id, effect) || ActivateDescription == 0 || ActivateDescription == -1)
                        && Accept(effect);
                case CardId.LittleKnight:
                    if (effect == 0) return !HasDirectLethal() && Enemy.GetFieldCount() + Enemy.Graveyard.Count > 0 && Accept(0);
                    return Duel.LastChainPlayer == 1 && Enemy.GetMonsters().Any(c => c.IsFaceup())
                        && Bot.GetMonsters().Any(c => !IsLetter(c) && c.IsFaceup()) && Accept(1);
            }
            return false;
        }
        private bool HasDirectLethal(int addedAttack = 0, bool includeBattle = false)
        {
            return Duel.Player == 0 && Duel.Turn > 1 && (Duel.Phase == DuelPhase.Main1 || includeBattle && BattleWindow)
                && Enemy.LifePoints > 0 && Enemy.GetMonsterCount() == 0
                && !_noDirectAttack && !Enemy.GetSpells().Any(ActiveSwords)
                && addedAttack + Bot.GetMonsters().Where(c => c.IsAttack() && !c.Attacked && !IsLetter(c))
                    .Sum(c => Math.Max(0, c.Attack)) >= Enemy.LifePoints;
        }
        private bool CanUseDariusBattle(ClientCard attacker, ClientCard defender)
        {
            if (attacker.Id != CardId.Darius || attacker.IsDisabled() || attacker.OverlayCount == 0 || !attacker.IsAttack()
                || defender == null || !defender.IsFaceup() || defender.IsMonsterHasPreventActivationEffectInBattle()) return false;
            attacker.RealPower = attacker.GetAttackPower();
            defender.RealPower = defender.GetDefensePower();
            if (!base.OnPreBattleBetween(attacker, defender)) return false;
            int damage = Math.Max(0, defender.RealPower - attacker.RealPower);
            // The Lua grants battle indestructibility, not damage prevention. It
            // destroys the battled monster afterward; do not die before that event.
            return defender.RealPower >= attacker.RealPower && damage < Bot.LifePoints;
        }
        private bool CanDestroyRuler(ClientCard c)
        {
            return c.Controller == 0 && c.Location == CardLocation.MonsterZone && c.IsFaceup() && c.Id == CardId.Ruler
                && c.Owner != 1 && (c.Sequence < 5 || FreeMonsters > 0) && !ProtectedFromDestruction(c)
                && CanReturnRuler() && Enemy.GetMonsterCount() > 0;
        }
        private double Threat(ClientCard c)
        {
            if (c == null) return 0;
            if (c.IsFacedown() || c.Id == 0) return 20;
            if (ActiveSwords(c)) return 200;
            return 20 + Math.Max(c.Attack, c.Defense) / 100.0 + (c.HasType(CardType.Link) || c.HasType(CardType.Xyz) ? 15 : 0) + (c.IsDisabled() ? -15 : 0);
        }
        private double DiscardScore(ClientCard c)
        {
            if (IsLetter(c)) return IsNaturallyDue(c.Id) ? 250 : 200;
            if (c.Id == CardId.Board) return HasBoard || Bot.Hand.Count(x => x.Id == CardId.Board) > 1 ? 35 : 150;
            // Break the Shield tie only for Zorc. Octhros searches from
            // the field if we can keep it for Ka, including a Ka Zorc finds.
            if (c.Id == CardId.Octhros && PromptSource() == CardId.Zorc && HasHand(CardId.Shield))
                return !_normalUsed && MonsterRoom && !HasHand(CardId.TourGuide) && DefaultCheckWhetherBotCanSearch()
                    && (HasHand(CardId.KaDiabound) || Bot.HasInDeck(CardId.KaDiabound) && !DefaultCheckWhetherCardIdIsNegated(CardId.Zorc))
                    && !Used(CardId.KaDiabound, 0) && !DefaultCheckWhetherCardIdIsNegated(CardId.KaDiabound)
                    && !Used(CardId.Octhros, 0) && !DefaultCheckWhetherCardIdIsNegated(CardId.Octhros)
                    && !DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.MonsterZone) ? 55 : 49;
            if (c.Id == CardId.Rhino && !Used(CardId.Rhino, 0)) return -30;
            if (c.Id == CardId.SpiralWave)
            {
                if (PromptSource() == CardId.Phoenix && Enemy.GetSpells().Any(ActiveSwords)
                    && LiveWaveDiscard() && Bot.Graveyard.Any(RevivableFiend)) return -40;
                // A monster already targeted for revival will leave the GY
                // before Wave can use it. Keep the wipe live for that body.
                ChainInfo resolving = Duel.GetCurrentSolvingChainInfo();
                if (resolving != null && resolving.ActivatePlayer == 0 && resolving.IsActivateCode(CardId.Muckraker)
                    && resolving.Targets.Any(CurseAndKaLethal)) return -40;
                if (resolving != null && resolving.ActivatePlayer == 0 && resolving.IsActivateCode(CardId.Muckraker)
                    && resolving.Targets.Any(RevivableFiend)
                    && !Bot.Graveyard.Any(x => RevivableFiend(x) && !resolving.Targets.Contains(x))) return 75;
                if (!DefaultCheckWhetherBotWillBeBanished(c) && !GraveLocked()
                    && (Bot.Graveyard.Any(RevivableFiend) || HasHand(CardId.Zorc))) return -20;
            }
            if (c.Id == CardId.ShadowCamouflage && (Bot.Banished.Any(RecyclableTrap)
                || Bot.Graveyard.Any(x => x.Id == CardId.SpiralWave) && Bot.Graveyard.Any(RevivableFiend))) return -15;
            if (c.Id == CardId.KaDiabound) return Bot.Hand.Count(x => x.Id == c.Id) > 1 || Used(c.Id, 0) ? 5 : 75;
            if (c.Id == CardId.Zorc) return 8;
            if (c.Id == CardId.Banishment || c.Id == CardId.Malice) return 0;
            if (c.Id == CardId.Curse) return 10;
            if (c.Id == CardId.Necrofear) return 20;
            if (c.Id == CardId.Ruler) return HasHand(CardId.Reborn) || Bot.Graveyard.Any(x => x.Id == CardId.Malice || x.Id == CardId.Banishment) ? 10 : 45;
            if (c.Id == CardId.Sanctuary) return HasBackrow(CardId.Sanctuary) || Bot.Hand.Count(x => x.Id == c.Id) > 1 ? 25 : 90;
            if (c.Id == CardId.TourGuide) return _normalUsed ? 15 : 80;
            if (c.Id == CardId.Pot || c.Id == CardId.Charity) return 100;
            return 50;
        }
        private bool MasterySearchPending()
        {
            return PromptSource() == CardId.Mastery && EffectIndex(CardId.Mastery, PromptDescription()) == 0
                && !DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.SpellZone);
        }
        private bool RetainedMasterySearch(IList<ClientCard> discarded)
        {
            return MasterySearchPending() || !Used(CardId.Mastery, 0)
                && Duel.Player == 0 && (Duel.Phase == DuelPhase.Main1 || Duel.Phase == DuelPhase.Main2)
                && Bot.Hand.Any(c => c.Id == CardId.Mastery && !discarded.Contains(c)
                    && !DefaultSpellWillBeNegated(c) && !DefaultCheckWhetherBotWillBeBanished(c))
                && (DefaultCheckWhetherBotCanSearch() && (Bot.HasInDeck(CardId.Board) || Bot.HasInDeck(CardId.Ruler)
                    || Bot.HasInDeck(CardId.Zorc) || Bot.HasInDeck(CardId.KaDiabound) || Bot.HasInDeck(CardId.Curse) || Bot.HasInDeck(CardId.Necrofear))
                    || Bot.Graveyard.Any(c => c.Id == CardId.Board || IsFiend(c) && Level(c) == 8));
        }
        private bool BoardAccessibleAfterDiscard(IList<ClientCard> discarded)
        {
            return Bot.GetSpells().Any(c => c.Id == CardId.Board)
                || Bot.Hand.Any(c => c.Id == CardId.Board && !discarded.Contains(c))
                || RetainedMasterySearch(discarded) && (Bot.Graveyard.Any(c => c.Id == CardId.Board)
                    || DefaultCheckWhetherBotCanSearch() && Bot.HasInDeck(CardId.Board));
        }
        private bool LetterRecoveryRemains(IList<ClientCard> discarded)
        {
            if (Bot.GetSpells().Any(c => c.Id == CardId.Sentence && !c.IsDisabled() && !DefaultTrapWillBeNegated(c))
                || Bot.Hand.Any(c => c.Id == CardId.Sentence && !discarded.Contains(c) && !DefaultTrapWillBeNegated(c))) return true;
            // Retained Mastery can reach the GY through its real search effect.
            // Its recycle may need the following turn, hence only late, non-due
            // letters qualify below. Never count a Mastery being discarded now.
            return DefaultCheckWhetherBotCanDraw() && !Used(CardId.Mastery, 1)
                && (Bot.Graveyard.Any(c => c.Id == CardId.Mastery) || RetainedMasterySearch(discarded));
        }
        private double DiscardBatchScore(IList<ClientCard> discarded)
        {
            if (discarded.Any(c => c.Id == CardId.KaDiabound) && discarded.Any(c => c.Id == CardId.SpiralWave)
                && !Used(CardId.SpiralWave, 0) && FreeMonsters > 0 && !GraveLocked()
                && !discarded.Any(c => DefaultCheckWhetherBotWillBeBanished(c))) return -100;
            bool preserveProtection = Bot.Hand.Any(c => c.Id == CardId.Sentence || c.Id == CardId.Judgment);
            bool recoverLate = preserveProtection && LetterCount < 3 && BoardAccessibleAfterDiscard(discarded)
                && LetterRecoveryRemains(discarded);
            double result = 0;
            foreach (ClientCard card in discarded)
            {
                bool late = card.Id == CardId.A || card.Id == CardId.L;
                result += late && recoverLate && !IsNaturallyDue(card.Id) && !DefaultCheckWhetherBotWillBeBanished(card)
                    ? 25 : DiscardScore(card);
            }
            return result;
        }
        private bool MasteryPaymentRemains(IList<ClientCard> cards, IList<ClientCard> discarded)
        {
            // Sanctuary and draw Spells are offered before Mastery. Count
            // the net gain from a live Pot, never the identities of its draws.
            bool needsSanctuary = !HasBackrow(CardId.Sanctuary);
            foreach (ClientCard c in cards)
            {
                if (discarded.Contains(c) || IsBoardPiece(c) || c.Id == CardId.Mastery || c.Id == CardId.Charity) continue;
                if (c.Id == CardId.Sanctuary && needsSanctuary)
                {
                    needsSanctuary = false;
                    continue;
                }
                if (c.Id != CardId.Pot || Bot.Deck.Count >= 2 && !DefaultSpellWillBeNegated(c)) return true;
            }
            return false;
        }
        private void KeepMasteryForBoard(IList<ClientCard> cards, List<ClientCard> pair)
        {
            // Keep the sole route to Board only if another offered card can
            // pay for Mastery. Its GY effect can recycle a late letter next turn.
            int index = pair.FindIndex(c => c.Id == CardId.Mastery);
            if (index < 0 || HasHand(CardId.Board) || Bot.Hand.Any(c => c.Id == CardId.Mastery && !pair.Contains(c))
                || Bot.GetSpells().Any(c => c.Id == CardId.Board || c.Id == CardId.Mastery)
                || DefaultSpellMustSetFirst() || Used(CardId.Mastery, 1) || !DefaultCheckWhetherBotCanDraw()
                || GraveLocked() || DefaultCheckWhetherBotWillBeBanished(CardType.Spell, CardLocation.SpellZone)
                || resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                || Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && c.Id == _CardId.ImperialIronWall && !c.IsDisabled())) return;
            ClientCard late = cards.Where(c => (c.Id == CardId.L || c.Id == CardId.A) && !pair.Contains(c)
                && !IsNaturallyDue(c.Id) && !DefaultCheckWhetherBotWillBeBanished(c))
                .OrderByDescending(c => c.Id == CardId.L).FirstOrDefault();
            if (late == null) return;
            var revised = new List<ClientCard>(pair);
            revised[index] = late;
            if (MasteryPaymentRemains(cards, revised) && BoardAccessibleAfterDiscard(revised)) pair[index] = late;
        }
        private void KeepMasteryForKa(IList<ClientCard> cards, List<ClientCard> pair)
        {
            // Search Ka before committing Guide to a visible threat. The
            // spare Guide can pay Mastery without losing the normal summon.
            int index = pair.FindIndex(c => c.Id == CardId.Mastery);
            if (index < 0 || HasHand(CardId.Board) || HasHand(CardId.KaDiabound)
                || Bot.Hand.Count(c => c.Id == CardId.Mastery) != 1
                || Bot.GetSpells().Any(c => c.Id == CardId.Board || c.Id == CardId.Mastery)) return;
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.Charity)
                || Duel.IsCurrentSolvingChainNegated() || _normalUsed || FreeMonsters < 3
                || DefaultCheckWhetherCardIdIsNegated(CardId.TourGuide) || DefaultSpellMustSetFirst()
                || !DefaultCheckWhetherBotCanSearch() || !Bot.HasInDeck(CardId.KaDiabound)
                || Used(CardId.KaDiabound, 0) || DefaultCheckWhetherCardIdIsNegated(CardId.KaDiabound)
                || !Enemy.GetMonsters().Any(c => c.IsFaceup() && c.Id != 0 && KaTargetScore(c) > 0)) return;

            ClientCard shield = cards.FirstOrDefault(c => c.Id == CardId.Shield && !pair.Contains(c));
            if (shield == null || cards.Count(c => c.Id == CardId.TourGuide && Bot.Hand.Contains(c) && !pair.Contains(c)) < 2) return;
            var revised = new List<ClientCard>(pair);
            revised[index] = shield;
            if (Bot.Hand.Any(c => !revised.Contains(c) && c.Id != CardId.Mastery && c.Id != CardId.TourGuide && !IsLetter(c))) return;
            if (RetainedMasterySearch(revised) && DiscardBatchScore(revised) == DiscardBatchScore(pair)) pair[index] = shield;
        }
        private ClientCard MuckrakerDiscard(IList<ClientCard> cards, ClientCard malice)
        {
            // If Muckraker takes the only Level 8, a stranded Curse can give
            // Malice a new target for the opponent's next activation.
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.Muckraker)
                || Duel.SolvingChainIndex != 1 || Duel.IsCurrentSolvingChainNegated() || link.Targets.Count != 1) return malice;
            ClientCard target = link.Targets[0];
            if (!Bot.Graveyard.Contains(target) || !RevivableFiend(target)
                || Bot.Graveyard.Any(c => c != target && RevivableFiend(c))) return malice;
            ClientCard curse = cards.FirstOrDefault(c => c.Id == CardId.Curse);
            if (curse == null || HasHand(CardId.Necrofear) || Bot.Banished.Count(c => c.IsFaceup() && IsFiend(c)) >= 3
                || FreeMonsters < 2 || LastMessageZoneNeeded(1) || GraveLocked()
                || SkillDrainActive() || DefaultCheckWhetherNumber41IsActive() || DefaultCheckWhetherCardIdIsNegated(CardId.Muckraker)
                || Used(CardId.Malice, 0) || DefaultCheckWhetherCardIsNegated(malice)
                || DefaultCheckWhetherBotWillBeBanished(malice) || DefaultCheckWhetherBotWillBeBanished(curse)) return malice;
            double cost = DiscardScore(curse);
            return cards.Any(c => c != malice && DiscardScore(c) < cost) ? malice : curse;
        }
        private ClientCard UnicornDiscard(IList<ClientCard> cards, ClientCard sentence)
        {
            // Unicorn discards on activation, before selecting a target.
            ChainInfo link = Duel.CurrentChainInfo.LastOrDefault();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.Unicorn)
                || link.ActivateLocation != CardLocation.MonsterZone || link.Targets.Count != 0
                || Duel.SolvingChainIndex != 0 || Duel.NegatedChainIndexList.Contains(Duel.CurrentChainInfo.Count)
                || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 && Duel.Phase != DuelPhase.Main2) return sentence;
            ClientCard judgment = cards.FirstOrDefault(c => c.Id == CardId.Judgment);
            if (judgment == null || DiscardScore(judgment) != DiscardScore(sentence)) return sentence;

            // Without Sanctuary, Judgment would occupy a reserved letter
            // slot. Sentence sends itself as cost before placing a letter.
            var own = Bot.Hand.Concat(Bot.GetSpells()).ToList();
            if (own.Any(c => c.Id == CardId.Sanctuary) || own.Count(c => c.Id == CardId.Sentence) != 1
                || own.Count(c => c.Id == CardId.Board) != 1 || LetterCount != 0 || CanSetSupport()
                || TrapSuppressed(sentence) || DefaultCheckWhetherBotWillBeBanished(CardType.Trap, CardLocation.SpellZone)) return sentence;
            ClientCard board = own.First(c => c.Id == CardId.Board);
            if (board.Location == CardLocation.SpellZone && !board.IsFacedown() || DefaultCheckWhetherCardIsNegated(board)
                || FreeBackrow < (board.Location == CardLocation.Hand ? 3 : 2)) return sentence;
            return new[] { CardId.L, CardId.A }.Any(id => HasHand(id) || Bot.HasInDeck(id)
                || !GraveLocked() && Bot.Graveyard.Any(c => c.Id == id)) ? judgment : sentence;
        }
        private void KeepNecrofearForDefense(IList<ClientCard> cards, List<ClientCard> pair)
        {
            // Rhino and a duplicate Guide can supply two of the three Fiends
            // now. Keep the Normal Summon and check Rhino's actual mill later.
            int index = pair.FindIndex(c => c.Id == CardId.Necrofear);
            if (pair.Count != 2 || index < 0 || pair[1 - index].Id != CardId.Rhino
                || Duel.Player != 0 || Duel.Phase != DuelPhase.Main1 || _normalUsed || HasBoard
                || Bot.GetMonsterCount() != 0 || !MonsterRoom || GraveFiends != 0
                || Bot.GetSpells().Any(c => c.Id == CardId.Shield)
                || cards.Count != Bot.Hand.Count || cards.Any(c => !Bot.Hand.Contains(c))
                || cards.Count(c => c.Id == CardId.TourGuide) < 2
                || cards.Any(c => !pair.Contains(c) && c.Id != CardId.TourGuide && c.Id != CardId.Judgment && !IsLetter(c))) return;
            ChainInfo link = Duel.GetCurrentSolvingChainInfo();
            if (link == null || link.ActivatePlayer != 0 || !link.IsActivateCode(CardId.Charity)
                || Duel.IsCurrentSolvingChainNegated() || Used(CardId.Rhino, 0)
                || DefaultCheckWhetherCardIdIsNegated(CardId.Rhino) || !Bot.HasInDeck(CardId.Malice)
                || GraveLocked() || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Hand)
                || DefaultCheckWhetherBotWillBeBanished(CardType.Monster, CardLocation.Deck)
                || resolvedEffectIdList.Contains(_CardId.ArtifactLancea)
                || Enemy.GetFaceupMonsters().Any(c => c.Id == CardId.Kycoo && !c.IsDisabled())
                || Bot.GetSpells().Concat(Enemy.GetSpells()).Any(c => c.IsFaceup() && !c.IsDisabled()
                    && (c.Id == _CardId.ImperialIronWall || c.Id == CardId.SoulDrain
                    || c.Id == CardId.VanitysEmptiness && c.Controller == 1))) return;
            var threats = Enemy.GetFaceupMonsters().Where(c => c.Id != 0 && c.IsAttack() && c.Attack > 0).ToList();
            if (threats.Count == 1
                && LethalDirectAttack(threats[0]) && pair[index].Data != null
                && threats[0].Attack - pair[index].Data.Attack < Bot.LifePoints)
                pair[index] = cards.First(c => c.Id == CardId.TourGuide);
        }
        private IList<ClientCard> SelectDiscards(IList<ClientCard> cards, int min, int max, bool cancelable)
        {
            int count = Math.Max(1, min);
            if (count > 2 || cards.Count < count)
                return Pick(cards, cards.OrderBy(DiscardScore), min, max, cancelable, false);
            // Charity's two discards are one decision. Independently ranking each
            // card could incorrectly spend both a letter and its sole recovery.
            List<ClientCard> best = null;
            double bestScore = double.MaxValue;
            for (int i = 0; i < cards.Count; i++)
            {
                int start = count == 1 ? i : i + 1;
                int end = count == 1 ? i + 1 : cards.Count;
                for (int j = start; j < end; j++)
                {
                    var batch = count == 1 ? new List<ClientCard> { cards[i] } : new List<ClientCard> { cards[i], cards[j] };
                    double score = DiscardBatchScore(batch);
                    if (score < bestScore) { best = batch; bestScore = score; }
                }
            }
            if (best != null && count == 2 && PromptSource() == CardId.Charity)
            {
                KeepMasteryForBoard(cards, best);
                if (max == 2) KeepMasteryForKa(cards, best);
                if (min == 2 && max == 2 && !cancelable) KeepNecrofearForDefense(cards, best);
            }
            if (best != null && count == 1 && best[0].Id == CardId.Malice && PromptSource() == CardId.Muckraker)
                best[0] = MuckrakerDiscard(cards, best[0]);
            if (best != null && min == 1 && max == 1 && best[0].Id == CardId.Sentence && PromptSource() == CardId.Unicorn)
                best[0] = UnicornDiscard(cards, best[0]);
            return Pick(cards, best ?? cards.OrderBy(DiscardScore).Take(count).ToList(), min, max, cancelable, false);
        }
        private double SearchScore(ClientCard c)
        {
            if (c.Location == CardLocation.Deck && !DefaultCheckWhetherBotCanSearch()) return -10000;
            if (c.Id == CardId.KaDiabound)
            {
                if (DefaultCheckWhetherCardIdIsNegated(c.Id)) return -100;
                if (HasHand(c.Id) || Used(c.Id, 0)) return 15;
                if (c.Location == CardLocation.Grave && !Used(CardId.SpiralWave, 0)
                    && Bot.Graveyard.Any(x => x.Id == CardId.SpiralWave) && !GraveLocked()) return 10;
                if (Enemy.GetMonsters().Any(x => KaTargetScore(x) > 0)) return 220;
                if (Bot.GetMonsters().Any(x => KaTargetScore(x) > 0)
                    || !_normalUsed && (HasHand(CardId.Octhros) || HasHand(CardId.Rhino))) return 170;
                return 115;
            }
            if (c.Id == CardId.Board) return !HasBoard && !HasHand(CardId.Board) ? 200 : 5;
            if (c.Id == CardId.Ruler) return !HasHand(CardId.Ruler) && !HasMonster(CardId.Ruler) ? 140 : 40;
            if (c.Id == CardId.Zorc) return !HasHand(CardId.Zorc) ? 85 : 20;
            if (c.Id == CardId.Curse) return Bot.Banished.Count(IsFiend) >= 3 ? 160 : 55;
            if (c.Id == CardId.Necrofear) return GraveFiends >= 6 ? 100 : 45;
            if (c.Id == CardId.TourGuide) return !_normalUsed ? 130 : 70;
            if (c.Id == CardId.Rhino) return 90;
            if (c.Id == CardId.Malice || c.Id == CardId.Banishment) return 70;
            return 30;
        }
        private double MillScore(ClientCard c)
        {
            if (c.Id == CardId.Rhino && !Used(CardId.Rhino, 0) && !DefaultCheckWhetherCardIdIsNegated(CardId.Rhino)) return 200;
            if (c.Id == CardId.Ruler && !Bot.Graveyard.Any(x => x.Id == CardId.Ruler)
                && (HasHand(CardId.Reborn) || HasHand(CardId.Malice) || HasHand(CardId.Banishment))) return 170;
            if (c.Id == CardId.Malice && !Bot.Graveyard.Any(x => x.Id == CardId.Malice)) return 130;
            if (c.Id == CardId.Banishment && !Bot.Graveyard.Any(x => x.Id == CardId.Banishment)) return 120;
            if (c.Id == CardId.Zorc && !Bot.Graveyard.Any(x => x.Id == CardId.Zorc)) return 110;
            if (c.Id == CardId.Curse) return 80;
            return IsFiend(c) ? 40 : 0;
        }
        private double RevivalScore(ClientCard c)
        {
            if (IsLetter(c) || !SummonAllowed(c)) return -10000;
            if (c.Id == CardId.Necrofear && c.ProcCompleted == 0) return -10000;
            // Chaining Wave to the banish can rescue exactly that target.
            // A different copy cannot break the lower link's relation.
            if (c.Location == CardLocation.Grave && (PromptSource() == CardId.SpiralWave
                || PromptSource() == CardId.Malice && WaveTargets(c)) && FacingBanish(c)) return 250;
            if (c.Id == CardId.KaDiabound)
            {
                if (DefaultCheckWhetherCardIdIsNegated(c.Id)) return 105;
                if (PromptSource() == CardId.SpiralWave && !DefaultCheckWhetherNumber41IsActive()
                    && HasDirectLethal(c.Data.Attack + KaRevivalBonus(c))) return 220;
                bool recycle = PromptSource() == CardId.SpiralWave && !Used(CardId.ShadowCamouflage, 2)
                    && Bot.Graveyard.Any(x => x.Id == CardId.ShadowCamouflage) && CanSetSupport()
                    && Bot.Banished.Any(x => RecyclableTrap(x) && x.Id == CardId.SpiralWave)
                    && !Used(CardId.KaDiabound, 1) && DefaultCheckWhetherBotCanSearch();
                return KaSearchAvailable() || recycle ? 200 : 150;
            }
            if (c.Id == CardId.Ruler) return PromptSource() == CardId.Reborn && RulerFinisher(c) ? 300 : 160;
            if (c.Id == CardId.Zorc) return Enemy.GetMonsterCount() > 0 && !Used(CardId.Zorc, 2) ? 180 : 115;
            if (c.Id == CardId.Curse) return PromptSource() == CardId.Muckraker && CurseAndKaLethal(c) ? 220 : 125;
            if (c.Id == CardId.Rhino && Bot.GetMonsterCount() > 0) return 85;
            if (c.Id == CardId.Octhros) return 70;
            return c.Attack / 50.0 + (c.HasType(CardType.Link) ? 40 : 0);
        }
        private double BanishCost(ClientCard c)
        {
            if (c.Id == CardId.TourGuide || c.Id == CardId.Octhros) return 0;
            if (c.Id == CardId.Rhino) return 5;
            if (c.Id == CardId.Necrofear && c.ProcCompleted == 0) return 10;
            if (c.Id == CardId.Banishment || c.Id == CardId.Malice) return 85;
            if (c.Id == CardId.Ruler || c.Id == CardId.Curse || c.Id == CardId.Zorc || c.Id == CardId.KaDiabound) return 95;
            return 30;
        }
        private IList<ClientCard> Pick(IList<ClientCard> offered, IEnumerable<ClientCard> ordered, int min, int max, bool cancelable, bool many)
        {
            var result = ordered.Where(c => c != null && offered.Contains(c)).Distinct().Take(many ? max : Math.Max(1, min)).ToList();
            if (result.Count < min)
            {
                if (cancelable) return new List<ClientCard>();
                // Mandatory prompts still need a legal answer. This fallback is
                // offered-only and preserves messages until no legal choice remains.
                result.AddRange(offered.Where(c => !result.Contains(c)).OrderBy(c => IsBoardPiece(c) ? 1 : 0).Take(min - result.Count));
            }
            return result;
        }
        private IList<ClientCard> SelectMaterials(IList<ClientCard> cards, int min, int max, bool cancelable)
        {
            var preferred = _materials.Where(cards.Contains).ToList();
            if (preferred.Count < min && cancelable)
            {
                Logger.DebugWriteLine("[DestinyBoard] retire material plan " + _pendingSummon + " offered="
                    + string.Join(",", cards.Select(c => c.Id)));
                _failedExtraSummons.Add(_pendingSummon);
                _pendingSummon = 0;
                _materials.Clear();
                return new List<ClientCard>();
            }
            return Pick(cards, preferred, min, max, cancelable, true);
        }
        public override IList<ClientCard> OnSelectCard(IList<ClientCard> cards, int min, int max, int hint, bool cancelable)
        {
            int source = PromptSource();
            if (source == CardId.SpiralWave && hint == HintMsg.Discard)
                return Pick(cards, cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Hand && !IsBoardPiece(c))
                    .OrderBy(DiscardScore), min, max, cancelable, false);
            if (hint == HintMsg.Discard && cards.All(c => c.Controller == 0 && c.Location == CardLocation.Hand))
                return SelectDiscards(cards, min, max, cancelable);
            if (hint == HintMsg.LinkMaterial || hint == HintMsg.XyzMaterial)
            {
                if (_pendingSummon == 0) return base.OnSelectCard(cards, min, max, hint, cancelable);
                return SelectMaterials(cards, min, max, cancelable);
            }
            if (source == 0) return base.OnSelectCard(cards, min, max, hint, cancelable);
            if (_replacementId != 0)
            {
                int replacement = _replacementId;
                _replacementId = 0;
                return Pick(cards, cards.Where(c => !IsBoardPiece(c)).OrderBy(c => replacement == CardId.Dingirsu ? BanishCost(c) : MaterialCost(c)), min, max, cancelable, false);
            }
            if (hint == HintMsg.Discard)
                return SelectDiscards(cards, min, max, cancelable);
            if (hint == HintMsg.RemoveXyz)
                return Pick(cards, cards.OrderBy(BanishCost), min, max, cancelable, false);
            if (source == CardId.KaDiabound)
            {
                if (hint == HintMsg.Destroy)
                    return Pick(cards, cards.Where(c => KaTargetScore(c) > 0).OrderByDescending(KaTargetScore), min, max, cancelable, false);
                if (hint == HintMsg.AddToHand)
                    return Pick(cards, cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Deck)
                        .OrderBy(c => HasHand(c.Id) || Bot.GetSpells().Any(x => x.Id == c.Id) ? 1 : 0)
                        .ThenBy(c => c.Id == CardId.SpiralWave ? 0 : 1), min, max, cancelable, false);
            }
            if (source == CardId.SpiralWave)
            {
                if (hint == HintMsg.SpSummon)
                    return Pick(cards, cards.Where(c => c.Controller == 0 && c.Location == CardLocation.Grave && RevivableFiend(c))
                        .OrderByDescending(RevivalScore), min, max, cancelable, false);
                if (hint == HintMsg.Destroy)
                    return Pick(cards, cards.Where(c => c.Controller == 1 && c.IsOnField()).OrderByDescending(Threat), min, max, cancelable, false);
            }
            if (source == CardId.ShadowCamouflage)
            {
                if (hint == HintMsg.ToDeck)
                    return Pick(cards, cards.Where(RecyclableTrap).OrderBy(c => c.Id == CardId.SpiralWave ? 0 : 1), min, max, cancelable, false);
                if (hint == HintMsg.ToGrave)
                    return Pick(cards, cards.Where(c => CamouflageScore(c) > 0).OrderByDescending(CamouflageScore), min, max, cancelable, false);
            }
            if (source == CardId.Board || source == CardId.Sentence && cards.All(IsLetter))
            {
                // Sentence never advances the Board's own counter. Place the
                // latest missing letter so I/N remain available to natural ticks.
                return Pick(cards, cards.OrderBy(c => OnFieldLetter(c.Id) ? 100 : 0)
                    .ThenBy(c => source == CardId.Sentence && LetterCount < 3 && IsNaturallyDue(c.Id) ? 1 : 0)
                    .ThenByDescending(c => Array.IndexOf(Letters, c.Id)), min, max, cancelable, false);
            }
            if (source == CardId.Charity) return SelectDiscards(cards, min, max, cancelable);
            if (source == CardId.Mastery)
            {
                if (hint == HintMsg.ToDeck || cards.All(IsBoardPiece))
                {
                    if (hint == HintMsg.AddToHand) return Pick(cards, cards.OrderByDescending(SearchScore), min, max, cancelable, false);
                    // The banish was paid at activation. Recheck the surviving
                    // Board and draw route on this exact GY link.
                    ChainInfo link = Duel.GetCurrentSolvingChainInfo();
                    if (hint == HintMsg.ToDeck && cards.Count == 1 && cards[0].Id == CardId.Board && max >= 1
                        && link != null && link.ActivatePlayer == 0 && link.IsActivateCode(CardId.Mastery)
                        && link.ActivateLocation == CardLocation.Grave && link.ActivateDescription == Util.GetStringId(CardId.Mastery, 1)
                        && !Duel.IsCurrentSolvingChainNegated() && Used(CardId.Mastery, 1)
                        && Bot.Banished.Contains(link.RelatedCard) && cards[0] == StrandedBoard())
                        return new List<ClientCard> { cards[0] };
                    var distinct = cards.Where(c => c.Id != CardId.Board || HasBoard || Bot.Hand.Count(x => x.Id == CardId.Board) > 1)
                        .GroupBy(c => c.Id).Select(g => g.OrderBy(c => c.Location == CardLocation.Grave ? 0 : 1).First());
                    return Pick(cards, distinct, min, max, cancelable, true);
                }
                return Pick(cards, cards.OrderByDescending(SearchScore), min, max, cancelable, false);
            }
            if (source == CardId.TourGuide)
            {
                return Pick(cards, cards.OrderByDescending(c => c.Id == CardId.Octhros && !HasHand(CardId.Ruler) ? 200 : c.Id == CardId.Rhino ? 160 : c.Id == CardId.Octhros ? 150 : 20), min, max, cancelable, false);
            }
            if (source == CardId.Rhino || (source == CardId.Foolish || source == CardId.Cherubini) && hint == HintMsg.ToGrave)
                return Pick(cards, cards.OrderByDescending(MillScore), min, max, cancelable, false);
            if (source == CardId.Cherubini)
                return Pick(cards, cards.OrderBy(c => c.Controller == 0 && c.Id == CardId.Cherubini ? 0 : 1), min, max, cancelable, false);
            if ((source == CardId.Zorc || source == CardId.Octhros) && hint == HintMsg.AddToHand && min == 1 && max == 1)
            {
                ClientCard pick = NecrofearPairSearch(cards, source);
                if (pick != null) return new List<ClientCard> { pick };
            }
            if (source == CardId.Octhros || source == CardId.Sentence || source == CardId.Dharc && hint == HintMsg.AddToHand)
                return Pick(cards, cards.OrderByDescending(SearchScore), min, max, cancelable, source == CardId.Sentence);
            if (source == CardId.Zorc)
            {
                if (hint == HintMsg.AddToHand) return Pick(cards, cards.OrderByDescending(SearchScore), min, max, cancelable, false);
                if (cards.Any(c => c.Controller == 1))
                {
                    var selected = Pick(cards, cards.OrderByDescending(Threat), min, max, cancelable, false);
                    _zorcSelected = selected.FirstOrDefault();
                    return selected;
                }
                var own = cards.OrderBy(c => CanDestroyRuler(c) ? -100
                    : IsLetter(c) && c.Location == CardLocation.MonsterZone ? -50 : IsBoardPiece(c) ? 10000 : MaterialCost(c));
                var pick = Pick(cards, own, min, max, cancelable, false);
                _intentionalRulerDestruction = pick.Any(c => c.Id == CardId.Ruler);
                return pick;
            }
            if (source == CardId.Ruler)
                return Pick(cards, cards.OrderByDescending(c => RulerBurn(c) >= Enemy.LifePoints)
                    .ThenByDescending(Threat), min, max, cancelable, false);
            if (source == CardId.Necrofear || source == CardId.Shield)
                return Pick(cards, hint == HintMsg.Control ? cards.OrderByDescending(Threat) : cards.OrderBy(BanishCost), min, max, cancelable, false);
            if (source == CardId.Curse)
                return Pick(cards, hint == HintMsg.Destroy ? cards.OrderByDescending(Threat) : cards.OrderByDescending(SearchScore), min, max, cancelable, hint == HintMsg.Destroy);
            if (source == CardId.Banishment || source == CardId.Malice || source == CardId.Reborn || source == CardId.Muckraker || source == CardId.Dharc)
                return Pick(cards, cards.OrderByDescending(RevivalScore), min, max, cancelable, false);
            if (source == CardId.Abomination && hint == HintMsg.Destroy && LethalRulerBurn())
            {
                ClientCard ruler = cards.FirstOrDefault(CanDestroyRuler);
                if (ruler != null) return Pick(cards, new[] { ruler }, min, max, cancelable, false);
            }
            if (source == CardId.Rage && hint == HintMsg.Destroy)
            {
                var result = Pick(cards, cards.Where(c => !IsLetter(c)).OrderBy(c => CanDestroyRuler(c) ? -100 : MaterialCost(c)), min, max, cancelable, false);
                _intentionalRulerDestruction = result.Any(c => c.Id == CardId.Ruler);
                return result;
            }
            if (source == CardId.LittleKnight)
            {
                var enemies = cards.Where(c => c.Controller == 1).OrderByDescending(Threat).ToList();
                if (enemies.Count > 0) return Pick(cards, enemies, min, max, cancelable, false);
                return Pick(cards, cards.Where(c => !IsLetter(c)).OrderBy(c => c.Id == CardId.LittleKnight ? -20 : MaterialCost(c)), min, max, cancelable, false);
            }
            if (source == CardId.Hope) return Pick(cards, cards.OrderByDescending(c => c.Attack), min, max, cancelable, false);
            if (ExtraIds.Contains(source))
                return Pick(cards, cards.Where(c => c.Controller == 1).OrderByDescending(Threat)
                    .Concat(cards.Where(c => c.Controller == 0 && !IsBoardPiece(c)).OrderBy(MaterialCost)), min, max, cancelable, false);
            return base.OnSelectCard(cards, min, max, hint, cancelable);
        }
        public override IList<ClientCard> OnSelectLinkMaterial(IList<ClientCard> cards, int min, int max)
        {
            return _pendingSummon != 0 ? SelectMaterials(cards, min, max, false) : base.OnSelectLinkMaterial(cards, min, max);
        }
        public override IList<ClientCard> OnSelectXyzMaterial(IList<ClientCard> cards, int min, int max)
        {
            return _pendingSummon != 0 ? SelectMaterials(cards, min, max, false) : base.OnSelectXyzMaterial(cards, min, max);
        }
        public override int OnSelectOption(IList<int> options)
        {
            int source = PromptSource();
            int wanted = -1;
            if (source == CardId.Dingirsu) wanted = Util.GetStringId(CardId.Dingirsu, 1);
            if (source == CardId.Machinex) wanted = Util.GetStringId(CardId.Machinex, 5);
            if (source == CardId.Mastery) return 0;
            int index = options.IndexOf(wanted);
            return index >= 0 ? index : base.OnSelectOption(options);
        }
        public override bool OnSelectYesNo(int desc)
        {
            if (desc == Util.GetStringId(CardId.SpiralWave, 2))
            {
                // Camouflage can return Wave to the Deck during this chain.
                // A paid cost alone says nothing about the targeted revival.
                ChainInfo link = Duel.GetCurrentSolvingChainInfo();
                if (link == null || link != _waveRevival) return false;
                _waveRevival = null;
                return !Duel.IsCurrentSolvingChainNegated() && Enemy.GetFieldCount() != 0
                    && Bot.Hand.Any(c => !IsBoardPiece(c) && DiscardScore(c) < 70);
            }
            if (desc == Util.GetStringId(CardId.ShadowCamouflage, 3))
                return PromptSource() == CardId.ShadowCamouflage && FreeMonsters > 0 && !GraveLocked()
                    && !(FreeMonsters == 1 && FinalMessagePending());
            if (desc == Util.GetStringId(CardId.Sanctuary, 0)) return FreeMonsters > 0;
            if (desc == Util.GetStringId(CardId.Zorc, 3)) return MonsterRoom && _zorcSelected != null;
            if (desc == Util.GetStringId(CardId.Ruler, 2) || desc == Util.GetStringId(CardId.Curse, 2)) return true;
            return base.OnSelectYesNo(desc);
        }
        public override IList<ClientCard> OnCardSorting(IList<ClientCard> cards)
        {
            if (PromptSource() == CardId.Mastery) return cards.OrderBy(c => c.Id == CardId.Board ? -1 : Array.IndexOf(Letters, c.Id)).ToList();
            return base.OnCardSorting(cards);
        }
        public override int OnSelectPlace(int cardId, int player, CardLocation location, int available)
        {
            if (player != 0) return base.OnSelectPlace(cardId, player, location, available);
            if (location == CardLocation.MonsterZone)
            {
                // Keep the central lane free for control/revival; Ruler avoids
                // Cherubini's lower diagonals in both possible Extra Monster Zones.
                int[] zones = Letters.Contains(cardId) ? new[] { 0, 4, 1, 3, 2, 5, 6 }
                    : cardId == CardId.Ruler ? new[] { 0, 4, 2, 1, 3, 5, 6 }
                    : ExtraIds.Contains(cardId) && LinkRating(cardId) == 0 ? new[] { 2, 1, 3, 0, 4, 5, 6 }
                    : new[] { 5, 6, 2, 1, 3, 0, 4 };
                int linked = 0;
                if (cardId == CardId.Ruler)
                    foreach (ClientCard cherubini in Bot.GetMonsters().Where(c => c.Id == CardId.Cherubini && !c.IsDisabled())) linked |= cherubini.GetLinkedZones();
                foreach (int zone in zones) if ((available & (1 << zone)) != 0 && (linked & (1 << zone)) == 0) return 1 << zone;
                foreach (int zone in zones) if ((available & (1 << zone)) != 0) return 1 << zone;
            }
            if (location == CardLocation.SpellZone)
                foreach (int zone in new[] { 2, 0, 4, 1, 3, 5 }) if ((available & (1 << zone)) != 0) return 1 << zone;
            return base.OnSelectPlace(cardId, player, location, available);
        }
        public override CardPosition OnSelectPosition(int cardId, IList<CardPosition> positions)
        {
            if ((Letters.Contains(cardId) || cardId == CardId.Rhino || cardId == CardId.Octhros || cardId == CardId.TourGuide)
                && positions.Contains(CardPosition.FaceUpDefence)) return CardPosition.FaceUpDefence;
            return positions.Contains(CardPosition.FaceUpAttack) ? CardPosition.FaceUpAttack : base.OnSelectPosition(cardId, positions);
        }
        public override bool OnPreBattleBetween(ClientCard attacker, ClientCard defender)
        {
            if (attacker.Controller == 0 && IsLetter(attacker)) return false;
            if (attacker.Controller == 0 && CanUseDariusBattle(attacker, defender))
            {
                attacker.RealPower = defender.RealPower + 1;
                return true;
            }
            return base.OnPreBattleBetween(attacker, defender);
        }
        public override BattlePhaseAction OnBattle(IList<ClientCard> attackers, IList<ClientCard> defenders)
        {
            var useful = attackers.Where(c => !IsLetter(c)).OrderByDescending(c => c.Attack).ToList();
            if (useful.Count == 0)
            {
                if (Duel.BattlePhase.CanMainPhaseTwo) return AI.ToMainPhase2();
                if (Duel.BattlePhase.CanEndPhase) return AI.ToEndPhase();
                return null;
            }
            if (defenders.Count == 0)
            {
                _attackOrders.Add(useful[0]);
                return AI.Attack(useful[0], null);
            }
            return base.OnBattle(attackers, defenders);
        }
        public override BattlePhaseAction OnSelectAttackTarget(ClientCard attacker, IList<ClientCard> defenders)
        {
            if (IsLetter(attacker)) return null;
            ClientCard finish = BattleWindow ? KaFinishTarget(attacker, defenders) : null;
            BattlePhaseAction action = finish != null ? AI.Attack(attacker, finish) : base.OnSelectAttackTarget(attacker, defenders);
            if (action != null && action.Action == BattlePhaseAction.BattleAction.Attack) _attackOrders.Add(attacker);
            return action;
        }
        public override void OnChaining(int player, ClientCard card)
        {
            // The new snapshot is appended after this hook. Octhros is a
            // mandatory trigger and can bypass the activation predicate.
            if (player == 0 && card != null && card.Id == CardId.Octhros) _used.Add((long)card.Id << 4);
            // An accepted action owns only its pre-CHAINING cost/target window.
            // Once any chain link is announced, immutable chain context takes over.
            _acceptedId = 0;
            base.OnChaining(player, card);
        }
        public override void OnChainSolved(int chainIndex)
        {
            ChainInfo chain = chainIndex > 0 && chainIndex <= Duel.CurrentChainInfo.Count ? Duel.CurrentChainInfo[chainIndex - 1] : null;
            if (chain == _waveRevival) _waveRevival = null;
            if (chain != null && chain.ActivatePlayer == 1 && !Duel.NegatedChainIndexList.Contains(chainIndex))
            {
                if (chain.IsActivateCode(CardId.Waboku, CardId.ThreateningRoar)
                    || chain.ActivateLocation == CardLocation.Grave && chain.IsActivateCode(CardId.SpiritualSwords))
                    _battleFinishBlocked = true;
                if (chain.ActivateLocation == CardLocation.Grave && chain.IsActivateCode(CardId.NecroGardna, CardId.TriEyedDice))
                    _reservedAttackNegates++;
            }
            if (chain != null && chain.ActivatePlayer == 0 && !Duel.NegatedChainIndexList.Contains(chainIndex))
            {
                if (chain.ActivateId == CardId.Muckraker) _fiendLock = true;
                // S:P's first effect restricts direct attacks even if the
                // banish target disappeared. Its quick effect has no such cost.
                if (chain.ActivateId == CardId.LittleKnight && chain.ActivateDescription == Util.GetStringId(CardId.LittleKnight, 0))
                    _noDirectAttack = true;
                // Applied after the destruction attempt even on a lost target,
                // never by the separate on-summon search.
                if (chain.ActivateId == CardId.KaDiabound && chain.ActivateLocation == CardLocation.Hand) _kaLock = true;
            }
            base.OnChainSolved(chainIndex);
        }
        public override void OnMove(ClientCard card, int previousControler, int previousLocation, int currentControler, int currentLocation)
        {
            _failedExtraSummons.Clear();
            if (card != null)
            {
                _attackOrders.Remove(card);
                ChainInfo solving = Duel.GetCurrentSolvingChainInfo();
                if (solving != null && solving.ActivatePlayer == 0 && solving.IsActivateCode(CardId.SpiralWave)
                    && previousControler == 0 && previousLocation == (int)CardLocation.Grave
                    && currentControler == 0 && currentLocation == (int)CardLocation.MonsterZone
                    && (solving.Targets.Count == 0 || solving.Targets.Any(target => target == card
                        || target.Id == card.Id && target.Location == CardLocation.Grave && !Bot.Graveyard.Contains(target))))
                    _waveRevival = solving;
                if (IsLetter(card) && currentControler == 0 && ((currentLocation & ((int)CardLocation.MonsterZone | (int)CardLocation.SpellZone)) != 0)
                    && solving != null && solving.ActivatePlayer == 0 && solving.ActivateId == CardId.Board && solving.RelatedCard != null)
                {
                    int progress;
                    _boardProgress.TryGetValue(solving.RelatedCard, out progress);
                    _boardProgress[solving.RelatedCard] = Math.Min(4, progress + 1);
                    Logger.DebugWriteLine("[DestinyBoard] natural letter=" + card.Id + " progress=" + (progress + 1));
                }
                if (card.Id == CardId.Board && (currentControler != 0 || currentLocation != (int)CardLocation.SpellZone)) _boardProgress.Remove(card);
                if (currentLocation != (int)CardLocation.SpellZone) _camouflageUsed.Remove(card);
                if (card.Id == CardId.Muckraker && currentControler == 0 && currentLocation == (int)CardLocation.MonsterZone
                    && previousLocation == (int)CardLocation.Extra) _muckrakerSummoned.Add(card);
                if (solving != null && solving.ActivatePlayer == 0 && solving.ActivateId == CardId.Ruler && previousControler == 1 && currentControler == 0) _temporaryControl.Add(card);
                if (currentControler != 0 || currentLocation != (int)CardLocation.MonsterZone) _temporaryControl.Remove(card);
            }
            base.OnMove(card, previousControler, previousLocation, currentControler, currentLocation);
        }
        public override void OnSpSummoning()
        {
            _pendingSummon = 0;
            _materials.Clear();
            base.OnSpSummoning();
        }
        public override void OnPosChange(ClientCard card, int previousPosition, int currentPosition)
        {
            _failedExtraSummons.Clear();
            if (card != null && card.Id == CardId.Board && (currentPosition & (int)CardPosition.FaceDown) != 0) _boardProgress.Remove(card);
            if (card != null && (currentPosition & (int)CardPosition.FaceDown) != 0)
            {
                _camouflageUsed.Remove(card);
                _attackOrders.Remove(card);
            }
            base.OnPosChange(card, previousPosition, currentPosition);
        }
        public override void OnChainEnd()
        {
            _failedExtraSummons.Clear();
            _acceptedId = 0;
            _replacementId = 0;
            _intentionalRulerDestruction = false;
            _zorcSelected = null;
            _waveRevival = null;
            base.OnChainEnd();
        }
        public override void OnNewPhase()
        {
            _failedExtraSummons.Clear();
            if (Duel.Phase == DuelPhase.BattleStart || Duel.Phase == DuelPhase.Main2 || Duel.Phase == DuelPhase.End) _attackOrders.Clear();
            _pendingSummon = 0;
            _materials.Clear();
            _acceptedId = 0;
            _replacementId = 0;
            base.OnNewPhase();
        }
        public override void OnNewTurn()
        {
            _failedExtraSummons.Clear();
            Logger.DebugWriteLine("DestinyBoard turn=" + Duel.Turn + " player=" + Duel.Player + " first=" + Duel.IsFirst);
            _used.Clear();
            _muckrakerSummoned.Clear();
            _camouflageUsed.Clear();
            _attackOrders.Clear();
            _temporaryControl.Clear();
            _materials.Clear();
            _normalUsed = false;
            _battleFinishBlocked = false;
            _reservedAttackNegates = 0;
            _fiendLock = false;
            _kaLock = false;
            _noDirectAttack = false;
            _acceptedId = 0;
            _pendingSummon = 0;
            _replacementId = 0;
            _intentionalRulerDestruction = false;
            _waveRevival = null;
            base.OnNewTurn();
        }
    }
}
